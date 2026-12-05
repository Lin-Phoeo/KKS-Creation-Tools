"""Choose or drop PNG color textures; save new recovered copies with receipts."""
from argparse import Namespace
from datetime import datetime, timezone
import json
from pathlib import Path
import sys

from color_recovery import DEFAULT_LUT, ROOT, process


def main():
    paths = sys.argv[1:]
    if not paths:
        import tkinter as tk
        from tkinter import filedialog
        window = tk.Tk(); window.withdraw()
        paths = list(filedialog.askopenfilenames(title='选择颜色贴图（不要选择法线或遮罩）',
                                               filetypes=[('PNG color textures', '*.png')]))
        window.destroy()
    if not paths:
        print('未选择文件。')
        return 0
    stamp = datetime.now(timezone.utc).strftime('%Y%m%dT%H%M%S%fZ')
    out = ROOT / 'outputs' / stamp
    out.mkdir(parents=True, exist_ok=False)
    results = []
    for index, raw in enumerate(paths, 1):
        path = Path(raw).resolve()
        target = out / f'{index:03d}-{path.stem}_Recovered.png'
        try:
            process(Namespace(input=str(path), output=str(target), mode='restore',
                              reference=None, lut=str(DEFAULT_LUT)))
            results.append({'source': str(path), 'output': str(target), 'status': 'candidate_created'})
        except Exception as error:
            results.append({'source': str(path), 'status': 'failed', 'error': str(error)})
            print(f'未处理 {path.name}: {error}', file=sys.stderr)
    (out / 'batch.json').write_text(json.dumps({'results': results,
        'notice': '输出是本LUT反向候选，不证明源图经过该LUT或已恢复作者原件。'},
        ensure_ascii=False, indent=2) + '\n', encoding='utf-8')
    print(f'结果目录: {out}')
    return int(any(x['status'] == 'failed' for x in results))


if __name__ == '__main__':
    raise SystemExit(main())
