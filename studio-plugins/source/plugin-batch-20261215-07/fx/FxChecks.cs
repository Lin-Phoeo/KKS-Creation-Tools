using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using Compositor.KK;
using Compositor.KK.Compositor;
using Compositor.KK.Serialization;
using FxEntry = DefaultNamespace.Entry;
using HarmonyLib;
using Studio;
using UnityEngine;
using StudioApp = Studio.Studio;

public sealed partial class BatchHarness
{
    IEnumerator Check181()
    {
        const string guid = "com.fox.compositor";
        const string hash = "e6ad0a49ed2827aecb62284d101901d582e013aec91af3e8d763e4cfc74ac9a5";
        var plugin = Chainloader.PluginInfos[guid];
        var entry = plugin.Instance as FxEntry;
        Check(entry != null && entry.isActiveAndEnabled && plugin.Metadata.Version.ToString() == "1.2.0" &&
            Sha(entry.GetType().Assembly.Location) == hash &&
            Chainloader.PluginInfos.ContainsKey("com.bepis.bepinex.screenshotmanager"),
            "181 installed Compositor and Screenshot Manager", new { guid, hash });
        var original = CompositorManager.Instance;
        Require(original != null && ReferenceEquals(ReadField(entry, "_compositorManager"), original) &&
            !original.IsEvaluating && !CompositorContext.IsFinalRender &&
            ReadField(entry, "_windowType").ToString() == "None", "181 needs an idle Studio compositor");
        var originalNodes = original.Nodes.ToArray();
        int width = FxEntry.ImageWidth, height = FxEntry.ImageHeight;
        long outstanding = ArrayMemoryManager.GetMemoryStats().OutstandingBytes;
        var instance = typeof(CompositorManager).GetProperty("Instance", All);
        Require(instance.GetSetMethod(true) != null, "181 missing manager restoration setter");

        // The constructor replaces Instance. Finish and restore before yielding to Unity.
        try
        {
            FxEntry.ImageWidth = 16;
            FxEntry.ImageHeight = 8;
            using (var graph = new CompositorManager())
            {
                try { RunGraph181(graph); }
                finally
                {
                    foreach (var node in graph.Nodes)
                        foreach (var port in node.Outputs)
                            port.ReleaseBuffer();
                }
            }
        }
        finally
        {
            FxEntry.ImageWidth = width;
            FxEntry.ImageHeight = height;
            instance.SetValue(null, original, null);
            long after = ArrayMemoryManager.GetMemoryStats().OutstandingBytes;
            Check(ReferenceEquals(CompositorManager.Instance, original) && original.Nodes.SequenceEqual(originalNodes) &&
                FxEntry.ImageWidth == width && FxEntry.ImageHeight == height && !CompositorContext.IsFinalRender &&
                after == outstanding, "181 original graph, canvas and buffer ownership restored",
                new { width, height, outstanding, after });
        }
        yield return null;
    }

    void RunGraph181(CompositorManager graph)
    {
        var back = new RGBNode();
        var front = new RGBNode();
        var over = new AlphaOverNode();
        var exposure = new ExposureNode();
        var composite = new CompositeNode();
        graph.AddNode(back);
        graph.AddNode(front);
        graph.AddNode(over);
        graph.AddNode(exposure);
        graph.AddNode(composite);
        var background = new Color(.12f, .24f, .40f, 1f);
        var foreground = new Color(.80f, .20f, .10f, .5f);
        ((CompositorColorSelector)ReadField(back, "_colorSelector")).SelectedColor = background;
        ((CompositorColorSelector)ReadField(front, "_colorSelector")).SelectedColor = foreground;
        var slider = (CompositorSlider)ReadField(exposure, "_exposureSlider");
        graph.ConnectNodes(back, 0, over, 0);
        graph.ConnectNodes(front, 0, over, 1);
        graph.ConnectNodes(over, 0, exposure, 0);
        graph.ConnectNodes(exposure, 0, composite, 0);

        var blend = new Color(.46f, .22f, .25f, 1f);
        Render181(graph, composite, "half-opacity foreground", blend);
        slider.SetValue(1f, true);
        Render181(graph, composite, "+1 EV", new Color(.92f, .44f, .50f, 1f));
        exposure.Bypassed = true;
        Render181(graph, composite, "exposure bypass", blend);
        exposure.Bypassed = false;
        graph.ConnectNodes(front, 0, over, 0);
        graph.ConnectNodes(back, 0, over, 1);
        var reversed = new Color(.24f, .48f, .80f, 1f);
        Render181(graph, composite, "reversed layers at +1 EV", reversed);

        var serializer = new JsonWorkflowSerializer();
        using (var stream = new MemoryStream())
        {
            serializer.Save(stream, WorkflowManager.Snapshot(graph));
            stream.Position = 0;
            var length = stream.Length;
            var saved = serializer.Load(stream);
            Check(saved.Nodes.Count == 5 && saved.Connections.Count == 4 &&
                saved.CanvasWidth == 16 && saved.CanvasHeight == 8,
                "181 in-memory workflow retains five nodes, four links and canvas", new { length });
            WorkflowManager.Apply(graph, saved);
        }
        var loaded = graph.Nodes.OfType<CompositeNode>().Single();
        Require(!ReferenceEquals(loaded, composite), "181 workflow did not rebuild the output");
        Render181(graph, loaded, "reconstructed workflow", reversed);
        graph.Nodes.OfType<ExposureNode>().Single().Bypassed = true;
        Render181(graph, loaded, "reconstructed workflow bypass", background);
    }

    void Render181(CompositorManager graph, CompositeNode composite, string operation, Color expected)
    {
        graph.RenderFinal();
        var texture = composite.DisplayTexture;
        Require(texture != null && texture.width == 16 && texture.height == 8, "181 output size " + operation);
        var pixels = texture.GetPixels();
        Check(pixels.Length == 128 && pixels.All(pixel =>
            Mathf.Abs(pixel.r - expected.r) < .01f && Mathf.Abs(pixel.g - expected.g) < .01f &&
            Mathf.Abs(pixel.b - expected.b) < .01f && Mathf.Abs(pixel.a - expected.a) < .01f),
            "181 RGBA " + operation, new { expected, actual = pixels[0], pixels = pixels.Length });
    }

    const string ParticleGuid = "com.rskoi.particleeditor";
    const string ParticleSha = "b04a5afaf8edc5f027ec6de4e0dab2ff1864d8abe48e83245d4e917d35ae24b8";
    static bool particleDriving;
    static ParticleInput particleInput;
    static Exception particleGuiError;
    static readonly List<string> particleReplacements = new List<string>();

    sealed class ParticleInput
    {
        public string Kind, Text, Value, Before;
        public Rect Position;
        public int Hits;
    }

    IEnumerator Check060()
    {
        var result = new Dictionary<string, object>();
        var inputs = new List<object>();
        var cleanupErrors = new List<string>();
        result["status"] = "incomplete";
        result["inputs"] = inputs;
        report["particle060"] = result;
        PluginInfo info;
        Require(Chainloader.PluginInfos.TryGetValue(ParticleGuid, out info) && info.Instance != null,
            "060 Particle Editor is not loaded");
        var plugin = info.Instance;
        var type = plugin.GetType();
        Check(plugin.isActiveAndEnabled && type.FullName == "RSkoi_ParticleEditor.ParticleEditor" &&
              info.Metadata.Version.ToString() == "1.0.1" && Sha(type.Assembly.Location) == ParticleSha,
            "060 installed Particle Editor identity", new { path = type.Assembly.Location, sha256 = ParticleSha });
        Require(!particleDriving, "060 Particle Editor check already running");
        var methods = new[] { "InitGUI", "EditorWindowWork", "SetupToolbarEmission" }
            .Select(n => type.GetMethod(n, All)).ToArray();
        Require(methods.All(m => m != null), "060 installed editor entry points changed");
        var fields = type.GetFields(All).Where(f => f.IsStatic && !f.IsLiteral && !f.IsInitOnly &&
            f.Name != "Logger" && !f.Name.Contains("BackingField")).ToDictionary(f => f, f => f.GetValue(null));
        var savedEdits = (IDictionary)type.GetField("PSDict", All).GetValue(null);
        var savedEntries = new Dictionary<object, object>();
        foreach (DictionaryEntry entry in savedEdits) savedEntries.Add(entry.Key, entry.Value);
        string configSha = Sha(plugin.Config.ConfigFilePath);
        var tree = StudioApp.Instance.treeNodeCtrl;
        var selectedBefore = tree.selectNodes;
        var objectsBefore = StudioApp.Instance.dicObjectCtrl.Keys.OrderBy(k => k).ToArray();
        OCIItem item = null;
        int? saveKey = null;
        ParticleSnapshot snapshot = null;
        string owner = "local.kks.batch.particle060." + Guid.NewGuid().ToString("N");
        var harmony = new Harmony(owner);
        var patchesBefore = methods.Select(ParticlePatchFingerprint).ToArray();
        bool completed = false;
        try
        {
            Dictionary<int, Dictionary<int, Info.ItemLoadInfo>> categories;
            Dictionary<int, Info.ItemLoadInfo> items;
            Info.ItemLoadInfo candidate;
            Require(Singleton<Info>.Instance.dicItemLoadInfo.TryGetValue(13, out categories) &&
                categories.TryGetValue(73, out items) && items.TryGetValue(1113, out candidate) &&
                candidate.fileName == "p_koi_stu_effFire00_00" && candidate.bundlePath == "studio/00.unity3d",
                "060 native fire catalog entry 13/73/1113 unavailable");
            item = AddObjectItem.Add(13, 73, 1113);
            Require(item != null, "060 native fire item failed to load");
            yield return Settle(2);
            int key = StudioApp.Instance.dicObjectCtrl.Single(pair => pair.Value == item).Key;
            var ps = ParticleRoot(item);
            Check(ParticleUsable(ps), "060 active native looping particle with constant emission and no bursts");
            snapshot = new ParticleSnapshot(ps);
            result["object"] = new { key, item.itemInfo.group,
                item.itemInfo.category, item.itemInfo.no, particle = ps.name, instanceId = ps.GetInstanceID() };
            result["before"] = ParticleRead(ps);
            result["scope"] = "Installed InitGUI, EditorWindowWork and SetupToolbarEmission execute in native OnGUI. " +
                "Only their IMGUI input calls are substituted. Native particle state and emission response are checked. " +
                "Physical mouse/keyboard, visual appearance and scene/card persistence remain unverified.";

            tree.SelectSingle(item.treeNodeObject, false);
            // This is UI state only. The plugin discovers parentPS/selectedPS itself from native selection.
            type.GetField("showWindow", All).SetValue(null, false);
            type.GetField("selectedPSIndex", All).SetValue(null, 0);
            type.GetField("pauseChildren", All).SetValue(null, false);
            particleGuiError = null;
            particleReplacements.Clear();
            particleDriving = true;
            var transpiler = new HarmonyMethod(typeof(BatchHarness).GetMethod("ParticleTranspiler", All));
            var finalizer = new HarmonyMethod(typeof(BatchHarness).GetMethod("ParticleGuiFinalizer", All));
            foreach (var method in methods)
                harmony.Patch(method, transpiler: transpiler, finalizer: finalizer);
            result["inputCallSites"] = particleReplacements.ToArray();
            yield return ParticlePulse("shortcut", default(Rect), null, null, inputs);
            Check((bool)type.GetField("showWindow", All).GetValue(null) &&
                ReferenceEquals(type.GetField("parentPS", All).GetValue(null), ps) &&
                ReferenceEquals(type.GetField("selectedPS", All).GetValue(null), ps) &&
                ReferenceEquals(type.GetField("objectCtrl", All).GetValue(null), item),
                "060 real shortcut entry binds the selected native item");

            if (!ps.isPlaying)
            {
                yield return ParticlePulse("button", new Rect(20, 30, 80, 20), "Resume", null, inputs);
                Check(ps.isPlaying, "060 real Resume button starts simulation");
            }
            yield return ParticlePulse("button", new Rect(20, 30, 80, 20), "Pause", null, inputs);
            Check(ps.isPaused, "060 real Pause button pauses simulation");
            float speed = Mathf.Approximately(snapshot.Speed, 2f) ? 1.5f : 2f;
            yield return ParticlePulse("text", new Rect(280, 30, 50, 20), null,
                speed.ToString(CultureInfo.CurrentCulture), inputs);
            Check(Mathf.Approximately(ps.main.simulationSpeed, speed) &&
                !Mathf.Approximately(ps.main.simulationSpeed, snapshot.Speed),
                "060 editor speed text changes the native MainModule", ParticleRead(ps));
            yield return Settle(2);
            Check(Mathf.Approximately(ps.main.simulationSpeed, speed), "060 edited speed survives native frames");

            yield return ParticlePulse("text", new Rect(170, 50, 50, 20), null, "0", inputs);
            Check(ps.emission.rateOverTime.mode == ParticleSystemCurveMode.Constant &&
                ps.emission.rateOverTime.constant == 0f, "060 emission text sets native rate to zero");
            if (!ps.emission.enabled)
                yield return ParticlePulse("toggle", new Rect(10, 20, 120, 20), "Module enabled", "true", inputs);
            yield return ParticlePulse("button", new Rect(350, 355, 80, 20), "Clear", null, inputs);
            Check(ps.particleCount == 0, "060 real Clear button empties live particles");
            yield return ParticlePulse("button", new Rect(20, 30, 80, 20), "Resume", null, inputs);
            yield return Settle(12);
            Check(ps.isPlaying && ps.particleCount == 0, "060 zero emission rate produces no particles", ParticleRead(ps));
            yield return ParticlePulse("button", new Rect(20, 30, 80, 20), "Pause", null, inputs);
            Check(ps.isPaused, "060 emission comparison pauses through the plugin");

            float rate = Mathf.Approximately(snapshot.Rate.constant, 15f) ? 20f : 15f;
            yield return ParticlePulse("text", new Rect(170, 50, 50, 20), null,
                rate.ToString(CultureInfo.CurrentCulture), inputs);
            Check(Mathf.Approximately(ps.emission.rateOverTime.constant, rate),
                "060 emission text changes native rate", ParticleRead(ps));
            yield return ParticlePulse("button", new Rect(20, 30, 80, 20), "Resume", null, inputs);
            float deadline = Time.realtimeSinceStartup + 8f;
            while (ps.particleCount == 0)
            {
                Require(particleGuiError == null, "060 editor GUI failed: " + particleGuiError);
                Require(Time.realtimeSinceStartup < deadline, "060 edited emission produced no live particles");
                yield return null;
            }
            Check(ps.isPlaying && ps.particleCount > 0, "060 edited rate produces native live particles", ParticleRead(ps));
            result["edited"] = ParticleRead(ps);
            Require(!savedEdits.Contains(key), "060 temporary fire already has a Save entry");
            saveKey = key;
            yield return ParticlePulse("button", new Rect(440, 355, 140, 20), "Save", null, inputs);
            var saved = savedEdits[key];
            Require(saved != null, "060 Save did not cache the temporary fire");
            var emission = ReadField(saved, "Emission");
            var cached = new {
                id = (int)ReadField(saved, "ID"), speed = (float)ReadField(saved, "Speed"),
                enabled = (bool)ReadField(emission, "Enabled"), rate = (float)ReadField(emission, "RateOTime")
            };
            Check(cached.id == key && cached.enabled && Mathf.Approximately(cached.speed, speed) &&
                Mathf.Approximately(cached.rate, rate), "060 Save records the edited fire in PSDict", cached);
            yield return ParticlePulse("button", new Rect(20, 30, 80, 20), "Pause", null, inputs);
            yield return ParticlePulse("toggle", new Rect(10, 20, 120, 20), "Module enabled", "false", inputs);
            Check(!ps.emission.enabled, "060 editor toggle disables the native emission module");
            yield return ParticlePulse("button", new Rect(350, 355, 80, 20), "Clear", null, inputs);
            yield return ParticlePulse("button", new Rect(20, 30, 80, 20), "Resume", null, inputs);
            yield return Settle(12);
            Check(ps.isPlaying && ps.particleCount == 0, "060 disabled module suppresses native emission", ParticleRead(ps));
            yield return ParticlePulse("button", new Rect(20, 30, 80, 20), "Pause", null, inputs);

            yield return ParticlePulse("text", new Rect(280, 30, 50, 20), null,
                snapshot.Speed.ToString("R", CultureInfo.CurrentCulture), inputs);
            yield return ParticlePulse("text", new Rect(170, 50, 50, 20), null,
                snapshot.Rate.constant.ToString("R", CultureInfo.CurrentCulture), inputs);
            if (ps.emission.enabled != snapshot.EmissionEnabled)
                yield return ParticlePulse("toggle", new Rect(10, 20, 120, 20), "Module enabled",
                    snapshot.EmissionEnabled ? "true" : "false", inputs);
            Check(snapshot.ParametersMatch(), "060 original edited parameters restored through plugin controls", ParticleRead(ps));
            result["restoredThroughPlugin"] = ParticleRead(ps);
            yield return ParticlePulse("button", new Rect(500, 5, 80, 20), "Close", null, inputs);
            Check(!(bool)type.GetField("showWindow", All).GetValue(null), "060 real Close button closes the editor");
            completed = true;
        }
        finally
        {
            particleInput = null;
            particleDriving = false;
            for (int i = 0; i < methods.Length; i++)
            {
                int index = i;
                ParticleCleanup("remove scoped patches", () => {
                    harmony.Unpatch(methods[index], HarmonyPatchType.All, owner);
                    Require(ParticlePatchFingerprint(methods[index]) == patchesBefore[index],
                        "060 pre-existing patches changed on " + methods[index].Name);
                }, cleanupErrors);
            }
            ParticleCleanup("restore particle snapshot", () => {
                if (snapshot == null) return;
                snapshot.Restore();
                Require(snapshot.ParametersMatch(), "060 particle parameter cleanup failed");
                result["afterCleanup"] = ParticleRead(snapshot.System);
            }, cleanupErrors);
            ParticleCleanup("restore editor UI state", () => {
                foreach (var field in fields) field.Key.SetValue(null, field.Value);
                Require(fields.All(f => Equals(f.Key.GetValue(null), f.Value)), "060 editor UI cleanup failed");
            }, cleanupErrors);
            ParticleCleanup("remove temporary Save entry", () => {
                if (saveKey.HasValue) savedEdits.Remove(saveKey.Value);
            }, cleanupErrors);
            ParticleCleanup("discard temporary fire", () => {
                if (item != null) tree.DeleteNode(item.treeNodeObject);
                Require(StudioApp.Instance.dicObjectCtrl.Keys.OrderBy(k => k).SequenceEqual(objectsBefore),
                    "060 temporary scene object cleanup failed");
            }, cleanupErrors);
            ParticleCleanup("restore selection", () => {
                tree.SelectSingle(null);
                if (selectedBefore.Length > 0) tree.SelectSingle(selectedBefore[0], false);
                var add = typeof(TreeNodeCtrl).GetMethod("AddSelectNode", All);
                for (int i = 1; i < selectedBefore.Length; i++)
                    add.Invoke(tree, new object[] { selectedBefore[i], true, false });
                Require(new HashSet<TreeNodeObject>(tree.selectNodes).SetEquals(selectedBefore),
                    "060 native selection cleanup failed");
            }, cleanupErrors);
            ParticleCleanup("verify configuration and unsaved edit cache", () => {
                Require(Sha(plugin.Config.ConfigFilePath) == configSha, "060 plugin configuration changed");
                Require(savedEdits.Count == savedEntries.Count && savedEntries.All(e =>
                    savedEdits.Contains(e.Key) && ReferenceEquals(savedEdits[e.Key], e.Value)),
                    "060 plugin Save cache changed");
            }, cleanupErrors);
            result["cleanupErrors"] = cleanupErrors;
            result["status"] = cleanupErrors.Count > 0 ? "cleanup_failed" : completed ? "pass" : "failed";
        }
        Check(cleanupErrors.Count == 0, "060 particle, plugin, patches, selection and scene objects restored");
    }

    static ParticleSystem ParticleRoot(OCIItem item)
    {
        return item == null || item.objectItem == null ? null : item.objectItem.GetComponentInChildren<ParticleSystem>();
    }

    static bool ParticleUsable(ParticleSystem ps)
    {
        return ps != null && ps.gameObject.activeInHierarchy && ps.main.loop &&
            ps.GetComponentsInChildren<ParticleSystem>(true).Length == 1 &&
            ps.emission.burstCount == 0 && ps.emission.rateOverTime.mode == ParticleSystemCurveMode.Constant &&
            ps.emission.rateOverTime.constant > 0f && ps.emission.rateOverDistance.constant == 0f;
    }

    IEnumerator ParticlePulse(string kind, Rect position, string text, string value, List<object> inputs)
    {
        Require(particleInput == null, "060 overlapping editor input");
        var input = new ParticleInput { Kind = kind, Position = position, Text = text, Value = value };
        particleInput = input;
        float deadline = Time.realtimeSinceStartup + 8f;
        try
        {
            while (input.Hits == 0)
            {
                Require(particleGuiError == null, "060 real editor GUI failed: " + particleGuiError);
                Require(Time.realtimeSinceStartup < deadline, "060 editor input was not consumed: " + kind + " " + text);
                yield return null;
            }
            Require(particleGuiError == null, "060 real editor GUI failed: " + particleGuiError);
            Check(input.Hits == 1, "060 real editor input consumed once", new { kind, text, value });
            inputs.Add(new { kind, text, requested = value, before = input.Before, hits = input.Hits,
                position = new { position.x, position.y, position.width, position.height } });
        }
        finally { particleInput = null; }
    }

    static bool ParticleTake(string kind, Rect position, string text, string before)
    {
        var input = particleInput;
        if (!particleDriving || input == null || input.Hits != 0 || input.Kind != kind ||
            Event.current == null || Event.current.type != (kind == "shortcut" ? EventType.Layout : EventType.Repaint))
            return false;
        if (kind != "shortcut" && (!input.Position.Equals(position) || input.Text != text)) return false;
        input.Before = before;
        input.Hits++;
        return true;
    }

    static bool ParticleShortcut(ref KeyboardShortcut shortcut)
    {
        return particleDriving ? ParticleTake("shortcut", default(Rect), null, null) : shortcut.IsDown();
    }

    static string ParticleText(Rect position, string text)
    {
        string actual = GUI.TextField(position, text);
        if (ParticleTake("text", position, null, text)) return particleInput.Value;
        return particleDriving ? text : actual;
    }

    static bool ParticleButton(Rect position, string text)
    {
        bool actual = GUI.Button(position, text);
        return particleDriving ? ParticleTake("button", position, text, null) : actual;
    }

    static bool ParticleStyledButton(Rect position, string text, GUIStyle style)
    {
        bool actual = GUI.Button(position, text, style);
        return particleDriving ? ParticleTake("button", position, text, null) : actual;
    }

    static bool ParticleToggle(Rect position, bool value, string text)
    {
        bool actual = GUI.Toggle(position, value, text);
        return particleDriving ? value : actual;
    }

    static bool ParticleStyledToggle(Rect position, bool value, string text, GUIStyle style)
    {
        bool actual = GUI.Toggle(position, value, text, style);
        if (ParticleTake("toggle", position, text, value.ToString())) return bool.Parse(particleInput.Value);
        return particleDriving ? value : actual;
    }

    static float ParticleSlider(Rect position, float value, float min, float max)
    {
        float actual = GUI.HorizontalSlider(position, value, min, max);
        // The bundled fire rate is 87.9, above the editor slider's 30 limit. Preserve untouched input.
        return particleDriving ? value : actual;
    }

    static int ParticleToolbar(Rect position, int selected, string[] texts)
    {
        int actual = GUI.Toolbar(position, selected, texts);
        return particleDriving ? System.Array.IndexOf(texts, "Emission") : actual;
    }

    static Exception ParticleGuiFinalizer(Exception __exception)
    {
        if (particleDriving && __exception != null) particleGuiError = __exception;
        return __exception;
    }

    static IEnumerable<CodeInstruction> ParticleTranspiler(IEnumerable<CodeInstruction> source, MethodBase __originalMethod)
    {
        var map = new Dictionary<MethodInfo, MethodInfo>();
        map.Add(typeof(KeyboardShortcut).GetMethod("IsDown", Type.EmptyTypes), typeof(BatchHarness).GetMethod("ParticleShortcut", All));
        string[] names = { "TextField", "Button", "Button", "Toggle", "Toggle", "HorizontalSlider", "Toolbar" };
        string[] replacements = { "ParticleText", "ParticleButton", "ParticleStyledButton", "ParticleToggle",
            "ParticleStyledToggle", "ParticleSlider", "ParticleToolbar" };
        Type[][] arguments = {
            new[] { typeof(Rect), typeof(string) }, new[] { typeof(Rect), typeof(string) },
            new[] { typeof(Rect), typeof(string), typeof(GUIStyle) },
            new[] { typeof(Rect), typeof(bool), typeof(string) },
            new[] { typeof(Rect), typeof(bool), typeof(string), typeof(GUIStyle) },
            new[] { typeof(Rect), typeof(float), typeof(float), typeof(float) },
            new[] { typeof(Rect), typeof(int), typeof(string[]) }
        };
        for (int i = 0; i < names.Length; i++)
            map.Add(typeof(GUI).GetMethod(names[i], arguments[i]), typeof(BatchHarness).GetMethod(replacements[i], All));
        var instructions = source.Select(i => new CodeInstruction(i)).ToList();
        int replaced = 0;
        foreach (var instruction in instructions)
        {
            MethodInfo replacement;
            if ((instruction.opcode == OpCodes.Call || instruction.opcode == OpCodes.Callvirt) &&
                instruction.operand is MethodInfo && map.TryGetValue((MethodInfo)instruction.operand, out replacement))
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = replacement;
                particleReplacements.Add(__originalMethod.Name + "/" + replacement.Name);
                replaced++;
            }
        }
        if (replaced == 0 || (__originalMethod.Name == "InitGUI" && replaced != 1))
            throw new InvalidOperationException("060 installed input call sites changed: " + __originalMethod.Name);
        return instructions;
    }

    static string ParticlePatchFingerprint(MethodBase method)
    {
        var patches = Harmony.GetPatchInfo(method);
        if (patches == null) return "";
        return string.Join("\n", typeof(Patches).GetFields(BindingFlags.Public | BindingFlags.Instance)
            .Where(f => typeof(IEnumerable<Patch>).IsAssignableFrom(f.FieldType))
            .SelectMany(f => ((IEnumerable<Patch>)f.GetValue(patches)).Select(p => f.Name + "|" + p.owner + "|" +
                p.index + "|" + p.PatchMethod.Module.ModuleVersionId + "|" + p.PatchMethod.MetadataToken))
            .OrderBy(s => s, StringComparer.Ordinal).ToArray());
    }

    void ParticleCleanup(string operation, Action action, List<string> failures)
    {
        try { action(); }
        catch (Exception ex)
        {
            failures.Add(operation + ": " + ex);
            errors.Add(new { selection = 60, operation, error = ex.ToString() });
        }
    }

    static object ParticleRead(ParticleSystem ps)
    {
        return new { ps.isPlaying, ps.isPaused, ps.isStopped, ps.time, ps.particleCount,
            simulationSpeed = ps.main.simulationSpeed, emissionEnabled = ps.emission.enabled,
            rateMode = ps.emission.rateOverTime.mode.ToString(), rate = ps.emission.rateOverTime.constant,
            distanceRate = ps.emission.rateOverDistance.constant, ps.randomSeed, ps.useAutoRandomSeed };
    }

    sealed class ParticleSnapshot
    {
        public readonly ParticleSystem System;
        public readonly int OriginalInstanceId;
        public readonly float Speed;
        public readonly bool EmissionEnabled;
        public readonly ParticleSystem.MinMaxCurve Rate;
        readonly ParticleSystem.MinMaxCurve distanceRate;
        readonly ParticleSystem.PlaybackState playback;
        readonly ParticleSystem.Particle[] particles;
        readonly ParticleSystem.Trails trails;
        readonly uint seed;
        readonly bool autoSeed, playing, paused;

        public ParticleSnapshot(ParticleSystem ps)
        {
            System = ps;
            OriginalInstanceId = ps.GetInstanceID();
            Speed = ps.main.simulationSpeed;
            EmissionEnabled = ps.emission.enabled;
            Rate = ps.emission.rateOverTime;
            distanceRate = ps.emission.rateOverDistance;
            seed = ps.randomSeed;
            autoSeed = ps.useAutoRandomSeed;
            playing = ps.isPlaying;
            paused = ps.isPaused;
            playback = ps.GetPlaybackState();
            particles = new ParticleSystem.Particle[ps.particleCount];
            ps.GetParticles(particles, particles.Length);
            trails = ps.GetTrails();
        }

        public bool ParametersMatch()
        {
            return System != null && System.GetInstanceID() == OriginalInstanceId && Mathf.Approximately(System.main.simulationSpeed, Speed) &&
                System.emission.enabled == EmissionEnabled && System.emission.rateOverTime.mode == Rate.mode &&
                Mathf.Approximately(System.emission.rateOverTime.constant, Rate.constant) &&
                System.emission.rateOverDistance.Equals(distanceRate);
        }

        public void Restore()
        {
            if (System == null) throw new InvalidOperationException("060 temporary particle disappeared");
            // Direct native writes are confined to cleanup after all plugin behavior assertions.
            System.Pause(false);
            var main = System.main;
            main.simulationSpeed = Speed;
            var emission = System.emission;
            emission.enabled = EmissionEnabled;
            emission.rateOverTime = Rate;
            emission.rateOverDistance = distanceRate;
            System.randomSeed = seed;
            System.useAutoRandomSeed = autoSeed;
            if (playing) System.Play(false);
            else if (paused) System.Pause(false);
            else System.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            System.SetPlaybackState(playback);
            System.SetParticles(particles, particles.Length);
            System.SetTrails(trails);
        }
    }
}
