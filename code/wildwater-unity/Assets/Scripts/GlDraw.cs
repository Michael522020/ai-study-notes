// ⚠️ 本文件已废弃，保留仅为记录一次踩坑。
//
// 【为什么废弃】GL immediate mode（GL.Begin / GL.Vertex / GL.Color）在**打包后的播放器**里
// 会**整个静默失效**：OnPostRender 照常触发、零报错、但一个像素都画不出来。
// 现象与「相机投影矩阵用错」「深度被裁掉」都一模一样，极难区分。
// 排查用的决定性实验：在同一次构建里同时用
//   ① GL.LoadPixelMatrix() 画红块   ② 相机投影画绿块
// 两者都不出现 —— 说明问题不在投影，而在 GL 这条路本身在播放器里失效。
//
// 【结论】2D 游戏改走 IMGUI（GUI.DrawTexture）：走引擎自己的 UI 管线，
// 不依赖任何内置着色器，打包不会被剔除。
// 现在的实现见 ShapeSprites.cs（程序化生成贴图）与 WorldRenderer.cs（IMGUI 绘制）。
//
// 【保留的教训】Unity 的 GL immediate mode 依赖内置着色器 "Hidden/Internal-Colored"，
// 它没有被任何材质引用时会在打包时被剔除；把它加进
// Graphics Settings → Always Included Shaders 理论上可以救回来，
// 但在本次的团结引擎构建里又撞上了 "Resources/tuanjie_builtin_extra" 写入失败，
// 所以最终选择换成 IMGUI —— **一条不依赖任何打包期资源的路，永远比依赖打包期配置的路稳。**

namespace Wildwater
{
    // 故意留空：没有任何类型，避免留下悬空引用。
    internal static class GlDrawDeprecated
    {
        internal const string Note =
            "GL immediate mode 在打包后静默失效；请改用 ShapeSprites + WorldRenderer（IMGUI 路线）。";
    }
}
