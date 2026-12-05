(function () {
  "use strict";

  const Core = window.ZzzUiCore;
  const ManifestMod = window.ZzzUiAssetManifest;
  if (!Core || !ManifestMod) {
    throw new Error("缺少依赖脚本：zzz_ui_asset_manifest.js 或 zzz_ui_ai_protocol.js");
  }

  const manifest = ManifestMod.getActiveManifest();
  const $ = id => document.getElementById(id);

  const canvas = $("stage");
  const ctx = canvas.getContext("2d");
  const exportCanvas = document.createElement("canvas");
  const exportCtx = exportCanvas.getContext("2d");
  const bgVideo = $("bgVideo");
  const bgmAudio = $("bgmAudio");

  const NO_LINE_START = new Set("，。！？、；：）》”’…,.!?;:)]}".split(""));
  const ASSET_LIST = [
    "filmstrip_split/filmstrip_top_720p.png", "filmstrip_split/filmstrip_bottom_720p.png",
    "filmstrip_split/split_divider_2panel_720p.png", "filmstrip_split/split_divider_3panel_720p.png",
    "dialogue/dialogue_box_zzz_720p.png", "dialogue/continue_chevron_normal.png", "dialogue/continue_chevron_pulse.png",
    "dialogue/pill_auto_off.png", "dialogue/pill_auto_on.png", "dialogue/pill_menu_en.png", "dialogue/pill_menu_cn.png",
    "dialogue/pill_log.png", "dialogue/pill_skip.png", "dialogue/pill_hide.png",
    "choices/choice_pill_normal.png", "choices/choice_pill_selected.png",
    "hud_top_left/hud_top_left_bar_bg.png", "hud_top_left/period_morning.png", "hud_top_left/period_afternoon.png",
    "hud_top_left/period_evening.png", "hud_top_left/period_midnight.png",
    "hud_top_right_fkeys/btn_f1_event.png", "hud_top_right_fkeys/btn_f2_guide.png", "hud_top_right_fkeys/btn_f3_signal.png",
    "hud_top_right_fkeys/btn_f4_fund.png", "hud_top_right_fkeys/btn_tab_more.png",
    "hud_bottom_right_circles/btn_r_camera.png", "hud_bottom_right_circles/btn_m_map.png",
    "hud_bottom_right_circles/btn_e_interknot.png", "hud_bottom_right_circles/btn_i_storage.png",
    "hud_bottom_right_circles/btn_p_agents.png", "hud_bottom_right_circles/btn_q_messages.png",
    "hud_ambient_bubble/ambient_dialogue_bubble_bg.png",
    "quest/quest_bullet_commission.png", "quest/quest_bullet_main.png", "quest/waypoint_target_icon.png",
    "quest/quest_complete_zzz_bg.png", "quest/interact_pill_f.png"
  ];

  // --- Core State ---
  const history = Core.createHistoryManager(Core.createDefaultConfig(), Core.MAX_HISTORY_STEPS);
  let savedRevision = history.getRevision();
  let currentTime = Core.PRESET_META["2panel"].defaultTime;
  let selectedLineIndex = 0;
  let isPlaying = false;
  let isRecording = false;
  let cancelRecordingFlag = false;
  let rafId = null;
  let lastRafTs = 0;
  let isSyncingForm = false;
  let lastPeriodValue = history.getConfig().timeLocation.period;

  // AI Draft Preview State (isolated from committed history state!)
  let validatedProposal = null; // last successful result from Core.validateAiProposal
  let previewingDraft = false;  // when true, canvas renders validatedProposal.draftConfig without mutating history

  // Media State
  let hasBgVideo = false;
  let bgVideoSourceLabel = "模拟预览背景";
  let bgVideoObjUrl = null;
  let avatarFromFilePicker = null;
  let avatarFromConfigPath = null;
  let loadedAvatarPathKey = "";
  let loadedBgmSrcKey = "";

  const imgCache = {};

  function getCommittedConfig() {
    return history.getConfig();
  }

  function getActiveRenderConfig() {
    if (previewingDraft && validatedProposal && validatedProposal.draftConfig) {
      return validatedProposal.draftConfig;
    }
    return history.getConfig();
  }

  function hasUnsavedChanges() {
    return history.getRevision() !== savedRevision;
  }

  function setNotice(elId, msg, level = "") {
    const el = $(elId);
    if (!el) return;
    el.textContent = msg;
    el.className = "notice" + (level ? " " + level : "");
  }

  // --- Load Component Assets & Dynamic Fonts via Active Manifest ---
  function loadAsset(rel) {
    if (!imgCache[rel]) {
      const im = new Image();
      im.onload = () => renderCurrentStage();
      im.src = ManifestMod.resolveAssetUrl(rel, "component", manifest);
      imgCache[rel] = im;
    }
    return imgCache[rel];
  }
  ASSET_LIST.forEach(loadAsset);

  async function loadManifestFontsIfNeeded() {
    if (typeof FontFace !== "function" || !document.fonts) return;
    if (manifest.fontsBase === "../01_raw_sources/fonts/") return;
    const defs = [
      ["ZZZBold", "zh-cn-bold.ttf"],
      ["ZZZLight", "zh-cn-light.ttf"],
      ["ZZZImpact", "Impact.2f7e286.TTF"]
    ];
    for (let i = 0; i < defs.length; i++) {
      const [family, file] = defs[i];
      try {
        const url = ManifestMod.resolveAssetUrl(file, "font", manifest);
        const face = new FontFace(family, `url("${url}")`);
        const loaded = await face.load();
        document.fonts.add(loaded);
      } catch (_) {
        // Fall back silently to CSS @font-face / system font
      }
    }
    renderCurrentStage();
  }

  function ensureCanvasSize(cfg) {
    const c = cfg || getActiveRenderConfig();
    const w = c.meta.width || 1280;
    const h = c.meta.height || 720;
    if (canvas.width !== w || canvas.height !== h) {
      canvas.width = w;
      canvas.height = h;
    }
    if (exportCanvas.width !== w || exportCanvas.height !== h) {
      exportCanvas.width = w;
      exportCanvas.height = h;
    }
  }

  function refreshConfigAvatarImage(cfg) {
    const c = cfg || getActiveRenderConfig();
    const rawPath = (c.ambientBubble.avatarPath || "").trim();
    const resolved = ManifestMod.resolveAssetUrl(rawPath, "avatar", manifest);
    if (resolved === loadedAvatarPathKey) return;
    loadedAvatarPathKey = resolved;
    avatarFromConfigPath = null;
    if (!resolved) return;
    const im = new Image();
    im.onload = () => {
      if (loadedAvatarPathKey === resolved) {
        avatarFromConfigPath = im;
        renderCurrentStage();
      }
    };
    im.onerror = () => {
      if (loadedAvatarPathKey === resolved) avatarFromConfigPath = null;
    };
    im.src = resolved;
  }

  function refreshBgmSource(cfg) {
    const c = cfg || getActiveRenderConfig();
    const rawPath = (c.audio.bgmFile || "").trim();
    const resolved = ManifestMod.resolveAssetUrl(rawPath, "bgm", manifest);
    if (resolved === loadedBgmSrcKey) return;
    loadedBgmSrcKey = resolved;
    const wasPlaying = isPlaying;
    bgmAudio.pause();
    if (resolved) {
      bgmAudio.src = resolved;
      bgmAudio.load();
      if (wasPlaying) syncMediaToTime(currentTime, { forceSeek: true, shouldPlay: true });
    } else {
      bgmAudio.removeAttribute("src");
    }
  }

  function applyBgmAudioProperties(cfg) {
    const c = cfg || getActiveRenderConfig();
    const vol = Core.clamp(Core.parseNum(c.audio.bgmVolume, 0), 0, 1);
    bgmAudio.volume = vol;
    bgmAudio.muted = (vol <= 0);
  }

  function computeTargetBgmTime(t, cfg) {
    const c = cfg || getActiveRenderConfig();
    const start = Math.max(0, Core.parseNum(c.audio.bgmStartSec, 0));
    const rawTarget = start + Math.max(0, t);
    if (Number.isFinite(bgmAudio.duration) && bgmAudio.duration > 0) {
      return rawTarget % bgmAudio.duration;
    }
    return rawTarget;
  }

  function syncMediaToTime(t, opts = {}) {
    const c = getActiveRenderConfig();
    const forceSeek = !!opts.forceSeek;
    const shouldPlay = opts.shouldPlay !== undefined ? !!opts.shouldPlay : isPlaying;

    if (hasBgVideo && bgVideo.readyState >= 1) {
      const vDur = Number.isFinite(bgVideo.duration) && bgVideo.duration > 0 ? bgVideo.duration : c.meta.durationSec;
      const pastVideoEnd = t >= Math.max(0, vDur - 0.03);
      const vTarget = Core.clamp(t, 0, Math.max(0, vDur - 0.001));
      if (forceSeek || !shouldPlay || pastVideoEnd || Math.abs(bgVideo.currentTime - vTarget) > 0.18) {
        try { bgVideo.currentTime = vTarget; } catch (_) {}
      }
      if (shouldPlay && !pastVideoEnd) {
        if (bgVideo.paused) bgVideo.play().catch(() => {});
      } else {
        if (!bgVideo.paused) bgVideo.pause();
      }
    }

    applyBgmAudioProperties(c);
    const hasBgmSrc = !!(ManifestMod.resolveAssetUrl(c.audio.bgmFile || "", "bgm", manifest));
    const wantBgmPlay = shouldPlay && !!c.audio.bgmSyncEnabled && hasBgmSrc;
    if (!wantBgmPlay) {
      if (!bgmAudio.paused) bgmAudio.pause();
      if (bgmAudio.readyState >= 1 && (forceSeek || !shouldPlay)) {
        const aTarget = computeTargetBgmTime(t, c);
        if (Math.abs(bgmAudio.currentTime - aTarget) > 0.05) {
          try { bgmAudio.currentTime = aTarget; } catch (_) {}
        }
      }
    } else {
      if (bgmAudio.readyState >= 1) {
        const aTarget = computeTargetBgmTime(t, c);
        if (forceSeek || Math.abs(bgmAudio.currentTime - aTarget) > 0.18) {
          try { bgmAudio.currentTime = aTarget; } catch (_) {}
        }
      }
      if (bgmAudio.paused) bgmAudio.play().catch(() => {});
    }
  }

  // --- Commit Helper (with Undo/Redo & Draft Invalidation) ---
  function commitConfig(nextCfg, label, opts = {}) {
    const changed = history.commit(nextCfg, label);
    if (changed) {
      // Any committed edit invalidates active AI preview/proposal revision
      if (!opts.preserveDraft) {
        clearAiDraftState(false);
      }
    }
    syncAllViews();
    return changed;
  }

  function updateHeaderBadges() {
    const rev = history.getRevision();
    const counts = history.getCounts();
    $("revisionBadge").textContent = `版本 #${rev}`;
    $("unsavedPill").classList.toggle("show", hasUnsavedChanges());
    $("draftPill").classList.toggle("show", previewingDraft);
    $("draftPreviewBanner").classList.toggle("show", previewingDraft);
    if (previewingDraft && validatedProposal) {
      $("draftBannerText").textContent = `正在预览 AI 草案「${validatedProposal.intent}」（共 ${validatedProposal.diff.length} 项改动，尚未写入当前项目）`;
    }
    $("undoBtn").disabled = counts.undoCount === 0;
    $("redoBtn").disabled = counts.redoCount === 0;
    $("undoBtn").textContent = `↶ 撤销 (${counts.undoCount})`;
    $("redoBtn").textContent = `↷ 重做 (${counts.redoCount})`;
  }

  function updateTransportBounds() {
    const c = getActiveRenderConfig();
    const dur = Math.max(0.1, Core.parseNum(c.meta.durationSec, 6.0));
    const fps = Math.max(1, Core.parseNum(c.meta.fps, 30));
    const scrubber = $("scrubber");
    scrubber.min = "0";
    scrubber.max = String(dur);
    scrubber.step = String(1 / fps);
    currentTime = Core.clamp(currentTime, 0, dur);
    scrubber.value = String(currentTime);
    updateShotMeta();
  }

  function updateShotMeta() {
    const c = getActiveRenderConfig();
    const dur = Math.max(0.1, Core.parseNum(c.meta.durationSec, 6.0));
    const mins = Math.floor(currentTime / 60);
    const secs = (currentTime % 60).toFixed(2).padStart(5, "0");
    $("timecode").textContent = `${String(mins).padStart(2, "0")}:${secs} / ${dur.toFixed(2).padStart(5, "0")}s`;

    const splitLabel = c.toggles.splitDividerMode === "2panel"
      ? "双分屏"
      : (c.toggles.splitDividerMode === "3panel" ? "三分屏" : (c.toggles.showTopLeftHud ? "探索HUD" : "单画幅"));
    $("shotLayoutLabel").textContent = `${splitLabel} · ${c.meta.width}×${c.meta.height} · ${c.meta.fps} FPS`;

    const lines = c.dialogueLines || [];
    const activeIdx = lines.findIndex(l => currentTime >= Core.parseNum(l.startSec, 0) && currentTime < Core.parseNum(l.endSec, 0));
    if (activeIdx >= 0) {
      const ln = lines[activeIdx];
      $("shotLineLabel").textContent = `第 ${activeIdx + 1}/${lines.length} 句 · ${ln.speaker || "未填角色"}`;
    } else if (lines.length > 0) {
      $("shotLineLabel").textContent = `无激活对白（共 ${lines.length} 句）`;
    } else {
      $("shotLineLabel").textContent = "暂无台词";
    }

    $("shotMediaLabel").textContent = hasBgVideo
      ? bgVideoSourceLabel
      : ($("t_bgMock").checked ? "模拟预览背景" : "纯透明棋盘格");
  }

  // --- Structured Dialogue & Choices UI Rendering (DOM API only, zero raw innerHTML!) ---
  function renderDialogueEditor() {
    const cfg = getCommittedConfig();
    const lines = cfg.dialogueLines || [];
    const diag = Core.diagnoseDialogueLines(cfg);
    const listEl = $("dialogueList");
    listEl.textContent = "";

    const errTotal = diag.summary.invalidRange + diag.summary.overlap + diag.summary.exceedDuration;
    const warnTotal = diag.summary.tooFast + diag.summary.emptyText;
    const diagBox = $("dialogueDiagBox");
    const navBadge = $("dialogueNavBadge");

    if (errTotal > 0) {
      diagBox.className = "diag-summary has-err";
      diagBox.textContent = `发现 ${errTotal} 处时间错误（重叠 ${diag.summary.overlap}、超总长 ${diag.summary.exceedDuration}、非法范围 ${diag.summary.invalidRange}）${warnTotal > 0 ? `，另有 ${warnTotal} 条提醒` : ""}。`;
      navBadge.textContent = String(errTotal);
      navBadge.classList.add("show");
    } else if (warnTotal > 0) {
      diagBox.className = "diag-summary has-warn";
      diagBox.textContent = `时间轴合法，有 ${warnTotal} 条节奏/空句提醒（阅读偏快 ${diag.summary.tooFast}、空内容 ${diag.summary.emptyText}）。`;
      navBadge.classList.remove("show");
    } else {
      diagBox.className = "diag-summary";
      diagBox.textContent = `共 ${lines.length} 句台词，时间轴与阅读节奏正常。`;
      navBadge.classList.remove("show");
    }

    // Populate speaker datalist for batch rename
    const speakerList = $("speakerDatalist");
    speakerList.textContent = "";
    const speakers = Array.from(new Set(lines.map(l => (l.speaker || "").trim()).filter(Boolean)));
    speakers.forEach(sp => {
      const opt = document.createElement("option");
      opt.value = sp;
      speakerList.appendChild(opt);
    });

    if (lines.length === 0) {
      const empty = document.createElement("div");
      empty.className = "notice";
      empty.textContent = "暂无台词，点击右上角「＋ 新增台词」添加。";
      listEl.appendChild(empty);
      return;
    }

    lines.forEach((ln, idx) => {
      const card = document.createElement("div");
      const isActiveNow = currentTime >= Core.parseNum(ln.startSec, 0) && currentTime < Core.parseNum(ln.endSec, 0);
      card.className = "line-card" + (idx === selectedLineIndex ? " selected" : "") + (isActiveNow ? " active-now" : "");

      const head = document.createElement("div");
      head.className = "line-card-head";

      const idxBtn = document.createElement("span");
      idxBtn.className = "line-index";
      idxBtn.textContent = `#${idx + 1} · ${Core.parseNum(ln.startSec, 0).toFixed(2)}s ~ ${Core.parseNum(ln.endSec, 0).toFixed(2)}s`;
      idxBtn.title = "点击跳到本句开始时刻";
      idxBtn.onclick = () => jumpToLine(idx);

      const ops = document.createElement("div");
      ops.className = "btn-row";
      ops.style.gap = "4px";

      const mkOpBtn = (txt, title, disabled, fn) => {
        const b = document.createElement("button");
        b.type = "button";
        b.className = "btn sm";
        b.textContent = txt;
        b.title = title;
        b.disabled = !!disabled;
        b.onclick = e => { e.stopPropagation(); fn(); };
        return b;
      };

      ops.appendChild(mkOpBtn("定位", "跳到此句时刻", false, () => jumpToLine(idx)));
      ops.appendChild(mkOpBtn("↑", "上移", idx === 0, () => moveDialogueLine(idx, -1)));
      ops.appendChild(mkOpBtn("↓", "下移", idx === lines.length - 1, () => moveDialogueLine(idx, 1)));
      ops.appendChild(mkOpBtn("复制", "复制此句", false, () => duplicateDialogueLine(idx)));
      const delBtn = mkOpBtn("删", "删除此句", false, () => deleteDialogueLine(idx));
      delBtn.classList.add("danger");
      ops.appendChild(delBtn);

      head.appendChild(idxBtn);
      head.appendChild(ops);
      card.appendChild(head);

      const row = document.createElement("div");
      row.className = "grid-3";

      const mkField = (lblTxt, inputEl) => {
        const wrap = document.createElement("div");
        const lb = document.createElement("label");
        lb.className = "field-label";
        lb.textContent = lblTxt;
        wrap.appendChild(lb);
        wrap.appendChild(inputEl);
        return wrap;
      };

      const spInput = document.createElement("input");
      spInput.type = "text";
      spInput.value = ln.speaker || "";
      spInput.placeholder = "角色名";
      spInput.onfocus = () => { selectedLineIndex = idx; };
      spInput.onchange = () => updateDialogueLineField(idx, "speaker", spInput.value);

      const sInput = document.createElement("input");
      sInput.type = "number";
      sInput.min = "0";
      sInput.step = "0.05";
      sInput.value = String(ln.startSec);
      sInput.onfocus = () => { selectedLineIndex = idx; };
      sInput.onchange = () => {
        const val = Core.parseNum(sInput.value, NaN);
        if (!Number.isFinite(val) || val < 0) return;
        updateDialogueLineField(idx, "startSec", val);
      };

      const eInput = document.createElement("input");
      eInput.type = "number";
      eInput.min = "0";
      eInput.step = "0.05";
      eInput.value = String(ln.endSec);
      eInput.onfocus = () => { selectedLineIndex = idx; };
      eInput.onchange = () => {
        const val = Core.parseNum(eInput.value, NaN);
        if (!Number.isFinite(val) || val < 0) return;
        updateDialogueLineField(idx, "endSec", val);
      };

      row.appendChild(mkField("角色", spInput));
      row.appendChild(mkField("开始(秒)", sInput));
      row.appendChild(mkField("结束(秒)", eInput));
      card.appendChild(row);

      const txtArea = document.createElement("textarea");
      txtArea.style.minHeight = "56px";
      txtArea.value = ln.text || "";
      txtArea.placeholder = "输入中文台词内容";
      txtArea.onfocus = () => { selectedLineIndex = idx; };
      txtArea.onchange = () => updateDialogueLineField(idx, "text", txtArea.value);
      card.appendChild(mkField("台词文本", txtArea));

      const lineIssues = diag.perLine[idx] || [];
      if (lineIssues.length > 0) {
        const issWrap = document.createElement("div");
        issWrap.className = "line-issues";
        lineIssues.forEach(iss => {
          const tag = document.createElement("div");
          tag.className = "issue-tag " + iss.level;
          tag.textContent = iss.msg;
          issWrap.appendChild(tag);
        });
        card.appendChild(issWrap);
      }

      card.onclick = e => {
        if (["INPUT", "TEXTAREA", "BUTTON"].includes(e.target.tagName)) return;
        jumpToLine(idx);
      };

      listEl.appendChild(card);
    });
  }

  function jumpToLine(idx) {
    const lines = getActiveRenderConfig().dialogueLines || [];
    if (idx < 0 || idx >= lines.length) return;
    selectedLineIndex = idx;
    const ln = lines[idx];
    const s = Core.parseNum(ln.startSec, 0);
    const e = Core.parseNum(ln.endSec, s + 1);
    // Jump slightly past startSec so text is already visible on canvas
    const target = Math.min(Math.max(0, e - 0.05), s + Math.min(0.6, Math.max(0.05, (e - s) * 0.45)));
    currentTime = Core.clamp(target, 0, getActiveRenderConfig().meta.durationSec);
    syncMediaToTime(currentTime, { forceSeek: true });
    renderDialogueEditor();
    renderCurrentStage();
  }

  function updateDialogueLineField(idx, field, val) {
    const next = Core.deepClone(getCommittedConfig());
    if (!next.dialogueLines[idx]) return;
    next.dialogueLines[idx][field] = val;
    commitConfig(next, `修改第 ${idx + 1} 句台词`);
  }

  function addDialogueLine() {
    const next = Core.deepClone(getCommittedConfig());
    const lines = next.dialogueLines;
    const dur = next.meta.durationSec;
    const last = lines[lines.length - 1];
    const startSec = last ? Number(Math.min(dur - 0.1, Core.parseNum(last.endSec, 0) + 0.05).toFixed(2)) : 0.1;
    const endSec = Number(Math.min(dur, Math.max(startSec + 0.5, startSec + 2.5)).toFixed(2));
    const finalStart = endSec > startSec ? startSec : Math.max(0, Number((dur - 1.0).toFixed(2)));
    const finalEnd = endSec > finalStart ? endSec : dur;
    lines.push({
      id: `line_${String(lines.length + 1).padStart(2, "0")}`,
      speaker: last ? last.speaker : "铃",
      text: "在这里输入新台词。",
      startSec: finalStart,
      endSec: finalEnd
    });
    selectedLineIndex = lines.length - 1;
    commitConfig(next, "新增台词");
    jumpToLine(selectedLineIndex);
  }

  function duplicateDialogueLine(idx) {
    const next = Core.deepClone(getCommittedConfig());
    const src = next.dialogueLines[idx];
    if (!src) return;
    const span = Math.max(0.5, Core.parseNum(src.endSec, 2) - Core.parseNum(src.startSec, 0));
    const startSec = Number(Math.min(next.meta.durationSec - 0.1, Core.parseNum(src.endSec, 0) + 0.05).toFixed(2));
    const endSec = Number(Math.min(next.meta.durationSec, startSec + span).toFixed(2));
    const copy = {
      id: `line_${String(next.dialogueLines.length + 1).padStart(2, "0")}`,
      speaker: src.speaker,
      text: src.text,
      startSec: endSec > startSec ? startSec : src.startSec,
      endSec: endSec > startSec ? endSec : src.endSec
    };
    next.dialogueLines.splice(idx + 1, 0, copy);
    selectedLineIndex = idx + 1;
    commitConfig(next, `复制第 ${idx + 1} 句台词`);
  }

  function moveDialogueLine(idx, delta) {
    const next = Core.deepClone(getCommittedConfig());
    const to = idx + delta;
    if (to < 0 || to >= next.dialogueLines.length) return;
    const [moved] = next.dialogueLines.splice(idx, 1);
    next.dialogueLines.splice(to, 0, moved);
    selectedLineIndex = to;
    commitConfig(next, "调整台词顺序");
  }

  function deleteDialogueLine(idx) {
    const next = Core.deepClone(getCommittedConfig());
    if (!next.dialogueLines[idx]) return;
    next.dialogueLines.splice(idx, 1);
    selectedLineIndex = Math.max(0, Math.min(selectedLineIndex, next.dialogueLines.length - 1));
    commitConfig(next, `删除第 ${idx + 1} 句台词`);
  }

  function renderChoicesEditor() {
    const cfg = getCommittedConfig();
    const ch = cfg.choices;
    const wrap = $("choiceItemsList");
    wrap.textContent = "";
    (ch.items || []).forEach((txt, idx) => {
      const row = document.createElement("div");
      row.className = "choice-row";
      const num = document.createElement("span");
      num.className = "choice-num";
      num.textContent = `#${idx}`;
      const inp = document.createElement("input");
      inp.type = "text";
      inp.value = txt;
      inp.onchange = () => {
        const next = Core.deepClone(getCommittedConfig());
        next.choices.items[idx] = inp.value;
        commitConfig(next, `修改选项 #${idx}`);
      };
      const del = document.createElement("button");
      del.type = "button";
      del.className = "btn sm danger";
      del.textContent = "删";
      del.onclick = () => {
        const next = Core.deepClone(getCommittedConfig());
        next.choices.items.splice(idx, 1);
        const maxIdx = Math.max(0, next.choices.items.length - 1);
        next.choices.initialSelectedIndex = Core.clamp(next.choices.initialSelectedIndex, 0, maxIdx);
        next.choices.switchedSelectedIndex = Core.clamp(next.choices.switchedSelectedIndex, 0, maxIdx);
        commitConfig(next, `删除选项 #${idx}`);
      };
      row.appendChild(num);
      row.appendChild(inp);
      row.appendChild(del);
      wrap.appendChild(row);
    });
  }

  // --- Sync Form Controls <-> Config ---
  function syncFormFromConfig() {
    const cfg = getCommittedConfig();
    isSyncingForm = true;
    try {
      $("metaWidth").value = String(cfg.meta.width);
      $("metaHeight").value = String(cfg.meta.height);
      $("metaDurationSec").value = String(cfg.meta.durationSec);
      $("metaFps").value = String(cfg.meta.fps);

      $("splitMode").value = cfg.toggles.splitDividerMode;
      $("pillStyle").value = cfg.toggles.topRightPillStyle;
      $("t_film").checked = !!cfg.toggles.showFilmstripBars;
      $("t_dialogue").checked = !!cfg.toggles.showDialogueBox;
      $("t_autoOn").checked = !!cfg.toggles.showAutoPlayActive;
      $("t_topLeft").checked = !!cfg.toggles.showTopLeftHud;
      $("t_fkeys").checked = !!cfg.toggles.showTopRightFKeys;
      $("t_brCircles").checked = !!cfg.toggles.showBottomRightCircles;
      $("t_quest").checked = !!cfg.toggles.showQuestTracker;
      $("t_waypoint").checked = !!cfg.toggles.showWaypoint;
      $("t_complete").checked = !!cfg.toggles.showQuestComplete;
      $("t_ambient").checked = !!cfg.toggles.showAmbientBubble;
      $("t_choices").checked = !!cfg.toggles.showChoices;
      $("t_interact").checked = !!cfg.toggles.showInteractPrompt;

      $("bodyWeight").value = cfg.typography.dialogueBodyWeight;
      $("bgmFile").value = cfg.audio.bgmFile;
      $("bgmStart").value = String(cfg.audio.bgmStartSec);
      $("bgmVol").value = String(cfg.audio.bgmVolume);
      $("t_bgmSync").checked = !!cfg.audio.bgmSyncEnabled;
      $("t_typeSfx").checked = !!cfg.audio.enableTypewriterSfx;

      $("timeMode").value = cfg.timeLocation.timeMode;
      $("dayCn").value = cfg.timeLocation.dayOfWeekCn;
      $("dayEn").value = cfg.timeLocation.dayOfWeekEn;
      $("customClock").value = cfg.timeLocation.customClock;
      $("period").value = cfg.timeLocation.period;
      lastPeriodValue = cfg.timeLocation.period;
      $("periodLabel").value = cfg.timeLocation.periodLabel;
      $("locationName").value = cfg.timeLocation.locationName;

      $("questType").value = cfg.quest.type;
      $("waypointDist").value = cfg.quest.waypointDist;
      $("questPrimary").value = cfg.quest.primaryLine;
      $("questSecondary").value = cfg.quest.secondaryLine;
      $("completeLabelEn").value = cfg.quest.completeBanner.labelEn;
      $("completeTitleCn").value = cfg.quest.completeBanner.titleCn;
      $("completeStartSec").value = String(cfg.quest.completeBanner.startSec);
      $("completeEndSec").value = String(cfg.quest.completeBanner.endSec);
      $("t_completeEnabled").checked = !!cfg.quest.completeBanner.enabled;

      $("ambientText").value = cfg.ambientBubble.text;
      $("ambientStartSec").value = String(cfg.ambientBubble.startSec);
      $("ambientEndSec").value = String(cfg.ambientBubble.endSec);
      $("avatarPath").value = cfg.ambientBubble.avatarPath;

      $("animCharsPerSec").value = String(cfg.dialogueAnimation.charsPerSec);
      $("animBoxEnterSec").value = String(cfg.dialogueAnimation.boxEnterSec);

      $("choiceStartSec").value = String(cfg.choices.startSec);
      $("choiceEndSec").value = String(cfg.choices.endSec);
      $("choiceSwitchSec").value = String(cfg.choices.switchSelectedAtSec);
      $("choiceInitIdx").value = String(cfg.choices.initialSelectedIndex);
      $("choiceSwitchedIdx").value = String(cfg.choices.switchedSelectedIndex);

      $("rawJsonEditor").value = JSON.stringify(cfg, null, 2);

      // Highlight matching preset card
      document.querySelectorAll(".preset-card").forEach(btn => {
        const key = btn.getAttribute("data-preset");
        const p = Core.BUILTIN_PRESETS[key];
        btn.classList.toggle("active", !!(p && p.meta.layoutStyle === cfg.meta.layoutStyle));
      });
    } finally {
      isSyncingForm = false;
    }
  }

  function applyFormChange(changedId) {
    if (isSyncingForm) return;
    const next = Core.deepClone(getCommittedConfig());

    const wVal = Math.round(Core.parseNum($("metaWidth").value, next.meta.width));
    const hVal = Math.round(Core.parseNum($("metaHeight").value, next.meta.height));
    if (wVal >= 320 && wVal <= 7680) next.meta.width = wVal;
    if (hVal >= 180 && hVal <= 4320) next.meta.height = hVal;

    const durVal = Core.parseNum($("metaDurationSec").value, next.meta.durationSec);
    if (durVal > 0 && durVal <= 3600) next.meta.durationSec = durVal;
    const fpsVal = Core.parseNum($("metaFps").value, next.meta.fps);
    if (fpsVal > 0 && fpsVal <= 240) next.meta.fps = fpsVal;

    next.toggles.splitDividerMode = $("splitMode").value;
    next.toggles.topRightPillStyle = $("pillStyle").value;
    next.toggles.showFilmstripBars = $("t_film").checked;
    next.toggles.showDialogueBox = $("t_dialogue").checked;
    next.toggles.showAutoPlayActive = $("t_autoOn").checked;
    next.toggles.showTopLeftHud = $("t_topLeft").checked;
    next.toggles.showTopRightFKeys = $("t_fkeys").checked;
    next.toggles.showBottomRightCircles = $("t_brCircles").checked;
    next.toggles.showQuestTracker = $("t_quest").checked;
    next.toggles.showWaypoint = $("t_waypoint").checked;
    next.toggles.showQuestComplete = $("t_complete").checked;
    next.toggles.showAmbientBubble = $("t_ambient").checked;
    next.toggles.showChoices = $("t_choices").checked;
    next.toggles.showInteractPrompt = $("t_interact").checked;

    next.typography.dialogueBodyWeight = $("bodyWeight").value;
    next.audio.bgmFile = $("bgmFile").value.trim();
    next.audio.bgmStartSec = Math.max(0, Core.parseNum($("bgmStart").value, next.audio.bgmStartSec));
    next.audio.bgmVolume = Core.clamp(Core.parseNum($("bgmVol").value, next.audio.bgmVolume), 0, 1);
    next.audio.bgmVolumeDb = Core.volumeToDb(next.audio.bgmVolume);
    next.audio.bgmSyncEnabled = $("t_bgmSync").checked;
    next.audio.enableTypewriterSfx = $("t_typeSfx").checked;

    next.timeLocation.timeMode = $("timeMode").value;
    next.timeLocation.dayOfWeekCn = $("dayCn").value;
    next.timeLocation.dayOfWeekEn = $("dayEn").value;
    next.timeLocation.customClock = $("customClock").value;
    const newPeriod = $("period").value;
    if (changedId === "period" && newPeriod !== lastPeriodValue) {
      const curLabel = $("periodLabel").value.trim();
      if (!curLabel || curLabel === Core.PERIOD_MAP[lastPeriodValue]) {
        $("periodLabel").value = Core.PERIOD_MAP[newPeriod] || "上午";
      }
      lastPeriodValue = newPeriod;
    }
    next.timeLocation.period = newPeriod;
    next.timeLocation.periodLabel = $("periodLabel").value;
    next.timeLocation.locationName = $("locationName").value;

    next.quest.type = $("questType").value;
    next.quest.waypointDist = $("waypointDist").value;
    next.quest.primaryLine = $("questPrimary").value;
    next.quest.secondaryLine = $("questSecondary").value;
    next.quest.completeBanner.labelEn = $("completeLabelEn").value;
    next.quest.completeBanner.titleCn = $("completeTitleCn").value;
    next.quest.completeBanner.startSec = Math.max(0, Core.parseNum($("completeStartSec").value, next.quest.completeBanner.startSec));
    next.quest.completeBanner.endSec = Math.max(0, Core.parseNum($("completeEndSec").value, next.quest.completeBanner.endSec));
    next.quest.completeBanner.enabled = $("t_completeEnabled").checked;

    next.ambientBubble.text = $("ambientText").value;
    next.ambientBubble.startSec = Math.max(0, Core.parseNum($("ambientStartSec").value, next.ambientBubble.startSec));
    next.ambientBubble.endSec = Math.max(0, Core.parseNum($("ambientEndSec").value, next.ambientBubble.endSec));
    next.ambientBubble.avatarPath = $("avatarPath").value.trim();

    const cps = Core.parseNum($("animCharsPerSec").value, next.dialogueAnimation.charsPerSec);
    if (cps > 0 && cps <= 200) next.dialogueAnimation.charsPerSec = cps;
    const boxEnter = Core.parseNum($("animBoxEnterSec").value, next.dialogueAnimation.boxEnterSec);
    if (boxEnter > 0 && boxEnter <= 10) next.dialogueAnimation.boxEnterSec = boxEnter;

    next.choices.startSec = Math.max(0, Core.parseNum($("choiceStartSec").value, next.choices.startSec));
    next.choices.endSec = Math.max(0, Core.parseNum($("choiceEndSec").value, next.choices.endSec));
    next.choices.switchSelectedAtSec = Math.max(0, Core.parseNum($("choiceSwitchSec").value, next.choices.switchSelectedAtSec));
    const maxIdx = Math.max(0, next.choices.items.length - 1);
    next.choices.initialSelectedIndex = Core.clamp(Math.round(Core.parseNum($("choiceInitIdx").value, next.choices.initialSelectedIndex)), 0, maxIdx);
    next.choices.switchedSelectedIndex = Core.clamp(Math.round(Core.parseNum($("choiceSwitchedIdx").value, next.choices.switchedSelectedIndex)), 0, maxIdx);

    commitConfig(next, `编辑 ${changedId || "参数"}`);
    if (changedId === "bgmStart" || changedId === "bgmFile") {
      syncMediaToTime(currentTime, { forceSeek: true });
    }
  }

  function syncAllViews() {
    const activeCfg = getActiveRenderConfig();
    ensureCanvasSize(activeCfg);
    syncFormFromConfig();
    renderDialogueEditor();
    renderChoicesEditor();
    updateHeaderBadges();
    updateTransportBounds();
    refreshConfigAvatarImage(activeCfg);
    refreshBgmSource(activeCfg);
    applyBgmAudioProperties(activeCfg);
    renderCurrentStage();
  }

  // --- Canvas Renderer (Exact v4.5 720p/1080p Parity & HUD Positioning) ---
  function easeOutCubic(x) {
    const t = Core.clamp(x, 0, 1);
    return 1 - Math.pow(1 - t, 3);
  }

  function drawImg(targetCtx, rel, x, y, w, h) {
    const im = imgCache[rel];
    if (im && im.complete && im.naturalWidth > 0) {
      if (w && h) targetCtx.drawImage(im, x, y, w, h);
      else targetCtx.drawImage(im, x, y);
    }
  }

  function drawShadowText(targetCtx, txt, x, y, font, fill, align = "left", base = "middle") {
    targetCtx.save();
    targetCtx.font = font;
    targetCtx.textAlign = align;
    targetCtx.textBaseline = base;
    targetCtx.fillStyle = "rgba(0,0,0,0.86)";
    targetCtx.fillText(txt, x, y + 2);
    targetCtx.fillStyle = "rgba(0,0,0,0.55)";
    targetCtx.fillText(txt, x + 1, y + 2);
    targetCtx.fillStyle = fill;
    targetCtx.fillText(txt, x, y);
    targetCtx.restore();
  }

  function computeVisibleText(cfg, line, t) {
    const anim = cfg.dialogueAnimation;
    const elapsed = Math.max(0, t - Core.parseNum(line.startSec, 0));
    const step = 1 / Math.max(0.1, Core.parseNum(anim.charsPerSec, 26));
    const pauses = anim.punctuationPauseSec || {};
    let acc = 0;
    let count = 0;
    const full = String(line.text || "");
    for (let i = 0; i < full.length; i++) {
      const ch = full[i];
      acc += step;
      if (elapsed >= acc) {
        count++;
        const p = Core.parseNum(pauses[ch], 0);
        if (p > 0) acc += p;
      } else {
        break;
      }
    }
    return { text: full.slice(0, count), done: count >= full.length };
  }

  function wrapKinsoku(targetCtx, text, maxW) {
    const out = [];
    let cur = "";
    for (let i = 0; i < text.length; i++) {
      const ch = text[i];
      if (ch === "\n") {
        out.push(cur);
        cur = "";
        continue;
      }
      if (targetCtx.measureText(cur + ch).width > maxW && cur) {
        if (NO_LINE_START.has(ch)) {
          out.push(cur + ch);
          cur = "";
        } else {
          out.push(cur);
          cur = ch;
        }
      } else {
        cur += ch;
      }
    }
    if (cur) out.push(cur);
    return out;
  }

  function renderFrame(t, options = {}) {
    const cfg = options.config || getActiveRenderConfig();
    const targetCanvas = options.targetCanvas || canvas;
    const targetCtx = options.targetCtx || ctx;
    const transparentOnly = !!options.transparentOnly;

    targetCtx.setTransform(1, 0, 0, 1, 0, 0);
    targetCtx.clearRect(0, 0, targetCanvas.width, targetCanvas.height);
    targetCtx.setTransform(targetCanvas.width / 1280, 0, 0, targetCanvas.height / 720, 0, 0);
    const w = 1280;
    const h = 720;

    if (!transparentOnly) {
      if (hasBgVideo && bgVideo.readyState >= 2) {
        targetCtx.drawImage(bgVideo, 0, 0, w, h);
      } else if ($("t_bgMock").checked) {
        const g = targetCtx.createLinearGradient(0, 0, w, h);
        g.addColorStop(0, "#243347");
        g.addColorStop(0.55, "#3d4f63");
        g.addColorStop(1, "#18202b");
        targetCtx.fillStyle = g;
        targetCtx.fillRect(0, 0, w, h);
      }
    }

    const toggles = cfg.toggles;
    const tl = cfg.timeLocation;
    const q = cfg.quest;
    const ab = cfg.ambientBubble;

    if (toggles.splitDividerMode === "2panel") {
      drawImg(targetCtx, "filmstrip_split/split_divider_2panel_720p.png", 0, 0);
    } else if (toggles.splitDividerMode === "3panel") {
      drawImg(targetCtx, "filmstrip_split/split_divider_3panel_720p.png", 0, 0);
    }

    if (toggles.showFilmstripBars) {
      drawImg(targetCtx, "filmstrip_split/filmstrip_top_720p.png", 0, 0);
      drawImg(targetCtx, "filmstrip_split/filmstrip_bottom_720p.png", 0, h - 89);
    }

    if (toggles.showTopLeftHud) {
      const lx = 18, ly = 14;
      drawImg(targetCtx, "hud_top_left/hud_top_left_bar_bg.png", lx, ly);
      const period = Core.VALID_PERIODS.has(tl.period) ? tl.period : "morning";
      drawImg(targetCtx, `hud_top_left/period_${period}.png`, lx + 286, ly + 8, 46, 46);
      const dayTagFont = /[\u3400-\u9fff]/.test(tl.dayOfWeekEn)
        ? '14px "ZZZBold", "Noto Sans SC", sans-serif'
        : '14px "ZZZImpact", Impact, sans-serif';
      drawShadowText(targetCtx, tl.dayOfWeekEn, lx + 72, ly + 22, dayTagFont, "#b0d700");
      const pCn = tl.periodLabel || Core.PERIOD_MAP[period] || "上午";
      drawShadowText(targetCtx, `${tl.dayOfWeekCn} · ${pCn}`, lx + 110, ly + 21, '16px "ZZZBold", "Noto Sans SC", sans-serif', "#f5f7fa");
      if (tl.timeMode === "extended_clock") {
        drawShadowText(targetCtx, tl.customClock, lx + 216, ly + 22, '16px "ZZZImpact", Impact, sans-serif', "#c4ec00");
      }
      drawShadowText(targetCtx, tl.locationName, lx + 72, ly + 43, '13px "ZZZLight", "Noto Sans SC", sans-serif', "#c4cad6");
    }

    if (toggles.showQuestTracker) {
      const qx = 22, qy = 86;
      const bulletRel = q.type === "main" ? "quest/quest_bullet_main.png" : "quest/quest_bullet_commission.png";
      drawImg(targetCtx, bulletRel, qx, qy);
      drawShadowText(targetCtx, q.primaryLine, qx + 30, qy + 12, '16px "ZZZBold", "Noto Sans SC", sans-serif', "#f5f7fa");
      if (q.secondaryLine) {
        targetCtx.save();
        targetCtx.strokeStyle = "rgba(245,247,250,0.9)";
        targetCtx.lineWidth = 2;
        targetCtx.beginPath();
        targetCtx.arc(qx + 12, qy + 39, 5, 0, Math.PI * 2);
        targetCtx.stroke();
        targetCtx.restore();
        drawShadowText(targetCtx, q.secondaryLine, qx + 30, qy + 39, '14px "ZZZLight", "Noto Sans SC", sans-serif', "#ebeff6");
      }
    }

    if (toggles.showWaypoint) {
      const wx = 240, wy = 396;
      drawImg(targetCtx, "quest/waypoint_target_icon.png", wx, wy);
      drawShadowText(targetCtx, q.waypointDist, wx + 42, wy + 18, '15px "ZZZImpact", Impact, sans-serif', "#f5f7fa");
    }

    if (toggles.showTopRightFKeys) {
      const fIcons = ["btn_f1_event.png", "btn_f2_guide.png", "btn_f3_signal.png", "btn_f4_fund.png", "btn_tab_more.png"];
      let fx = w - 22 - fIcons.length * 52 + 8;
      fIcons.forEach(f => {
        drawImg(targetCtx, "hud_top_right_fkeys/" + f, fx, 14);
        fx += 52;
      });
    }

    if (toggles.showAmbientBubble && ab) {
      const s = Core.parseNum(ab.startSec, 0.4);
      const e = Core.parseNum(ab.endSec, 5.8);
      if (t >= s && t <= e) {
        const en = easeOutCubic((t - s) / 0.20);
        const bx = Math.round(w - 442 + (1 - en) * 24);
        targetCtx.save();
        targetCtx.globalAlpha = en;
        drawImg(targetCtx, "hud_ambient_bubble/ambient_dialogue_bubble_bg.png", bx, 14);
        const activeAvatar = avatarFromFilePicker || avatarFromConfigPath;
        if (activeAvatar) {
          targetCtx.save();
          targetCtx.beginPath();
          targetCtx.arc(bx + 388, 14 + 30, 20, 0, Math.PI * 2);
          targetCtx.clip();
          const side = Math.min(activeAvatar.naturalWidth || activeAvatar.width, activeAvatar.naturalHeight || activeAvatar.height);
          const sx = ((activeAvatar.naturalWidth || activeAvatar.width) - side) / 2;
          const sy = ((activeAvatar.naturalHeight || activeAvatar.height) - side) / 2;
          targetCtx.drawImage(activeAvatar, sx, sy, side, side, bx + 368, 14 + 10, 40, 40);
          targetCtx.restore();
        }
        drawShadowText(targetCtx, ab.text, bx + 24, 14 + 30, '16px "ZZZBold", "Noto Sans SC", sans-serif', "#f5f7fa");
        targetCtx.restore();
      }
    }

    if (toggles.topRightPillStyle !== "none") {
      const ry = toggles.showFilmstripBars ? 66 : 18;
      let rx = w - 32;
      const autoRel = toggles.showAutoPlayActive ? "dialogue/pill_auto_on.png" : "dialogue/pill_auto_off.png";
      const list = toggles.topRightPillStyle === "auto_only"
        ? [autoRel]
        : toggles.topRightPillStyle === "menu_only"
          ? ["dialogue/pill_menu_cn.png"]
          : toggles.topRightPillStyle === "auto_and_menu"
            ? ["dialogue/pill_menu_cn.png", autoRel]
            : ["dialogue/pill_hide.png", "dialogue/pill_skip.png", "dialogue/pill_log.png", autoRel];
      list.forEach(rel => {
        const pw = (imgCache[rel] && imgCache[rel].naturalWidth) || 148;
        rx -= pw;
        drawImg(targetCtx, rel, rx, ry);
        rx -= 10;
      });
    }

    if (toggles.showBottomRightCircles) {
      let ux = w - 24 - 2 * 56 + 8;
      ["btn_r_camera.png", "btn_m_map.png"].forEach(f => {
        drawImg(targetCtx, "hud_bottom_right_circles/" + f, ux, h - 144);
        ux += 56;
      });
      let lx = w - 24 - 4 * 56 + 8;
      ["btn_e_interknot.png", "btn_i_storage.png", "btn_p_agents.png", "btn_q_messages.png"].forEach(f => {
        drawImg(targetCtx, "hud_bottom_right_circles/" + f, lx, h - 76);
        lx += 56;
      });
    }

    const cb = q.completeBanner || {};
    if (toggles.showQuestComplete && cb.enabled !== false) {
      const s = Core.parseNum(cb.startSec, 4.4);
      const e = Core.parseNum(cb.endSec, 5.9);
      if (t >= s && t <= e) {
        const en = easeOutCubic((t - s) / 0.24);
        const ex = t > e - 0.24 ? easeOutCubic((e - t) / 0.24) : 1;
        const bx = Math.round(420 - (1 - en) * 32);
        targetCtx.save();
        targetCtx.globalAlpha = en * ex;
        drawImg(targetCtx, "quest/quest_complete_zzz_bg.png", bx, 98);
        const label = cb.labelEn || "委托进度更新";
        const labelFont = /[\u3400-\u9fff]/.test(label)
          ? '12px "ZZZBold", "Noto Sans SC", sans-serif'
          : '12px "ZZZImpact", Impact, sans-serif';
        drawShadowText(targetCtx, label, bx + 64, 118, labelFont, "#b0d700");
        drawShadowText(targetCtx, cb.titleCn || "阶段目标已完成", bx + 64, 140, '19px "ZZZBold", "Noto Sans SC", sans-serif', "#f5f7fa");
        targetCtx.restore();
      }
    }

    if (toggles.showInteractPrompt) {
      drawImg(targetCtx, "quest/interact_pill_f.png", 784, 412);
    }

    const ch = cfg.choices;
    if (toggles.showChoices && ch && Array.isArray(ch.items) && ch.items.length > 0) {
      const cs = Core.parseNum(ch.startSec, 3.3);
      const ce = Core.parseNum(ch.endSec, 5.8);
      if (t >= cs && t <= ce) {
        const sw = Core.parseNum(ch.switchSelectedAtSec, 4.3);
        const sel = t >= sw ? Core.parseNum(ch.switchedSelectedIndex, 1) : Core.parseNum(ch.initialSelectedIndex, 0);
        const en = easeOutCubic((t - cs) / 0.20);
        const baseY = 398 - (ch.items.length - 2) * 56;
        targetCtx.save();
        targetCtx.globalAlpha = en;
        ch.items.forEach((txt, idx) => {
          const isSel = idx === sel;
          const px = Math.round(816 + (1 - en) * 26 - (isSel ? 12 : 0));
          const py = baseY + idx * 54;
          drawImg(targetCtx, isSel ? "choices/choice_pill_selected.png" : "choices/choice_pill_normal.png", px, py);
          if (isSel) {
            targetCtx.save();
            targetCtx.font = '16px "ZZZBold", "Noto Sans SC", sans-serif';
            targetCtx.fillStyle = "#101114";
            targetCtx.textAlign = "left";
            targetCtx.textBaseline = "middle";
            targetCtx.fillText(txt, px + 46, py + 23);
            targetCtx.restore();
          } else {
            drawShadowText(targetCtx, txt, px + 46, py + 23, '16px "ZZZLight", "Noto Sans SC", sans-serif', "#f5f7fa");
          }
        });
        targetCtx.restore();
      }
    }

    if (toggles.showDialogueBox && Array.isArray(cfg.dialogueLines) && cfg.dialogueLines.length > 0) {
      const active = cfg.dialogueLines.find(l => t >= Core.parseNum(l.startSec, 0) && t < Core.parseNum(l.endSec, 0));
      if (active) {
        const enterSec = Math.max(0.01, Core.parseNum(cfg.dialogueAnimation.boxEnterSec, 0.22));
        const firstStart = Core.parseNum(cfg.dialogueLines[0].startSec, 0);
        const en = easeOutCubic((t - firstStart) / enterSec);
        const bx = 260;
        const by = Math.round(520 + (1 - en) * 14);
        targetCtx.save();
        targetCtx.globalAlpha = en;
        drawImg(targetCtx, "dialogue/dialogue_box_zzz_720p.png", bx, by);
        drawShadowText(targetCtx, active.speaker, bx + 380, by + 16, '17px "ZZZBold", "Noto Sans SC", sans-serif', "#f5f7fa", "center", "middle");
        const visObj = computeVisibleText(cfg, active, t);
        const bFont = cfg.typography.dialogueBodyWeight === "light"
          ? '21px "ZZZLight", "Noto Sans SC", sans-serif'
          : '21px "ZZZBold", "Noto Sans SC", sans-serif';
        targetCtx.font = bFont;
        const lines = wrapKinsoku(targetCtx, visObj.text, 650);
        const sy = by + (lines.length <= 1 ? 72 : 58);
        lines.forEach((ln, i) => drawShadowText(targetCtx, ln, bx + 46, sy + i * 32, bFont, "#f5f7fa", "left", "top"));
        if (visObj.done) {
          const px = Math.sin(t * Math.PI * 2) * 2.5;
          const chevRel = Math.sin(t * Math.PI * 2) > 0
            ? "dialogue/continue_chevron_pulse.png"
            : "dialogue/continue_chevron_normal.png";
          drawImg(targetCtx, chevRel, bx + 716 + px, by + 128);
        }
        targetCtx.restore();
      }
    }
  }

  function renderCurrentStage() {
    updateShotMeta();
    $("scrubber").value = String(currentTime);
    renderFrame(currentTime, { targetCanvas: canvas, targetCtx: ctx, transparentOnly: false });
  }

  // --- Playback Transport ---
  function stopPlayback() {
    isPlaying = false;
    if (rafId !== null) {
      cancelAnimationFrame(rafId);
      rafId = null;
    }
    lastRafTs = 0;
    $("playBtn").textContent = "▶ 播放";
    syncMediaToTime(currentTime, { forceSeek: false, shouldPlay: false });
  }

  function startPlayback() {
    if (isRecording) return;
    if (rafId !== null) {
      cancelAnimationFrame(rafId);
      rafId = null;
    }
    const dur = Math.max(0.1, Core.parseNum(getActiveRenderConfig().meta.durationSec, 6.0));
    if (currentTime >= dur) currentTime = 0;
    isPlaying = true;
    lastRafTs = 0;
    $("playBtn").textContent = "⏸ 暂停";
    syncMediaToTime(currentTime, { forceSeek: true, shouldPlay: true });
    rafId = requestAnimationFrame(playbackTick);
  }

  function playbackTick(ts) {
    if (!isPlaying) {
      rafId = null;
      return;
    }
    if (!lastRafTs) lastRafTs = ts;
    const dt = Math.min(0.1, Math.max(0, (ts - lastRafTs) / 1000));
    lastRafTs = ts;
    const dur = Math.max(0.1, Core.parseNum(getActiveRenderConfig().meta.durationSec, 6.0));
    let nextTime = currentTime + dt;
    let wrapped = false;
    if (nextTime >= dur) {
      nextTime = 0;
      wrapped = true;
    }
    currentTime = nextTime;
    syncMediaToTime(currentTime, { forceSeek: wrapped, shouldPlay: true });
    renderCurrentStage();
    rafId = requestAnimationFrame(playbackTick);
  }

  // --- AI Assistant Workflow (P0 Zero-API Closed Loop) ---
  function getUserSelectedScopes() {
    return Array.from(document.querySelectorAll(".ai-scope-cb"))
      .filter(cb => cb.checked)
      .map(cb => cb.value);
  }

  function formatDiffValue(v) {
    if (v === null || v === undefined) return "（无）";
    if (typeof v === "string") return v === "" ? '""' : v;
    if (typeof v === "boolean") return v ? "是 (true)" : "否 (false)";
    if (typeof v === "object") return JSON.stringify(v);
    return String(v);
  }

  function renderAiDiff(result) {
    const box = $("aiDiffContainer");
    box.textContent = "";
    if (!result) return;

    const badgeText = { added: "新增", removed: "删除", modified: "修改" };
    (result.diff || []).forEach(d => {
      const item = document.createElement("div");
      item.className = "diff-item";

      const head = document.createElement("div");
      head.className = "diff-head";
      const badge = document.createElement("span");
      badge.className = "diff-badge " + d.type;
      badge.textContent = badgeText[d.type] || d.type;
      const title = document.createElement("span");
      title.textContent = `${d.label} (${d.path})`;
      head.appendChild(badge);
      head.appendChild(title);

      const vals = document.createElement("div");
      vals.className = "diff-vals";
      const vb = document.createElement("div");
      vb.className = "diff-before";
      vb.textContent = `原：${formatDiffValue(d.before)}`;
      const va = document.createElement("div");
      va.className = "diff-after";
      va.textContent = `新：${formatDiffValue(d.after)}`;
      vals.appendChild(vb);
      vals.appendChild(va);

      item.appendChild(head);
      item.appendChild(vals);
      box.appendChild(item);
    });

    (result.ignoredOutOfScope || []).forEach(ig => {
      const item = document.createElement("div");
      item.className = "diff-item";
      const head = document.createElement("div");
      head.className = "diff-head";
      const badge = document.createElement("span");
      badge.className = "diff-badge ignored";
      badge.textContent = "已锁定保留";
      const title = document.createElement("span");
      title.textContent = `${ig.label} (${ig.path})`;
      head.appendChild(badge);
      head.appendChild(title);

      const note = document.createElement("div");
      note.style.fontSize = "11.5px";
      note.style.color = "var(--muted)";
      note.textContent = `未授权范围，保留原值：${formatDiffValue(ig.keptValue)}`;
      item.appendChild(head);
      item.appendChild(note);
      box.appendChild(item);
    });
  }

  function clearAiDraftState(rerender = true) {
    validatedProposal = null;
    previewingDraft = false;
    $("aiPreviewBtn").disabled = true;
    $("aiApplyBtn").disabled = true;
    $("aiCancelBtn").disabled = true;
    $("aiDiffContainer").textContent = "";
    if (rerender) {
      updateHeaderBadges();
      const cfg = getCommittedConfig();
      ensureCanvasSize(cfg);
      updateTransportBounds();
      refreshConfigAvatarImage(cfg);
      refreshBgmSource(cfg);
      applyBgmAudioProperties(cfg);
      renderCurrentStage();
    }
  }

  function runValidateProposal(inputOverride, scopesOverride) {
    const raw = inputOverride !== undefined ? inputOverride : $("aiProposalInput").value;
    const scopes = Array.isArray(scopesOverride) ? scopesOverride : getUserSelectedScopes();
    const res = Core.validateAiProposal(raw, {
      currentConfig: getCommittedConfig(),
      currentRevision: history.getRevision(),
      authorizedScopes: scopes,
      manifest
    });

    if (!res.ok) {
      validatedProposal = null;
      previewingDraft = false;
      $("aiPreviewBtn").disabled = true;
      $("aiApplyBtn").disabled = true;
      $("aiCancelBtn").disabled = true;
      $("aiDiffContainer").textContent = "";
      setNotice("aiValidationStatus", "校验拒绝（当前项目未改动）：\n• " + res.errors.join("\n• "), "err");
      updateHeaderBadges();
      renderCurrentStage();
      return res;
    }

    validatedProposal = res;
    $("aiPreviewBtn").disabled = false;
    $("aiApplyBtn").disabled = false;
    $("aiCancelBtn").disabled = !previewingDraft;
    const warnMsg = res.warnings.length ? ` 提示：${res.warnings.join("；")}` : "";
    setNotice(
      "aiValidationStatus",
      `校验通过（baseRevision=#${res.baseRevision}，有效范围：${res.effectiveScopes.join(", ")}，共 ${res.diff.length} 项改动）。请点击「预览草案」确认后再「应用草案」。${warnMsg}`,
      "ok"
    );
    renderAiDiff(res);
    return res;
  }

  function enterDraftPreview(inputOverride, scopesOverride) {
    const sourceToCheck = inputOverride !== undefined ? inputOverride : (
      validatedProposal ? {
        protocol: Core.PROTOCOL_ID,
        baseRevision: validatedProposal.baseRevision,
        intent: validatedProposal.intent,
        allowedScopes: validatedProposal.effectiveScopes,
        config: validatedProposal.draftConfig
      } : undefined
    );
    const res = sourceToCheck !== undefined ? runValidateProposal(sourceToCheck, scopesOverride) : null;
    if (!res || !res.ok) {
      return res || { ok: false, errors: ["请先校验合法的 AI 提案"] };
    }
    stopPlayback();
    previewingDraft = true;
    $("aiCancelBtn").disabled = false;
    const draftCfg = res.draftConfig;
    ensureCanvasSize(draftCfg);
    updateHeaderBadges();
    updateTransportBounds();
    refreshConfigAvatarImage(draftCfg);
    refreshBgmSource(draftCfg);
    applyBgmAudioProperties(draftCfg);
    // Jump to first dialogue line if present so user sees draft immediately
    if (draftCfg.dialogueLines && draftCfg.dialogueLines.length > 0) {
      const l0 = draftCfg.dialogueLines[0];
      currentTime = Core.clamp(Core.parseNum(l0.startSec, 0) + 0.5, 0, draftCfg.meta.durationSec);
    }
    syncMediaToTime(currentTime, { forceSeek: true, shouldPlay: false });
    renderCurrentStage();
    setNotice("aiValidationStatus", `正在画布预览 AI 草案「${res.intent}」（当前项目版本仍为 #${history.getRevision()}，未写入）。`, "warn");
    return { ok: true, previewing: true, baseRevision: res.baseRevision, diffCount: res.diff.length, diff: res.diff };
  }

  function cancelDraftPreview() {
    previewingDraft = false;
    $("aiCancelBtn").disabled = true;
    const committed = getCommittedConfig();
    ensureCanvasSize(committed);
    updateHeaderBadges();
    updateTransportBounds();
    refreshConfigAvatarImage(committed);
    refreshBgmSource(committed);
    applyBgmAudioProperties(committed);
    syncMediaToTime(currentTime, { forceSeek: true, shouldPlay: false });
    renderCurrentStage();
    if (validatedProposal) {
      setNotice("aiValidationStatus", "已取消草案预览，画布已恢复为当前项目状态（零残留改动）。", "");
    }
    return { ok: true, previewing: false, revision: history.getRevision() };
  }

  function applyValidatedProposal(inputOverride, scopesOverride) {
    // Re-validate against LIVE currentRevision at apply time so stale drafts can NEVER overwrite newer manual edits!
    const sourceToCheck = inputOverride !== undefined ? inputOverride : (
      validatedProposal
        ? {
            protocol: Core.PROTOCOL_ID,
            baseRevision: validatedProposal.baseRevision,
            intent: validatedProposal.intent,
            allowedScopes: validatedProposal.effectiveScopes,
            config: validatedProposal.draftConfig
          }
        : $("aiProposalInput").value
    );
    const scopes = Array.isArray(scopesOverride) ? scopesOverride : getUserSelectedScopes();
    const recheck = Core.validateAiProposal(sourceToCheck, {
      currentConfig: getCommittedConfig(),
      currentRevision: history.getRevision(),
      authorizedScopes: scopes,
      manifest
    });

    if (!recheck.ok) {
      previewingDraft = false;
      validatedProposal = null;
      $("aiPreviewBtn").disabled = true;
      $("aiApplyBtn").disabled = true;
      $("aiCancelBtn").disabled = true;
      updateHeaderBadges();
      renderCurrentStage();
      setNotice("aiValidationStatus", "应用被拒绝（项目可能已被手动编辑或提案非法，当前项目未改动）：\n• " + recheck.errors.join("\n• "), "err");
      return recheck;
    }

    stopPlayback();
    const diffCount = recheck.diff.length;
    previewingDraft = false;
    validatedProposal = null;
    commitConfig(recheck.draftConfig, `AI 提案：${recheck.intent}`);
    $("aiDiffContainer").textContent = "";
    $("aiPreviewBtn").disabled = true;
    $("aiApplyBtn").disabled = true;
    $("aiCancelBtn").disabled = true;
    setNotice("aiValidationStatus", `已应用 AI 提案「${recheck.intent}」（共 ${diffCount} 项改动，新版本 #${history.getRevision()}，随时可点顶部「撤销」回退）。`, "ok");
    return { ok: true, applied: true, revision: history.getRevision(), diffCount, diff: recheck.diff };
  }

  // --- Navigation Tabs ---
  document.querySelectorAll(".nav-btn").forEach(btn => {
    btn.onclick = () => {
      const target = btn.getAttribute("data-section");
      document.querySelectorAll(".nav-btn").forEach(b => b.classList.toggle("active", b === btn));
      document.querySelectorAll(".section-pane").forEach(p => p.classList.toggle("active", p.id === "sec-" + target));
    };
  });

  // --- Project & Presets Events ---
  document.querySelectorAll(".preset-card").forEach(btn => {
    btn.onclick = () => {
      const key = btn.getAttribute("data-preset");
      const preset = Core.BUILTIN_PRESETS[key];
      if (!preset) return;
      stopPlayback();
      const res = Core.validateConfigObject(preset, { mode: "compat", manifest });
      if (!res.ok) return;
      currentTime = Core.clamp(Core.PRESET_META[key].defaultTime, 0, res.config.meta.durationSec);
      selectedLineIndex = 0;
      commitConfig(res.config, `切换预设：${Core.PRESET_META[key].label}`);
      syncMediaToTime(currentTime, { forceSeek: true, shouldPlay: false });
      setNotice("exportStatus", `已应用预设「${Core.PRESET_META[key].label}」（可随时撤销）。`, "ok");
    };
  });

  $("res720Btn").onclick = () => {
    const next = Core.deepClone(getCommittedConfig());
    next.meta.width = 1280;
    next.meta.height = 720;
    commitConfig(next, "切换画布 720p");
  };
  $("res1080Btn").onclick = () => {
    const next = Core.deepClone(getCommittedConfig());
    next.meta.width = 1920;
    next.meta.height = 1080;
    commitConfig(next, "切换画布 1080p");
  };

  // --- Undo / Redo ---
  function performUndo() {
    stopPlayback();
    clearAiDraftState(false);
    const res = history.undo();
    if (!res.ok) return res;
    syncAllViews();
    setNotice("exportStatus", `已撤销「${res.label}」（当前版本 #${res.revision}）。`, "");
    return res;
  }

  function performRedo() {
    stopPlayback();
    clearAiDraftState(false);
    const res = history.redo();
    if (!res.ok) return res;
    syncAllViews();
    setNotice("exportStatus", `已重做「${res.label}」（当前版本 #${res.revision}）。`, "");
    return res;
  }

  $("undoBtn").onclick = performUndo;
  $("redoBtn").onclick = performRedo;

  document.addEventListener("keydown", e => {
    const tag = document.activeElement && document.activeElement.tagName;
    if (tag === "INPUT" || tag === "TEXTAREA" || tag === "SELECT") return;
    if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === "z") {
      e.preventDefault();
      if (e.shiftKey) performRedo(); else performUndo();
    } else if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === "y") {
      e.preventDefault();
      performRedo();
    }
  });

  // --- Dialogue & Batch Tools Events ---
  $("addLineBtn").onclick = addDialogueLine;
  $("addChoiceBtn").onclick = () => {
    const next = Core.deepClone(getCommittedConfig());
    next.choices.items.push(`新选项 ${next.choices.items.length + 1}`);
    commitConfig(next, "新增分支选项");
  };

  $("runReplaceBtn").onclick = () => {
    const findStr = $("searchText").value;
    const repStr = $("replaceText").value;
    if (!findStr) {
      $("replaceFeedback").textContent = "请输入要查找的文字（输入已保留）。";
      return;
    }
    const next = Core.deepClone(getCommittedConfig());
    let hits = 0;
    next.dialogueLines.forEach(ln => {
      if (ln.text && ln.text.includes(findStr)) {
        const parts = ln.text.split(findStr);
        hits += parts.length - 1;
        ln.text = parts.join(repStr);
      }
    });
    if (hits === 0) {
      $("replaceFeedback").textContent = `未找到「${findStr}」，原台词与输入框内容均已保留。`;
      return;
    }
    commitConfig(next, `台词批量替换（${hits}处）`);
    $("replaceFeedback").textContent = `已替换 ${hits} 处（可撤销）。`;
  };

  $("runRenameBtn").onclick = () => {
    const fromName = $("renameFrom").value.trim();
    const toName = $("renameTo").value.trim();
    if (!fromName || !toName) {
      $("renameFeedback").textContent = "请填写原角色名与目标角色名（输入已保留）。";
      return;
    }
    const next = Core.deepClone(getCommittedConfig());
    let count = 0;
    next.dialogueLines.forEach(ln => {
      if ((ln.speaker || "").trim() === fromName) {
        ln.speaker = toName;
        count++;
      }
    });
    if (count === 0) {
      $("renameFeedback").textContent = `未匹配到角色「${fromName}」，原台词与输入均已保留。`;
      return;
    }
    commitConfig(next, `统一角色名：${fromName}→${toName}`);
    $("renameFeedback").textContent = `已将 ${count} 句台词的角色名统一改为「${toName}」（可撤销）。`;
  };

  // --- Form Auto-Sync ---
  const FORM_BOUND_IDS = [
    "metaWidth", "metaHeight", "metaDurationSec", "metaFps",
    "splitMode", "pillStyle",
    "t_film", "t_dialogue", "t_autoOn", "t_topLeft", "t_fkeys", "t_brCircles",
    "t_quest", "t_waypoint", "t_complete", "t_ambient", "t_choices", "t_interact",
    "timeMode", "dayCn", "dayEn", "customClock", "period", "periodLabel", "locationName",
    "questType", "waypointDist", "questPrimary", "questSecondary",
    "completeLabelEn", "completeTitleCn", "completeStartSec", "completeEndSec", "t_completeEnabled",
    "ambientText", "ambientStartSec", "ambientEndSec", "avatarPath",
    "bodyWeight", "bgmFile", "bgmStart", "bgmVol", "t_bgmSync", "t_typeSfx",
    "animCharsPerSec", "animBoxEnterSec",
    "choiceStartSec", "choiceEndSec", "choiceSwitchSec", "choiceInitIdx", "choiceSwitchedIdx"
  ];
  FORM_BOUND_IDS.forEach(id => {
    const el = $(id);
    if (!el) return;
    el.addEventListener("change", () => applyFormChange(id));
  });
  $("t_bgMock").addEventListener("change", () => renderCurrentStage());

  // --- Media & Sample 6s Video Events (Repaint on loadeddata / canplay / seeked!) ---
  function loadVideoFromUrl(url, label, isObjectUrl = false) {
    stopPlayback();
    if (bgVideoObjUrl && bgVideoObjUrl !== url) {
      URL.revokeObjectURL(bgVideoObjUrl);
      bgVideoObjUrl = null;
    }
    if (isObjectUrl) bgVideoObjUrl = url;
    hasBgVideo = false;
    bgVideoSourceLabel = label;

    bgVideo.onloadeddata = () => {
      hasBgVideo = true;
      setNotice("mediaStatusNote", `已加载预览底片：${label}（${bgVideo.videoWidth}×${bgVideo.videoHeight}，${(bgVideo.duration || 0).toFixed(2)}s；仅本地内存预览，导出透明 PNG 时自动排除）。`, "ok");
      syncMediaToTime(currentTime, { forceSeek: true, shouldPlay: false });
      renderCurrentStage();
    };
    bgVideo.oncanplay = () => {
      if (bgVideo.readyState >= 2) {
        hasBgVideo = true;
        renderCurrentStage();
      }
    };
    bgVideo.onseeked = () => {
      if (bgVideo.readyState >= 2) {
        hasBgVideo = true;
        renderCurrentStage();
      }
    };
    bgVideo.onerror = () => {
      hasBgVideo = false;
      bgVideoSourceLabel = "模拟预览背景";
      setNotice("mediaStatusNote", `未能载入底片「${label}」（路径：${url}）。本机工程若无示例视频，请点击「选择本地底片」选择任意 MP4，或将 6 秒示例底片放在清单指定路径。`, "warn");
      renderCurrentStage();
    };
    bgVideo.src = url;
    bgVideo.load();
  }

  $("loadSampleClipBtn").onclick = () => {
    const sampleUrl = manifest.sampleVideoUrl || "../01_raw_sources/samples/sample_6s.mp4";
    loadVideoFromUrl(sampleUrl, manifest.sampleVideoLabel || "6秒示例底片", false);
  };

  $("pickVideoBtn").onclick = () => $("bgVideoInput").click();
  $("bgVideoInput").onchange = e => {
    const f = e.target.files && e.target.files[0];
    e.target.value = "";
    if (!f) return;
    const objUrl = URL.createObjectURL(f);
    loadVideoFromUrl(objUrl, `本地底片：${f.name}`, true);
  };

  $("clearVideoBtn").onclick = () => {
    bgVideo.pause();
    if (bgVideoObjUrl) { URL.revokeObjectURL(bgVideoObjUrl); bgVideoObjUrl = null; }
    bgVideo.removeAttribute("src");
    bgVideo.load();
    hasBgVideo = false;
    bgVideoSourceLabel = "模拟预览背景";
    setNotice("mediaStatusNote", "已清除预览底片。", "");
    renderCurrentStage();
  };

  $("pickAvatarBtn").onclick = () => $("avatarInput").click();
  $("avatarInput").onchange = e => {
    const f = e.target.files && e.target.files[0];
    e.target.value = "";
    if (!f) return;
    const im = new Image();
    const objUrl = URL.createObjectURL(f);
    im.onload = () => {
      avatarFromFilePicker = im;
      URL.revokeObjectURL(objUrl);
      renderCurrentStage();
      setNotice("mediaStatusNote", `已临时预览本地头像：${f.name}（仅内存读取不上传；如需进 Python 管线请填写白名单路径）。`, "ok");
    };
    im.src = objUrl;
  };
  $("clearAvatarBtn").onclick = () => {
    avatarFromFilePicker = null;
    const next = Core.deepClone(getCommittedConfig());
    next.ambientBubble.avatarPath = "";
    commitConfig(next, "恢复默认头像");
    setNotice("mediaStatusNote", "已恢复默认同行气泡头像。", "");
  };

  bgmAudio.addEventListener("loadedmetadata", () => {
    if (isPlaying) syncMediaToTime(currentTime, { forceSeek: true, shouldPlay: true });
  });

  // --- Transport Events ---
  $("playBtn").onclick = () => (isPlaying ? stopPlayback() : startPlayback());
  $("resetBtn").onclick = () => {
    currentTime = 0;
    syncMediaToTime(0, { forceSeek: true });
    renderCurrentStage();
  };
  $("prevLineBtn").onclick = () => {
    const lines = getActiveRenderConfig().dialogueLines || [];
    if (!lines.length) return;
    const prevIdx = Math.max(0, selectedLineIndex - 1);
    jumpToLine(prevIdx);
  };
  $("nextLineBtn").onclick = () => {
    const lines = getActiveRenderConfig().dialogueLines || [];
    if (!lines.length) return;
    const nextIdx = Math.min(lines.length - 1, selectedLineIndex + 1);
    jumpToLine(nextIdx);
  };
  $("scrubber").oninput = e => {
    currentTime = Core.clamp(Core.parseNum(e.target.value, 0), 0, getActiveRenderConfig().meta.durationSec);
    syncMediaToTime(currentTime, { forceSeek: true });
    renderCurrentStage();
  };

  // --- AI Events ---
  $("aiFillExampleBtn").onclick = () => {
    $("aiIntentInput").value = "改成星期五早上9点，玲和挽昼12秒，三句温馨对话";
  };

  $("aiCopyPromptBtn").onclick = async () => {
    const scopes = getUserSelectedScopes();
    if (scopes.length === 0) {
      setNotice("aiPromptStatus", "请至少勾选一个允许 AI 修改的范围。", "err");
      return;
    }
    const prompt = Core.buildAiPrompt({
      currentConfig: getCommittedConfig(),
      currentRevision: history.getRevision(),
      intent: $("aiIntentInput").value.trim(),
      authorizedScopes: scopes,
      manifest
    });
    try {
      if (navigator.clipboard && navigator.clipboard.writeText) {
        await navigator.clipboard.writeText(prompt);
      } else {
        throw new Error("clipboard unavailable");
      }
      setNotice("aiPromptStatus", `已复制完整提示词（${prompt.length} 字，绑定 baseRevision=#${history.getRevision()}，授权范围：${scopes.join(", ")}）。可直接粘贴到 Gemini 网页版。`, "ok");
    } catch (_) {
      // Fallback textarea copy
      const tmp = document.createElement("textarea");
      tmp.value = prompt;
      tmp.style.position = "fixed";
      tmp.style.opacity = "0";
      document.body.appendChild(tmp);
      tmp.select();
      const copied = document.execCommand && document.execCommand("copy");
      document.body.removeChild(tmp);
      if (copied) {
        setNotice("aiPromptStatus", `已通过兼容模式复制提示词（${prompt.length} 字，baseRevision=#${history.getRevision()}）。`, "ok");
      } else {
        setNotice("aiPromptStatus", "浏览器限制自动剪贴板，请通过控制台或 Bridge 获取提示词。", "warn");
      }
    }
  };

  $("aiValidateBtn").onclick = () => runValidateProposal();
  $("aiPreviewBtn").onclick = () => enterDraftPreview();
  $("aiApplyBtn").onclick = () => applyValidatedProposal();
  $("aiCancelBtn").onclick = () => cancelDraftPreview();
  $("bannerApplyBtn").onclick = () => applyValidatedProposal();
  $("bannerCancelBtn").onclick = () => cancelDraftPreview();

  // --- Import / Export JSON & PNG & Preview WebM ---
  function triggerJsonDownload() {
    const cfg = getCommittedConfig();
    const jsonStr = JSON.stringify(cfg, null, 2) + "\n";
    const a = document.createElement("a");
    a.href = URL.createObjectURL(new Blob([jsonStr], { type: "application/json;charset=utf-8" }));
    a.download = `${cfg.meta.layoutStyle || "zzz_ui_v5_config"}.json`;
    a.click();
    savedRevision = history.getRevision();
    updateHeaderBadges();
    setNotice("exportStatus", `已另存配置 JSON（版本 #${savedRevision}，向后兼容 v4.1 与本机 Python 渲染管线）。`, "ok");
  }

  function importRawJsonString(text, sourceLabel) {
    let parsed;
    try {
      parsed = JSON.parse(text);
    } catch (err) {
      setNotice("rawJsonStatus", `JSON 语法错误（${sourceLabel}）：${err.message}`, "err");
      setNotice("exportStatus", `导入失败（${sourceLabel}）：${err.message}`, "err");
      return false;
    }
    const res = Core.validateConfigObject(parsed, { mode: "compat", manifest });
    if (!res.ok) {
      const msg = `导入被拒绝（${sourceLabel}，当前项目未改动）：` + res.errors.join("；");
      setNotice("rawJsonStatus", msg, "err");
      setNotice("exportStatus", msg, "err");
      return false;
    }
    stopPlayback();
    selectedLineIndex = 0;
    commitConfig(res.config, `导入配置：${sourceLabel}`);
    savedRevision = history.getRevision();
    updateHeaderBadges();
    const warnTxt = res.warnings.length ? `（${res.warnings.join("；")}）` : "";
    setNotice("rawJsonStatus", `已导入配置（${res.config.meta.width}×${res.config.meta.height} / ${res.config.meta.fps}fps / ${res.config.meta.durationSec}s）${warnTxt}。`, "ok");
    setNotice("exportStatus", `已导入配置「${sourceLabel}」并同步全部表单。`, "ok");
    return true;
  }

  $("topSaveBtn").onclick = triggerJsonDownload;
  $("projSaveBtn").onclick = triggerJsonDownload;
  $("exportJsonBtn").onclick = triggerJsonDownload;

  $("topImportBtn").onclick = () => $("jsonFileInput").click();
  $("projImportBtn").onclick = () => $("jsonFileInput").click();
  $("jsonFileInput").onchange = async e => {
    const f = e.target.files && e.target.files[0];
    e.target.value = "";
    if (!f) return;
    const txt = await f.text();
    importRawJsonString(txt, f.name);
  };

  $("applyRawJsonBtn").onclick = () => importRawJsonString($("rawJsonEditor").value, "原始 JSON 文本框");
  $("formatRawJsonBtn").onclick = () => {
    $("rawJsonEditor").value = JSON.stringify(getCommittedConfig(), null, 2);
    setNotice("rawJsonStatus", "已恢复为当前项目 JSON。", "");
  };

  $("exportPngBtn").onclick = () => {
    try {
      const activeCfg = getActiveRenderConfig();
      ensureCanvasSize(activeCfg);
      renderFrame(currentTime, { config: activeCfg, targetCanvas: exportCanvas, targetCtx: exportCtx, transparentOnly: true });
      exportCtx.getImageData(0, 0, 1, 1);
      const dataUrl = exportCanvas.toDataURL("image/png");
      const a = document.createElement("a");
      a.href = dataUrl;
      a.download = `zzz_ui_v5_alpha_${currentTime.toFixed(2)}s.png`;
      a.click();
      setNotice("exportStatus", `已导出当前帧透明 PNG（${currentTime.toFixed(2)}s，${exportCanvas.width}×${exportCanvas.height}，已自动排除视频底片与模拟背景）。`, "ok");
    } catch (err) {
      if (err && (err.name === "SecurityError" || String(err).includes("tainted"))) {
        setNotice("exportStatus", "导出失败（SecurityError：画布跨源污染）。请勿关闭 Chrome 安全功能，改用 04_templates/start_studio_server.bat 在 http://127.0.0.1 下打开后再导出。", "err");
      } else {
        setNotice("exportStatus", "透明 PNG 导出失败：" + (err && err.message ? err.message : String(err)), "err");
      }
    }
  };

  $("exportWebmBtn").onclick = async () => {
    if (isRecording) {
      cancelRecordingFlag = true;
      return;
    }
    if (typeof MediaRecorder === "undefined" || typeof exportCanvas.captureStream !== "function") {
      setNotice("exportStatus", "当前浏览器不支持 MediaRecorder 预览录制。正式出片请导出 JSON 走本机 Python 管线。", "err");
      return;
    }
    stopPlayback();
    const activeCfg = getActiveRenderConfig();
    ensureCanvasSize(activeCfg);
    const fps = Math.max(1, Core.parseNum(activeCfg.meta.fps, 30));
    const durationSec = Math.max(0.1, Core.parseNum(activeCfg.meta.durationSec, 6.0));
    const totalFrames = Math.max(1, Math.round(durationSec * fps));
    const frameIntervalMs = 1000 / fps;
    const savedTime = currentTime;

    let mime = "";
    for (const cand of ["video/webm;codecs=vp9", "video/webm;codecs=vp8", "video/webm"]) {
      if (MediaRecorder.isTypeSupported(cand)) { mime = cand; break; }
    }

    const stream = exportCanvas.captureStream(fps);
    let rec;
    try {
      rec = new MediaRecorder(stream, mime ? { mimeType: mime, videoBitsPerSecond: 8000000 } : { videoBitsPerSecond: 8000000 });
    } catch (err) {
      setNotice("exportStatus", "无法启动预览录制：" + err.message, "err");
      return;
    }

    const chunks = [];
    rec.ondataavailable = e => { if (e.data && e.data.size > 0) chunks.push(e.data); };
    isRecording = true;
    cancelRecordingFlag = false;
    $("exportWebmBtn").textContent = "⏹ 停止预览录制";
    $("playBtn").disabled = true;
    setNotice("exportStatus", `正在录制预览 WebM（目标 ${totalFrames} 帧 @ ${fps}fps；Alpha 与严格帧对齐均未保证）…`, "warn");

    let renderedCount = 0;
    const donePromise = new Promise(resolve => { rec.onstop = () => resolve(); });
    rec.start();
    try {
      for (let f = 0; f < totalFrames; f++) {
        if (cancelRecordingFlag) break;
        const t = f / fps;
        currentTime = t;
        renderFrame(t, { config: activeCfg, targetCanvas: exportCanvas, targetCtx: exportCtx, transparentOnly: false });
        renderCurrentStage();
        renderedCount++;
        await new Promise(r => setTimeout(r, frameIntervalMs));
      }
    } finally {
      if (rec.state !== "inactive") rec.stop();
      await donePromise;
      stream.getTracks().forEach(tr => tr.stop());
      isRecording = false;
      $("exportWebmBtn").textContent = "录制预览 WebM（预览录制，Alpha 未保证）";
      $("playBtn").disabled = false;
      currentTime = Core.clamp(savedTime, 0, durationSec);
      syncMediaToTime(currentTime, { forceSeek: true, shouldPlay: false });
      renderCurrentStage();
    }

    if (chunks.length > 0 && !cancelRecordingFlag) {
      const blob = new Blob(chunks, { type: mime || "video/webm" });
      const a = document.createElement("a");
      a.href = URL.createObjectURL(blob);
      a.download = `zzz_ui_v5_preview_${renderedCount}f_${fps}fps.webm`;
      a.click();
      setNotice("exportStatus", `预览 WebM 已下载（${renderedCount} 帧；不保证 Alpha 与严格逐帧，正式出片请用 Python 逐帧 PNG / ProRes 4444）。`, "warn");
    } else {
      setNotice("exportStatus", "预览录制已取消。", "warn");
    }
  };

  // --- Unsaved Warning Before Page Leave ---
  window.addEventListener("beforeunload", e => {
    if (hasUnsavedChanges()) {
      e.preventDefault();
      e.returnValue = "当前项目有未保存的修改，确定离开页面吗？";
    }
  });

  // --- Narrow Automation Bridge: window.ZzzUiEditorBridge ---
  // Only operates on in-memory editor config/preview; never executes arbitrary JS,
  // never accesses local filesystem, never masquerades as a KKS plugin.
  function getBridgeAuthorizedScopes(opts) {
    const userScopes = getUserSelectedScopes();
    if (!opts || !Array.isArray(opts.authorizedScopes)) return userScopes;
    const requested = new Set(opts.authorizedScopes);
    return userScopes.filter(scope => requested.has(scope));
  }

  window.ZzzUiEditorBridge = Object.freeze({
    getCapabilities() {
      return Core.deepClone({
        bridgeVersion: "1.0.0",
        protocol: Core.PROTOCOL_ID,
        templateVersion: Core.TEMPLATE_VERSION,
        methods: [
          "getCapabilities",
          "getState",
          "validateProposal",
          "previewProposal",
          "cancelPreview",
          "applyProposal",
          "undo",
          "redo"
        ],
        allowedScopes: Core.VALID_SCOPES,
        maxHistorySteps: Core.MAX_HISTORY_STEPS,
        manifestMode: manifest.mode,
        componentProvenance: Core.COMPONENT_PROVENANCE,
        boundaries: {
          inMemoryOnly: true,
          filesystemAccess: false,
          kksPluginControl: false,
          arbitraryJsExecution: false,
          serverApiActive: false
        }
      });
    },
    getState() {
      return Core.deepClone({
        revision: history.getRevision(),
        savedRevision,
        unsaved: hasUnsavedChanges(),
        currentTime,
        previewingDraft,
        userAuthorizedScopes: getUserSelectedScopes(),
        history: history.getCounts(),
        config: getCommittedConfig(),
        draftPreview: previewingDraft && validatedProposal
          ? { intent: validatedProposal.intent, baseRevision: validatedProposal.baseRevision, diffCount: validatedProposal.diff.length }
          : null
      });
    },
    validateProposal(proposal, opts = {}) {
      const scopes = getBridgeAuthorizedScopes(opts);
      return Core.deepClone(Core.validateAiProposal(proposal, {
        currentConfig: getCommittedConfig(),
        currentRevision: history.getRevision(),
        authorizedScopes: scopes,
        manifest
      }));
    },
    previewProposal(proposal, opts = {}) {
      const scopes = getBridgeAuthorizedScopes(opts);
      return Core.deepClone(enterDraftPreview(proposal, scopes));
    },
    cancelPreview() {
      return Core.deepClone(cancelDraftPreview());
    },
    applyProposal(proposal, opts = {}) {
      const scopes = getBridgeAuthorizedScopes(opts);
      return Core.deepClone(applyValidatedProposal(proposal, scopes));
    },
    undo() {
      return Core.deepClone(performUndo());
    },
    redo() {
      return Core.deepClone(performRedo());
    }
  });

  // --- Init ---
  if (window.location.protocol === "file:") {
    $("fileProtocolBanner").classList.add("show");
  }
  syncAllViews();
  loadManifestFontsIfNeeded();
  if (document.fonts && document.fonts.ready) {
    document.fonts.ready.then(() => renderCurrentStage());
  }
})();
