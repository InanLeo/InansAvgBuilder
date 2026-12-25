# 金鱼 · Goldfish Syndrome 项目协作

这里是金鱼项目的 Unity 工程与 Git 根。先读[项目卡](Docs/Development/Project.md)和本次功能附近的代码及文档。用户当前要求与本仓库已有约定优先于通用建议。以本地实际版本为准，区分设计目标、现有实现和通过验收的内容。

## 金鱼的开发边界

- 安装、导入或更新官方编辑器包、CLI、MCP 等开发工具前，先说明名称、用途、作用范围和可能改动，征得用户同意。某次批准只覆盖当次列明的内容。已安装工具在获准任务内正常使用无需重复询问。
- 从 `Assets/Scenes/Main Menu.unity` 进入 `Game Scene`。沿现有 VisualNovelSO、对白队列、逻辑行、命令库和 uGUI 路由工作。保持脚本命令拼写、路径大小写、占位符和中英文本配对。
- Play 也可能写入仓库。保护 `Assets/Appdata/` 的存档、截图和 `Assets/gameData/` 的配置与图鉴。保留原有两套输入支持、播放重载、后台策略和手工制作内容。
- 按下表直接读取仓库中的项目版 `SKILL.md`。同名用户级文件可能有别的默认值。无需依赖技能自动发现或其它游戏目录。

| 任务 | 先读 |
| --- | --- |
| 日常修改、排查与评审 | [编码约定](Docs/Development/Skills/coding-rules/SKILL.md) |
| 项目背景、设计和试玩 | [项目上下文](Docs/Development/Skills/game-project-context/SKILL.md) · [开发分工](Docs/Development/Skills/game-development/SKILL.md) · [设计方法](Docs/Development/Skills/game-design/SKILL.md) |
| 系统、编辑器和工具连接 | [Unity 架构](Docs/Development/Skills/unity-game-architecture/SKILL.md) · [CLI 恢复](Docs/Development/Skills/unity-editor-cli-recovery/SKILL.md) |
| 对白推进、历史、菜单和桌面适配 | [输入验证](Docs/Development/Skills/unity-playmode-input-tests/SKILL.md) · [桌面](Docs/Development/Skills/pc-games/SKILL.md) |
| 立绘、背景、构图和导入 | [2D 层次](Docs/Development/Skills/2d-games/SKILL.md) · [美术方向](Docs/Development/Skills/game-art/SKILL.md) · [美术交付](Docs/Development/Skills/unity-art-workflow/SKILL.md) |
| 演出、转场和声音 | [动效](Docs/Development/Skills/unity-scene-tweens/SKILL.md) · [特效贴图](Docs/Development/Skills/unity-vfx-from-texture-pack/SKILL.md) · [声音](Docs/Development/Skills/game-audio/SKILL.md) |

## 接到任务时

- 先看版本控制状态与相关差异。保留其他人的修改、未保存场景和已在运行的游戏。按用户语言沟通，默认中文解释，代码和 API 名使用英文。
- 小改动直接做。较大系统先写清玩家意图、责任归属、数据流、Inspector 调节项、持久化、失败和验收办法。只问会影响方案且无法从项目判断的问题。
- 计划、设计稿、文档和只读审查直接进行。开始实现且有具体结果可测时，若当前任务没有测试选择和适用的长期偏好，只问一次「这次你希望我自动测试，还是由你手动测试？」等明确选择再运行测试。后续修改和重试沿用该选择。
- **自动**使用现有流程做最小有效检查。**手动**仅实施并交付场景、操作、预期及边界清单，不创建或运行自动测试、脚本验收、隔离检查、lint 或文档校验器，不装测试依赖。两种模式都可执行实际修改必需的保存和导入。附带编译不代表行为已验证。见 [验收](Docs/Development/Checks.md)。

## 开发和制作

- 先找到现有入口、状态写入者和生命周期。配置、可变运行数据与持久记录按实际需要分离。让表现读取规则结果，跨系统使用已有接口、事件或数据通道。不要为了套用模板新增并行框架、全局单例或程序集。
- 遵循相邻 C# 风格。新代码的命名、注释、内部诊断与测试用英文。面向中文策划和美术的标签、枚举显示名、菜单、提示、校验信息与工具说明使用中文。已有团队语言约定优先。玩家文案进入现有本地化或内容管线。
- 输入遵循既有设备和动作所有权，查看菜单、对白和玩法各自的路由。UI 栈、渲染管线、资源系统、音频与存档适配器沿用目标项目。插件安装记录只证明可用性，先查真实引用。
- 让人能在 Inspector、Prefab 和场景中找到调参入口。默认保留手工值、GUID、`.meta`、字段兼容、持久 ID 和路径引用。资产优先走 Editor API。工具提供撤销、正确脏标记、预览恢复与明确保存范围。生成器只写自己拥有的输出。详见 [制作与数据](Docs/Development/Authoring.md)。
- 热路径先测量再优化，避免无谓查找和分配。明确释放事件、材质、临时对象、异步请求和输入资源。对关闭域重载的项目关注静态状态重置与连续 Play。

## 工具与交付

- 文件系统用于代码和文档。支持的 Unity 项目优先通过 [Unity CLI 与 Pipeline](Docs/Development/UnityCLI.md) 操作 Editor。每次锁定当前 Unity 根，检查实际命令目录和参数。保护已有 Play 会话和日志，禁止因连接问题丢弃工作或重载场景。
- 按 [设计记录](Docs/Development/Design.md) 区分规则正确、手感和内容完成度。提交结果要说明改动位置、真实执行步骤、观察结果、遗留风险和未验收项。构建结果、独立程序冒烟和 Editor 验收分别写。
- 遵循 [版本控制](Docs/Development/VersionControl.md)。不自行提交、推送、迁移、升级无关依赖、清理共享缓存、上传日志或部署。退出时只还原本次改变的临时状态。
