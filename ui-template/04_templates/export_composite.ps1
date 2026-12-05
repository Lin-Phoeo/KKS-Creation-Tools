<#
.SYNOPSIS
  绝区零 v4 UI 透明叠加层 + 背景音乐（01_raw_sources\bgm\zzz_bgm.mp3）一键合成 / 转 ProRes 4444 脚本。
.EXAMPLE
  # 1. 批量渲染 6 秒 180 帧无损 RGBA 透明 PNG 序列
  py -X utf8 .\04_templates\render_overlay_frames.py --config .\03_configs\sample_01_2panel_authentic.json --out .\05_exports\frames

  # 2. 转为达芬奇 Resolve 原生带透明通道 ProRes 4444 (.mov)
  .\04_templates\export_composite.ps1 -Mode FramesToProRes -FramesDir .\05_exports\frames

  # 3. 直接把 UI 透明层 + 你上传的 BGM 一起合成到 1280x720 30fps 试拍底片
  .\04_templates\export_composite.ps1 -Mode CompositeFramesWithBgm -BaseVideo .\test_clip.mp4 -FramesDir .\05_exports\frames -BgmStartSec 18 -BgmVolume 0.35
#>
param(
  [ValidateSet("FramesToProRes", "WebmToProRes", "CompositeFrames", "CompositeFramesWithBgm")]
  [string]$Mode = "FramesToProRes",
  [string]$BaseVideo = ".\test_clip_1280x720_30fps_6s.mp4",
  [string]$FramesDir = ".\05_exports\frames",
  [string]$WebmFile = ".\05_exports\zzz_ui_v4_alpha.webm",
  [string]$BgmFile = ".\01_raw_sources\bgm\zzz_bgm.mp3",
  [double]$BgmStartSec = 18.0,
  [double]$BgmVolume = 0.35,
  [double]$DurationSec = 6.0,
  [string]$OutDir = ".\05_exports",
  [int]$Fps = 30
)

New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
$fadeOutStart = [math]::Max(0, $DurationSec - 0.6)

switch ($Mode) {
  "FramesToProRes" {
    $outMov = Join-Path $OutDir "zzz_ui_v4_overlay_prores4444.mov"
    ffmpeg -y -framerate $Fps -i (Join-Path $FramesDir "overlay_%04d.png") `
      -c:v prores_ks -profile:v 4444 -pix_fmt yuva444p10le -r $Fps $outMov
  }
  "WebmToProRes" {
    $outMov = Join-Path $OutDir "zzz_ui_v4_overlay_prores4444.mov"
    ffmpeg -y -vcodec libvpx-vp9 -i $WebmFile `
      -c:v prores_ks -profile:v 4444 -pix_fmt yuva444p10le -r $Fps $outMov
  }
  "CompositeFrames" {
    $outMp4 = Join-Path $OutDir "final_zzz_v4_1280x720.mp4"
    ffmpeg -y -i $BaseVideo -framerate $Fps -i (Join-Path $FramesDir "overlay_%04d.png") `
      -filter_complex "[0:v][1:v]overlay=0:0:shortest=1" `
      -c:v libx264 -crf 16 -pix_fmt yuv420p -r $Fps -c:a copy $outMp4
  }
  "CompositeFramesWithBgm" {
    $outMp4 = Join-Path $OutDir "final_zzz_v4_with_bgm_1280x720.mp4"
    $af = "[2:a]atrim=start=$($BgmStartSec):duration=$($DurationSec),asetpts=PTS-STARTPTS,volume=$($BgmVolume),afade=t=in:st=0:d=0.4,afade=t=out:st=$($fadeOutStart):d=0.6[bgm]"
    ffmpeg -y -i $BaseVideo -framerate $Fps -i (Join-Path $FramesDir "overlay_%04d.png") -i $BgmFile `
      -filter_complex "[0:v][1:v]overlay=0:0:shortest=1[vout];$af" `
      -map "[vout]" -map "[bgm]" -c:v libx264 -crf 16 -pix_fmt yuv420p -r $Fps -c:a aac -b:a 192k -shortest $outMp4
  }
}
