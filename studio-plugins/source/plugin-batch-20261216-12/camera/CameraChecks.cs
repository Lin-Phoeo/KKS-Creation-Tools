using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;
using BepInEx.Bootstrap;
using Studio;
using UnityEngine;

public sealed partial class BatchHarness
{
    IEnumerator Check224() => WithPov(CheckPerspective);
    IEnumerator Check238() => WithPov(CheckPovTimeline);
    IEnumerator Check244() => WithPov(CheckPovHeight);

    static object PovCall(object plugin, string name, params object[] args)
    {
        var type = plugin.GetType();
        var method = type.GetMethod(name, All) ?? throw new MissingMethodException(type.FullName, name);
        return method.Invoke(plugin, args);
    }

    static bool PovOff(object pov) => !(bool)ReadField(pov, "povEnabled") &&
        ReadField(pov, "chara") == null && ReadField(pov, "cam") == null;

    static bool PovOn(object pov, OCIChar target) => (bool)ReadField(pov, "povEnabled") &&
        ReadField(pov, "chara") == (object)target.charInfo && (Camera)ReadField(pov, "cam") == Camera.main;

    IEnumerator WithPov(Func<object, IEnumerator> test)
    {
        var pov = Chainloader.PluginInfos["bucky.kk.perspectivex"].Instance;
        var cam = Camera.main;
        Require(cam && pov && pov.isActiveAndEnabled && PovOff(pov), "PerspectiveX and main camera must be idle");
        Require(actor.charInfo && other.charInfo && actor.charInfo != other.charInfo &&
            actor.charInfo.objHeadBone && other.charInfo.objHeadBone, "Two distinct live characters required");
        if (Chainloader.PluginInfos.TryGetValue("OkatoDev.KKS_PovX", out var alternate))
        {
            var controller = alternate.Instance.GetType().Assembly.GetType("KK_PovX.Controller", true);
            Require(!(bool)controller.GetProperty("PoVToggled", All).GetValue(null, null) &&
                !(bool)controller.GetProperty("FreeRoamToggled", All).GetValue(null, null), "KKS_PovX owns camera");
        }

        var timeline = Chainloader.PluginInfos["com.joan6694.illusionplugins.timeline"].Instance;
        var tracks = (IDictionary)ReadField(timeline, "_interpolables");
        Require(!(bool)ReadField(timeline, "_isPlaying") && !tracks.Values.Cast<object>().Any(t =>
            (string)ReadField(t, "id") == "POVSwitch"), "Active timeline or existing POV track");
        var position = cam.transform.position;
        var rotation = cam.transform.rotation;
        float fov = cam.fieldOfView, near = cam.nearClipPlane;
        var control = (Behaviour)cam.GetComponent<CameraControl_Ver2>() ?? cam.GetComponent<Studio.CameraControl>();
        bool controlEnabled = control && control.enabled;
        var cursor = Cursor.lockState;
        bool visible = Cursor.visible;
        var heads = new[] { actor, other }.SelectMany(c => c.charInfo.objHead.GetComponentsInChildren<Renderer>(true))
            .ToDictionary(r => r, r => r.enabled);
        var height = Chainloader.PluginInfos["bucky.kk.perceptiveheightx"].Instance;
        var refs = (Dictionary<ChaControl, float>)ReadField(height, "_refHeights");
        var originalRefs = new Dictionary<ChaControl, float>(refs);
        var hud = new[] { "_lastPov", "_lastOther", "_wasPovActive", "_povLine", "_otherLine", "_hudRectValid" }
            .Select(name => height.GetType().GetField(name, All)).ToDictionary(field => field, field => field.GetValue(height));
        try
        {
            yield return test(pov);
            yield return new WaitForEndOfFrame();
            float positionError = Vector3.Distance(cam.transform.position, position);
            float rotationError = Quaternion.Angle(cam.transform.rotation, rotation);
            Check(PovOff(pov) && Mathf.Abs(cam.fieldOfView - fov) < .01f &&
                Mathf.Abs(cam.nearClipPlane - near) < .0001f && (!control || control.enabled == controlEnabled) &&
                positionError < .005f && rotationError < .1f &&
                heads.All(pair => pair.Key && pair.Key.enabled == pair.Value) &&
                ((IDictionary)ReadField(pov, "hiddenRenderers")).Count == 0,
                "POV released, camera and heads restored", new { cam.fieldOfView, cam.nearClipPlane, positionError, rotationError });
        }
        finally
        {
            try { if (!PovOff(pov)) PovCall(pov, "DisablePov"); }
            finally
            {
                foreach (var pair in heads) if (pair.Key) pair.Key.enabled = pair.Value;
                if (control) control.enabled = controlEnabled;
                if (cam)
                {
                    cam.fieldOfView = fov;
                    cam.nearClipPlane = near;
                    cam.transform.SetPositionAndRotation(position, rotation);
                }
                Cursor.lockState = cursor;
                Cursor.visible = visible;
                foreach (var c in new[] { actor.charInfo, other.charInfo })
                {
                    if (originalRefs.TryGetValue(c, out float cm)) refs[c] = cm;
                    else refs.Remove(c);
                }
                foreach (var pair in hud) pair.Key.SetValue(height, pair.Value);
            }
        }
    }

    IEnumerator CheckPerspective(object pov)
    {
        var first = (ChaControl)PovCall(pov, "FindPovCharacter");
        Require(first == actor.charInfo || first == other.charInfo, "Expected temporary POV character");
        var a = first == actor.charInfo ? actor : other;
        var b = a == actor ? other : actor;
        var headA = a.charInfo.objHead.GetComponentsInChildren<Renderer>(true).Where(r => r.enabled).ToArray();
        var headB = b.charInfo.objHead.GetComponentsInChildren<Renderer>(true).Where(r => r.enabled).ToArray();
        Require(headA.Length > 0 && headB.Length > 0 && (bool)PovCall(pov, "ShouldHideHead"), "Visible heads and head hiding required");
        PovCall(pov, "EnablePov");
        yield return new WaitForEndOfFrame();
        CheckPovView(pov, a, headA, headB);
        PovCall(pov, "SwitchTo", b.charInfo);
        yield return new WaitForEndOfFrame();
        CheckPovView(pov, b, headB, headA);
        PovCall(pov, "DisablePov");
    }

    void CheckPovView(object pov, OCIChar target, Renderer[] hidden, Renderer[] visible)
    {
        var cam = Camera.main;
        var head = target.charInfo.objHeadBone.transform;
        var eyes = (Vector3)PovCall(pov, "GetEyeMidpoint", target.charInfo, head);
        float up = (float)ReadField(ReadField(pov, "UpOffset"), "Value");
        float forward = (float)ReadField(ReadField(pov, "ForwardOffset"), "Value");
        var expected = eyes + head.rotation * new Vector3(0f, up, forward);
        float distance = Vector3.Distance(cam.transform.position, expected);
        Check(PovOn(pov, target) && (bool)ReadField(pov, "smoothPosInit") && distance < .02f &&
            hidden.All(r => !r.enabled) && visible.All(r => r.enabled), "Rendered POV follows eyes and hides only target head",
            new { target.objectInfo.dicKey, eyes, expected, actual = cam.transform.position, distance, hidden = hidden.Length });
    }

    IEnumerator CheckPovTimeline(object pov)
    {
        var plugin = Chainloader.PluginInfos["com.Alice317.TimelinePOVSwitchX"].Instance;
        var timeline = ReadField(plugin, "_timeline");
        var tracks = (IDictionary)ReadField(timeline, "_interpolables");
        var models = (IEnumerable)ReadField(timeline, "_interpolableModelsList");
        var model = models.Cast<object>().Single(m => (string)ReadField(m, "owner") == "TimelinePOVSwitchX" &&
            (string)ReadField(m, "id") == "POVSwitch");
        Require(tracks.Count == 0 && !(bool)ReadField(plugin, "timelinePlaying"), "Timeline must be empty and stopped");
        var assembly = timeline.GetType().Assembly;
        var track = Activator.CreateInstance(assembly.GetType("Timeline.Interpolable", true), null, model);
        var keys = (IDictionary)ReadField(track, "keyframes");
        var keyType = assembly.GetType("Timeline.Keyframe", true);
        float duration = (float)ReadField(timeline, "_duration");
        Require(duration > 0f, "Timeline duration");
        float step = duration / 6f;
        var targets = new[] { actor, other, actor, null };
        for (int i = 0; i < targets.Length; i++)
        {
            string value = (targets[i]?.objectInfo.dicKey ?? -1) + "|none|force1|mirror0";
            var text = new StringWriter();
            using (var writer = new XmlTextWriter(text))
            {
                writer.WriteStartElement("keyframe");
                PovCall(plugin, "WritePovValueToXml", "", writer, value);
                writer.WriteEndElement();
            }
            var xml = new XmlDocument();
            xml.LoadXml(text.ToString());
            var read = (string)PovCall(plugin, "ReadPovValueFromXml", "", xml.DocumentElement);
            Check(read == value, "POV key XML round trip", new { value, read });
            var key = Activator.CreateInstance(keyType, read, track, AnimationCurve.Linear(0, 0, 1, 1));
            keys.Add((i + 1) * step, key);
        }

        int hash = track.GetHashCode();
        float time = (float)ReadField(timeline, "_playbackTime");
        var start = timeline.GetType().GetField("_startTime", All);
        var oldStart = start.GetValue(timeline);
        var saved = new[] { "timelinePaused", "previousPlaybackTime", "playCallWasAlreadyPlaying" }
            .Select(name => plugin.GetType().GetField(name, All)).ToDictionary(f => f, f => f.GetValue(null));
        tracks.Add(hash, track);
        try
        {
            PovCall(timeline, "Seek", 0f);
            PovCall(timeline, "Play");
            Check((bool)ReadField(plugin, "timelinePlaying") && PovOff(pov), "Timeline play hook armed before first key");
            // Cross keys synchronously so frame time cannot skip an intermediate POV.
            foreach (int i in new[] { 0, 1, 0, 1, 2, 3 })
            {
                float seek = (i + 1.25f) * step;
                PovCall(timeline, "Seek", seek);
                var target = targets[i];
                var actual = (ChaControl)ReadField(pov, "chara");
                Check(Mathf.Approximately((float)ReadField(timeline, "_playbackTime"), seek) &&
                    (target == null ? PovOff(pov) : PovOn(pov, target)), "Timeline cursor applied POV key",
                    new { seek, key = i, expected = target?.objectInfo.dicKey, actual = actual ? (int?)actual.GetInstanceID() : null,
                        expectedInstance = target?.charInfo.GetInstanceID(), enabled = ReadField(pov, "povEnabled") });
            }
        }
        finally
        {
            tracks.Remove(hash);
            try
            {
                PovCall(timeline, "Pause");
                PovCall(timeline, "Seek", time);
            }
            finally
            {
                start.SetValue(timeline, oldStart);
                foreach (var pair in saved) pair.Key.SetValue(null, pair.Value);
            }
        }
        Check(tracks.Count == 0 && !(bool)ReadField(timeline, "_isPlaying") &&
            Mathf.Approximately((float)ReadField(timeline, "_playbackTime"), time), "Timeline track and cursor restored");
        yield break;
    }

    float PovHeightCm(object height, OCIChar target)
    {
        object[] args = { target.charInfo, 0f };
        bool ok = (bool)PovCall(height, "TryGetScaledHeightCm", args);
        float cm = (float)args[1];
        Require(ok && cm > 0f && !float.IsInfinity(cm), "Missing height for character " + target.objectInfo.dicKey);
        return cm;
    }

    float CheckHeightLines(object height, OCIChar viewer, OCIChar subject)
    {
        object[] args = { null };
        Check((bool)PovCall(height, "TryGetPovState", args) && args[0] == (object)viewer.charInfo &&
            ReadField(height, "_lastPov") == args[0] && ReadField(height, "_lastOther") == (object)subject &&
            PovCall(height, "FindOtherCharacter", args[0]) == (object)subject, "Height HUD resolved viewer and subject");
        float viewerCm = PovHeightCm(height, viewer);
        float subjectCm = PovHeightCm(height, subject);
        var refs = (Dictionary<ChaControl, float>)ReadField(height, "_refHeights");
        float referenceCm = refs[viewer.charInfo];
        float perceivedCm = subjectCm * (referenceCm / viewerCm);
        string povLine = (string)ReadField(height, "_povLine");
        string otherLine = (string)ReadField(height, "_otherLine");
        Check(referenceCm > 0f && povLine == "POV: " + PovCall(height, "FormatLength", referenceCm) &&
            otherLine == PovCall(height, "GetCharaName", subject) + " to POV: " + PovCall(height, "FormatLength", perceivedCm),
            "Height HUD matches reference and relative height", new { viewer = viewer.objectInfo.dicKey,
                subject = subject.objectInfo.dicKey, viewerCm, subjectCm, referenceCm, perceivedCm, povLine, otherLine });
        return subjectCm;
    }

    IEnumerator CheckPovHeight(object pov)
    {
        var height = Chainloader.PluginInfos["bucky.kk.perceptiveheightx"].Instance;
        var root = other.guideObject.changeAmount;
        var scale = root.scale;
        PovCall(pov, "EnablePov");
        Require((bool)ReadField(pov, "povEnabled"), "Height check requires active POV");
        if (!PovOn(pov, actor)) PovCall(pov, "SwitchTo", actor.charInfo);
        yield return null;
        float baseline = CheckHeightLines(height, actor, other);
        float factor = baseline >= PovHeightCm(height, actor) ? 1.2f : .8f;
        try
        {
            root.scale = scale * factor;
            yield return Settle(6);
            float scaled = CheckHeightLines(height, actor, other);
            Check(Mathf.Abs(scaled / baseline - factor) < .025f && Mathf.Abs(scaled - PovHeightCm(height, actor)) > 1f,
                "Measured height follows temporary scale", new { baseline, scaled, factor });
            PovCall(pov, "SwitchTo", other.charInfo);
            yield return null;
            CheckHeightLines(height, other, actor);
        }
        finally { root.scale = scale; }
        PovCall(pov, "DisablePov");
        yield return null;
        object[] state = { null };
        Check(root.scale == scale && !(bool)PovCall(height, "TryGetPovState", state) &&
            ReadField(height, "_povLine") == null && ReadField(height, "_otherLine") == null,
            "Character scale restored and height HUD cleared on exit");
    }
}
