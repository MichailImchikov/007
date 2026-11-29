using System.Collections.Generic;
using UnityEngine;

namespace FPS
{
    /// <summary>What a fighter is doing (replicated as one byte).</summary>
    public enum BrawlAct : byte
    {
        Idle, Walk, Crouch, Jump, Jab, Cross, Upper, LowPunch, Kick, Sweep, AirPunch, AirKick, Special,
        DashF, DashB, Hit, Block, Knock, Down, GetUp, KO, Win, Lose
    }

    /// <summary>One fighter's buttons: held bits (move / crouch / block) and presses since the last read.</summary>
    public struct BrawlInput
    {
        public const byte L = 1, R = 2, U = 4, D = 8, B = 16;
        public const byte Punch = 1, Kick = 2, Special = 4, Jump = 8, DashL = 16, DashR = 32;
        public byte holds, edges;
        public bool Has(byte bit) => (holds & bit) != 0;
    }

    /// <summary>The fight simulation (runs on the authority only): fixed 60 Hz steps, frame data, hits, blocks, rounds.</summary>
    public partial class Brawl
    {
        public const float MaxHp = 100f, MaxMeter = 100f, RoundTime = 60f, StageHalf = 6.5f, StartGap = 1.7f;
        const float Step = 1f / 60f, Gravity = 20f, Body = 0.62f, WallPad = 0.42f;

        enum Hgt { High, Mid, Low, Over }

        struct Move
        {
            public float su, ac, re, dmg, reach, hs, bs, push, lunge;
            public Hgt h;
            public bool kd;
            public float Total => su + ac + re;
        }

        static Move M(BrawlAct a)
        {
            switch (a)
            {
                case BrawlAct.Jab: return new Move { su = 0.06f, ac = 0.06f, re = 0.12f, dmg = 5f, reach = 1.05f, hs = 0.30f, bs = 0.17f, push = 2.2f, lunge = 1.2f, h = Hgt.Mid };
                case BrawlAct.Cross: return new Move { su = 0.08f, ac = 0.06f, re = 0.16f, dmg = 6f, reach = 1.1f, hs = 0.32f, bs = 0.18f, push = 2.4f, lunge = 1.6f, h = Hgt.Mid };
                case BrawlAct.Upper: return new Move { su = 0.12f, ac = 0.08f, re = 0.30f, dmg = 9f, reach = 1.0f, hs = 0.4f, bs = 0.22f, push = 3.2f, lunge = 1.0f, h = Hgt.High, kd = true };
                case BrawlAct.LowPunch: return new Move { su = 0.07f, ac = 0.06f, re = 0.14f, dmg = 4f, reach = 1.0f, hs = 0.28f, bs = 0.16f, push = 2.0f, lunge = 0.8f, h = Hgt.Low };
                case BrawlAct.Kick: return new Move { su = 0.19f, ac = 0.08f, re = 0.30f, dmg = 11f, reach = 1.45f, hs = 0.45f, bs = 0.22f, push = 3.4f, lunge = 1.0f, h = Hgt.High };
                case BrawlAct.Sweep: return new Move { su = 0.17f, ac = 0.10f, re = 0.36f, dmg = 8f, reach = 1.4f, hs = 0.4f, bs = 0.2f, push = 2.5f, lunge = 0.6f, h = Hgt.Low, kd = true };
                case BrawlAct.AirPunch: return new Move { su = 0.05f, ac = 0.20f, re = 0.08f, dmg = 6f, reach = 1.0f, hs = 0.32f, bs = 0.18f, push = 2.0f, h = Hgt.Over };
                case BrawlAct.AirKick: return new Move { su = 0.08f, ac = 0.24f, re = 0.08f, dmg = 9f, reach = 1.25f, hs = 0.38f, bs = 0.2f, push = 2.6f, h = Hgt.Over };
                case BrawlAct.Special: return new Move { su = 0.26f, ac = 0.32f, re = 0.45f, dmg = 18f, reach = 1.0f, hs = 0.5f, bs = 0.3f, push = 4f, h = Hgt.Mid, kd = true };
            }
            return default;
        }

        public static bool IsAttack(BrawlAct a) => a >= BrawlAct.Jab && a <= BrawlAct.Special;
        static bool IsAir(BrawlAct a) => a == BrawlAct.Jump || a == BrawlAct.AirPunch || a == BrawlAct.AirKick || a == BrawlAct.Knock;
        static bool IsFree(BrawlAct a) => a == BrawlAct.Idle || a == BrawlAct.Walk || a == BrawlAct.Crouch;
        static bool Untouchable(BrawlAct a) => a == BrawlAct.Knock || a == BrawlAct.Down || a == BrawlAct.GetUp || a == BrawlAct.KO;

        /// <summary>A side of the fight: who it is, how to drive its body, and its simulated / replicated state.</summary>
        public class Fighter
        {
            public Combatant c;
            public PlayerHealth ph;
            public CombatBot bot;
            public TrainingBot dummy;
            public CharacterAnimator anim;
            public HumanoidRig rig;
            public BrawlBody body;
            public Vector3 startPos;
            public float startYaw;
            public int difficulty = 1;
            public bool IsLocalHuman => ph && ph == PlayerHealth.Local;
            public bool Remote => c && c.remote;
            /// <summary>A bot or a dummy: the authority's AI presses its buttons (wherever its body lives).</summary>
            public bool AI => c && !c.human;
            public string Name => c ? (string.IsNullOrEmpty(c.displayName) ? "Боец" : c.displayName) : "Боец";

            // ---- simulation (authority) / replicated state (mirror)
            public float x, y, vx, vy, kb;
            public int face = 1;
            public float hp = MaxHp, meter;
            public BrawlAct act;
            public float actT, stun, stunMax, invuln;
            public bool lowHit, contact, airAttacked, guard, crouch;
            public int combo, chain, wins;
            public float comboShow;
            public float bufP, bufK, bufS, bufJ, bufDashT;
            public int bufDash;
            public BrawlInput input;   // holds: current, edges: collected since the last sim step
            public float shake;        // hit-stop jitter of the one being hit

            // ---- local human input reading
            public float tapL = -9f, tapR = -9f;
            public bool prevL, prevR, prevU;

            // ---- rendering
            public float rx, ry, walkPhase, lastRx;
            public BrawlPose pose;
            public bool poseInit;

            // ---- AI
            public float aiThink, aiReactAt = -1f, aiHoldBlockUntil, aiPlanUntil;
            public int aiPlan, aiSeenAttack = -1, aiChainSerial = -1;
            public bool aiBlockLow;
            public int attackSerial;

            // ---- restore
            public readonly List<Renderer> hiddenRenderers = new List<Renderer>();
            public bool shadowsChanged, killed, grabbed;
            public float deadT, hideCheck;
        }

        // ------------------------------------------------------------------ steps

        float simAcc;

        void Simulate(float dt)
        {
            simAcc += dt;
            int guard = 0;
            while (simAcc >= Step && guard++ < 8)
            {
                simAcc -= Step;
                SimStep(Step);
            }
            if (guard >= 8) simAcc = 0f;
        }

        void SimStep(float dt)
        {
            bool control = phase == 1;
            if (hitStop > 0f)
            {
                hitStop -= dt;
                return;
            }
            simTime += dt;
            for (int i = 0; i < 2; i++)
            {
                var f = F[i];
                if (control && f.AI && f.c && f.c.alive) AIThink(f, F[1 - i], dt);
            }
            for (int i = 0; i < 2; i++) StepFighter(F[i], F[1 - i], dt, control);
            Pushbox();
            if (phase == 1)
            {
                CheckHit(F[0], F[1]);
                CheckHit(F[1], F[0]);
            }
            for (int i = 0; i < 2; i++)
            {
                var f = F[i]; var o = F[1 - i];
                if (IsFree(f.act) && f.y <= 0f && Mathf.Abs(o.x - f.x) > 0.05f) f.face = o.x > f.x ? 1 : -1;
            }
        }

        void StartAct(Fighter f, BrawlAct a)
        {
            f.act = a;
            f.actT = 0f;
            f.contact = false;
            f.bufP = f.bufK = f.bufS = 0f;
            f.bufDash = 0;
            f.guard = false;
            if (IsAttack(a))
            {
                f.attackSerial++;
                Fx(FxKind.Swing, f, f.c ? f.c.transform.position : center, a == BrawlAct.Kick || a == BrawlAct.Sweep || a == BrawlAct.Special);
                if (a == BrawlAct.Special) Fx(FxKind.Charge, f, center, true);
            }
        }

        void StepFighter(Fighter f, Fighter o, float dt, bool control)
        {
            byte e = control ? f.input.edges : (byte)0;
            f.input.edges = 0;
            var hd = control ? f.input : default;
            if ((e & BrawlInput.Punch) != 0) f.bufP = 0.13f;
            if ((e & BrawlInput.Kick) != 0) f.bufK = 0.13f;
            if ((e & BrawlInput.Special) != 0) f.bufS = 0.15f;
            if ((e & BrawlInput.Jump) != 0) f.bufJ = 0.1f;
            if ((e & BrawlInput.DashL) != 0) { f.bufDash = -1; f.bufDashT = 0.1f; }
            if ((e & BrawlInput.DashR) != 0) { f.bufDash = 1; f.bufDashT = 0.1f; }
            f.bufP = Mathf.Max(0f, f.bufP - dt); f.bufK = Mathf.Max(0f, f.bufK - dt);
            f.bufS = Mathf.Max(0f, f.bufS - dt); f.bufJ = Mathf.Max(0f, f.bufJ - dt);
            f.bufDashT -= dt; if (f.bufDashT <= 0f) f.bufDash = 0;
            f.actT += dt;
            f.invuln -= dt;
            f.comboShow -= dt;
            int dir = (hd.Has(BrawlInput.R) ? 1 : 0) - (hd.Has(BrawlInput.L) ? 1 : 0);
            bool down = hd.Has(BrawlInput.D), block = hd.Has(BrawlInput.B);
            if (!IsFree(f.act) && f.act != BrawlAct.Block) f.guard = false;

            switch (f.act)
            {
                case BrawlAct.Idle:
                case BrawlAct.Walk:
                case BrawlAct.Crouch:
                    f.crouch = down;
                    f.guard = false;
                    if (f.bufS > 0f && f.meter >= MaxMeter) { f.meter = 0f; StartAct(f, BrawlAct.Special); break; }
                    if (f.bufP > 0f) { f.chain = 0; StartAct(f, down ? BrawlAct.LowPunch : BrawlAct.Jab); break; }
                    if (f.bufK > 0f) { StartAct(f, down ? BrawlAct.Sweep : BrawlAct.Kick); break; }
                    if (f.bufDash != 0) { StartAct(f, f.bufDash == f.face ? BrawlAct.DashF : BrawlAct.DashB); if (f.act == BrawlAct.DashB) f.invuln = 0.14f; break; }
                    if (f.bufJ > 0f && !down)
                    {
                        StartAct(f, BrawlAct.Jump);
                        f.vy = 6.6f; f.vx = dir * 2.8f; f.y = 0.001f; f.airAttacked = false;
                        Fx(FxKind.Jump, f, center, false);
                        break;
                    }
                    if (block) { f.guard = true; f.vx = 0f; SetFree(f, down ? BrawlAct.Crouch : BrawlAct.Idle); break; }
                    if (down) { f.vx = 0f; SetFree(f, BrawlAct.Crouch); break; }
                    if (dir != 0) { f.vx = dir * (dir == f.face ? 2.4f : 1.9f); SetFree(f, BrawlAct.Walk); }
                    else { f.vx = 0f; SetFree(f, BrawlAct.Idle); }
                    break;
                case BrawlAct.Jump:
                    if (!f.airAttacked && f.bufP > 0f) { f.airAttacked = true; StartAct(f, BrawlAct.AirPunch); }
                    else if (!f.airAttacked && f.bufK > 0f) { f.airAttacked = true; StartAct(f, BrawlAct.AirKick); }
                    break;
                case BrawlAct.Block:
                    f.guard = true;
                    f.crouch = down;
                    f.vx = Mathf.MoveTowards(f.vx, 0f, 14f * dt);
                    f.stun -= dt;
                    if (f.stun <= 0f) SetFree(f, BrawlAct.Idle);
                    break;
                case BrawlAct.Hit:
                    f.vx = Mathf.MoveTowards(f.vx, 0f, 12f * dt);
                    f.stun -= dt;
                    if (f.stun <= 0f) { f.combo = 0; SetFree(f, BrawlAct.Idle); }
                    break;
                case BrawlAct.Down:
                    f.vx = Mathf.MoveTowards(f.vx, 0f, 10f * dt);
                    f.stun -= dt;
                    if (f.stun <= 0f && phase <= 1) { StartAct(f, BrawlAct.GetUp); f.invuln = 0.5f; }
                    break;
                case BrawlAct.GetUp:
                    f.vx = 0f;
                    if (f.actT >= 0.42f) { f.combo = 0; SetFree(f, BrawlAct.Idle); }
                    break;
                case BrawlAct.DashF:
                case BrawlAct.DashB:
                    f.vx = f.face * (f.act == BrawlAct.DashF ? 8.5f : -7.5f) * (1f - Mathf.Clamp01(f.actT / 0.22f) * 0.6f);
                    if (f.actT >= 0.22f) { f.vx = 0f; SetFree(f, BrawlAct.Idle); }
                    break;
                case BrawlAct.KO:
                case BrawlAct.Knock:
                    if (f.y <= 0f) f.vx = Mathf.MoveTowards(f.vx, 0f, 10f * dt);
                    break;
                case BrawlAct.Win:
                case BrawlAct.Lose:
                    f.vx = Mathf.MoveTowards(f.vx, 0f, 10f * dt);
                    break;
                default:
                    if (IsAttack(f.act)) StepAttack(f, dt, down);
                    break;
            }

            // physics
            bool air = IsAir(f.act) || f.y > 0f || f.vy > 0f;
            if (air)
            {
                f.vy -= Gravity * dt;
                f.y += f.vy * dt;
                if (f.y <= 0f)
                {
                    f.y = 0f;
                    f.vy = 0f;
                    if (f.act == BrawlAct.Knock) { StartAct(f, BrawlAct.Down); f.stun = 0.65f; Fx(FxKind.Land, f, center, true); }
                    else if (f.act == BrawlAct.KO) Fx(FxKind.Land, f, center, true);
                    else if (f.act == BrawlAct.Jump || f.act == BrawlAct.AirPunch || f.act == BrawlAct.AirKick)
                    {
                        f.vx = 0f;
                        SetFree(f, BrawlAct.Idle);
                        f.actT = 0f;
                        Fx(FxKind.Land, f, center, false);
                    }
                }
            }
            f.x += (f.vx + f.kb) * dt;
            f.kb = Mathf.MoveTowards(f.kb, 0f, 14f * dt);
            f.x = Mathf.Clamp(f.x, -StageHalf + WallPad, StageHalf - WallPad);
        }

        static void SetFree(Fighter f, BrawlAct a)
        {
            if (f.act != a) { f.act = a; f.actT = 0f; }
        }

        void StepAttack(Fighter f, float dt, bool down)
        {
            var m = M(f.act);
            bool airMove = f.act == BrawlAct.AirPunch || f.act == BrawlAct.AirKick;
            if (f.act == BrawlAct.Special)
            {
                if (f.actT < m.su) f.vx = 0f;
                else if (f.actT < m.su + m.ac) f.vx = f.face * 11.5f;
                else f.vx = Mathf.MoveTowards(f.vx, 0f, 40f * dt);
            }
            else if (!airMove)
                f.vx = f.actT < m.su + m.ac ? f.face * m.lunge * (1f - f.actT / (m.su + m.ac)) : 0f;

            // chains on contact: jab → cross → uppercut, low jab → low jab, punch → kick, anything → super
            if (f.contact && f.actT >= m.su && !airMove)
            {
                if (f.bufS > 0f && f.meter >= MaxMeter && f.act != BrawlAct.Special) { f.meter = 0f; StartAct(f, BrawlAct.Special); return; }
                if (f.bufP > 0f)
                {
                    if (f.act == BrawlAct.Jab) { StartAct(f, down ? BrawlAct.LowPunch : BrawlAct.Cross); return; }
                    if (f.act == BrawlAct.Cross) { StartAct(f, BrawlAct.Upper); return; }
                    if (f.act == BrawlAct.LowPunch && f.chain < 1) { f.chain++; StartAct(f, BrawlAct.LowPunch); return; }
                }
                if (f.bufK > 0f && (f.act == BrawlAct.Jab || f.act == BrawlAct.Cross || f.act == BrawlAct.LowPunch))
                {
                    StartAct(f, down || f.act == BrawlAct.LowPunch ? BrawlAct.Sweep : BrawlAct.Kick);
                    return;
                }
            }
            if (f.actT >= m.Total)
            {
                if (airMove) { if (f.y > 0f) { f.act = BrawlAct.Jump; } }
                else { f.vx = 0f; SetFree(f, down ? BrawlAct.Crouch : BrawlAct.Idle); f.crouch = down; }
            }
        }

        void Pushbox()
        {
            var a = F[0]; var b = F[1];
            if (Mathf.Abs(a.y - b.y) > 1.3f) return;
            if (a.act == BrawlAct.KO || b.act == BrawlAct.KO) return;
            float dx = b.x - a.x;
            float s = dx >= 0f ? 1f : -1f;
            float gap = Mathf.Abs(dx);
            if (gap >= Body) return;
            float push = (Body - gap) * 0.5f;
            a.x -= s * push; b.x += s * push;
            float lim = StageHalf - WallPad;
            // at a wall the other one gets pushed instead
            if (a.x < -lim) { b.x += -lim - a.x; a.x = -lim; }
            if (a.x > lim) { b.x -= a.x - lim; a.x = lim; }
            if (b.x < -lim) { a.x += -lim - b.x; b.x = -lim; }
            if (b.x > lim) { a.x -= b.x - lim; b.x = lim; }
        }

        // ------------------------------------------------------------------ hits

        bool Crouching(Fighter d) => d.y <= 0f && (d.act == BrawlAct.Crouch || d.act == BrawlAct.LowPunch || d.act == BrawlAct.Sweep
                                                   || (d.act == BrawlAct.Block && d.crouch) || (d.guard && d.crouch));

        void CheckHit(Fighter a, Fighter d)
        {
            if (!IsAttack(a.act) || a.contact) return;
            var m = M(a.act);
            if (a.actT < m.su || a.actT > m.su + m.ac) return;
            if (d.invuln > 0f || Untouchable(d.act)) return;
            float dist = (d.x - a.x) * a.face;
            if (dist < -0.15f || dist > m.reach) return;
            bool dAir = d.y > 0.05f;
            bool dCrouch = Crouching(d);
            switch (m.h)
            {
                case Hgt.High: if (dCrouch && !dAir) return; if (dAir && d.y > 1.1f) return; break;
                case Hgt.Low: if (dAir) return; break;
                case Hgt.Mid: if (dAir && d.y > 1.1f) return; break;
                case Hgt.Over: if (Mathf.Abs(a.y - d.y) > 1.3f) return; break;
            }
            a.contact = true;
            bool faces = d.face == -a.face || Mathf.Abs(d.x - a.x) < 0.1f;
            bool canBlock = d.guard && !dAir && faces && (IsFree(d.act) || d.act == BrawlAct.Block);
            bool blocked = canBlock && (dCrouch ? m.h != Hgt.Over : m.h != Hgt.Low);
            float hy = m.h == Hgt.Low ? 0.35f : m.h == Hgt.High ? 1.5f : m.h == Hgt.Over ? 1.45f : 1.2f;
            Vector3 point = World(d.x - a.face * 0.25f, d.y + (dCrouch && m.h != Hgt.Low ? hy * 0.7f : hy));
            bool heavy = m.dmg >= 9f;
            bool atWall = Mathf.Abs(d.x) >= StageHalf - WallPad - 0.05f && Mathf.Sign(d.x) == a.face;

            if (blocked)
            {
                float chip = Mathf.Max(1f, Mathf.Round(m.dmg * (a.act == BrawlAct.Special ? 0.25f : 0.15f)));
                d.hp = a.act == BrawlAct.Special ? Mathf.Max(0f, d.hp - chip) : Mathf.Max(1f, d.hp - chip);
                d.act = BrawlAct.Block; d.actT = 0f; d.stun = m.bs; d.stunMax = m.bs;
                d.vx = a.face * m.push * 0.8f;
                a.meter = Mathf.Min(MaxMeter, a.meter + 3f);
                d.meter = Mathf.Min(MaxMeter, d.meter + 2f);
                if (atWall) a.kb = -a.face * m.push * 0.8f;
                hitStop = 0.05f;
                d.shake = 0.05f;
                Fx(FxKind.Block, d, point, heavy);
                if (d.hp <= 0f) KO(a, d, point);
                return;
            }

            float scale = Mathf.Max(0.5f, 1f - 0.12f * d.combo);
            float dmg = Mathf.Max(1f, Mathf.Round(m.dmg * scale));
            d.hp = Mathf.Max(0f, d.hp - dmg);
            d.combo++;
            d.comboShow = 1.4f;
            a.meter = Mathf.Min(MaxMeter, a.meter + 7f);
            d.meter = Mathf.Min(MaxMeter, d.meter + 5f);
            d.guard = false;
            if (d.hp <= 0f) { KO(a, d, point); return; }
            if (m.kd || dAir)
            {
                d.act = BrawlAct.Knock; d.actT = 0f;
                d.vy = 4.6f; d.vx = a.face * 3.2f; d.y = Mathf.Max(d.y, 0.01f);
                hitStop = 0.12f;
                Fx(FxKind.HitHeavy, d, point, true);
            }
            else
            {
                d.act = BrawlAct.Hit; d.actT = 0f; d.stun = m.hs; d.stunMax = m.hs;
                d.lowHit = m.h == Hgt.Low;
                d.vx = a.face * m.push;
                hitStop = heavy ? 0.1f : 0.065f;
                Fx(heavy ? FxKind.HitHeavy : FxKind.Hit, d, point, heavy);
            }
            d.shake = hitStop;
            if (atWall) a.kb = -a.face * m.push;
        }

        void KO(Fighter a, Fighter d, Vector3 point)
        {
            d.hp = 0f;
            d.act = BrawlAct.KO; d.actT = 0f;
            d.vy = 5.2f; d.vx = a.face * 4.2f; d.y = Mathf.Max(d.y, 0.01f);
            d.guard = false;
            hitStop = 0.28f;
            d.shake = 0.28f;
            Fx(FxKind.KO, d, point, true);
            EndRound(1, a == F[0] ? 0 : 1);
        }
    }
}
