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
            if(Use6("106"))yield return RunStage("106",Color6());
            if(Use6("006"))yield return RunStage("006",Vanity6());
            if(Use6("209"))yield return RunStage("209",Extra6());
            if(Use6("222"))yield return RunStage("222",Loader6());
            if(Use6("013"))yield return RunStage("013",Check013());
            if(Use6("zh") && Environment.GetEnvironmentVariable("KKS_BATCH_STAGES")!="")yield return RunStage("zh",CheckChineseUi("kks.halfdress",9));
            if(Use6("265"))yield return RunStage("265",Check265());
            if(Use6("261"))yield return RunStage("261",Check261());
            if(Use6("266"))yield return RunStage("266",Check266());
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
    IEnumerator Color6(){
        var a=Asm6("com.rikkibalboa.bepinex.studioPseudoMaker");
        var t=a.GetType("PseudoMaker.PseudoMakerCharaController",true);
        var ctrl=actor.charInfo.GetComponent(t);
        var get=t.GetMethod("GetClothingColor",All);
        var set=t.GetMethod("SetClothingColor",All);
        Func<Color> read=()=>(Color)get.Invoke(ctrl,new object[]{0,0,-1,false});
        Action<Color> write=c=>set.Invoke(ctrl,new object[]{0,0,c,-1,false});
        var old=read();
        var next=new Color(old.r>.5f?.16f:.84f,old.g,old.b,old.a);
        var wt=Asm6("com.freelancer604.wardrobe").GetType("Freelancer604.Wardrobe.WardrobeSession",true);
        var ws=New6(wt,actor.charInfo);
        try{
            write(next);
            yield return Settle(3);
            Check(read()==next,"PseudoMaker live clothing color");
            var w=(Color)wt.GetMethod("LiveTopColor",All).Invoke(ws,null);
            Check(w==next,"Wardrobe sees the same clothing color",new {w,next});
        }finally{write(old);}
        Check(read()==old,"Original clothing color restored");
    }
    IEnumerator Vanity6(){
        var cha=actor.charInfo;
        var a=Asm6("com.freelancer604.makeup");
        var session=New6(a.GetType("Freelancer604.MakeUp.MakeUpSession",true),cha,New6(a.GetType("Freelancer604.MakeUp.MakeUpSessionState",true)));
        var t=a.GetType("Freelancer604.MakeUp.Koi.KoiAppearanceAdapter",true);
        var adapter=New6(t);
        var set=t.GetMethod("SetFaceShape",All);
        float old=cha.fileFace.shapeValueFace[0],v=old>.5f?.48f:.52f;
        try{
            set.Invoke(adapter,new object[]{session,0,v});
            yield return Settle(3);
            Check(Mathf.Approximately(cha.fileFace.shapeValueFace[0],v),"Vanity face shape write");
        }finally{set.Invoke(adapter,new object[]{session,0,old});}
        Check(Mathf.Approximately(cha.fileFace.shapeValueFace[0],old),"Vanity face restored");
    }
    IEnumerator Extra6(){
        var a=Asm6("jotorola.pseudomakerextras");
        var t=a.GetType("PseudoMakerExtras.FangRows",true);
        var orig=actor.charInfo.fileFace.doubleTooth;
        var set=t.GetMethod("SetFang",All);
        Check(ReferenceEquals(a.GetType("PseudoMakerExtras.Plugin").GetMethod("SelectedCharacter",All).Invoke(null,null),actor.charInfo),"Extras character selection");
        try{
            set.Invoke(null,new object[]{!orig});
            Check(actor.charInfo.fileFace.doubleTooth!=orig,"Extras face row applied");
        }finally{set.Invoke(null,new object[]{orig});}
        Check(actor.charInfo.fileFace.doubleTooth==orig,"Extras original face restored");
        yield break;
    }
    IEnumerator Loader6(){
        var t=Asm6("com.aktymel.advancedloader").GetType("AdvancedLoader.AccessoryData",true);
        var prior=actor.charInfo.nowCoordinate.SaveBytes();
        var data=(IList)t.GetMethod("ReadCard",All).Invoke(null,new object[]{Card,(byte)1,null});
        Check(data!=null && data.Count>0 && prior.SequenceEqual(actor.charInfo.nowCoordinate.SaveBytes()),"Advanced Loader reads accessory slots without changing current coordinate",data?.Count);
        yield break;
    }
}
