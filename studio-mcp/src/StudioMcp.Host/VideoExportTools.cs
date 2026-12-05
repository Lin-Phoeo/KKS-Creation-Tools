using System.ComponentModel;
using System.Text.Json.Nodes;
using ModelContextProtocol.Server;
using static StudioMcp.Host.StudioTools;

namespace StudioMcp.Host;

[McpServerToolType]
public static class VideoExportTools
{
    [McpServerTool, Description("Inspect the exact supported KKS VideoExport 2.1.1 provider, current runtime configuration, native busy/progress, screen dimensions, activeJobId and lastJobId for timeout recovery. No configuration or playback changes. The adapter supports ordinary Builtin/Normal PNG sequences; lossless video and Screencap/depth/audio are not exposed.")]
    public static Task<JsonObject> VideoExportGet(BridgeClient bridge) => bridge.Call("video_export.get");

    [McpServerTool, Description("Start a bounded native VideoExport PNG sequence. mode=timeline (default) records one full native Timeline cycle from zero using VideoExport realignment, then pauses at completion/cancel. Before calling, pause Timeline, set speed=1 and project frameRate=fps; frameCount must equal round(duration*fps). Enabled timeScale tracks are rejected. mode=frames leaves Timeline untouched and does not guarantee an animation starting frame. Requires sceneSession, fps 1-120, frameCount 1-18000 (at most 600 seconds), even width/height 64-7680 with current screen aspect and at most 32 megapixels. maxWallSeconds is a cooperative deadline, including native alignment waits. Uses native configured frames folder and timestamp naming; refuses existing output. Temporarily selects Builtin/Normal/PNG in memory, restores settings after native idle; no audio or ffmpeg. Returns jobId; inspect activeJobId/lastJobId on timeout before retrying. Expected first Timeline time is zero based on the inspected code, not a measured frame timestamp.")]
    public static Task<JsonObject> VideoExportStart(BridgeClient bridge, string sceneSession,
        int fps, int frameCount, int width, int height, int maxWallSeconds = 3600, string mode = "timeline")
        => bridge.Call("video_export.start", Args(new { sceneSession, fps, frameCount, width, height, maxWallSeconds, mode }));

    [McpServerTool, Description("Read an owned VideoExport job and progress. Timeline exports include frameTimestampFile with actual Timeline time observed at each native Builtin capture. frameTimestampsVerified means the readback covers every exported PNG; frameTimingWithinTolerance separately compares those times with frame/fps. Completion requires native idle, restored settings and contiguous PNG headers; it does not prove image decoding or visual correctness. cancelled retains partial PNGs. recovery_required blocks new exports.")]
    public static Task<JsonObject> VideoExportStatus(BridgeClient bridge, string jobId)
        => bridge.Call("video_export.status", Args(new { jobId }));

    [McpServerTool, Description("Cooperatively cancel the current scene's owned VideoExport job through native StopRecording(). Returns cancelling until native cleanup finishes; does not stop coroutines, kill processes or delete partial images. Never cancels an unowned UI export. Timing and original DynamicBone rates are restored only after native idle.")]
    public static Task<JsonObject> VideoExportCancel(BridgeClient bridge, string sceneSession, string jobId)
        => bridge.Call("video_export.cancel", Args(new { sceneSession, jobId }));
}
