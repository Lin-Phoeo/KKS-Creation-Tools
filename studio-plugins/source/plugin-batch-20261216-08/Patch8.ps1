param([Parameter(Mandatory=$true)][string]$GameRoot,[string]$InputRoot=$GameRoot)
$ErrorActionPreference='Stop'
Add-Type -Path (Join-Path $GameRoot 'BepInEx/core/Mono.Cecil.dll')
$target=Join-Path $PSScriptRoot 'stage/BepInEx/plugins'
[void][IO.Directory]::CreateDirectory($target)
$labels=@{'Aligned Placement Helper'='批量排列助手';'Linear Increment'='直线排列';'Position'='位置间距';'Rotation'='旋转增量';'Go'='应用';'Circular Placement'='圆形排列';'Circle axes'='排列平面';'Use the first object as a center point'='以首个对象为圆心';'Radius'='半径';'Placement start angle'='起始角度';'End angle'='结束角度';'End angle is inclusive'='包含结束角度';'Rotate each object'='同时旋转各对象';'Rotation axis'='旋转轴';'Rotation offset angle'='旋转偏移角度';'Animation Speed Randomizer'='随机动画速度';'min.'='最小值';'Max.'='最大值';"XY`n(Vertical)"="XY`n（竖直）";"ZY`n(Vertical)"="ZY`n（竖直）";"ZX`n(Horizontal)"="ZX`n（水平）"}
foreach($entry in @(@('KKS_ObjImport.dll','e1c883a36fb4d37323906b36f89b593be6da92067c8e9f363cbf6fbb1f4720a1'),@('KKS_AlignedPlacement.dll','1a844bd061599d80889b39e01687e695faf29e2a8727503eefa230e786abed32'))){
 $name=$entry[0]
 $src=Join-Path $InputRoot "BepInEx/plugins/$name"
 if((Get-FileHash -LiteralPath $src).Hash -ne $entry[1]){throw 'Unreviewed input'}
 $mod=[Mono.Cecil.ModuleDefinition]::ReadModule($src)
 $hits=@{}
 $rectEdits=0
 try{
 foreach($t in $mod.Types){foreach($m in $t.Methods){if(!$m.HasBody){continue}
 $ops=$m.Body.Instructions
 if($t.FullName -in 'ObjImport.ObjImporter','ObjImport.ObjImporterAdvanced' -and $m.Name -eq 'createMeshStruct'){
  for($i=4;$i -lt $ops.Count-3;$i++){
   if(($ops[($i-4)..($i+3)] | ForEach-Object {$_.OpCode.Name}) -join ' ' -eq 'ldc.i4.3 ldloc.s ldlen conv.i4 ldc.i4.2 sub mul add'){
    if($hits.ContainsKey($t.Name)){throw 'Ambiguous OBJ count'}
    $ops[$i].OpCode=[Mono.Cecil.Cil.OpCodes]::Ldc_I4_3
    $hits[$t.Name]=1
   }
  }
 }
 if($t.FullName -eq 'AlignedPlacement.AlignedPlacement' -and $m.Name -in 'OnGUI','GuiLinearIncrementContents','GuiCircularPlacmentContents','GuiSpeedRandomizerContents','.cctor'){
  if($m.Name -eq '.cctor'){
   foreach($op in $ops){if($op.OpCode.Name -eq 'ldc.r4'){
    if($op.Operand -eq 287){$op.Operand=[single]267;$rectEdits++}
    elseif($op.Operand -eq 189){$op.Operand=[single]122;$rectEdits++}
   }}
  }
  foreach($op in $ops){if($op.OpCode.Name -eq 'ldstr' -and $labels.ContainsKey($op.Operand)){$hits[$op.Operand]=1;$op.Operand=$labels[$op.Operand]}}
 }
 }}
 if($hits.Count -ne $(if($name -eq 'KKS_ObjImport.dll'){2}else{$labels.Count})){throw "Unexpected patch count $name $($hits.Count)"}
 if($name -eq 'KKS_AlignedPlacement.dll' -and $rectEdits -ne 2){throw 'Axis layout mismatch'}
 $mod.Write((Join-Path $target $name))
 Write-Output "$name $($hits.Count)"
 }finally{$mod.Dispose()}
}
