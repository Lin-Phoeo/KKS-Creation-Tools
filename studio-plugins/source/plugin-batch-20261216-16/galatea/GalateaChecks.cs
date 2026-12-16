using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using BepInEx.Bootstrap;
using HarmonyLib;
using Newtonsoft.Json;
using Studio;
using UnityEngine;

namespace Galatea126
{
    // The host supplies two disposable characters in a scene containing only those characters.
    public static class GalateaChecks
    {
        private static readonly BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic |
            BindingFlags.Static | BindingFlags.Instance;

        public static IEnumerator RunScene(string writeRoot)
        {
            var characters = Studio.Studio.Instance.dicObjectCtrl.Values.OfType<OCIChar>().ToArray();
            return Run(characters.Single(c => c.treeNodeObject.textName == "TEMP Galatea126 actor"),
                characters.Single(c => c.treeNodeObject.textName == "TEMP Galatea126 witness"), writeRoot);
        }

        public static IEnumerator Run(OCIChar actor, OCIChar witness, string writeRoot)
        {
            var run = new Acceptance(actor, witness, writeRoot);
            var stack = new Stack<IEnumerator>();
            stack.Push(run.Execute());
            try
            {
                while (stack.Count > 0)
                {
                    var current = stack.Peek();
                    bool more;
                    try { more = current.MoveNext(); }
                    catch (Exception error) { run.Failure(error); break; }
                    if (!more) { (stack.Pop() as IDisposable)?.Dispose(); continue; }
                    if (current.Current is IEnumerator nested) stack.Push(nested);
                    else yield return current.Current;
                }
            }
            finally
            {
                while (stack.Count > 0)
                {
                    try { (stack.Pop() as IDisposable)?.Dispose(); }
                    catch (Exception error) { run.Failure(error); }
                }
                run.Finish();
            }
            run.RequireSuccess();
        }

        private sealed class Acceptance
        {
            private readonly OCIChar actor, witness;
            private readonly string writeRoot;
            private readonly List<object> checks = new List<object>(), samples = new List<object>();
            private readonly List<string> errors = new List<string>();
            private readonly List<object> runtimeErrors = new List<object>();
            private Type plugin, manager, detector, dragApi, timeline;
            private IDictionary active, staging;
            private PauseCtrl.FileInfo originalPose;
            private bool witnessFkEnabled, witnessIkEnabled;
            private bool[] witnessActiveFk, witnessActiveIk, witnessExpression;
            private AmountSnapshot[] originalBones, originalIk, witnessBones, witnessIk;
            private AmountSnapshot originalRoot, witnessRoot;
            private ChangeDetectorSnapshot detectorSnapshot;
            private Dictionary<int, Quaternion> startRotations, targetRotations;
            private OCIChar.BoneInfo[] testBones;
            private bool originalEnabled, stateCaptured, cleanupAttempted, cleanupDone, completed;
            private float originalSpeed;
            private string runDirectory, poseA, poseB;

            internal Acceptance(OCIChar actor, OCIChar witness, string writeRoot)
            { this.actor = actor; this.witness = witness; this.writeRoot = writeRoot; }

            internal IEnumerator Execute()
            {
                Preflight();
                var initialFk=actor.oiCharInfo.activeFK.ToArray();var initialIk=actor.oiCharInfo.activeIK.ToArray();var initialExpression=actor.oiCharInfo.expression.ToArray();
                originalPose = new PauseCtrl.FileInfo(actor);
                originalBones = SnapshotBones(actor);
                originalIk = actor.oiCharInfo.ikTarget.Values.Select(v => new AmountSnapshot(v.changeAmount)).ToArray();
                witnessBones = SnapshotBones(witness);
                witnessIk = witness.oiCharInfo.ikTarget.Values.Select(v => new AmountSnapshot(v.changeAmount)).ToArray();
                originalRoot = new AmountSnapshot(actor.guideObject.changeAmount);
                witnessRoot = new AmountSnapshot(witness.guideObject.changeAmount);
                witnessFkEnabled = witness.oiCharInfo.enableFK;
                witnessIkEnabled = witness.oiCharInfo.enableIK;
                witnessActiveFk = witness.oiCharInfo.activeFK.ToArray();
                witnessActiveIk = witness.oiCharInfo.activeIK.ToArray();
                witnessExpression = witness.oiCharInfo.expression.ToArray();
                originalSpeed = actor.animeSpeed;
                originalEnabled = (bool)Field(plugin, "Enabled").GetValue(null);
                detectorSnapshot = new ChangeDetectorSnapshot(detector, actor);
                CreatePoses();
                stateCaptured = true;
                try
                {
                    yield return DisabledTransition();
                    yield return OrdinaryTransition();
                    yield return KkpeCancellation();
                    yield return DragDollResume();
                    yield return DragDollTakeover();
                }
                finally { Cleanup(); }
                yield return new WaitForEndOfFrame();
                Check(Matches(originalBones) && Matches(originalIk) && originalRoot.Matches() && WitnessUnchanged(),
                    "Original actor and witness data restored after native frame updates");
                var info=actor.oiCharInfo;
                var state=new {fk=info.enableFK,ik=info.enableIK,originalPose.enableFK,originalPose.enableIK,initialFk,initialIk,initialExpression,info.activeFK,info.activeIK,info.expression,originalSpeed,speed=actor.animeSpeed,storedFk=originalPose.activeFK,storedIk=originalPose.activeIK,storedExpr=originalPose.expression};
                Check(info.enableFK==originalPose.enableFK && info.enableIK==originalPose.enableIK && info.activeFK.SequenceEqual(initialFk) && info.activeIK.SequenceEqual(initialIk) && info.expression.SequenceEqual(initialExpression) && actor.animeSpeed==originalSpeed,"Actual actor groups, expressions, modes and speed match entry",state);
                Check((bool)Field(plugin, "Enabled").GetValue(null) == originalEnabled &&
                    !active.Contains(actor) && !staging.Contains(actor) && !DragActive() && !DragPending(),
                    "Galatea toggle restored and temporary tween/pose-resume state cleared");
                lock (runtimeErrors) Check(runtimeErrors.Count == 0, "No Unity errors or exceptions occurred during acceptance");
                completed = true;
            }

            private void Preflight()
            {
                string root = Path.GetFullPath(writeRoot).TrimEnd(Path.DirectorySeparatorChar);
                Require(root==Path.GetFullPath(Environment.GetEnvironmentVariable("KKS_GALATEA16_DIR")),"Dedicated run folder required");
                runDirectory = Path.Combine(root, "runtime", DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff"));
                Directory.CreateDirectory(runDirectory);
                Require(actor != null && witness != null && actor != witness && actor.charInfo != null && witness.charInfo != null,
                    "Two live temporary characters are required");
                Require(actor.treeNodeObject.textName == "TEMP Galatea126 actor" &&
                    witness.treeNodeObject.textName == "TEMP Galatea126 witness", "Temporary character identities do not match");
                Require(actor.treeNodeObject.parent == null && witness.treeNodeObject.parent == null,
                    "Place both temporary characters at the scene root so KKPE cannot discover an ancestor character");
                var sceneObjects = Studio.Studio.Instance.dicObjectCtrl.Values.ToArray();
                Require(sceneObjects.Length == 2 && sceneObjects.Contains(actor) && sceneObjects.Contains(witness),
                    "Use a dedicated scene containing exactly the two temporary characters");
                Require(Studio.Studio.Instance.treeNodeCtrl.selectNodes.SequenceEqual(new[] { actor.treeNodeObject }),
                    "Select only the temporary actor before running the acceptance");
                Require(actor.oiCharInfo.enableFK && !actor.oiCharInfo.enableIK && actor.animeSpeed == 0f &&
                    witness.animeSpeed == 0f, "Actor must use FK with IK off, and both native animations must be paused");
                Require(Application.productName == "CharaStudio" && Type.GetType("Mono.Runtime") != null,
                    "Execute the acceptance module inside the real KKS Studio Mono runtime");
                Require(!Input.GetKey(KeyCode.LeftControl) && !Input.GetKey(KeyCode.RightControl),
                    "Release Ctrl to avoid the Pose Load Fix alternate pose conversion path");
                File.WriteAllText(Path.Combine(runDirectory, "request.json"), JsonConvert.SerializeObject(new
                {
                    selectedCharacter = actor.treeNodeObject.textName,
                    witnessCharacter = witness.treeNodeObject.textName,
                    startingModes = new { actorFk = actor.oiCharInfo.enableFK,
                        actorIk = actor.oiCharInfo.enableIK, actorAnimationSpeed = actor.animeSpeed,
                        witnessAnimationSpeed = witness.animeSpeed },
                    otherPluginUpdates = "Other plugins' Harmony patches, Update methods, and coroutines remain active"
                }, Formatting.Indented));
                plugin = CheckedPlugin("com.freelancer604.galatea", "1.2.2",
                    "af981a35df36313194e293d767fc1351082d31ef9021e4e5ab86b9247eacbc15").GetType();
                var dragAssembly = CheckedPlugin("com.freelancer604.dragdoll", "0.2.42",
                    "fe52ab2b851d301232d51803dc72be70400262b9b4a5906bd92096f0c2c64a4f").GetType().Assembly;
                string dragDirectory = Path.GetDirectoryName(Chainloader.PluginInfos["com.freelancer604.dragdoll"]
                    .Instance.GetType().Assembly.Location);
                Require(Hash(Path.Combine(dragDirectory, "Codex.DragDollPlusHistory.dll")) ==
                    "a5c3018dd6eec05dbf64f69078e30a4a978b7e75539b112963c0e1a5ffcd5e62",
                    "DragDoll history helper SHA differs");
                var history = dragAssembly.ManifestModule.ResolveMethod(0x0a00031c).DeclaringType.Assembly;
                Require(Hash(history.Location) == "a5c3018dd6eec05dbf64f69078e30a4a978b7e75539b112963c0e1a5ffcd5e62" &&
                    AppDomain.CurrentDomain.GetAssemblies().Count(a => a.GetName().Name == "Codex.DragDollPlusHistory") == 1,
                    "PLUS must resolve the reviewed history helper exactly once");
                CheckedPlugin("com.joan6694.kkplugins.kkpe", "2.21.5",
                    "1c8e2b66ccd613b0a0fb6cb794fb0221b8bc427356c5f30724ba50cf0a4ee92f");
                CheckedPlugin("com.joan6694.illusionplugins.timeline", "1.5.6",
                    "c34eb9b0ef35bf02928cb475f16f28a529a2a07f97c2550c2ce2098353504e7a");
                manager = plugin.Assembly.GetType("Galatea.TweenManager", true);
                detector = plugin.Assembly.GetType("Galatea.ChangeDetector", true);
                dragApi = Type.GetType("Freelancer604.DragDoll.DragDollApi, KKS_DragDoll", true);
                timeline = Type.GetType("Timeline.Timeline, Timeline", true);
                Require(!(bool)timeline.GetProperty("isPlaying", All).GetValue(null, null), "Timeline must already be paused");
                object timelineInstance = Field(timeline, "_self").GetValue(null);
                Require(timelineInstance != null && ((IDictionary)Field(timeline, "_interpolables")
                    .GetValue(timelineInstance)).Count == 0, "The dedicated scene must have no Timeline tracks");
                Type integration = plugin.Assembly.GetType("Galatea.TimelinePoseIntegration", true);
                object model = Field(integration, "_model").GetValue(null);
                Check(model != null && (string)Field(model.GetType(), "owner").GetValue(model) == "Galatea" &&
                    (string)Field(model.GetType(), "id").GetValue(model) == "fullFkPoseExpression",
                    "Galatea registered its Timeline model; playback remains untested");
                active = (IDictionary)Field(manager, "_active").GetValue(null);
                staging = (IDictionary)Field(manager, "StartStaging").GetValue(null);
                Require(active.Count == 0 && staging.Count == 0 && !(bool)Field(detector, "Suppress").GetValue(null),
                    "No pose load or Galatea transition may already be running");
                Require(((HashSet<OCIChar>)Field(detector, "_tweening").GetValue(null)).Count == 0,
                    "ChangeDetector must not have stale active-character entries");
                Require(!DragActive() && !DragPending() && !(bool)Call(dragApi, "IsActive", witness) &&
                    !(bool)Call(dragApi, "IsPoseResumePending", witness), "Both temporary characters must start with DragDoll off");
                var patchInfo = Harmony.GetPatchInfo(typeof(PauseCtrl).GetMethod("Load", new[] { typeof(OCIChar), typeof(string) }));
                Require(patchInfo != null && patchInfo.Prefixes.Any(p => p.owner == "com.freelancer604.galatea") &&
                    patchInfo.Postfixes.Any(p => p.owner == "com.freelancer604.galatea") &&
                    patchInfo.Finalizers.Any(p => p.owner == "com.freelancer604.galatea"),
                    "Actual native pose loader is not patched by the expected Galatea owner");
                float duration = (float)Field(manager, "Duration").GetValue(null);
                Require(!float.IsNaN(duration) && !float.IsInfinity(duration) && duration > 0f && duration <= 5f,
                    "Reviewed finite tween duration is required");
                Require(KkpeController() != null, "Selected temporary actor has no initialized KKPE PoseController");
                Application.logMessageReceivedThreaded += OnLog;
                Check(true, "Exact Galatea/DragDoll/KKPE/Timeline identities and native load hooks verified");
            }

            private void CreatePoses()
            {
                var fixture = new PauseCtrl.FileInfo(actor);
                testBones = actor.listBones.Where(b => b != null && b.active && b.boneWeight && b.boneInfo != null &&
                    b.guideObject != null && b.guideObject.transformTarget != null &&
                    fixture.dicFK.ContainsKey(b.boneID)).Take(6).ToArray();
                Require(testBones.Length == 6, "Enable enough saved native FK groups to test six bones");
                startRotations = testBones.ToDictionary(b => b.boneInfo.dicKey,
                    b => Quaternion.Euler(b.boneInfo.changeAmount.rot));
                targetRotations = new Dictionary<int, Quaternion>();
                for (int index = 0; index < testBones.Length; index++)
                {
                    int key = testBones[index].boneInfo.dicKey;
                    Quaternion target = startRotations[key] * Quaternion.Euler(8f + index, 12f + index, 4f);
                    fixture.dicFK[testBones[index].boneID].rot = target.eulerAngles;
                    targetRotations.Add(key, target);
                }
                poseA = Path.Combine(runDirectory, "pose-A.dat");
                poseB = Path.Combine(runDirectory, "pose-B.dat");
                SavePose(poseA, originalPose);
                SavePose(poseB, fixture);
                Check(true, "Two native pose files created under the assigned output folder",
                    new { a = Hash(poseA), b = Hash(poseB), bones = testBones.Select(b => b.guideObject.transformTarget.name).ToArray() });
            }

            private void SavePose(string path, PauseCtrl.FileInfo pose)
            {
                using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write))
                using (var writer = new BinaryWriter(stream))
                {
                    writer.Write("【pose】"); writer.Write(101); writer.Write(actor.oiCharInfo.sex);
                    writer.Write("TEMP Galatea126 acceptance"); pose.Save(writer);
                }
            }

            private void ResetPose()
            {
                Call(manager, "CancelForTimeline", actor);
                Call(dragApi, "CancelPoseResume", actor);
                if (DragActive()) Call(dragApi, "Commit", actor);
                Field(plugin, "Enabled").SetValue(null, false);
                Require(PauseCtrl.Load(actor, poseA), "Native baseline pose load failed");
                Check(At(startRotations, testBones) && !active.Contains(actor),
                    "Disabled Galatea loads source FK values immediately through the native loader");
                actor.animeSpeed = 0f;
                foreach (var snapshot in originalBones) snapshot.Restore();
                originalRoot.Restore();
                Call(detector, "AcceptCurrentPose", actor);
                Field(plugin, "Enabled").SetValue(null, true);
                Require(!active.Contains(actor) && !staging.Contains(actor), "Baseline retained pending Galatea work");
            }

            private void LoadTarget()
            {
                Require(PauseCtrl.Load(actor, poseB), "Native second FK pose load failed");
                actor.animeSpeed = 0f;
                Require(active.Contains(actor), "Native pose load did not start a real Galatea transition");
                Check(At(startRotations, testBones), "Pose load initially holds the source FK pose");
            }

            private IEnumerator DisabledTransition()
            {
                ResetPose();
                Field(plugin, "Enabled").SetValue(null, false);
                Require(PauseCtrl.Load(actor, poseB), "Disabled native target pose load failed");
                actor.animeSpeed = 0f;
                Check(At(targetRotations, testBones) && !active.Contains(actor),
                    "Disabled Galatea loads the target directly without a tween");
                yield return new WaitForEndOfFrame();
                Check(Visible(targetRotations, testBones) && WitnessUnchanged(),
                    "Disabled load reaches native transforms without affecting the witness");
            }

            private IEnumerator OrdinaryTransition()
            {
                ResetPose();
                LoadTarget();
                yield return WaitForTween("ordinary", null);
                Check(At(targetRotations, testBones), "All six FK channels reach the loaded target pose");
                Check(Visible(targetRotations, testBones), "Native bone transforms visibly reach the same target rotations");
                Check(WitnessUnchanged(), "Unselected witness data remains unchanged");
            }

            private IEnumerator KkpeCancellation()
            {
                ResetPose();
                LoadTarget();
                yield return null;
                object controller = KkpeController();
                object editor = Field(controller.GetType(), "_bonesEditor").GetValue(controller);
                var bone = testBones[0];
                object boneTween = FindBoneTween(bone);
                var saved = new Dictionary<FieldInfo, object>();
                foreach (string name in new[] { "_boneTarget", "_symmetricalEdition", "_oldFKRotationValue", "_oldFKTwinRotationValue" })
                {
                    FieldInfo field = Field(editor.GetType(), name);
                    saved[field] = field.GetValue(editor);
                }
                Quaternion edited = Quaternion.Euler(bone.boneInfo.changeAmount.rot) * Quaternion.Euler(17f, 0f, 0f);
                try
                {
                    Field(editor.GetType(), "_boneTarget").SetValue(editor, bone.guideObject.transformTarget);
                    Field(editor.GetType(), "_symmetricalEdition").SetValue(editor, false);
                    MethodInfo setter = editor.GetType().GetMethod("SetBoneTargetRotationFKNode", All, null,
                        new[] { typeof(Quaternion), typeof(bool) }, null);
                    Require(setter != null, "KKPE FK edit method signature changed");
                    setter.Invoke(editor, new object[] { edited, false });
                    Check(Near(bone.boneInfo.changeAmount.rot, edited), "Real KKPE FK setter accepts a single-bone edit without pushing Undo");
                    yield return new WaitForEndOfFrame();
                    yield return null;
                    Check((bool)Field(boneTween.GetType(), "Cancelled").GetValue(boneTween),
                        "Galatea detects the greater-than-0.5-degree external edit and cancels that bone");
                    yield return WaitForTween("kkpe-single-bone", bone);
                    Check(Near(bone.boneInfo.changeAmount.rot, edited), "KKPE edited FK rotation survives completion");
                    Check(At(targetRotations, testBones.Skip(1)), "Untouched FK bones still finish their transitions");
                    Check(WitnessUnchanged(), "KKPE edit and Galatea cancellation leave the witness unchanged");
                }
                finally { foreach (var pair in saved) pair.Key.SetValue(editor, pair.Value); }
            }

            private IEnumerator DragDollResume()
            {
                ResetPose();
                Require((bool)Call(dragApi, "Toggle", actor) && DragActive(), "Could not open the temporary DragDoll session");
                Require(PauseCtrl.Load(actor, poseB), "Native load with DragDoll active failed");
                actor.animeSpeed = 0f;
                Check(active.Contains(actor) && !DragActive() && DragPending(),
                    "Native load commits PLUS, defers its resume, and transfers FK ownership to Galatea");
                yield return WaitForTween("dragdoll-resume", null);
                // Observe the completion-frame endpoint before PLUS resumes on a later Update.
                Check(At(targetRotations, testBones) && !DragActive() && DragPending(),
                    "Target FK pose is reached before deferred PLUS resume");
                float deadline = Time.realtimeSinceStartup + 3f;
                while (!DragActive())
                {
                    Require(Time.realtimeSinceStartup < deadline, "Deferred PLUS resume timed out");
                    yield return null;
                }
                Check(!active.Contains(actor) && !DragPending(), "PLUS resumes after tween completion and clears pending load state");
                Call(dragApi, "Commit", actor);
                Check(!DragActive() && WitnessUnchanged(), "PLUS closes with the witness unchanged");
            }

            private IEnumerator DragDollTakeover()
            {
                ResetPose();
                LoadTarget();
                yield return null;
                Require(active.Contains(actor), "The takeover window was missed");
                Require((bool)Call(dragApi, "Toggle", actor), "Manual PLUS activation failed");
                Check(DragActive() && !active.Contains(actor), "PLUS ActiveChanged immediately cancels the ordinary tween");
                yield return new WaitForEndOfFrame();
                yield return null;
                Check(DragActive() && !active.Contains(actor) && !DragPending() && WitnessUnchanged(),
                    "Galatea stays cancelled while the same-character PLUS session remains active");
                Call(dragApi, "Commit", actor);
            }

            private IEnumerator WaitForTween(string phase, OCIChar.BoneInfo cancelled)
            {
                float deadline = Time.realtimeSinceStartup + 10f;
                bool intermediate = false;
                int recorded = 0;
                while (active.Contains(actor))
                {
                    Require(Time.realtimeSinceStartup < deadline, "Timed out waiting for " + phase);
                    object tween = active[actor];
                    float elapsed = (float)Field(tween.GetType(), "Elapsed").GetValue(tween);
                    float duration = (float)Field(manager, "Duration").GetValue(null);
                    if (elapsed > 0f && elapsed < duration)
                    {
                        var progressing = testBones.Where(b => !ReferenceEquals(b, cancelled)).ToArray();
                        intermediate |= progressing.Any(b => IsIntermediate(b));
                        if (recorded++ < 30) samples.Add(new { phase, elapsed, bones = testBones.Select(BoneValue).ToArray() });
                    }
                    if (phase == "dragdoll-resume")
                        Require(!DragActive() && DragPending(), "PLUS resumed before the Galatea tween completed");
                    Require(WitnessUnchanged(), "Witness changed during " + phase);
                    Require(actor.animeSpeed == 0f, "Temporary actor animation unexpectedly resumed");
                    Require(!(bool)timeline.GetProperty("isPlaying", All).GetValue(null, null), "Timeline unexpectedly started playing");
                    // Resume at Update to observe completion before PLUS's next-frame resume.
                    yield return null;
                }
                Check(intermediate, "Intermediate FK values observed during " + phase);
                samples.Add(new { phase = phase + "-data-endpoint", bones = testBones.Select(BoneValue).ToArray() });
                if (cancelled == null && phase == "ordinary")
                {
                    yield return new WaitForEndOfFrame();
                    samples.Add(new { phase = "ordinary-visible-endpoint", bones = testBones.Select(BoneValue).ToArray() });
                }
            }

            private bool IsIntermediate(OCIChar.BoneInfo bone)
            {
                Quaternion start = startRotations[bone.boneInfo.dicKey], target = targetRotations[bone.boneInfo.dicKey];
                Quaternion actual = Quaternion.Euler(bone.boneInfo.changeAmount.rot);
                float fromStart = Quaternion.Angle(start, actual), fromTarget = Quaternion.Angle(target, actual);
                float span = Quaternion.Angle(start, target);
                return fromStart > 0.1f && fromTarget > 0.1f && fromStart < span && fromTarget < span &&
                    Mathf.Abs(fromStart + fromTarget - span) < 0.2f;
            }

            private object FindBoneTween(OCIChar.BoneInfo bone)
            {
                object tween = active[actor];
                return ((IEnumerable)Field(tween.GetType(), "Bones").GetValue(tween)).Cast<object>()
                    .Single(b => ReferenceEquals(Field(b.GetType(), "Bone").GetValue(b), bone));
            }

            private object KkpeController()
            {
                Type type = Type.GetType("HSPE.PoseController, KKSPE", true);
                return actor.guideObject.transformTarget.GetComponents<Component>()
                    .SingleOrDefault(component => component != null && type.IsInstanceOfType(component));
            }

            private void Cleanup()
            {
                if (!stateCaptured || cleanupAttempted) return;
                cleanupAttempted = true;
                var failures = new List<Exception>();
                Action<Action> attempt = action => { try { action(); } catch (Exception error) { failures.Add(error); } };
                attempt(() => Call(manager, "CancelForTimeline", actor));
                attempt(() => Call(dragApi, "CancelPoseResume", actor));
                attempt(() => { if (DragActive()) Call(dragApi, "Commit", actor); });
                attempt(() => Field(plugin, "Enabled").SetValue(null, false));
                attempt(() => { if (originalPose != null) originalPose.Apply(actor); });
                attempt(() => { if (originalBones != null) foreach (var snapshot in originalBones) snapshot.Restore(); });
                attempt(() => { if (originalIk != null) foreach (var snapshot in originalIk) snapshot.Restore(); });
                attempt(() => originalRoot?.Restore());
                attempt(() => actor.animeSpeed = originalSpeed);
                attempt(() => staging.Remove(actor));
                attempt(() => ((IDictionary)Field(plugin.Assembly.GetType("Galatea.PosePatch", true), "_hipsPosStaging")
                    .GetValue(null)).Remove(actor));
                attempt(() => Call(detector, "AcceptCurrentPose", actor));
                attempt(() => detectorSnapshot?.Restore());
                attempt(() => Field(plugin, "Enabled").SetValue(null, originalEnabled));
                cleanupDone = failures.Count == 0;
                foreach (Exception error in failures) Failure(error);
                Check(cleanupDone, "Temporary actor restoration completed without cleanup errors");
            }

            internal void Failure(Exception error)
            { errors.Add(error.ToString()); }

            internal void RequireSuccess()
            {
                Require(completed && errors.Count == 0,
                    "Galatea126 acceptance failed or was incomplete. Read " + runDirectory + "/result.json");
            }

            private void OnLog(string text, string stack, LogType type)
            {
                if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;
                lock (runtimeErrors) runtimeErrors.Add(new { text, stack, type = type.ToString() });
            }

            internal void Finish()
            {
                try { Cleanup(); } catch (Exception error) { Failure(error); }
                Application.logMessageReceivedThreaded -= OnLog;
                lock (runtimeErrors)
                    if (runtimeErrors.Count != 0) errors.Add("Unity reported errors or exceptions; see runtimeErrors");
                if (runDirectory == null)
                {
                    Debug.LogError("Galatea126 preflight refused before writing results: " + string.Join("\n", errors));
                    return;
                }
                var result = new { status = completed && errors.Count == 0 ? "pass" : "failed",
                    scope = "Native PauseCtrl.Load and real FK/KKPE/DragDoll API calls on two disposable characters",
                    checks, samples, errors, runtimeErrors, cleanupDone, sceneSaved = false, cardSaved = false,
                    timelinePlayback = "not_tested", physicalMouse = "not_tested", nativePoseFiles = new[] { poseA, poseB },
                    limits = new[] { "No Galatea custom Timeline playback or cross-track ordering tested", "No hips-height transition tested",
                        "No physical mouse, Undo/Redo, scene/card persistence, or performance acceptance" } };
                File.WriteAllText(Path.Combine(runDirectory, "result.json"), JsonConvert.SerializeObject(result, Formatting.Indented));
                Debug.Log("Galatea126 receipt: " + Path.Combine(runDirectory, "result.json"));
            }

            private void Check(bool pass, string name, object data = null)
            {
                checks.Add(new { name, pass, data });
                Require(pass, name);
            }

            private bool DragActive() => (bool)Call(dragApi, "IsActive", actor);
            private bool DragPending() => (bool)Call(dragApi, "IsPoseResumePending", actor);
            private bool WitnessUnchanged() => Matches(witnessBones) && Matches(witnessIk) && witnessRoot.Matches() &&
                witness.oiCharInfo.enableFK == witnessFkEnabled && witness.oiCharInfo.enableIK == witnessIkEnabled &&
                witness.oiCharInfo.activeFK.SequenceEqual(witnessActiveFk) &&
                witness.oiCharInfo.activeIK.SequenceEqual(witnessActiveIk) &&
                witness.oiCharInfo.expression.SequenceEqual(witnessExpression) && witness.animeSpeed == 0f;

            private static object BoneValue(OCIChar.BoneInfo bone)
            {
                Vector3 data = bone.boneInfo.changeAmount.rot;
                Quaternion visible = bone.guideObject.transformTarget.localRotation;
                return new { name = bone.guideObject.transformTarget.name,
                    fk = new[] { data.x, data.y, data.z }, localRotation = new[] { visible.x, visible.y, visible.z, visible.w } };
            }

            private static bool At(Dictionary<int, Quaternion> expected, IEnumerable<OCIChar.BoneInfo> bones) =>
                bones.All(b => Near(b.boneInfo.changeAmount.rot, expected[b.boneInfo.dicKey]));
            private static bool Visible(Dictionary<int, Quaternion> expected, IEnumerable<OCIChar.BoneInfo> bones) =>
                bones.All(b => Quaternion.Angle(b.guideObject.transformTarget.localRotation, expected[b.boneInfo.dicKey]) < 0.2f);
        }

        private sealed class ChangeDetectorSnapshot
        {
            private readonly OCIChar character;
            private readonly IDictionary snapshots;
            private readonly object snapshotValue;
            private readonly HashSet<OCIChar> tweening;
            internal ChangeDetectorSnapshot(Type type, OCIChar character)
            {
                this.character = character;
                snapshots = (IDictionary)Field(type, "_snapshots").GetValue(null);
                if (snapshots.Contains(character)) snapshotValue = snapshots[character];
                tweening = (HashSet<OCIChar>)Field(type, "_tweening").GetValue(null);
            }
            internal void Restore()
            {
                if (snapshotValue == null) snapshots.Remove(character); else snapshots[character] = snapshotValue;
                tweening.Remove(character);
            }
        }

        private sealed class AmountSnapshot
        {
            private readonly ChangeAmount amount;
            private readonly Vector3 position, rotation, scale;
            internal AmountSnapshot(ChangeAmount amount)
            { this.amount = amount; position = amount.pos; rotation = amount.rot; scale = amount.scale; }
            internal void Restore() { amount.pos = position; amount.rot = rotation; amount.scale = scale; amount.OnChange(); }
            internal bool Matches() => Vector3.Distance(position, amount.pos) < 0.00001f &&
                Near(amount.rot, Quaternion.Euler(rotation)) && Vector3.Distance(scale, amount.scale) < 0.00001f;
        }

        private static AmountSnapshot[] SnapshotBones(OCIChar character) =>
            character.listBones.Where(b => b?.boneInfo != null).Select(b => new AmountSnapshot(b.boneInfo.changeAmount)).ToArray();
        private static bool Matches(AmountSnapshot[] values) => values != null && values.All(v => v.Matches());
        private static bool Near(Vector3 actual, Quaternion expected) => Quaternion.Angle(Quaternion.Euler(actual), expected) < 0.05f;
        private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
        private static string Hash(string path)
        {
            using (var input = File.OpenRead(path)) using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(input)).Replace("-", "").ToLowerInvariant();
        }
        private static object CheckedPlugin(string guid, string version, string expected)
        {
            Require(Chainloader.PluginInfos.TryGetValue(guid, out var info) && info.Instance != null,
                "Plugin is not loaded: " + guid);
            Require(info.Metadata.Version.ToString() == version && Hash(info.Instance.GetType().Assembly.Location) == expected,
                "Plugin version or SHA differs: " + guid);
            return info.Instance;
        }
        private static FieldInfo Field(Type type, string name)
        {
            for (Type current = type; current != null; current = current.BaseType)
            {
                FieldInfo field = current.GetField(name, All);
                if (field != null) return field;
            }
            throw new MissingFieldException(type.FullName, name);
        }
        private static object Call(Type type, string name, params object[] arguments)
        {
            MethodInfo method = type.GetMethods(All).Single(m => m.Name == name && m.GetParameters().Length == arguments.Length);
            return method.Invoke(null, arguments);
        }
    }
}
