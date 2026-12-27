$ErrorActionPreference='Stop'
Add-Type -Path (Join-Path $PSScriptRoot 'LoopBoundary.cs')
$traces=foreach($run in 'run-1','run-2'){
    $r=(Get-Content -LiteralPath (Join-Path $PSScriptRoot "$run/runtime-result.json") -Raw -Encoding UTF8 | ConvertFrom-Json).loopReceipt
    if($r.Status -ne 'failed' -or $r.Error -notlike '*gap exceeded*' -or !$r.Restored){throw 'Unrecognized recording'}
    $s=$r.Plan.StartFrame/$r.Plan.Fps
    $b=$r.Plan.BackFrame/$r.Plan.Fps
    $dur=$r.Plan.DurationFrames/$r.Plan.Fps
    $previous=$s
    $rewinds=0
    foreach($sample in $r.Samples){
        if([Wave4H.TimelineLoop.LoopBoundary]::IsRewind($previous,$sample.PlaybackSeconds,$sample.ScaledFrameGap,$s,$b,$dur)){$rewinds++}
        $previous=$sample.PlaybackSeconds
    }
    if($rewinds -ne 0 -or $previous -ge $b -or $r.MaxScaledFrameGap -le 0.1){throw 'Unexpected historical trace'}
    [ordered]@{run=$run;lastFrame=$r.Samples[-1].Frame;target=$r.Plan.BackFrame;maxGap=$r.MaxScaledFrameGap;recordedRewinds=$rewinds;verdict='incomplete_before_marker'}
}
$cases=@(
    @('late frame within trigger',1.36,0.5,0.19,'rewind'),
    @('normal rewind',1.48,0.5,0.03,'rewind'),
    @('missed marker',1.48,1.64,0.16,'reject'),
    @('unexpected jump',0.84,0.5,0.02,'reject'),
    @('wrong destination',1.48,0.71,0.04,'reject'),
    @('natural wrap',1.48,0.5,2.02,'reject'),
    @('stalled playback',0.92,0.92,0.18,'reject'),
    @('outside trigger window',1.48,0.5,0.17,'reject'))
$checked=foreach($row in $cases){
    try {$hit=[Wave4H.TimelineLoop.LoopBoundary]::IsRewind($row[1],$row[2],$row[3],0.5,1.5,3.0)
        $got=if($hit){'rewind'}else{'advance'}
    }catch{if($_.Exception.GetBaseException() -isnot [InvalidOperationException]){throw}
        $got='reject'}
    if($got -ne $row[4]){throw "Incorrect result for $($row[0])"}
    [ordered]@{case=$row[0];outcome=$got}
}
$report=[ordered]@{kind='offline_replay';studioAccepted=$false;traces=$traces;synthetic=$checked;sourceSha256=(Get-FileHash -LiteralPath (Join-Path $PSScriptRoot 'LoopBoundary.cs')).Hash.ToLowerInvariant()}
$report | ConvertTo-Json -Depth 5 | Set-Content -Encoding utf8 -LiteralPath (Join-Path $PSScriptRoot 'replay.json')
$traces | Format-Table
Write-Output "Synthetic checks passed $($checked.Count)"
