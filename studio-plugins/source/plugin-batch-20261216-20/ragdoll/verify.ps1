$ErrorActionPreference = 'Stop'
$path = Join-Path $PSScriptRoot 'KKSRagdollRevamp.dll'
[void][Reflection.Assembly]::LoadFrom((Join-Path $env:KKS_GAME_ROOT 'BepInEx/core/Mono.Cecil.dll'))
$a = [Mono.Cecil.AssemblyDefinition]::ReadAssembly($path)
$checks = [ordered]@{}
$types = $a.MainModule.GetTypes()
$methods = @($types | ForEach-Object Methods | Where-Object HasBody)
function Read-Calls($method) {
    foreach ($i in $method.Body.Instructions) {
        if ($i.Operand -is [Mono.Cecil.MethodReference]) { $i.Operand.FullName }
    }
}
$all = @($methods | ForEach-Object { Read-Calls $_ })
$checks['no global sleep setter'] = !($all -match '::set_sleepThreshold')
$checks['no global timestep setter'] = !($all -match '::set_fixedDeltaTime')
$checks['no layer mutation'] = !($all -match '::IgnoreLayerCollision')
$reload = @($methods | Where-Object Name -eq OnReload)
$checks['reload only requests off'] = $reload.Count -eq 1 -and ($reload[0].Body.Instructions.OpCode.Name -join ' ') -match '^ldarg.0 ldc.i4.0 call(virt)? ret$' -and [bool]((Read-Calls $reload[0]) -match '::set_fireRagdoll')
$checks['no queued routines'] = !($all -match '::StartCoroutine|::InvokeRepeating')
$cleanup = @($methods | Where-Object Name -like '*Cleanup*')
$cleanCalls = @($cleanup | ForEach-Object { Read-Calls $_ })
$checks['no hierarchy queries in cleanup'] = !($cleanCalls -match 'GetComponent|GetChild|::Find[(]') -and [bool]($cleanCalls -match 'Object::Destroy[(]')
$checks['no immediate destruction or unowned body lookup'] = !($all -match '::DestroyImmediate|::GetComponent<UnityEngine.Rigidbody>')
$checks['only registered skeleton and private drag creation paths'] = (($methods | Where-Object { (Read-Calls $_) -match '::AddComponent<' } | Sort-Object Name).Name -join ',') -eq 'BeginDrag,Create'
$checks['no FK IK neck cursor or constraint takeover'] = !($all -match 'ActiveKinematicMode|ChangeLookNeckPtn|Cursor::set_|::set_constraints') -and !($methods | Where-Object { $_.Body.Instructions | Where-Object { $_.OpCode.Name -eq 'stfld' -and $_.Operand.Name -in 'enableFK','enableIK' } })
foreach ($name in 'OnDisable','OnDestroy','OnApplicationQuit') { $checks[$name] = @($methods | Where-Object Name -eq $name).Count -eq 2 }
$checks['drag release on focus and pause'] = @($methods | Where-Object { $_.Name -in 'OnApplicationFocus','OnApplicationPause' -and (Read-Calls $_) -match '::EndDrag' }).Count -eq 2
$a.Dispose()
$result = [ordered]@{ mode='CIL static only'; studio_tested=$false; original_fixture_replayed=$false; sha256=(Get-FileHash -LiteralPath $path).Hash; checks=$checks }
$result | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $PSScriptRoot 'offline.json') -Encoding UTF8
$result | ConvertTo-Json
if ($checks.Values -contains $false) { throw 'Offline check failed' }
