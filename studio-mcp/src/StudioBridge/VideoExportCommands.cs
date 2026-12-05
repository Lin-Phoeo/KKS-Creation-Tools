using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace StudioMcp.Bridge
{
    // Contract: installed KKS VideoExport 2.1.1, not a best-effort reflection adapter.
    internal sealed partial class VideoExportCommands
    {
        internal const string ProviderId = "com.joan6694.illusionplugins.videoexport";
        internal const string ProviderSha256 = "ed153538b453b5dc72dc4fddc51f4e68fbe770cf00669f4874ad3d509e6a72a7";
        internal const string ProviderMvid = "b96e2375-0da3-4ce6-b68b-0942b9aec55a";
        internal const string TimelineSha256 = "c34eb9b0ef35bf02928cb475f16f28a529a2a07f97c2550c2ce2098353504e7a";
        private readonly Plugin _plugin;
        private readonly Dictionary<string, JObject> _jobs = new Dictionary<string, JObject>();
        private readonly Queue<string> _order = new Queue<string>();
        private Native _api;
        private TimelineApi _timelineApi;
        private Job _active;
        private string _lastJobId;
        private bool _recoveryRequired;
        partial void AttachCaptureObserver(object builtin);
        partial void DetachCaptureObserver();

        internal void Dispose() { DetachCaptureObserver(); }

        private sealed class Native
        {
            internal readonly BaseUnityPlugin Instance;
            internal readonly Dictionary<string, FieldInfo> Fields = new Dictionary<string, FieldInfo>();
            internal readonly object Builtin;
            internal readonly int BuiltinIndex;
            internal readonly FieldInfo Scale, Mode, Format;
            internal readonly MethodInfo Record, Stop;
            internal readonly PropertyInfo Recording, Frame, Time, Limit;
            internal readonly PropertyInfo Size;

            internal Native(BaseUnityPlugin instance)
            {
                Instance = instance;
                var type = instance.GetType();
                foreach (var name in new[] { "_fps", "_exportFps", "_selectedPlugin", "_prewarmLoopCount" })
                    Fields.Add(name, Field(type, name, typeof(int)));
                foreach (var name in new[] { "_autoGenerateVideo", "_limitDuration", "_resize", "_realignTimeline",
                    "_closeWhenDone", "_parallelScreenshotEncoding", "_includeAudio", "_startOnNextClick",
                    "_generatingVideo", "_breakRecording", "_timelinePresent" })
                    Fields.Add(name, Field(type, name, typeof(bool)));
                Fields.Add("_limitDurationNumber", Field(type, "_limitDurationNumber", typeof(float)));
                Fields.Add("_tempDateTime", Field(type, "_tempDateTime", typeof(string)));
                Fields.Add("_globalFramesFolder", Field(type, "_globalFramesFolder", typeof(ConfigEntry<string>)));
                Fields.Add("_outputFolder", Field(type, "_outputFolder", typeof(ConfigEntry<string>)));
                Fields.Add("_ffmpegProcessMaster", Field(type, "_ffmpegProcessMaster", typeof(Process)));
                Fields.Add("_ffmpegProcessSlave", Field(type, "_ffmpegProcessSlave", typeof(Process)));
                Fields.Add("_selectedLimitDuration", Field(type, "_selectedLimitDuration",
                    EnumType(type, "VideoExport.VideoExport+LimitDurationType", "Frames")));
                Fields.Add("_selectedUpdateDynamicBones", Field(type, "_selectedUpdateDynamicBones",
                    EnumType(type, "VideoExport.VideoExport+UpdateDynamicBonesType", "Default")));
                Fields.Add("_selectedExtension", Field(type, "_selectedExtension",
                    EnumType(type, "VideoExport.VideoExtensions.ExtensionsType", "MKV")));
                var screenshot = type.Assembly.GetType("VideoExport.ScreenshotPlugins.IScreenshotPlugin", true);
                Fields.Add("_screenshotPlugins", Field(type, "_screenshotPlugins", typeof(List<>).MakeGenericType(screenshot)));
                var providers = (IList)Get("_screenshotPlugins");
                for (var i = 0; i < providers.Count; i++)
                {
                    var candidate = providers[i];
                    if (candidate == null || candidate.GetType().Assembly != type.Assembly
                        || candidate.GetType().FullName != "VideoExport.ScreenshotPlugins.Builtin") continue;
                    if (Builtin != null) throw new NotSupportedException("Ambiguous native Builtin capture provider.");
                    Builtin = candidate;
                    BuiltinIndex = i;
                }
                if (Builtin == null) throw new NotSupportedException("VideoExport Builtin capture is not initialized yet.");
                var builtinType = Builtin.GetType();
                Scale = Field(builtinType, "_scaleFactor", typeof(float));
                Mode = Field(builtinType, "_captureMode",
                    EnumType(type, "VideoExport.ScreenshotPlugins.Builtin+CaptureMode", "Normal"));
                Format = Field(builtinType, "_imageFormat", EnumType(type, "VideoExport.VideoExport+ImgFormat", "PNG"));
                Size = Property(builtinType, "currentSize", typeof(Vector2));
                Record = Method(type, "RecordVideo");
                Stop = Method(type, "StopRecording");
                Recording = Property(type, "isRecording", typeof(bool));
                Frame = Property(type, "currentRecordingFrame", typeof(int));
                Time = Property(type, "currentRecordingTime", typeof(double));
                Limit = Property(type, "recordingFrameLimit", typeof(int));
            }

            internal object Get(string name) { return Fields[name].GetValue(Instance); }
            internal void Set(string name, object value) { Fields[name].SetValue(Instance, value); }
            internal bool IsRecording { get { return (bool)Recording.GetValue(Instance, null); } }
            internal bool Busy
            {
                get
                {
                    return IsRecording || (bool)Get("_generatingVideo") || (bool)Get("_startOnNextClick")
                        || ProcessRunning(Get("_ffmpegProcessMaster")) || ProcessRunning(Get("_ffmpegProcessSlave"));
                }
            }
            private static bool ProcessRunning(object value)
            {
                if (value == null) return false;
                try { return !((Process)value).HasExited; }
                catch (InvalidOperationException) { return false; }
            }
            private static FieldInfo Field(Type type, string name, Type valueType)
            {
                var field = type.GetField(name, BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly);
                if (field == null || field.FieldType != valueType)
                    throw new NotSupportedException("VideoExport contract mismatch: " + type.FullName + "." + name);
                return field;
            }
            private static Type EnumType(Type owner, string name, string member)
            {
                var type = owner.Assembly.GetType(name, true);
                if (!type.IsEnum || !Enum.IsDefined(type, member)) throw new NotSupportedException("Unsupported enum: " + name);
                return type;
            }
            private static MethodInfo Method(Type type, string name)
            {
                var method = type.GetMethod(name, BindingFlags.Public | BindingFlags.Instance, null, Type.EmptyTypes, null);
                if (method == null || method.ReturnType != typeof(void) || method.IsGenericMethod)
                    throw new NotSupportedException("VideoExport method mismatch: " + name);
                return method;
            }
            private static PropertyInfo Property(Type type, string name, Type valueType)
            {
                var property = type.GetProperty(name, BindingFlags.Public | BindingFlags.Instance);
                if (property == null || property.PropertyType != valueType || property.GetGetMethod() == null
                    || property.GetIndexParameters().Length != 0)
                    throw new NotSupportedException("VideoExport property mismatch: " + name);
                return property;
            }
        }

        private sealed class TimelineApi
        {
            internal readonly Type Type;
            internal readonly MethodInfo Pause, Estimate, Tracks;
            internal readonly PropertyInfo Time;
            internal readonly FieldInfo TrackId;
            internal TimelineApi(Type type)
            {
                Type = type;
                Pause = type.GetMethod("Pause", BindingFlags.Public | BindingFlags.Static, null, System.Type.EmptyTypes, null);
                Estimate = type.GetMethod("EstimateRealDuration", BindingFlags.Public | BindingFlags.Static, null, System.Type.EmptyTypes, null);
                Tracks = type.GetMethod("GetAllInterpolables", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(bool) }, null);
                Time = type.GetProperty("playbackTime", BindingFlags.Public | BindingFlags.Static);
                var model = type.Assembly.GetType("Timeline.InterpolableModel", true);
                TrackId = model.GetField("id", BindingFlags.Public | BindingFlags.Instance);
                var track = type.Assembly.GetType("Timeline.Interpolable", true);
                if (Pause == null || Pause.ReturnType != typeof(void) || Estimate == null || Estimate.ReturnType != typeof(float)
                    || Tracks == null || Tracks.ReturnType != typeof(IEnumerable<>).MakeGenericType(track)
                    || Time == null || Time.PropertyType != typeof(float) || Time.GetGetMethod() == null
                    || TrackId == null || TrackId.FieldType != typeof(string))
                    throw new NotSupportedException("Installed Timeline public contract differs from the inspected 1.5.6.");
            }
        }

        private sealed class Job
        {
            internal Native Api;
            internal JObject Record;
            internal readonly Dictionary<string, object> Before = new Dictionary<string, object>();
            internal object Scale, Mode, Format;
            internal int CaptureRate, TargetRate, VSync, Frames, Width, Height;
            internal DynamicBone[] Bones;
            internal float[] BoneRates;
            internal DynamicBone_Ver02[] Bones2;
            internal float[] BoneRates2;
            internal DateTime Deadline;
            internal bool CancelRequested;
            internal string Failure;
            internal TimelineApi Timeline;
            internal readonly JArray FrameTimes = new JArray();
            internal string TraceError;
        }

        internal VideoExportCommands(Plugin plugin) { _plugin = plugin; }

        private Native Resolve(out string reason)
        {
            reason = null;
#if KK
            reason = "This exact VideoExport contract is KKS-only.";
            return null;
#else
            PluginInfo info;
            if (!Chainloader.PluginInfos.TryGetValue(ProviderId, out info) || info.Instance == null)
            { reason = "VideoExport is not loaded."; return null; }
            if (_api != null && ReferenceEquals(_api.Instance, info.Instance)) return _api;
            try
            {
                var type = info.Instance.GetType();
                var assembly = type.Assembly;
                if (type.FullName != "VideoExport.VideoExport" || assembly.GetName().Name != "VideoExport"
                    || assembly.GetName().Version != new Version(2, 1, 1, 0)
                    || assembly.ManifestModule.ModuleVersionId != new Guid(ProviderMvid))
                    throw new NotSupportedException("Only the inspected KKS VideoExport 2.1.1.0 binary is supported.");
                using (var input = File.OpenRead(assembly.Location))
                using (var sha = SHA256.Create())
                    if (BitConverter.ToString(sha.ComputeHash(input)).Replace("-", "").ToLowerInvariant() != ProviderSha256)
                        throw new NotSupportedException("VideoExport SHA-256 differs from the inspected contract.");
                _api = new Native(info.Instance);
                return _api;
            }
            catch (Exception error) { reason = error.GetBaseException().Message; return null; }
#endif
        }

        internal bool Busy
        {
            get
            {
                if (_active != null || _recoveryRequired) return true;
                string reason;
                var api = Resolve(out reason);
                return api != null && api.Busy;
            }
        }

        private TimelineApi ResolveTimeline()
        {
            PluginInfo info;
            if (!Chainloader.PluginInfos.TryGetValue("com.joan6694.illusionplugins.timeline", out info) || info.Instance == null)
                throw new NotSupportedException("Timeline is not loaded.");
            var type = info.Instance.GetType();
            if (_timelineApi != null && _timelineApi.Type == type) return _timelineApi;
            if (type.FullName != "Timeline.Timeline" || type.Assembly.GetName().Version != new Version(1, 5, 6, 0)
                || type.Assembly.ManifestModule.ModuleVersionId != new Guid("4cd3de83-ae5e-4851-bf1a-1f89d239e1c6"))
                throw new NotSupportedException("Timeline mode requires the inspected KKS Timeline 1.5.6.");
            using (var input = File.OpenRead(type.Assembly.Location))
            using (var sha = SHA256.Create())
                if (BitConverter.ToString(sha.ComputeHash(input)).Replace("-", "").ToLowerInvariant() != TimelineSha256)
                    throw new NotSupportedException("Timeline SHA-256 differs from the inspected contract.");
            return _timelineApi = new TimelineApi(type);
        }

        internal JToken Execute(string method, JObject args)
        {
            if (method == "video_export.get") return State();
            if (method == "video_export.status")
            {
                JObject record;
                var id = (string)args["jobId"];
                if (id == null || !_jobs.TryGetValue(id, out record)) throw new ArgumentException("Unknown video export job.");
                return record.DeepClone();
            }
            if (method != "video_export.start" && method != "video_export.cancel")
                throw new ArgumentException("Unknown video export method.");
            if ((string)args["sceneSession"] != _plugin.Session) throw new InvalidOperationException("Scene session changed.");
            if (method == "video_export.start") return Start(args);
            var jobId = (string)args["jobId"];
            JObject previous;
            if (jobId == null || !_jobs.TryGetValue(jobId, out previous)) throw new ArgumentException("Unknown video export job.");
            if ((string)previous["sceneSession"] != _plugin.Session) throw new InvalidOperationException("Job belongs to a previous scene.");
            if (_active != null && (string)_active.Record["jobId"] == jobId) RequestStop("client_cancel");
            return previous.DeepClone();
        }

        private JObject State()
        {
            string reason;
            var api = Resolve(out reason);
            var result = new JObject
            {
                ["sceneSession"] = _plugin.Session, ["available"] = api != null, ["reason"] = reason,
                ["contract"] = "KKS-VideoExport-2.1.1-png", ["runtimeVerified"] = false,
                ["sceneRestoring"] = _plugin.SceneRestoring,
                ["recoveryRequired"] = _recoveryRequired, ["activeJobId"] = _active == null ? null : (string)_active.Record["jobId"],
                ["lastJobId"] = _lastJobId,
                ["supportedOutput"] = "png_sequence", ["captureSource"] = "Builtin/Normal",
                ["losslessVideoSupported"] = false, ["screenWidth"] = Screen.width, ["screenHeight"] = Screen.height,
                ["modes"] = new JArray("timeline", "frames")
            };
            if (api == null) return result;
            result["busy"] = Busy;
            result["isRecording"] = api.IsRecording;
            result["currentRecordingFrame"] = (int)api.Frame.GetValue(api.Instance, null);
            result["currentRecordingTime"] = (double)api.Time.GetValue(api.Instance, null);
            result["recordingFrameLimit"] = (int)api.Limit.GetValue(api.Instance, null);
            var config = new JObject();
            foreach (var name in new[] { "_fps", "_exportFps", "_selectedPlugin", "_autoGenerateVideo", "_limitDuration",
                "_selectedLimitDuration", "_limitDurationNumber", "_selectedExtension", "_resize", "_realignTimeline",
                "_prewarmLoopCount", "_closeWhenDone", "_parallelScreenshotEncoding", "_includeAudio", "_breakRecording" })
            {
                var value = api.Get(name);
                config[name.Substring(1)] = value.GetType().IsEnum ? new JValue(value.ToString()) : JToken.FromObject(value);
            }
            config["framesFolder"] = ((ConfigEntry<string>)api.Get("_globalFramesFolder")).Value;
            config["outputFolder"] = ((ConfigEntry<string>)api.Get("_outputFolder")).Value;
            config["builtinScale"] = (float)api.Scale.GetValue(api.Builtin);
            config["builtinMode"] = api.Mode.GetValue(api.Builtin).ToString();
            config["builtinFormat"] = api.Format.GetValue(api.Builtin).ToString();
            var providers = (IList)api.Get("_screenshotPlugins");
            var selected = (int)api.Get("_selectedPlugin");
            config["selectedCaptureType"] = selected >= 0 && selected < providers.Count
                ? providers[selected].GetType().FullName : null;
            result["currentConfiguration"] = config;
            result["captureFramerate"] = UnityEngine.Time.captureFramerate;
            return result;
        }

        private static int Integer(JObject args, string key, int min, int max)
        {
            var token = args[key];
            if (token == null || token.Type != JTokenType.Integer || (long)token < min || (long)token > max)
                throw new ArgumentException(key + " must be an integer in " + min + ".." + max + ".");
            return (int)token;
        }

        private JObject Start(JObject args)
        {
            if (_plugin.SceneRestoring) throw new InvalidOperationException("Scene providers are still restoring.");
            var modeToken = args["mode"];
            if (modeToken != null && modeToken.Type != JTokenType.String) throw new ArgumentException("mode must be timeline or frames.");
            var mode = (string)modeToken ?? "timeline";
            if (mode != "timeline" && mode != "frames") throw new ArgumentException("mode must be timeline or frames.");
            var fps = Integer(args, "fps", 1, 120);
            var frames = Integer(args, "frameCount", 1, 18000);
            var width = Integer(args, "width", 64, 7680);
            var height = Integer(args, "height", 64, 7680);
            var seconds = Integer(args, "maxWallSeconds", 1, 86400);
            if (frames > fps * 600 || (long)width * height > 33554432 || width % 2 != 0 || height % 2 != 0)
                throw new ArgumentException("Use even dimensions, at most 32 megapixels and at most 600 seconds.");
            if (Screen.width <= 0 || Screen.height <= 0) throw new InvalidOperationException("No valid screen dimensions.");
            var scale = (float)width / Screen.width;
            var actualHeight = Mathf.RoundToInt(Screen.height * scale);
            if (actualHeight % 2 != 0) actualHeight++;
            var actualWidth = Mathf.RoundToInt(Screen.width * scale);
            if (actualWidth % 2 != 0) actualWidth++;
            if (actualWidth != width || actualHeight != height)
                throw new ArgumentException("Builtin capture preserves screen aspect. Choose dimensions matching video_export.get.");
            string reason;
            var api = Resolve(out reason);
            if (api == null) throw new NotSupportedException(reason);
            if (Busy || _plugin.Capture.Busy || UnityEngine.Time.captureFramerate != 0 || (bool)api.Get("_breakRecording"))
                throw new InvalidOperationException("Capture/export is busy or native recovery is required.");
            TimelineApi timeline = null;
            if (mode == "timeline")
            {
                var state = TimelineCommands.State();
                if (!(bool)state["available"] || !(bool)api.Get("_timelinePresent"))
                    throw new InvalidOperationException("Timeline and VideoExport's Timeline binding must be ready.");
                if ((bool)state["playing"] || (float)state["speed"] != 1f || (int)state["frameRate"] != fps)
                    throw new InvalidOperationException("Pause Timeline and set speed=1 and its frameRate to the requested fps before exporting.");
                var duration = (float)state["duration"];
                if (float.IsNaN(duration) || float.IsInfinity(duration) || duration <= 0 || Mathf.RoundToInt(duration * fps) != frames)
                    throw new ArgumentException("Timeline mode records one full duration: frameCount must equal round(duration * fps).");
                timeline = ResolveTimeline();
                foreach (var track in (IEnumerable)timeline.Tracks.Invoke(null, new object[] { true }))
                    if ((string)timeline.TrackId.GetValue(track) == "timeScale")
                        throw new NotSupportedException("Timeline mode does not support enabled timeScale tracks.");
                if (Math.Abs((float)timeline.Estimate.Invoke(null, null) - duration) > 0.0001f)
                    throw new NotSupportedException("Timeline real-duration estimate does not match a constant-speed full cycle.");
            }
            if (!Camera.main) throw new InvalidOperationException("No main render camera.");
            var root = ((ConfigEntry<string>)api.Get("_globalFramesFolder")).Value;
            if (string.IsNullOrEmpty(root) || !Path.IsPathRooted(root))
                throw new InvalidOperationException("VideoExport framesFolder must already be an absolute configured path.");
            root = Path.GetFullPath(root);
            var userData = Path.GetFullPath(Path.Combine(Paths.GameRootPath, "UserData"));
            var prefix = userData.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (!root.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                throw new UnauthorizedAccessException("VideoExport framesFolder must remain inside this game's UserData directory.");
            for (var current = new DirectoryInfo(root); current != null && current.FullName.Length >= userData.Length;
                current = current.Parent)
            {
                var attributes = current.Attributes;
                // Missing directories report -1; native recording creates them after validation.
                if (attributes == (FileAttributes)(-1)) continue;
                if ((attributes & FileAttributes.ReparsePoint) != 0)
                    throw new UnauthorizedAccessException("VideoExport framesFolder cannot traverse a reparse point.");
                if ((attributes & FileAttributes.Directory) == 0)
                    throw new InvalidOperationException("VideoExport framesFolder cannot traverse a file.");
            }
            var now = DateTime.Now;
            var stamps = new[] { now.ToString("yyyy-MM-ddTHH-mm-ss"), now.AddSeconds(1).ToString("yyyy-MM-ddTHH-mm-ss") };
            foreach (var stamp in stamps)
                if (Directory.Exists(Path.Combine(root, stamp)) || File.Exists(Path.Combine(root, stamp)))
                    throw new InvalidOperationException("Native timestamp output already exists; wait for a new second.");
            var job = new Job
            {
                Api = api, Timeline = timeline, Frames = frames, Width = width, Height = height,
                CaptureRate = UnityEngine.Time.captureFramerate, TargetRate = Application.targetFrameRate, VSync = QualitySettings.vSyncCount,
                Scale = api.Scale.GetValue(api.Builtin), Mode = api.Mode.GetValue(api.Builtin), Format = api.Format.GetValue(api.Builtin),
                Bones = Resources.FindObjectsOfTypeAll<DynamicBone>(), Bones2 = Resources.FindObjectsOfTypeAll<DynamicBone_Ver02>(),
                Deadline = DateTime.UtcNow.AddSeconds(seconds),
                Record = new JObject
                {
                    ["jobId"] = Guid.NewGuid().ToString("N"), ["sceneSession"] = _plugin.Session, ["status"] = "starting",
                    ["fps"] = fps, ["frameCount"] = frames, ["width"] = width, ["height"] = height,
                    ["captureSource"] = "Builtin/Normal", ["output"] = "png_sequence", ["capturedFrames"] = 0,
                    ["mode"] = mode, ["timelineLifecycle"] = timeline == null ? "untouched" : "native_realign_then_pause",
                    ["expectedFirstTimelineTime"] = timeline == null ? JValue.CreateNull() : new JValue(0f),
                    ["frameTimestampsVerified"] = false,
                    ["startedUtc"] = DateTime.UtcNow.ToString("o"), ["maxWallSeconds"] = seconds,
                    ["cancelRequested"] = false, ["runtimeVerified"] = false
                }
            };
            job.BoneRates = Array.ConvertAll(job.Bones, b => b.m_UpdateRate);
            job.BoneRates2 = Array.ConvertAll(job.Bones2, b => b.UpdateRate);
            var changes = new Dictionary<string, object>
            {
                { "_fps", fps }, { "_exportFps", fps }, { "_selectedPlugin", api.BuiltinIndex },
                { "_autoGenerateVideo", false }, { "_limitDuration", true }, { "_limitDurationNumber", timeline == null ? (float)frames : 1f },
                { "_selectedLimitDuration", Enum.Parse(api.Fields["_selectedLimitDuration"].FieldType, timeline == null ? "Frames" : "Timeline") },
                { "_selectedUpdateDynamicBones", Enum.Parse(api.Fields["_selectedUpdateDynamicBones"].FieldType, "Default") },
                { "_resize", false }, { "_realignTimeline", timeline != null }, { "_prewarmLoopCount", 0 }, { "_closeWhenDone", false },
                { "_parallelScreenshotEncoding", false }, { "_includeAudio", false }
            };
            foreach (var item in changes) job.Before.Add(item.Key, api.Get(item.Key));
            if (timeline != null) AttachCaptureObserver(api.Builtin);
            _active = job;
            var id = (string)job.Record["jobId"];
            _lastJobId = id;
            _jobs.Add(id, job.Record);
            _order.Enqueue(id);
            while (_order.Count > 16) _jobs.Remove(_order.Dequeue());
            try
            {
                foreach (var item in changes) api.Set(item.Key, item.Value);
                api.Scale.SetValue(api.Builtin, scale);
                api.Mode.SetValue(api.Builtin, Enum.Parse(api.Mode.FieldType, "Normal"));
                api.Format.SetValue(api.Builtin, Enum.Parse(api.Format.FieldType, "PNG"));
                api.Record.Invoke(api.Instance, null);
                var stamp = (string)api.Get("_tempDateTime");
                if (stamp != stamps[0] && stamp != stamps[1])
                    throw new InvalidOperationException("Native timestamp moved outside the prevalidated output window.");
                job.Record["framesDirectory"] = Path.Combine(root, stamp);
                if (!api.IsRecording) throw new InvalidOperationException("Native RecordVideo did not remain active.");
                if ((int)api.Limit.GetValue(api.Instance, null) != frames)
                    throw new InvalidOperationException("Native recordingFrameLimit differs from requested frameCount.");
                job.Record["status"] = "recording";
            }
            catch (Exception error)
            {
                job.Failure = error.GetBaseException().Message;
                if (api.IsRecording) RequestStop("start_failed"); else Finish(job);
            }
            return job.Record.DeepClone() as JObject;
        }

        // Call once per main-thread Update, before dispatching requests, even when no client is polling.
        internal void Tick()
        {
            var job = _active;
            if (job == null) return;
            try
            {
                job.Record["capturedFrames"] = (int)job.Api.Frame.GetValue(job.Api.Instance, null);
                job.Record["recordingTime"] = (double)job.Api.Time.GetValue(job.Api.Instance, null);
                if (!job.Api.IsRecording) { Finish(job); return; }
                if ((string)job.Record["sceneSession"] != _plugin.Session) RequestStop("scene_changed");
                else if (DateTime.UtcNow >= job.Deadline) RequestStop("wall_timeout");
                var size = (Vector2)job.Api.Size.GetValue(job.Api.Builtin, null);
                if ((int)size.x != job.Width || (int)size.y != job.Height)
                {
                    job.Failure = "Native capture dimensions changed while recording.";
                    RequestStop("dimensions_changed");
                }
                if (job.Timeline != null && UnityEngine.Time.timeScale != 1f)
                {
                    job.Failure = "Timeline timeScale changed while recording.";
                    RequestStop("timeline_speed_changed");
                }
            }
            catch (Exception error)
            {
                job.Failure = error.GetBaseException().Message;
                _recoveryRequired = true;
                job.Record["status"] = "recovery_required";
                job.Record["error"] = job.Failure;
            }
        }

        // Called by the inspected Builtin CaptureTexture postfix, after its synchronous camera render.
        internal void ObserveCapture(object builtin, bool hasTexture)
        {
            var job = _active;
            if (job == null || job.Timeline == null || !ReferenceEquals(builtin, job.Api.Builtin)) return;
            try
            {
                var frame = (int)job.Api.Frame.GetValue(job.Api.Instance, null);
                if (!hasTexture || frame != job.FrameTimes.Count)
                    throw new InvalidOperationException("Capture observer returned no texture or a non-contiguous frame.");
                job.FrameTimes.Add(new JObject
                {
                    ["frame"] = frame, ["image"] = frame + ".png",
                    ["expectedTime"] = (double)frame / (int)job.Record["fps"],
                    ["timelineTime"] = (float)job.Timeline.Time.GetValue(null, null)
                });
            }
            catch (Exception error) { job.TraceError = error.GetBaseException().Message; }
        }

        // Also usable by the main integration before shutdown; do not destroy the bridge until native idle.
        internal void RequestStop(string reason)
        {
            var job = _active;
            if (job == null || job.CancelRequested || !job.Api.IsRecording) return;
            job.Api.Stop.Invoke(job.Api.Instance, null);
            job.CancelRequested = true;
            job.Record["cancelRequested"] = true;
            job.Record["cancelReason"] = reason;
            job.Record["status"] = "cancelling";
        }

        private void Finish(Job job)
        {
            if (job.Api.Busy) return;
            var nativeRestored = UnityEngine.Time.captureFramerate == job.CaptureRate
                && Application.targetFrameRate == job.TargetRate && QualitySettings.vSyncCount == job.VSync;
            job.Record["nativeTimingRestored"] = nativeRestored;
            // VideoExport's exception wrapper has no finally; restore only after native idle.
            UnityEngine.Time.captureFramerate = job.CaptureRate;
            Application.targetFrameRate = job.TargetRate;
            QualitySettings.vSyncCount = job.VSync;
            for (var i = 0; i < job.Bones.Length; i++) if (job.Bones[i]) job.Bones[i].m_UpdateRate = job.BoneRates[i];
            for (var i = 0; i < job.Bones2.Length; i++) if (job.Bones2[i]) job.Bones2[i].UpdateRate = job.BoneRates2[i];
            foreach (var item in job.Before) job.Api.Set(item.Key, item.Value);
            job.Api.Scale.SetValue(job.Api.Builtin, job.Scale);
            job.Api.Mode.SetValue(job.Api.Builtin, job.Mode);
            job.Api.Format.SetValue(job.Api.Builtin, job.Format);
            job.Record["settingsRestored"] = true;
            job.Record["timingRestored"] = true;
            job.Record["dynamicBoneRatesRestored"] = true;
            if (job.Timeline != null)
            {
                if ((string)job.Record["sceneSession"] == _plugin.Session)
                {
                    try
                    {
                        job.Record["timelineTimeAtFinish"] = (float)job.Timeline.Time.GetValue(null, null);
                        job.Timeline.Pause.Invoke(null, null);
                        job.Record["timelinePauseRequested"] = true;
                    }
                    catch (Exception error) { job.Failure = error.GetBaseException().Message; _recoveryRequired = true; }
                }
                else job.Record["timelinePauseSkippedSceneChanged"] = true;
            }
            var captured = (int)job.Api.Frame.GetValue(job.Api.Instance, null);
            job.Record["capturedFrames"] = captured;
            try
            {
                var directory = (string)job.Record["framesDirectory"];
                if (directory == null || !Directory.Exists(directory)) throw new IOException("Native output folder was not established.");
                var count = Directory.GetFiles(directory, "*.png").Length;
                job.Record["pngFiles"] = count;
                if (count != captured || captured > job.Frames) throw new IOException("Native progress and PNG file count differ.");
                for (var i = 0; i < count; i++) VerifyPngHeader(Path.Combine(directory, i + ".png"), job.Width, job.Height);
                job.Record["pngHeadersVerified"] = true;
                job.Record["fullImageDecodeVerified"] = false;
                if (!job.CancelRequested && captured != job.Frames) throw new IOException("Native capture ended before its frame limit.");
                if (job.Timeline != null)
                {
                    var complete = job.TraceError == null && captured > 0 && job.FrameTimes.Count == captured;
                    var maxError = 0d;
                    foreach (JObject entry in job.FrameTimes)
                        maxError = Math.Max(maxError, Math.Abs((double)entry["timelineTime"] - (double)entry["expectedTime"]));
                    var trace = new JObject
                    {
                        ["jobId"] = job.Record["jobId"], ["sceneSession"] = job.Record["sceneSession"],
                        ["source"] = "VideoExport.Builtin.CaptureTexture postfix", ["fps"] = job.Record["fps"],
                        ["complete"] = complete, ["error"] = job.TraceError,
                        ["maxAbsoluteTimeErrorSeconds"] = maxError, ["frames"] = job.FrameTimes
                    };
                    var tracePath = Path.Combine(directory, "timeline-frames.json");
                    File.WriteAllText(tracePath, trace.ToString());
                    job.Record["frameTimestampFile"] = tracePath;
                    job.Record["frameTimestampsVerified"] = complete;
                    job.Record["maxAbsoluteTimeErrorSeconds"] = maxError;
                    job.Record["frameTimingWithinTolerance"] = complete && maxError <= 0.0001d;
                }
            }
            catch (Exception error) { job.Failure = job.Failure ?? error.GetBaseException().Message; }
            if (!nativeRestored || (bool)job.Api.Get("_breakRecording"))
            {
                _recoveryRequired = true;
                job.Failure = job.Failure ?? "Native cleanup did not complete. Timing was restored; inspect Studio before restarting the bridge.";
            }
            job.Record["status"] = _recoveryRequired ? "recovery_required"
                : job.Failure != null ? "failed" : job.CancelRequested ? "cancelled" : "completed";
            job.Record["error"] = job.Failure;
            job.Record["finishedUtc"] = DateTime.UtcNow.ToString("o");
            _active = null;
        }

        private static void VerifyPngHeader(string path, int width, int height)
        {
            var bytes = new byte[24];
            using (var input = File.OpenRead(path))
            {
                if (input.Length < 45 || input.Read(bytes, 0, bytes.Length) != bytes.Length)
                    throw new IOException("Truncated PNG: " + Path.GetFileName(path));
            }
            var signature = new byte[] { 137, 80, 78, 71, 13, 10, 26, 10, 0, 0, 0, 13, 73, 72, 68, 82 };
            for (var i = 0; i < signature.Length; i++)
                if (bytes[i] != signature[i]) throw new IOException("Invalid PNG header: " + Path.GetFileName(path));
            var w = ((uint)bytes[16] << 24) | ((uint)bytes[17] << 16) | ((uint)bytes[18] << 8) | bytes[19];
            var h = ((uint)bytes[20] << 24) | ((uint)bytes[21] << 16) | ((uint)bytes[22] << 8) | bytes[23];
            if (w != width || h != height) throw new IOException("Unexpected PNG dimensions: " + Path.GetFileName(path));
        }
    }
}
