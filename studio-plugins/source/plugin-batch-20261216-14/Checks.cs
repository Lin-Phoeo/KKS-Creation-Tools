using System;
using System.IO;
using System.Linq;
using System.Collections;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using Studio;
using UnityEngine;
using UnityEngine.UI;
using PC=Wave4.PhysicsControllers.PhysicsControllerChecks;
public sealed partial class BatchHarness {
    OCIChar actor,second;
    static bool Use14(string id){var s=Environment.GetEnvironmentVariable("KKS_BATCH_STAGES");return string.IsNullOrEmpty(s)||s.Split(',').Contains(id);}
    static BaseUnityPlugin Plugin14(string id)=>Chainloader.PluginInfos[id].Instance;
    IEnumerator Run(){
        yield return RunStage("startup",Prepare());
        if(errors.Count==0){
            if(Use14("keys"))yield return RunStage("keys",Keys14());
            if(Use14("232"))yield return RunStage("232",Rope14());
            if(Use14("182"))yield return RunStage("182",Audio14());
            if(Use14("091"))yield return RunStage("091",Check091());
            if(Use14("117"))yield return RunStage("117",Liquid15());
            if(Use14("zh"))foreach(var g in new[]{"local.kkworkshop.0a52b20541f5.gin-rope-this","com.fox.collidersound","com.snw.bepinex.breastphysicscontroller","kks.danmanual"}){
                var cfg=Plugin14(g).Config;int n=cfg.Keys.Count(key=>!cfg[key].Description.Tags.Any(t=>t!=null && Equals(t.GetType().GetField("Browsable",All)?.GetValue(t),false)));
                if(n>0)yield return RunStage(g+"-zh",CheckChineseUi(g,n));
            }
            if(new[]{"120","127","290","278","092"}.Any(Use14))yield return RunStage("actor",Spawn14(false));
            if(actor!=null){
                if(Use14("127"))yield return RunStage("127",Mune14());
                if(Use14("120"))yield return RunStage("120",PC.Run(actor,Check,report,"372f57d6bfba735867220d5f97509f59a5cf5cafeef6886936fc410423f97539","0ffbd9716e387fd7e6d77c5768f9330b316e6cc8c3eccbe1d3bc67b4da4db81b"));
                if(Use14("290"))yield return RunStage("290",Slider14());
                if(Use14("092"))yield return RunStage("092",Check092());
                if(Use14("278"))yield return RunStage("278",Weight14());
                yield return RunStage("release",Remove14());
            }
            if(Use14("012")||Use14("231"))yield return RunStage("actor2",Spawn14(true));
            if(second!=null){
                if(Use14("231"))yield return RunStage("231",Collider14());
                if(Use14("012"))yield return RunStage("012",Manual14());
            }
        }
        yield return RunStage("native exit",NativeExit());Finish();
    }
    IEnumerator Keys14(){
        foreach(var pair in new[]{new[]{"com.snw.bepinex.breastphysicscontroller","Show controller","P","LeftControl","LeftAlt"},new[]{"kks.danmanual","HideGizmoHotkey","F9","LeftControl"},new[]{"com.kkstudio.liquidfluid","Toggle UI","L","LeftControl","LeftShift"},new[]{"com.kkstudio.softflesh","Toggle UI","G","LeftControl","LeftShift"}}){
            var x=Plugin14(pair[0]).Config.Single(p=>p.Key.Key==pair[1]);var v=(KeyboardShortcut)x.Value.BoxedValue;
            Check(v.MainKey.ToString()==pair[2] && new HashSet<string>(v.Modifiers.Select(m=>m.ToString())).SetEquals(pair.Skip(3)),"Loaded non-overlapping binding",new {plugin=pair[0],key=v.ToString()});
        }yield break;
    }
    IEnumerator Spawn14(bool male){
        if(male){second=AddObjectMale.Add(Path.Combine(Paths.GameRootPath,"DefaultData/chara/male/ill_male_01.png"));}
        else{actor=AddObjectFemale.Add(Path.Combine(Paths.GameRootPath,"DefaultData/chara/female/純真無垢.png"));}
        yield return Settle(98);
        var item=male?second:actor;
        Require(item!=null && item.charInfo && Studio.Studio.Instance.dicObjectCtrl.ContainsValue(item),"Temporary actor unavailable");
        if(!male)Studio.Studio.Instance.treeNodeCtrl.SelectSingle(item.treeNodeObject,false,true);
        yield return Settle(12);
        item.treeNodeObject.textName=male?"TEMP 14 B":"TEMP 14 A";
        Check(item.charInfo.loadEnd && item.treeNodeObject.textName.StartsWith("TEMP "),"Actor initialized",new{item.charInfo.loadEnd,item.treeNodeObject.textName});
    }
    IEnumerator Remove14(){Studio.Studio.Instance.treeNodeCtrl.SelectSingle(null,false,true);yield return Settle(2);Studio.Studio.Instance.treeNodeCtrl.DeleteNode(actor.treeNodeObject);yield return Settle(10);Check(!Studio.Studio.Instance.dicObjectCtrl.ContainsValue(actor),"Temporary actor released");}
    IEnumerator Mune14(){PC.CheckMune(actor,Check,report);yield break;}
    IEnumerator Rope14(){
        var a=Plugin14("local.kkworkshop.0a52b20541f5.gin-rope-this").GetType().Assembly;var t=a.GetType("GINRope.Solver",true);var v=a.GetType("GINRope.V3",true);var settings=Activator.CreateInstance(a.GetType("GINRope.Settings",true));
        object V(double x)=>Activator.CreateInstance(v,new object[]{x,0d,0d});var grid=Array.CreateInstance(v,9);for(int i=0;i<9;i++)grid.SetValue(V(i/8d),i);
        var s=Activator.CreateInstance(t,new object[]{grid});var pts=(Array)ReadField(s,"P");var step=t.GetMethod("Step",All);var reset=t.GetMethod("Reset",All);
        for(int i=0;i<90;i++)step.Invoke(s,new object[]{1d/120,V(0),V(.85),settings});var y=(double)ReadField(pts.GetValue(4),"Y");Check(y<-.01 && Math.Abs((double)ReadField(pts.GetValue(8),"X")-.85)<.001,"Rope sags under gravity with fixed endpoints",y);
        reset.Invoke(s,new object[]{V(0),V(1),settings});Check(Math.Abs((double)ReadField(pts.GetValue(4),"Y"))<.001,"Rope reset returns to straight line");yield break;
    }
    IEnumerator Audio14(){
        var folder=Directory.CreateDirectory(Path.Combine(output,"distance-audio")).FullName;
        File.WriteAllText(Path.Combine(folder,"input.json"),Newtonsoft.Json.JsonConvert.SerializeObject(new {write_root=folder,ids=new[]{182}}));
        yield return ColliderSound182Checks.Run(folder);
        var result=Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(Directory.GetFiles(folder,"result.json",SearchOption.AllDirectories).Single()));
        Check((bool)result["exerciseCompleted"] && (bool)result["cleanupReadback"] && !result["cleanupErrors"].Any(),"Distance sound playback and cleanup",result["status"].ToString());
    }
    IEnumerator Slider14(){
        var p=Plugin14("Vaaskr.StudioBustAdjuster");var c=p.GetType().GetMethod("GetPushupController",All).Invoke(null,new object[]{actor});var data=ReadField(c,"BaseData");var slider=Resources.FindObjectsOfTypeAll<Slider>().Single(x=>x.name=="Slider    Size");
        float old=(float)ReadField(data,"Size");float target=old>.5f?.35f:.65f;
        try{slider.value=target;yield return Settle(3);Check(Mathf.Abs((float)ReadField(data,"Size")-target)<.0001f,"Slider updates active character parameter",target);}finally{slider.value=old;}
        yield return Settle(2);Check(Mathf.Abs((float)ReadField(data,"Size")-old)<.0001f,"Slider restored");
    }
    IEnumerator Weight14(){
        var t=Plugin14("com.rikkibalboa.bepinex.buttEditor").GetType().Assembly.GetTypes().Single(x=>x.Name=="ButtPhysicsEditorCharaController");var ctrl=actor.charInfo.GetComponent(t);var set=t.GetMethod("SetButtValue",All);var dict=(IDictionary)ReadField(ctrl,"SavedValues");var key=Enum.Parse(set.GetParameters()[0].ParameterType,"Weight");var old=dict[key];var bones=new[]{ChaInfo.DynamicBoneKind.HipL,ChaInfo.DynamicBoneKind.HipR}.Select(x=>actor.charInfo.getDynamicBoneBust(x)).ToArray();var gravity=bones.Select(x=>x.Gravity).ToArray();var grav0=bones.Select(x=>x.Patterns[0].Gravity).ToArray();
        try{set.Invoke(ctrl,new object[]{key,.04f});Check(bones.All(b=>Mathf.Abs(b.Patterns[0].Gravity.y+.0004f)<.00001f)&&Mathf.Approximately((float)dict[key],.04f),"Weight callback updates both dynamic bones",bones.Select(b=>b.Patterns[0].Gravity.y).ToArray());}
        finally{if(old==null)dict.Remove(key);else dict[key]=old;for(int i=0;i<2;i++){bones[i].Patterns[0].Gravity=grav0[i];bones[i].Gravity=gravity[i];}}
        Check(bones.Select(b=>b.Gravity).SequenceEqual(gravity),"Gravity restored");yield break;
    }
    Component C14()=>second.charInfo.GetComponentsInChildren<Component>(true).First(x=>x&&x.GetType().Name=="BetterPenetrationController");
    IEnumerator Collider14(){var c=C14();var t=c.GetType();var valid=(bool)ReadField(c,"danTargetsValid");
        report["targetNodes"]=second.charInfo.GetComponentsInChildren<Transform>(true).Where(x=>x.name=="k_f_dan_entry"||x.name=="k_f_dan_end").Select(x=>new {x.name,active=x.gameObject.activeInHierarchy}).ToArray();
        if(!valid){t.GetMethod("InitializeDanAgent",All).Invoke(c,null);yield return Settle(3);}
        Check((bool)ReadField(c,"danTargetsValid"),"Controller target registration",new{valid,entry=ReadField(c,"danEntryChild")!=null,end=ReadField(c,"danEndChild")!=null});foreach(var name in new[]{"DanColliderRadiusScale","DanColliderLengthScale"}){var p=t.GetProperty(name,All);float old=(float)p.GetValue(c,null);float next=old<1.01f?1.03f:.98f;try{p.SetValue(c,next,null);Check(Mathf.Approximately((float)p.GetValue(c,null),next),"Collider scaling callback",name);}finally{p.SetValue(c,old,null);}Check(Mathf.Approximately((float)p.GetValue(c,null),old),"Scale restored",name);}yield break;}
    IEnumerator Manual14(){var p=Plugin14("kks.danmanual");var t=p.GetType();var c=C14();Require((int)ReadField(c,"DanAutoTarget")==0,"Target must be idle");var state=t.GetMethod("GetState",All).Invoke(null,new object[]{second.charInfo});Require(state!=null && (bool)ReadField(state,"Valid") && !(bool)ReadField(state,"Manual"),"Neutral initialized state");var auto=t.GetField("CfgAutoColliders",All);var original=auto.GetValue(null);var arg=new[]{state};var initial=(float)ReadField(state,"CurrentLength");
        try{auto.SetValue(null,false);Check((bool)t.GetMethod("EnterManual",All).Invoke(null,arg),"Enter manual mode");state.GetType().GetField("LengthScale",All).SetValue(state,1.05f);t.GetMethod("ApplyManual",All).Invoke(null,arg);Check(initial>0 && Mathf.Approximately((float)ReadField(state,"CurrentLength"),initial*1.05f),"Length scale readback");}
        finally{try{state.GetType().GetMethod("ResetToDefault",All).Invoke(state,null);t.GetMethod("ExitManual",All).Invoke(null,arg);}finally{auto.SetValue(null,original);}}
        Check(!(bool)ReadField(state,"Manual")&&Mathf.Approximately((float)ReadField(state,"CurrentLength"),initial)&&(int)ReadField(c,"DanAutoTarget")==0&&Equals(auto.GetValue(null),original),"Manual mode and collider policy restored");yield break;
    }
    IEnumerator Liquid15(){var p=Plugin14("Clo.LiquidWobbleMPB");var t=p.GetType();var cfg=(ConfigEntry<float>)t.GetField("_cfgHFillAmount",All).GetValue(null);float old=cfg.Value;bool save=p.Config.SaveOnConfigSet;
        try{p.Config.SaveOnConfigSet=false;cfg.Value=old>.3f?.2f:.4f;Check(Mathf.Approximately((float)t.GetProperty("CfgHFillAmount",All).GetValue(null,null),cfg.Value)&&cfg.Value!=old,"Fill parameter changed",cfg.Value);}finally{cfg.Value=old;p.Config.SaveOnConfigSet=save;}
        Check(cfg.Value==old,"Fill restored");var m=MaterialEditorAPI.MaterialEditorPluginBase.LoadedShaders;var shader=m.TryGetValue("CloXray/Liquid",out var e)?e.Shader:Shader.Find("CloXray/Liquid");Require(shader&&shader.isSupported,"CloXray/Liquid shader unavailable");var mat=new Material(shader);var obj=GameObject.CreatePrimitive(PrimitiveType.Cylinder);obj.SetActive(false);
        try{var r=obj.GetComponent<Renderer>();r.sharedMaterial=mat;var attach=t.Assembly.GetTypes().Select(x=>x.GetMethod("AttachWobbleTo",All)).First(x=>x!=null);attach.Invoke(null,new object[]{obj});attach.Invoke(null,new object[]{obj});Check(obj.GetComponents<Component>().Count(x=>x.GetType().Name=="LiquidWobbleMPBEffect")==1,"Matching material registers exactly one wobble component");}finally{Destroy(obj);Destroy(mat);}yield break;
    }
}
