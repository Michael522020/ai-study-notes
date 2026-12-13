using UnityEngine;

namespace Wildwater
{
    /// <summary>
    /// 把 GameSim 的状态用 **IMGUI** 画出来。
    ///
    /// 为什么不用 GL immediate mode：它在打包后会因为内置着色器被剔除而**整个静默失效**
    /// （OnPostRender 照常触发、一条报错都没有、但一个像素都画不出来）。
    /// IMGUI 没有这个问题 —— 它走的是引擎自己的 UI 管线，贴图即生成即用。
    /// </summary>
    public static class WorldRenderer
    {
        // 玩家 / 鲨鱼 / 珍珠的形状（局部坐标，原点在形状中心）
        private static readonly Vector2[] BoatHull =
        {
            new Vector2(27f, 0f), new Vector2(8f, -12f), new Vector2(-12f, -10f),
            new Vector2(-21f, 0f), new Vector2(-12f, 10f), new Vector2(8f, 12f),
        };
        private static readonly Vector2[] BoatCabin =
        {
            new Vector2(6f, 0f), new Vector2(-4f, -7f), new Vector2(-13f, 0f), new Vector2(-4f, 7f),
        };
        private static readonly Vector2[] BoatSpray =
        {
            new Vector2(-16f, -6f), new Vector2(-30f, -14f), new Vector2(-24f, 0f),
            new Vector2(-30f, 14f), new Vector2(-16f, 6f),
        };
        private static readonly Vector2[] SharkBody =
        {
            new Vector2(31f, 0f), new Vector2(12f, -14f), new Vector2(-12f, -11f),
            new Vector2(-21f, 0f), new Vector2(-12f, 11f), new Vector2(12f, 14f),
        };
        private static readonly Vector2[] SharkBelly =
        {
            new Vector2(14f, 1f), new Vector2(4f, -5f), new Vector2(-6f, -3f),
            new Vector2(-6f, 3f), new Vector2(4f, 5f),
        };
        private static readonly Vector2[] SharkFin =
        {
            new Vector2(2f, -11f), new Vector2(-8f, -24f), new Vector2(12f, -12f),
        };
        private static readonly Vector2[] SharkTail =
        {
            new Vector2(-17f, -8f), new Vector2(-27f, -2f), new Vector2(-17f, 8f),
        };
        private static readonly Vector2[] Chevron =
        {
            new Vector2(12f, 0f), new Vector2(-8f, 9f), new Vector2(-4f, 0f), new Vector2(-8f, -9f),
        };

        private static Color DeepWater => new Color(0.043f, 0.165f, 0.271f, 1f);

        /// <summary>在 IMGUI 阶段绘制整个世界。camX/camY 是相机在世界里的位置。</summary>
        public static void DrawGui(GameSim sim, float camX, float camY)
        {
            float scale = Screen.height / 720f;

            // 背景（整张世界大小的贴图，按相机偏移取 UV）
            DrawBackground(sim, camX, camY, scale);

            DrawCurrents(sim, camX, camY, scale);
            DrawPearls(sim, camX, camY, scale);
            DrawSharks(sim, camX, camY, scale);
            DrawPlayer(sim, camX, camY, scale);
        }

        // ── 背景 ────────────────────────────────────────────────
        private static void DrawBackground(GameSim sim, float camX, float camY, float scale)
        {
            var tex = ShapeSprites.Background((int)GameSim.WorldW, (int)GameSim.WorldH);
            // 背景贴图是世界尺寸，按每 4 像素一格的压缩比换算
            const float step = 4f;
            float u0 = camX * scale / step;
            float v0 = camY * scale / step;
            float uw = Screen.width / step;
            float vh = Screen.height / step;
            // IMGUI 的 y 向下、V 轴向上，所以 v 要翻转
            var uv = new Rect(u0, tex.height - v0 - vh, uw, vh);
            var old = GUI.color;
            GUI.color = Color.white;
            GUI.DrawTextureWithTexCoords(new Rect(0, 0, Screen.width, Screen.height), tex, uv);
            GUI.color = old;
        }

        // ── 洋流 ────────────────────────────────────────────────
        private static void DrawCurrents(GameSim sim, float camX, float camY, float scale)
        {
            var chev = ShapeSprites.Polygon("chevron", Chevron, 2);
            foreach (var c in sim.Currents)
            {
                Rect r = c.Area;
                var screen = new Rect(
                    (r.xMin - camX) * scale + Screen.width * 0.5f,
                    Screen.height * 0.5f - (r.yMax - camY) * scale,
                    r.width * scale, r.height * scale);

                var old = GUI.color;
                GUI.color = new Color(0.30f, 0.85f, 0.95f, 0.10f);
                GUI.DrawTexture(screen, Texture2D.whiteTexture);
                GUI.color = new Color(0.45f, 0.95f, 1f, 0.35f);
                DrawOutline(screen, 2f * scale);

                // 流向箭头（滚动）
                bool horizontal = Mathf.Abs(c.Dir.x) > Mathf.Abs(c.Dir.y);
                float along = horizontal ? r.width : r.height;
                float spacing = 110f;
                int count = Mathf.Max(1, (int)(along / spacing));
                for (int i = 0; i < count; i++)
                {
                    float s = Mathf.Repeat(sim.Elapsed * 70f + i * spacing, along);
                    Vector2 world = horizontal
                        ? new Vector2(r.xMin + s, r.center.y)
                        : new Vector2(r.center.x, r.yMin + s);
                    Vector2 sc = ToScreen(world, camX, camY, scale);
                    float ang = Mathf.Atan2(-c.Dir.y, c.Dir.x) * Mathf.Rad2Deg;
                    GUI.color = new Color(0.55f, 0.96f, 1f, 0.55f);
                    DrawPolySprite(chev, sc, ang, 1f * scale);
                }
                GUI.color = old;
            }

            // 世界边界
            GUI.color = new Color(0.35f, 0.70f, 0.90f, 0.45f);
            Rect border = new Rect(
                -camX * scale + Screen.width * 0.5f,
                Screen.height * 0.5f - (GameSim.WorldH - camY) * scale,
                GameSim.WorldW * scale, GameSim.WorldH * scale);
            DrawOutline(border, 4f * scale);
            GUI.color = Color.white;
        }

        // ── 珍珠 ────────────────────────────────────────────────
        private static void DrawPearls(GameSim sim, float camX, float camY, float scale)
        {
            var circle = ShapeSprites.Circle(16);
            var inner = ShapeSprites.Circle(8);
            foreach (var p in sim.Pearls)
            {
                if (!p.Alive) continue;
                Vector2 sc = ToScreen(p.Pos, camX, camY, scale);
                float pulse = 0.75f + 0.25f * Mathf.Sin(p.Bob);
                var old = GUI.color;
                GUI.color = p.Golden ? new Color(1f, 0.86f, 0.42f) : new Color(0.93f, 0.99f, 1f);
                float r = (8f + 9f * pulse) * scale;
                GUI.DrawTexture(new Rect(sc.x - r, sc.y - r, r * 2f, r * 2f), circle);
                GUI.color = Color.white;
                float r2 = 8f * scale;
                GUI.DrawTexture(new Rect(sc.x - r2, sc.y - r2, r2 * 2f, r2 * 2f), inner);
                GUI.color = old;
            }
        }

        // ── 鲨鱼 ────────────────────────────────────────────────
        private static void DrawSharks(GameSim sim, float camX, float camY, float scale)
        {
            var body = ShapeSprites.Polygon("shark_body", SharkBody);
            var belly = ShapeSprites.Polygon("shark_belly", SharkBelly);
            var fin = ShapeSprites.Polygon("shark_fin", SharkFin);
            var tail = ShapeSprites.Polygon("shark_tail", SharkTail);
            var eye = ShapeSprites.Circle(4);
            var ring = ShapeSprites.Ring(29, 3);

            var old = GUI.color;
            foreach (var s in sim.Sharks)
            {
                Vector2 sc = ToScreen(s.Pos, camX, camY, scale);
                float ang = -s.Heading * Mathf.Rad2Deg;   // IMGUI 的 y 向下，角度要取反

                float wag = Mathf.Sin(s.TailPhase) * 9f;
                // 尾巴形状按摆动量化成少量几个变体缓存（否则每帧都会新建贴图）
                var tailPts = new Vector2[SharkTail.Length];
                for (int i = 0; i < SharkTail.Length; i++)
                {
                    tailPts[i] = SharkTail[i];
                    if (i == 1) tailPts[i].y -= wag;
                    if (i == 2) tailPts[i].y += wag;
                }
                int variant = Mathf.Abs(Mathf.RoundToInt(wag)) % 6;
                var tailSprite = ShapeSprites.Polygon("shark_tail_" + variant, tailPts);

                GUI.color = new Color(0.17f, 0.24f, 0.31f);
                DrawPolySprite(tailSprite, sc, ang, scale);
                GUI.color = new Color(0.24f, 0.32f, 0.40f);
                DrawPolySprite(fin, sc, ang, scale);
                GUI.color = new Color(0.32f, 0.41f, 0.50f);
                DrawPolySprite(body, sc, ang, scale);
                GUI.color = new Color(0.90f, 0.93f, 0.96f);
                DrawPolySprite(belly, sc, ang, scale);
                GUI.color = new Color(0.12f, 0.12f, 0.14f);
                GUI.DrawTexture(new Rect(sc.x + 14f * scale - 3f * scale, sc.y - 7f * scale - 3f * scale,
                    6f * scale, 6f * scale), eye);

                if (s.Mode == SharkState.ModeCharge)
                {
                    GUI.color = new Color(1f, 0.3f, 0.25f, 0.8f);
                    float r = 29f * scale;
                    GUI.DrawTexture(new Rect(sc.x - r, sc.y - r, r * 2f, r * 2f), ring);
                }
            }
            GUI.color = old;
        }

        // ── 玩家 ────────────────────────────────────────────────
        private static void DrawPlayer(GameSim sim, float camX, float camY, float scale)
        {
            var hull = ShapeSprites.Polygon("boat_hull", BoatHull);
            var cabin = ShapeSprites.Polygon("boat_cabin", BoatCabin);
            var spray = ShapeSprites.Polygon("boat_spray", BoatSpray);
            var circle = ShapeSprites.Circle(10);
            var ring = ShapeSprites.Ring(24, 3);

            var old = GUI.color;

            // 尾迹
            GUI.color = new Color(0.78f, 0.94f, 1f, 0.22f);
            for (int i = 0; i < sim.Wake.Count; i++)
            {
                float life = 1f - i / (float)sim.Wake.Count;
                Vector2 sc = ToScreen(sim.Wake[i], camX, camY, scale);
                float r = (5f + 13f * (1f - life)) * scale;
                GUI.color = new Color(0.78f, 0.94f, 1f, 0.22f * life);
                GUI.DrawTexture(new Rect(sc.x - r, sc.y - r, r * 2f, r * 2f), circle);
            }

            Vector2 p = ToScreen(sim.PlayerPos, camX, camY, scale);
            float ang = -sim.Facing * Mathf.Rad2Deg;

            if (sim.HurtFlash > 0f)
            {
                GUI.color = new Color(1f, 0.3f, 0.3f, 0.35f * sim.HurtFlash);
                float r = (GameSim.PlayerRadius + 8f) * scale;
                GUI.DrawTexture(new Rect(p.x - r, p.y - r, r * 2f, r * 2f), circle);
            }

            GUI.color = new Color(0.75f, 0.93f, 1f, 0.40f);
            DrawPolySprite(spray, p, ang, scale);
            GUI.color = new Color(0.96f, 0.44f, 0.10f);
            DrawPolySprite(hull, p, ang, scale);
            GUI.color = new Color(0.14f, 0.18f, 0.26f);
            DrawPolySprite(cabin, p, ang, scale);
            GUI.color = new Color(0.16f, 0.21f, 0.31f);
            float r2 = 8f * scale;
            GUI.DrawTexture(new Rect(p.x - 4f * scale - r2, p.y - r2, r2 * 2f, r2 * 2f), circle);
            GUI.color = new Color(0.92f, 0.84f, 0.72f);
            float r3 = 5f * scale;
            GUI.DrawTexture(new Rect(p.x - 4f * scale - r3, p.y - 7f * scale - r3, r3 * 2f, r3 * 2f), circle);

            if (sim.Diving)
            {
                GUI.color = new Color(0.6f, 0.9f, 1f, 0.65f);
                float r = (GameSim.PlayerRadius + 9f) * scale;
                GUI.DrawTexture(new Rect(p.x - r, p.y - r, r * 2f, r * 2f), ring);
            }

            GUI.color = old;
        }

        // ── 工具 ────────────────────────────────────────────────
        private static Vector2 ToScreen(Vector2 world, float camX, float camY, float scale)
        {
            return new Vector2(
                (world.x - camX) * scale + Screen.width * 0.5f,
                Screen.height * 0.5f - (world.y - camY) * scale);
        }

        /// <summary>在屏幕坐标处画一个多边形贴图（绕 pivot 旋转）。</summary>
        private static void DrawPolySprite(PolySprite sprite, Vector2 pivotScreen, float angleDeg, float scale)
        {
            float w = (sprite.MaxX - sprite.MinX + sprite.Pad * 2f) * scale;
            float h = (sprite.MaxY - sprite.MinY + sprite.Pad * 2f) * scale;
            // 贴图左上角在形状局部坐标 (MinX-Pad, MaxY+Pad)
            float offX = (sprite.MinX - sprite.Pad) * scale;
            float offY = (sprite.MaxY + sprite.Pad) * scale;

            var prev = GUI.matrix;
            if (Mathf.Abs(angleDeg) > 0.01f)
            {
                // ⚠️ 绕 pivot 旋转的正确矩阵是 T(pivot) * R * T(-pivot)。
                //    只写 TRS(pivot, rot) 的话是**绕屏幕原点旋转**，
                //    矩形会被甩到画面外 —— 表现是「多边形实体整个消失」。
                GUI.matrix = GUI.matrix
                    * Matrix4x4.TRS(pivotScreen, Quaternion.Euler(0f, 0f, angleDeg), Vector3.one)
                    * Matrix4x4.Translate(-pivotScreen);
            }

            var rect = new Rect(pivotScreen.x + offX, pivotScreen.y - offY, w, h);
            GUI.DrawTexture(rect, sprite.Tex);
            GUI.matrix = prev;
        }

        private static void DrawOutline(Rect r, float w)
        {
            GUI.DrawTexture(new Rect(r.x, r.y, r.width, w), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(r.x, r.yMax - w, r.width, w), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(r.x, r.y, w, r.height), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(r.xMax - w, r.y, w, r.height), Texture2D.whiteTexture);
        }
    }
}
