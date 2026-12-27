using System;
using System.Collections;
using System.Linq;
using UnityEngine;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
public sealed partial class BatchHarness {
    static bool Use12(string k){var list=Environment.GetEnvironmentVariable("KKS_BATCH_STAGES");return string.IsNullOrEmpty(list)||list.Split(',').Contains(k);}
    IEnumerator View12(){
        var p=Chainloader.PluginInfos["starstorm.viewpointswitching"].Instance;var t=p.GetType();
        foreach(var name in new[]{"KeyZoomIn","KeyZoomOut"}){
            var key=((ConfigEntry<KeyboardShortcut>)t.GetProperty(name,All).GetValue(null,null)).Value;
            Check(key.MainKey==(name=="KeyZoomIn"?KeyCode.KeypadPlus:KeyCode.KeypadMinus)&&key.Modifiers.SequenceEqual(new[]{KeyCode.LeftShift}),"Zoom shortcut separated from MoarCamz",key.ToString());
        }
        var rot=t.GetProperty("CameraRotate",All);var z=t.GetProperty("CameraZoom",All);var before=Studio.Studio.Instance.cameraCtrl.Export();float original=(float)z.GetValue(p,null);var start=(Vector3)rot.GetValue(p,null);
        try{
            foreach(var target in new[]{new Vector3(0,180,0),new Vector3(0,90,0),new Vector3(90,0,0)}){
                rot.SetValue(p,target,null);yield return new WaitForSecondsRealtime(.35f);yield return Settle(2);
                var actual=(Vector3)rot.GetValue(p,null);Check(Quaternion.Angle(Quaternion.Euler(actual),Quaternion.Euler(target))<.1f,"Studio view rotation",new{target,actual});
            }
            z.SetValue(p,original-.5f,null);yield return new WaitForSecondsRealtime(.35f);yield return Settle(2);
            Check(Mathf.Abs((float)z.GetValue(p,null)-original+.5f)<.005f,"Camera zoom changed");
        }finally{Studio.Studio.Instance.cameraCtrl.Import(before);}
        yield return Settle(3);Check(Mathf.Abs((float)z.GetValue(p,null)-original)<.005f && Quaternion.Angle(Quaternion.Euler(start),Quaternion.Euler((Vector3)rot.GetValue(p,null)))<.1f,"Original view restored");
    }
    IEnumerator Link12(){
        var t=Chainloader.PluginInfos["jotorola.kkpecaninelink"].Instance.GetType();var fix=Chainloader.PluginInfos["jotorola.editfangsheadfix"].Instance.GetType();
        var rs=actor.charInfo.objHead.GetComponentsInChildren<SkinnedMeshRenderer>(true);var tooth=rs.First(r=>r.name=="cf_O_tooth");var canine=rs.First(r=>r.name=="cf_O_canine");
        var tips=new int[2];fix.GetMethod("FindTips",All).Invoke(null,new object[]{canine.sharedMesh,tips});var verts=canine.sharedMesh.vertices;
        Check(verts.Length==42 && tips[0]>=0 && tips[0]<21 && tips[1]>=21 && tips[1]<42 && verts[tips[0]].y==verts.Take(21).Min(x=>x.y)&&verts[tips[1]].y==verts.Skip(21).Min(x=>x.y),"Left and right tip indices on native mesh",tips);
        var face=actor.charInfo.fbsCtrl;var links=(IDictionary)t.GetField("_links",All).GetValue(null);t.GetMethod("FaceBlendShapeLateUpdatePostfix",All).Invoke(null,new object[]{face});
        Require(links.Contains(face),"KKPE face has no link");var link=links[face];var map=(int[])ReadField(link,"ToothIndexByCanine");var source=ReadField(link,"ToothBlend");var dest=ReadField(link,"CanineBlend");
        Require(map!=null && source!=null && dest!=null,"Rendered tooth and canine blend targets required");
        int ci=Array.FindIndex(map,i=>i>=0);Require(ci>=0,"Missing tooth map");int ti=map[ci];
        var s=(IDictionary)ReadField(source,"_dirtyBlends");var d=(IDictionary)ReadField(dest,"_dirtyBlends");Require(s.Count==0&&d.Count==0,"Disposable blend state must be clean");
        var set=source.GetType().GetMethod("SetBlendShapeWeight",All,null,new[]{typeof(int),typeof(float),typeof(bool)},null);var tw=tooth.GetBlendShapeWeight(ti);var cw=canine.GetBlendShapeWeight(ci);
        void Tick()=>t.GetMethod("FaceBlendShapeLateUpdatePostfix",All).Invoke(null,new object[]{face});
        try{
            set.Invoke(source,new object[]{ti,37f,false});tooth.SetBlendShapeWeight(ti,37f);Tick();Check(s.Count>0 && Mathf.Abs(canine.GetBlendShapeWeight(ci)-37f)<.01f,"KKPE tooth override mirrors canine",new{ti,ci});
            set.Invoke(dest,new object[]{ci,63f,false});canine.SetBlendShapeWeight(ci,63f);Tick();Check(d.Count>0 && Mathf.Abs(canine.GetBlendShapeWeight(ci)-63f)<.01f,"Explicit canine override preserved");
        }finally{s.Clear();d.Clear();Tick();tooth.SetBlendShapeWeight(ti,tw);canine.SetBlendShapeWeight(ci,cw);}
        Check(!(bool)ReadField(link,"Mirroring") && s.Count==0 && d.Count==0,"Mirroring ended and temporary overrides cleared");yield break;
    }
}
