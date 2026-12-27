using System;
using System.IO;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx;
using BepInEx.Bootstrap;
using Microsoft.Scripting.Hosting;
using Studio;
using UnityEngine;
using UnityEngine.UI;
using T=Timeline.Timeline;
using S=Studio.Studio;
public sealed partial class BatchHarness {
    OCIChar actor;
    static bool Use9(string id){var v=Environment.GetEnvironmentVariable("KKS_BATCH_STAGES");return string.IsNullOrEmpty(v)||v.Split(',').Contains(id);}
    IEnumerator Run(){
        yield return RunStage("startup",Prepare());
        if(errors.Count==0){
            if(Use9("235zh"))yield return RunStage("235-zh",CheckChineseUi(AudioStudioVoiceGuid,8));
            if(Use9("121"))yield return RunStage("121",Engine9());
            if(Use9("118"))yield return RunStage("118",Director9());
            if(Use9("246")||Use9("262")||Use9("105")||Use9("235")||Use9("279"))yield return RunStage("actor",Spawn9());
            if(actor!=null){
                if(Use9("246"))yield return RunStage("246",Catalog9());
                if(Use9("262"))yield return RunStage("262",Loader9());
                if(Use9("105"))yield return RunStage("105",Check105());
                if(Use9("235"))yield return RunStage("235",Check235());
                if(Use9("279"))yield return RunStage("279",Check279());
            }
            if(Use9("zh"))foreach(var pair in new Dictionary<string,string>{{"243","clo.timelinebar"},{"246","com.kks.sandbox.animbrowser"},{"262","essuhauled.animationloader"},{"105",AudioHermesGuid},{"235",AudioStudioVoiceGuid}})
                yield return RunStage(pair.Key+"-zh",CheckChineseUi(pair.Value,pair.Key=="235"?8:AudioPlugin(pair.Value).Config.Keys.Count));
            if(Use9("243")||Use9("095")){
                yield return RunStage("scene",Load9());
                if(Use9("243"))yield return RunStage("243",Bar9());
                if(Use9("095"))yield return RunStage("095",Player9());
            }
        }
        yield return RunStage("native exit",NativeExit());Finish();
    }
    IEnumerator Spawn9(){actor=AddObjectFemale.Add(Path.Combine(Paths.GameRootPath,"DefaultData/chara/female/純真無垢.png"));yield return Settle(75);S.Instance.treeNodeCtrl.SelectSingle(actor.treeNodeObject,false,true);yield return Settle(8);Check(actor.charInfo.animBody,"Default temporary actor");}
    ScriptEngine engine9;
    ScriptScope Scope9(){
        if(engine9==null){var t=AppDomain.CurrentDomain.GetAssemblies().Select(a=>a.GetType("Unity.Console.Program",false)).First(x=>x!=null);engine9=(ScriptEngine)t.GetProperty("MainEngine",All).GetValue(null,null);}
        var scope=engine9.CreateScope();engine9.Execute("import vngameengine as vn\ngame=vn.vnge_game",scope);return scope;
    }
    IEnumerator Engine9(){
        var s=Scope9();engine9.Execute(@"assert game is not None
hits=[]
def end_timer(g): hits.append(1)
tid=game.set_timer(0.12,end_timer)
assert tid>=0",s);
        try{for(int j=0;j<160 && !engine9.Execute<bool>("len(hits)>0",s);j++)yield return null;
            Check(engine9.Execute<bool>("len(hits)==1 and game.timers[tid]<=0",s),"VNGE live timer fires once and releases slot",engine9.Execute<string>("str(vn.vnge_version)",s));
            engine9.Execute("tid=game.set_timer(2.0,end_timer)\nassert tid>=0\ngame.clear_timer(tid)",s);
            Check(engine9.Execute<bool>("game.timers[tid]<0 and game.timersFuncEnd[tid] is None and len(hits)==1",s),"VNGE timer cancellation");
        }finally{engine9.Execute("if game.timersFuncEnd[tid] is end_timer: game.clear_timer(tid)",s);}
    }
    IEnumerator Director9(){
        var s=Scope9();engine9.Execute(@"import mmddirector as md
d=md.MMDDirector(game)
d.totalFrame=90
d.setStartFrame(15)
d.setEndFrame(75)
d.gotoStartFrame()
a=d.curFrame
d.gotoNextFrame()
b=d.curFrame
d.gotoEndFrame()
c=d.curFrame
d.gotoPrevSecond()
e=d.curFrame
d.gotoFrame(110)
f=d.curFrame
d.gotoFrame(0)",s);
        Check(engine9.Execute<bool>("d.charaAnimePlugin.isDetected and (a,b,c,e,f,d.curFrame)==(15,16,75,45,90,0)",s),"Director native range, frame, second, limit and rewind",engine9.Execute<string>("str((a,b,c,e,f,d.curFrame))",s));yield break;
    }
    IEnumerator Catalog9(){
        var p=AudioPlugin("com.kks.sandbox.animbrowser");var asm=p.GetType().Assembly;var w=p.GetComponents<Component>().First(x=>x.GetType().Name=="AnimBrowserWindow");var cat=AudioMember(w,"_catalog");
        AudioCall(cat.GetType(),cat,"EnsureBuilt");var entries=(IDictionary)AudioMember(cat,"_itemsByRef");Check(entries.Count>0,"Browser catalog built",entries.Count);
        var service=asm.GetTypes().First(t=>t.Name=="AnimPlaybackService");float old=actor.animeSpeed;
        try{AudioCall(service,null,"SetSpeed",new OCIChar[]{actor},.65f);yield return Settle(3);Check(Mathf.Abs(actor.animeSpeed-.65f)<.001f,"Playback speed applied to selection",actor.animeSpeed);
            AudioCall(service,null,"SetSpeed",new OCIChar[]{actor},-1f);Check(Mathf.Abs(actor.animeSpeed-.65f)<.001f,"Invalid speed ignored");}
        finally{AudioCall(service,null,"SetSpeed",new OCIChar[]{actor},old);}
        Check(Mathf.Abs(actor.animeSpeed-old)<.001f,"Playback speed restored");
    }
    IEnumerator Loader9(){
        var info=Studio.Info.Instance;var groups=info.dicAGroupCategory.Where(x=>x.Value.name.StartsWith("AL ")).ToList();
        var entries=(from g in groups where info.dicAnimeLoadInfo.ContainsKey(g.Key) from c in info.dicAnimeLoadInfo[g.Key] where g.Value.dicCategory.ContainsKey(c.Key) from i in c.Value where !string.IsNullOrEmpty(i.Value.bundlePath)&&!string.IsNullOrEmpty(i.Value.clip) select new {gid=g.Key,cat=c.Key,no=i.Key}).ToArray();
        Check(groups.Count>0 && entries.Length>0,"Animation Loader Studio groups and clip bindings",new {groups=groups.Count,entries=entries.Length});
        var p=AudioPlugin("com.kks.sandbox.animbrowser");var w=p.GetComponents<Component>().First(x=>x.GetType().Name=="AnimBrowserWindow");var cat=AudioMember(w,"_catalog");var method=cat.GetType().GetMethod("TryGetItem",All);var typ=method.GetParameters()[0].ParameterType;
        int found=0;foreach(var e in entries.Take(5)){var key=Activator.CreateInstance(typ,All,null,new object[]{e.gid,e.cat,e.no},null);if(method.Invoke(cat,new[]{key})!=null)found++;}
        Check(found>0,"Loader entries resolved by browser",found);yield break;
    }
    IEnumerator Load9(){
        Check(Sha(savedScene)==sceneHash,"Camera fixture hash");yield return S.Instance.LoadSceneCoroutine(savedScene);yield return Settle(65);T.Stop();yield return Settle(3);
        Check(T.GetAllInterpolables(false).Any(x=>x.id=="cameraFOV" && x.keyframes.Count>=2),"Camera track present",T.duration);
    }
    IEnumerator Bar9(){
        var p=AudioPlugin("clo.timelinebar");AudioCall(p.GetType(),p,"Rescan");var slider=(Slider)AudioMember(p,"_seek");var label=(Text)AudioMember(p,"_timeText");var t=T.GetAllInterpolables(false).First(x=>x.id=="cameraFOV");var old=t.enabled;
        Check(slider && slider.gameObject.activeInHierarchy,"Transport visible for populated timeline");
        try{slider.value=.25f;yield return Settle(4);Check(Mathf.Abs(T.playbackTime-T.duration*.25f)<.02f && label.text.Length>0,"Seek by slider and refresh label",new {T.playbackTime,label.text,T.duration});
            AudioCall(p.GetType(),p,"ToggleCameraTracks");Check(t.enabled!=old,"Camera tracks toggled");AudioCall(p.GetType(),p,"ToggleCameraTracks");Check(t.enabled==old,"Camera tracks restored");}
        finally{t.enabled=old;T.Stop();}
    }
    IEnumerator Player9(){
        var s=Scope9();engine9.Execute(@"import sceneplayer as sp
from extplugins import ExtTimeline
player=sp.ScenePlayer.__new__(sp.ScenePlayer)
player.timeline=ExtTimeline()
assert player.timeline.isDetected
player.tlStop()
player.tlPlay()",s);
        try{yield return Settle(7);Check(T.isPlaying && T.playbackTime>0,"ScenePlayer starts actual Timeline",T.playbackTime);
            engine9.Execute("player.tlStop()",s);yield return Settle(2);Check(!T.isPlaying && T.playbackTime<.001f,"ScenePlayer stop rewinds");
            engine9.Execute("player.tlTime=1.0",s);Check(Mathf.Abs(T.playbackTime-1)<.01f,"ScenePlayer seek second",T.playbackTime);}
        finally{T.Stop();}
    }
}
