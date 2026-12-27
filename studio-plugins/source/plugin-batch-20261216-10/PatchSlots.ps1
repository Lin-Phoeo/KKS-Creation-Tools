param([Parameter(Mandatory=$true)][string]$GameRoot)
$ErrorActionPreference='Stop'
Add-Type -Path (Join-Path $GameRoot 'BepInEx/core/Mono.Cecil.dll')
$rel='BepInEx/plugins/KKS_AmazingNewAccessoryLogic.dll'
$src=Join-Path $GameRoot $rel
if((Get-FileHash -LiteralPath $src).Hash -ne 'afe5df61473d2d79fad034ab856c58d5289d1b10045be4c0a2f5dedd3b68415d'){throw 'Unexpected source'}
$dst=Join-Path $PSScriptRoot "stage/$rel"
[void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($dst))
$module=[Mono.Cecil.ModuleDefinition]::ReadModule($src)
try{
 $method=($module.Types | Where-Object Name -eq AnalCharaController).Methods | Where-Object Name -eq setAccessoryState
 $code=$method.Body.Instructions
 if($code[8].OpCode.Name -ne 'cgt' -or $code[11].OpCode.Name -ne 'brfalse.s' -or $code[7].OpCode.Name -ne 'conv.i4'){throw 'Unexpected slot guard'}
 # Unsigned less-than excludes negative indexes and the array length.
 $code[8].OpCode=[Mono.Cecil.Cil.OpCodes]::Clt_Un
 $code[11].OpCode=[Mono.Cecil.Cil.OpCodes]::Brtrue_S
 $module.Write($dst)
}finally{$module.Dispose()}
