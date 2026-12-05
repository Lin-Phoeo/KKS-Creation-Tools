"""Render the supplied v4 template to PNG/ProRes, optionally composite existing footage and audio."""
import argparse
import base64
from copy import deepcopy
from fractions import Fraction
import hashlib
import json
import math
from pathlib import Path
import subprocess
import sys

from PIL import Image
from render_overlay_frames import ZZZOverlayRendererV4

KIT = Path(__file__).resolve().parents[1]


def command(args, log):
    result = subprocess.run(args, capture_output=True, text=True, encoding='utf-8', errors='replace', timeout=180)
    with log.open('a', encoding='utf-8') as stream:
        stream.write(json.dumps(args, ensure_ascii=False) + '\n' + result.stdout + result.stderr + '\n')
    if result.returncode:
        raise RuntimeError(f'{args[0]} failed ({result.returncode}): {result.stderr[-2000:]}')
    return result.stdout


def probe(path, log):
    return json.loads(command(['ffprobe', '-v', 'error', '-show_streams', '-show_format', '-of', 'json', str(path)], log))


def asset_path(value, config_path):
    path = Path(value)
    return path.resolve() if path.is_absolute() else (config_path.parent / path).resolve()


def validate(config):
    meta = config['meta']
    w, h, fps, duration = meta['width'], meta['height'], meta['fps'], meta['durationSec']
    if type(w) is not int or type(h) is not int or w < 64 or h < 64 or w % 2 or h % 2 or w * 9 != h * 16 or w > 3840:
        raise ValueError('Use even 16:9 output dimensions between 64px and 3840px wide')
    if isinstance(fps, bool) or not isinstance(fps, (float, int)) or not math.isfinite(fps) or not 1 <= fps <= 120:
        raise ValueError('fps must be 1..120')
    if isinstance(duration, bool) or not isinstance(duration, (float, int)) or not math.isfinite(duration) or not 0 < duration <= 600:
        raise ValueError('durationSec must be positive and no more than 600')
    animation = config.get('dialogueAnimation', {})
    for key in ('boxEnterSec', 'charsPerSec'):
        value = animation.get(key, .22 if key == 'boxEnterSec' else 26)
        if isinstance(value, bool) or not isinstance(value, (float, int)) or not math.isfinite(value) or value <= 0:
            raise ValueError(f'dialogueAnimation.{key} 必须是大于0的有限数字')
    previous = 0
    for line in config.get('dialogueLines', []):
        start, end = line['startSec'], line['endSec']
        if any(isinstance(v, bool) or not isinstance(v, (float, int)) or not math.isfinite(v) for v in (start, end)):
            raise ValueError('Dialogue timestamps must be finite numbers')
        if not previous <= start < end <= duration:
            raise ValueError('Dialogue must be ordered, non-overlapping and inside the output duration')
        if not isinstance(line['speaker'], str) or not isinstance(line['text'], str):
            raise ValueError('speaker/text must be strings')
        previous = end


def render(args):
    source = Path(args.config).resolve()
    config = json.loads(source.read_text(encoding='utf-8-sig'))
    out = Path(args.output).resolve()
    out.mkdir(parents=True, exist_ok=False)
    log = out / 'pipeline.log'
    receipt = {'status': 'running', 'sourceConfig': str(source), 'sourceSha256': hashlib.sha256(source.read_bytes()).hexdigest(),
               'mode': args.mode, 'style': 'Gemini v4 supplied design; no new visual redesign'}
    try:
        background = Path(args.base_video).resolve() if args.base_video else None
        if args.mode == 'FullPreview' and background is None:
            raise ValueError('FullPreview requires --base-video')
        base_info = probe(background, log) if background else None
        if base_info and not args.keep_config_timing:
            video = next(s for s in base_info['streams'] if s['codec_type'] == 'video')
            rate = Fraction(video.get('avg_frame_rate') or video['r_frame_rate'])
            duration = float(video.get('duration') or base_info['format']['duration'])
            config['meta'].update(width=int(video['width']), height=int(video['height']), fps=float(rate), durationSec=duration)
            # Keep authored event times; trim events at the shorter video's endpoint rather than stretch speech.
            config['dialogueLines'] = [{**line, 'endSec': min(line['endSec'], duration)}
                                       for line in config.get('dialogueLines', []) if line['startSec'] < duration]
            receipt['syncedToBaseVideo'] = True
        if config.get('ambientBubble', {}).get('avatarPath'):
            avatar = config['ambientBubble']['avatarPath']
            if avatar.startswith('data:image/'):
                header, encoded = avatar.split(',', 1)
                if ';base64' not in header or len(encoded) > 16 * 1024 * 1024:
                    raise ValueError('Use a base64 image avatar smaller than 12MiB')
                data = base64.b64decode(encoded, validate=True)
                avatar_file = out / 'avatar.png'
                import io
                with Image.open(io.BytesIO(data)) as im:
                    if im.width * im.height > 16_000_000: raise ValueError('Avatar image is too large')
                    im.convert('RGBA').save(avatar_file)
                config['ambientBubble']['avatarPath'] = str(avatar_file)
            else:
                config['ambientBubble']['avatarPath'] = str(asset_path(avatar, source))
        validate(config)
        meta = config['meta']; fps = Fraction(str(meta['fps'])).limit_denominator(1001000)
        count = round(meta['durationSec'] * float(fps)); duration = count / float(fps)
        if count < 1: raise ValueError('Duration is less than one frame')
        config['meta']['durationSec'] = duration
        (out / 'effective-config.json').write_text(json.dumps(config, ensure_ascii=False, indent=2), encoding='utf-8')
        frames = out / 'frames'; frames.mkdir()
        renderer = ZZZOverlayRendererV4(KIT)
        alpha_min, alpha_max = 255, 0
        for frame in range(count):
            image = renderer.render_overlay(config, frame / float(fps))
            if image.mode != 'RGBA' or image.size != (meta['width'], meta['height']): raise RuntimeError('Renderer output contract changed')
            lo, hi = image.getchannel('A').getextrema(); alpha_min = min(alpha_min, lo); alpha_max = max(alpha_max, hi)
            image.save(frames / f'overlay_{frame:04d}.png')
            if frame % 60 == 0: print(f'Rendered {frame+1}/{count}', flush=True)
        overlay = out / 'overlay_v4_prores4444.mov'
        sequence = str(frames / 'overlay_%04d.png')
        command(['ffmpeg', '-v', 'error', '-nostdin', '-n', '-framerate', str(fps), '-i', sequence,
                 '-c:v', 'prores_ks', '-profile:v', '4', '-pix_fmt', 'yuva444p10le', str(overlay)], log)
        overlay_info = probe(overlay, log); stream = overlay_info['streams'][0]
        if stream['codec_name'] != 'prores' or not stream['pix_fmt'].startswith('yuva') or int(stream['nb_frames']) != count:
            raise RuntimeError('Encoded overlay frame count/alpha mismatch')
        alpha_file = out / 'alpha-decoded.png'
        command(['ffmpeg', '-v', 'error', '-nostdin', '-n', '-i', str(overlay), '-vf', 'alphaextract', '-frames:v', '1', str(alpha_file)], log)
        with Image.open(alpha_file) as alpha: decoded_alpha = alpha.getextrema()
        if args.mode == 'FullPreview':
            preview = out / 'preview_v4.mp4'
            ff = ['ffmpeg', '-v', 'error', '-nostdin', '-n', '-i', str(background), '-i', str(overlay)]
            filters = [f'[0:v]scale={meta["width"]}:{meta["height"]}:force_original_aspect_ratio=decrease,pad={meta["width"]}:{meta["height"]}:(ow-iw)/2:(oh-ih)/2[base]',
                       '[base][1:v]overlay=shortest=1:format=auto[vout]']
            audio = config.get('audio', {})
            bgm = asset_path(audio['bgmFile'], source) if audio.get('bgmFile') and not args.no_bgm else None
            has_audio = any(s['codec_type'] == 'audio' for s in base_info['streams'])
            audio_map = None
            if bgm:
                if not bgm.is_file(): raise FileNotFoundError(bgm)
                info = probe(bgm, log); start = float(audio.get('bgmStartSec', 0)); db = float(audio.get('bgmVolumeDb', -10))
                volume = float(audio['bgmVolume']) if 'bgmVolume' in audio else 10 ** (db / 20)
                if not all(math.isfinite(v) for v in (start, db, volume)) or start < 0 or not -96 <= db <= 6 or not 0 <= volume <= 2:
                    raise ValueError('Invalid BGM offset/volume')
                if start + duration > float(info['format']['duration']) + .01: raise ValueError('Selected BGM segment is shorter than the video')
                ff += ['-i', str(bgm)]
                filters.append(f'[2:a]atrim=start={start}:duration={duration},asetpts=PTS-STARTPTS,volume={volume},afade=t=in:st=0:d={min(.4,duration/2)},afade=t=out:st={max(0,duration-.6)}:d={min(.6,duration)}[bgm]')
                if has_audio:
                    filters += [f'[0:a]atrim=duration={duration},asetpts=PTS-STARTPTS[voice]', '[voice][bgm]amix=inputs=2:duration=first:normalize=0,alimiter=limit=0.95[aout]']; audio_map = '[aout]'
                else: audio_map = '[bgm]'
                receipt['bgm'] = {'path': str(bgm), 'startSec': start, 'volumeDb': db, 'linearVolume': volume, 'existingBaseAudioPreserved': has_audio}
            elif has_audio:
                audio_map = '0:a:0'
            ff += ['-filter_complex', ';'.join(filters), '-map', '[vout]']
            if audio_map: ff += ['-map', audio_map, '-c:a', 'aac', '-b:a', '192k']
            ff += ['-t', str(duration), '-r', str(fps), '-c:v', 'libx264', '-crf', '18', '-pix_fmt', 'yuv420p', str(preview)]
            command(ff, log)
            receipt['preview'] = str(preview); receipt['previewProbe'] = probe(preview, log)
        receipt.update(status='completed', frames=count, fps=str(fps), duration=duration,
                       size=[meta['width'], meta['height']], pngAlphaRange=[alpha_min, alpha_max],
                       decodedMovieAlphaRange=decoded_alpha, overlay=str(overlay), overlayProbe=overlay_info,
                       fullPngDecodeVerified=False, resolveImportVerified=False)
        print(json.dumps({'output': str(out), 'frames': count, 'overlay': str(overlay), 'preview': receipt.get('preview')}, ensure_ascii=False))
    except Exception as error:
        receipt.update(status='failed', error=str(error))
        raise
    finally:
        (out / 'receipt.json').write_text(json.dumps(receipt, ensure_ascii=False, indent=2), encoding='utf-8')


if __name__ == '__main__':
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('--config', default=str(KIT / '03_configs/sample_01_2panel_authentic.json'))
    p.add_argument('--output', required=True)
    p.add_argument('--mode', choices=['OverlayOnly', 'FullPreview'], default='OverlayOnly')
    p.add_argument('--base-video')
    p.add_argument('--keep-config-timing', action='store_true')
    p.add_argument('--no-bgm', action='store_true')
    render(p.parse_args())
