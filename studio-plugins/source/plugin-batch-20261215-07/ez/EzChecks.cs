using System;
using System.Collections;
using System.Linq;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using Studio;
using UnityEngine;
using UnityEngine.EventSystems;

public sealed partial class BatchHarness
{
    IEnumerator Check156()
    {
        const string guid = "ziglo.EZLights";
        var plugin = Chainloader.PluginInfos[guid].Instance;
        var assembly = plugin.GetType().Assembly;
        var hash = Sha(assembly.Location);
        Check(hash == "499dc5ab1f5178f3d42b57140a3cc968c67631931d1d719cff71431abf9ea671",
            "156 KKS candidate loaded", new { hash });
        var panel = ReadField(plugin, "_lightQuickPanel");
        Require(panel != null && !(bool)ReadField(panel, "_visible"), "156 idle light panel");
        var setting = (ConfigEntry<bool>)ReadField(panel, "_middleClickOpens");
        var studio = Studio.Studio.Instance;
        Require(studio.dicObjectCtrl.Values.OfType<OCIChar>().Any(), "156 temporary actor present");
        var spot = Studio.Info.Instance.dicLightLoadInfo.OrderBy(p => p.Key).First(p =>
            string.Equals(p.Value.fileName, "p_stneo_Spotlight", StringComparison.OrdinalIgnoreCase) &&
            p.Value.target == Studio.Info.LightLoadInfo.Target.All);
        var previousCount = studio.dicObjectCtrl.Count;
        var previousSetting = setting.Value;
        OCILight lamp = null;
        TreeNodeObject node = null;
        GameObject root = null;
        try
        {
            SetEzOption(setting, true);
            lamp = AddObjectLight.Add(spot.Key);
            Require(lamp != null, "156 created native light");
            node = lamp.treeNodeObject;
            root = lamp.objectLight;
            yield return Settle(5);
            Check(node != null && root != null && lamp.light != null && lamp.lightType == LightType.Spot &&
                studio.dicInfo[node] == lamp && studio.dicObjectCtrl[lamp.objectInfo.dicKey] == lamp,
                "156 native OCILight registered", new { spot.Key, lamp.objectInfo.dicKey });
            var host = node.buttonSelect != null ? node.buttonSelect.gameObject : node.gameObject;
            var handler = host.GetComponent(assembly.GetType("EZLights.LightQuickPanelNode", true)) as IPointerClickHandler;
            Require(handler != null && EventSystem.current != null, "156 workspace middle-click handler");
            Action click = () => handler.OnPointerClick(new PointerEventData(EventSystem.current)
                { button = PointerEventData.InputButton.Middle });
            var info = lamp.lightInfo;
            var light = lamp.light;
            var original = new { info.intensity, info.color, info.range, info.drawTarget };
            var unity = new { light.intensity, light.color, light.range };
            try
            {
                SetEzOption(setting, false);
                click();
                Check(!(bool)ReadField(panel, "_visible") && ReadField(panel, "_light") == null &&
                    info.drawTarget == original.drawTarget, "156 disabled middle-click ignored", original);
                SetEzOption(setting, true);
                lamp.SetDrawTarget(true, true);
                lamp.SetRange(123.5f, true);
                click();
                yield return Settle(5);
                Check((bool)ReadField(panel, "_visible") && ReferenceEquals(ReadField(panel, "_light"), lamp) &&
                    ReadField(panel, "_ui") != null && !info.drawTarget &&
                    Mathf.Approximately(info.range, 123.5f) && Mathf.Approximately(light.range, 123.5f),
                    "156 open hides target and preserves range above 100", new { info.range, lightRange = light.range, info.drawTarget });

                float power = Mathf.Approximately(original.intensity, 0.75f) ? 1.25f : 0.75f;
                var tint = new Color(0.25f, 0.625f, 0.875f, 0.2f);
                if (original.color.r == tint.r) tint.r = 0.75f;
                lamp.SetIntensity(power, true);
                panel.GetType().GetMethod("OnColorPicked", All).Invoke(panel, new object[] { tint });
                tint.a = 1f;
                yield return Settle(3);
                Check(info.color == tint && light.color == tint && Mathf.Approximately(info.intensity, power) &&
                    Mathf.Approximately(light.intensity, power), "156 panel color and native intensity applied",
                    new { info.color, info.intensity, unityColor = light.color, unityIntensity = light.intensity });
                click();
                yield return Settle(2);
                Check(!(bool)ReadField(panel, "_visible") && ReadField(panel, "_light") == null && info.drawTarget &&
                    info.color == tint && Mathf.Approximately(info.intensity, power), "156 close restores target and retains edits");
            }
            finally
            {
                try
                {
                    if (ReferenceEquals(ReadField(panel, "_light"), lamp))
                        panel.GetType().GetMethod("Close", All).Invoke(panel, null);
                }
                finally
                {
                    lamp.SetIntensity(original.intensity, true);
                    lamp.SetColor(original.color);
                    lamp.SetRange(original.range, true);
                    lamp.SetDrawTarget(original.drawTarget, true);
                    light.intensity = unity.intensity;
                    light.color = unity.color;
                    light.range = unity.range;
                }
            }
            yield return Settle(2);
            Check(info.intensity == original.intensity && info.color == original.color && info.range == original.range &&
                info.drawTarget == original.drawTarget && light.color == unity.color &&
                Mathf.Approximately(light.intensity, unity.intensity) && Mathf.Approximately(light.range, unity.range),
                "156 Studio and Unity light restored", new { info.intensity, info.color, info.range, info.drawTarget });
        }
        finally
        {
            try
            {
                if (node != null) studio.treeNodeCtrl.DeleteNode(node);
            }
            finally { SetEzOption(setting, previousSetting); }
        }
        yield return Settle(4);
        Check(setting.Value == previousSetting && root == null && node == null &&
            studio.dicObjectCtrl.Count == previousCount && !studio.dicObjectCtrl.Values.Contains(lamp) &&
            !studio.dicInfo.Values.Contains(lamp), "156 option restored and temporary light removed", new { previousSetting });
        yield return CheckChineseUi(guid, 1);
    }

    static void SetEzOption(ConfigEntry<bool> entry, bool value)
    {
        var config = entry.ConfigFile;
        var autoSave = config.SaveOnConfigSet;
        try
        {
            config.SaveOnConfigSet = false;
            entry.Value = value;
        }
        finally { config.SaveOnConfigSet = autoSave; }
    }
}
