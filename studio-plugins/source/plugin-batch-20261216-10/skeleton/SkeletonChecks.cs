using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx.Bootstrap;
using HarmonyLib;
using Studio;
using UnityEngine;
using SkeletonStudio = Studio.Studio;

public sealed partial class BatchHarness
{
    IEnumerator Check260() => WithSkeletonItem10(ExerciseItemIK260);
    IEnumerator Check277() => WithSkeletonItem10(ExerciseSkeleton277);

    IEnumerator WithSkeletonItem10(Func<OCIItem, Transform[], IEnumerator> exercise)
    {
        var studio = SkeletonStudio.Instance;
        var tree = studio.treeNodeCtrl;
        var manager = GuideObjectManager.Instance;
        var nodes = tree.selectNodes;
        var guides = manager.selectObjects ?? new GuideObject[0];
        int mode = manager.mode;
        var original = studio.dicObjectCtrl.ToArray();
        string[] preferred = { "chain_24", "chain_24_IK_A", "chain_24_IK_B", "felhair5", "felhair6" };
        var candidates = (from catalog in Studio.Info.Instance.dicItemLoadInfo
                          from category in catalog.Value
                          from entry in category.Value
                          let asset = entry.Value.fileName
                          where entry.Value.bones != null && entry.Value.bones.Count >= 4
                          let rank = Array.IndexOf(preferred, asset)
                          where rank >= 0
                          orderby rank
                          select new { groupId = catalog.Key, categoryId = category.Key, id = entry.Key, asset }).ToArray();
        var attempts = new List<object>();
        bool completed = false;
        try
        {
            foreach (var sample in candidates)
            {
                // Use the native add command's loader without recording a disposable item in Undo.
                var info = new OIItemInfo(sample.groupId, sample.categoryId, sample.id, SkeletonStudio.GetNewIndex());
                var item = AddObjectItem.Load(info, null, null, true, 0);
                if (item == null) { attempts.Add(sample); continue; }
                try
                {
                    item.ActiveDynamicBone(false);
                    item.ActiveFK(false);
                    yield return Settle(3);
                    var bones = item.listBones.Select(b => b.guideObject.transformTarget).ToArray();
                    attempts.Add(new { sample, count = bones.Length });
                    if (!item.itemFKCtrl || bones.Length < 4 || bones.Any(b => !b)) continue;
                    if (bones.Skip(1).Where((b, i) => b.parent != bones[i] ||
                        Vector3.Distance(b.position, bones[i].position) < 0.0001f).Any()) continue;

                    tree.SelectSingle(item.treeNodeObject, false, true);
                    yield return Settle(2);
                    Check(tree.selectObjectCtrl.SequenceEqual(new ObjectCtrlInfo[] { item }),
                        "Selected real single-chain FK item", new { sample, count = bones.Length,
                            root = bones[0].name, tip = bones.Last().name, attempts });
                    yield return exercise(item, bones);
                    completed = true;
                    break;
                }
                finally
                {
                    tree.SelectSingle(null, false, true);
                    manager.SetSelectSingle(null);
                    tree.DeleteNode(item.treeNodeObject);
                }
            }
        }
        finally
        {
            tree.SelectSingle(null, false, true);
            tree.selectNodes = nodes;
            manager.SetSelectSingle(guides.FirstOrDefault());
            foreach (var guide in guides.Skip(1)) manager.AddSelectMultiple(guide);
            manager.mode = mode;
        }
        yield return Settle(3);
        Check(original.Length == studio.dicObjectCtrl.Count && original.All(p => SkeletonStudio.GetCtrlInfo(p.Key) == p.Value)
            && new HashSet<TreeNodeObject>(nodes).SetEquals(tree.selectNodes)
            && new HashSet<GuideObject>(guides).SetEquals(manager.selectObjects ?? new GuideObject[0]) && manager.mode == mode,
            "Temporary item removed and prior scene selection restored");
        Check(completed, "Found a usable single chain in the installed item catalog", attempts);
    }

    IEnumerator ExerciseItemIK260(OCIItem item, Transform[] bones)
    {
        var plugin = Chainloader.PluginInfos["org.njaecha.plugins.StudioItemIK"].Instance;
        var type = plugin.GetType();
        var active = (IDictionary)type.GetField("activeIKs", All).GetValue(null);
        var parents = (IDictionary)type.GetField("IKParentObjects", All).GetValue(null);
        var pairs = (IDictionary)type.GetField("objectTargetPairs", All).GetValue(null);
        var remove = type.GetMethod("removeFabrikIK", All);
        var args = new object[] { item };
        Check((bool)type.GetMethod("validateSkeleton", All).Invoke(plugin, args) && !active.Contains(item)
            && !pairs.Contains(item) && !item.itemFKCtrl.enabled, "StudioItemIK accepts the unbound chain");

        // A short subchain keeps the movement well inside the solver's reach at its default iteration count.
        const int links = 3;
        var chain = bones.Skip(bones.Length - links - 1).ToArray();
        var start = chain.Select(b => b.position).ToArray();
        var lengths = start.Skip(1).Select((p, i) => Vector3.Distance(p, start[i])).ToArray();
        float reach = lengths.Sum();
        var axis = (start[links] - start[0]).normalized;
        var lateral = Vector3.Cross(axis, Mathf.Abs(axis.y) < .9f ? Vector3.up : Vector3.right).normalized;
        var goal = start[0] + reach * (.5f * axis + .55f * lateral);
        Component solver = null;
        OCIItem target = null;
        try
        {
            solver = (Component)type.GetMethod("enableFabrikIK", All).Invoke(null, new object[] { item, links, 0 });
            var targets = pairs[item] as List<OCIItem>;
            Check(solver && solver.transform == chain.Last() && (bool)ReadField(solver, "isInit")
                && ReferenceEquals(active[item], solver) && ReferenceEquals(parents[solver], item)
                && targets != null && targets.Count == 1 && ((Transform[])ReadField(solver, "Bones")).SequenceEqual(chain),
                "FABRIK attached to final three segments with one target");
            target = targets[0];
            var guide = target.guideObject;
            Check((Transform)ReadField(solver, "Target") == guide.transformTarget && target.parentInfo == item
                && SkeletonStudio.GetCtrlInfo(target.objectInfo.dicKey) == target, "Plugin created a live child target");
            // Let the target's onChangePos callback drive ResolveIK, without writing the bones ourselves.
            guide.SetWorldPos(goal);
            yield return Settle(3);
            var end = chain.Select(b => b.position).ToArray();
            float error = Vector3.Distance(end[links], goal);
            float maxStretch = lengths.Select((length, i) => Mathf.Abs(Vector3.Distance(end[i], end[i + 1]) - length)).Max();
            float tolerance = Mathf.Max(.00005f, reach * .001f);
            Check(Vector3.Distance(guide.transformTarget.position, goal) < tolerance
                && Vector3.Distance(start[links], end[links]) > .25f * reach && error < Mathf.Min(.1f * reach, .002f + tolerance)
                && Vector3.Distance(start[0], end[0]) < tolerance && maxStretch < tolerance,
                "Moving the IK target bends the chain while preserving root and segment lengths",
                new { start, goal, actualTarget = guide.transformTarget.position, end, error, maxStretch, reach });
        }
        finally
        {
            if (pairs.Contains(item)) remove.Invoke(plugin, args);
        }
        yield return Settle(2);
        Check(!solver && !active.Contains(item) && !parents.Contains(solver) && !pairs.Contains(item)
            && !target.objectItem && !SkeletonStudio.Instance.dicObjectCtrl.ContainsKey(target.objectInfo.dicKey),
            "Remove IK destroyed the solver and target and cleared all three registries");
    }

    static readonly List<Vector3> vertices277 = new List<Vector3>();

    // Observe only this plugin's two GL calls. Forward both vertices to Unity unchanged.
    static void Vertex277(Vector3 point)
    {
        GL.Vertex(point);
        vertices277.Add(point);
    }

    static IEnumerable<CodeInstruction> TraceVertices277(IEnumerable<CodeInstruction> instructions)
    {
        var vertex = typeof(GL).GetMethod(nameof(GL.Vertex), new[] { typeof(Vector3) });
        int calls = 0;
        foreach (var instruction in instructions)
        {
            if (instruction.opcode == OpCodes.Call && Equals(instruction.operand, vertex))
            {
                instruction.operand = typeof(BatchHarness).GetMethod(nameof(Vertex277), All);
                calls++;
            }
            yield return instruction;
        }
        if (calls != 2) throw new InvalidOperationException("Unexpected StudioItemSkeleton GL call sites: " + calls);
    }

    IEnumerator ExerciseSkeleton277(OCIItem item, Transform[] bones)
    {
        var plugin = Chainloader.PluginInfos["org.njaecha.plugins.studioitemskeleton"].Instance;
        var type = plugin.GetType();
        var gizmos = (Behaviour)type.GetField("Gizmos", All).GetValue(null);
        var camera = Camera.main;
        Check(camera && camera.isActiveAndEnabled && gizmos && gizmos.isActiveAndEnabled
            && gizmos.GetComponent<Camera>() == camera, "Skeleton renderer is active on the main camera");
        var emit = gizmos.GetType().GetNestedTypes(All).SelectMany(t => t.GetMethods(All))
            .Single(m => m.Name.StartsWith("<OnPostRender>", StringComparison.Ordinal) && m.ReturnType == typeof(void)
                && m.GetParameters().Length == 1 && m.GetParameters()[0].ParameterType == typeof(OCIChar.BoneInfo));
        var hook = new Harmony("local.kks.priority10.skeleton277.vertices");
        bool previousLines = SkeletonStudio.optionSystem.lineFK;
        bool previousEnabled = gizmos.enabled;
        int renders = 0;
        Camera.CameraCallback countRender = current => { if (current == camera) renders++; };
        try
        {
            hook.Patch(emit, transpiler: new HarmonyMethod(typeof(BatchHarness).GetMethod(nameof(TraceVertices277), All)));
            Camera.onPostRender += countRender;
            SkeletonStudio.optionSystem.lineFK = true;
            vertices277.Clear();
            yield return Settle(3);
            Check(renders > 0 && vertices277.Count == 0, "FK off suppresses skeleton lines", new { renders, vertices = vertices277.Count });

            item.ActiveFK(true);
            yield return Settle(3);
            Check(item.itemFKCtrl.isActiveAndEnabled, "Item FK enabled");
            CheckSegments277(bones, "Rendered selected item's FK segments");

            var oldTip = bones.Last().position;
            var joint = bones[bones.Length - 2];
            var local = bones.Last().localPosition.normalized;
            var rotationAxis = Vector3.Cross(local, Mathf.Abs(local.y) < .9f ? Vector3.up : Vector3.right).normalized;
            item.listBones[bones.Length - 2].guideObject.changeAmount.rot =
                (joint.localRotation * Quaternion.AngleAxis(28f, rotationAxis)).eulerAngles;
            vertices277.Clear();
            yield return Settle(3);
            Check(Vector3.Distance(oldTip, bones.Last().position) > .1f * Vector3.Distance(oldTip, joint.position),
                "Native FK rotation moved the tip", new { oldTip, tip = bones.Last().position });
            CheckSegments277(bones, "Skeleton follows the rotated FK joint");

            SkeletonStudio.optionSystem.lineFK = false;
            vertices277.Clear();
            renders = 0;
            yield return Settle(3);
            Check(renders > 0 && vertices277.Count == 0, "Studio lineFK off suppresses drawing", new { renders, vertices = vertices277.Count });
            SkeletonStudio.optionSystem.lineFK = true;
            type.GetMethod("ScreenshotManager_OnPreCapture", All).Invoke(null, null);
            renders = 0;
            yield return Settle(3);
            Check(!gizmos.enabled && renders > 0 && vertices277.Count == 0,
                "Pre-capture callback hides lines during camera renders", new { renders, vertices = vertices277.Count });
            type.GetMethod("ScreenshotManager_OnPostCapture", All).Invoke(null, null);
            yield return Settle(3);
            Check(gizmos.isActiveAndEnabled, "Post-capture callback re-enabled the renderer");
            CheckSegments277(bones, "Post-capture drawing resumed with current FK positions");
        }
        finally
        {
            Camera.onPostRender -= countRender;
            SkeletonStudio.optionSystem.lineFK = previousLines;
            if (gizmos) gizmos.enabled = previousEnabled;
            hook.UnpatchSelf();
            vertices277.Clear();
        }
        Check(SkeletonStudio.optionSystem.lineFK == previousLines && gizmos.enabled == previousEnabled
            && !(Harmony.GetPatchInfo(emit)?.Owners.Contains(hook.Id) ?? false), "Restored line setting, renderer and observer");
    }

    void CheckSegments277(Transform[] bones, string name)
    {
        int perFrame = 2 * (bones.Length - 1);
        int offset = vertices277.Count - perFrame;
        bool match = offset >= 0 && vertices277.Count % perFrame == 0;
        for (int i = 1; match && i < bones.Length; i++)
        {
            int index = offset + 2 * (i - 1);
            match = Vector3.Distance(vertices277[index], bones[i].position) < .00001f
                && Vector3.Distance(vertices277[index + 1], bones[i - 1].position) < .00001f;
        }
        Check(match, name, new { segments = bones.Length - 1, vertices = vertices277.Count,
            lastPair = vertices277.Skip(Math.Max(0, vertices277.Count - 2)).ToArray(), expectedTip = bones.Last().position });
    }
}
