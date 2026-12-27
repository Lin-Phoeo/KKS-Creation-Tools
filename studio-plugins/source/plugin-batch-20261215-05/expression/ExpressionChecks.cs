using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Bootstrap;
using Studio;

public sealed partial class BatchHarness
{
    static bool FaceNear(float a, float b) => Math.Abs(a - b) < 0.0001f;

    static void FaceField(object obj, string key, object value)
    {
        obj.GetType().GetField(key, All).SetValue(obj, value);
    }

    void RequireExpressionActor()
    {
        Require(actor is OCICharFemale && actor.charInfo != null && !actor.voiceCtrl.isPlay &&
            Studio.Studio.Instance.dicObjectCtrl.Values.Contains(actor), "Need the idle temporary Studio female");
    }

    struct Mouth129
    {
        public int pattern;
        public float open;

        public Mouth129(int pattern, float open) { this.pattern = pattern; this.open = open; }
        public Mouth129(object cache) : this((int)ReadField(cache, "mouthPtn"), (float)ReadField(cache, "mouthOpen")) { }

        public void Restore(object cache)
        {
            FaceField(cache, "mouthPtn", pattern);
            FaceField(cache, "mouthOpen", open);
        }

        public bool Matches(Mouth129 other) => pattern == other.pattern && FaceNear(open, other.open);
    }

    sealed class Sample129
    {
        public readonly Mouth129 native, target, realtime;
        public readonly float studio, fixedRate, max;
        public readonly byte tongue;
        public readonly bool lockOpen, lockPattern;

        public Sample129(OCIChar character, object data)
        {
            var c = character.charInfo;
            native = new Mouth129(c.GetMouthPtn(), c.GetMouthOpenMax());
            target = new Mouth129(ReadField(data, "expression"));
            realtime = new Mouth129(ReadField(data, "expressionRealtime"));
            studio = character.oiCharInfo.mouthOpen;
            fixedRate = c.mouthCtrl.FixedRate;
            max = c.mouthCtrl.OpenMax;
            tongue = c.fileStatus.tongueState;
            lockOpen = (bool)ReadField(data, "lockMouthOpen");
            lockPattern = (bool)ReadField(data, "lockMouthPtn");
        }

        public bool Matches(Mouth129 expected, Mouth129 goal) => native.Matches(expected) &&
            realtime.Matches(expected) && target.Matches(goal) && FaceNear(studio, expected.open) &&
            FaceNear(fixedRate, expected.open) && FaceNear(max, expected.open);

        public bool Restored(Sample129 old) => native.Matches(old.native) && target.Matches(old.target) &&
            realtime.Matches(old.realtime) && FaceNear(studio, old.studio) && FaceNear(fixedRate, old.fixedRate) &&
            FaceNear(max, old.max) && tongue == old.tongue && lockOpen == old.lockOpen && lockPattern == old.lockPattern;
    }

    IEnumerator Check129()
    {
        RequireExpressionActor();
        var info = Chainloader.PluginInfos["ExpressionControl"];
        var controller = ReadField(info.Instance, "inst");
        Require(controller is UnityEngine.Behaviour active && active.isActiveAndEnabled &&
            (bool)ReadField(controller, "isStudio"), "129 Studio controller unavailable");
        var gui = ReadField(controller, "gui");
        Require(gui == null || !(bool)ReadField(gui, "show"), "129 close the editor to avoid overwriting the target");
        controller.GetType().GetMethod("UpdateFemale", All).Invoke(controller, null);
        var data = ((IList)ReadField(controller, "femaleList")).Cast<object>().SingleOrDefault(
            entry => ReferenceEquals(ReadField(entry, "ociFemale"), actor));
        var c = actor.charInfo;
        Require(data != null && ReferenceEquals(ReadField(data, "female"), c) &&
            (int)ReadField(data, "maxMouthPtn") > 1 && !(bool)ReadField(data, "programValid") &&
            !(bool)ReadField(data, "lockExpression") && !(bool)ReadField(data, "ignoreMouthLoad") &&
            !(bool)ReadField(data, "ignoreMouthOpen") && ReadField(data, "coMouthOpenSlide") == null,
            "129 requires registered idle actor with available mouth controls");
        var set = data.GetType().GetMethod("SetPart", All);
        var change = data.GetType().GetMethod("ChangeOpen", All);
        var part = Enum.Parse(set.GetParameters()[0].ParameterType, "mouth");
        Sample129 Sample() => new Sample129(actor, data);
        var before = Sample();
        var goal = new Mouth129(before.native.pattern == 0 ? 1 : 0, before.studio > .5f ? .2f : .7f);
        var external = new Mouth129(before.native.pattern, goal.open > .5f ? .1f : .8f);
        var cases = new List<object>();
        bool passed = true;
        try
        {
            foreach (bool lockOpen in new[] { true, false })
            {
                FaceField(data, "lockMouthOpen", lockOpen);
                FaceField(data, "lockMouthPtn", !lockOpen);
                set.Invoke(data, new object[] { part, goal.pattern });
                change.Invoke(data, new object[] { part, goal.open });
                yield return Settle(2);
                var start = Sample();
                // Change native channels only. The plugin setters also update both caches.
                c.ChangeMouthPtn(external.pattern, false);
                c.ChangeMouthOpenMax(external.open);
                actor.ChangeMouthOpen(external.open);
                var injected = Sample();
                yield return Settle(3);
                var after = Sample();
                var expected = lockOpen ? new Mouth129(external.pattern, goal.open)
                                        : new Mouth129(goal.pattern, external.open);
                bool ok = start.Matches(goal, goal) && injected.native.Matches(external) &&
                    FaceNear(injected.studio, external.open) && FaceNear(injected.fixedRate, external.open) &&
                    injected.target.Matches(goal) && injected.realtime.Matches(goal) &&
                    after.lockOpen == lockOpen && after.lockPattern == !lockOpen && after.Matches(expected, goal);
                cases.Add(new { lockOpen, expected, start, injected, after, ok });
                passed &= ok;
            }
        }
        finally
        {
            FaceField(data, "lockMouthOpen", before.lockOpen);
            FaceField(data, "lockMouthPtn", before.lockPattern);
            before.target.Restore(ReadField(data, "expression"));
            before.realtime.Restore(ReadField(data, "expressionRealtime"));
            c.ChangeMouthPtn(before.native.pattern, false);
            c.ChangeTongueState(before.tongue);
            c.ChangeMouthOpenMax(before.native.open);
            actor.ChangeMouthOpen(before.studio);
            c.mouthCtrl.FixedRate = before.fixedRate;
            c.mouthCtrl.OpenMax = before.max;
        }
        yield return Settle(2);
        var restored = Sample();
        Check(passed && restored.Restored(before), "129 independent mouth pattern and openness locks + restore",
            new { version = info.Metadata.Version.ToString(), fixLoaded = Chainloader.PluginInfos.ContainsKey(
                "codex.expressioncontrol.mouthopenlock"), before, goal, external, cases, restored });
    }

    static bool SameSnapshot154(object before, object after)
    {
        foreach (var field in before.GetType().GetFields(All))
        {
            if (field.IsStatic) continue;
            var left = field.GetValue(before);
            var right = field.GetValue(after);
            if (field.Name == "look")
            {
                if (!SameSnapshot154(left, right)) return false;
            }
            else if (left is float value)
            {
                if (!(Math.Abs(value - (float)right) <= .001f)) return false;
            }
            else if (!Equals(left, right)) return false;
        }
        return true;
    }

    IEnumerator Check154()
    {
        RequireExpressionActor();
        var info = Chainloader.PluginInfos["kks.studio.expressionstudio"];
        var assembly = info.Instance.GetType().Assembly;
        Type Part(string name) => assembly.GetType("KKS_ExpressionStudio." + name, true);
        var applier = Part("Applier");
        var snapshot = Part("Snapshot");
        var read = snapshot.GetMethod("Read", All);
        var write = snapshot.GetMethod("Write", All);
        var apply = applier.GetMethod("ApplyPreset", All);
        var forget = applier.GetMethod("Forget", All);
        var args = new object[] { actor };
        object Read() => read.Invoke(null, args);
        var applied = (IDictionary)applier.GetField("Applied", All).GetValue(null);
        var pinned = (IDictionary)applier.GetField("Pinned", All).GetValue(null);
        var owned = (HashSet<OCIChar>)applier.GetField("KkpeOwned", All).GetValue(null);
        Require(write != null && forget != null && apply != null && apply.GetParameters().Length == 7 &&
            !applied.Contains(actor) && !pinned.Contains(actor) && !owned.Contains(actor) &&
            !(bool)applier.GetMethod("IsBusy", All).Invoke(null, args) &&
            !(bool)Part("SeqPlayer").GetMethod("IsPlaying", All).Invoke(null, args),
            "154 needs an unassigned actor without transition, face pin or sequence");

        var before = Read();
        var c = actor.charInfo;
        var tongue = c.fileStatus.tongueState;
        float fixedRate = c.mouthCtrl.FixedRate;
        float eye = c.GetEyesOpenMax() > .5f ? .28f : .82f;
        float mouth = actor.oiCharInfo.mouthOpen > .5f ? .16f : .74f;
        string id = "batch154-" + Guid.NewGuid().ToString("N");
        var preset = Activator.CreateInstance(Part("Preset"));
        FaceField(preset, "id", id);
        FaceField(preset, "eyeOpen", eye);
        FaceField(preset, "mouthOpen", mouth);
        bool matched = false;
        object evidence = null;
        try
        {
            // Zero fade, no undo, immediate blend, no KKPE reset.
            apply.Invoke(null, new object[] { actor, preset, 0f, false, true, false, false });
            yield return Settle(3);
            var after = Read();
            var native = new { eyes = c.GetEyesOpenMax(), mouthOpen = actor.oiCharInfo.mouthOpen,
                fixedMouth = c.mouthCtrl.FixedRate };
            matched = (string)applied[actor] == id && FaceNear((float)ReadField(after, "eyeOpen"), eye) &&
                FaceNear((float)ReadField(after, "mouthOpen"), mouth) && FaceNear(native.eyes, eye) &&
                FaceNear(native.mouthOpen, mouth) && FaceNear(native.fixedMouth, mouth);
            evidence = new { version = info.Metadata.Version.ToString(), id, actualId = applied[actor],
                eye, mouth, before, after, native };
        }
        finally
        {
            try
            {
                write.Invoke(null, new object[] { actor, before, false });
                c.ChangeTongueState(tongue);
                c.mouthCtrl.FixedRate = fixedRate;
            }
            finally
            {
                if ((string)applied[actor] == id) forget.Invoke(null, args);
            }
        }
        yield return Settle(2);
        var restored = Read();
        bool released = !applied.Contains(actor);
        bool recovered = SameSnapshot154(before, restored) && c.fileStatus.tongueState == tongue &&
            FaceNear(c.mouthCtrl.FixedRate, fixedRate);
        Check(matched && released && recovered, "154 temporary preset applied, released and restored",
            new { matched, released, recovered, evidence, restored });
    }
}
