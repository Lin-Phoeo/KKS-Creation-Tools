import assert from "node:assert/strict";
import fs from "node:fs";
import path from "node:path";
import { createRequire } from "node:module";

const require = createRequire(import.meta.url);
const dir = path.dirname(new URL(import.meta.url).pathname.replace(/^\/([A-Za-z]:)/, "$1"));
const kitRoot = path.resolve(dir, "..");

const Core = require(path.join(dir, "zzz_ui_ai_protocol.js"));
const ManifestMod = require(path.join(dir, "zzz_ui_asset_manifest.js"));

const localManifest = ManifestMod.buildManifest(null, "/04_templates/zzz_ui_studio_v5.html");
const onlineManifest = ManifestMod.buildManifest(null, "/zzz-ui/editor/");

let passed = 0;
function test(name, fn) {
  fn();
  passed++;
  console.log(`PASS [${passed}]: ${name}`);
}

test("4 builtin presets validate cleanly in both local and online manifests", () => {
  for (const key of ["2panel", "3panel_0900", "freeroam", "ambient"]) {
    const r1 = Core.validateConfigObject(Core.BUILTIN_PRESETS[key], { mode: "strict", manifest: localManifest });
    assert.equal(r1.ok, true, `${key} local failed: ${r1.errors.join("; ")}`);
    const r2 = Core.validateConfigObject(Core.BUILTIN_PRESETS[key], { mode: "strict", manifest: onlineManifest });
    assert.equal(r2.ok, true, `${key} online failed: ${r2.errors.join("; ")}`);
  }
});

test("Manifest maps canonical kit path to /zzz-ui/assets/ online without mutating JSON", () => {
  const canonical = "../01_raw_sources/bgm/zzz_bgm.mp3";
  assert.equal(ManifestMod.resolveAssetUrl(canonical, "bgm", localManifest), canonical);
  assert.equal(ManifestMod.resolveAssetUrl(canonical, "bgm", onlineManifest), "/zzz-ui/assets/01_raw_sources/bgm/zzz_bgm.mp3");
  assert.equal(ManifestMod.resolveAssetUrl("dialogue/dialogue_box_zzz_720p.png", "component", onlineManifest), "/zzz-ui/assets/02_components_clean/dialogue/dialogue_box_zzz_720p.png");
});

test("8s / 13s @ 30fps, bgmVolume=0, bgmStartSec=0, false flags, and technical words in Chinese long dialogue", () => {
  const c13 = JSON.parse(fs.readFileSync(path.join(kitRoot, "03_configs/example_custom_13s_long_cn.json"), "utf8"));
  const res = Core.validateConfigObject(c13, { mode: "strict", manifest: localManifest });
  assert.equal(res.ok, true, res.errors.join("; "));
  assert.equal(res.config.meta.durationSec, 13);
  assert.equal(res.config.meta.fps, 30);
  assert.equal(res.config.meta.width, 1920);
  assert.equal(res.config.meta.height, 1080);
  assert.equal(res.config.audio.bgmVolume, 0);
  assert.equal(res.config.audio.bgmVolumeDb, -96);
  assert.equal(res.config.audio.bgmStartSec, 0);
  assert.equal(res.config.audio.enableTypewriterSfx, false);
  assert.ok(res.config.dialogueLines[0].text.includes("eval()"));
  assert.ok(res.config.dialogueLines[0].text.includes("<Fairy>"));
});

test("Offline P0 loop: buildPrompt -> validateProposal -> diff -> apply -> undo increments revision", () => {
  const hist = Core.createHistoryManager(Core.createDefaultConfig(), 50);
  const prompt = Core.buildAiPrompt({
    currentConfig: hist.getConfig(),
    currentRevision: hist.getRevision(),
    intent: "改成星期五早上9点，玲和挽昼12秒，三句温馨对话",
    authorizedScopes: ["dialogue", "time"],
    manifest: localManifest
  });
  assert.ok(prompt.includes('protocol="zzz-ui-ai/1"'));
  assert.ok(prompt.includes("baseRevision=1"));

  const prop = JSON.parse(fs.readFileSync(path.join(kitRoot, "03_configs/example_v5_ai_proposal_12s_friday.json"), "utf8"));
  const v = Core.validateAiProposal(prop, {
    currentConfig: hist.getConfig(),
    currentRevision: hist.getRevision(),
    authorizedScopes: ["dialogue", "time"],
    manifest: localManifest
  });
  assert.equal(v.ok, true, v.errors.join("; "));
  assert.equal(v.draftConfig.meta.durationSec, 12);
  assert.equal(v.draftConfig.timeLocation.dayOfWeekCn, "星期五");
  assert.equal(v.draftConfig.dialogueLines.length, 3);
  // Layout was NOT authorized -> toggles.showTopLeftHud must stay false!
  assert.equal(v.draftConfig.toggles.showTopLeftHud, false);
  assert.ok(v.ignoredOutOfScope.some(x => x.path === "toggles.showTopLeftHud"));
  // Committed state untouched during validation/preview
  assert.equal(hist.getRevision(), 1);
  assert.equal(hist.getConfig().meta.durationSec, 6);

  // Apply & Undo
  hist.commit(v.draftConfig, "apply AI");
  assert.equal(hist.getRevision(), 2);
  assert.equal(hist.getConfig().meta.durationSec, 12);
  const u = hist.undo();
  assert.equal(u.ok, true);
  assert.equal(hist.getRevision(), 3); // monotonic revision increment on undo!
  assert.equal(hist.getConfig().meta.durationSec, 6);
});

test("AI cannot self-authorize allowedScopes beyond user selection", () => {
  const base = Core.createDefaultConfig();
  const modified = Core.deepClone(base);
  modified.audio.bgmVolume = 0;
  modified.timeLocation.customClock = "11:45";

  // User only allows ["time"], AI tries to self-grant ["time", "audio"]
  const prop = {
    protocol: "zzz-ui-ai/1",
    baseRevision: 1,
    intent: "尝试越权修改音频",
    allowedScopes: ["time", "audio"],
    config: modified
  };
  const v = Core.validateAiProposal(prop, {
    currentConfig: base,
    currentRevision: 1,
    authorizedScopes: ["time"],
    manifest: localManifest
  });
  assert.equal(v.ok, true, v.errors.join("; "));
  assert.deepEqual(v.effectiveScopes, ["time"]);
  assert.equal(v.draftConfig.timeLocation.customClock, "11:45");
  assert.equal(v.draftConfig.audio.bgmVolume, base.audio.bgmVolume); // locked!
  assert.ok(v.ignoredOutOfScope.some(x => x.path === "audio.bgmVolume"));
});

test("Rejects stale baseRevision, unknown keys, illegal times, overlapping lines, and external URLs without mutating current config", () => {
  const base = Core.createDefaultConfig();
  const snap = JSON.stringify(base);

  // 1. Stale revision
  const stale = Core.validateAiProposal(
    { protocol: "zzz-ui-ai/1", baseRevision: 1, intent: "old", config: base },
    { currentConfig: base, currentRevision: 2, authorizedScopes: ["dialogue"], manifest: localManifest }
  );
  assert.equal(stale.ok, false);
  assert.ok(stale.errors.some(e => e.includes("版本已过期")));

  // 2. Unknown field
  const badUnknown = Core.deepClone(base);
  badUnknown.hackField = 123;
  const rUnk = Core.validateAiProposal(
    { protocol: "zzz-ui-ai/1", baseRevision: 1, intent: "unk", config: badUnknown },
    { currentConfig: base, currentRevision: 1, authorizedScopes: ["dialogue"], manifest: localManifest }
  );
  assert.equal(rUnk.ok, false);
  assert.ok(rUnk.errors.some(e => e.includes("hackField")));

  // 3. Illegal time (overlap & exceed duration)
  const badTime = Core.deepClone(base);
  badTime.dialogueLines[1].startSec = 2.0; // overlaps line 0 ending at 3.0
  badTime.dialogueLines[1].endSec = 9.5;   // exceeds 6.0s
  const rTime = Core.validateAiProposal(
    { protocol: "zzz-ui-ai/1", baseRevision: 1, intent: "bad time", config: badTime },
    { currentConfig: base, currentRevision: 1, authorizedScopes: ["dialogue"], manifest: localManifest }
  );
  assert.equal(rTime.ok, false);
  assert.ok(rTime.errors.some(e => e.includes("重叠")));
  assert.ok(rTime.errors.some(e => e.includes("超出项目总时长")));

  // 4. External URL & path traversal in assets
  const badUrl = Core.deepClone(base);
  badUrl.audio.bgmFile = "https://evil.example/a.mp3";
  badUrl.ambientBubble.avatarPath = "../01_raw_sources/avatars/../../secret.png";
  const rUrl = Core.validateAiProposal(
    { protocol: "zzz-ui-ai/1", baseRevision: 1, intent: "bad url", config: badUrl },
    { currentConfig: base, currentRevision: 1, authorizedScopes: ["audio"], manifest: localManifest }
  );
  assert.equal(rUrl.ok, false);
  assert.ok(rUrl.errors.some(e => e.includes("audio.bgmFile")));
  assert.ok(rUrl.errors.some(e => e.includes("ambientBubble.avatarPath")));

  // Verify base was never mutated
  assert.equal(JSON.stringify(base), snap);
});

test("History retains at least 20 undo steps (configured 50) and supports redo", () => {
  const hist = Core.createHistoryManager(Core.createDefaultConfig(), 50);
  for (let i = 1; i <= 25; i++) {
    const nxt = Core.deepClone(hist.getConfig());
    nxt.timeLocation.customClock = `09:${String(i).padStart(2, "0")}`;
    hist.commit(nxt, `step ${i}`);
  }
  assert.equal(hist.getCounts().undoCount, 25);
  for (let i = 0; i < 20; i++) {
    assert.equal(hist.undo().ok, true);
  }
  assert.equal(hist.getConfig().timeLocation.customClock, "09:05");
  assert.equal(hist.redo().ok, true);
  assert.equal(hist.getConfig().timeLocation.customClock, "09:06");
});

console.log(`\nALL ${passed} NODE PROTOCOL TESTS PASSED.`);
