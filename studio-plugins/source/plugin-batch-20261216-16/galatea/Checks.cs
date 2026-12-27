using System;
using System.IO;
using System.Linq;
using System.Collections;
using Studio;
using BepInEx;
using UnityEngine;
public sealed partial class BatchHarness {
    OCIChar actor;
    OCIChar AddTemp()=>AddObjectFemale.Add(Path.Combine(Paths.GameRootPath,"DefaultData/chara/female/純真無垢.png"));
    IEnumerator Run(){
        yield return RunStage("startup",Prepare());
        if(errors.Count==0){yield return RunStage("actor",AddActor());if(actor!=null)yield return RunStage("126",Galatea());}
        yield return RunStage("native exit",NativeExit());Finish();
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
