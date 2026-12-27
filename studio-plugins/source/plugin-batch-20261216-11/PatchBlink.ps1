param([Parameter(Mandatory=$true)][string]$GameRoot)
$ErrorActionPreference='Stop'
Add-Type -Path (Join-Path $GameRoot 'BepInEx/core/Mono.Cecil.dll')
$rel='BepInEx/plugins/KKS_Blink.dll'
$src=Join-Path $GameRoot $rel
if((Get-FileHash -LiteralPath $src).Hash -ne 'ce78c7d36fe51a828f1c8d5320f8ec9ccdb2405179a77f47b984ad7bd90435af'){throw 'Unexpected Blink source'}
$dst=Join-Path $PSScriptRoot "stage/$rel"
[void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($dst))
$module=[Mono.Cecil.ModuleDefinition]::ReadModule($src)
try{
 $type=$module.GetType('Blink.BlinkEffector')
 $method=$type.Methods | Where-Object Name -eq OnCalcBlink
 $duration=$type.Fields | Where-Object Name -eq _blinkTime
 $il=$method.Body.GetILProcessor()
 $ops=$method.Body.Instructions
 $start=$ops[0]
 $timeCheck=$ops[13]
 if($timeCheck.Offset -ne 0x21 -or $timeCheck.OpCode.Name -ne 'ldloc.1'){throw 'Unexpected sampling branch'}
 # Keep the native blink rate until the character has supplied a positive duration.
 $il.InsertBefore($start,$il.Create([Mono.Cecil.Cil.OpCodes]::Ldarg_0))
 $il.InsertBefore($start,$il.Create([Mono.Cecil.Cil.OpCodes]::Ldfld,$duration))
 $il.InsertBefore($start,$il.Create([Mono.Cecil.Cil.OpCodes]::Ldc_R4,[single]0))
 $il.InsertBefore($start,$il.Create([Mono.Cecil.Cil.OpCodes]::Bgt,$start))
 $il.InsertBefore($start,$il.Create([Mono.Cecil.Cil.OpCodes]::Ldarg_1))
 $il.InsertBefore($start,$il.Create([Mono.Cecil.Cil.OpCodes]::Ret))
 # A negative or unordered elapsed fraction cannot index the curve.
 $il.InsertBefore($timeCheck,$il.Create([Mono.Cecil.Cil.OpCodes]::Ldloc_1))
 $il.InsertBefore($timeCheck,$il.Create([Mono.Cecil.Cil.OpCodes]::Ldc_R4,[single]0))
 $il.InsertBefore($timeCheck,$il.Create([Mono.Cecil.Cil.OpCodes]::Bge,$timeCheck))
 $il.InsertBefore($timeCheck,$il.Create([Mono.Cecil.Cil.OpCodes]::Ldarg_1))
 $il.InsertBefore($timeCheck,$il.Create([Mono.Cecil.Cil.OpCodes]::Ret))
 $module.Write($dst)
}finally{$module.Dispose()}
