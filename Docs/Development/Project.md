# 金鱼 · Goldfish Syndrome

金鱼是用自研对白系统制作的 2D 单机视觉小说。Git 仓库根也是 Unity 工程根。以下为当前 Demo 的场景、代码和资源接线。发行平台、完整分支数量、时长、最低配置和帧预算待定。

[仓库协作](../../AGENTS.md) · [制作与数据](Authoring.md) · [设计与试玩](Design.md) · [验收路线](Checks.md) · [Unity CLI](UnityCLI.md) · [版本控制](VersionControl.md)

## 从主菜单到 Demo 结束

1. [构建场景表](../../ProjectSettings/EditorBuildSettings.asset)先启用 [Main Menu](<../../Assets/Scenes/Main Menu.unity>)，再启用 [Game Scene](<../../Assets/Scenes/Game Scene.unity>)。主菜单可选简中或 English。「新游戏」经 `MainMenu.ClickStartNewGame` 建立新档，淡出、保存偏好并切场。主菜单读档经 `MainMenu.LoadGame` 传入已有档案。
2. [VNManager](<../../Assets/_Main/Scripts/Core/VN System/VNManager.cs>) 在 `Awake` 建立变量链接，`Start` 时加载。新档读 [Visual Novel Configuration](<../../Assets/_Main/Configuration/Visual Novel Configuration.asset>) 的 `StartingFile`，经 `FileManager.ReadTextAsset` 建会话。旧档调用 `VNGameSave.Activate`。同一配置里的 `FlowChartChoice` 不控制这个新档入口。
3. 当前起点是 [Yuri event DEMO](<../../Assets/_Main/Resources/Dialogue Files/Yuri event DEMO.txt>)。英文读取同名的 [_eng 文件](<../../Assets/_Main/Resources/Dialogue Files/Yuri event DEMO_eng.txt>)。两套文本的 `Load` 依次转到 `Tsumugi Dream DEMO`、`Honda event DEMO`、`Natasha Dream DEMO`。末尾 `Mainsecene()` 调用 `VNMenuManager.OnDemoFinish`，提供返回主页或退出的选择。保持既有脚本命令拼写。
4. 玩家可逐句推进、自动阅读、跳读或暂时回看。优先防止漏读、一次输入跨过多句、重放副作用和丢失进度。选项、条件和变量运算另有[分支样例](<../../Assets/_Main/Resources/Dialogue Files/testing/Load2.txt>)，单独验收。

## 谁改变状态

| 入口 | 责任和读回位置 |
| --- | --- |
| 键盘与鼠标 | [VisualNovel Input](<../../Assets/_Main/Input/VisualNovel Input.inputactions>) 的 `General` 由 `PlayerInputManager` 订阅。Space 或 Enter 触发 `Next`，左右键回看和前进，反引号切换历史列表。游戏场景的点击回调也进入 `DialogueSystem.OnUserPrompt_next`。检查 uGUI 的 EventSystem、按钮焦点与遮罩。 |
| 对白推进 | [ConversationManager](../../Assets/_Main/Scripts/Core/Dialogue/Managers/ConversationManager.cs) 持有队列和输入等待。`DialogueParser` 解析行，`TextArchitect` 显字。显字中推进会先加速或补完，等待输入时才继续。`AutoReader` 走系统推进，用户主动推进会停掉自动阅读。 |
| 分支 | [LL_Choice](../../Assets/_Main/Scripts/Core/LogicalLines/Types/LL_Choice.cs) 等待 `ChoicePanel` 选择，按 `lastDecision.answerIndex` 调整父会话进度并把所选子会话排到队首。`LL_Operator` 改 `VariableStore`，`LL_Condition` 读取条件。`VNDatabaseLinkSetup` 绑定 `VN.mainCharName`。 |
| 演出 | [命令注册目录](../../Assets/_Main/Scripts/Core/Conmmands/Database/Extensions)对应 `CommandManager`。背景、视频和遮罩看 `GraphicPanelManager` 与 `GraphicObject`，立绘看 `CharacterManager` 与 `CharacterHighlighter`，声音看 `AudioManager`、`AudioChannel` 和 `Main.mixer`。 |
| 回看 | `HistoryManager` 在 `onClear` 捕获对白、角色、声音和图层，最多保留 100 条。`HistoryNavigation` 暂存当前画面并临时接管推进。回看与恢复槽位的状态范围不同。 |
| 存档 | [VNGameSave](<../../Assets/_Main/Scripts/Core/VN System/VNGameSave.cs>) 保存当前快照、历史、会话与变量并生成截图。`SaveLoadSlot` 分主菜单切场与游戏内直接激活两条读档路径。填充列表会调用 `Load(..., false)`，注意它仍会设置 `activeFile`。 |

**保护已存进度。** [FilePaths](../../Assets/_Main/Scripts/Core/IO/FilePaths.cs) 在 Editor 把槽位写入 `Assets/Appdata/Save Files/`（`.vns` 和 `.jpg`），独立程序写入 `Application.persistentDataPath/appdata/Save Files/`。偏好和图鉴另用 `Application.dataPath/gameData/`，对应 `vnconfig.cfg` 和 `gallery.vng`。Editor 里已有受 Git 跟踪的数据，开始游戏或退出 Play 也可能写配置。独立包需单独核对可写性。

## 工程基线

| 项目 | 当前事实 |
| --- | --- |
| 版本与平台 | [Unity 6000.3.8f1](../../ProjectSettings/ProjectVersion.txt)。编辑器为桌面目标，默认 1920 × 1080。优先检查键鼠、窗口缩放和失焦恢复。 |
| 表现 | [包锁](../../Packages/packages-lock.json)记录 URP 17.3.0、uGUI 2.0.0、Input System 1.18.0、Localization 1.5.8、Addressables 2.8.1。对白用 TMP，动效含 DOTween，音频走 Unity。剧情文本与媒体有 `Resources` 路径依赖。 |
| 渲染 | [GraphicsSettings](../../ProjectSettings/GraphicsSettings.asset) 默认指向 `Assets/_Main/URP/` 下的 URP 资产及 2D Renderer。[QualitySettings](../../ProjectSettings/QualitySettings.asset) 中 Standalone 默认 Ultra 另有覆盖引用，先核实对应资产是否解析和实际渲染器。 |
| 输入与生命周期 | `activeInputHandler = 2`，保留新旧输入。`runInBackground = 0`，`m_EnterPlayModeOptionsEnabled = 0`。自定义重载选项当前未启用。改变前先验证静态实例、事件及本地化能连续初始化两轮。 |
| 工具 | [包清单](../../Packages/manifest.json)含 Unity Pipeline，Test Framework 为间接依赖。主体脚本在 `Assets/_Main/Scripts/Core/`，编辑器样例在 `Assets/_Testing/Scripts/Editor/`。沿用相邻命名和序列化字段，保留源文件编码。 |

## 采用范围

- 六项基础方法和八项专项从[仓库入口](../../AGENTS.md)按任务读取。桌面和输入对应设备与焦点。2D、美术方向、美术交付对应背景、立绘和 UI。声音、动效和纹理特效对应音轨、淡入淡出与转场遮罩。
- 现阶段未启用 3D 玩法、模型图标、移动、Web、XR、多人、Steam Deck 部署、外部素材包抽取及调试菜单 CLI。已有类型名或 Unity 平台模块不足以证明需要这些流程。
- 2026-12-24 接入通用开发约定。保留原工程的输入、渲染、资源、场景和存档方式。以后添加编辑器包、CLI 或 MCP 前先征得用户同意。技术栈或正式入口变化时同步更新本页。
