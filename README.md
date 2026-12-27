# KKS Creation Tools — source and workflow collection

[AIR · KKS Studio 插件交接与 338 项清单](studio-plugins/README.md)

This repository retains the reviewed code for the KKS production workflow. It does not contain the game, character cards, textures, credentials, user audio/video, runtime logs or connection descriptors.

| Directory | Contents |
|---|---|
| studio-mcp | Upstream-compatible KKS MCP snapshot; original AGPL and notices retained |
| ui-control | Typed local MCP for the existing ZZZ editor, version 1.0.1 |
| ui-template | Editor/protocol and offline renderer code; assets supplied separately |
| texture-color-recovery | Color inverse and original-RGB/KKS-alpha tools; LUT local only |
| resolve | Resolve acceptance/assembly tools, when present |

## Recovery

Clone the repository, verify SOURCE-MANIFEST.json hashes, restore licensed local resources, and install each module's own dependencies. Use the module README and command help. Back up any existing plugin/configuration before deployment. This is a source backup, not an unattended installer. It never implies full compatibility across all plugins, game versions or animation workflows.

## Validation

Studio MCP 0.2.2: Release host and KKS bridge built with locked dependencies; 26 object visibility and 16 face/gaze contracts passed. These are isolated checks. Earlier UI local boundaries: 11 Python + 8 JavaScript. UI real stdio/browser exercise: 19 passed, with decoded transparent PNG. These scoped results do not qualify all Studio tools or arbitrary content combinations. Resolve has its own result document. Raw machine evidence remains in the local production workspace.

## Rights

Preserve module-specific licenses and attribution. This repository does not grant blanket redistribution rights for external assets or introduce a new license for unlicensed material. Paid third-party assets and personal runtime data are kept outside this public repository.
