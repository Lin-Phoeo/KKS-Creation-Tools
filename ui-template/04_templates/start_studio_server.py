#!/usr/bin/env python3
"""
ZZZ UI Studio Local Preview Server (127.0.0.1 loopback-only)
Solves Chrome file:/// canvas cross-origin tainting (SecurityError) without disabling browser security.
"""
import argparse
import functools
import http.server
import mimetypes
import socket
import sys
import webbrowser
from pathlib import Path

LOOPBACK_HOST = "127.0.0.1"


class NoCacheStaticHandler(http.server.SimpleHTTPRequestHandler):
    extensions_map = {
        **http.server.SimpleHTTPRequestHandler.extensions_map,
        ".ttf": "font/ttf",
        ".otf": "font/otf",
        ".woff": "font/woff",
        ".woff2": "font/woff2",
        ".png": "image/png",
        ".webp": "image/webp",
        ".jpg": "image/jpeg",
        ".jpeg": "image/jpeg",
        ".mp3": "audio/mpeg",
        ".wav": "audio/wav",
        ".mp4": "video/mp4",
        ".webm": "video/webm",
        ".json": "application/json; charset=utf-8",
        ".html": "text/html; charset=utf-8",
        ".css": "text/css; charset=utf-8",
        ".js": "application/javascript; charset=utf-8",
    }

    def end_headers(self):
        # Always serve fresh local assets when Codex replaces PNG components or edits JSON configs
        self.send_header("Cache-Control", "no-store, no-cache, must-revalidate")
        self.send_header("Pragma", "no-cache")
        self.send_header("X-Content-Type-Options", "nosniff")
        super().end_headers()

    def log_message(self, fmt, *args):
        sys.stdout.write(f"[127.0.0.1] {self.address_string()} - {fmt % args}\n")
        sys.stdout.flush()


class ReusableLoopbackTCPServer(http.server.ThreadingHTTPServer):
    allow_reuse_address = True
    daemon_threads = True


def find_free_port(preferred: int, attempts: int = 25) -> int:
    if preferred == 0:
        with socket.socket(socket.AF_INET, socket.SOCK_STREAM) as s:
            s.bind((LOOPBACK_HOST, 0))
            return int(s.getsockname()[1])
    for port in range(preferred, preferred + attempts):
        with socket.socket(socket.AF_INET, socket.SOCK_STREAM) as s:
            try:
                s.bind((LOOPBACK_HOST, port))
                return port
            except OSError:
                continue
    with socket.socket(socket.AF_INET, socket.SOCK_STREAM) as s:
        s.bind((LOOPBACK_HOST, 0))
        return int(s.getsockname()[1])


def create_server(kit_root: Path, preferred_port: int = 18765):
    port = find_free_port(preferred_port)
    handler = functools.partial(NoCacheStaticHandler, directory=str(kit_root.resolve()))
    httpd = ReusableLoopbackTCPServer((LOOPBACK_HOST, port), handler)
    return httpd, port


def main():
    ap = argparse.ArgumentParser(
        description="Start a 127.0.0.1-only static preview server for zzz_ui_studio_v4.html."
    )
    ap.add_argument("--port", type=int, default=18765, help="Preferred localhost port (default: 18765, 0 = auto)")
    ap.add_argument("--no-open", action="store_true", help="Do not automatically open the browser")
    ap.add_argument("--root", type=str, default="", help="Override kit root directory (default: parent of 04_templates)")
    args = ap.parse_args()

    mimetypes.init()
    kit_root = Path(args.root).resolve() if args.root else Path(__file__).resolve().parent.parent
    studio_file = kit_root / "04_templates" / "zzz_ui_studio_v4.html"
    if not studio_file.exists():
        print(f"[ERROR] Missing studio HTML: {studio_file}", file=sys.stderr)
        sys.exit(1)

    httpd, port = create_server(kit_root, args.port)
    url = f"http://{LOOPBACK_HOST}:{port}/04_templates/zzz_ui_studio_v4.html"
    print("=" * 68)
    print(f"ZZZ UI Studio 本地预览服务已启动（仅监听 {LOOPBACK_HOST}，不对外暴露）")
    print(f"根目录: {kit_root}")
    print(f"打开地址: {url}")
    print("按 Ctrl+C 停止服务。")
    print("=" * 68)
    sys.stdout.flush()

    if not args.no_open:
        webbrowser.open(url)

    try:
        httpd.serve_forever()
    except KeyboardInterrupt:
        print("\n[INFO] 正在关闭本地预览服务...")
    finally:
        httpd.server_close()


if __name__ == "__main__":
    main()
