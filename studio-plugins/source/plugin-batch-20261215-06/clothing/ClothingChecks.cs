using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx;
using BepInEx.Bootstrap;
using KKABMX.Core;
using Studio;
using UnityEngine;

public sealed partial class BatchHarness
{
    ChaControl ClothingActor()
    {
        Require(actor != null && actor.charInfo != null && actor.charInfo.visibleAll &&
            Studio.Studio.Instance.dicObjectCtrl.Values.OfType<OCIChar>().SequenceEqual(new[] { actor }),
            "Clothing checks require one visible temporary Studio actor");
        return actor.charInfo;
    }

    BaseUnityPlugin ClothingPlugin(string guid)
    {
        PluginInfo info;
        Require(Chainloader.PluginInfos.TryGetValue(guid, out info) && info.Instance != null &&
            info.Instance.isActiveAndEnabled, "Unavailable or disabled plugin " + guid);
        report[guid + ".clothing"] = new { version = info.Metadata.Version.ToString(),
            sha256 = Sha(info.Instance.GetType().Assembly.Location) };
        return info.Instance;
    }

    static int[] VisibleGarment(ChaControl cha, int slot)
    {
        var root = cha.objClothes[slot];
        return root == null ? new int[0] : root.GetComponentsInChildren<Renderer>()
            .Where(r => r.enabled && r.gameObject.activeInHierarchy).Select(r => r.GetInstanceID()).OrderBy(id => id).ToArray();
    }

    static bool WornGarment(ChaControl cha, int slot) =>
        cha.fileStatus.clothesState[slot] == 0 && VisibleGarment(cha, slot).Length > 0;

    // Both callbacks operate on the same two-state gloves/socks or three-state hosiery.
    IEnumerable<object> GarmentCycle(string label, ChaControl cha, int slot, Action advance, Action putOn = null)
    {
        var state = cha.fileStatus;
        var clothes = state.clothesState.ToArray();
        var accessories = state.showAccessory.ToArray();
        var coordinate = state.coordinateType;
        var original = VisibleGarment(cha, slot);
        bool Isolated() => coordinate == cha.fileStatus.coordinateType &&
            accessories.SequenceEqual(cha.fileStatus.showAccessory) &&
            clothes.Where((v, i) => i != slot).SequenceEqual(cha.fileStatus.clothesState.Where((v, i) => i != slot));
        bool Restored() => Isolated() && clothes.SequenceEqual(cha.fileStatus.clothesState);
        var states = new List<int> { clothes[slot] };
        try
        {
            for (int step = 1; step <= 4; step++)
            {
                if (step == 2 && putOn != null) putOn();
                else advance();
                int value = cha.fileStatus.clothesState[slot];
                states.Add(value);
                Check(Isolated() && value != states[step - 1] && (putOn == null || value == (step == 1 ? 3 : 0)),
                    label + " isolated callback", new { slot, states });
                for (int i = 0; i < 5; i++) yield return null;
                var visible = VisibleGarment(cha, slot);
                Check(Isolated() && cha.fileStatus.clothesState[slot] == value &&
                    (value != 3 || visible.Length == 0), label + " stable garment visibility",
                    new { slot, value, visible = visible.Length });
                if (value == clothes[slot]) break;
            }
            Check(Restored() && states.Contains(3) && original.SequenceEqual(VisibleGarment(cha, slot)),
                label + " full off/on cycle and original renderers", new { slot, states });
        }
        finally
        {
            for (int i = 0; i < clothes.Length; i++)
                if (cha.fileStatus.clothesState[i] != clothes[i]) cha.SetClothesState(i, clothes[i]);
            for (int i = 0; i < accessories.Length; i++)
                if (cha.fileStatus.showAccessory[i] != accessories[i]) cha.SetAccessoryState(i, accessories[i]);
            Check(Restored(), label + " state restored");
        }
        for (int i = 0; i < 5; i++) yield return null;
        Check(Restored() && original.SequenceEqual(VisibleGarment(cha, slot)), label + " delayed restoration");
    }

    Assembly ClothingAssembly124(string guid, string file, string expected)
    {
        string path = Path.Combine(Paths.PluginPath, file);
        Require(File.Exists(path) && Sha(path) == expected, "124 missing or changed " + file);
        var assembly = Assembly.LoadFrom(path);
        Check(Sha(assembly.Location) == expected, "124 exact callback assembly",
            new { guid, sha256 = expected, loadedByChainloader = Chainloader.PluginInfos.ContainsKey(guid) });
        return assembly;
    }

    IEnumerator Check124()
    {
        report["clothing124"] = new { scope = "isolated callbacks only", makerUi = "pending", process = "KoikatsuSunshine" };
        var cha = ClothingActor();
        int slot = new[] { 6, 4, 5 }.Where(i => WornGarment(cha, i)).DefaultIfEmpty(-1).First();
        Require(slot >= 0, "124 needs visible socks, gloves or hosiery");
        var kind = (ChaFileDefine.ClothesKind)slot;
        var menu = ClothingAssembly124("ClothingStateMenu", "ClothingStateMenu/KKS_ClothingStateMenu.dll",
            "79c25bebcee274adecf3c5bcef5de440cdf6a39d1476ce71dd435d77cffbe85f");
        var type = menu.GetType("ClothingStateMenu.ClothButton", true);
        var button = Activator.CreateInstance(type, kind, cha);
        var click = type.GetMethod("OnClick", All);
        var read = type.GetMethod("GetState", All);
        Require((bool)type.GetMethod("IsVisible", All).Invoke(button, null), "124 garment hidden by ClothButton");
        foreach (var frame in GarmentCycle("124 ClothButton", cha, slot, () =>
        {
            click.Invoke(button, null);
            Require((int)read.Invoke(button, null) == cha.fileStatus.clothesState[slot], "124 stale button state");
        })) yield return frame;

        // Maker owns the sidebar. Bind just the installed 1.1.0.1 delegates to the temporary actor.
        var x = ClothingAssembly124("keelhauled.clothingstatemenux", "ClothingStateMenuX.KoikatuSunshine.dll",
            "fb9708fddd0d778a0b9b2125ed78df57b3269d00bee5e998fdef16b4e493e691");
        var closure = x.GetType("ClothingStateMenuX.UI+<>c__DisplayClass13_1", true);
        var target = Activator.CreateInstance(closure, true);
        closure.GetField("character", All).SetValue(target, cha);
        closure.GetField("kind", All).SetValue(target, kind);
        var off = closure.GetMethod("<CreateClothingOptions>b__4", All);
        var on = closure.GetMethod("<CreateClothingOptions>b__1", All);
        Require(off != null && on != null, "124 MenuX callback layout changed");
        foreach (var frame in GarmentCycle("124 MenuX", cha, slot,
            () => off.Invoke(target, null), () => on.Invoke(target, null))) yield return frame;
    }

    IEnumerator Check265()
    {
        var cha = ClothingActor();
        var plugin = ClothingPlugin("org.njaecha.plugins.clothcycler");
        int Setting(string key) => Convert.ToInt32(ReadField(ReadField(plugin, key), "Value"));
        bool inputEnabled = Setting("SettingEnabled") != 0;
        var controller = cha.GetComponent<ClothCycler.ClothCyclerChaController>();
        Require(controller != null && controller.isActiveAndEnabled, "265 character controller unavailable");
        var hits = ((IEnumerable<CapsuleCollider>)ReadField(controller, "_colliders"))
            .Where(c => c != null && c.enabled && c.gameObject.activeInHierarchy && c.gameObject.layer == 15 &&
                c.transform.parent != null && c.GetComponentInParent<ClothCycler.ClothCyclerChaController>() == controller)
            .ToArray();
        var regions = new[] { "hit_leg01", "forearm", "hand", "thigh", "hit_leg02" };
        var keys = new[] { "CalvesHitRegion", "ForearmHitRegion", "ForearmHitRegion", "ThighsHitRegion", "FeetHitRegion" };
        var options = regions.Select((region, i) => new { region, slot = Setting(keys[i]),
            hit = hits.FirstOrDefault(c => c.transform.parent.name.Contains(region)) }).ToArray();
        report["clothCycler265"] = new { scope = "CycleClothes callback only", inputEnabled,
            mouse = inputEnabled ? "unverified" : "disabled by configuration", activeColliders = hits.Length,
            options = options.Select(o => new { o.region, o.slot, available = o.hit != null }).ToArray() };
        var pick = options.FirstOrDefault(o => o.hit != null && o.slot >= 4 && o.slot <= 6 && WornGarment(cha, o.slot));
        Require(pick != null, "265 no active registered layer-15 collider mapped to visible socks/gloves/hosiery");
        foreach (var frame in GarmentCycle("265 " + pick.hit.transform.parent.name, cha, pick.slot,
            () => controller.CycleClothes(pick.hit))) yield return frame;
    }

    IEnumerator Check013()
    {
        var cha = ClothingActor();
        var plugin = ClothingPlugin("kks.halfdress");
        object Call(string name, params object[] args) => plugin.GetType().GetMethod(name, All).Invoke(plugin, args);
        bool Setting(string name) => (bool)ReadField(ReadField(plugin, name), "Value");
        var inverse=(BepInEx.Configuration.ConfigEntry<bool>)ReadField(plugin,"_invertSides");
        inverse.Value=true;
        bool invert = Setting("_invertSides");
        var left = (bool[])ReadField(plugin, "_hideLeft");
        var right = (bool[])ReadField(plugin, "_hideRight");
        bool Clear() => !left.Any(v => v) && !right.Any(v => v);
        Require(Setting("_enabled") && Clear(), "013 requires enabled Half Dress with no hidden sides");
        var tracked = (IList)ReadField(plugin, "_characters");
        for (int i = 0; i < 90 && tracked.Count == 0; i++) yield return null;
        var eligible = UnityEngine.Object.FindObjectsOfType<ChaControl>()
            .Where(c => c.visibleAll && (c.sex > 0 || Setting("_includeMale")));
        Require(tracked.Count == 1 && ReferenceEquals(tracked[0], cha) && eligible.SequenceEqual(new[] { cha }) && Clear(),
            "013 global toggle needs just the temporary actor in the plugin scan");
        foreach (var binding in ((IDictionary)ReadField(plugin, "_bindings")).Values)
            foreach (var state in ((IDictionary)ReadField(binding, "Renderers")).Values)
                Require((int)ReadField(state, "Applied") == 0 && (int)ReadField(state, "CoopApplied") == 0,
                    "013 cached mesh state not clear");

        var candidates = new List<object>();
        report["halfDress013.candidates"] = candidates;
        int slot = -1;
        SkinnedMeshRenderer target = null;
        int[][] expectedLeft = null, expectedRight = null;
        foreach (int kind in new[] { 6, 4, 5 })
        {
            var component = Call("ResolveClothesComponent", cha, kind);
            var list = component == null ? null : (IList)Call("CollectRenderers", component);
            if (list == null || list.Count == 0) list = (IList)Call("CollectRenderersFromSlot", cha, kind);
            var group = list.OfType<SkinnedMeshRenderer>().Where(r => r != null && r.sharedMesh != null).Distinct().ToArray();
            candidates.Add(new { kind, renderers = group.Select(r => new { mesh = r.sharedMesh.name,
                r.sharedMesh.isReadable, active = r.enabled && r.gameObject.activeInHierarchy }).ToArray() });
            if (!WornGarment(cha, kind) || group.Length != 1) continue;
            var r0 = group[0];
            var source = r0.sharedMesh;
            if (!r0.enabled || !r0.gameObject.activeInHierarchy || !source.isReadable ||
                source.name.IndexOf("_shoeangle", StringComparison.OrdinalIgnoreCase) >= 0 ||
                source.boneWeights.Length != source.vertexCount || r0.bones.Length == 0) continue;
            int[] counts;
            HalfDressSideTriangles013(source, r0, out expectedLeft, out expectedRight, out counts);
            candidates.Add(new { kind, left = counts[0], right = counts[1], ambiguous = counts[2] });
            if (counts[0] == 0 || counts[1] == 0 || counts[2] != 0) continue;
            slot = kind;
            target = r0;
            break;
        }
        Require(target != null, "013 no isolated readable two-sided garment. See halfDress013.candidates");
        var original = target.sharedMesh;
        var indices = Enumerable.Range(0, original.subMeshCount).Select(i => original.GetTriangles(i)).ToArray();
        var meshes = cha.GetComponentsInChildren<SkinnedMeshRenderer>(true).ToDictionary(r => r, r => r.sharedMesh);
        bool Others() => meshes.All(p => p.Key != null && (p.Key == target || p.Key.sharedMesh == p.Value));
        bool Restored() => Clear() && Others() && target.sharedMesh == original && HalfDressHasTriangles013(original, indices);
        bool split = false, direction = false;
        try
        {
            Call("OnUiToggle", slot, true, false);
            for (int i = 0; i < 6; i++) yield return null;
            var mesh = target.sharedMesh;
            bool variant = mesh != null && mesh != original && mesh.isReadable && target.enabled && target.gameObject.activeInHierarchy;
            bool keptLeft = variant && HalfDressHasTriangles013(mesh, expectedLeft);
            bool keptRight = variant && HalfDressHasTriangles013(mesh, expectedRight);
            split = left[slot] && left.Count(v => v) == 1 && !right.Any(v => v) && Others() && (keptLeft ^ keptRight);
            direction = keptRight && !keptLeft;
            report["halfDress013"] = new { slot, original = original.name, invert, requested = "hide left",
                keptLeft, keptRight, split, direction };
        }
        finally
        {
            try { Call("OnUiRestoreAll"); }
            finally
            {
                if (!Clear() || target.sharedMesh != original) Call("ClearAll");
                Check(Restored(), "013 flags, original triangle indices and mesh references restored");
            }
        }
        float end = Time.realtimeSinceStartup + 0.6f;
        while (Time.realtimeSinceStartup < end) yield return null;
        Check(Restored(), "013 restored after scan interval");
        Check(split, "013 exact one-sided mesh and isolated flags", report["halfDress013"]);
        Check(direction, "013 hiding left leaves right bone side", report["halfDress013"]);
    }

    static void HalfDressSideTriangles013(Mesh mesh, SkinnedMeshRenderer renderer,
        out int[][] leftTriangles, out int[][] rightTriangles, out int[] counts)
    {
        var vertices = mesh.vertices;
        var weights = mesh.boneWeights;
        var bones = renderer.bones;
        if (weights.Length != vertices.Length || bones.Length == 0)
            throw new InvalidOperationException("Half Dress cannot classify the runtime mesh with its skin weights and bones.");
        var boneSides = new byte[bones.Length];
        for (int index = 0; index < bones.Length; index++)
        {
            if (bones[index] == null) continue;
            if (bones[index].name.EndsWith("_L", StringComparison.Ordinal)) boneSides[index] = 1;
            else if (bones[index].name.EndsWith("_R", StringComparison.Ordinal)) boneSides[index] = 2;
        }
        int[][] source = Enumerable.Range(0, mesh.subMeshCount).Select(index => mesh.GetTriangles(index)).ToArray();
        leftTriangles = new int[source.Length][];
        rightTriangles = new int[source.Length][];
        counts = new int[3];
        for (int submesh = 0; submesh < source.Length; submesh++)
        {
            var indices = source[submesh];
            var leftKept = new List<int>();
            var rightKept = new List<int>();
            if (indices.Length % 3 != 0) throw new InvalidOperationException("Garment source contains incomplete triangles.");
            for (int triangle = 0; triangle < indices.Length / 3; triangle++)
            {
                int offset = triangle * 3;
                int a = indices[offset], b = indices[offset + 1], c = indices[offset + 2];
                if (a < 0 || b < 0 || c < 0 || a >= vertices.Length || b >= vertices.Length || c >= vertices.Length)
                    throw new InvalidOperationException("Garment source mesh contains an invalid triangle index.");
                double left = 0, right = 0;
                AddHalfDressWeights013(weights[a], boneSides, ref left, ref right);
                AddHalfDressWeights013(weights[b], boneSides, ref left, ref right);
                AddHalfDressWeights013(weights[c], boneSides, ref left, ref right);
                byte side = left > right + 0.0001 ? (byte)1 : right > left + 0.0001 ? (byte)2 : (byte)3;
                counts[side - 1]++;
                if (side != 3)
                {
                    var kept = side == 1 ? leftKept : rightKept;
                    kept.Add(a);
                    kept.Add(b);
                    kept.Add(c);
                }
            }
            leftTriangles[submesh] = leftKept.ToArray();
            rightTriangles[submesh] = rightKept.ToArray();
        }
    }

    static void AddHalfDressWeights013(BoneWeight weight, byte[] boneSides, ref double left, ref double right)
    {
        AddHalfDressWeight013(weight.boneIndex0, weight.weight0, boneSides, ref left, ref right);
        AddHalfDressWeight013(weight.boneIndex1, weight.weight1, boneSides, ref left, ref right);
        AddHalfDressWeight013(weight.boneIndex2, weight.weight2, boneSides, ref left, ref right);
        AddHalfDressWeight013(weight.boneIndex3, weight.weight3, boneSides, ref left, ref right);
    }

    static void AddHalfDressWeight013(int index, float weight, byte[] boneSides, ref double left, ref double right)
    {
        if (weight <= 0f || index < 0 || index >= boneSides.Length) return;
        if (boneSides[index] == 1) left += weight;
        else if (boneSides[index] == 2) right += weight;
    }

    static bool HalfDressHasTriangles013(Mesh mesh, int[][] expected)
    {
        if (mesh.subMeshCount != expected.Length) return false;
        for (int submesh = 0; submesh < expected.Length; submesh++)
            if (!mesh.GetTriangles(submesh).SequenceEqual(expected[submesh])) return false;
        return true;
    }

    IEnumerator Check261()
    {
        var cha = ClothingActor();
        ClothingPlugin("com.essu.stiletto");
        var heel = cha.GetComponent<Stiletto.HeelInfo>();
        int slot = cha.fileStatus.shoesType == 0 ? 7 : 8;
        Require(heel != null && heel.isActiveAndEnabled && heel.chaControl == cha &&
            !string.IsNullOrEmpty(heel.heelName) && WornGarment(cha, slot) && (bool)ReadField(heel, "_active"),
            "261 needs an active HeelInfo and visible equipped shoes");
        var anim = ReadField(heel, "_animation");
        var body = (Transform)ReadField(anim, "_body");
        var flags = heel.flags;
        bool knee = flags.KNEE_BEND && (bool)ReadField(anim, "FullBodyBipedEnabled");
        report["stiletto261"] = new { slot, heel.heelName, flags.ACTIVE, flags.HEIGHT, flags.CUSTOM_POSE, knee };
        Require(flags.ACTIVE && flags.HEIGHT && !flags.CUSTOM_POSE && !knee,
            "261 current animation does not use direct body height. See stiletto261");
        float initial = heel.Height;
        var position = body.localPosition;
        Require((position - Vector3.up * initial).sqrMagnitude < 1e-8f, "261 initial body offset is controlled elsewhere");
        float test = initial + (initial > 0f ? -0.025f : 0.025f);
        bool observed = false;
        try
        {
            heel.Height = test;
            for (int i = 0; i < 5; i++) yield return null;
            var applied = body.localPosition;
            observed = Mathf.Approximately(heel.Height, test) && (applied - Vector3.up * test).sqrMagnitude < 1e-8f;
            report["stiletto261.offset"] = new { initial, test, before = position, applied, observed };
            heel.Height = initial;
            for (int i = 0; i < 5; i++) yield return null;
            Check(Mathf.Approximately(heel.Height, initial) && (body.localPosition - position).sqrMagnitude < 1e-8f,
                "261 native body height restored", new { position, after = body.localPosition });
        }
        finally
        {
            if (heel != null) heel.Height = initial;
            if (body != null && (body.localPosition - position).sqrMagnitude >= 1e-8f) body.localPosition = position;
        }
        Check(observed, "261 shoe height moved the body through Stiletto", report["stiletto261.offset"]);
    }

    IEnumerator Check266()
    {
        var cha = ClothingActor();
        ClothingPlugin("KKABMX.Core");
        var ctrl = cha.GetComponent<BoneController>();
        Require(ctrl != null && ctrl.isActiveAndEnabled, "266 no active ABMX controller");
        bool Ready() => !ctrl.NeedsFullRefresh && !ctrl.NeedsBaselineUpdate && true.Equals(ReadField(ctrl, "_baselineKnown"));
        for (int i = 0; i < 90 && !Ready(); i++) yield return null;
        Require(Ready(), "266 baseline not ready");
        var before = ctrl.GetAllModifiers().ToArray();
        var bones = cha.objBodyBone.GetComponentsInChildren<Transform>(true);
        var names = new[] { "cf_j_hand_L", "cf_j_hand_R", "cf_j_forearm01_L", "cf_j_forearm01_R", "cf_j_arm00_L", "cf_j_arm00_R" };
        var bone = names.Where(n => !before.Any(m => m.BoneName == n) && bones.Count(t => t.name == n) == 1)
            .Select(n => bones.First(t => t.name == n)).FirstOrDefault(t => Mathf.Abs(t.localScale.x) > 0.001f);
        Require(bone != null, "266 no unmodified hand or arm bone");
        var baseline = bone.localScale;
        var multiplier = new Vector3(1.04f, 1f, 1f);
        var expected = Vector3.Scale(baseline, multiplier);
        var modifier = new BoneModifier(bone.name, BoneLocation.BodyTop);
        modifier.CoordinateModifiers[0].ScaleModifier = multiplier;
        bool Restored() => ctrl.GetAllModifiers().SequenceEqual(before) && (bone.localScale - baseline).sqrMagnitude < 1e-8f;
        try
        {
            ctrl.AddModifier(modifier);
            Require(modifier.BoneTransform == bone, "266 ABMX resolved a different transform");
            for (int i = 0; i < 6; i++) yield return null;
            Check(Ready() && ctrl.GetModifier(bone.name, BoneLocation.BodyTop) == modifier &&
                (bone.localScale - expected).sqrMagnitude < 1e-8f && (bone.localScale - baseline).sqrMagnitude > 1e-9f,
                "266 ABMX applied X scale through LateUpdate", new { bone.name, baseline, expected, actual = bone.localScale });
        }
        finally
        {
            if (ctrl.GetAllModifiers().Contains(modifier)) ctrl.RemoveModifier(modifier);
            Check(Restored(), "266 original modifier list and scale restored");
        }
        for (int i = 0; i < 8; i++) yield return null;
        Check(Restored(), "266 original scale persisted", new { bone.name, baseline, actual = bone.localScale });
    }
}
