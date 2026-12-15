using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using AAAAAAAAAAAA;
using BepInEx;
using BepInEx.Bootstrap;
using KKAPI.Studio;
using MessagePack;
using Studio;
using UnityEngine;
using A12 = AAAAAAAAAAAA.AAAAAAAAAAAA;

namespace Wave4Z19
{
    public sealed class AcceptanceCheck
    {
        public string Name;
        public bool Passed;
    }

    public sealed class AcceptanceResult
    {
        public int Selection = 134;
        public string Status = "precondition-failed";
        public string StartedUtc = DateTime.UtcNow.ToString("o");
        public string FinishedUtc;
        public string PluginSha256;
        public string PluginMvid;
        public int Coordinate;
        public int ZeroBasedAccessorySlot;
        public string CharacterRelativeBonePath;
        public bool OperationCompleted;
        public bool MutationStarted;
        public bool RestorationVerified;
        public string TargetBoneHash;
        public string ParentBeforeName;
        public int SiblingBefore;
        public float FollowTranslationDistance;
        public float FollowPositionError;
        public float FollowRotationDegrees;
        public float FollowRotationErrorDegrees;
        public List<AcceptanceCheck> Checks = new List<AcceptanceCheck>();
        public List<string> Errors = new List<string>();
        public List<string> RestorationErrors = new List<string>();
    }

    // Call synchronously on Unity's main thread. No yield occurs while scratch state is installed.
    public static class A12Acceptance
    {
        public const string ExpectedPluginSha256 =
            "719de4368fd883a5bd2e68127d11e1421f10bced4a1c54905d29d0b7096122d6";
        public const string ExpectedPluginMvid = "714b6c15-312e-4938-b496-60daff3c942a";
        private const BindingFlags InternalStatic = BindingFlags.Static | BindingFlags.NonPublic;
        private const BindingFlags InternalInstance = BindingFlags.Instance | BindingFlags.NonPublic;
        private static bool running;

        public static AcceptanceResult Run(OCIChar actor, int zeroBasedAccessorySlot,
            string characterRelativeBonePath)
        {
            var result = new AcceptanceResult
            {
                ZeroBasedAccessorySlot = zeroBasedAccessorySlot,
                CharacterRelativeBonePath = characterRelativeBonePath
            };
            if (running)
            {
                result.Errors.Add("A12 验收正在执行，请等待本次操作完成。");
                result.FinishedUtc = DateTime.UtcNow.ToString("o");
                return result;
            }

            Snapshot snapshot = null;
            running = true;
            try
            {
                Require(result, "Studio 已就绪", StudioAPI.InsideStudio && StudioAPI.StudioLoaded);
                var studio = Studio.Studio.Instance;
                Require(result, "验收角色属于当前 Studio 场景", actor != null && actor.charInfo != null &&
                    studio != null && studio.dicObjectCtrl != null &&
                    studio.dicObjectCtrl.Values.Any(value => ReferenceEquals(value, actor)));
                VerifyIdentity(result);
                var controller = actor.charInfo.GetComponent<CardDataController>();
                Require(result, "角色的 A12 控制器已就绪", controller != null &&
                    !(bool)Field("loading").GetValue(controller));
                Require(result, "当前衣装一致", controller.CurrentCoordinate != null &&
                    (int)controller.CurrentCoordinate.Value == actor.charInfo.fileStatus.coordinateType);
                result.Coordinate = (int)controller.CurrentCoordinate.Value;

                var accessories = actor.charInfo.objAccessory;
                Require(result, "指定饰品槽位已佩戴饰品", accessories != null &&
                    zeroBasedAccessorySlot >= 0 && zeroBasedAccessorySlot < accessories.Length &&
                    accessories[zeroBasedAccessorySlot] != null);
                var accessory = accessories[zeroBasedAccessorySlot].transform;
                result.ParentBeforeName = accessory.parent == null ? null : accessory.parent.name;
                result.SiblingBefore = accessory.GetSiblingIndex();
                Require(result, "已明确指定角色内的目标骨骼", !string.IsNullOrWhiteSpace(characterRelativeBonePath));
                var target = actor.charInfo.transform.Find(characterRelativeBonePath);
                var body = actor.charInfo.objBodyBone;
                Require(result, "目标属于角色身体骨架", target != null && body != null &&
                    (target == body.transform || target.IsChildOf(body.transform)));
                Require(result, "挂接不会形成循环", target != accessory && !target.IsChildOf(accessory));
                Require(result, "目标属于身体骨骼而非饰品子树", !accessories.Any(value => value != null &&
                    (target == value.transform || target.IsChildOf(value.transform))));
                Require(result, "目标父级与原父级不同", accessory.parent != target);
                Require(result, "原父级在本角色内", accessory.parent != null &&
                    (accessory.parent == actor.charInfo.transform || accessory.parent.IsChildOf(actor.charInfo.transform)));

                // PerformBoneUpdate creates a legacy dummy only for this specific combination.
                Require(result, "目标不会触发旧版动态骨骼占位节点", target.childCount != 0 ||
                    (FindAncestralComponent<DynamicBone_Ver01>(target) == null &&
                     FindAncestralComponent<DynamicBone_Ver02>(target) == null));
                var dynamicBone = FindAncestralComponent<DynamicBone>(target);
                Require(result, "动态骨骼排除列表可恢复", dynamicBone == null || dynamicBone.m_Exclusions != null);
                var buildTree = Method("BuildStudioTree");
                var applyData = Method("ApplyStudioData");
                snapshot = new Snapshot(controller, accessory, target, dynamicBone);

                result.MutationStarted = true;
                snapshot.InstallScratchState();
                buildTree.Invoke(null, new object[] { controller });
                Require(result, "原插件已建立饰品与目标骨骼索引",
                    controller.dicTfBones.ContainsKey(accessory) && controller.dicTfBones.ContainsKey(target));
                var targetBone = controller.dicTfBones[target];
                result.TargetBoneHash = targetBone.Hash;
                controller.customAccParents[result.Coordinate] = new Dictionary<int, string>
                {
                    { zeroBasedAccessorySlot, targetBone.Hash }
                };

                var root = (Bone)applyData.Invoke(null, new object[] { controller });
                var accessoryBone = controller.dicTfBones[accessory];
                Require(result, "原插件的 Studio 挂接入口已生效", root != null && accessory.parent == target &&
                    ReferenceEquals(accessoryBone.parent, targetBone) &&
                    targetBone.children.Count(value => ReferenceEquals(value, accessoryBone)) == 1 &&
                    controller.customAccParents[result.Coordinate][zeroBasedAccessorySlot] == targetBone.Hash);
                Require(result, "挂接后的局部变换符合原插件行为", accessory.localPosition.Equals(Vector3.zero) &&
                    accessory.localRotation.Equals(Quaternion.identity) &&
                    accessory.localScale.Equals(snapshot.AccessoryScale));

                var positionBefore = accessory.position;
                target.localPosition += new Vector3(0.013f, 0.017f, -0.009f);
                result.FollowTranslationDistance = Vector3.Distance(positionBefore, accessory.position);
                result.FollowPositionError = Vector3.Distance(accessory.position, target.position);
                Require(result, "饰品跟随目标骨骼平移", result.FollowTranslationDistance > 0.0000001f &&
                    result.FollowPositionError < 0.00001f);
                var rotationBefore = accessory.rotation;
                target.localRotation *= Quaternion.Euler(7f, 10f, 5f);
                result.FollowRotationDegrees = Quaternion.Angle(rotationBefore, accessory.rotation);
                result.FollowRotationErrorDegrees = Quaternion.Angle(accessory.rotation, target.rotation);
                Require(result, "饰品跟随目标骨骼转动", result.FollowRotationDegrees > 0.5f &&
                    result.FollowRotationErrorDegrees < 0.01f &&
                    Vector3.Distance(accessory.position, target.position) < 0.00001f);
                Require(result, "当前衣装的饰品数据保持原值", snapshot.NativeAccessoryUnchanged());
                Require(result, "原有 A12 挂接记录保持原值", snapshot.OriginalParentsUnchanged());
                result.OperationCompleted = true;
            }
            catch (Exception error)
            {
                result.Errors.Add(Describe(error));
            }
            finally
            {
                if (snapshot != null)
                {
                    snapshot.Restore(result.RestorationErrors);
                    result.RestorationVerified = result.RestorationErrors.Count == 0;
                }
                result.Status = result.MutationStarted && !result.RestorationVerified ? "restoration-failed" :
                    result.OperationCompleted && result.RestorationVerified && result.Errors.Count == 0 ? "pass" :
                    result.MutationStarted ? "failed" : "precondition-failed";
                result.FinishedUtc = DateTime.UtcNow.ToString("o");
                running = false;
            }
            return result;
        }

        private static void VerifyIdentity(AcceptanceResult result)
        {
            RequirePlugin(result, "starstorm.aaaaaaaaaaaa", new Version(1, 2, 3, 11));
            var info = Chainloader.PluginInfos["starstorm.aaaaaaaaaaaa"];
            Require(result, "A12 实例及版本匹配", ReferenceEquals(info.Instance, A12.Instance) &&
                info.Metadata.Version.ToString() == "1.2.3.11" && A12.Instance != null && A12.Instance.isActiveAndEnabled);
            var location = typeof(A12).Assembly.Location;
            Require(result, "加载模块与插件记录指向同一文件",
                string.Equals(Path.GetFullPath(location), Path.GetFullPath(info.Location), StringComparison.OrdinalIgnoreCase));
            result.PluginSha256 = Sha(File.ReadAllBytes(location));
            Require(result, "A12 现装文件哈希匹配", result.PluginSha256 == ExpectedPluginSha256);
            result.PluginMvid = typeof(A12).Module.ModuleVersionId.ToString();
            Require(result, "A12 已加载模块身份匹配", result.PluginMvid == ExpectedPluginMvid);
            RequirePlugin(result, "marco.kkapi", null);
            RequirePlugin(result, "marco.MoreAccParents", new Version(2, 0, 1));
            RequirePlugin(result, "Fix_DynamicBones", new Version(22, 0, 2));
            RequirePlugin(result, "KKABMX.Core", new Version(5, 2, 2));
            Require(result, "未加载互斥的 AAAPK 插件", !Chainloader.PluginInfos.ContainsKey("madevil.kk.AAAPK"));
        }

        private static void RequirePlugin(AcceptanceResult result, string guid, Version minimum)
        {
            PluginInfo info;
            Require(result, "插件已加载 " + guid, Chainloader.PluginInfos.TryGetValue(guid, out info) &&
                info.Instance != null && (minimum == null || info.Metadata.Version >= minimum));
        }

        private static void Require(AcceptanceResult result, string name, bool passed)
        {
            result.Checks.Add(new AcceptanceCheck { Name = name, Passed = passed });
            if (!passed) throw new InvalidOperationException(name);
        }

        private static MethodInfo Method(string name)
        {
            var method = typeof(A12).GetMethod(name, InternalStatic, null,
                new[] { typeof(CardDataController) }, null);
            if (method == null || method.ReturnType != typeof(Bone))
                throw new MissingMethodException(typeof(A12).FullName, name);
            return method;
        }

        private static FieldInfo Field(string name)
        {
            var field = typeof(CardDataController).GetField(name, InternalInstance);
            if (field == null) throw new MissingFieldException(typeof(CardDataController).FullName, name);
            return field;
        }

        private static T FindAncestralComponent<T>(Transform root) where T : Component
        {
            while (root.parent != null)
            {
                var component = root.parent.GetComponent<T>();
                if (component != null) return component;
                if (root.parent.GetComponent<ChaControl>() != null || root.parent.GetComponent<ChaAccessoryComponent>() != null)
                    break;
                root = root.parent;
            }
            return null;
        }

        private static string Sha(byte[] bytes)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
        }

        private static string Describe(Exception error)
        {
            var invocation = error as TargetInvocationException;
            if (invocation != null && invocation.InnerException != null) error = invocation.InnerException;
            return error.GetType().Name + " " + error.Message;
        }

        private sealed class TransformState
        {
            internal readonly Transform Transform;
            internal readonly Transform Parent;
            internal readonly Vector3 Position;
            internal readonly Quaternion Rotation;
            internal readonly Vector3 Scale;
            internal readonly int Sibling;
            internal readonly bool Changed;

            internal TransformState(Transform transform)
            {
                Transform = transform;
                Parent = transform.parent;
                Position = transform.localPosition;
                Rotation = transform.localRotation;
                Scale = transform.localScale;
                Sibling = transform.GetSiblingIndex();
                Changed = transform.hasChanged;
            }

            internal bool Matches()
            {
                return Transform != null && Transform.parent == Parent && Transform.GetSiblingIndex() == Sibling &&
                    Transform.localPosition.Equals(Position) && Transform.localRotation.Equals(Rotation) &&
                    Transform.localScale.Equals(Scale) && Transform.hasChanged == Changed;
            }

            internal void RestorePose()
            {
                if (Transform.parent != Parent) Transform.SetParent(Parent, false);
                Transform.localPosition = Position;
                Transform.localRotation = Rotation;
                Transform.localScale = Scale;
            }
        }

        private sealed class Snapshot
        {
            private readonly CardDataController controller;
            private readonly TransformState accessory;
            private readonly TransformState target;
            private readonly TransformState[] transforms;
            private readonly Dictionary<int, Dictionary<int, string>> parents;
            private readonly Dictionary<Transform, Bone> transformBones;
            private readonly Dictionary<string, Bone> hashBones;
            private readonly List<AAAPKParentRule> aaapk;
            private readonly Bone pony;
            private readonly object root;
            private readonly object loading;
            private readonly int coordinate;
            private readonly ChaFileAccessory nativeAccessory;
            private readonly byte[] nativeBytes;
            private readonly byte[] parentBytes;
            private readonly byte[] aaapkBytes;
            private readonly DynamicBone dynamicBone;
            private readonly List<Transform> exclusions;
            private readonly Transform[] exclusionContents;

            internal Vector3 AccessoryScale { get { return accessory.Scale; } }

            internal Snapshot(CardDataController controller, Transform accessory, Transform target, DynamicBone dynamicBone)
            {
                this.controller = controller;
                this.accessory = new TransformState(accessory);
                this.target = new TransformState(target);
                transforms = controller.transform.GetComponentsInChildren<Transform>(true)
                    .Select(value => new TransformState(value)).ToArray();
                parents = controller.customAccParents;
                transformBones = controller.dicTfBones;
                hashBones = controller.dicHashBones;
                aaapk = controller.listAAAPKData;
                pony = A12.ponyBone;
                root = Field("chaRoot").GetValue(controller);
                loading = Field("loading").GetValue(controller);
                coordinate = (int)controller.CurrentCoordinate.Value;
                nativeAccessory = controller.ChaControl.nowCoordinate.accessory;
                nativeBytes = MessagePackSerializer.Serialize(nativeAccessory);
                parentBytes = MessagePackSerializer.Serialize(parents);
                aaapkBytes = MessagePackSerializer.Serialize(aaapk);
                this.dynamicBone = dynamicBone;
                if (dynamicBone != null)
                {
                    exclusions = dynamicBone.m_Exclusions;
                    exclusionContents = exclusions.ToArray();
                }
            }

            internal void InstallScratchState()
            {
                controller.customAccParents = new Dictionary<int, Dictionary<int, string>>();
                controller.dicTfBones = new Dictionary<Transform, Bone>();
                controller.dicHashBones = new Dictionary<string, Bone>();
            }

            internal bool NativeAccessoryUnchanged()
            {
                return ReferenceEquals(controller.ChaControl.nowCoordinate.accessory, nativeAccessory) &&
                    nativeBytes.SequenceEqual(MessagePackSerializer.Serialize(nativeAccessory));
            }

            internal bool OriginalParentsUnchanged()
            {
                return parentBytes.SequenceEqual(MessagePackSerializer.Serialize(parents));
            }

            internal void Restore(List<string> errors)
            {
                Attempt(errors, "恢复目标骨骼", target.RestorePose);
                Attempt(errors, "恢复饰品父级及变换", accessory.RestorePose);
                Attempt(errors, "恢复饰品同级顺序", delegate { accessory.Transform.SetSiblingIndex(accessory.Sibling); });
                Attempt(errors, "恢复动态骨骼排除列表", delegate
                {
                    if (dynamicBone == null) return;
                    dynamicBone.m_Exclusions = exclusions;
                    exclusions.Clear();
                    exclusions.AddRange(exclusionContents);
                });
                Attempt(errors, "恢复原有 A12 数据引用", delegate
                {
                    controller.customAccParents = parents;
                    controller.dicTfBones = transformBones;
                    controller.dicHashBones = hashBones;
                    controller.listAAAPKData = aaapk;
                    A12.ponyBone = pony;
                    Field("chaRoot").SetValue(controller, root);
                    Field("loading").SetValue(controller, loading);
                });
                Attempt(errors, "恢复变换标记", delegate
                {
                    foreach (var transform in transforms) transform.Transform.hasChanged = transform.Changed;
                });
                Attempt(errors, "逐项核对恢复后的状态", delegate
                {
                    if (!controller.transform.GetComponentsInChildren<Transform>(true)
                        .SequenceEqual(transforms.Select(value => value.Transform)) || transforms.Any(value => !value.Matches()))
                        throw new InvalidOperationException("角色层级、同级顺序、局部变换或变换标记未完全恢复。");
                    if (!ReferenceEquals(controller.customAccParents, parents) ||
                        !ReferenceEquals(controller.dicTfBones, transformBones) ||
                        !ReferenceEquals(controller.dicHashBones, hashBones) ||
                        !ReferenceEquals(controller.listAAAPKData, aaapk) || !ReferenceEquals(A12.ponyBone, pony) ||
                        !ReferenceEquals(Field("chaRoot").GetValue(controller), root) ||
                        !Equals(Field("loading").GetValue(controller), loading))
                        throw new InvalidOperationException("A12 原始引用未完全恢复。");
                    if (!OriginalParentsUnchanged() || !aaapkBytes.SequenceEqual(MessagePackSerializer.Serialize(aaapk)) ||
                        !NativeAccessoryUnchanged() || coordinate != (int)controller.CurrentCoordinate.Value ||
                        coordinate != controller.ChaControl.fileStatus.coordinateType)
                        throw new InvalidOperationException("挂接记录、AAAPK 数据、原生饰品数据或衣装发生变化。");
                    if (dynamicBone != null && (!ReferenceEquals(dynamicBone.m_Exclusions, exclusions) ||
                        !exclusions.SequenceEqual(exclusionContents)))
                        throw new InvalidOperationException("动态骨骼排除列表未完全恢复。");
                });
            }

            private static void Attempt(List<string> errors, string stage, Action action)
            {
                try { action(); }
                catch (Exception error) { errors.Add(stage + " " + Describe(error)); }
            }
        }
    }
}
