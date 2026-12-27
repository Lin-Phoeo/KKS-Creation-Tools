using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using KKAPI.Studio.SaveLoad;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using WebSocketSharp;
using WebSocketSharp.Server;

namespace StudioMcp.Bridge
{
    [BepInPlugin("com.tomtom.studiomcp", "Studio MCP Bridge", "0.2.2")]
    [BepInProcess("CharaStudio.exe")]
    [BepInDependency(PluginAccess.PoseEditorId, BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency(PluginAccess.TimelineId, BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency(VideoExportCommands.ProviderId, BepInDependency.DependencyFlags.SoftDependency)]
    public sealed class Plugin : BaseUnityPlugin
    {
        internal static Plugin Instance;
        private readonly Queue<Work> _pending = new Queue<Work>();
        private readonly Dictionary<string, string> _completed = new Dictionary<string, string>();
        private readonly Queue<string> _completionOrder = new Queue<string>();
        private readonly HashSet<string> _inflight = new HashSet<string>();
        private WebSocketServer _server;
        private ConfigEntry<bool> _allowWrites;
        private string _token;
        private bool _originalBackground;
        internal SceneCommands Scene;
        internal MaterialCommands Materials;
        internal CaptureCommands Capture;
        internal RenderCommands Rendering;
        internal ToneCommands Tone;
        internal BatchCommands Batches;
        internal CharacterCommands Characters;
        internal PoseEditorCommands PoseEditor;
        internal TimelineCommands Timeline;
        internal VideoExportCommands VideoExport;
        internal HierarchyCommands Hierarchy;
        internal string Session = Guid.NewGuid().ToString("N");
        internal string OutputRoot;
        internal bool SceneRestoring { get; private set; }
        internal string SceneRestoreError { get; private set; }
        private int _restoreGeneration;
        internal bool WritesEnabled => _allowWrites.Value
            || Environment.GetEnvironmentVariable("STUDIOMCP_ALLOW_WRITES") == "1";

        private sealed class Work
        {
            internal JObject Request;
            internal Action<string> Reply;
            internal DateTime Expires;
        }

        private void Awake()
        {
            Instance = this;
#if KK
            const int defaultPort = 8847;
#else
            const int defaultPort = 8846;
#endif
            var port = Config.Bind("Server", "Port", defaultPort).Value;
            _token = Config.Bind("Server", "Token", Guid.NewGuid().ToString("N")).Value;
            _allowWrites = Config.Bind("Server", "AllowWrites", false);
            OutputRoot = Path.Combine(Path.Combine(Paths.GameRootPath, "UserData"), "StudioMCP");
            Directory.CreateDirectory(OutputRoot);
            Scene = new SceneCommands(this);
            Materials = new MaterialCommands(this);
            Capture = new CaptureCommands(this);
            Rendering = new RenderCommands();
            Tone = new ToneCommands();
            StudioSaveLoadApi.RegisterExtraBehaviour<BridgeSceneController>("com.tomtom.studiomcp.scene");
            Batches = new BatchCommands(this);
            Characters = new CharacterCommands(this);
            PoseEditor = new PoseEditorCommands(this);
            Timeline = new TimelineCommands(this);
            VideoExport = new VideoExportCommands(this);
            Hierarchy = new HierarchyCommands(this);
            _originalBackground = Application.runInBackground;
            Application.runInBackground = true;
            StudioSaveLoadApi.SceneLoad += SceneLoaded;
            _server = new WebSocketServer("ws://127.0.0.1:" + port);
            _server.AddWebSocketService<BridgeSocket>("/bridge");
            _server.Start();
            File.WriteAllText(Path.Combine(OutputRoot, "connection.json"), new JObject
            {
                ["url"] = "ws://127.0.0.1:" + port + "/bridge", ["token"] = _token,
                ["processId"] = System.Diagnostics.Process.GetCurrentProcess().Id,
                ["gameRoot"] = Paths.GameRootPath,
                ["processStartedUtc"] = System.Diagnostics.Process.GetCurrentProcess().StartTime.ToUniversalTime().ToString("o"),
                ["bridgeVersion"] = Info.Metadata.Version.ToString(),
                ["game"] = defaultPort == 8846 ? "KKS" : "KK"
            }.ToString());
            Logger.LogInfo("Bridge listening on loopback port " + port + "; writes=" + WritesEnabled);
        }

        private void SceneLoaded(object sender, SceneLoadEventArgs args)
        {
            Session = Guid.NewGuid().ToString("N");
            Batches.Clear();
            SceneRestoring = true;
            SceneRestoreError = null;
            StartCoroutine(WaitForSceneProviders(++_restoreGeneration));
        }

        private IEnumerator WaitForSceneProviders(int generation)
        {
            // Installed Timeline 1.5.6 defers its scene bindings by 20 frames.
            for (var i = 0; i < 24; i++) yield return null;
            var deadline = Time.realtimeSinceStartup + 30;
            while (_restoreGeneration == generation && Studio.Studio.Instance != null
                && Studio.Studio.Instance.dicObjectCtrl.Values.OfType<Studio.OCIChar>().Any(c => !c.charInfo.loadEnd))
            {
                if (Time.realtimeSinceStartup > deadline)
                {
                    SceneRestoreError = "Character loading did not finish; inspect the scene before writing.";
                    yield break;
                }
                yield return null;
            }
            if (_restoreGeneration == generation)
            {
                try { Timeline.ApplyPendingFrameRate(); SceneRestoring = false; }
                catch (Exception error) { SceneRestoreError = "Timeline settings restore failed: " + error.GetBaseException().Message; }
            }
        }

        internal void Accept(string message, Action<string> reply)
        {
            string id = null;
            try
            {
                if (message.Length > 256 * 1024) throw new ArgumentException("Request is too large.");
                var request = JObject.Parse(message);
                id = (string)request["id"];
                if (string.IsNullOrEmpty(id) || id.Length > 80) throw new ArgumentException("A request id is required.");
                if (!string.Equals((string)request["token"], _token, StringComparison.Ordinal))
                    throw new UnauthorizedAccessException("Invalid bridge token.");
                lock (_pending)
                {
                    string cached;
                    if (_completed.TryGetValue(id, out cached)) { reply(cached); return; }
                    if (_inflight.Contains(id)) throw new InvalidOperationException("Request is already in progress.");
                    if (_pending.Count >= 32) throw new InvalidOperationException("Bridge queue is full.");
                    _inflight.Add(id);
                    _pending.Enqueue(new Work { Request = request, Reply = reply, Expires = DateTime.UtcNow.AddSeconds(30) });
                }
            }
            catch (Exception error) { reply(Error(id, error).ToString(Formatting.None)); }
        }

        private void Update()
        {
            VideoExport.Tick();
            var budget = System.Diagnostics.Stopwatch.StartNew();
            for (var count = 0; count < 8 && budget.ElapsedMilliseconds < 4; count++)
            {
                Work work;
                lock (_pending) { if (_pending.Count == 0) break; work = _pending.Dequeue(); }
                var id = (string)work.Request["id"];
                JObject response;
                try
                {
                    if (DateTime.UtcNow > work.Expires) throw new TimeoutException("Request expired before execution.");
                    var method = (string)work.Request["method"];
                    var args = work.Request["args"] as JObject ?? new JObject();
                    if (VideoExport.Busy && ((IsWrite(method) && method != "video_export.cancel")
                        || method == "capture.start" || method == "dof_compat.snapshot"))
                        throw new InvalidOperationException("Video export is in progress or requires recovery; scene writes and captures are blocked.");
                    if (IsWrite(method))
                    {
                        if (!WritesEnabled) throw new UnauthorizedAccessException("Writes are disabled in bridge configuration.");
                        if (SceneRestoring) throw new InvalidOperationException(SceneRestoreError ?? "Scene providers are still restoring; wait before writing.");
                        if ((string)args["sceneSession"] != Session) throw new InvalidOperationException("Scene session changed; inspect the scene again.");
                        if (Capture.Busy && method != "video_export.cancel") throw new InvalidOperationException("Capture is in progress; scene writes are temporarily blocked.");
                        if (!method.StartsWith("batch.", StringComparison.Ordinal)) Batches.Clear();
                    }
                    var result = Dispatch(method, args);
                    response = new JObject { ["id"] = id, ["ok"] = true, ["result"] = result };
                }
                catch (Exception error)
                {
                    var invoked = error as System.Reflection.TargetInvocationException;
                    response = Error(id, invoked?.InnerException ?? error);
                }
                var json = response.ToString(Formatting.None);
                lock (_pending)
                {
                    _inflight.Remove(id);
                    // Large read-only image responses are retrievable by job id; don't duplicate them in the RPC cache.
                    if (json.Length < 65536)
                    {
                        _completed[id] = json;
                        _completionOrder.Enqueue(id);
                    }
                    while (_completionOrder.Count > 128) _completed.Remove(_completionOrder.Dequeue());
                }
                try { work.Reply(json); } catch (Exception error) { Logger.LogWarning(error.Message); }
            }
        }

        internal JToken Dispatch(string method, JObject args)
        {
            if (method == "status") return new JObject
            {
                ["sceneSession"] = Session, ["ready"] = Studio.Studio.Instance != null && !SceneRestoring,
                ["sceneRestoring"] = SceneRestoring, ["sceneRestoreError"] = SceneRestoreError,
                ["writesEnabled"] = WritesEnabled, ["captureBusy"] = Capture.Busy,
                ["videoExportBusy"] = VideoExport.Busy,
                ["plugins"] = new JArray(Chainloader.PluginInfos.Values.Where(p =>
                    p.Metadata.Name.IndexOf("Material", StringComparison.OrdinalIgnoreCase) >= 0
                    || p.Metadata.Name.IndexOf("Screencap", StringComparison.OrdinalIgnoreCase) >= 0
                    || p.Metadata.GUID == PluginAccess.PoseEditorId || p.Metadata.GUID == PluginAccess.TimelineId
                    || p.Metadata.GUID == "com.tomtom.studiomcp" || p.Metadata.GUID == VideoExportCommands.ProviderId).Select(p => new JObject
                { ["id"] = p.Metadata.GUID, ["name"] = p.Metadata.Name, ["version"] = p.Metadata.Version.ToString() })),
                ["materialEditor"] = Materials.Available, ["screencap"] = Capture.Available,
                ["depthCapture"] = Capture.DepthAvailable, ["captureOptions"] = Capture.Capabilities,
                ["characterControls"] = true, ["poseEditor"] = new JObject { ["available"] = PoseEditorCommands.Available },
                ["timeline"] = TimelineCommands.State()
            };
            if (HierarchyCommands.Handles(method)) return Hierarchy.Execute(method, args);
            if (method == "animation.catalog") return NativeAnimationCommands.Catalog(args);
            if (method == "character.animation_get") return NativeAnimationCommands.Get(Characters.GetCharacter((int)args["objectId"]));
            if (method == "character.animation_set") return NativeAnimationCommands.Set(Characters.GetCharacter((int)args["objectId"]), args);
            if (method.StartsWith("character.face_", StringComparison.Ordinal) || method.StartsWith("character.gaze_", StringComparison.Ordinal))
            {
#if KKS
                if (args["objectId"] == null || args["objectId"].Type != JTokenType.Integer || (long)args["objectId"] < 0 || (long)args["objectId"] > int.MaxValue)
                    throw new ArgumentException("objectId must be a non-negative integer.");
                var character = Characters.GetCharacter((int)args["objectId"]);
                switch (method)
                {
                    case "character.face_catalog": return CharacterFaceCommands.Catalog(character);
                    case "character.face_get": return CharacterFaceCommands.Face(character);
                    case "character.face_set": return CharacterFaceCommands.SetFace(character, args);
                    case "character.gaze_get": return CharacterFaceCommands.Gaze(character);
                    case "character.gaze_set": return CharacterFaceCommands.SetGaze(character, args);
                }
#endif
                throw new NotSupportedException("This face/gaze operation requires the KKS bridge.");
            }
            if (method.StartsWith("video_export.", StringComparison.Ordinal)) return VideoExport.Execute(method, args);
            if (method.StartsWith("character.", StringComparison.Ordinal)) return Characters.Execute(method, args);
            if (method.StartsWith("pose.", StringComparison.Ordinal)) return PoseEditor.Execute(method, args);
            if (method.StartsWith("timeline.", StringComparison.Ordinal)) return Timeline.Execute(method, args);
            if (method.StartsWith("me.", StringComparison.Ordinal)) return Materials.Execute(method, args);
            if (method.StartsWith("capture.", StringComparison.Ordinal))
            {
                if (method == "capture.start" && SceneRestoring) throw new InvalidOperationException("Scene providers are restoring; capture is not ready.");
                return Capture.Execute(method, args);
            }
            if (method.StartsWith("batch.", StringComparison.Ordinal)) return Batches.Execute(method, args);
            if (method == "render.get") return Rendering.State();
            if (method == "render.diagnostics") return Rendering.Diagnostics();
            if (method == "render.set") return Rendering.Apply((JObject)args["values"]);
            if (method == "skybox.bind") return Rendering.BindSky(args);
            if (method == "tonemap.get") return Tone.State();
            if (method == "tonemap.set") return Tone.Apply(args["values"] as JObject);
            if (method == "native_effects.get") return NativeEffectsCommands.State();
            if (method == "native_effects.set") return NativeEffectsCommands.Apply((JObject)args["values"]);
            if (method == "dof_compat.get") return DofCompatibilityCommands.State();
            if (method == "dof_compat.set") return DofCompatibilityCommands.Apply(args);
            if (method == "dof_compat.snapshot") return DofCompatibilityCommands.Snapshot(OutputRoot, Capture.Busy);
            if (method == "native_sky.get") return NativeEffectsCommands.SkyState();
            if (method == "native_sky.set") return NativeEffectsCommands.SkyApply(args);
            return Scene.Execute(method, args);
        }

        internal static bool IsWrite(string method)
        {
            return method == "video_export.start" || method == "video_export.cancel"
                || method == "scene.add_item" || method == "scene.add_character" || method == "scene.checkpoint"
                || method == "scene.restore" || method == "object.set_transform" || method == "camera.set"
                || method == "camera.slot_save" || method == "camera.slot_load"
                || method == "scene.add_light" || method == "light.set" || method == "me.shader"
                || method == "me.set" || method == "me.reset" || method == "me.import_texture" || method == "me.texture_transform"
                || method == "me.render_queue"
                || method == "render.set" || method == "skybox.bind" || method == "native_effects.set" || method == "native_sky.set"
                || method == "object.set_visible" || method == "tonemap.set" || method == "dof_compat.set"
                || method == "scene.add_folder" || method == "object.set_parent"
                || method == "character.kinematics" || method == "character.control_set" || method == "character.animation_set"
                || method == "character.face_set" || method == "character.gaze_set"
                || method == "pose.bone_set" || method == "pose.bone_reset" || method == "pose.blendshape_set" || method == "pose.blendshape_reset"
                || method == "timeline.control" || method == "timeline.settings" || method == "timeline.track_create"
                || method == "timeline.track_set" || method == "timeline.track_remove" || method == "timeline.keyframe_set" || method == "timeline.keyframe_remove"
                || method.StartsWith("batch.", StringComparison.Ordinal);
        }

        private static JObject Error(string id, Exception error) => new JObject
        { ["id"] = id, ["ok"] = false, ["error"] = new JObject
          { ["type"] = error.GetType().Name, ["message"] = error.Message } };

        private void OnDestroy()
        {
            VideoExport?.Dispose();
            StudioSaveLoadApi.SceneLoad -= SceneLoaded;
            _server?.Stop();
            if (!_originalBackground) Application.runInBackground = false;
            Instance = null;
        }
    }

    internal sealed class BridgeSocket : WebSocketBehavior
    {
        protected override void OnMessage(MessageEventArgs args)
        {
            if (!args.IsText) return;
            Plugin.Instance.Accept(args.Data, response => SendAsync(response, null));
        }
    }
}
