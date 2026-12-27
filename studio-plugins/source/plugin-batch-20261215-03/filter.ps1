$ErrorActionPreference='Stop'
$source='__KKS_ROOT__/BepInEx/plugins/KKS_StudioCharaFilter.dll'
if((Get-FileHash -LiteralPath $source).Hash -ne '4aa7b9184b4c326babbd83e6598dc7e7eda910d610cec592a80fc52374957f45'){throw 'baseline'}
Add-Type -Path '__KKS_ROOT__/BepInEx/core/Mono.Cecil.dll'
$labels=@{
'Done'='完成'
'Arrange'='排序'
'Random filters'='随机筛选'
'Reset all'='全部重置'
'Clears every body range and mod data filter.'='清空所有身体范围和模组数据筛选。'
'Current folder'='当前目录'
'Choose folders'='选择目录'
'All folders'='全部目录'
'Filters the folder currently shown in the character list (the one picked in Browser Folders, if installed).'='筛选当前人物列表显示的目录，已安装目录浏览器时跟随其选择。'
'Pick one or more folders to list and filter their characters together.'='同时列出并筛选多个目录的人物。'
'Shows all characters from all folders to allow filtering across your whole collection.'='在全部目录中筛选人物。'
'Include subfolders'='含子目录'
'<b>Name</b>'='<b>姓名</b>'
'Search by character name or card file name in the current scope. Several words must all match (e.g. "rei aya").'='在当前范围按姓名或卡片文件名搜索，多个词需全部匹配。'
'<b>Folders:</b> '='<b>目录：</b>'
'Clear'='清空'
'Search'='搜索'
'Reset'='重置'
'Random'='随机'
'Tick one or more folders above to list their cards'='请在上方勾选要显示的目录'
'Numbers: cards in the folder / including its subfolders.'='数量：当前目录 / 含子目录。'
'Open folder'='打开目录'
'Remove highlighted card...'='移出选中卡片…'
'Yes, remove'='确认移出'
'Cancel'='取消'
'Restore'='还原'
'Move the card back to where it was.'='将卡片移回原处。'
'Card removal ('='已移出卡片（'
' removed)'=' 张）'
'Highlighted: <b>'='已选：<b>'
'Remove <b>'='移出 <b>'
'</b>? (can be restored)'='</b>？（可还原）'
'+ add range'='+ 增加范围'
'+ random range'='+ 随机范围'
'Outfit name'='服装名称'
'Extra outfits'='额外服装'
'<b>Outfit</b>'='<b>服装</b>'
'<b>Filter</b>'='<b>筛选</b>'
'Per outfit slot (advanced)'='按服装槽筛选（高级）'
'Index: '='索引：'
'Indexing cards... {0} / {1}'='正在索引卡片… {0} / {1}'
'Showing {0} of {1} cards'='显示 {0} / {1} 张人物卡'
'{0} matches ({1} cards in scope) - page {2} of {3}'='匹配 {0} / {1} 张，第 {2} / {3} 页'
}
$m=[Mono.Cecil.ModuleDefinition]::ReadModule($source)
$ui=$m.GetType('StudioCharaFilter.FilterWindow')
$matched=@{}
foreach($fn in $ui.Methods){
    foreach($i in $fn.Body.Instructions){
        if($i.OpCode.Name -eq 'ldstr' -and $labels.ContainsKey($i.Operand)){
            $matched[$i.Operand]=$labels[$i.Operand]
            $i.Operand=$labels[$i.Operand]
        }
    }
}
if(!$matched['Current folder'] -or !$matched['Reset all']){throw 'controls'}
$m.Write((Join-Path $PSScriptRoot 'KKS_StudioCharaFilter.zh.dll'))
$m.Dispose()
$matched | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $PSScriptRoot 'filter.zh.json') -Encoding utf8
$matched.Count
Get-FileHash -LiteralPath (Join-Path $PSScriptRoot 'KKS_StudioCharaFilter.zh.dll') | Format-List Hash
