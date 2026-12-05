# Local KKS integration

Base: f6ae2aa394ad3650bc223555499ddba630e8b1a1
Retained commit: 87edb3a086b90b5215793f9e5eb57d7869a7443c

Includes native animation, bounded VideoExport, native scene-save hooks, delayed Timeline frame-rate restoration and texture ST readback. 26 adapter contract checks pass. These are synthetic contracts, not full 70-tool game qualification. Current KKS installation was not redeployed in this retention round.

Build using upstream project instructions and your legally obtained game API references. Game assemblies are deliberately absent. Keep existing plugin/host backups before installation; restore the matching pair only after the game exits. Latest changes were verified on KKS only. Strict frame-boundary timing remains a known limitation.

Upstream README/RC2 reports are historical. This source snapshot omits upstream sample images and three shader-authoring documentation blobs unavailable in the local sparse clone; the C# build source is complete. Original upstream AGPL-3.0 and third-party notices are preserved.
