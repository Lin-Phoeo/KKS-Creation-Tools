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
        if(errors.Count==0){yield return RunStage("actor",AddActor());if(actor!=null)yield return RunStage("dual",Second());}
        yield return RunStage("native exit",NativeExit());Finish();
    }
    IEnumerator AddActor(){
        actor=AddTemp();
        yield return Settle(98);
        actor.treeNodeObject.textName="TEMP selected plugins QA";
        Check(actor.charInfo!=null,"Temporary character ready");
    }
    IEnumerator Second(){
        var other=AddTemp();
        yield return Settle(94);
        actor.animeSpeed=other.animeSpeed=0f;
        Studio.Studio.Instance.treeNodeCtrl.SelectSingle(actor.treeNodeObject,false,false);
        actor.ActiveKinematicMode(OICharInfo.KinematicMode.IK,false,false);
        actor.ActiveKinematicMode(OICharInfo.KinematicMode.FK,true,false);
        actor.ActiveFK(OIBoneInfo.BoneGroup.Body,true);
        yield return Settle(12);
        Check(other.charInfo.loadEnd && actor.charInfo.loadEnd && Studio.Studio.Instance.dicObjectCtrl.Count==2,"Both temporary actors ready");
        Check(Studio.Studio.Instance.colorPalette!=null,"Studio palette alive");
        yield return Settle(30);
    }
}
