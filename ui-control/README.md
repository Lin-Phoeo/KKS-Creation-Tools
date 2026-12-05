# ZZZ UI 本地 AI 控制

复用现有v5网页的校验、预览和历史接口，AI可直接修改项目，不需要另买Gemini API额度。注册名`zzz-ui-control`，9个工具，数据仅写本机`local-data`。它控制UI模板编辑器，Studio游戏仍由独立`kks_studio`控制。

## 使用流程

1. 现有Chrome9223运行后，用`editor_list`列编辑器；选确切`target_id`再`editor_attach`。也可`new_tab=true`新开独立页面，已有页面不改动。
2. `editor_state`取完整配置、revision和页面授权范围。`editor_configure(action=scopes)`可按当前任务勾选`dialogue/time/layout/audio`，并取消旧草案。
3. 根据当前配置生成`zzz-ui-ai/1`完整提案：`protocol/baseRevision/intent/allowedScopes/config`。`editor_proposal(action=validate)`检查差异，`preview`只预览，`apply`才提交。
4. 每次修改给唯一ASCII `request_id`。相同ID与内容再次提交只返回原回执；内容不同则拒绝。超时查询`editor_receipt`和`editor_state`，不要换ID盲发。
5. `editor_history`撤销、重做或取消预览；必须带当前revision。`editor_configure(action=seek)`按帧网格定位，返回请求秒数、实际秒数、实际帧号。
6. `editor_export(kind=config)`另存已提交JSON；`kind=png`走页面原生透明PNG导出，可能包含正在预览的草案，会在回执标明。返回文件路径和SHA256。
7. 新建标签可`editor_close`；有改动先导出当前配置，草案先明确应用或取消。最终关页在页面内同步检查文档、版本和保存内容，避免检查后又被修改；浏览器拒绝关闭时保留标签。工具拒绝关闭用户原有标签。重载/导航后重新attach，不沿用旧会话。

## 安装与命令入口

Python环境安装`requirements.txt`，Node22+；依赖已有的`~/.agents/tools/cdp.mjs`。可用`ZZZ_UI_CDP_DRIVER`指定它。使用标准stdio MCP方式注册`server.py`。`ZZZ_UI_DATA_ROOT`设置本地回执/导出目录，默认本工具内的`local-data`。

当前客户端若尚未刷新工具列表，可直接运行同一MCP服务，不需要重做网页自动化：

```powershell
.venv/Scripts/python.exe -B client.py list
.venv/Scripts/python.exe -B client.py editor_list
.venv/Scripts/python.exe -B client.py editor_attach --args-file attach.json
```

`attach.json`例如`{"new_tab":true}`。后续工具参数从文件或`--args-file -`的标准输入读取；任意文本不插入shell命令。

默认仅接入项目已部署的ZZZ编辑器地址，按协议/域名/完整路径核对。其他部署用`ZZZ_UI_ALLOWED_URLS`配置JSON数组。现有页面勾选范围与提案范围取交集，不允许提案自行扩大范围。

## 验证与限制

当前适配器1.0.1：11项Python边界、8项页面关页边界及真实stdio MCP→现有Chrome→已部署v5的19项操作验证通过，透明PNG经独立解码确认RGBA。包括修改、预览不提交、旧revision拒绝、重放防重复、撤销/重做、帧吸附、另存、活动草案保护和标签清理。完整回执由工作区`records/ui-ai-control-20261206/RESULT.md`指定。

```powershell
.venv/Scripts/python.exe -B test_adapter.py -v
node test_close_guard.mjs
```

配置本体在网页内存里，浏览器关闭前请导出JSON；导出文件是可重载配置，不是所有资源的打包工程。此工具不接入联网模型后端，也不保证所有页面组合或视频帧精度。WebM仍只作预览，正式透明视频沿用已有Python/Resolve流程。

已安装配置有私有备份；停用时移除当前客户端中的`zzz-ui-control`服务块即可，保留本地导出。不要把包含其他服务凭据的客户端配置备份放进源码仓库。
