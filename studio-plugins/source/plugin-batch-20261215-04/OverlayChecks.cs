using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx.Bootstrap;
using UnityEngine;

public sealed partial class BatchHarness
{
    const string Overlay150ManagerSha256 = "2264f21394796169d8ace179164442eb498cb751a339c141b846890ed87e961c";
    const string Overlay150SkinSha256 = "1b662467a4c5c5be062e3c64c56eeb33555b92011a987e2bda0f44e1fcd93bd4";
    const string Overlay150ClothesSha256 = "1b662467a4c5c5be062e3c64c56eeb33555b92011a987e2bda0f44e1fcd93bd4";

    IEnumerator CheckOverlay150()
    {
        Require(actor != null && actor.charInfo != null && actor.treeNodeObject != null &&
            actor.objectInfo.dicKey == tempKey && ReferenceEquals(Studio.Studio.Instance.dicObjectCtrl[tempKey], actor), "150 requires the just-added character");
        var manager = Overlay150Plugin("com.shallty.studiooverlaymanager", Overlay150ManagerSha256);
        var skinInfo = Overlay150Plugin("KSOX", Overlay150SkinSha256);
        var clothesInfo = Overlay150Plugin("KCOX", Overlay150ClothesSha256);
        var managerBehaviour = manager.Instance as MonoBehaviour;
        Require(managerBehaviour != null, "150 manager instance cannot run its import coroutine");

        var skinAssembly = skinInfo.Instance.GetType().Assembly;
        var skinControllerType = skinAssembly.GetType("KoiSkinOverlayX.KoiSkinOverlayController", true);
        var skinType = skinAssembly.GetType("KoiSkinOverlayX.TexType", true);
        var clothesAssembly = clothesInfo.Instance.GetType().Assembly;
        var clothesControllerType = clothesAssembly.GetType("KoiClothesOverlayX.KoiClothesOverlayController", true);
        var clothesDataType = clothesAssembly.GetType("KoiClothesOverlayX.ClothesTexData", true);
        var blendingType = clothesAssembly.GetType("KoiClothesOverlayX.OverlayBlendingMode", true);
        var characterInfo = actor.charInfo;
        var coordinate = characterInfo.fileStatus.coordinateType;
        var skinController = characterInfo.GetComponent(skinControllerType);
        var clothesController = characterInfo.GetComponent(clothesControllerType);
        Require(skinController != null && clothesController != null,
            "150 temporary character needs both KSOX overlay controllers");

        var managerSkinImport = manager.Instance.GetType().GetMethod("ImportSkinOverlayCoroutine",
            BindingFlags.Static | BindingFlags.NonPublic, null,
            new[] { typeof(string), skinControllerType, skinType }, null);
        var managerClothesImport = manager.Instance.GetType().GetMethod("ImportClothesOverlayCoroutine",
            BindingFlags.Static | BindingFlags.NonPublic, null,
            new[] { typeof(string), clothesControllerType, typeof(string) }, null);
        var setSkinTexture = skinControllerType.GetMethod("SetOverlayTex", new[] { typeof(byte[]), skinType });
        var getSkinTexture = skinControllerType.GetProperty("OverlayStorage").PropertyType
            .GetMethod("GetTexture", new[] { skinType });
        var getSkinOverlays = skinControllerType.GetMethod("GetOverlayTextures", All);
        var skinEnabled = skinControllerType.GetProperty("EnableInStudioSkin");
        var clothesEnabled = clothesControllerType.GetProperty("EnableInStudio");
        var getClothesData = clothesControllerType.GetMethod("GetOverlayTex", new[] { typeof(string), typeof(bool) });
        var refreshClothes = clothesControllerType.GetMethod("RefreshTexture", new[] { typeof(string) });
        var currentClothesTextures = clothesControllerType.GetProperty("CurrentOverlayTextures", All);
        var clothesBytes = clothesDataType.GetProperty("TextureBytes");
        var clothesOverride = clothesDataType.GetField("Override");
        var clothesBlending = clothesDataType.GetField("BlendingMode");
        Require(managerSkinImport != null && managerClothesImport != null && setSkinTexture != null &&
            getSkinTexture != null && getSkinOverlays != null && skinEnabled != null && clothesEnabled != null &&
            getClothesData != null && refreshClothes != null && currentClothesTextures != null &&
            clothesBytes != null && clothesOverride != null && clothesBlending != null,
            "150 installed plugin API differs from the reviewed assemblies");

        object skinSlot = Enum.Parse(skinType, "FaceOver");
        Func<Texture2D> readSkinTexture = () => (Texture2D)getSkinTexture.Invoke(
            skinControllerType.GetProperty("OverlayStorage").GetValue(skinController, null), new[] { skinSlot });
        byte[] originalSkin = Overlay150Bytes(
            skinControllerType.GetProperty("OverlayStorage").GetValue(skinController, null), skinSlot);
        bool originalSkinEnabled = (bool)skinEnabled.GetValue(skinController, null);

        var clothesNames = (IEnumerable<string>)clothesAssembly.GetType("KoiClothesOverlayX.KoiClothesOverlayMgr", true)
            .GetField("MainClothesNames", BindingFlags.Static | BindingFlags.Public).GetValue(null);
        var subClothesNames = (IEnumerable<string>)clothesAssembly.GetType("KoiClothesOverlayX.KoiClothesOverlayMgr", true)
            .GetField("SubClothesNames", BindingFlags.Static | BindingFlags.Public).GetValue(null);
        string clothesSlot = clothesNames.Concat(subClothesNames).FirstOrDefault(id =>
        {
            var renderers = clothesControllerType.GetMethod("GetApplicableRenderers", new[] { typeof(string) })
                .Invoke(clothesController, new object[] { id }) as IEnumerable;
            if (renderers == null) return false;
            foreach (var renderer in renderers)
            {
                var liveRenderer = renderer as Renderer;
                if (liveRenderer != null && liveRenderer.sharedMaterial != null &&
                    liveRenderer.sharedMaterial.mainTexture != null) return true;
            }
            return false;
        });
        Require(!string.IsNullOrEmpty(clothesSlot), "150 temporary character has no mapped clothes overlay slot");

        object originalClothesData = getClothesData.Invoke(clothesController, new object[] { clothesSlot, false });
        bool hadClothesData = originalClothesData != null;
        byte[] originalClothes = hadClothesData ? ((byte[])clothesBytes.GetValue(originalClothesData, null))?.ToArray() : null;
        bool originalOverride = hadClothesData && (bool)clothesOverride.GetValue(originalClothesData);
        object originalBlending = hadClothesData ? clothesBlending.GetValue(originalClothesData) :
            Enum.Parse(blendingType, "LinearAlpha");
        bool originalClothesEnabled = (bool)clothesEnabled.GetValue(clothesController, null);
        var clothesTextureBefore = Overlay150CaptureClothesTexture(clothesController, clothesControllerType, clothesSlot);

        int skinTextureCount = ((IDictionary)Overlay150CurrentSkinLookup(
            skinControllerType.GetProperty("OverlayStorage").GetValue(skinController, null))).Count;
        string fixturePath = Path.GetFullPath(Path.Combine(output,
            "overlay150-" + Guid.NewGuid().ToString("N") + ".png"));
        var expectedPixels = Overlay150Pixels();
        bool fixtureRestored = false;
        try
        {
            Overlay150WriteFixture(fixturePath, expectedPixels);
            var fixtureSha256 = Sha(fixturePath);

            var skinImportIterator = managerSkinImport.Invoke(null, new[] { (object)fixturePath, skinController, skinSlot }) as IEnumerator;
            Require(skinImportIterator != null, "150 manager skin import did not return its native iterator");
            var skinImportRun = managerBehaviour.StartCoroutine(skinImportIterator);
            Require(skinImportRun != null, "150 manager skin import coroutine did not start");
            yield return skinImportRun;
            yield return Settle(3);

            byte[] importedSkin = Overlay150Bytes(
                skinControllerType.GetProperty("OverlayStorage").GetValue(skinController, null), skinSlot);
            int skinMatchingPixels = importedSkin == null ? 0 : Overlay150MatchingPixels(importedSkin, expectedPixels);
            int skinTextureCountAfterImport = ((IDictionary)Overlay150CurrentSkinLookup(
                skinControllerType.GetProperty("OverlayStorage").GetValue(skinController, null))).Count;
            Check(importedSkin != null && skinMatchingPixels == expectedPixels.Length &&
                (originalSkin == null || !originalSkin.SequenceEqual(importedSkin)) &&
                skinTextureCountAfterImport == skinTextureCount + (originalSkin == null ? 1 : 0),
                "150 manager skin import stores transparent RGBA pixels in FaceOver",
                new { fixtureSha256, matchingPixels = skinMatchingPixels, expectedPixels = expectedPixels.Length,
                    transparentPixels = expectedPixels.Count(pixel => pixel.a == 0),
                    translucentPixels = expectedPixels.Count(pixel => pixel.a > 0 && pixel.a < 255) });

            skinEnabled.SetValue(skinController, false, null);
            yield return Settle(3);
            bool hiddenSkinOverlay = !Overlay150ContainsTexture(getSkinOverlays.Invoke(skinController, new[] { skinSlot }), readSkinTexture());
            Check(hiddenSkinOverlay && !(bool)skinEnabled.GetValue(skinController, null),
                "150 KSOX Studio skin toggle hides FaceOver from the apply path");
            skinEnabled.SetValue(skinController, true, null);
            yield return Settle(3);
            bool visibleSkinOverlay = Overlay150ContainsTexture(getSkinOverlays.Invoke(skinController, new[] { skinSlot }), readSkinTexture());
            Check(visibleSkinOverlay && (bool)skinEnabled.GetValue(skinController, null),
                "150 KSOX Studio skin toggle restores FaceOver to the apply path");

            var clothesImportIterator = managerClothesImport.Invoke(null,
                new object[] { fixturePath, clothesController, clothesSlot }) as IEnumerator;
            Require(clothesImportIterator != null, "150 manager clothes import did not return its native iterator");
            var clothesImportRun = managerBehaviour.StartCoroutine(clothesImportIterator);
            Require(clothesImportRun != null, "150 manager clothes import coroutine did not start");
            yield return clothesImportRun;
            yield return Settle(3);

            object importedClothesData = getClothesData.Invoke(clothesController, new object[] { clothesSlot, false });
            Require(importedClothesData != null, "150 clothes import did not create a slot record");
            var importedClothes = (byte[])clothesBytes.GetValue(importedClothesData, null);
            int clothesMatchingPixels = importedClothes == null ? 0 : Overlay150MatchingPixels(importedClothes, expectedPixels);
            Check(clothesMatchingPixels == expectedPixels.Length,
                "150 manager clothes import stores transparent RGBA pixels in the selected clothes slot",
                new { clothesSlot, matchingPixels = clothesMatchingPixels, expectedPixels = expectedPixels.Length });

            var clothesTextureAfterImport = Overlay150CaptureClothesTexture(clothesController, clothesControllerType, clothesSlot);
            int importDifference = Overlay150DifferentPixels(clothesTextureBefore, clothesTextureAfterImport);
            Check(importDifference > 0,
                "150 clothes import changes the live clothing texture",
                new { changedPixels = importDifference });

            bool importedOverride = (bool)clothesOverride.GetValue(importedClothesData);
            clothesOverride.SetValue(importedClothesData, !importedOverride);
            refreshClothes.Invoke(clothesController, new object[] { clothesSlot });
            yield return Settle(4);
            var parameterTexture = Overlay150CaptureClothesTexture(clothesController, clothesControllerType, clothesSlot);
            int parameterDifference = Overlay150DifferentPixels(clothesTextureAfterImport, parameterTexture);
            Check((bool)clothesOverride.GetValue(importedClothesData) == !importedOverride && parameterDifference > 0,
                "150 Hide base texture control changes the live clothing texture",
                new { clothesSlot, previousHideBase = importedOverride, currentHideBase = !importedOverride,
                    changedPixels = parameterDifference });
            clothesOverride.SetValue(importedClothesData, importedOverride);
            refreshClothes.Invoke(clothesController, new object[] { clothesSlot });
            yield return Settle(4);

            clothesEnabled.SetValue(clothesController, false, null);
            refreshClothes.Invoke(clothesController, new object[] { clothesSlot });
            yield return Settle(4);
            int disabledDifference = Overlay150DifferentPixels(clothesTextureAfterImport,
                Overlay150CaptureClothesTexture(clothesController, clothesControllerType, clothesSlot));
            Check(!(bool)clothesEnabled.GetValue(clothesController, null) && disabledDifference > 0,
                "150 clothes Studio toggle suppresses the live overlay",
                new { clothesSlot, changedPixels = disabledDifference });
            clothesEnabled.SetValue(clothesController, true, null);
            refreshClothes.Invoke(clothesController, new object[] { clothesSlot });
            yield return Settle(4);
            int enabledDifference = Overlay150DifferentPixels(clothesTextureAfterImport,
                Overlay150CaptureClothesTexture(clothesController, clothesControllerType, clothesSlot));
            Check((bool)clothesEnabled.GetValue(clothesController, null) && enabledDifference == 0,
                "150 restoring the clothes Studio toggle reapplies the imported overlay",
                new { clothesSlot, changedPixels = enabledDifference });
        }
        finally
        {
            try
            {
                if (characterInfo.fileStatus.coordinateType == coordinate)
                    setSkinTexture.Invoke(skinController, new object[] { originalSkin, skinSlot });
                else
                    throw new InvalidOperationException("150 character coordinate changed before skin restore");
            }
            finally
            {
                try
                {
                    if (characterInfo.fileStatus.coordinateType == coordinate)
                    {
                        skinEnabled.SetValue(skinController, originalSkinEnabled, null);
                        clothesEnabled.SetValue(clothesController, originalClothesEnabled, null);
                        Overlay150RestoreClothes(clothesController, clothesControllerType, clothesSlot,
                            hadClothesData, originalClothes, originalOverride, originalBlending,
                            clothesBytes, clothesOverride, clothesBlending, currentClothesTextures, refreshClothes);
                    }
                    else
                        throw new InvalidOperationException("150 character coordinate changed before clothes restore");
                }
                finally
                {
                    skinEnabled.SetValue(skinController, originalSkinEnabled, null);
                    clothesEnabled.SetValue(clothesController, originalClothesEnabled, null);
                    report["overlayInputFile"] = Path.GetFileName(fixturePath);
                }
            }
        }

        yield return Settle(4);
        var restoredSkin = Overlay150Bytes(skinControllerType.GetProperty("OverlayStorage").GetValue(skinController, null), skinSlot);
        var restoredClothesData = getClothesData.Invoke(clothesController, new object[] { clothesSlot, false });
        var restoredClothes = restoredClothesData == null ? null : (byte[])clothesBytes.GetValue(restoredClothesData, null);
        bool skinMatches = originalSkin == null ? restoredSkin == null : restoredSkin != null && originalSkin.SequenceEqual(restoredSkin);
        bool clothesMatches = originalClothes == null ? restoredClothes == null :
            restoredClothes != null && originalClothes.SequenceEqual(restoredClothes);
        bool clothesParametersMatch = !hadClothesData || (bool)clothesOverride.GetValue(restoredClothesData) == originalOverride &&
            Equals(clothesBlending.GetValue(restoredClothesData), originalBlending);
        bool flagsMatch = (bool)skinEnabled.GetValue(skinController, null) == originalSkinEnabled &&
            (bool)clothesEnabled.GetValue(clothesController, null) == originalClothesEnabled;
        fixtureRestored = skinMatches && clothesMatches && clothesParametersMatch && flagsMatch;
        Check(fixtureRestored && characterInfo.fileStatus.coordinateType == coordinate,
            "150 original skin and clothes bytes, parameters, toggles and coordinate restored",
            new { skinMatches, clothesMatches, clothesParametersMatch, flagsMatch, coordinate = coordinate.ToString() });
        report["overlay150Scope"] = "Studio Overlay Manager 1.0 skin and clothes import coroutines, transparent PNG readback, skin/clothes Studio toggles, Hide base tex live effect and byte-for-byte temporary actor restore.";
    }

    BepInEx.PluginInfo Overlay150Plugin(string guid, string expected)
    {
        Require(Chainloader.PluginInfos.TryGetValue(guid, out var info) && info.Instance != null && info.Instance.enabled,
            "150 missing or inactive plugin " + guid);
        string sha256 = Sha(info.Instance.GetType().Assembly.Location);
        Check(sha256 == expected, "150 loaded assembly identity " + guid,
            new { guid, version = info.Metadata.Version.ToString(), sha256 });
        Require(sha256 == expected, "150 loaded assembly hash mismatch " + guid);
        return info;
    }

    static IDictionary Overlay150CurrentSkinLookup(object storage)
    {
        return (IDictionary)storage.GetType().GetMethod("GetCurrentOverlayTextures", All).Invoke(storage, null);
    }

    static byte[] Overlay150Bytes(object storage, object slot)
    {
        var lookup = Overlay150CurrentSkinLookup(storage);
        if (!lookup.Contains(slot)) return null;
        var textures = storage.GetType().GetField("_textureStorage", All).GetValue(storage);
        var holders = (IDictionary)textures.GetType().GetField("_data", All).GetValue(textures);
        var holder = holders[lookup[slot]];
        return ((byte[])holder.GetType().GetProperty("Data").GetValue(holder, null)).ToArray();
    }

    static bool Overlay150ContainsTexture(object overlaySequence, Texture2D texture)
    {
        foreach (var candidate in (IEnumerable)overlaySequence)
            if (ReferenceEquals(candidate, texture)) return true;
        return false;
    }

    static Color32[] Overlay150Pixels()
    {
        var colors = new[]
        {
            new Color32(255, 24, 32, 255), new Color32(20, 240, 40, 128),
            new Color32(16, 40, 255, 0), new Color32(245, 220, 12, 255)
        };
        var pixels = new Color32[64 * 64];
        for (int y = 0; y < 64; y++)
            for (int x = 0; x < 64; x++)
                pixels[y * 64 + x] = colors[(y / 32) * 2 + x / 32];
        return pixels;
    }

    static void Overlay150WriteFixture(string path, Color32[] pixels)
    {
        var texture = new Texture2D(64, 64, TextureFormat.RGBA32, false);
        try
        {
            texture.SetPixels32(pixels);
            texture.Apply(false, false);
            byte[] png = texture.EncodeToPNG();
            using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write))
                file.Write(png, 0, png.Length);
        }
        finally { Destroy(texture); }
    }

    static int Overlay150MatchingPixels(byte[] data, Color32[] expected)
    {
        if (data == null) return 0;
        var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        try
        {
            if (!texture.LoadImage(data) || texture.width != 64 || texture.height != 64) return 0;
            return texture.GetPixels32().Where((pixel, index) => pixel.Equals(expected[index])).Count();
        }
        finally { Destroy(texture); }
    }

    Color32[] Overlay150CaptureClothesTexture(object controller, Type controllerType, string clothesSlot)
    {
        var renderers = controllerType.GetMethod("GetApplicableRenderers", new[] { typeof(string) })
            .Invoke(controller, new object[] { clothesSlot }) as IEnumerable;
        Renderer selectedRenderer = null;
        foreach (var renderer in renderers)
        {
            var candidate = renderer as Renderer;
            if (candidate != null && candidate.sharedMaterial != null && candidate.sharedMaterial.mainTexture != null)
            {
                selectedRenderer = candidate;
                break;
            }
        }
        Require(selectedRenderer != null, "150 clothes renderer was removed from the selected slot");
        var source = selectedRenderer.material.mainTexture;
        Require(source != null, "150 clothes renderer has no live material texture");
        int width = Math.Max(1, Math.Min(source.width, 128));
        int height = Math.Max(1, Math.Min(source.height, 128));
        var target = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32,
            RenderTextureReadWrite.Default);
        Texture2D snapshot = null;
        var previous = RenderTexture.active;
        try
        {
            snapshot = new Texture2D(width, height, TextureFormat.RGBA32, false);
            Graphics.Blit(source, target);
            RenderTexture.active = target;
            snapshot.ReadPixels(new Rect(0, 0, width, height), 0, 0, false);
            snapshot.Apply(false, false);
            return snapshot.GetPixels32();
        }
        finally
        {
            RenderTexture.active = previous;
            if (snapshot != null) Destroy(snapshot);
            RenderTexture.ReleaseTemporary(target);
        }
    }

    int Overlay150DifferentPixels(Color32[] left, Color32[] right)
    {
        Require(left != null && right != null && left.Length == right.Length,
            "150 clothing readback dimensions differ");
        int changed = 0;
        for (int i = 0; i < left.Length; i++)
            if (Math.Abs(left[i].r - right[i].r) > 4 || Math.Abs(left[i].g - right[i].g) > 4 ||
                Math.Abs(left[i].b - right[i].b) > 4 || Math.Abs(left[i].a - right[i].a) > 4) changed++;
        return changed;
    }

    void Overlay150RestoreClothes(object controller, Type controllerType, string clothesSlot,
        bool hadOriginalData, byte[] originalBytes, bool originalOverride,
        object originalBlending, PropertyInfo bytesProperty, FieldInfo overrideField,
        FieldInfo blendingField, PropertyInfo currentTextures, MethodInfo refresh)
    {
        var current = controllerType.GetMethod("GetOverlayTex", new[] { typeof(string), typeof(bool) })
            .Invoke(controller, new object[] { clothesSlot, true });
        bytesProperty.SetValue(current, originalBytes, null);
        overrideField.SetValue(current, hadOriginalData ? originalOverride : false);
        blendingField.SetValue(current, hadOriginalData ? originalBlending : Enum.Parse(blendingField.FieldType, "LinearAlpha"));
        refresh.Invoke(controller, new object[] { clothesSlot });
        if (!hadOriginalData)
        {
            var dictionary = (IDictionary)currentTextures.GetValue(controller, null);
            dictionary.Remove(clothesSlot);
        }
    }
}
