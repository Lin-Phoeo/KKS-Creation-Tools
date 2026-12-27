param([string]$Game = '__KKS_ROOT__')
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$rel = 'BepInEx/plugins/KKS_BlendShapeEditor.dll'
$expected = 'CF2C8A6B08C5148E2253DD8D6F32563F2320F70A7184B81AE3E80AC1372239DD'
$original = Join-Path $Game $rel
$backup = "$root/rollback/$rel"
$deploy = "$root/deploy/$rel"
if ((Get-FileHash -LiteralPath $original).Hash -ne $expected) { throw 'Unexpected ME5 input' }
foreach ($path in @($backup,$deploy)) {
    [void][IO.Directory]::CreateDirectory((Split-Path $path))
}
if (!(Test-Path -LiteralPath $backup)) { [IO.File]::Copy($original,$backup) }
if ((Get-FileHash -LiteralPath $backup).Hash -ne $expected) { throw 'Rollback mismatch' }
Add-Type -Path "$Game/BepInEx/core/Mono.Cecil.dll"
function Get-MethodIL($module) {
    $map = @{}
    foreach ($type in $module.GetTypes()) {
        foreach ($fn in $type.Methods) {
            $map.Add($fn.FullName,($fn.Body.Instructions -join "`n"))
        }
    }
    return $map
}
$m = [Mono.Cecil.ModuleDefinition]::ReadModule($backup)
$before = Get-MethodIL $m
$helper = $m.GetType('BlendShapeEditor.InputHelper')
$target = $helper.NestedTypes.Methods | Where-Object Name -eq '<SetCameraEnabled>b__0'
$find = $helper.Methods | Where-Object Name -eq 'FindCameraControls'
$alive = ($find.Body.Instructions | Where-Object { $_.Operand.FullName -eq 'System.Boolean UnityEngine.Object::op_Implicit(UnityEngine.Object)' } | Select-Object -First 1).Operand
$ins = $target.Body.Instructions
if (!$alive -or ($ins.OpCode.Name -join ' ') -ne 'ldarg.1 ldarg.0 ldfld callvirt nop ret' -or
    $ins[3].Operand.FullName -ne 'System.Void UnityEngine.Behaviour::set_enabled(System.Boolean)') { throw 'Unexpected setter' }
$il = $target.Body.GetILProcessor()
$op = [Mono.Cecil.Cil.OpCodes]
$first = $ins[0]
$il.InsertBefore($first,$il.Create($op::Ldarg_1))
$il.InsertBefore($first,$il.Create($op::Call,$alive))
$il.InsertBefore($first,$il.Create($op::Brfalse_S,$ins[$ins.Count-1]))
$stream = [IO.MemoryStream]::new()
$m.Write($stream)
$stream.Position = 0
$check = [Mono.Cecil.ModuleDefinition]::ReadModule($stream)
$after = Get-MethodIL $check
$changed = @($before.Keys | Where-Object { $before[$_] -cne $after[$_] })
if ($before.Count -ne $after.Count -or $changed.Count -ne 1 -or $changed[0] -ne $target.FullName) {
    $changed | Select-Object -First 5
    throw "Unexpected IL changes: $($changed.Count)"
}
if (!$check.GetType('BlendShapeEditor.CodexMe5ClearHooks') -or !$check.GetType('BlendShapeEditor.MaterialEditorBridge/Hooks') -or
    $m.Assembly.FullName -ne $check.Assembly.FullName -or $m.Resources.Count -ne $check.Resources.Count) { throw 'ME5 identity mismatch' }
foreach ($res in $m.Resources) {
    $outRes = $check.Resources | Where-Object Name -eq $res.Name
    if (![Linq.Enumerable]::SequenceEqual[byte]($res.GetResourceData(),$outRes.GetResourceData())) { throw $res.Name }
}
$after[$target.FullName]
"Changed 1 of $($before.Count) methods. $($check.Resources.Count) resources identical."
[IO.File]::WriteAllBytes($deploy,$stream.ToArray())
$m.Dispose()
$check.Dispose()
Get-FileHash -LiteralPath $deploy,$backup,$original | Format-List Hash,Path
