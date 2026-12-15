using System;
using System.IO;
using System.Collections;
using System.Linq;
using System.Reflection;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using Studio;
using UnityEngine;
using UnityEngine.UI;
using S=Studio.Studio;
public sealed partial class BatchHarness {
    static bool Use13(string id){var list=Environment.GetEnvironmentVariable("KKS_BATCH_STAGES");return string.IsNullOrEmpty(list)||list.Split(',').Contains(id);}
    IEnumerator Run(){
        yield return RunStage("startup",Prepare());
        if(errors.Count==0){
            if(Use13("286"))yield return RunStage("286",Check286());
            if(Use13("295"))yield return RunStage("295",Check295());
            if(Use13("153"))yield return RunStage("153",Export13());
            if(Use13("148"))yield return RunStage("148",Check148());
            if(Use13("157"))yield return RunStage("157",Check157());
            if(Use13("zh"))foreach(var pair in new[]{Tuple.Create("295","org.njaecha.plugins.VideoPlate"),Tuple.Create("286","org.njaecha.plugins.pictureinpicture"),Tuple.Create("148","com.dreamhana.KKS_WTFix"),Tuple.Create("257","RSkoi_ComponentUtil")}){
                var cfg=Chainloader.PluginInfos[pair.Item2].Instance.Config;
                int count=cfg.Keys.Count(key=>!cfg[key].Description.Tags.Any(t=>t!=null && Equals(t.GetType().GetField("Browsable",All)?.GetValue(t),false)));
                if(count>0)yield return RunStage(pair.Item1+"-zh",CheckChineseUi(pair.Item2,count));
            }
            if(Use13("287"))yield return RunStage("287",Recycle13());
            if(Use13("230"))yield return RunStage("230",Config13());
            if(Use13("229"))yield return RunStage("229",Editor13());
            if(Use13("257"))yield return RunStage("257",Util13());
        }
        yield return RunStage("native exit",NativeExit());Finish();
    }
    IEnumerator Export13(){
        var plugin=Chainloader.PluginInfos["Grey.MeshExporter.KKS"].Instance;var t=plugin.GetType();
        var key=((ConfigEntry<KeyboardShortcut>)t.GetField("_exportShortcut",All).GetValue(null)).Value;
        string ReadKey(string guid,string name)=>Chainloader.PluginInfos[guid].Instance.Config.First(x=>x.Key.Key==name).Value.BoxedValue.ToString();
        var previous=ReadKey("orange.spork.moarcamzplugin","Prev Set Camera");var zoom=ReadKey("starstorm.viewpointswitching","Zoom out");
        Check(key.MainKey==KeyCode.KeypadMinus && key.Modifiers.SequenceEqual(new[]{KeyCode.LeftControl}) && previous=="KeypadMinus"&&zoom=="KeypadMinus + LeftShift","Distinct exporter, camera and zoom keys",new{export=key.ToString(),previous,zoom});
        var toggle=t.GetMethod("ToggleUI",All);Require(!(bool)ReadField(plugin,"_showingExportUI"),"Expected closed export UI");
        yield return (IEnumerator)toggle.Invoke(plugin,null);yield return Settle(3);
        Check((bool)ReadField(plugin,"_showingExportUI")&&(bool)ReadField(plugin,"_dllFound"),"Exporter dialog opened and native FBX library found");
        yield return (IEnumerator)toggle.Invoke(plugin,null);Check(!(bool)ReadField(plugin,"_showingExportUI"),"Exporter closed");
        var obj=GameObject.CreatePrimitive(PrimitiveType.Cube);obj.name="KKS13_TestCube";
        try{var path=Path.Combine(output,"cube.fbx");Require(!File.Exists(path),"New FBX only");var fbx=t.Assembly.GetTypes().Single(x=>x.Name=="Fbx");
            var export=fbx.GetMethod("Export",All,null,new[]{typeof(string),typeof(bool),typeof(Transform[])},null);
            bool ok=(bool)export.Invoke(null,new object[]{path,true,new[]{obj.transform}});yield return Settle(3);
            var bytes=File.ReadAllBytes(path);var text=System.Text.Encoding.ASCII.GetString(bytes);
            Check(ok && bytes.Length>1024 && text.Contains("FBX") && text.Contains("Vertices") && text.Contains("PolygonVertexIndex"),"Cube FBX contains geometry and indices",new{ok,bytes.Length,sha=Sha(path)});
        }finally{Destroy(obj);}
    }
    IEnumerator Recycle13(){
        var target=Path.Combine(Paths.GameRootPath,"UserData","studio","scene","kks-check-"+Guid.NewGuid().ToString("N")+".png");
        var image=new Texture2D(8,8);image.SetPixels(Enumerable.Repeat(Color.cyan,64).ToArray());image.Apply();var bytes=image.EncodeToPNG();Destroy(image);
        using(var fs=new FileStream(target,FileMode.CreateNew,FileAccess.Write)){fs.Write(bytes,0,bytes.Length);}
        var sha=Sha(target);var name=Path.GetFileName(target);File.WriteAllText(Path.Combine(output,"recycle-name.txt"),name+"\n"+sha);
        var p=Chainloader.PluginInfos["marco.RemoveToRecycleBin"].Instance;
        p.GetType().GetMethod("FileDeleteHook",All).Invoke(null,new object[]{target});yield return Settle(2);
        Check(!File.Exists(target),"Generated PNG left scene directory via plugin",new{name,sha});
    }
    IEnumerator Config13(){
        var p=Chainloader.PluginInfos["com.bepis.bepinex.configurationmanager"].Instance;
        var opened=(bool)ReadField(p,"DisplayingWindow");var text=(string)ReadField(p,"SearchString");
        yield return CheckChineseUi("Grey.MeshExporter.KKS",8);
        Check((bool)ReadField(p,"DisplayingWindow")==opened && (string)ReadField(p,"SearchString")==text,"Configuration search and visibility restored");
    }
    IEnumerator Editor13(){
        var asm=AppDomain.CurrentDomain.GetAssemblies().First(a=>a.GetName().Name=="RuntimeUnityEditor.Core");var ct=asm.GetTypes().First(t=>t.Name=="RuntimeUnityEditorCore");var core=ct.GetProperty("Instance",All).GetValue(null,null);
        var features=((IEnumerable)ReadField(core,"InitializedFeatures")).Cast<object>().ToList();var tree=features.Single(f=>f.GetType().Name=="ObjectTreeViewer");var inspector=features.Single(f=>f.GetType().Name=="Inspector");var it=inspector.GetType();var show=ct.GetProperty("Show",All);bool prior=(bool)show.GetValue(core,null);var old=ReadField(tree,"SelectedTransform");var select=tree.GetType().GetMethod("SelectAndShowObject",All);var obj=new GameObject("TemporaryEditor13");object tab=null;
        try{show.SetValue(core,true,null);yield return Settle(3);select.Invoke(tree,new object[]{obj.transform});var entry=Activator.CreateInstance(asm.GetTypes().First(x=>x.Name=="InstanceStackEntry"),new object[]{obj.transform,obj.name});it.GetMethod("Push",All).Invoke(inspector,new object[]{entry,true});tab=it.GetMethod("GetCurrentTab",All).Invoke(inspector,null);yield return Settle(2);
            Check(ReferenceEquals(ReadField(tree,"SelectedTransform"),obj.transform)&&ReferenceEquals(it.GetMethod("GetInspectedObject",All).Invoke(inspector,null),obj.transform),"Object browser and inspector agree on temporary transform");}
        finally{if(tab!=null)it.GetMethod("RemoveTab",All).Invoke(inspector,new[]{tab});select.Invoke(tree,new[]{old});show.SetValue(core,prior,null);Destroy(obj);}
        yield return Settle(2);Check((bool)show.GetValue(core,null)==prior && !obj,"Editor visibility restored");
    }
    IEnumerator Util13(){
        var util=Chainloader.PluginInfos["RSkoi_ComponentUtil"].Instance;var t=util.GetType();var ui=t.Assembly.GetType("RSkoi_ComponentUtil.UI.ComponentUtilUI",true);object Get(Type type,string field)=>type.GetField(field,All).GetValue(null);
        var canvas=(Canvas)Get(ui,"_canvas");Require(canvas&&!canvas.enabled,"Idle ComponentUtil");var prefab=Studio.Info.Instance.dicLightLoadInfo.First(x=>x.Value.fileName=="p_stneo_Spotlight"&&x.Value.target==Studio.Info.LightLoadInfo.Target.All);var lamp=AddObjectLight.Load(new OILightInfo(prefab.Key,S.GetNewIndex()){range=8f,intensity=.6f,enable=true,shadow=false},null,null,true,-1);
        try{t.GetMethod("Entry",new[]{typeof(ObjectCtrlInfo)}).Invoke(util,new object[]{lamp});ui.GetMethod("ShowWindow",All).Invoke(null,null);yield return Settle(6);
            var rows=((IEnumerable)Get(ui,"ComponentListEntries")).Cast<object>();var row=rows.First(r=>ReferenceEquals(ReadField(r,"UiTarget"),lamp.light));var btn=(Button)ReadField(row,"SelfButton");Check(btn.isActiveAndEnabled&&canvas.enabled,"Inspector lists the temporary spotlight");btn.onClick.Invoke();yield return Settle(5);
            Check(ReferenceEquals(Get(t,"_selectedComponent"),lamp.light)&&((IDictionary)Get(ui,"_componentInspectorPropertyBuckets")).Count>0,"Spotlight properties populated");}
        finally{ui.GetMethod("HideWindow",All).Invoke(null,null);S.Instance.treeNodeCtrl.DeleteNode(lamp.treeNodeObject);}
        yield return Settle(3);Check(!canvas.enabled&&!S.Instance.dicObjectCtrl.ContainsValue(lamp),"Inspector closed and light removed");
    }
}
