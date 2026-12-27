using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using BepInEx;
using BepInEx.Bootstrap;
using ChaCustom;
using UnityEngine;

public sealed partial class BatchHarness
{
    const string Wave4FAlphaGuid = "nakay.kk.ChaAlphaMask";
    const string Wave4FAlphaSha = "e2ea699f062c3ddb8c19ca27bf9cccd312b96ae00caa5576b968f553a3f5c05e";

    IEnumerator CheckCharacterAlphaMask017()
    {
        var result = new Dictionary<string, object>
        {
            ["status"] = "fail",
            ["scope"] = "Loaded KKS build, existing Harmony hooks, pure state helper and owned cloned materials.",
            ["unverified"] = new[]
            {
                "CharacterApi registration and full character/controller lifecycle",
                "BodyMaskMultiply, GPU output, real masks, overlays and clothing state entry points",
                "Visible cutout, physical UI interaction, card/coordinate persistence"
            }
        };
        report["characterAlphaMask017"] = result;
        PluginInfo plugin;
        if (!Chainloader.PluginInfos.TryGetValue(Wave4FAlphaGuid, out plugin) || plugin.Instance == null)
        {
            result["status"] = "blocked_kks_variant_not_loaded";
            Require(false, "017 blocked: installed KKS Alpha Mask is not loaded");
            yield break;
        }
        var assembly = plugin.Instance.GetType().Assembly;
        result["sha256"] = Sha(assembly.Location);
        Check((string)result["sha256"] == Wave4FAlphaSha && plugin.Metadata.Version.ToString() == "1.0.0",
            "017 loaded KKS variant identity");
        var references = assembly.GetReferencedAssemblies().Select(a => a.Name).ToArray();
        Check(references.Contains("KKSAPI") && !references.Contains("KKAPI"), "017 loaded API target is KKS");
        result["assemblyReferences"] = references;

        var targets = new[]
        {
            new { Target = Wave4FMethod(typeof(ChaControl), "ChangeAlphaMask", typeof(byte), typeof(byte)),
                Patch = "ChangeAlphaMask_Post", Prefix = false },
            new { Target = Wave4FMethod(typeof(ChaControl), "ChangeCustomClothes", typeof(bool), typeof(int),
                typeof(bool), typeof(bool), typeof(bool), typeof(bool), typeof(bool)),
                Patch = "ChangeCustomClothes_Post", Prefix = false },
            new { Target = Wave4FMethod(typeof(ChaControl), "SetClothesState", typeof(int), typeof(byte), typeof(bool)),
                Patch = "SetClothesState_Post", Prefix = false },
            new { Target = Wave4FMethod(typeof(CvsClothes), "Start"),
                Patch = "CvsClothes_Start_Post", Prefix = false },
            new { Target = Wave4FMethod(typeof(CvsClothes), "UpdateSelectClothes", typeof(string), typeof(Sprite), typeof(int)),
                Patch = "UpdateSelectClothes_Post", Prefix = false },
            new { Target = Wave4FMethod(typeof(Material), "SetTexture", typeof(int), typeof(Texture)),
                Patch = "KCOXMaskHook_Post", Prefix = true }
        };
        var hooks = new List<object>();
        result["harmonyTargets"] = hooks;
        foreach (var target in targets)
        {
            hooks.Add(new { target = target.Target.ToString(), hooks = Wave4FHooks(target.Target) });
            Check(Wave4FHasPatch(target.Target, Wave4FAlphaGuid, assembly, "KK_ChaAlphaMask.Patch",
                target.Patch, target.Prefix), "017 actual hook " + target.Patch);
        }

        var helper = assembly.GetType("KK_ChaAlphaMask.MultiplyShader", true);
        var getState = Wave4FMethod(helper, "GetState", typeof(byte));
        var expected = new[] { Color.red, Color.green, Color.blue, Color.black };
        var states = new List<object>();
        result["states"] = states;
        for (byte state = 0; state < expected.Length; state++)
        {
            var actual = (Color)getState.Invoke(null, new object[] { state });
            Check(actual.Equals(expected[state]), "017 state selector " + state);
            states.Add(new { state, actual.r, actual.g, actual.b, actual.a });
        }

        var shaderClass = typeof(ChaControl).Assembly.GetType("ChaShader", true);
        var alphaA = (int)shaderClass.GetProperty("_alpha_a", Wave4FFlags).GetValue(null, null);
        var alphaB = (int)shaderClass.GetProperty("_alpha_b", Wave4FFlags).GetValue(null, null);
        var template = Resources.FindObjectsOfTypeAll<Material>().FirstOrDefault(m =>
            m != null && m.HasProperty(alphaA) && m.HasProperty(alphaB));
        if (template == null)
        {
            result["status"] = "partial_no_alpha_shader_template";
            Require(false, "017 partial: no loaded material supports both alpha shader properties");
            yield break;
        }

        GameObject root = null;
        var ownedMaterials = new List<Material>();
        var materialCases = new List<object>();
        result["materialCases"] = materialCases;
        result["cleaned"] = false;
        try
        {
            root = new GameObject("Wave4F-017-" + Guid.NewGuid().ToString("N"));
            root.SetActive(false);
            var renderer = root.AddComponent<MeshRenderer>();
            ownedMaterials.Add(new Material(template));
            ownedMaterials.Add(new Material(template));
            renderer.sharedMaterials = ownedMaterials.ToArray();

            // The pinned helper never reads its receiver. Avoid CharacterApi lifecycle and registration.
            var controllerType = assembly.GetType("KK_ChaAlphaMask.AlphaMaskController", true);
            var receiver = FormatterServices.GetUninitializedObject(controllerType);
            var setter = Wave4FMethod(controllerType, "SetFloatClothesAlpha", typeof(byte), typeof(Renderer), typeof(bool));
            foreach (bool invert in new[] { false, true })
            {
                for (byte state = 0; state < 4; state++)
                {
                    setter.Invoke(receiver, new object[] { state, renderer, invert });
                    float expectedA = (invert ? state == 3 : state == 0) ? 1f : 0f;
                    float expectedB = state == 1 || state == 2 ? 1f : 0f;
                    Check(ownedMaterials.All(m => m.GetFloat(alphaA) == expectedA && m.GetFloat(alphaB) == expectedB),
                        "017 owned two-material alpha state " + state + " invert=" + invert);
                    materialCases.Add(new { state, invert, alphaA = expectedA, alphaB = expectedB, materials = 2 });
                }
            }
        }
        finally
        {
            if (root != null) UnityEngine.Object.DestroyImmediate(root);
            foreach (var material in ownedMaterials)
                if (material != null) UnityEngine.Object.DestroyImmediate(material);
            bool cleaned = root == null && ownedMaterials.All(m => m == null);
            result["cleaned"] = cleaned;
            Require(cleaned, "017 owned material/object cleanup failed");
        }
        result["status"] = "pass_owned_materials_only";
    }
}
