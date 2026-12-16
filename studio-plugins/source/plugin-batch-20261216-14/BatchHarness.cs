using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using BepInEx;
using BepInEx.Bootstrap;
using Newtonsoft.Json;
using HarmonyLib;
using Studio;
using UnityEngine;
using UnityEngine.UI;
using StudioApp = Studio.Studio;

[BepInPlugin("local.kks.priority14.acceptance", "Studio Priority Batch 14", "1.0.0")]
[BepInProcess("CharaStudio.exe")]
public sealed partial class BatchHarness : BaseUnityPlugin
{
    readonly Dictionary<string, object> report = new Dictionary<string, object>();
    readonly List<object> checks = new List<object>(), errors = new List<object>();
    readonly List<object> runtimeErrors = new List<object>();
    readonly List<object> stageResults = new List<object>();
    string output, stage = "startup";
    int pid;
    bool finished, exitConfirmed, requestedTools;
    string phase, savedScene, sceneHash;
    static readonly BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    static readonly JsonSerializerSettings JsonSettings = new JsonSerializerSettings
    {
        ReferenceLoopHandling = ReferenceLoopHandling.Ignore,
        Converters = { new UnityValueConverter() }
    };
    sealed class UnityValueConverter : JsonConverter
    {
        public override bool CanConvert(Type type) => type.IsValueType && !type.IsEnum && type.Namespace == "UnityEngine";
        public override bool CanRead => false;
        public override object ReadJson(JsonReader reader, Type type, object existingValue, JsonSerializer serializer) => throw new NotSupportedException();
        public override void WriteJson(JsonWriter writer, object value, JsonSerializer serializer)
        {
            writer.WriteStartObject();
            foreach (var field in value.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                writer.WritePropertyName(field.Name);
                serializer.Serialize(writer, field.GetValue(value));
            }
            writer.WriteEndObject();
        }
    }

    void Awake()
    {
        output = Environment.GetEnvironmentVariable("KKS_PRIORITY14_DIR");
        if (string.IsNullOrWhiteSpace(output) || !File.Exists(Path.Combine(output, "request.json")) ||
            File.Exists(Path.Combine(output, "result.json"))) { enabled = false; return; }
        pid = System.Diagnostics.Process.GetCurrentProcess().Id;
        report["processId"] = pid;
        report["checks"] = checks;
        report["errors"] = errors;
        report["runtimeErrors"] = runtimeErrors;
        report["stageResults"] = stageResults;
        Application.logMessageReceivedThreaded += OnLog;
        Application.runInBackground = true;
        report["startedUtc"] = DateTime.UtcNow.ToString("o");
        WriteCheckpoint("armed");
        StartCoroutine(Run());
    }

    void OnLog(string text, string stack, LogType type)
    {
        if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
            lock (runtimeErrors) runtimeErrors.Add(new { stage, type = type.ToString(), text, stack });
    }

    void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    void Check(bool condition, string name, object data = null)
    {
        object safeData = null;
        if (data != null)
        {
            try { safeData = Newtonsoft.Json.Linq.JToken.FromObject(data, JsonSerializer.Create(JsonSettings)); }
            catch (Exception ex) { safeData = new { serializationError = ex.Message, value = data.ToString() }; }
        }
        checks.Add(new { stage, name, pass = condition, data = safeData });
        Require(condition, name);
    }
    static string Sha(string path)
    {
        using (var f = File.OpenRead(path)) using (var sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(f)).Replace("-", "").ToLowerInvariant();
    }
    static IEnumerator Settle(int frames) { for (int i = 0; i < frames; i++) yield return null; }
    void Fail(Exception ex) { errors.Add(new { stage, error = ex.ToString() }); Logger.LogError(stage + "\n" + ex); }
    IEnumerator Guard(IEnumerator flow)
    {
        var stack = new Stack<IEnumerator>();
        stack.Push(flow);
        try
        {
            while (stack.Count > 0)
            {
                var current = stack.Peek();
                bool more;
                try { more = current.MoveNext(); }
                catch (Exception ex) { Fail(ex); break; }
                if (!more) { (stack.Pop() as IDisposable)?.Dispose(); continue; }
                if (current.Current is IEnumerator nested) stack.Push(nested);
                else yield return current.Current;
            }
        }
        finally
        {
            while (stack.Count > 0)
                try { (stack.Pop() as IDisposable)?.Dispose(); }
                catch (Exception ex) { Fail(ex); }
        }
    }
    IEnumerator RunStage(string name, IEnumerator flow)
    {
        stage = name;
        int errorCount = errors.Count;
        int checkCount = checks.Count;
        int runtimeErrorCount;
        lock (runtimeErrors) runtimeErrorCount = runtimeErrors.Count;
        yield return Guard(flow);
        int runtimeErrorsAfter;
        lock (runtimeErrors) runtimeErrorsAfter = runtimeErrors.Count;
        stageResults.Add(new { name, status = errors.Count == errorCount && runtimeErrorsAfter == runtimeErrorCount ? "pass" : "fail",
            checks = checks.Count - checkCount, errors = errors.Count - errorCount,
            runtimeErrors = runtimeErrorsAfter - runtimeErrorCount });
        WriteCheckpoint(name);
    }
    void WriteCheckpoint(string completedStage)
    {
        object[] runtimeSnapshot;
        lock (runtimeErrors) runtimeSnapshot = runtimeErrors.ToArray();
        var snapshot = new Dictionary<string, object>(report)
        {
            ["stage"] = completedStage,
            ["checks"] = checks.ToArray(),
            ["errors"] = errors.ToArray(),
            ["runtimeErrors"] = runtimeSnapshot,
            ["stageResults"] = stageResults.ToArray()
        };
        File.WriteAllText(Path.Combine(output, "progress.json"),
            JsonConvert.SerializeObject(snapshot, Formatting.Indented, JsonSettings));
    }

    IEnumerator Prepare()
    {
        float end = Time.realtimeSinceStartup + 150;
        while (StudioApp.Instance == null || StudioApp.Instance.dicObjectCtrl == null ||
               StudioApp.Instance.treeNodeCtrl == null || StudioApp.Instance.systemButtonCtrl == null)
        {
            Require(Time.realtimeSinceStartup < end, "Studio initialization deadline");
            yield return null;
        }
        yield return Settle(90);
        var request = JsonConvert.DeserializeObject<Dictionary<string, string>>(
            File.ReadAllText(Path.Combine(output, "request.json")));
        requestedTools=request.ContainsKey("tools");
        phase=request["phase"];savedScene=request["scene"];sceneHash=request["sceneHash"];
        report["phase"]=phase;
        var identity=new Dictionary<string,string>{["harnessSha256"]=Sha(GetType().Assembly.Location),["catalogSha256"]=Sha(Path.Combine(Paths.PluginPath,"Codex.StudioConfigLocalization.json"))};
        foreach(var guid in request.Keys.Where(key=>!new[]{"phase","scene","sceneHash","tools","harnessSha256","catalogSha256"}.Contains(key)))
        {
            if(Chainloader.PluginInfos.TryGetValue(guid,out var info)) identity[guid]=Sha(info.Instance.GetType().Assembly.Location);
        }
        report["identity"]=identity;
        Check(identity.Count==request.Count-3-(requestedTools?1:0) && identity.All(pair=>request[pair.Key]==pair.Value),"Current process and installed DLLs",identity);
        Check(StudioApp.Instance.dicObjectCtrl.Count==0,"Blank Studio");
        Require(phase=="baseline"||phase=="both"||phase=="groups","Unexpected phase");
    }
    static object ReadField(object o,string name)
    {
        var t=o.GetType();var field=t.GetField(name,All);
        if(field!=null)return field.GetValue(o);
        return t.GetProperty(name,All).GetValue(o,null);
    }


    static string displayedName, displayedDescription;
    static int renderedFrames;
    static string renderedGuid;
    static readonly Dictionary<string,string> renderedText=new Dictionary<string,string>();
    static readonly Dictionary<string,string> keyedLabels = new Dictionary<string,string>();
    static void ObserveName(object __0)
    {
        if (Event.current == null || Event.current.type != EventType.Repaint) return;
        var info = ReadField(__0, "PluginInfo") as BepInPlugin;
        if (info == null || info.GUID != renderedGuid) return;
        displayedName = (string)ReadField(__0, "DispName");
        displayedDescription = (string)ReadField(__0, "Description");
        if(!string.IsNullOrEmpty(displayedName))renderedText[displayedName]=displayedDescription;
        if (__0.GetType().GetProperty("Entry",All)?.GetValue(__0,null) is BepInEx.Configuration.ConfigEntryBase cfg)
            keyedLabels[cfg.Definition.Section+"/"+cfg.Definition.Key]=displayedName;
        renderedFrames++;
    }

    IEnumerator CheckChineseUi(string guid, int count)
    {
        renderedGuid=guid;
        renderedFrames=0;renderedText.Clear();keyedLabels.Clear();displayedName=displayedDescription=null;
        var manager = Chainloader.PluginInfos["com.bepis.bepinex.configurationmanager"].Instance;
        var type = manager.GetType();
        var window = type.GetProperty("DisplayingWindow", All);
        var search = type.GetProperty("SearchString", All);
        var oldWindow = window.GetValue(manager, null);
        var oldSearch = search.GetValue(manager, null);
        var hook = new Harmony("local.kks.priority14.acceptance.display");
        var draw = type.GetMethod("DrawSettingName", All);
        var observer = new HarmonyMethod(typeof(BatchHarness).GetMethod(nameof(ObserveName), All)) {
            priority = Priority.Last, after = new [] { "codex.studio.configuration.chinese.display" }
        };
        var expanded = new Dictionary<object, bool>();
        try
        {
            hook.Patch(draw, prefix: observer);
            window.SetValue(manager, true, null);
            search.SetValue(manager, renderedGuid, null);
            yield return Settle(30);
            var groups = (IEnumerable)type.GetField("_filteredSetings", All).GetValue(manager);
            foreach (var group in groups)
            {
                if (((BepInPlugin)ReadField(group, "Info")).GUID != renderedGuid) continue;
                var collapsed = group.GetType().GetProperty("Collapsed", All);
                expanded[group] = (bool)collapsed.GetValue(group, null);
                collapsed.SetValue(group, false, null);
            }
            yield return Settle(27);
            ScreenCapture.CaptureScreenshot(Path.Combine(output, guid+"-F1.png"));
            yield return Settle(12);
            var expected = JsonConvert.DeserializeObject<List<Dictionary<string,string>>>(File.ReadAllText(Path.Combine(Paths.PluginPath,"Codex.StudioConfigLocalization.json"))).Where(r=>r["pluginGuid"]==guid).ToList();
            var config = Chainloader.PluginInfos[guid].Instance.Config;
            var registered = config.Keys.Where(k=>!config[k].Description.Tags.Any(t=>t!=null && Equals(t.GetType().GetField("Browsable",All)?.GetValue(t),false))).ToArray();
            var catalogLabels = expected.Where(r=>r["kind"]=="setting").ToList();
            var labels = catalogLabels.Where(r=>registered.Any(k=>k.Section==r["section"] && k.Key==r["settingKey"])).ToList();
            var missing = registered.Where(k=>!labels.Any(r=>k.Section==r["section"] && k.Key==r["settingKey"])).Select(k=>k.ToString()).ToArray();
            var unbound = catalogLabels.Except(labels).Select(r=>r["section"]+"/"+r["settingKey"]).ToArray();
            var ok = labels.All(r=>renderedText.ContainsKey(r["value"]) && expected.Where(d=>d["kind"]=="description" && d["section"]==r["section"] && d["settingKey"]==r["settingKey"]).All(d=>renderedText[r["value"]]==d["value"]));
            if (guid=="AniMorph.ABMX")ok=registered.All(k=>keyedLabels.TryGetValue(k.Section+"/"+k.Key,out var text)&&text!=null&&text.Any(ch=>ch>=0x4e00&&ch<=0x9fff));
            var observed = new { byKey=new Dictionary<string,string>(keyedLabels),labels=new Dictionary<string,string>(renderedText), renderedFrames, groups=expanded.Count,
                registered=registered.Length, missing, unbound };
            report[guid+".display"]=observed;
            Check(expanded.Count==1 && renderedFrames>0 && registered.Length==count && labels.Count==count && missing.Length==0 && ok, guid+" F1 localized settings", observed);
        }
        finally
        {
            hook.UnpatchSelf();
            foreach (var item in expanded)
                item.Key.GetType().GetProperty("Collapsed", All).SetValue(item.Key, item.Value, null);
            search.SetValue(manager, oldSearch, null);
            window.SetValue(manager, oldWindow, null);
        }
    }

    IEnumerator NativeExit()
    {
        var studio = StudioApp.Instance;
        if (studio != null && studio.systemButtonCtrl != null) studio.systemButtonCtrl.OnClickEnd();
        else Application.Quit();
        float end = Time.realtimeSinceStartup + 20f;
        while (Time.realtimeSinceStartup < end)
        {
            yield return null;
            if (!ExitDialog.active) continue;
            var dialogs = Resources.FindObjectsOfTypeAll<ExitDialog>();
            if (dialogs.Length != 1) continue;
            var yes = (Button)typeof(ExitDialog).GetField("_yes", All).GetValue(dialogs[0]);
            if (yes == null || !yes.isActiveAndEnabled || !yes.interactable) continue;
            report["nativeConfirmationInvoked"] = exitConfirmed = true;
            yes.onClick.Invoke();
            yield break;
        }
        throw new TimeoutException("Native exit dialog did not open");
    }

    void OnApplicationQuit() { if (exitConfirmed) Finish(); }
    void Finish()
    {
        if (finished) return;
        Application.logMessageReceivedThreaded -= OnLog;
        lock (runtimeErrors) report["runtimeErrors"] = runtimeErrors.ToArray();
        report["status"] = errors.Count == 0 && exitConfirmed && stageResults.Count >= 3 ? "pass" : "partial";
        report["finishedUtc"] = DateTime.UtcNow.ToString("o");
        string file = Path.Combine(output, "result.json");
        File.WriteAllText(file + ".pending", JsonConvert.SerializeObject(report, Formatting.Indented, JsonSettings));
        File.Move(file + ".pending", file);
        finished = true;
    }
}
