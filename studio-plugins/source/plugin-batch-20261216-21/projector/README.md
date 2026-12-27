# 投影线框显隐 · KKS 中文候选

本工具专用于 xukmi 投影网格上的透明线框材质。与 ProjectorUtils 绘制的原生投影器轮廓分开使用。独立实现，不与 RSkoi_ProjectorWireframeHotkeys 并装。未装入日常 Studio。

按左 Alt + 左 Shift + P 隐藏辅助线框，再按一次恢复。原快捷键右 Ctrl + P 已由当前 Shader Swapper 使用。F1 有快捷键、投影着色器前缀、线框着色器名、颜色属性四项中文设置。

同一网格需要有投影材质和透明线框槽。默认匹配 xukmi/Effects/Projector 前缀和 Wireframe-Transparent 或其 Culled 变体，颜色键为 _WireColor。没有线框时不会自动添加。遇到已有属性覆盖的渲染器会跳过并记录数量。

只在切换时搜索网格。隐藏用临时属性块，恢复时检查本插件标记和写入值，不会把半透明材质强制改为不透明。其他插件若在隐藏期间复用同一属性块并保留相同标记和颜色，仍有无法区分的情况。请在编辑材质前恢复显示。

用 PowerShell 执行 ./build.ps1 -GameRoot '游戏目录'，可指定 -Compiler。执行 ./verify.ps1 可复核 8 项模拟结果。后续实机检查半透明还原、输入框、场景切换、停用、新旧灯和实际输出，核对不触发 Shader Swapper。
