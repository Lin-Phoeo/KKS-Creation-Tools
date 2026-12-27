using System;
using System.Collections;
using System.Linq;
using BepInEx.Bootstrap;
using Studio;
using UnityEngine;

public sealed partial class BatchHarness
{
    static object Invoke311(object instance, string method, params object[] args)
    {
        var member = instance.GetType().GetMethod(method, All);
        if (member == null) throw new MissingMethodException(instance.GetType().Name, method);
        return member.Invoke(instance, args);
    }

    sealed class Binding311
    {
        readonly object access, editor, collider;
        readonly OCIChar actor;
        readonly Component pose, bone;
        readonly Array probe;

        public Binding311(object access, object collider, OCIChar actor)
        {
            this.access = access;
            this.actor = actor;
            this.collider = collider;
            editor = Invoke311(access, "EditorFor", collider);
            pose = (Component)Invoke311(access, "FindPose", actor);
            if (!pose) throw new InvalidOperationException("311 missing KKPE character pose");
            var bones = (Array)Invoke311(access, "GetBones", actor, pose);
            // Prefer a body component that survives replacement of the clothing objects.
            var selected = bones.Cast<object>().OrderByDescending(b =>
                ReadField(b, "Component") is DynamicBone_Ver02).FirstOrDefault();
            if (selected == null) throw new InvalidOperationException("311 no KKPE dynamic bones");
            bone = (Component)ReadField(selected, "Component");
            probe = Array.CreateInstance(bones.GetType().GetElementType(), 1);
            probe.SetValue(selected, 0);
        }

        public void Set(bool on)
        {
            if (!bone || !pose) throw new InvalidOperationException("311 probe replaced during reload");
            Invoke311(editor, "SetIgnoreDynamicBone", collider, pose, bone, !on);
        }

        public bool Matches(bool on)
        {
            if (!bone || !pose || (Component)Invoke311(access, "FindPose", actor) != pose) return false;
            var live = ((Array)Invoke311(access, "GetBones", actor, pose)).Cast<object>()
                .SingleOrDefault(b => (Component)ReadField(b, "Component") == bone);
            if (live == null) return false;
            probe.SetValue(live, 0);
            var value = ((bool[])Invoke311(access, "ReadBindings", collider, pose, probe))[0];
            var refs = ((IList)ReadField(live, "Colliders")).Cast<object>().Count(c => ReferenceEquals(c, collider));
            return value == on && refs == (on ? 1 : 0);
        }
    }

    void Reload311(OCIChar actor, byte[] outfit)
    {
        var cha = actor.charInfo;
        int index = cha.fileStatus.coordinateType;
        var previous = cha.fileStatus.backCoordinateType;
        var slots = cha.chaFile.coordinate;
        var stored = slots[index];
        var copy = new ChaFileCoordinate();
        Require(copy.LoadBytes(outfit, ChaFileDefine.ChaFileCoordinateVersion), "311 outfit copy failed");
        try
        {
            slots[index] = copy;
            actor.SetCoordinateInfo((ChaFileDefine.CoordinateType)index, true);
        }
        finally
        {
            slots[index] = stored;
            cha.fileStatus.backCoordinateType = previous;
        }
    }

    IEnumerator Check311()
    {
        const string bundle = "studio/joan6694/dynamic_bone_collider.unity3d";
        var plugin = Chainloader.PluginInfos["local.koikatsu.j694bindingrestore"].Instance;
        var studio = Studio.Studio.Instance;
        var actors = studio.dicObjectCtrl.Values.OfType<OCIChar>().ToArray();
        Require(plugin && plugin.isActiveAndEnabled && actors.Length == 2 &&
            actors.All(a => a.charInfo) && actors[0].charInfo != actors[1].charInfo,
            "311 needs the active KKS plugin and two distinct loaded copies");
        var access = ReadField(plugin, "kkpe");
        var snapshots = (IDictionary)ReadField(plugin, "snapshots");
        var pending = (IDictionary)ReadField(plugin, "pending");
        Require(access != null && (bool)ReadField(ReadField(plugin, "automaticRestore"), "Value") &&
            snapshots.Count == 0 && pending.Count == 0 && (int)ReadField(plugin, "captureAt") < 0 &&
            !studio.dicObjectCtrl.Values.OfType<OCIItem>().Any(i => (bool)Invoke311(plugin, "IsJ694", i)),
            "311 requires automatic restore, idle snapshot state and no pre-existing J694");
        var entry = (from g in Studio.Info.Instance.dicItemLoadInfo
                     from c in g.Value from i in c.Value
                     where string.Equals(i.Value.bundlePath, bundle, StringComparison.OrdinalIgnoreCase)
                     orderby string.Equals(i.Value.fileName, "Collider", StringComparison.OrdinalIgnoreCase) descending
                     select new { Group = g.Key, Category = c.Key, Id = i.Key }).FirstOrDefault();
        Require(entry != null, "311 J694 collider bundle absent from Studio catalog");
        var outfits = actors.Select(a => a.charInfo.nowCoordinate.SaveBytes()).ToArray();
        var states = actors.Select(a => a.charInfo.fileStatus.clothesState.ToArray()).ToArray();
        OCIItem item = null;
        Component collider = null;
        try
        {
            item = AddObjectItem.Add(entry.Group, entry.Category, entry.Id);
            Require(item != null && (bool)Invoke311(plugin, "IsJ694", item), "311 item creation failed");
            yield return Settle(20);
            collider = (Component)Invoke311(plugin, "FindCollider", item);
            Check(collider != null, "311 real J694 collider registered in KKPE", entry);
            var a = new Binding311(access, collider, actors[0]);
            var b = new Binding311(access, collider, actors[1]);
            a.Set(true);
            b.Set(false);
            Check(a.Matches(true) && b.Matches(false), "311 KKPE and live lists seeded A on / B off");
            Invoke311(plugin, "Capture");
            Check(snapshots.Count == 2 && actors.All(x => snapshots.Contains(x) &&
                ((IDictionary)ReadField(snapshots[x], "Bindings")).Contains(collider)),
                "311 direct Capture includes both actors and the registered item");
            a.Set(false);
            b.Set(true);
            Check(a.Matches(false) && b.Matches(true), "311 both bindings inverted before edit");
            for (int i = 0; i < actors.Length; i++) Reload311(actors[i], outfits[i]);
            Check(actors.All(x => pending.Contains(x)), "311 forced outfit reload queued both restores");
            yield return Settle(20);
            Check(a.Matches(true) && b.Matches(false), "311 initial restore preserves actor isolation");
            a.Set(false);
            b.Set(true);
            Check(a.Matches(false) && b.Matches(true), "311 late overwrite reached both live lists");
            for (int frame = 0; frame < 130 && pending.Count != 0; frame++) yield return null;
            Check(pending.Count == 0 && a.Matches(true) && b.Matches(false),
                "311 deferred restore repaired late edits in KKPE and both live collider lists");
        }
        finally
        {
            foreach (var actor in actors)
            {
                pending.Remove(actor);
                snapshots.Remove(actor);
            }
            if (item != null) studio.treeNodeCtrl.DeleteNode(item.treeNodeObject);
            for (int i = 0; i < actors.Length; i++)
                for (int j = 0; j < states[i].Length; j++)
                    if (actors[i].charInfo.fileStatus.clothesState[j] != states[i][j])
                        actors[i].SetClothesState(j, states[i][j]);
        }
        yield return Settle(12);
        bool detached = !(bool)Invoke311(access, "IsRegistered", collider) && actors.All(actor =>
            ((Array)Invoke311(access, "GetBones", actor, Invoke311(access, "FindPose", actor)))
            .Cast<object>().All(bone => !((IList)ReadField(bone, "Colliders")).Cast<object>()
                .Any(c => ReferenceEquals(c, collider))));
        Check(detached && collider == null && !studio.dicObjectCtrl.Values.Contains(item) &&
            snapshots.Count == 0 && pending.Count == 0 && actors.Select((x, i) =>
                x.charInfo.nowCoordinate.SaveBytes().SequenceEqual(outfits[i]) &&
                x.charInfo.fileStatus.clothesState.SequenceEqual(states[i])).All(ok => ok),
            "311 temporary item, KKPE registration, bone references, queues and outfits cleaned up", new { detached });
    }

    static bool Support024(Component c) =>
        c && c.name.StartsWith("Cloth colliders support_", StringComparison.Ordinal);

    static SphereCollider[] Spheres024(object pair) => new[] {
        (SphereCollider)ReadField(pair, "first"), (SphereCollider)ReadField(pair, "second")
    };

    sealed class Arrays024
    {
        public readonly Array pairs, nativePairs;
        public readonly CapsuleCollider[] capsules, nativeCapsules;
        public readonly Collider[] owned;

        public Arrays024(Component cloth)
        {
            pairs = (Array)ReadField(cloth, "sphereColliders");
            capsules = (CapsuleCollider[])ReadField(cloth, "capsuleColliders");
            var native = pairs.Cast<object>().Where(p => !Spheres024(p).Any(Support024)).ToArray();
            nativePairs = Array.CreateInstance(pairs.GetType().GetElementType(), native.Length);
            for (int i = 0; i < native.Length; i++) nativePairs.SetValue(native[i], i);
            nativeCapsules = capsules.Where(c => !Support024(c)).ToArray();
            owned = pairs.Cast<object>().SelectMany(Spheres024).Cast<Collider>().Concat(capsules)
                .Where(Support024).ToArray();
        }
    }

    Arrays024 Observe024(ChaControl cha, Component cloth, int pass)
    {
        var arrays = new Arrays024(cloth);
        var support = cha.GetComponentsInChildren<Transform>(true).Where(Support024).ToArray();
        int pairs = arrays.pairs.Length - arrays.nativePairs.Length;
        int capsules = arrays.capsules.Length - arrays.nativeCapsules.Length;
        int spheres = arrays.owned.Length - capsules;
        Check(pairs == 10 && spheres == 14 && capsules == 2 && support.Length == 16 &&
            arrays.owned.Select(c => c.transform).Distinct().Count() == 16 &&
            arrays.owned.All(c => c.enabled && c.gameObject.activeInHierarchy && support.Contains(c.transform)) &&
            arrays.nativePairs.Length == 12 && arrays.nativeCapsules.Length == 2,
            "024 manifest references and native slots after update " + pass,
            new { pairs, spheres, capsules, objects = support.Length,
                allPairs = arrays.pairs.Length, allCapsules = arrays.capsules.Length });
        return arrays;
    }

    IEnumerator Motion024(ChaControl cha, Component cloth, Arrays024 arrays)
    {
        var type = cloth.GetType();
        var enabledProp = type.GetProperty("enabled", All);
        var sphereProp = type.GetProperty("sphereColliders", All);
        var capsuleProp = type.GetProperty("capsuleColliders", All);
        var vertices = type.GetProperty("vertices", All);
        var animator = cha.animBody;
        bool animation = animator.enabled;
        bool active = (bool)enabledProp.GetValue(cloth, null);
        Require(active && cloth.gameObject.activeInHierarchy, "024 skirt Cloth inactive");
        var legs = new[] { "cf_j_thigh00_L", "cf_j_thigh00_R" }.Select(n =>
            arrays.owned.Select(c => c.transform.parent).Single(t => t.name == n)).ToArray();
        var initial = legs.Select(t => t.localRotation).ToArray();
        var samples = new Vector3[2][][];
        try
        {
            animator.enabled = false;
            for (int mode = 0; mode < 2; mode++)
            {
                enabledProp.SetValue(cloth, false, null);
                for (int i = 0; i < 2; i++) legs[i].localRotation = initial[i];
                sphereProp.SetValue(cloth, mode == 0 ? arrays.nativePairs : arrays.pairs, null);
                capsuleProp.SetValue(cloth, mode == 0 ? arrays.nativeCapsules : arrays.capsules, null);
                yield return Settle(3);
                enabledProp.SetValue(cloth, true, null);
                yield return Settle(35);
                samples[mode] = new Vector3[2][];
                for (int p = 0; p < 2; p++)
                {
                    for (int i = 0; i < 2; i++)
                        legs[i].localRotation = initial[i] * Quaternion.Euler(i == p ? 35f : 0f, 0f, 0f);
                    yield return Settle(28);
                    var live = new Arrays024(cloth);
                    Require(live.owned.Length == mode * 16 && Quaternion.Angle(initial[p], legs[p].localRotation) > 25f,
                        "024 collision mode or leg pose changed externally");
                    samples[mode][p] = (Vector3[])vertices.GetValue(cloth, null);
                }
            }
            var deltas = samples[0].Select((v, p) => {
                Require(v.Length > 0 && v.Length == samples[1][p].Length, "024 inconsistent Cloth samples");
                var d = v.Zip(samples[1][p], Vector3.Distance).ToArray();
                return new { pose = p, vertices = d.Length, changed = d.Count(x => x > .0001f), max = d.Max() };
            }).ToArray();
            Check(deltas.Any(d => d.changed > 0), "024 native vs native plus plugin vertex difference", deltas);
        }
        finally
        {
            for (int i = 0; i < 2; i++) if (legs[i]) legs[i].localRotation = initial[i];
            if (animator) animator.enabled = animation;
            if (cloth)
            {
                sphereProp.SetValue(cloth, arrays.pairs, null);
                capsuleProp.SetValue(cloth, arrays.capsules, null);
                enabledProp.SetValue(cloth, active, null);
            }
        }
    }

    IEnumerator Check024()
    {
        var plugin = Chainloader.PluginInfos["ClothColliders"].Instance;
        Require(plugin && plugin.isActiveAndEnabled, "024 ClothColliders inactive");
        var resolver = Chainloader.PluginInfos["com.bepis.bepinex.sideloader"].Instance.GetType().Assembly
            .GetType("Sideloader.AutoResolver.UniversalAutoResolver", true);
        var resolve = resolver.GetMethod("TryGetResolutionInfo", All, null,
            new[] { typeof(int), typeof(ChaListDefine.CategoryNo), typeof(string) }, null);
        Require(resolve != null, "024 missing Sideloader slot resolver");
        var info = resolve.Invoke(null, new object[] { 54679, ChaListDefine.CategoryNo.co_bot, "addcloth05" });
        Require(info != null, "024 missing addcloth05 bottom slot 54679");
        int slot = (int)ReadField(info, "LocalSlot");
        var cha = Studio.Studio.Instance.dicObjectCtrl.Values.OfType<OCIChar>().Select(a => a.charInfo)
            .FirstOrDefault(c => c && c.animBody && c.objClothes[1] && c.objClothes[1].activeInHierarchy &&
                c.fileStatus.clothesState[1] == 0 && c.nowCoordinate.clothes.parts[1].id != slot &&
                !c.GetComponentsInChildren<Transform>(true).Any(Support024));
        Require(cha && cha.lstCtrl.GetInfo(ChaListDefine.CategoryNo.co_bot, slot) != null,
            "024 needs a visible separate bottom, no existing support objects and resolved addcloth05");
        var clothType = Type.GetType("UnityEngine.Cloth, UnityEngine.ClothModule", true);
        int original = cha.nowCoordinate.clothes.parts[1].id;
        var before = cha.nowCoordinate.SaveBytes();
        var states = cha.fileStatus.clothesState.ToArray();
        var defaults = cha.loadWithDefaultColorAndPtn;
        try
        {
            cha.loadWithDefaultColorAndPtn = false;
            cha.ChangeClothesBotNoAsync(slot, true, true);
            yield return Settle(30);
            var target = cha.objClothes[1];
            Check(target && cha.nowCoordinate.clothes.parts[1].id == slot, "024 resolved addcloth05 loaded", new { slot });
            var cloth = target.GetComponentsInChildren(clothType, true).SingleOrDefault(c => c.name == "o_bot_skirt05_a_0");
            Require(cloth, "024 target Cloth absent");
            var arrays = Observe024(cha, cloth, 0);
            for (int pass = 1; pass <= 2; pass++)
            {
                cha.ChangeCustomClothes(true, 1, true, false, false, false, false);
                yield return Settle(8);
                var next = Observe024(cha, cloth, pass);
                Check(arrays.owned.All(c => !c) && arrays.nativeCapsules.SequenceEqual(next.nativeCapsules) &&
                    arrays.nativePairs.Cast<object>().SelectMany(Spheres024).SequenceEqual(
                        next.nativePairs.Cast<object>().SelectMany(Spheres024)),
                    "024 refresh replaced plugin objects and preserved native references " + pass);
                arrays = next;
            }
            yield return Motion024(cha, cloth, arrays);
        }
        finally
        {
            try
            {
                cha.ChangeClothesBotNoAsync(original, true, true);
                for (int j = 0; j < states.Length; j++)
                    if (cha.fileStatus.clothesState[j] != states[j]) cha.SetClothesState(j, states[j]);
            }
            finally { cha.loadWithDefaultColorAndPtn = defaults; }
        }
        yield return Settle(15);
        var remaining = cha.GetComponentsInChildren<Transform>(true).Count(Support024);
        Check(remaining == 0 && cha.objClothes[1] && cha.objClothes[1].activeInHierarchy &&
            cha.nowCoordinate.SaveBytes().SequenceEqual(before) && cha.fileStatus.clothesState.SequenceEqual(states),
            "024 original outfit restored and support objects released", new { remaining });
    }
}
