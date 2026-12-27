using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx;
using BepInEx.Bootstrap;
using Studio;
using UnityEngine;
using S=Studio.Studio;
public sealed partial class BatchHarness {
    OCIChar actor;
    static string Card=>Path.Combine(Paths.GameRootPath,"DefaultData/chara/female/純真無垢.png");
    static Assembly Asm6(string guid)=>Chainloader.PluginInfos[guid].Instance.GetType().Assembly;
    static object New6(Type t,params object[] args)=>Activator.CreateInstance(t,All,null,args,null);
    static bool Use6(string id){
        var v=Environment.GetEnvironmentVariable("KKS_BATCH_STAGES");
        return string.IsNullOrEmpty(v)||v.Split(',').Contains(id);
    }
    IEnumerator Run(){
        yield return RunStage("startup",Prepare());
        if(errors.Count==0)yield return RunStage("actor",Spawn6());
        if(actor!=null){
            if(Use6("156"))yield return RunStage("156",Check156());
            if(Use6("298"))yield return RunStage("298",Check298());
            if(Use6("294"))yield return RunStage("294",Check294());
            if(Use6("060"))yield return RunStage("060",Check060());
            if(Use6("186"))yield return RunStage("186",Check186());
            if(Use6("289"))yield return RunStage("289",Check289());
            if(Use6("181"))yield return RunStage("181",Check181());
            if(Use6("063"))yield return RunStage("063",FxPack7());
            if(Use6("032"))yield return RunStage("032",Shader7("Az/MatcapRawCutout","_Cutoff"));
            if(Use6("031"))yield return RunStage("031",Shader7("Az/Fur","_FurLength"));
            if(Use6("zh")){
                yield return RunStage("060-zh",CheckChineseUi("com.rskoi.particleeditor",1));
                yield return RunStage("298-zh",CheckChineseUi(Shadow298,6));
                yield return RunStage("294-zh",CheckChineseUi(Rim294,10));
                yield return RunStage("289-zh",CheckChineseUi(Projector289,1));
                yield return RunStage("181-zh",CheckChineseUi("com.fox.compositor",9));
            }
        }
        yield return RunStage("native exit",NativeExit());
        Finish();
    }
    IEnumerator Spawn6(){
        actor=AddObjectFemale.Add(Card);
        yield return Settle(78);
        S.Instance.treeNodeCtrl.SelectSingle(actor.treeNodeObject,false,false);
        yield return Settle(18);
        Check(S.Instance.treeNodeCtrl.selectNodes.Contains(actor.treeNodeObject),"Active temporary actor");
    }
    IEnumerator Shader7(string name,string property){
        var map=MaterialEditorAPI.MaterialEditorPluginBase.LoadedShaders;
        Check(map.TryGetValue(name,out var entry) && entry.Shader && entry.Shader.isSupported,"Registered supported shader",name);
        var material=new Material(entry.Shader);
        try {
            Check(material.HasProperty(property),"Shader parameter exists",property);
            material.SetFloat(property,.37f);
            Check(Mathf.Approximately(material.GetFloat(property),.37f),"Shader parameter readback");
        } finally {Destroy(material);}
        yield break;
    }
    IEnumerator FxPack7(){
        var asset=(from g in Studio.Info.Instance.dicItemLoadInfo from c in g.Value from i in c.Value where i.Value.fileName=="ProjectorCircleAdd" && i.Value.bundlePath=="studio/xukmi/xukmifx.unity3d" select new {g=g.Key,c=c.Key,i=i.Key}).FirstOrDefault();
        Require(asset!=null,"FX projector registration");
        var item=AddObjectItem.Add(asset.g,asset.c,asset.i);
        Require(item!=null,"FX projector creation");
        try {
            yield return Settle(12);
            var r=item.objectItem.GetComponentsInChildren<MeshRenderer>(true).FirstOrDefault(x=>x.enabled && x.gameObject.activeInHierarchy && x.sharedMaterial && x.sharedMaterial.shader.name=="xukmi/Effects/ProjectorAdd");
            Check(r && r.sharedMaterial.shader.isSupported,"FX active projector mesh and supported ProjectorAdd shader");
            var m=r.material;
            Check(m.HasProperty("_Rotate"),"FX projector Rotate present",m.name);
            float old=m.GetFloat("_Rotate"),target=old<0?32f:-32f;
            try {m.SetFloat("_Rotate",target);Check(Mathf.Approximately(m.GetFloat("_Rotate"),target),"FX projector rotation readback",target);}
            finally {m.SetFloat("_Rotate",old);}
            Check(Mathf.Approximately(m.GetFloat("_Rotate"),old),"FX projector rotation restored",old);
        } finally {S.Instance.treeNodeCtrl.DeleteNode(item.treeNodeObject);}
    }
}
