using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx;
using BepInEx.Bootstrap;
using HarmonyLib;
using UnityEngine;

public sealed partial class BatchHarness
{
    const string Wave4FGuardGuid = "local.modboneimplantor.panstfix";
    const string Wave4FGuardSha = "08b2ede4a3ed339938187e553e2d2f071a98b2e4d6ee3d884b3ebb49b9fb706b";
    const string Wave4FModBoneGuid = "com.rclcircuit.bepinex.modboneimplantor";
    const string Wave4FModBoneSha = "c50aace14676ac2ddf48c732be615f4acaaad88a422a4f0bcba342d55797c3bb";
    const string Wave4FSelectorSha = "08edbd84f87b8fd905e13824a5ac597997a63eabcf9b092314ac83dfbf618483";
    const BindingFlags Wave4FFlags = BindingFlags.Public | BindingFlags.NonPublic |
        BindingFlags.Static | BindingFlags.Instance;

    IEnumerator CheckModBoneGuard014()
    {
        var result = new Dictionary<string, object>
        {
            ["status"] = "fail",
            ["scope"] = "Existing Harmony hooks and owned hierarchies without a ChaControl component.",
            ["unverified"] = new[]
            {
                "ReloadCharacterBody execution and its postfix effects",
                "ChaControl synchronization, renderer rebinding and global uncensor cache cleanup",
                "Real clothing, associated ZIPMOD, visible result and save/reload"
            }
        };
        report["modBoneGuard014"] = result;
        PluginInfo dependency;
        if (!Chainloader.PluginInfos.TryGetValue(Wave4FModBoneGuid, out dependency) || dependency.Instance == null)
        {
            result["status"] = "blocked_dependency_not_loaded";
            Require(false, "014 blocked: installed ModBoneImplantor is not loaded");
            yield break;
        }
        Check(Sha(dependency.Instance.GetType().Assembly.Location) == Wave4FModBoneSha,
            "014 installed ModBoneImplantor identity");
        var implant = Wave4FMethod(dependency.Instance.GetType(), "TryImplantBones",
            typeof(GameObject), typeof(Dictionary<string, GameObject>));
        Require(implant.IsStatic && !implant.IsPublic &&
            implant.ReturnType.FullName == "ModBoneImplantor.ImplantedBoneInfo" &&
            implant.ReturnType.Assembly == dependency.Instance.GetType().Assembly,
            "014 TryImplantBones signature changed");
        var processType = dependency.Instance.GetType().Assembly.GetType("ModBoneImplantor.BoneImplantProcess", true);
        result["implantTarget"] = implant.ToString();
        result["implantHooks"] = Wave4FHooks(implant);

        PluginInfo guard;
        if (!Chainloader.PluginInfos.TryGetValue(Wave4FGuardGuid, out guard) || guard.Instance == null)
        {
            result["status"] = "blocked_guard_not_loaded";
            result["reason"] = "The probe only observes an already loaded guard. Installation is a separate mainline action.";
            Require(false, "014 blocked: SameName Guard is not loaded");
            yield break;
        }
        var guardAssembly = guard.Instance.GetType().Assembly;
        result["guardSha256"] = Sha(guardAssembly.Location);
        Check((string)result["guardSha256"] == Wave4FGuardSha &&
            guard.Metadata.Version.ToString() == "1.6.0", "014 loaded guard identity");
        var selectorAssemblies = AppDomain.CurrentDomain.GetAssemblies().Where(a =>
            a.GetType("KK_Plugins.UncensorSelector+UncensorSelectorController", false) != null).ToArray();
        Require(selectorAssemblies.Length == 1, "014 loaded selector controller is ambiguous or missing");
        var selectorAssembly = selectorAssemblies[0];
        Check(Sha(selectorAssembly.Location) == Wave4FSelectorSha, "014 installed KKS Uncensor Selector identity");
        var reload = Wave4FMethod(selectorAssembly.GetType(
            "KK_Plugins.UncensorSelector+UncensorSelectorController", true), "ReloadCharacterBody");
        Require(!reload.IsStatic && reload.ReturnType == typeof(void), "014 body reload signature changed");
        result["reloadTarget"] = reload.ToString();
        result["reloadHooks"] = Wave4FHooks(reload);
        Check(Wave4FHasPatch(implant, Wave4FGuardGuid, guardAssembly,
            "ModBoneImplantorPanstFix+TryImplantBonesPatch", "Prefix", true),
            "014 actual TryImplantBones prefix belongs to the loaded guard");
        Check(Wave4FHasPatch(reload, Wave4FGuardGuid, guardAssembly,
            "ModBoneImplantorPanstFix+ReloadCharacterBodyPatch", "Postfix", false),
            "014 actual ReloadCharacterBody postfix belongs to the loaded guard");

        var cases = new List<object>();
        result["cases"] = cases;
        foreach (string clothing in new[] { "ct_socks", "ct_panst", "ct_shorts", "ct_bra" })
            Wave4FGuardCase(implant, processType, clothing, true, cases);
        Wave4FGuardCase(implant, processType, "ct_shirt", false, cases);
        result["status"] = "pass_owned_objects_only";
    }

    void Wave4FGuardCase(MethodInfo implant, Type processType, string clothingName, bool guarded, List<object> cases)
    {
        var root = new GameObject("Wave4F-014-" + Guid.NewGuid().ToString("N"));
        var row = new Dictionary<string, object> { ["clothing"] = clothingName, ["cleaned"] = false };
        cases.Add(row);
        try
        {
            var top = Wave4FChild(root.transform, "BodyTop");
            var body = Wave4FChild(top, "p_cf_body_bone");
            var destination = Wave4FChild(body, "cf_j_foot01_L");
            var canonical = Wave4FChild(destination, "cf_j_toes01_L");
            var canonicalChild = Wave4FChild(canonical, "cf_j_toes02_L");
            var clothing = Wave4FChild(top, clothingName);
            var source = Wave4FChild(clothing, "cf_j_toes01_L");
            var sourceChild = Wave4FChild(source, "cf_j_toes02_L");
            var process = source.gameObject.AddComponent(processType);
            Wave4FSetMember(process, "trfSrc", source);
            Wave4FSetMember(process, "trfDst", destination);
            var bones = new Dictionary<string, GameObject>
            {
                [destination.name] = destination.gameObject,
                [source.name] = source.gameObject,
                [sourceChild.name] = sourceChild.gameObject
            };
            var info = implant.Invoke(null, new object[] { clothing.gameObject, bones });
            Require(info != null && info.GetType().FullName == "ModBoneImplantor.ImplantedBoneInfo",
                "014 expected a non-null implantation result");
            var implantedBones = (List<Transform>)Wave4FReadMember(info, "ImplantedBones");
            row["implantedCount"] = implantedBones.Count;
            row["sourceParent"] = source.parent.name;
            if (guarded)
            {
                Check(source.parent == clothing && canonical.parent == destination &&
                    bones[canonical.name] == canonical.gameObject &&
                    bones[canonicalChild.name] == canonicalChild.gameObject &&
                    implantedBones.Count == 0, "014 " + clothingName + " preserves canonical duplicate toes");

                var unique = Wave4FChild(clothing, "cf_j_wave4_unique");
                var uniqueChild = Wave4FChild(unique, "cf_j_wave4_unique_child");
                var uniqueProcess = unique.gameObject.AddComponent(processType);
                Wave4FSetMember(uniqueProcess, "trfSrc", unique);
                Wave4FSetMember(uniqueProcess, "trfDst", destination);
                var second = implant.Invoke(null, new object[] { clothing.gameObject, bones });
                var secondBones = second == null ? null : (List<Transform>)Wave4FReadMember(second, "ImplantedBones");
                Check(secondBones != null && unique.parent == destination && secondBones.Count == 2 &&
                    secondBones.Contains(unique) && secondBones.Contains(uniqueChild) &&
                    bones[canonical.name] == canonical.gameObject && bones[canonicalChild.name] == canonicalChild.gameObject &&
                    source.parent == clothing, "014 " + clothingName + " still implants a unique non-toe branch");
            }
            else
            {
                Check(source.parent == destination && implantedBones.Count == 2 &&
                    implantedBones.Contains(source) && implantedBones.Contains(sourceChild) &&
                    bones[source.name] == source.gameObject, "014 ct_shirt preserves original implantation behavior");
            }
            row["pass"] = true;
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);
            row["cleaned"] = root == null;
            Require(root == null, "014 owned hierarchy cleanup failed");
        }
    }

    static Transform Wave4FChild(Transform parent, string name)
    {
        var child = new GameObject(name).transform;
        child.SetParent(parent, false);
        return child;
    }

    static MethodInfo Wave4FMethod(Type type, string name, params Type[] parameters)
    {
        var method = type.GetMethod(name, Wave4FFlags, null, parameters, null);
        if (method == null) throw new MissingMethodException(type.FullName, name);
        return method;
    }

    static object Wave4FReadMember(object instance, string name)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        var type = instance.GetType();
        var field = type.GetField(name, flags);
        if (field == null) throw new MissingFieldException(type.FullName, name);
        return field.GetValue(instance);
    }

    static void Wave4FSetMember(object instance, string name, object value)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        var field = instance.GetType().GetField(name, flags);
        if (field == null) throw new MissingFieldException(instance.GetType().FullName, name);
        field.SetValue(instance, value);
    }

    static object Wave4FHooks(MethodBase target)
    {
        var patches = Harmony.GetPatchInfo(target);
        if (patches == null) return new { prefixes = new object[0], postfixes = new object[0] };
        return new
        {
            prefixes = patches.Prefixes.Select(p => new
            {
                p.owner, p.priority, method = p.PatchMethod.DeclaringType.FullName + "." + p.PatchMethod.Name,
                assembly = p.PatchMethod.DeclaringType.Assembly.FullName
            }).ToArray(),
            postfixes = patches.Postfixes.Select(p => new
            {
                p.owner, p.priority, method = p.PatchMethod.DeclaringType.FullName + "." + p.PatchMethod.Name,
                assembly = p.PatchMethod.DeclaringType.Assembly.FullName
            }).ToArray()
        };
    }

    static bool Wave4FHasPatch(MethodBase target, string owner, Assembly assembly,
        string declaringType, string methodName, bool prefix)
    {
        var patches = Harmony.GetPatchInfo(target);
        if (patches == null) return false;
        return (prefix ? patches.Prefixes : patches.Postfixes).Any(p => p.owner == owner &&
            p.PatchMethod.DeclaringType.Assembly == assembly &&
            p.PatchMethod.DeclaringType.FullName == declaringType && p.PatchMethod.Name == methodName);
    }
}
