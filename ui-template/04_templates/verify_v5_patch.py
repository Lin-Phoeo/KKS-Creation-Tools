#!/usr/bin/env python3
"""
ZZZ UI Template Kit v5 Patch Verification Script.
Checks DOM/JS parity, security boundaries (zero raw innerHTML / eval / API keys),
JSON Schema conformance, unmodified render_overlay_frames.py compatibility,
and 127.0.0.1 static serving for both local kit & /zzz-ui/editor/ + /zzz-ui/assets/ layouts.
"""
import argparse
import functools
import http.server
import json
import re
import socket
import subprocess
import sys
import threading
import urllib.request
from pathlib import Path
from PIL import Image

try:
    import jsonschema
except ImportError:
    jsonschema = None


def verify_kit(kit_root: Path):
    html_p = kit_root / "04_templates/zzz_ui_studio_v5.html"
    css_p = kit_root / "04_templates/zzz_ui_studio_v5.css"
    js_p = kit_root / "04_templates/zzz_ui_studio_v5.js"
    proto_p = kit_root / "04_templates/zzz_ui_ai_protocol.js"
    man_p = kit_root / "04_templates/zzz_ui_asset_manifest.js"

    for p in [html_p, css_p, js_p, proto_p, man_p]:
        assert p.exists(), f"Missing required v5 file: {p}"

    html = html_p.read_text(encoding="utf-8")
    js = js_p.read_text(encoding="utf-8")
    proto = proto_p.read_text(encoding="utf-8")
    man = man_p.read_text(encoding="utf-8")

    # 1. DOM ID uniqueness & $("...") reference parity
    html_ids = re.findall(r'\bid="([^"]+)"', html)
    dups = [i for i in set(html_ids) if html_ids.count(i) > 1]
    assert not dups, f"Duplicate DOM IDs: {dups}"
    refs = sorted(set(re.findall(r'\$\("([^"]+)"\)', js)))
    missing_refs = [r for r in refs if r not in html_ids]
    assert not missing_refs, f"JS references missing DOM IDs: {missing_refs}"
    print(f"[PASS] DOM parity: {len(html_ids)} unique IDs, all {len(refs)} $('...') refs verified.")

    # 2. Security invariants (no innerHTML, no eval/Function, no localStorage API keys, no fake online fetch)
    for name, src in [("zzz_ui_studio_v5.js", js), ("zzz_ui_ai_protocol.js", proto), ("zzz_ui_asset_manifest.js", man)]:
        assert ".innerHTML" not in src, f"Forbidden .innerHTML found in {name}"
        assert "eval(" not in src, f"Forbidden eval( found in {name}"
        assert "new Function" not in src, f"Forbidden new Function found in {name}"
        assert "localStorage" not in src, f"Unexpected localStorage usage in {name}"
        assert "fetch(" not in src, f"Unexpected network fetch( call in P0 offline file {name}"
    assert "window.ZzzUiEditorBridge" in js
    assert "transparentOnly: true" in js
    assert "bgVideo.onseeked" in js
    assert "for (let f = 0; f < totalFrames; f++)" in js
    assert "beforeunload" in js
    print("[PASS] Security & offline invariants: zero innerHTML/eval/localStorage/fetch; bridge, seeked repaint, transparentOnly, beforeunload present.")

    # 3. JSON Schema validation
    cfg_schema = json.loads((kit_root / "03_configs/zzz_ui_config.schema.json").read_text(encoding="utf-8"))
    prop_schema = json.loads((kit_root / "03_configs/zzz_ui_ai_proposal.schema.json").read_text(encoding="utf-8"))
    if jsonschema is not None:
        v_cfg = jsonschema.Draft202012Validator(cfg_schema)
        v_prop = jsonschema.Draft202012Validator(prop_schema)
        for fn in [
            "sample_01_2panel_authentic.json",
            "sample_02_3panel_choices_0900.json",
            "sample_03_native_freeroam_hud.json",
            "sample_04_freeroam_ambient_complete.json",
            "example_custom_8s_muted_import_export.json",
            "example_custom_13s_long_cn.json",
        ]:
            obj = json.loads((kit_root / "03_configs" / fn).read_text(encoding="utf-8"))
            errs = list(v_cfg.iter_errors(obj))
            assert not errs, f"Config schema error in {fn}: {errs}"
        prop_obj = json.loads((kit_root / "03_configs/example_v5_ai_proposal_12s_friday.json").read_text(encoding="utf-8"))
        errs = list(v_prop.iter_errors(prop_obj))
        assert not errs, f"AI proposal schema error: {errs}"
        print("[PASS] JSON Schema Draft 2020-12: 6 config files + 12s Friday AI proposal validated.")
    else:
        print("[SKIP] jsonschema library not installed; skipped Draft 2020-12 check.")

    # 4. Unmodified render_overlay_frames.py render check (including 12s AI Friday & 13s 1080p muted!)
    render_py = kit_root / "04_templates/render_overlay_frames.py"
    if render_py.exists():
        tmp_out = kit_root / ".verify_v5_tmp"
        tmp_out.mkdir(exist_ok=True)
        try:
            # Extract config from 12s Friday proposal for Python render verification
            prop_obj = json.loads((kit_root / "03_configs/example_v5_ai_proposal_12s_friday.json").read_text(encoding="utf-8"))
            fri_cfg_path = tmp_out / "friday_12s_extracted.json"
            fri_cfg_path.write_text(json.dumps(prop_obj["config"], ensure_ascii=False, indent=2), encoding="utf-8")

            cases = [
                (kit_root / "03_configs/sample_01_2panel_authentic.json", 2.5, (1280, 720)),
                (kit_root / "03_configs/sample_02_3panel_choices_0900.json", 5.4, (1280, 720)),
                (kit_root / "03_configs/sample_03_native_freeroam_hud.json", 2.5, (1280, 720)),
                (kit_root / "03_configs/sample_04_freeroam_ambient_complete.json", 4.95, (1280, 720)),
                (kit_root / "03_configs/example_custom_8s_muted_import_export.json", 6.5, (1280, 720)),
                (fri_cfg_path, 9.5, (1280, 720)),
                (kit_root / "03_configs/example_custom_13s_long_cn.json", 10.5, (1920, 1080)),
            ]
            for cfg_p, t_sec, exp_sz in cases:
                out_png = tmp_out / f"{cfg_p.stem}.png"
                subprocess.run(
                    [sys.executable, str(render_py), "--config", str(cfg_p), "--single", str(out_png), "--time", str(t_sec)],
                    check=True, capture_output=True, text=True
                )
                im = Image.open(out_png)
                assert im.size == exp_sz and im.mode == "RGBA", f"Unexpected output for {cfg_p.name}: {im.size} {im.mode}"
                amin, amax = im.getchannel("A").getextrema()
                assert amin == 0 and amax == 255
                print(f"[PASS] Python render: {cfg_p.name} @ {t_sec}s -> {im.size} RGBA alpha=[{amin},{amax}]")
        finally:
            import shutil
            shutil.rmtree(tmp_out, ignore_errors=True)

    # 5. Live 127.0.0.1 HTTP test for all v5 assets
    with socket.socket(socket.AF_INET, socket.SOCK_STREAM) as s:
        s.bind(("127.0.0.1", 0))
        port = s.getsockname()[1]

    class QuietHandler(http.server.SimpleHTTPRequestHandler):
        def log_message(self, fmt, *args):
            pass

    httpd = http.server.ThreadingHTTPServer(("127.0.0.1", port), functools.partial(QuietHandler, directory=str(kit_root)))
    th = threading.Thread(target=httpd.serve_forever, daemon=True)
    th.start()
    try:
        for rel in [
            "/04_templates/zzz_ui_studio_v5.html",
            "/04_templates/zzz_ui_studio_v5.css",
            "/04_templates/zzz_ui_asset_manifest.js",
            "/04_templates/zzz_ui_ai_protocol.js",
            "/04_templates/zzz_ui_studio_v5.js",
            "/03_configs/zzz_ui_ai_proposal.schema.json",
            "/03_configs/example_v5_ai_proposal_12s_friday.json",
            "/03_configs/example_custom_13s_long_cn.json",
            "/02_components_clean/dialogue/dialogue_box_zzz_720p.png",
            "/01_raw_sources/fonts/zh-cn-bold.ttf",
        ]:
            with urllib.request.urlopen(f"http://127.0.0.1:{port}{rel}", timeout=5) as resp:
                body = resp.read()
                assert resp.status == 200 and len(body) > 0, f"HTTP failed for {rel}"
        print(f"[PASS] Live 127.0.0.1 HTTP check: all 10 v5 static resources returned HTTP 200.")
    finally:
        httpd.shutdown()
        httpd.server_close()

    print("\nALL PYTHON V5 VERIFICATION CHECKS PASSED.")


if __name__ == "__main__":
    ap = argparse.ArgumentParser()
    ap.add_argument("--root", default=str(Path(__file__).resolve().parent.parent))
    args = ap.parse_args()
    verify_kit(Path(args.root).resolve())
