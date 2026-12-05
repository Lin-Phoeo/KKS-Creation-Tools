"""把现有编辑器的组件和字体内嵌，生成无需后台服务的本地入口。"""
import base64
import hashlib
import json
from pathlib import Path
import re

KIT = Path(__file__).resolve().parents[1]


def data_uri(path, mime):
    return 'data:' + mime + ';base64,' + base64.b64encode(path.read_bytes()).decode('ascii')


def main():
    source = KIT / '04_templates/zzz_ui_studio_v4.html'
    html = source.read_text(encoding='utf-8-sig')
    font_paths = re.findall(r'url\("(\.\./01_raw_sources/fonts/[^\"]+)"\)', html)
    for relative in font_paths:
        file = (source.parent / relative).resolve()
        if not file.is_relative_to(KIT / '01_raw_sources/fonts'):
            raise ValueError('Font path escaped the kit')
        html = html.replace(f'url("{relative}")', f'url("{data_uri(file, "font/ttf")}")')
    assets = {p.relative_to(KIT / '02_components_clean').as_posix(): data_uri(p, 'image/png')
              for p in (KIT / '02_components_clean').rglob('*.png')}
    marker = 'const PERIOD_MAP ='
    if html.count(marker) != 1:
        raise ValueError('Editor entry point changed')
    html = html.replace(marker, 'const EMBEDDED_COMPONENTS = ' + json.dumps(assets) + ';\n' + marker, 1)
    original = 'im.src = "../02_components_clean/" + rel;'
    if html.count(original) != 1:
        raise ValueError('Asset loader changed')
    html = html.replace(original, 'if (!EMBEDDED_COMPONENTS[rel]) throw Error("缺少内嵌组件：" + rel);\n    im.src = EMBEDDED_COMPONENTS[rel];')
    html = html.replace('if (window.location.protocol === "file:") {', 'if (false) { // Bundled assets and fonts are same-document data URLs.')
    html = html.replace('ZZZ UI Template Studio v4.1', '绝区零界面模板 · 离线编辑器')
    html = html.replace('const p = (config.ambientBubble.avatarPath || "").trim();', '''const p = (config.ambientBubble.avatarPath || "").trim();
  if (location.protocol === "file:" && p && !p.startsWith("data:image/")) {
    setStatus("离线预览请用头像上传按钮；外部头像路径仍会保存在配置中供Python出片。", "warn");
    return;
  }''')
    output = source.with_name('zzz_ui_studio_offline.html')
    output.write_text(html, encoding='utf-8')
    receipt = {'source': source.name, 'sourceSha256': hashlib.sha256(source.read_bytes()).hexdigest(),
               'output': output.name, 'outputSha256': hashlib.sha256(output.read_bytes()).hexdigest(),
               'componentCount': len(assets), 'fontCount': len(font_paths),
               'note': 'Original source and component bytes retained. BGM remains a local audio file; uploaded previews use blob URLs.'}
    output.with_suffix('.json').write_text(json.dumps(receipt, ensure_ascii=False, indent=2), encoding='utf-8')
    print(json.dumps(receipt, ensure_ascii=False))


if __name__ == '__main__':
    main()
