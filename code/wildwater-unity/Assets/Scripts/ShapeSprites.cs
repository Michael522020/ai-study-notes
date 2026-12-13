using System.Collections.Generic;
using UnityEngine;

namespace Wildwater
{
    /// <summary>一个多边形贴图 + 它相对形状原点的偏移。</summary>
    public class PolySprite
    {
        public Texture2D Tex;
        public float MinX, MinY, MaxX, MaxY;   // 形状局部坐标下的包围盒
        public float Pad;                        // 贴图四周留的余量
    }

    /// <summary>
    /// 程序化生成贴图，供 IMGUI 绘制。
    /// **全部只生成一次并缓存** —— IMGUI 每帧只是贴图，没有逐像素开销。
    /// </summary>
    public static class ShapeSprites
    {
        private static Texture2D _circle, _ring, _background;
        private static readonly Dictionary<string, PolySprite> _polys = new Dictionary<string, PolySprite>();

        // ── 圆形 ────────────────────────────────────────────────
        public static Texture2D Circle(int radius)
        {
            if (_circle != null) return _circle;
            int size = radius * 2 + 2;
            _circle = Make(size, size, (x, y) =>
            {
                float dx = x - size * 0.5f, dy = y - size * 0.5f;
                return dx * dx + dy * dy <= radius * radius;
            });
            return _circle;
        }

        public static Texture2D Ring(int radius, int thickness)
        {
            if (_ring != null) return _ring;
            int size = radius * 2 + 2;
            float outer = radius * radius, inner = (radius - thickness) * (radius - thickness);
            _ring = Make(size, size, (x, y) =>
            {
                float dx = x - size * 0.5f, dy = y - size * 0.5f;
                float d2 = dx * dx + dy * dy;
                return d2 <= outer && d2 >= inner;
            });
            return _ring;
        }

        /// <summary>实心小方块（洋流箭头 / 细条用）。</summary>
        public static Texture2D Solid()
        {
            if (_circle == null) Circle(4);
            return _circle;
        }

        // ── 多边形 ──────────────────────────────────────────────
        public static PolySprite Polygon(string key, Vector2[] pts, int pad = 4)
        {
            PolySprite cached;
            if (_polys.TryGetValue(key, out cached) && cached != null) return cached;

            float minX = float.MaxValue, minY = float.MaxValue;
            float maxX = float.MinValue, maxY = float.MinValue;
            for (int i = 0; i < pts.Length; i++)
            {
                minX = Mathf.Min(minX, pts[i].x); maxX = Mathf.Max(maxX, pts[i].x);
                minY = Mathf.Min(minY, pts[i].y); maxY = Mathf.Max(maxY, pts[i].y);
            }
            int w = Mathf.CeilToInt(maxX - minX) + pad * 2;
            int h = Mathf.CeilToInt(maxY - minY) + pad * 2;

            var tex = Make(w, h, (x, y) =>
            {
                float lx = x - pad + minX;
                float ly = y - pad + minY;
                return Inside(pts, lx, ly);
            });

            var sprite = new PolySprite
            {
                Tex = tex, MinX = minX, MinY = minY, MaxX = maxX, MaxY = maxY, Pad = pad,
            };
            _polys[key] = sprite;
            return sprite;
        }

        private static bool Inside(Vector2[] poly, float x, float y)
        {
            bool inside = false;
            int j = poly.Length - 1;
            for (int i = 0; i < poly.Length; i++)
            {
                if (((poly[i].y > y) != (poly[j].y > y)) &&
                    (x < (poly[j].x - poly[i].x) * (y - poly[i].y) / (poly[j].y - poly[i].y) + poly[i].x))
                {
                    inside = !inside;
                }
                j = i;
            }
            return inside;
        }

        // ── 背景（波纹带，一次性烘焙成整张世界大小的贴图） ──────
        public static Texture2D Background(int worldW, int worldH)
        {
            if (_background != null) return _background;
            int step = 4;                                   // 每 4 像素采一次，省内存
            int w = worldW / step, h = worldH / step;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float wy = y * step;
                    float wx = x * step;
                    // 底色 + 随深度变亮的横向波纹带
                    float t = wy / worldH;
                    float wave = Mathf.Sin(wy * 0.11f + wx * 0.009f) * 0.5f
                               + Mathf.Sin(wy * 0.061f + wx * 0.021f) * 0.3f;
                    float band = Mathf.Clamp01(0.5f + wave * 0.5f);
                    Color c = new Color(
                        0.055f + 0.055f * t + 0.030f * band,
                        0.180f + 0.130f * t + 0.060f * band,
                        0.290f + 0.160f * t + 0.090f * band, 1f);
                    px[y * w + x] = c;
                }
            }
            tex.SetPixels32(px);
            tex.Apply();
            _background = tex;
            return tex;
        }

        // ── 工具 ────────────────────────────────────────────────
        private static Texture2D Make(int w, int h, System.Func<float, float, bool> inside)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    px[y * w + x] = inside(x, y)
                        ? new Color32(255, 255, 255, 255)
                        : new Color32(0, 0, 0, 0);
                }
            }
            tex.SetPixels32(px);
            tex.Apply();
            tex.filterMode = FilterMode.Bilinear;
            return tex;
        }
    }
}
