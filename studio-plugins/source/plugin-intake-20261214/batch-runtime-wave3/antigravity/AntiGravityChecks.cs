using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Bootstrap;
using HarmonyLib;
using UnityEngine;

public sealed partial class BatchHarness
{
    const string Gravity160Guid = "com.freelancer604.antigravity";
    const string Gravity160Sha = "6ca7290a08415ed9cd88226eaaf13caf3a4b5ac70c66b33617b7a4847e12d913";
    const string Gravity160Owner = "local.kks.batch.gravity160";
    static Dictionary<DynamicBone, Gravity160Part> Gravity160Sampling;

    sealed class Gravity160Part
    {
        internal DynamicBone Bone;
        internal string Id;
        internal Vector3 Gravity, Force;
        internal readonly List<Gravity160Sample> Samples = new List<Gravity160Sample>();
        internal bool Restored => Bone != null && Gravity.Equals(Bone.m_Gravity) && Force.Equals(Bone.m_Force);
        internal bool Matches(Vector3 gravity, Vector3 force) => Samples.All(s =>
            (s.gravity - gravity).sqrMagnitude <= 1e-12f && (s.force - force).sqrMagnitude <= 1e-12f);
    }

    struct Gravity160Sample
    {
        public int frame;
        public Vector3 gravity, force;
    }

    // This inner solver returns before AntiGravity's outer AfterBone restores the two inputs.
    static void Gravity160ObserveSolver(DynamicBone __instance, bool __runOriginal)
    {
        Gravity160Part part;
        if (__runOriginal && Gravity160Sampling != null && Gravity160Sampling.TryGetValue(__instance, out part))
            part.Samples.Add(new Gravity160Sample { frame = Time.frameCount, gravity = __instance.m_Gravity, force = __instance.m_Force });
    }

    static object Gravity160Call(object target, string name, params object[] args)
    {
        var type = target as Type ?? target.GetType();
        var method = type.GetMethods(All).Single(m => m.Name == name && m.GetParameters().Length == args.Length);
        return method.Invoke(target is Type ? null : target, args);
    }

    static object Gravity160Field(object target, string name) => target.GetType().GetField(name, All).GetValue(target);

    IEnumerator CheckGravity160()
    {
        var result = new Dictionary<string, object> { ["status"] = "failed" };
        report["gravity160"] = result;
        var subject = actor;
        Require(subject != null && subject.charInfo != null && Studio.Studio.Instance.dicObjectCtrl.Values.Contains(subject),
            "160 requires the live temporary harness character");
        BepInEx.PluginInfo info;
        Require(Chainloader.PluginInfos.TryGetValue(Gravity160Guid, out info) && info.Instance != null, "160 AntiGravity missing");
        var plugin = info.Instance;
        var assembly = plugin.GetType().Assembly;
        var sha256 = Sha(assembly.Location);
        var version = info.Metadata.Version.ToString();
        Check(plugin.GetType().FullName == "AntiGravity.AntiGravityPlugin" && version == "2.1.186" && sha256 == Gravity160Sha,
            "160 installed KKS variant", new { info.Metadata.GUID, version, sha256, assembly.Location });
        var physics = assembly.GetType("AntiGravity.TimelinePhysics", true);
        var outer = typeof(DynamicBone).GetMethod("UpdateDynamicBones", All, null, new[] { typeof(float) }, null);
        var patches = Harmony.GetPatchInfo(outer);
        Check(patches != null && patches.Prefixes.Any(p => p.PatchMethod == physics.GetMethod("BeforeBone", All)) &&
            patches.Finalizers.Any(p => p.PatchMethod == physics.GetMethod("AfterBone", All)), "160 live AntiGravity solver hooks");
        var timeline = assembly.GetType("AntiGravity.TimelineStateIntegration", true);
        var saved = (IDictionary)Gravity160Field(plugin, "SavedStates");
        var solos = (IDictionary)Gravity160Field(plugin, "_soloSelections");
        Func<bool> idle = () => Gravity160Field(plugin, "_held") == null && !solos.Contains(subject) &&
            !(bool)Gravity160Call(timeline, "get_Playing") && !(bool)Gravity160Call(timeline, "HasTrack", subject);
        Require(idle() && !saved.Contains(subject), "160 requires an idle actor without existing edits or tracks");

        var objects = (IEnumerable)Gravity160Call(plugin, "Objects", subject, false);
        var listed = objects.Cast<object>().ToDictionary(o => (string)Gravity160Field(o, "Id"), o => (string)Gravity160Field(o, "Name"));
        var ids = assembly.GetType("AntiGravity.PhysicsObjects", true);
        var root = subject.charInfo.transform;
        var parts = subject.charInfo.GetComponentsInChildren<DynamicBone>(true).Select(b => new Gravity160Part
        {
            Bone = b, Gravity = b.m_Gravity, Force = b.m_Force, Id = (string)Gravity160Call(ids, "Identity", b, root)
        }).ToArray();
        Require(parts.Length > 0 && parts.All(p => !string.IsNullOrEmpty(p.Id)) && parts.Select(p => p.Id).Distinct().Count() == parts.Length,
            "160 requires unique native component identities");
        var solver = typeof(DynamicBone).GetMethod("UpdateParticles1", All, null, Type.EmptyTypes, null);
        var observer = typeof(BatchHarness).GetMethod(nameof(Gravity160ObserveSolver), All);
        Func<bool> attached = () => Harmony.GetPatchInfo(solver)?.Postfixes.Any(p => p.owner == Gravity160Owner) == true;
        Require(solver != null && Gravity160Sampling == null && !attached(), "160 solver missing or observer already active");
        var harmony = new Harmony(Gravity160Owner);
        var cleanupErrors = new List<string>();
        bool editStarted = false, releaseConfirmed = false;
        Action release = () =>
        {
            var state = Gravity160Call(Gravity160Call(plugin, "GetEditableState", subject), "Clone");
            Gravity160Call(state, "ReleaseIncluded");
            Gravity160Call(plugin, "Edit", subject, state);
        };
        try
        {
            Gravity160Sampling = parts.ToDictionary(p => p.Bone);
            harmony.Patch(solver, postfix: new HarmonyMethod(observer));
            yield return Settle(12);
            var target = parts.Where(p => p.Samples.Count > 0 && p.Bone.isActiveAndEnabled && p.Bone.m_Root != null &&
                p.Bone.m_Root.IsChildOf(root) && listed.ContainsKey(p.Id) && p.Matches(p.Gravity, p.Force))
                .OrderByDescending(p => p.Id.IndexOf("hair", StringComparison.OrdinalIgnoreCase) >= 0).FirstOrDefault();
            Check(target != null, "160 listed dynamic part with native solver baseline",
                new { total = parts.Length, listed = listed.Count, simulated = parts.Count(p => p.Samples.Count > 0) });
            result["target"] = new { actorKey = subject.objectInfo.dicKey, target.Id, name = listed[target.Id],
                root = target.Bone.m_Root.name, target.Gravity, target.Force, baseline = target.Samples.ToArray() };
            Func<object> effective = () => Gravity160Call(plugin, "StateForBone", target.Bone);
            Require(idle() && !saved.Contains(subject) && effective() == null && parts.All(p => p.Restored), "160 baseline changed");
            var edit = Gravity160Call(Gravity160Call(plugin, "GetEditableState", subject), "Clone");
            Require(Gravity160Field(edit, "BoneMode").ToString() == "Release" && !(bool)Gravity160Field(edit, "SteerCloth"),
                "160 expected native Release defaults");
            // SetIncluded captures the current mode. Exclude other components while still in Release.
            foreach (var part in parts)
                if (part != target) Gravity160Call(edit, "SetIncluded", false, part.Id, false);
            const float strength = 0.01f;
            var direction = target.Force.x > 0 ? Vector3.left : Vector3.right;
            var expected = direction * strength;
            edit.GetType().GetField("BoneStrength", All).SetValue(edit, strength);
            Require((bool)Gravity160Call(edit, "BeginSteering"), "160 plugin rejected steering");
            Gravity160Call(edit, "SteerCategory", false, direction.x, direction.y, direction.z);
            foreach (var part in parts) part.Samples.Clear();
            editStarted = true;
            Gravity160Call(plugin, "Edit", subject, edit);
            yield return Settle(12);
            var directed = effective();
            var mode = Gravity160Field(directed, "BoneMode").ToString();
            var actualStrength = (float)Gravity160Field(directed, "BoneStrength");
            var affectedOthers = parts.Where(p => p != target && !p.Matches(p.Gravity, p.Force)).Select(p => p.Id).ToArray();
            var applied = target.Samples.Count > 0 && target.Matches(Vector3.zero, expected);
            var finalized = parts.All(p => p.Restored);
            result["directed"] = new { mode, actualStrength, expected, finalized, affectedOthers, samples = target.Samples.ToArray() };

            release();
            foreach (var part in parts) part.Samples.Clear();
            yield return Settle(12);
            var released = effective();
            var releaseMode = Gravity160Field(released, "BoneMode").ToString();
            releaseConfirmed = releaseMode == "Release" && target.Samples.Count > 0 &&
                parts.All(p => p.Matches(p.Gravity, p.Force) && p.Restored);
            result["release"] = new { mode = releaseMode, releaseConfirmed, samples = target.Samples.ToArray() };
            Check(mode == "Directed" && Mathf.Approximately(actualStrength, strength) && applied && finalized && affectedOthers.Length == 0,
                "160 selected part receives directed force during solving and returns to baseline after solving");
            Check(releaseConfirmed, "160 Release restores native solver inputs before cleanup");
        }
        finally
        {
            Gravity160Sampling = null;
            if (editStarted)
            {
                if (!releaseConfirmed && saved.Contains(subject))
                {
                    try { release(); }
                    catch (Exception ex) { cleanupErrors.Add("Release: " + ex); }
                }
                // The untracked Edit path adds just this entry. DropSceneState also forgets unrelated shape data.
                saved.Remove(subject);
            }
            try { harmony.Unpatch(solver, observer); }
            catch (Exception ex) { cleanupErrors.Add("observer: " + ex); }
            var fallback = new List<string>();
            if (editStarted)
            {
                foreach (var part in parts.Where(p => !p.Restored && p.Bone != null))
                {
                    fallback.Add(part.Id);
                    part.Bone.m_Gravity = part.Gravity;
                    part.Bone.m_Force = part.Force;
                }
            }
            bool detached = !attached();
            bool restored = !saved.Contains(subject) && !solos.Contains(subject) && parts.All(p => p.Restored);
            result["cleanup"] = new { detached, restored, fallback, errors = cleanupErrors };
            if (!detached || !restored || fallback.Count != 0 || cleanupErrors.Count != 0)
            {
                result["status"] = "cleanup_failed";
                errors.Add(new { stage, error = "160 cleanup required intervention", detail = result["cleanup"] });
            }
        }
        yield return Settle(3);
        Check((string)result["status"] != "cleanup_failed" && idle() && !saved.Contains(subject) && !attached() &&
            parts.All(p => p.Restored), "160 actor state, sampler and native force values restored", result["cleanup"]);
        result["status"] = "pass";
    }
}
