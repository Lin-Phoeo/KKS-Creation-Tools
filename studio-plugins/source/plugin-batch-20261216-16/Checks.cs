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
    IEnumerator Run(){
        yield return RunStage("startup",Prepare());
        if(errors.Count==0){
            yield return RunStage("actor",Spawn14(false));
            if(actor!=null){
                yield return RunStage("120",PC.Run(actor,Check,report,Sha(Chainloader.PluginInfos["com.snw.bepinex.breastphysicscontroller"].Instance.GetType().Assembly.Location),"0ffbd9716e387fd7e6d77c5768f9330b316e6cc8c3eccbe1d3bc67b4da4db81b"));
                yield return RunStage("release",Remove14());
            }
        }
        yield return RunStage("native exit",NativeExit());Finish();
    }
    IEnumerator Spawn14(bool male){
        if(male){second=AddObjectMale.Add(Path.Combine(Paths.GameRootPath,"DefaultData/chara/male/ill_male_01.png"));}
        else{actor=AddObjectFemale.Add(Path.Combine(Paths.GameRootPath,"DefaultData/chara/female/純真無垢.png"));}
        yield return Settle(280);
        var item=male?second:actor;
        Require(item!=null && item.charInfo && Studio.Studio.Instance.dicObjectCtrl.ContainsValue(item),"Temporary actor unavailable");
        if(!male)Studio.Studio.Instance.treeNodeCtrl.SelectSingle(item.treeNodeObject,false,true);
        yield return Settle(12);
        item.treeNodeObject.textName=male?"TEMP 14 B":"TEMP 14 A";
        Check(item.charInfo.loadEnd && item.treeNodeObject.textName.StartsWith("TEMP "),"Actor initialized",new{item.charInfo.loadEnd,item.treeNodeObject.textName});
    }
    IEnumerator Remove14(){Studio.Studio.Instance.treeNodeCtrl.SelectSingle(null,false,true);yield return Settle(2);Studio.Studio.Instance.treeNodeCtrl.DeleteNode(actor.treeNodeObject);yield return Settle(10);Check(!Studio.Studio.Instance.dicObjectCtrl.ContainsValue(actor),"Temporary actor released");}
}
