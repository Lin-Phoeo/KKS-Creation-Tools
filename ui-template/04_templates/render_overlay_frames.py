#!/usr/bin/env python3
"""
ZZZ UI Overlay Batch Renderer v4 (Official Inpin Hongmengti Bold & D40 Edition)
1280x720 / 30fps RGBA PNG Sequence Renderer for DaVinci Resolve & FFmpeg.
- Official Chinese Bold Font:  01_raw_sources/fonts/zh-cn-bold.ttf  (印品鸿蒙体, 7766 glyphs)
- Official Chinese Light Font: 01_raw_sources/fonts/zh-cn-light.ttf (印品鸿蒙体 D40, 7766 glyphs)
- Official EN/Num Impact Font: 01_raw_sources/fonts/Impact.2f7e286.TTF
- Supports custom avatar image replacement in Ambient Companion Bubble (ambientBubble.avatarPath)
"""
import argparse
import json
import math
import os
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont

PERIOD_LABELS = {"morning": "上午", "afternoon": "下午", "evening": "夜晚", "midnight": "凌晨"}
NO_LINE_START = set("，。！？、；：）》”’…,.!?;:)]}")

def find_font(candidates, size, index=0):
    for p in candidates:
        if p and os.path.exists(p):
            try:
                return ImageFont.truetype(p, size, index=index)
            except Exception:
                try:
                    return ImageFont.truetype(p, size)
                except Exception:
                    pass
    return ImageFont.load_default()

def load_fonts(kit_root: Path):
    fdir = kit_root / "01_raw_sources" / "fonts"
    cjk_bold = [
        str(fdir / "zh-cn-bold.ttf"),
        "/usr/share/fonts/opentype/noto/NotoSansCJK-Black.ttc",
        "C:/Windows/Fonts/msyhbd.ttc",
    ]
    cjk_light = [
        str(fdir / "zh-cn-light.ttf"),
        str(fdir / "zh-cn-bold.ttf"),
        "/usr/share/fonts/opentype/noto/NotoSansCJK-Bold.ttc",
        "C:/Windows/Fonts/msyh.ttc",
    ]
    impact = [
        str(fdir / "Impact.2f7e286.TTF"),
        "C:/Windows/Fonts/impact.ttf",
        str(fdir / "zh-cn-bold.ttf"),
    ]
    return {
        "cjk_bold": lambda sz: find_font(cjk_bold, sz, index=0),
        "cjk_light": lambda sz: find_font(cjk_light, sz, index=0),
        "impact": lambda sz: find_font(impact, sz, index=0),
    }

def ease_out_cubic(x: float) -> float:
    t = max(0.0, min(1.0, x))
    return 1.0 - (1.0 - t) ** 3

def paste_rgba(canvas: Image.Image, asset: Image.Image, xy, alpha=1.0):
    if alpha <= 0.001:
        return
    if alpha < 0.999:
        asset = asset.copy()
        asset.putalpha(asset.getchannel("A").point(lambda v: int(v * max(0.0, min(1.0, alpha)))))
    canvas.alpha_composite(asset, dest=(int(round(xy[0])), int(round(xy[1]))))

def draw_text_shadow(canvas: Image.Image, xy, text, font, fill, shadow=(0, 0, 0, 220), offset=(0, 2), anchor="la"):
    d = ImageDraw.Draw(canvas, "RGBA")
    d.text((xy[0] + offset[0], xy[1] + offset[1]), text, font=font, fill=shadow, anchor=anchor)
    d.text((xy[0] + offset[0] + 1, xy[1] + offset[1]), text, font=font, fill=(0, 0, 0, 140), anchor=anchor)
    d.text(xy, text, font=font, fill=fill, anchor=anchor)

def compute_visible_text(line: dict, anim: dict, t: float):
    elapsed = max(0.0, t - float(line["startSec"]))
    base_step = 1.0 / float(anim.get("charsPerSec", 26))
    pauses = anim.get("punctuationPauseSec", {})
    acc, count = 0.0, 0
    full = line["text"]
    for ch in full:
        acc += base_step
        if elapsed >= acc:
            count += 1
            if ch in pauses:
                acc += float(pauses[ch])
        else:
            break
    return full[:count], count >= len(full)

def wrap_text_kinsoku(draw: ImageDraw.ImageDraw, text: str, font, max_w: int):
    lines, cur = [], ""
    for ch in text:
        if ch == "\n":
            lines.append(cur)
            cur = ""
            continue
        bbox = draw.textbbox((0, 0), cur + ch, font=font)
        if (bbox[2] - bbox[0]) > max_w and cur:
            if ch in NO_LINE_START:
                cur += ch
                lines.append(cur)
                cur = ""
            else:
                lines.append(cur)
                cur = ch
        else:
            cur += ch
    if cur:
        lines.append(cur)
    return lines

def make_circular_avatar(img_path: Path, diameter=42) -> Image.Image:
    im = Image.open(img_path).convert("RGBA")
    side = min(im.width, im.height)
    left = (im.width - side) // 2
    top = (im.height - side) // 2
    im = im.crop((left, top, left + side, top + side)).resize((diameter, diameter), Image.Resampling.LANCZOS)
    mask = Image.new("L", (diameter, diameter), 0)
    ImageDraw.Draw(mask).ellipse([0, 0, diameter - 1, diameter - 1], fill=255)
    out = Image.new("RGBA", (diameter, diameter), (0, 0, 0, 0))
    out.paste(im, (0, 0), mask)
    return out

class ZZZOverlayRendererV4:
    def __init__(self, kit_root: Path):
        self.kit_root = kit_root
        self.comp_dir = kit_root / "02_components_clean"
        self.fonts = load_fonts(kit_root)
        self.cache = {}

    def asset(self, rel: str) -> Image.Image:
        if rel not in self.cache:
            self.cache[rel] = Image.open(self.comp_dir / rel).convert("RGBA")
        return self.cache[rel]

    def label_font(self, text, size):
        return self.fonts['cjk_bold' if any('\u3400' <= char <= '\u9fff' for char in text) else 'impact'](size)

    def render_overlay(self, cfg: dict, t: float) -> Image.Image:
        output_size = (int(cfg.get("meta", {}).get("width", 1280)), int(cfg.get("meta", {}).get("height", 720)))
        # The supplied slices and layout coordinates are authored at 720p.
        w, h = 1280, 720
        canvas = Image.new("RGBA", (w, h), (0, 0, 0, 0))
        toggles = cfg.get("toggles", {})
        typo = cfg.get("typography", {})
        body_key = "cjk_light" if typo.get("dialogueBodyWeight") == "light" else "cjk_bold"

        # 1. Split dividers
        sm = toggles.get("splitDividerMode", "none")
        if sm == "2panel":
            paste_rgba(canvas, self.asset("filmstrip_split/split_divider_2panel_720p.png"), (0, 0))
        elif sm == "3panel":
            paste_rgba(canvas, self.asset("filmstrip_split/split_divider_3panel_720p.png"), (0, 0))

        # 2. Filmstrip bars
        if toggles.get("showFilmstripBars", False):
            paste_rgba(canvas, self.asset("filmstrip_split/filmstrip_top_720p.png"), (0, 0))
            paste_rgba(canvas, self.asset("filmstrip_split/filmstrip_bottom_720p.png"), (0, h - 89))

        # 3. Native Top-Left Integrated ME/Esc + Time/Location Pill + Right-End Period Badge
        if toggles.get("showTopLeftHud", False):
            tl = cfg.get("timeLocation", {})
            lx, ly = 18, 14
            paste_rgba(canvas, self.asset("hud_top_left/hud_top_left_bar_bg.png"), (lx, ly))
            period = tl.get("period", "morning")
            p_icon = self.asset(f"hud_top_left/period_{period}.png").resize((46, 46), Image.Resampling.LANCZOS)
            paste_rgba(canvas, p_icon, (lx + 286, ly + 8))

            day_en = tl.get("dayOfWeekEn", "WED")
            day_cn = tl.get("dayOfWeekCn", "星期三")
            p_lbl = tl.get("periodLabel", PERIOD_LABELS.get(period, "上午"))
            mode = tl.get("timeMode", "vanilla_period")
            clock = tl.get("customClock", "09:00")

            draw_text_shadow(canvas, (lx + 72, ly + 22), day_en, self.label_font(day_en, 14), (176, 215, 0, 255), anchor="lm")
            draw_text_shadow(canvas, (lx + 110, ly + 21), f"{day_cn} · {p_lbl}", self.fonts["cjk_bold"](16), (245, 247, 250, 255), anchor="lm")
            if mode == "extended_clock":
                draw_text_shadow(canvas, (lx + 216, ly + 22), clock, self.fonts["impact"](16), (196, 236, 0, 255), anchor="lm")
            draw_text_shadow(canvas, (lx + 72, ly + 43), tl.get("locationName", "六分街 · Random Play"), self.fonts["cjk_light"](13), (196, 202, 214, 255), anchor="lm")

        # 4. Native Borderless Floating Quest Tracker
        if toggles.get("showQuestTracker", False):
            q = cfg.get("quest", {})
            qx, qy = 22, 86
            bullet_rel = "quest/quest_bullet_main.png" if q.get("type") == "main" else "quest/quest_bullet_commission.png"
            paste_rgba(canvas, self.asset(bullet_rel), (qx, qy))
            draw_text_shadow(canvas, (qx + 30, qy + 12), q.get("primaryLine", ""), self.fonts["cjk_bold"](16), (245, 247, 250, 255), anchor="lm")
            sec = q.get("secondaryLine", "")
            if sec:
                d = ImageDraw.Draw(canvas, "RGBA")
                d.ellipse([qx + 7, qy + 34, qx + 17, qy + 44], outline=(245, 247, 250, 230), width=2)
                draw_text_shadow(canvas, (qx + 30, qy + 39), sec, self.fonts["cjk_light"](14), (235, 239, 246, 245), anchor="lm")

        # 4B. Native In-World Waypoint
        if toggles.get("showWaypoint", False):
            q = cfg.get("quest", {})
            wx, wy = 240, 396
            paste_rgba(canvas, self.asset("quest/waypoint_target_icon.png"), (wx, wy))
            draw_text_shadow(canvas, (wx + 42, wy + 18), q.get("waypointDist", "12.4m"), self.fonts["impact"](15), (245, 247, 250, 255), anchor="lm")

        # 5. Native Top-Right F1~F4 / Tab Circular Icons
        if toggles.get("showTopRightFKeys", False):
            f_icons = [
                "hud_top_right_fkeys/btn_f1_event.png",
                "hud_top_right_fkeys/btn_f2_guide.png",
                "hud_top_right_fkeys/btn_f3_signal.png",
                "hud_top_right_fkeys/btn_f4_fund.png",
                "hud_top_right_fkeys/btn_tab_more.png",
            ]
            fx = w - 22 - len(f_icons) * 52 + 8
            for rel in f_icons:
                paste_rgba(canvas, self.asset(rel), (fx, 14))
                fx += 52

        # 5B. Native Top-Right Ambient / Companion Dialogue Bubble (supports custom avatarPath!)
        ab = cfg.get("ambientBubble", {})
        if toggles.get("showAmbientBubble", False) and ab:
            s, e = float(ab.get("startSec", 0.4)), float(ab.get("endSec", 5.8))
            if s <= t < e:
                en = ease_out_cubic((t - s) / 0.20)
                bx = int(round(w - 442 + (1.0 - en) * 24))
                bub = self.asset("hud_ambient_bubble/ambient_dialogue_bubble_bg.png").copy()
                av_path = ab.get("avatarPath")
                if av_path:
                    avatar = Path(av_path)
                    if not avatar.is_absolute():
                        avatar = self.kit_root / avatar
                    av = make_circular_avatar(avatar, 40)
                    bub.alpha_composite(av, dest=(368, 10))
                draw_text_shadow(bub, (24, 30), ab.get("text", ""), self.fonts["cjk_bold"](16), (245, 247, 250, 255), anchor="lm")
                paste_rgba(canvas, bub, (bx, 14), alpha=en)

        # 5C. Story Top-Right Pills
        ps = toggles.get("topRightPillStyle", "none")
        if ps != "none":
            ry = 66 if toggles.get("showFilmstripBars", False) else 18
            rx = w - 32
            auto_rel = "dialogue/pill_auto_on.png" if toggles.get("showAutoPlayActive", False) else "dialogue/pill_auto_off.png"
            pills = [auto_rel] if ps == "auto_only" else (
                ["dialogue/pill_menu_cn.png"] if ps == "menu_only" else (
                    ["dialogue/pill_menu_cn.png", auto_rel] if ps == "auto_and_menu" else
                    ["dialogue/pill_hide.png", "dialogue/pill_skip.png", "dialogue/pill_log.png", auto_rel]
                )
            )
            for rel in pills:
                im = self.asset(rel)
                rx -= im.width
                paste_rgba(canvas, im, (rx, ry))
                rx -= 10

        # 6. Native Bottom-Right 2-Row Circular Action Cluster
        if toggles.get("showBottomRightCircles", False):
            ux, uy = w - 24 - 2 * 56 + 8, h - 144
            for rel in ["hud_bottom_right_circles/btn_r_camera.png", "hud_bottom_right_circles/btn_m_map.png"]:
                paste_rgba(canvas, self.asset(rel), (ux, uy))
                ux += 56
            lx2, ly2 = w - 24 - 4 * 56 + 8, h - 76
            for rel in [
                "hud_bottom_right_circles/btn_e_interknot.png",
                "hud_bottom_right_circles/btn_i_storage.png",
                "hud_bottom_right_circles/btn_p_agents.png",
                "hud_bottom_right_circles/btn_q_messages.png",
            ]:
                paste_rgba(canvas, self.asset(rel), (lx2, ly2))
                lx2 += 56

        # 7. Quest Complete Banner
        qc = cfg.get("quest", {}).get("completeBanner", {})
        if toggles.get("showQuestComplete", False) and qc.get("enabled", True):
            s, e = float(qc.get("startSec", 4.4)), float(qc.get("endSec", 5.9))
            if s <= t < e:
                en = ease_out_cubic((t - s) / 0.24)
                ex = ease_out_cubic((e - t) / 0.24) if t > e - 0.24 else 1.0
                bx = int(round(420 - (1.0 - en) * 32))
                banner = self.asset("quest/quest_complete_zzz_bg.png").copy()
                label = qc.get("labelEn", "委托进度更新")
                draw_text_shadow(banner, (64, 20), label, self.label_font(label, 12), (176, 215, 0, 255), anchor="lm")
                draw_text_shadow(banner, (64, 42), qc.get("titleCn", "阶段目标已完成"), self.fonts["cjk_bold"](19), (245, 247, 250, 255), anchor="lm")
                paste_rgba(canvas, banner, (bx, 98), alpha=en * ex)

        if toggles.get("showInteractPrompt", False):
            paste_rgba(canvas, self.asset("quest/interact_pill_f.png"), (784, 412))

        # 8. Dialogue Choices
        ch = cfg.get("choices", {})
        if toggles.get("showChoices", False) and ch:
            cs, ce = float(ch.get("startSec", 3.3)), float(ch.get("endSec", 5.8))
            if cs <= t < ce:
                en = ease_out_cubic((t - cs) / 0.20)
                sel = int(ch.get("switchedSelectedIndex", 1)) if t >= float(ch.get("switchSelectedAtSec", 4.3)) else int(ch.get("initialSelectedIndex", 0))
                items = ch.get("items", [])
                base_x, base_y = 816, 398 - (len(items) - 2) * 56
                for idx, txt in enumerate(items):
                    is_sel = (idx == sel)
                    panel = self.asset("choices/choice_pill_selected.png" if is_sel else "choices/choice_pill_normal.png").copy()
                    if is_sel:
                        ImageDraw.Draw(panel, "RGBA").text((46, 23), txt, font=self.fonts["cjk_bold"](16), fill=(16, 17, 20, 255), anchor="lm")
                    else:
                        draw_text_shadow(panel, (46, 23), txt, self.fonts["cjk_light"](16), (245, 247, 250, 255), anchor="lm")
                    paste_rgba(canvas, panel, (base_x + (1.0 - en) * 26 - (12 if is_sel else 0), base_y + idx * 54), alpha=en)

        # 9. Authentic Bottom-Center ZZZ Dialogue Box (Official 印品鸿蒙体 + CJK Kinsoku!)
        if toggles.get("showDialogueBox", False):
            lines = cfg.get("dialogueLines", [])
            active = next((ln for ln in lines if float(ln["startSec"]) <= t < float(ln["endSec"])), None)
            if active:
                anim = cfg.get("dialogueAnimation", {})
                box_en = ease_out_cubic((t - float(lines[0]["startSec"])) / float(anim.get("boxEnterSec", 0.22)))
                bx, by = 260, int(round(520 + (1.0 - box_en) * 14))
                box_layer = Image.new("RGBA", (w, h), (0, 0, 0, 0))
                paste_rgba(box_layer, self.asset("dialogue/dialogue_box_zzz_720p.png"), (bx, by))
                draw_text_shadow(box_layer, (bx + 380, by + 16), active.get("speaker", ""), self.fonts["cjk_bold"](17), (245, 247, 250, 255), offset=(0, 1), anchor="mm")

                vis_text, done = compute_visible_text(active, anim, t)
                body_font = self.fonts[body_key](21)
                wrapped = wrap_text_kinsoku(ImageDraw.Draw(box_layer, "RGBA"), vis_text, body_font, 650)
                sy = by + (72 if len(wrapped) <= 1 else 58)
                for idx, wl in enumerate(wrapped):
                    draw_text_shadow(box_layer, (bx + 46, sy + idx * 32), wl, body_font, (245, 247, 250, 255), anchor="la")
                if done:
                    px = math.sin(t * math.pi * 2.0) * 2.5
                    chev = self.asset("dialogue/continue_chevron_pulse.png" if math.sin(t * math.pi * 2.0) > 0 else "dialogue/continue_chevron_normal.png")
                    paste_rgba(box_layer, chev, (bx + 716 + px, by + 128))
                paste_rgba(canvas, box_layer, (0, 0), alpha=box_en)

        return canvas if output_size == canvas.size else canvas.resize(output_size, Image.Resampling.LANCZOS)

def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--config", required=True)
    ap.add_argument("--out")
    ap.add_argument("--single")
    ap.add_argument("--time", type=float, default=2.2)
    ap.add_argument("--max-frames", type=int, default=0)
    args = ap.parse_args()
    kit_root = Path(__file__).resolve().parent.parent
    cfg = json.loads(Path(args.config).read_text(encoding="utf-8-sig"))
    renderer = ZZZOverlayRendererV4(kit_root)
    if args.single:
        img = renderer.render_overlay(cfg, args.time)
        if Path(args.single).exists():
            ap.error("Output image already exists; choose a new filename")
        Path(args.single).parent.mkdir(parents=True, exist_ok=True)
        img.save(args.single, "PNG")
        print(f"Saved RGBA frame: {args.single} ({img.size})")
        return
    out_dir = Path(args.out or (kit_root / "05_exports" / "frames"))
    if out_dir.exists() and any(out_dir.iterdir()):
        ap.error("Output folder is not empty; choose a new folder")
    out_dir.mkdir(parents=True, exist_ok=True)
    fps = float(cfg.get("meta", {}).get("fps", 30))
    if not math.isfinite(fps) or not 1 <= fps <= 120:
        ap.error("fps must be between 1 and 120")
    total = int(round(float(cfg.get("meta", {}).get("durationSec", 6.0)) * fps))
    if args.max_frames > 0:
        total = min(total, args.max_frames)
    for f in range(total):
        renderer.render_overlay(cfg, f / float(fps)).save(out_dir / f"overlay_{f:04d}.png", "PNG")
    print(f"Rendered {total} RGBA frames at {fps}fps -> {out_dir}")

if __name__ == "__main__":
    main()
