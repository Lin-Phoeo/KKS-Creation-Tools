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
using T=Timeline.Timeline;

public sealed partial class BatchHarness {
    void LogCheck(string name,bool pass,string detail){
        checks.Add(new {stage,name,pass,data=detail});
        if(!pass) errors.Add(new {stage,error=name+" "+detail});
    }
    static bool Use(string names){
        string arg=Environment.GetEnvironmentVariable("KKS_BATCH_STAGES");
        return string.IsNullOrEmpty(arg)||names.Split('+').Any(s=>arg.Split(',').Contains(s));
    }
    IEnumerator Run(){
        yield return RunStage("startup",Prepare());
        if(errors.Count==0){
            if(Use("133"))yield return RunStage("133",CheckMap133());
            if(Use("166+168+227+123+158+137+144+219+025")){
                yield return RunStage("room",Room());
                if(Use("166+168"))yield return RunStage("166+168",ReflectChecks.Run(LogCheck));
                if(Use("227+123"))yield return RunStage("227+123",CaptureVideo());
                if(Use("158+144"))yield return RunStage("158+144",LensChecks.Run(LogCheck));
                if(Use("137"))yield return RunStage("137",PresetChecks.Run(LogCheck));
                if(Use("219"))yield return RunStage("219",GraphicsTest());
                if(Use("025"))yield return RunStage("025",Sky());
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
    IEnumerator GraphicsTest(){
        var cfg=Chainloader.PluginInfos["keelhauled.graphicssettings"].Instance.Config;
        var aa=cfg["Rendering","Anti-aliasing multiplier"];
        var count=cfg["Rendering","Pixel light count"];
        var orig=aa.BoxedValue;
        int start=(int)count.BoxedValue,oldQuality=QualitySettings.antiAliasing,oldLights=QualitySettings.pixelLightCount;
        bool auto=cfg.SaveOnConfigSet;
        try{
            cfg.SaveOnConfigSet=false;
            count.BoxedValue=start==4?5:4;
            aa.BoxedValue=Enum.Parse(orig.GetType(),orig.ToString()=="X2"?"X4":"X2");
            yield return Settle(3);
            LogCheck("#219 quality",QualitySettings.pixelLightCount==(int)count.BoxedValue && QualitySettings.antiAliasing==(orig.ToString()=="X2"?4:2),
              "lights="+QualitySettings.pixelLightCount+" AA="+QualitySettings.antiAliasing+" screen="+Screen.width+"x"+Screen.height);
        }finally{
            try{aa.BoxedValue=orig;count.BoxedValue=start;}finally{cfg.SaveOnConfigSet=auto;}
            if(QualitySettings.pixelLightCount!=oldLights)QualitySettings.pixelLightCount=oldLights;
            if(QualitySettings.antiAliasing!=oldQuality)QualitySettings.antiAliasing=oldQuality;
        }
        Check((int)count.BoxedValue==start&&Equals(aa.BoxedValue,orig),"#219 restore",new{oldLights,oldQuality});
    }
    IEnumerator Sky(){
        var items=Studio.Info.Instance.dicItemLoadInfo[119911][2];
        var pair=items.FirstOrDefault(k=>k.Value.name=="Cloudy Drinking");
        if(pair.Value==null)pair=items.First();
        var o=AddObjectItem.Add(119911,2,pair.Key);
        yield return Settle(5);
        var renderers=o.objectItem.GetComponentsInChildren<Renderer>(true);
        var mats=renderers.SelectMany(r=>r.sharedMaterials).Where(m=>m&&m.shader).ToArray();
        Check(mats.Any(m=>m.shader.isSupported&&!m.shader.name.Contains("Error")), "#025 existing Skybox2",new{pair.Key,pair.Value.name,items=items.Count,materials=mats.Select(m=>m.shader.name).ToArray()});
    }
    IEnumerator CaptureVideo(){
        var video=Chainloader.PluginInfos["com.joan6694.illusionplugins.videoexport"].Instance;
        var plugins=((IEnumerable)ReadField(video,"_screenshotPlugins")).Cast<object>().ToArray();
        var res=plugins.Single(x=>x.GetType().Name=="Builtin");
        var start=T.playbackTime;
        float to=start<.05f?.1f:0f;
        if(!T.isPlaying){
            try{T.Seek(to);yield return Settle(2);Check(Math.Abs(T.playbackTime-to)<.001f,"#123 Timeline seek",new {start,to,read=T.playbackTime});}
            finally{T.Seek(start);}
        }
        var take=res.GetType().GetMethod("CaptureTexture",All);
        try{
            res.GetType().GetMethod("OnStartRecording",All).Invoke(res,null);
            yield return new WaitForEndOfFrame();
            var t=take.Invoke(res,null) as Texture2D;
            try{
                var pixels=t.GetPixels32();
                int low=765,high=0;
                for(int i=0;i<pixels.Length;i+=71){var p=pixels[i];int level=p.r+p.g+p.b;low=Math.Min(low,level);high=Math.Max(high,level);}
                Check(t.width>0&&t.height>0&&high-low>30,"#123 VideoExport built-in capture",new{low,high,t.width,t.height});
                File.WriteAllBytes(Path.Combine(output,"videoexport-builtin.png"),t.EncodeToPNG());
            }finally{if(t)UnityEngine.Object.Destroy(t);}
        }finally{res.GetType().GetMethod("OnEndRecording",All).Invoke(res,null);}
        Check(Math.Abs(T.playbackTime-start)<.001f,"#123 timeline position restored");
    }
}
