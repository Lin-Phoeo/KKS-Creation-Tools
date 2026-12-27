using System;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using BepInEx;
using BepInEx.Bootstrap;
using HarmonyLib;
using UnityEngine;

[BepInPlugin(Id, "Studio 退出清理兼容", "1.0.0")]
[BepInProcess("CharaStudio.exe")]
[BepInDependency(Kls, BepInDependency.DependencyFlags.SoftDependency)]
[BepInDependency(Me, BepInDependency.DependencyFlags.SoftDependency)]
public sealed class ExitGuard : BaseUnityPlugin
{
    const string Id = "local.kks.studioexitguard";
    const string Kls = "buggsy.quill.koikatsusunshine.lightingsuite";
    const string Me = "com.deathweasel.bepinex.materialeditor";
    static bool quitting;
    static BepInEx.Logging.ManualLogSource log;
    readonly Harmony hooks = new Harmony(Id);
    void Awake()
    {
        log = Logger;
        Install(Kls, "5ad109be818b63c6797d8abbe8392ce7c9abc1cbc69f21cd22e7ea61fc0baa5a", "Buggsy.Quill.KoiGILab.HslreSupplementalGBufferBridge", "Dispose", nameof(CameraCleanup));
        Install(Me, "9e72d250ca262df8a3c3aa93922113e3cdc0103ca1b22ee6cf9c44b04981278b", "KK_Plugins.MaterialEditor.StudioColorPalette", "Close", nameof(PaletteCleanup));
    }
    void Install(string guid,string hash,string type,string method,string prefix)
    {
        if (!Chainloader.PluginInfos.TryGetValue(guid,out var plugin) || !plugin.Instance) return;
        var asm=plugin.Instance.GetType().Assembly;
        using(var file=File.OpenRead(asm.Location)) using(var sha=SHA256.Create())
            if(BitConverter.ToString(sha.ComputeHash(file)).Replace("-","").ToLowerInvariant()!=hash){Logger.LogWarning("版本已变化，跳过退出处理 "+guid);return;}
        hooks.Patch(AccessTools.Method(asm.GetType(type,true),method),prefix:new HarmonyMethod(typeof(ExitGuard),prefix));
        Logger.LogInfo("Installed "+prefix);
    }
    void OnApplicationQuit(){quitting=true;}
    void OnDestroy(){if(!quitting)hooks.UnpatchSelf();}
    static void CameraCleanup(ref Camera ____camera,ref GameObject ____cameraObject)
    {
        if (!quitting) return;
        bool deadCamera=!ReferenceEquals(____camera,null) && !____camera;
        bool deadObject=!ReferenceEquals(____cameraObject,null) && !____cameraObject;
        if(deadCamera)____camera=null;
        if(deadObject)____cameraObject=null;
        if(deadCamera||deadObject)log.LogInfo("Disposed camera references cleared: camera="+deadCamera+" object="+deadObject);
    }
    static bool PaletteCleanup(ref int ____slot, ref string ____materialName, ref string ____title, ref Action<Color> ____onChanged, ref bool ____useAlpha)
    {
        if (!quitting) return true;
        if (Singleton<Studio.Studio>.IsInstance() && Studio.Studio.Instance && Studio.Studio.Instance.colorPalette) return true;
        ____slot=-1; ____materialName=null; ____title=null; ____onChanged=null; ____useAlpha=false;
        log.LogInfo("Released palette callback after Studio palette teardown");
        return false;
    }
}
