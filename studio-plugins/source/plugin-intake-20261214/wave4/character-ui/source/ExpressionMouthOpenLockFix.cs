using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Security.Cryptography;
using BepInEx;
using BepInEx.Bootstrap;
using HarmonyLib;

namespace Codex.CharacterUi
{
    [BepInPlugin("codex.expressioncontrol.mouthopenlock", "ExpressionControl Mouth Open Lock Fix", "1.0.0")]
    [BepInProcess("CharaStudio")]
    [BepInProcess("KoikatsuSunshine")]
    [BepInDependency("ExpressionControl", "0.3.0.11")]
    public sealed class ExpressionMouthOpenLockFix : BaseUnityPlugin
    {
        internal const string OriginalHash = "2eadbdff5ebf5533becdfb7affa6cb6d45d62969c26c45c7f96164b0ebf39f87";
        private Harmony harmony;

        private void Awake()
        {
            var original = Chainloader.PluginInfos["ExpressionControl"].Instance.GetType().Assembly;
            string hash;
            using (var stream = File.OpenRead(original.Location))
            using (var sha = SHA256.Create()) hash = BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
            if (hash != OriginalHash)
            {
                Logger.LogError("Mouth-open fix skipped because the installed ExpressionControl hash changed.");
                return;
            }
            var target = original.GetType("ExpressionControl.ExpressionControl+FemaleData", true).GetMethod("CheckExpression");
            harmony = new Harmony("codex.expressioncontrol.mouthopenlock");
            harmony.Patch(target, transpiler: new HarmonyMethod(typeof(ExpressionMouthOpenLockFix), nameof(Transpiler)));
            Logger.LogInfo("ExpressionControl mouth openness now reads lockMouthOpen in CheckExpression.");
        }

        public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var owner = original.DeclaringType;
            var patternLock = owner.GetField("lockMouthPtn");
            var openLock = owner.GetField("lockMouthOpen");
            var reads = code.Where(instruction => instruction.opcode == OpCodes.Ldfld &&
                Equals(instruction.operand, patternLock)).ToArray();
            if (reads.Length != 2 || openLock == null || code.Count(instruction => instruction.opcode == OpCodes.Ldfld &&
                Equals(instruction.operand, owner.GetField("coMouthOpenSlide"))) != 1)
                throw new InvalidOperationException("ExpressionControl CheckExpression has an unsupported mouth-lock IL shape.");
            int branchStart = code.FindIndex(instruction => instruction.opcode == OpCodes.Ldfld &&
                Equals(instruction.operand, owner.GetField("coMouthOpenSlide")));
            if (code.IndexOf(reads[0]) >= branchStart || code.IndexOf(reads[1]) <= branchStart)
                throw new InvalidOperationException("ExpressionControl mouth-pattern/open branches changed order.");
            reads[1].operand = openLock;
            return code;
        }

        private void OnDestroy()
        {
            harmony?.UnpatchSelf();
        }
    }
}
