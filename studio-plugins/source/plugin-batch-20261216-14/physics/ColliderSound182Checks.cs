using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using BepInEx;
using BepInEx.Bootstrap;
using ColliderSound.KK;
using HarmonyLib;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Studio;
using UnityEngine;
using UnityEngine.SceneManagement;
using StudioApp = Studio.Studio;
using UObject = UnityEngine.Object;

// The caller drives this iterator on the existing Studio main thread.
public static class ColliderSound182Checks
{
    const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    static bool running;

    public static IEnumerator Run(string taskRoot)
    {
        if (running) throw new InvalidOperationException("#182 is already running");
        var session = new Session(taskRoot);
        Exception failure = null;
        IEnumerator exercise = Drive(session.Exercise(), error => failure = error);
        bool written = false;
        running = true;
        try
        {
            yield return session.RunPhysicsEvents();
            yield return exercise;
            session.BeginCleanup();
            yield return null;
            yield return null;
            session.VerifyCleanup();
            session.WriteReport(failure, false);
            written = true;
            if (failure != null || session.CleanupErrors.Count > 0)
                throw new InvalidOperationException("#182 failed. Read the task-local runtime result.", failure);
        }
        finally
        {
            try
            {
                (exercise as IDisposable)?.Dispose();
            }
            finally
            {
                session.BeginCleanup();
                try { if (!written) session.WriteReport(failure, true); }
                finally { running = false; }
            }
        }
    }

    static IEnumerator Drive(IEnumerator root, Action<Exception> onFailure)
    {
        var stack = new Stack<IEnumerator>();
        stack.Push(root);
        Exception failure = null;
        try
        {
            while (stack.Count > 0)
            {
                IEnumerator iterator = stack.Peek();
                bool more = false;
                object current = null;
                try { more = iterator.MoveNext(); if (more) current = iterator.Current; }
                catch (Exception error) { failure = error; }
                if (failure != null) break;
                if (!more) { (stack.Pop() as IDisposable)?.Dispose(); continue; }
                if (current is IEnumerator nested) stack.Push(nested);
                else yield return current;
            }
        }
        finally
        {
            while (stack.Count > 0) (stack.Pop() as IDisposable)?.Dispose();
        }
        if (failure != null) onFailure(failure);
    }

    sealed class Session
    {
        readonly string output;
        readonly List<object> checks = new List<object>();
        readonly HashSet<int> itemIndexes = new HashSet<int>();
        readonly List<int> ownedKeys = new List<int>();
        readonly List<OCIItem> ownedItems = new List<OCIItem>();
        readonly List<int> deletedKeys = new List<int>();
        readonly Dictionary<string, object> details = new Dictionary<string, object>();
        public readonly List<string> CleanupErrors = new List<string>();
        BaseUnityPlugin plugin;
        MonoBehaviour controller;
        StudioApp studio;
        Type controllerType, containerType;
        IList audios;
        object container;
        AudioSource source;
        AudioClip clip;
        GameObject triggerObject, bodyObject;
        ColliderSound182PhysicsWitness witness;
        int enters, exits;
        object[] originalAudios;
        int[] originalSources, originalSceneKeys, originalChangeKeys, originalIndexes;
        Dictionary<int, ObjectCtrlInfo> originalObjects;
        TreeNodeObject[] originalSelection;
        Delegate originalDelete, originalTreeDelete;
        bool originalMenu, snapshotTaken, cleanupStarted, subscribed, completed;
        int originalSelected;
        string configPath, configSha, shortcut;
        float minDistance, fadeTime;
        string[] originalPatches;

        public Session(string taskRoot)
        {
            string root = Path.GetFullPath(taskRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var input = JObject.Parse(File.ReadAllText(Path.Combine(root, "input.json")));
            string declaredRoot = Path.GetFullPath((string)input["write_root"]).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (!string.Equals(root, declaredRoot, StringComparison.OrdinalIgnoreCase) || !input["ids"].Values<int>().SequenceEqual(new[] { 182 }))
                throw new InvalidOperationException("Use the #182 input.json write_root");
            output = Path.Combine(root, "runtime", DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fffffff"));
            Directory.CreateDirectory(output);
        }

        public IEnumerator Exercise()
        {
            Check(Process.GetCurrentProcess().ProcessName == "CharaStudio", "process identity");
            Scene activeScene = SceneManager.GetActiveScene();
            Check(activeScene.IsValid() && activeScene.isLoaded && activeScene.name == "Studio", "active CharaStudio scene");
            details["scene"] = new { activeScene.name, path = activeScene.path, handle = activeScene.handle };
            PluginInfo info;
            Check(Chainloader.PluginInfos.TryGetValue("com.fox.collidersound", out info) && info.Instance != null, "plugin already loaded");
            plugin = info.Instance;
            Check(info.Metadata.Version.ToString() == "1.2" && SyntheticWave182.Sha256(plugin.GetType().Assembly.Location) == SyntheticWave182.PluginSha256, "loaded DLL identity");
            controllerType = plugin.GetType().Assembly.GetType("ColliderSound.KK.DistanceSound", true);
            containerType = controllerType.GetNestedType("AudioContainer", All);
            controller = plugin.GetComponent(controllerType) as MonoBehaviour;
            Check(controller != null && controller.isActiveAndEnabled, "existing DistanceSound active");
            studio = StudioApp.Instance;
            Check(studio != null && studio.treeNodeCtrl != null && Time.timeScale > 0 && Time.fixedDeltaTime > 0, "live Studio and physics clock");
            string[] physicsCallbacks = controllerType.GetMethods(All).Where(m => m.Name.StartsWith("OnCollision", StringComparison.Ordinal) || m.Name.StartsWith("OnTrigger", StringComparison.Ordinal)).Select(m => m.Name).ToArray();
            Check(physicsCallbacks.Length == 0 && controllerType.GetEvents(All).Length == 0, "1.2 uses distance polling, no collision events", physicsCallbacks);
            audios = (IList)Field(controllerType, "audios").GetValue(controller);
            Check(audios != null && containerType != null, "private API contract");
            originalAudios = audios.Cast<object>().ToArray();
            originalSources = SourceIds();
            originalObjects = studio.dicObjectCtrl.ToDictionary(p => p.Key, p => p.Value);
            originalSceneKeys = studio.sceneInfo.dicObject.Keys.OrderBy(i => i).ToArray();
            originalChangeKeys = studio.dicChangeAmount.Keys.OrderBy(i => i).ToArray();
            originalIndexes = Indexes();
            originalSelection = studio.treeNodeCtrl.selectNodes;
            originalDelete = studio.onDelete;
            originalTreeDelete = studio.treeNodeCtrl.onDelete;
            originalMenu = (bool)Field(controllerType, "showMenu").GetValue(controller);
            originalSelected = (int)Field(controllerType, "selectedIndex").GetValue(controller);
            minDistance = Entry.minDistance.Value;
            fadeTime = Entry.fadeInTime.Value;
            shortcut = Entry.toggleMenu.Value.ToString();
            configPath = plugin.Config.ConfigFilePath;
            configSha = File.Exists(configPath) ? SyntheticWave182.Sha256(configPath) : null;
            originalPatches = PatchSignatures();
            snapshotTaken = true;
            Check(!float.IsNaN(minDistance) && !float.IsInfinity(minDistance), "finite configured distance");
            details["pluginSha256"] = SyntheticWave182.PluginSha256;
            details["audioEnvironment"] = new { listenerVolume = AudioListener.volume, listenerPaused = AudioListener.pause, activeListeners = UObject.FindObjectsOfType<AudioListener>().Count(l => l.isActiveAndEnabled) };
            Check(!AudioListener.pause && UObject.FindObjectsOfType<AudioListener>().Any(l => l.isActiveAndEnabled), "active Studio listener");
            Field(controllerType, "showMenu").SetValue(controller, false);
            studio.onDelete += OnDeleted;
            subscribed = true;

            var catalog = (from groupEntry in Studio.Info.Instance.dicItemLoadInfo where groupEntry.Key == 0
                           from categoryEntry in groupEntry.Value.OrderBy(p => p.Key)
                           from itemEntry in categoryEntry.Value.OrderBy(p => p.Key)
                           select new { groupId = groupEntry.Key, category = categoryEntry.Key, id = itemEntry.Key }).First();
            details["nativeItem"] = catalog;
            OCIItem a = CreateItem(catalog.groupId, catalog.category, catalog.id);
            OCIItem b = CreateItem(catalog.groupId, catalog.category, catalog.id);
            float required = Math.Max(1f, minDistance);
            float threshold = Math.Max(required, minDistance) / 10f;
            Vector3 anchor = Vector3.one * (250f + threshold * 2f);
            a.guideObject.changeAmount.pos = anchor;
            b.guideObject.changeAmount.pos = anchor + Vector3.right * (threshold * 2f + 1f);
            yield return null;
            Check(!((Bounds)Method(controllerType, "GetBounds").Invoke(controller, new object[] { a })).Equals(default(Bounds)) &&
                  !((Bounds)Method(controllerType, "GetBounds").Invoke(controller, new object[] { b })).Equals(default(Bounds)), "real item renderer bounds");

            string wavePath = Path.Combine(output, "trigger-660hz.wav");
            File.WriteAllBytes(wavePath, SyntheticWave182.Create());
            clip = (AudioClip)Method(controllerType, "LoadAudioFromPath").Invoke(null, new object[] { wavePath });
            Check(clip != null && clip.channels == 1 && clip.frequency == SyntheticWave182.SampleRate && clip.samples == SyntheticWave182.SampleCount, "real WAV loader clip");
            var pcm = new float[clip.samples];
            Check(clip.GetData(pcm, 0), "AudioClip PCM readback");
            double rms = Math.Sqrt(pcm.Sum(s => (double)s * s) / pcm.Length);
            Check(rms > 0.1, "non-silent PCM", new { rms, sha256 = SyntheticWave182.Sha256(wavePath) });
            source = plugin.gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = false;
            source.mute = true;
            source.spatialBlend = 0;
            source.volume = 0.15f;
            source.clip = clip;
            container = Activator.CreateInstance(containerType, true);
            Set("Name", "next-182 temporary distance audio");
            Set("_source", source);
            Set("attractor", a);
            Set("collider", b);
            Set("killOnRemoval", true);
            Set("requiredDistance", required);
            Set("volume", 0.15f);
            Set("SongName", wavePath);
            Set("AttractorName", a.treeNodeObject.textName);
            Set("ColliderName", b.treeNodeObject.textName);
            audios.Add(container);
            details["distancePolicy"] = new { required, configuredMinimum = minDistance, threshold, strictComparison = "distance < max(requiredDistance, minDistance) / 10", coordinates = "guideObject.changeAmount.pos" };

            yield return Observe("outside stays stopped", false, 0.15f);
            b.guideObject.changeAmount.pos = anchor + Vector3.right * (threshold * 0.5f);
            yield return WaitPlaying(true, "enter starts playback");
            int initialSample = source.timeSamples;
            yield return Observe("inside keeps playing", true, 0.12f);
            Check(source.timeSamples > initialSample && Mathf.Abs(source.volume - 0.15f) < 0.0001f, "AudioSource advances and uses container volume", new { initialSample, finalSample = source.timeSamples, volume = source.volume });
            b.guideObject.changeAmount.pos = anchor + Vector3.right * (threshold * 2f + 1f);
            yield return WaitPlaying(false, "leave stops with killOnRemoval");
            Set("killOnRemoval", false);
            b.guideObject.changeAmount.pos = anchor + Vector3.right * (threshold * 0.5f);
            yield return WaitPlaying(true, "re-enter starts a fresh play");
            b.guideObject.changeAmount.pos = anchor + Vector3.right * (threshold * 2f + 1f);
            yield return Observe("leave continues without killOnRemoval", true, 0.15f);
            Set("killOnRemoval", true);
            yield return WaitPlaying(false, "enabling kill outside stops");
            b.guideObject.changeAmount.pos = anchor;
            yield return WaitPlaying(true, "coincident item positions trigger");
            Method(controllerType, "DeleteCollider").Invoke(controller, new object[] { audios.IndexOf(container) });
            yield return null;
            yield return null;
            Check(source == null && !audios.Contains(container), "DeleteCollider destroys the owned AudioSource and removes the entry");
            yield return Observe("deleted entry stays absent", false, 0.15f, true);
            completed = true;
        }

        public IEnumerator RunPhysicsEvents()
        {
            triggerObject = new GameObject("next-182 temporary trigger");
            bodyObject = new GameObject("next-182 temporary rigid body");
            triggerObject.transform.position = Vector3.one * 1000f;
            bodyObject.transform.position = Vector3.one * 1000f;
            var triggerCollider = triggerObject.AddComponent<BoxCollider>();
            triggerCollider.isTrigger = true;
            triggerObject.AddComponent<Rigidbody>().isKinematic = true;
            bodyObject.AddComponent<BoxCollider>();
            var body = bodyObject.AddComponent<Rigidbody>();
            body.useGravity = false;
            body.constraints = RigidbodyConstraints.FreezeAll;
            witness = triggerObject.AddComponent<ColliderSound182PhysicsWitness>();
            Physics.SyncTransforms();
            float initial = Time.fixedTime;
            yield return WaitPhysics(0.3f);
            enters = witness.enters;
            Check(enters > 0, "Unity physics trigger entered", new { enters, simulatedFixedSeconds = Time.fixedTime - initial });
            bodyObject.transform.position = Vector3.one * 1008f;
            Physics.SyncTransforms();
            yield return WaitPhysics(0.3f);
            exits = witness.exits;
            Check(exits > 0, "Unity physics trigger exited", new { enters, exits, simulatedFixedSeconds = Time.fixedTime - initial });
            details["physicsTrigger"] = new { enters, exits, triggerCollider.isTrigger, body.isKinematic, body.useGravity, simulatedFixedSeconds = Time.fixedTime - initial, callbackObjects = new[] { triggerObject.name, bodyObject.name } };
        }

        OCIItem CreateItem(int group, int category, int id)
        {
            var beforeCreate = Indexes();
            int key = StudioApp.GetNewIndex();
            ownedKeys.Add(key);
            var item = AddObjectItem.Load(new OIItemInfo(group, category, id, key), null, null, true, 0);
            Check(item != null, "native Studio item loaded", new { key, group, category, id });
            ownedItems.Add(item);
            itemIndexes.UnionWith(Indexes().Except(beforeCreate));
            return item;
        }

        IEnumerator WaitPlaying(bool expected, string name)
        {
            float deadline = Time.realtimeSinceStartup + 2f;
            while (source != null && source.isPlaying != expected && Time.realtimeSinceStartup < deadline) yield return null;
            Check(source != null && source.isPlaying == expected, name, source == null ? null : (object)new { playing = source.isPlaying, sample = source.timeSamples, fixedTime = Time.fixedTime });
        }

        static IEnumerator WaitPhysics(float seconds)
        {
            float deadline = Time.fixedTime + seconds;
            do { yield return new WaitForFixedUpdate(); }
            while (Time.fixedTime < deadline);
        }

        IEnumerator Observe(string name, bool expected, float seconds, bool removed = false)
        {
            float start = Time.realtimeSinceStartup;
            float deadline = start + seconds;
            int frames = 0;
            do
            {
                yield return null;
                Check(removed ? source == null && !audios.Contains(container) : source != null && source.isPlaying == expected, name + " frame", new { frame = ++frames, fixedTime = Time.fixedTime });
            } while (Time.realtimeSinceStartup < deadline);
            Check(frames > 0, name, new { frames, elapsed = Time.realtimeSinceStartup - start });
        }

        void OnDeleted(ObjectCtrlInfo item)
        {
            if (ownedKeys.Contains(item.objectInfo.dicKey)) deletedKeys.Add(item.objectInfo.dicKey);
        }

        public void BeginCleanup()
        {
            if (cleanupStarted) return;
            cleanupStarted = true;
            Attempt("remove temporary audio", () =>
            {
                if (audios != null && container != null && audios.Contains(container))
                {
                    try { Method(controllerType, "DeleteCollider").Invoke(controller, new object[] { audios.IndexOf(container) }); }
                    finally { if (audios.Contains(container)) audios.Remove(container); }
                }
            });
            Attempt("stop and destroy owned source", () => { if (source != null) { source.Stop(); UObject.Destroy(source); } });
            Attempt("destroy owned clip", () => { if (clip != null) UObject.Destroy(clip); });
            foreach (int key in ownedKeys.AsEnumerable().Reverse())
            {
                int ownedKey = key;
                Attempt("delete owned Studio item " + key, () =>
                {
                    ObjectCtrlInfo item;
                    if (studio.dicObjectCtrl.TryGetValue(ownedKey, out item)) studio.treeNodeCtrl.DeleteNode(item.treeNodeObject);
                    else StudioApp.DeleteIndex(ownedKey);
                });
            }
            if (snapshotTaken && studio.dicObjectCtrl.Count==originalObjects.Count && originalObjects.Count==0) {
                var orphaned=Indexes().Except(originalIndexes).Where(k=>itemIndexes.Contains(k)&&!originalChangeKeys.Contains(k)&&!studio.dicObjectCtrl.ContainsKey(k)&&!studio.sceneInfo.dicObject.ContainsKey(k)).ToArray();
                details["temporaryItemIndexesReleased"]=orphaned;
                foreach(var key in orphaned) StudioApp.DeleteIndex(key);
            }
            Attempt("detach deletion observer", () => { if (subscribed) { studio.onDelete -= OnDeleted; subscribed = false; } });
            Attempt("destroy temporary trigger objects", () =>
            {
                if (triggerObject != null) UObject.Destroy(triggerObject);
                if (bodyObject != null) UObject.Destroy(bodyObject);
            });
            Attempt("restore plugin UI and selection", () =>
            {
                if (!snapshotTaken) return;
                Field(controllerType, "showMenu").SetValue(controller, originalMenu);
                Field(controllerType, "selectedIndex").SetValue(controller, originalSelected);
                if (!SameSet(studio.treeNodeCtrl.selectNodes, originalSelection)) studio.treeNodeCtrl.selectNodes = originalSelection;
            });
        }

        public void VerifyCleanup()
        {
            if (!snapshotTaken) return;
            Attempt("cleanup readback", () =>
            {
                Restored("original audio entries and order", audios.Cast<object>().SequenceEqual(originalAudios));
                Restored("original AudioSource components", SourceIds().SequenceEqual(originalSources) && source == null && clip == null);
                Restored("original Studio controllers", studio.dicObjectCtrl.Count == originalObjects.Count && originalObjects.All(p => studio.dicObjectCtrl.ContainsKey(p.Key) && ReferenceEquals(studio.dicObjectCtrl[p.Key], p.Value)));
                Restored("original scene object keys", studio.sceneInfo.dicObject.Keys.OrderBy(i => i).SequenceEqual(originalSceneKeys));
                Restored("original guide change keys", studio.dicChangeAmount.Keys.OrderBy(i => i).SequenceEqual(originalChangeKeys));
                Restored("original reserved indexes", Indexes().SequenceEqual(originalIndexes));
                Restored("temporary item GameObjects destroyed", ownedItems.All(i => i.objectItem == null));
                Restored("temporary physical event probes destroyed", triggerObject == null && bodyObject == null);
                Restored("original tree selection", SameSet(studio.treeNodeCtrl.selectNodes, originalSelection));
                Restored("original menu state", (bool)Field(controllerType, "showMenu").GetValue(controller) == originalMenu && (int)Field(controllerType, "selectedIndex").GetValue(controller) == originalSelected);
                Restored("deletion event observer detached", Equals(studio.onDelete, originalDelete) && Equals(studio.treeNodeCtrl.onDelete, originalTreeDelete));
                Restored("owned deletion events observed", deletedKeys.OrderBy(i => i).SequenceEqual(ownedKeys.OrderBy(i => i)));
                Restored("config values and file preserved", Entry.minDistance.Value == minDistance && Entry.fadeInTime.Value == fadeTime && Entry.toggleMenu.Value.ToString() == shortcut && (File.Exists(configPath) ? SyntheticWave182.Sha256(configPath) : null) == configSha);
                Restored("existing StudioEntry Harmony registration", PatchSignatures().SequenceEqual(originalPatches));
            });
        }

        public void WriteReport(Exception failure, bool cancelled)
        {
            var report = new
            {
                status = cancelled ? "cancelled_cleanup_scheduled_readback_pending" : failure != null || CleanupErrors.Count > 0 || !completed ? "runtime_failed" : "technical_runtime_passed_listening_pending",
                finishedUtc = DateTime.UtcNow.ToString("o"), runtimeExecuted = snapshotTaken, exerciseCompleted = completed,
                auditoryVerified = false, auditoryStatus = "Needs actual listening. AudioSource state, PCM and logs do not establish perceived sound quality.",
                cleanupReadback = !cancelled, error = failure == null ? null : failure.ToString(), cleanupErrors = CleanupErrors,
                details, checks, ownedKeys, observedDeletionKeys = deletedKeys,
                scope = "Existing loaded 1.2 component, private WAV loader and list binding, natural FixedUpdate. GUI clicks, scene persistence and full plugin unload are unverified."
            };
            File.WriteAllText(Path.Combine(output, "result.json"), JsonConvert.SerializeObject(report, Formatting.Indented), new UTF8Encoding(false));
        }

        void Set(string name, object value) { Field(containerType, name).SetValue(container, value); }
        int[] SourceIds() { return plugin.GetComponents<AudioSource>().Select(s => s.GetInstanceID()).OrderBy(i => i).ToArray(); }
        int[] Indexes() { return ((HashSet<int>)Field(typeof(SceneInfo), "hashIndex").GetValue(studio.sceneInfo)).OrderBy(i => i).ToArray(); }
        static FieldInfo Field(Type type, string name) { return type.GetField(name, All) ?? throw new MissingFieldException(type.FullName, name); }
        static MethodInfo Method(Type type, string name) { return type.GetMethod(name, All) ?? throw new MissingMethodException(type.FullName, name); }
        static bool SameSet<T>(IEnumerable<T> a, IEnumerable<T> b) { return new HashSet<T>(a).SetEquals(b); }
        static string[] PatchSignatures()
        {
            var patchInfo = Harmony.GetPatchInfo(typeof(StudioScene).GetMethod("Start", All));
            if (patchInfo == null) return new string[0];
            return patchInfo.Prefixes.Select(p => p.owner + "|" + p.PatchMethod.DeclaringType.FullName + "|" + p.PatchMethod.Name).OrderBy(s => s, StringComparer.Ordinal).ToArray();
        }
        void Check(bool passed, string name, object data = null)
        {
            checks.Add(new { name, passed, data });
            if (!passed) throw new InvalidOperationException(name);
        }
        void Restored(string name, bool passed)
        {
            checks.Add(new { name = "restore " + name, passed });
            if (!passed) CleanupErrors.Add(name);
        }
        void Attempt(string name, Action action)
        {
            try { action(); }
            catch (Exception error) { CleanupErrors.Add(name + ": " + error); }
        }
    }
}
