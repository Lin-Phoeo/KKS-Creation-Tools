using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx;
using BepInEx.Bootstrap;
using UnityEngine;
using Studio;
using S=Studio.Studio;
using HarmonyLib;
using Copy=MaterialEditorAPI.CopyContainer;

public sealed partial class BatchHarness {
    void LogCheck(string name,bool pass,string detail){
        checks.Add(new {stage,name,pass,data=detail});
        if(!pass) errors.Add(new {stage,error=name+" "+detail});
    }
    IEnumerator Run(){
        yield return RunStage("startup",Prepare());
        if(errors.Count==0){
            if(!Use("150")||Use("020"))yield return RunStage("room",Room());
            if(Use("020"))yield return RunStage("020",Presets());
            if(Use("082"))yield return RunStage("082",Stockings());
            if(Use("017"))yield return RunStage("017",CheckCharacterAlphaMask017());
            if(Use("267"))yield return RunStage("267",Clip());
            if(Use("026"))yield return RunStage("026",Standard());
            if(Use("311"))yield return RunStage("311",Check311());
            if(Use("024"))yield return RunStage("024",Check024());
            if(Use("150")||Use("090")){
                yield return RunStage("actor",TempActor());
                if(Use("150"))yield return RunStage("150+256",CheckOverlay150());
                if(Use("090"))yield return RunStage("090",Meina());
            }
        }
        yield return RunStage("native exit",NativeExit());
        Finish();
    }
    IEnumerator Room(){
        Check(Sha(savedScene)==sceneHash,"room copy identity");
        yield return S.Instance.LoadSceneCoroutine(savedScene);
        yield return Settle(92);
        var v=S.Instance.dicObjectCtrl.Values;
        Check(v.OfType<OCIChar>().Count()==2,"room actors",new{items=v.OfType<OCIItem>().Count(),lights=v.OfType<OCILight>().Count()});
    }

    static BaseUnityPlugin Host(string key)=>Chainloader.PluginInfos[key].Instance;
    static Assembly Asm(string key)=>Host(key).GetType().Assembly;
    OCIChar actor;
    int tempKey;
    bool Use(string n){
        var v=Environment.GetEnvironmentVariable("KKS_BATCH_STAGES");
        return string.IsNullOrEmpty(v)||v.Split(',').Contains(n);
    }
    IEnumerator TempActor(){
        actor=AddObjectFemale.Add(Path.Combine(Paths.GameRootPath,"DefaultData/chara/female/純真無垢.png"));
        tempKey=actor.objectInfo.dicKey;
        yield return Settle(64);
        Check(actor.charInfo!=null,"Temporary actor ready");
    }
    IEnumerator Presets(){
        var a=Asm("kks.smt.presetstudio");
        var recipes=((IEnumerable)a.GetType("Smt.Presets.Library").GetMethod("Builtins",All).Invoke(null,null)).Cast<object>().ToArray();
        var names=recipes.Select(x=>(string)ReadField(x,"Name")).ToArray();
        Check(names.Contains("青源 · 柔白")&&names.Contains("青源 · 中性黑")&&names.Contains("AZ 真实阴影"),"Live preset library",names);
        var scan=((IEnumerable)a.GetType("Smt.Presets.Targets").GetMethod("Scan",All).Invoke(null,new object[]{true})).Cast<object>().ToArray();
        var qy=scan.Where(t=>Equals(ReadField(t,"Shader"),"QY/Pantyhose KKS")).ToArray();
        Check(qy.Select(t=>ReadField(t,"Character")).Distinct().Count()==2,"Both characters found by SMT",new{targets=scan.Length,qy=qy.Length});
        yield break;
    }
    static IDictionary Shaders(){
        return (IDictionary)typeof(MaterialEditorAPI.MaterialEditorPluginBase).GetField("LoadedShaders",All).GetValue(null);
    }
    IEnumerator Stockings(){
        var values=new List<float>();
        foreach(var cha in S.Instance.dicObjectCtrl.Values.OfType<OCIChar>().Select(x=>x.charInfo)){
            var item=cha.objClothes[5];
            var mat=item.GetComponentsInChildren<Renderer>().Where(r=>r.enabled).SelectMany(r=>r.sharedMaterials).First(m=>m&&m.shader.name=="QY/Pantyhose KKS");
            var names=new[]{"_BaseMap","_MaskMap","_BumpMap","_AlphaMask"};
            var maps=names.Where(k=>mat.HasProperty(k)&&mat.GetTexture(k)!=null).ToArray();
            var col=mat.GetColor(mat.HasProperty("_BaseColor")?"_BaseColor":"_Color");
            values.Add(col.grayscale);
            Check(maps.Length>=3 && mat.shader.isSupported,"Active stockings maps and shader",new{col,maps});
        }
        Check(values.Count==2&&values.Max()-values.Min()>.3f,"Different light and dark stockings",values);
        yield break;
    }
    IEnumerator Standard(){
        var shaders=Shaders();
        Check(shaders.Contains("Standard"),"ME Standard registered");
        var sh=(Shader)ReadField(shaders["Standard"],"Shader");
        Check(sh!=null&&sh.isSupported,"Standard shader supported");
        var m=new Material(sh);
        try{
            m.SetFloat("_Metallic",.71f);
            m.SetFloat("_Glossiness",.42f);
            Check(Mathf.Approximately(m.GetFloat("_Metallic"),.71f)&&Mathf.Approximately(m.GetFloat("_Glossiness"),.42f),"Standard metal and smoothness readback",sh.name);
        }finally{Destroy(m);}
        yield break;
    }

    IEnumerator Clip(){
        var t=Host("starstorm.madevil.meclipboard").GetType();
        var copy=t.GetMethod("CopyContainerClone",All);
        var src=new Copy();
        src.MaterialVectorPropertyList.Add(new Copy.MaterialVectorProperty("ST",new Vector4(1,2,3,4)));
        var bytes=new byte[]{1,2,3,4};
        src.MaterialCubemapPropertyList.Add(new Copy.MaterialCubemapProperty("Cube",bytes));
        src.ProjectorPropertyList.Add(new Copy.ProjectorProperty(default,.37f));
        var cc=(Copy)copy.Invoke(null,new object[]{src});
        bytes[0]=9;
        src.ClearAll();
        Check(cc.MaterialVectorPropertyList.Single().Value.w==4 && cc.MaterialCubemapPropertyList.Single().Data[0]==1 && Mathf.Approximately(cc.ProjectorPropertyList.Single().Value,.37f),"ME5 snapshot independent");
        var monitor=(BepInEx.Configuration.ConfigEntry<bool>)t.GetProperty("ConfMonitor",All).GetValue(null);
        var was=monitor.Value;
        var list=(IList)t.GetField("_listCopyContainer",All).GetValue(null);
        var n=list.Count;
        var field=typeof(MaterialEditorAPI.MaterialEditorPluginBase).GetField("CopyData",All);
        var prior=field.GetValue(null);
        var m=new Material(Shader.Find("Standard"));
        try{
            monitor.Value=true;
            field.SetValue(null,src);
            src.MaterialVectorPropertyList.Add(new Copy.MaterialVectorProperty("ST",new Vector4(5,6,7,8)));
            t.GetNestedType("Hooks",All).GetMethod("MaterialEditor_MaterialCopyEdits_Postfix",All).Invoke(null,new object[]{m});
            Check(list.Count==n+1&&((Copy)ReadField(list[n],"Data")).MaterialVectorPropertyList.Single().Value.x==5,"ME5 vector-only copy creates entry");
        }finally{
            while(list.Count>n)list.RemoveAt(n);
            field.SetValue(null,prior);
            monitor.Value=was;
            Destroy(m);
        }
        yield break;
    }
    IEnumerator Meina(){
        var cha=actor.charInfo;
        var resolver=Asm("com.bepis.bepinex.sideloader").GetType("Sideloader.AutoResolver.UniversalAutoResolver",true);
        var resolve=resolver.GetMethod("TryGetResolutionInfo",All,null,new[]{typeof(int),typeof(ChaListDefine.CategoryNo),typeof(string)},null);
        var info=resolve.Invoke(null,new object[]{1,ChaListDefine.CategoryNo.co_top,"meinabox.clothes.highzip01"});
        Require(info!=null,"Meina hoodie slot");
        int id=(int)ReadField(info,"LocalSlot");
        var old=cha.nowCoordinate.clothes.parts[0].id;
        var parts=cha.nowCoordinate.clothes.subPartsId.ToArray();
        try{
            cha.ChangeClothesTopNoAsync(id,0,0,0,true,true);
            yield return Settle(30);
            var obj=cha.objClothes[0];
            Check(obj && obj.activeInHierarchy&&cha.nowCoordinate.clothes.parts[0].id==id,"Meina hoodie loaded");
            var a=Asm("meinabox.meinastitch");
            var count=obj.GetComponentsInChildren<SkinnedMeshRenderer>(true).Count(r=>r.sharedMesh&&r.sharedMesh.blendShapeCount>0);
            var owner=(IDictionary)a.GetType("MeinaStitch.Descriptor").GetField("Owners",All).GetValue(null);
            Check(count>0 && owner.Count>0,"Meina hoodie descriptors and shapes",new{count,descriptors=owner.Count});
        }finally{cha.ChangeClothesTopNoAsync(old,parts[0],parts[1],parts[2],true,true);}
        yield return Settle(12);
        Check(cha.nowCoordinate.clothes.parts[0].id==old && parts.SequenceEqual(cha.nowCoordinate.clothes.subPartsId),"Original top restored");
    }
}
