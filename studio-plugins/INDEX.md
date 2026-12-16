# Studio 插件逐项记录

原编号不随排序改变。分区是工作建议，签核只覆盖末列。历史安装不代表验收。

|编号|插件|分区|签核|已验范围或缺口|
|---|---|---|---|---|
|001|超级预设箱|跳过|待复验|文件已核，待实际操作|
|002|插件耗时分析|跳过|跳过|持续计时带来常驻开销。修订候选保存在 ondemand，日常未安装，出现可复现卡顿时再启用。|
|003|kPlug|跳过|待复验|文件已核，待实际操作|
|004|KK CustomFluid|跳过|待复验|文件已核，待实际操作|
|005|KKS Studio Effect Presets|通过|通过|系统菜单预设按钮可见可点，中文范围开关、保存与重读、四种范围及恢复。Yuppi 关闭辉光显示。|
|006|工作室换装编辑|通过|通过|仅验现装 Free 派生兼容组件 Dress-Up 1.11.9.2 与 Make-Up 1.0.3.2。共享上衣颜色与脸部参数改动恢复通过。未安装 PLUS 2.2.14。|
|007|KKS Shoe Angle|通过|通过|左鞋 5°、右鞋不动、复原原网格，动态中文与 F1 六项，快速取消选择和重选。|
|008|KKS Scene Quick|通过|通过|快捷入口字形、角色显隐与场景树同步、物件回调、隐藏父级与恢复、F1 八项。|
|009|KKS Scene Browser|通过|通过|场景浏览器 0.7.18。改善搜索框对比度，验证排序、筛选、空结果、清空、关闭及用户数据恢复。|
|010|KKS KKPE Deform|通过|通过|同值缩放登记、仅本角色清理及恢复通过，未验真实形变。|
|011|J694 Binding Restore|跳过|待复验|文件已核，待实际操作|
|012|KKS Dan Manual|通过|通过|手动模式进入、倍率回读、退出与碰撞策略复原。 F1 中文设置实显 7 项。|
|013|半脱衣物控制|通过|通过|修正左右方向，隐藏左袜后只保留右腿网格。还原后索引及原网格一致，F1 中文 9/9。未覆盖不可读的鞋网格。|
|014|同名骨骼保护|通过|通过|装入同名骨骼保护并改为直接定位 KKS 类型。四类衣物保留原同名骨，独有骨与衬衫路径通过。真实场景同步 9 次。另有旧空引用数据，未修复。|
|015|Studio Decensor|跳过|待复验|文件已核，待实际操作|
|016|Body Data Clipboard Pro|跳过|待复验|文件已核，待实际操作|
|017|角色透明遮罩|通过|通过|KKS 现装版六个挂钩、状态编码和材质副本正反遮罩写入通过。未逐件验穿模。|
|018|Scene Card Fitting Toolkit|跳过|待复验|文件已核，待实际操作|
|019|Specter|跳过|待复验|文件已核，待实际操作|
|020|着色器管理与预设|通过|通过|现装 r34 与预设 r16 身份匹配，读回 15 个中文内置预设，扫描到 129 个材质目标，两人 QY 均识别。应用和撤销沿用同版 r16 记录。|
|021|YueYing FreeOutfit|跳过|待复验|文件已核，待实际操作|
|022|ABMX Bone Clipboard Pro|跳过|待复验|文件已核，待实际操作|
|023|ME Clipboard Pro|跳过|待复验|文件已核，待实际操作|
|024|衣物碰撞|通过|通过|裙装保留原生碰撞并增加 14 球及 2 胶囊，两次刷新和两种姿势对照通过，换回后无残留。|
|025|AZ 天空与环境|通过|通过|保留现装 Skybox2 1.0，10 个天空条目可读，Cloudy Drinking 成功载入并使用 Skybox/Cubemap。|
|026|基础材质|通过|通过|保留现装 Standard，ME 已注册并可用，独立材质金属度 0.71、光滑度 0.42 写入回读通过。|
|027|Az.Shader.Unlit|通过|通过|AZ UnlitCutout 主贴图、裁剪阈值和颜色读写。|
|028|Az.Shader.Blur|通过|通过|AZ Blur 遮罩和模糊参数读写。|
|029|MaterialEditor.Skybox|通过|通过|全景与立方体天空盒的贴图、曝光或旋转、着色参数读写。启动仍有 Cubemap 警告，未确定最终资源来源。|
|030|KKLT|跳过|待复验|文件已核，待实际操作|
|031|Az.Shader.Fur|通过|通过|AZ Fur 验证现装 Fur 支持及 FurLength 读写。|
|032|Az.Shader.Matcap|通过|通过|AZ Matcap 验证现装 MatcapRawCutout 支持及 Cutoff 读写。|
|033|AZ 标准材质|通过|通过|KKS 5.6.0 原包未改。双角色共 55 个可见材质槽支持 AZ，皮肤抽查阴影强度 1。材质编辑器已读到中文“阴影强度”。|
|034|Az.Shader.StandardMigrationToV5|暂缓|待复验|旧名 Az/StandardCutoff 可创建材质并读写贴图、金属度和颜色。缺可信 v4 样本，旧材质兼容暂缓。|
|035|MMManager|暂缓|待复验|旧路径未找到原包|
|036|KKImageConverter|暂缓|待复验|待定位及复核|
|037|KK贴图一键校色|暂缓|待复验|待定位及复核|
|038|Poiyomi Toon|跳过|待复验|旧路径未找到原包|
|039|SKLX Studio Full|暂缓|待复验|文件已核，待实际操作|
|040|KKPE-BlendshapePresets|跳过|待复验|文件已核，待实际操作|
|041|丝袜 ShaderGraph 源包|跳过|待复验|文件已核，待实际操作|
|042|恋活角色卡身体数据批量修改工具KK_Body_modify|暂缓|待复验|文件已核，待实际操作|
|043|一键给所有角色卡脱毛(修改文件脱毛，不可恢复)Koikatu-Remove-Under-Hair|暂缓|待复验|文件已核，待实际操作|
|044|超实用的恋活工具|跳过|待复验|文件已核，待实际操作|
|045|插件与H润色汉化（老G大专用）|跳过|待复验|文件已核，待实际操作|
|046|ME编辑器KKUTS部分翻译|跳过|待复验|文件已核，待实际操作|
|047|UTerli AzStandard 示例与材质设置包|跳过|待复验|文件已核，待实际操作|
|048|KKS_SkinEffectsPlus|暂缓|待复验|文件已核，待实际操作|
|049|KKS_AnisotropicMorph|暂缓|待复验|文件已核，待实际操作|
|050|TitiYure Editor|跳过|待复验|文件已核，待实际操作|
|051|时间轴循环|暂缓|待复验|旧检查在返回点前因卡顿中断。新判定离线通过，待两次真实回跳、停播恢复及中文菜单复验。|
|052|默认阴影质量|暂缓|待复验|保留 Better 与 KLS。已设置极高、四级级联、强度 1、偏移 0.001。原版不并装。新灯与重载成色待验。|
|053|Softer Self Shadowing|跳过|待复验|文件已核，待实际操作|
|054|Sabakan KKS插件合集|暂缓|待复验|文件已核，待实际操作|
|055|EditFangs|通过|通过|EditFangs 1.1.1 使用 42 顶点犬齿网格副本，左侧缩放产生顶点变化，已恢复。|
|056|Orthographic Camera|通过|通过|正交相机 1.1.2。两次切换、投影矩阵与自动恢复、F1 中文显示。进程内快捷键输入。|
|057|ADV Scene Editor|暂缓|待复验|文件已核，待实际操作|
|058|GetTapped|跳过|待复验|文件已核，待实际操作|
|059|jim60105 KKS工具组|暂缓|待复验|文件已核，待实际操作|
|060|Particle Editor|通过|通过|粒子编辑器对火焰播放、暂停、变速、发射率、清空、禁用发射、缓存和恢复通过。使用面板回调，未按物理按键。 F1 中文设置实显 1 项。|
|061|MadEvil|暂缓|待复验|文件已核，待实际操作|
|062|Pandaman MatCap Stockings|通过|通过|Pandaman MatCap、厚度、颜色及两张法线的纹理槽读写。|
|063|xukmi FX Shaders|通过|通过|xukmi FX 圆形投影网格使用 ProjectorAdd，旋转参数写入、回读及恢复通过。|
|064|HarvexARC MatCap Shader|通过|通过|HarvexARC MatCap/Vertex/Plain 贴图及颜色读写。|
|065|MaterialEditor.Misc|跳过|待复验|文件已核，待实际操作|
|066|Siroari Pose Animation No.02 Free Edition|跳过|待复验|文件已核，待实际操作|
|067|Unity天空与HDRI源资源|跳过|待复验|文件已核，待实际操作|
|068|FinalIK|跳过|待复验|文件已核，待实际操作|
|069|UnityChan Toon Shader 2|跳过|待复验|文件已核，待实际操作|
|070|Doppelganger Dope Toon|跳过|待复验|文件已核，待实际操作|
|071|Unity传送门与迪斯科球特效资源|跳过|待复验|文件已核，待实际操作|
|072|SSAO Pro|跳过|待复验|文件已核，待实际操作|
|073|Unity布料模拟工具源包|跳过|待复验|文件已核，待实际操作|
|074|MMD4Mecanim|跳过|待复验|文件已核，待实际操作|
|075|lilToon与Extra Alpha|跳过|待复验|文件已核，待实际操作|
|076|Koikatsu PLAP Generator|暂缓|待复验|文件已核，待实际操作|
|077|GenFaceShader|通过|通过|GenFaceShader 实测主贴图与光照贴图绑定回读。|
|078|MaterialEditor基础教程配套素材|跳过|待复验|文件已核，待实际操作|
|079|KKS Studio常用中文化包|跳过|待复验|文件已核，待实际操作|
|080|Studio物品浏览器|通过|通过|物品搜索、大小排序、中文分类、无结果、清空与恢复。J694 命中 13 件，两次排序的 ID 和磁盘包大小核对通过。|
|081|Scene Effects Presets|跳过|待复验|文件已核，待实际操作|
|082|连裤袜材质|通过|通过|黑白两套连裤袜均加载，颜色不同，基础、遮罩、法线和透明贴图都在。|
|083|KKS社区插件兼容与中文化工具包|跳过|待复验|文件已核，待实际操作|
|084|NormalMapTool|暂缓|待复验|文件已核，待实际操作|
|085|旧LUT与游戏后期参考资料|跳过|待复验|文件已核，待实际操作|
|086|Acezen Shader文档与编辑器参考文件|跳过|待复验|文件已核，待实际操作|
|087|KKS VMDPlay套件|跳过|待复验|文件已核，待实际操作|
|088|KKS FreeHAutoPlay与TrackingCamera|暂缓|待复验|文件已核，待实际操作|
|089|FYUV / UV Editor|通过|通过|同一张自带卡加载两次，第二个角色的 9080 顶点身体 UV 横移 1/256，另存并冷读后两者各自哈希一致。F1 中文快捷键实显，F7 为配置读回。|
|090|衣物遮罩与形变|通过|通过|实穿 Meina 连帽衫，检测到形变网格与描述数据，换回后原上衣及三个子部件编号一致。未遍历所有形变。 F1 中文设置 5/5 已实显。|
|091|LiquidFluid|通过|通过|Timeline 发射开关 0→1→0，临时模拟器粒子数从 0 到 8，原状态恢复。中文词条已装，未验面板。|
|092|SoftFlesh|通过|通过|Timeline 刚度 670→800、阻尼 18→24，接缝开关和自动保存恢复。中文词条已装，未验面板。|
|093|KK Scene Timeline Info|暂缓|待复验|文件已核，待实际操作|
|094|Vanilla Plus (V+) Shaders|通过|通过|Vanilla Plus KKS 1.7.2 实测 SkinPlus 主贴图、法线绑定回读。|
|095|ScenePlayer|通过|通过|ScenePlayer 在 4 秒相机测试卡调用播放、停止归零与跳至 1 秒通过，未验完整窗口与场景管理。|
|096|SKLX Studio LITE|暂缓|待复验|文件已核，待实际操作|
|097|AssetRipper 2.0.0（外部Unity资源分析）|暂缓|待复验|文件已核，待实际操作|
|098|KKBP|暂缓|待复验|文件已核，待实际操作|
|099|KKStudioSocket|暂缓|待复验|文件已核，待实际操作|
|100|Studio 修复组件|通过|通过|确认现装 Studio 优化 14 个、动态骨优化 5 个挂钩，场景含 51 个动态骨组件。仅签这两件，不推算性能增幅。|
|101|镜头与后期效果|通过|通过|泛光模块绑定主相机，强度与内存预设可恢复。已核 7 条中文。受测场景无多路泛光叠加。|
|102|DragDoll: Easy Posing for KK/KKS/HS2|跳过|待复验|文件已核，待实际操作|
|103|KK_Plugins ( MaterialEditor , UncensorSelector , Subtitles , FKIK , ItemBlacklist, Profile , etc. )|暂缓|待复验|文件已核，待实际操作|
|104|工作室易用性修正|通过|通过|工作区实际生成 12 行，角色、物品、灯光的可见性图标使用对应颜色。|
|105|[Audio] The Bird of Hermes|通过|通过|Hermes 异步载入一秒静音 WAV，偏移、淡入、增益、静音、裁剪终点与释放通过。未评价听感。 F1 中文实显 2 项。|
|106|Studio Pseudo Maker|通过|通过|上衣主色写入后 Vanity 读回一致，恢复成功。首轮测试误用了饰品槽，复验已改为衣物参数。|
|107|Vanity Studio - Character Editor|跳过|待复验|文件已核，待实际操作|
|108|Drag-Resize Windows|通过|通过|拖动调整窗口大小 1.5.0。验证三列联动、尺寸下限、画框锁宽、尺寸读回和原配置恢复。中文覆盖 16 个配置名称和说明，实显抽查 4 项。|
|109|RenameStuff|通过|通过|原样确认与取消、两件物品和角色改名、撤销重做、中文与空格逐字核验、场景重载。|
|110|ClickToSelect|通过|通过|32 项操作与状态检查，界面防误选、多选、图层、快捷键和 F1 八项中文。|
|111|SceneNotes|通过|通过|中文笔记输入与清空、图标、窗口回正、关于、F1、场景保存重载与恢复。|
|112|Favorites Folders|暂缓|待复验|文件已核，待实际操作|
|113|RadialMenu|通过|通过|主副菜单各 8 槽、选择器、添加开关、3 种灯光前态和 58 项中文设置。|
|114|ManageableSkirts - skirt posing that isn't a total nightmare|通过|通过|两款裙装来回换装、末端圆点修复、拖动、同帧网格撤销重做、跨帧角度与 F1 中文。|
|115|ShalltyUtils（Timeline工作流扩展）|通过|通过|关键帧归组、隐藏画布、重载后位置和分组、快捷菜单及 26 项注册设置中文。|
|116|AssetImport|通过|通过|双材质 OBJ、半倍缩放、导入选项及中文显示，清理缓存、注册表与临时资源。|
|117|[KK/KKS] CloXray - X-Ray Womb & Reactive Liquid|通过|通过|复用上批同哈希实测。临时圆柱填充值改至 0.4 后恢复，重复挂载只生成一个摆动组件。未评估实际模型的画面。|
|118|MMD Director|通过|通过|MMD Director 与 CharaAnime 初始化、区间、前进一帧、回退一秒、限制和归零通过，未加载外部 VMD。|
|119|饰品位置调整|跳过|跳过|Acc Mover 仅适用于主游戏角色编辑器。|
|120|BreastPhysicsController|通过|通过|2.2.1 本地修订。原版停用时右侧被左侧覆盖，修订版先分别归还，再由游戏按体型重算。默认预设开启，实测参数、模板和实时粒子。未验证完整物理动作。F1 中文设置 12 项沿用同哈希回执。|
|121|VN Game Engine (VNGE)  release|通过|通过|VNGE 45.2 实例计时器单次触发、释放和取消通过。|
|122|BepisPlugins ( BGMLoader , ColorCorrector , ExtendedSave , Screencap , Sideloader , SliderUnlocker )|暂缓|待复验|文件已核，待实际操作|
|123|时间轴与视频导出|通过|通过|Timeline 定位和复原、VideoExport 2.1.1 内置抓帧成功，得到 1920×1080 非空帧。未核完整视频及逐帧显隐同步。|
|124|ClothingStateMenu|跳过|跳过|两个组件均限定游戏本体进程，跳过 Studio 加载。|
|125|额外操作轴 PLUS|通过|通过|58 项检查通过，包括右下角操作轴、选择与撤销、两项 F1 中文和恢复。|
|126|姿势插值|通过|通过|Galatea 1.2.2 本地修订，保留轨道模型注册，移除过早刷新。六骨过渡、KKPE 取消、DragDoll 交接和角色 8 项表情恢复通过。未验轨道播放及物理按键。|
|127|Mune Restoration Plugin|通过|通过|左右 FK 节点 900、901 登记，角色归属与保存对象一致。未做场景冷读。|
|128|批量材质编辑|通过|通过|R3 修复空筛选组扩大命中、复制队列反写及角色复制返回值丢失。道具和角色实测读取正确，队列及 ME 保存值保持原样。|
|129|ExpressionControl (v0.3.0)|通过|通过|已适配嘴型与开度独立锁定，扰动和恢复通过。已部署 29 条翻译，未逐屏验。|
|130|Light Settings (v1.3.0)|通过|通过|Light Settings 1.3.0.11 本地修复。空场景与三灯保存、独立冷读、13 个中文标题、下拉框与强度回调。|
|131|Better Scaling (v1.2.2)|通过|通过|缩放增强 1.2.2.11。验证父子缩放、对数拖动、分轴编辑、零值保护、重置和撤销重做、着色后的 S 图标及 8 项中文设置。|
|132|KeelPlugins ( CharaStateX , DefaultStudioScene , FreeHDefaults , RealPOV , TitleShortcuts , etc.)|暂缓|待复验|文件已核，待实际操作|
|133|地图物体与灯光|通过|通过|修正地图操作轴绑定和临时骨骼回收。原生地图 71 注册 19 个对象，物件移动、复位、F1 中文和卸载恢复通过，操作轴残留从 13 降到 0。|
|134|AAAAAAAAAAAA (aka A12) (v1.2.3)|通过|通过|A12 将已佩戴饰品改挂到身体骨骼，验证平移、旋转跟随和原挂点恢复。 F1 中文实显 1 项。|
|135|Axis Unlocker (v1.1.2)|通过|通过|1.1.1.11 本机修复版 96/96；中文配置和两个浮窗实显。拖动为指定输入，未验物理键鼠。|
|136|OBJ 导入|通过|通过|修复 OBJ 多分配三角形问题。四面体测试从 24 个索引恢复为 12 个，网格、材质、场景清理通过。多物件分支同步修正，未单独实测。 F1 中文实显 3 项。|
|137|场景效果预设|通过|通过|修正保存与覆盖按钮标题，补 27 条中文。临时预设保存并回读 33 个场景字段，一致且恢复原列表。|
|138|Character Expander and Spawn Locker|暂缓|待复验|文件已核，待实际操作|
|139|Performancer (v1.2.6)|通过|通过|验证 F1 中文、移动和撤销。单物件每 12 帧引导更新次数为 12、2、12。|
|140|PPE 后期控制|通过|通过|人物对焦和空选保留有效，饱和度 25 改至 -24 后恢复，已核 6 条中文。|
|141|LightShafts|通过|通过|中文检查器、亮度输入和重置，单聚光灯遮挡和亮度 2、6 对照，关态画面还原。|
|142|Amazing New Accessory Logic (ANAL)|通过|通过|修复饰品逻辑输出越界。原版 20 槽时索引 -1 和 20 抛异常。修复后在 20 和 21 槽均忽略负数及上界以外索引，首尾合法槽可切换。未测完整逻辑图编辑。 F1 中文实显 7 项。|
|143|GameplayMods (Bulge, LewdCrestX, Pregnancy, NightDarkener, MoreShopItems, MoanSoftly, MobAdder, etc)|暂缓|待复验|文件已核，待实际操作|
|144|场景效果扩展|通过|通过|补 63 个中文标签。插件回调和 Unity 环境反射强度同步从 0.7 改到 0.25 再恢复。未确认面板标题实显。|
|145|法线贴图修复|通过|通过|KKUTSitem 的 NormalMap 空槽补图和已有图保留通过。当前场景未覆盖 BumpMap 或 KKUSS，未比较最终像素。|
|146|KoikDaisy Essentials v1.0|跳过|待复验|文件已核，待实际操作|
|147|Light Toggler (v1.0.0)|通过|通过|Light Toggler 1.0.0.12 本地修复。快速切选、三层分组、内嵌灯、KLS 刷新、中文开关、保存和冷读。|
|148|WTFix (WhatTheFix)|通过|通过|自造旧规则两次转换衣装第 2 槽，另 19 槽不变。未测第三方 GUID 与实际材质迁移。 F1 中文实显 2 项。|
|149|SexFaces|暂缓|待复验|文件已核，待实际操作|
|150|角色叠加纹理|通过|通过|通过实际导入协程写入面部与上衣，两者均 4096/4096 像素匹配，含透明和半透明。|
|151|NightDarkener 1.3|暂缓|待复验|文件已核，待实际操作|
|152|KKS_CrossFader|跳过|跳过|普通版仅支持游戏本体，VR 版只支持 VR 进程，Studio 跳过。|
|153|Grey Mesh Exporter|通过|通过|导出改为左 Ctrl 加小键盘减号。修复 F1 无设置，实测打开关闭与临时立方体导出，FBX 含顶点和面索引。 F1 中文实显 8 项。|
|154|表情预设|通过|通过|临时表情预设眼嘴开度应用、释放与恢复通过，未验序列和持久化。|
|155|Az Debug|通过|通过|AZ Debug 材质主贴图和线宽读写。未核对所有可视化模式。|
|156|EZ Lights|通过|通过|EZ Lights 修复版已装。中键打开聚光灯面板，调整颜色、强度，保留范围 123.5，关闭后恢复目标线。 F1 中文设置实显 1 项。|
|157|StripTease2 Lite|通过|通过|Lite 读回两帧三角形形变数据，合并不影响对照录制且拒绝越界帧。未验可见衣物回放。|
|158|相机景深与雾效槽|通过|通过|通过景深、雾色和显隐的独立内存槽保存及回读，恢复原数据。未测整个场景跨进程重载。|
|159|DragDoll PLUS|通过|通过|0.2.42 本机修复；已装版 175/175。连续撤销、呼吸、改肩及 Timeline 保护，中文配置实显。进程内指针。|
|160|AntiGravity V2.1|通过|通过|AntiGravity 指定部位受力、释放与解算输入恢复通过。|
|161|KoikatuMCP|暂缓|待复验|文件已核，待实际操作|
|162|Copy Bone Transforms|暂缓|待复验|待定位及复核|
|163|清理残留表情窗口|通过|通过|删除副本中一名角色，关联的空表情面板已释放，另一名角色仍在。|
|164|室内光照烘焙|通过|通过|室内场景内 1 个可用静态网格完成 32 像素间接光烘焙、应用和撤销。未覆盖整屋、角色探针或跨进程重载。|
|165|KLS 布光工作台|通过|通过|布光工作台列出 8 行，主相机独看 6 帧生效，结束后受测灯的照射层全部恢复。|
|166|KLS 反射与跟焦|通过|通过|KLS 画质切换和撤销，反射开关、人物跟焦及平滑更新有效，已恢复原画质与选择。|
|167|Studio 正常退出|通过|通过|两轮均调用原生确认，Console 正常停止，Studio 退出码均为 0。|
|168|道具屏幕空间反射|通过|通过|当前双人场景的 60 个道具表面参与反射，记录了开关对照。相机排除 Default 层，未覆盖该层切换。|
|169|Aemeath|通过|通过|日常 Studio 绑定 Unity 2019 兼容版 Aemeath 1.0.9740.40837，读取 PNG 并导出 EXR。|
|170|StudioMCP 主线|暂缓|待复验|待定位及复核|
|171|KLS 环境光与阴影|通过|通过|KLS 环境光强度回读 0.68，主灯阴影偏移可修改并恢复到 0.001。恢复后强度 1、分辨率设置 8192。环境光中文命中。|
|172|New.UnityLogicFlows|暂缓|待复验|待定位及复核|
|173|FYUV Straight Alpha 修订|通过|通过|双层 GPU 合成后导出 PNG，1536 个像素逐个匹配，含 1430 个半透明像素。|
|174|Aemeath EXR 修订|通过|通过|用 Aemeath 导出 48×32 RGBA HALF，完整 EXR 文件哈希与已验证样本一致。|
|175|UnityModExtension|暂缓|待复验|待定位及复核|
|176|插件类型存档兼容|暂缓|待复验|只找到源码和说明。缺本机构建兼容证据和可复现的反序列化错误，暂缓安装。|
|177|MeinaForge Lite|暂缓|待复验|待定位及复核|
|178|MeinaForge Full|暂缓|待复验|待定位及复核|
|179|PoseLibrary|通过|通过|检索姿势并解码预览 PNG；未验应用。|
|180|TOHYK|通过|通过|TOHYK 对所选道具清除位置、旋转和缩放，原生撤销重做及状态恢复通过。 F1 中文实显 35 项。|
|181|Compositor|通过|通过|合成器 16×8 RGBA 像素对照通过，含曝光、旁路、图层换序和内存工作流重建。 F1 中文设置实显 9 项。|
|182|ColliderSound|通过|通过|距离触发、离开停止、重入复播与删除音源通过，场景索引恢复。未人工试听。 F1 中文设置实显 3 项。|
|183|Box Select|通过|通过|框选插件处理真实角色 FK，扩选、缩选、重复、清空和恢复通过。 F1 中文实显 1 项。|
|184|CardImageReplacer|暂缓|待复验|待定位及复核|
|185|KK Log-Based Mod Conflict Manager|暂缓|待复验|待定位及复核|
|186|Accessory Lights 角色卡点光源|通过|通过|饰品灯 v0.5 左手点光源位移、显隐和卸载恢复。未取得 v1 RGB。|
|187|KoiLM - Koikatsu List & Manager (v1.2.1)|暂缓|待复验|待定位及复核|
|188|KKAFIO 2.0.1|暂缓|待复验|待定位及复核|
|189|Auto Uploader App|暂缓|待复验|待定位及复核|
|190|Viewpoint Switching|通过|通过|已装本地 KKS 版。正面、侧面、顶视及缩放回调与恢复通过。缩放绑定左 Shift 加小键盘加减，未模拟物理按键。 F1 中文实显 16 项。|
|191|Package Extractor（UnityPackage浏览与提取）|暂缓|待复验|待定位及复核|
|192|SB3UtilityGUI|暂缓|待复验|待定位及复核|
|193|JapaneseStringExtractor + TranslationFileMergeUtility|暂缓|待复验|待定位及复核|
|194|BepInDependencyChecker|暂缓|待复验|待定位及复核|
|195|Substance 3D Blur 2.2|暂缓|待复验|待定位及复核|
|196|Az Standard5.6作者问答|跳过|待复验|待定位及复核|
|197|BepInEx.Debug|跳过|待复验|待定位及复核|
|198|UnityHotReload|跳过|待复验|待定位及复核|
|199|dnSpy MCP|暂缓|待复验|待定位及复核|
|200|Pandarinka Toolkit|跳过|待复验|待定位及复核|
|201|Studio FBX Exporter|跳过|待复验|待定位及复核|
|202|Scene Browser Pro|跳过|待复验|待定位及复核|
|203|Selective Lighting|跳过|待复验|待定位及复核|
|204|Graphics Preset Generator|跳过|待复验|待定位及复核|
|205|Az Advanced 1.5.0 文档（Draft）|跳过|待复验|待定位及复核|
|206|Aligned Placement Helper|通过|通过|排列助手按 1.25 间距排列三件道具，撤销、重做通过。补 21 条中文，旋转轴与角度输入分行，已看实机截图。|
|207|大型人物卡筛选|通过|通过|43 条筛选窗口文本中文化，运行时读取三种中文目录选项。354 张有效卡按文件名命中 2 张，无匹配为 0，清空后恢复 354 张。未逐项看屏。|
|208|KKS DLL String Extractor|暂缓|待复验|待定位及复核|
|209|Pseudo Maker Extras|通过|通过|现装 1.3.0 已加载。选中角色、虎牙开关及还原通过，新增 21 条中文词条，未逐项实显。|
|210|KK Cards Classifier|暂缓|待复验|待定位及复核|
|211|KK Timeline Detector|暂缓|待复验|待定位及复核|
|212|KKS Studio Default Data|跳过|待复验|待定位及复核|
|213|ProjectorWireframeHotkeys|暂缓|待复验|待定位及复核|
|214|Cetol Cinematic Post 2.3场景灯光/后期|暂缓|待复验|待定位及复核|
|215|Cetol 性能工具族（按收费与功能拆看）|暂缓|待复验|待定位及复核|
|216|Cetol 角色材质与头发受光组合|暂缓|待复验|待定位及复核|
|217|Cetol Studio Stage|暂缓|待复验|待定位及复核|
|218|StudioCharaSort（人物列表默认排序）|通过|通过|人物列表 71 张卡经初始化按名称升序排列，行序与图标一致，恢复原排序。 F1 中文实显 2 项。|
|219|分辨率与抗锯齿|通过|通过|图形设置的像素光源数量与抗锯齿切换后恢复原值，未改日常分辨率。|
|220|帧率与内存监测|通过|通过|帧率浮窗已显示中文帧耗时和内存，保留小键盘 6 及默认关闭设置。未测逐插件耗时。|
|221|Advanced Accessories Menu|通过|通过|高级饰品菜单通过 SetShown 隐藏和重新显示第 21 槽饰品，未测 Maker 分组复制。 F1 中文实显 4 项。|
|222|Advanced Loader|通过|通过|从原生卡读取 20 个饰品槽，当前衣装字节未变；未验证整卡覆盖。|
|223|StudioExtraMoveAxis|跳过|待复验|待定位及复核|
|224|第一人称相机|通过|通过|PerspectiveX 双人切换、眼位、隐藏当前头部、退出恢复。56 个中文设置名及 54 条说明经版本复核。|
|225|[Library] TextureFactory|跳过|待复验|待定位及复核|
|226|Life hack for animators (Timeline & KKPE Advance mode)|跳过|待复验|待定位及复核|
|227|成片效果捕获|跳过|跳过|按无 ReShade 的制作规则保留停用。KKReshade.addon 在盘，主程序未加载，未验收效果捕获。|
|228|网格编辑与退出异常|通过|通过|修复形变编辑器相机控制引用失效。切换两名角色、失效项后禁用及恢复相机通过，两次退出没有旧空引用。未验手动画笔。|
|229|Runtime Unity Editor - Debugging and Modding Tool|通过|通过|对象浏览器和 Inspector 定位同一临时 Transform，关闭后清理。|
|230|ConfigurationManager|通过|通过|F1 打开、筛选、展开网格导出器并恢复原搜索和显隐。|
|231|BetterPenetration|暂缓|待复验|默认角色缺目标节点，未完成注册，未验对齐与碰撞。|
|232|RopeThis|通过|通过|重力下垂约 0.229，端点固定，复位后恢复直线。 F1 中文设置实显 1 项。|
|233|BepInEx - plugin loader|暂缓|待复验|待定位及复核|
|234|AnimQuickPause|跳过|待复验|待定位及复核|
|235|StudioVoice|通过|通过|StudioVoice 时间轴音量插值至 0.35 并恢复。无活动音源，未测口型。新增 24 条配置译文及 3 条操作译文，操作按钮未逐屏核实。 F1 中文实显 8 项。|
|236|KK_StudioToolbarScroll: scroll buttons for CharaStudio's left toolbar|跳过|待复验|待定位及复核|
|237|KK_ShaderTemplate: one-key Material Editor templates for CharaStudio|跳过|待复验|待定位及复核|
|238|TimelinePOVSwitchX|通过|通过|保留 KKS 本地移植。四关键帧 XML 往返、跳转换人、回跳和退出，恢复原轨道。|
|239|第一人称镜头|暂缓|待复验|保留现装 1.2.1 光标修订。两个入口键均未绑定，实机与 #224 分开核对镜头切换和退出恢复。|
|240|IllusionModdingAPI ( KKAPI , KKSAPI , ECAPI )|暂缓|待复验|待定位及复核|
|241|卡片与场景目录|通过|通过|人物卡目录切换和恢复通过，保留现版及既有中文配置，未覆盖冲突版。|
|242|BlendshapeCreator|通过|通过|混合形状创建器导入自制同拓扑 DAE，第三个顶点位移正确。补齐静态网格转换和单骨骼蒙皮两项设置及说明，更新 2.0 标题。 F1 中文实显 10 项。|
|243|Timeline transport bar|通过|通过|4 秒相机测试卡上进度条拖至 25% 后显示 1.00 / 4.00，相机轨道开关与恢复通过。 F1 中文实显 5 项。|
|244|PerceptiveHeightX - PerspectiveX Companion Plugin|通过|通过|按 Studio 变换缩放至 0.8，身高由 161.66 变为 129.32 厘米，切换对象和退出恢复。 F1 中文实显 7 项。|
|245|Amazing New Bone Logic (ANBL)|通过|通过|骨骼条件控制器启用、停用和联动手骨 X 轴镜像偏移通过，验证到 ABMX 参数层。 F1 中文实显 8 项。|
|246|Anim Browser (KKS)|通过|通过|动作浏览器建库 35802 条，临时角色调速至 0.65、拒绝负速并恢复。未逐条播放。 F1 中文实显 4 项。|
|247|Pose Browser (KKS)|通过|通过|姿势头与收藏筛选、恢复通过，未验保存及备份。|
|248|饰品移动与贴图复制|暂缓|待复验|保留 AccMover 1.3.3.11 和 Overlay 7.1.3。转 Maker 随 #119 核对跨衣装复制、保存和重载。|
|249|QuickAccessBox - Quickly search for studio items|通过|通过|快速搜索能显示结果、排除匹配项并恢复。未验全部分类。初始窗口位置为作者隐藏项。 F1 中文实显 10 项。|
|250|QuickTools|跳过|待复验|待定位及复核|
|251|Kokyu|通过|通过|换头时长未初始化或时序回退时沿用原生眨眼值。Kokyu 幅度与 Blink 时长写入、回读、复原通过。|
|252|MoreAccessories（更多饰品槽位）|通过|通过|MoreAccessories 扩展至第 21 槽，实际佩戴、显隐及恢复至 20 槽通过。|
|253|IKAmplifier|暂缓|待复验|待定位及复核|
|254|Anisotropic Morph|通过|通过|形变插件在临时节点的线性弹簧位移、复位通过。按实际配置键核对中文名，未核对全部说明或角色动态表现。 F1 中文实显 59 项。|
|255|CheatTools - Trainer for games by Illusion/Illgames|暂缓|待复验|待定位及复核|
|256|人物与衣装覆盖图|通过|通过|皮肤和服装开关、隐藏底图与恢复通过，原图字节、开关和服装坐标复核一致。|
|257|ComponentUtil|通过|通过|组件面板选中临时聚光灯并列出属性，关闭后移除灯光。 F1 中文实显 11 项。|
|258|VideoExport v1.9.9 历史分支|跳过|待复验|待定位及复核|
|259|IllusionMods GitGoon 镜像与 GitHub 上游|跳过|待复验|待定位及复核|
|260|StudioItemIK (v0.2.0)|通过|通过|24 骨链道具末端三段 IK 跟随目标，骨长保持，移除和清理通过。 F1 中文实显 2 项。|
|261|Stiletto (high heels plugin)|通过|通过|鞋高 0.025 使角色根部相应上移并恢复；未验全部高跟鞋。|
|262|AnimationLoader|通过|通过|Animation Loader 注册 5 组 26460 个动作条目，抽查 5 项均可由动作浏览器解析，未逐段播放。 F1 中文实显 11 项。|
|263|DragAndDrop|通过|通过|拖放插件的文件处理入口读取默认角色卡，无选择时新增角色并清理。未验资源管理器物理拖放、覆盖和场景卡。 F1 中文实显 1 项。|
|264|CharacterReplacer|跳过|跳过|限定游戏本体进程，跳过 Studio 加载。|
|265|ClothCycler|通过|通过|衣物循环回调与槽位隔离、恢复通过。沿用用户原设置 Enabled=false，未启用双击交互。|
|266|ABMX (Advanced Bone Modifier eXtended)|通过|通过|左手 X 缩放到 1.04，实测轴向缩放、修改器清理及恢复通过。|
|267|材质参数剪贴板|通过|通过|修复 ME5 剪贴板内存记录漏向量、立方体贴图和投影数据，独立副本与仅向量入列回读通过。未扩展磁盘交换格式。 F1 中文设置 5/5 已实显。|
|268|Studio Node Tweaks|通过|通过|节点调整 1.2。修正提示框出界，复验四角、脉动、中文提示、选择切换和左右手 IK 高亮恢复。|
|269|KineMod|跳过|待复验|待定位及复核|
|270|SkinEffects - Additional Skin Effects mod|通过|通过|脸和身体汗水等级联动及复原。13 个配置项仅在主游戏注册，Studio 无对应 F1 项。|
|271|HeightBar - Measure height and width|跳过|跳过|仅角色编辑器可用，跳过 Studio 验收。|
|272|BepInEx.SplashScreen - Loading Progress Splash Screen|暂缓|待复验|待定位及复核|
|273|KKRagdollRevamp|暂缓|待复验|待定位及复核|
|274|DynamicBoneDistributionEditor (DBDE)|通过|通过|衣装动态骨重力、重开绑定与恢复通过，未验分布曲线。|
|275|RealPOV (Koikatu Studio VR Fix Fork)|跳过|待复验|待定位及复核|
|276|FK Node Hider|通过|通过|角色身体 FK 控制点及连接线的隐藏和恢复通过。 F1 中文实显 1 项。|
|277|StudioItemSkeleton|通过|通过|FK 骨架线跟随旋转，截图前隐藏、截图后恢复。核对绘制顶点，未核对成图像素。 F1 中文实显 1 项。|
|278|Butt Physics Editor|通过|通过|权重回调同时更新两侧动态骨，重力恢复。未验 Maker UI。|
|279|TimelineVoiceControl|通过|通过|时间轴三类语音轨道与角色匹配，单轨、多轨取值及 XML 往返通过。静音载入语音，停止后立即释放引用，三帧后停止播放。|
|280|Illusion BetterColorPicker|通过|通过|取色器黑、白和中间色 LUT 校正及 1 项 F1 中文实显。未测物理屏幕取色。|
|281|PregnancyPlus（准确版本与保存维护说明）|暂缓|待复验|待定位及复核|
|282|Koikatsu Rate This|跳过|待复验|待定位及复核|
|283|LiquidShader + LiquidShaderWobble|通过|通过|临时圆柱液位 0.42，移动触发摆动，静止后衰减。|
|284|MakerAccessorySlotNumbers|暂缓|待复验|待定位及复核|
|285|AutoTranslator|暂缓|待复验|待定位及复核|
|286|PictureInPicture|通过|通过|画中画相机注册、图片显示、模拟面板选源、预览渲染、关闭与清理通过。 F1 中文实显 3 项。|
|287|RemoveToRecycleBin|通过|通过|以专用 PNG 调用回收钩子，从系统回收站复制回测试目录，SHA-256 与原文件一致。未删用户文件。|
|288|IllusionSFW|跳过|待复验|待定位及复核|
|289|Unity Projectors|通过|通过|投影器工具验证真实投影器显隐、线框回调注册及临时对象清理。未评判线框画质。 F1 中文设置实显 1 项。|
|290|Studio Bust Adjuster|通过|通过|当前角色滑杆改至 0.35，读回并恢复。|
|291|GeBoPlugins（KKS翻译配套合集）|暂缓|待复验|待定位及复核|
|292|Studio Skin Color Control|通过|通过|临时角色主肤色修改、回读与恢复。|
|293|Pregnancy mod|暂缓|待复验|待定位及复核|
|294|KKPRim Controller|通过|通过|KKP 边缘光八项参数在 Unity 与材质编辑器中回读并恢复。 F1 中文设置实显 10 项。|
|295|Videoplate|通过|通过|修正可定位视频自动暂停落在中间帧的问题。24 fps 色块视频从红色第 0 帧起播，绿色第 32 帧暂停，单步到 33，停止回到 0。未验透明轨或网络流。 F1 中文实显 14 项。|
|296|Split Eyebrows Head 1.0 与 MaterialEditor|通过|通过|拆眉头模可独立调左右眉颜色，恢复原头模。首轮 Blink 越界 3 次，补丁复测未再出现。|
|297|Manual Piston Extravaganza|暂缓|待复验|待定位及复核|
|298|ShadowColorSwapper|通过|通过|阴影颜色替换保留已编辑项，强制替换可覆盖，结束后恢复。 F1 中文设置实显 6 项。|
|299|MakerCameraPresets|暂缓|待复验|待定位及复核|
|300|SaveCameraObjectFov|通过|通过|相机视角 1.0。两相机独立视角与主相机在保存、冷启动、切换后读回 17°、39°、20°。无独立界面，附中文说明。|
|301|ResetRotationFix|通过|通过|物件 FK 重置恢复默认 270.019775 度，未验 Shift 清零。 F1 中文实显 2 项。|
|302|后期参数保存|通过|通过|独立配置副本通过场景扩展保存、回载与冷读，饱和度 -17.5 生效。补版本号模板后标题和控件 4 项中文命中。未测完整场景跨进程回载。|
|303|MoreShopItems 2.1.2|暂缓|待复验|待定位及复核|
|304|StripTease2|暂缓|待复验|待定位及复核|
|305|ScreenshotPrenamer|暂缓|待复验|待定位及复核|
|306|ManageableHands|暂缓|待复验|待定位及复核|
|307|DollPosing|暂缓|待复验|待定位及复核|
|308|BetterFileSaving|暂缓|待复验|待定位及复核|
|309|StudioSoftBody 0.3.7（KK 实验参考）|跳过|待复验|待定位及复核|
|310|GALATEA Plus|暂缓|待复验|待定位及复核|
|311|换装碰撞绑定恢复|通过|通过|双人相反绑定、换装恢复、延迟覆盖后再恢复和清理均通过；直接捕获快照，未验完整场景读档。 F1 中文设置 2/2 已实显。|
|312|Keyframe Studio|跳过|待复验|待定位及复核|
|313|fast Timeline|跳过|待复验|待定位及复核|
|314|GIN LifeHacks|跳过|待复验|待定位及复核|
|315|KK2Blender|跳过|待复验|待定位及复核|
|316|VNGE MCP Bridge|暂缓|待复验|待定位及复核|
|317|GIN Toon Shaders|跳过|待复验|待定位及复核|
|318|Pixel8r|暂缓|待复验|待定位及复核|
|319|Advanced Normals to Roughness|暂缓|待复验|待定位及复核|
|320|Better Height to Normals|暂缓|待复验|待定位及复核|
|321|Better Edge Detect|暂缓|待复验|待定位及复核|
|322|Alpha Extract|暂缓|待复验|待定位及复核|
|323|Koikatsu 3DSE Mod Tools|暂缓|待复验|待定位及复核|
|324|Koikatsu Social Media Mockup|暂缓|待复验|待定位及复核|
|325|kk-snippets|暂缓|待复验|待定位及复核|
|326|Koikatu Card Viewer|暂缓|待复验|待定位及复核|
|327|骨骼编辑器缓存|暂缓|待复验|DBDE 2.0.0 仅获实验性支持。确认有可复现卡顿后，再比较缓存收益与换装后的刷新。|
|328|单侧衣装|暂缓|待复验|保留 #013 已验的单侧袜子功能。两个插件可改同一网格，替代方案需单独验证。|
|329|着色器空引用修复|通过|通过|新增着色器空引用保护，已挂接 SetFloatHook。对空对象写 TessMin 返回 false，未抛异常。|
|330|衣物透明材质重定向|暂缓|待复验|6,856 个包的注册清单均未找到 KKUTSclothes 或 KKUTSclothes_Tess。先补依赖，暂不装。|
|331|KKPE Canine Link|通过|通过|已安装联动和换头修复组件。实测 KKPE 牙齿覆盖驱动犬齿，独立覆盖优先，停止后清理。实测原生网格左右尖端索引 8 和 29，未测异常移植头模。 F1 中文实显 1 项。|
|332|StudioMCP Maker fork|暂缓|待复验|待定位及复核|
|333|KKBP Maps|跳过|待复验|待定位及复核|
|334|StudioTransformOrientation（世界／局部坐标切换）|通过|通过|世界与局部坐标切换 1.1.2。工具栏图标“局部”、父子轴向、移动撤销、选中染色和 F1 中文。|
|335|Studio Accessory Names|通过|通过|饰品槽名称，实装 1.1.0。加入丝带、显隐、移除及中文“槽位 02”恢复，原角色卡未写入。|
|336|Studio Misc Search|通过|通过|地图、背景、BGM、环境音、外部声音五路中文搜索。补齐 13 个原生环境音，核对筛选、清空和播放状态恢复。|
|337|Move Controller|通过|通过|现装 1.7.1.1 单件世界 X 移动和 15 度旋转通过，邻近物件未变。 F1 中文实显 2 项。|
|338|Koikatsu Card Texture Tool|暂缓|待复验|待定位及复核|
