using System;
using System.IO;
using System.Linq;
using System.Collections;
using System.Reflection;
using BepInEx;
using BepInEx.Bootstrap;
using Studio;
using UnityEngine;
using ME=MaterialEditorAPI.MaterialEditorPluginBase;
public sealed partial class BatchHarness {
    OCIChar actor;
    const string Picker="marco.better_color_picker", Skin="com.rikkibalboa.bepinex.studioSkinColorControl", Effects="Marco.SkinEffects";
    static bool Use11(string id){var list=Environment.GetEnvironmentVariable("KKS_BATCH_STAGES");return string.IsNullOrEmpty(list)||list.Split(',').Contains(id);}
    IEnumerator Run(){
        yield return RunStage("startup",Prepare());
        if(errors.Count==0){
            if(Use11("zh")){
                yield return RunStage("280-zh",CheckChineseUi(Picker,1));
                Check(Chainloader.PluginInfos[Effects].Instance.Config.Keys.Count==0,"SkinEffects has no F1 configuration in Studio");
            }
            if(Use11("blink"))yield return RunStage("blink",BlinkEdge());
            if(Use11("280"))yield return RunStage("280",Pick11());
            if(Use11("027"))yield return RunStage("027",Shader11("Az/UnlitCutout","_Cutoff","_MainTex","_Color"));
            if(Use11("029")){
                yield return RunStage("029",Shader11("Skybox/Panoramic","_Exposure","_MainTex","_Tint"));
                yield return RunStage("029-cube",Shader11("Skybox/Cubemap","_Rotation","_Tex","_Tint"));
            }
            if(Use11("028"))yield return RunStage("028",Shader11("Az/Blur","_BlurSigma","_BlurMask",null));
            if(Use11("034"))yield return RunStage("034-alias",Shader11("Az/StandardCutoff","_Metallic","_MainTex","_BaseColor"));
            if(Use11("064"))yield return RunStage("064",Shader11("MatCap/Vertex/Plain",null,"_MatCap","_Color"));
            if(Use11("062"))yield return RunStage("062",Shader11("Custom/MatCapStockingsFresnel_DoubleNormal_Safe","_Thickness","_MatCapTex","_StockingColor"));
            if(Use11("251")||Use11("292")||Use11("270")||Use11("296"))yield return RunStage("actor",Spawn11());
            if(actor!=null){
                if(Use11("251"))yield return RunStage("251",Check251());
                if(Use11("292"))yield return RunStage("292",Skin11());
                if(Use11("270"))yield return RunStage("270",Effects11());
                if(Use11("296"))yield return RunStage("296",Brows11());
            }
        }
        yield return RunStage("native exit",NativeExit());Finish();
    }
    IEnumerator Spawn11(){actor=AddObjectFemale.Add(Path.Combine(Paths.GameRootPath,"DefaultData/chara/female/純真無垢.png"));yield return Settle(80);Studio.Studio.Instance.treeNodeCtrl.SelectSingle(actor.treeNodeObject,false,true);yield return Settle(4);}
    IEnumerator Pick11(){
        var t=Chainloader.PluginInfos[Picker].Instance.GetType();var lookup=t.GetMethod("LookupColor",All);Color Sample(Color input)=>(Color)lookup.Invoke(null,new object[]{input});
        var a=Sample(Color.black);var b=Sample(Color.white);var c=Sample(new Color(.5f,.31f,.73f));Check(b.grayscale>a.grayscale+.25f && c!=a && c!=b,"Picker LUT black, white and intermediate color",new{a,b,c});yield break;
    }
    IEnumerator Skin11(){
        var t=Chainloader.PluginInfos[Skin].Instance.GetType();var m=t.GetMethods(All).Single(x=>x.Name=="UpdateTextureColor"&&x.GetParameters().Length==3);var mode=Enum.Parse(m.GetParameters()[2].ParameterType,"SkinMain");var cha=actor.charInfo;var old=cha.fileBody.skinMainColor;var c=new Color(.7f,.43f,.31f,1f);
        try{m.Invoke(null,new object[]{actor,c,mode});yield return Settle(6);Check(cha.fileBody.skinMainColor==c && c!=old,"Actor base skin color changed",cha.fileBody.skinMainColor);}finally{m.Invoke(null,new object[]{actor,old,mode});}
        yield return Settle(4);Check(cha.fileBody.skinMainColor==old,"Base skin restored");
    }
    IEnumerator Effects11(){
        var t=Chainloader.PluginInfos[Effects].Instance.GetType().Assembly.GetTypes().Single(x=>x.Name=="SkinEffectsController");var ctrl=actor.charInfo.GetComponent(t);Require(ctrl,"SkinEffectsController missing");var sweat=t.GetProperty("SweatLevel",All);var get=t.GetMethod("GetEffectLevel",All);var face=Enum.Parse(get.GetParameters()[0].ParameterType,"WetFace");int old=(int)sweat.GetValue(ctrl,null),target=old==0?1:0;
        try{sweat.SetValue(ctrl,target,null);yield return Settle(9);Check((int)sweat.GetValue(ctrl,null)==target && (int)get.Invoke(ctrl,new[]{face})==target,"Body and face sweat levels changed together",target);}finally{sweat.SetValue(ctrl,old,null);}yield return Settle(4);Check((int)sweat.GetValue(ctrl,null)==old,"Sweat level restored");
    }
    IEnumerator Brows11(){
        var cha=actor.charInfo;var item=cha.lstCtrl.GetCategoryInfo((ChaListDefine.CategoryNo)100).Single(x=>x.Value.GetInfo(ChaListDefine.KeyType.MainAB)=="chara/deathweasel/split_eyebrows_head.unity3d");var old=cha.fileFace.headId;
        try{cha.ChangeHeadNoAsync(item.Key,true,true);yield return Settle(35);
            var a=cha.objHead.GetComponentsInChildren<Renderer>(true).Where(x=>x.name.StartsWith("cf_O_mayuge")).ToArray();Check(a.Length>=2,"Split brow renderers",a.Select(x=>x.name).ToArray());
            var l=a.First(x=>x.name=="cf_O_mayuge").material;var r=a.First(x=>x.name=="cf_O_mayuge2").material;var key=new[]{"_Color","_Color1","_BaseColor"}.First(x=>l.HasProperty(x)&&r.HasProperty(x));var before=l.GetColor(key);var other=r.GetColor(key);
            try{l.SetColor(key,Color.green);Check(l!=r&&l.GetColor(key)==Color.green && r.GetColor(key)==other,"Independent left and right brow material",key);}finally{l.SetColor(key,before);}
        }finally{cha.ChangeHeadNoAsync(old,true,true);}yield return Settle(20);Check(cha.fileFace.headId==old,"Original head restored");
    }
    IEnumerator Shader11(string key,string scalar,string tex,string tint){
        var map=ME.LoadedShaders;Check(map.TryGetValue(key,out var ent)&&ent.Shader&&ent.Shader.isSupported,"Supported shader registered",new{key,actual=ent?.Shader?.name});
        var m=new Material(ent.Shader);Texture sample=tex=="_Tex"?(Texture)new Cubemap(4,TextureFormat.RGBA32,false):new Texture2D(4,4);
        try{
            Check(m.HasProperty(tex),"Texture slot",tex);m.SetTexture(tex,sample);Check(m.GetTexture(tex)==sample,"Texture binding readback");
            if(scalar!=null){Check(m.HasProperty(scalar),"Scalar slot",scalar);m.SetFloat(scalar,.37f);Check(Mathf.Approximately(m.GetFloat(scalar),.37f),"Float readback",scalar);}
            if(tint!=null){Check(m.HasProperty(tint),"Tint slot",tint);var c=new Color(.31f,.63f,.48f,1);m.SetColor(tint,c);Check(m.GetColor(tint)==c,"Tint readback",m.GetColor(tint));}
            if(tex=="_MatCapTex"){foreach(var slot in new[]{"_NormalMap","_DetailNormal"}){Require(m.HasProperty(slot),slot);m.SetTexture(slot,sample);Check(m.GetTexture(slot)==sample,"Normal slot",slot);}}
        }finally{Destroy(m);Destroy(sample);}yield break;
    }
}
