using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Wildwater.EditorTools
{
    /// <summary>
    /// 建场景 + 出包。
    /// **刻意不手写 .unity 场景文件** —— 场景在编辑器里用代码生成再存盘，
    /// 这样 git 里只有一个可读的 .cs，而不是一大坨带 fileID 引用的 YAML。
    /// </summary>
    public static class BuildScript
    {
        public const string ScenePath = "Assets/Scenes/Main.unity";

        [MenuItem("疯狂水世界/生成场景")]
        public static void BuildScene()
        {
            if (!AssetDatabase.IsValidFolder("Assets/Scenes"))
                AssetDatabase.CreateFolder("Assets", "Scenes");

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.043f, 0.165f, 0.271f, 1f);
            camGo.AddComponent<GameBootstrap>();

            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();

            // 固定 1280×720 窗口：HUD 是按 720 高度缩放的，
            // 高分屏下不锁分辨率会让整个界面被放大 2 倍多
            PlayerSettings.defaultScreenWidth = 1280;
            PlayerSettings.defaultScreenHeight = 720;
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.runInBackground = true;
            PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64,
                new[] { UnityEngine.Rendering.GraphicsDeviceType.Direct3D11 });

            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            SanitizeAlwaysIncludedShaders();
            Debug.Log("SCENE_BUILT=" + ScenePath);
        }

        /// <summary>
        /// 修 Graphics Settings 的「Always Included Shaders」列表。
        ///
        /// ⚠️ 有一类着色器**绝对不能**放进这个列表：来自
        /// **"Library/tuanjie default resources"**（guid 前缀 e000000000000000）的资产
        /// 带 HideFlags.DontSave，放进去之后打包会直接失败：
        ///   "An asset is marked with HideFlags.DontSave but is included in the build"
        ///   → "Building Resources/tuanjie_builtin_extra failed."
        ///
        /// 而来自 "Resources/tuanjie_builtin_extra" 的那些（Sprites/Default、UI/Default 等）
        /// 是 Unity 自己的默认项，**必须保留**。
        /// </summary>
        private static void SanitizeAlwaysIncludedShaders()
        {
            var assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset");
            if (assets == null || assets.Length == 0) return;

            var so = new SerializedObject(assets[0]);
            var prop = so.FindProperty("m_AlwaysIncludedShaders");
            if (prop == null) return;

            // 1) 剔除「默认资源包」里来的（DontSave，打包会失败）
            var keep = new System.Collections.Generic.List<UnityEngine.Object>();
            var removed = new System.Collections.Generic.List<string>();
            for (int i = 0; i < prop.arraySize; i++)
            {
                var s = prop.GetArrayElementAtIndex(i).objectReferenceValue as Shader;
                if (s == null) { keep.Add(null); continue; }
                string path = AssetDatabase.GetAssetPath(s);
                if (path.Contains("default resources"))
                {
                    removed.Add(s.name + " (" + path + ")");
                }
                else
                {
                    keep.Add(s);
                }
            }

            // 2) 保证 Unity 自己的默认那批还在
            string[] defaults =
            {
                "Hidden/CubeBlend", "Hidden/CubeBlur", "Hidden/CubeCopy",
                "Legacy Shaders/Diffuse", "Sprites/Default", "UI/Default", "UI/DefaultETC1",
            };
            var present = new System.Collections.Generic.HashSet<string>();
            foreach (var o in keep)
            {
                var sh = o as Shader;
                if (sh != null) present.Add(sh.name);
            }
            var added = new System.Collections.Generic.List<string>();
            foreach (var name in defaults)
            {
                if (present.Contains(name)) continue;
                var sh = Shader.Find(name);
                if (sh == null) continue;
                keep.Add(sh);
                added.Add(name);
            }

            if (removed.Count == 0 && added.Count == 0) return;

            prop.ClearArray();
            for (int i = 0; i < keep.Count; i++)
            {
                prop.InsertArrayElementAtIndex(prop.arraySize);
                prop.GetArrayElementAtIndex(prop.arraySize - 1).objectReferenceValue = keep[i];
            }
            so.ApplyModifiedProperties();
            AssetDatabase.SaveAssets();
            foreach (var r in removed) Debug.Log("SHADER_REMOVED_FROM_ALWAYS_INCLUDED: " + r);
            foreach (var a in added) Debug.Log("SHADER_RESTORED_TO_ALWAYS_INCLUDED: " + a);
        }

        [MenuItem("疯狂水世界/导出 Windows 版")]
        public static void BuildWindows()
        {
            BuildScene();

            string dir = Path.GetFullPath("build");
            Directory.CreateDirectory(dir);
            string exe = Path.Combine(dir, "疯狂水世界.exe");

            var opts = new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = exe,
                target = BuildTarget.StandaloneWindows64,
                // CleanBuildCache：绕开 "Resources/tuanjie_builtin_extra" 写入失败的脏缓存
                options = BuildOptions.CleanBuildCache,
            };

            BuildReport report = BuildPipeline.BuildPlayer(opts);
            var summary = report.summary;
            Debug.Log($"BUILD_RESULT={summary.result} size={summary.totalSize} " +
                      $"errors={summary.totalErrors} warnings={summary.totalWarnings}");

            if (summary.result != BuildResult.Succeeded)
            {
                foreach (var step in report.steps)
                    foreach (var msg in step.messages)
                        if (msg.type == LogType.Error)
                            Debug.LogError("BUILD_ERROR: " + msg.content);
                EditorApplication.Exit(1);
                return;
            }
            Debug.Log("BUILD_OUTPUT=" + exe);
            EditorApplication.Exit(0);
        }
    }
}
