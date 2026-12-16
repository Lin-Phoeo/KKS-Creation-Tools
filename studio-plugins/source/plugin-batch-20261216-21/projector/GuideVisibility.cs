using System;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Configuration;
using KKAPI.Utilities;
using KKAPI.Studio.SaveLoad;
using UnityEngine;

namespace StudioTools {
    [BepInPlugin("local.kks.projector.guidevisibility", "投影线框显隐", "1.0.0")]
    [BepInProcess("CharaStudio.exe")]
    [BepInDependency("marco.kkapi", "1.38")]
    [BepInIncompatibility("RSkoi_ProjectorWireframeHotkeys")]
    public sealed class GuideVisibility : BaseUnityPlugin {
        ConfigEntry<KeyboardShortcut> key;
        ConfigEntry<string> projector, wire, color;
        readonly List<Hidden> hidden = new List<Hidden>();
        readonly List<Material> slots = new List<Material>();
        readonly List<MeshRenderer> renderers = new List<MeshRenderer>();
        MaterialPropertyBlock block;
        int owner;
        struct Hidden {
            public MeshRenderer Renderer;
            public int Index, ColorId;
            public Color Mask;
        }
        static ConfigDescription Label(string name, string tip, int order) {
            return new ConfigDescription(tip, null, new ConfigurationManagerAttributes {
                Category = order == 4 ? "快捷键" : "材质识别", DispName = name, Order = order });
        }
        void Awake() {
            key = Config.Bind("Keyboard Shortcuts", "Toggle Wireframes", new KeyboardShortcut(KeyCode.P, KeyCode.LeftAlt, KeyCode.LeftShift),
                Label("切换投影线框", "隐藏现有投影辅助线框，再按一次恢复。不会创建材质或改写存档。", 4));
            projector = Config.Bind("Config", "Projector Shader Name", "xukmi/Effects/Projector",
                Label("投影着色器前缀", "只处理包含此投影着色器的网格。", 3));
            wire = Config.Bind("Config", "Wireframe Shader Name", "Wireframe-Transparent",
                Label("透明线框着色器", "匹配完整名称或末段名称，包含剔除背面的变体。", 2));
            color = Config.Bind("Config", "Wireframe Shader Color Property Name", "_WireColor",
                Label("线框颜色属性", "保留属性名前的下划线。已有属性覆盖的网格会跳过。", 1));
            block = new MaterialPropertyBlock();
            owner = Shader.PropertyToID("_StudioTools213Transient");
        }
        void OnEnable() { StudioSaveLoadApi.SceneLoad += OnScene; }
        void OnScene(object sender, SceneLoadEventArgs args) { Restore(); }
        void OnDisable() { StudioSaveLoadApi.SceneLoad -= OnScene; Restore(); }
        void OnDestroy() { Restore(); }
        void Update() {
            if (!Application.isFocused || !key.Value.IsDown()) return;
            var es = UnityEngine.EventSystems.EventSystem.current;
            if (es && es.currentSelectedGameObject && es.currentSelectedGameObject.GetComponent<UnityEngine.UI.InputField>()) return;
            if (hidden.Count > 0) { Restore(); return; }
            var root = GameObject.Find("CommonSpace");
            if (!root) { Logger.LogMessage("场景尚未就绪。"); return; }
            try { Hide(root); }
            catch (Exception ex) { Restore(); Logger.LogError(ex); }
            finally { slots.Clear(); renderers.Clear(); }
        }
        static bool Wire(string shader, string token) {
            int slash = shader.LastIndexOf('/');
            string name = token.IndexOf('/') < 0 && slash >= 0 ? shader.Substring(slash + 1) : shader;
            return name == token || name == token + "-Culled";
        }
        void Hide(GameObject root) {
            var prefix = projector.Value.Trim(); var token = wire.Value.Trim(); var prop = color.Value.Trim();
            if (prefix.Length == 0 || token.Length == 0 || prop.Length == 0) {
                Logger.LogWarning("请在设置中填入投影、线框着色器名称和颜色属性。"); return;
            }
            int id = Shader.PropertyToID(prop), busy = 0;
            if (id == owner) return;
            root.GetComponentsInChildren<MeshRenderer>(false, renderers);
            foreach (var r in renderers) {
                if (!r || !r.enabled) continue;
                slots.Clear(); r.GetSharedMaterials(slots);
                bool matched = false;
                foreach (var material in slots)
                    if (material && material.shader && material.shader.name.StartsWith(prefix, StringComparison.Ordinal)) { matched = true; break; }
                if (!matched) continue;
                // A slot override takes precedence over a renderer-wide block in this Unity build.
                if (r.HasPropertyBlock()) { busy++; continue; }
                for (int i = 0; i < slots.Count; ++i) {
                    var m = slots[i];
                    if (!m || !m.shader || m.shader.name.StartsWith(prefix, StringComparison.Ordinal) || !Wire(m.shader.name, token) || !m.HasProperty(id)) continue;
                    var mask = m.GetColor(id);
                    if (mask.a <= 0f) continue;
                    mask.a = 0f;
                    block.Clear(); block.SetFloat(owner, 213f); block.SetColor(id, mask);
                    hidden.Add(new Hidden { Renderer = r, Index = i, ColorId = id, Mask = mask });
                    r.SetPropertyBlock(block, i);
                }
            }
            Logger.LogMessage("本次已隐藏线框 " + hidden.Count + " 个。因已有属性覆盖跳过 " + busy + " 个网格。");
        }
        void Restore() {
            if (hidden.Count == 0) return;
            int restored = 0;
            foreach (var s in hidden) {
                try {
                    var r = s.Renderer;
                    if (!r) continue;
                    slots.Clear(); r.GetSharedMaterials(slots);
                    if (s.Index >= slots.Count) continue;
                    block.Clear(); r.GetPropertyBlock(block, s.Index);
                    if (block.GetFloat(owner) != 213f || block.GetColor(s.ColorId) != s.Mask) continue;
                    r.SetPropertyBlock(null, s.Index); restored++;
                } catch (Exception ex) { Logger.LogWarning(ex.Message); }
            }
            hidden.Clear(); slots.Clear(); block.Clear();
            Logger.LogMessage("已撤销线框临时隐藏 " + restored + " 个。");
        }
    }
}
