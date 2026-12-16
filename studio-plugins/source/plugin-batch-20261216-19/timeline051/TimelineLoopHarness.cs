using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Xml;
using Studio;
using Timeline;
using UnityEngine;
using UnityEngine.UI;
using NativeTimeline = Timeline.Timeline;

namespace Wave4H.TimelineLoop
{
    public sealed class LoopPlan
    {
        public int Fps = 30;
        public int StartFrame = 15;
        public int BackFrame = 45;
        public int DurationFrames = 90;
    }

    public sealed class LoopSample
    {
        public float Realtime;
        public float PlaybackSeconds;
        public float Frame;
        public float ScaledFrameGap;
        public int TimelineFps;
    }

    public sealed class LoopReceipt
    {
        public string Status = "preflight";
        public string Error;
        public bool RuntimeMutated;
        public bool Restored;
        public LoopPlan Plan;
        public int VerifiedLoops;
        public float ObservedSampleFps;
        public float MaxScaledFrameGap;
        public int OriginalFps;
        public float OriginalDuration;
        public float OriginalPlayback;
        public string TimelineXml;
        public readonly List<string> Stages = new List<string>();
        public readonly List<string> RestoreErrors = new List<string>();
        public readonly List<LoopSample> Samples = new List<LoopSample>();
    }

    // The host must run and dispose this iterator on Unity's main thread.
    public static class TimelineLoopHarness
    {
        public static IEnumerator Run(string expectedStudioDataPath, Component loopPlugin, LoopPlan plan, Action<LoopReceipt> completed)
        {
            if (completed == null) throw new ArgumentNullException(nameof(completed));
            var receipt = new LoopReceipt();
            var session = new Session(expectedStudioDataPath, loopPlugin, plan, receipt);
            var routine = session.Execute();
            try
            {
                while (true)
                {
                    bool more;
                    try
                    {
                        more = routine.MoveNext();
                    }
                    catch (Exception exception)
                    {
                        receipt.Status = receipt.RuntimeMutated ? "failed" : "blocked";
                        receipt.Error = exception.GetBaseException().ToString();
                        break;
                    }
                    if (!more) break;
                    yield return routine.Current;
                }
            }
            finally
            {
                ((IDisposable)routine).Dispose();
                if (receipt.Status == "running") receipt.Status = "cancelled";
                session.Restore();
                completed(receipt);
            }
        }

        private sealed class Session
        {
            private const string TimelineSha = "c34eb9b0ef35bf02928cb475f16f28a529a2a07f97c2550c2ce2098353504e7a";
            private const string LoopSha = "c07d62d6186c9595509c9457bc7c7acbb14887b623014f57e0761b2d5b9744b1";
            private const float TriggerWindow = LoopBoundary.Window;
            private const float Epsilon = 0.0001f;
            private const int RequiredLoops = 2;
            private readonly Component loopPlugin;
            private readonly string expectedStudioDataPath;
            private readonly LoopPlan requestedPlan;
            private readonly LoopReceipt receipt;
            private readonly string aliasPrefix = "Wave4H-051-" + Guid.NewGuid().ToString("N") + "-";
            private NativeTimeline timeline;
            private Dictionary<int, Interpolable> tracks;
            private FieldInfo fpsField;
            private FieldInfo loopFlagField;
            private FieldInfo loopTempField;
            private MethodInfo readTrack;
            private MethodInfo writeTrack;
            private MethodInfo removeTrack;
            private MethodInfo setFps;
            private MethodInfo setDuration;
            private MethodInfo updateGrid;
            private MethodInfo updateTracks;
            private object trackTree;
            private PropertyInfo treeNodes;
            private InputField fpsInput;
            private InputField durationInput;
            private InputField timeInput;
            private string originalFpsText;
            private string originalDurationText;
            private string originalTimeText;
            private bool originalLoopFlag;
            private float originalLoopTemp;
            private FieldInfo startTimeField;
            private float originalStartTime;

            internal Session(string studioDataPath, Component plugin, LoopPlan plan, LoopReceipt result)
            {
                expectedStudioDataPath = studioDataPath;
                loopPlugin = plugin;
                requestedPlan = plan;
                receipt = result;
            }

            internal IEnumerator Execute()
            {
                Preflight();
                receipt.Status = "running";
                receipt.RuntimeMutated = true;
                loopFlagField.SetValue(loopPlugin, false);
                SetFps(receipt.Plan.Fps);
                receipt.Stages.Add("fps_set_and_read_back");
                SetDuration((float)receipt.Plan.DurationFrames / receipt.Plan.Fps);
                receipt.Stages.Add("frame_range_set_and_read_back");
                var start = CreateTrack("LoopStart", receipt.Plan.StartFrame, "Start");
                var back = CreateTrack("LoopBack", receipt.Plan.BackFrame, "Loop");
                updateTracks.Invoke(timeline, null);
                updateGrid.Invoke(timeline, null);
                receipt.TimelineXml = RecordTracks(start, back);
                Require(tracks.Count == 2 && start.keyframes.Count == 1 && back.keyframes.Count == 1,
                    "The temporary timeline must contain exactly two marker tracks and two keys.");
                Require(start.keyframes.Keys[0] == StartSeconds && back.keyframes.Keys[0] == BackSeconds,
                    "Recorded keyframe positions differ from the requested frame range.");
                receipt.Stages.Add("created_and_recorded");

                // Let the first redraw and keyframe UI layout finish while playback is still stopped.
                for (int frameIndex=0;frameIndex<30;frameIndex++) yield return null;
                Require(!NativeTimeline.isPlaying, "Playback started during layout.");
                NativeTimeline.Seek(StartSeconds);
                Require(Math.Abs(NativeTimeline.playbackTime - StartSeconds) <= Epsilon, "Initial seek did not reach LoopStart.");
                loopFlagField.SetValue(loopPlugin, true);
                // Play toggles on this version, so preflight and the preceding check require a stopped timeline.
                Require(!NativeTimeline.isPlaying, "Timeline was started by another writer.");
                NativeTimeline.Play();
                Require(NativeTimeline.isPlaying, "Timeline did not start playing.");
                receipt.Stages.Add("playing");
                var previousTime = NativeTimeline.playbackTime;
                var previousScaled = Time.time;
                var beginRealtime = Time.realtimeSinceStartup;
                var timeout = (BackSeconds - StartSeconds) * (RequiredLoops + 2) + 2f;
                while (receipt.VerifiedLoops < RequiredLoops)
                {
                    yield return new WaitForEndOfFrame();
                    var currentTime = NativeTimeline.playbackTime;
                    var scaledNow = Time.time;
                    var scaledGap = scaledNow - previousScaled;
                    var realtime = Time.realtimeSinceStartup - beginRealtime;
                    var fps = (int)fpsField.GetValue(timeline);
                    receipt.Samples.Add(new LoopSample
                    {
                        Realtime = realtime,
                        PlaybackSeconds = currentTime,
                        Frame = currentTime * receipt.Plan.Fps,
                        ScaledFrameGap = scaledGap,
                        TimelineFps = fps
                    });
                    receipt.MaxScaledFrameGap = Math.Max(receipt.MaxScaledFrameGap, scaledGap);
                    var frame = currentTime * receipt.Plan.Fps;
                    Require(Finite(frame) && frame >= receipt.Plan.StartFrame - Epsilon * receipt.Plan.Fps &&
                        frame <= receipt.Plan.BackFrame + Epsilon * receipt.Plan.Fps,
                        "Playback left the permitted marker range in frame units.");
                    Require(Math.Abs(NativeTimeline.duration * fps - receipt.Plan.DurationFrames) <= Epsilon * fps,
                        "The timeline duration changed during playback.");
                    Require(fps == receipt.Plan.Fps && NativeTimeline.isPlaying && (bool)loopFlagField.GetValue(loopPlugin),
                        "FPS, playback or the loop switch changed during the run.");
                    Require(Math.Abs(Time.timeScale - 1f) <= Epsilon && Time.captureFramerate == 0,
                        "Time scaling or frame capture changed during the run.");
                    if (LoopBoundary.IsRewind(previousTime, currentTime, scaledGap,
                        StartSeconds, BackSeconds, NativeTimeline.duration))
                        receipt.VerifiedLoops++;
                    Require(realtime <= timeout, "Timed out before observing two marker rewinds.");
                    previousTime = currentTime;
                    previousScaled = scaledNow;
                }
                var elapsed = Time.realtimeSinceStartup - beginRealtime;
                receipt.ObservedSampleFps = elapsed > 0f ? receipt.Samples.Count / elapsed : 0f;
                Require(Finite(receipt.ObservedSampleFps) && receipt.ObservedSampleFps > 0f,
                    "Could not measure a positive Unity frame-sampling rate.");
                receipt.Stages.Add("two_marker_loops_verified");
                loopFlagField.SetValue(loopPlugin, false);
                NativeTimeline.Stop();
                Require(!NativeTimeline.isPlaying && Math.Abs(NativeTimeline.playbackTime) <= Epsilon,
                    "Stop must leave playback paused at zero.");
                receipt.Stages.Add("stopped");
                receipt.Status = "passed";
            }

            private float StartSeconds => (float)receipt.Plan.StartFrame / receipt.Plan.Fps;
            private float BackSeconds => (float)receipt.Plan.BackFrame / receipt.Plan.Fps;

            private void Preflight()
            {
                Require(requestedPlan != null, "A loop plan is required.");
                receipt.Plan = new LoopPlan
                {
                    Fps = requestedPlan.Fps,
                    StartFrame = requestedPlan.StartFrame,
                    BackFrame = requestedPlan.BackFrame,
                    DurationFrames = requestedPlan.DurationFrames
                };
                Require(receipt.Plan.Fps >= 1 && receipt.Plan.StartFrame >= 0 &&
                    receipt.Plan.StartFrame < receipt.Plan.BackFrame && receipt.Plan.BackFrame < receipt.Plan.DurationFrames,
                    "Require FPS >= 1 and 0 <= StartFrame < BackFrame < DurationFrames.");
                Require(BackSeconds - StartSeconds > TriggerWindow,
                    "Keep the two marker sampling windows distinct for this test.");
                Require((float)receipt.Plan.DurationFrames / receipt.Plan.Fps - BackSeconds > TriggerWindow,
                    "Keep the natural end-of-timeline wrap outside the marker trigger window.");
                Require(Application.productName == "CharaStudio", "Run only inside KKS CharaStudio.");
                Require(!string.IsNullOrWhiteSpace(expectedStudioDataPath) && Path.GetFullPath(Application.dataPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Equals(
                    Path.GetFullPath(expectedStudioDataPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar), StringComparison.OrdinalIgnoreCase),
                    "This CharaStudio data directory does not match the caller-specified KKS installation.");
                Require(loopPlugin != null && loopPlugin.GetType().FullName == "Timeline_loop.Timeline_loop",
                    "Pass the already loaded original Timeline_loop component.");
                Require(loopPlugin is Behaviour && ((Behaviour)loopPlugin).isActiveAndEnabled, "The loop component must be active.");
                RequireHash(typeof(NativeTimeline).Assembly, TimelineSha);
                RequireHash(loopPlugin.GetType().Assembly, LoopSha);

                var type = typeof(NativeTimeline);
                timeline = (NativeTimeline)Field(type, "_self", type, true).GetValue(null);
                Require(timeline != null, "Timeline has not initialized.");
                Require(timeline.isActiveAndEnabled && (bool)Field(type, "_loaded", typeof(bool)).GetValue(timeline),
                    "Timeline must be active and fully loaded.");
                tracks = (Dictionary<int, Interpolable>)Field(type, "_interpolables", typeof(Dictionary<int, Interpolable>)).GetValue(timeline);
                Require(tracks.Count == 0, "Use an empty disposable timeline.");
                fpsField = Field(type, "_desiredFrameRate", typeof(int));
                fpsInput = (InputField)Field(type, "_frameRateInputField", typeof(InputField)).GetValue(timeline);
                durationInput = (InputField)Field(type, "_durationInputField", typeof(InputField)).GetValue(timeline);
                timeInput = (InputField)Field(type, "_timeInputField", typeof(InputField)).GetValue(timeline);
                Require(fpsInput != null && durationInput != null && timeInput != null && Field(type, "_cursor", typeof(RectTransform)).GetValue(timeline) != null,
                    "Timeline UI must have completed initialization.");
                Require(!NativeTimeline.isPlaying, "The disposable timeline must be stopped before testing.");
                Require(Math.Abs(Time.timeScale - 1f) <= Epsilon && Time.captureFramerate == 0,
                    "Require timeScale 1 and frame capture disabled.");

                var group = type.GetNestedType("InterpolableGroup", BindingFlags.NonPublic);
                Require(group != null, "The native group type is unavailable.");
                var treeType = typeof(Tree<,>).MakeGenericType(typeof(Interpolable), group);
                trackTree = Field(type, "_interpolablesTree", treeType).GetValue(timeline);
                treeNodes = treeType.GetProperty("tree");
                Require(trackTree != null && treeNodes != null && ((IList)treeNodes.GetValue(trackTree, null)).Count == 0,
                    "The disposable timeline tree must also be empty.");
                var objects = typeof(List<KeyValuePair<int, ObjectCtrlInfo>>);
                readTrack = Method(type, "ReadInterpolable", typeof(void), typeof(XmlNode), objects, typeof(ObjectCtrlInfo), typeof(GroupNode<>).MakeGenericType(group));
                writeTrack = Method(type, "WriteInterpolable", typeof(void), typeof(Interpolable), typeof(XmlTextWriter), objects);
                removeTrack = Method(type, "RemoveInterpolable", typeof(void), typeof(Interpolable));
                setFps = Method(type, "UpdateDesiredFrameRate", typeof(void), typeof(string));
                setDuration = Method(type, "UpdateDuration", typeof(void), typeof(string));
                updateGrid = Method(type, "UpdateGrid", typeof(void));
                updateTracks = Method(type, "UpdateInterpolablesView", typeof(void));
                Method(type, "SeekPlaybackTime", typeof(void), typeof(float));

                var loopType = loopPlugin.GetType();
                Require(ReferenceEquals(Field(loopType, "tl", type).GetValue(loopPlugin), timeline),
                    "The loop plugin is bound to a different or uninitialized Timeline instance.");
                loopFlagField = Field(loopType, "loopflag", typeof(bool));
                loopTempField = Field(loopType, "temp", typeof(float));
                var models = (List<InterpolableModel>)Field(type, "_interpolableModelsList", typeof(List<InterpolableModel>)).GetValue(timeline);
                foreach (var id in new[] { "LoopStart", "LoopBack" })
                {
                    var matches = models.Where(model => model.name == id || model.id == id).ToArray();
                    var pluginModel = Field(loopType, id == "LoopStart" ? "IPM2" : "IPM", typeof(InterpolableModel)).GetValue(loopPlugin);
                    Require(matches.Length == 1 && ReferenceEquals(matches[0], pluginModel) && matches[0].owner == "Timeline" &&
                        matches[0].id == id && matches[0].name == id && !matches[0].useOciInHash && matches[0].canInterpolateBefore,
                        "Require one original, initialized loop marker model of each kind.");
                    Require(!matches[0].canInterpolateAfter,
                        "The installed loop marker's before/after callback contract changed.");
                }
                startTimeField = Field(type, "_startTime", typeof(float));
                originalStartTime = (float)startTimeField.GetValue(timeline);
                receipt.OriginalFps = (int)fpsField.GetValue(timeline);
                receipt.OriginalDuration = NativeTimeline.duration;
                receipt.OriginalPlayback = NativeTimeline.playbackTime;
                Require(receipt.OriginalFps >= 1 && Finite(receipt.OriginalDuration) && receipt.OriginalDuration > 0f &&
                    Finite(receipt.OriginalPlayback) && receipt.OriginalPlayback >= 0f && receipt.OriginalPlayback <= receipt.OriginalDuration,
                    "The original FPS, duration and playback cursor must be valid.");
                originalFpsText = fpsInput.text;
                originalDurationText = durationInput.text;
                originalTimeText = timeInput.text;
                originalLoopFlag = (bool)loopFlagField.GetValue(loopPlugin);
                originalLoopTemp = (float)loopTempField.GetValue(loopPlugin);
                receipt.Stages.Add("preflight_passed_snapshot_recorded");
            }

            private Interpolable CreateTrack(string id, int frame, string value)
            {
                var document = new XmlDocument();
                var node = document.CreateElement("interpolable");
                document.AppendChild(node);
                node.SetAttribute("owner", "Timeline");
                node.SetAttribute("id", id);
                node.SetAttribute("alias", aliasPrefix + id);
                var key = document.CreateElement("keyframe");
                key.SetAttribute("time", XmlConvert.ToString((float)frame / receipt.Plan.Fps));
                key.SetAttribute("value", value);
                node.AppendChild(key);
                readTrack.Invoke(timeline, new object[] { node, new List<KeyValuePair<int, ObjectCtrlInfo>>(), null, null });
                return tracks.Values.Single(track => track.alias == aliasPrefix + id && track.id == id);
            }

            private string RecordTracks(params Interpolable[] recorded)
            {
                using (var text = new StringWriter(CultureInfo.InvariantCulture))
                using (var writer = new XmlTextWriter(text))
                {
                    writer.WriteStartElement("root");
                    writer.WriteAttributeString("duration", XmlConvert.ToString(NativeTimeline.duration));
                    writer.WriteAttributeString("harnessFps", XmlConvert.ToString(receipt.Plan.Fps));
                    foreach (var track in recorded)
                        writeTrack.Invoke(timeline, new object[] { track, writer, new List<KeyValuePair<int, ObjectCtrlInfo>>() });
                    writer.WriteEndElement();
                    writer.Flush();
                    var xml = text.ToString();
                    var document = new XmlDocument();
                    document.LoadXml(xml);
                    Require(document.SelectNodes("/root/interpolable").Count == 2 &&
                        document.SelectNodes("/root/interpolable/keyframe").Count == 2,
                        "The native writer did not record both marker tracks and keys.");
                    foreach (var track in recorded)
                    {
                        var marker = document.SelectSingleNode("/root/interpolable[@id='" + track.id + "']");
                        Require(marker != null && marker.Attributes["owner"].Value == "Timeline" &&
                            marker.Attributes["alias"].Value == track.alias &&
                            XmlConvert.ToSingle(marker.FirstChild.Attributes["time"].Value) == track.keyframes.Keys[0] &&
                            marker.FirstChild.Attributes["value"].Value == (string)track.keyframes.Values[0].value,
                            "The native XML marker identity, value or time changed during serialization.");
                    }
                    return xml;
                }
            }

            private void SetFps(int fps)
            {
                fpsInput.text = fps.ToString(CultureInfo.InvariantCulture);
                setFps.Invoke(timeline, new object[] { fpsInput.text });
                Require((int)fpsField.GetValue(timeline) == fps, "Timeline FPS readback failed.");
            }

            private void SetDuration(float seconds)
            {
                durationInput.text = "0:" + seconds.ToString("R", CultureInfo.CurrentCulture);
                setDuration.Invoke(timeline, new object[] { durationInput.text });
                Require(Math.Abs(NativeTimeline.duration - seconds) <= Epsilon, "Timeline duration readback failed.");
            }

            internal void Restore()
            {
                if (!receipt.RuntimeMutated) return;
                Attempt("suspend_loop", () => loopFlagField.SetValue(loopPlugin, false));
                Attempt("pause", NativeTimeline.Pause);
                foreach (var track in tracks.Values.Where(track => track.alias != null && track.alias.StartsWith(aliasPrefix, StringComparison.Ordinal)).ToArray())
                    Attempt("remove_" + track.id, () => removeTrack.Invoke(timeline, new object[] { track }));
                Attempt("stop", NativeTimeline.Stop);
                Attempt("restore_duration", () => SetDuration(receipt.OriginalDuration));
                Attempt("restore_fps", () => SetFps(receipt.OriginalFps));
                Attempt("restore_cursor", () => NativeTimeline.Seek(receipt.OriginalPlayback));
                Attempt("restore_start_time", () => startTimeField.SetValue(timeline, originalStartTime));
                Attempt("restore_temp", () => loopTempField.SetValue(loopPlugin, originalLoopTemp));
                Attempt("restore_loop_flag", () => loopFlagField.SetValue(loopPlugin, originalLoopFlag));
                Attempt("restore_input_text", () => { fpsInput.text = originalFpsText; durationInput.text = originalDurationText; timeInput.text = originalTimeText; });
                Attempt("verify_restored", () => Require(tracks.Count == 0 && ((IList)treeNodes.GetValue(trackTree, null)).Count == 0 && !NativeTimeline.isPlaying &&
                    (int)fpsField.GetValue(timeline) == receipt.OriginalFps &&
                    Math.Abs(NativeTimeline.duration - receipt.OriginalDuration) <= Epsilon &&
                    Math.Abs(NativeTimeline.playbackTime - receipt.OriginalPlayback) <= Epsilon &&
                    ((float)startTimeField.GetValue(timeline)).Equals(originalStartTime) &&
                    (bool)loopFlagField.GetValue(loopPlugin) == originalLoopFlag &&
                    ((float)loopTempField.GetValue(loopPlugin)).Equals(originalLoopTemp) &&
                    fpsInput.text == originalFpsText && durationInput.text == originalDurationText && timeInput.text == originalTimeText,
                    "Temporary tracks or altered timeline state remain after cleanup."));
                receipt.Restored = receipt.RestoreErrors.Count == 0;
                receipt.Stages.Add(receipt.Restored ? "restored_and_verified" : "restore_failed");
                if (!receipt.Restored) receipt.Status = "restore_failed";
            }

            private void Attempt(string stage, Action action)
            {
                try { action(); }
                catch (Exception exception) { receipt.RestoreErrors.Add(stage + ": " + exception.GetBaseException().Message); }
            }

            private static FieldInfo Field(Type type, string name, Type fieldType, bool isStatic = false)
            {
                var flags = BindingFlags.Public | BindingFlags.NonPublic | (isStatic ? BindingFlags.Static : BindingFlags.Instance);
                var field = type.GetField(name, flags);
                Require(field != null && field.FieldType == fieldType && field.IsStatic == isStatic,
                    "Unsupported field: " + type.FullName + "." + name);
                return field;
            }

            private static MethodInfo Method(Type type, string name, Type result, params Type[] arguments)
            {
                var method = type.GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic, null, arguments, null);
                Require(method != null && method.ReturnType == result && !method.IsStatic,
                    "Unsupported method: " + type.FullName + "." + name);
                return method;
            }

            private static void RequireHash(Assembly assembly, string expected)
            {
                using (var stream = File.OpenRead(assembly.Location))
                using (var hash = SHA256.Create())
                    Require(BitConverter.ToString(hash.ComputeHash(stream)).Replace("-", "").ToLowerInvariant() == expected,
                        "Assembly differs from the statically reviewed binary: " + assembly.GetName().Name);
            }

            private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

            private static void Require(bool condition, string message)
            {
                if (!condition) throw new InvalidOperationException(message);
            }

        }
    }
}
