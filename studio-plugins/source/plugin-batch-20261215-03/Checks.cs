using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx;
using BepInEx.Bootstrap;
using UnityEngine;
using Studio;
using S=Studio.Studio;
using HarmonyLib;

public sealed partial class BatchHarness {
    void LogCheck(string name,bool pass,string detail){
        checks.Add(new {stage,name,pass,data=detail});
        if(!pass) errors.Add(new {stage,error=name+" "+detail});
    }
    IEnumerator Run(){
        yield return RunStage("startup",Prepare());
        if(errors.Count==0){
            yield return RunStage("room",Room());
            yield return RunStage("014",CheckModBoneGuard014());
            yield return RunStage("207",Cards());
        }
        yield return RunStage("native exit",NativeExit());
        Finish();
    }
    IEnumerator Room(){
        Check(Sha(savedScene)==sceneHash,"room copy identity");
        yield return S.Instance.LoadSceneCoroutine(savedScene);
        yield return Settle(92);
        var v=S.Instance.dicObjectCtrl.Values;
        Check(v.OfType<OCIChar>().Count()==2,"room actors",new{items=v.OfType<OCIItem>().Count(),lights=v.OfType<OCILight>().Count()});
    }

    static BaseUnityPlugin Host(string key)=>Chainloader.PluginInfos[key].Instance;
    static Assembly Asm(string key)=>Host(key).GetType().Assembly;
    IEnumerator CameraRecovery(){
        var tree=S.Instance.treeNodeCtrl;
        foreach(var actor in S.Instance.dicObjectCtrl.Values.OfType<OCIChar>()){
            tree.SelectSingle(actor.treeNodeObject,false,false);
            yield return Settle(2);
            Check(tree.selectNodes.Contains(actor.treeNodeObject),"Select actor");
        }
        tree.SelectSingle(null);
        var type=Asm("org.njaecha.plugins.blendshapeeditor").GetType("BlendShapeEditor.InputHelper",true);
        var helper=Activator.CreateInstance(type);
        type.GetMethod("Init").Invoke(helper,null);
        var list=(List<MonoBehaviour>)ReadField(helper,"_cameraScripts");
        var live=list.Where(x=>x!=null).Distinct().ToDictionary(x=>x,x=>x.enabled);
        Check(live.Count>0,"Studio camera controls detected",live.Count);
        list.Insert(0,null);
        try {
            type.GetMethod("SetCameraEnabled").Invoke(helper,new object[]{false});
            Check(live.Keys.All(x=>!x.enabled),"Camera suspended past stale entry");
            type.GetMethod("Cleanup").Invoke(helper,null);
            Check(live.Keys.All(x=>x.enabled),"Camera restored");
        } finally {foreach(var entry in live)if(entry.Key!=null)entry.Key.enabled=entry.Value;}
    }
    IEnumerator Optimizations(){
        var methods=Harmony.GetAllPatchedMethods().ToArray();
        foreach(string id in new[]{"Fix_StudioOptimizations","Fix_DynamicBones"}){
            var a=Asm(id);
            var found=methods.Where(m=>{
                var p=Harmony.GetPatchInfo(m);
                return p!=null && p.Prefixes.Concat(p.Postfixes).Concat(p.Transpilers).Any(x=>x.PatchMethod.Module.Assembly==a);
            }).Select(m=>m.DeclaringType.Name+"."+m.Name).ToArray();
            Check(found.Length>0,id+" active hooks",found);
        }
        int bones=S.Instance.dicObjectCtrl.Values.OfType<OCIChar>().Sum(x=>x.charInfo.GetComponentsInChildren<DynamicBone>(true).Length);
        Check(bones>0,"Dynamic bones in loaded scene",bones);
        yield break;
    }
    IEnumerator Swapper(){
        var hook=Asm("com.deathweasel.bepinex.shaderswapper").GetType("KK_Plugins.ShaderSwapper",true).GetMethod("SetFloatHook",All);
        Check(Harmony.GetPatchInfo(hook).Prefixes.Any(p=>p.owner=="jotorola.shaderswappernullfix"),"Null Fix attached");
        var api=AppDomain.CurrentDomain.GetAssemblies().Select(a=>a.GetType("MaterialEditorAPI.MaterialAPI",false)).First(t=>t!=null);
        var f=api.GetMethod("SetFloat",All,null,new[]{typeof(GameObject),typeof(string),typeof(string),typeof(float)},null);
        var result=f.Invoke(null,new object[]{null,"Batch3","TessMin",2f});
        Check(Equals(result,false),"Null TessMin rejected cleanly");
        yield break;
    }
    IEnumerator Rows(){
        yield return Settle(12);
        var owner=ReadField(Host("ziglo.StudioFixes"),"workspaceCheckboxColors");
        var rows=(IDictionary)ReadField(owner,"_rows");
        var kinds=new HashSet<string>();
        foreach(DictionaryEntry pair in rows){
            var original=(Sprite[])ReadField(pair.Value,"Original");
            var colored=(Sprite[])ReadField(pair.Value,"Colored");
            if(colored!=null && original!=null && colored.Length>0 && !colored.SequenceEqual(original) && ReferenceEquals(ReadField(pair.Key,"m_SpriteVisible"),colored))kinds.Add(ReadField(pair.Value,"Kind").ToString());
        }
        Check(kinds.Count>=2,"Workspace colored rows",new{count=rows.Count,kinds=kinds.ToArray()});
    }
    IEnumerator Folders(){
        var a=Asm("marco.FolderBrowser");
        var t=a.GetType("BrowserFolders.Studio.StudioFileHelper",true);
        var set=t.GetMethod("SetGetAllFilesOverride",All);
        var get=t.GetMethod("TryGetAllFilesOverride",All);
        var root=Path.Combine(Paths.GameRootPath,"UserData/chara/female");
        var sub=Directory.GetDirectories(root).FirstOrDefault()??Path.Combine(Paths.GameRootPath,"DefaultData/chara/female");
        var args=new object[]{root,"*.png",null};
        bool had=(bool)get.Invoke(null,args);
        var old=args[2];
        try {
            set.Invoke(null,new object[]{root,"*.png",sub});
            Check((bool)get.Invoke(null,args)&&string.Equals(Path.GetFullPath((string)args[2]).TrimEnd('\\','/'),Path.GetFullPath(sub).TrimEnd('\\','/'),StringComparison.OrdinalIgnoreCase),"Folder selection changes card listing");
        } finally {set.Invoke(null,new object[]{root,"*.png",old});}
        Check((bool)get.Invoke(null,args)==had && Equals(old,args[2]),"Folder restored");
        yield break;
    }
    IEnumerator Cards(){
        var host=Host("WolfLikesKKS.StudioCharaFilter");
        var index=((IDictionary)ReadField(host,"_indexes"))[1];
        var snap=index.GetType().GetMethod("Snapshot",All);
        var all=((IEnumerable)snap.Invoke(index,null)).Cast<object>().Where(c=>(bool)ReadField(c,"Ok")).ToArray();
        var t=host.GetType().Assembly.GetType("StudioCharaFilter.FilterState",true);
        var filter=Activator.CreateInstance(t,true);
        var view=host.GetType().Assembly.GetType("StudioCharaFilter.FilterWindow",true);
        var texts=view.GetFields(All).Where(f=>f.IsStatic && f.FieldType==typeof(GUIContent[]))
            .SelectMany(f=>(GUIContent[])f.GetValue(null)??new GUIContent[0]).Select(x=>x.text).ToArray();
        report["filterScopes"]=texts;
        var set=t.GetMethod("SetNameQuery",All);
        var match=t.GetMethod("Matches",All);
        Check(all.Length>0,"Loaded cards",all.Length);
        var key=Path.GetFileNameWithoutExtension((string)ReadField(all[0],"FilePath"));
        set.Invoke(filter,new object[]{key});
        int got=all.Count(c=>(bool)match.Invoke(filter,new[]{c}));
        set.Invoke(filter,new object[]{Guid.NewGuid().ToString("N")});
        int none=all.Count(c=>(bool)match.Invoke(filter,new[]{c}));
        set.Invoke(filter,new object[]{""});
        int cleared=all.Count(c=>(bool)match.Invoke(filter,new[]{c}));
        Check(got>0&&none==0&&cleared==all.Length,"Indexed filter and clear",new{got,none,cleared});
        yield break;
    }
    IEnumerator Panels(){
        var t=Asm("com.joan6694.kkplugins.kkpe").GetType("HSPE.PoseController",true);
        var a=S.Instance.dicObjectCtrl.Values.OfType<OCIChar>().First();
        var ctrl=a.charInfo.GetComponent(t)??a.charInfo.GetComponentInChildren(t,true);
        Require(ctrl!=null,"KKPE controller");
        object editor=null;
        for(var typ=ctrl.GetType();typ!=null&&editor==null;typ=typ.BaseType){
            var field=typ.GetFields(All).FirstOrDefault(f=>f.FieldType.Name=="BlendShapesEditor");
            if(field!=null)editor=field.GetValue(ctrl);
        }
        Require(editor!=null,"KKPE editor");
        var panel=(RectTransform)ReadField(editor,"_imguiBackground");
        Check(panel!=null && panel.childCount==0,"KKPE owned panel");
        S.Instance.treeNodeCtrl.DeleteNode(a.treeNodeObject);
        yield return Settle(15);
        Check(panel==null && S.Instance.dicObjectCtrl.Values.OfType<OCIChar>().Count()==1,"Only removed actor panel released");
    }
}
