param([string]$GameRoot,[string]$Original,[string]$OutputFile)
$ErrorActionPreference='Stop'
Add-Type -Path (Join-Path $GameRoot 'BepInEx/core/Mono.Cecil.dll')
if((Get-FileHash -LiteralPath $Original).Hash -ne '1e5afe46438bf54aa5ddff0bfe2c21a03b48faa8c78718cc9cf8cb2d9bb4a418'){throw 'Unexpected Galatea release'}
$mod=[Mono.Cecil.ModuleDefinition]::ReadModule($Original)
try{
 $method=$mod.GetType('Galatea.TimelinePoseIntegration').Methods | Where-Object Name -eq RegisterModel
 $tail=$method.Body.Instructions | Where-Object Offset -eq 0xf5
 if($tail.Operand.Name -ne '_refreshModelsMethod' -or $tail.Previous.OpCode.Name -ne 'pop' -or $tail.Previous.Previous.Operand.Name -ne 'Invoke'){throw 'Unexpected registration'}
 # Registration stays intact. Let Timeline populate the panel when it is ready.
 $tail.OpCode=[Mono.Cecil.Cil.OpCodes]::Ret
 $tail.Operand=$null
 $mod.Write($OutputFile)
}finally{$mod.Dispose()}
