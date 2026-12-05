(function (root, factory) {
  if (typeof module === "object" && module.exports) {
    module.exports = factory();
  } else {
    root.ZzzUiAssetManifest = factory(root);
  }
})(typeof globalThis !== "undefined" ? globalThis : this, function (root) {
  "use strict";

  const LOCAL_KIT_DEFAULTS = {
    mode: "local_kit",
    componentsBase: "../02_components_clean/",
    fontsBase: "../01_raw_sources/fonts/",
    bgmBase: "../01_raw_sources/bgm/",
    avatarsBase: "../01_raw_sources/avatars/",
    sampleVideoUrl: "../01_raw_sources/samples/sample_6s.mp4",
    sampleVideoLabel: "6秒示例底片",
    bgmAssets: [
      {
        id: "bgm:default",
        canonicalPath: "../01_raw_sources/bgm/zzz_bgm.mp3",
        label: "内置背景音乐（zzz_bgm.mp3）"
      },
      {
        id: "bgm:none",
        canonicalPath: "",
        label: "不使用背景音乐（留空）"
      }
    ],
    avatarAssets: [],
    pathAliases: {}
  };

  const ONLINE_SUBPATH_DEFAULTS = {
    mode: "online_subpath",
    componentsBase: "/zzz-ui/assets/02_components_clean/",
    fontsBase: "/zzz-ui/assets/01_raw_sources/fonts/",
    bgmBase: "/zzz-ui/assets/01_raw_sources/bgm/",
    avatarsBase: "/zzz-ui/assets/01_raw_sources/avatars/",
    sampleVideoUrl: "/zzz-ui/assets/sample_6s.mp4",
    sampleVideoLabel: "6秒示例底片",
    bgmAssets: [
      {
        id: "bgm:default",
        canonicalPath: "../01_raw_sources/bgm/zzz_bgm.mp3",
        url: "/zzz-ui/assets/01_raw_sources/bgm/zzz_bgm.mp3",
        label: "内置背景音乐（zzz_bgm.mp3）"
      },
      {
        id: "bgm:none",
        canonicalPath: "",
        url: "",
        label: "不使用背景音乐（留空）"
      }
    ],
    avatarAssets: [],
    pathAliases: {
      "../01_raw_sources/bgm/": "/zzz-ui/assets/01_raw_sources/bgm/",
      "../01_raw_sources/avatars/": "/zzz-ui/assets/01_raw_sources/avatars/",
      "../02_components_clean/": "/zzz-ui/assets/02_components_clean/",
      "../01_raw_sources/fonts/": "/zzz-ui/assets/01_raw_sources/fonts/"
    }
  };

  function ensureTrailingSlash(p) {
    if (!p) return "";
    return p.endsWith("/") ? p : p + "/";
  }

  function detectDefaultManifest(pathname) {
    const p = typeof pathname === "string" ? pathname : "";
    if (/\/zzz-ui\/editor(?:\/|$)/i.test(p)) {
      return JSON.parse(JSON.stringify(ONLINE_SUBPATH_DEFAULTS));
    }
    return JSON.parse(JSON.stringify(LOCAL_KIT_DEFAULTS));
  }

  function buildManifest(injected, pathname) {
    const base = detectDefaultManifest(pathname);
    if (!injected || typeof injected !== "object") return base;
    const merged = Object.assign({}, base, injected);
    merged.componentsBase = ensureTrailingSlash(merged.componentsBase);
    merged.fontsBase = ensureTrailingSlash(merged.fontsBase);
    merged.bgmBase = ensureTrailingSlash(merged.bgmBase);
    merged.avatarsBase = ensureTrailingSlash(merged.avatarsBase);
    merged.pathAliases = Object.assign({}, base.pathAliases || {}, injected.pathAliases || {});
    merged.bgmAssets = Array.isArray(injected.bgmAssets) ? injected.bgmAssets : base.bgmAssets;
    merged.avatarAssets = Array.isArray(injected.avatarAssets) ? injected.avatarAssets : base.avatarAssets;
    return merged;
  }

  /**
   * Resolves a canonical/logical asset path stored in JSON into a browser-fetchable URL
   * using the active manifest, WITHOUT mutating the canonical JSON config.
   */
  function resolveAssetUrl(rawPath, kind, manifest) {
    const m = manifest || LOCAL_KIT_DEFAULTS;
    const trimmed = typeof rawPath === "string" ? rawPath.trim() : "";
    if (!trimmed) return "";

    if (kind === "component") {
      return ensureTrailingSlash(m.componentsBase) + trimmed.replace(/^\/+/, "");
    }
    if (kind === "font") {
      return ensureTrailingSlash(m.fontsBase) + trimmed.replace(/^\/+/, "");
    }

    // Check logical asset IDs first
    const list = kind === "bgm" ? (m.bgmAssets || []) : (m.avatarAssets || []);
    for (let i = 0; i < list.length; i++) {
      const item = list[i];
      if (item.id === trimmed || item.canonicalPath === trimmed) {
        if (typeof item.url === "string") return item.url;
        if (item.canonicalPath && m.pathAliases) {
          const aliased = applyAliases(item.canonicalPath, m.pathAliases);
          if (aliased !== item.canonicalPath) return aliased;
        }
        return item.canonicalPath || "";
      }
    }

    // Apply prefix aliases (e.g. "../01_raw_sources/bgm/" -> "/zzz-ui/assets/01_raw_sources/bgm/")
    const aliased = applyAliases(trimmed, m.pathAliases || {});
    if (aliased !== trimmed) return aliased;

    // Fallback: if canonical kit path is used under online manifest with custom bgmBase/avatarsBase
    if (kind === "bgm" && trimmed.startsWith("../01_raw_sources/bgm/")) {
      return ensureTrailingSlash(m.bgmBase) + trimmed.slice("../01_raw_sources/bgm/".length);
    }
    if (kind === "avatar" && trimmed.startsWith("../01_raw_sources/avatars/")) {
      return ensureTrailingSlash(m.avatarsBase) + trimmed.slice("../01_raw_sources/avatars/".length);
    }

    return trimmed;
  }

  function applyAliases(pathStr, aliases) {
    const keys = Object.keys(aliases);
    for (let i = 0; i < keys.length; i++) {
      const prefix = keys[i];
      if (pathStr.startsWith(prefix)) {
        return aliases[prefix] + pathStr.slice(prefix.length);
      }
    }
    return pathStr;
  }

  function getActiveManifest() {
    const injected = root && root.ZZZ_UI_ASSET_MANIFEST ? root.ZZZ_UI_ASSET_MANIFEST : null;
    const pathname = root && root.location ? root.location.pathname : "";
    return buildManifest(injected, pathname);
  }

  return {
    LOCAL_KIT_DEFAULTS,
    ONLINE_SUBPATH_DEFAULTS,
    buildManifest,
    resolveAssetUrl,
    getActiveManifest
  };
});
