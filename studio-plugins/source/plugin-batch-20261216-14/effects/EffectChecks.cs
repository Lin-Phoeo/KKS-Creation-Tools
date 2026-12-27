using System;
using System.Collections;
using System.Collections.Generic;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using Studio;
using UnityEngine;

public sealed partial class BatchHarness
{
    IEnumerator Check091()
    {
        var plugin = Chainloader.PluginInfos["com.kkstudio.liquidfluid"].Instance;
        var type = plugin.GetType();
        var simType = type.Assembly.GetType("LiquidFluid.LiquidSimulation", true);
        var simField = type.GetField("_sim", All);
        var hostField = type.GetField("_simGO", All);
        var emitting = type.GetField("_emitting", All);
        var simEmitting = simType.GetField("_emitting", All);
        var setEmitting = type.GetMethod("SetEmittingFromTimeline", All);
        var originalSim = simField.GetValue(null);
        var originalHost = hostField.GetValue(null);
        bool originalOn = (bool)emitting.GetValue(plugin);
        var randomState = UnityEngine.Random.state;

        // Keep EnsureSystem on its existing-host path. Never yield with the probe installed.
        var probe = new GameObject("Batch091_InactiveSimulation");
        try
        {
            probe.SetActive(false);
            var sim = probe.AddComponent(simType);
            simType.GetMethod("SetCapacity", All).Invoke(sim, new object[] { 16 });
            simField.SetValue(null, sim);
            hostField.SetValue(null, probe);
            foreach (float value in new[] { 0f, 1f, 0f })
            {
                setEmitting.Invoke(plugin, new object[] { value });
                bool pluginOn = (bool)emitting.GetValue(plugin);
                bool simulationOn = (bool)simEmitting.GetValue(sim);
                Check(pluginOn == (value == 1f) && simulationOn == pluginOn,
                    "091 LiquidFluid Timeline emitting", new { value, pluginOn, simulationOn });
            }

            var count = simType.GetField("activeCount", All);
            int before = (int)count.GetValue(sim);
            simType.GetField("burstCount", All).SetValue(sim, 8);
            simType.GetMethod("SpawnBurst", All).Invoke(sim, new object[] { Vector3.zero });
            int after = (int)count.GetValue(sim);
            Check(before == 0 && after == 8, "091 LiquidFluid inactive SpawnBurst count", new { before, after });
        }
        finally
        {
            simField.SetValue(null, originalSim);
            hostField.SetValue(null, originalHost);
            emitting.SetValue(plugin, originalOn);
            UnityEngine.Random.state = randomState;
            UnityEngine.Object.Destroy(probe);
            Check(ReferenceEquals(simField.GetValue(null), originalSim) &&
                  ReferenceEquals(hostField.GetValue(null), originalHost) &&
                  (bool)emitting.GetValue(plugin) == originalOn,
                "091 LiquidFluid original simulation and switch restored", new { originalOn });
        }
        yield break;
    }

    IEnumerator Check092()
    {
        var plugin = Chainloader.PluginInfos["com.kkstudio.softflesh"].Instance;
        var type = plugin.GetType();
        var controller = type.GetField("_ctrl", All).GetValue(plugin);
        var seam = controller.GetType().GetField("seamRepair", All);
        var stiffness = (ConfigEntry<float>)type.GetField("CfgStiffness", All).GetValue(null);
        var damping = (ConfigEntry<float>)type.GetField("CfgDamping", All).GetValue(null);
        var domain = AppDomain.CurrentDomain;
        var getTab = (Func<ObjectCtrlInfo, string, Dictionary<string, float>>)domain.GetData("SoftFlesh.TL.getTab");
        var setTab = (Action<ObjectCtrlInfo, string, Dictionary<string, float>>)domain.GetData("SoftFlesh.TL.setTab");
        Require(actor != null && getTab != null && setTab != null, "092 SoftFlesh actor and Timeline tab callbacks");
        var pack = type.GetMethod("PackParams", All);
        var unpack = type.GetMethod("UnpackParams", All);
        string originalPack = (string)pack.Invoke(plugin, null);
        bool originalSeam = (bool)seam.GetValue(controller);
        float originalK = stiffness.Value, originalD = damping.Value;
        float targetK = originalK == 800f ? 670f : 800f;
        float targetD = originalD == 24f ? 18f : 24f;
        bool autoSave = plugin.Config.SaveOnConfigSet;
        try
        {
            plugin.Config.SaveOnConfigSet = false;
            setTab(actor, "tabContact", new Dictionary<string, float>
            {
                { "Stiffness", targetK }, { "Damping", targetD }
            });
            var values = getTab(actor, "tabContact");
            float k = values["Stiffness"], d = values["Damping"];
            Check(k == targetK && d == targetD && stiffness.Value == k && damping.Value == d,
                "092 SoftFlesh Timeline contact tab", new { originalK, originalD, targetK, targetD, k, d });

            // A single preset key toggles the controller without rebuilding character meshes.
            string key = originalSeam ? "tSeam=0;" : "tSeam=1;";
            unpack.Invoke(plugin, new object[] { key });
            bool enabledNow = (bool)seam.GetValue(controller);
            string packed = (string)pack.Invoke(plugin, null);
            Check(enabledNow != originalSeam && packed.Contains(key),
                "092 SoftFlesh seam repair preset switch", new { originalSeam, enabledNow });
        }
        finally
        {
            try
            {
                seam.SetValue(controller, originalSeam);
                stiffness.Value = originalK;
                damping.Value = originalD;
            }
            finally { plugin.Config.SaveOnConfigSet = autoSave; }
            Check((string)pack.Invoke(plugin, null) == originalPack && plugin.Config.SaveOnConfigSet == autoSave,
                "092 SoftFlesh parameters and autosave restored", new { originalK, originalD, originalSeam, autoSave });
        }
        yield break;
    }
}
