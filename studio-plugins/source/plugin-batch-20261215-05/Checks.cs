using System;
using System.IO;
using System.Linq;
using System.Collections;
using Studio;
using BepInEx;
using UnityEngine;
public sealed partial class BatchHarness {
    OCIChar actor;
    bool Use(string n){
        var v=Environment.GetEnvironmentVariable("KKS_BATCH_STAGES");
        return string.IsNullOrEmpty(v)||v.Split(',').Contains(n);
    }
    OCIChar AddTemp()=>AddObjectFemale.Add(Path.Combine(Paths.GameRootPath,"DefaultData/chara/female/純真無垢.png"));
    IEnumerator Run(){
        yield return RunStage("startup",Prepare());
        if(errors.Count==0){
            yield return RunStage("actor",AddActor());
            if(actor!=null){
                if(Use("125"))yield return RunStage("125",CheckAxis125());
                if(Use("179"))yield return RunStage("179",Check179());
                if(Use("247"))yield return RunStage("247",Check247());
                if(Use("129"))yield return RunStage("129",Check129());
                if(Use("154"))yield return RunStage("154",Check154());
                if(Use("010"))yield return RunStage("010",Check010());
                if(Use("251"))yield return RunStage("251",Check251());
                if(Use("160"))yield return RunStage("160",CheckGravity160());
                if(Use("274"))yield return RunStage("274",Check274());
                if(Use("126"))yield return RunStage("126",Galatea());
            }
        }
        yield return RunStage("native exit",NativeExit());
        Finish();
    }
    IEnumerator AddActor(){
        actor=AddTemp();
        yield return Settle(98);
        actor.treeNodeObject.textName="TEMP selected plugins QA";
        Check(actor.charInfo!=null,"Temporary character ready");
    }
    IEnumerator Galatea(){
        var other=AddTemp();
        yield return Settle(94);
        actor.animeSpeed=other.animeSpeed=0f;
        Studio.Studio.Instance.treeNodeCtrl.SelectSingle(actor.treeNodeObject,false,false);
        actor.ActiveKinematicMode(OICharInfo.KinematicMode.IK,false,false);
        actor.ActiveKinematicMode(OICharInfo.KinematicMode.FK,true,false);
        actor.ActiveFK(OIBoneInfo.BoneGroup.Body,true);
        yield return Settle(12);
        actor.treeNodeObject.textName="TEMP Galatea126 actor";
        other.treeNodeObject.textName="TEMP Galatea126 witness";
        yield return Galatea126.GalateaChecks.Run(actor,other,output);
        var path=Directory.GetFiles(Path.Combine(output,"runtime"),"result.json",SearchOption.AllDirectories).Single();
        var d=Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(path));
        Check((string)d["status"]=="pass","Galatea FK transition and restore",d["errors"]);
    }
}
