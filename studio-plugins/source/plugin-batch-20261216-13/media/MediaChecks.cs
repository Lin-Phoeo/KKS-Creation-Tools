using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection.Emit;
using BepInEx.Bootstrap;
using HarmonyLib;
using Studio;
using UnityEngine;

public sealed partial class BatchHarness
{
    // Only the test window receives synthetic button presses. The original window handles each action.
    static Component mediaWindow286;
    static string requestedButton286;

    static bool Press286(Component window, string label)
    {
        if (window != mediaWindow286 || label != requestedButton286 || Event.current.type != EventType.Layout)
            return false;
        requestedButton286 = null;
        return true;
    }

    static bool Header286(Rect rect, string label, GUIStyle style, Component window)
    {
        return GUI.Button(rect, label, style) || Press286(window, label);
    }

    static bool Source286(string label, GUILayoutOption[] options, Component window)
    {
        return GUILayout.Button(label, options) || Press286(window, label);
    }

    static IEnumerable<CodeInstruction> Buttons286(IEnumerable<CodeInstruction> instructions)
    {
        var header = typeof(GUI).GetMethod("Button", new[] { typeof(Rect), typeof(string), typeof(GUIStyle) });
        var source = typeof(GUILayout).GetMethod("Button", new[] { typeof(string), typeof(GUILayoutOption[]) });
        foreach (var op in instructions)
        {
            if (op.Calls(header) || op.Calls(source))
            {
                yield return new CodeInstruction(OpCodes.Ldarg_0);
                op.operand = typeof(BatchHarness).GetMethod(op.Calls(header) ? nameof(Header286) : nameof(Source286), All);
            }
            yield return op;
        }
    }

    IEnumerator Click286(string label)
    {
        requestedButton286 = label;
        float deadline = Time.realtimeSinceStartup + 5f;
        while (requestedButton286 != null && Time.realtimeSinceStartup < deadline) yield return null;
        Require(requestedButton286 == null, "286 PiP window did not draw " + label);
        yield return Settle(3);
    }

    IEnumerator Check286()
    {
        var plugin = Chainloader.PluginInfos["org.njaecha.plugins.pictureinpicture"].Instance;
        var assembly = plugin.GetType().Assembly;
        var pictureType = assembly.GetType("PictureInPicture.PictureInPicture_Picture", true);
        var camType = assembly.GetType("PictureInPicture.PictureInPicture_Cam", true);
        var cameras = (IList)camType.GetField("cameras", All).GetValue(null);
        var zoo = (GameObject)ReadField(plugin, "pipZoo");
        var studio = Studio.Studio.Instance;
        int count = cameras.Count, windows = zoo.transform.childCount;
        var hook = new Harmony("local.kks.batch13.pip.buttons");
        OCICamera item = null;
        GameObject window = null;
        Component source = null;
        Texture2D blank = null, image = null;
        RenderTexture target = null;
        try
        {
            item = AddObjectCamera.Add();
            item.name = "PIP286-" + item.objectInfo.dicKey;
            source = item.objectItem.GetComponentInChildren(camType, true);
            Require(source != null, "286 native camera hook missing");
            var camera = (Camera)ReadField(source, "cam");
            target = (RenderTexture)ReadField(source, "renderTexture");
            yield return Settle(2);
            int width = (int)ReadField(ReadField(plugin, "pipWidth"), "Value");
            int height = (int)ReadField(ReadField(plugin, "pipHeight"), "Value");
            Check(cameras.Count == count + 1 && cameras.Contains(source) && source.name == "PiP Camera" &&
                ReferenceEquals(ReadField(source, "ociCamera"), item) && !camera.enabled && camera.targetTexture == target &&
                target.width == width && target.height == height, "286 native camera registered, idle", new { item.name, width, height });

            hook.Patch(pictureType.GetMethod("WindowFunction", All), transpiler:
                new HarmonyMethod(typeof(BatchHarness).GetMethod(nameof(Buttons286), All)));
            window = new GameObject("PiP");
            window.transform.SetParent(zoo.transform);
            mediaWindow286 = window.AddComponent(pictureType);
            blank = (Texture2D)ReadField(mediaWindow286, "texture");
            image = new Texture2D(64, 32);
            image.SetPixels(Enumerable.Repeat(Color.cyan, 64 * 32).ToArray());
            image.Apply();
            pictureType.GetMethod("SetTexture", new[] { typeof(Texture2D) }).Invoke(mediaWindow286, new object[] { image });
            pictureType.GetMethod("SetTitle", All).Invoke(mediaWindow286, new object[] { "cyan286" });
            yield return Settle(3);
            var rect = (Rect)ReadField(mediaWindow286, "windowRect");
            Check(ReferenceEquals(ReadField(mediaWindow286, "texture"), image) &&
                (string)ReadField(mediaWindow286, "title") == "cyan286" && Mathf.Abs(rect.height - 20 - rect.width / 2) < 1,
                "286 SetTexture and title, 2:1 image", new { rect.width, rect.height });
            yield return Click286("Source");
            Check((bool)ReadField(mediaWindow286, "selecting"), "286 Source menu opened (synthetic IMGUI)");
            yield return Click286(item.name);
            Check(!(bool)ReadField(mediaWindow286, "selecting") && ReferenceEquals(ReadField(mediaWindow286, "DisplayedPiPCam"), source) &&
                ReferenceEquals(ReadField(mediaWindow286, "texture"), target) && (string)ReadField(mediaWindow286, "title") == item.name &&
                camera.enabled && target.IsCreated(), "286 camera selected and rendering", new { camera.enabled, target.width, target.height });
            yield return Click286("X");
            Check(window == null && ReadField(source, "CamDestroyed") == null && !camera.enabled,
                "286 close unsubscribes and disables preview");
        }
        finally
        {
            requestedButton286 = null;
            mediaWindow286 = null;
            if (window) Destroy(window);
            if (image) Destroy(image);
            if (blank) Destroy(blank);
            if (item != null) studio.treeNodeCtrl.DeleteNode(item.treeNodeObject);
            if (target) Destroy(target);
            hook.UnpatchSelf();
        }
        yield return Settle(3);
        Check(source == null && target == null && cameras.Count == count && zoo.transform.childCount == windows &&
            !studio.dicObjectCtrl.ContainsValue(item), "286 temporary camera and window removed");
    }

    static Color32 Pixel295(RenderTexture target)
    {
        var previous = RenderTexture.active;
        var sample = new Texture2D(1, 1, TextureFormat.RGB24, false);
        try
        {
            RenderTexture.active = target;
            sample.ReadPixels(new Rect(target.width / 2, target.height / 2, 1, 1), 0, 0);
            return sample.GetPixels32()[0];
        }
        finally
        {
            RenderTexture.active = previous;
            Destroy(sample);
        }
    }

    IEnumerator Check295()
    {
        var path = Path.GetFullPath(Path.Combine(output, "..", "media", "blocks295.mp4"));
        if (!File.Exists(path)) path = Path.Combine(output, "media", "blocks295.mp4");
        Check(File.Exists(path) && Sha(path) == "2ec0083d118d6d930548f691da41d7154b4f7bec353211c4260b40f37364a3af",
            "295 RGB fixture, 320x180 24 fps", new { path });
        var studio = Studio.Studio.Instance;
        var plugin = Chainloader.PluginInfos["org.njaecha.plugins.VideoPlate"].Instance;
        var type = plugin.GetType();
        var items = (IDictionary)ReadField(plugin, "playerItems");
        int initialCount = items.Count;
        var saved = new[] { "plateIndex", "lastSelectedPlayer", "lspURL", "lspAlphaURL", "lspItemName",
            "lspVolume", "lspVolumeOld", "lspTime", "lspTimeOld" }.Select(key => type.GetField(key, All))
            .ToDictionary(field => field, field => field.GetValue(null));
        OCIItem item = null;
        Component plate = null, player = null;
        RenderTexture texture = null;
        Mesh originalMesh = null;
        MeshFilter filter = null;
        try
        {
            item = AddObjectItem.Add(1, 1, 1);
            filter = item.objectItem.GetComponentInChildren<MeshFilter>();
            originalMesh = filter.sharedMesh;
            plate = (Component)type.GetMethod("addVideoPlate", All).Invoke(null, new object[] { item });
            player = (Component)ReadField(plate, "player");
            var renderer = (Renderer)ReadField(plate, "renderer");
            Check(items.Count == initialCount + 1 && ReferenceEquals(items[plate], item) && player.gameObject == item.objectItem &&
                (bool)ReadField(plate, "isInit"), "295 addVideoPlate registered temporary item", new { item.objectInfo.dicKey });
            var methods = plate.GetType();
            var toggle = methods.GetMethod("PlayPause", All);
            Func<bool> playing = () => (bool)ReadField(player, "isPlaying");
            Func<long> frame = () => (long)ReadField(player, "frame");
            Func<double> time = () => (double)ReadField(player, "time");
            methods.GetMethod("setVideo", All).Invoke(plate, new object[] { path });
            float deadline = Time.realtimeSinceStartup + 18f;
            while (Time.realtimeSinceStartup < deadline)
            {
                texture = (RenderTexture)ReadField(plate, "rTex");
                if (texture && texture.IsCreated() && (bool)ReadField(player, "isPrepared") &&
                    !(bool)ReadField(plate, "ultimateBodgeBool") && !playing() && frame() == 0 && time() < .04) break;
                yield return null;
            }
            bool prepared = (bool)ReadField(player, "isPrepared");
            Check(prepared && !playing() && frame() >= 0 && texture && texture.IsCreated() &&
                texture.width == 320 && texture.height == 180 && (string)ReadField(plate, "url") == path &&
                ReferenceEquals(ReadField(player, "targetTexture"), texture) && renderer.sharedMaterial.mainTexture == texture &&
                filter.sharedMesh != originalMesh, "295 setVideo prepared, mapped and auto-paused",
                new { prepared, playing = playing(), frame = frame(), time = time() });
            yield return Settle(2);
            var red = Pixel295(texture);
            long startFrame = frame();
            double startTime = time();
            Check(startFrame==0 && startTime < .04 && red.r > 160 && red.g < 100 && red.b < 100, "295 red opening frame", new { red, startFrame, startTime });
            toggle.Invoke(plate, null);
            deadline = Time.realtimeSinceStartup + 21f;
            while (Time.realtimeSinceStartup < deadline && time() < 1.3) yield return null;
            Check(playing() && frame() > startFrame && time() > startTime && time() >= 1.3,
                "295 PlayPause advances", new { frame = frame(), time = time(), isPlaying=playing(), elapsed=Time.realtimeSinceStartup-deadline+21f });
            toggle.Invoke(plate, null);
            yield return Settle(2);
            long pausedFrame = frame();
            double pausedTime = time();
            var green = Pixel295(texture);
            yield return new WaitForSecondsRealtime(.18f);
            Check(!playing() && frame() == pausedFrame && Math.Abs(time() - pausedTime) < .01 &&
                green.g > 160 && green.r < 100 && green.b < 100, "295 pause holds green frame",
                new { green, pausedFrame, pausedTime, frame = frame(), time = time() });
            methods.GetMethod("nextFrame", All).Invoke(plate, null);
            deadline = Time.realtimeSinceStartup + 4f;
            while (Time.realtimeSinceStartup < deadline && (frame() == pausedFrame || time() <= pausedTime)) yield return null;
            yield return Settle(2);
            Check(!playing() && frame() == pausedFrame + 1 && time() > pausedTime,
                "295 nextFrame advances one paused frame", new { pausedFrame, pausedTime, frame = frame(), time = time() });
            methods.GetMethod("Stop", All).Invoke(plate, null);
            deadline = Time.realtimeSinceStartup + 4f;
            while (Time.realtimeSinceStartup < deadline && time() > startTime + .08) yield return null;
            yield return Settle(2);
            var stopped = Pixel295(texture);
            Check(!playing() && Math.Abs(time() - startTime) < .08 && stopped.r > 160 && stopped.g < 100,
                "295 Stop returns to first visible frame", new { stopped, frame = frame(), time = time() });
        }
        finally
        {
            if (player) player.GetType().GetMethod("Stop", Type.EmptyTypes).Invoke(player, null);
            if (plate) texture = (RenderTexture)ReadField(plate, "rTex");
            if (filter && filter.sharedMesh != originalMesh) Destroy(filter.sharedMesh);
            if (item != null) studio.treeNodeCtrl.DeleteNode(item.treeNodeObject);
            if (texture) Destroy(texture);
            foreach (var pair in saved) pair.Key.SetValue(null, pair.Value);
        }
        yield return Settle(3);
        Check(plate == null && player == null && texture == null && items.Count == initialCount &&
            !studio.dicObjectCtrl.ContainsValue(item), "295 temporary plate and player removed");
    }
}
