# Native KKS face and gaze controls

Local version 0.2.2 provides five operations in addition to the existing 70 tools:

| Tool | Purpose |
| --- | --- |
| `character_face_catalog` | Actual loaded eyebrow, eye and mouth pattern IDs; native gaze modes |
| `character_face_get` | Saved patterns, opening values, blink and native voice lip-sync flags |
| `character_face_set` | Change only specified face controls through native character APIs |
| `character_gaze_get` | Eye/neck modes, saved local eye target, world position and target binding |
| `character_gaze_set` | Native mode switch and saved guide target in local or world space |

Read the catalog for the current character. Pattern IDs are not universal emotion names. Eye
patterns can be sparse; eyebrow and mouth counts follow the loaded native morph controllers.
Replacement heads or changed mods require a new catalog read. These extensions are KKS-only;
the KK bridge rejects them explicitly and has not been qualified for this feature.

All new writes retain the common permission, scene-session, scene-restoration and capture/export
guards. All supplied fields are validated before the first native mutation. Omit a field to leave
it unchanged; explicit null and coerced booleans are rejected. An unexpected native exception
can still leave partial edits, so inspect rather than blindly retrying. Checkpoint before experiments.

Openings are saved maximum/fixed controls, not current eyelid/viseme measurements. Automatic blink,
native voice, Timeline, FK/IK and expression plugins may affect the visible result. Drivers are
never silently disabled. To hold a manually posed mouth, explicitly set `lipSync=false` as needed.
This toggle is not an external audio-to-phoneme system.

Eye target positions require target mode. The guide is checked against the character's native
`LookAtTargetInfo.changeAmount` before writing. World coordinates use the native guide conversion;
the parent can move with the head, so local/world values sampled in different frames need not
round-trip numerically. A target is one saved point, not continuous tracking of another character.
Fixed modes capture the current native orientation; mode IDs alone cannot restore exact prior
fixed angles. Normal scene checkpoints preserve the native eye/neck snapshots.

Validation for the local KKS build: 16 production-linked offline boundary contracts; 26 existing
Timeline/visibility contracts; Host and KKS builds with zero warnings/errors. A daily installation
passed 31 scoped live checks: discovery, rejected input without mutation, face readback after
frames, all exposed native gaze modes, saved target binding, same-process save/reload and original
scene restoration. The pre-test baseline was also restored after a process restart. Edited
expressions were not separately qualified across a second cold restart. Real captures showed a
mouth shape/opening change; these checks do not qualify all custom heads, independent control of
every eyelid mesh, continuous tracking or automatic lip-sync generation.

Run boundary contracts with `py tests/face_controls_contract/run.py`; it needs cached
Json.Net.Unity3D 9.0.1 and uses a temporary output directory, with no game execution or network.
