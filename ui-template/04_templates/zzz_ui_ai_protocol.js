(function (root, factory) {
  if (typeof module === "object" && module.exports) {
    module.exports = factory();
  } else {
    root.ZzzUiCore = factory();
  }
})(typeof globalThis !== "undefined" ? globalThis : this, function () {
  "use strict";

  const PROTOCOL_ID = "zzz-ui-ai/1";
  const TEMPLATE_VERSION = "4.1.0";
  const MAX_HISTORY_STEPS = 50;

  const PERIOD_MAP = {
    morning: "上午",
    afternoon: "下午",
    evening: "夜晚",
    midnight: "凌晨"
  };
  const VALID_PERIODS = new Set(Object.keys(PERIOD_MAP));
  const VALID_SPLIT_MODES = new Set(["none", "2panel", "3panel"]);
  const VALID_PILL_STYLES = new Set(["none", "auto_only", "menu_only", "auto_and_menu", "full_bar"]);
  const VALID_TIME_MODES = new Set(["vanilla_period", "extended_clock"]);
  const VALID_QUEST_TYPES = new Set(["commission", "main"]);
  const VALID_WEIGHTS = new Set(["bold", "light"]);
  const VALID_SCOPES = ["dialogue", "time", "layout", "audio"];

  const SCOPE_LABELS = {
    dialogue: "对白与剧情文本",
    time: "时间与地点",
    layout: "界面布局与开关",
    audio: "音频与素材路径"
  };

  const BUILTIN_PRESETS = {
  "2panel": {
    "meta": {
      "templateVersion": "4.1.0",
      "width": 1280,
      "height": 720,
      "fps": 30,
      "durationSec": 6.0,
      "layoutStyle": "zzz_split_2panel"
    },
    "audio": {
      "bgmFile": "../01_raw_sources/bgm/zzz_bgm.mp3",
      "bgmStartSec": 18.0,
      "bgmVolume": 0.35,
      "bgmVolumeDb": -9.12,
      "bgmSyncEnabled": true,
      "enableTypewriterSfx": false
    },
    "typography": {
      "dialogueBodyWeight": "bold"
    },
    "toggles": {
      "showFilmstripBars": true,
      "splitDividerMode": "2panel",
      "showDialogueBox": true,
      "topRightPillStyle": "auto_only",
      "showAutoPlayActive": false,
      "showTopLeftHud": false,
      "showTopRightFKeys": false,
      "showBottomRightCircles": false,
      "showQuestTracker": false,
      "showWaypoint": false,
      "showQuestComplete": false,
      "showAmbientBubble": false,
      "showChoices": false,
      "showInteractPrompt": false
    },
    "timeLocation": {
      "timeMode": "extended_clock",
      "dayOfWeekCn": "星期三",
      "dayOfWeekEn": "WED",
      "period": "morning",
      "periodLabel": "上午",
      "customClock": "09:00",
      "locationName": "六分街 · 录像店"
    },
    "quest": {
      "type": "commission",
      "primaryLine": "前往六分街路口与搭档确认委托日程",
      "secondaryLine": "看起来对方似乎有重要的事情要商量…",
      "waypointDist": "12.4m",
      "completeBanner": {
        "enabled": true,
        "startSec": 4.4,
        "endSec": 5.9,
        "labelEn": "委托进度更新",
        "titleCn": "阶段目标已完成"
      }
    },
    "ambientBubble": {
      "text": "九点整了，今天的委托路线已经标好了哦。",
      "startSec": 0.4,
      "endSec": 5.8,
      "avatarPath": ""
    },
    "dialogueAnimation": {
      "boxEnterSec": 0.22,
      "charsPerSec": 26,
      "punctuationPauseSec": {
        "，": 0.14,
        "、": 0.12,
        "。": 0.24,
        "！": 0.24,
        "？": 0.24,
        "…": 0.3
      }
    },
    "dialogueLines": [
      {
        "id": "line_01",
        "speaker": "铃",
        "text": "是的，Fairy的能力正是新艾利都所有上层势力梦寐以求的。这已经不是烫手山芋了，简直是蓄势待发的火山。",
        "startSec": 0.1,
        "endSec": 3.0
      },
      {
        "id": "line_02",
        "speaker": "挽昼",
        "text": "九点整，刚巧赶上开店前最清净的这一刻。今天的委托路线我已经标好了，你准备先去哪边？",
        "startSec": 3.05,
        "endSec": 5.95
      }
    ],
    "choices": {
      "startSec": 3.3,
      "endSec": 5.8,
      "switchSelectedAtSec": 4.3,
      "initialSelectedIndex": 0,
      "switchedSelectedIndex": 1,
      "items": [
        "先去咖啡店补一杯浓缩。",
        "直接去六分街路口集合。"
      ]
    }
  },
  "3panel_0900": {
    "meta": {
      "templateVersion": "4.1.0",
      "width": 1280,
      "height": 720,
      "fps": 30,
      "durationSec": 6.0,
      "layoutStyle": "zzz_split_3panel_choices_0900"
    },
    "audio": {
      "bgmFile": "../01_raw_sources/bgm/zzz_bgm.mp3",
      "bgmStartSec": 18.0,
      "bgmVolume": 0.35,
      "bgmVolumeDb": -9.12,
      "bgmSyncEnabled": true,
      "enableTypewriterSfx": false
    },
    "typography": {
      "dialogueBodyWeight": "bold"
    },
    "toggles": {
      "showFilmstripBars": true,
      "splitDividerMode": "3panel",
      "showDialogueBox": true,
      "topRightPillStyle": "auto_and_menu",
      "showAutoPlayActive": true,
      "showTopLeftHud": true,
      "showTopRightFKeys": false,
      "showBottomRightCircles": false,
      "showQuestTracker": false,
      "showWaypoint": false,
      "showQuestComplete": false,
      "showAmbientBubble": false,
      "showChoices": true,
      "showInteractPrompt": false
    },
    "timeLocation": {
      "timeMode": "extended_clock",
      "dayOfWeekCn": "星期三",
      "dayOfWeekEn": "WED",
      "period": "morning",
      "periodLabel": "上午",
      "customClock": "09:00",
      "locationName": "六分街 · 录像店"
    },
    "quest": {
      "type": "commission",
      "primaryLine": "前往六分街路口与搭档确认委托日程",
      "secondaryLine": "看起来对方似乎有重要的事情要商量…",
      "waypointDist": "12.4m",
      "completeBanner": {
        "enabled": true,
        "startSec": 4.4,
        "endSec": 5.9,
        "labelEn": "委托进度更新",
        "titleCn": "阶段目标已完成"
      }
    },
    "ambientBubble": {
      "text": "九点整了，今天的委托路线已经标好了哦。",
      "startSec": 0.4,
      "endSec": 5.8,
      "avatarPath": ""
    },
    "dialogueAnimation": {
      "boxEnterSec": 0.22,
      "charsPerSec": 26,
      "punctuationPauseSec": {
        "，": 0.14,
        "、": 0.12,
        "。": 0.24,
        "！": 0.24,
        "？": 0.24,
        "…": 0.3
      }
    },
    "dialogueLines": [
      {
        "id": "line_01",
        "speaker": "铃",
        "text": "是的，Fairy的能力正是新艾利都所有上层势力梦寐以求的。这已经不是烫手山芋了，简直是蓄势待发的火山。",
        "startSec": 0.1,
        "endSec": 3.0
      },
      {
        "id": "line_02",
        "speaker": "挽昼",
        "text": "九点整，刚巧赶上开店前最清净的这一刻。今天的委托路线我已经标好了，你准备先去哪边？",
        "startSec": 3.05,
        "endSec": 5.95
      }
    ],
    "choices": {
      "startSec": 3.3,
      "endSec": 5.8,
      "switchSelectedAtSec": 4.3,
      "initialSelectedIndex": 0,
      "switchedSelectedIndex": 1,
      "items": [
        "先去咖啡店补一杯浓缩。",
        "直接去六分街路口集合。"
      ]
    }
  },
  "freeroam": {
    "meta": {
      "templateVersion": "4.1.0",
      "width": 1280,
      "height": 720,
      "fps": 30,
      "durationSec": 6.0,
      "layoutStyle": "zzz_native_freeroam_hud"
    },
    "audio": {
      "bgmFile": "../01_raw_sources/bgm/zzz_bgm.mp3",
      "bgmStartSec": 18.0,
      "bgmVolume": 0.35,
      "bgmVolumeDb": -9.12,
      "bgmSyncEnabled": true,
      "enableTypewriterSfx": false
    },
    "typography": {
      "dialogueBodyWeight": "bold"
    },
    "toggles": {
      "showFilmstripBars": false,
      "splitDividerMode": "none",
      "showDialogueBox": false,
      "topRightPillStyle": "none",
      "showAutoPlayActive": false,
      "showTopLeftHud": true,
      "showTopRightFKeys": true,
      "showBottomRightCircles": true,
      "showQuestTracker": true,
      "showWaypoint": true,
      "showQuestComplete": false,
      "showAmbientBubble": false,
      "showChoices": false,
      "showInteractPrompt": true
    },
    "timeLocation": {
      "timeMode": "vanilla_period",
      "dayOfWeekCn": "星期三",
      "dayOfWeekEn": "WED",
      "period": "morning",
      "periodLabel": "上午",
      "customClock": "09:00",
      "locationName": "六分街 · 录像店"
    },
    "quest": {
      "type": "commission",
      "primaryLine": "前往六分街路口与搭档确认委托日程",
      "secondaryLine": "看起来对方似乎有重要的事情要商量…",
      "waypointDist": "12.4m",
      "completeBanner": {
        "enabled": true,
        "startSec": 4.4,
        "endSec": 5.9,
        "labelEn": "委托进度更新",
        "titleCn": "阶段目标已完成"
      }
    },
    "ambientBubble": {
      "text": "九点整了，今天的委托路线已经标好了哦。",
      "startSec": 0.4,
      "endSec": 5.8,
      "avatarPath": ""
    },
    "dialogueAnimation": {
      "boxEnterSec": 0.22,
      "charsPerSec": 26,
      "punctuationPauseSec": {
        "，": 0.14,
        "、": 0.12,
        "。": 0.24,
        "！": 0.24,
        "？": 0.24,
        "…": 0.3
      }
    },
    "dialogueLines": [
      {
        "id": "line_01",
        "speaker": "铃",
        "text": "是的，Fairy的能力正是新艾利都所有上层势力梦寐以求的。这已经不是烫手山芋了，简直是蓄势待发的火山。",
        "startSec": 0.1,
        "endSec": 3.0
      },
      {
        "id": "line_02",
        "speaker": "挽昼",
        "text": "九点整，刚巧赶上开店前最清净的这一刻。今天的委托路线我已经标好了，你准备先去哪边？",
        "startSec": 3.05,
        "endSec": 5.95
      }
    ],
    "choices": {
      "startSec": 3.3,
      "endSec": 5.8,
      "switchSelectedAtSec": 4.3,
      "initialSelectedIndex": 0,
      "switchedSelectedIndex": 1,
      "items": [
        "先去咖啡店补一杯浓缩。",
        "直接去六分街路口集合。"
      ]
    }
  },
  "ambient": {
    "meta": {
      "templateVersion": "4.1.0",
      "width": 1280,
      "height": 720,
      "fps": 30,
      "durationSec": 6.0,
      "layoutStyle": "zzz_native_freeroam_with_ambient_and_complete"
    },
    "audio": {
      "bgmFile": "../01_raw_sources/bgm/zzz_bgm.mp3",
      "bgmStartSec": 18.0,
      "bgmVolume": 0.35,
      "bgmVolumeDb": -9.12,
      "bgmSyncEnabled": true,
      "enableTypewriterSfx": false
    },
    "typography": {
      "dialogueBodyWeight": "bold"
    },
    "toggles": {
      "showFilmstripBars": false,
      "splitDividerMode": "none",
      "showDialogueBox": false,
      "topRightPillStyle": "none",
      "showAutoPlayActive": false,
      "showTopLeftHud": true,
      "showTopRightFKeys": false,
      "showBottomRightCircles": true,
      "showQuestTracker": true,
      "showWaypoint": true,
      "showQuestComplete": true,
      "showAmbientBubble": true,
      "showChoices": false,
      "showInteractPrompt": false
    },
    "timeLocation": {
      "timeMode": "extended_clock",
      "dayOfWeekCn": "星期三",
      "dayOfWeekEn": "WED",
      "period": "morning",
      "periodLabel": "上午",
      "customClock": "09:00",
      "locationName": "六分街 · 录像店"
    },
    "quest": {
      "type": "commission",
      "primaryLine": "前往六分街路口与搭档确认委托日程",
      "secondaryLine": "看起来对方似乎有重要的事情要商量…",
      "waypointDist": "12.4m",
      "completeBanner": {
        "enabled": true,
        "startSec": 4.4,
        "endSec": 5.9,
        "labelEn": "委托进度更新",
        "titleCn": "阶段目标已完成"
      }
    },
    "ambientBubble": {
      "text": "九点整了，今天的委托路线已经标好了哦。",
      "startSec": 0.4,
      "endSec": 5.8,
      "avatarPath": ""
    },
    "dialogueAnimation": {
      "boxEnterSec": 0.22,
      "charsPerSec": 26,
      "punctuationPauseSec": {
        "，": 0.14,
        "、": 0.12,
        "。": 0.24,
        "！": 0.24,
        "？": 0.24,
        "…": 0.3
      }
    },
    "dialogueLines": [
      {
        "id": "line_01",
        "speaker": "铃",
        "text": "是的，Fairy的能力正是新艾利都所有上层势力梦寐以求的。这已经不是烫手山芋了，简直是蓄势待发的火山。",
        "startSec": 0.1,
        "endSec": 3.0
      },
      {
        "id": "line_02",
        "speaker": "挽昼",
        "text": "九点整，刚巧赶上开店前最清净的这一刻。今天的委托路线我已经标好了，你准备先去哪边？",
        "startSec": 3.05,
        "endSec": 5.95
      }
    ],
    "choices": {
      "startSec": 3.3,
      "endSec": 5.8,
      "switchSelectedAtSec": 4.3,
      "initialSelectedIndex": 0,
      "switchedSelectedIndex": 1,
      "items": [
        "先去咖啡店补一杯浓缩。",
        "直接去六分街路口集合。"
      ]
    }
  }
};

  const PRESET_META = {
    "2panel": { label: "双分屏剧情", desc: "35mm胶片 + 单斜切分屏 + 居中对白框", defaultTime: 2.5 },
    "3panel_0900": { label: "三分屏＋选项＋09:00", desc: "双斜切分屏 + 左上09:00时间条 + 分支选项", defaultTime: 5.4 },
    "freeroam": { label: "原生探索界面", desc: "PC键鼠探索HUD + 任务追踪 + F交互提示", defaultTime: 2.5 },
    "ambient": { label: "探索＋同行气泡＋完成", desc: "探索HUD + 右上角同行气泡 + 委托完成横幅", defaultTime: 4.95 }
  };

  const COMPONENT_PROVENANCE = {
    totalComponents: 38,
    sourceDerivedApplied: [
      "quest/quest_bullet_commission.png",
      "quest/quest_bullet_main.png",
      "dialogue/continue_chevron_normal.png",
      "dialogue/continue_chevron_pulse.png"
    ],
    redrawnOrComposedCount: 34,
    nativeUiSfxStatus: "unobtained",
    note: "38组件中4项为源图派生，其余34项为校准重绘/组合；中英字体已核验，原生UI短音效未取得，不冒充100%官方。"
  };

  const ENVELOPE_KEYS = new Set(["protocol", "baseRevision", "intent", "allowedScopes", "config"]);
  const TOP_CONFIG_KEYS = new Set([
    "meta", "audio", "typography", "toggles", "timeLocation",
    "quest", "ambientBubble", "dialogueAnimation", "dialogueLines", "choices"
  ]);
  const META_KEYS = new Set(["templateVersion", "width", "height", "fps", "durationSec", "layoutStyle"]);
  const AUDIO_KEYS = new Set(["bgmFile", "bgmStartSec", "bgmVolume", "bgmVolumeDb", "bgmSyncEnabled", "enableTypewriterSfx"]);
  const TYPO_KEYS = new Set(["dialogueBodyWeight"]);
  const TOGGLE_KEYS = new Set([
    "showFilmstripBars", "splitDividerMode", "showDialogueBox", "topRightPillStyle",
    "showAutoPlayActive", "showTopLeftHud", "showTopRightFKeys", "showBottomRightCircles",
    "showQuestTracker", "showWaypoint", "showQuestComplete", "showAmbientBubble",
    "showChoices", "showInteractPrompt"
  ]);
  const TIMELOC_KEYS = new Set(["timeMode", "dayOfWeekCn", "dayOfWeekEn", "period", "periodLabel", "customClock", "locationName"]);
  const QUEST_KEYS = new Set(["type", "primaryLine", "secondaryLine", "waypointDist", "completeBanner"]);
  const COMPLETE_BANNER_KEYS = new Set(["enabled", "startSec", "endSec", "labelEn", "titleCn"]);
  const AMBIENT_KEYS = new Set(["text", "startSec", "endSec", "avatarPath"]);
  const ANIM_KEYS = new Set(["boxEnterSec", "charsPerSec", "punctuationPauseSec"]);
  const LINE_KEYS = new Set(["id", "speaker", "text", "startSec", "endSec"]);
  const CHOICES_KEYS = new Set(["startSec", "endSec", "switchSelectedAtSec", "initialSelectedIndex", "switchedSelectedIndex", "items"]);

  const FIELD_LABELS = {
    "meta.templateVersion": "模板版本",
    "meta.width": "画布宽度",
    "meta.height": "画布高度",
    "meta.fps": "帧率 (FPS)",
    "meta.durationSec": "项目总时长(秒)",
    "meta.layoutStyle": "布局标识",
    "audio.bgmFile": "背景音乐路径",
    "audio.bgmStartSec": "音乐起始秒",
    "audio.bgmVolume": "音乐音量(0~1)",
    "audio.bgmVolumeDb": "音乐音量(dB)",
    "audio.bgmSyncEnabled": "预览同步播放音乐",
    "audio.enableTypewriterSfx": "打字音效标记",
    "typography.dialogueBodyWeight": "对白正文粗细",
    "toggles.showFilmstripBars": "上下35mm胶片边",
    "toggles.splitDividerMode": "斜切分屏模式",
    "toggles.showDialogueBox": "居中对白框",
    "toggles.topRightPillStyle": "右上角剧情胶囊",
    "toggles.showAutoPlayActive": "自动中青蓝高亮",
    "toggles.showTopLeftHud": "左上角ME与时间栏",
    "toggles.showTopRightFKeys": "右上角F1~F4/Tab",
    "toggles.showBottomRightCircles": "右下角功能圆钮",
    "toggles.showQuestTracker": "无框悬浮任务",
    "toggles.showWaypoint": "路径点距离标",
    "toggles.showQuestComplete": "委托完成横幅",
    "toggles.showAmbientBubble": "右上角同行气泡",
    "toggles.showChoices": "分支对话选项",
    "toggles.showInteractPrompt": "F交互提示",
    "timeLocation.timeMode": "时间显示模式",
    "timeLocation.dayOfWeekCn": "星期(中文)",
    "timeLocation.dayOfWeekEn": "星期短标",
    "timeLocation.period": "时段图标",
    "timeLocation.periodLabel": "时段文字",
    "timeLocation.customClock": "扩展钟点",
    "timeLocation.locationName": "地点名称",
    "quest.type": "任务类型",
    "quest.primaryLine": "任务主目标",
    "quest.secondaryLine": "任务补充说明",
    "quest.waypointDist": "路径点距离",
    "quest.completeBanner.enabled": "启用完成横幅",
    "quest.completeBanner.startSec": "完成横幅开始秒",
    "quest.completeBanner.endSec": "完成横幅结束秒",
    "quest.completeBanner.labelEn": "完成横幅副标题",
    "quest.completeBanner.titleCn": "完成横幅主标题",
    "ambientBubble.text": "同行气泡文案",
    "ambientBubble.startSec": "同行气泡开始秒",
    "ambientBubble.endSec": "同行气泡结束秒",
    "ambientBubble.avatarPath": "同行头像路径",
    "dialogueAnimation.boxEnterSec": "对白框入场时长",
    "dialogueAnimation.charsPerSec": "打字机字速(字/秒)",
    "dialogueAnimation.punctuationPauseSec": "标点停顿表",
    "dialogueLines": "台词列表",
    "choices.startSec": "选项开始秒",
    "choices.endSec": "选项结束秒",
    "choices.switchSelectedAtSec": "选项切换高亮时刻",
    "choices.initialSelectedIndex": "初始选中项索引",
    "choices.switchedSelectedIndex": "切换后选中项索引",
    "choices.items": "选项条目"
  };

  function deepClone(obj) {
    return JSON.parse(JSON.stringify(obj));
  }

  function deepEqual(a, b) {
    if (a === b) return true;
    if (a === null || b === null || typeof a !== typeof b) return false;
    if (Array.isArray(a) !== Array.isArray(b)) return false;
    if (Array.isArray(a)) {
      if (a.length !== b.length) return false;
      for (let i = 0; i < a.length; i++) {
        if (!deepEqual(a[i], b[i])) return false;
      }
      return true;
    }
    if (typeof a === "object") {
      const ka = Object.keys(a);
      const kb = Object.keys(b);
      if (ka.length !== kb.length) return false;
      for (let i = 0; i < ka.length; i++) {
        const k = ka[i];
        if (!Object.prototype.hasOwnProperty.call(b, k)) return false;
        if (!deepEqual(a[k], b[k])) return false;
      }
      return true;
    }
    return false;
  }

  function parseNum(raw, fallback) {
    if (raw === "" || raw === null || raw === undefined || typeof raw === "boolean") return fallback;
    const n = typeof raw === "number" ? raw : Number(String(raw).trim());
    return Number.isFinite(n) ? n : fallback;
  }

  function clamp(n, min, max) {
    return Math.max(min, Math.min(max, n));
  }

  function volumeToDb(vol) {
    const v = clamp(parseNum(vol, 0.35), 0, 1);
    if (v <= 0) return -96;
    return Number((20 * Math.log10(v)).toFixed(2));
  }

  function dbToVolume(db) {
    const d = parseNum(db, -10);
    if (d <= -90) return 0;
    return Number(clamp(Math.pow(10, d / 20), 0, 1).toFixed(4));
  }

  function createDefaultConfig() {
    return deepClone(BUILTIN_PRESETS["2panel"]);
  }

  function isPlainObject(v) {
    return v !== null && typeof v === "object" && !Array.isArray(v);
  }

  function checkUnknownKeys(obj, allowedSet, prefix, errors) {
    const keys = Object.keys(obj);
    for (let i = 0; i < keys.length; i++) {
      const k = keys[i];
      if (!allowedSet.has(k)) {
        const full = prefix ? `${prefix}.${k}` : k;
        errors.push(`发现未知字段：${full}`);
      }
    }
  }

  /**
   * Plain data string check: does NOT ban normal technical words in user/AI dialogue.
   * Security is enforced at DOM textContent/escapeHtml rendering, asset path whitelist,
   * and zero string-execution boundaries.
   */
  function validateDataText(val, path, errors, maxLen = 500) {
    if (typeof val !== "string") {
      errors.push(`${path} 必须是字符串`);
      return;
    }
    if (val.length > maxLen) {
      errors.push(`${path} 长度超过上限（${val.length} > ${maxLen}）`);
      return;
    }
    if (val.indexOf("\u0000") !== -1) {
      errors.push(`${path} 包含非法空字符`);
    }
  }

  /**
   * Strict local/manifest asset path whitelist:
   * - Accepts BOTH local kit paths (../01_raw_sources/bgm/..., ../01_raw_sources/avatars/...)
   *   AND online subpath paths (../assets/..., /zzz-ui/assets/...) AND manifest-registered logical IDs.
   * - Rejects external URLs (http/https/data/javascript/file/blob/protocol-relative //),
   *   Windows drive paths, backslashes, and ".." path traversal segments.
   */
  function validateSafeAssetPath(val, path, kind, errors, manifest) {
    if (typeof val !== "string") {
      errors.push(`${path} 必须是字符串`);
      return;
    }
    const trimmed = val.trim();
    if (trimmed === "") return;

    // Allow manifest-registered logical IDs (e.g. "bgm:default", "bgm:none")
    if (manifest) {
      const list = kind === "bgm" ? (manifest.bgmAssets || []) : (manifest.avatarAssets || []);
      for (let i = 0; i < list.length; i++) {
        if (list[i].id === trimmed || (list[i].canonicalPath && list[i].canonicalPath === trimmed)) {
          return;
        }
      }
    }

    if (/^[a-zA-Z][a-zA-Z0-9+.-]*:/.test(trimmed) || trimmed.startsWith("//")) {
      errors.push(`${path} 禁止外部或任意协议 URL（检测到 "${trimmed}"）`);
      return;
    }
    if (trimmed.includes("\\") || /^[a-zA-Z]:/.test(trimmed)) {
      errors.push(`${path} 禁止本机盘符或反斜杠路径（检测到 "${trimmed}"）`);
      return;
    }
    // Reject any ".." after an allowed leading "../"
    const restAfterLead = trimmed.startsWith("../") ? trimmed.slice(3) : trimmed;
    if (restAfterLead.includes("..")) {
      errors.push(`${path} 禁止目录穿越路径（检测到 "${trimmed}"）`);
      return;
    }

    if (kind === "bgm") {
      const okBgm =
        /^(?:\.\.\/01_raw_sources\/bgm\/|\.\.\/assets\/(?:01_raw_sources\/)?bgm\/|\/zzz-ui\/assets\/(?:01_raw_sources\/)?bgm\/)[A-Za-z0-9._-]+\.(?:mp3|wav|ogg|m4a)$/i.test(trimmed);
      if (!okBgm) {
        errors.push(`${path} 仅允许留空、白名单逻辑 ID，或 ../01_raw_sources/bgm/ 与 /zzz-ui/assets/.../bgm/ 下的安全音频文件名`);
      }
    } else if (kind === "avatar") {
      const okAvatar =
        /^(?:\.\.\/01_raw_sources\/avatars\/|\.\.\/assets\/(?:01_raw_sources\/)?avatars\/|\/zzz-ui\/assets\/(?:01_raw_sources\/)?avatars\/)[A-Za-z0-9._-]+\.(?:png|jpg|jpeg|webp)$/i.test(trimmed);
      if (!okAvatar) {
        errors.push(`${path} 仅允许留空、白名单逻辑 ID，或 ../01_raw_sources/avatars/ 与 /zzz-ui/assets/.../avatars/ 下的安全图片文件名`);
      }
    }
  }

  function validateConfigObject(raw, options = {}) {
    const mode = options.mode || "strict";
    const manifest = options.manifest || null;
    const errors = [];
    const warnings = [];
    const base = createDefaultConfig();

    if (!isPlainObject(raw)) {
      return { ok: false, errors: ["配置根节点必须是 JSON 对象"], warnings, config: null };
    }

    const allowedTop = new Set(TOP_CONFIG_KEYS);
    if (mode === "compat") {
      allowedTop.add("durationSec");
      allowedTop.add("fps");
    }
    checkUnknownKeys(raw, allowedTop, "", errors);

    const rawMeta = raw.meta !== undefined ? raw.meta : {};
    if (!isPlainObject(rawMeta)) {
      errors.push("meta 必须是对象");
    } else {
      checkUnknownKeys(rawMeta, META_KEYS, "meta", errors);
    }
    const mObj = isPlainObject(rawMeta) ? rawMeta : {};
    const rawDur = mObj.durationSec !== undefined ? mObj.durationSec : (mode === "compat" ? raw.durationSec : undefined);
    const durationSec = rawDur !== undefined ? rawDur : base.meta.durationSec;
    if (typeof durationSec !== "number" || !Number.isFinite(durationSec) || durationSec <= 0 || durationSec > 3600) {
      errors.push("meta.durationSec 必须是大于 0 且不超过 3600 的合法数字");
    }
    if (mObj.durationSec === undefined && mode === "compat" && raw.durationSec !== undefined) {
      warnings.push("已将旧版顶层 durationSec 迁移至 meta.durationSec");
    }

    const rawFps = mObj.fps !== undefined ? mObj.fps : (mode === "compat" ? raw.fps : undefined);
    const fps = rawFps !== undefined ? rawFps : base.meta.fps;
    if (typeof fps !== "number" || !Number.isFinite(fps) || fps <= 0 || fps > 240) {
      errors.push("meta.fps 必须是大于 0 且不超过 240 的合法数字");
    }
    if (mObj.fps === undefined && mode === "compat" && raw.fps !== undefined) {
      warnings.push("已将旧版顶层 fps 迁移至 meta.fps");
    }

    const width = mObj.width !== undefined ? mObj.width : base.meta.width;
    const height = mObj.height !== undefined ? mObj.height : base.meta.height;
    if (typeof width !== "number" || !Number.isInteger(width) || width < 320 || width > 7680) {
      errors.push("meta.width 必须是 320~7680 之间的整数");
    }
    if (typeof height !== "number" || !Number.isInteger(height) || height < 180 || height > 4320) {
      errors.push("meta.height 必须是 180~4320 之间的整数");
    }

    const templateVersion = mObj.templateVersion !== undefined ? mObj.templateVersion : TEMPLATE_VERSION;
    validateDataText(templateVersion, "meta.templateVersion", errors, 32);
    const layoutStyle = mObj.layoutStyle !== undefined ? mObj.layoutStyle : base.meta.layoutStyle;
    validateDataText(layoutStyle, "meta.layoutStyle", errors, 80);

    const safeDuration = (typeof durationSec === "number" && Number.isFinite(durationSec) && durationSec > 0) ? durationSec : base.meta.durationSec;

    // 2. audio (strict 0 & false preservation)
    const rawAudio = raw.audio !== undefined ? raw.audio : base.audio;
    if (!isPlainObject(rawAudio)) {
      errors.push("audio 必须是对象");
    } else {
      checkUnknownKeys(rawAudio, AUDIO_KEYS, "audio", errors);
    }
    const aObj = isPlainObject(rawAudio) ? rawAudio : {};
    const bgmFile = aObj.bgmFile !== undefined ? aObj.bgmFile : base.audio.bgmFile;
    validateSafeAssetPath(bgmFile, "audio.bgmFile", "bgm", errors, manifest);

    const bgmStartSec = aObj.bgmStartSec !== undefined ? aObj.bgmStartSec : base.audio.bgmStartSec;
    if (typeof bgmStartSec !== "number" || !Number.isFinite(bgmStartSec) || bgmStartSec < 0) {
      errors.push("audio.bgmStartSec 必须是大于等于 0 的数字");
    }

    let bgmVolume;
    let bgmVolumeDb;
    if (aObj.bgmVolume !== undefined) {
      if (typeof aObj.bgmVolume !== "number" || !Number.isFinite(aObj.bgmVolume) || aObj.bgmVolume < 0 || aObj.bgmVolume > 1) {
        errors.push("audio.bgmVolume 必须是 0~1 之间的数字（0 表示真静音）");
        bgmVolume = base.audio.bgmVolume;
      } else {
        bgmVolume = aObj.bgmVolume;
      }
      bgmVolumeDb = aObj.bgmVolumeDb !== undefined && typeof aObj.bgmVolumeDb === "number" && Number.isFinite(aObj.bgmVolumeDb)
        ? clamp(aObj.bgmVolumeDb, -96, 6)
        : volumeToDb(bgmVolume);
      if (bgmVolume === 0) bgmVolumeDb = -96;
    } else if (aObj.bgmVolumeDb !== undefined) {
      if (typeof aObj.bgmVolumeDb !== "number" || !Number.isFinite(aObj.bgmVolumeDb) || aObj.bgmVolumeDb < -96 || aObj.bgmVolumeDb > 6) {
        errors.push("audio.bgmVolumeDb 必须是 -96~6 之间的数字");
        bgmVolumeDb = base.audio.bgmVolumeDb;
      } else {
        bgmVolumeDb = aObj.bgmVolumeDb;
      }
      bgmVolume = dbToVolume(bgmVolumeDb);
    } else {
      bgmVolume = base.audio.bgmVolume;
      bgmVolumeDb = base.audio.bgmVolumeDb;
    }

    const bgmSyncEnabled = aObj.bgmSyncEnabled !== undefined ? aObj.bgmSyncEnabled : base.audio.bgmSyncEnabled;
    if (typeof bgmSyncEnabled !== "boolean") errors.push("audio.bgmSyncEnabled 必须是布尔值");
    const enableTypewriterSfx = aObj.enableTypewriterSfx !== undefined ? aObj.enableTypewriterSfx : base.audio.enableTypewriterSfx;
    if (typeof enableTypewriterSfx !== "boolean") errors.push("audio.enableTypewriterSfx 必须是布尔值");

    // 3. typography
    const rawTypo = raw.typography !== undefined ? raw.typography : base.typography;
    if (!isPlainObject(rawTypo)) {
      errors.push("typography 必须是对象");
    } else {
      checkUnknownKeys(rawTypo, TYPO_KEYS, "typography", errors);
    }
    const tObj = isPlainObject(rawTypo) ? rawTypo : {};
    const dialogueBodyWeight = tObj.dialogueBodyWeight !== undefined ? tObj.dialogueBodyWeight : base.typography.dialogueBodyWeight;
    if (!VALID_WEIGHTS.has(dialogueBodyWeight)) {
      errors.push('typography.dialogueBodyWeight 仅允许 "bold" 或 "light"');
    }

    // 4. toggles
    const rawToggles = raw.toggles !== undefined ? raw.toggles : base.toggles;
    if (!isPlainObject(rawToggles)) {
      errors.push("toggles 必须是对象");
    } else {
      checkUnknownKeys(rawToggles, TOGGLE_KEYS, "toggles", errors);
    }
    const tgObj = isPlainObject(rawToggles) ? rawToggles : {};
    const toggles = {};
    const boolToggleNames = [
      "showFilmstripBars", "showDialogueBox", "showAutoPlayActive", "showTopLeftHud",
      "showTopRightFKeys", "showBottomRightCircles", "showQuestTracker", "showWaypoint",
      "showQuestComplete", "showAmbientBubble", "showChoices", "showInteractPrompt"
    ];
    for (let i = 0; i < boolToggleNames.length; i++) {
      const k = boolToggleNames[i];
      const v = tgObj[k] !== undefined ? tgObj[k] : base.toggles[k];
      if (typeof v !== "boolean") errors.push(`toggles.${k} 必须是布尔值`);
      toggles[k] = typeof v === "boolean" ? v : base.toggles[k];
    }
    const splitDividerMode = tgObj.splitDividerMode !== undefined ? tgObj.splitDividerMode : base.toggles.splitDividerMode;
    if (!VALID_SPLIT_MODES.has(splitDividerMode)) {
      errors.push('toggles.splitDividerMode 仅允许 "none"、"2panel" 或 "3panel"');
    }
    toggles.splitDividerMode = splitDividerMode;

    const topRightPillStyle = tgObj.topRightPillStyle !== undefined ? tgObj.topRightPillStyle : base.toggles.topRightPillStyle;
    if (!VALID_PILL_STYLES.has(topRightPillStyle)) {
      errors.push("toggles.topRightPillStyle 值不在允许枚举范围内");
    }
    toggles.topRightPillStyle = topRightPillStyle;

    // 5. timeLocation
    const rawTL = raw.timeLocation !== undefined ? raw.timeLocation : base.timeLocation;
    if (!isPlainObject(rawTL)) {
      errors.push("timeLocation 必须是对象");
    } else {
      checkUnknownKeys(rawTL, TIMELOC_KEYS, "timeLocation", errors);
    }
    const tlObj = isPlainObject(rawTL) ? rawTL : {};
    const timeMode = tlObj.timeMode !== undefined ? tlObj.timeMode : base.timeLocation.timeMode;
    if (!VALID_TIME_MODES.has(timeMode)) errors.push('timeLocation.timeMode 仅允许 "vanilla_period" 或 "extended_clock"');
    const period = tlObj.period !== undefined ? tlObj.period : base.timeLocation.period;
    if (!VALID_PERIODS.has(period)) errors.push('timeLocation.period 仅允许 "morning"、"afternoon"、"evening" 或 "midnight"');
    const dayOfWeekCn = tlObj.dayOfWeekCn !== undefined ? tlObj.dayOfWeekCn : base.timeLocation.dayOfWeekCn;
    const dayOfWeekEn = tlObj.dayOfWeekEn !== undefined ? tlObj.dayOfWeekEn : base.timeLocation.dayOfWeekEn;
    const periodLabel = tlObj.periodLabel !== undefined ? tlObj.periodLabel : (PERIOD_MAP[period] || base.timeLocation.periodLabel);
    const customClock = tlObj.customClock !== undefined ? tlObj.customClock : base.timeLocation.customClock;
    const locationName = tlObj.locationName !== undefined ? tlObj.locationName : base.timeLocation.locationName;
    validateDataText(dayOfWeekCn, "timeLocation.dayOfWeekCn", errors, 20);
    validateDataText(dayOfWeekEn, "timeLocation.dayOfWeekEn", errors, 20);
    validateDataText(periodLabel, "timeLocation.periodLabel", errors, 20);
    validateDataText(customClock, "timeLocation.customClock", errors, 20);
    validateDataText(locationName, "timeLocation.locationName", errors, 60);

    // 6. quest
    const rawQ = raw.quest !== undefined ? raw.quest : base.quest;
    if (!isPlainObject(rawQ)) {
      errors.push("quest 必须是对象");
    } else {
      checkUnknownKeys(rawQ, QUEST_KEYS, "quest", errors);
    }
    const qObj = isPlainObject(rawQ) ? rawQ : {};
    const questType = qObj.type !== undefined ? qObj.type : base.quest.type;
    if (!VALID_QUEST_TYPES.has(questType)) errors.push('quest.type 仅允许 "commission" 或 "main"');
    const primaryLine = qObj.primaryLine !== undefined ? qObj.primaryLine : base.quest.primaryLine;
    const secondaryLine = qObj.secondaryLine !== undefined ? qObj.secondaryLine : base.quest.secondaryLine;
    const waypointDist = qObj.waypointDist !== undefined ? qObj.waypointDist : base.quest.waypointDist;
    validateDataText(primaryLine, "quest.primaryLine", errors, 120);
    validateDataText(secondaryLine, "quest.secondaryLine", errors, 160);
    validateDataText(waypointDist, "quest.waypointDist", errors, 24);

    const rawCB = qObj.completeBanner !== undefined ? qObj.completeBanner : base.quest.completeBanner;
    if (!isPlainObject(rawCB)) {
      errors.push("quest.completeBanner 必须是对象");
    } else {
      checkUnknownKeys(rawCB, COMPLETE_BANNER_KEYS, "quest.completeBanner", errors);
    }
    const cbObj = isPlainObject(rawCB) ? rawCB : {};
    const cbEnabled = cbObj.enabled !== undefined ? cbObj.enabled : base.quest.completeBanner.enabled;
    if (typeof cbEnabled !== "boolean") errors.push("quest.completeBanner.enabled 必须是布尔值");
    const cbStart = cbObj.startSec !== undefined ? cbObj.startSec : base.quest.completeBanner.startSec;
    const cbEnd = cbObj.endSec !== undefined ? cbObj.endSec : base.quest.completeBanner.endSec;
    if (typeof cbStart !== "number" || !Number.isFinite(cbStart) || cbStart < 0) errors.push("quest.completeBanner.startSec 必须是 >= 0 的数字");
    if (typeof cbEnd !== "number" || !Number.isFinite(cbEnd) || cbEnd <= cbStart) errors.push("quest.completeBanner.endSec 必须大于 startSec");
    if (mode === "strict" && toggles.showQuestComplete && cbEnabled && typeof cbEnd === "number" && cbEnd > safeDuration) {
      errors.push(`quest.completeBanner.endSec (${cbEnd}) 超出项目总时长 (${safeDuration})`);
    }
    const cbLabelEn = cbObj.labelEn !== undefined ? cbObj.labelEn : base.quest.completeBanner.labelEn;
    const cbTitleCn = cbObj.titleCn !== undefined ? cbObj.titleCn : base.quest.completeBanner.titleCn;
    validateDataText(cbLabelEn, "quest.completeBanner.labelEn", errors, 60);
    validateDataText(cbTitleCn, "quest.completeBanner.titleCn", errors, 60);

    // 7. ambientBubble
    const rawAB = raw.ambientBubble !== undefined ? raw.ambientBubble : base.ambientBubble;
    if (!isPlainObject(rawAB)) {
      errors.push("ambientBubble 必须是对象");
    } else {
      checkUnknownKeys(rawAB, AMBIENT_KEYS, "ambientBubble", errors);
    }
    const abObj = isPlainObject(rawAB) ? rawAB : {};
    const abText = abObj.text !== undefined ? abObj.text : base.ambientBubble.text;
    validateDataText(abText, "ambientBubble.text", errors, 120);
    const abStart = abObj.startSec !== undefined ? abObj.startSec : base.ambientBubble.startSec;
    const abEnd = abObj.endSec !== undefined ? abObj.endSec : base.ambientBubble.endSec;
    if (typeof abStart !== "number" || !Number.isFinite(abStart) || abStart < 0) errors.push("ambientBubble.startSec 必须是 >= 0 的数字");
    if (typeof abEnd !== "number" || !Number.isFinite(abEnd) || abEnd <= abStart) errors.push("ambientBubble.endSec 必须大于 startSec");
    if (mode === "strict" && toggles.showAmbientBubble && typeof abEnd === "number" && abEnd > safeDuration) {
      errors.push(`ambientBubble.endSec (${abEnd}) 超出项目总时长 (${safeDuration})`);
    }
    const avatarPath = abObj.avatarPath !== undefined ? abObj.avatarPath : base.ambientBubble.avatarPath;
    validateSafeAssetPath(avatarPath, "ambientBubble.avatarPath", "avatar", errors, manifest);

    // 8. dialogueAnimation
    const rawAnim = raw.dialogueAnimation !== undefined ? raw.dialogueAnimation : base.dialogueAnimation;
    if (!isPlainObject(rawAnim)) {
      errors.push("dialogueAnimation 必须是对象");
    } else {
      checkUnknownKeys(rawAnim, ANIM_KEYS, "dialogueAnimation", errors);
    }
    const anObj = isPlainObject(rawAnim) ? rawAnim : {};
    const boxEnterSec = anObj.boxEnterSec !== undefined ? anObj.boxEnterSec : base.dialogueAnimation.boxEnterSec;
    if (typeof boxEnterSec !== "number" || !Number.isFinite(boxEnterSec) || boxEnterSec <= 0 || boxEnterSec > 10) {
      errors.push("dialogueAnimation.boxEnterSec 必须是大于 0 且不超过 10 的数字（确保 Python 渲染兼容）");
    }
    const charsPerSec = anObj.charsPerSec !== undefined ? anObj.charsPerSec : base.dialogueAnimation.charsPerSec;
    if (typeof charsPerSec !== "number" || !Number.isFinite(charsPerSec) || charsPerSec <= 0 || charsPerSec > 200) {
      errors.push("dialogueAnimation.charsPerSec 必须是大于 0 且不超过 200 的数字");
    }
    const rawPauses = anObj.punctuationPauseSec !== undefined ? anObj.punctuationPauseSec : base.dialogueAnimation.punctuationPauseSec;
    const punctuationPauseSec = {};
    if (!isPlainObject(rawPauses)) {
      errors.push("dialogueAnimation.punctuationPauseSec 必须是对象");
    } else {
      const pKeys = Object.keys(rawPauses);
      for (let i = 0; i < pKeys.length; i++) {
        const pk = pKeys[i];
        const pv = rawPauses[pk];
        if (pk.length !== 1) {
          errors.push(`dialogueAnimation.punctuationPauseSec 键名必须是单个标点字符（检测到 "${pk}"）`);
        }
        if (typeof pv !== "number" || !Number.isFinite(pv) || pv < 0 || pv > 5) {
          errors.push(`dialogueAnimation.punctuationPauseSec["${pk}"] 必须是 0~5 之间的数字`);
        } else {
          punctuationPauseSec[pk] = pv;
        }
      }
    }

    // 9. dialogueLines
    const rawLines = raw.dialogueLines !== undefined ? raw.dialogueLines : base.dialogueLines;
    const dialogueLines = [];
    if (!Array.isArray(rawLines)) {
      errors.push("dialogueLines 必须是数组");
    } else {
      let prevEnd = -1;
      for (let i = 0; i < rawLines.length; i++) {
        const ln = rawLines[i];
        const lp = `dialogueLines[${i}]`;
        if (!isPlainObject(ln)) {
          errors.push(`${lp} 必须是对象`);
          continue;
        }
        checkUnknownKeys(ln, LINE_KEYS, lp, errors);
        const id = ln.id !== undefined ? ln.id : `line_${String(i + 1).padStart(2, "0")}`;
        const speaker = ln.speaker !== undefined ? ln.speaker : "";
        const text = ln.text !== undefined ? ln.text : "";
        const s = ln.startSec;
        const e = ln.endSec;
        validateDataText(id, `${lp}.id`, errors, 40);
        validateDataText(speaker, `${lp}.speaker`, errors, 32);
        validateDataText(text, `${lp}.text`, errors, 300);
        if (typeof s !== "number" || !Number.isFinite(s) || s < 0) {
          errors.push(`${lp}.startSec 必须是 >= 0 的数字`);
        }
        if (typeof e !== "number" || !Number.isFinite(e) || (typeof s === "number" && e <= s)) {
          errors.push(`${lp}.endSec 必须大于 startSec`);
        }
        if (mode === "strict" && typeof e === "number" && e > safeDuration) {
          errors.push(`${lp}.endSec (${e}s) 超出项目总时长 (${safeDuration}s)`);
        }
        if (mode === "strict" && typeof s === "number" && prevEnd > s) {
          errors.push(`${lp}.startSec (${s}s) 与上一句结束时间 (${prevEnd}s) 存在重叠`);
        }
        if (typeof e === "number" && Number.isFinite(e)) prevEnd = e;
        dialogueLines.push({ id, speaker, text, startSec: s, endSec: e });
      }
    }

    // 10. choices
    const rawCh = raw.choices !== undefined ? raw.choices : base.choices;
    if (!isPlainObject(rawCh)) {
      errors.push("choices 必须是对象");
    } else {
      checkUnknownKeys(rawCh, CHOICES_KEYS, "choices", errors);
    }
    const chObj = isPlainObject(rawCh) ? rawCh : {};
    const chStart = chObj.startSec !== undefined ? chObj.startSec : base.choices.startSec;
    const chEnd = chObj.endSec !== undefined ? chObj.endSec : base.choices.endSec;
    const chSwitch = chObj.switchSelectedAtSec !== undefined ? chObj.switchSelectedAtSec : base.choices.switchSelectedAtSec;
    const chInit = chObj.initialSelectedIndex !== undefined ? chObj.initialSelectedIndex : base.choices.initialSelectedIndex;
    const chSwitched = chObj.switchedSelectedIndex !== undefined ? chObj.switchedSelectedIndex : base.choices.switchedSelectedIndex;
    const chItemsRaw = chObj.items !== undefined ? chObj.items : base.choices.items;
    const chItems = [];
    if (!Array.isArray(chItemsRaw)) {
      errors.push("choices.items 必须是字符串数组");
    } else {
      for (let i = 0; i < chItemsRaw.length; i++) {
        validateDataText(chItemsRaw[i], `choices.items[${i}]`, errors, 80);
        if (typeof chItemsRaw[i] === "string") chItems.push(chItemsRaw[i]);
      }
    }
    if (typeof chStart !== "number" || !Number.isFinite(chStart) || chStart < 0) errors.push("choices.startSec 必须是 >= 0 的数字");
    if (typeof chEnd !== "number" || !Number.isFinite(chEnd) || chEnd <= chStart) errors.push("choices.endSec 必须大于 startSec");
    if (mode === "strict" && toggles.showChoices && typeof chEnd === "number" && chEnd > safeDuration) {
      errors.push(`choices.endSec (${chEnd}s) 超出项目总时长 (${safeDuration}s)`);
    }
    if (typeof chSwitch !== "number" || !Number.isFinite(chSwitch) || chSwitch < 0) errors.push("choices.switchSelectedAtSec 必须是 >= 0 的数字");
    const maxIdx = Math.max(0, chItems.length - 1);
    if (typeof chInit !== "number" || !Number.isInteger(chInit) || chInit < 0 || (chItems.length > 0 && chInit > maxIdx)) {
      errors.push(`choices.initialSelectedIndex 必须是 0~${maxIdx} 之间的整数`);
    }
    if (typeof chSwitched !== "number" || !Number.isInteger(chSwitched) || chSwitched < 0 || (chItems.length > 0 && chSwitched > maxIdx)) {
      errors.push(`choices.switchedSelectedIndex 必须是 0~${maxIdx} 之间的整数`);
    }

    if (errors.length > 0) {
      return { ok: false, errors, warnings, config: null };
    }

    const normalized = {
      meta: { templateVersion, width, height, fps, durationSec, layoutStyle },
      audio: { bgmFile: bgmFile.trim(), bgmStartSec, bgmVolume, bgmVolumeDb, bgmSyncEnabled, enableTypewriterSfx },
      typography: { dialogueBodyWeight },
      toggles,
      timeLocation: { timeMode, dayOfWeekCn, dayOfWeekEn, period, periodLabel, customClock, locationName },
      quest: {
        type: questType,
        primaryLine,
        secondaryLine,
        waypointDist,
        completeBanner: { enabled: cbEnabled, startSec: cbStart, endSec: cbEnd, labelEn: cbLabelEn, titleCn: cbTitleCn }
      },
      ambientBubble: { text: abText, startSec: abStart, endSec: abEnd, avatarPath: avatarPath.trim() },
      dialogueAnimation: { boxEnterSec, charsPerSec, punctuationPauseSec },
      dialogueLines,
      choices: {
        startSec: chStart,
        endSec: chEnd,
        switchSelectedAtSec: chSwitch,
        initialSelectedIndex: chInit,
        switchedSelectedIndex: chSwitched,
        items: chItems
      }
    };

    return { ok: true, errors: [], warnings, config: normalized };
  }

  function getScopesForPath(path) {
    if (path === "meta.durationSec") return ["dialogue", "time", "layout"];
    if (path.startsWith("meta.")) return ["layout"];
    if (path.startsWith("audio.") || path === "ambientBubble.avatarPath") return ["audio"];
    if (path.startsWith("timeLocation.")) return ["time"];
    if (path.startsWith("toggles.") || path.startsWith("typography.") || path === "quest.type" || path === "quest.waypointDist") return ["layout"];
    if (path === "quest.completeBanner.enabled" || path === "quest.completeBanner.startSec" || path === "quest.completeBanner.endSec") return ["layout", "dialogue"];
    if (path.startsWith("dialogueLines") || path.startsWith("choices.") || path.startsWith("dialogueAnimation.")) return ["dialogue"];
    if (path === "ambientBubble.text" || path === "ambientBubble.startSec" || path === "ambientBubble.endSec") return ["dialogue"];
    if (path === "quest.primaryLine" || path === "quest.secondaryLine" || path === "quest.completeBanner.labelEn" || path === "quest.completeBanner.titleCn") return ["dialogue"];
    return [];
  }

  function isPathAuthorized(path, scopeSet) {
    const allowed = getScopesForPath(path);
    for (let i = 0; i < allowed.length; i++) {
      if (scopeSet.has(allowed[i])) return true;
    }
    return false;
  }

  function flattenLeafPaths(obj, prefix = "", out = {}) {
    if (Array.isArray(obj)) {
      out[prefix] = obj;
      return out;
    }
    if (isPlainObject(obj)) {
      if (prefix === "dialogueAnimation.punctuationPauseSec") {
        out[prefix] = obj;
        return out;
      }
      const keys = Object.keys(obj);
      for (let i = 0; i < keys.length; i++) {
        const k = keys[i];
        const next = prefix ? `${prefix}.${k}` : k;
        flattenLeafPaths(obj[k], next, out);
      }
      return out;
    }
    out[prefix] = obj;
    return out;
  }

  function setByPath(obj, path, val) {
    const parts = path.split(".");
    let cur = obj;
    for (let i = 0; i < parts.length - 1; i++) {
      cur = cur[parts[i]];
    }
    cur[parts[parts.length - 1]] = deepClone(val);
  }

  function computeConfigDiff(beforeCfg, afterCfg) {
    const diffs = [];
    const flatA = flattenLeafPaths(beforeCfg);
    const flatB = flattenLeafPaths(afterCfg);
    const allPaths = Array.from(new Set([...Object.keys(flatA), ...Object.keys(flatB)]));

    for (let i = 0; i < allPaths.length; i++) {
      const p = allPaths[i];
      if (p === "dialogueLines") {
        const arrA = Array.isArray(flatA[p]) ? flatA[p] : [];
        const arrB = Array.isArray(flatB[p]) ? flatB[p] : [];
        const maxLen = Math.max(arrA.length, arrB.length);
        for (let idx = 0; idx < maxLen; idx++) {
          const la = arrA[idx];
          const lb = arrB[idx];
          if (la === undefined && lb !== undefined) {
            diffs.push({
              type: "added",
              path: `dialogueLines[${idx}]`,
              label: `新增第 ${idx + 1} 句台词（${lb.speaker || "未命名"}）`,
              before: null,
              after: lb
            });
          } else if (la !== undefined && lb === undefined) {
            diffs.push({
              type: "removed",
              path: `dialogueLines[${idx}]`,
              label: `删除第 ${idx + 1} 句台词（${la.speaker || "未命名"}）`,
              before: la,
              after: null
            });
          } else if (!deepEqual(la, lb)) {
            const subKeys = ["speaker", "text", "startSec", "endSec", "id"];
            const subLabels = { speaker: "角色名", text: "台词内容", startSec: "开始秒", endSec: "结束秒", id: "编号" };
            for (let k = 0; k < subKeys.length; k++) {
              const sk = subKeys[k];
              if (!deepEqual(la[sk], lb[sk])) {
                diffs.push({
                  type: "modified",
                  path: `dialogueLines[${idx}].${sk}`,
                  label: `第 ${idx + 1} 句台词 · ${subLabels[sk]}`,
                  before: la[sk],
                  after: lb[sk]
                });
              }
            }
          }
        }
        continue;
      }

      if (p === "choices.items") {
        const arrA = Array.isArray(flatA[p]) ? flatA[p] : [];
        const arrB = Array.isArray(flatB[p]) ? flatB[p] : [];
        const maxLen = Math.max(arrA.length, arrB.length);
        for (let idx = 0; idx < maxLen; idx++) {
          if (arrA[idx] === undefined && arrB[idx] !== undefined) {
            diffs.push({ type: "added", path: `choices.items[${idx}]`, label: `新增选项 #${idx + 1}`, before: null, after: arrB[idx] });
          } else if (arrA[idx] !== undefined && arrB[idx] === undefined) {
            diffs.push({ type: "removed", path: `choices.items[${idx}]`, label: `删除选项 #${idx + 1}`, before: arrA[idx], after: null });
          } else if (arrA[idx] !== arrB[idx]) {
            diffs.push({ type: "modified", path: `choices.items[${idx}]`, label: `选项 #${idx + 1} 文案`, before: arrA[idx], after: arrB[idx] });
          }
        }
        continue;
      }

      const va = flatA[p];
      const vb = flatB[p];
      if (va === undefined && vb !== undefined) {
        diffs.push({ type: "added", path: p, label: FIELD_LABELS[p] || p, before: null, after: vb });
      } else if (va !== undefined && vb === undefined) {
        diffs.push({ type: "removed", path: p, label: FIELD_LABELS[p] || p, before: va, after: null });
      } else if (!deepEqual(va, vb)) {
        diffs.push({ type: "modified", path: p, label: FIELD_LABELS[p] || p, before: va, after: vb });
      }
    }
    return diffs;
  }

  function extractJsonText(rawText) {
    if (typeof rawText !== "string") return rawText;
    let s = rawText.trim();
    const fence = s.match(/^```(?:json)?\s*([\s\S]*?)\s*```$/i);
    if (fence) s = fence[1].trim();
    return s;
  }

  /**
   * Validates an AI proposal (`zzz-ui-ai/1`) against current state & user's scope ceiling.
   * CRITICAL SECURITY INVARIANT:
   * - `context.authorizedScopes` (user's selection) is the HARD UPPER BOUND.
   * - `proposal.allowedScopes` CANNOT self-authorize extra scopes; it may ONLY narrow
   *   `effectiveScopes = userScopes ∩ proposal.allowedScopes`.
   * - Never mutates `currentConfig`.
   */
  function validateAiProposal(proposalInput, context) {
    const { currentConfig, currentRevision, authorizedScopes, manifest } = context;
    const errors = [];
    const warnings = [];

    const userScopes = Array.isArray(authorizedScopes)
      ? Array.from(new Set(authorizedScopes.filter(s => VALID_SCOPES.includes(s))))
      : [];

    if (userScopes.length === 0) {
      return {
        ok: false,
        errors: ["用户当前未勾选任何允许 AI 修改的范围，请至少勾选一项授权范围后再校验。"],
        warnings,
        effectiveScopes: [],
        ignoredOutOfScope: [],
        diff: [],
        draftConfig: null
      };
    }

    let parsed = proposalInput;
    if (typeof proposalInput === "string") {
      const cleaned = extractJsonText(proposalInput);
      if (!cleaned) {
        return { ok: false, errors: ["请先粘贴 AI 返回的 JSON 内容"], warnings, effectiveScopes: userScopes, ignoredOutOfScope: [], diff: [], draftConfig: null };
      }
      try {
        parsed = JSON.parse(cleaned);
      } catch (err) {
        return { ok: false, errors: [`JSON 语法错误：${err.message}`], warnings, effectiveScopes: userScopes, ignoredOutOfScope: [], diff: [], draftConfig: null };
      }
    }

    if (!isPlainObject(parsed)) {
      return { ok: false, errors: ["AI 提案根节点必须是 JSON 对象"], warnings, effectiveScopes: userScopes, ignoredOutOfScope: [], diff: [], draftConfig: null };
    }

    checkUnknownKeys(parsed, ENVELOPE_KEYS, "", errors);

    if (parsed.protocol !== PROTOCOL_ID) {
      errors.push(`协议不匹配：要求 protocol="${PROTOCOL_ID}"，实际为 "${String(parsed.protocol)}"`);
    }

    if (typeof parsed.baseRevision !== "number" || !Number.isInteger(parsed.baseRevision)) {
      errors.push("baseRevision 必须是整数");
    } else if (parsed.baseRevision !== currentRevision) {
      errors.push(`版本已过期（提案 baseRevision=${parsed.baseRevision}，当前项目版本=${currentRevision}）。为避免覆盖新编辑，请重新复制提示词再生成。`);
    }

    if (typeof parsed.intent !== "string" || !parsed.intent.trim()) {
      errors.push("intent 必须是非空短文本");
    } else {
      validateDataText(parsed.intent, "intent", errors, 200);
    }

    // Compute effectiveScopes: AI's allowedScopes can ONLY narrow userScopes, never widen!
    let effectiveScopes = userScopes.slice();
    if (parsed.allowedScopes !== undefined) {
      if (!Array.isArray(parsed.allowedScopes)) {
        errors.push("allowedScopes 若提供必须是字符串数组");
      } else {
        const overreach = [];
        const validProposalScopes = [];
        for (let i = 0; i < parsed.allowedScopes.length; i++) {
          const sc = parsed.allowedScopes[i];
          if (!VALID_SCOPES.includes(sc)) {
            errors.push(`allowedScopes 包含未知范围："${String(sc)}"`);
          } else {
            validProposalScopes.push(sc);
            if (!userScopes.includes(sc)) overreach.push(sc);
          }
        }
        if (overreach.length > 0) {
          warnings.push(`提案声明了未获用户授权的范围（${overreach.join(", ")}），已按用户侧授权上限强制拦截。`);
        }
        effectiveScopes = userScopes.filter(s => validProposalScopes.includes(s));
        if (errors.length === 0 && effectiveScopes.length === 0) {
          errors.push("提案声明的 allowedScopes 与用户当前授权范围无交集，无可应用字段。");
        }
      }
    }

    if (!isPlainObject(parsed.config)) {
      errors.push("config 必须是完整配置对象");
      return { ok: false, errors, warnings, effectiveScopes, ignoredOutOfScope: [], diff: [], draftConfig: null };
    }

    const cfgCheck = validateConfigObject(parsed.config, { mode: "strict", manifest });
    if (!cfgCheck.ok) {
      errors.push(...cfgCheck.errors);
    }
    warnings.push(...cfgCheck.warnings);

    if (errors.length > 0) {
      return { ok: false, errors, warnings, effectiveScopes, ignoredOutOfScope: [], diff: [], draftConfig: null };
    }

    // Scope-gated merge: keep ALL unauthorized fields strictly identical to currentConfig
    const scopeSet = new Set(effectiveScopes);
    const candidate = cfgCheck.config;
    const merged = deepClone(currentConfig);
    const flatCur = flattenLeafPaths(currentConfig);
    const flatCand = flattenLeafPaths(candidate);
    const ignoredOutOfScope = [];

    const paths = Object.keys(flatCand);
    for (let i = 0; i < paths.length; i++) {
      const p = paths[i];
      if (isPathAuthorized(p, scopeSet)) {
        setByPath(merged, p, flatCand[p]);
      } else if (!deepEqual(flatCur[p], flatCand[p])) {
        ignoredOutOfScope.push({
          path: p,
          label: FIELD_LABELS[p] || p,
          keptValue: flatCur[p],
          proposedValue: flatCand[p]
        });
      }
    }

    const mergedCheck = validateConfigObject(merged, { mode: "strict", manifest });
    if (!mergedCheck.ok) {
      return {
        ok: false,
        errors: mergedCheck.errors.map(e => `按授权范围合并后存在冲突：${e}`),
        warnings,
        effectiveScopes,
        ignoredOutOfScope,
        diff: [],
        draftConfig: null
      };
    }

    if (ignoredOutOfScope.length > 0) {
      warnings.push(`已自动保留 ${ignoredOutOfScope.length} 项未授权范围字段（保持原值，未采纳 AI 改动）。`);
    }

    const diff = computeConfigDiff(currentConfig, mergedCheck.config);
    return {
      ok: true,
      errors: [],
      warnings,
      intent: parsed.intent.trim(),
      baseRevision: parsed.baseRevision,
      userAuthorizedScopes: userScopes,
      effectiveScopes,
      ignoredOutOfScope,
      diff,
      draftConfig: mergedCheck.config
    };
  }

  function buildAiPrompt(params) {
    const { currentConfig, currentRevision, intent, authorizedScopes, manifest } = params;
    const scopes = Array.isArray(authorizedScopes) && authorizedScopes.length > 0
      ? authorizedScopes.filter(s => VALID_SCOPES.includes(s))
      : ["dialogue", "time"];
    const scopeDesc = scopes.map(s => `${s}（${SCOPE_LABELS[s] || s}）`).join("、");

    const bgmList = (manifest && Array.isArray(manifest.bgmAssets))
      ? manifest.bgmAssets.map(a => ({ id: a.id, path: a.canonicalPath, label: a.label }))
      : [{ id: "bgm:default", path: "../01_raw_sources/bgm/zzz_bgm.mp3", label: "内置背景音乐" }, { id: "bgm:none", path: "", label: "留空" }];

    const avatarList = (manifest && Array.isArray(manifest.avatarAssets)) ? manifest.avatarAssets : [];

    const compactSchema = {
      protocol: PROTOCOL_ID,
      baseRevision: currentRevision,
      intent: intent || "用户需求简述",
      allowedScopes: scopes,
      config: {
        meta: { templateVersion: "4.1.0", width: "1280或1920", height: "720或1080", fps: "正数(如30)", durationSec: "总时长秒数(>0)", layoutStyle: "字符串" },
        audio: { bgmFile: "仅限白名单路径/逻辑ID或空字符串", bgmStartSec: ">=0", bgmVolume: "0~1(0为真静音)", bgmVolumeDb: "-96~6", bgmSyncEnabled: "boolean", enableTypewriterSfx: "boolean" },
        typography: { dialogueBodyWeight: '"bold" | "light"' },
        toggles: {
          showFilmstripBars: "boolean", splitDividerMode: '"none"|"2panel"|"3panel"', showDialogueBox: "boolean",
          topRightPillStyle: '"none"|"auto_only"|"menu_only"|"auto_and_menu"|"full_bar"', showAutoPlayActive: "boolean",
          showTopLeftHud: "boolean", showTopRightFKeys: "boolean", showBottomRightCircles: "boolean",
          showQuestTracker: "boolean", showWaypoint: "boolean", showQuestComplete: "boolean",
          showAmbientBubble: "boolean", showChoices: "boolean", showInteractPrompt: "boolean"
        },
        timeLocation: { timeMode: '"vanilla_period"|"extended_clock"', dayOfWeekCn: "如星期五", dayOfWeekEn: "如FRI或周五", period: '"morning"|"afternoon"|"evening"|"midnight"', periodLabel: "上午/下午/夜晚/凌晨", customClock: "如09:00", locationName: "地点中文" },
        quest: { type: '"commission"|"main"', primaryLine: "主目标", secondaryLine: "补充说明", waypointDist: "如12.4m", completeBanner: { enabled: "boolean", startSec: ">=0", endSec: ">startSec且<=durationSec", labelEn: "副标题中文", titleCn: "主标题中文" } },
        ambientBubble: { text: "同行气泡中文", startSec: ">=0", endSec: ">startSec且<=durationSec", avatarPath: "空字符串或白名单头像路径" },
        dialogueAnimation: { boxEnterSec: ">0(如0.22)", charsPerSec: ">0(如26)", punctuationPauseSec: { "，": 0.14, "。": 0.24 } },
        dialogueLines: [{ id: "line_01", speaker: "角色名", text: "中文台词", startSec: ">=0", endSec: ">startSec且<=durationSec且不与下句重叠" }],
        choices: { startSec: ">=0", endSec: ">startSec且<=durationSec", switchSelectedAtSec: ">=0", initialSelectedIndex: "0起整数", switchedSelectedIndex: "0起整数", items: ["选项1", "选项2"] }
      }
    };

    return [
      "你是《绝区零》风格视频 UI 模板的配置编辑助手。请严格按下方【用户需求】修改当前配置，并只输出一个合法的 JSON 代码块（不要输出多余解释）。",
      "",
      "【协议与边界规则】",
      `1. 顶层必须严格返回：protocol="${PROTOCOL_ID}"、baseRevision=${currentRevision}、intent（短文本）、allowedScopes（仅限本次授权子集）、config（完整配置对象）。`,
      `2. 本次用户授权可改范围上限仅限：${scopeDesc}。未授权范围内的所有字段请原样照抄当前配置。`,
      "3. 严禁添加任何未知字段；素材路径仅允许空字符串或下方白名单路径，严禁输出 http/https/data/file 等外部链接。",
      "4. 优先使用自然中文文案（菜单、任务、星期、说明用中文；可保留原游戏必要缩写如 09:00、12.4m、FRI）。",
      "5. 时间必须合法：startSec >= 0，endSec > startSec 且 <= meta.durationSec；台词之间不得时间重叠；boxEnterSec > 0；数值 0 与布尔 false 请显式写出。",
      "",
      "【白名单素材与归属边界】",
      JSON.stringify({ bgmAssets: bgmList, avatarAssets: avatarList, components: COMPONENT_PROVENANCE }, null, 2),
      "",
      "【精简协议 Schema】",
      JSON.stringify(compactSchema, null, 2),
      "",
      "【当前项目完整配置】",
      JSON.stringify(currentConfig, null, 2),
      "",
      "【用户需求】",
      intent || "请按当前场景优化台词与节奏。"
    ].join("\n");
  }

  function diagnoseDialogueLines(cfg) {
    const lines = Array.isArray(cfg.dialogueLines) ? cfg.dialogueLines : [];
    const durationSec = parseNum(cfg.meta && cfg.meta.durationSec, 6.0);
    const charsPerSec = Math.max(1, parseNum(cfg.dialogueAnimation && cfg.dialogueAnimation.charsPerSec, 26));
    const pauses = (cfg.dialogueAnimation && cfg.dialogueAnimation.punctuationPauseSec) || {};
    const perLine = [];
    const summary = { overlap: 0, exceedDuration: 0, invalidRange: 0, tooFast: 0, emptyText: 0 };

    for (let i = 0; i < lines.length; i++) {
      const ln = lines[i];
      const issues = [];
      const s = parseNum(ln.startSec, NaN);
      const e = parseNum(ln.endSec, NaN);
      const text = typeof ln.text === "string" ? ln.text : "";
      const span = e - s;

      if (!Number.isFinite(s) || !Number.isFinite(e) || s < 0 || e <= s) {
        issues.push({ level: "error", code: "invalidRange", msg: "起止时间非法（需满足 0 ≤ 开始 < 结束）" });
        summary.invalidRange++;
      } else {
        if (e > durationSec) {
          issues.push({ level: "error", code: "exceedDuration", msg: `结束时间 ${e}s 超过总时长 ${durationSec}s` });
          summary.exceedDuration++;
        }
        if (i > 0) {
          const prevE = parseNum(lines[i - 1].endSec, NaN);
          if (Number.isFinite(prevE) && s < prevE) {
            issues.push({ level: "error", code: "overlap", msg: `与第 ${i} 句时间重叠（上句结束 ${prevE}s > 本句开始 ${s}s）` });
            summary.overlap++;
          }
        }
        let pauseSum = 0;
        for (let k = 0; k < text.length; k++) {
          const pv = parseNum(pauses[text[k]], 0);
          if (pv > 0) pauseSum += pv;
        }
        const typeDur = text.length / charsPerSec + pauseSum;
        const charRate = text.length / Math.max(0.01, span);
        if (text.trim().length > 0 && (typeDur > span - 0.15 || charRate > 12)) {
          issues.push({
            level: "warn",
            code: "tooFast",
            msg: `阅读偏快（${text.length}字 / ${span.toFixed(2)}秒 ≈ ${charRate.toFixed(1)}字/秒，建议 ≥ ${Math.max(typeDur + 0.4, text.length / 9).toFixed(1)}秒）`
          });
          summary.tooFast++;
        }
      }
      if (!text.trim()) {
        issues.push({ level: "warn", code: "emptyText", msg: "台词内容为空" });
        summary.emptyText++;
      }
      perLine.push(issues);
    }
    return { perLine, summary };
  }

  function createHistoryManager(initialConfig, maxSteps = MAX_HISTORY_STEPS) {
    const cap = Math.max(20, maxSteps);
    let current = deepClone(initialConfig);
    let revision = 1;
    const undoStack = [];
    const redoStack = [];

    return {
      getConfig() { return current; },
      getRevision() { return revision; },
      getCounts() { return { undoCount: undoStack.length, redoCount: redoStack.length, maxSteps: cap }; },
      commit(nextConfig, label = "编辑") {
        if (deepEqual(current, nextConfig)) return false;
        undoStack.push({ config: deepClone(current), label });
        if (undoStack.length > cap) undoStack.shift();
        redoStack.length = 0;
        current = deepClone(nextConfig);
        revision += 1;
        return true;
      },
      undo() {
        if (undoStack.length === 0) return { ok: false, revision, label: null };
        const prev = undoStack.pop();
        redoStack.push({ config: deepClone(current), label: prev.label });
        current = deepClone(prev.config);
        revision += 1;
        return { ok: true, revision, label: prev.label };
      },
      redo() {
        if (redoStack.length === 0) return { ok: false, revision, label: null };
        const next = redoStack.pop();
        undoStack.push({ config: deepClone(current), label: next.label });
        if (undoStack.length > cap) undoStack.shift();
        current = deepClone(next.config);
        revision += 1;
        return { ok: true, revision, label: next.label };
      }
    };
  }

  return {
    PROTOCOL_ID,
    TEMPLATE_VERSION,
    MAX_HISTORY_STEPS,
    PERIOD_MAP,
    VALID_PERIODS,
    VALID_SPLIT_MODES,
    VALID_PILL_STYLES,
    VALID_TIME_MODES,
    VALID_QUEST_TYPES,
    VALID_WEIGHTS,
    VALID_SCOPES,
    SCOPE_LABELS,
    BUILTIN_PRESETS,
    PRESET_META,
    COMPONENT_PROVENANCE,
    FIELD_LABELS,
    deepClone,
    deepEqual,
    parseNum,
    clamp,
    volumeToDb,
    dbToVolume,
    createDefaultConfig,
    validateConfigObject,
    computeConfigDiff,
    validateAiProposal,
    buildAiPrompt,
    diagnoseDialogueLines,
    createHistoryManager
  };
});
