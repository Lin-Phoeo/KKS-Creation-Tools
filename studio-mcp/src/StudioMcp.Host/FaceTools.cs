using System.ComponentModel;
using System.Text.Json.Nodes;
using ModelContextProtocol.Server;
using static StudioMcp.Host.StudioTools;

namespace StudioMcp.Host;

[McpServerToolType]
public static class FaceTools
{
    [McpServerTool, Description("KKS: list valid eyebrow/eye/mouth pattern IDs for this loaded character and native gaze modes. IDs are not emotion names; inspect again after changing a head or installed assets.")]
    public static Task<JsonObject> CharacterFaceCatalog(BridgeClient bridge, int objectId)
        => bridge.Call("character.face_catalog", Args(new { objectId }));

    [McpServerTool, Description("KKS: read native eyebrow/eye/mouth patterns, eye/mouth opening, automatic blink and native voice lip-sync controls. These are saved controls, not instantaneous animation measurements.")]
    public static Task<JsonObject> CharacterFaceGet(BridgeClient bridge, int objectId)
        => bridge.Call("character.face_get", Args(new { objectId }));

    [McpServerTool, Description("KKS: change supplied face controls only. Use pattern IDs from character_face_catalog; eyesOpen/mouthOpen are 0-1. blink and lipSync are strict booleans. lipSync is Studio's own voice toggle, not an audio-to-viseme generator. Timeline/expression drivers remain active. Validate all fields before writing; read again after a frame and checkpoint for persistence.")]
    public static Task<JsonObject> CharacterFaceSet(BridgeClient bridge, string sceneSession, int objectId,
        int? eyebrowPattern = null, int? eyePattern = null, int? mouthPattern = null,
        float? eyesOpen = null, bool? blink = null, float? mouthOpen = null, bool? lipSync = null)
        => bridge.Call("character.face_set", Args(new { sceneSession, objectId, eyebrowPattern, eyePattern, mouthPattern, eyesOpen, blink, mouthOpen, lipSync }));

    [McpServerTool, Description("KKS: read native eye/neck gaze modes, saved local target, current world target and target binding. Fixed angles require a scene checkpoint for exact restoration; modes alone are not a full pose snapshot.")]
    public static Task<JsonObject> CharacterGazeGet(BridgeClient bridge, int objectId)
        => bridge.Call("character.gaze_get", Args(new { objectId }));

    [McpServerTool, Description("KKS: set native gaze. eyeMode: 0 front,1 camera,2 away,3 fixed,4 target; neckMode:0 front,1 camera,3 animation,4 fixed. target=[x,y,z] requires eyeMode4; space local(default) or world. Position uses the native saved guide, not a temporary Transform. It is a static point, not continuous tracking. FK/IK/Timeline/plugins remain active. Fixed mode freezes current angles; checkpoint before experiments.")]
    public static Task<JsonObject> CharacterGazeSet(BridgeClient bridge, string sceneSession, int objectId,
        int? eyeMode = null, int? neckMode = null, float[]? target = null, string space = "local")
        => bridge.Call("character.gaze_set", Args(new { sceneSession, objectId, eyeMode, neckMode, target, space }));
}
