"""Reverse the supplied KK LUT on color-texture copies, preserving geometry and alpha."""
import argparse
import hashlib
import json
from pathlib import Path
import sys
import time

import numpy as np
from PIL import Image
from scipy.spatial import cKDTree

ROOT = Path(__file__).resolve().parents[1]
DEFAULT_LUT = ROOT / 'research/forward-lut.npy'
DATA_WORDS = ('normal', 'bump', 'mask', 'occlusion', 'roughness', 'metallic', 'gloss',
              'matcap', 'height', 'displace', '法线', '遮罩')


def digest(path):
    with Path(path).open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()


class Lut:
    def __init__(self, path=DEFAULT_LUT):
        self.path = Path(path).resolve()
        self.table = np.load(self.path, allow_pickle=False).astype(np.float32)
        n = self.table.shape[0]
        if self.table.shape != (n, n, n, 3) or n < 2 or not np.isfinite(self.table).all():
            raise ValueError('Expected a finite B,G,R,RGB 3D LUT')
        self.n = n
        self.tree = None

    def sample(self, rgb, jacobian=False):
        q = np.clip(np.asarray(rgb, dtype=np.float32), 0, 1) * np.float32(self.n - 1)
        i = np.minimum(q.astype(np.int32), self.n - 2)
        w = q - i
        r, g, b = i.T
        x, y, z = (w[:, k:k + 1].astype(np.float32) for k in range(3))
        a = self.table[b, g, r]; c = self.table[b, g, r + 1]
        d = self.table[b, g + 1, r]; e = self.table[b, g + 1, r + 1]
        f = self.table[b + 1, g, r]; h = self.table[b + 1, g, r + 1]
        j = self.table[b + 1, g + 1, r]; k = self.table[b + 1, g + 1, r + 1]
        # Keep the decompiled executable's interpolation order.
        xy0 = (a * (1 - x) + c * x) * (1 - y) + (d * (1 - x) + e * x) * y
        xy1 = (f * (1 - x) + h * x) * (1 - y) + (j * (1 - x) + k * x) * y
        value = xy0 * (1 - z) + xy1 * z
        if not jacobian:
            return value
        dx = ((c - a) * (1 - y) + (e - d) * y) * (1 - z) + ((h - f) * (1 - y) + (k - j) * y) * z
        dy = ((d - a) * (1 - x) + (e - c) * x) * (1 - z) + ((j - f) * (1 - x) + (k - h) * x) * z
        dz = xy1 - xy0
        return value, np.stack([dx, dy, dz], axis=2) * np.float32(self.n - 1)

    def forward8(self, rgb):
        return np.clip(np.floor(self.sample(np.asarray(rgb, dtype=np.float32) / 255) * 255 + .5), 0, 255).astype(np.uint8)

    def inverse(self, target, iterations=16):
        target = np.asarray(target, dtype=np.float32)
        if self.tree is None:
            self.tree = cKDTree(self.table.reshape(-1, 3))
        _, closest = self.tree.query(target, workers=2)
        n = self.n
        current = np.column_stack((closest % n, (closest // n) % n, closest // (n * n))).astype(np.float32) / (n - 1)
        best = current.copy()
        best_error = np.sum((self.sample(current) - target) ** 2, axis=1)
        identity = np.eye(3, dtype=np.float32)[None] * 1e-6
        for _ in range(iterations):
            sampled, jac = self.sample(current, jacobian=True)
            residual = sampled - target
            jt = np.swapaxes(jac, 1, 2)
            step = np.linalg.solve(jt @ jac + identity, (jt @ residual[..., None])).squeeze(-1)
            step = np.clip(step, -.12, .12)
            chosen = current.copy()
            chosen_error = np.sum(residual ** 2, axis=1)
            for rate in (1.0, .5, .25):
                candidate = np.clip(current - step * rate, 0, 1)
                error = np.sum((self.sample(candidate) - target) ** 2, axis=1)
                take = error < chosen_error
                chosen[take] = candidate[take]; chosen_error[take] = error[take]
            current = chosen
            take = chosen_error < best_error
            best[take] = chosen[take]; best_error[take] = chosen_error[take]
        return best

    def restore8(self, rgb):
        unique, inverse = np.unique(np.asarray(rgb, dtype=np.uint8).reshape(-1, 3), axis=0, return_inverse=True)
        restored = np.empty_like(unique)
        for start in range(0, len(unique), 32768):
            chunk = unique[start:start + 32768]
            continuous = self.inverse(chunk.astype(np.float32) / 255)
            nearest = np.clip(np.floor(continuous * 255 + .5), 0, 255).astype(np.uint8)
            # Prefer integer inputs whose rounded forward image actually matches.
            best = nearest.copy()
            error = np.sum((self.forward8(best).astype(np.float32) - chunk) ** 2, axis=1)
            for axis in range(3):
                for offset in (-1, 1):
                    candidate = nearest.astype(np.int16)
                    candidate[:, axis] = np.clip(candidate[:, axis] + offset, 0, 255)
                    candidate = candidate.astype(np.uint8)
                    other = np.sum((self.forward8(candidate).astype(np.float32) - chunk) ** 2, axis=1)
                    take = other < error
                    best[take] = candidate[take]; error[take] = other[take]
            restored[start:start + len(chunk)] = best
        return restored[inverse].reshape(np.asarray(rgb).shape)


def metrics(a, b, mask=None):
    delta = np.abs(a.astype(np.int16) - b.astype(np.int16))
    if mask is not None:
        delta = delta[mask]
    if not len(delta):
        return {'pixels': 0}
    delta = delta.reshape(-1, 3)
    return {'pixels': len(delta), 'meanAbsolute8bit': float(delta.mean()),
            'p95Absolute8bit': float(np.percentile(delta, 95)), 'maxAbsolute8bit': int(delta.max()),
            'exactRgbFraction': float(np.all(delta == 0, axis=1).mean())}


def process(args):
    src = Path(args.input).resolve(); dst = Path(args.output).resolve()
    receipt_path = Path(str(dst) + '.json')
    if src == dst or dst.exists() or receipt_path.exists():
        raise FileExistsError('Use a new output path; source textures are never overwritten')
    if dst.suffix.lower() != '.png':
        raise ValueError('Output must be lossless PNG')
    if args.mode == 'restore' and any(w in src.stem.lower() for w in DATA_WORDS):
        raise ValueError('This name indicates a data/matcap texture; color LUT recovery is not appropriate')
    with Image.open(src) as image:
        if image.mode not in ('RGB', 'RGBA'):
            raise ValueError('Only 8-bit RGB/RGBA color textures; do not silently convert masks or 16-bit data')
        original_mode = image.mode
        image.load()
        arr = np.asarray(image).copy()
    rgb = arr[..., :3]
    visible = arr[..., 3] > 0 if original_mode == 'RGBA' else np.ones(arr.shape[:2], dtype=bool)
    reference = None
    if args.reference:
        ref = Path(args.reference).resolve()
        with Image.open(ref) as image:
            if image.size != (arr.shape[1], arr.shape[0]):
                raise ValueError('Reference dimensions differ; spatial resampling would invalidate this comparison')
            reference = np.asarray(image.convert('RGB'))
    lut = Lut(args.lut)
    started = time.monotonic()
    output = arr.copy()
    if args.mode == 'forward':
        output[..., :3] = lut.forward8(rgb.reshape(-1, 3)).reshape(rgb.shape)
    else:
        # Fully transparent RGB has no observable color history; leave it untouched.
        output[visible, :3] = lut.restore8(rgb[visible])
    dst.parent.mkdir(parents=True, exist_ok=True)
    with dst.open('xb') as stream:
        Image.fromarray(output).save(stream, format='PNG')
    reread = np.asarray(Image.open(dst))
    assert np.array_equal(output, reread)
    receipt = {'input': str(src), 'output': str(dst), 'mode': args.mode,
               'sourceSha256': digest(src), 'outputSha256': digest(dst), 'lutSha256': digest(args.lut),
               'size': [arr.shape[1], arr.shape[0]], 'imageMode': original_mode,
               'alphaUnchanged': original_mode == 'RGB' or bool(np.array_equal(arr[..., 3], reread[..., 3])),
               'dimensionsUnchanged': arr.shape == reread.shape, 'seconds': time.monotonic() - started,
               'historyProven': False, 'exactOriginalRecoveryClaimed': False,
               'note': 'A fit to this LUT does not establish authoring history. 8-bit quantization and non-injective regions cannot be uniquely reversed. No UV/layout changes; no global gamma or shader changes.'}
    if args.mode == 'restore':
        projected = lut.forward8(output[..., :3].reshape(-1, 3)).reshape(rgb.shape)
        receipt['reforwardComparedWithInput'] = metrics(projected, rgb, visible)
    if reference is not None:
        receipt.update(reference=str(ref), referenceSha256=digest(ref),
                       inputVsReference=metrics(rgb, reference, visible),
                       outputVsReference=metrics(output[..., :3], reference, visible))
    with receipt_path.open('x', encoding='utf-8') as stream:
        stream.write(json.dumps(receipt, ensure_ascii=False, indent=2) + '\n')
    print(json.dumps(receipt, ensure_ascii=False), flush=True)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('mode', choices=('forward', 'restore'))
    parser.add_argument('--input', required=True)
    parser.add_argument('--output', required=True)
    parser.add_argument('--reference')
    parser.add_argument('--lut', default=str(DEFAULT_LUT))
    process(parser.parse_args())
