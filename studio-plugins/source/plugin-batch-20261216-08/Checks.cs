using System;
using System.IO;
using System.Reflection;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using BepInEx.Bootstrap;
using UnityEngine;
using Studio;
using S=Studio.Studio;
public sealed partial class BatchHarness {
    OCIChar actor;
    OCIItem itemA,itemB,itemC;
    static string Card=>Path.Combine(Paths.GameRootPath,"DefaultData/chara/female/純真無垢.png");
    static bool Use8(string id){var v=Environment.GetEnvironmentVariable("KKS_BATCH_STAGES");return string.IsNullOrEmpty(v)||v.Split(',').Contains(id);}
    static BaseUnityPlugin P8(string guid)=>Chainloader.PluginInfos[guid].Instance;
    static void Select8(OCIItem item){S.Instance.treeNodeCtrl.SelectSingle(item.treeNodeObject,false,true);GuideObjectManager.Instance.SetSelectSingle(item.guideObject);}
    IEnumerator Run(){
        yield return RunStage("startup",Prepare());
        if(errors.Count==0){
            yield return RunStage("actor",Spawn8());
            if(actor!=null){
                if(Use8("249zh"))yield return RunStage("249-zh",CheckChineseUi("KKS_QuickAccessBox",10));
                if(Use8("zh")){
                    foreach(var pair in new Dictionary<string,string>{{"249","KKS_QuickAccessBox"},{"183","org.fox.boxselect.kks"},{"180","org.fox.TOHYK"},{"263","keelhauled.draganddrop"},{"218","kky.aihs2.studiocharasort"},{"136","org.njaecha.plugins.objimport"},{"301","org.njaecha.plugins.resetrotationfix"},{"276","org.njaecha.plugins.fknodehider"},{"337","mikke.MoveControllerKOI"}})
                        yield return RunStage(pair.Key+"-zh",CheckChineseUi(pair.Value,pair.Key=="249"?10:P8(pair.Value).Config.Keys.Count));
                }
                if(Use8("249"))yield return RunStage("249",Check249());
                if(Use8("218"))yield return RunStage("218",Check218());
                if(Use8("183")||Use8("276"))yield return RunStage("fk",Activate8());
                if(Use8("183"))yield return RunStage("183",Box8());
                if(Use8("276"))yield return RunStage("276",Hide8());
                if(Use8("180"))yield return RunStage("180",Transform8());
                if(Use8("206"))yield return RunStage("206",Align8());
                if(Use8("337"))yield return RunStage("337",Move8());
                if(Use8("301"))yield return RunStage("301",Reset8());
                if(Use8("136"))yield return RunStage("136",Import8());
                if(Use8("263"))yield return RunStage("263",Drop8());
            }
        }
        yield return RunStage("native exit",NativeExit());Finish();
    }
    IEnumerator Spawn8(){
        actor=AddObjectFemale.Add(Card);yield return Settle(72);
        var a=(from g in Studio.Info.Instance.dicItemLoadInfo where g.Key==0 from c in g.Value from i in c.Value where i.Value.isScale orderby c.Key,i.Key select new{c=c.Key,i=i.Key}).First();
        itemA=AddObjectItem.Add(0,a.c,a.i);itemB=AddObjectItem.Add(0,a.c,a.i);itemC=AddObjectItem.Add(0,a.c,a.i);yield return Settle(18);
        Check(actor!=null && itemA!=null && itemB!=null && itemC!=null,"Temporary character and 3 native items");
    }
    IEnumerator Activate8(){
        S.Instance.treeNodeCtrl.SelectSingle(actor.treeNodeObject,false,true);
        actor.ActiveKinematicMode(OICharInfo.KinematicMode.IK,false,false);
        actor.ActiveKinematicMode(OICharInfo.KinematicMode.FK,true,false);
        actor.ActiveFK(OIBoneInfo.BoneGroup.Body,true);yield return Settle(18);
        Check(actor.listBones.Count(x=>x.active)>1,"Active character FK guides");
    }
    IEnumerator Box8(){
        var d=Codex.Wave4.BoxSelect183.BoxSelect183Checks.Run(new ObjectCtrlInfo[]{actor});
        Check(Equals(d["status"],"native_entry_pass"),"FK box selection, shrink, repeat, clear and restore",d);yield break;
    }
    IEnumerator Hide8(){
        var p=P8("org.njaecha.plugins.fknodehider");var toggle=p.GetType().GetMethod("SetBoneGroupVisibility",All);var line=p.GetType().GetMethod("ShouldDrawLine",All);
        var groups=new[]{1,3,5,9,17};var bones=actor.listBones.Where(b=>groups.Contains((int)b.boneGroup)&&b.active&&b.guideObject).Select(b=>b.guideObject).ToList();
        Require(bones.Count>0,"Active body bones");
        try{toggle.Invoke(p,new object[]{actor,false,groups});yield return Settle(3);Check(bones.All(b=>!b.visible)&&!(bool)line.Invoke(null,new object[]{actor,3}),"Hide FK body nodes and lines",bones.Count);}
        finally{toggle.Invoke(p,new object[]{actor,true,groups});}
        yield return Settle(3);Check(bones.All(b=>b.visible)&&(bool)line.Invoke(null,new object[]{actor,3}),"Restore body nodes and lines");
    }
    IEnumerator Transform8(){
        Select8(itemA);yield return Settle(6);var d=new Dictionary<string,object>();var other=itemB.guideObject.changeAmount.pos;
        yield return Wave4.Tohyk.TohykStudioChecks.Run(itemA,d);
        Check(Equals(d["status"],"pass")&&other==itemB.guideObject.changeAmount.pos,"TOHYK transform and native history on single item",d);
    }
    IEnumerator Align8(){
        var p=P8("com.kashiwagi.arui.alignedplacement");var field=p.GetType().GetField("m_linearPosX",All);var old=field.GetValue(p);
        var show=p.GetType().GetField("IsDialogVisible",All);show.SetValue(p,true);yield return Settle(8);
        ScreenCapture.CaptureScreenshot(Path.Combine(output,"206-panel.png"));yield return Settle(6);show.SetValue(p,false);
        var items=new[]{itemA,itemB,itemC};var tree=S.Instance.treeNodeCtrl;
        var start=items.Select(x=>x.guideObject.changeAmount.pos).ToArray();tree.SelectSingle(null,false,true);tree.selectNodes=items.Select(x=>x.treeNodeObject).ToArray();
        yield return Settle(5);var mgr=GuideObjectManager.Instance;Check(mgr.selectObjects.Length==3,"Three selected item guides",mgr.selectObjects.Length);
        try{
            field.SetValue(p,1.25f);p.GetType().GetMethod("ApplyLinearMove",All).Invoke(p,null);yield return Settle(3);
            var xs=items.Select(x=>x.guideObject.transformTarget.position.x).OrderBy(x=>x).ToArray();Check(Mathf.Approximately(xs[1]-xs[0],1.25f)&&Mathf.Approximately(xs[2]-xs[1],1.25f),"Apply 1.25 spacing",xs);
            UndoRedoManager.Instance.Undo();yield return Settle(3);Check(items.Select(x=>x.guideObject.changeAmount.pos).SequenceEqual(start),"Placement undo");
            UndoRedoManager.Instance.Redo();yield return Settle(3);Check(items.Select(x=>x.guideObject.transformTarget.position.x).OrderBy(x=>x).SequenceEqual(xs),"Placement redo");UndoRedoManager.Instance.Undo();
        }finally{field.SetValue(p,old);for(int j=0;j<3;j++)items[j].guideObject.changeAmount.pos=start[j];Select8(itemA);}
    }
    IEnumerator Move8(){
        Select8(itemA);yield return Settle(4);var t=P8("mikke.MoveControllerKOI").GetType().Assembly.GetType("MoveController.MoveObjectService",true);
        var a=itemA.guideObject.changeAmount;var pos=a.pos;var rot=a.rot;var b=itemB.guideObject.changeAmount;var bp=b.pos;var br=b.rot;var list=new List<ObjectCtrlInfo>{itemA};
        try{t.GetMethod("MoveObj",All).Invoke(null,new object[]{list,new Vector3(.5f,0,0)});yield return Settle(3);Check(a.pos.x>pos.x && Mathf.Approximately(a.pos.y,pos.y)&&b.pos==bp,"Move single item along world X",a.pos);
            t.GetMethod("RotateObj",All).Invoke(null,new object[]{list,new Vector3(0,15,0),false});yield return Settle(3);Check(Mathf.Abs(Mathf.DeltaAngle(rot.y,a.rot.y)-15)<.1f && b.rot==br,"Rotate by 15 degrees without changing neighbor",a.rot);
        }finally{a.pos=pos;a.rot=rot;}
        yield return Settle(3);Check(a.pos==pos&&a.rot==rot,"Restore item");
    }
    IEnumerator Import8(){Select8(itemA);yield return Settle(3);var d=new Dictionary<string,object>();report["obj"]=d;yield return CheckOneImport(false,d);Check(Equals(((Dictionary<string,object>)d["136"])["status"],"pass"),"OBJ and MTL imported and cleaned");}
    IEnumerator Drop8(){
        S.Instance.treeNodeCtrl.SelectSingle(null,false,true);GuideObjectManager.Instance.SetSelectSingle(null);yield return Settle(3);
        var p=P8("keelhauled.draganddrop");var m=p.GetType().GetMethod("OnFiles",All);var original=S.Instance.dicObjectCtrl.Values.ToArray();Require(S.Instance.treeNodeCtrl.selectNodes.Length==0,"No selection for drop");
        try{m.Invoke(p,new object[]{new List<string>{Card},Activator.CreateInstance(m.GetParameters()[1].ParameterType)});yield return Settle(55);
            var added=S.Instance.dicObjectCtrl.Values.Except(original).ToList();Check(added.Count==1 && added[0] is OCIChar && original.All(x=>S.Instance.dicObjectCtrl.Values.Contains(x)),"Drop handler added one character without replacement");}
        finally{foreach(var obj in S.Instance.dicObjectCtrl.Values.Except(original).ToList())S.Instance.treeNodeCtrl.DeleteNode(obj.treeNodeObject);}
        yield return Settle(5);Check(original.Length==S.Instance.dicObjectCtrl.Count,"Drop cleanup");
    }
    IEnumerator Reset8(){
        var pool=(from g in Studio.Info.Instance.dicItemLoadInfo from c in g.Value from i in c.Value where i.Value.bones!=null && i.Value.bones.Count>0 orderby g.Key,c.Key,i.Key select new {g=g.Key,c=c.Key,i=i.Key,i.Value.fileName}).Take(10).ToArray();
        report["fkSamples"]=pool;
        foreach(var a in pool){var obj=AddObjectItem.Add(a.g,a.c,a.i);if(obj==null)continue;
            try{yield return Settle(5);var guide=obj.listBones.Select(b=>b.guideObject).FirstOrDefault(x=>x&&Quaternion.Angle(Quaternion.identity,Quaternion.Euler(x.changeAmount.defRot))>1);
                if(!guide)continue;Select8(obj);var old=guide.changeAmount.defRot;guide.changeAmount.rot=old+Vector3.up*20;GuideObjectManager.Instance.SetSelectSingle(guide);
                var input=GuideObjectManager.Instance.guideInput;input.GetType().GetMethod("OnClickInitRot",All).Invoke(input,null);
                Check(Quaternion.Angle(Quaternion.Euler(old),Quaternion.Euler(guide.changeAmount.rot))<.1f,"Reset nonzero FK rotation to original",new {a,old,actual=guide.changeAmount.rot});yield break;
            }finally{S.Instance.treeNodeCtrl.DeleteNode(obj.treeNodeObject);}
        }
        Require(false,"No nonzero native FK default in item sample");
    }
}
