#!/usr/bin/env python3
"""Replace one existing kit PNG, preserving size and backing up its original bytes."""

import argparse
from datetime import datetime, timezone
import hashlib
import io
import json
import os
from pathlib import Path
import sys
import tempfile

from PIL import Image, ImageOps


KIT_ROOT = Path(__file__).resolve().parent.parent


def sha256(data):
    return hashlib.sha256(data).hexdigest()


def is_link(path):
    return path.is_symlink() or (hasattr(path, "is_junction") and path.is_junction())


def component_target(kit_root, target):
    root = Path(kit_root).resolve(strict=True)
    components = root / "02_components_clean"
    if is_link(components) or not components.is_dir():
        raise ValueError("02_components_clean 必须是套件内的真实目录，不允许链接或 junction")
    requested = Path(target)
    if ".." in requested.parts:
        raise ValueError("--target: 不允许 .. 路径穿越；请使用组件目录内的精确相对路径")
    if requested.is_absolute():
        candidate = requested
    elif requested.parts and requested.parts[0] == "02_components_clean":
        candidate = root / requested
    else:
        candidate = components / requested
    resolved = candidate.resolve()
    if not resolved.is_relative_to(components):
        raise ValueError("--target: 拒绝外部路径，目标必须位于 KIT/02_components_clean 内部")
    for part in (candidate, *candidate.parents):
        if part == root:
            break
        if is_link(part):
            raise ValueError("--target: 不允许通过符号链接或 junction 替换组件")
    if resolved.suffix.lower() != ".png" or not resolved.is_file():
        raise ValueError("--target: 必须是已存在的 PNG；按精确路径定位，不按重复文件名搜索")
    return root, resolved


def decode_image(data, label, *, require_png=False):
    try:
        with Image.open(io.BytesIO(data)) as image:
            if require_png and image.format != "PNG":
                raise ValueError(f"{label}: 文件内容不是 PNG")
            image.load()
            metadata = {"format": image.format, "size": list(image.size), "mode": image.mode}
            decoded = image if require_png else ImageOps.exif_transpose(image)
            return decoded.convert("RGBA"), metadata
    except (OSError, ValueError, NotImplementedError, Image.DecompressionBombError) as exc:
        raise ValueError(f"{label}: Pillow 无法读取图片（DDS 仅支持本机 Pillow 能解码的格式）: {exc}") from exc


def write_new(path, content):
    with path.open("xb") as stream:
        stream.write(content)
        stream.flush()
        os.fsync(stream.fileno())


def replace_component(src, target, *, mode="contain", kit_root=KIT_ROOT):
    if mode not in ("contain", "cover"):
        raise ValueError("--mode: 仅支持 contain 或 cover")
    root, target_path = component_target(kit_root, target)
    source_path = Path(src).resolve(strict=True)
    if not source_path.is_file():
        raise ValueError("--src: 必须是 Pillow 可读取的本地图片文件")
    if source_path.samefile(target_path):
        raise ValueError("--src 与 --target 指向同一个文件，拒绝自我覆盖")
    original_bytes = target_path.read_bytes()
    source_bytes = source_path.read_bytes()
    original, original_info = decode_image(original_bytes, "目标", require_png=True)
    source, source_info = decode_image(source_bytes, "源图")
    if mode == "contain":
        fitted = ImageOps.contain(source, original.size, Image.Resampling.LANCZOS)
        replacement = Image.new("RGBA", original.size, (0, 0, 0, 0))
        xy = ((original.width - fitted.width) // 2, (original.height - fitted.height) // 2)
        replacement.paste(fitted, xy)  # No alpha mask: preserve semi-transparent pixels without squaring alpha.
    else:
        replacement = ImageOps.fit(source, original.size, Image.Resampling.LANCZOS, centering=(0.5, 0.5))
    encoded = io.BytesIO()
    replacement.save(encoded, format="PNG")
    replacement_bytes = encoded.getvalue()
    verified, replacement_info = decode_image(replacement_bytes, "新图", require_png=True)
    if verified.size != original.size or replacement_info["mode"] != "RGBA":
        raise ValueError("新图校验失败：必须是原尺寸的 RGBA PNG")
    if replacement_bytes == original_bytes:
        raise ValueError("目标已经与生成的新图相同，无需替换")

    backup_root = root / "_backup"
    if is_link(backup_root) or not backup_root.resolve().is_relative_to(root):
        raise ValueError("_backup 必须位于套件内，不允许符号链接或 junction")
    backup_root.mkdir(exist_ok=True)
    timestamp = datetime.now(timezone.utc)
    backup = Path(tempfile.mkdtemp(prefix=f"replace-component-{timestamp:%Y%m%dT%H%M%S}-", dir=backup_root))
    metadata = {
        "schemaVersion": 1,
        "createdAtUtc": timestamp.isoformat(),
        "operation": "replace_component",
        "mode": mode,
        "target": target_path.relative_to(root).as_posix(),
        "original": {"file": "original.png", "sha256": sha256(original_bytes), **original_info},
        "source": {"path": str(source_path), "sha256": sha256(source_bytes), **source_info},
        "replacement": {"file": "replacement.png", "sha256": sha256(replacement_bytes), **replacement_info},
        "receiptNote": "Prepared before atomic replacement. Compare target SHA-256 to replacement SHA-256 to confirm application.",
    }
    write_new(backup / "original.png", original_bytes)
    write_new(backup / "replacement.png", replacement_bytes)
    write_new(backup / "metadata.json", (json.dumps(metadata, ensure_ascii=False, indent=2) + "\n").encode("utf-8"))

    staged = None
    try:
        with tempfile.NamedTemporaryFile(dir=target_path.parent, prefix=".replace-component-", suffix=".tmp",
                                         delete=False) as stream:
            staged = Path(stream.name)
            stream.write(replacement_bytes)
            stream.flush()
            os.fsync(stream.fileno())
        if staged.read_bytes() != replacement_bytes:
            raise ValueError("暂存新图校验失败，原组件未替换")
        _, current_target = component_target(root, target)
        if current_target != target_path or current_target.read_bytes() != original_bytes:
            raise ValueError("目标在处理期间已改变，拒绝覆盖；备份已保留")
        os.replace(staged, target_path)
    finally:
        if staged is not None:
            try:
                staged.unlink(missing_ok=True)
            except OSError:
                pass
    return {"target": target_path, "backup": backup, "metadata": metadata}


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--src", required=True, help="本地 PNG / DDS / 其他 Pillow 可读图片")
    parser.add_argument("--target", required=True, help="02_components_clean 内已存在 PNG 的精确相对路径或绝对路径")
    parser.add_argument("--mode", choices=("contain", "cover"), default="contain",
                        help="contain 等比缩放并透明补边（默认）；cover 等比铺满并居中裁切")
    args = parser.parse_args(argv)
    try:
        result = replace_component(args.src, args.target, mode=args.mode)
    except (OSError, ValueError) as exc:
        parser.exit(2, f"错误: {exc}\n")
    print(f"已替换: {result['target']}\n备份和 SHA-256 元数据: {result['backup']}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
