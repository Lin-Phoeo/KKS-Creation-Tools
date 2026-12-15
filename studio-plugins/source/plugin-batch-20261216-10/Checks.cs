using System;
using System.IO;
using System.Linq;
using System.Collections;
using BepInEx;
using BepInEx.Bootstrap;
using Studio;
using UnityEngine;
public sealed partial class BatchHarness {
    OCIChar actor;
    IEnumerator Run(){
        yield return RunStage("startup",Prepare());
        if(errors.Count==0){
            yield return RunStage("actor",Spawn10());
            if(actor!=null){
                foreach(var k in new[]{134,221,142,245,260,277,242,254}){
                    if(!Use10("zh")&&!Use10(k+"zh"))continue;
                    var p=Plugin10(k);var count=p.Config.Keys.Count(key=>!p.Config[key].Description.Tags.Any(t=>t!=null && Equals(t.GetType().GetField("Browsable",All)?.GetValue(t),false)));
                    if(count>0)yield return RunStage(k+"-zh",CheckChineseUi(p.Info.Metadata.GUID,count));
                }
                if(Use10("134"))yield return RunStage("134",Attach10());
                if(Use10("142"))yield return RunStage("142",Logic10());
                if(Use10("245"))yield return RunStage("245",Bone10());
                if(Use10("254"))yield return RunStage("254",Inertia10());
                if(Use10("242"))yield return RunStage("242",Shape10());
                if(Use10("252-221"))yield return RunStage("252-221",Slots10());
                if(Use10("260"))yield return RunStage("260",Check260());
                if(Use10("277"))yield return RunStage("277",Check277());
            }
        }
        yield return RunStage("native exit",NativeExit());Finish();
    }
    IEnumerator Spawn10(){
        actor=AddObjectFemale.Add(Path.Combine(Paths.GameRootPath,"DefaultData/chara/female/純真無垢.png"));
        yield return Settle(85);Require(actor!=null,"Temporary actor");
        Studio.Studio.Instance.treeNodeCtrl.SelectSingle(actor.treeNodeObject,false,true);
    }
    int Sample10(){var cat=actor.charInfo.lstCtrl.GetCategoryInfo((ChaListDefine.CategoryNo)129);return cat.First(x=>x.Value.GetInfo(ChaListDefine.KeyType.MainData)=="light__point_char").Key;}
    IEnumerator Attach10(){
        var cha=actor.charInfo;var parts=cha.nowCoordinate.accessory.parts;
        int slot=Enumerable.Range(0,20).First(i=>parts[i].type==120 && !cha.objAccessory[i]);
        var original=parts[slot];bool visible=cha.fileStatus.showAccessory[slot];var id=Sample10();
        try{
            parts[slot]=new ChaFileAccessory.PartsInfo{type=129,id=id,parentKey="a_n_hand_L"};
            cha.ChangeAccessory(slot,129,id,"a_n_hand_L",true);yield return Settle(8);
            var node=cha.GetReferenceInfo(ChaReference.RefObjKey.a_n_hand_L).transform.parent;
            var path=node.name;while(node.parent && node.parent!=cha.transform){node=node.parent;path=node.name+"/"+path;}
            var r=Wave4Z19.A12Acceptance.Run(actor,slot,path);
            Check(r.Status=="pass","A12 reparent, follow and restore",r);
        }finally{cha.ChangeAccessory(slot,120,0,"",true);parts[slot]=original;cha.SetAccessoryState(slot,visible);}
    }
    IEnumerator Slots10(){
        var cha=actor.charInfo;var original=cha.nowCoordinate.accessory.parts;
        Require(original.Length==20,"Expected clean 20 slot actor");
        var ma=Chainloader.PluginInfos["com.joan6694.illusionplugins.moreaccessories"].Instance.GetType().Assembly;
        var sync=ma.GetTypes().Select(t=>t.GetMethod("ArraySync",All,null,new[]{typeof(ChaControl)},null)).First(m=>m!=null);
        var aa=Chainloader.PluginInfos["com.aktymel.advancedaccessoriesmenu"].Instance.GetType().Assembly;
        var show=aa.GetTypes().First(t=>t.Name=="StudioWindow").GetMethod("SetShown",All);
        int id=Sample10();cha.nowCoordinate.accessory.parts=original.Concat(new[]{new ChaFileAccessory.PartsInfo{type=129,id=id,parentKey="a_n_hand_L"}}).ToArray();
        try{
            sync.Invoke(null,new object[]{cha});Check(cha.objAccessory.Length==21 && cha.fileStatus.showAccessory.Length==21,"MoreAccessories synchronizes slot 21");
            cha.ChangeAccessory(20,129,id,"a_n_hand_L",true);yield return Settle(8);
            var obj=cha.objAccessory[20];Require(obj,"Equip accessory in slot 21");
            if(Use10("142"))yield return Logic10();
            show.Invoke(null,new object[]{actor,20,false});yield return Settle(2);Check(!obj.activeSelf && !cha.fileStatus.showAccessory[20],"Advanced menu hides expanded slot");
            show.Invoke(null,new object[]{actor,20,true});yield return Settle(2);Check(obj.activeSelf && cha.fileStatus.showAccessory[20],"Advanced menu restores expanded slot");
        }finally{try{if(cha.objAccessory.Length>20)cha.ChangeAccessory(20,120,0,"",true);}finally{cha.nowCoordinate.accessory.parts=original;sync.Invoke(null,new object[]{cha});}}
        Check(cha.objAccessory.Length==20 && cha.fileStatus.showAccessory.Length==20,"Expansion removed");
    }
}
