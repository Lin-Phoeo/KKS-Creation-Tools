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
    OCIChar actor,other;
    IEnumerator Run(){
        yield return RunStage("startup",Prepare());
        if(errors.Count==0){
            if(Use12("shaders")){
            yield return RunStage("077",Shader12("Gen/learnFaceShader","_MainTex","_LightMap"));
            yield return RunStage("094",Shader12("xukmi/SkinPlus","_MainTex","_NormalMap"));
            yield return RunStage("155",Shader12("Az/Debug","_MainTex","_LineWidth"));
            yield return RunStage("283",Liquid12());}
            yield return RunStage("actor",Spawn12());
            if(actor!=null&&other!=null){
                if(Use12("055"))yield return RunStage("055",Fangs12());
                if(Use12("224"))yield return RunStage("224",Check224());
                if(Use12("238"))yield return RunStage("238",Check238());
                if(Use12("244"))yield return RunStage("244",Check244());
                if(Use12("331"))yield return RunStage("331",Link12());
                if(Use12("190"))yield return RunStage("190",View12());
                if(Use12("zh"))foreach(var pair in new[]{Tuple.Create("331","jotorola.kkpecaninelink"),Tuple.Create("190","starstorm.viewpointswitching"),Tuple.Create("224","bucky.kk.perspectivex"),Tuple.Create("244","bucky.kk.perceptiveheightx")}){
                    var cfg=Chainloader.PluginInfos[pair.Item2].Instance.Config;
                    var count=cfg.Keys.Count(key=>!cfg[key].Description.Tags.Any(t=>t!=null && Equals(t.GetType().GetField("Browsable",All)?.GetValue(t),false)));
                    yield return RunStage(pair.Item1+"-zh",CheckChineseUi(pair.Item2,count));
                }
            }
        }
        yield return RunStage("native exit",NativeExit());Finish();
    }
    IEnumerator Spawn12(){
        var card=Path.Combine(Paths.GameRootPath,"DefaultData/chara/female/純真無垢.png");
        actor=AddObjectFemale.Add(card);yield return Settle(40);
        other=AddObjectFemale.Add(card);other.guideObject.changeAmount.pos=new Vector3(.4f,0,.7f);
        Studio.Studio.Instance.treeNodeCtrl.SelectSingle(actor.treeNodeObject,false,true);yield return Settle(60);
    }
    Material Make12(string name){
        Check(ME.LoadedShaders.TryGetValue(name,out var e)&&e.Shader&&e.Shader.isSupported,"Material Editor shader supported",name);
        return new Material(e.Shader);
    }
    IEnumerator Shader12(string name,string slot,string second){
        var m=Make12(name);var tex=new Texture2D(4,4);
        try{Check(m.HasProperty(slot)&&m.HasProperty(second),"Expected shader properties",new{slot,second});m.SetTexture(slot,tex);Check(m.GetTexture(slot)==tex,"Main texture bound");
            if(second=="_LineWidth"){m.SetFloat(second,.3f);Check(Mathf.Approximately(m.GetFloat(second),.3f),"Line width readback");}
            else{m.SetTexture(second,tex);Check(m.GetTexture(second)==tex,"Secondary texture bound");}}
        finally{Destroy(m);Destroy(tex);}yield break;
    }
    IEnumerator Liquid12(){
        var m=Make12("RSkoi/LiquidShader");var go=GameObject.CreatePrimitive(PrimitiveType.Cylinder);var rend=go.GetComponent<Renderer>();rend.sharedMaterial=m;
        try{var p=Chainloader.PluginInfos["RSkoi.LiquidShaderWobblePlugin"].Instance;var t=p.GetType().Assembly.GetTypes().Single(x=>x.Name=="LiquidShaderWobbleEffect");var effect=go.AddComponent(t);t.GetProperty("Recovery").SetValue(effect,8f,null);yield return Settle(8);
            Check(m.HasProperty("_Fill")&&m.HasProperty("_RotationX"),"Liquid fill and wobble shader properties");
            var mat=rend.material;mat.SetFloat("_Fill",.42f);Check(Mathf.Approximately(mat.GetFloat("_Fill"),.42f),"Liquid fill readback");
            go.transform.position+=Vector3.right*.3f;float peak=0;for(int i=0;i<20;i++){yield return null;peak=Mathf.Max(peak,Mathf.Abs(mat.GetFloat("_RotationX")));}
            Check(peak>.001f,"Movement produces wobble",peak);yield return new WaitForSeconds(1);Check(Mathf.Abs(mat.GetFloat("_RotationX"))<peak*.2f,"Wobble decays at rest");
        }finally{if(rend.sharedMaterial!=m)Destroy(rend.sharedMaterial);Destroy(go);Destroy(m);}
    }
    IEnumerator Fangs12(){
        var p=Chainloader.PluginInfos["org.njaecha.plugins.editfangs"].Instance;var t=p.GetType().Assembly.GetTypes().Single(x=>x.Name=="EditFangsController");var comp=actor.charInfo.GetComponent(t);var renderer=actor.charInfo.objHead.GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault(x=>x.name=="cf_O_canine");Require(comp && renderer && renderer.sharedMesh.vertexCount==42,"Compatible 42-vertex canine required");
        var original=renderer.sharedMesh;
        var data=ReadField(comp,"fangData");var fs=new[]{"scaleL","spacingL","scaleR","spacingR"}.Select(k=>data.GetType().GetProperty(k,All)).ToArray();var values=fs.Select(f=>(float)f.GetValue(data)).ToArray();
        var adjust=t.GetMethod("adjustFang",All,null,new[]{typeof(float),typeof(float),typeof(float),typeof(float),typeof(bool)},null);
        var copy=Instantiate(original);renderer.sharedMesh=copy;
        try{adjust.Invoke(comp,new object[]{values[0]+.2f,values[1],values[2],values[3],false});Check(!copy.vertices.SequenceEqual(original.vertices),"Canine mesh deformed using installed callback");}
        finally{for(int i=0;i<fs.Length;i++)fs[i].SetValue(data,values[i]);renderer.sharedMesh=original;Destroy(copy);}yield break;
    }
}
