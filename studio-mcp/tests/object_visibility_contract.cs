using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using StudioMcp.Bridge;
using Native = Timeline.Timeline;

internal static class ObjectVisibilityContracts
{
    private static TimelineCommands _bridge;
    private static Native _native;
    private static Timeline.InterpolableModel _model;
    private static Studio.OCIItem _item;
    private static int _passed, _failed;

    private static void Reset()
    {
        _native = new Native();
        Native._self = _native;
        Native.isPlaying = false;
        _model = new Timeline.InterpolableModel();
        _native._interpolableModelsList.Add(_model);
        Studio.Studio.Instance = new Studio.Studio();
        _item = new Studio.OCIItem();
        _item.objectInfo.dicKey = 1;
        var folder = new Studio.OCIFolder();
        folder.objectInfo.dicKey = 2;
        folder.treeNodeObject.visible = false;
        var light = new Studio.OCILight();
        light.objectInfo.dicKey = 3;
        foreach (var target in new Studio.ObjectCtrlInfo[] { _item, folder, light })
            Studio.Studio.Instance.dicObjectCtrl.Add(target.objectInfo.dicKey, target);
        BepInEx.Bootstrap.Chainloader.PluginInfos.Clear();
        BepInEx.Bootstrap.Chainloader.PluginInfos.Add(PluginAccess.TimelineId, new BepInEx.PluginInfo { Instance = _native });
        _bridge = new TimelineCommands(new Plugin());
    }

    private static JObject Create(int objectId = 1, string kind = "object_enabled", string name = "visibility")
        => (JObject)_bridge.Execute("timeline.track_create", new JObject { ["objectId"] = objectId, ["kind"] = kind, ["name"] = name });
    private static Timeline.Interpolable Track => _native.Tracks.Single();
    private static JToken ReadKeys(Timeline.Interpolable track = null)
        => _bridge.Execute("timeline.keyframes", new JObject { ["trackId"] = (track ?? Track).GetHashCode() });
    private static void Key(float time, JToken value, bool replace = false, string curve = null)
    {
        var args = new JObject { ["trackId"] = Track.GetHashCode(), ["time"] = time, ["replace"] = replace };
        if (value != null) args["value"] = value;
        if (curve != null) args["curve"] = curve;
        _bridge.Execute("timeline.keyframe_set", args);
    }
    private static void Check(bool condition, string message)
    { if (!condition) throw new Exception(message); }
    private static void Throws<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (Exception error)
        {
            if (error.GetBaseException() is T) return;
            throw new Exception("Expected " + typeof(T).Name + ", got " + error.GetBaseException().GetType().Name, error);
        }
        throw new Exception("Expected " + typeof(T).Name);
    }
    private static void Test(string name, Action action)
    {
        Reset();
        try { action(); _passed++; Console.WriteLine("PASS " + name); }
        catch (Exception error) { _failed++; Console.WriteLine("FAIL " + name + ": " + error.GetBaseException().Message); }
    }
    private static void NoCreate(Action action)
    {
        action();
        Check(_native.ReadCalls == 0 && _native.Tracks.Count == 0 && _native.RefreshCalls == 0,
            "Rejected creation reached native registration or UI mutation.");
        Check(_item.treeNodeObject.visible, "Rejected creation changed visibility.");
    }
    private static void UnchangedKeys(Action action)
    {
        var before = ReadKeys().ToString();
        var refresh = _native.RefreshCalls;
        var ui = _native.UiCalls;
        var visible = _item.treeNodeObject.visible;
        action();
        Check(before == ReadKeys().ToString() && refresh == _native.RefreshCalls && ui == _native.UiCalls
            && visible == _item.treeNodeObject.visible, "Rejected write changed keys, UI or visibility.");
    }

    public static int Main(string[] args)
    {
        Test("scene restoration is unavailable until provider fence is released", () => {
            Plugin.Instance = new Plugin { SceneRestoring = true };
            Check(!(bool)TimelineCommands.State()["available"], "Restoring scene reported Timeline ready.");
            Plugin.Instance.SceneRestoring = false;
            Check((bool)TimelineCommands.State()["available"], "Ready state did not return.");
            Plugin.Instance = null;
        });
        Test("owned frame rate restore and reset preserve previous setting", () => {
            _native._desiredFrameRate = 60;
            _bridge.QueueFrameRate(30);
            Check(_native._desiredFrameRate == 60, "Queued settings applied before readiness.");
            _bridge.ApplyPendingFrameRate();
            Check(_native._desiredFrameRate == 30 && _bridge.FrameRateOverride == 30, "Saved rate missing.");
            _bridge.RestoreFrameRate(24);
            _bridge.ResetFrameRate();
            Check(_native._desiredFrameRate == 24 && _bridge.FrameRateOverride == null, "Reset changed provider controls before readiness.");
            _bridge.ApplyPendingFrameRate();
            Check(_native._desiredFrameRate == 60 && _bridge.FrameRateOverride == null, "Original rate not restored.");
            Throws<ArgumentOutOfRangeException>(() => _bridge.QueueFrameRate(0));
            Check(_native._desiredFrameRate == 60, "Invalid rate mutated native state.");
        });
        Test("discovery retains ten kinds and adds only object_enabled", () => {
            var oldKinds = new[] { "object_position", "object_rotation", "object_scale", "fk_rotation", "ik_position", "ik_rotation",
                "bone_position", "bone_rotation", "bone_scale", "blendshape" };
            var kinds = ((JArray)TimelineCommands.State()["trackKinds"]).Select(t => (string)t).ToArray();
            Check(kinds.SequenceEqual(oldKinds.Concat(new[] { "object_enabled" })), "Track kinds changed unexpectedly.");
        });
        Test("item binding uses native registration, null parameter, no guide path", () => {
            _item.guideObject = null;
            var result = Create();
            Check((bool)result["created"] && (bool)result["valid"] && result["value"].Type == JTokenType.Boolean, "Invalid creation/readback.");
            Check((bool)result["value"] && (string)result["valueType"] == "Boolean", "Visibility is not a JSON boolean.");
            Check(Track.parameter == null && ReferenceEquals(Track.oci, _item), "Wrong native binding.");
            Check(((JObject)result["binding"]).Count == 0 && _native.ReadCalls == 1, "Unexpected binding attributes or registration count.");
            Check(!_native.LastBindingXml.Contains("parameter") && !_native.LastBindingXml.Contains("guideObjectPath"), "Invented binding path.");
            Check(Track.keyframes.Count == 0 && _item.treeNodeObject.visible, "Creating a track must not create keys or change visibility.");
        });
        Test("folder false state is a boolean and target identity is separate", () => {
            var first = Create();
            var second = Create(2);
            Check(second["value"].Type == JTokenType.Boolean && !(bool)second["value"], "False visibility was lost.");
            Check((int)first["trackId"] != (int)second["trackId"] && _native.Tracks.Count == 2, "Object bindings collided.");
        });
        Test("duplicate creation preserves alias, flags and existing manual keys", () => {
            Create(); Key(0, new JValue(false));
            Track.enabled = false;
            var key = Track.keyframes[0];
            var again = Create(name: "replacement-name");
            Check(!(bool)again["created"] && Track.alias == "visibility" && !Track.enabled, "Existing track metadata changed.");
            Check(ReferenceEquals(key, Track.keyframes[0]) && _native.ReadCalls == 1, "Existing keys were replaced.");
        });
        Test("explicit false/true and omitted value remain boxed bool", () => {
            Create(); Key(0, new JValue(false)); Key(1, new JValue(true));
            _item.treeNodeObject.visible = false; Key(2, null);
            var values = (JArray)ReadKeys()["keyframes"];
            Check(values.All(k => k["value"].Type == JTokenType.Boolean), "Read values were coerced.");
            Check(!(bool)values[0]["value"] && (bool)values[1]["value"] && !(bool)values[2]["value"], "Wrong boolean values.");
            Check(Track.keyframes.Values.All(k => k.value is bool && ReferenceEquals(k.parent, Track)), "Not native typed keyframes.");
            Check(!_item.treeNodeObject.visible, "Authoring keys applied visibility eagerly.");
        });
        Test("invalid bool values reject new and existing keys before mutation", () => {
            Create(); Key(0, new JValue(true));
            foreach (var invalid in new JToken[] { new JValue(0), new JValue(1), new JValue(1.0), new JValue("true"),
                new JValue("false"), JValue.CreateNull(), new JArray(true), new JObject { ["value"] = false } })
            {
                UnchangedKeys(() => Throws<ArgumentException>(() => Key(1, invalid)));
                UnchangedKeys(() => Throws<ArgumentException>(() => Key(0, invalid, true)));
            }
        });
        Test("replacement is explicit and preserves an existing curve", () => {
            Create(); Key(0, new JValue(true), curve: "smooth");
            var original = Track.keyframes[0].curve;
            UnchangedKeys(() => Throws<InvalidOperationException>(() => Key(0, new JValue(false))));
            Key(0, new JValue(false), true);
            Check(ReferenceEquals(original, Track.keyframes[0].curve) && !(bool)Track.keyframes[0].value, "Replacement changed curve or type.");
            UnchangedKeys(() => Throws<ArgumentException>(() => Key(0, new JValue(true), true, "unsupported")));
        });
        Test("light rejection occurs before registration", () => NoCreate(() => Throws<ArgumentException>(() => Create(3))));
        Test("unknown kind rejection occurs before registration", () => NoCreate(() => Throws<ArgumentException>(() => Create(kind: "material_float"))));
        Test("missing model rejection occurs before registration", () => {
            _model.id = "anotherModel";
            NoCreate(() => Throws<NotSupportedException>(() => Create()));
        });
        Test("changed parameterless model rejects before registration", () => {
            _model.parameter = "unexpected";
            NoCreate(() => Throws<NotSupportedException>(() => Create()));
        });
        Test("unexpected parameter callbacks reject before invocation", () => {
            var reads = 0;
            _model.readParameterFromXml = (target, node) => { reads++; return new object(); };
            NoCreate(() => Throws<NotSupportedException>(() => Create()));
            Check(reads == 0, "Unexpected parameter reader was invoked.");
            _model.readParameterFromXml = null;
            _model.writeParameterToXml = (target, writer, value) => { throw new Exception("must not run"); };
            NoCreate(() => Throws<NotSupportedException>(() => Create()));
        });
        Test("non-boolean provider value rejects creation", () => {
            _model.Getter = target => 1f;
            NoCreate(() => Throws<NotSupportedException>(() => Create()));
        });
        Test("non-boolean provider value rejects edits on an existing native binding", () => {
            Create(); Key(0, new JValue(true));
            Track.Getter = target => 1f;
            UnchangedKeys(() => Throws<NotSupportedException>(() => Key(0, new JValue(0f), true)));
        });
        Test("non-boolean live read is marked invalid, not reported as visibility", () => {
            Create(); Track.Getter = target => 1f;
            var result = _bridge.Execute("timeline.tracks", new JObject())["tracks"][0];
            Check(!(bool)result["valid"] && result["value"] == null, "Malformed live visibility was reported as valid.");
        });
        Test("malformed stored visibility is rejected without changing manual keys", () => {
            Create(); Key(0, new JValue(true));
            Track.keyframes[0].value = 1;
            Throws<NotSupportedException>(() => ReadKeys());
            Check(Track.keyframes[0].value is int, "Read silently repaired a manual key.");
        });
        Test("other providers and unlisted native models remain noneditable", () => {
            foreach (var pair in new[] { new[] { "MaterialEditor", "objectEnabled" }, new[] { "KKPE", "objectEnabled" },
                new[] { "Timeline", "unlistedBool" } })
            {
                var foreign = new Timeline.Interpolable(_item, new Timeline.InterpolableModel { owner = pair[0], id = pair[1] });
                _native.Tracks.Add(foreign);
                foreach (var method in new[] { "timeline.keyframe_set", "timeline.track_set", "timeline.track_remove", "timeline.keyframe_remove" })
                    Throws<NotSupportedException>(() => _bridge.Execute(method, new JObject {
                        ["trackId"] = foreign.GetHashCode(), ["time"] = 0, ["value"] = true, ["enabled"] = false }));
                Check(foreign.keyframes.Count == 0 && foreign.enabled && _native.Tracks.Contains(foreign), "Foreign track changed.");
            }
            Check(_native.RefreshCalls == 0 && _native.UiCalls == 0 && _native.RemoveCalls == 0, "Foreign writes reached mutation.");
        });
        Test("existing editable models remain allowed", () => {
            var guard = typeof(TimelineCommands).GetMethod("RequireEditable", BindingFlags.NonPublic | BindingFlags.Static);
            foreach (var id in new[] { "guideObjectPos", "guideObjectRot", "guideObjectScale" })
                guard.Invoke(null, new object[] { new Timeline.Interpolable(_item, new Timeline.InterpolableModel { id = id }) });
            foreach (var id in new[] { "bonePos", "boneRot", "boneScale", "lastBlendShape" })
                guard.Invoke(null, new object[] { new Timeline.Interpolable(_item, new Timeline.InterpolableModel { owner = "KKPE", id = id }) });
        });
        Test("existing vector track keeps its saved parameter path", () => {
            _model.id = "guideObjectPos";
            _model.Getter = target => new UnityEngine.Vector3(1, 2, 3);
            _model.readParameterFromXml = (target, node) => {
                Check(node.Attributes["guideObjectPath"] != null, "Missing saved native guide path.");
                return target.guideObject;
            };
            _model.writeParameterToXml = (target, writer, value) => writer.WriteAttributeString("guideObjectPath", "");
            Create(kind: "object_position"); Key(1, new JArray(4, 5, 6));
            Check(Track.keyframes[1].value is UnityEngine.Vector3 && ReferenceEquals(Track.parameter, _item.guideObject), "Vector binding/value regressed.");
        });
        Test("existing path-bound model still rejects missing parameter reader", () => {
            _model.id = "guideObjectPos"; _model.Getter = target => new UnityEngine.Vector3(1, 2, 3);
            NoCreate(() => Throws<NotSupportedException>(() => Create(kind: "object_position")));
        });
        Test("playing and stale bindings reject authoring", () => {
            Native.isPlaying = true;
            NoCreate(() => Throws<InvalidOperationException>(() => Create()));
            Native.isPlaying = false; Create(); Key(0, new JValue(true));
            Native.isPlaying = true;
            UnchangedKeys(() => Throws<InvalidOperationException>(() => Key(1, new JValue(false))));
            Native.isPlaying = false;
            Studio.Studio.Instance.dicObjectCtrl[1] = new Studio.OCIItem();
            Throws<InvalidOperationException>(() => Key(1, new JValue(false)));
            Check(Track.keyframes.Count == 1, "Stale write changed keys.");
        });
        Test("key and track removal follow native methods; enabled stays distinct", () => {
            Create(); Key(0, new JValue(false)); Key(1, new JValue(true));
            _bridge.Execute("timeline.track_set", new JObject { ["trackId"] = Track.GetHashCode(), ["enabled"] = false });
            Check(!Track.enabled && _item.treeNodeObject.visible && !(bool)Track.keyframes[0].value, "Track enable flag was confused with visibility.");
            _bridge.Execute("timeline.keyframe_remove", new JObject { ["trackId"] = Track.GetHashCode(), ["time"] = 1 });
            Check(_native.DeleteCalls == 1 && Track.keyframes.Count == 1, "Native deletion not used.");
            _bridge.Execute("timeline.track_remove", new JObject { ["trackId"] = Track.GetHashCode() });
            Check(_native.RemoveCalls == 1 && _native.Tracks.Count == 0, "Native track removal not used.");
        });
        Test("host retains animation tools and includes three native animation operations", () => {
            var host = File.ReadAllText(Path.Combine(args[0], "src/StudioMcp.Host/AnimationTools.cs"));
            Check(Regex.Matches(host, @"\[McpServerTool,").Count == 23 && host.Contains("object_enabled"), "Host contract not updated or tool count changed.");
            foreach (var operation in new[] { "animation.catalog", "character.animation_get", "character.animation_set" })
                Check(host.Contains(operation), "Native animation route missing: " + operation);
        });
        Test("host preserves omitted value and false; explicit null is validated by the live MCP request filter", () => {
            var client = new StudioMcp.Host.BridgeClient();
            var method = typeof(StudioMcp.Host.AnimationTools).GetMethod("TimelineKeyframeSet");
            var parameter = method.GetParameters().Single(p => p.Name == "value");
            Check(parameter.ParameterType == typeof(System.Text.Json.JsonElement?) && parameter.IsOptional,
                "Host schema must avoid serializing an undefined JsonElement default.");
            StudioMcp.Host.AnimationTools.TimelineKeyframeSet(client, "session", 1, 0).GetAwaiter().GetResult();
            Check(!client.LastArgs.ContainsKey("value"), "Omitted value was serialized.");
            using (var boolean = System.Text.Json.JsonDocument.Parse("false"))
                StudioMcp.Host.AnimationTools.TimelineKeyframeSet(client, "session", 1, 0, boolean.RootElement).GetAwaiter().GetResult();
            Check(client.LastArgs["value"].GetValue<bool>() == false, "False became omission or another type.");
        });
        Console.WriteLine($"Object visibility contracts: {_passed} passed, {_failed} failed. Adapter fixtures only; no game execution or native save/reload acceptance.");
        return _failed == 0 ? 0 : 1;
    }
}
