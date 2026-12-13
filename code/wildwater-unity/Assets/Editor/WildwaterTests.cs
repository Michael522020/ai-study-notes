using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Wildwater.EditorTools
{
    /// <summary>
    /// 27 项无头回归断言（Godot 版 sim_test.gd 的 C# 移植）。
    /// 跑法：
    ///   <编辑器> -batchmode -quit -projectPath &lt;工程&gt; -executeMethod Wildwater.EditorTools.WildwaterTests.RunAll
    /// 退出码 0 = 全过。
    /// </summary>
    public static class WildwaterTests
    {
        private const float STEP = 1f / 60f;

        private static int _checks;
        private static readonly List<string> _failures = new List<string>();

        public static void RunAll()
        {
            _checks = 0;
            _failures.Clear();

            TestInitialState();
            TestDriving();
            TestDive();
            TestSurface();
            TestCollectAndCombo();
            TestSharkHit();
            TestInvulnerability();
            TestNumericHealth();
            TestRoundEnd();
            TestDeterminism();

            Debug.Log($"TEST_SUMMARY checks={_checks} failures={_failures.Count}");
            if (_failures.Count == 0)
            {
                Debug.Log("TEST_RESULT=PASS");
                EditorApplication.Exit(0);
            }
            else
            {
                foreach (var f in _failures) Debug.Log("TEST_FAILED_ITEM: " + f);
                Debug.Log("TEST_RESULT=FAIL");
                EditorApplication.Exit(1);
            }
        }

        private static void Check(bool cond, string label)
        {
            _checks++;
            if (cond) Debug.Log("TEST_OK: " + label);
            else
            {
                _failures.Add(label);
                Debug.Log("TEST_FAIL: " + label);
            }
        }

        private static GameSim NewSim(int seed = 20261213)
        {
            var sim = new GameSim();
            sim.RoundSeed = seed;
            sim.StartRound();
            return sim;
        }

        // ── T1 初始状态 ─────────────────────────────────────────
        private static void TestInitialState()
        {
            var sim = NewSim();
            Check(sim.Score == 0, "初始分数为 0");
            Check(sim.Hearts == 3, "初始生命为 3");
            Check(sim.State == "PLAYING", "初始状态为 PLAYING");
            Check(sim.Pearls.Count == 9, "初始有 9 颗珍珠");
            Check(sim.Sharks.Count == 5, "初始有 5 条鲨鱼");
            Check(Mathf.Abs(sim.Oxygen - 100f) < 0.001f, "初始氧气满格");
            Check(Mathf.Abs(sim.TimeLeft - 60f) < 0.001f, "初始 60 秒");
        }

        // ── T2 驾驶 ─────────────────────────────────────────────
        private static void TestDriving()
        {
            var sim = NewSim();
            float x0 = sim.PlayerPos.x;
            for (int i = 0; i < 120; i++) sim.Step(STEP, Vector2.right, false);
            Check(sim.PlayerPos.x > x0 + 50f, "按住右方向键 2 秒后向右移动");
            Check(sim.TimeLeft < 59f, "计时器随时间递减");
            Check(!sim.Diving, "未按空格时不在水下");
        }

        // ── T3 潜水 ─────────────────────────────────────────────
        private static void TestDive()
        {
            var sim = NewSim();
            for (int i = 0; i < 60; i++) sim.Step(STEP, Vector2.right, false);
            float oxyBefore = sim.Oxygen;
            for (int i = 0; i < 60; i++) sim.Step(STEP, Vector2.zero, true);
            Check(sim.Diving, "按住空格进入潜水中");
            Check(sim.Oxygen < oxyBefore - 10f, "潜水 1 秒氧气明显下降");
            Check(sim.Oxygen >= 0f, "氧气不会变成负数");
        }

        // ── T4 上浮 ─────────────────────────────────────────────
        private static void TestSurface()
        {
            var sim = NewSim();
            for (int i = 0; i < 60; i++) sim.Step(STEP, Vector2.zero, true);
            float oxyDive = sim.Oxygen;
            for (int i = 0; i < 60; i++) sim.Step(STEP, Vector2.zero, false);
            Check(!sim.Diving, "松开空格回到水面");
            Check(sim.Oxygen > oxyDive, "上浮后氧气回升");
        }

        // ── T5 拾取与连击 ───────────────────────────────────────
        private static void TestCollectAndCombo()
        {
            var sim = NewSim();
            int scoreBefore = sim.Score;
            int aliveBefore = sim.Pearls.Count(p => p.Alive);

            sim.PlayerPos = sim.Pearls[0].Pos;
            sim.Step(STEP, Vector2.zero, false);
            Check(sim.Score > scoreBefore, "碰到珍珠后分数上涨");
            Check(sim.Pearls.Count(p => p.Alive) == aliveBefore - 1, "珍珠被吃掉后场上少一颗");
            Check(sim.Combo == 1, "首次吃珍珠连击为 1");

            int scoreAfterFirst = sim.Score;
            sim.PlayerPos = sim.Pearls[1].Pos;
            sim.Step(STEP, Vector2.zero, false);
            Check(sim.Combo == 2, "连击窗口内连续吃珍珠连击升到 2");
            Check(sim.Score > scoreAfterFirst, "连击让第二次得分更高");
        }

        // ── T6 被鲨鱼撞到 ───────────────────────────────────────
        private static void TestSharkHit()
        {
            var sim = NewSim();
            int heartsBefore = sim.Hearts;
            var shark = sim.Sharks[0];
            shark.Strike = 0f;
            sim.Invuln = 0f;
            sim.PlayerPos = shark.Pos;
            sim.Step(STEP, Vector2.zero, false);
            Check(sim.Hearts == heartsBefore - 1, "被鲨鱼撞到后掉一条命");
        }

        // ── T7 无敌帧 ───────────────────────────────────────────
        private static void TestInvulnerability()
        {
            var sim = NewSim();
            var shark = sim.Sharks[0];
            shark.Strike = 0f;
            sim.Invuln = 0f;
            sim.PlayerPos = shark.Pos;
            sim.Step(STEP, Vector2.zero, false);
            int hearts2 = sim.Hearts;

            // 换一条鲨鱼（它的冷却已好），但**不能**清零玩家的无敌帧
            var shark2 = sim.Sharks[1];
            shark2.Strike = 0f;
            sim.PlayerPos = shark2.Pos;
            sim.Step(STEP, Vector2.zero, false);
            Check(sim.Hearts == hearts2, "无敌帧内即使换一条鲨鱼也不会重复掉血");
        }

        // ── T8 数值健康 ─────────────────────────────────────────
        private static void TestNumericHealth()
        {
            var sim = NewSim();
            bool finite = true;
            for (int i = 0; i < 240; i++)
            {
                sim.Step(STEP, new Vector2(0.6f, -0.4f), false);
                if (float.IsNaN(sim.PlayerPos.x) || float.IsNaN(sim.PlayerPos.y)
                    || float.IsInfinity(sim.PlayerPos.x) || float.IsInfinity(sim.PlayerPos.y))
                {
                    finite = false;
                    break;
                }
            }
            Check(finite, "长时间运行后位置不会出现 NaN");
            Check(sim.PlayerPos.x >= 0f && sim.PlayerPos.x <= 1920f, "玩家被限制在世界范围内");
        }

        // ── T9 回合结束 ─────────────────────────────────────────
        private static void TestRoundEnd()
        {
            var sim = NewSim();
            sim.TimeLeft = 0.02f;
            sim.Step(STEP, Vector2.zero, false);
            sim.Step(STEP, Vector2.zero, false);
            Check(sim.State == "GAME_OVER", "计时归零后进入 GAME_OVER");
            Check(Mathf.Abs(sim.TimeLeft) < 0.0001f, "结束后计时停在 0");
        }

        // ── T10 确定性 ─────────────────────────────────────────
        private static void TestDeterminism()
        {
            string a = ScriptedRun(777);
            string b = ScriptedRun(777);
            Check(a == b, "相同种子的两次完整运行结果完全一致");
        }

        private static string ScriptedRun(int seed)
        {
            var sim = NewSim(seed);
            var script = new[]
            {
                new { Dir = Vector2.right,  Dive = false },
                new { Dir = Vector2.down,  Dive = false },
                new { Dir = Vector2.left,  Dive = false },
                new { Dir = Vector2.up,    Dive = false },
                new { Dir = Vector2.right, Dive = true  },
                new { Dir = Vector2.zero,  Dive = false },
            };
            foreach (var phase in script)
            {
                for (int i = 0; i < 40; i++) sim.Step(STEP, phase.Dir, phase.Dive);
            }
            return sim.Snapshot();
        }
    }
}
