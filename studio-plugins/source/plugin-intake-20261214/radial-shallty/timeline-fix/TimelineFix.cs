using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Security.Cryptography;
using BepInEx;
using BepInEx.Bootstrap;
using HarmonyLib;
using UnityEngine;
using Vectrosity;

[BepInPlugin(Id, "时间轴分组与快捷菜单中文修正", "1.0.0")]
[BepInProcess("CharaStudio.exe")]
[BepInDependency("com.shallty.shalltyutils")]
public sealed class TimelineFix : BaseUnityPlugin
{
    const string Id="local.kks.shallty.timeline.zh";
    const string Reviewed="14934acee0c165436056b95acefb1ceeb6b5f37100045b6adb125e5742fbb012";
    public static int HiddenLines { get; private set; }
    static readonly Dictionary<string,string> Labels = new Dictionary<string,string>(StringComparer.Ordinal) {
        {"Shallty Utils: Quick Menu","Shallty 工具 · 快捷菜单"},
        {"Shallty Utils: Keyframe Groups","Shallty 工具 · 关键帧分组"},
        {"Keyframes Groups","关键帧分组"},{"Open the Keyframes Groups UI.","打开关键帧分组窗口。"},
        {"Insert Keyframe: ","插入关键帧"},{"GuideObject: ","操作对象　"},{"KKPE Bone: ","KKPE 骨骼　"},
        {"All Transform","全部变换"},{"Position","位置"},{"Rotation","旋转"},{"Scale","缩放"},
        {"Add Keyframe Group","新建关键帧组"},{"Selected Keyframe Group: ","当前关键帧组"},
        {" (Nothing selected) ","（未选择）"},{"Color: ","颜色"},{"Search:","搜索"},
        {"Delete Group","删除分组"},{"Select","选择"},{"Add Select","追加选择"},{"Deselect","取消选择"},
        {"Add Keyframes","移入所选关键帧"},{"Remove Keyframes","移出所选关键帧"},{"Keyframe Group","关键帧组"}
    };
    void Awake()
    {
        var assembly=Chainloader.PluginInfos["com.shallty.shalltyutils"].Instance.GetType().Assembly;
        using(var file=File.OpenRead(assembly.Location)) using(var hash=SHA256.Create())
            if(BitConverter.ToString(hash.ComputeHash(file)).Replace("-","").ToLowerInvariant()!=Reviewed){Logger.LogWarning("时间轴工具已更新，跳过旧版补丁");return;}
        var harmony=new Harmony(Id);
        MethodInfo Find(string name,string method) => AccessTools.Method(assembly.GetType("ShalltyUtils."+name,true),method);
        try {
            foreach(var m in new[]{Find("PerformanceMode","GenerateKeyframesLines"),Find("KeyframesGroups","UpdateGroupKeyframesLines")})
                harmony.Patch(m,transpiler:new HarmonyMethod(typeof(TimelineFix),nameof(Attach)));
            foreach(var m in new[]{Find("ShalltyUtils","OnGUI"),Find("KeyframesGroups","Window"),Find("QuickMenu","Window")})
                harmony.Patch(m,transpiler:new HarmonyMethod(typeof(TimelineFix),nameof(Localize)));
        }
        catch { harmony.UnpatchSelf(); throw; }
    }
    static IEnumerable<CodeInstruction> Attach(IEnumerable<CodeInstruction> source)
    {
        var code=source.ToList();
        var setCanvas=AccessTools.Method(typeof(VectorLine),"SetCanvas",new[]{typeof(GameObject)});
        var setMask=AccessTools.Method(typeof(VectorLine),"SetMask",new[]{typeof(GameObject)});
        var i=code.FindIndex(x=>x.Calls(setCanvas));
        if(i<0 || code.Count(x=>x.Calls(setCanvas))!=1 || !code.Skip(i+1).Take(14).Any(x=>x.Calls(setMask)))
            throw new InvalidOperationException("Unexpected Timeline line attachment sequence");
        code[i].opcode=OpCodes.Call;
        code[i].operand=AccessTools.Method(typeof(TimelineFix),nameof(SetContent));
        return code;
    }
    static void SetContent(VectorLine line, GameObject content)
    {
        var canvas=content.GetComponent<Canvas>();
        // Inactive nested canvases lose their overlay parent. The following SetMask call parents the line directly.
        if(canvas && !content.activeInHierarchy && canvas.renderMode==RenderMode.WorldSpace) { HiddenLines++; return; }
        line.SetCanvas(content);
    }
    static IEnumerable<CodeInstruction> Localize(IEnumerable<CodeInstruction> source)
    {
        foreach(var op in source){
            if(op.opcode==OpCodes.Ldstr && Labels.TryGetValue((string)op.operand,out var text)) op.operand=text;
            yield return op;
        }
    }
}
