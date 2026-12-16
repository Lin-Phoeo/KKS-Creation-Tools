using System;
using System.IO;
using System.Linq;
using System.Collections;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Bootstrap;
using UnityEngine;
using Studio;
using KKAPI.Studio;
using Fuck_Your_UVs;
using Fuck_Your_UVs.Models;
using KoikatsuUVEditor;
using KoikatsuUVEditor.Runtime;
using Newtonsoft.Json;
using S=Studio.Studio;
public sealed partial class BatchHarness {
 const string GuidUV="com.fox.fuckyouruvs";
 IEnumerator Run(){
  yield return RunStage("startup",Prepare());
  if(errors.Count==0){
   if(phase=="both"){
    yield return RunStage("codecs",ImageChecks.Run(output,Check));
    yield return RunStage("zh",CheckChineseUi(GuidUV,1));
   }
   yield return RunStage("actors",Actors());
   if(S.Instance.dicObjectCtrl.Count==2)yield return RunStage("uv",UV());
  }
  yield return RunStage("native exit",NativeExit());Finish();
 }
 string meta=>savedScene+".json";
 IEnumerator Actors(){
  if(phase=="baseline"){
   Require(File.Exists(savedScene)&&Sha(savedScene)==sceneHash,"Scene identity");
   Check(S.Instance.LoadScene(savedScene),"Reopen saved copy");yield return Settle(200);
  }else{
   for(int i=0;i<2;i++){
    var cha=AddObjectFemale.Add(Path.Combine(Paths.GameRootPath,"DefaultData/chara/female/純真無垢.png"));
    yield return Settle(100);Require(cha.charInfo.loadEnd,"Actor ready");
    cha.guideObject.changeAmount.pos=new Vector3(i*0.6f,0,0);
   }
   yield return Settle(35);
  }
  Check(S.Instance.dicObjectCtrl.Values.OfType<OCIChar>().Count()==2,"Two temporary roles");
 }
 static string Digest(Vector2[] uv){using(var ms=new MemoryStream())using(var writer=new BinaryWriter(ms))using(var h=System.Security.Cryptography.SHA256.Create()){
  foreach(var v in uv){writer.Write(v.x);writer.Write(v.y);}writer.Flush();return BitConverter.ToString(h.ComputeHash(ms.ToArray())).Replace("-","");}}
 IEnumerator UV(){
  var studio=S.Instance;var actors=studio.dicObjectCtrl.Values.OfType<OCIChar>().OrderBy(o=>o.guideObject.changeAmount.pos.x).ToArray();
  Require(actors.Length==2 && actors[1].guideObject.changeAmount.pos.x-actors[0].guideObject.changeAmount.pos.x>0.5f,"Role separation");
  var plugin=Chainloader.PluginInfos[GuidUV].Instance;
  var ae=ReadField(plugin,"_window").GetType().GetField("_editorTabs",All).FieldType.Assembly;
  Check(Sha(ae.Location)=="ba3bdc0f1bd9e1170d598b0874973b0cc9244275a6754eda51caf8debbf8b44a","Bound Aemeath assembly",ae.FullName);
  var key=plugin.Config["Keyboard shortcuts","Toggle editor"].BoxedValue.ToString();Check(key=="F7","Configured shortcut",key);
  var cs=actors.Select(o=>o.GetChaControl().GetComponent<UVEditorController>()).ToArray();
  foreach(var c in cs)c.RefreshTargets();yield return Settle(5);
  var expected=phase=="baseline"?JsonConvert.DeserializeObject<string[]>(File.ReadAllText(meta)):null;
  if(expected==null){
   studio.treeNodeCtrl.SelectSingle(actors[1].treeNodeObject,false,true);
   plugin.GetType().GetField("_visible",All).SetValue(plugin,true);
   yield return Settle(40);
   var visible=(bool)plugin.GetType().GetField("_visible",All).GetValue(plugin);
   var controller=plugin.GetType().GetField("_activeController",All).GetValue(plugin);
   if(visible&&controller!=null){ScreenCapture.CaptureScreenshot(Path.Combine(output,"fyuv-window.png"));yield return Settle(2);}
   Check(visible&&controller!=null,"FYUV panel opened for selected copy");
   plugin.GetType().GetField("_visible",All).SetValue(plugin,false);
  }
  var options=cs[0].Targets.Where(t=>t.IsAlive && t.Kind.ToString()=="Character" && t.Slot==0 && t.CurrentMesh!=null && t.CurrentMesh.isReadable && t.GetUvsCopy().Length>0).ToList();
  report["targets"]=options.Select(t=>t.Renderer.name).ToArray();
  var a=options.Where(t=>expected!=null?t.StableKey==expected[0]:t.Renderer.name.ToLowerInvariant().Contains("body")).OrderByDescending(t=>t.GetUvsCopy().Length).First();
  var b=cs[1].Targets.Single(t=>t.StableKey==a.StableKey);var original=Digest(a.CurrentMesh.uv);var prev=Digest(b.CurrentMesh.uv);
  Check(a.Renderer!=b.Renderer && a.CurrentMesh.vertexCount>0,"Independent renderers",new{a.StableKey,a.CurrentMesh.vertexCount,original,prev});
  if(expected!=null){Check(original==expected[1] && prev==expected[2] && original!=prev && !cs[0].HasRecord(a) && cs[1].HasRecord(b),"Cold load retained only second UV edit");yield break;}
  Check(original==prev&&!cs[0].HasRecord(a)&&!cs[1].HasRecord(b),"Identical starting UVs");
  var edited=b.GetUvsCopy();for(int i=0;i<edited.Length;i++)edited[i].x+=0.00390625f;
  string target=Digest(edited);b.SetUvs(edited);cs[1].Commit(b);yield return Settle(15);
  Check(original!=target && Digest(a.CurrentMesh.uv)==original && Digest(b.CurrentMesh.uv)==target && !cs[0].HasRecord(a)&&cs[1].HasRecord(b),"Only second UV set changed",target);
  Require(!File.Exists(savedScene)&&!File.Exists(meta)&&studio.dicObjectCtrl.Count==2,"Save only new scene");
  foreach(var obj in studio.dicObjectCtrl.Values)obj.OnSavePreprocessing();studio.sceneInfo.cameraSaveData=studio.cameraCtrl.Export();
  Check(studio.sceneInfo.Save(savedScene)&&File.Exists(savedScene),"Save UV scene");
  File.WriteAllText(meta,JsonConvert.SerializeObject(new[]{a.StableKey,original,target}));report["savedHash"]=Sha(savedScene);
 }
}
