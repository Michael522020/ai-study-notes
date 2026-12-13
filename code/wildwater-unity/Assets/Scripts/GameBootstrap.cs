using UnityEngine;

namespace Wildwater
{
    /// <summary>
    /// 游戏入口：建相机、读输入、驱动仿真、用 IMGUI 绘制世界与 HUD。
    /// **挂在 Camera 上**（IMGUI 需要一个相机在渲染）。
    ///
    /// 渲染走 IMGUI 而不是 GL immediate mode：后者在打包后会因为内置着色器被剔除而
    /// **整个静默失效**（OnPostRender 照常触发、零报错、零像素）。
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class GameBootstrap : MonoBehaviour
    {
        public GameSim Sim;
        private Camera _cam;
        private GUIStyle _label;
        private GUIStyle _big;

        // 截图支持： <可执行文件> --screenshot <输出路径> --shot-delay <帧数>
        private string _shotPath;
        private int _shotDelay = 45;
        private int _shotFrames = -1;
        private int _shotQuitFrames = -1;

        private void Awake()
        {
            _cam = GetComponent<Camera>();
            _cam.orthographic = true;
            _cam.orthographicSize = 360f;          // 720 世界单位铺满屏幕高度
            _cam.nearClipPlane = 0.1f;
            _cam.farClipPlane = 200f;
            _cam.clearFlags = CameraClearFlags.SolidColor;
            _cam.backgroundColor = new Color(0.043f, 0.165f, 0.271f, 1f);
            _cam.transform.position = new Vector3(GameSim.WorldW * 0.5f, GameSim.WorldH * 0.5f, -10f);

            Sim = new GameSim();
            Sim.StartRound();

            ParseScreenshotArgs();
        }

        private void ParseScreenshotArgs()
        {
            string[] args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--screenshot" && i + 1 < args.Length)
                    _shotPath = args[i + 1];
                else if (args[i] == "--shot-delay" && i + 1 < args.Length)
                    int.TryParse(args[i + 1], out _shotDelay);
            }
            if (!string.IsNullOrEmpty(_shotPath)) _shotFrames = _shotDelay;
        }

        /// <summary>
        /// GUI 样式**只能在 OnGUI 里构造** —— 在 Awake / Update 里访问 GUI.skin 会抛
        /// "You can only call GUI functions from inside OnGUI"，而且这个异常会
        /// **中断 Awake 的后半段**。所以做成懒加载：第一次进 OnGUI 时才建。
        /// </summary>
        private void EnsureStyles()
        {
            if (_label != null) return;

            // Unity 内置字体不含 CJK，必须用系统字体才能渲染中文
            Font font = null;
            try { font = Font.CreateDynamicFontFromOSFont("Microsoft YaHei UI", 22); }
            catch { }
            if (font == null)
            {
                try { font = Font.CreateDynamicFontFromOSFont("SimHei", 22); }
                catch { }
            }

            _label = new GUIStyle(GUI.skin.label);
            _big = new GUIStyle(GUI.skin.label);
            if (font != null)
            {
                _label.font = font;
                _big.font = font;
            }
            _label.fontSize = 20;
            _label.normal.textColor = new Color(0.92f, 0.97f, 1f);
            _big.fontSize = 46;
            _big.normal.textColor = new Color(1f, 0.92f, 0.70f);
        }

        private void Update()
        {
            if (Sim == null) return;

            // 截图：跑够帧数后抓一帧，再等几帧让文件落盘，然后退出
            if (_shotFrames >= 0)
            {
                if (_shotFrames > 0) { _shotFrames--; }
                else
                {
                    _shotFrames = -1;
                    ScreenCapture.CaptureScreenshot(_shotPath);
                    Debug.Log("SHOT_SAVED=" + _shotPath);
                    // CaptureScreenshot 是异步落盘的，**必须再等几帧再退出**
                    _shotQuitFrames = 5;
                }
            }
            else if (_shotQuitFrames >= 0)
            {
                if (_shotQuitFrames > 0) { _shotQuitFrames--; }
                else { Application.Quit(); return; }
            }

            Vector2 input = Vector2.zero;
            if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) input.x -= 1f;
            if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) input.x += 1f;
            if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) input.y += 1f;
            if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) input.y -= 1f;

            bool dive = Input.GetKey(KeyCode.Space);
            Sim.InputRestart = Input.GetKey(KeyCode.R);
            Sim.Step(Time.deltaTime, input, dive);

            FollowCamera();
        }

        private void FollowCamera()
        {
            float halfH = _cam.orthographicSize;
            float halfW = halfH * _cam.aspect;
            float cx = Mathf.Clamp(Sim.PlayerPos.x, halfW, GameSim.WorldW - halfW);
            float cy = Mathf.Clamp(Sim.PlayerPos.y, halfH, GameSim.WorldH - halfH);
            _cam.transform.position = new Vector3(cx, cy, -10f);
        }

        // ── HUD（屏幕空间，IMGUI） ──────────────────────────────
        private void OnGUI()
        {
            if (Sim == null) return;
            EnsureStyles();
            float w = Screen.width, h = Screen.height;
            float scale = h / 720f;

            // 世界（先画，被 HUD 压在上面）
            WorldRenderer.DrawGui(Sim, _cam.transform.position.x, _cam.transform.position.y);

            DrawRect(new Rect(0f, 0f, w, 74f * scale), new Color(0.02f, 0.07f, 0.12f, 0.55f));

            GUI.Label(new Rect(24f * scale, 12f * scale, 120f * scale, 44f * scale), "分数", _label);
            GUI.Label(new Rect(78f * scale, 8f * scale, 200f * scale, 48f * scale),
                Sim.Score.ToString(), _label);
            GUI.Label(new Rect(230f * scale, 12f * scale, 140f * scale, 40f * scale),
                "×" + Sim.Combo,
                Sim.Combo > 1
                    ? new GUIStyle(_label) { normal = { textColor = new Color(1f, 0.78f, 0.28f) } }
                    : new GUIStyle(_label) { normal = { textColor = new Color(0.45f, 0.58f, 0.68f) } });

            int secs = Mathf.CeilToInt(Mathf.Max(0f, Sim.TimeLeft));
            GUI.Label(new Rect(w * 0.5f - 60f * scale, 8f * scale, 140f * scale, 48f * scale),
                secs.ToString("00"),
                new GUIStyle(_label)
                {
                    normal =
                    {
                        textColor = Sim.TimeLeft <= 10f
                            ? new Color(1f, 0.35f, 0.30f)
                            : new Color(0.92f, 0.97f, 1f)
                    },
                    fontSize = 32,
                });

            // 生命
            for (int i = 0; i < Sim.Hearts; i++)
                DrawCircle(new Vector2(w - 150f + i * 34f, 40f) * scale, 11f * scale,
                    new Color(0.95f, 0.28f, 0.34f));
            for (int i = 0; i < 3 - Sim.Hearts; i++)
                DrawRing(new Vector2(w - 150f + (Sim.Hearts + i) * 34f, 40f) * scale,
                    11f * scale, new Color(0.35f, 0.42f, 0.50f, 0.7f));

            // 氧气条
            Rect bar = new Rect(24f * scale, 92f * scale, 260f * scale, 18f * scale);
            DrawRect(bar, new Color(0.03f, 0.11f, 0.18f, 0.75f));
            float ratio = Mathf.Clamp01(Sim.Oxygen / GameSim.OxygenMax);
            Color fill = ratio < 0.25f ? new Color(0.95f, 0.42f, 0.28f) : new Color(0.35f, 0.82f, 0.95f);
            DrawRect(new Rect(bar.x, bar.y, bar.width * ratio, bar.height), fill);
            DrawRectOutline(bar, new Color(0.55f, 0.80f, 0.92f, 0.6f), 2f * scale);
            GUI.Label(new Rect(294f * scale, 88f * scale, 240f * scale, 34f * scale),
                Sim.Diving ? "氧气  潜水中" : "氧气",
                new GUIStyle(_label)
                {
                    normal =
                    {
                        textColor = Sim.Diving
                            ? new Color(0.35f, 0.82f, 0.95f)
                            : new Color(0.60f, 0.76f, 0.86f)
                    }
                });

            // 潜水时的水下暗角
            if (Sim.Diving)
                DrawRect(new Rect(0f, 0f, w, h), new Color(0.02f, 0.18f, 0.36f, 0.28f));

            GUI.Label(new Rect(24f * scale, h - 40f * scale, 700f * scale, 34f * scale),
                "WASD/方向键 驾驶    按住空格 潜水    R 重开", _label);

            if (Sim.State == "GAME_OVER")
            {
                DrawRect(new Rect(0f, 0f, w, h), new Color(0.01f, 0.05f, 0.10f, 0.72f));
                GUI.Label(new Rect(w * 0.5f - 150f * scale, h * 0.36f, 400f * scale, 70f * scale),
                    "游戏结束", _big);
                GUI.Label(new Rect(w * 0.5f - 120f * scale, h * 0.46f, 400f * scale, 44f * scale),
                    "最终得分  " + Sim.Score, _label);
                GUI.Label(new Rect(w * 0.5f - 165f * scale, h * 0.53f, 400f * scale, 44f * scale),
                    "按 R 重新开始", _label);
            }
        }

        // ── IMGUI 图元helper ────────────────────────────────────
        private static void DrawRect(Rect r, Color c)
        {
            Color old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = old;
        }

        private static void DrawRectOutline(Rect r, Color c, float w)
        {
            DrawRect(new Rect(r.x, r.y, r.width, w), c);
            DrawRect(new Rect(r.x, r.yMax - w, r.width, w), c);
            DrawRect(new Rect(r.x, r.y, w, r.height), c);
            DrawRect(new Rect(r.xMax - w, r.y, w, r.height), c);
        }

        private static void DrawCircle(Vector2 center, float radius, Color c)
        {
            Color old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(new Rect(center.x - radius, center.y - radius, radius * 2f, radius * 2f),
                ShapeSprites.Circle(16));
            GUI.color = old;
        }

        private static void DrawRing(Vector2 center, float radius, Color c)
        {
            Color old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(new Rect(center.x - radius, center.y - radius, radius * 2f, radius * 2f),
                ShapeSprites.Ring(29, 3));
            GUI.color = old;
        }
    }
}
