using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;
using BepInEx;
using BepInEx.Bootstrap;
using Timeline;
using UnityEngine.UI;
using Wave4H.TimelineLoop;
using StudioApp = Studio.Studio;
using Timeline051 = Timeline.Timeline;

public sealed partial class BatchHarness
{
    const string LoopGuid051 = "org.bepinex.plugins.Timeline_loop";
    const string TimelineGuid051 = "com.joan6694.illusionplugins.timeline";

    IEnumerator CheckLoop051()
    {
        Check(StudioApp.Instance != null && StudioApp.Instance.dicObjectCtrl.Count == 0,
            "051 空白 Studio");
        Check(Chainloader.PluginInfos.ContainsKey(LoopGuid051) && Chainloader.PluginInfos.ContainsKey(TimelineGuid051),
            "051 Timeline 和 Timeline_loop 均已注册");
        var loop = Chainloader.PluginInfos[LoopGuid051].Instance;
        var timeline = Chainloader.PluginInfos[TimelineGuid051].Instance as Timeline051;
        Check(loop != null && timeline != null && loop.isActiveAndEnabled && timeline.isActiveAndEnabled,
            "051 两个插件实例均已启用");
        Check(ReferenceEquals(timeline, ReadField(loop, "tl")), "051 原插件绑定到已注册的 Timeline 实例");
        var loopPath = loop.GetType().Assembly.Location;
        var timelinePath = typeof(Timeline051).Assembly.Location;
        report["loop051Identity"] = new {
            loopPath, loopSha256 = Sha(loopPath), loopVersion = loop.Info.Metadata.Version.ToString(),
            timelinePath, timelineSha256 = Sha(timelinePath), timelineVersion = timeline.Info.Metadata.Version.ToString()
        };

        LoopReceipt receipt = null;
        yield return TimelineLoopHarness.Run(Path.Combine(Paths.GameRootPath, "CharaStudio_Data"), loop,
            new LoopPlan(), result => { receipt = result; report["loop051"] = result; });
        Check(receipt != null && receipt.Status == "passed" && receipt.VerifiedLoops == 2 &&
            receipt.Stages.Contains("stopped") && receipt.Restored && receipt.RestoreErrors.Count == 0,
            "051 两次回绕、停播归零、恢复通过", receipt?.Error);
        var xml = new XmlDocument();
        xml.LoadXml(receipt.TimelineXml);
        Check(xml.SelectSingleNode("/root/interpolable[@owner='Timeline' and @id='LoopStart']/keyframe[@value='Start']") != null &&
              xml.SelectSingleNode("/root/interpolable[@owner='Timeline' and @id='LoopBack']/keyframe[@value='Loop']") != null,
            "051 原生 XML 的轨道 ID 和关键帧存值一致");

        // The playback harness uses unique cleanup aliases. Check default UI names on fresh native rows.
        yield return Settle(5);
        Check(Empty051(timeline, receipt), "051 延迟刷新后仍为空白且已恢复");
        yield return CheckLoopLabels051(timeline, receipt);
        yield return CheckChineseUi(LoopGuid051, 1);
    }

    static bool Empty051(Timeline051 timeline, LoopReceipt receipt)
    {
        var tree = ReadField(timeline, "_interpolablesTree");
        return StudioApp.Instance.dicObjectCtrl.Count == 0 && !Timeline051.isPlaying &&
            !Timeline051.GetAllInterpolables(false).Any() && ((IList)ReadField(tree, "tree")).Count == 0 &&
            !Timeline051.GetSelectedKeyframes().Any() && ((IList)ReadField(timeline, "_selectedInterpolables")).Count == 0 &&
            (int)ReadField(timeline, "_desiredFrameRate") == receipt.OriginalFps &&
            Math.Abs(Timeline051.duration - receipt.OriginalDuration) <= 0.0001f &&
            Math.Abs(Timeline051.playbackTime - receipt.OriginalPlayback) <= 0.0001f;
    }

    IEnumerator CheckLoopLabels051(Timeline051 timeline, LoopReceipt receipt)
    {
        var type = typeof(Timeline051);
        var add = type.GetMethod("AddInterpolable", All, null, new[] { typeof(InterpolableModel) }, null);
        var key = type.GetMethod("AddKeyframe", All, null, new[] { typeof(Interpolable), typeof(float) }, null);
        var remove = type.GetMethod("RemoveInterpolable", All, null, new[] { typeof(Interpolable) }, null);
        Check(add != null && key != null && remove != null, "051 手动建轨和清理接口可用");
        var markers = new[] {
            new { id = "LoopStart", value = "Start", label = "循环起点", frame = receipt.Plan.StartFrame },
            new { id = "LoopBack", value = "Loop", label = "循环返回点", frame = receipt.Plan.BackFrame }
        };
        var created = new List<Interpolable>();
        var labels = new List<object>();
        report["loop051Labels"] = labels;
        bool localized = true;
        bool visible = Timeline051.InterfaceVisible;
        try
        {
            Timeline051.InterfaceVisible = true;
            yield return Settle(10);
            Check(Empty051(timeline, receipt), "051 显示 Timeline 后仍为空白");
            var models = (List<InterpolableModel>)ReadField(timeline, "_interpolableModelsList");
            foreach (var marker in markers)
            {
                var model = models.Single(m => m.owner == "Timeline" && m.id == marker.id);
                var track = (Interpolable)add.Invoke(timeline, new object[] { model });
                Require(track != null, "051 无法创建 " + marker.id);
                created.Add(track);
                float time = (float)marker.frame / receipt.Plan.Fps;
                key.Invoke(timeline, new object[] { track, time });
                Check(track.name == marker.id && track.id == marker.id && track.owner == "Timeline" &&
                    string.IsNullOrEmpty(track.alias) && track.keyframes.Count == 1 && track.keyframes.Keys[0] == time &&
                    Equals(track.keyframes.Values[0].value, marker.value), "051 原生无别名轨道 " + marker.id, marker);
            }
            yield return Settle(15);
            foreach (var marker in markers)
            {
                var track = created.Single(t => t.id == marker.id);
                var model = models.Single(m => m.owner == "Timeline" && m.id == marker.id);
                string modelLabel = Label051(timeline, model, false);
                string trackLabel = Label051(timeline, track, true);
                bool match = modelLabel == marker.label && trackLabel == marker.label;
                labels.Add(new { marker.id, expected = marker.label, modelLabel, trackLabel, match });
                localized &= match;
            }
        }
        finally
        {
            foreach (var track in created)
            {
                try
                {
                    if (Timeline051.GetAllInterpolables(false).Any(t => ReferenceEquals(t, track)))
                        remove.Invoke(timeline, new object[] { track });
                }
                catch (Exception ex) { Fail(ex); }
            }
            Timeline051.InterfaceVisible = visible;
            report["loop051UiRestored"] = Empty051(timeline, receipt) && Timeline051.InterfaceVisible == visible;
        }
        yield return Settle(6);
        bool restored = (bool)report["loop051UiRestored"] && Empty051(timeline, receipt) && Timeline051.InterfaceVisible == visible;
        report["loop051UiRestored"] = restored;
        Check(restored, "051 临时轨道已移除，时间线和窗口已恢复");
        Check(localized, "051 模型行和无别名轨道均显示循环起点、循环返回点", labels);
    }

    static string Label051(Timeline051 timeline, InterpolableModel target, bool track)
    {
        var rows = (IEnumerable)ReadField(timeline, track ? "_displayedInterpolables" : "_displayedInterpolableModels");
        foreach (var row in rows)
        {
            var text = (Text)ReadField(row, "name");
            if (text == null || !text.isActiveAndEnabled) continue;
            var bound = track ? ReadField(ReadField(row, "interpolable"), "obj") : ReadField(row, "model");
            if (ReferenceEquals(bound, target)) return text.text;
        }
        return null;
    }
}
