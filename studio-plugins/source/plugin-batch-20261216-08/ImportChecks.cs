using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using Studio;
using UnityEngine;
using StudioApp = Studio.Studio;

public sealed partial class BatchHarness
{
    const string ImportObjText = "# Self-authored tetrahedron. No external assets.\n" +
        "mtllib __MODEL__.mtl\no __MODEL__\nusemtl __MODEL__\n" +
        "v 0 0 0\nv 2 0 0\nv 0 3 0\nv 0 0 5\n" +
        "vn 0 0 -1\nvn 0 -1 0\nvn -1 0 0\nvn 15 10 6\n" +
        "f 1//1 3//1 2//1\nf 1//2 2//2 4//2\n" +
        "f 1//3 4//3 3//3\nf 2//4 3//4 4//4\n";
    const string ImportMtlText = "# Self-authored untextured material.\nnewmtl __MODEL__\nKd 1 1 1\n";
    const string ImportStlText = "solid __MODEL__\n" +
        "facet normal 0 0 -1\nouter loop\nvertex 0 0 0\nvertex 0 3 0\nvertex 2 0 0\nendloop\nendfacet\n" +
        "facet normal 0 -1 0\nouter loop\nvertex 0 0 0\nvertex 2 0 0\nvertex 0 0 5\nendloop\nendfacet\n" +
        "facet normal -1 0 0\nouter loop\nvertex 0 0 0\nvertex 0 0 5\nvertex 0 3 0\nendloop\nendfacet\n" +
        "facet normal 15 10 6\nouter loop\nvertex 2 0 0\nvertex 0 3 0\nvertex 0 0 5\nendloop\nendfacet\n" +
        "endsolid __MODEL__\n";

    IEnumerator CheckOneImport(bool assetImport, Dictionary<string, object> results)
    {
        string number = assetImport ? "116" : "136";
        string guid = assetImport ? "org.njaecha.plugins.assetimport" : "org.njaecha.plugins.objimport";
        string expectedVersion = assetImport ? "4.0.2" : "3.0.1";
        string expectedSha = assetImport
            ? "2a8ecb9df5a919c68c91322d01f4979d3dec08ada30deaf3e940312aeaeea441"
            : "daa3d45740f69d7d4d69be6914f89104e6db1c460fc9cb66957944658840dd20";
        var result = new Dictionary<string, object> { ["status"] = "failed", ["runtimeVerified"] = false };
        results[number] = result;
        PluginInfo info;
        Require(Chainloader.PluginInfos.TryGetValue(guid, out info) && info.Instance != null && info.Instance.isActiveAndEnabled,
            number + " installed plugin must already be loaded and enabled");
        string path = info.Instance.GetType().Assembly.Location;
        string sha256 = Sha(path);
        result["identity"] = new { number, guid, version = info.Metadata.Version.ToString(), path, sha256 };
        Check(info.Metadata.Version.ToString() == expectedVersion && sha256 == expectedSha,
            number + " matches the inspected installed DLL", result["identity"]);

        var run = new ImportCheckRun(number, info.Instance, itemA, itemB, result);
        int runtimeErrorCount;
        lock (runtimeErrors) runtimeErrorCount = runtimeErrors.Count;
        try
        {
            yield return Guard(ImportCheckObj(run));
        }
        finally { ImportCheckCleanup(run); }

        yield return Settle(3);
        bool destroyed = run.Roots.All(root => root == null) && run.Meshes.All(mesh => mesh == null) &&
            run.Materials.All(material => material == null);
        result["cleanupAfterFrames"] = new { destroyed, frames = 3, sceneObjects = StudioApp.Instance.dicObjectCtrl.Count };
        Check(run.CleanupRestored && destroyed && ImportCheckSceneUnchanged(run),
            number + " native deletion and deferred Unity destruction return to baseline", result["cleanupAfterFrames"]);
        int runtimeErrorsAfter;
        lock (runtimeErrors) runtimeErrorsAfter = runtimeErrors.Count;
        result["runtimeErrorCount"] = runtimeErrorsAfter - runtimeErrorCount;
        Check(runtimeErrorsAfter == runtimeErrorCount, number + " import and cleanup log no new runtime errors");
        if (run.Verified) result["status"] = "pass";
    }

    IEnumerator ImportCheckObj(ImportCheckRun run)
    {
        Type type = run.Plugin.GetType();
        Require(!(bool)type.GetField("uiActive", All).GetValue(run.Plugin) &&
            !(bool)type.GetField("drawDebug", All).GetValue(run.Plugin), "136 an ObjImport window or debug overlay is already active");
        run.SaveFields(type, run.Plugin, "path", "scaleSelection", "flipX", "flipY", "flipZ", "multiObjectMode",
            "importer", "importerAdvanced", "materialImporter");
        var registry = (IDictionary)type.GetField("sceneRemeshedObjects", All).GetValue(null);
        run.SaveMap(registry, true);
        run.SaveMap((IDictionary)type.GetField("meshNameToMeshMaterial", All).GetValue(null), false);
        Type parserType = type.Assembly.GetType("ObjImport.ObjImporter", true);
        run.SaveFields(parserType, null, "usedUpVerts", "usedUpNorms", "usedUpUVs");
        object materialImporter = type.GetField("materialImporter", All).GetValue(null);
        Require(materialImporter != null, "136 plugin material importer has not initialized");
        run.SaveFields(materialImporter.GetType(), materialImporter, "meshMaterialMap");
        FieldInfo materialMapField = materialImporter.GetType().GetField("meshMaterialMap", All);
        materialMapField.SetValue(materialImporter, Activator.CreateInstance(materialMapField.FieldType));
        string fixture = ImportCheckWriteFixture(run, ".obj");
        float[] scales = (float[])type.GetField("scales", All).GetValue(run.Plugin);
        int unitScale = Array.IndexOf(scales, 1f);
        Require(unitScale >= 0, "136 no unit-scale entry in inspected plugin");
        type.GetField("path", All).SetValue(run.Plugin, fixture);
        type.GetField("scaleSelection", All).SetValue(run.Plugin, unitScale);
        type.GetField("flipX", All).SetValue(run.Plugin, false);
        type.GetField("flipY", All).SetValue(run.Plugin, false);
        type.GetField("flipZ", All).SetValue(run.Plugin, false);
        parserType.GetField("usedUpVerts", All).SetValue(null, 0);
        parserType.GetField("usedUpNorms", All).SetValue(null, 0);
        parserType.GetField("usedUpUVs", All).SetValue(null, 0);
        type.GetField("multiObjectMode", All).SetValue(run.Plugin, false);
        StudioApp.Instance.treeNodeCtrl.SelectSingle(null);
        Check(StudioApp.Instance.treeNodeCtrl.selectNodes.Length == 0, "136 clear selection before the real LoadMesh entry");
        try { type.GetMethod("LoadMesh", All).Invoke(run.Plugin, null); }
        finally { run.CaptureAdded(); }
        Require(run.Added.Count == 1 && run.Added[0].Value is OCIItem, "136 expected one newly imported scene item");
        run.Imported = (OCIItem)run.Added[0].Value;
        Require(registry.Contains(run.Imported), "136 plugin sceneRemeshedObjects is missing the imported item");
        foreach (Mesh mesh in (IEnumerable)registry[run.Imported]) run.Meshes.Add(mesh);
        run.Result["entry"] = "ObjImport.path = single-object OBJ; unit scale; no mirrors; Multi-Object Mode off; LoadMesh() with no selection";
        yield return Settle(3);
        ImportCheckGeometry(run, false);
    }

    string ImportCheckWriteFixture(ImportCheckRun run, string extension)
    {
        string stem = "batch_import_" + run.Number + "_" + Guid.NewGuid().ToString("N");
        string directory = Path.Combine(output, "import-fixtures", stem);
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, stem + extension);
        string text = extension == ".stl" ? ImportStlText : ImportObjText;
        File.WriteAllText(path, text.Replace("__MODEL__", stem), new UTF8Encoding(false));
        string materialPath = null;
        if (extension == ".obj")
        {
            materialPath = Path.Combine(directory, stem + ".mtl");
            File.WriteAllText(materialPath, ImportMtlText.Replace("__MODEL__", stem), new UTF8Encoding(false));
        }
        run.Fixture = path;
        run.FixtureSha = Sha(path);
        run.Result["fixture"] = new { path, sha256 = Sha(path), materialPath,
            materialSha256 = materialPath == null ? null : Sha(materialPath), sourceVertices = 4, faces = 4,
            authoredLocally = true, externalTextures = false };
        return path;
    }

    void ImportCheckGeometry(ImportCheckRun run, bool leftHanded)
    {
        var studio = StudioApp.Instance;
        Check(run.Added.Count == 1 && ReferenceEquals(run.Added[0].Value, run.Imported) &&
            studio.dicObjectCtrl.Count == run.Objects.Count + 1 &&
            run.Objects.All(pair => studio.dicObjectCtrl.ContainsKey(pair.Key) && ReferenceEquals(studio.dicObjectCtrl[pair.Key], pair.Value)),
            run.Number + " real plugin import adds exactly one object and preserves existing objects");
        Require(run.Imported != null && run.Imported.objectItem.activeInHierarchy, run.Number + " imported item is inactive");
        var filters = run.Imported.objectItem.GetComponentsInChildren<MeshFilter>(true);
        Require(filters.Length == 1 && filters[0].sharedMesh != null, run.Number + " expected one real imported mesh");
        Mesh mesh = filters[0].sharedMesh;
        run.Meshes.Add(mesh);
        var renderer = filters[0].GetComponent<MeshRenderer>();
        Require(renderer != null, run.Number + " imported mesh has no MeshRenderer");
        Vector3[] vertices = mesh.vertices;
        int[] triangles = mesh.triangles;
        var expected = new[] { new Vector3(0f, 0f, 0f), new Vector3(2f, 0f, 0f), new Vector3(0f, 3f, 0f),
            new Vector3(0f, 0f, leftHanded ? -5f : 5f) };
        bool positions = vertices.Length >= 4 && vertices.Length <= 12 &&
            vertices.All(vertex => expected.Any(point => (vertex - point).sqrMagnitude < .000001f)) &&
            expected.All(point => vertices.Any(vertex => (vertex - point).sqrMagnitude < .000001f));
        bool validTriangles = triangles.Length == 12 && triangles.All(index => index >= 0 && index < vertices.Length);
        var actualFaces = new HashSet<string>();
        if (positions && validTriangles)
        {
            for (int i = 0; i < triangles.Length; i += 3)
            {
                Vector3 a = vertices[triangles[i]], b = vertices[triangles[i + 1]], c = vertices[triangles[i + 2]];
                validTriangles &= Vector3.Cross(b - a, c - a).sqrMagnitude > .000001f;
                actualFaces.Add(string.Join(",", new[] { a, b, c }.Select(vertex =>
                    Array.FindIndex(expected, point => (vertex - point).sqrMagnitude < .000001f)).OrderBy(index => index)));
            }
        }
        bool tetrahedron = actualFaces.SetEquals(new[] { "0,1,2", "0,1,3", "0,2,3", "1,2,3" });
        bool renderable = renderer.enabled && renderer.gameObject.activeInHierarchy &&
            renderer.sharedMaterials.Length > 0 && renderer.sharedMaterials.All(material => material != null && material.shader != null) &&
            run.Imported.arrayRender != null && run.Imported.arrayRender.Contains(renderer);
        run.Result["geometry"] = new { vertices = vertices.Select(vertex => new[] { vertex.x, vertex.y, vertex.z }).ToArray(),
            triangles, meshInstanceId = mesh.GetInstanceID(), rendererInstanceId = renderer.GetInstanceID(),
            sceneObjectsBefore = run.Objects.Count, sceneObjectsAfter = studio.dicObjectCtrl.Count,
            treeNodesBefore = run.Nodes.Count, treeNodesAfter = studio.dicInfo.Count, leftHanded, positions, validTriangles, tetrahedron, renderable };
        Check(positions && validTriangles && tetrahedron && renderable, run.Number + " renderer uses the tetrahedron read from disk", run.Result["geometry"]);
        Check(run.Imported.treeNodeObject.textName == Path.GetFileName(run.Fixture) &&
            studio.dicInfo.Count == run.Nodes.Count + 1 && ImportCheckProtectedItems(run),
            run.Number + " source filename and scene tree agree; itemA/itemB meshes and renderers are preserved");
        run.Verified = true;
        run.Result["runtimeVerified"] = true;
    }

    void ImportCheckCleanup(ImportCheckRun run)
    {
        var cleanupErrors = new List<string>();
        var studio = StudioApp.Instance;
        foreach (var pair in run.Added)
        {
            var item = pair.Value as OCIItem;
            if (item != null && item.objectItem != null)
            {
                run.Roots.Add(item.objectItem);
                foreach (var filter in item.objectItem.GetComponentsInChildren<MeshFilter>(true))
                    if (filter.sharedMesh != null && !run.MeshIdsBefore.Contains(filter.sharedMesh.GetInstanceID()))
                        run.Meshes.Add(filter.sharedMesh);
                foreach (var renderer in item.objectItem.GetComponentsInChildren<Renderer>(true))
                    foreach (var material in renderer.sharedMaterials)
                        if (material != null && !run.MaterialIdsBefore.Contains(material.GetInstanceID())) run.Materials.Add(material);
            }
            try
            {
                ObjectCtrlInfo current;
                if (studio.dicObjectCtrl.TryGetValue(pair.Key, out current) && ReferenceEquals(current, pair.Value))
                    studio.treeNodeCtrl.DeleteNode(current.treeNodeObject);
            }
            catch (Exception ex) { cleanupErrors.Add("native DeleteNode: " + ex); }
        }
        bool nativeRegistryRestored = run.Maps.Where(map => map.NativeRegistry).All(map => map.Matches());
        foreach (var map in run.Maps)
            try { map.Restore(); } catch (Exception ex) { cleanupErrors.Add("plugin cache restore: " + ex); }
        foreach (var field in run.Fields)
            try { field.Field.SetValue(field.Owner, field.Value); } catch (Exception ex) { cleanupErrors.Add("plugin field restore: " + ex); }
        try
        {
            studio.treeNodeCtrl.SelectSingle(null);
            studio.treeNodeCtrl.selectNodes = run.Selection;
        }
        catch (Exception ex) { cleanupErrors.Add("selection restore: " + ex); }
        foreach (var root in run.Roots.Where(root => root != null &&
            !run.Roots.Any(parent => parent != null && parent != root && root.transform.IsChildOf(parent.transform))).Distinct())
            Destroy(root);
        foreach (var mesh in run.Meshes.Where(mesh => mesh != null)) Destroy(mesh);
        foreach (var material in run.Materials.Where(material => material != null)) Destroy(material);
        bool fixtureRetained = string.IsNullOrEmpty(run.Fixture) ||
            File.Exists(run.Fixture) && Sha(run.Fixture) == run.FixtureSha;
        run.CleanupRestored = cleanupErrors.Count == 0 && nativeRegistryRestored && ImportCheckSceneUnchanged(run) &&
            fixtureRetained && run.Fields.All(field => Equals(field.Field.GetValue(field.Owner), field.Value)) && run.Maps.All(map => map.Matches());
        run.Result["cleanup"] = new { restored = run.CleanupRestored, nativeRegistryRestored,
            fixtureRetained, errors = cleanupErrors.ToArray(), sceneObjects = studio.dicObjectCtrl.Count, destructionPendingFrames = true };
        if (!run.CleanupRestored) run.Result["status"] = "cleanup_failed";
        Check(run.CleanupRestored, run.Number + " original scene, selection, plugin fields and cache contents restored", run.Result["cleanup"]);
    }

    static bool ImportCheckSceneUnchanged(ImportCheckRun run)
    {
        var studio = StudioApp.Instance;
        return studio.dicObjectCtrl.Count == run.Objects.Count && studio.dicInfo.Count == run.Nodes.Count &&
            run.Objects.All(pair => studio.dicObjectCtrl.ContainsKey(pair.Key) && ReferenceEquals(studio.dicObjectCtrl[pair.Key], pair.Value)) &&
            run.Nodes.All(pair => studio.dicInfo.ContainsKey(pair.Key) && ReferenceEquals(studio.dicInfo[pair.Key], pair.Value)) &&
            new HashSet<TreeNodeObject>(studio.treeNodeCtrl.selectNodes).SetEquals(run.Selection) && ImportCheckProtectedItems(run);
    }

    static bool ImportCheckProtectedItems(ImportCheckRun run)
    {
        return run.ProtectedLabels.All(pair => pair.Key.treeNodeObject.textName == pair.Value) &&
            run.ProtectedMeshes.All(pair => pair.Key != null && pair.Key.sharedMesh == pair.Value) &&
            run.ProtectedRenderers.All(pair => pair.Key.arrayRender.SequenceEqual(pair.Value));
    }

    sealed class ImportCheckRun
    {
        internal readonly string Number;
        internal readonly BaseUnityPlugin Plugin;
        internal readonly Dictionary<string, object> Result;
        internal readonly Dictionary<int, ObjectCtrlInfo> Objects = new Dictionary<int, ObjectCtrlInfo>(StudioApp.Instance.dicObjectCtrl);
        internal readonly Dictionary<TreeNodeObject, ObjectCtrlInfo> Nodes = new Dictionary<TreeNodeObject, ObjectCtrlInfo>(StudioApp.Instance.dicInfo);
        internal readonly TreeNodeObject[] Selection = StudioApp.Instance.treeNodeCtrl.selectNodes;
        internal readonly Dictionary<OCIItem, string> ProtectedLabels;
        internal readonly Dictionary<MeshFilter, Mesh> ProtectedMeshes;
        internal readonly Dictionary<OCIItem, Renderer[]> ProtectedRenderers;
        internal readonly HashSet<int> MaterialIdsBefore = new HashSet<int>(
            Resources.FindObjectsOfTypeAll<Material>().Select(material => material.GetInstanceID()));
        internal readonly HashSet<int> MeshIdsBefore = new HashSet<int>(
            Resources.FindObjectsOfTypeAll<Mesh>().Select(mesh => mesh.GetInstanceID()));
        internal readonly List<KeyValuePair<int, ObjectCtrlInfo>> Added = new List<KeyValuePair<int, ObjectCtrlInfo>>();
        internal readonly List<GameObject> Roots = new List<GameObject>();
        internal readonly HashSet<Mesh> Meshes = new HashSet<Mesh>();
        internal readonly HashSet<Material> Materials = new HashSet<Material>();
        internal readonly List<ImportSavedField> Fields = new List<ImportSavedField>();
        internal readonly List<ImportSavedMap> Maps = new List<ImportSavedMap>();
        internal OCIItem Imported;
        internal string Fixture, FixtureSha;
        internal bool Verified, CleanupRestored;

        internal ImportCheckRun(string number, BaseUnityPlugin plugin, OCIItem first, OCIItem second, Dictionary<string, object> result)
        {
            Number = number; Plugin = plugin; Result = result;
            var protectedItems = new[] { first, second };
            ProtectedLabels = protectedItems.ToDictionary(item => item, item => item.treeNodeObject.textName);
            ProtectedMeshes = protectedItems.SelectMany(item => item.objectItem.GetComponentsInChildren<MeshFilter>(true))
                .Distinct().ToDictionary(filter => filter, filter => filter.sharedMesh);
            ProtectedRenderers = protectedItems.ToDictionary(item => item, item => (Renderer[])item.arrayRender.Clone());
        }

        internal void SaveFields(Type type, object owner, params string[] names)
        {
            foreach (string name in names)
            {
                FieldInfo field = type.GetField(name, All);
                Fields.Add(new ImportSavedField { Field = field, Owner = owner, Value = field.GetValue(owner) });
            }
        }

        internal void SaveMap(IDictionary map, bool nativeRegistry) { Maps.Add(new ImportSavedMap(map, nativeRegistry)); }

        internal void CaptureAdded()
        {
            Added.AddRange(StudioApp.Instance.dicObjectCtrl.Where(pair => !Objects.ContainsKey(pair.Key)));
        }
    }

    sealed class ImportSavedField
    {
        internal FieldInfo Field;
        internal object Owner, Value;
    }

    sealed class ImportSavedMap
    {
        readonly IDictionary map;
        readonly Dictionary<object, object> before = new Dictionary<object, object>();
        internal readonly bool NativeRegistry;

        internal ImportSavedMap(IDictionary map, bool nativeRegistry)
        {
            this.map = map; NativeRegistry = nativeRegistry;
            foreach (DictionaryEntry pair in map) before.Add(pair.Key, pair.Value);
        }

        internal bool Matches()
        {
            return map.Count == before.Count && before.All(pair => map.Contains(pair.Key) && Equals(map[pair.Key], pair.Value));
        }

        internal void Restore()
        {
            foreach (object key in map.Keys.Cast<object>().Where(key => !before.ContainsKey(key)).ToArray()) map.Remove(key);
            foreach (var pair in before) map[pair.Key] = pair.Value;
        }
    }
}
