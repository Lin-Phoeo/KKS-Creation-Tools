using System;
using System.Collections;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using BepInEx.Bootstrap;
using UnityEngine;

public static class ImageChecks
{
    // Historical direction-alpha.png and its Unity 2019.4.9f1 export, verified against 6144 linear RGBA HALF samples.
    const string Fixture = @"iVBORw0KGgoAAAANSUhEUgAAADAAAAAgCAYAAABU1PscAAABZElEQVR4nGNkYGBgUJQ4xsrM8I+N
meEfNppiud7pLWyVmRVkmRXNdJiVgYEBhNmw0UwgD4CZtMQMDAzt0zvI1osP0M0DINAysWtoewAE
Grt7hrYHQKCutW9oewAEqusnUMUDLGCSCIW0ABWVkxi6e3PwqlmhZM3AzPAPJx6wGICB0uIpFJk9
4B4AgaLcaUPbAyCQnz6DLLPx5oED0UkM9AQ5ibMYpi9NIUkP/hgYAJAZPYd6MTAQYPrGFAZmtn9E
qx9UHpiyPY0kxxP0gMPeeXjLYGJxr3MLQYdM3JtBsuMJeoBeoO9wFlmOHxQe6D6ZQ7bjB9wDHefz
KHL8gHqg9WoBxY4fMA803S6iiuMHxAP1D0uo5ni6e6DmeRlVHU9XD1S+raC64+nmgbLPVTRx/KCo
B3CBRqPbDCR7QGK65ntsin5lnjZiGKSAhagYGIQxBAOjHhhowAImR5PQwAEWMDmEYwAAEbWLNXIS
3fgAAAAASUVORK5CYII=";
    const string ExpectedExr = "3E4B9215318E929ED985A4319AA962D5D7BC7009D5CEF87FB050EA7A6E070781";
    const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;

    public static IEnumerator Run(string output, Action<bool, string, object> check)
    {
        string stem = "fyuv-" + Guid.NewGuid().ToString("N");
        foreach (bool png in new[] { true, false })
        {
            string name = png ? "fyuv-straight-alpha-png" : "aemeath-exr";
            object result;
            try
            {
                Directory.CreateDirectory(output);
                string path = Path.Combine(output, stem + (png ? ".png" : ".exr"));
                var fyuv = Chainloader.PluginInfos["com.fox.fuckyouruvs"].Instance.GetType().Assembly;
                byte[] input = Convert.FromBase64String(Fixture);
                result = png ? CheckPng(fyuv, input, path) : CheckExr(fyuv, input, path);
            }
            catch (Exception ex)
            {
                check(false, name, ex.GetBaseException().ToString());
                continue;
            }
            check(true, name, result);
        }
        yield break;
    }

    static object CheckPng(Assembly fyuv, byte[] input, string path)
    {
        var type = fyuv.GetType("KoikatsuUVEditor.Runtime.ImageDocument", true);
        var texture = new Texture2D(48, 32, TextureFormat.RGBA32, false);
        Texture2D composite = null;
        try
        {
            texture.SetPixels32(new Color32[48 * 32]);
            texture.Apply(false, false);
            using (var doc = (IDisposable)type.GetMethod("Create").Invoke(null, new object[] { texture, null }))
            {
                bool imported = (bool)type.GetMethod("ImportLayer").Invoke(doc, new object[] { input, "direction-alpha" });
                var layers = (IList)type.GetProperty("Layers").GetValue(doc);
                var gpu = type.GetField("_gpu", PrivateInstance).GetValue(doc);
                if (!imported || layers.Count != 2 || gpu == null || !(bool)gpu.GetType().GetProperty("IsValid").GetValue(gpu))
                    throw new InvalidOperationException("FYUV two-layer GPU composite unavailable");
                composite = (Texture2D)type.GetMethod("CreateCompositeCopy").Invoke(doc, null);
                File.WriteAllBytes(path, ImageConversion.EncodeToPNG(composite));
            }

            var expected = Decode(texture, input);
            var actual = Decode(texture, File.ReadAllBytes(path));
            int partial = 0;
            for (int i = 0; i < expected.Length; i++)
            {
                Color32 e = expected[i], a = actual[i];
                if (e.a > 0 && e.a < 255) partial++;
                if (e.r != a.r || e.g != a.g || e.b != a.b || e.a != a.a)
                    throw new InvalidDataException($"{path} x={i % 48} yTop={31 - i / 48}: expected {e}, got {a}");
            }
            if (partial != 1430)
                throw new InvalidDataException($"Expected 1430 semi-transparent pixels, decoded {partial}");
            return new { path, pixels = actual.Length, semiTransparent = partial };
        }
        finally
        {
            if (composite) UnityEngine.Object.Destroy(composite);
            UnityEngine.Object.Destroy(texture);
        }
    }

    static Color32[] Decode(Texture2D texture, byte[] bytes)
    {
        if (!ImageConversion.LoadImage(texture, bytes, false) || texture.width != 48 || texture.height != 32)
            throw new InvalidDataException("Expected a 48x32 PNG");
        return texture.GetPixels32();
    }

    static object CheckExr(Assembly fyuv, byte[] input, string path)
    {
        var editor = fyuv.GetType("Fuck_Your_UVs.UI.UVEditorWindow", true);
        var ae = editor.GetField("_editorTabs", PrivateInstance).FieldType.Assembly;
        var factory = ae.GetType("TexFac.Buffered.TextureFactory", true);
        var format = ae.GetType("TexFac.ImageType", true);
        var image = factory.GetMethod("Load", new[] { typeof(byte[]) }).Invoke(null, new object[] { input });
        var save = image.GetType().GetMethod("Save", new[] { typeof(string), format });
        save.Invoke(image, new[] { path, Enum.Parse(format, "Exr") });
        using (var sha = SHA256.Create())
        using (var file = File.OpenRead(path))
        {
            string digest = BitConverter.ToString(sha.ComputeHash(file)).Replace("-", "");
            if (digest != ExpectedExr)
                throw new InvalidDataException($"{path} differs from verified 48x32 RGBA HALF EXR: {digest}");
            return new { path, sha256 = digest, halfSamples = 6144 };
        }
    }
}
