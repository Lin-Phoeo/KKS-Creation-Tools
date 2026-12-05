#!/usr/bin/env python3
"""Offline tests: all writes use temporary directories; real fonts are read in place."""

import copy
import csv
import hashlib
import io
import json
import os
from pathlib import Path
import struct
import subprocess
import sys
import tempfile
import unittest
from unittest import mock

from PIL import Image

import replace_component as component
import script_to_config as script


class CsvTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory(prefix="zzz-local-csv-")
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name).resolve()
        self.csv_path = self.root / "中文台本.csv"
        self.output = self.root / "对白配置.json"
        self.example = script.read_json(script.KIT_ROOT / "03_configs" / script.DEFAULT_TEMPLATE)

    def csv(self, rows, columns=("speaker", "text", "startSec", "endSec", "textEn"), bom=True):
        with self.csv_path.open("w", encoding="utf-8-sig" if bom else "utf-8", newline="") as stream:
            writer = csv.writer(stream)
            writer.writerow(columns)
            writer.writerows(rows)
        return self.csv_path

    def one_line(self):
        return self.csv([["玲", "早上好，挽昼。", 0, 3, "Good morning."]])

    def template(self, config):
        path = self.root / "template.json"
        path.write_text(json.dumps(config, ensure_ascii=False), encoding="utf-8")
        return path

    def test_bom_chinese_quotes_multiline_zero_seconds_and_adjoining_lines(self):
        text = "早上好，挽昼。\n我们出发吧。"
        self.csv([["玲", text, 0, 3, 'Hello, "Wanzhou".'], ["挽昼", "好呀。", 3, 6, ""]])
        before = self.csv_path.read_bytes()
        config = script.build_config(self.csv_path, clock="09:00", day="星期三")
        script.write_config(config, self.output)
        self.assertTrue(before.startswith(b"\xef\xbb\xbf"))
        self.assertEqual(self.csv_path.read_bytes(), before)
        self.assertFalse(self.output.read_bytes().startswith(b"\xef\xbb\xbf"))
        decoded = json.loads(self.output.read_text(encoding="utf-8"))
        self.assertEqual(decoded["dialogueLines"][0], {
            "id": "line_01", "speaker": "玲", "text": text,
            "startSec": 0.0, "endSec": 3.0, "textEn": 'Hello, "Wanzhou".',
        })
        self.assertNotIn("textEn", decoded["dialogueLines"][1])
        self.assertEqual(decoded["dialogueLines"][1]["id"], "line_02")
        self.assertIn("早上好", self.output.read_text(encoding="utf-8"))
        for key in ("audio", "toggles", "quest", "choices", "dialogueAnimation", "ambientBubble"):
            self.assertEqual(decoded[key], self.example[key])

    def test_plain_utf8_optional_english_and_all_four_samples(self):
        self.csv([["玲", "早上好。", 0, 2]], columns=("speaker", "text", "startSec", "endSec"), bom=False)
        templates = sorted((script.KIT_ROOT / "03_configs").glob("sample*.json"))
        self.assertEqual(len(templates), 4)
        for template in templates:
            with self.subTest(template=template.name):
                original = template.read_bytes()
                config = script.build_config(self.csv_path, template=template)
                self.assertEqual(config["toggles"], json.loads(original)["toggles"])
                self.assertNotIn("textEn", config["dialogueLines"][0])
                self.assertEqual(template.read_bytes(), original)

    def test_v41_all_four_presets_preserve_muted_audio_sync_and_zero_starts(self):
        self.one_line()
        templates = sorted((script.KIT_ROOT / "03_configs").glob("sample*.json"))
        self.assertEqual(len(templates), 4)
        for preset in templates:
            original = preset.read_bytes()
            base = json.loads(original)
            self.assertTrue(base["meta"]["templateVersion"].startswith("4.1."))
            self.assertIn("bgmVolume", base["audio"])
            self.assertIn("bgmSyncEnabled", base["audio"])
            self.assertIn("avatarPath", base["ambientBubble"])
            for sync in (False, True):
                with self.subTest(preset=preset.name, sync=sync):
                    config = copy.deepcopy(base)
                    config["audio"].update(bgmVolume=0, bgmVolumeDb=-96,
                                           bgmSyncEnabled=sync, bgmStartSec=0)
                    config["ambientBubble"]["startSec"] = 0
                    config["ambientBubble"]["avatarPath"] = "../01_raw_sources/头像/玲.png" if sync else ""
                    config["quest"]["completeBanner"]["startSec"] = 0
                    config["choices"].update(startSec=0, switchSelectedAtSec=0)
                    template = self.template(config)
                    before = template.read_bytes()
                    generated = script.build_config(self.csv_path, template=template)
                    output = self.root / f"{preset.stem}-{sync}.json"
                    script.write_config(generated, output)
                    decoded = json.loads(output.read_text(encoding="utf-8"))
                    for key in ("audio", "ambientBubble", "quest", "choices", "toggles", "typography"):
                        self.assertEqual(decoded[key], config[key])
                    self.assertIs(decoded["audio"]["bgmSyncEnabled"], sync)
                    self.assertEqual(decoded["audio"]["bgmVolume"], 0)
                    self.assertEqual(decoded["audio"]["bgmVolumeDb"], -96)
                    self.assertEqual(decoded["dialogueLines"][0]["startSec"], 0)
                    self.assertEqual(decoded["meta"]["templateVersion"], base["meta"]["templateVersion"])
                    self.assertEqual(template.read_bytes(), before)
            self.assertEqual(preset.read_bytes(), original)

    def test_v41_audio_numeric_boundaries_are_preserved(self):
        self.one_line()
        for volume, decibels in ((0, -96), (0.0, -96.0), (1, 0), (1.0, 0.0), (0.35, -9.12)):
            with self.subTest(volume=volume, decibels=decibels):
                config = copy.deepcopy(self.example)
                config["audio"].update(bgmVolume=volume, bgmVolumeDb=decibels)
                generated = script.build_config(self.csv_path, template=self.template(config))
                self.assertEqual(generated["audio"], config["audio"])
                self.assertIs(type(generated["audio"]["bgmVolume"]), type(volume))
                self.assertIs(type(generated["audio"]["bgmVolumeDb"]), type(decibels))

    def test_v41_new_fields_reject_invalid_types_missing_and_unknown_keys(self):
        self.one_line()
        cases = (
            ("audio", "bgmVolume", "0"),
            ("audio", "bgmVolume", False),
            ("audio", "bgmVolumeDb", "-96"),
            ("audio", "bgmSyncEnabled", 0),
            ("audio", "bgmSyncEnabled", "false"),
            ("ambientBubble", "avatarPath", None),
            ("ambientBubble", "avatarPath", 0),
        )
        for section, key, value in cases:
            with self.subTest(section=section, key=key, value=value):
                config = copy.deepcopy(self.example)
                config[section][key] = value
                with self.assertRaisesRegex(ValueError, rf"{section}\.{key}: 类型错误"):
                    script.build_config(self.csv_path, template=self.template(config))
        for section, key in (("audio", "bgmVolume"), ("audio", "bgmSyncEnabled"),
                             ("ambientBubble", "avatarPath")):
            with self.subTest(missing=key):
                config = copy.deepcopy(self.example)
                del config[section][key]
                with self.assertRaisesRegex(ValueError, f"缺少字段: {key}"):
                    script.build_config(self.csv_path, template=self.template(config))
        config = copy.deepcopy(self.example)
        config["audio"]["bgmSyncEnable"] = False
        with self.assertRaisesRegex(ValueError, "未知字段: bgmSyncEnable"):
            script.build_config(self.csv_path, template=self.template(config))

    def test_v41_cli_preserves_muted_audio_false_sync_and_zero_start(self):
        self.one_line()
        config = copy.deepcopy(self.example)
        config["audio"].update(bgmVolume=0, bgmVolumeDb=-96, bgmSyncEnabled=False, bgmStartSec=0)
        config["ambientBubble"].update(startSec=0, avatarPath="../01_raw_sources/头像/玲.png")
        template = self.template(config)
        before = template.read_bytes()
        command = [sys.executable, "-B", str(Path(script.__file__)), "--csv", str(self.csv_path),
                   "--template", str(template), "--out", str(self.output)]
        result = subprocess.run(command, capture_output=True, text=True, encoding="utf-8",
                                env=dict(os.environ, PYTHONIOENCODING="utf-8"), timeout=30)
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertIn("已写入", result.stdout)
        decoded = json.loads(self.output.read_text(encoding="utf-8"))
        self.assertEqual(decoded["audio"], config["audio"])
        self.assertIs(decoded["audio"]["bgmSyncEnabled"], False)
        self.assertEqual(decoded["ambientBubble"], config["ambientBubble"])
        self.assertEqual(decoded["dialogueLines"][0]["startSec"], 0)
        self.assertEqual(template.read_bytes(), before)

    def test_shipped_example_csv(self):
        config = script.build_config(script.KIT_ROOT / "03_configs/dialogue-example.csv")
        self.assertEqual(config["dialogueLines"][0]["startSec"], 0)
        self.assertEqual(len(config["dialogueLines"]), 2)

    def test_header_and_row_errors(self):
        cases = (
            ("speaker,text,startSec,extra\n玲,好,0,1\n", "未知字段"),
            ("speaker,text,startSec\n玲,好,0\n", "缺少字段"),
            ("speaker,text,startSec,endSec,text\n玲,好,0,1,好\n", "重复表头"),
            ("speaker,text,startSec,endSec\n玲,好,0\n", "列数"),
            ("speaker,text,startSec,endSec\n玲,好,0,1,extra\n", "列数"),
            ('speaker,text,startSec,endSec\n玲,"未闭合,0,1\n', "CSV 格式错误"),
            ("speaker,text,startSec,endSec\n", "没有台词"),
            ("", "CSV 为空"),
        )
        for content, error in cases:
            with self.subTest(content=content):
                self.csv_path.write_text(content, encoding="utf-8-sig")
                with self.assertRaisesRegex(ValueError, error):
                    script.build_config(self.csv_path)

    def test_time_types_and_nonfinite_values(self):
        for value in ("true", "no", "", "1,2", "NaN", "Infinity", "-1", "1e999"):
            with self.subTest(value=value):
                self.csv([["玲", "你好。", value, 3, ""]])
                with self.assertRaisesRegex(ValueError, "startSec"):
                    script.build_config(self.csv_path)

    def test_zero_or_negative_duration_order_and_overlap_rejected(self):
        cases = (
            ([["玲", "你好。", 0, 0, ""]], "时长"),
            ([["玲", "你好。", 3, 2, ""]], "时长"),
            ([["玲", "你好。", 2, 4, ""], ["挽昼", "好。", 1, 2, ""]], "顺序"),
            ([["玲", "你好。", 0, 3, ""], ["挽昼", "好。", 2, 4, ""]], "重叠"),
            ([["玲", "你好。", 0, 3, ""], ["挽昼", "好。", 0, 4, ""]], "重叠"),
        )
        for rows, error in cases:
            with self.subTest(error=error, rows=rows):
                with self.assertRaisesRegex(ValueError, error):
                    script.build_config(self.csv(rows))

    def test_blank_fields_rejected(self):
        for row in (["", "你好。", 0, 3, ""], ["玲", "  ", 0, 3, ""], ["玲\n铃", "你好。", 0, 3, ""]):
            with self.subTest(row=row), self.assertRaises(ValueError):
                script.build_config(self.csv([row]))

    def test_long_chinese_and_short_but_many_lines_rejected(self):
        for text in ("这是一段需要拆句的很长的对白。" * 15, "好\n" * 7):
            with self.subTest(text=text):
                with self.assertRaisesRegex(ValueError, "换行.*拆句"):
                    script.build_config(self.csv([["玲", text, 0, 30, ""]]))

    def test_real_font_pixel_width_not_character_count(self):
        narrow = script.build_config(self.csv([["玲", "i" * 150, 0, 30, ""]]))
        self.assertEqual(len(narrow["dialogueLines"][0]["text"]), 150)
        with self.assertRaisesRegex(ValueError, "拆句"):
            script.build_config(self.csv([["玲", "W" * 150, 0, 30, ""]]))

    def test_explicit_light_font_and_missing_font_rejection(self):
        config = copy.deepcopy(self.example)
        config["typography"] = {"dialogueBodyWeight": "light"}
        generated = script.build_config(self.one_line(), template=self.template(config))
        self.assertEqual(generated["typography"]["dialogueBodyWeight"], "light")
        with mock.patch.object(script.ImageFont, "truetype", side_effect=OSError("missing font")):
            with self.assertRaisesRegex(ValueError, "真实字体"):
                script.build_config(self.csv_path)

    def test_template_types_unknown_fields_and_duplicates(self):
        mutations = (
            ("meta", "durationSec", "6", "类型错误"),
            ("meta", "durationSec", True, "类型错误"),
            ("meta", "durationSec", -1, "有限数字"),
            ("meta", "width", 640, "1280"),
            ("toggles", "showDialogueBox", 1, "类型错误"),
            ("timeLocation", "unknown", "value", "未知字段"),
        )
        for section, key, value, error in mutations:
            with self.subTest(section=section, key=key, value=value):
                config = copy.deepcopy(self.example)
                config[section][key] = value
                with self.assertRaisesRegex(ValueError, error):
                    script.build_config(self.one_line(), template=self.template(config))
        bad = self.root / "bad.json"
        bad.write_text('{"meta": {}, "meta": {}}', encoding="utf-8")
        with self.assertRaisesRegex(ValueError, "重复字段"):
            script.build_config(self.one_line(), template=bad)

    def test_duration_extension_and_time_day_options(self):
        config = script.build_config(self.csv([["玲", "你好。", 0, 12, ""]]), clock="00:00", day="SUN")
        self.assertEqual(config["meta"]["durationSec"], 12)
        self.assertEqual(config["timeLocation"]["period"], "midnight")
        self.assertEqual(config["timeLocation"]["dayOfWeekCn"], "星期日")
        config = script.build_config(self.one_line(), clock="13:05", day="1", period="evening", duration=9)
        self.assertEqual(config["timeLocation"]["periodLabel"], "夜晚")
        self.assertEqual(config["timeLocation"]["dayOfWeekEn"], "MON")
        self.assertEqual(config["meta"]["durationSec"], 9)
        for kwargs in ({"clock": "24:00"}, {"clock": "09:60"}, {"day": "0"}, {"period": "noon"},
                       {"duration": 0}, {"duration": 2}, {"duration": "NaN"}, {"duration": True}):
            with self.subTest(kwargs=kwargs), self.assertRaises(ValueError):
                script.build_config(self.csv_path, **kwargs)

    def test_output_refuses_overwrite_and_link_failure_leaves_no_partial(self):
        config = script.build_config(self.one_line())
        self.output.write_bytes(b"keep me")
        with self.assertRaisesRegex(ValueError, "拒绝覆盖"):
            script.write_config(config, self.output)
        self.assertEqual(self.output.read_bytes(), b"keep me")
        new_output = self.root / "new.json"
        with mock.patch.object(script.os, "link", side_effect=OSError("simulated publication failure")):
            with self.assertRaises(OSError):
                script.write_config(config, new_output)
        self.assertFalse(new_output.exists())
        self.assertEqual(list(self.root.glob(".dialogue-*")), [])

    def test_output_race_does_not_overwrite(self):
        config = script.build_config(self.one_line())

        def competing_writer(source, target):
            Path(target).write_bytes(b"other writer")
            raise FileExistsError("already exists")

        with mock.patch.object(script.os, "link", side_effect=competing_writer):
            with self.assertRaisesRegex(ValueError, "拒绝覆盖"):
                script.write_config(config, self.output)
        self.assertEqual(self.output.read_bytes(), b"other writer")
        self.assertEqual(list(self.root.glob(".dialogue-*")), [])

    def test_csv_cli_success_and_rejection_exit_status(self):
        self.one_line()
        command = [sys.executable, "-B", str(Path(script.__file__)), "--csv", str(self.csv_path),
                   "--out", str(self.output), "--time", "09:00", "--day", "星期三"]
        environment = dict(os.environ, PYTHONIOENCODING="utf-8")
        result = subprocess.run(command, capture_output=True, text=True, encoding="utf-8", env=environment, timeout=30)
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertTrue(self.output.exists())
        before = self.output.read_bytes()
        result = subprocess.run(command, capture_output=True, text=True, encoding="utf-8", env=environment, timeout=30)
        self.assertEqual(result.returncode, 2)
        self.assertIn("拒绝覆盖", result.stderr)
        self.assertEqual(self.output.read_bytes(), before)


class ComponentTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory(prefix="zzz-local-images-")
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name).resolve()
        self.kit = self.root / "kit"
        self.target = self.kit / "02_components_clean/dialogue/panel.png"
        self.target.parent.mkdir(parents=True)
        Image.new("RGBA", (100, 100), (20, 40, 60, 200)).save(self.target)
        self.original = self.target.read_bytes()
        self.source = self.root / "中文源图.png"
        Image.new("RGBA", (40, 20), (200, 100, 50, 128)).save(self.source)

    def replace(self, **kwargs):
        return component.replace_component(self.source, "dialogue/panel.png", kit_root=self.kit, **kwargs)

    def assert_unchanged(self):
        self.assertEqual(self.target.read_bytes(), self.original)
        self.assertEqual(list(self.target.parent.glob(".replace-component-*")), [])

    def test_contain_preserves_size_rgba_alpha_and_full_backup_metadata(self):
        source_before = self.source.read_bytes()
        result = self.replace()
        with Image.open(self.target) as image:
            self.assertEqual((image.size, image.mode, image.format), ((100, 100), "RGBA", "PNG"))
            self.assertEqual(image.getchannel("A").getbbox(), (0, 25, 100, 75))
            self.assertEqual(image.getpixel((50, 50))[3], 128)
            self.assertEqual(image.getpixel((50, 0))[3], 0)
        backup = result["backup"]
        self.assertTrue(backup.is_relative_to(self.kit / "_backup"))
        self.assertEqual((backup / "original.png").read_bytes(), self.original)
        self.assertEqual((backup / "replacement.png").read_bytes(), self.target.read_bytes())
        self.assertEqual(self.source.read_bytes(), source_before)
        metadata = json.loads((backup / "metadata.json").read_text(encoding="utf-8"))
        self.assertEqual(metadata["original"]["sha256"], hashlib.sha256(self.original).hexdigest())
        self.assertEqual(metadata["source"]["sha256"], hashlib.sha256(source_before).hexdigest())
        self.assertEqual(metadata["replacement"]["sha256"], hashlib.sha256(self.target.read_bytes()).hexdigest())
        self.assertEqual(metadata["target"], "02_components_clean/dialogue/panel.png")
        self.assertEqual(metadata["source"]["path"], str(self.source.resolve()))

    def test_cover_crops_center_without_padding(self):
        image = Image.new("RGBA", (40, 20), (255, 0, 0, 255))
        image.paste((0, 255, 0, 160), (10, 0, 30, 20))
        image.save(self.source)
        self.replace(mode="cover")
        with Image.open(self.target) as image:
            self.assertEqual(image.size, (100, 100))
            self.assertEqual(image.getpixel((50, 50)), (0, 255, 0, 160))
            self.assertEqual(image.getchannel("A").getbbox(), (0, 0, 100, 100))

    def test_source_transparency_and_rgb_conversion(self):
        Image.new("RGBA", (20, 40), (0, 0, 0, 0)).save(self.source)
        self.replace()
        with Image.open(self.target) as image:
            self.assertIsNone(image.getchannel("A").getbbox())
        Image.new("RGB", (100, 100), (25, 50, 75)).save(self.source)
        self.replace()
        with Image.open(self.target) as image:
            self.assertEqual(image.mode, "RGBA")
            self.assertEqual(image.getpixel((50, 50)), (25, 50, 75, 255))

    def test_replacements_get_unique_backups_and_unchanged_repeat_is_refused(self):
        first = self.replace()
        first_image = self.target.read_bytes()
        with self.assertRaisesRegex(ValueError, "无需替换"):
            self.replace()
        self.assertEqual(self.target.read_bytes(), first_image)
        Image.new("RGBA", (40, 20), (10, 20, 30, 100)).save(self.source)
        second = self.replace()
        self.assertNotEqual(first["backup"], second["backup"])
        self.assertEqual((second["backup"] / "original.png").read_bytes(), first_image)
        self.assertEqual((first["backup"] / "original.png").read_bytes(), self.original)

    def test_target_boundary_no_fuzzy_names_and_absolute_path_support(self):
        outside = self.root / "outside.png"
        outside.write_bytes(self.original)
        fake_png = self.target.parent / "fake.png"
        fake_png.write_bytes(b"not an image")
        jpeg = self.target.parent / "jpeg.png"
        Image.new("RGB", (10, 10)).save(jpeg, "JPEG")
        for target in (outside, "../outside.png", "panel.png", "dialogue/new.png", "dialogue/fake.png",
                       "dialogue/jpeg.png", "dialogue/panel.jpg"):
            with self.subTest(target=target), self.assertRaises(ValueError):
                component.replace_component(self.source, target, kit_root=self.kit)
            self.assert_unchanged()
        self.assertEqual(outside.read_bytes(), self.original)
        result = component.replace_component(self.source, self.target, kit_root=self.kit)
        self.assertEqual(result["target"], self.target.resolve())

    def test_duplicate_basenames_use_exact_path_only(self):
        other = self.kit / "02_components_clean/other/panel.png"
        other.parent.mkdir()
        other.write_bytes(self.original)
        self.replace()
        self.assertEqual(other.read_bytes(), self.original)
        self.assertNotEqual(self.target.read_bytes(), self.original)

    def test_invalid_source_and_self_source_leave_target_intact(self):
        for source in (self.target, self.root / "missing.dds", self.root):
            with self.subTest(source=source), self.assertRaises((ValueError, OSError)):
                component.replace_component(source, self.target, kit_root=self.kit)
            self.assert_unchanged()
        self.source.write_bytes(b"invalid DDS")
        with self.assertRaisesRegex(ValueError, "Pillow 无法读取"):
            self.replace()
        self.assert_unchanged()
        self.assertFalse((self.kit / "_backup").exists())

    def test_pillow_readable_dds_source(self):
        dds = self.root / "synthetic.dds"
        Image.new("RGBA", (16, 16), (100, 150, 200, 128)).save(dds, "DDS")
        result = component.replace_component(dds, self.target, kit_root=self.kit)
        self.assertEqual(result["metadata"]["source"]["format"], "DDS")
        with Image.open(self.target) as image:
            self.assertEqual(image.mode, "RGBA")
            self.assertEqual(image.size, (100, 100))
            self.assertEqual(image.getpixel((50, 50))[3], 128)

    def test_unsupported_dds_reports_clear_error_without_touching_target(self):
        dds = self.root / "unsupported.dds"
        Image.new("RGBA", (16, 16)).save(dds, "DDS")
        data = bytearray(dds.read_bytes())
        struct.pack_into("<I", data, 80, 4)  # DDPF_FOURCC instead of the generated uncompressed RGB header.
        data[84:88] = b"TEST"
        dds.write_bytes(data)
        with self.assertRaisesRegex(ValueError, "Pillow 无法读取.*DDS"):
            component.replace_component(dds, self.target, kit_root=self.kit)
        self.assert_unchanged()

    def test_png_target_exif_does_not_change_original_dimensions(self):
        image = Image.new("RGBA", (90, 60), (20, 40, 60, 200))
        exif = Image.Exif()
        exif[274] = 6
        image.save(self.target, exif=exif)
        self.replace()
        with Image.open(self.target) as replacement:
            self.assertEqual(replacement.size, (90, 60))

    def test_atomic_replace_failure_keeps_original_and_backup(self):
        with mock.patch.object(component.os, "replace", side_effect=OSError("simulated locked target")):
            with self.assertRaisesRegex(OSError, "locked"):
                self.replace()
        self.assert_unchanged()
        backups = list((self.kit / "_backup").iterdir())
        self.assertEqual(len(backups), 1)
        self.assertEqual((backups[0] / "original.png").read_bytes(), self.original)
        self.assertTrue((backups[0] / "metadata.json").exists())

    def test_metadata_write_failure_does_not_touch_target(self):
        real_write = component.write_new

        def fail_metadata(path, content):
            if path.name == "metadata.json":
                raise OSError("simulated full disk")
            real_write(path, content)

        with mock.patch.object(component, "write_new", side_effect=fail_metadata):
            with self.assertRaisesRegex(OSError, "full disk"):
                self.replace()
        self.assert_unchanged()

    def test_concurrent_target_change_is_not_overwritten(self):
        real_resolve = component.component_target
        different = io.BytesIO()
        Image.new("RGBA", (100, 100), (255, 0, 0, 255)).save(different, "PNG")
        calls = 0

        def change_target(root, target):
            nonlocal calls
            calls += 1
            if calls == 2:
                self.target.write_bytes(different.getvalue())
            return real_resolve(root, target)

        with mock.patch.object(component, "component_target", side_effect=change_target):
            with self.assertRaisesRegex(ValueError, "已改变"):
                self.replace()
        self.assertEqual(self.target.read_bytes(), different.getvalue())
        self.assertEqual(list(self.target.parent.glob(".replace-component-*")), [])

    def test_linked_target_and_backup_directory_are_rejected(self):
        # Model link detection without requiring Windows developer-mode symlink privileges.
        real_is_link = component.is_link
        for linked_path in (self.target, self.target.parent, self.kit / "_backup"):
            with self.subTest(path=linked_path):
                with mock.patch.object(component, "is_link", side_effect=lambda path: path == linked_path or real_is_link(path)):
                    with self.assertRaisesRegex(ValueError, "链接|junction"):
                        self.replace()
                self.assert_unchanged()

    def test_real_links_cannot_escape_target_or_backup_boundary(self):
        outside = self.root / "outside"
        outside.mkdir()
        external_png = outside / "panel.png"
        external_png.write_bytes(self.original)
        links = (
            (self.target.parent / "linked.png", external_png, False),
            (self.kit / "02_components_clean/linked", outside, True),
            (self.kit / "_backup", outside, True),
        )
        for link, destination, directory in links:
            try:
                link.symlink_to(destination, target_is_directory=directory)
            except OSError as exc:
                if exc.errno in (1, 13) or getattr(exc, "winerror", None) == 1314:
                    self.skipTest("系统不允许创建符号链接；保留单独的链接检测模拟测试")
                raise
        for target in (links[0][0], links[1][0] / "panel.png", self.target):
            with self.subTest(target=target), self.assertRaisesRegex(ValueError, "外部路径|链接|junction"):
                component.replace_component(self.source, target, kit_root=self.kit)
            self.assert_unchanged()
        self.assertEqual(external_png.read_bytes(), self.original)
        self.assertEqual(list(outside.iterdir()), [external_png])

    def test_cli_modes_and_error_exit_code(self):
        real_replace = component.replace_component
        with mock.patch.object(component, "replace_component", side_effect=lambda src, target, mode: real_replace(src, target, mode=mode, kit_root=self.kit)):
            with mock.patch("sys.stdout", new_callable=io.StringIO) as output:
                self.assertEqual(component.main(["--src", str(self.source), "--target", "02_components_clean/dialogue/panel.png"]), 0)
            self.assertIn("备份", output.getvalue())
            with mock.patch("sys.stderr", new_callable=io.StringIO) as error:
                with self.assertRaises(SystemExit) as exc:
                    component.main(["--src", str(self.source), "--target", str(self.root / "outside.png")])
            self.assertEqual(exc.exception.code, 2)
            self.assertIn("外部路径", error.getvalue())


if __name__ == "__main__":
    unittest.main(verbosity=2)
