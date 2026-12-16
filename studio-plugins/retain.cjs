const fs=require("node:fs"), path=require("node:path"), crypto=require("node:crypto");
const root=fs.realpathSync(process.argv[2]);
const out=__dirname;
const game=fs.realpathSync(process.argv[3]);
const sha=b=>crypto.createHash("sha256").update(b).digest("hex");
const input=[
"plugin-batch-20261216-14/BatchHarness.cs",
"plugin-batch-20261216-14/BatchHarness.csproj",
"plugin-batch-20261216-14/Checks.cs",
"plugin-batch-20261216-14/terms.json",
"plugin-batch-20261216-14/physics/ColliderSound182Checks.cs",
"plugin-batch-20261216-14/physics/ColliderSound182PhysicsWitness.cs",
"plugin-batch-20261216-14/physics/PhysicsControllerChecks.cs",
"plugin-batch-20261216-14/physics/SyntheticWave182.cs",
"plugin-batch-20261216-14/effects/EffectChecks.cs",
"plugin-batch-20261216-15/BatchHarness.cs",
"plugin-batch-20261216-15/BatchHarness.csproj",
"plugin-batch-20261216-15/Checks.cs",
"plugin-batch-20261216-15/terms.json",
"plugin-batch-20261216-15/image/ImageChecks.cs",
"plugin-batch-20261216-15/fyuv-compat/codec-fix/AemeathExrFix.cs",
"plugin-batch-20261216-15/fyuv-compat/color-fix/StraightAlpha.cs",
"plugin-batch-20261216-15/fyuv-compat/build.ps1",
"plugin-batch-20261216-14/bindings.json",
"plugin-batch-20261216-13/BatchHarness.cs",
"plugin-batch-20261216-13/BatchHarness.csproj",
"plugin-batch-20261216-13/Checks.cs",
"plugin-batch-20261216-13/PatchGrey.ps1",
"plugin-batch-20261216-13/PatchVideo.ps1",
"plugin-batch-20261216-13/legacy/LegacyChecks.cs",
"plugin-batch-20261216-13/media/MediaChecks.cs",
"plugin-batch-20261216-13/terms.json",
"plugin-batch-20261216-12/BatchHarness.cs",
"plugin-batch-20261216-12/BatchHarness.csproj",
"plugin-batch-20261216-12/Checks.cs",
"plugin-batch-20261216-12/Extras.cs",
"plugin-batch-20261216-12/camera/CameraChecks.cs",
"plugin-batch-20261216-12/camera/bindings.json",
"plugin-batch-20261216-12/terms.json",
"plugin-batch-20261216-11/BatchHarness.cs",
"plugin-batch-20261216-11/BatchHarness.csproj",
"plugin-batch-20261216-11/Checks.cs",
"plugin-batch-20261216-11/BlinkRegression.cs",
"plugin-batch-20261216-11/PatchBlink.ps1",
"plugin-batch-20261216-10/BatchHarness.cs",
"plugin-batch-20261216-10/BatchHarness.csproj",
"plugin-batch-20261216-10/Checks.cs",
"plugin-batch-20261216-10/Logic.cs",
"plugin-batch-20261216-10/A12Acceptance.cs",
"plugin-batch-20261216-10/skeleton/SkeletonChecks.cs",
"plugin-batch-20261216-10/PatchSlots.ps1",
"plugin-batch-20261216-10/terms.json",
"plugin-batch-20261216-09/BatchHarness.cs",
"plugin-batch-20261216-09/BatchHarness.csproj",
"plugin-batch-20261216-09/Checks.cs",
"plugin-batch-20261216-09/audio/AudioChecks.cs",
"plugin-batch-20261216-09/zh/terms.json",
"plugin-batch-20261216-09/stage/BepInEx/Translation/zh-CN/Text/Plugins/KK_StudioVoice/0000_StudioVoice_20261216.zh-CN.txt",
"plugin-batch-20261216-08/BatchHarness.cs",
"plugin-batch-20261216-08/BatchHarness.csproj",
"plugin-batch-20261216-08/Checks.cs",
"plugin-batch-20261216-08/ImportChecks.cs",
"plugin-batch-20261216-08/BoxSelect183Checks.cs",
"plugin-batch-20261216-08/TohykStudioChecks.cs",
"plugin-batch-20261216-08/search/SearchChecks.cs",
"plugin-batch-20261216-08/Patch8.ps1",
"plugin-batch-20261215-07/controls/Controls.cs",
"plugin-batch-20261215-07/fx/FxChecks.cs",
"plugin-batch-20261215-07/ez/EzChecks.cs",
"plugin-batch-20261215-07/ez/build/PatchEZLights.cs",
"plugin-batch-20261215-07/ez/terms.json",
"plugin-batch-20261215-07/fx/terms.json",
"plugin-batch-20261215-07/accessory/AccessoryChecks.cs",
"plugin-intake-20261214/wave4/character-ui/source/ExpressionMouthOpenLockFix.cs",
"plugin-intake-20261214/click-skirts/helper-fix/StateRepair.cs",
"plugin-intake-20261214/radial-shallty/timeline-fix/TimelineFix.cs",
"plugin-intake-20261214/lighting-joint/Save130.cs",
"plugin-intake-20261214/axis125-live/Axis125Checks.cs",
"plugin-intake-20261214/axis125-live/localization.add.zh-CN.json",
"plugin-intake-20261214/batch-runtime-wave3/antigravity/AntiGravityChecks.cs",
"plugin-intake-20261214/wave4/modbone-guard/source/ModBoneGuardChecks.cs",
"plugin-intake-20261214/wave4/modbone-guard/source/CharacterAlphaMaskChecks.cs",
"plugin-batch-20261215-03/blend/source/build.ps1",
"plugin-batch-20261215-03/optimize-guard.ps1",
"plugin-batch-20261215-03/filter.ps1",
"plugin-batch-20261215-04/clipboard/Copy.cs",
"plugin-batch-20261215-04/clipboard/Copy.csproj",
"plugin-batch-20261215-04/clipboard/patch.ps1",
"plugin-batch-20261215-04/zh/added.json",
"plugin-batch-20261215-04/cloth/ClothChecks.cs",
"plugin-batch-20261215-04/OverlayChecks.cs",
"plugin-batch-20261215-05/expression/ExpressionChecks.cs",
"plugin-batch-20261215-05/features/FeatureChecks.cs",
"plugin-batch-20261215-05/GalateaChecks.cs",
"plugin-batch-20261215-06/clothing/ClothingChecks.cs",
"plugin-batch-20261215-06/stage/BepInEx/Translation/zh-CN/Text/Plugins/KKS_PseudoMakerExtras/0000_Extras-20261215.zh-CN.txt"];
for(const i of ["","-02","-03","-04","-05","-06","-07"]){
  const prefix="plugin-batch-20261215"+i+"/";
  for(const f of ["BatchHarness.cs","Checks.cs","BatchHarness.csproj"])if(fs.existsSync(path.join(root,"records",prefix+f)))input.push(prefix+f);
}
const log=[];
for(const f of input){
 const raw=fs.readFileSync(path.join(root,"records",f));
 const sanitized=raw.toString("utf8").replaceAll(game.split(path.sep).join("/"),"__KKS_ROOT__").replaceAll(game,"__KKS_ROOT__").replace(/\r\n/g,"\n").split("\n").map(x=>x.trimEnd()).join("\n").trimEnd()+"\n";
 if(/(?:[A-Z]:[\\/]|file:\/\/|https?:\/\/|administrator|\bpassword\b|authorization:|api[_-]?key|sk-[a-z0-9]{16})/i.test(sanitized)){console.log("hold",f);continue}
 const to=path.join(out,"source",f);
 fs.mkdirSync(path.dirname(to),{recursive:true});
 fs.writeFileSync(to,sanitized);
 log.push({local:"records/"+f,retained:"source/"+f,localSHA:sha(raw),retainedSHA:sha(sanitized)});
}
fs.writeFileSync(path.join(out,"source-index.json"),JSON.stringify(log,null,2)+"\n");
console.log(log.length);
