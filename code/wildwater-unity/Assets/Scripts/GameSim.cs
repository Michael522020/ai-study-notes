using System;
using System.Collections.Generic;
using UnityEngine;

namespace Wildwater
{
    /// <summary>洋流带：矩形区域 + 流向 + 强度。</summary>
    public class Current
    {
        public Rect Area;
        public Vector2 Dir;
        public float Strength;

        public Current(Rect area, Vector2 dir, float strength)
        {
            Area = area;
            Dir = dir;
            Strength = strength;
        }
    }

    /// <summary>珍珠：漂在水面，碰到就得分。</summary>
    public class PearlState
    {
        public Vector2 Pos;
        public int Value;
        public float Bob;
        public bool Alive;
        public float Respawn;
        public bool Golden;
    }

    /// <summary>鲨鱼三态 AI：巡逻 / 追击 / 绕圈封锁。</summary>
    public class SharkState
    {
        public const int ModePatrol = 0;
        public const int ModeCharge = 1;
        public const int ModeCircle = 2;

        public const float Radius = 19f;
        public const float PatrolSpeed = 74f;
        public const float ChargeSpeed = 214f;
        public const float CircleSpeed = 96f;
        public const float Accel = 3.4f;
        public const float AggroRange = 340f;

        public Vector2 Pos, Vel, Target, PatrolPoint;
        public int Mode = ModePatrol;
        public float Heading, TailPhase, Strike;

        public bool TryHit(Vector2 playerPos)
        {
            if (Strike > 0f) return false;
            if (Vector2.Distance(Pos, playerPos) < Radius + 15f)
            {
                Strike = 0.9f;
                return true;
            }
            return false;
        }
    }

    /// <summary>
    /// 游戏仿真的纯逻辑核心。
    /// **刻意不依赖任何 MonoBehaviour / 场景 / 渲染**，
    /// 这样它既能在编辑器里被无头批处理直接驱动做回归测试，
    /// 也能被运行时的 Bootstrap 组件读取后画出来。
    /// </summary>
    public class GameSim
    {
        // ── 世界与规则常量（与 Godot 版逐条对齐） ────────────────
        public const float WorldW = 1920f;
        public const float WorldH = 1080f;
        public const float RoundSeconds = 60f;
        public const int PearlCount = 9;
        public const int SharkCount = 5;
        public const float ComboWindow = 2.5f;
        public const int ComboMax = 8;

        public const float Thrust = 1150f;
        public const float MaxSpeedSurface = 430f;
        public const float MaxSpeedDive = 215f;
        public const float DragSurface = 0.90f;
        public const float DragDive = 0.84f;
        public const float PlayerRadius = 15f;
        public const float TurnRate = 7.5f;

        public const float OxygenMax = 100f;
        public const float OxygenDrain = 17f;
        public const float OxygenRefill = 30f;

        // ── 状态 ────────────────────────────────────────────────
        public Vector2 PlayerPos, PlayerVel;
        public float Oxygen = OxygenMax;
        public bool Diving;
        public bool Alive = true;
        public float Invuln, HurtFlash, Facing;
        public readonly List<Vector2> Wake = new List<Vector2>();

        public readonly List<SharkState> Sharks = new List<SharkState>();
        public readonly List<PearlState> Pearls = new List<PearlState>();
        public readonly List<Current> Currents = new List<Current>();

        public int Score, Combo = 1, Hearts = 3;
        public float ComboTimer, TimeLeft = RoundSeconds, Elapsed;
        public string State = "PLAYING";

        public int RoundSeed = 20261213;
        private System.Random _rng;

        public GameSim()
        {
            _rng = new System.Random(RoundSeed);
            BuildCurrents();
        }

        private void BuildCurrents()
        {
            Currents.Clear();
            Currents.Add(new Current(new Rect(120f, 180f, 640f, 150f), Vector2.right, 150f));
            Currents.Add(new Current(new Rect(1160f, 250f, 640f, 170f), Vector2.left, 165f));
            Currents.Add(new Current(new Rect(600f, 640f, 760f, 150f), Vector2.down, 140f));
            Currents.Add(new Current(new Rect(300f, 330f, 520f, 140f), Vector2.up, 120f));
        }

        // ── 回合生命周期 ────────────────────────────────────────
        public void StartRound()
        {
            _rng = new System.Random(RoundSeed);
            Score = 0;
            Combo = 1;
            ComboTimer = 0f;
            TimeLeft = RoundSeconds;
            Hearts = 3;
            State = "PLAYING";
            Elapsed = 0f;

            PlayerPos = new Vector2(WorldW * 0.5f, WorldH * 0.5f);
            PlayerVel = Vector2.zero;
            Oxygen = OxygenMax;
            Diving = false;
            Alive = true;
            Invuln = 0f;
            HurtFlash = 0f;
            Facing = 0f;
            Wake.Clear();

            Sharks.Clear();
            for (int i = 0; i < SharkCount; i++)
            {
                var s = new SharkState();
                s.Pos = RandomPoint();
                s.PatrolPoint = RandomPoint();
                s.Target = s.PatrolPoint;
                Sharks.Add(s);
            }

            Pearls.Clear();
            for (int i = 0; i < PearlCount; i++)
            {
                var p = new PearlState();
                SpawnPearl(p);
                Pearls.Add(p);
            }
        }

        private Vector2 RandomPoint()
        {
            return new Vector2(
                80f + (float)_rng.NextDouble() * (WorldW - 160f),
                80f + (float)_rng.NextDouble() * (WorldH - 160f));
        }

        private void SpawnPearl(PearlState p)
        {
            bool golden = _rng.NextDouble() < 0.22;
            p.Pos = RandomPoint();
            p.Value = golden ? 30 : 10;
            p.Golden = golden;
            p.Bob = (float)_rng.NextDouble() * Mathf.PI * 2f;
            p.Alive = true;
            p.Respawn = 0f;
        }

        // ── 主推进 ──────────────────────────────────────────────
        public void Step(float dt, Vector2 input, bool wantDive)
        {
            if (State == "GAME_OVER")
            {
                if (InputRestart) StartRound();
                return;
            }

            Elapsed += dt;
            TimeLeft -= dt;
            if (TimeLeft <= 0f)
            {
                TimeLeft = 0f;
                State = "GAME_OVER";
                return;
            }

            if (Combo > 1)
            {
                ComboTimer -= dt;
                if (ComboTimer <= 0f) Combo = 1;
            }

            StepPlayer(dt, input, wantDive);

            foreach (var s in Sharks)
            {
                StepShark(s, dt);
                if (s.TryHit(PlayerPos) && TakeHit(s.Pos))
                {
                    Hearts -= 1;
                    Combo = 1;
                    ComboTimer = 0f;
                    if (Hearts <= 0)
                    {
                        Alive = false;
                        State = "GAME_OVER";
                    }
                }
            }

            foreach (var p in Pearls)
            {
                if (p.Alive)
                {
                    p.Bob += dt * 3.2f;
                    if (Vector2.Distance(p.Pos, PlayerPos) < 24f) Collect(p);
                }
                else
                {
                    p.Respawn -= dt;
                    if (p.Respawn <= 0f) SpawnPearl(p);
                }
            }
        }

        /// <summary>由运行时的 Bootstrap 设置：GAME_OVER 时按 R 是否重开。</summary>
        public bool InputRestart;

        private void StepPlayer(float dt, Vector2 input, bool wantDive)
        {
            if (!Alive) return;

            Invuln = Mathf.Max(0f, Invuln - dt);
            HurtFlash = Mathf.Max(0f, HurtFlash - dt);

            input = Vector2.ClampMagnitude(input, 1f);

            // 潜水切换：按住下沉，松开上浮；氧气耗尽强制上浮
            if (wantDive && Oxygen > 0f)
            {
                Diving = true;
                Oxygen = Mathf.Max(0f, Oxygen - OxygenDrain * dt);
            }
            else
            {
                Diving = false;
                Oxygen = Mathf.Min(OxygenMax, Oxygen + OxygenRefill * dt);
            }

            float topSpeed = Diving ? MaxSpeedDive : MaxSpeedSurface;
            float drag = Diving ? DragDive : DragSurface;

            if (input.sqrMagnitude > 0.001f)
                PlayerVel += input.normalized * Thrust * dt;

            foreach (var c in Currents)
            {
                if (c.Area.Contains(PlayerPos))
                    PlayerVel += c.Dir * c.Strength * dt;
            }

            PlayerVel *= Mathf.Pow(drag, dt * 60f);
            PlayerVel = Vector2.ClampMagnitude(PlayerVel, topSpeed);
            PlayerPos += PlayerVel * dt;

            PlayerPos.x = Mathf.Clamp(PlayerPos.x, 24f, WorldW - 24f);
            PlayerPos.y = Mathf.Clamp(PlayerPos.y, 24f, WorldH - 24f);

            if (PlayerVel.sqrMagnitude > 100f)
                Facing = Mathf.LerpAngle(Facing, Mathf.Atan2(PlayerVel.y, PlayerVel.x), TurnRate * dt);

            Wake.Insert(0, PlayerPos);
            for (int i = Wake.Count - 1; i >= 0; i--)
            {
                if (i >= 30) { Wake.RemoveAt(i); continue; }
            }
        }

        private void StepShark(SharkState s, float dt)
        {
            s.TailPhase += dt * 9f;
            s.Strike = Mathf.Max(0f, s.Strike - dt);

            Vector2 toPlayer = PlayerPos - s.Pos;
            float dist = toPlayer.magnitude;

            if (Diving)
            {
                if (s.Mode != SharkState.ModeCircle)
                {
                    s.Mode = SharkState.ModeCircle;
                    s.Target = PlayerPos;
                }
            }
            else
            {
                if (dist < SharkState.AggroRange && s.Mode != SharkState.ModeCharge)
                {
                    s.Mode = SharkState.ModeCharge;
                    s.Target = PlayerPos;
                }
                else if (s.Mode == SharkState.ModeCharge && dist > SharkState.AggroRange * 1.6f)
                {
                    s.Mode = SharkState.ModePatrol;
                    s.PatrolPoint = RandomPoint();
                    s.Target = s.PatrolPoint;
                }
            }

            if (s.Mode == SharkState.ModePatrol)
            {
                if (Vector2.Distance(s.Pos, s.PatrolPoint) < 70f)
                {
                    s.PatrolPoint = RandomPoint();
                    s.Target = s.PatrolPoint;
                }
            }
            else if (s.Mode == SharkState.ModeCircle)
            {
                Vector2 radial = toPlayer.normalized;
                Vector2 tangent = new Vector2(-radial.y, radial.x);
                s.Target = PlayerPos + tangent * 120f;
            }

            Vector2 desired = s.Target - s.Pos;
            desired = desired.sqrMagnitude > 1f ? desired.normalized : Vector2.zero;

            float speed = SharkState.PatrolSpeed;
            if (s.Mode == SharkState.ModeCharge) speed = SharkState.ChargeSpeed;
            else if (s.Mode == SharkState.ModeCircle) speed = SharkState.CircleSpeed;

            s.Vel = Vector2.Lerp(s.Vel, desired * speed, Mathf.Clamp01(SharkState.Accel * dt));
            s.Pos += s.Vel * dt;
            s.Pos.x = Mathf.Clamp(s.Pos.x, 30f, WorldW - 30f);
            s.Pos.y = Mathf.Clamp(s.Pos.y, 30f, WorldH - 30f);

            if (s.Vel.sqrMagnitude > 4f)
                s.Heading = Mathf.LerpAngle(s.Heading, Mathf.Atan2(s.Vel.y, s.Vel.x), 5f * dt);
        }

        private bool TakeHit(Vector2 from)
        {
            if (Invuln > 0f || !Alive) return false;
            Invuln = 1.6f;
            HurtFlash = 0.45f;
            Vector2 push = PlayerPos - from;
            if (push.sqrMagnitude < 0.001f) push = Vector2.right;
            PlayerVel += push.normalized * 260f;
            return true;
        }

        private void Collect(PearlState p)
        {
            if (ComboTimer > 0f) Combo = Mathf.Min(Combo + 1, ComboMax);
            else Combo = 1;
            ComboTimer = ComboWindow;
            Score += p.Value * Combo;
            p.Alive = false;
            p.Respawn = 1.4f;
        }

        // ── 快照（用于确定性比对与断言） ─────────────────────────
        public string Snapshot()
        {
            var sb = new System.Text.StringBuilder();
            sb.Append("score=").Append(Score);
            sb.Append(";combo=").Append(Combo);
            sb.Append(";hearts=").Append(Hearts);
            sb.Append(";time_left=").Append(Mathf.Round(TimeLeft * 1000f) / 1000f);
            sb.Append(";state=").Append(State);
            sb.Append(";oxygen=").Append(Mathf.Round(Oxygen * 1000f) / 1000f);
            sb.Append(";px=").Append(Mathf.Round(PlayerPos.x * 1000f) / 1000f);
            sb.Append(";py=").Append(Mathf.Round(PlayerPos.y * 1000f) / 1000f);
            sb.Append(";diving=").Append(Diving);
            int alive = 0;
            foreach (var p in Pearls) if (p.Alive) alive++;
            sb.Append(";alive_pearls=").Append(alive);
            foreach (var s in Sharks) sb.Append(";sm=").Append(s.Mode);
            return sb.ToString();
        }
    }
}
