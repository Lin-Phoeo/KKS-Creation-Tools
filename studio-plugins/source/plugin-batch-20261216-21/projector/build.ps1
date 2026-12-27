param([Parameter(Mandatory=$true)][string]$GameRoot, [string]$Compiler)
$ErrorActionPreference='Stop'
if(!$Compiler){$Compiler=Get-Item -Path "${env:ProgramFiles(x86)}/Microsoft Visual Studio/*/*/MSBuild/Current/Bin/Roslyn/csc.exe" -ErrorAction SilentlyContinue | Select-Object -First 1 -ExpandProperty FullName}
if(!$Compiler){throw 'Please set -Compiler to a Roslyn csc.exe'}
$refs=foreach($assembly in 'mscorlib','System','System.Core','netstandard','UnityEngine','UnityEngine.CoreModule','UnityEngine.InputLegacyModule','UnityEngine.UI','UnityEngine.IMGUIModule','Assembly-CSharp','UnityEngine.UIModule') {Join-Path $GameRoot "CharaStudio_Data/Managed/$assembly.dll"}
$refs+=@((Join-Path $GameRoot 'BepInEx/plugins/KKSAPI.dll'),(Join-Path $GameRoot 'BepInEx/core/BepInEx.dll'))
$args21=@($refs | ForEach-Object {if(!(Test-Path -LiteralPath $_)){throw ('Missing '+$_)}; '/r:'+$_})
Push-Location -LiteralPath $PSScriptRoot
try {
    & $Compiler /nologo /noconfig /nostdlib /warnaserror+ /langversion:latest /target:library /parallel- /codepage:65001 /optimize+ /deterministic /out:KKS.ProjectorGuideVisibility.dll @args21 GuideVisibility.cs
    if($LASTEXITCODE -ne 0){throw 'Compilation failed'}
    Get-FileHash -LiteralPath 'KKS.ProjectorGuideVisibility.dll' | Select-Object Hash
}finally{Pop-Location}
