using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using BepInEx.Bootstrap;
using Studio;
using UnityEngine;

namespace Wave4.Tohyk
{
    public static class TohykStudioChecks
    {
        public const string PluginGuid = "org.fox.TOHYK";
        public const string PluginVersion = "2.0.1";
        public const string PluginSha256 = "24187d8562595c8a7964323d0b97bca2d275e3f5f0a6b35ce62f66eb6e60d250";
        public const string PluginMvid = "8621c125-8c04-4198-97ad-754c387048b3";
        private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
        private const BindingFlags PrivateStatic = BindingFlags.Static | BindingFlags.NonPublic;
        private const BindingFlags AllInstance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private const int SettleFrames = 2;

        public static IEnumerator Run(OCIItem selectedDisposableItem, IDictionary<string, object> receipt)
        {
            if (receipt == null) throw new ArgumentNullException(nameof(receipt));

            var checks = new List<object>();
            receipt["task"] = "180 · TOHYK 2.0.1 Studio 用户流程";
            receipt["checks"] = checks;
            receipt["status"] = "preflight";
            receipt["physicalHotkeys"] = "unverified_requires_manual_studio_input";
            receipt["mouseDragAndSurfaceSnap"] = "unverified";
            receipt["sceneSaveOrLoad"] = "not_performed";

            Session session = null;
            IEnumerator flow = null;
            bool driverEnded = false;
            bool behaviorPassed = false;
            try
            {
                session = new Session(selectedDisposableItem, checks);
                session.Preflight();
                receipt["identity"] = session.Identity;
                receipt["scope"] = "Loaded TOHYK callbacks, five pivot presets, exact selected Studio item, native Studio UndoRedoManager. Select one disposable item before calling Run. The scene is not saved.";
                receipt["status"] = "running";

                flow = Exercise(session);
                while (true)
                {
                    bool more;
                    try { more = flow.MoveNext(); }
                    catch (Exception error)
                    {
                        receipt["behaviorError"] = error.ToString();
                        break;
                    }
                    if (!more)
                    {
                        behaviorPassed = true;
                        break;
                    }
                    yield return flow.Current;
                }
                driverEnded = true;
            }
            finally
            {
                try { (flow as IDisposable)?.Dispose(); }
                catch (Exception error)
                {
                    behaviorPassed = false;
                    receipt["iteratorDisposeError"] = error.ToString();
                }

                if (session != null)
                {
                    session.Restore();
                    receipt["cleanupErrors"] = session.CleanupErrors.ToArray();
                    receipt["status"] = driverEnded ? "awaiting_restore_frames" : "cancelled_restore_applied";
                }
                else if (!driverEnded)
                {
                    receipt["status"] = "cancelled_before_preflight_completed";
                }
            }

            if (session != null && driverEnded)
            {
                for (int frame = 0; frame < SettleFrames + 2; frame++) yield return null;

                bool restored = session.VerifyRestoration();
                bool passed = behaviorPassed && restored && session.CleanupErrors.Count == 0;
                receipt["restoration"] = session.RestorationEvidence;
                receipt["status"] = passed ? "pass" : "failed";
                receipt["finishedUtc"] = DateTime.UtcNow.ToString("o");
            }
        }

        private static IEnumerator Exercise(Session session)
        {
            session.CheckPivotCycle();
            session.SeedSelectedItem();
            for (int frame = 0; frame < SettleFrames; frame++) yield return null;
            session.CheckSeedReadback();

            foreach (TransformKind kind in new[] { TransformKind.Move, TransformKind.Rotate, TransformKind.Scale })
            {
                session.InvokeClear(kind);
                for (int frame = 0; frame < SettleFrames; frame++) yield return null;
                session.CheckCleared(kind);

                session.Undo();
                for (int frame = 0; frame < SettleFrames; frame++) yield return null;
                session.CheckUndoRestoresSeed(kind);

                session.Redo();
                for (int frame = 0; frame < SettleFrames; frame++) yield return null;
                session.CheckRedoRestoresClear(kind);

                session.Undo();
                for (int frame = 0; frame < SettleFrames; frame++) yield return null;
                session.CheckSecondUndoRestoresSeed(kind);
            }
        }

        private enum TransformKind
        {
            Move,
            Rotate,
            Scale
        }

        private sealed class Session
        {
            private static readonly Vector3 SeedPosition = new Vector3(0.173f, 0.239f, -0.317f);
            private static readonly Vector3 SeedRotation = new Vector3(13.7f, 29.3f, -17.9f);
            private static readonly Vector3 SeedScale = new Vector3(1.13f, 0.87f, 1.21f);

            private readonly OCIItem target;
            private readonly GuideObject guide;
            private readonly Transform transform;
            private readonly ChangeAmount amount;
            private readonly IList<object> checks;
            private readonly Dictionary<string, object> runtimeState = new Dictionary<string, object>();
            private readonly Dictionary<string, Vector3> pluginVectors = new Dictionary<string, Vector3>();
            private readonly Dictionary<string, object> pluginValues = new Dictionary<string, object>();
            private readonly Dictionary<string, IDictionary> pluginDictionaries = new Dictionary<string, IDictionary>();
            private readonly Dictionary<string, DictionaryEntry[]> pluginDictionaryContents = new Dictionary<string, DictionaryEntry[]>();
            private readonly List<object> undoEntries;
            private readonly List<object> redoEntries;
            private readonly object undoManager;
            private readonly FieldInfo undoField;
            private readonly FieldInfo redoField;
            private readonly PropertyInfo canUndoProperty;
            private readonly PropertyInfo canRedoProperty;
            private readonly bool originalCanUndo;
            private readonly bool originalCanRedo;
            private readonly object plugin;
            private readonly Type pluginType;
            private readonly object pivotEntry;
            private readonly object configFile;
            private readonly PropertyInfo saveOnConfigSet;
            private readonly bool originalSaveOnConfigSet;
            private readonly PropertyInfo configValue;
            private readonly object originalPivot;
            private readonly string originalIsAccessoryMode;
            private readonly string configPath;
            private readonly string configShaBefore;
            private readonly GameObject guideWorkspace;
            private readonly bool? guideWorkspaceActive;
            private readonly bool originalCursorVisible;
            private readonly CursorLockMode originalCursorLock;
            private readonly FieldInfo cursorModeField;
            private readonly object originalCursorMode;
            private readonly Type cursorServiceType;
            private readonly string originalPluginMode;
            private readonly string originalConstraint;
            private readonly string originalSpace;
            private readonly string originalAccessoryMode;
            private readonly TransformState originalPose;
            private bool restored;

            public readonly List<object> CleanupErrors = new List<object>();
            public object Identity { get { return runtimeState["plugin"]; } }
            public object RestorationEvidence { get { return runtimeState["restoration"]; } }

            public Session(OCIItem selectedDisposableItem, IList<object> results)
            {
                checks = results;
                target = selectedDisposableItem;
                if (target == null) throw new InvalidOperationException("请传入 Studio 中已选中的临时道具。测试会暂时改变它的变换，并在结束时恢复。");
                if (target.objectInfo == null || target.guideObject == null || target.guideObject.transformTarget == null)
                    throw new InvalidOperationException("所选对象没有完整的 Studio 道具、导引控件或目标 Transform。");

                guide = target.guideObject;
                transform = guide.transformTarget;
                amount = target.objectInfo.changeAmount;
                if (amount == null) throw new InvalidOperationException("所选对象没有 Studio ChangeAmount。");

                if (!Chainloader.PluginInfos.TryGetValue(PluginGuid, out var pluginInfo) || pluginInfo.Instance == null)
                    throw new InvalidOperationException("当前 CharaStudio 未加载 org.fox.TOHYK。");
                plugin = pluginInfo.Instance;
                pluginType = plugin.GetType();

                string pluginPath = plugin.GetType().Assembly.Location;
                string actualSha = Sha(pluginPath);
                string actualMvid = plugin.GetType().Assembly.ManifestModule.ModuleVersionId.ToString();
                runtimeState["plugin"] = new
                {
                    guid = pluginInfo.Metadata.GUID,
                    version = pluginInfo.Metadata.Version.ToString(),
                    assemblyType = pluginType.FullName,
                    path = pluginPath,
                    sha256 = actualSha,
                    mvid = actualMvid,
                    active = (plugin as Behaviour) != null && ((Behaviour)plugin).isActiveAndEnabled
                };
                if (pluginInfo.Metadata.GUID != PluginGuid || pluginInfo.Metadata.Version.ToString() != PluginVersion ||
                    pluginType.FullName != "TOHYK.TOHYK" || actualSha != PluginSha256 ||
                    !string.Equals(actualMvid, PluginMvid, StringComparison.OrdinalIgnoreCase) ||
                    (plugin as Behaviour) == null || !((Behaviour)plugin).isActiveAndEnabled)
                    throw new InvalidOperationException("已加载 TOHYK 身份与输入记录的 2.0.1 DLL/SHA/MVID 不一致。");

                object mode = GetField(pluginType, "_mode", PrivateInstance).GetValue(plugin);
                object accessoryActive = GetField(pluginType, "_accessoryModeActive", PrivateInstance).GetValue(plugin);
                if (Convert.ToInt32(mode) != 0 || Convert.ToBoolean(accessoryActive))
                    throw new InvalidOperationException("TOHYK 当前正在运行其他变换。请先结束操作后再运行检查。");

                if (Studio.Studio.Instance == null || Studio.Studio.Instance.dicObjectCtrl == null ||
                    !Studio.Studio.Instance.dicObjectCtrl.TryGetValue(target.objectInfo.dicKey, out var registered) ||
                    !ReferenceEquals(registered, target))
                    throw new InvalidOperationException("传入对象不属于当前实时 Studio 场景。");

                if (GuideObjectManager.Instance == null || GuideObjectManager.Instance.selectObjects == null ||
                    GuideObjectManager.Instance.selectObjects.Length != 1 ||
                    !ReferenceEquals(GuideObjectManager.Instance.selectObjects[0], guide))
                    throw new InvalidOperationException("请在 Studio 中只选中作为测试对象的同一个临时道具，然后重新运行。");

                if (!guide.enablePos || !guide.enableRot || !guide.enableScale)
                    throw new InvalidOperationException("临时道具必须同时启用位置、旋转和缩放控件。");

                var check = new CheckList(checks);
                check.Add(true, "已加载准确的 TOHYK 2.0.1 实例", runtimeState["plugin"]);
                check.Add(true, "唯一选中对象属于当前 Studio 场景，且三种变换均启用", new
                {
                    key = target.objectInfo.dicKey,
                    objectName = target.treeNodeObject.textName,
                    selectedCount = GuideObjectManager.Instance.selectObjects.Length,
                    position = guide.enablePos,
                    rotation = guide.enableRot,
                    scale = guide.enableScale
                });

                originalPose = new TransformState(guide, amount);
                originalCursorVisible = Cursor.visible;
                originalCursorLock = Cursor.lockState;
                originalPluginMode = mode.ToString();
                originalConstraint = GetField(pluginType, "_constraint", PrivateInstance).GetValue(plugin).ToString();
                originalSpace = GetField(pluginType, "_space", PrivateInstance).GetValue(plugin).ToString();
                originalAccessoryMode = accessoryActive.ToString();
                originalIsAccessoryMode = GetField(pluginType, "_isAccessoryMode", PrivateInstance).GetValue(plugin).ToString();

                cursorServiceType = pluginType.Assembly.GetType("TOHYK.CursorService", true);
                cursorModeField = GetField(cursorServiceType, "_mode", PrivateStatic);
                originalCursorMode = cursorModeField.GetValue(null);
                if (originalCursorMode.ToString() != "None")
                    throw new InvalidOperationException("TOHYK 光标仍处于变换模式，请先结束当前操作。");

                object mouseTracking = GetField(pluginType.Assembly.GetType("TOHYK.MouseWrapService", true), "_tracking", PrivateStatic).GetValue(null);
                if (Convert.ToBoolean(mouseTracking))
                    throw new InvalidOperationException("TOHYK 仍接管着鼠标输入，请先结束当前操作。");

                object raycaster = GetField(pluginType, "_meshRaycaster", PrivateInstance).GetValue(plugin);
                if (raycaster == null || Convert.ToBoolean(GetField(raycaster.GetType(), "_hasCache", PrivateInstance).GetValue(raycaster)))
                    throw new InvalidOperationException("TOHYK 表面吸附缓存未处于空闲状态，请先结束当前操作。");

                string pivotFieldName = "CfgPivotMode";
                pivotEntry = GetField(pluginType, pivotFieldName, PrivateStatic).GetValue(null);
                if (pivotEntry == null) throw new InvalidOperationException("现装 TOHYK 未提供 Pivot Mode 配置项。");
                configValue = pivotEntry.GetType().GetProperty("Value", AllInstance);
                if (configValue == null) throw new InvalidOperationException("无法读取现装 Pivot Mode 配置值。");
                originalPivot = configValue.GetValue(pivotEntry, null);

                configFile = GetProperty(pluginType.BaseType, "Config", AllInstance).GetValue(plugin, null);
                if (configFile == null) throw new InvalidOperationException("无法取得 TOHYK 自己的 BepInEx 配置文件。");
                saveOnConfigSet = configFile.GetType().GetProperty("SaveOnConfigSet", AllInstance);
                if (saveOnConfigSet == null) throw new InvalidOperationException("无法阻止试验中的设置值写回磁盘。");
                originalSaveOnConfigSet = Convert.ToBoolean(saveOnConfigSet.GetValue(configFile, null));
                configPath = Convert.ToString(GetProperty(configFile.GetType(), "ConfigFilePath", AllInstance).GetValue(configFile, null));
                configShaBefore = Sha(configPath);

                guideWorkspace = GameObject.Find("StudioScene/GuideObjectWorkplace");
                guideWorkspaceActive = guideWorkspace == null ? (bool?)null : guideWorkspace.activeSelf;
                CapturePluginState(new[] {
                    "_mode", "_constraint", "_space", "_snapping", "_isAccessoryMode", "_accessoryModeActive",
                    "_activeTarget", "_pivotWorld", "_rotationAxis", "_numericInputActive", "_numericInputBuffer",
                    "_lastMoveDelta", "_lastRotateAppliedAngle", "_guideObjectWorkplace"
                });
                CapturePluginDictionaries(new[] { "_targets", "_initPos", "_initRot", "_initScale", "_initPivotOffset" });

                var managerType = typeof(GuideObjectManager).Assembly.GetType("Studio.UndoRedoManager", true);
                undoManager = Studio.UndoRedoManager.Instance;
                if (undoManager == null) throw new InvalidOperationException("Studio 的原生撤销管理器尚未就绪。");
                undoField = GetField(managerType, "undo", PrivateInstance);
                redoField = GetField(managerType, "redo", PrivateInstance);
                canUndoProperty = GetProperty(managerType, "CanUndo", AllInstance);
                canRedoProperty = GetProperty(managerType, "CanRedo", AllInstance);
                originalCanUndo = Convert.ToBoolean(canUndoProperty.GetValue(undoManager, null));
                originalCanRedo = Convert.ToBoolean(canRedoProperty.GetValue(undoManager, null));
                undoEntries = SnapshotStack(undoField.GetValue(undoManager));
                redoEntries = SnapshotStack(redoField.GetValue(undoManager));

                saveOnConfigSet.SetValue(configFile, false, null);
            }

            public void Preflight()
            {
                Check(Sha(configPath) == configShaBefore, "TOHYK 配置原文件已记录且在检查前稳定", new { path = configPath, sha256 = configShaBefore });
                Check(undoEntries != null && redoEntries != null, "Studio 原生撤销与重做栈已保存，可在清理时逐条还原", new { undoCount = undoEntries.Count, redoCount = redoEntries.Count });
                runtimeState["originalPivot"] = originalPivot.ToString();
                runtimeState["pivotModes"] = Enum.GetNames(originalPivot.GetType());
                Check(Sha(configPath) == configShaBefore, "检查前后本地 TOHYK 配置文件的 SHA-256 一致", new { path = configPath, sha256 = configShaBefore });
            }

            public void CheckPivotCycle()
            {
                var cycle = GetMethod(pluginType, "CyclePivotMode", PrivateInstance);
                var values = Enum.GetValues(originalPivot.GetType()).Cast<object>().ToArray();
                object expected = originalPivot;
                saveOnConfigSet.SetValue(configFile, false, null);
                try
                {
                    for (int index = 0; index < values.Length; index++)
                    {
                        int oldValue = Convert.ToInt32(expected);
                        int next = (oldValue + 1) % values.Length;
                        expected = values.Single(value => Convert.ToInt32(value) == next);
                        cycle.Invoke(plugin, null);
                        object actual = configValue.GetValue(pivotEntry, null);
                        Check(Equals(actual, expected), "TOHYK 支点循环 " + (index + 1), new { expected = expected.ToString(), actual = actual.ToString() });
                    }
                    Check(Equals(configValue.GetValue(pivotEntry, null), originalPivot), "支点完整循环回到原预设", new { original = originalPivot.ToString() });
                }
                finally
                {
                    configValue.SetValue(pivotEntry, originalPivot, null);
                    saveOnConfigSet.SetValue(configFile, false, null);
                }
            }

            public void SeedSelectedItem()
            {
                amount.pos = SeedPosition;
                amount.rot = SeedRotation;
                amount.scale = SeedScale;
                ApplyPositionAndRotation(SeedPosition, SeedRotation);
                transform.localScale = SeedScale;
                Check(PoseNear(SeedPosition, SeedRotation, SeedScale), "临时测试道具已建立可辨认的非默认变换基准", new
                {
                    position = V(amount.pos),
                    rotation = V(amount.rot),
                    scale = V(amount.scale)
                });
            }

            public void CheckSeedReadback()
            {
                Check(PoseNear(SeedPosition, SeedRotation, SeedScale), "Studio 帧更新后仍读回临时变换基准", TransformEvidence());
            }

            public void InvokeClear(TransformKind kind)
            {
                var method = GetMethod(pluginType, "PerformClearTransformStudio", PrivateInstance);
                object mode = Enum.Parse(method.GetParameters()[0].ParameterType, kind.ToString());
                method.Invoke(plugin, new object[] { mode, new[] { guide } });
            }

            public void CheckCleared(TransformKind kind)
            {
                bool passed = kind == TransformKind.Move ? PoseNear(Vector3.zero, SeedRotation, SeedScale) :
                    kind == TransformKind.Rotate ? PoseNear(SeedPosition, Vector3.zero, SeedScale) :
                    PoseNear(SeedPosition, SeedRotation, Vector3.one);
                Check(passed && CanUndoNow(), "Alt+" + Key(kind) + " 清除所选对象的" + KindName(kind), TransformEvidence());
            }

            public void Undo()
            {
                var undo = GetMethod(undoManager.GetType(), "Undo", BindingFlags.Instance | BindingFlags.Public);
                undo.Invoke(undoManager, null);
            }

            public void Redo()
            {
                var redo = GetMethod(undoManager.GetType(), "Redo", BindingFlags.Instance | BindingFlags.Public);
                redo.Invoke(undoManager, null);
            }

            public void CheckUndoRestoresSeed(TransformKind kind)
            {
                Check(PoseNear(SeedPosition, SeedRotation, SeedScale) && CanRedoNow(), "" + KindName(kind) + " 原生撤销恢复测试基准", TransformEvidence());
            }

            public void CheckRedoRestoresClear(TransformKind kind)
            {
                bool passed = kind == TransformKind.Move ? PoseNear(Vector3.zero, SeedRotation, SeedScale) :
                    kind == TransformKind.Rotate ? PoseNear(SeedPosition, Vector3.zero, SeedScale) :
                    PoseNear(SeedPosition, SeedRotation, Vector3.one);
                Check(passed && CanUndoNow(), KindName(kind) + " 原生重做恢复清除值", TransformEvidence());
            }

            public void CheckSecondUndoRestoresSeed(TransformKind kind)
            {
                Check(PoseNear(SeedPosition, SeedRotation, SeedScale) && CanRedoNow(), KindName(kind) + " 二次撤销恢复测试基准", TransformEvidence());
            }

            public void Restore()
            {
                RestoreSafely("selectedItem", RestoreSelectedItem);
                RestoreSafely("pivotConfig", () => configValue.SetValue(pivotEntry, originalPivot, null));
                RestoreSafely("saveOnConfigSet", () => saveOnConfigSet.SetValue(configFile, originalSaveOnConfigSet, null));
                RestoreSafely("guideWorkspace", RestoreGuideWorkspace);
                RestoreSafely("pluginFields", RestorePluginFields);
                RestoreSafely("cursor", RestoreCursor);
                RestoreSafely("undoRedoStacks", RestoreUndoAndRedo);
                restored = true;
            }

            public bool VerifyRestoration()
            {
                bool itemRestored = originalPose.Matches();
                bool configRestored = Equals(configValue.GetValue(pivotEntry, null), originalPivot) &&
                    Convert.ToBoolean(saveOnConfigSet.GetValue(configFile, null)) == originalSaveOnConfigSet &&
                    Sha(configPath) == configShaBefore;
                bool undoRestored = SameStack(undoField.GetValue(undoManager), undoEntries) &&
                    SameStack(redoField.GetValue(undoManager), redoEntries) && CanUndoNow() == originalCanUndo && CanRedoNow() == originalCanRedo;
                bool pluginRestored = Convert.ToInt32(GetField(pluginType, "_mode", PrivateInstance).GetValue(plugin)) == 0 &&
                    GetField(pluginType, "_constraint", PrivateInstance).GetValue(plugin).ToString() == originalConstraint &&
                    GetField(pluginType, "_space", PrivateInstance).GetValue(plugin).ToString() == originalSpace &&
                    GetField(pluginType, "_isAccessoryMode", PrivateInstance).GetValue(plugin).ToString() == originalIsAccessoryMode &&
                    GetField(pluginType, "_accessoryModeActive", PrivateInstance).GetValue(plugin).ToString() == originalAccessoryMode &&
                    PluginDictionariesMatch() && Equals(cursorModeField.GetValue(null), originalCursorMode);
                bool uiRestored = Cursor.visible == originalCursorVisible && Cursor.lockState == originalCursorLock &&
                    (guideWorkspace == null || guideWorkspace.activeSelf == guideWorkspaceActive.Value);
                string configShaAfter = Sha(configPath);
                runtimeState["restoration"] = new
                {
                    selectedItem = itemRestored,
                    pivotMode = Equals(configValue.GetValue(pivotEntry, null), originalPivot),
                    configAutosavePolicy = Convert.ToBoolean(saveOnConfigSet.GetValue(configFile, null)) == originalSaveOnConfigSet,
                    configFile = new { path = configPath, sha256Before = configShaBefore, sha256After = configShaAfter, unchanged = configShaAfter == configShaBefore },
                    undoStackRestored = SameStack(undoField.GetValue(undoManager), undoEntries),
                    redoStackRestored = SameStack(redoField.GetValue(undoManager), redoEntries),
                    undoFlagsRestored = CanUndoNow() == originalCanUndo && CanRedoNow() == originalCanRedo,
                    pluginState = pluginRestored,
                    uiState = uiRestored,
                    cleanupErrors = CleanupErrors.ToArray()
                };
                var checkList = new CheckList(checks);
                checkList.Record(restored && itemRestored, "所选临时道具的位置、旋转、缩放和层级状态恢复", runtimeState["restoration"]);
                checkList.Record(configRestored, "TOHYK 支点预设和配置文件字节未改变", runtimeState["restoration"]);
                checkList.Record(undoRestored, "原生撤销与重做记录、按钮状态完整恢复", runtimeState["restoration"]);
                checkList.Record(pluginRestored && uiRestored && CleanupErrors.Count == 0, "TOHYK 内部空闲状态与 Studio 界面状态恢复", runtimeState["restoration"]);
                return itemRestored && configRestored && undoRestored && pluginRestored && uiRestored && CleanupErrors.Count == 0;
            }

            private void CapturePluginState(IEnumerable<string> names)
            {
                foreach (string name in names)
                {
                    object value = GetField(pluginType, name, PrivateInstance).GetValue(plugin);
                    if (value is Vector3) pluginVectors.Add(name, (Vector3)value);
                    else pluginValues.Add(name, value);
                }
            }

            private void CapturePluginDictionaries(IEnumerable<string> names)
            {
                foreach (string name in names)
                {
                    var dictionary = GetField(pluginType, name, PrivateInstance).GetValue(plugin) as IDictionary;
                    if (dictionary == null) throw new InvalidOperationException("无法快照 TOHYK 内部目标字典 " + name + "。");
                    pluginDictionaries.Add(name, dictionary);
                    pluginDictionaryContents.Add(name, dictionary.Cast<DictionaryEntry>().ToArray());
                }
            }

            private void RestoreSelectedItem()
            {
                amount.pos = originalPose.AmountPosition;
                amount.rot = originalPose.AmountRotation;
                amount.scale = originalPose.AmountScale;
                transform.localPosition = originalPose.LocalPosition;
                transform.localRotation = originalPose.LocalRotation;
                transform.localScale = originalPose.LocalScale;
            }

            private void RestoreGuideWorkspace()
            {
                if (guideWorkspace != null && guideWorkspaceActive.HasValue)
                    guideWorkspace.SetActive(guideWorkspaceActive.Value);
            }

            private void RestorePluginFields()
            {
                foreach (var pair in pluginDictionaries)
                {
                    IDictionary dictionary = pair.Value;
                    dictionary.Clear();
                    foreach (DictionaryEntry entry in pluginDictionaryContents[pair.Key]) dictionary.Add(entry.Key, entry.Value);
                }
                foreach (var pair in pluginVectors) GetField(pluginType, pair.Key, PrivateInstance).SetValue(plugin, pair.Value);
                foreach (var pair in pluginValues) GetField(pluginType, pair.Key, PrivateInstance).SetValue(plugin, pair.Value);
            }

            private void RestoreCursor()
            {
                Cursor.lockState = originalCursorLock;
                Cursor.visible = originalCursorVisible;
            }

            private void RestoreUndoAndRedo()
            {
                RestoreStack(undoField.GetValue(undoManager), undoEntries);
                RestoreStack(redoField.GetValue(undoManager), redoEntries);
                canUndoProperty.SetValue(undoManager, originalCanUndo, null);
                canRedoProperty.SetValue(undoManager, originalCanRedo, null);
            }

            private void RestoreSafely(string name, Action restore)
            {
                try { restore(); }
                catch (Exception error) { CleanupErrors.Add(new { part = name, error = error.ToString() }); }
            }

            private bool PluginDictionariesMatch()
            {
                foreach (var pair in pluginDictionaries)
                {
                    DictionaryEntry[] expected = pluginDictionaryContents[pair.Key];
                    DictionaryEntry[] actual = pair.Value.Cast<DictionaryEntry>().ToArray();
                    if (actual.Length != expected.Length) return false;
                    foreach (DictionaryEntry item in expected)
                    {
                        object value;
                        if (!pair.Value.Contains(item.Key) || !Equals((value = pair.Value[item.Key]), item.Value)) return false;
                    }
                }
                foreach (var pair in pluginVectors)
                    if (!Equals(GetField(pluginType, pair.Key, PrivateInstance).GetValue(plugin), pair.Value)) return false;
                foreach (var pair in pluginValues)
                    if (!Equals(GetField(pluginType, pair.Key, PrivateInstance).GetValue(plugin), pair.Value)) return false;
                return true;
            }

            private bool PoseNear(Vector3 position, Vector3 rotation, Vector3 scale)
            {
                return Near(amount.pos, position) && Near(amount.rot, rotation) && Near(amount.scale, scale) &&
                    TransformMatchesAmount(position, rotation, scale);
            }

            private bool TransformMatchesAmount(Vector3 position, Vector3 rotation, Vector3 scale)
            {
                Vector3 expectedPosition = guide.parent != null && guide.nonconnect ? guide.parent.TransformPoint(position) : position;
                Quaternion expectedRotation = guide.parent != null && guide.nonconnect ? guide.parent.rotation * Quaternion.Euler(rotation) : Quaternion.Euler(rotation);
                return Near(transform.position, expectedPosition) && Quaternion.Angle(transform.rotation, expectedRotation) < 0.06f && Near(transform.localScale, scale);
            }

            private void ApplyPositionAndRotation(Vector3 position, Vector3 rotation)
            {
                if (guide.parent != null && guide.nonconnect)
                {
                    transform.position = guide.parent.TransformPoint(position);
                    transform.rotation = guide.parent.rotation * Quaternion.Euler(rotation);
                }
                else
                {
                    transform.localPosition = position;
                    transform.localRotation = Quaternion.Euler(rotation);
                }
            }

            private bool CanUndoNow() { return Convert.ToBoolean(canUndoProperty.GetValue(undoManager, null)); }
            private bool CanRedoNow() { return Convert.ToBoolean(canRedoProperty.GetValue(undoManager, null)); }

            private object TransformEvidence()
            {
                return new
                {
                    objectName = target.treeNodeObject.textName,
                    key = target.objectInfo.dicKey,
                    amountPosition = V(amount.pos),
                    amountRotation = V(amount.rot),
                    amountScale = V(amount.scale),
                    localPosition = V(transform.localPosition),
                    localRotation = Q(transform.localRotation),
                    localScale = V(transform.localScale),
                    worldPosition = V(transform.position),
                    parentKey = guide.parent == null ? (int?)null : guide.parent.GetInstanceID(),
                    nonconnect = guide.nonconnect
                };
            }

            private void Check(bool passed, string name, object evidence)
            {
                new CheckList(checks).Add(passed, name, evidence);
                if (!passed) throw new InvalidOperationException("Studio 用户流程检查失败：" + name);
            }
        }

        private sealed class CheckList
        {
            private readonly IList<object> values;
            public CheckList(IList<object> output) { values = output; }
            public void Add(bool passed, string name, object evidence)
            {
                Record(passed, name, evidence);
                if (!passed) throw new InvalidOperationException("Studio 预检失败：" + name);
            }

            public void Record(bool passed, string name, object evidence)
            {
                values.Add(new { passed, name, evidence });
            }
        }

        private sealed class TransformState
        {
            private readonly GuideObject guide;
            private readonly Transform transform;
            public readonly Vector3 AmountPosition;
            public readonly Vector3 AmountRotation;
            public readonly Vector3 AmountScale;
            public readonly Vector3 LocalPosition;
            public readonly Quaternion LocalRotation;
            public readonly Vector3 LocalScale;
            private readonly Transform transformParent;
            private readonly Transform guideParent;
            private readonly bool nonconnect;
            private readonly bool enablePosition;
            private readonly bool enableRotation;
            private readonly bool enableScale;

            public TransformState(GuideObject sourceGuide, ChangeAmount amount)
            {
                guide = sourceGuide;
                transform = guide.transformTarget;
                AmountPosition = amount.pos;
                AmountRotation = amount.rot;
                AmountScale = amount.scale;
                LocalPosition = transform.localPosition;
                LocalRotation = transform.localRotation;
                LocalScale = transform.localScale;
                transformParent = transform.parent;
                guideParent = guide.parent;
                nonconnect = guide.nonconnect;
                enablePosition = guide.enablePos;
                enableRotation = guide.enableRot;
                enableScale = guide.enableScale;
            }

            public bool Matches()
            {
                return Near(guide.changeAmount.pos, AmountPosition) && Near(guide.changeAmount.rot, AmountRotation) &&
                    Near(guide.changeAmount.scale, AmountScale) && Near(transform.localPosition, LocalPosition) &&
                    Quaternion.Angle(transform.localRotation, LocalRotation) < 0.06f && Near(transform.localScale, LocalScale) &&
                    ReferenceEquals(transform.parent, transformParent) && ReferenceEquals(guide.parent, guideParent) &&
                    guide.nonconnect == nonconnect && guide.enablePos == enablePosition && guide.enableRot == enableRotation && guide.enableScale == enableScale;
            }
        }

        private static FieldInfo GetField(Type type, string name, BindingFlags flags)
        {
            var field = type.GetField(name, flags);
            if (field == null) throw new MissingFieldException(type.FullName, name);
            return field;
        }

        private static PropertyInfo GetProperty(Type type, string name, BindingFlags flags)
        {
            var property = type.GetProperty(name, flags);
            if (property == null) throw new MissingMemberException(type.FullName, name);
            return property;
        }

        private static MethodInfo GetMethod(Type type, string name, BindingFlags flags)
        {
            var method = type.GetMethod(name, flags);
            if (method == null) throw new MissingMethodException(type.FullName, name);
            return method;
        }

        private static void RestoreStack(object stack, IList<object> expectedTopFirst)
        {
            var type = stack.GetType();
            GetMethod(type, "Clear", BindingFlags.Instance | BindingFlags.Public).Invoke(stack, null);
            var push = type.GetMethods(BindingFlags.Instance | BindingFlags.Public).Single(method => method.Name == "Push" && method.GetParameters().Length == 1);
            for (int index = expectedTopFirst.Count - 1; index >= 0; index--)
                push.Invoke(stack, new[] { expectedTopFirst[index] });
        }

        private static List<object> SnapshotStack(object stack)
        {
            return ((IEnumerable)stack).Cast<object>().ToList();
        }

        private static bool SameStack(object stack, IList<object> expectedTopFirst)
        {
            if (stack == null || expectedTopFirst == null) return false;
            object[] actual = ((IEnumerable)stack).Cast<object>().ToArray();
            return actual.Length == expectedTopFirst.Count && actual.Select((value, index) => ReferenceEquals(value, expectedTopFirst[index])).All(value => value);
        }

        private static string KindName(TransformKind kind)
        {
            switch (kind)
            {
                case TransformKind.Move: return "位置";
                case TransformKind.Rotate: return "旋转";
                default: return "缩放";
            }
        }

        private static string Key(TransformKind kind)
        {
            switch (kind)
            {
                case TransformKind.Move: return "G";
                case TransformKind.Rotate: return "R";
                default: return "S";
            }
        }

        private static string Sha(string path)
        {
            using (var stream = File.OpenRead(path))
            using (var hash = SHA256.Create())
                return BitConverter.ToString(hash.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        }

        private static bool ExactBits(Vector3 first, Vector3 second)
        {
            return Bits(first.x) == Bits(second.x) && Bits(first.y) == Bits(second.y) && Bits(first.z) == Bits(second.z);
        }

        private static bool Near(Vector3 first, Vector3 second)
        {
            return (first - second).sqrMagnitude <= 0.00000001f * Mathf.Max(1f, second.sqrMagnitude);
        }

        private static int Bits(float value)
        {
            return BitConverter.ToInt32(BitConverter.GetBytes(value), 0);
        }

        private static float[] V(Vector3 value) { return new[] { value.x, value.y, value.z }; }
        private static float[] Q(Quaternion value) { return new[] { value.x, value.y, value.z, value.w }; }
    }
}
