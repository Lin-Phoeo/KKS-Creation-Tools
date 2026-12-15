$ErrorActionPreference='Stop'
$batch=Split-Path $PSScriptRoot
$rel='BepInEx/plugins/MaterialEditorClipboard.KoikatsuSunshine.dll'
$path="__KKS_ROOT__/$rel"
$before=(Get-Content "$batch/order-before.json" -Encoding UTF8 -Raw | ConvertFrom-Json).'267'
if((Get-FileHash -LiteralPath $path).Hash -ne $before.sha256 -or (Test-Path "$batch/deployment.json")){throw 'check baseline'}
Add-Type -Path '__KKS_ROOT__/BepInEx/core/Mono.Cecil.dll'
$m=[Mono.Cecil.ModuleDefinition]::ReadModule($path)
$helper=[Mono.Cecil.ModuleDefinition]::ReadModule("$PSScriptRoot/runtime-build/bin/net472/CopySupplement.dll")
$owner=$m.GetType('MaterialEditorClipboard.MaterialEditorClipboard')
$clone=$owner.Methods | Where-Object Name -eq 'CopyContainerClone'
$hook=($owner.NestedTypes | Where-Object Name -eq 'Hooks').Methods | Where-Object Name -eq 'MaterialEditor_MaterialCopyEdits_Postfix'
$methods=@{}
foreach($method in @($helper.GetType('CopySupplement').Methods)){
    $method.ReturnType=$m.ImportReference($method.ReturnType)
    foreach($arg in $method.Parameters){$arg.ParameterType=$m.ImportReference($arg.ParameterType)}
    foreach($v in $method.Body.Variables){$v.VariableType=$m.ImportReference($v.VariableType)}
    foreach($ins in $method.Body.Instructions){
        if($ins.Operand -is [Mono.Cecil.MemberReference]){$ins.Operand=$m.ImportReference($ins.Operand)}
    }
    $helper.GetType('CopySupplement').Methods.Remove($method) | Out-Null
    $owner.Methods.Add($method)
    $methods[$method.Name]=$method
}
$op=[Mono.Cecil.Cil.OpCodes]
$il=$clone.Body.GetILProcessor()
$ret=$clone.Body.Instructions[-1]
if($ret.OpCode.Name -ne 'ret' -or $ret.Previous.OpCode.Name -ne 'ldloc.0'){throw "return $($ret.Previous)"}
$il.InsertBefore($ret,$il.Create($op::Ldarg_0))
$il.InsertBefore($ret,$il.Create($op::Ldloc_0))
$il.InsertBefore($ret,$il.Create($op::Call,$methods.Complete))
$il=$hook.Body.GetILProcessor()
$gate=$hook.Body.Instructions | Where-Object Offset -eq 0x4c
if($gate.OpCode.Name -ne 'brtrue.s'){throw 'gate'}
$il.InsertBefore($gate,$il.Create($op::Ldsfld,$hook.Body.Instructions[4].Operand))
$il.InsertBefore($gate,$il.Create($op::Call,$methods.ExtraCount))
$il.InsertBefore($gate,$il.Create($op::Add))
$dest="$batch/stage/$rel"
[void][IO.Directory]::CreateDirectory((Split-Path $dest))
$m.Write($dest)
$m.Dispose()
$helper.Dispose()
Get-FileHash -LiteralPath $dest | Format-List Hash
