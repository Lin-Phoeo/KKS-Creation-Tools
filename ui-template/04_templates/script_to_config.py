#!/usr/bin/env python3
"""Convert a UTF-8 dialogue CSV to the kit's existing sample-config schema."""

import argparse
import copy
import csv
import json
import math
import os
from pathlib import Path
import re
import sys
import tempfile

from PIL import Image, ImageFont


KIT_ROOT = Path(__file__).resolve().parent.parent
DEFAULT_TEMPLATE = "sample_01_2panel_authentic.json"
REQUIRED_COLUMNS = {"speaker", "text", "startSec", "endSec"}
OPTIONAL_COLUMNS = {"textEn"}
NO_LINE_START = set("，。！？、；：）》”’…,.!?;:)]}")
DAYS = (
    ("星期一", "MON"), ("星期二", "TUE"), ("星期三", "WED"),
    ("星期四", "THU"), ("星期五", "FRI"), ("星期六", "SAT"), ("星期日", "SUN"),
)
PERIOD_LABELS = {"morning": "上午", "afternoon": "下午", "evening": "夜晚", "midnight": "凌晨"}


def number(value, field, *, positive=False):
    if isinstance(value, bool) or not isinstance(value, (str, int, float)):
        raise ValueError(f"{field}: 类型错误，必须是有限数字（秒）")
    try:
        result = float(value)
    except (ValueError, OverflowError):
        raise ValueError(f"{field}: 类型错误，必须是有限数字（秒），收到 {value!r}") from None
    if not math.isfinite(result) or result < 0 or (positive and result == 0):
        limit = "大于 0" if positive else "大于或等于 0"
        raise ValueError(f"{field}: 必须是{limit}的有限数字（秒），收到 {value!r}")
    return result


def unique_object(pairs):
    result = {}
    for key, value in pairs:
        if key in result:
            raise ValueError(f"JSON 重复字段: {key}")
        result[key] = value
    return result


def read_json(path):
    def invalid_constant(value):
        raise ValueError(f"JSON 不允许非有限数字: {value}")

    with Path(path).open(encoding="utf-8-sig") as stream:
        return json.load(stream, object_pairs_hook=unique_object, parse_constant=invalid_constant)


def validate_shape(value, example, field="config"):
    """Use the shipped sample as the contract, with the renderer's optional fields."""
    if isinstance(example, dict):
        if not isinstance(value, dict):
            raise ValueError(f"{field}: 类型错误，必须是 JSON 对象")
        optional = {}
        if field == "config":
            optional = {"typography": {"dialogueBodyWeight": "bold"}}
        elif field == "config.dialogueLines[]":
            optional = {"textEn": ""}
        elif field == "config.ambientBubble":
            optional = {"avatarPath": ""}
        allowed = example | optional
        unknown = value.keys() - allowed.keys()
        missing = example.keys() - value.keys()
        if unknown:
            raise ValueError(f"{field}: 未知字段: {', '.join(sorted(unknown))}")
        if missing:
            raise ValueError(f"{field}: 缺少字段: {', '.join(sorted(missing))}")
        for key, item in value.items():
            validate_shape(item, allowed[key], f"{field}.{key}")
    elif isinstance(example, list):
        if not isinstance(value, list):
            raise ValueError(f"{field}: 类型错误，必须是 JSON 数组")
        for item in value:
            if example:
                validate_shape(item, example[0], f"{field}[]")
    elif isinstance(example, float):
        if isinstance(value, bool) or not isinstance(value, (int, float)) or not math.isfinite(value):
            raise ValueError(f"{field}: 类型错误，必须是有限数字")
    elif type(value) is not type(example):
        raise ValueError(f"{field}: 类型错误，必须是 {type(example).__name__}")


def wrap_body(text, font, max_width=650):
    # Match v4's character wrapping and punctuation hanging; do not truncate text.
    lines, current = [], ""
    for char in text:
        if char == "\n":
            lines.append(current)
            current = ""
            continue
        left, _, right, _ = font.getbbox(current + char)
        if right - left > max_width and current:
            if char in NO_LINE_START:
                lines.append(current + char)
                current = ""
            else:
                lines.append(current)
                current = char
        else:
            current += char
    if current:
        lines.append(current)
    return lines


def body_metrics(kit_root, config):
    weight = config.get("typography", {}).get("dialogueBodyWeight", "bold")
    if weight not in ("bold", "light"):
        raise ValueError("typography.dialogueBodyWeight: 仅支持 bold 或 light")
    font_path = kit_root / "01_raw_sources" / "fonts" / f"zh-cn-{weight}.ttf"
    try:
        font = ImageFont.truetype(str(font_path), 21)
    except OSError as exc:
        raise ValueError(f"无法加载套件真实字体 {font_path}；请恢复字体后重试，禁止回退测量") from exc
    panel_path = kit_root / "02_components_clean/dialogue/dialogue_box_zzz_720p.png"
    with Image.open(panel_path) as panel:
        if panel.width != 760 or panel.height != 162:
            raise ValueError("对白面板尺寸不再是 760×162；请先对齐 renderer 的正文排版参数")
        return font, panel.height - 8


def check_body(text, font, bottom_limit, field):
    lines = wrap_body(text, font)
    start_y = 72 if len(lines) <= 1 else 58
    bottom = start_y
    for index, line in enumerate(lines):
        _, _, _, glyph_bottom = font.getbbox(line, anchor="la")
        bottom = max(bottom, start_y + index * 32 + glyph_bottom + 2)
    if bottom > bottom_limit:
        raise ValueError(
            f"{field}: 正文换行后为 {len(lines)} 行，底边 {bottom}px 超出 {bottom_limit}px；"
            "请拆句为多个 CSV 行并重新安排时间，不会截断台词"
        )


def read_dialogue(csv_path, font, bottom_limit):
    lines = []
    with Path(csv_path).open(encoding="utf-8-sig", newline="") as stream:
        reader = csv.DictReader(stream, strict=True)
        headers = reader.fieldnames
        if not headers:
            raise ValueError("CSV 为空，必须包含 speaker,text,startSec,endSec 表头")
        if len(headers) != len(set(headers)):
            raise ValueError("CSV 存在重复表头，请每个字段只保留一列")
        unknown = set(headers) - REQUIRED_COLUMNS - OPTIONAL_COLUMNS
        missing = REQUIRED_COLUMNS - set(headers)
        if unknown:
            raise ValueError(f"CSV 未知字段: {', '.join(sorted(unknown))}")
        if missing:
            raise ValueError(f"CSV 缺少字段: {', '.join(sorted(missing))}")
        try:
            for row in reader:
                label = f"CSV 第 {reader.line_num} 行"
                if None in row or any(value is None for value in row.values()):
                    raise ValueError(f"{label}: 列数与表头不一致；含英文逗号或换行的正文须加双引号")
                for key in ("speaker", "text"):
                    if not row[key].strip():
                        raise ValueError(f"{label}.{key}: 不允许空白内容")
                if any(char in row["speaker"] for char in "\r\n"):
                    raise ValueError(f"{label}.speaker: 姓名必须是单行文本")
                start = number(row["startSec"], f"{label}.startSec")
                end = number(row["endSec"], f"{label}.endSec")
                if end <= start:
                    raise ValueError(f"{label}: 时长必须大于 0，endSec 必须大于 startSec")
                if lines and start < lines[-1]["startSec"]:
                    raise ValueError(f"{label}: 时间顺序错误，请按 startSec 升序排列，不会自动排序")
                if lines and start < lines[-1]["endSec"]:
                    raise ValueError(f"{label}: 与上一句时间重叠，startSec 必须 >= {lines[-1]['endSec']:g}")
                text = row["text"].replace("\r\n", "\n").replace("\r", "\n")
                check_body(text, font, bottom_limit, f"{label}.text")
                line = {"id": f"line_{len(lines) + 1:02d}", "speaker": row["speaker"].strip(),
                        "text": text, "startSec": start, "endSec": end}
                if row.get("textEn", "").strip():
                    line["textEn"] = row["textEn"].replace("\r\n", "\n").replace("\r", "\n")
                lines.append(line)
        except csv.Error as exc:
            raise ValueError(f"CSV 第 {reader.line_num} 行: CSV 格式错误: {exc}") from exc
    if not lines:
        raise ValueError("CSV 没有台词行")
    return lines


def build_config(csv_path, *, kit_root=KIT_ROOT, template=None, duration=None,
                 clock=None, day=None, period=None):
    kit_root = Path(kit_root)
    example = read_json(kit_root / "03_configs" / DEFAULT_TEMPLATE)
    config = read_json(template) if template else copy.deepcopy(example)
    validate_shape(config, example)
    if (config["meta"]["width"], config["meta"]["height"]) != (1280, 720):
        raise ValueError("meta: 当前正文高度检查仅适用于套件的 1280×720 排版")
    number(config["meta"]["fps"], "meta.fps", positive=True)
    base_duration = number(config["meta"]["durationSec"], "meta.durationSec", positive=True)
    font, bottom = body_metrics(kit_root, config)
    config["dialogueLines"] = read_dialogue(csv_path, font, bottom)
    last_end = config["dialogueLines"][-1]["endSec"]
    total = max(base_duration, last_end) if duration is None else number(duration, "--duration", positive=True)
    if total < last_end:
        raise ValueError(f"--duration: 总时长 {total:g}s 小于最后一句 endSec={last_end:g}s")
    config["meta"]["durationSec"] = total
    tl = config["timeLocation"]
    if clock is not None:
        if not isinstance(clock, str) or not re.fullmatch(r"(?:[01]\d|2[0-3]):[0-5]\d", clock):
            raise ValueError("--time: 必须为 24 小时制 HH:MM，例如 09:00")
        tl.update(customClock=clock, timeMode="extended_clock")
        hour = int(clock[:2])
        if period is None:
            period = "midnight" if hour < 6 else "morning" if hour < 12 else "afternoon" if hour < 18 else "evening"
    if day is not None:
        normalized = str(day).upper().replace("星期天", "星期日")
        match = next((pair for index, pair in enumerate(DAYS, 1) if normalized in (*pair, str(index))), None)
        if match is None:
            raise ValueError("--day: 使用 1–7（周一至周日）、MON–SUN 或 星期一…星期日")
        tl["dayOfWeekCn"], tl["dayOfWeekEn"] = match
    if period is not None:
        if period not in PERIOD_LABELS:
            raise ValueError("--period: 使用 morning、afternoon、evening 或 midnight")
        tl.update(period=period, periodLabel=PERIOD_LABELS[period])
    return config


def write_config(config, output):
    output = Path(output)
    if output.suffix.lower() != ".json":
        raise ValueError("--out: 输出必须使用 .json 扩展名")
    if output.exists() or output.is_symlink():
        raise ValueError(f"拒绝覆盖已有输出: {output}")
    content = json.dumps(config, ensure_ascii=False, indent=2, allow_nan=False) + "\n"
    temp_path = None
    try:
        with tempfile.NamedTemporaryFile(mode="w", encoding="utf-8", newline="\n",
                                         dir=output.parent, prefix=".dialogue-", suffix=".tmp",
                                         delete=False) as stream:
            temp_path = Path(stream.name)
            stream.write(content)
            stream.flush()
            os.fsync(stream.fileno())
        # Same-directory hard-link publication is atomic and never overwrites a destination.
        os.link(temp_path, output)
    except FileExistsError as exc:
        raise ValueError(f"拒绝覆盖已有输出: {output}") from exc
    finally:
        if temp_path is not None:
            temp_path.unlink(missing_ok=True)


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--csv", "--input", dest="csv_path", required=True, help="UTF-8/BOM CSV 台本")
    parser.add_argument("--out", required=True, help="新 JSON 路径；父目录必须存在，拒绝覆盖")
    parser.add_argument("--template", help="基础 sample*.json；默认 sample_01，保留原有预设开关")
    parser.add_argument("--duration", help="总时长秒数；默认取原预设时长与最后一句结束时间的较大值")
    parser.add_argument("--time", dest="clock", help="24 小时制 HH:MM，同时设置时段和 extended_clock")
    parser.add_argument("--day", help="1–7 / MON–SUN / 星期一…星期日")
    parser.add_argument("--period", choices=PERIOD_LABELS, help="显式覆盖 --time 推导的时段")
    args = parser.parse_args(argv)
    try:
        config = build_config(args.csv_path, template=args.template, duration=args.duration,
                              clock=args.clock, day=args.day, period=args.period)
        write_config(config, args.out)
    except (OSError, ValueError, csv.Error) as exc:
        parser.exit(2, f"错误: {exc}\n")
    print(f"已写入 {args.out}：{len(config['dialogueLines'])} 句，{config['meta']['durationSec']:g} 秒")
    if not config["toggles"]["showDialogueBox"]:
        print("提示: 所选预设 showDialogueBox=false；台词已保存，预设不会显示底部对白框。")
    return 0


if __name__ == "__main__":
    sys.exit(main())
