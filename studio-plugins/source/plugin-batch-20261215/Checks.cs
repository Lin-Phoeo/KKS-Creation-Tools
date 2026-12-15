using System;
using System.IO;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using Newtonsoft.Json.Linq;
using Studio;
using UnityEngine;
using W=KlsWorkbench.WorkbenchApi;
using S=Studio.Studio;
public sealed partial class BatchHarness {
    const string KLS="buggsy.quill.koikatsusunshine.lightingsuite";
    void LogCheck(string name,bool pass,string detail){checks.Add(new {stage,name,pass,data=detail});if(!pass)errors.Add(new {stage,error=name+" "+detail});}
    static BaseUnityPlugin Plugin(string guid){return Chainloader.PluginInfos[guid].Instance;}
    static object Invoke(object o,string m,params object[] args){return o.GetType().GetMethod(m,All).Invoke(o,args);}
    static void Put(object o,string f,object value){o.GetType().GetField(f,All).SetValue(o,value);}
    IEnumerator Run(){
        yield return RunStage("startup",Prepare());
        if(errors.Count==0 && phase=="groups"){
            yield return RunStage("302 zh",Title302());
        }else if(errors.Count==0){
            yield return RunStage("scene",Room());
            yield return RunStage("220",Fps());
            yield return RunStage("171",EnvironmentLight());
            yield return RunStage("033",Materials());
            yield return RunStage("128",Mass());
            yield return RunStage("165",Solo());
            yield return RunStage("164",Bake());
            yield return RunStage("145",Normals());
            yield return RunStage("101+140+302",BatchPost.Run(LogCheck));
            yield return RunStage("zh",Chinese());
        }
        yield return RunStage("native exit",NativeExit()); Finish();
    }
    IEnumerator Title302(){
        string[] keys={"Save_PostProcessingEffects  0.1=保存后期处理效果 0.1","File name:=文件名：","Save=保存","Close=关闭"};
        var result=typeof(BatchPost).GetMethod("Chinese",All).Invoke(null,new object[]{"com.shallty.save_postprocessingeffects",keys});
        Check(result!=null,"302 title and controls",result.ToString());
        yield break;
    }
    IEnumerator Room(){
        Check(Sha(savedScene)==sceneHash,"scene copy verified");
        yield return S.Instance.LoadSceneCoroutine(savedScene);yield return Settle(92);
        var o=S.Instance.dicObjectCtrl.Values;
        Check(o.OfType<OCIChar>().Any()&&o.OfType<OCILight>().Any(),"room loaded",new{actors=o.OfType<OCIChar>().Count(),items=o.OfType<OCIItem>().Count(),lights=o.OfType<OCILight>().Count()});
    }
    IEnumerator Fps(){
        var p=Plugin("MarC0.FPSCounter");var cfg=p.Config;var save=cfg.SaveOnConfigSet;
        var on=(ConfigEntry<bool>)cfg["General","Enable"];var stats=(ConfigEntry<bool>)cfg["General","Enable monitoring plugins"];var before=on.Value;var monitor=stats.Value;
        var sample=new List<float>();
        try{
            cfg.SaveOnConfigSet=false;stats.Value=false;on.Value=true;
            yield return Settle(15);for(int j=0;j<36;j++){yield return null;sample.Add(Time.unscaledDeltaTime*1000);}
            string live=((string)ReadField(p,"_frameOutputText")??"").TrimEnd('\0',' ');
            sample.Sort();Check(live.Contains("FPS")&&live.Contains("内存"),"FPS and RAM",new{live,medianMs=sample[18],p95Ms=sample[34],frames=sample.Count});
        }finally{on.Value=before;stats.Value=monitor;cfg.SaveOnConfigSet=save;}
        yield return Settle(4);
    }
    static OCILight[] Lamps(){return S.Instance.dicObjectCtrl.Values.OfType<OCILight>().Where(o=>o.light&&o.light.isActiveAndEnabled&&o.light.cullingMask!=0).OrderByDescending(o=>o.light.type==LightType.Directional).ThenByDescending(o=>o.light.intensity).ToArray();}
    IEnumerator EnvironmentLight(){
        var editor=ReadField(Plugin(KLS),"_inspector");var env=ReadField(editor,"_environment");var initial=Invoke(env,"GetSettingsSnapshot");
        var changed=Invoke(initial,"Clone");var lighting=ReadField(changed,"Lighting");Put(lighting,"OverrideEnabled",true);Put(lighting,"Driver",Enum.Parse(ReadField(lighting,"Driver").GetType(),"ManualTrilight"));
        float value=Math.Abs(RenderSettings.ambientIntensity-.68f)<.03f?.79f:.68f;Put(lighting,"AmbientIntensity",value);
        try{var ok=Invoke(env,"ApplySettings",changed,"priority-room");yield return Settle(3);Check(Mathf.Abs(RenderSettings.ambientIntensity-value)<.002f,"KLS ambient",new{ok,actual=RenderSettings.ambientIntensity,expected=value});}
        finally{Invoke(env,"ApplySettings",initial,"priority-restore");}
        var lamp=Lamps().First();var light=lamp.light;var id=light.GetInstanceID();var ctl=ReadField(editor,"_controller");object[] read={id,null,null,null};
        Check((bool)Invoke(ctl,"TryRead",read),"KLS selected light",read[3]);var old=read[2];var proposal=Invoke(old,"Clone");float bias=Math.Abs(light.shadowBias-.001f)<.0002f?.002f:.001f;
        Put(proposal,"Shadows",LightShadows.Soft);Put(proposal,"ShadowBias",bias);
        try{object[] args={id,proposal,null};bool ok=(bool)Invoke(ctl,"TryApply",args);yield return Settle(2);Check(ok&&Mathf.Abs(light.shadowBias-bias)<.0001f,"KLS shadow adjustment",new{light.name,bias,light.shadowBias,light.shadows,note=args[2]});}
        finally{Invoke(ctl,"TryApply",id,old,null);}
        yield return Settle(2);Check(Mathf.Abs(light.shadowBias-(float)ReadField(old,"ShadowBias"))<.0001f,"KLS restored",new{light.shadowBias,light.shadowStrength,light.shadowCustomResolution});
    }
    IEnumerator Materials(){
        var found=S.Instance.dicObjectCtrl.Values.OfType<OCIChar>().Where(c=>c.charInfo).SelectMany(c=>c.charInfo.GetComponentsInChildren<Renderer>()).Where(r=>r.enabled).SelectMany(r=>r.sharedMaterials).Where(m=>m&&m.shader&&m.shader.name.StartsWith("Az/Standard")).ToArray();
        var skin=found.FirstOrDefault(m=>m.shader.name=="Az/StandardSkin" && m.HasProperty("_ShadowIntensity"));
        Check(skin&&found.All(m=>m.shader.isSupported),"KKS AZ active materials",new{materials=found.Length,shaders=found.GroupBy(m=>m.shader.name).ToDictionary(g=>g.Key,g=>g.Count()),shadow=skin?skin.GetFloat("_ShadowIntensity"):-1});yield break;
    }
    IEnumerator Mass(){
        var item=S.Instance.dicObjectCtrl.Values.OfType<OCIItem>().FirstOrDefault(x=>x.objectItem&&x.objectItem.GetComponentsInChildren<MeshRenderer>().Any(r=>r.enabled&&r.sharedMaterial));
        if(item==null)item=AddObjectItem.Add(2,15,94);
        S.Instance.treeNodeCtrl.SelectSingle(item.treeNodeObject,false);yield return Settle(3);
        yield return Batch128.Run(LogCheck);
    }
    IEnumerator Solo(){
        var ed=ReadField(Plugin(KLS),"_inspector");var lamps=Lamps();var cam=S.Instance.cameraCtrl.mainCmaera;int frames=0;var before=lamps.Select(x=>x.light.cullingMask).ToArray();
        Camera.CameraCallback obs=c=>{if(c==cam&&lamps.Length>1&&lamps[0].light.cullingMask==before[0]&&lamps.Skip(1).All(o=>o.light.cullingMask==0))frames++;};
        try{
            Check(W.OpenLights(),"Open light list");yield return Settle(9);
            int id=lamps[0].light.GetInstanceID();Check(W.SelectLight(id)&&W.ToggleSolo(),"Solo",new{lamps=lamps.Length,buttons=W.DrawnRows,ids=W.VisibleIds().Length});
            Camera.onPreCull+=obs;yield return Settle(6);Check(frames>0&&W.SoloActive,"main camera isolated",frames);
        }finally{Camera.onPreCull-=obs;W.StopSolo();Invoke(ed,"SetVisible",false);}
        yield return Settle(2);Check(!W.SoloActive&&lamps.Select(l=>l.light.cullingMask).SequenceEqual(before),"all masks restored");
    }
    static JObject BakeOp(string op,string scope="scene"){
        var args=new JObject{{"op",op},{"scope",scope},{"resolution",32},{"samples",1},{"lighting","indirect"},{"probes",false}};
        return JObject.FromObject(Invoke(Plugin("local.kks.studio.runtimebake"),"Execute",args));
    }
    IEnumerator Bake(){
        string scope="scene";JObject scan=null;try{scan=BakeOp("scan");}catch(Exception e){report["scan-limit"]=e.GetBaseException().Message;}
        if(scan==null||(int)scan["meshes"]==0||(int)scan["meshes"]>24){
            scope="selected";scan=null;
            foreach(var obj in S.Instance.dicObjectCtrl.Values.OfType<OCIItem>().ToArray()){
                S.Instance.treeNodeCtrl.SelectSingle(obj.treeNodeObject,false);yield return null;
                try{scan=BakeOp("scan",scope);}catch{continue;}
                if((int)scan["meshes"]>0&&(int)scan["meshes"]<=24)break;
            }
            if(scan==null||(int)scan["meshes"]==0||(int)scan["meshes"]>24){var obj=AddObjectItem.Add(2,15,94);S.Instance.treeNodeCtrl.SelectSingle(obj.treeNodeObject,false);yield return Settle(5);scan=BakeOp("scan",scope);}
        }
        Check((int)scan["meshes"]>0,"static lighting receivers",scan);
        var init=BakeOp("status");var state=BakeOp("bake",scope);var until=Time.realtimeSinceStartup+75;
        while((string)state["state"]=="running"&&Time.realtimeSinceStartup<until){yield return Settle(10);state=BakeOp("status");}
        if((string)state["state"]=="running")BakeOp("cancel");
        Check((string)state["state"]=="completed"&&(int)state["bound"]>0,"Cycles indirect applied",state);
        var reset=BakeOp("undo");Check((int)reset["bound"]==(int)init["bound"],"undo lightmaps",reset);
    }
    IEnumerator Normals(){
        var folder=Environment.GetEnvironmentVariable("KKS_PRIORITY_FIX");var d=Path.Combine(folder,"priority-"+pid);Directory.CreateDirectory(d);
        var asm=Assembly.LoadFrom(Path.Combine(folder,"build","ShaderFixer145Acceptance.dll"));
        yield return (IEnumerator)asm.GetType("ShaderFixer145Acceptance").GetMethod("Run").Invoke(null,new object[]{d});
        var r=JObject.Parse(File.ReadAllText(Path.Combine(d,"runtime-result.json")));report["fixer"]=r;Check(((string)r["status"]).StartsWith("pass"),"KKUTS normals",r["cases"]);
    }
    IEnumerator Chinese(){
        foreach(var x in new[]{new[]{KLS,"Ambient intensity=环境光强度"},new[]{"starstorm.massshadereditor","Accs: Yes=饰品：是"},new[]{"com.deathweasel.bepinex.materialeditor","ShadowIntensity:=阴影强度:"}}){
            try{var answer=typeof(BatchPost).GetMethod("Chinese",All).Invoke(null,new object[]{x[0],new string[]{x[1]}});LogCheck("zh "+x[0],true,answer.ToString());}
            catch(Exception ex){LogCheck("zh "+x[0],false,ex.GetBaseException().Message);}
        }yield break;
    }
}
