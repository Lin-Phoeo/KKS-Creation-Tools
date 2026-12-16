using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using BepInEx.Bootstrap;
using BreastPhysicsController;
using HarmonyLib;
using Studio;
using UnityEngine;

namespace Wave4.PhysicsControllers
{
    public static class PhysicsControllerChecks
    {
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const string Guid120 = "com.snw.bepinex.breastphysicscontroller";
        const string Guid127 = "com.freelancer604.munerestoration";
        static readonly string[] ControllerFields = { "paramCustom", "paramBackup", "_enabled", "changedInfo", "changedControllerEnabled", "endInitLoad" };
        static readonly string[] CoefficientFields = { "IsRotationCalc", "Damping", "Elasticity", "Stiffness", "Inert" };
        const string ObserverOwner = "local.wave4.physicscontrollers.passive";
        static readonly FieldInfo ParticleField = typeof(DynamicBone_Ver02).GetField("Particles", Any);
        static Dictionary<DynamicBone_Ver02, Probe> solverSamples;

        sealed class Probe
        {
            internal readonly int Index;
            internal readonly string Name;
            internal readonly List<float> Samples = new List<float>();

            internal Probe(DynamicBone_Ver02 bone, string name)
            {
                Name = name;
                var pattern = bone.Patterns[0];
                Index = pattern.Params.FindIndex(value => value.Name == name);
                Require(Index >= 0 && pattern.Params.Count(value => value.Name == name) == 1 && Index < pattern.ParticlePtns.Count,
                    "120 缺少唯一参数节点或粒子模板 " + name);
            }
        }

        static void ObserveSolver(DynamicBone_Ver02 __instance, bool __runOriginal)
        {
            Probe probe;
            if (!__runOriginal || solverSamples == null || !solverSamples.TryGetValue(__instance, out probe)) return;
            var particles = ParticleField.GetValue(__instance) as List<DynamicBone_Ver02.Particle>;
            if (particles == null || probe.Index >= particles.Count || __instance.PtnNo != 0) return;
            var node = particles[probe.Index];
            if (node != null && node.ParentIndex >= 0 && node.refTrans != null && node.refTrans.name == probe.Name)
                probe.Samples.Add(node.Damping);
        }

        sealed class Coefficients
        {
            readonly object target;
            readonly FieldInfo[] fields;
            readonly object[] values;

            public Coefficients(object target)
            {
                this.target = target;
                fields = CoefficientFields.Select(name => target.GetType().GetField(name, Any)).ToArray();
                values = fields.Select(field => field.GetValue(target)).ToArray();
            }
            public bool Matches() { return fields.Select((field, i) => Equals(field.GetValue(target), values[i])).All(value => value); }
            public IEnumerable<string> Differences(int i){
                for(int j=0;j<fields.Length;j++) if(!Equals(fields[j].GetValue(target),values[j])) yield return target.GetType().Name+"["+i+"]."+fields[j].Name+" "+values[j]+" => "+fields[j].GetValue(target);
            }
            public bool IsTarget(object value) { return ReferenceEquals(target, value); }
            public void Restore() { for (int i = 0; i < fields.Length; i++) fields[i].SetValue(target, values[i]); }
        }

        sealed class BoneState
        {
            internal readonly DynamicBone_Ver02 Bone;
            internal readonly ChaInfo.DynamicBoneKind Kind;
            readonly Vector3 gravity, force;
            readonly Vector3[] patternGravity;
            readonly int pattern;
            readonly List<DynamicBone_Ver02.Particle> particles;
            readonly Coefficients[] coefficients;
            readonly ChaControl owner;

            public BoneState(ChaInfo.DynamicBoneKind kind, ChaControl owner)
            {
                Kind = kind;
                this.owner = owner;
                Bone = owner.getDynamicBoneBust(kind);
                Require(Bone != null, "120 缺少物理组件 " + kind);
                gravity = Bone.Gravity;
                force = Bone.Force;
                pattern = Bone.PtnNo;
                patternGravity = Bone.Patterns.Select(value => value.Gravity).ToArray();
                particles = (List<DynamicBone_Ver02.Particle>)ParticleField.GetValue(Bone);
                Require(particles != null && particles.Count > 0 && pattern >= 0 && pattern < Bone.Patterns.Count &&
                    Bone.Patterns[pattern].ParticlePtns.Count == particles.Count, "120 尚未完成粒子初始化 " + kind);
                coefficients = Targets().Select(value => new Coefficients(value)).ToArray();
            }
            IEnumerable<object> Targets()
            {
                return Bone.Patterns.SelectMany(value => value.Params.Cast<object>().Concat(value.ParticlePtns.Cast<object>()))
                    .Concat(particles.Cast<object>());
            }
            bool SameTargets()
            {
                if (owner == null || Bone == null || !ReferenceEquals(owner.getDynamicBoneBust(Kind), Bone) ||
                    Bone.Patterns.Count != patternGravity.Length || !ReferenceEquals(ParticleField.GetValue(Bone), particles)) return false;
                var targets = Targets().ToArray();
                return targets.Length == coefficients.Length && coefficients.Select((value, i) => value.IsTarget(targets[i])).All(value => value);
            }
            public object Differences(){return new {kind=Kind.ToString(), same=SameTargets(), pattern, current=Bone.PtnNo, gravity, liveGravity=Bone.Gravity, force, liveForce=Bone.Force, template=patternGravity[0], now=Bone.Patterns[0].Gravity, fields=coefficients.SelectMany((v,i)=>v.Differences(i)).Take(30).ToArray()};}
            public bool Matches()
            {
                return SameTargets() && Bone.PtnNo == pattern && Bone.Gravity.Equals(gravity) && Bone.Force.Equals(force) &&
                    Bone.Patterns.Count == patternGravity.Length && Bone.Patterns.Select((value, i) => value.Gravity.Equals(patternGravity[i])).All(value => value) &&
                    coefficients.All(value => value.Matches());
            }
            public void Restore()
            {
                Require(SameTargets(), "物理组件或粒子在检查过程中被替换");
                if (Bone.PtnNo != pattern) Require(Bone.setPtn(pattern, true), "无法恢复物理模式");
                for (int i = 0; i < patternGravity.Length; i++) Bone.Patterns[i].Gravity = patternGravity[i];
                foreach (var value in coefficients) value.Restore();
                Bone.Gravity = gravity;
                Bone.Force = force;
            }
        }

        static string Sha(string path)
        {
            using (var stream = File.OpenRead(path))
            using (var hash = SHA256.Create())
                return BitConverter.ToString(hash.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        }
        static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
        static IEnumerator Frames(int frames) { for (int i = 0; i < frames; i++) yield return new WaitForEndOfFrame(); }
        static IEnumerator Sample(string stage, float expected, IDictionary<string, object> result, Action<bool, string, object> check)
        {
            yield return Frames(5);
            var values=solverSamples.Select(pair=>new {
                name=pair.Value.Name,pattern=pair.Key.PtnNo,
                parameter=pair.Key.Patterns[0].Params[pair.Value.Index].Damping,
                template=pair.Key.Patterns[0].ParticlePtns[pair.Value.Index].Damping,
                particle=((List<DynamicBone_Ver02.Particle>)ParticleField.GetValue(pair.Key))[pair.Value.Index].Damping,
                callbacks=pair.Value.Samples.Count
            }).ToArray();
            result[stage]=new {expected,values};
            check(values.Length==2 && values.All(x=>Mathf.Approximately(x.parameter,expected)&&Mathf.Approximately(x.template,expected)),"120 bilateral damping parameters and templates "+stage,result[stage]);
        }
        static FieldInfo Field(object target, string name) { return target.GetType().GetField(name, Any); }
        static IEnumerable<object> FkTargets(OCIChar actor)
        {
            return ((IEnumerable)typeof(FKCtrl).GetField("listBones", Any).GetValue(actor.fkCtrl)).Cast<object>();
        }
        static int BoneId(object target) { return (int)target.GetType().GetProperty("boneID", Any).GetValue(target, null); }

        public static void CheckMune(OCIChar actor, Action<bool, string, object> check, IDictionary<string, object> result)
        {
            var targets = FkTargets(actor).ToArray();
            int count = (int)typeof(FKCtrl).GetProperty("count", Any).GetValue(actor.fkCtrl, null);
            check(count == targets.Length, "127 原生 FK 列表长度与 count 一致", new { count, targets = targets.Length });
            foreach (int key in new[] { 900, 901 })
            {
                string name = key == 900 ? "cf_s_bust00_L" : "cf_s_bust00_R";
                var guides = actor.listBones.Where(value => value.boneID == key).ToArray();
                var matching = targets.Where(value => BoneId(value) == key).ToArray();
                Require(guides.Length == 1 && matching.Length == 1, "127 自动注入节点缺失或重复 " + key);
                var guide = guides[0].guideObject;
                OIBoneInfo stored;
                bool native = actor.oiCharInfo.bones.TryGetValue(key, out stored) && guide != null && guide.transformTarget != null &&
                    guide.transformTarget.name == name && guide.transformTarget.GetComponentInParent<ChaControl>() == actor.charInfo &&
                    ReferenceEquals(Field(matching[0], "gameObject").GetValue(matching[0]), guide.transformTarget.gameObject) &&
                    ReferenceEquals(Field(matching[0], "changeAmount").GetValue(matching[0]), stored.changeAmount) &&
                    ReferenceEquals(guide.changeAmount, stored.changeAmount);
                check(native, "127 自动注入 FK 节点、角色归属和原生保存对象一致", new { key, name });
            }
            result["muneChecks"] = "automatic registration and native object linkage only; historical native pose save and cold readback are referenced separately";
        }

        /// <summary>Call on the Unity main thread with a host-created, clothed temporary actor.</summary>
        public static IEnumerator Run(OCIChar actor, Action<bool, string, object> check, IDictionary<string, object> report,
            string expected120, string expected127)
        {
            var result = new Dictionary<string, object> { ["status"] = "running", ["runtime"] = "host driven" };
            report["physicsControllers120_127"] = result;
            var hostCheck = check;
            check = (ok, message, data) =>
            {
                if (!ok) result["status"] = "failed";
                hostCheck(ok, message, data);
                Require(ok, message);
            };
            Require(System.Diagnostics.Process.GetCurrentProcess().ProcessName == "CharaStudio", "检查必须由现有 Studio 主线程宿主调用");
            Require(actor != null && actor.charInfo != null && actor.charInfo.loadEnd && actor.treeNodeObject != null &&
                actor.treeNodeObject.textName.StartsWith("TEMP ", StringComparison.Ordinal) &&
                global::Studio.Studio.Instance.dicObjectCtrl.Values.Contains(actor), "需要宿主创建且仍存活的临时角色");
            Require(!string.IsNullOrEmpty(expected120) && !string.IsNullOrEmpty(expected127), "必须传入本次批准检查的两个 DLL 的完整 SHA256");
            foreach (var pair in new[] { new { Guid = Guid120, Sha = expected120 }, new { Guid = Guid127, Sha = expected127 } })
            {
                var plugin = Chainloader.PluginInfos[pair.Guid];
                string actual = Sha(plugin.Instance.GetType().Assembly.Location);
                check(string.Equals(actual, pair.Sha, StringComparison.OrdinalIgnoreCase), "插件精确身份 " + pair.Guid,
                    new { sha256 = actual, version = plugin.Metadata.Version.ToString() });
            }
            yield return Frames(3);
            var controller = actor.charInfo.GetComponent<ParamCharaController>();
            Require(controller != null && controller.enabled && controller.paramCustom != null &&
                (bool)Field(controller, "endInitLoad").GetValue(controller) && !controller.changedControllerEnabled &&
                !controller.changedInfo.forceChanged && !controller.changedInfo.changedEnabled && !controller.changedInfo.changedParam,
                "120 控制器初始化未稳定或有待处理编辑");
            Require(controller.GetNowBustWear() == ParamCharaController.ParamsKind.Tops, "本检查需要保持上装穿着的临时角色");
            CheckMune(actor, check, result);
            var fields = ControllerFields.Select(name => Field(controller, name)).ToArray();
            var values = fields.Select(field => field.GetValue(controller)).ToArray();
            var bones = new[] { ChaInfo.DynamicBoneKind.BreastL, ChaInfo.DynamicBoneKind.BreastR, ChaInfo.DynamicBoneKind.HipL, ChaInfo.DynamicBoneKind.HipR }
                .Select(kind => new BoneState(kind, actor.charInfo)).ToArray();
            var defaultParameters = ParamCharaController.defaultParam;
            var failures = new List<string>();
            var restoredToEntry = new List<string>();
            var solver = typeof(DynamicBone_Ver02).GetMethod("UpdateParticles1", Any);
            var observer = typeof(PhysicsControllerChecks).GetMethod(nameof(ObserveSolver), Any);
            Require(solver != null && solverSamples == null &&
                Harmony.GetPatchInfo(solver)?.Postfixes.Any(value => value.owner == ObserverOwner) != true,
                "求解器观察器已存在或原生入口缺失");
            var harmony = new Harmony(ObserverOwner);
            bool pluginRestored = false, cleanupOk = false, completed = false;
            try
            {
                var left = bones[0].Bone;
                var right = bones[1].Bone;
                var leftProbe = new Probe(left, "cf_j_bust02_L");
                var rightProbe = new Probe(right, "cf_j_bust02_R");
                solverSamples = new Dictionary<DynamicBone_Ver02, Probe> { [left] = leftProbe, [right] = rightProbe };
                harmony.Patch(solver, postfix: new HarmonyMethod(observer));
                result["entryEnabled"]=controller.Enabled;
                controller.Enabled=false;
                yield return Frames(12);
                Require(!controller.Enabled && !controller.changedControllerEnabled,"Controller did not disable");
                var native=bones.Select(value=>new BoneState(value.Kind,actor.charInfo)).ToArray();
                result["nativeDamping"]=new[]{left.Patterns[0].Params[leftProbe.Index].Damping,right.Patterns[0].Params[rightProbe.Index].Damping};
                yield return Frames(4);
                check(native.All(v=>v.Matches()),"Native baseline stable before edit",result["nativeDamping"]);
                var editable = controller.paramCustom.Clone();
                foreach (var value in editable.GetAllBustParameters()) value.enabled = false;
                editable.paramHip.enabled = false;
                var coordinate = controller.GetNowCoordinate();
                var target = editable.paramBust[coordinate][ParamCharaController.ParamsKind.Tops];
                target.enabled = true;
                var rightNode = right.Patterns[0].Params[rightProbe.Index];
                float leftBaseline = left.Patterns[0].Params[leftProbe.Index].Damping;
                rightNode.Damping = leftBaseline <= 0.96f ? leftBaseline + 0.02f : leftBaseline - 0.02f;
                right.Patterns[0].ParticlePtns[rightProbe.Index].Damping = rightNode.Damping;
                ((List<DynamicBone_Ver02.Particle>)ParticleField.GetValue(right))[rightProbe.Index].Damping=rightNode.Damping;
                var baseline = bones.Select(value => new BoneState(value.Kind, actor.charInfo)).ToArray();
                float before = target.paramBones[leftProbe.Name].Damping;
                Require(before >= 0 && before <= 1 && rightNode.Damping != leftBaseline, "120 基线阻尼超出可检查范围");
                float expected = before <= 0.96f ? before + 0.015f : before - 0.015f;
                result["sentinel"] = new { leftBaseline, rightBaseline = rightNode.Damping };
                controller.paramCustom = editable;
                controller.Enabled = true;
                yield return Sample("baseline", before, result, check);
                target.paramBones[leftProbe.Name].Damping = expected;
                controller.changedInfo.SetInfo(coordinate, ParamCharaController.ParamsKind.Tops, false, true);
                yield return Sample("edited", expected, result, check);
                bool applied = solverSamples.All(pair => pair.Key.Patterns[0].Params[pair.Value.Index].Damping.Equals(expected) &&
                    ((List<DynamicBone_Ver02.Particle>)ParticleField.GetValue(pair.Key))[pair.Value.Index].Damping.Equals(expected));
                check(applied && before != expected && !controller.changedControllerEnabled && !controller.changedInfo.changedParam,
                    "120 编辑状态经正常 LateUpdate 应用到左右动态骨", new { before, expected });
                result["disableFrame"]=Time.frameCount;
                controller.Enabled = false;
                bool asymmetricRestored=false;
                var frameTrace = new List<object>();
                for (int frame = 0; frame < 12; frame++)
                {
                    yield return null;
                    var leftBone = bones[0].Bone;
                    var rightBone = bones[1].Bone;
                    object backup = Field(controller, "paramBackup").GetValue(controller);
                    if(!controller.changedControllerEnabled && baseline.All(v=>v.Matches()))asymmetricRestored=true;
                    frameTrace.Add(new
                    {
                        frame = frame + 1,
                        enabled = controller.Enabled,
                        componentEnabled = controller.enabled,
                        controllerChanged = controller.changedControllerEnabled,
                        forceChanged = controller.changedInfo.forceChanged,
                        wearChanged = controller.changedInfo.changedEnabled,
                        paramChanged = controller.changedInfo.changedParam,
                        endInitLoad = Field(controller, "endInitLoad").GetValue(controller),
                        backupBust = backup.GetType().GetProperty("backupedBust",Any).GetValue(backup,null),
                        left = new { damping = ((List<DynamicBone_Ver02.Particle>)ParticleField.GetValue(leftBone))[leftProbe.Index].Damping, parameter = leftBone.Patterns[0].Params[leftProbe.Index].Damping },
                        right = new { damping = ((List<DynamicBone_Ver02.Particle>)ParticleField.GetValue(rightBone))[rightProbe.Index].Damping, parameter = rightBone.Patterns[0].Params[rightProbe.Index].Damping }
                    });
                }
                result["frameTrace"] = frameTrace;
                result["afterDisable"] = native.Take(2).Select(value => value.Differences()).ToArray();
                check(asymmetricRestored,"Independent asymmetric values restored on release",null);
                var changed = native.Where(value => !value.Matches()).Select(value => value.Kind.ToString()).ToArray();
                pluginRestored = changed.Length == 0;
                result["pluginRestorePassed"] = pluginRestored;
                check(pluginRestored, "120 原生重算后恢复到未启用时的参数、模板及运行粒子系数", new { changed });

                completed = true;
            }
            finally
            {
                solverSamples = null;
                try { harmony.UnpatchSelf(); }
                catch (Exception error) { failures.Add("solver observer " + error.Message); }
                for (int i = 0; i < fields.Length; i++)
                    try { fields[i].SetValue(controller, values[i]); }
                    catch (Exception error) { failures.Add(fields[i].Name + " " + error.Message); }
                foreach (var value in bones)
                {
                    try
                    {
                        if (value.Matches()) continue;
                        value.Restore();
                        restoredToEntry.Add(value.Kind.ToString());
                    }
                    catch (Exception error) { failures.Add(value.Kind + " " + error.Message); }
                }
                cleanupOk = failures.Count == 0 && bones.All(value => value.Matches()) &&
                    fields.Select((field, i) => Equals(field.GetValue(controller), values[i])).All(value => value) &&
                    ReferenceEquals(defaultParameters, ParamCharaController.defaultParam) &&
                    Harmony.GetPatchInfo(solver)?.Postfixes.Any(value => value.owner == ObserverOwner) != true;
                result["cleanup"] = new { restored = cleanupOk, restoredToEntry, failures, pluginRestorePassed = pluginRestored };
                if (!cleanupOk) result["status"] = "cleanup_failed";
                else result["status"] = completed && pluginRestored ? "restored_pending_frame_check" : "failed";
                check(cleanupOk, "检查退出时恢复原控制器引用、开关和四个物理组件系数", result["cleanup"]);
            }
            yield return Frames(3);
            bool stable = bones.All(value => value.Matches());
            result["status"] = completed && pluginRestored && cleanupOk && stable ? "pass" : "failed";
            check(stable, "120 恢复后跨帧系数保持", null);
        }

        public static object[] CaptureMuneGuides(OCIChar temporaryActor)
        {
            Require(temporaryActor != null && temporaryActor.charInfo != null && temporaryActor.treeNodeObject.textName.StartsWith("TEMP ", StringComparison.Ordinal),
                "需要宿主临时角色");
            var guides = new[] { 900, 901 }.Select(key => (object)temporaryActor.listBones.Single(value => value.boneID == key).guideObject).ToArray();
            var assembly = Chainloader.PluginInfos[Guid127].Instance.GetType().Assembly;
            var plugin = assembly.GetType("MuneRestoration.MuneRestorationPlugin", true);
            var tracked = (IDictionary)plugin.GetField("_trackedGuides", Any).GetValue(null);
            Require(!ReferenceEquals(guides[0], guides[1]) && guides.All(value => value != null && tracked.Contains(value) &&
                ReferenceEquals(Field(tracked[value], "ociChar").GetValue(tracked[value]), temporaryActor)),
                "127 两个待释放控制柄必须先由该角色持有且出现在跟踪表");
            return guides;
        }

        /// <summary>Call after the host has normally removed its temporary actor. This method only reads.</summary>
        public static bool MuneGuidesReleased(object[] originalGuides)
        {
            var assembly = Chainloader.PluginInfos[Guid127].Instance.GetType().Assembly;
            var plugin = assembly.GetType("MuneRestoration.MuneRestorationPlugin", true);
            var tracked = (IDictionary)plugin.GetField("_trackedGuides", Any).GetValue(null);
            return originalGuides.Length == 2 && originalGuides.All(value => !tracked.Contains(value));
        }
    }
}
