param([string]$Compiler, [string]$ReferenceDir)
$ErrorActionPreference = 'Stop'
if (-not $Compiler) {
    $vs = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio/2019'
    $Compiler = Get-Item -Path "$vs/*/MSBuild/Current/Bin/Roslyn/csc.exe" -ErrorAction SilentlyContinue |
        Select-Object -First 1 -ExpandProperty FullName
}
if (-not $ReferenceDir) {
    $ReferenceDir = Join-Path ${env:ProgramFiles(x86)} 'Reference Assemblies/Microsoft/Framework/.NETFramework/v4.7.2'
}
if (-not $Compiler -or -not (Test-Path -LiteralPath $Compiler -PathType Leaf)) { throw 'VS2019 Roslyn csc.exe missing. Specify -Compiler.' }
$references = foreach ($assembly in 'mscorlib','System','System.Core','System.IO.Compression','System.Drawing','System.Windows.Forms','WindowsBase','PresentationCore','System.Xaml') {
    $ref = Join-Path $ReferenceDir "$assembly.dll"
    if (-not (Test-Path -LiteralPath $ref -PathType Leaf)) { throw "Missing .NET Framework 4.7.2 reference: $assembly" }
    "/reference:$ref"
}
Push-Location -LiteralPath $PSScriptRoot
try {
    & $Compiler /nologo /noconfig /nostdlib+ /deterministic+ /target:winexe /platform:anycpu /optimize+ /debug- /warn:4 /warnaserror+ /codepage:65001 /out:CardPreview.exe @references CardPreview.cs
    if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
    Get-FileHash -Algorithm SHA256 -LiteralPath 'CardPreview.exe' | Select-Object -ExpandProperty Hash
}
finally { Pop-Location }
