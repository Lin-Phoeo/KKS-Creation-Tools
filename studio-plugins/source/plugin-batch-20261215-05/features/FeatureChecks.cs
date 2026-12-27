using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx.Bootstrap;
using BepInEx.Logging;
using DynamicBoneDistributionEditor;
using HS2SandboxPlugin;
using PoseLib.KKS;
using UnityEngine;

public sealed partial class BatchHarness
{
    static IEnumerable<FileInfo> PoseSamples(string root, string pattern)
    {
        return new DirectoryInfo(root).EnumerateFiles(pattern, SearchOption.AllDirectories)
            .Where(f => f.Length > 32 && f.Length < 2 * 1024 * 1024);
    }

    IEnumerator Check179()
    {
        var plugin = Chainloader.PluginInfos["org.fox.poselib"].Instance;
        var live = ReadField(plugin, "_poseManager");
        const string root = "UserData/studio/pose";
        var sample = PoseSamples(root, "*.png").FirstOrDefault(f =>
            System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(f.FullName)).Contains("【pose】"));
        Require(sample != null, "179 needs a native pose PNG under 2 MiB");
        var query = new SearchQuery { Text = Path.GetFileNameWithoutExtension(sample.Name), ResultsPerPage = 1 };
        // A separate manager owns the query cache and the decoded preview.
        using (var manager = new PoseLibraryManager((ManualLogSource)ReadField(live, "_logger")))
        {
            var absent = new SearchQuery { Text = Guid.NewGuid().ToString("N") };
            var miss = manager.SearchPoses(absent);
            int empty = manager.GetTotalPoseCount(absent);
            var file = ((Dictionary<string, List<PoseFileInfo>>)ReadField(manager, "_directoryCache"))
                .Values.SelectMany(list => list).Single(f => Path.GetFullPath(f.FilePath)
                    .Equals(sample.FullName, StringComparison.OrdinalIgnoreCase));
            query.Directory = file.Directory;
            var hits = manager.SearchPoses(query);
            var preview = hits.SingleOrDefault()?.PreviewTexture;
            int total = manager.GetTotalPoseCount(query);
            Check(miss.Count == 0 && empty == 0 && total > 0 && preview != null &&
                  hits[0].FilePath == file.FilePath && preview.width > 1 && preview.height > 1,
                  "179 search and decode existing pose PNG", new { empty, total, preview?.width, preview?.height });
        }
        yield break;
    }

    IEnumerator Check247()
    {
        var window = Chainloader.PluginInfos["com.kks.sandbox.posebrowser"].Instance.GetComponent<PoseBrowserWindow>();
        Require(window != null, "247 window unavailable");
        var service = (PoseDataService)ReadField(window, "_dataService");
        var groups = (PoseGroupDatabase)ReadField(window, "_groupDb");
        PoseGridItem ReadPose(string pattern) => PoseSamples(service.PoseRootPath, pattern)
            .Select(service.TryLoadPoseItem).FirstOrDefault(p => p != null && !string.IsNullOrWhiteSpace(p.DisplayName));
        var png = ReadPose("*.png");
        var dat = ReadPose("*.dat");
        Require(png != null && dat != null, "247 needs readable PNG and DAT poses under 2 MiB");
        var bytes = PoseDataService.LoadPngBytes(png.FilePath);
        Check(png.IsPng && !dat.IsPng && dat.DataPosition == 0 && png.DataPosition > 8 &&
              bytes?.Length == png.DataPosition, "247 native pose headers and preview boundary", new { png.DataPosition });

        var build = typeof(PoseBrowserWindow).Assembly.GetType("HS2SandboxPlugin.PoseBrowserGridLayout", true)
            .GetMethod("BuildFilteredDisplayList", All);
        var off = Enum.Parse(build.GetParameters()[10].ParameterType, "Off");
        var items = new List<PoseGridItem> { png, dat };
        IList Filter(bool favorites)
        {
            return (IList)build.Invoke(null, new object[] { items, groups, service.PoseRootPath, "", false,
                "", new HashSet<string>(), new HashSet<string>(), false, favorites, off, off });
        }
        // TryLoadPoseItem returns detached entries. Never touch the window's favorites database.
        var before = Filter(true).Count;
        try
        {
            png.IsFavorite = true;
            var visible = Filter(true);
            Check(before == 0 && visible.Count == 1 && ReferenceEquals(ReadField(visible[0], "Item"), png)
                  && !(bool)ReadField(visible[0], "IsDimmed"), "247 favorites filter", new { before, visible.Count });
        }
        finally
        {
            png.IsFavorite = false;
            Check(Filter(true).Count == before && Filter(false).Count == 2, "247 clear filter and restore detached items");
        }
        yield break;
    }

    IEnumerator Check010()
    {
        Require(actor?.charInfo != null, "010 needs the temporary character");
        var type = Chainloader.PluginInfos["kks.kkpedeform"].Instance.GetType();
        var get = type.GetMethod("GetField", All);
        object Field(object obj, string name) => get.Invoke(null, new[] { obj, name });
        var controllers = (IEnumerable)type.GetMethod("PoseControllers", All).Invoke(null, null);
        var owners = controllers.Cast<object>().Where(c => ReferenceEquals(Field(Field(c, "_target"), "oci"), actor)).ToList();
        Require(owners.Count == 1, "010 needs exactly one KKPE owner for actor");
        var editor = Field(owners[0], "_bonesEditor");
        var dirty = Field(editor, "_dirtyBones") as IDictionary;
        Require(dirty != null && dirty.Count == 0, "010 refuses existing KKPE edits");
        var root = actor.charInfo.transform;
        var scale = root.localScale;
        var key = root.gameObject;
        try
        {
            // Record the current value and clear it before KKPE gets a frame to apply it.
            editor.GetType().GetMethod("SetBoneScale", All).Invoke(editor, new object[] { root, scale });
            var entry = dirty[key];
            bool Marked() => (bool)ReadField(ReadField(entry, "scale"), "hasValue");
            Check(dirty.Count == 1 && entry != null && Marked(), "010 KKPE same-scale marker");
            int cleared = (int)type.GetMethod("ClearKKPEDirtyFor", All).Invoke(null, new object[] { actor });
            bool marked = Marked();
            Check(cleared == 1 && !marked && dirty.Count == 0 && root.localScale.Equals(scale),
                "010 actor-only purge", new { cleared, marked, dirty.Count });
        }
        finally
        {
            if (dirty.Contains(key)) dirty.Remove(key);
            if (!root.localScale.Equals(scale)) root.localScale = scale;
            Check(dirty.Count == 0 && root.localScale.Equals(scale), "010 clean editor and original scale");
        }
        yield break;
    }

    IEnumerator Check251()
    {
        Require(actor?.charInfo != null, "251 needs the temporary character");
        try { CheckKokyu251(); }
        catch (Exception ex) { Fail(ex); }
        CheckBlink251();
        yield break;
    }

    void CheckKokyu251()
    {
        var control = actor.charInfo.GetComponent<Kokyu.KokyuCharaController>();
        Require(Chainloader.PluginInfos.ContainsKey("koik.kokyu") && control != null, "251 Kokyu controller absent");
        var effect = ReadField(control, "_effector");
        float factor = Kokyu.KokyuPlugin.SettingGlobalMagnitude.Value;
        Require(effect != null && factor > 0, "251 Kokyu effector or global magnitude unavailable");
        float Magnitude() => (float)ReadField(ReadField(effect, "_breath"), "magnitude");
        float before = control.BreathMagnitude, original = Magnitude();
        float target = before < 0.9f ? 1f : 0.75f;
        Require(Mathf.Approximately(original, before * factor), "251 unsynchronized Kokyu magnitude");
        try
        {
            control.BreathMagnitude = target;
            float applied = Magnitude();
            Check(control.BreathMagnitude == target && applied != original && Mathf.Approximately(applied, target * factor),
                "251 Kokyu magnitude", new { before, target, factor, original, applied });
        }
        finally
        {
            control.BreathMagnitude = before;
            Check(control.BreathMagnitude == before && Magnitude() == original, "251 Kokyu restored");
        }
    }

    void CheckBlink251()
    {
        var control = actor.charInfo.GetComponent<Blink.BlinkCharaController>();
        Require(Chainloader.PluginInfos.ContainsKey("koik.blink") && control != null, "251 Blink controller absent");
        var effect = ReadField(control, "effector");
        Require(effect != null, "251 Blink effector unavailable");
        float Duration() => (float)ReadField(effect, "_blinkTime");
        float before = control.BlinkLength;
        float target = before < 0.4f ? 0.5f : 0.3f;
        Require(Duration() == before, "251 unsynchronized Blink length");
        try
        {
            control.BlinkLength = target;
            float applied = Duration();
            Check(control.BlinkLength == target && applied == target, "251 Blink length", new { before, target, applied });
        }
        finally
        {
            control.BlinkLength = before;
            Check(control.BlinkLength == before && Duration() == before, "251 Blink restored");
        }
    }

    IEnumerator Check274()
    {
        Require(actor?.charInfo != null, "274 needs the temporary character");
        var plugin = Chainloader.PluginInfos["org.njaecha.plugins.dbde"].Instance;
        var ui = (DBDEUI)plugin.GetType().GetField("UI", All).GetValue(null);
        var controller = actor.charInfo.GetComponent<DBDECharaController>();
        Require(controller != null && !controller.IsLoading, "274 wait for outfit loading");
        bool Closed() => ReadField(ui, "DBDEGetter") == null && ui.referencedChara == null;
        Require(ui != null && Camera.main != null && ReadField(ui, "rCam") != null && Closed(),
            "274 needs an initialized, closed DBDE window");
        List<DBDEDynamicBoneEdit> Open()
        {
            controller.OpenDBDE();
            var getter = (Func<List<DBDEDynamicBoneEdit>>)ReadField(ui, "DBDEGetter");
            Require(ui.referencedChara == controller && getter != null, "274 incorrect window owner");
            return getter();
        }
        try
        {
            var clothes = new HashSet<DynamicBone>(actor.charInfo.objClothes.Where(o => o != null)
                .SelectMany(o => o.GetComponentsInChildren<DynamicBone>(true)));
            var edits = Open();
            var edit = edits.FirstOrDefault(e => ReadField(e, "ReidentificationData") is string &&
                e.DynamicBones.Count == 1 && clothes.Contains(e.DynamicBones[0]) && e.DynamicBones[0].m_Root != null);
            Require(edit != null, "274 no single outfit DynamicBone on this character");
            var bone = edit.DynamicBones.Single();
            var saved = edit.gravity;
            var before = bone.m_Gravity;
            Require(!saved.IsEdited && before.Equals(saved.value), "274 refuses pending or divergent gravity");
            var target = before + new Vector3(0, 0.001f, 0);
            try
            {
                edit.gravity.value = target;
                edit.ApplyGravity();
                var applied = bone.m_Gravity;
                Check(edit.gravity.IsEdited && applied.Equals(target) && !before.Equals(applied),
                    "274 outfit gravity", new { before, target, applied });
                ui.Close();
                Require(Closed(), "274 close failed");
                var reopened = Open();
                Check(reopened.Contains(edit) && edit.DynamicBones.Single() == bone &&
                    edit.gravity.value.Equals(target) && bone.m_Gravity.Equals(target),
                    "274 reopened outfit binding", new { reopened.Count });
            }
            finally
            {
                edit.gravity = saved;
                bool restored;
                try
                {
                    edit.ApplyGravity();
                    restored = bone.m_Gravity.Equals(before);
                }
                finally { if (bone != null && !bone.m_Gravity.Equals(before)) bone.m_Gravity = before; }
                Check(!edit.gravity.IsEdited && edit.gravity.value.Equals(before) && restored,
                    "274 original gravity", new { restored, actual = bone.m_Gravity });
            }
        }
        finally
        {
            ui.Close();
            Check(Closed(), "274 window closed");
        }
        yield break;
    }
}
