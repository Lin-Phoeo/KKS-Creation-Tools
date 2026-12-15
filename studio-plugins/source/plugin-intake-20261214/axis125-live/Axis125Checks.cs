using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using HarmonyLib;
using Studio;
using UnityEngine;
using UnityEngine.EventSystems;
using StudioApp = Studio.Studio;

public sealed partial class BatchHarness
{
    public IEnumerator CheckAxis125()
    {
        var test = new Axis125(this);
        report["axis125"] = test.Data;
        test.Bind();
        try
        {
            yield return Guard(test.Exercise());
        }
        finally
        {
            test.Restore();
        }
        yield return Settle(4);
        test.VerifyReturn();
        yield return test.ChineseUi();
    }

    sealed class Axis125
    {
        const string PluginId = "StudioExtraMoveAxis";
        const string Original = "680db3a76d8532afd4dedc907beb56fcaa70789397025e1ff9b21f826260c1dc";
        const string Candidate = "05b79b0b70a89a2e552fac5428fd41a31e2803a33cc7e55c02a63a0d9b57a8cd";
        const string Localizer = "codex.studio.configuration.chinese.display";
        const string Manager = "com.bepis.bepinex.configurationmanager";
        readonly BatchHarness host;
        readonly OCIChar person;
        readonly StudioApp studio = StudioApp.Instance;
        readonly GuideObjectManager guides = Singleton<GuideObjectManager>.Instance;
        readonly UndoRedoManager history = Singleton<UndoRedoManager>.Instance;
        readonly Camera camera = Camera.main;
        readonly EventSystem events = EventSystem.current;
        readonly string owner = "local.kks.axis125." + Guid.NewGuid().ToString("N");
        readonly List<string> cleanup = new List<string>();
        public readonly Dictionary<string, object> Data = new Dictionary<string, object>();

        BaseUnityPlugin plugin;
        Type type, hooks;
        bool candidate;
        ConfigEntry<bool> show, reference;
        GameObject root, rotation;
        StudioScene scene;
        GameCursor cursor;
        GuideObject right, forearm, hand, left;
        GuideObject[] watched;
        MethodInfo scroll, exitHover;
        Harmony inputs;
        Stack<ICommand> undo, redo;
        ICommand[] priorUndo;
        ICommand pending;
        TreeNodeObject oldNode;
        GuideObject oldGuide;
        bool oldInputVisible, oldAxis, oldCursorVisible, oldCameraLock;
        bool oldShow, oldReference, oldSave, oldAny;
        float oldSpeed;
        int oldMode;
        string configHash;
        PauseCtrl.FileInfo pose;
        Studio.CameraControl.CameraData view;
        ChangeAmount[] saved;
        GuideBase oldFinished;
        Dictionary<GuideMove, Transform> moveRoots;
        Dictionary<GuideMove, GuideMove.MoveCalc> moveModes;
        Dictionary<GameObject, bool> ringStates;
        const string AxisImage = "StudioExtraMoveAxis-FK.png";
        const string F1Image = "StudioExtraMoveAxis-F1.png";

        public Axis125(BatchHarness host)
        {
            this.host = host;
            person = host.actor;
            Data["behavior"] = Data["chineseUi"] = "incomplete";
            Data["restored"] = false;
            Data["cleanupErrors"] = cleanup;
            Data["input"] = "Studio EventSystem dispatch and PLUS wheel call sites, synthetic pointer and keys";
        }

        T Field<T>(string name) => (T)ReadField(plugin, name);
        T Hook<T>(string name) => (T)hooks.GetField(name, All).GetValue(null);
        GuideObject[] Selected => guides.selectObjects ?? Array.Empty<GuideObject>();
        HashSet<GuideObject> InputSelection => (HashSet<GuideObject>)ReadField(guides.guideInput, "hashSelectObject");
        bool AtBaseline => undo.SequenceEqual(priorUndo) && redo.Count == 0 && !history.CanRedo &&
            history.CanUndo == (priorUndo.Length != 0);
        bool Released => !guides.isOperationTarget && !GameCursor.isLock && cursor.enabled &&
            studio.cameraCtrl.isCursorLock == oldCameraLock && Cursor.visible == oldCursorVisible &&
            !Hook<bool>("_locked") && !Field<bool>("_extraGizmoDragActive") &&
            !Field<bool>("_suppressNativeRotationUndo") && !Field<bool>("RotationUndoActive") &&
            Field<GuideBase>("_rotationUndoSource") == null && !Field<bool>("_customDragActive") &&
            !Field<bool>("_rightDragActive") && !Field<bool>("_extraGizmoShiftRollMode") &&
            (!candidate || Hook<GuideBase>("_cornerDragHandle") == null);

        void Idle()
        {
            host.Require(studio == StudioApp.Instance && person == host.actor && studio.dicObjectCtrl.Count == 1 &&
                StudioApp.GetCtrlInfo(person.objectInfo.dicKey) == person && camera == Camera.main && events == EventSystem.current &&
                !Input.GetMouseButton(0) && !Input.GetMouseButton(1) && !Input.GetMouseButton(2) &&
                !Input.GetKey(KeyCode.LeftControl) && !Input.GetKey(KeyCode.RightControl) &&
                !Input.GetKey(KeyCode.LeftShift) && !Input.GetKey(KeyCode.RightShift) && Released,
                "125 needs the idle TempActor scene and released input");
        }

        GuideObject Bone(string name)
        {
            var bone = person.listBones.Single(b => b.guideObject && b.guideObject.transformTarget &&
                string.Equals(b.guideObject.transformTarget.name, name, StringComparison.OrdinalIgnoreCase));
            var guide = bone.guideObject;
            host.Require(guide.enableRot && guide.changeAmount != null &&
                ReferenceEquals(StudioApp.GetChangeAmount(guide.dicKey), guide.changeAmount), "125 missing live FK " + name);
            return guide;
        }

        public void Bind()
        {
            host.Require(person != null && person.charInfo && person.fkCtrl && studio && camera && events &&
                studio.ociCamera == null && guides && history, "125 call after successful TempActor()");
            var info = Chainloader.PluginInfos[PluginId];
            plugin = info.Instance;
            type = plugin.GetType();
            string path = type.Assembly.Location;
            string hash = Sha(path);
            string module = type.Module.ModuleVersionId.ToString();
            candidate = hash == Candidate && module == "60e6d03a-75ed-46aa-9314-1f6fbe22763c";
            bool original = hash == Original && module == "d5d710ec-89fc-4817-a0a5-ea266b627337";
            var identity = new { guid = info.Metadata.GUID, name = info.Metadata.Name, version = info.Metadata.Version.ToString(),
                path, sha256 = hash, mvid = module, candidate, actorKey = person.objectInfo.dicKey };
            Data["identity"] = identity;
            host.Check((candidate || original) && plugin.isActiveAndEnabled && identity.guid == PluginId &&
                identity.name == "ExtraMoveAxisPLUS" && identity.version == "2.0" &&
                type.FullName == "StudioExtraMoveAxis.StudioExtraMoveAxisPlugin" &&
                string.Equals(Path.GetFullPath(path), Path.GetFullPath(Path.Combine(Paths.PluginPath, "KKS_StudioExtraMoveAxis.dll")),
                    StringComparison.OrdinalIgnoreCase), "125 reviewed PLUS binary in the current process", identity);
            hooks = type.GetNestedType("Hooks", All);
            scroll = type.GetMethod("HandleBoneScroll", All);
            exitHover = type.GetMethod("CheckHoverExit", All);
            root = Field<GameObject>("_gizmoRoot");
            rotation = Field<GameObject>("_rotObj");
            scene = UnityEngine.Object.FindObjectOfType<StudioScene>();
            cursor = Singleton<GameCursor>.Instance;
            host.Require(root && root.activeInHierarchy && root.transform.parent == camera.transform && rotation &&
                rotation.transform.parent == root.transform && Field<Camera>("_camera") == camera &&
                ReferenceEquals(Field<object>("_selectedObjects"), ReadField(guides, "hashSelectObject")) &&
                scroll != null && exitHover != null && scene && cursor && current == null &&
                UnityEngine.Object.FindObjectOfType<Studio.CameraControl>() == studio.cameraCtrl, "125 PLUS initialization");
            right = Bone("cf_j_arm00_r");
            forearm = Bone("cf_j_forearm01_r");
            hand = Bone("cf_j_hand_r");
            left = Bone("cf_j_arm00_l");
            watched = new[] { right, forearm, hand, left, person.guideObject };
            saved = Snapshot();
            pose = new PauseCtrl.FileInfo(person);
            view = studio.cameraCtrl.Export();
            oldSpeed = person.animeSpeed;
            oldNode = studio.treeNodeCtrl.selectNodes.SingleOrDefault();
            oldGuide = Selected.SingleOrDefault();
            oldMode = guides.mode;
            oldInputVisible = guides.guideInput.visible;
            oldAxis = studio.workInfo.visibleAxis;
            oldCameraLock = studio.cameraCtrl.isCursorLock;
            oldCursorVisible = Cursor.visible;
            show = Field<ConfigEntry<bool>>("_showGizmo");
            reference = Field<ConfigEntry<bool>>("_referenceToSelectedObject");
            oldShow = show.Value;
            oldReference = reference.Value;
            oldAny = Field<bool>("_lastAnySelected");
            oldSave = plugin.Config.SaveOnConfigSet;
            configHash = Sha(plugin.Config.ConfigFilePath);
            moveRoots = Field<GuideMove[]>("_guideMoves").ToDictionary(m => m, m => (Transform)ReadField(m, "transformRoot"));
            moveModes = moveRoots.Keys.ToDictionary(m => m, m => m.moveCalc);
            ringStates = watched.SelectMany(g => g.GetComponentsInChildren<GuideRotation>(true))
                .Concat(rotation.GetComponentsInChildren<GuideRotation>(true)).Select(r => r.gameObject)
                .Distinct().ToDictionary(g => g, g => g.activeSelf);
            if (candidate) oldFinished = Hook<GuideBase>("_finishedCornerDrag");
            undo = (Stack<ICommand>)ReadField(history, "undo");
            redo = (Stack<ICommand>)ReadField(history, "redo");
            priorUndo = undo.ToArray();
            Idle();
            host.Require(!File.Exists(Path.Combine(host.output, AxisImage)) && !File.Exists(Path.Combine(host.output, F1Image)),
                "125 fresh evidence folder required");
            host.Require(AtBaseline && InputSelection.SetEquals(Selected) && !Field<bool>("_isShiftScrollingActive") &&
                Field<object>("_fingerSyncChildren") == null && !Field<bool>("_shiftRollCooldown") &&
                oldCursorVisible && (!oldGuide || oldGuide == person.guideObject) && (!oldNode || oldNode == person.treeNodeObject) &&
                !pose.enableIK && !pose.enableFK, "125 need fresh actor, single root or empty selection, no gesture or Redo");
            Data["before"] = new { oldMode, oldAxis, oldShow, oldReference, oldCameraLock, configHash,
                selected = guides.selectObjectKey, undo = priorUndo.Length, keys = watched.Select(g => g.dicKey).ToArray() };
            Data["interruption"] = candidate ? "pending" : "unavailable on installed original";
        }

        // Redirect only the two PLUS methods, and only for the duration of a synchronous call.
        static Axis125 current;
        Vector3 mouse;
        float wheel;
        bool shift, held;
        static Vector3 Mouse() => current == null ? Input.mousePosition : current.mouse;
        static float Wheel(string axis) => current != null && axis == "Mouse ScrollWheel" ? current.wheel : Input.GetAxis(axis);
        static bool Key(KeyCode key) => current == null ? Input.GetKey(key) : current.shift && key == KeyCode.LeftShift;
        static bool Button(int index) => current == null ? Input.GetMouseButton(index) : current.held && index == 0;

        static IEnumerable<CodeInstruction> ReplaceInputs(IEnumerable<CodeInstruction> instructions)
        {
            foreach (var instruction in instructions)
            {
                var call = instruction.operand as MethodInfo;
                if (call?.DeclaringType == typeof(Input))
                {
                    string bridge = null;
                    switch (call.Name)
                    {
                        case "get_mousePosition": bridge = nameof(Mouse); break;
                        case "GetAxis": bridge = nameof(Wheel); break;
                        case "GetKey": bridge = nameof(Key); break;
                        case "GetMouseButton": bridge = nameof(Button); break;
                    }
                    if (bridge != null) instruction.operand = typeof(Axis125).GetMethod(bridge, All);
                }
                yield return instruction;
            }
        }

        void Spin(int step, bool multi = false, bool outside = false, bool dragging = false)
        {
            mouse = outside ? camera.ViewportToScreenPoint(new Vector3(.05f, .9f, 1f)) : camera.WorldToScreenPoint(root.transform.position);
            wheel = step * .1f;
            shift = multi;
            held = dragging;
            current = this;
            try { (step == 0 ? exitHover : scroll).Invoke(plugin, null); }
            finally { current = null; }
        }

        void Selection(string step, params GuideObject[] expected)
        {
            var selected = Selected;
            var evidence = new { keys = guides.selectObjectKey, names = selected.Select(g => g.transformTarget.name).ToArray(),
                active = selected.Where(g => g.isActive).Select(g => g.dicKey).ToArray(), undo = undo.Count, redo = redo.Count };
            host.Check(AtBaseline && studio.treeNodeCtrl.selectNode == person.treeNodeObject && guides.mode == 1 &&
                selected.Length == expected.Length && expected.All(g => g.isActive && selected.Contains(g)) &&
                (expected.Length != 1 || InputSelection.SetEquals(expected)), "125 " + step, evidence);
        }

        PointerEventData Pointer(Vector2 point) => new PointerEventData(events) {
            pointerId = -1, position = point, pressPosition = point, clickCount = 1, button = PointerEventData.InputButton.Left
        };

        void SelectBone(GuideObject bone)
        {
            var target = bone.guideSelect;
            host.Require(target && target.isActiveAndEnabled && target.draw && target.guideObject == bone,
                "125 FK point unavailable " + bone.transformTarget.name);
            var pointer = Pointer(camera.WorldToScreenPoint(target.transform.position));
            host.Require(ExecuteEvents.Execute(target.gameObject, pointer, ExecuteEvents.pointerClickHandler), "125 FK point click");
            Selection("FK point " + bone.transformTarget.name, bone);
        }

        GuideRotation Ring(GuideRotation.RotationAxis axis) => rotation.GetComponentsInChildren<GuideRotation>(true)
            .Single(g => g.axis == axis && g.transform.parent == rotation.transform);

        static bool Visible(GuideRotation handle) => handle.isActiveAndEnabled && handle.draw &&
            handle.GetComponentsInChildren<Renderer>().Any(r => r.enabled) &&
            handle.GetComponentsInChildren<Collider>().Any(c => c.enabled);

        public IEnumerator Exercise()
        {
            plugin.Config.SaveOnConfigSet = false;
            inputs = new Harmony(owner);
            var replace = new HarmonyMethod(typeof(Axis125).GetMethod(nameof(ReplaceInputs), All));
            inputs.Patch(scroll, transpiler: replace);
            inputs.Patch(exitHover, transpiler: replace);
            person.animeSpeed = 0;
            if (!oldAxis) scene.OnClickAxis();
            studio.treeNodeCtrl.SelectSingle(person.treeNodeObject, false, false);
            guides.mode = 1;
            person.ActiveKinematicMode(OICharInfo.KinematicMode.FK, true, false);
            person.ActiveFK(OIBoneInfo.BoneGroup.Body, true);
            show.Value = false;
            yield return Settle(3);
            host.Check(!rotation.activeInHierarchy && !Field<bool>("ShowGizmo") && person.fkCtrl.enabled,
                "125 FK enabled and corner hidden with the option off");
            show.Value = true;
            yield return Settle(4);
            Idle();
            SelectBone(right);
            yield return Settle(3);
            var viewport = camera.WorldToViewportPoint(root.transform.position);
            host.Check(rotation.activeInHierarchy && Field<bool>("ShowGizmo") && viewport.z > 0 &&
                Mathf.Abs(viewport.x - .9f) < .03f && Mathf.Abs(viewport.y - .14f) < .03f &&
                !Field<GameObject>("_moveObj").activeInHierarchy && !Field<GameObject>("_scaleObj").activeInHierarchy,
                "125 PLUS corner rotation visible in the camera viewport", viewport);
            Spin(1, outside: true);
            Selection("wheel outside corner ignored", right);
            Spin(1);
            yield return Settle(2);
            Selection("wheel up to right forearm", forearm);
            host.Check(!Ring(GuideRotation.RotationAxis.X).gameObject.activeSelf && Visible(Ring(GuideRotation.RotationAxis.Y)) &&
                !Ring(GuideRotation.RotationAxis.Z).gameObject.activeSelf, "125 elbow exposes only Y among rings");
            Spin(-1);
            Selection("wheel down to right upper arm", right);
            Spin(1, multi: true);
            Selection("Shift wheel adds forearm", right, forearm);
            Spin(1, multi: true);
            Selection("Shift wheel adds hand", right, forearm, hand);
            Spin(1, multi: true);
            Selection("Shift wheel remains capped at three", right, forearm, hand);
            Spin(0, outside: true);
            Selection("leaving the corner restores the first bone", right);
            host.Require(!forearm.isActive && !hand.isActive && !Field<bool>("_isShiftScrollingActive"), "125 stale multiselection");
            yield return Settle(2);
            ScreenCapture.CaptureScreenshot(Path.Combine(host.output, AxisImage));
            yield return new WaitForEndOfFrame();
            if (candidate)
            {
                yield return Rotate(GuideRotation.RotationAxis.X, right, interrupted: true);
                Data["interruption"] = "focus callback and late events passed";
            }
            yield return Rotate(GuideRotation.RotationAxis.X, right);
            yield return Rotate(GuideRotation.RotationAxis.Z, right);
            yield return Rotate(GuideRotation.RotationAxis.XYZ, right, switchBone: true);
            Selection("drag ended on forearm", forearm);
            yield return Rotate(GuideRotation.RotationAxis.Y, forearm);
            SelectBone(left);
            yield return Settle(2);
            yield return new WaitForEndOfFrame();
            yield return Rotate(GuideRotation.RotationAxis.Y, left);
            Data["cornerImage"] = ImageEvidence(AxisImage);
            Data["behavior"] = "pass";
        }

        ChangeAmount[] Snapshot() => watched.Select(g => g.changeAmount.Clone()).ToArray();
        static bool Close(Vector3 a, Vector3 b) => Quaternion.Angle(Quaternion.Euler(a), Quaternion.Euler(b)) < .1f;
        bool Matches(ChangeAmount[] state) => watched.Select((g, i) =>
            g.changeAmount.pos == state[i].pos && g.changeAmount.scale == state[i].scale &&
            Close(g.changeAmount.rot, state[i].rot)).All(ok => ok);

        Vector2 Point(GuideRotation handle, float angle)
        {
            var tr = handle.transform;
            if (handle.axis == GuideRotation.RotationAxis.XYZ) return camera.WorldToScreenPoint(tr.position);
            // GuideRotation intersects the plane normal to local X and measures atan2(local Z, local Y).
            float radius = handle.GetComponentInChildren<Renderer>().bounds.extents.magnitude * .65f;
            var radial = tr.TransformVector(Vector3.up * Mathf.Cos(angle) + Vector3.forward * Mathf.Sin(angle));
            var world = tr.position + radius * radial.normalized;
            return camera.WorldToScreenPoint(world);
        }

        void Dispatch<T>(GuideRotation handle, PointerEventData pointer, ExecuteEvents.EventFunction<T> action)
            where T : IEventSystemHandler
        {
            host.Require(ExecuteEvents.Execute(handle.gameObject, pointer, action), "125 missing event handler " + typeof(T).Name);
        }

        void DragTo(GuideRotation handle, PointerEventData pointer, Vector2 end)
        {
            pointer.delta = end - pointer.position;
            pointer.position = end;
            Dispatch(handle, pointer, ExecuteEvents.dragHandler);
        }

        void Gesture(GuideRotation handle, GuideObject first, bool switchBone, bool interrupted)
        {
            var pointer = Pointer(Point(handle, .55f));
            pointer.pointerDrag = handle.gameObject;
            pointer.pointerPress = handle.gameObject;
            Dispatch(handle, pointer, ExecuteEvents.pointerDownHandler);
            try
            {
                Dispatch(handle, pointer, ExecuteEvents.initializePotentialDrag);
                Dispatch(handle, pointer, ExecuteEvents.beginDragHandler);
                pointer.dragging = true;
                host.Check(handle.isDrag && Field<bool>("RotationUndoActive") && Field<GuideBase>("_rotationUndoSource") == handle &&
                    Field<bool>("_extraGizmoDragActive") && Hook<bool>("_locked") && GameCursor.isLock &&
                    !cursor.enabled && !studio.cameraCtrl.isCursorLock && (!candidate || Hook<GuideBase>("_cornerDragHandle") == handle),
                    "125 PLUS owns the active corner drag", new { axis = handle.axis.ToString(), pointer.position });
                if (switchBone)
                {
                    Vector3 original = first.changeAmount.rot;
                    DragTo(handle, pointer, pointer.position + new Vector2(11f, 4f));
                    Vector3 afterFirst = first.changeAmount.rot;
                    Vector3 beforeSecond = forearm.changeAmount.rot;
                    Spin(1, dragging: true);
                    Selection("wheel changes target during one drag", forearm);
                    DragTo(handle, pointer, pointer.position + new Vector2(-8f, 5f));
                    host.Check(!Close(original, afterFirst) && Close(afterFirst, first.changeAmount.rot) &&
                        !Close(beforeSecond, forearm.changeAmount.rot), "125 each leg moved only its current FK target",
                        new { original, afterFirst, beforeSecond, afterSecond = forearm.changeAmount.rot });
                }
                else
                {
                    DragTo(handle, pointer, Point(handle, .70f));
                    DragTo(handle, pointer, Point(handle, .85f));
                }
                host.Require(AtBaseline, "125 premature history entry");
                if (interrupted)
                {
                    type.GetMethod("OnApplicationFocus", All).Invoke(plugin, new object[] { false });
                    var afterLoss = Snapshot();
                    host.Check(!handle.isDrag && Released && Hook<GuideBase>("_finishedCornerDrag") == handle &&
                        undo.Count == priorUndo.Length + 1, "125 focus loss releases corner and commits once");
                    var command = undo.Peek();
                    DragTo(handle, pointer, Point(handle, 1.1f));
                    Dispatch(handle, pointer, ExecuteEvents.endDragHandler);
                    host.Check(Matches(afterLoss) && undo.Count == priorUndo.Length + 1 && ReferenceEquals(command, undo.Peek()) &&
                        !handle.isDrag && Released, "125 late drag and release ignored");
                }
            }
            finally
            {
                try
                {
                    // Avoid GameCursor.SetCursorLock(false) warping the desktop pointer on normal synthetic releases.
                    if (Hook<bool>("_locked") && GameCursor.isLock) cursor.UnLockCursor();
                    if (handle.isDrag || Field<GuideBase>("_rotationUndoSource") == handle)
                        Dispatch(handle, pointer, ExecuteEvents.endDragHandler);
                }
                finally
                {
                    pointer.dragging = false;
                    Dispatch(handle, pointer, ExecuteEvents.pointerUpHandler);
                }
            }
        }

        bool Owned(ICommand command, GuideObject[] expected)
        {
            if (command.GetType().DeclaringType != type || command.GetType().Name != "RotationUndoCommand") return false;
            var targets = ((IEnumerable)ReadField(command, "_targets")).Cast<object>().ToArray();
            return targets.Length > 0 && targets.All(t => expected.Any(g =>
                ReferenceEquals(ReadField(t, "Guide"), g) && ReferenceEquals(ReadField(t, "Amount"), g.changeAmount) &&
                (int)ReadField(t, "Key") == g.dicKey));
        }

        bool Applied => pending != null && undo.Count == priorUndo.Length + 1 && ReferenceEquals(undo.Peek(), pending) &&
            undo.Skip(1).SequenceEqual(priorUndo) && redo.Count == 0 && history.CanUndo && !history.CanRedo;
        bool Undone => pending != null && undo.SequenceEqual(priorUndo) && redo.Count == 1 && ReferenceEquals(redo.Peek(), pending) &&
            history.CanUndo == (priorUndo.Length > 0) && history.CanRedo;

        void ReleaseHistory()
        {
            if (pending == null) return;
            if (Applied) history.Undo();
            host.Require(Undone, "125 cannot release a foreign history entry");
            redo.Pop();
            typeof(UndoRedoManager).GetProperty("CanRedo", All).SetValue(history, false, null);
            pending = null;
        }

        void ReadPose(string name, ChangeAmount[] expected, GuideObject[] targets, bool historyOk)
        {
            var rows = targets.Select(g => new { key = g.dicKey, value = g.changeAmount.rot,
                local = g.transformTarget.localEulerAngles }).ToArray();
            host.Check(historyOk && Released && Matches(expected) && rows.All(row => Close(row.local, row.value)) &&
                Selected.SequenceEqual(new[] { targets.Last() }), "125 " + name, new { rows, undo = undo.Count, redo = redo.Count });
        }

        IEnumerator Rotate(GuideRotation.RotationAxis axis, GuideObject first, bool switchBone = false, bool interrupted = false)
        {
            Idle();
            var handle = Ring(axis);
            var expected = switchBone ? new[] { first, forearm } : new[] { first };
            string label = first.transformTarget.name + " " + axis + (interrupted ? " focus loss" : "");
            host.Require(Visible(handle) && !handle.isDrag && pending == null && AtBaseline &&
                Selected.SequenceEqual(new[] { first }), "125 need a live corner handle for " + label);
            var before = Snapshot();
            try { Gesture(handle, first, switchBone, interrupted); }
            finally
            {
                if (undo.Count == priorUndo.Length + 1 && undo.Skip(1).SequenceEqual(priorUndo) && Owned(undo.Peek(), expected))
                    pending = undo.Peek();
            }
            var after = Snapshot();
            host.Check(Applied && Released && !handle.isDrag, "125 one PLUS command " + label,
                new { undo = undo.Count, redo = redo.Count, command = undo.Count == 0 ? null : undo.Peek().GetType().FullName });
            var targets = ((IEnumerable)ReadField(pending, "_targets")).Cast<object>().ToArray();
            var changed = watched.Where((g, i) => !Close(before[i].rot, after[i].rot)).ToArray();
            host.Check(targets.Length == expected.Length && expected.All(g => targets.Count(t => ReferenceEquals(ReadField(t, "Guide"), g)) == 1) &&
                new HashSet<GuideObject>(changed).SetEquals(expected) && watched.Select((g, i) =>
                before[i].pos == after[i].pos && before[i].scale == after[i].scale).All(ok => ok),
                "125 only intended rotations changed " + label, changed.Select(g => g.dicKey).ToArray());
            if (!switchBone)
            {
                int index = Array.IndexOf(watched, first);
                Quaternion delta = Quaternion.Inverse(Quaternion.Euler(before[index].rot)) * Quaternion.Euler(after[index].rot);
                Vector3 direction = new[] { Vector3.right, Vector3.up, Vector3.forward }[(int)axis];
                float expectedDegrees = .30f * Mathf.Rad2Deg;
                float error = Quaternion.Angle(delta, Quaternion.AngleAxis(expectedDegrees, direction));
                host.Check(error < .3f, "125 signed local ring rotation " + label,
                    new { expectedDegrees, actual = delta.eulerAngles, error });
            }
            yield return new WaitForEndOfFrame();
            ReadPose(label + " applied", after, expected, Applied);
            history.Undo();
            yield return new WaitForEndOfFrame();
            ReadPose(label + " Undo", before, expected, Undone);
            history.Redo();
            yield return new WaitForEndOfFrame();
            ReadPose(label + " Redo", after, expected, Applied);
            history.Undo();
            yield return new WaitForEndOfFrame();
            ReadPose(label + " final Undo", before, expected, Undone);
            ReleaseHistory();
            host.Require(AtBaseline, "125 baseline history after " + label);
        }

        void Attempt(string action, Action restore)
        {
            try { restore(); }
            catch (Exception ex) { cleanup.Add(action + " " + ex.GetBaseException().Message); }
        }

        public void Restore()
        {
            if (Field<bool>("_isShiftScrollingActive")) Attempt("hover exit", () => Spin(0, outside: true));
            Attempt("inputs", () => inputs?.UnpatchSelf());
            Attempt("history", ReleaseHistory);
            Attempt("cursor", () =>
            {
                if (GameCursor.isLock && Hook<bool>("_locked")) cursor.UnLockCursor();
                cursor.enabled = true;
                studio.cameraCtrl.isCursorLock = oldCameraLock;
                Cursor.visible = oldCursorVisible;
            });
            Attempt("hide", () => show.Value = false);
            Attempt("pose", () => pose.Apply(person));
            Attempt("speed", () => person.animeSpeed = oldSpeed);
            Attempt("camera", () => studio.cameraCtrl.Import(view));
            Attempt("amounts", () =>
            {
                for (int i = 0; i < watched.Length; i++)
                    if (ReferenceEquals(StudioApp.GetChangeAmount(watched[i].dicKey), watched[i].changeAmount))
                        watched[i].changeAmount.Copy(saved[i]);
            });
            if (studio.workInfo.visibleAxis != oldAxis) Attempt("axis", scene.OnClickAxis);
            Attempt("tree", () => studio.treeNodeCtrl.SelectSingle(oldNode, false, false));
            Attempt("selection", () => guides.SetSelectSingle(oldGuide));
            Attempt("mode", () => guides.mode = oldMode);
            Attempt("guide input", () =>
            {
                guides.guideInput.UpdateUI();
                guides.guideInput.visible = oldInputVisible;
            });
            // With the option disabled PLUS stops refreshing its cached selection and move references.
            Attempt("cached selection", () => type.GetField("_lastAnySelected", All).SetValue(null, oldAny));
            Attempt("ring visibility", () =>
            {
                foreach (var pair in ringStates)
                    if (pair.Key.activeSelf != pair.Value) pair.Key.SetActive(pair.Value);
            });
            Attempt("move roots", () =>
            {
                var field = typeof(GuideMove).GetField("transformRoot", All);
                foreach (var pair in moveRoots)
                {
                    field.SetValue(pair.Key, pair.Value);
                    pair.Key.moveCalc = moveModes[pair.Key];
                }
            });
            if (candidate) Attempt("late event marker", () => hooks.GetField("_finishedCornerDrag", All).SetValue(null, oldFinished));
            Attempt("show", () => show.Value = oldShow);
            Attempt("save mode", () => plugin.Config.SaveOnConfigSet = oldSave);
        }

        public void VerifyReturn()
        {
            var cameraNow = studio.cameraCtrl.Export();
            var result = new {
                history = AtBaseline && pending == null,
                camera = cameraNow.pos == view.pos && cameraNow.rotate == view.rotate && cameraNow.distance == view.distance &&
                    Mathf.Approximately(cameraNow.parse, view.parse),
                controls = Released && !Field<bool>("_isShiftScrollingActive") &&
                    !rotation.GetComponentsInChildren<GuideRotation>(true).Any(g => g.isDrag) &&
                    ringStates.All(p => p.Key.activeSelf == p.Value) && Field<bool>("_lastAnySelected") == oldAny &&
                    moveRoots.All(p => (Transform)ReadField(p.Key, "transformRoot") == p.Value && p.Key.moveCalc == moveModes[p.Key]) &&
                    (!candidate || Hook<GuideBase>("_finishedCornerDrag") == oldFinished),
                selection = studio.treeNodeCtrl.selectNodes.SingleOrDefault() == oldNode && Selected.SingleOrDefault() == oldGuide &&
                    InputSelection.SetEquals(Selected) && guides.guideInput.visible == oldInputVisible &&
                    guides.mode == oldMode && studio.workInfo.visibleAxis == oldAxis,
                pose = person.animeSpeed == oldSpeed && person.oiCharInfo.enableFK == pose.enableFK &&
                    person.oiCharInfo.enableIK == pose.enableIK && person.oiCharInfo.activeFK.SequenceEqual(pose.activeFK) &&
                    person.oiCharInfo.activeIK.SequenceEqual(pose.activeIK) && Matches(saved),
                configuration = plugin.Config.SaveOnConfigSet == oldSave && show.Value == oldShow && reference.Value == oldReference &&
                    Sha(plugin.Config.ConfigFilePath) == configHash,
                hooksRemoved = current == null && !Harmony.HasAnyPatches(owner)
            };
            Data["return"] = result;
            host.Check(cleanup.Count == 0 && result.history && result.camera && result.controls && result.selection && result.pose &&
                result.configuration && result.hooksRemoved, "125 returned actor, controls, input, history and configuration", result);
            Data["restored"] = true;
        }

        object ImageEvidence(string file)
        {
            string path = Path.Combine(host.output, file);
            var texture = new Texture2D(2, 2);
            try
            {
                var bytes = File.ReadAllBytes(path);
                host.Require(texture.LoadImage(bytes) && texture.width == Screen.width && texture.height == Screen.height,
                    "125 invalid full screen capture " + file);
                return new { file, texture.width, texture.height, bytes = bytes.Length, sha256 = Sha(path) };
            }
            finally { UnityEngine.Object.Destroy(texture); }
        }

        static string header, category;
        static bool inAxis;
        const string Title = "右下角额外操作轴 PLUS 2.0";
        static void ObserveHeader(GUIContent __0)
        {
            if (Event.current == null || Event.current.type != EventType.Repaint) return;
            inAxis = __0 != null && __0.text == Title;
            if (inAxis) header = __0.text;
        }

        static void ObserveCategory(string __0)
        {
            if (inAxis && Event.current != null && Event.current.type == EventType.Repaint) category = __0;
        }

        public IEnumerator ChineseUi()
        {
            var manager = Chainloader.PluginInfos[Manager].Instance;
            var drawer = manager.GetType().Assembly.GetType("ConfigurationManager.SettingFieldDrawer", true);
            var open = ReadField(manager, "DisplayingWindow");
            var search = ReadField(manager, "SearchString");
            host.Require(Chainloader.PluginInfos[Localizer].Instance.isActiveAndEnabled &&
                !((ConfigEntry<bool>)ReadField(manager, "_hideSingleSection")).Value,
                "125 F1 requires Chinese display and visible single sections");
            var hook = new Harmony(owner + ".display");
            HarmonyMethod Observer(string name) => new HarmonyMethod(typeof(Axis125).GetMethod(name, All)) {
                priority = Priority.Last, after = new[] { Localizer }
            };
            header = category = null;
            inAxis = false;
            try
            {
                hook.Patch(drawer.GetMethod("DrawPluginHeader", All), prefix: Observer(nameof(ObserveHeader)));
                hook.Patch(drawer.GetMethod("DrawCategoryHeader", All), prefix: Observer(nameof(ObserveCategory)));
                yield return host.CheckChineseUi(PluginId, 2);
            }
            finally { hook.UnpatchSelf(); }
            string showText, referenceText;
            renderedText.TryGetValue("显示右下角额外变换控件", out showText);
            renderedText.TryGetValue("移动轴以所选物件为参照", out referenceText);
            var evidence = new { header, category, showText, referenceText, renderedFrames,
                windowRestored = Equals(open, ReadField(manager, "DisplayingWindow")) && Equals(search, ReadField(manager, "SearchString")),
                image = ImageEvidence(F1Image) };
            Data["f1"] = evidence;
            host.Check(header == Title && category == "额外操作控件" && renderedText.Count == 2 &&
                showText == "在屏幕右下角显示一组额外的变换控件（移动、旋转和缩放）。选中物件后才会显示，也可通过左侧工具栏按钮开关。" &&
                referenceText == "启用后，右下角额外 XYZ 移动轴沿用当前所选物件的坐标系，箭头朝向可能与物件实际移动方向不同。关闭后，以当前相机坐标系为参照，物件沿额外移动轴箭头所指方向移动。更改后需切换当前所选物件才会生效。" &&
                evidence.windowRestored && !Harmony.HasAnyPatches(hook.Id),
                "125 F1 Repaint Chinese title, category, both labels and descriptions", evidence);
            Data["chineseUi"] = "pass";
        }
    }
}
