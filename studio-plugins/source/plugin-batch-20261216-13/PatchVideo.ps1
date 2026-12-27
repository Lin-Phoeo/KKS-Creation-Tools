param([Parameter(Mandatory=$true)][string]$GameRoot)
$ErrorActionPreference='Stop'
Add-Type -Path (Join-Path $GameRoot 'BepInEx/core/Mono.Cecil.dll')
$rel='BepInEx/plugins/KKS_VideoPlate.dll'
$src=Join-Path $GameRoot $rel
if((Get-FileHash -LiteralPath $src).Hash -ne '2c897b0e33a27c488261177a3fe6a0988a4c3d727dc08f3cd5629db457ea1ba7'){throw 'Unexpected VideoPlate version'}
$dst=Join-Path $PSScriptRoot "stage/$rel"
$mod=[Mono.Cecil.ModuleDefinition]::ReadModule($src)
try{
 $type=$mod.GetType('VideoPlate.VideoPlatePlayer')
 $update=$type.Methods | Where-Object Name -eq Update
 $seek=$type.Methods | Where-Object Name -eq trySetTime
 $canSeek=($seek.Body.Instructions | Where-Object {$_.Operand.Name -eq 'get_canSetTime'} | Select-Object -First 1).Operand
 $setTime=($seek.Body.Instructions | Where-Object {$_.Operand.Name -eq 'set_time'} | Select-Object -First 1).Operand
 $player=$type.Fields | Where-Object Name -eq player
 $first=$type.Fields | Where-Object Name -eq firstVisibleFrameTime
 $il=$update.Body.GetILProcessor()
 $end=$update.Body.Instructions | Where-Object Offset -eq 0x52
 $ret=$update.Body.Instructions | Select-Object -Last 1
 if(!$canSeek -or !$setTime -or $end.Previous.Operand.Name -ne 'firstVisibleFrameTime' -or $ret.OpCode.Name -ne 'ret'){throw 'Unexpected auto-pause path'}
 # Seekable media should open on frame zero even after a long render stall.
 $il.InsertBefore($end,$il.Create([Mono.Cecil.Cil.OpCodes]::Ldarg_0))
 $il.InsertBefore($end,$il.Create([Mono.Cecil.Cil.OpCodes]::Ldfld,$player))
 $il.InsertBefore($end,$il.Create([Mono.Cecil.Cil.OpCodes]::Callvirt,$canSeek))
 $il.InsertBefore($end,$il.Create([Mono.Cecil.Cil.OpCodes]::Brfalse,$ret))
 $il.InsertBefore($end,$il.Create([Mono.Cecil.Cil.OpCodes]::Ldarg_0))
 $il.InsertBefore($end,$il.Create([Mono.Cecil.Cil.OpCodes]::Ldc_R8,[double]0))
 $il.InsertBefore($end,$il.Create([Mono.Cecil.Cil.OpCodes]::Stfld,$first))
 $il.InsertBefore($end,$il.Create([Mono.Cecil.Cil.OpCodes]::Ldarg_0))
 $il.InsertBefore($end,$il.Create([Mono.Cecil.Cil.OpCodes]::Ldfld,$player))
 $il.InsertBefore($end,$il.Create([Mono.Cecil.Cil.OpCodes]::Ldc_R8,[double]0))
 $il.InsertBefore($end,$il.Create([Mono.Cecil.Cil.OpCodes]::Callvirt,$setTime))
 $mod.Write($dst)
}finally{$mod.Dispose()}
