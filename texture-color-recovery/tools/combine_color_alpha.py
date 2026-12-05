"""Combine UV-aligned source RGB with an existing KKS alpha channel, without resampling."""
import argparse
import hashlib
import json
from pathlib import Path

import numpy as np
from PIL import Image


def sha(path):
    with path.open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()


def combine(rgb_path, alpha_path, output):
    rgb_path, alpha_path, output = (Path(x).resolve() for x in (rgb_path, alpha_path, output))
    receipt = Path(str(output) + '.json')
    if output in (rgb_path, alpha_path) or output.exists() or receipt.exists():
        raise FileExistsError('Choose a new PNG and receipt path')
    if output.suffix.lower() != '.png':
        raise ValueError('Output must be PNG')
    with Image.open(rgb_path) as color, Image.open(alpha_path) as cutout:
        if color.mode not in ('RGB', 'RGBA') or cutout.mode != 'RGBA':
            raise ValueError('Use 8-bit RGB/RGBA color and an 8-bit RGBA KKS texture containing alpha')
        if color.size != cutout.size:
            raise ValueError('Dimensions differ; validate UV layout before any resizing')
        result = np.asarray(color.convert('RGBA')).copy()
        alpha = np.asarray(cutout)[..., 3].copy()
        original_rgb = result[..., :3].copy()
        result[..., 3] = alpha
    output.parent.mkdir(parents=True, exist_ok=True)
    with output.open('xb') as stream:
        Image.fromarray(result).save(stream, format='PNG')
    with Image.open(output) as saved:
        actual = np.asarray(saved)
    assert np.array_equal(actual[..., :3], original_rgb)
    assert np.array_equal(actual[..., 3], alpha)
    report = {'sourceRgb': str(rgb_path), 'sourceAlpha': str(alpha_path), 'output': str(output),
              'sourceRgbSha256': sha(rgb_path), 'sourceAlphaSha256': sha(alpha_path),
              'outputSha256': sha(output), 'size': [actual.shape[1], actual.shape[0]],
              'rgbExact': True, 'alphaExact': True, 'nonopaquePixels': int(np.count_nonzero(alpha < 255)),
              'resampled': False, 'uvCompatibilityVerifiedByTool': False, 'studioApplied': False,
              'note': 'Equal dimensions do not prove UV equivalence. Color and alpha retain distinct provenance; body masks and material blend/cutoff need model-level validation.'}
    with receipt.open('x', encoding='utf-8') as stream:
        json.dump(report, stream, ensure_ascii=False, indent=2)
        stream.write('\n')
    return report


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--rgb', required=True)
    parser.add_argument('--alpha', required=True)
    parser.add_argument('--output', required=True)
    args = parser.parse_args()
    print(json.dumps(combine(args.rgb, args.alpha, args.output), ensure_ascii=False))
