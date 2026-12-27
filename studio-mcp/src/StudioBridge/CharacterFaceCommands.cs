using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using Studio;
using UnityEngine;

namespace StudioMcp.Bridge
{
#if KKS
    internal static class CharacterFaceCommands
    {
        private static void Ready(OCIChar character)
        {
            if (!character.charInfo.loadEnd) throw new InvalidOperationException("Wait for the character to finish loading.");
        }

        private static int Integer(JToken token, string name)
        {
            if (token == null || token.Type != JTokenType.Integer || (long)token < 0 || (long)token > int.MaxValue)
                throw new ArgumentException(name + " must be a non-negative integer.");
            return (int)token;
        }

        private static bool Boolean(JToken token, string name)
        {
            if (token == null || token.Type != JTokenType.Boolean) throw new ArgumentException(name + " must be a boolean.");
            return (bool)token;
        }

        private static float Unit(JToken token, string name)
        {
            var value = SceneCommands.Number(token);
            if (value < 0 || value > 1) throw new ArgumentException(name + " must be in 0..1.");
            return value;
        }

        private static int[] EyeIds(OCIChar character)
            => character.charInfo.lstCtrl.GetCategoryInfo(ChaListDefine.CategoryNo.cha_eyeset).Keys.OrderBy(x => x).ToArray();

        internal static JObject Catalog(OCIChar character)
        {
            Ready(character);
            return new JObject { ["objectId"] = character.objectInfo.dicKey,
                ["eyebrowPatterns"] = new JArray(Enumerable.Range(0, character.charInfo.eyebrowCtrl.GetMaxPtn())),
                ["eyePatterns"] = new JArray(EyeIds(character)),
                ["mouthPatterns"] = new JArray(Enumerable.Range(0, character.charInfo.mouthCtrl.GetMaxPtn())),
                ["eyeModes"] = new JObject { ["front"] = 0, ["camera"] = 1, ["away"] = 2, ["fixed"] = 3, ["target"] = 4 },
                ["neckModes"] = new JObject { ["front"] = 0, ["camera"] = 1, ["animation"] = 3, ["fixed"] = 4 },
                ["note"] = "Pattern IDs come from this loaded character, not invented emotion labels. Reinspect after replacing the head or installed assets." };
        }

        internal static JObject Face(OCIChar character)
        {
            Ready(character);
            var c = character.charInfo;
            return new JObject { ["objectId"] = character.objectInfo.dicKey,
                ["eyebrowPattern"] = c.GetEyebrowPtn(), ["eyePattern"] = c.GetEyesPtn(), ["mouthPattern"] = c.GetMouthPtn(),
                ["eyesOpen"] = c.fileStatus.eyesOpenMax, ["blink"] = c.GetEyesBlinkFlag(),
                ["mouthOpen"] = character.oiCharInfo.mouthOpen, ["lipSync"] = character.oiCharInfo.lipSync,
                ["effectiveMouthRate"] = c.mouthCtrl.FixedRate,
                ["note"] = "Saved controls, not instantaneous eyelid/viseme measurements. Blink, native voice lip sync, Timeline or expression plugins can drive the rendered face. No driver is silently disabled." };
        }

        internal static JObject SetFace(OCIChar character, JObject args)
        {
            Ready(character);
            var keys = new[] { "eyebrowPattern", "eyePattern", "mouthPattern", "eyesOpen", "blink", "mouthOpen", "lipSync" };
            if (!keys.Any(k => args[k] != null)) throw new ArgumentException("Supply at least one face control.");
            int? brow = null, eye = null, mouth = null;
            if (args["eyebrowPattern"] != null)
            {
                brow = Integer(args["eyebrowPattern"], "eyebrowPattern");
                if (brow >= character.charInfo.eyebrowCtrl.GetMaxPtn()) throw new ArgumentException("Unknown eyebrowPattern; inspect character_face_catalog.");
            }
            if (args["eyePattern"] != null)
            {
                eye = Integer(args["eyePattern"], "eyePattern");
                if (!EyeIds(character).Contains(eye.Value)) throw new ArgumentException("Unknown eyePattern; inspect character_face_catalog.");
            }
            if (args["mouthPattern"] != null)
            {
                mouth = Integer(args["mouthPattern"], "mouthPattern");
                if (mouth >= character.charInfo.mouthCtrl.GetMaxPtn()) throw new ArgumentException("Unknown mouthPattern; inspect character_face_catalog.");
            }
            float? eyesOpen = args["eyesOpen"] == null ? (float?)null : Unit(args["eyesOpen"], "eyesOpen");
            float? mouthOpen = args["mouthOpen"] == null ? (float?)null : Unit(args["mouthOpen"], "mouthOpen");
            bool? blink = args["blink"] == null ? (bool?)null : Boolean(args["blink"], "blink");
            bool? lipSync = args["lipSync"] == null ? (bool?)null : Boolean(args["lipSync"], "lipSync");
            var before = Face(character);
            if (brow.HasValue) character.charInfo.ChangeEyebrowPtn(brow.Value, false);
            if (eye.HasValue) character.charInfo.ChangeEyesPtn(eye.Value, false);
            if (mouth.HasValue) character.charInfo.ChangeMouthPtn(mouth.Value, false);
            if (blink.HasValue) character.ChangeBlink(blink.Value);
            if (eyesOpen.HasValue) character.ChangeEyesOpen(eyesOpen.Value);
            if (lipSync.HasValue) character.ChangeLipSync(lipSync.Value);
            if (mouthOpen.HasValue) character.ChangeMouthOpen(mouthOpen.Value);
            var after = Face(character);
            foreach (var key in keys.Where(k => args[k] != null))
                if (!EqualControl(args[key], after[key])) throw new InvalidOperationException("Native face readback differs for " + key + "; inspect before retrying.");
            return new JObject { ["before"] = before, ["after"] = after, ["renderSettled"] = false,
                ["persistence"] = "Native character/Studio fields; save with scene_checkpoint." };
        }

        private static bool EqualControl(JToken expected, JToken actual)
            => expected.Type == JTokenType.Float || expected.Type == JTokenType.Integer
                ? Math.Abs((double)expected - (double)actual) < 0.00001 : JToken.DeepEquals(expected, actual);

        internal static JObject Gaze(OCIChar character)
        {
            Ready(character);
            var look = character.lookAtInfo;
            return new JObject { ["objectId"] = character.objectInfo.dicKey,
                ["eyeMode"] = character.charInfo.GetLookEyesPtn(), ["neckMode"] = character.charInfo.GetLookNeckPtn(),
                ["targetLocal"] = look == null ? null : SceneCommands.Json(look.guideObject.changeAmount.pos),
                ["targetWorld"] = look == null ? null : SceneCommands.Json(look.target.position),
                ["targetActive"] = look != null && look.active,
                ["eyeTargetBound"] = look != null && character.charInfo.eyeLookCtrl.target == look.target,
                ["fkEnabled"] = character.oiCharInfo.enableFK, ["ikEnabled"] = character.oiCharInfo.enableIK,
                ["note"] = "Target is a saved guide position, not a continuously tracked character. Fixed mode freezes the current native orientation; a checkpoint is needed to restore exact fixed angles. FK/IK, Timeline and gaze plugins can override the rendered head/eyes." };
        }

        internal static JObject SetGaze(OCIChar character, JObject args)
        {
            Ready(character);
            int? eyes = args["eyeMode"] == null ? (int?)null : Integer(args["eyeMode"], "eyeMode");
            int? neck = args["neckMode"] == null ? (int?)null : Integer(args["neckMode"], "neckMode");
            if (eyes.HasValue && eyes > 4) throw new ArgumentException("eyeMode must be 0..4.");
            if (neck.HasValue && !new[] { 0, 1, 3, 4 }.Contains(neck.Value)) throw new ArgumentException("neckMode must be 0, 1, 3 or 4, as in Studio's native UI.");
            Vector3? position = args["target"] == null ? (Vector3?)null : SceneCommands.Vector(args["target"]);
            if (!eyes.HasValue && !neck.HasValue && !position.HasValue) throw new ArgumentException("Supply an eyeMode, neckMode or target.");
            if (args["space"] != null && args["space"].Type != JTokenType.String) throw new ArgumentException("space must be local or world.");
            var space = (string)args["space"] ?? "local";
            if (space != "local" && space != "world") throw new ArgumentException("space must be local or world.");
            if (position.HasValue)
            {
                if ((eyes ?? character.charInfo.GetLookEyesPtn()) != 4) throw new ArgumentException("A target requires eyeMode=4 (target mode).");
                var look = character.lookAtInfo;
                if (look == null || !ReferenceEquals(look.guideObject.changeAmount, character.oiCharInfo.lookAtTarget.changeAmount))
                    throw new InvalidOperationException("The native eye target is not bound to saved character data.");
            }
            var before = Gaze(character);
            if (position.HasValue)
            {
                if (space == "world") character.lookAtInfo.guideObject.SetWorldPos(position.Value);
                else character.lookAtInfo.guideObject.changeAmount.pos = position.Value;
            }
            if (eyes.HasValue) character.ChangeLookEyesPtn(eyes.Value);
            if (neck.HasValue) character.ChangeLookNeckPtn(neck.Value);
            var after = Gaze(character);
            if (eyes.HasValue && (int)after["eyeMode"] != eyes.Value || neck.HasValue && (int)after["neckMode"] != neck.Value)
                throw new InvalidOperationException("Native gaze readback differs; inspect before retrying.");
            return new JObject { ["before"] = before, ["after"] = after, ["renderSettled"] = false,
                ["persistence"] = "Native gaze modes and LookAtTargetInfo guide; save with scene_checkpoint." };
        }
    }
#endif
}
