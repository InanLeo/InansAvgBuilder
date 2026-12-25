# Unity CLI 与 Pipeline 接入手册

## 金鱼的使用顺序

**已安装的工程包为 `com.unity.pipeline@1.1.0`。** 以本地 [manifest](../../Packages/manifest.json) 和[包锁](../../Packages/packages-lock.json)为准。Unity 6000.3.8f1 对该版本完成了编译与服务启动。1.2.0 在 `RuntimeHitTest.cs` 访问 `PanelSettings.renderMode` 和 `PanelRenderMode` 时出现 CS1061、CS0122。更换 Editor 或升级包时重新验证。不要直接修补 PackageCache。

1. 在金鱼工程根确认 `unity --version` 能运行。若 Windows 应用别名或程序文件被拒绝，区分文件版本与实际执行结果。不要据此判断电脑未安装 CLI。
2. 已有包走第 1、3 节。第一次只读查询先核对项目路径、版本、编译与 Console。保留已打开场景、既有 Play、后台运行和 Console 内容。检查实际工作副本，禁止把命令发到其他 Unity 项目。
3. CLI 无法启动时，可核对 Editor 的 Package Manager、Console 和 `Editor.log` 中的编译与 `[Pipeline] Pipeline started` 记录。`Library/Pipeline/.unity-pipeline-port` 的路径、版本、进程和心跳只能证明该实例发布了信息。不要打印、复制或提交包含访问令牌的描述文件。实际连接需正确实例返回状态。
4. 项目使用者要求每次新增或升级编辑包、CLI 或 MCP 前先征得同意。已有依赖优先复用，安装范例仅供缺失时参考。验证连接不需要启动游戏。

把接入拆成四层，缺一层只处理该层。先核对目标仓库的权限和版本。下列命令按步骤选择，不能整页粘贴执行。示例采用 PowerShell 7，macOS 或 Linux 也可用已安装的 pwsh。使用其他 shell 时保持项目路径为一个参数。

| 层 | 作用域 | 怎么确定可用 |
| --- | --- | --- |
| Unity CLI | 当前机器与用户 | 能执行 `unity --version`，确认为 CLI，记录真实版本 |
| Unity agent plugin | 当前客户端 | 查看客户端已加载的 Unity 入口和命令说明。它不等同于工程依赖 |
| `com.unity.pipeline` | 当前 Unity 工程 | 看 manifest、lock、已解析包与 Editor 实际导入状态 |
| 当前 Editor | 当前工作副本 | 状态返回的项目路径和版本匹配，能查到该实例提供的命令 |

## 1　只读盘点

从目标 Unity 根执行。找不到工程标志就停在定位步骤，不推断要新建工程。第一段只读磁盘，不要求打开 Unity。

```powershell
$project = (Resolve-Path -LiteralPath '.').ProviderPath
foreach ($part in @('Assets', 'Packages/manifest.json', 'ProjectSettings/ProjectVersion.txt')) {
    if (-not (Test-Path -LiteralPath (Join-Path $project $part))) {
        throw "Unity project marker missing: $part"
    }
}
Get-Content -LiteralPath 'ProjectSettings/ProjectVersion.txt' -Encoding UTF8
foreach ($path in @('Packages/manifest.json', 'Packages/packages-lock.json')) {
    if (Test-Path -LiteralPath $path) {
        $deps = (Get-Content -LiteralPath $path -Raw -Encoding UTF8 | ConvertFrom-Json).dependencies
        $deps.PSObject.Properties | Where-Object {
            $_.Name -in @('com.unity.pipeline', 'com.unity.inputsystem', 'com.unity.test-framework',
                'com.unity.render-pipelines.universal', 'com.unity.render-pipelines.high-definition',
                'com.unity.localization', 'com.unity.ugui')
        } | ForEach-Object {
            $version = if ($_.Value -is [string]) { $_.Value } else { $_.Value.version }
            if ($version -notmatch '^[0-9]+\.[0-9]+\.[0-9]+[-+.a-zA-Z0-9]*$') { $version = 'inspect locally' }
            [pscustomobject]@{ File = $path; Package = $_.Name; Version = $version }
        }
    }
}
Get-Command -Name unity -CommandType Application -All -ErrorAction SilentlyContinue
```

检查 `Packages` 内嵌包、`Assets/Plugins`、实际程序集引用和渲染配置。项目里可能有多个同名程序。检查解析到的是 CLI 后再运行版本命令。不得把 Unity Editor 可执行文件当成 CLI。网络受限时更新检查可单独标记为未知。

```powershell
unity --version
unity self-update --check --format json
```

## 2　仅在缺失、兼容且获准时补齐

- CLI 不能调用先核对 PATH、应用别名、安装位置和权限。在新机器按 [Unity 的安装说明](https://docs.unity.com/en-us/unity-cli/use-unity-cli) 选择对应系统的官方安装方式，重新打开终端确认版本。不要搬运可执行文件、令牌或另一个用户的全局配置。
- 若客户端已有官方 Unity 入口，直接用本机说明。缺失时，先看 `unity setup codex --help`。支持时用 `unity setup codex --dry-run` 预览，仅在明确需要安装到用户环境时用 `unity setup codex`。也可按 [官方插件说明](https://github.com/Unity-Technologies/unity-agent-plugin) 安装。选一种方式即可，下一次会话核对是否加载。只查说明时优先用本机支持的 `unity skill show --skill unity-cli` 或 `unity skill show --skill unity-pipeline`。
- 工程缺包时，先确认目标 Editor 与包兼容、现有包策略允许，查看 `unity pipeline install --help`。缺少授权时列出建议和影响，继续其他工作。已装时跳过，不能为了匹配参考工程强制降级或升级。旧版 Unity 或不支持该包时保留现有工具链。
- 执行安装前必须核对 `$project` 和修改范围。安装可能写入工程依赖及本机助手配置。若只获准改项目，先核对当前版本的 `--no-skill` 等选项或用团队允许的包管理流程。需要登录时由用户在本机完成。不要复制账号、密钥或认证缓存。

在当前 Editor 版本重建环境时优先由 Unity Package Manager 解析仓库已有的清单与锁文件。若确实要补包且已获准，使用 Package Manager 的按名称安装，名称填 `com.unity.pipeline`，版本填 `1.1.0`。不带版本的安装请求在本项目曾解析到不兼容的 1.2.0。

导入后检查 manifest 与锁文件的实际差异、直接和间接依赖，保留原有自定义源。若需回退，仅逆向本次修改，由目标包管理器重新解析，保留其他人的更改。安装说明见 [Unity Pipeline](https://docs.unity.com/en-us/unity-cli/unity-pipeline/unity-pipeline-package)。

## 3　定位 Editor 和发现命令

只在需要连接时操作，优先复用已开的正确实例。以下示例假设从官方 CLI 工作流调用，因此使用对应的 `--caller` 与 `--skill` 标签。其他调用场景按实际来源和安装版本填写，不能伪造调用来源。

```powershell
unity status --project-path "$project" --format json
```

先核对返回的实例路径、版本和状态。路径不对应、Editor 未启动、Safe Mode 或实例有歧义时停止有副作用的操作。确认是正常导入或域重载时才有限等待。

```powershell
unity status --until-ready --timeout 60 --project-path "$project" --format json
```

使用当前目录返回的 `kind`、`invoke` 和参数帮助。未搜到 Pipeline 命令时检查 Editor 是否真的参与了搜索。禁止把搜索结果作为字符串直接执行。

```powershell
unity command --project-path "$project" --query "console|editor status|recompile" --caller plugin --skill unity-cli --format json
unity command --project-path "$project" --query "test run|playmode|capture|script run" --caller plugin --skill unity-cli --format json
```

以下命令名已与 Pipeline 1.1.0 随包文档核对。以当前实例返回的命令为准。先留存日志 `cursor`、`session` 和原有错误计数，再检查编译、导入、Play 和根路径。不要清空 Console。

```powershell
unity command console status --project-path "$project" --caller plugin --skill unity-pipeline --format json
unity command editor status --project-path "$project" --caller plugin --skill unity-pipeline --format json
```

后续只看本次新增错误。把上一次结果的 `cursor` 和 `session` 分别赋给 `$cursor` 和 `$session`。若 `reset` 为真，重新记录起点，不能把返回的旧日志都归于本次。

```powershell
unity command console get --project-path "$project" --caller plugin --skill unity-pipeline --format json -- --since "$cursor" --since-session "$session" --level error --tail 50
```

## 4　修改后的验证

只有需要真实导入或选择了相应自动检查时才操作。手动模式不主动跑额外编译、测试或脚本。现有 Play 会话由用户控制。先用当前帮助核对参数分隔符和刷新语义，新脚本必须确实被 AssetDatabase 发现。

```powershell
unity command script recompile --project-path "$project" --caller plugin --skill unity-pipeline --format json
unity command script recompile_status --project-path "$project" --caller plugin --skill unity-pipeline --format json
```

首条命令触发编译。记录返回的 `id`，有并发编译时用 `recompile_status` 的 `--id` 查询对应请求。等待 `completed` 或 `up_to_date`，同时核对 `failed` 和 `compilationFailed` 为假，再看日志增量。若当前 CLI 提供能等待完成的 `unity recompile`，先查帮助，选择一种编译路径即可。导入期间短暂断连用有限等待。持续异常看[连接恢复](Skills/unity-editor-cli-recovery/SKILL.md)。

| 想验证什么 | 先查什么 | 通过标准 |
| --- | --- | --- |
| 规则或序列化 | `test run`、现有 Edit Mode 入口 | 筛选实际命中用例，核对结果、失败和跳过数 |
| 输入／Play | `test run`、`editor.playmode`、`editor status` | 核对异步参数和最终结果。帧或状态推进，真实路由和断言生效 |
| 界面与画面 | `capture`，包括 Game View 及输出路径 | 输出到项目外或自有临时目录，实际查看目标帧，区分相机与含 Overlay 的画面 |
| 一次性读回 | `script eval`、`script run` 或项目已有命令 | 先审查调用和副作用，长片段从文件传入，读回实际目标值 |
| 构建 | 当前 CLI 的 build 帮助、现有构建入口 | 确认模块、配置、场景及内容准备，另验独立程序 |

结束时再读 Console，对照起点归因。只停止自己启动的 Play，恢复本次临时状态。连接不上时写清失败发生在哪一层，静态检查的结论单列。

## 5　CLI、MCP 与现有脚本

有 shell 且 CLI 能覆盖时优先使用 CLI。客户端只有 MCP 时先核对已连接工具、项目绑定及提供的具体能力，使用同样的读回与恢复原则。不要自动新增第二个桥、复制服务器配置、暴露令牌或虚构使用比例。已有专用脚本适合批量或高复现任务，先查它会不会导出、覆盖或切场。
