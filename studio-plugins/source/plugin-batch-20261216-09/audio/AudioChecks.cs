using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Xml;
using BepInEx;
using BepInEx.Bootstrap;
using Studio;
using UnityEngine;

public sealed partial class BatchHarness
{
    const string AudioHermesGuid = "org.fox.thebirdofhermes";
    const string AudioStudioVoiceGuid = "KK_StudioVoice";
    const string AudioTimelineVoiceGuid = "com.rikkibalboa.bepinex.studioVoiceControl";
    const string AudioTimelineGuid = "com.joan6694.illusionplugins.timeline";

    BaseUnityPlugin AudioPlugin(string guid)
    {
        Require(Chainloader.PluginInfos.TryGetValue(guid, out var info) && info.Instance != null,
            "Audio check requires loaded plugin " + guid);
        return info.Instance;
    }

    static object AudioMember(object target, string name)
    {
        for (Type type = target.GetType(); type != null; type = type.BaseType)
        {
            var field = type.GetField(name, All | BindingFlags.DeclaredOnly);
            if (field != null) return field.GetValue(target);
            var property = type.GetProperty(name, All | BindingFlags.DeclaredOnly);
            if (property != null) return property.GetValue(target, null);
        }
        throw new MissingMemberException(target.GetType().FullName, name);
    }

    static object AudioCall(Type type, object target, string method, params object[] args)
    {
        var member = type.GetMethod(method, All);
        if (member == null) throw new MissingMethodException(type.FullName, method);
        return member.Invoke(target, args);
    }

    object AudioModel(string owner, string id)
    {
        var registry = (IDictionary)AudioMember(AudioPlugin(AudioTimelineGuid), "_interpolableModelsDictionary");
        Require(registry[owner] is IEnumerable, "Timeline owner registered: " + owner);
        var model = ((IEnumerable)registry[owner]).Cast<object>()
            .FirstOrDefault(entry => (string)AudioMember(entry, "id") == id);
        Require(model != null, "Timeline model registered: " + owner + "/" + id);
        return model;
    }

    static byte[] AudioSilentWav(int rate)
    {
        using (var stream = new MemoryStream())
        using (var writer = new BinaryWriter(stream))
        {
            int bytes = rate * 2;
            writer.Write(0x46464952); // RIFF
            writer.Write(36 + bytes);
            writer.Write(0x45564157); // WAVE
            writer.Write(0x20746d66); // fmt
            writer.Write(16);
            writer.Write((short)1);
            writer.Write((short)1);
            writer.Write(rate);
            writer.Write(rate * 2);
            writer.Write((short)2);
            writer.Write((short)16);
            writer.Write(0x61746164); // data
            writer.Write(bytes);
            writer.Write(new byte[bytes]);
            return stream.ToArray();
        }
    }

    public IEnumerator Check105()
    {
        const int rate = 44100;
        var plugin = AudioPlugin(AudioHermesGuid);
        var trackType = plugin.GetType().Assembly.GetType("TheBirdOfHermes.AudioTrack", true);
        var track = Activator.CreateInstance(trackType, new object[]{plugin});
        AudioSource source = null;
        try
        {
            AudioCall(trackType, track, "LoadFromBytesAsync", AudioSilentWav(rate), "batch09-silence.wav");
            float deadline = Time.realtimeSinceStartup + 15f;
            while (!(bool)AudioCall(trackType, track, "PollAsyncCompletion"))
            {
                Require(Time.realtimeSinceStartup < deadline, "Hermes WAV decode timed out");
                yield return null;
            }
            source = (AudioSource)AudioMember(AudioMember(track, "Audio"), "Source");
            Check((bool)AudioMember(track, "HasAudio") && source != null && source.clip != null &&
                source.clip.channels == 1 && source.clip.frequency == rate && source.clip.samples == rate,
                "#105 async import creates a one second PCM clip");
            source.mute = true;
            trackType.GetProperty("Offset", All).SetValue(track, 1f, null);
            trackType.GetProperty("TrimStart", All).SetValue(track, 0.125f, null);
            trackType.GetProperty("TrimEnd", All).SetValue(track, 0.25f, null);
            trackType.GetProperty("FadeInDuration", All).SetValue(track, 0.25f, null);
            AudioCall(trackType, track, "SyncPlayback", 1.25f, true, 0.5f, 0.8f, false);
            Check(source.isPlaying && Mathf.Abs(source.time - 0.25f) < 0.10f &&
                Mathf.Abs(source.volume - 0.2f) < 0.001f,
                "#105 starts at the requested offset with lane, master and fade gain",
                new { source.time, source.volume, source.isPlaying });
            AudioCall(trackType, track, "SyncPlayback", 1.25f, true, 0.5f, 0.8f, true);
            Check(source.volume == 0f, "#105 lane mute silences the track");
            AudioCall(trackType, track, "SyncPlayback", 1.75f, true, 0.5f, 0.8f, false);
            Check(!source.isPlaying, "#105 playback pauses at the trimmed end");
        }
        finally
        {
            AudioCall(trackType, track, "Destroy");
        }
        yield return Settle(2);
        Check(source == null, "#105 temporary audio source destroyed");
    }

    public IEnumerator Check235()
    {
        var plugin = AudioPlugin(AudioStudioVoiceGuid);
        Require(actor != null, "#235 requires the temporary character");
        yield return Settle(2);
        var model = AudioModel("KK_StudioVoice", "Volume");
        var root = actor.guideObject.transformTarget.gameObject;
        var component = root.GetComponent(plugin.GetType().Assembly.GetType("KK_StudioVoice.VoiceCharComponent", true));
        Require(component != null, "#235 live StudioVoice component attached to temporary character");
        Require(!(bool)AudioMember(component, "IsPlaying"), "#235 requires idle StudioVoice playback");
        var interpolate = (Delegate)AudioMember(model, "_interpolateBefore");
        var read = (Delegate)AudioMember(model, "_getValue");
        var source = component.GetComponentInChildren<AudioSource>();
        float original = (float)AudioMember(component, "Volume");
        float sourceVolume = source != null ? source.volume : 0f;
        var textField = plugin.GetType().GetField("_volumeText", All);
        object originalText = textField.GetValue(plugin);
        float expected = Mathf.Approximately(original, 0.35f) ? 0.55f : 0.35f;
        try
        {
            interpolate.DynamicInvoke(actor, null, expected - 0.1f, expected + 0.3f, 0.25f);
            float actual = (float)read.DynamicInvoke(actor, null);
            Check(Mathf.Abs(actual - expected) < 0.001f &&
                Mathf.Abs((float)AudioMember(component, "Volume") - expected) < 0.001f &&
                (source == null || Mathf.Abs(source.volume - expected) < 0.001f),
                "#235 registered Volume callback interpolates and reads back character volume",
                new { expected, actual, sourcePresent = source != null });
        }
        finally
        {
            AudioCall(component.GetType(), component, "SetVolume", original);
            if (source != null) source.volume = sourceVolume;
            textField.SetValue(plugin, originalText);
        }
        Check(Mathf.Abs((float)read.DynamicInvoke(actor, null) - original) < 0.001f,
            "#235 original character volume restored");
    }

    public IEnumerator Check279()
    {
        var plugin = AudioPlugin(AudioTimelineVoiceGuid);
        var timeline = AudioPlugin(AudioTimelineGuid);
        Require(!(bool)timeline.GetType().GetProperty("isPlaying", All).GetValue(null, null),
            "#279 requires idle Timeline");
        Require(actor != null && !actor.voiceCtrl.isPlay && actor.voiceCtrl.audioVoice == null,
            "#279 requires an idle temporary character");
        var helper = plugin.GetType().Assembly.GetType("Plugins.TimelineCompatibilityHelper", true);
        var multi = AudioModel("TimelineVoiceControl", "voiceMulti");
        var single = AudioModel("TimelineVoiceControl", "voiceSingle");
        var stop = AudioModel("TimelineVoiceControl", "stopVoice");
        foreach (var model in new[] { multi, single, stop })
            Check((bool)AudioCall(model.GetType(), model, "IsCompatibleWithTarget", actor),
                "#279 registered model accepts the temporary actor", (string)AudioMember(model, "id"));

        var voice = actor.voiceCtrl;
        var catalogue = Studio.Info.Instance.dicVoiceLoadInfo;
        var seed = (from groupEntry in catalogue
                    from categoryEntry in groupEntry.Value
                    from entry in categoryEntry.Value.Take(1)
                    where !string.IsNullOrEmpty(entry.Value.bundlePath) && !string.IsNullOrEmpty(entry.Value.fileName)
                    orderby groupEntry.Key, categoryEntry.Key
                    select new VoiceCtrl.VoiceInfo(groupEntry.Key, categoryEntry.Key, entry.Key)).FirstOrDefault();
        Require(seed != null, "#279 Studio built-in voice catalogue populated");
        var previous = voice.list.ToArray();
        int previousIndex = voice.index;
        var previousRepeat = voice.repeat;
        float listenerVolume = AudioListener.volume;
        bool playbackAttempted = false;
        try
        {
            voice.list.Add(seed);
            var singleValue = (Delegate)AudioMember(single, "_getValue");
            Check(ReferenceEquals(singleValue.DynamicInvoke(actor, actor), seed),
                "#279 single voice captures the last playlist entry");
            var multiParameter = (Delegate)AudioMember(multi, "_getParameter");
            Check(ReferenceEquals(multiParameter.DynamicInvoke(actor), seed),
                "#279 multi voice captures the last playlist entry as its parameter");
            var write = (Delegate)AudioMember(single, "_writeValueToXml");
            var read = (Delegate)AudioMember(single, "_readValueFromXml");
            var text = new StringWriter();
            using (var xml = new XmlTextWriter(text))
            {
                xml.WriteStartElement("voice");
                write.DynamicInvoke(actor, xml, seed);
                xml.WriteEndElement();
            }
            var doc = new XmlDocument();
            doc.LoadXml(text.ToString());
            var restored = (VoiceCtrl.VoiceInfo)read.DynamicInvoke(actor, doc.DocumentElement);
            Check(doc.DocumentElement.GetAttribute("no") == "0" && restored.group == seed.group &&
                restored.category == seed.category && restored.no == seed.no,
                "#279 native XML callbacks round-trip the catalogue-relative voice number",
                new { seed.group, seed.category, seed.no });
            AudioListener.volume = 0f;
            voice.repeat = VoiceCtrl.Repeat.None;
            playbackAttempted = true;
            AudioCall(helper, null, "PlayVoice", actor, restored);
            Check(voice.list.Count == 1 && ReferenceEquals(voice.list[0], restored) && voice.index == 0 &&
                voice.audioVoice != null && voice.audioVoice.clip != null,
                "#279 native play loads a voice on the temporary actor");
            AudioCall(helper, null, "StopVoice", actor);
            var immediate = new {released = voice.audioVoice == null, playing = voice.isPlay};
            yield return Settle(3);
            Check(voice.audioVoice == null && !voice.isPlay, "#279 native stop releases the actor voice", new {immediate, released=voice.audioVoice==null,playing=voice.isPlay});
        }
        finally
        {
            try
            {
                if (playbackAttempted && voice.audioVoice != null) voice.Stop();
            }
            finally
            {
                voice.list.Clear();
                voice.list.AddRange(previous);
                voice.index = previousIndex;
                voice.repeat = previousRepeat;
                AudioListener.volume = listenerVolume;
            }
        }
        yield return null;
    }
}
