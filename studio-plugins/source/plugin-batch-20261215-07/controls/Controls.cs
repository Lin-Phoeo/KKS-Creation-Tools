using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using BepInEx.Bootstrap;
using HarmonyLib;
using KK_Plugins.MaterialEditor;
using MaterialEditorAPI;
using Studio;
using UnityEngine;
using BodyType = KK_Plugins.MaterialEditor.MaterialEditorCharaController.ObjectType;
using StudioApp = Studio.Studio;

public sealed partial class BatchHarness
{
    const string Shadow298 = "com.rikkibalboa.bepinex.shadowcolorswapper";
    const string Rim294 = "com.rikkibalboa.bepinex.kkprimcontroller";
    const string Projector289 = "com.rikkibalboa.bepinex.projectorutils";

    BaseUnityPlugin ControlsPlugin(string guid)
    {
        Require(Chainloader.PluginInfos.TryGetValue(guid, out var info) &&
            info.Instance && info.Instance.isActiveAndEnabled, guid + " must be active");
        return info.Instance;
    }

    MaterialEditorCharaController ControlsActor()
    {
        Require(actor != null && actor.charInfo && actor.charInfo.sex == 1 && actor.treeNodeObject.visible &&
            StudioApp.Instance.dicObjectCtrl.Values.OfType<OCIChar>().SequenceEqual(new[] { actor }),
            "Controls require one visible temporary female Studio actor");
        var controller = actor.charInfo.GetComponent<MaterialEditorCharaController>();
        Require(controller != null, "Material Editor character controller missing");
        return controller;
    }

    sealed class ControlsMaterial : IDisposable
    {
        readonly Renderer renderer;
        readonly Material[] originals;
        public readonly Material Copy;
        public readonly string OriginalShader;

        public ControlsMaterial(Renderer renderer, int index, Shader shader)
        {
            this.renderer = renderer;
            originals = renderer.sharedMaterials;
            var original = originals[index];
            OriginalShader = original.shader.name;
            Copy = new Material(original) { name = "CodexControls_" + Guid.NewGuid().ToString("N"), shader = shader };
            var replacement = (Material[])originals.Clone();
            replacement[index] = Copy;
            try { renderer.sharedMaterials = replacement; }
            catch { UnityEngine.Object.Destroy(Copy); throw; }
        }

        public bool Attached => renderer.sharedMaterials.Contains(Copy);
        public bool Restored => renderer.sharedMaterials.SequenceEqual(originals);

        public void Dispose()
        {
            try { renderer.sharedMaterials = originals; }
            finally { UnityEngine.Object.Destroy(Copy); }
        }
    }

    ControlsMaterial MakeControlsMaterial(GameObject root, Func<Material, bool> match, Shader fallback = null)
    {
        var materials = (from r in MaterialAPI.GetRendererList(root)
                         where r && r.gameObject.activeInHierarchy && (r.name == "o_body_a" || r.name == "cf_O_face")
                         from m in r.sharedMaterials.Select((material, index) => new { material, index })
                         where m.material && m.material.shader
                         orderby r.name == "o_body_a" descending
                         select new { renderer = r, m.material, m.index }).ToArray();
        var target = materials.FirstOrDefault(x => match(x.material));
        if (target != null) return new ControlsMaterial(target.renderer, target.index, target.material.shader);
        target = materials.FirstOrDefault();
        Require(target != null && fallback != null, "No compatible actor material or usable body shader fallback");
        return new ControlsMaterial(target.renderer, target.index, fallback);
    }

    IEnumerator Check298()
    {
        var plugin = ControlsPlugin(Shadow298);
        var controller = ControlsActor();
        var root = controller.gameObject;
        var type = plugin.GetType();
        var apply = type.GetMethod("UpdateShadowColorValues", All);
        var names = (string[])ReadField(plugin, "shadowColorNames");
        var colorField = type.GetField("shadowColor", All);
        var modeField = type.GetField("updateAll", All);
        var originalColor = colorField.GetValue(plugin);
        var originalMode = modeField.GetValue(plugin);
        MaterialEditorPluginBase.LoadedShaders.TryGetValue("xukmi/SkinPlus", out var fallback);
        var fixture = MakeControlsMaterial(root, m => names.Any(n => m.HasProperty("_" + n)), fallback?.Shader);
        var material = fixture.Copy;
        string[] keys = Array.Empty<string>();
        bool cleared = false;
        try
        {
            keys = names.Where(n => material.HasProperty("_" + n)).ToArray();
            Require(keys.Length > 0, "298 no supported shadow color property");
            var baseline = keys.ToDictionary(n => n, n => material.GetColor("_" + n));
            string seeded = keys[0];
            var seed = new Color(.24f, .41f, .65f, .92f);
            var chosen = new Color(.73f, .31f, .52f, .86f);
            var force = new Color(.49f, .63f, .28f, .98f);
            Func<string, Color?> saved = key => controller.GetMaterialColorPropertyValue(0, BodyType.Character, material, key, root);
            Action applyColor = () => apply.Invoke(plugin, new object[] { controller, 0, BodyType.Character, material, root });
            Action<Func<string, Color>, string> verify = (expected, label) => Check(fixture.Attached && keys.All(key =>
                saved(key) == expected(key) && material.GetColor("_" + key) == expected(key)), label,
                keys.Select(key => new { key, live = material.GetColor("_" + key), saved = saved(key), expected = expected(key) }).ToArray());
            report["controls298.material"] = new { fixture.OriginalShader, shader = material.shader.name, keys, baseline };
            colorField.SetValue(plugin, chosen);
            modeField.SetValue(plugin, false);
            applyColor();
            yield return Settle(2);
            verify(_ => chosen, "298 normal swap writes untouched shadow colors");

            controller.SetMaterialColorProperty(0, BodyType.Character, material, seeded, seed, root);
            applyColor();
            verify(key => key == seeded ? seed : chosen, "298 normal swap preserves a Material Editor override");

            colorField.SetValue(plugin, force);
            modeField.SetValue(plugin, true);
            applyColor();
            yield return Settle(2);
            verify(_ => force, "298 force swap overwrites the existing shadow override");
        }
        finally
        {
            try
            {
                foreach (var key in keys)
                    controller.RemoveMaterialColorProperty(0, BodyType.Character, material, key, root, false);
                cleared = keys.All(key => !controller.GetMaterialColorPropertyValue(0, BodyType.Character, material, key, root).HasValue);
            }
            finally
            {
                fixture.Dispose();
                colorField.SetValue(plugin, originalColor);
                modeField.SetValue(plugin, originalMode);
            }
            Check(fixture.Restored && cleared && Equals(colorField.GetValue(plugin), originalColor) &&
                Equals(modeField.GetValue(plugin), originalMode),
                "298 original material, plugin fields and Material Editor records restored");
        }
    }

    IEnumerator Check294()
    {
        var plugin = ControlsPlugin(Rim294);
        var controller = ControlsActor();
        var root = controller.gameObject;
        var values = new Dictionary<string, float>
        {
            ["KKPRimAsDiffuse"] = .35f, ["KKPRimIntensity"] = 1.35f, ["KKPRimRotateX"] = .25f,
            ["KKPRimRotateY"] = .65f, ["KKPRimSoft"] = 2.25f, ["rimReflectMode"] = 1f, ["UseKKPRim"] = 1f
        };
        const string colorKey = "KKPRimColor";
        var color = new Color(.34f, .59f, .82f, 1f);
        var type = plugin.GetType();
        var apply = type.GetMethod("UpdateKKPRimValues", All);
        var fields = values.Keys.Concat(new[] { colorKey }).ToDictionary(key => key,
            key => type.GetField(key == "rimReflectMode" ? "RimReflectMode" : key, All));
        var originals = fields.Values.ToDictionary(field => field, field => field.GetValue(plugin));
        MaterialEditorPluginBase.LoadedShaders.TryGetValue("xukmi/SkinPlus", out var fallback);
        var fixture = MakeControlsMaterial(root, m => m.HasProperty("_" + colorKey) &&
            values.Keys.All(key => m.HasProperty("_" + key)), fallback?.Shader);
        var material = fixture.Copy;
        bool cleared = false;
        try
        {
            Check(values.Keys.Concat(new[] { colorKey }).All(key => material.HasProperty("_" + key)),
                "294 material declares all rim properties", new { fixture.OriginalShader, shader = material.shader.name });
            if (material.GetFloat("_KKPRimIntensity") == values["KKPRimIntensity"])
                values["KKPRimIntensity"] = .45f;
            if (material.GetColor("_" + colorKey) == color) color = new Color(.78f, .39f, .17f, 1f);
            foreach (var pair in values) fields[pair.Key].SetValue(plugin, pair.Value);
            fields[colorKey].SetValue(plugin, color);
            apply.Invoke(plugin, new object[] { controller, 0, BodyType.Character, material, root });
            yield return Settle(2);
            var floats = values.Select(pair => new { key = pair.Key, expected = pair.Value,
                live = material.GetFloat("_" + pair.Key),
                saved = controller.GetMaterialFloatPropertyValue(0, BodyType.Character, material, pair.Key, root) }).ToArray();
            var liveColor = material.GetColor("_" + colorKey);
            var savedColor = controller.GetMaterialColorPropertyValue(0, BodyType.Character, material, colorKey, root);
            Check(fixture.Attached && floats.All(x => Mathf.Approximately(x.live, x.expected) && x.saved.HasValue &&
                Mathf.Approximately(x.saved.Value, x.expected)) && liveColor == color && savedColor == color,
                "294 apply updates live rim values and Material Editor records", new { floats, liveColor, savedColor, color });
        }
        finally
        {
            try
            {
                foreach (var key in values.Keys)
                    controller.RemoveMaterialFloatProperty(0, BodyType.Character, material, key, root, false);
                controller.RemoveMaterialColorProperty(0, BodyType.Character, material, colorKey, root, false);
                cleared = values.Keys.All(key => !controller.GetMaterialFloatPropertyValue(0, BodyType.Character, material, key, root).HasValue) &&
                    !controller.GetMaterialColorPropertyValue(0, BodyType.Character, material, colorKey, root).HasValue;
            }
            finally
            {
                fixture.Dispose();
                foreach (var pair in originals) pair.Key.SetValue(plugin, pair.Value);
            }
            Check(fixture.Restored && cleared && originals.All(pair => Equals(pair.Key.GetValue(plugin), pair.Value)),
                "294 original material, plugin fields and Material Editor records restored");
        }
    }

    IEnumerator Check289()
    {
        var plugin = ControlsPlugin(Projector289);
        ControlsActor();
        var studio = StudioApp.Instance;
        var tree = studio.treeNodeCtrl;
        var selected = tree.selectNodes.ToArray();
        var render = AccessTools.Method(typeof(DrawLightLine), "OnPostRender");
        var patch = Harmony.GetPatchInfo(render);
        var hook = plugin.GetType().GetMethod("OnPostRenderPostFix", All);
        Check(patch != null && patch.Postfixes.Any(p => p.owner == Projector289 && p.PatchMethod == hook),
            "289 ProjectorUtils wireframe postfix is registered");
        var asset = (from g in Studio.Info.Instance.dicItemLoadInfo
                     from c in g.Value from i in c.Value
                     where string.Equals(i.Value.bundlePath, "studio/rikki_balboa/projectors.unity3d", StringComparison.OrdinalIgnoreCase)
                        && i.Value.fileName == "ProjectorAdditive"
                     select new { Group = g.Key, Category = c.Key, Id = i.Key }).FirstOrDefault();
        Check(asset != null, "289 installed Rikki Balboa Projector (Additive) registration", asset);
        OCIItem item = null;
        try
        {
            item = AddObjectItem.Add(asset.Group, asset.Category, asset.Id);
            Require(item != null && item.objectItem, "289 could not create the temporary projector item");
            yield return Settle(12);
            var projector = item.objectItem.GetComponent<Projector>();
            Check(projector && projector.gameObject.activeInHierarchy,
                "289 real active root Unity Projector supports the wireframe path", asset);
            item.treeNodeObject.SetVisible(true);
            Check(item.visible && projector.enabled, "289 visible workspace item enables the projector");
            item.treeNodeObject.SetVisible(false);
            yield return Settle(2);
            Check(!item.visible && !projector.enabled, "289 workspace hide disables the projector component");
            item.treeNodeObject.SetVisible(true);
            yield return Settle(2);
            Check(item.visible && projector.enabled, "289 workspace show re-enables the projector component");
        }
        finally
        {
            if (item != null) tree.DeleteNode(item.treeNodeObject);
            if (!tree.selectNodes.SequenceEqual(selected))
            {
                tree.SelectSingle(selected.FirstOrDefault(), false, false);
                var add = tree.GetType().GetMethod("AddSelectNode", All);
                foreach (var node in selected.Skip(1)) add.Invoke(tree, new object[] { node, true, false });
            }
            Check((item == null || !studio.dicObjectCtrl.Values.Contains(item)) &&
                new HashSet<TreeNodeObject>(selected).SetEquals(tree.selectNodes), "289 temporary projector removed and selection restored");
        }
    }
}
