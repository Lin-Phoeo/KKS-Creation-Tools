using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using BepInEx.Bootstrap;
using Studio;
using TMPro;
using UnityEngine;
using NativeBoxSelect = BoxSelect.KKS.BoxSelect;
using StudioApp = Studio.Studio;

namespace Codex.Wave4.BoxSelect183
{
    public static class BoxSelect183Checks
    {
        public const string PluginGuid = "org.fox.boxselect.kks";
        public const string PluginSha256 = "b211616665d3f9e730654686e818fa5be2599f6b1e9a94c4a3cab79061dc1fa9";
        public const string StudioSha256 = "ef0896bfc9ec4475825d3003281b699be3c21f54f3cfea77a0f2b622a3c29b89";
        const BindingFlags InstanceFields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        // Call synchronously on Unity's main thread with the host's existing temporary objects.
        public static Dictionary<string, object> Run(ObjectCtrlInfo[] targets)
        {
            var cases = new List<object>();
            var report = new Dictionary<string, object>
            {
                ["id"] = 183,
                ["status"] = "blocked",
                ["nativeEntryPass"] = false,
                ["restored"] = false,
                ["physicalDragAcceptance"] = false,
                ["chineseDisplayVerified"] = false,
                ["scope"] = "Live BoxSelect 1.1 GetObjects, GUI rectangle supplied as input, real active FK/IK guides, native selection readback",
                ["unverified"] = new[] { "Physical Alt/mouse drag and Update/OnGUI", "Camera-lock delegate lifecycle during a real drag",
                    "Occlusion, points behind the camera, shortcut coexistence", "Chinese glyphs and clipping", "Scene save and reload" },
                ["cases"] = cases
            };
            Snapshot saved = null;
            try
            {
                Require(targets != null && targets.Length != 0 && targets.All(t => t != null) &&
                    targets.Distinct().Count() == targets.Length, "Supply distinct live temporary Studio objects.");
                BepInEx.PluginInfo info;
                Require(Chainloader.PluginInfos.TryGetValue(PluginGuid, out info) && info.Instance != null,
                    "Box Select must already be loaded by the main host.");
                var plugin = info.Instance as NativeBoxSelect;
                Require(plugin != null && plugin.isActiveAndEnabled && info.Metadata.Version.ToString() == "1.1" &&
                    Sha(plugin.GetType().Assembly.Location) == PluginSha256, "Loaded Box Select identity differs from reviewed 1.1.");
                Require(Sha(typeof(StudioApp).Assembly.Location) == StudioSha256, "Studio API identity differs from the reviewed DLL.");
                var studio = StudioApp.Instance;
                var manager = Singleton<GuideObjectManager>.Instance;
                Require(studio != null && studio.treeNodeCtrl != null && manager != null && manager.guideInput != null,
                    "Native Studio selection services are not ready.");
                Require(targets.All(t => t.treeNodeObject != null && studio.dicObjectCtrl.ContainsKey(t.objectInfo.dicKey) &&
                    ReferenceEquals(studio.dicObjectCtrl[t.objectInfo.dicKey], t) &&
                    studio.dicInfo.ContainsKey(t.treeNodeObject) && ReferenceEquals(studio.dicInfo[t.treeNodeObject], t)),
                    "Every target must be a registered, already loaded scene object.");
                Require(targets.All(t => t is OCIChar || t is OCIItem), "Only native character/item bone lists are supported by this plugin.");
                var camera = Camera.main;
                Require(camera != null && Screen.width > 4 && Screen.height > 4, "A real Studio main camera and viewport are required.");
                Require(!Read<bool>(plugin, "isSelecting") && !manager.isOperationTarget &&
                    !Input.GetMouseButton(0) && !Input.GetMouseButton(1) && !Input.GetMouseButton(2),
                    "An existing selection/camera gesture is in progress.");
                Require(new HashSet<GuideObject>(Selected(manager)).SetEquals(InputSelected(manager.guideInput)),
                    "Native manager/input selections differ before this check.");
                var candidates = Candidates(targets);
                Require(candidates.Count >= 2 && candidates.All(g => g.changeAmount != null),
                    "At least two real active FK/IK guides are required. The module does not enable kinematics.");
                var points = candidates.Select(g => new Point(g, camera)).ToArray();
                Require(points.All(p => Finite(p.X) && Finite(p.Y) && Finite(p.Depth)), "A real guide projects to invalid coordinates.");
                var wide = new Rect(0, 0, Screen.width, Screen.height);
                var visible = points.Where(p => p.Inside(wide)).ToArray();
                Require(visible.Length >= 2, "Frame two active guides in the Studio viewport.");
                Rect narrow;
                Require(TrySubset(visible, wide, out narrow), "Two in-view guides must be separated by more than two GUI pixels.");
                report["identity"] = new { guid = PluginGuid, version = info.Metadata.Version.ToString(),
                    pluginSha256 = PluginSha256, studioSha256 = StudioSha256,
                    moduleSha256 = Sha(typeof(BoxSelect183Checks).Assembly.Location) };
                report["inputs"] = new { width = Screen.width, height = Screen.height,
                    targetKeys = targets.Select(t => t.objectInfo.dicKey).ToArray(), activeGuideCount = candidates.Count,
                    inViewGuideCount = visible.Length,
                    nativeMultiSelectFlags = candidates.Select(g => new { key = g.dicKey, enableMaluti = g.enableMaluti }).ToArray(),
                    projections = points.Select(p => p.Evidence()).ToArray() };
                saved = new Snapshot(plugin, studio, manager, candidates, targets.Select(t => t.treeNodeObject));
                report["status"] = "running";

                // Native tree selection prepares the input scope. No result membership is seeded here.
                manager.SetSelectSingle(null);
                studio.treeNodeCtrl.SelectSingle(null, false, true);
                studio.treeNodeCtrl.selectNodes = targets.Select(t => t.treeNodeObject).ToArray();
                Require(new HashSet<ObjectCtrlInfo>(studio.treeNodeCtrl.selectObjectCtrl).SetEquals(targets),
                    "Native tree selection did not retain exactly the supplied targets.");
                Require(new HashSet<GuideObject>(Candidates(studio.treeNodeCtrl.selectObjectCtrl)).SetEquals(candidates),
                    "A native selection callback changed the active candidate scope.");
                var preserved = Selected(manager).Where(g => !candidates.Contains(g)).ToArray();
                var getObjects = typeof(NativeBoxSelect).GetMethod("GetObjects", InstanceFields, null, Type.EmptyTypes, null);
                Require(getObjects != null && getObjects.ReturnType == typeof(void), "Exact native GetObjects entry is absent.");
                RunCase("narrow", narrow, points, preserved, plugin, manager, getObjects, saved, cases);
                RunCase("expand_multi", wide, points, preserved, plugin, manager, getObjects, saved, cases);
                RunCase("shrink_deselect", narrow, points, preserved, plugin, manager, getObjects, saved, cases);
                RunCase("expand_again", wide, points, preserved, plugin, manager, getObjects, saved, cases);
                RunCase("repeat_idempotent", wide, points, preserved, plugin, manager, getObjects, saved, cases);
                RunCase("zero_area_clear", Rect.zero, points, preserved, plugin, manager, getObjects, saved, cases);
                RunCase("restore_wide_for_no_tree_case", wide, points, preserved, plugin, manager, getObjects, saved, cases);

                studio.treeNodeCtrl.SelectSingle(null, false, true);
                Require(studio.treeNodeCtrl.selectObjectCtrl.Length == 0, "Native tree did not clear.");
                // The no-target branch must preserve the existing real multi-selection.
                RunNoopCase("no_tree_selection_noop", plugin, manager, getObjects, candidates, cases);
                report["nativeEntryPass"] = cases.All(c => (bool)c.GetType().GetProperty("pass").GetValue(c, null));
            }
            catch (Exception ex)
            {
                report["status"] = saved == null ? "blocked" : "failed";
                report["error"] = (ex is TargetInvocationException && ex.InnerException != null ? ex.InnerException : ex).ToString();
            }
            finally
            {
                if (saved != null)
                {
                    var cleanup = saved.Restore();
                    report["cleanup"] = cleanup;
                    report["restored"] = cleanup["restored"];
                    if (!Equals(cleanup["restored"], true)) report["status"] = "cleanup_failed";
                    else if (Equals(report["nativeEntryPass"], true)) report["status"] = "native_entry_pass";
                    else if (!report.ContainsKey("error")) report["status"] = "native_entry_failed";
                }
                else report["cleanup"] = new { attempted = false, reason = "No state mutation began." };
            }
            return report;
        }

        static void RunCase(string name, Rect rectangle, Point[] points, GuideObject[] preserved,
            NativeBoxSelect plugin, GuideObjectManager manager, MethodInfo getObjects, Snapshot saved, List<object> cases)
        {
            var expected = new HashSet<GuideObject>(preserved);
            expected.UnionWith(points.Where(p => p.Inside(rectangle)).Select(p => p.Guide));
            var before = new HashSet<GuideObject>(Selected(manager));
            Field(typeof(NativeBoxSelect), "selectionRect").SetValue(plugin, rectangle);
            getObjects.Invoke(plugin, null);
            var actual = new HashSet<GuideObject>(Selected(manager));
            var input = new HashSet<GuideObject>(InputSelected(manager.guideInput));
            bool selectionMatches = actual.SetEquals(expected);
            bool inputMatches = input.SetEquals(expected);
            int activeSelectionCount = actual.Count(g => g.isActive);
            bool activeMatches = activeSelectionCount == actual.Count &&
                points.Where(p => !expected.Contains(p.Guide)).All(p => !p.Guide.isActive);
            // GetObjects does not change poses or camera control. A modified native hook must be reported.
            bool posesUnchanged = saved.PosesUnchanged();
            bool camerasUnchanged = saved.CamerasUnchanged();
            bool pass = selectionMatches && inputMatches && activeMatches && posesUnchanged && camerasUnchanged;
            cases.Add(new { name, pass, rectangle = RectEvidence(rectangle), expected = Keys(expected), actual = Keys(actual),
                input = Keys(input), added = Keys(actual.Except(before)), removed = Keys(before.Except(actual)),
                candidateSelectedCount = points.Count(p => actual.Contains(p.Guide)), selectionMatches, inputMatches,
                hitCandidateCount = points.Count(p => p.Inside(rectangle)),
                acceptedHitCount = points.Count(p => p.Inside(rectangle) && actual.Contains(p.Guide)),
                multiSelectRejectedHitCount = points.Count(p => p.Inside(rectangle) && !actual.Contains(p.Guide)),
                activeSelectionCount, activeMatches, posesUnchanged, camerasUnchanged });
        }

        static void RunNoopCase(string name, NativeBoxSelect plugin, GuideObjectManager manager,
            MethodInfo getObjects, List<GuideObject> candidates, List<object> cases)
        {
            var before = new HashSet<GuideObject>(Selected(manager));
            var inputBefore = new HashSet<GuideObject>(InputSelected(manager.guideInput));
            var activeBefore = candidates.ToDictionary(g => g, g => g.isActive);
            Field(typeof(NativeBoxSelect), "selectionRect").SetValue(plugin, Rect.zero);
            getObjects.Invoke(plugin, null);
            var actual = new HashSet<GuideObject>(Selected(manager));
            var input = new HashSet<GuideObject>(InputSelected(manager.guideInput));
            bool activeMatches = candidates.All(g => g.isActive == activeBefore[g]);
            cases.Add(new { name, pass = actual.SetEquals(before) && input.SetEquals(inputBefore) && activeMatches,
                expected = Keys(before), actual = Keys(actual), input = Keys(input), activeMatches });
        }

        static List<GuideObject> Candidates(IEnumerable<ObjectCtrlInfo> objects)
        {
            var guides = new List<GuideObject>();
            foreach (var target in objects)
            {
                var actor = target as OCIChar;
                var item = target as OCIItem;
                var bones = actor != null ? actor.listBones : item == null ? null : item.listBones;
                if (bones != null)
                    guides.AddRange(bones.Where(b => b.guideObject != null && b.active &&
                        b.guideObject.transformTarget != null).Select(b => b.guideObject));
                if (actor != null)
                    guides.AddRange(actor.listIKTarget.Where(b => b.guideObject != null && b.active &&
                        b.guideObject.transformTarget != null).Select(b => b.guideObject));
            }
            return guides.Distinct().ToList();
        }

        sealed class Point
        {
            public readonly GuideObject Guide;
            public readonly float X, Y, Depth;
            public Point(GuideObject guide, Camera camera)
            {
                Guide = guide;
                Vector3 viewport = camera.WorldToViewportPoint(guide.transformTarget.position);
                X = viewport.x * Screen.width;
                Y = (1f - viewport.y) * Screen.height;
                Depth = viewport.z;
            }
            // GetObjects flips GUI top-origin Y into Unity viewport bottom-origin Y before Rect.Contains.
            public bool Inside(Rect r) { return X >= r.xMin && X < r.xMax && Y > r.yMin && Y <= r.yMax; }
            public object Evidence() { return new { key = Guide.dicKey, x = X, y = Y, depth = Depth }; }
        }

        static bool TrySubset(Point[] points, Rect wide, out Rect narrow)
        {
            for (int axis = 0; axis < 2; axis++)
            {
                var sorted = points.Select(p => axis == 0 ? p.X : p.Y).OrderBy(v => v).ToArray();
                for (int i = 1; i < sorted.Length; i++)
                {
                    if (sorted[i] - sorted[i - 1] <= 2f) continue;
                    float split = (sorted[i] + sorted[i - 1]) / 2f;
                    narrow = axis == 0 ? new Rect(0, 0, split, wide.height) : new Rect(0, 0, wide.width, split);
                    return true;
                }
            }
            narrow = Rect.zero;
            return false;
        }

        sealed class Snapshot
        {
            readonly NativeBoxSelect plugin;
            readonly StudioApp studio;
            readonly GuideObjectManager manager;
            readonly TreeNodeObject[] treeSelection;
            readonly GuideObject[] guideSelection;
            readonly GuideObject[] inputSelection;
            readonly Dictionary<int, ObjectCtrlInfo> objects;
            readonly Dictionary<TreeNodeObject, ObjectCtrlInfo> nodes;
            readonly Dictionary<TreeNodeObject, Color> nodeColors;
            readonly SavedGuide[] guides;
            readonly SavedPose[] poses;
            readonly SavedCamera[] cameras;
            readonly SavedText[] texts;
            readonly Dictionary<string, object> pluginFields;
            readonly int mode, inputIndex;
            readonly GuideObject operationTarget;
            readonly bool inputVisible, inputOutsideVisible;
            readonly bool pluginEnabled;

            public Snapshot(NativeBoxSelect plugin, StudioApp studio, GuideObjectManager manager,
                List<GuideObject> candidates, IEnumerable<TreeNodeObject> targetNodes)
            {
                this.plugin = plugin;
                this.studio = studio;
                this.manager = manager;
                treeSelection = studio.treeNodeCtrl.selectNodes;
                guideSelection = Selected(manager);
                inputSelection = InputSelected(manager.guideInput);
                objects = new Dictionary<int, ObjectCtrlInfo>(studio.dicObjectCtrl);
                nodes = new Dictionary<TreeNodeObject, ObjectCtrlInfo>(studio.dicInfo);
                nodeColors = treeSelection.Concat(targetNodes).Where(n => n != null).Distinct()
                    .ToDictionary(n => n, n => n.imageSelect.color);
                mode = manager.mode;
                operationTarget = manager.operationTarget;
                inputVisible = manager.guideInput.visible;
                inputOutsideVisible = manager.guideInput.outsideVisible;
                inputIndex = Read<int>(manager.guideInput, "_selectIndex");
                pluginEnabled = plugin.enabled;
                pluginFields = new[] { "selectionRect", "startPosition", "isSelecting", "ctrl", "_guideObjectManager" }
                    .ToDictionary(n => n, n => Field(typeof(NativeBoxSelect), n).GetValue(plugin));
                guides = candidates.Concat(guideSelection).Concat(inputSelection).Where(g => g != null)
                    .Distinct().Select(g => new SavedGuide(g)).ToArray();
                poses = guides.Select(g => g.Guide.changeAmount).Where(a => a != null).Distinct().Select(a => new SavedPose(a)).ToArray();
                var cameraList = UnityEngine.Object.FindObjectsOfType<Studio.CameraControl>().ToList();
                cameraList.Add(studio.cameraCtrl);
                cameraList.Add((Studio.CameraControl)pluginFields["ctrl"]);
                cameras = cameraList.Where(c => c != null).Distinct().Select(c => new SavedCamera(c)).ToArray();
                texts = new[] { "inputPos", "inputRot", "inputScale" }
                    .SelectMany(n => Read<TMP_InputField[]>(manager.guideInput, n)).Where(t => t != null)
                    .Distinct().Select(t => new SavedText(t)).ToArray();
                Require(texts.All(t => !t.Field.isFocused), "A native transform input is being edited.");
            }

            public bool PosesUnchanged() { return poses.All(p => p.PoseMatches()) && guides.All(g => g.TargetMatches()); }
            public bool CamerasUnchanged() { return cameras.All(c => c.Matches()); }

            public Dictionary<string, object> Restore()
            {
                var errors = new List<string>();
                // Each restoration is independent so one broken object does not skip the remaining cleanup.
                Attempt(errors, "clear current guide/input subscriptions", () => manager.SetSelectSingle(null));
                Attempt(errors, "tree selection", () =>
                {
                    studio.treeNodeCtrl.SelectSingle(null, false, true);
                    if (treeSelection.Length != 0) studio.treeNodeCtrl.selectNodes = treeSelection;
                });
                Attempt(errors, "guide selection", () =>
                {
                    manager.SetSelectSingle(null);
                    if (guideSelection.Length != 0) manager.SetSelectSingle(guideSelection[0]);
                    foreach (var guide in guideSelection.Skip(1)) manager.AddSelectMultiple(guide);
                    manager.mode = mode;
                    manager.operationTarget = operationTarget;
                });
                Attempt(errors, "input selection", () =>
                {
                    manager.guideInput.SetSelectSingle(inputSelection.FirstOrDefault());
                    foreach (var guide in inputSelection.Skip(1)) manager.guideInput.AddSelectMultiple(guide);
                    manager.guideInput.UpdateUI();
                    manager.guideInput.visible = inputVisible;
                    manager.guideInput.outsideVisible = inputOutsideVisible;
                    Field(typeof(GuideInput), "_selectIndex").SetValue(manager.guideInput, inputIndex);
                });
                foreach (var pose in poses) Attempt(errors, "pose and callback order", pose.Restore);
                foreach (var guide in guides.OrderBy(g => g.Guide.parentGuide != null))
                    Attempt(errors, "guide visual state and target transform", guide.Restore);
                foreach (var pair in nodeColors) Attempt(errors, "tree color", () => pair.Key.colorSelect = pair.Value);
                foreach (var camera in cameras) Attempt(errors, "camera control", camera.Restore);
                foreach (var text in texts) Attempt(errors, "native transform input", text.Restore);
                foreach (var pair in pluginFields)
                    Attempt(errors, "plugin " + pair.Key, () => Field(typeof(NativeBoxSelect), pair.Key).SetValue(plugin, pair.Value));
                Attempt(errors, "plugin enabled", () => plugin.enabled = pluginEnabled);

                var checks = new Dictionary<string, object>();
                Attempt(errors, "verify restored state", () =>
                {
                    checks["treeSelection"] = new HashSet<TreeNodeObject>(studio.treeNodeCtrl.selectNodes).SetEquals(treeSelection);
                    checks["guideSelection"] = new HashSet<GuideObject>(Selected(manager)).SetEquals(guideSelection);
                    checks["inputSelection"] = new HashSet<GuideObject>(InputSelected(manager.guideInput)).SetEquals(inputSelection);
                    checks["modeAndOperation"] = manager.mode == mode && manager.operationTarget == operationTarget;
                    checks["inputUi"] = manager.guideInput.visible == inputVisible && manager.guideInput.outsideVisible == inputOutsideVisible &&
                        Read<int>(manager.guideInput, "_selectIndex") == inputIndex && texts.All(t => t.Matches());
                    checks["guidesAndPoses"] = guides.All(g => g.Matches()) && poses.All(p => p.Matches());
                    checks["cameraControl"] = CamerasUnchanged();
                    checks["nodeColors"] = nodeColors.All(p => p.Key != null && p.Key.imageSelect.color.Equals(p.Value));
                    checks["sceneObjects"] = studio.dicObjectCtrl.Count == objects.Count &&
                        objects.All(p => studio.dicObjectCtrl.ContainsKey(p.Key) && ReferenceEquals(studio.dicObjectCtrl[p.Key], p.Value)) &&
                        studio.dicInfo.Count == nodes.Count && nodes.All(p => studio.dicInfo.ContainsKey(p.Key) &&
                            ReferenceEquals(studio.dicInfo[p.Key], p.Value));
                    checks["pluginFields"] = plugin != null && plugin.enabled == pluginEnabled &&
                        pluginFields.All(p => Equals(Field(typeof(NativeBoxSelect), p.Key).GetValue(plugin), p.Value));
                });
                return new Dictionary<string, object> { ["restored"] = errors.Count == 0 && checks.Count == 10 &&
                    checks.Values.All(v => Equals(v, true)), ["checks"] = checks, ["errors"] = errors.ToArray() };
            }
        }

        sealed class SavedGuide
        {
            public readonly GuideObject Guide;
            readonly bool active;
            readonly Transform target;
            readonly Vector3 position, scale;
            readonly Quaternion rotation;
            readonly Transform[] children;
            readonly int[] layers;
            readonly bool[] enabledChildren;
            public SavedGuide(GuideObject guide)
            {
                Guide = guide;
                active = guide.isActive;
                target = guide.transformTarget;
                position = target == null ? Vector3.zero : target.localPosition;
                rotation = target == null ? Quaternion.identity : target.localRotation;
                scale = target == null ? Vector3.one : target.localScale;
                children = guide.GetComponentsInChildren<Transform>(true);
                layers = children.Select(t => t.gameObject.layer).ToArray();
                enabledChildren = children.Select(t => t.gameObject.activeSelf).ToArray();
            }
            public bool TargetMatches() { return target == null || (target.localPosition.Equals(position) &&
                target.localRotation.Equals(rotation) && target.localScale.Equals(scale)); }
            public void Restore()
            {
                Require(Guide != null, "A saved guide was destroyed.");
                Guide.SetActive(active);
                for (int i = 0; i < children.Length; i++)
                {
                    Require(children[i] != null, "A saved guide child was destroyed.");
                    children[i].gameObject.layer = layers[i];
                    children[i].gameObject.SetActive(enabledChildren[i]);
                }
                if (target != null && !TargetMatches())
                {
                    target.localPosition = position;
                    target.localRotation = rotation;
                    target.localScale = scale;
                }
            }
            public bool Matches() { return Guide != null && Guide.isActive == active && TargetMatches() &&
                children.Select((t, i) => t != null && t.gameObject.layer == layers[i] &&
                    t.gameObject.activeSelf == enabledChildren[i]).All(v => v); }
        }

        sealed class SavedPose
        {
            readonly ChangeAmount amount;
            readonly Vector3 position, rotation, scale;
            readonly Action onPosition, onPositionAfter, onRotation;
            readonly Action<Vector3> onScale;
            public SavedPose(ChangeAmount amount)
            {
                this.amount = amount;
                position = amount.pos; rotation = amount.rot; scale = amount.scale;
                onPosition = amount.onChangePos; onPositionAfter = amount.onChangePosAfter;
                onRotation = amount.onChangeRot; onScale = amount.onChangeScale;
            }
            public bool PoseMatches() { return amount.pos.Equals(position) && amount.rot.Equals(rotation) && amount.scale.Equals(scale); }
            public void Restore()
            {
                if (!amount.pos.Equals(position)) amount.pos = position;
                if (!amount.rot.Equals(rotation)) amount.rot = rotation;
                if (!amount.scale.Equals(scale)) amount.scale = scale;
                amount.onChangePos = onPosition; amount.onChangePosAfter = onPositionAfter;
                amount.onChangeRot = onRotation; amount.onChangeScale = onScale;
            }
            public bool Matches() { return PoseMatches() && Equals(amount.onChangePos, onPosition) &&
                Equals(amount.onChangePosAfter, onPositionAfter) && Equals(amount.onChangeRot, onRotation) &&
                Equals(amount.onChangeScale, onScale); }
        }

        sealed class SavedCamera
        {
            readonly Studio.CameraControl controller;
            readonly Studio.CameraControl.NoCtrlFunc condition;
            readonly bool enabled;
            readonly Studio.CameraControl.CameraData data;
            public SavedCamera(Studio.CameraControl controller)
            {
                this.controller = controller; condition = controller.noCtrlCondition;
                enabled = controller.enabled; data = controller.Export();
            }
            public void Restore()
            {
                Require(controller != null, "A saved camera controller was destroyed.");
                controller.noCtrlCondition = condition;
                controller.enabled = enabled;
                if (enabled)
                {
                    var current = controller.Export();
                    if (!current.pos.Equals(data.pos) || !current.rotate.Equals(data.rotate) ||
                        !current.distance.Equals(data.distance) || !current.parse.Equals(data.parse))
                        controller.Import(data);
                    controller.cameraAngle = data.rotate;
                    if (controller.transBase != null)
                        controller.transform.position = controller.transform.rotation * data.distance + controller.transBase.TransformPoint(data.pos);
                    else controller.transform.position = controller.transform.rotation * data.distance + data.pos;
                }
            }
            public bool Matches()
            {
                if (controller == null || controller.enabled != enabled || !ReferenceEquals(controller.noCtrlCondition, condition)) return false;
                var current = controller.Export();
                return current.pos.Equals(data.pos) && current.rotate.Equals(data.rotate) &&
                    current.distance.Equals(data.distance) && current.parse.Equals(data.parse);
            }
        }

        sealed class SavedText
        {
            public readonly TMP_InputField Field;
            readonly string text;
            readonly bool interactable;
            public SavedText(TMP_InputField field) { Field = field; text = field.text; interactable = field.interactable; }
            public void Restore() { Require(Field != null, "A native transform field was destroyed."); Field.text = text; Field.interactable = interactable; }
            public bool Matches() { return Field != null && Field.text == text && Field.interactable == interactable; }
        }

        static GuideObject[] Selected(GuideObjectManager manager) { return manager.selectObjects ?? new GuideObject[0]; }
        static GuideObject[] InputSelected(GuideInput input) { return Read<HashSet<GuideObject>>(input, "hashSelectObject").ToArray(); }
        static int[] Keys(IEnumerable<GuideObject> guides) { return guides.Select(g => g.dicKey).OrderBy(k => k).ToArray(); }
        static object RectEvidence(Rect r) { return new { x = r.x, y = r.y, width = r.width, height = r.height }; }
        static bool Finite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        static T Read<T>(object target, string name) { return (T)Field(target.GetType(), name).GetValue(target); }
        static FieldInfo Field(Type type, string name)
        {
            var field = type.GetField(name, InstanceFields);
            Require(field != null, "Exact native field absent: " + type.FullName + "." + name);
            return field;
        }
        static void Attempt(List<string> errors, string label, Action action)
        {
            try { action(); }
            catch (Exception ex) { errors.Add(label + ": " + ex); }
        }
        static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
        public static string Sha(string path)
        {
            using (var hash = SHA256.Create())
            using (var stream = File.OpenRead(path))
                return BitConverter.ToString(hash.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        }
    }
}
