---
name: unity-vfx-from-texture-pack
description: "核对金鱼的背景切换、遮罩贴图、视频转场和资源释放。"
---

# 用现有纹理制作可恢复的转场

从脚本的 `SetLayerMedia` 或 `ClearLayerMedia` 追到 `CDM_DatabaseExtension_GraphicPanels`。查图层、立即切换参数 `-i`、遮罩参数 `-b` 和速度。只有非立即切换且遮罩名非空时才会按 `FilePaths.resources_blendTextures` 读入贴图。素材在 [Transition Effects](<../../../../Assets/_Main/Resources/Graphics/Transition Effects>)。

1. 固定前后两幅真实背景，只改一个遮罩。检查通道、方向、边缘、暗部和演出结束时的画面。确认没有遮住对白和选项。
2. 核对 `GraphicObject` 中的 `_BlendTex`、`_Blend` 与透明度。区分共享和实例材质。视频另查 `VideoPlayer`、`RenderTexture` 的分配和释放，覆盖跳读、打断、回看及退出。
3. 先看实际速度，再用可逆慢放查帧序。对比高密度实例的透明叠加、GPU 成本、分配与上限。在构建中核对变体。
4. 仅对重复内容考虑生成器。内部 API 必须核对确切版本，先做可撤销样例，保留人工修改。
