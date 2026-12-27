$ErrorActionPreference='Stop'
$rel='BepInEx/plugins/ModBoneImplantorPanstFix.dll'
$src=Join-Path $PSScriptRoot "stage/$rel"
if((Get-FileHash -LiteralPath $src).Hash -ne '08b2ede4a3ed339938187e553e2d2f071a98b2e4d6ee3d884b3ebb49b9fb706b'){throw 'input'}
Add-Type -Path '__KKS_ROOT__/BepInEx/core/Mono.Cecil.dll'
$m=[Mono.Cecil.ModuleDefinition]::ReadModule($src)
$root=$m.GetTypes() | Where-Object Name -eq 'ModBoneImplantorPanstFix'
$reload=($root.NestedTypes | Where-Object Name -eq 'ReloadCharacterBodyPatch').Methods | Where-Object Name -eq 'TargetMethod'
$selector=$reload.Body.Instructions | Where-Object Operand -eq 'KK_Plugins.UncensorSelector+UncensorSelectorController, KK_UncensorSelector'
$resolve=($reload.Body.Instructions | Where-Object {$_.Operand.FullName -eq 'System.Type System.Type::GetType(System.String,System.Boolean)' } | Select-Object -First 1).Operand
if(!$selector -or !$resolve){throw 'selector'}
$selector.Operand='KK_Plugins.UncensorSelector+UncensorSelectorController, KKS_UncensorSelector'
foreach($method in @(($root.Methods | Where-Object Name -eq 'CleanupUncensorImplantedCache'),(($root.NestedTypes | Where-Object Name -eq 'TryImplantBonesPatch').Methods | Where-Object Name -eq 'TargetMethod'))){
    $name=$method.Body.Instructions | Where-Object {$_.OpCode.Name -eq 'ldstr' -and $_.Operand -like 'ModBoneImplantor.ModBoneImplantor*'}
    if(!$name -or $name.Next.Operand.Name -ne 'TypeByName'){throw 'lookup'}
    $name.Operand=$name.Operand+', ModBoneImplantor'
    $call=$name.Next
    $il=$method.Body.GetILProcessor()
    $il.InsertBefore($call,$il.Create([Mono.Cecil.Cil.OpCodes]::Ldc_I4_0))
    $call.Operand=$resolve
}
$dst=Join-Path $PSScriptRoot 'KKS.ModBoneGuard.local.dll'
$m.Write($dst)
$m.Dispose()
Get-FileHash -LiteralPath $dst | Format-List Hash
