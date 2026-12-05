using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml;
using Newtonsoft.Json.Linq;

// Contract doubles only. No game assemblies, networking, playback or scene persistence.
namespace ModelContextProtocol.Server
{
    public sealed class McpServerToolTypeAttribute : Attribute { }
    public sealed class McpServerToolAttribute : Attribute { }
}
namespace StudioMcp.Host
{
    public sealed class BridgeClient
    {
        public string LastMethod;
        public System.Text.Json.Nodes.JsonObject LastArgs;
        public System.Threading.Tasks.Task<System.Text.Json.Nodes.JsonObject> Call(string method, System.Text.Json.Nodes.JsonObject args = null)
        {
            LastMethod = method; LastArgs = args;
            return System.Threading.Tasks.Task.FromResult(new System.Text.Json.Nodes.JsonObject());
        }
    }
    public static class StudioTools
    {
        internal static System.Text.Json.Nodes.JsonObject Args(object value)
            => System.Text.Json.JsonSerializer.SerializeToNode(value, new System.Text.Json.JsonSerializerOptions {
                DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull }).AsObject();
    }
}
namespace UnityEngine
{
    public class Transform { }
    public class Component { public Transform transform = new Transform(); }
    public class SkinnedMeshRenderer : Component { }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
    }
    public struct Quaternion
    {
        public float x, y, z, w;
        public Quaternion(float x, float y, float z, float w) { this.x = x; this.y = y; this.z = z; this.w = w; }
        public Vector3 eulerAngles => throw new NotSupportedException("Euler math is outside this fixture.");
        public static Quaternion Euler(Vector3 value) => throw new NotSupportedException("Euler math is outside this fixture.");
    }
    public struct Keyframe
    {
        public float time, value, inTangent, outTangent;
        public Keyframe(float time, float value, float inTangent = 0, float outTangent = 0)
        { this.time = time; this.value = value; this.inTangent = inTangent; this.outTangent = outTangent; }
    }
    public class AnimationCurve
    {
        public Keyframe[] keys;
        public int length => keys.Length;
        public AnimationCurve(params Keyframe[] keys) { this.keys = keys; }
        public static AnimationCurve Linear(float t0, float v0, float t1, float v1)
            => new AnimationCurve(new Keyframe(t0, v0, 1, 1), new Keyframe(t1, v1, 1, 1));
        public static AnimationCurve EaseInOut(float t0, float v0, float t1, float v1)
            => new AnimationCurve(new Keyframe(t0, v0), new Keyframe(t1, v1));
    }
    public static class Mathf { public static float Sqrt(float value) => (float)Math.Sqrt(value); }
    public static class Time { public static float timeScale = 1; }
}
namespace Studio
{
    public class ObjectInfo { public int dicKey; }
    public partial class TreeNodeObject { public bool visible = true; }
    public class GuideObject
    {
        public bool enablePos = true, enableRot = true, enableScale = true;
        public UnityEngine.Transform transformTarget = new UnityEngine.Transform();
    }
    public class ObjectCtrlInfo
    {
        public ObjectInfo objectInfo = new ObjectInfo();
        public TreeNodeObject treeNodeObject = new TreeNodeObject();
        public GuideObject guideObject = new GuideObject();
    }
    public class OCIItem : ObjectCtrlInfo { }
    public class OCIFolder : ObjectCtrlInfo { }
    public class OCILight : ObjectCtrlInfo { }
    public class Studio
    {
        public static Studio Instance = new Studio();
        public Dictionary<int, ObjectCtrlInfo> dicObjectCtrl = new Dictionary<int, ObjectCtrlInfo>();
    }
}
namespace BepInEx
{
    public class PluginInfo { public object Instance; }
}
namespace BepInEx.Bootstrap
{
    public static class Chainloader
    {
        public static Dictionary<string, BepInEx.PluginInfo> PluginInfos = new Dictionary<string, BepInEx.PluginInfo>();
    }
}
namespace StudioMcp.Bridge
{
    internal sealed partial class Plugin
    {
        public static Plugin Instance;
        public bool SceneRestoring;
        public SceneCommands Scene = new SceneCommands();
        public CharacterCommands Characters = new CharacterCommands();
        public PoseEditorCommands PoseEditor = new PoseEditorCommands();
    }
    internal sealed partial class SceneCommands
    {
        internal Studio.ObjectCtrlInfo GetObject(int id) => Studio.Studio.Instance.dicObjectCtrl[id];
        internal static float Number(JToken value)
        {
            if (value == null || (value.Type != JTokenType.Float && value.Type != JTokenType.Integer))
                throw new ArgumentException("Numeric token required.");
            var result = (float)value;
            if (float.IsNaN(result) || float.IsInfinity(result)) throw new ArgumentException("Finite number required.");
            return result;
        }
        internal static UnityEngine.Vector3 Vector(JToken value)
        {
            var values = value as JArray;
            if (values == null || values.Count != 3) throw new ArgumentException("vec3 required.");
            return new UnityEngine.Vector3(Number(values[0]), Number(values[1]), Number(values[2]));
        }
        internal static JArray Json(UnityEngine.Vector3 value) => new JArray(value.x, value.y, value.z);
    }
    internal sealed class CharacterCommands
    {
        internal Studio.GuideObject Control(int objectId, string mode, int controlId)
            => throw new NotSupportedException("Character control resolution is outside this fixture.");
    }
    internal sealed class PoseEditorCommands
    {
        internal sealed class Fk { public bool active = false; public Studio.GuideObject guideObject = null; }
        internal static Fk NativeFk(object editor, UnityEngine.Transform bone) => null;
        internal object Controller(Studio.ObjectCtrlInfo target) => throw new NotSupportedException();
        internal UnityEngine.Transform Bone(Studio.ObjectCtrlInfo target, int id) => throw new NotSupportedException();
        internal object BlendRenderer(Studio.ObjectCtrlInfo target, int id, out object blends, out UnityEngine.SkinnedMeshRenderer renderer)
            => throw new NotSupportedException();
        internal static int ShapeIndex(UnityEngine.SkinnedMeshRenderer renderer, string name) => throw new NotSupportedException();
        internal static int[] SavedShapeIndices(object wrapper, UnityEngine.SkinnedMeshRenderer renderer, string name) => throw new NotSupportedException();
        internal static string PathFrom(UnityEngine.Transform root, UnityEngine.Transform child)
        {
            if (!ReferenceEquals(root, child)) throw new NotSupportedException();
            return "";
        }
        internal void Flush(Studio.ObjectCtrlInfo target) => throw new NotSupportedException();
    }
}
namespace Timeline
{
    public class InterpolableModel
    {
        public string owner = "Timeline", id = "objectEnabled";
        public object parameter;
        public bool useOciInHash = true;
        public Func<Studio.ObjectCtrlInfo, XmlNode, object> readParameterFromXml;
        public Action<Studio.ObjectCtrlInfo, XmlTextWriter, object> writeParameterToXml;
        public Func<Studio.ObjectCtrlInfo, object> Getter = target => target.treeNodeObject.visible;
        public bool IsCompatibleWithTarget(Studio.ObjectCtrlInfo target) => target != null && !(target is Studio.OCILight);
    }
    public class Interpolable : InterpolableModel
    {
        public readonly Studio.ObjectCtrlInfo oci;
        public readonly SortedList<float, Keyframe> keyframes = new SortedList<float, Keyframe>();
        public bool enabled = true;
        public string alias = "", name = "Enabled";
        public Interpolable(Studio.ObjectCtrlInfo target, InterpolableModel model) : this(target, model.parameter, model) { }
        public Interpolable(Studio.ObjectCtrlInfo target, object binding, InterpolableModel model)
        {
            owner = model.owner; id = model.id; parameter = binding; useOciInHash = model.useOciInHash;
            oci = useOciInHash ? target : null;
            readParameterFromXml = model.readParameterFromXml; writeParameterToXml = model.writeParameterToXml;
            Getter = model.Getter;
        }
        public object GetValue() => Getter(oci);
        public override int GetHashCode() => HashCode.Combine(owner, id, parameter, oci);
    }
    public class Keyframe
    {
        public object value;
        public readonly Interpolable parent;
        public UnityEngine.AnimationCurve curve;
        public Keyframe(object value, Interpolable parent, UnityEngine.AnimationCurve curve)
        { this.value = value; this.parent = parent; this.curve = curve; }
    }
    public class Timeline
    {
        public sealed class Input { public string text; }
        public static Timeline _self;
        public static bool isPlaying;
        public static float playbackTime, duration = 10;
        public int _desiredFrameRate = 30;
        public Input _frameRateInputField = new Input();
        public void UpdateDesiredFrameRate(string unused) { _desiredFrameRate = int.Parse(_frameRateInputField.text); }
        public readonly List<InterpolableModel> _interpolableModelsList = new List<InterpolableModel>();
        public readonly List<Interpolable> Tracks = new List<Interpolable>();
        public int ReadCalls, RefreshCalls, UiCalls, DeleteCalls, RemoveCalls;
        public string LastBindingXml;
        public static IEnumerable<Interpolable> GetAllInterpolables(bool unused) => _self.Tracks;
        public void ReadInterpolable(XmlNode node, List<KeyValuePair<int, Studio.ObjectCtrlInfo>> dictionary, Studio.ObjectCtrlInfo target, object group)
        {
            ReadCalls++;
            LastBindingXml = node.OuterXml;
            var model = _interpolableModelsList.Single(m => m.owner == node.Attributes["owner"].Value && m.id == node.Attributes["id"].Value);
            var track = model.readParameterFromXml == null ? new Interpolable(target, model)
                : new Interpolable(target, model.readParameterFromXml(target, node), model);
            track.alias = node.Attributes["alias"]?.Value ?? "";
            Tracks.Add(track);
        }
        public static void RefreshInterpolablesList() { _self.RefreshCalls++; }
        public void UpdateGrid() { UiCalls++; }
        public void UpdateKeyframeWindow(bool unused) { UiCalls++; }
        public void RemoveInterpolable(Interpolable track) { RemoveCalls++; Tracks.Remove(track); }
        public void DeleteKeyframes(IEnumerable<KeyValuePair<float, Keyframe>> selection, bool unused)
        {
            DeleteCalls++;
            foreach (var pair in selection) pair.Value.parent.keyframes.Remove(pair.Key);
        }
    }
}
