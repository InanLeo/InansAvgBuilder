# Unity 版本控制与可恢复交付

## 金鱼当前约定

- Git 根与 Unity 根一致。`EditorSettings.asset` 的 `m_SerializationMode = 2`，`VersionControlSettings.asset` 为 `Visible Meta Files`。资源与 `.meta` 成对处理。保留当前 `.gitignore`，不隐藏既有未追踪文件。
- `Assets/Appdata/` 和 `Assets/gameData/vnconfig.cfg` 下已有纳入版本管理的文件。进 Play 前先记录变更和受影响文件，退出后单列进度与偏好差异。不得用整目录还原来清理试玩。
- 接入时 Git LFS 可用，但 `git lfs ls-files` 为空。抽查场景、Prefab、视频及 URP 资产，均未指定合并驱动或筛选器。未发现已配置的 `merge.unityyamlmerge.driver`。不改 hooks、历史、属性或全局 Git 设置。
- 回退本次开发环境时只移除本次新增且未被后续编辑的 `AGENTS.md` 与本目录下的指南。需要撤回 Pipeline 时，在没有后续依赖的前提下用 Package Manager 移除该包，并核对包清单与锁文件的变更。保留接入前已有的升级内容，不把两个文件整体还原到 HEAD。

如果目标项目用 UVCS、Perforce 或其他工具，沿用对应的锁定、提交和合并方式。以下为 Git 项目的检查方法。

## 修改前后

```powershell
git rev-parse --show-toplevel
git status --short --branch
git diff --stat
git diff --cached --stat
```

仓库根与 Unity 根分开判断。新工程保持可见元数据，确认序列化方式和团队约定。现有项目改序列化方式可能带来大面积差异，不随接入顺手改变。移动、删除和新建资源检查对应 `.meta`，移动优先经 Editor。合并后回看 GUID、fileID、Prefab 覆盖和手工内容。

## SmartMerge 与 LFS 分开确认

- **共享规则**存放在项目的属性文件。只给实际文本格式的 Unity YAML 使用约定的合并规则。二进制资产另行处理。机器上的工具路径不写进共享文件。
- **本地配置**核对目标 Editor 的确切版本、UnityYAMLMerge 实际位置、已有合并驱动、hooks 及团队策略。已有不同配置时保留并报告。只在需要与授权范围内初始化本 clone，配置以后验证真实合并行为。
- **大资产**按团队容量、文件类型、大小与修改频率决定。LFS 筛选规则和已经跟踪的对象是两回事。不要为了安装模板执行全量迁移、重写历史或批量重新规范化。

```powershell
git config --local --get merge.unityyamlmerge.driver
git config --get core.hooksPath
git lfs version
git lfs track
git lfs ls-files
```

在当前 Unity 根可选取真实文件查看属性。没有目标文件就跳过。避免将上面输出中的机器路径写入共享文档。

```powershell
$sample = Get-ChildItem -LiteralPath 'Assets' -File -Recurse -Filter '*.prefab' | Select-Object -First 1
if ($sample) {
    $relative = Resolve-Path -Relative -LiteralPath $sample.FullName
    git check-attr merge eol filter diff -- "$relative"
}
```

冲突先确认改动范围与对象归属，再处理同一对象的冲突。不要整份选一边。需要回退时只还原本次的文件或字段，保留用户已有工作，复核差异。只在用户明确要求时提交或推送。提交按能独立理解和回退的功能组织，源码、调参、必要资产与元数据、测试及文档放在一起。

参考 [Unity Smart Merge](https://docs.unity.com/en-us/engine/6000.3/manual/get-started/project-configuration/version-control/smart-merge) 与 [Git 属性](https://git-scm.com/docs/gitattributes)。
