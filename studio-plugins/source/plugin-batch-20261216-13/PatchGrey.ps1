param([Parameter(Mandatory=$true)][string]$GameRoot)
$ErrorActionPreference='Stop'
Add-Type -Path (Join-Path $GameRoot 'BepInEx/core/Mono.Cecil.dll')
$rel='BepInEx/plugins/KKSMeshExporter.dll'
$src=Join-Path $GameRoot $rel
if((Get-FileHash -LiteralPath $src).Hash -ne '0d983e64424b5baed8cf6d81adc6752876c9e77dd04b0645417958040d5247ad'){throw 'Unexpected Grey version'}
$dst=Join-Path $PSScriptRoot "stage/$rel"
[void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($dst))
$mod=[Mono.Cecil.ModuleDefinition]::ReadModule($src)
try{
 $method=($mod.Types | Where-Object Name -eq Grey).Methods | Where-Object Name -eq LoadConfigs
 $ops=$method.Body.Instructions
 if($ops[2].Operand.Name -ne 'get_Config' -or $ops[8].OpCode.Name -ne 'newobj' -or $ops[9].Operand.Name -ne '_config'){throw 'Config binding differs'}
 # Retain the BaseUnityPlugin.Config already on the stack, shared with ConfigurationManager.
 for($i=8;$i -ge 3;$i--){$ops.RemoveAt($i)}
 $mod.Write($dst)
}finally{$mod.Dispose()}
