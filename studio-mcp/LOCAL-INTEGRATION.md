# Local KKS integration

Base: f6ae2aa394ad3650bc223555499ddba630e8b1a1

Host maintenance: the retained host pins System.Text.Json 10.0.16; its lockfile also updates System.IO.Pipelines and System.Text.Encodings.Web. NuGet reported no affected packages for the host or KKS bridge on recheck. The actual stdio host registered 75 unique tools including all five face and gaze controls. Discovery does not apply a change in Studio.
Retained local commits: 87edb3a086b90b5215793f9e5eb57d7869a7443c and ce87a1140399af4c5dc325144b993168569d0f79

Includes native animation, bounded VideoExport, native scene-save hooks, delayed Timeline frame-rate restoration, texture ST readback and [KKS face and gaze controls](docs/Character-Face.md). The 0.2.2 source builds the host and KKS bridge with locked packages. The object-visibility (26) and face/gaze (16) checks are isolated contracts, not full game qualification. Neither the game bridge nor the host was redeployed in this retention round.

Build using upstream project instructions and your legally obtained game API references. Game assemblies are deliberately absent. Keep existing plugin/host backups before installation; restore the matching pair only after the game exits. Latest changes were verified on KKS only. Strict frame-boundary timing remains a known limitation.

Upstream README/RC2 reports are historical. This source snapshot omits upstream sample images and three shader-authoring documentation blobs unavailable in the local sparse clone; the C# build source is complete. Original upstream AGPL-3.0 and third-party notices are preserved.
