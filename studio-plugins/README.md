# AIR 交接 · KKS Studio 插件

截至 2026-12-16，清单 338 项，162 项按限定功能签核。接手先读 [逐项索引](INDEX.md)，再用 [ledger.json](ledger.json) 的 n 和 id 关联本机记录。下一批按 lane 为 batch 的项目顺序处理，每批至多 10 项。当前暂缓 96 项，跳过 80 项。用户回传的次序优先。签核、是否已安装、排期三者独立。未逐项核验全部中文界面。

|入口|能回答的问题|
|---|---|
|[当前清单](ledger.json)|原选项、原状态、当前分区、结论、操作范围、已签核文件哈希和证据路径。localized 仅表示有结构化词条快照，空值不代表没中文。|
|[本机证据索引](evidence.json)|以 KKS-Animation-Production 为根定位原始回执，SHA-256 核对变更。原始日志、图、卡和二进制均在本机。|
|[源码索引](source-index.json)|131 个可留存的修复、词条及实测文件，记录本地与留存版本两种哈希。移除了绝对游戏路径，换行规范化。|
|[整合与回退](INTEGRATION.md)|共用状态、已知问题、分批结论、关键补丁和接手顺序。|
|[共享文件影响范围](SHARED.md)|哪些签核引用同一个文件？改动后优先检查哪几项？|

**先读本地状态**：生产工作区的 STATE.json、docs/handoff.md、docs/preferences.md。原选择记录在 records/plugin-intake-20261209/selection-338-master.json，签核以 records/plugin-intake-20261214/recheck/review.json 为准。原始离线审阅和候选见 records/plugin-intake-20261214/wave4 与 wave5。当前索引仅覆盖这份选择清单及其可追溯凭据，不等同于所有历史对话、所有插件源代码或安装包镜像。

**接手限制**：主线 1 名、子代理同时最多 1 名，禁止嵌套。Studio 由主线串行操作，隐藏启动，操作副本，保留原装。动画与动画 MCP 暂停。按画面、稳定、性能和高频功能排优先级。每批至多 10 项。只为译名或重复确认的小任务不占用整批；高影响按钮和配置随功能校正。没有实测证据不算通过。

**增量交接**：在本机复核变动插件，写入签核回执和部署前后哈希，运行 review.cjs 和 tools/plugin-priorities/build.py，更新 STATE.json。然后在本仓库根目录运行：

```powershell
node studio-plugins/export.cjs <生产工作区> <游戏目录>
node studio-plugins/retain.cjs <生产工作区> <游戏目录>
node studio-plugins/verify.cjs
```

第二条仅处理显式允许的路径。添加新修复时先审查并扩充清单。复核差异，确认没有原件、绝对路径和敏感内容，记录到私有分支，核实远端提交。已有主仓库 SOURCE-MANIFEST.json 描述之前的工具快照，本目录使用自己的 source-index.json。

source 下的代码是历史模块，编译时使用本机对应工程、游戏依赖和确切版本。__KKS_ROOT__ 是脱敏占位符；部分历史模块需要本地同批其他文件。保留代码不代表所有依赖和复现材料已齐备。
