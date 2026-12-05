#!/usr/bin/env python3
"""Offline asset index. Originals are read-only; outputs stay inside this kit.

Run: py -B 04_templates/import_local_assets.py
Pillow is required. No download, extraction, font installation or Studio access.
Avatar approval is optional JSON at 05_previews/local_assets/avatar-review.json:
{"relative/source.dds": {"sha256": "...", "is_avatar": true, "note": "..."}}
Only explicitly named portrait/icon/avatar candidates with matching hashes can
be approved. A directory name alone never verifies a character portrait.
"""

from __future__ import annotations

import argparse
from collections import Counter
from datetime import datetime, timezone
import hashlib
import html
import io
import json
from pathlib import Path
import re
import shutil
import struct
import subprocess
import sys
import time
from urllib.parse import quote
import warnings

from PIL import Image, ImageDraw, PngImagePlugin, __version__ as PILLOW_VERSION


KIT = Path(__file__).resolve().parent.parent
PREVIEW = KIT / "05_previews/local_assets"
IMAGE_EXTENSIONS = {".dds", ".png", ".jpg", ".jpeg", ".webp", ".bmp", ".tga"}
DXGI_NAMES = {
    28: "R8G8B8A8_UNORM", 29: "R8G8B8A8_UNORM_SRGB",
    71: "BC1_UNORM", 72: "BC1_UNORM_SRGB", 74: "BC2_UNORM",
    75: "BC2_UNORM_SRGB", 77: "BC3_UNORM", 78: "BC3_UNORM_SRGB",
    98: "BC7_UNORM", 99: "BC7_UNORM_SRGB",
}
SRGB_ALIASES = {72: 71, 75: 74, 78: 77}
THUMB_SIZE = 256
MAX_PIXELS = 32_000_000
MAX_IMAGE_BYTES = 64 * 1024 * 1024
DECODE_TIMEOUT = 15


def sha256(path: Path) -> str:
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def write_json(path: Path, data) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(data, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")


def dds_header(path: Path) -> dict:
    # 148 bytes is enough for the DDS header and the optional DX10 extension.
    with path.open("rb") as stream:
        header = stream.read(148)
    if len(header) < 128 or header[:4] != b"DDS " or struct.unpack_from("<I", header, 4)[0] != 124:
        raise ValueError("invalid or truncated DDS header")
    height, width = struct.unpack_from("<II", header, 12)
    fourcc = header[84:88].decode("ascii", errors="replace").rstrip("\0")
    result = {
        "width": width, "height": height,
        "mipmaps": struct.unpack_from("<I", header, 28)[0],
        "depth": struct.unpack_from("<I", header, 24)[0],
        "caps2": struct.unpack_from("<I", header, 112)[0],
        "fourcc": fourcc, "header_bytes_read": len(header),
    }
    if fourcc == "DX10":
        if len(header) < 148:
            raise ValueError("truncated DDS DX10 header")
        dxgi, dimension, misc, array_size, alpha_mode = struct.unpack_from("<5I", header, 128)
        result.update(dxgi_format=dxgi, dxgi_name=DXGI_NAMES.get(dxgi, f"DXGI_{dxgi}"),
                      resource_dimension=dimension, misc_flags=misc, array_size=array_size,
                      declared_alpha_mode=alpha_mode & 7)
    return result


def files_under(root: Path):
    return sorted((p for p in root.rglob("*") if p.is_file()), key=lambda p: p.as_posix().casefold())


def base_entry(path: Path, root: Path) -> dict:
    return {"source_path": path.resolve().as_posix(), "relative_path": path.relative_to(root).as_posix(),
            "extension": path.suffix.lower(), "bytes": path.stat().st_size}


def apple_metadata(path: Path, root: Path) -> bool:
    return any(part == "__MACOSX" or part.startswith("._") for part in path.relative_to(root).parts)


def font_eligible(path: Path, root: Path, ttf_only: bool) -> tuple[bool, str | None]:
    if apple_metadata(path, root):
        return False, "Apple resource metadata"
    if "zenless-zone-zero" not in [part.casefold() for part in path.relative_to(root).parts]:
        return False, "outside Zenless-Zone-Zero"
    if path.suffix.lower() not in ({".ttf"} if ttf_only else {".ttf", ".otf"}):
        return False, "TTF-only selection" if path.suffix.lower() == ".otf" else "not a selected font format"
    return True, None


def playable_category(path: Path, root: Path) -> str:
    if apple_metadata(path, root):
        return "metadata_skipped"
    suffix = path.suffix.lower()
    # Split camel-case as well as separators so BodyIcon cannot bypass exclusion.
    words = re.sub(r"([a-z0-9])([A-Z])", r"\1 \2", path.relative_to(root).as_posix())
    tokens = set(re.findall(r"[a-z]+", words.lower()))
    if suffix in IMAGE_EXTENSIONS:
        model_words = {"body", "hair", "face", "eye", "eyes", "weapon", "albedo", "diffuse",
                       "normal", "normalmap", "lightmap", "materialmap", "mesh", "uv"}
        if tokens & model_words:
            return "model_texture_skipped"
        if tokens & {"portrait", "portraits", "icon", "icons", "avatar", "avatars"}:
            return "icon_candidate"
        return "unverified_texture_skipped"
    if suffix in {".txt", ".json", ".ini"}:
        return "model_metadata_not_opened"
    return "other_skipped"


def decode_worker(source: Path, thumbnail: Path, archive: Path | None) -> dict:
    Image.MAX_IMAGE_PIXELS = MAX_PIXELS
    warnings.simplefilter("error", Image.DecompressionBombWarning)
    if source.stat().st_size > MAX_IMAGE_BYTES:
        raise ValueError("image exceeds 64 MiB decoding limit")
    metadata = dds_header(source) if source.suffix.lower() == ".dds" else None
    decoder = "Pillow"
    source_arg = source
    if metadata:
        if metadata["depth"] > 1 or metadata["caps2"] & 0xFE00:
            raise ValueError("volume/cubemap DDS is not a single 2D preview")
        if metadata.get("array_size", 1) != 1 or metadata.get("resource_dimension", 3) != 3 or metadata.get("misc_flags", 0) & 4:
            raise ValueError("DDS array/cube/non-2D resource is not supported")
        if not 0 < metadata["width"] * metadata["height"] <= MAX_PIXELS:
            raise ValueError("DDS dimensions exceed preview limit")
        original_format = metadata.get("dxgi_format")
        if original_format in SRGB_ALIASES:
            # BCn sRGB and UNORM use identical blocks. Change only the in-memory
            # decoder tag; preserve the encoded sRGB sample values and alpha.
            data = bytearray(source.read_bytes())
            struct.pack_into("<I", data, 128, SRGB_ALIASES[original_format])
            source_arg = io.BytesIO(data)
            decoder = f"Pillow; in-memory DXGI {original_format}->{SRGB_ALIASES[original_format]} (sRGB samples unchanged)"
    with Image.open(source_arg) as image:
        if image.width * image.height > MAX_PIXELS:
            raise ValueError("image dimensions exceed preview limit")
        image.load()
        has_channel = "A" in image.getbands() or "transparency" in image.info
        rgba = image.convert("RGBA")
        alpha_min, alpha_max = rgba.getchannel("A").getextrema()
        result = {"width": image.width, "height": image.height, "mode": image.mode,
                  "alpha": {"status": "decoded", "has_channel": has_channel,
                            "min": alpha_min, "max": alpha_max, "has_transparency": alpha_min < 255},
                  "decoder": decoder, "failure_reason": None}
        png_info = PngImagePlugin.PngInfo()
        if metadata and metadata.get("dxgi_format") in {29, 72, 75, 78, 99}:
            png_info.add(b"sRGB", b"\x00")
        if archive:
            archive.parent.mkdir(parents=True, exist_ok=True)
            rgba.save(archive, format="PNG", pnginfo=png_info)
        rgba.thumbnail((THUMB_SIZE, THUMB_SIZE), Image.Resampling.LANCZOS)
        thumbnail.parent.mkdir(parents=True, exist_ok=True)
        rgba.save(thumbnail, format="PNG", pnginfo=png_info)
        result["thumbnail_size"] = list(rgba.size)
    return result


def convert(entry: dict, group: str, archive: Path | None = None) -> None:
    path = Path(entry["source_path"])
    entry.update(sha256=None, width=None, height=None, alpha={"status": "unknown"},
                 thumbnail=None, archive=None, failure_reason=None, status="failed")
    try:
        entry["sha256"] = sha256(path)
        if path.suffix.lower() == ".dds":
            entry["dds"] = dds_header(path)
            entry.update(width=entry["dds"]["width"], height=entry["dds"]["height"])
        identity = hashlib.sha256(entry["relative_path"].encode("utf-8")).hexdigest()[:16]
        thumb = PREVIEW / "thumbnails" / group / f"{identity}-{entry['sha256'][:16]}.png"
        command = [sys.executable, "-B", str(Path(__file__).resolve()), "--_decode", str(path), str(thumb)]
        if archive:
            command.append(str(archive))
        child = subprocess.run(command, capture_output=True, text=True, encoding="utf-8", timeout=DECODE_TIMEOUT)
        if child.returncode:
            raise RuntimeError((child.stderr.strip() or child.stdout.strip() or f"worker exit {child.returncode}")[:700])
        decoded = json.loads(child.stdout)
        if decoded.get("failure_reason"):
            raise RuntimeError(decoded["failure_reason"])
        entry.update(decoded, status="ok", thumbnail=thumb.relative_to(KIT).as_posix(),
                     thumbnail_sha256=sha256(thumb))
        if archive:
            entry.update(archive=archive.relative_to(KIT).as_posix(), archive_sha256=sha256(archive))
    except subprocess.TimeoutExpired:
        entry["failure_reason"] = f"decode timeout after {DECODE_TIMEOUT}s; worker killed; continued"
    except Exception as error:
        entry["failure_reason"] = f"{type(error).__name__}: {error}"


def copy_fonts(root: Path, ttf_only: bool) -> list[dict]:
    entries = []
    for path in files_under(root):
        entry = base_entry(path, root)
        selected, reason = font_eligible(path, root, ttf_only)
        entry.update(status="skipped", failure_reason=None, skip_reason=reason, destination=None)
        if selected:
            try:
                with path.open("rb") as stream:
                    signature = stream.read(4)
                if signature not in {b"\0\x01\0\0", b"OTTO", b"true"}:
                    raise ValueError("not an sfnt TTF/OTF font")
                entry["sha256"] = sha256(path)
                destination = KIT / "01_raw_sources/fonts/hoyo_glyphs" / path.relative_to(root)
                destination.parent.mkdir(parents=True, exist_ok=True)
                if destination.exists() and sha256(destination) != entry["sha256"]:
                    raise FileExistsError("destination has different content; not overwritten")
                if not destination.exists():
                    shutil.copy2(path, destination)
                if sha256(destination) != entry["sha256"]:
                    raise OSError("font copy hash mismatch")
                entry.update(status="copied", destination=destination.relative_to(KIT).as_posix())
            except Exception as error:
                entry.update(status="failed", failure_reason=f"{type(error).__name__}: {error}")
        entries.append(entry)
    return entries


def checker(size: tuple[int, int]) -> Image.Image:
    canvas = Image.new("RGB", size, "#b8b8b8")
    draw = ImageDraw.Draw(canvas)
    for y in range(0, size[1], 12):
        for x in range(0, size[0], 12):
            if (x // 12 + y // 12) % 2:
                draw.rectangle((x, y, x + 11, y + 11), fill="#e4e4e4")
    return canvas


def contact_sheets(candidates: list[dict]) -> list[str]:
    sheets = []
    for offset in range(0, len(candidates), 25):
        batch = candidates[offset:offset + 25]
        sheet = Image.new("RGB", (1000, ((len(batch) + 4) // 5) * 230), "#20242b")
        draw = ImageDraw.Draw(sheet)
        for i, entry in enumerate(batch):
            x, y = (i % 5) * 200, (i // 5) * 230
            board = checker((190, 178))
            if entry.get("thumbnail"):
                with Image.open(KIT / entry["thumbnail"]) as im:
                    im.thumbnail((186, 174))
                    board.paste(im, ((190 - im.width) // 2, (178 - im.height) // 2), im)
            sheet.paste(board, (x + 5, y + 4))
            parts = Path(entry["relative_path"]).parts
            label = f"#{entry['candidate_number']:03} {parts[1] if len(parts) > 1 else ''}"
            draw.text((x + 5, y + 185), label, fill="white")
            draw.text((x + 5, y + 201), Path(entry["relative_path"]).name[:26], fill="white")
            draw.text((x + 5, y + 215), f"{entry.get('width')}x{entry.get('height')} {entry['status']}", fill="#bfc9d4")
        target = PREVIEW / f"icon-candidates-{offset // 25 + 1:02}.jpg"
        sheet.save(target, quality=90)
        sheets.append(target.relative_to(KIT).as_posix())
    return sheets


STYLE = """
body{margin:0;padding:20px;background:#15181d;color:#e5e9ef;font:14px system-ui,sans-serif}
h1{font-size:24px}p{line-height:1.6}a{color:#bce68a}header{position:sticky;top:0;background:#15181df5;padding:10px 0;z-index:1}
input,select{background:#262b33;color:white;border:1px solid #606875;padding:9px;font:inherit}input{width:min(65vw,680px)}
#grid{display:grid;grid-template-columns:repeat(auto-fill,minmax(240px,1fr));gap:14px}.card{padding:12px;border:1px solid #414750;border-radius:6px}
.card[hidden]{display:none}.preview{height:200px;display:flex;align-items:center;justify-content:center;background-color:#ddd;background-image:conic-gradient(#aaa 25%,transparent 0 50%,#aaa 0 75%,transparent 0);background-size:24px 24px}
img{max-width:100%;max-height:100%;object-fit:contain}h2{font-size:14px;overflow-wrap:anywhere}code{font-size:11px;overflow-wrap:anywhere}.meta{font-size:12px;color:#bec7d4;overflow-wrap:anywhere}.failed{color:#ffb9ae}
"""
SEARCH_SCRIPT = """
'use strict';
const query = document.getElementById('query');
const group = document.getElementById('group');
const cards = [...document.querySelectorAll('.card')];
function filter() {
  const words = query.value.trim().toLowerCase().split(/\\s+/).filter(Boolean);
  let count = 0;
  for (const card of cards) {
    const match = (!group.value || card.dataset.group === group.value) && words.every(word => card.dataset.search.includes(word));
    card.hidden = !match;
    if (match) count++;
  }
  document.getElementById('count').textContent = `${count} / ${cards.length}`;
}
query.addEventListener('input', filter);
group.addEventListener('change', filter);
filter();
"""


def escape(value) -> str:
    return html.escape(str(value), quote=True)


def preview_url(relative: str) -> str:
    return quote((KIT / relative).relative_to(PREVIEW).as_posix(), safe="/")


def render_html(manifest: dict) -> str:
    # Source names are data in escaped text/attributes, never JS, CSS or URLs.
    cards = []
    groups = [("ui", item) for item in manifest["ui"]["files"]]
    groups += [("icons", item) for item in manifest["playable"]["files"] if item["category"] == "icon_candidate"]
    for group, entry in groups:
        description = " ".join(str(entry.get(key, "")) for key in ["relative_path", "sha256", "status", "avatar_status"])
        description += " " + str(entry.get("dds", {}).get("dxgi_name", ""))
        image = (f'<img loading="lazy" decoding="async" src="{escape(preview_url(entry["thumbnail"]))}" alt="{escape(entry["relative_path"])}">'
                 if entry.get("thumbnail") else '<span class="failed">No decoded preview</span>')
        alpha = entry.get("alpha", {})
        alpha_text = (f"alpha {alpha.get('min')}..{alpha.get('max')}; transparency={alpha.get('has_transparency')}"
                      if alpha.get("status") == "decoded" else "alpha unknown")
        review_note = (entry.get("review") or {}).get("note", "")
        cards.append(f'''<article class="card" data-group="{group}" data-search="{escape(description.lower())}">
<div class="preview">{image}</div><h2>{escape(entry['relative_path'])}</h2>
<p class="meta">{escape(entry.get('width'))} × {escape(entry.get('height'))} · {entry['bytes']:,} bytes<br>{escape(alpha_text)}<br>{escape(entry.get('avatar_status', entry['status']))}</p>
<p class="meta">{escape(review_note)}</p>
<p class="meta">Source (read-only): {escape(entry['source_path'])}</p><code>SHA-256 {escape(entry.get('sha256'))}</code>
<p class="failed">{escape(entry.get('failure_reason') or '')}</p></article>''')
    font_items = "".join(f"<li>{escape(item['destination'])} — SHA-256 <code>{escape(item['sha256'])}</code></li>"
                         for item in manifest["fonts"]["files"] if item["status"] == "copied")
    summary = manifest["summary"]
    source_notice = "".join(f"<p class='failed'>Source directory missing: {escape(manifest[name]['source_root'])}</p>"
                            for name in ["ui", "fonts", "playable"] if not manifest[name]["source_exists"])
    return f'''<!doctype html>
<html lang="zh-CN"><head><meta charset="utf-8">
<meta http-equiv="Content-Security-Policy" content="default-src 'none'; img-src 'self' file:; style-src 'self'; script-src 'self'; connect-src 'none'; object-src 'none'; base-uri 'none'; form-action 'none'">
<meta name="viewport" content="width=device-width, initial-scale=1"><title>本地素材索引 · UI / Icons</title><link rel="stylesheet" href="index.css"></head><body>
<h1>本地素材索引 · UI / Icons</h1>{source_notice}
<p>UI：{summary['ui_files']} 文件，{summary['ui_decoded']} 预览，{summary['ui_failed']} 失败。原件仅索引路径，未复制。<br>
模型包：{summary['playable_files']} 文件；仅转换 {summary['icon_candidates']} 个明确命名的 Icons/portrait/avatar 候选。已核对头像 {summary['verified_avatars']}；未核对的图标不能视为头像。<br>
PNG 保持比例、透明度和源朝向；背景为棋盘格。部分源贴图上下倒置，未自动翻转，请阅读逐图备注。此索引只能搜索原始文件名、角色目录、格式和 SHA，哈希文件名没有臆造语义标签。</p>
<details><summary>已归档 ZZZ 字体（{summary['fonts_copied']}）</summary><ul>{font_items}</ul></details>
<header><label for="query">搜索 </label><input id="query" type="search" placeholder="文件名 / Anby / BC7 / SHA-256" autocomplete="off">
<label for="group"> 范围 </label><select id="group"><option value="">全部</option><option value="ui">UI</option><option value="icons">Icons 候选</option></select> <output id="count"></output></header>
<main id="grid">{''.join(cards)}</main><script src="index.js" defer></script></body></html>'''


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    downloads = Path.home() / "Downloads"
    parser.add_argument("--ui-dir", type=Path, default=downloads / "KKS-Resources/ZZZ-UI/02-UI-Textures/ui_30033")
    parser.add_argument("--glyphs-dir", type=Path, default=downloads / "KKS-Resources/ZZZ-UI/04-Fonts/HoYo-Glyphs-20250529")
    parser.add_argument("--playable-dir", type=Path, default=downloads / "KKS-Resources/ZZZ-UI/03-Character-Assets/playable_3c69f")
    parser.add_argument("--include-otf", action="store_true", help="also copy official ZZZ OTF; default is TTF only")
    args = parser.parse_args()
    started = time.monotonic()
    PREVIEW.mkdir(parents=True, exist_ok=True)
    reviews_path = PREVIEW / "avatar-review.json"
    reviews = json.loads(reviews_path.read_text(encoding="utf-8")) if reviews_path.exists() else {}
    manifest = {"schema_version": 1, "generated_at": datetime.now(timezone.utc).isoformat(),
                "pillow_version": PILLOW_VERSION, "script_sha256": sha256(Path(__file__)),
                "policy": {"offline": True, "originals_read_only": True, "ui_originals_copied": 0,
                           "thumbnail_max_edge": THUMB_SIZE, "decode_timeout_seconds": DECODE_TIMEOUT,
                           "playable_non_candidates": "names and stat only; no content hashing or decoding",
                           "dds_color": "sRGB BC1/2/3 decoder tag alias only in memory; samples unchanged",
                           "font_selection": "ZZZ TTF and OTF" if args.include_otf else "ZZZ TTF only"}}
    ui = []
    for number, path in enumerate(files_under(args.ui_dir), 1):
        entry = base_entry(path, args.ui_dir)
        if path.suffix.lower() in IMAGE_EXTENSIONS and not apple_metadata(path, args.ui_dir):
            convert(entry, "ui")
        else:
            entry.update(status="skipped", sha256=sha256(path), width=None, height=None,
                         alpha={"status": "unknown"}, failure_reason="not a supported raster filename", thumbnail=None)
        ui.append(entry)
        if number % 40 == 0:
            print(f"UI: {number} files processed", flush=True)
    manifest["ui"] = {"source_root": args.ui_dir.resolve().as_posix(), "source_exists": args.ui_dir.is_dir(), "files": ui}
    fonts = copy_fonts(args.glyphs_dir, not args.include_otf)
    manifest["fonts"] = {"source_root": args.glyphs_dir.resolve().as_posix(), "source_exists": args.glyphs_dir.is_dir(), "files": fonts}
    playable, candidates = [], []
    for path in files_under(args.playable_dir):
        entry = base_entry(path, args.playable_dir)
        entry["category"] = playable_category(path, args.playable_dir)
        entry.update(content_read=False, sha256=None, sha256_reason="not read: non-candidate model file")
        if entry["category"] == "icon_candidate":
            entry.update(candidate_number=len(candidates) + 1, content_read=True, sha256_reason=None)
            review = reviews.get(entry["relative_path"], {})
            approved = False
            if review:
                approved = review.get("is_avatar") is True and bool(review.get("note")) and review.get("sha256") == sha256(path)
            archive = KIT / "01_raw_sources/avatars" / (entry["relative_path"] + ".png") if approved else None
            convert(entry, "icons", archive)
            review_matches = bool(review) and review.get("sha256") == entry["sha256"]
            entry["avatar_status"] = ("verified_avatar" if approved and entry["status"] == "ok" else
                                      "reviewed_not_avatar" if review_matches and review.get("is_avatar") is False else
                                      "unverified_icon_candidate")
            entry["review"] = review if review_matches else None
            candidates.append(entry)
            if len(candidates) % 25 == 0:
                print(f"Icons: {len(candidates)} candidates processed", flush=True)
        playable.append(entry)
    verified = sum(item["avatar_status"] == "verified_avatar" for item in candidates)
    manifest["playable"] = {"source_root": args.playable_dir.resolve().as_posix(), "source_exists": args.playable_dir.is_dir(),
                            "classification_counts": dict(Counter(item["category"] for item in playable)),
                            "avatar_status": "verified_subset_only" if verified else "no_verified_avatars",
                            "files": playable, "contact_sheets": contact_sheets(candidates)}
    manifest["summary"] = {
        "ui_files": len(ui), "ui_source_bytes": sum(item["bytes"] for item in ui),
        "ui_decoded": sum(item["status"] == "ok" for item in ui),
        "ui_failed": sum(item["status"] == "failed" for item in ui),
        "fonts_copied": sum(item["status"] == "copied" for item in fonts),
        "fonts_failed": sum(item["status"] == "failed" for item in fonts),
        "playable_files": len(playable), "playable_source_bytes": sum(item["bytes"] for item in playable),
        "icon_candidates": len(candidates), "icons_decoded": sum(item["status"] == "ok" for item in candidates),
        "icons_failed": sum(item["status"] == "failed" for item in candidates),
        "verified_avatars": verified, "elapsed_seconds": round(time.monotonic() - started, 2),
    }
    (PREVIEW / "index.css").write_text(STYLE, encoding="utf-8")
    (PREVIEW / "index.js").write_text(SEARCH_SCRIPT, encoding="utf-8")
    (PREVIEW / "index.html").write_text(render_html(manifest), encoding="utf-8")
    write_json(KIT / "manifest-local-assets.json", manifest)
    print(json.dumps(manifest["summary"], ensure_ascii=False, indent=2))
    print(f"Index: {PREVIEW / 'index.html'}")
    return 0


if __name__ == "__main__":
    if len(sys.argv) > 1 and sys.argv[1] == "--_decode":
        try:
            print(json.dumps(decode_worker(Path(sys.argv[2]), Path(sys.argv[3]), Path(sys.argv[4]) if len(sys.argv) > 4 else None)))
        except Exception as error:
            print(json.dumps({"failure_reason": f"{type(error).__name__}: {error}"}))
    else:
        raise SystemExit(main())
