# PowerShell 7, local Roslyn, no restore. Only the #051 path of the reference host is compiled.
$ErrorActionPreference = 'Stop'
$wave = Join-Path $PSScriptRoot '../../plugin-intake-20261214/wave4/timeline-loop'
$hostPath = Join-Path $PSScriptRoot '../../plugin-intake-20261214/radial-shallty/BatchHarness.cs'
$checkPath = Join-Path $PSScriptRoot 'Timeline051Checks.cs'
$loopPath = Join-Path $PSScriptRoot 'TimelineLoopHarness.cs'
$boundaryPath = Join-Path $PSScriptRoot 'LoopBoundary.cs'
$previous = Get-Content -Raw -Encoding UTF8 -LiteralPath (Join-Path $wave 'build/compile-result.json') | ConvertFrom-Json
$timeline = $previous.references.path | Where-Object { [IO.Path]::GetFileName($_) -eq 'Timeline.dll' }
$game = [IO.FileInfo]::new($timeline).Directory.Parent.Parent.FullName
$paths = @($previous.references.path) + @(
    "$game/BepInEx/core/0Harmony.dll"
    "$game/BepInEx/plugins/Newtonsoft.Json.dll"
    "$game/CharaStudio_Data/Managed/UnityEngine.ScreenCaptureModule.dll"
    "$game/CharaStudio_Data/Managed/UnityEngine.IMGUIModule.dll"
)

$hostSource = [IO.File]::ReadAllText($hostPath)
$dispatch = $hostSource.IndexOf('        if (errors.Count == 0) {')
$nativeExit = $hostSource.IndexOf('        yield return RunStage("native exit"')
$group = $hostSource.IndexOf('    static readonly List<object> canvasSamples')
$prepare = $hostSource.IndexOf('    IEnumerator Prepare()')
if ($dispatch -lt 0 -or $nativeExit -le $dispatch -or $group -le $nativeExit -or $prepare -le $group) {
    throw 'Reference host structure changed'
}
$hostSource = $hostSource.Remove($group, $prepare - $group).Remove($dispatch, $nativeExit - $dispatch).Insert(
    $dispatch, '        if (errors.Count == 0) yield return RunStage("051 Timeline Loop", CheckLoop051());' + "`n")

[void][Reflection.Assembly]::LoadFrom((Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll'))
$options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::new([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp7_3)
$trees = [Microsoft.CodeAnalysis.SyntaxTree[]]@(
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($hostSource, $options, 'BatchHarness.cs')
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($checkPath), $options, $checkPath)
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($loopPath), $options, $loopPath)
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($boundaryPath), $options, $boundaryPath)
)
$refs = [Microsoft.CodeAnalysis.MetadataReference[]]@($paths | ForEach-Object {
    [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($_)
})
$settings = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary).WithDeterministic($true)
$compile = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('Timeline051.CompileOnly', $trees, $refs, $settings)
$stream = [IO.MemoryStream]::new()
try {
    $emit = $compile.Emit($stream)
    $emit.Diagnostics | Group-Object Id | Select-Object Name,Count
    if (!$emit.Success) {
        $emit.Diagnostics | Where-Object Severity -eq 'Error' | ForEach-Object ToString
        throw 'Timeline051 compilation failed'
    }
    $dll = Join-Path $PSScriptRoot 'Timeline051.CompileOnly.dll'
    [IO.File]::WriteAllBytes($dll, $stream.ToArray())
    Get-FileHash -LiteralPath $checkPath,$loopPath,$hostPath,$dll | Format-List Hash,Path
} finally { $stream.Dispose() }
