---
name: 2d-games
description: "处理金鱼的 2D 立绘、背景、构图、分辨率与 UI 叠层。"
---

# 2D 构图与画面层次

从 Game View 实际构图检查。先分清 Sprite、Canvas 上的 Image 或 RawImage、相机与渲染器。对比源图尺寸、裁切、Pivot、锚点、Canvas 缩放和相机视口。仅在使用世界坐标的精灵上核对 PPU。

- 从 GraphicPanel、GraphicLayer 和 GraphicObject 核对背景层、视频、转场材质与特写。再查角色图层、说话人高亮、姓名、对白和选项的显示顺序。
- 区分 Canvas 排序、同级顺序、透明度与射线阻挡。透明遮罩和淡出按钮也可能接走推进点击。用实际 EventSystem 路由定位。
- 固定同一脚本行和语言，比较 1920 × 1080 与窄窗口下的主体裁切、文字换行、按钮热区。重进、回看、转场中断时检查旧层是否残留。
