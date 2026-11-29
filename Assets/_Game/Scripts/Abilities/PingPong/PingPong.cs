using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;

namespace FPS
{
    /// <summary>
    /// "Пинг-понг" ability: the caster drags the nearest enemy (within the radius) into a game of pong. Both freeze
    /// where they stand and are untouchable while it lasts; a holographic table floats between them for everybody to
    /// watch (<see cref="PingPongHolo"/>) and the players get the court as a full-screen overlay
    /// (<see cref="PingPongHUD"/>) with their own paddle at the bottom. Paddles only move left / right (A/D, ←/→,
    /// the mouse or a stick); where the ball meets the paddle sets the angle it flies back at, every return makes it
    /// faster. Sudden death: whoever misses the ball loses and blows up like a tic-tac-toe loser. The caster serves.
    ///
    /// Court units: x and y in [-1, 1]; y = -1 is the caster's (X) end, y = +1 the opponent's (O).
    ///
    /// Online: the caster's machine is the authority — it simulates the ball and the AI paddles on a fixed 120 Hz step
    /// and broadcasts the state ~20×/s (AbilityNetEvent.PingPong; spectators draw their hologram from it too). A
    /// fighter simulated on another machine gets a mirror game there (effect Start): its owner freezes it and keeps it
    /// untouchable, and a human there plays his paddle locally (instant feel) and reports it ~20×/s (effect Paddle).
    /// The authority accepts a hit anywhere that paddle was reported during the last quarter second, which absorbs the
    /// lag. At the end (effect End) every owner releases its own fighter and blows it up if it lost; a mirror gives up
    /// when the authority goes silent.
    /// </summary>
    public class PingPong : MonoBehaviour
    {
        public static readonly List<PingPong> Active = new List<PingPong>();
        public const string Weapon = "Пинг-понг";

        // ------------------------------------------------------------------ tuning (court units / seconds)
        /// <summary>Distance of each paddle line from the center line.</summary>
        public const float PadY = 0.86f;
        public const float PadHalfW = 0.2f;
        public const float PadHalfT = 0.025f;
        public const float BallR = 0.032f;
        public const float StartSpeed = 1.05f;
        /// <summary>Speed factor applied on every paddle hit.</summary>
        public const float SpeedUp = 1.08f;
        public const float MaxSpeed = 3.5f;
        /// <summary>Top speed of a human paddle (keys; the mouse gets a little more).</summary>
        public const float HumanPadSpeed = 2.7f;
        public const float CountdownTime = 2.4f;
        public const float ResultTime = 2.1f;
        const float Step = 1f / 120f;
        const float MaxAngle = 60f;
        const float LagWindow = 0.25f;
        const float SyncInterval = 0.05f;

        public enum Phase : byte { Countdown, Play, Over }
        enum Role : byte { Authority, Mirror, Spectator }

        // effect sub-opcodes (to the owner of a fighter)
        const byte OpStart = 1, OpPaddle = 2, OpEnd = 3, OpReject = 4;
        // broadcast sub-opcodes (caster's machine → everybody)
        const byte EvState = 1, EvEnd = 2;

        /// <summary>One end of the table.</summary>
        public class Side
        {
            public Combatant c;
            public PlayerHealth ph;
            public CombatBot bot;
            public TrainingBot dummy;
            /// <summary>0 = X (caster, bottom end y = -1), 1 = O.</summary>
            public int index;
            public bool IsLocalHuman => ph && ph == PlayerHealth.Local;
            public bool Remote => c && c.remote;
            /// <summary>The paddle is driven by the authority's AI (bots and dummies, wherever they live).</summary>
            public bool AI => c && !c.human;

            // paddle
            public float x, prevX, vel, view;
            // local human input (court space)
            public float inAxis, mouseX;
            public bool useMouse;
            // AI profile & state
            public float maxSpeed, reaction, sigma0, sigmaK, spread;
            public float reactT, aimErr, target, wobble;
            // a remote human's paddle as last reported, and the recent reports (lag compensation)
            public float netX;
            public readonly float[] histX = new float[16];
            public readonly float[] histT = new float[16];
            public int histI;
        }

        readonly Side[] sides = new Side[2];
        public Side X => sides[0];
        public Side O => sides[1];
        public Phase Stage { get; private set; }
        /// <summary>0 still playing (or aborted), 1 X won, 2 O won.</summary>
        public int Winner { get; private set; }
        /// <summary>Paddle returns in this rally.</summary>
        public int Hits { get; private set; }
        public float CountdownLeft => Stage == Phase.Countdown ? Mathf.Max(0f, phaseT) : 0f;
        public float SpeedMul => (Stage == Phase.Countdown ? StartSpeed : speed) / StartSpeed;
        public static float MaxSpeedMul => MaxSpeed / StartSpeed;
        /// <summary>Ball position to draw (interpolated on the authority, extrapolated on mirrors).</summary>
        public Vector2 BallView { get; private set; }
        public Vector2 BallVelocity => vel;
        /// <summary>The caster serves.</summary>
        public Side Server => X;
        public bool HasLocalHuman => X.IsLocalHuman || O.IsLocalHuman;

        /// <summary>A paddle returned the ball: (side index, court point).</summary>
        public event System.Action<int, Vector2> PaddleHit;
        public event System.Action<Vector2> WallHit;
        /// <summary>The ball got past this side's paddle (side index) — the game is decided.</summary>
        public event System.Action<int> Missed;
        public event System.Action Served;

        int id;
        Role role;
        Vector2 ball, prevBall, vel;
        float speed = StartSpeed, acc, phaseT, rallyT, syncT, padSendT, life, lastNetT;
        // mirrors / spectators: the last state from the authority
        Vector2 netBall, netVel, corr, lastView;
        float netT;
        bool gotState;
        bool released;
        PingPongHolo holo;
        static bool allowKill;
        static readonly Dictionary<int, float> recentlyEnded = new Dictionary<int, float>();

        // ------------------------------------------------------------------ queries

        public static PingPong Of(Combatant c)
        {
            if (!c) return null;
            foreach (var g in Active) if (g && !g.released && (g.X.c == c || g.O.c == c)) return g;
            return null;
        }

        public static bool InGame(Combatant c) => Of(c) != null;

        /// <summary>Damage hook: both players are untouchable while the game lasts (the loser's blast excepted).</summary>
        public static bool Protects(Combatant victim) => !allowKill && InGame(victim);

        public Side SideOf(Combatant c) => !c ? null : X.c == c ? X : O.c == c ? O : null;
        public Side Other(Side s) => s == X ? O : X;
        public float PadView(int index) => sides[index].view;
        /// <summary>0 = X (caster), 1 = O.</summary>
        public Side SideAt(int index) => sides[index];

        static float LineOf(int index) => (index == 0 ? -1f : 1f) * (PadY - PadHalfT - BallR);

        // ------------------------------------------------------------------ start (authority)

        /// <summary>Caster side. False (with a reason for the HUD) if there is nobody to play with.</summary>
        public static bool Begin(Combatant caster, float radius, out string why)
        {
            why = null;
            if (!caster || !caster.alive || caster.remote) return false;
            if (radius <= 0f) radius = 14f;
            Combatant best = null;
            float bestD = radius;
            foreach (var c in Combatant.All)
            {
                if (!c || !c.alive || c.IsClone || !caster.IsEnemyOf(c) || !c.gameObject.activeInHierarchy) continue;
                if (MiniGames.Busy(c) || KnifeDuel.InDuel(c) || SkyArena.IsGunner(c)) continue;
                if (c.remote) { if (!c.abilities || c.netId == 0 || !Net.Active) continue; } // another machine's fighter: reachable by messages
                else if (!c.GetComponent<PlayerHealth>() && !c.GetComponent<CombatBot>() && !c.GetComponent<TrainingBot>()) continue;
                float d = Vector3.Distance(c.transform.position, caster.transform.position);
                if (d < bestD) { bestD = d; best = c; }
            }
            if (!best) { why = $"Нет соперника рядом ({radius:0} м)"; return false; }
            var go = new GameObject("PingPong");
            go.AddComponent<PingPong>().Init(caster, best, Random.Range(1, int.MaxValue), Role.Authority);
            return true;
        }

        Side MakeSide(Combatant c, int index)
        {
            var s = new Side { c = c, index = index, ph = c.GetComponent<PlayerHealth>(), bot = c.GetComponent<CombatBot>(), dummy = c.GetComponent<TrainingBot>() };
            int diff = s.bot ? s.bot.difficulty : 1; // dummies and other machines' bots: medium
            switch (diff)
            {
                case 0: s.maxSpeed = 1.75f; s.reaction = 0.28f; s.sigma0 = 0.04f; s.sigmaK = 0.09f; s.spread = 0.05f; break;
                case 2: s.maxSpeed = 2.45f; s.reaction = 0.13f; s.sigma0 = 0.02f; s.sigmaK = 0.05f; s.spread = 0.12f; break;
                default: s.maxSpeed = 2.1f; s.reaction = 0.2f; s.sigma0 = 0.03f; s.sigmaK = 0.07f; s.spread = 0.09f; break;
            }
            s.wobble = Random.Range(0f, 10f);
            return s;
        }

        void Init(Combatant x, Combatant o, int gameId, Role r)
        {
            id = gameId;
            role = r;
            sides[0] = MakeSide(x, 0);
            sides[1] = MakeSide(o, 1);
            Active.Add(this);
            lastNetT = Time.unscaledTime;
            Stage = Phase.Countdown;
            phaseT = CountdownTime;
            ball = prevBall = netBall = ServePos();
            BallView = lastView = ball;
            if (role != Role.Spectator)
            {
                foreach (var s in sides) if (!s.Remote) Freeze(s);
                foreach (var s in sides)
                {
                    Vector3 p = s.c.transform.position + Vector3.up * 1.2f;
                    FX.Ensure().Puff(p, Vector3.up, 10, 1f, new Vector2(0.3f, 1.2f), new Vector2(0.4f, 0.8f), new Vector2(0.4f, 0.8f),
                                     new Color(0.6f, 1f, 0.75f, 0.5f), new Color(0.3f, 0.9f, 0.5f, 0.4f));
                    ProcAudio.PlayAt(Sfx.Warp, p, 0.5f, 0.05f);
                }
            }
            holo = PingPongHolo.Create(this);
            if (HasLocalHuman)
            {
                PingPongHUD.Ensure().Open(this);
                var me = X.IsLocalHuman ? X : O;
                if (me == O && X.c && me.c.abilities) // dragged in by somebody else
                    me.c.abilities.Notify(AbilityDB.Get(AbilityType.PingPong).name, $"Вас вызвал {X.c.displayName}. A/D — ракетка", AbilityDB.Get(AbilityType.PingPong).color);
            }
            if (role == Role.Authority)
            {
                // the opponent lives on another machine: its owner freezes it there (and shows the court to a human)
                foreach (var s in sides)
                    if (s.Remote) SendEffect(s.c, X.c, w => { w.Write(OpStart); w.Write(id); w.Write((short)X.c.netId); w.Write((short)O.c.netId); });
                SendState();
            }
        }

        static void SendEffect(Combatant target, Combatant sender, System.Action<BinaryWriter> body)
        {
            if (!Net.Active || !target || target.netId == 0 || !sender) return;
            NetGame.SendAbilityEffect(target, sender, AbilityNetEffect.PingPong, w => body(w));
        }

        void Freeze(Side s)
        {
            if (s.c.abilities) s.c.abilities.ClearStatus();
            if (s.ph)
            {
                s.ph.motor.Locked = true;
                if (s.IsLocalHuman) GameInput.ModalUI = true; // all normal controls off; the keys are read raw below
            }
            else if (s.bot) { s.bot.CancelMelee(); s.bot.ExternalControl = true; }
            else if (s.dummy) s.dummy.ExternalControl = true;
            // face each other
            var o = Other(s);
            if (!o.c) return;
            Vector3 to = o.c.transform.position - s.c.transform.position; to.y = 0f;
            if (to.sqrMagnitude > 0.01f)
            {
                if (s.ph) s.ph.playerCam.SetLook(Quaternion.LookRotation(to).eulerAngles.y, s.ph.playerCam.Pitch);
                else s.c.transform.rotation = Quaternion.LookRotation(to);
            }
        }

        void KeepFrozen(Side s)
        {
            if (s.Remote || !s.c) return;
            if (s.ph)
            {
                s.ph.motor.Locked = true;
                if (s.IsLocalHuman) GameInput.ModalUI = true;
            }
            else if (s.bot && !s.bot.ExternalControl) s.bot.ExternalControl = true;
            else if (s.dummy && !s.dummy.ExternalControl) s.dummy.ExternalControl = true;
        }

        void Release(Side s)
        {
            if (s == null || !s.c || s.Remote || role == Role.Spectator) return;
            if (s.ph)
            {
                if (!s.ph.IsDead) s.ph.motor.Locked = false;
                if (s.IsLocalHuman)
                {
                    GameInput.ModalUI = false;
                    if (!s.ph.IsDead && !PauseMenu.IsOpen) { Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false; }
                }
            }
            else if (s.bot && s.bot.IsAlive) { s.bot.ExternalControl = false; s.bot.Stun(0.4f); }
            else if (s.dummy && s.dummy.IsAlive) s.dummy.ExternalControl = false;
        }

        static bool Valid(Side s) => s.c && s.c.gameObject.activeInHierarchy && s.c.alive;

        // ------------------------------------------------------------------ update

        void Update()
        {
            if (released) return;
            float dt = Time.deltaTime;
            life += Time.unscaledDeltaTime;
            switch (role)
            {
                case Role.Authority: AuthorityUpdate(dt); break;
                case Role.Mirror: MirrorUpdate(dt); break;
                default: SpectatorUpdate(dt); break;
            }
        }

        void AuthorityUpdate(float dt)
        {
            if (!Valid(X) || !Valid(O) || (MatchManager.Instance && MatchManager.Instance.Ended) || TimeRewind.Playing) { Finish(true); return; }
            KeepFrozen(X); KeepFrozen(O);
            if (dt <= 0f) return; // paused
            foreach (var s in sides) if (s.IsLocalHuman) ReadLocalInput(s);
            acc = Mathf.Min(acc + dt, 0.25f);
            while (acc >= Step)
            {
                acc -= Step;
                Sim(Step);
                if (released) return;
            }
            float a = acc / Step;
            BallView = Vector2.LerpUnclamped(prevBall, ball, a);
            foreach (var s in sides) s.view = Mathf.LerpUnclamped(s.prevX, s.x, a);
            syncT -= dt;
            if (syncT <= 0f) SendState();
        }

        /// <summary>One fixed step of the authoritative game.</summary>
        void Sim(float dt)
        {
            prevBall = ball;
            foreach (var s in sides)
            {
                s.prevX = s.x;
                if (s.AI) MoveAI(s, dt);
                else if (s.Remote) MoveRemote(s, dt);
                else MoveHuman(s, dt);
            }
            switch (Stage)
            {
                case Phase.Countdown:
                    phaseT -= dt;
                    ball = prevBall = ServePos(); // the ball rides on the server's paddle
                    if (phaseT <= 0f) Serve();
                    break;
                case Phase.Play:
                    rallyT += dt;
                    StepBall(dt);
                    break;
                case Phase.Over:
                    ball += vel * dt; // flies on past the paddle that missed it
                    phaseT -= dt;
                    if (phaseT <= 0f) Finish(false);
                    break;
            }
        }

        Vector2 ServePos()
        {
            var s = Server;
            return new Vector2(Mathf.Clamp(s.x, -1f + BallR, 1f - BallR), LineOf(s.index) + (s.index == 0 ? 0.004f : -0.004f));
        }

        static Vector2 Dir(float angleDeg, int hitterIndex)
        {
            float r = angleDeg * Mathf.Deg2Rad;
            return new Vector2(Mathf.Sin(r), Mathf.Cos(r) * (hitterIndex == 0 ? 1f : -1f));
        }

        float SpeedCap => MaxSpeed + Mathf.Max(0f, rallyT - 50f) * 0.08f; // an endless rally finally gets out of hand

        void Serve()
        {
            Stage = Phase.Play;
            phaseT = 0f;
            rallyT = 0f;
            speed = StartSpeed;
            float ang = Random.Range(12f, 32f) * (Random.value < 0.5f ? -1f : 1f);
            vel = Dir(ang, Server.index) * speed;
            PrepareAI(Other(Server));
            Served?.Invoke();
            SendState();
        }

        void StepBall(float dt)
        {
            Vector2 p0 = ball, p1 = ball + vel * dt;
            const float w = 1f - BallR;
            if (p1.x > w) { p1.x = 2f * w - p1.x; vel.x = -Mathf.Abs(vel.x); WallHit?.Invoke(new Vector2(w, p1.y)); }
            else if (p1.x < -w) { p1.x = -2f * w - p1.x; vel.x = Mathf.Abs(vel.x); WallHit?.Invoke(new Vector2(-w, p1.y)); }

            var s = vel.y < 0f ? X : O;
            float line = LineOf(s.index);
            bool crossed = s.index == 0 ? p0.y > line && p1.y <= line : p0.y < line && p1.y >= line;
            if (crossed)
            {
                float k = Mathf.Abs(p1.y - p0.y) > 1e-6f ? (line - p0.y) / (p1.y - p0.y) : 1f;
                float cx = Mathf.Lerp(p0.x, p1.x, k);
                if (Covers(s, cx))
                {
                    // classic pong control: the farther from the paddle's center, the sharper the angle (+ a bit of the paddle's motion)
                    float off = Mathf.Clamp((cx - s.x) / (PadHalfW + BallR), -1f, 1f);
                    // (court space for both ends: hitting right of center / moving right sends the ball to +x)
                    float english = Mathf.Clamp(s.vel / HumanPadSpeed, -1f, 1f) * 12f;
                    float ang = Mathf.Clamp(off * 55f + english, -MaxAngle, MaxAngle);
                    speed = Mathf.Min(speed * SpeedUp, Mathf.Max(speed, SpeedCap));
                    vel = Dir(ang, s.index) * speed;
                    p1 = new Vector2(cx, line) + vel * (dt * (1f - k));
                    Hits++;
                    ball = p1;
                    PaddleHit?.Invoke(s.index, new Vector2(cx, line));
                    PrepareAI(Other(s));
                    SendState();
                    return;
                }
                ball = p1;
                Miss(s);
                return;
            }
            ball = p1;
            if (ball.y < -1.05f) Miss(X);       // (safety: slipped past without a crossing)
            else if (ball.y > 1.05f) Miss(O);
        }

        bool Covers(Side s, float cx)
        {
            const float reach = PadHalfW + BallR + 0.012f; // a hair of leniency
            if (Mathf.Abs(cx - s.x) <= reach) return true;
            if (s.Remote && !s.AI)
            {
                // lag compensation: anywhere this paddle was reported during the last quarter second counts
                if (Mathf.Abs(cx - s.netX) <= reach) return true;
                float now = Time.unscaledTime;
                for (int i = 0; i < s.histX.Length; i++)
                    if (s.histT[i] > 0f && now - s.histT[i] <= LagWindow && Mathf.Abs(cx - s.histX[i]) <= reach) return true;
            }
            return false;
        }

        void Miss(Side loser)
        {
            if (Stage == Phase.Over) return;
            Stage = Phase.Over;
            Winner = loser.index == 0 ? 2 : 1;
            phaseT = ResultTime;
            Missed?.Invoke(loser.index);
            SendState();
        }

        // ------------------------------------------------------------------ paddles

        void ReadLocalInput(Side s)
        {
            float axis = 0f;
            if (!PauseMenu.IsOpen)
            {
                var k = Keyboard.current;
                if (k != null)
                {
                    if (k.leftArrowKey.isPressed || GameSettings.Held(BindAction.MoveLeft)) axis -= 1f;
                    if (k.rightArrowKey.isPressed || GameSettings.Held(BindAction.MoveRight)) axis += 1f;
                }
                var g = Gamepad.current;
                if (g != null)
                {
                    float gx = g.leftStick.x.ReadValue();
                    if (Mathf.Abs(gx) > 0.2f) axis += gx;
                    if (g.dpad.left.isPressed) axis -= 1f;
                    if (g.dpad.right.isPressed) axis += 1f;
                }
                axis = Mathf.Clamp(axis, -1f, 1f);
                var m = Mouse.current;
                if (axis != 0f) s.useMouse = false;
                else if (m != null && m.delta.ReadValue().sqrMagnitude > 9f) s.useMouse = true;
                if (s.useMouse && m != null && PingPongHUD.Instance && PingPongHUD.Instance.ScreenToCourtX(m.position.ReadValue(), out float mx))
                    s.mouseX = mx;
            }
            // the opponent's end is seen turned around: screen-left is court-right for him
            s.inAxis = s.index == 1 ? -axis : axis;
        }

        void MoveHuman(Side s, float dt)
        {
            if (Stage == Phase.Over) { s.vel = 0f; return; }
            float want;
            if (s.useMouse) want = Mathf.Clamp((s.mouseX - s.x) * 16f, -HumanPadSpeed * 1.15f, HumanPadSpeed * 1.15f);
            else want = s.inAxis * HumanPadSpeed;
            float accel = Mathf.Abs(want) > Mathf.Abs(s.vel) && Mathf.Sign(want) == Mathf.Sign(s.vel) ? 35f : 60f;
            s.vel = Mathf.MoveTowards(s.vel, want, accel * dt);
            Clamp(s, s.x + s.vel * dt);
        }

        void MoveRemote(Side s, float dt)
        {
            float nx = Mathf.MoveTowards(s.x, s.netX, 7f * dt);
            s.vel = (nx - s.x) / dt;
            s.x = nx;
        }

        static void Clamp(Side s, float x)
        {
            const float lim = 1f - PadHalfW;
            if (x > lim) { x = lim; if (s.vel > 0f) s.vel = 0f; }
            else if (x < -lim) { x = -lim; if (s.vel < 0f) s.vel = 0f; }
            s.x = x;
        }

        /// <summary>The ball now flies toward this AI side: it reacts after a moment and aims with an error that grows with the speed.</summary>
        void PrepareAI(Side s)
        {
            if (!s.AI) return;
            s.reactT = s.reaction * Random.Range(0.75f, 1.3f);
            float sigma = s.sigma0 + s.sigmaK * Mathf.Max(0f, speed - StartSpeed);
            s.aimErr = Gauss() * sigma + Random.Range(-s.spread, s.spread);
        }

        void MoveAI(Side s, float dt)
        {
            float tgt;
            switch (Stage)
            {
                case Phase.Countdown:
                    // the server shuffles about with the ball on its paddle, the receiver waits in the middle
                    tgt = s == Server ? Mathf.Sin(life * 1.6f + s.wobble) * 0.3f : 0f;
                    break;
                case Phase.Play:
                {
                    bool incoming = s.index == 0 ? vel.y < 0f : vel.y > 0f;
                    if (incoming)
                    {
                        if (s.reactT > 0f) { s.reactT -= dt; tgt = s.target; }
                        else tgt = Predict(s.index) + s.aimErr;
                    }
                    else tgt = ball.x * 0.35f + Mathf.Sin(life * 2.3f + s.wobble) * 0.04f; // drift back, shadowing the ball
                    break;
                }
                default: tgt = s.x; break;
            }
            s.target = tgt;
            float want = Stage == Phase.Over ? 0f : Mathf.Clamp((tgt - s.x) * 12f, -s.maxSpeed, s.maxSpeed);
            s.vel = Mathf.MoveTowards(s.vel, want, 18f * dt);
            Clamp(s, s.x + s.vel * dt);
        }

        /// <summary>Where the ball will cross this side's paddle line (wall bounces folded in).</summary>
        float Predict(int index)
        {
            if (Mathf.Abs(vel.y) < 1e-4f) return ball.x;
            float t = (LineOf(index) - ball.y) / vel.y;
            if (t < 0f) return ball.x;
            return Fold(ball.x + vel.x * t);
        }

        /// <summary>Reflects an unbounded x into the court between the side walls.</summary>
        static float Fold(float x)
        {
            const float w = 1f - BallR;
            float p = Mathf.Repeat(x + w, 4f * w);
            return p <= 2f * w ? p - w : 3f * w - p;
        }

        static float Gauss()
        {
            float u1 = Mathf.Max(1e-6f, Random.value), u2 = Random.value;
            return Mathf.Sqrt(-2f * Mathf.Log(u1)) * Mathf.Cos(2f * Mathf.PI * u2);
        }

        // ------------------------------------------------------------------ mirrors & spectators

        void MirrorUpdate(float dt)
        {
            Side mine = null;
            foreach (var s in sides) if (!s.Remote) { KeepFrozen(s); if (s.IsLocalHuman) mine = s; }
            foreach (var s in sides) if (!s.Remote && !Valid(s)) { Finish(true); return; }
            // the caster's machine went quiet (left, crashed): let go
            if (Time.unscaledTime - lastNetT > 4f || life > 600f || !X.c || !O.c || (MatchManager.Instance && MatchManager.Instance.Ended)) { Finish(true); return; }
            if (Stage == Phase.Countdown) phaseT -= dt;
            if (mine != null && dt > 0f)
            {
                // our own paddle: simulated here for an instant feel, reported to the authority
                ReadLocalInput(mine);
                acc = Mathf.Min(acc + dt, 0.25f);
                while (acc >= Step) { acc -= Step; mine.prevX = mine.x; MoveHuman(mine, Step); }
                mine.view = Mathf.LerpUnclamped(mine.prevX, mine.x, acc / Step);
                padSendT -= Time.unscaledDeltaTime;
                if (padSendT <= 0f && Stage != Phase.Over)
                {
                    padSendT = SyncInterval;
                    float px = mine.x;
                    SendEffect(X.c, mine.c, w => { w.Write(OpPaddle); w.Write(id); w.Write(px); });
                }
            }
            UpdateNetView(dt, mine);
        }

        void SpectatorUpdate(float dt)
        {
            if (Time.unscaledTime - lastNetT > 3f || !X.c || !O.c || life > 600f) { Finish(true); return; }
            if (Stage == Phase.Countdown) phaseT -= dt;
            UpdateNetView(dt, null);
        }

        Vector2 Extrapolate(Vector2 p, Vector2 v, float e)
        {
            Vector2 q = p + v * e;
            if (Stage != Phase.Play) return q;
            q.x = Fold(q.x);
            // don't run past the paddle it flies at before the authority's verdict arrives
            float line = PadY - PadHalfT - BallR;
            q.y = v.y < 0f ? Mathf.Max(q.y, -line) : Mathf.Min(q.y, line);
            return q;
        }

        void UpdateNetView(float dt, Side mine)
        {
            float e = Mathf.Min(Time.unscaledTime - netT, 0.3f);
            corr = Vector2.Lerp(corr, Vector2.zero, 1f - Mathf.Exp(-12f * Time.unscaledDeltaTime));
            Vector2 view = Extrapolate(netBall, netVel, e) + corr;
            // the extrapolated ball turned at a side wall
            if (Stage == Phase.Play && Mathf.Abs(view.x) > 0.75f)
            {
                float dNow = view.x - BallView.x, dWas = BallView.x - lastView.x;
                if (Mathf.Abs(dNow) > 1e-5f && Mathf.Abs(dWas) > 1e-5f && Mathf.Sign(dNow) != Mathf.Sign(dWas))
                    WallHit?.Invoke(new Vector2(Mathf.Sign(view.x) * (1f - BallR), view.y));
            }
            lastView = BallView;
            BallView = view;
            foreach (var s in sides)
                if (s != mine) s.view = Mathf.Lerp(s.view, s.netX, 1f - Mathf.Exp(-18f * Time.unscaledDeltaTime));
        }

        void ApplyState(Phase stage, int winner, int hits, float timer, Vector2 b, Vector2 v, float px, float po)
        {
            lastNetT = Time.unscaledTime;
            Vector2 before = BallView;
            bool first = !gotState;
            gotState = true;
            Phase was = Stage;
            bool hit = hits > Hits && !first;
            Stage = stage;
            Hits = hits;
            if (stage == Phase.Countdown || first || stage != was) phaseT = timer;
            netBall = b;
            netVel = v;
            netT = Time.unscaledTime;
            if (stage == Phase.Play || stage == Phase.Over) speed = Mathf.Max(StartSpeed, v.magnitude);
            X.netX = px;
            O.netX = po;
            if (first) { X.view = px; O.view = po; if (!X.IsLocalHuman) X.x = px; if (!O.IsLocalHuman) O.x = po; }
            Vector2 now = Extrapolate(netBall, netVel, 0f);
            corr = hit || first || stage != was || (before - now).sqrMagnitude > 0.09f ? Vector2.zero : before - now;
            if (hit || first || stage != was) { BallView = lastView = now; }
            if (first) return;
            if (was == Phase.Countdown && stage == Phase.Play) Served?.Invoke();
            if (hit) PaddleHit?.Invoke(v.y > 0f ? 0 : 1, b);
            if (stage == Phase.Over && was != Phase.Over && winner != 0)
            {
                Winner = winner;
                Missed?.Invoke(winner == 1 ? 1 : 0);
            }
            if (winner != 0) Winner = winner;
        }

        /// <summary>Authority → everybody: the whole visible state (also on serve / hit / miss right away).</summary>
        void SendState()
        {
            syncT = SyncInterval;
            if (role != Role.Authority || !Net.Active || !X.c || X.c.netId == 0 || !O.c) return;
            int oId = O.c.netId;
            NetGame.SendAbilityEvent(X.c, AbilityNetEvent.PingPong, w =>
            {
                w.Write(EvState); w.Write(id); w.Write((short)X.c.netId); w.Write((short)oId);
                w.Write((byte)Stage); w.Write((byte)Winner); w.Write((byte)Mathf.Min(Hits, 255)); w.Write(phaseT);
                w.Write(ball.x); w.Write(ball.y); w.Write(vel.x); w.Write(vel.y); w.Write(X.x); w.Write(O.x);
            });
        }

        // ------------------------------------------------------------------ end

        void Finish(bool aborted)
        {
            if (released) return;
            released = true;
            Release(X);
            Release(O);
            Active.Remove(this);
            Combatant winner = null, loser = null;
            if (!aborted && (Winner == 1 || Winner == 2))
            {
                winner = Winner == 1 ? X.c : O.c;
                loser = Winner == 1 ? O.c : X.c;
            }
            if (role == Role.Authority)
            {
                // remote sides: their owners release them and blow up their own loser; spectators drop the hologram
                int res = aborted ? 0 : Winner;
                int winId = winner ? winner.netId : 0;
                foreach (var s in sides)
                    if (s.Remote) SendEffect(s.c, X.c, w => { w.Write(OpEnd); w.Write(id); w.Write((byte)res); w.Write((short)winId); });
                if (Net.Active && X.c && X.c.netId != 0)
                    NetGame.SendAbilityEvent(X.c, AbilityNetEvent.PingPong, w => { w.Write(EvEnd); w.Write(id); });
            }
            if (loser && !loser.remote && loser.alive) Blow(loser, winner);
            Cleanup();
        }

        void Cleanup()
        {
            if (holo) holo.Vanish();
            holo = null;
            if (PingPongHUD.Instance) PingPongHUD.Instance.Closed(this);
            Destroy(gameObject);
        }

        /// <summary>The loser goes off like a mine — only the loser (the winner may stand right next to him).</summary>
        static void Blow(Combatant loser, Combatant winner)
        {
            Vector3 p = loser.transform.position + Vector3.up * 0.4f;
            Explosions.Visual(p, 4f, 8f, winner);
            NetGame.SendExplosion(p, 4f, 8f, winner); // the same blast for everybody else (visual only)
            var d = loser.GetComponent<IDamageable>();
            allowKill = true;
            try { d?.TakeDamage(new DamageInfo { amount = 9999f, point = loser.Chest, direction = Vector3.up, attacker = winner, weapon = Weapon, critical = true }); }
            finally { allowKill = false; }
        }

        void OnDestroy()
        {
            Active.Remove(this);
            if (released) return;
            released = true;
            if (X != null) Release(X);
            if (O != null) Release(O);
            if (holo) holo.Vanish();
            if (PingPongHUD.Instance) PingPongHUD.Instance.Closed(this);
        }

        // ------------------------------------------------------------------ network

        static PingPong ById(int gameId)
        {
            foreach (var g in Active) if (g && g.id == gameId && !g.released) return g;
            return null;
        }

        static bool RecentlyEnded(int gameId)
        {
            if (recentlyEnded.Count > 32)
            {
                var old = new List<int>();
                foreach (var kv in recentlyEnded) if (Time.unscaledTime - kv.Value > 10f) old.Add(kv.Key);
                foreach (var k in old) recentlyEnded.Remove(k);
            }
            return recentlyEnded.TryGetValue(gameId, out float t) && Time.unscaledTime - t < 10f;
        }

        /// <summary>AbilityNetEvent.PingPong broadcast by <paramref name="caster"/>'s machine.</summary>
        public static void OnNetEvent(Combatant caster, BinaryReader r)
        {
            byte op = r.ReadByte();
            int gameId = r.ReadInt32();
            var g = ById(gameId);
            switch (op)
            {
                case EvState:
                {
                    int xId = r.ReadInt16(), oId = r.ReadInt16();
                    var stage = (Phase)r.ReadByte();
                    int winner = r.ReadByte(), hits = r.ReadByte();
                    float timer = r.ReadSingle();
                    var b = new Vector2(r.ReadSingle(), r.ReadSingle());
                    var v = new Vector2(r.ReadSingle(), r.ReadSingle());
                    float px = r.ReadSingle(), po = r.ReadSingle();
                    if (!g)
                    {
                        // a game between two fighters of other machines: watch the hologram (a side we own gets effect Start instead)
                        var x = NetGame.Find(xId);
                        var o = NetGame.Find(oId);
                        if (!x || !o || !x.remote || !o.remote || RecentlyEnded(gameId) || InGame(x) || InGame(o)) return;
                        g = new GameObject("PingPong (spectator)").AddComponent<PingPong>();
                        g.Init(x, o, gameId, Role.Spectator);
                    }
                    if (g.role == Role.Authority) return;
                    g.ApplyState(stage, winner, hits, timer, b, v, px, po);
                    break;
                }
                case EvEnd:
                    recentlyEnded[gameId] = Time.unscaledTime;
                    // only spectators: a mirror waits for its effect End (it decides who blows up)
                    if (g && g.role == Role.Spectator) g.Finish(true);
                    break;
            }
        }

        /// <summary>AbilityNetEffect.PingPong sent to <paramref name="self"/>'s owner (this machine) by <paramref name="sender"/>.</summary>
        public static void OnNetEffect(Combatant self, Combatant sender, BinaryReader r)
        {
            byte op = r.ReadByte();
            int gameId = r.ReadInt32();
            var g = ById(gameId);
            switch (op)
            {
                case OpStart:
                {
                    var x = NetGame.Find(r.ReadInt16());
                    var o = NetGame.Find(r.ReadInt16());
                    if (!x || !o || !self) return;
                    if (g && g.role == Role.Spectator) { g.Cleanup(); g.released = true; Active.Remove(g); g = null; }
                    if (g) return;
                    if (InGame(self) || !self.alive)
                    {
                        // busy here after all: tell the caster's machine to call it off
                        SendEffect(x, self, w => { w.Write(OpReject); w.Write(gameId); });
                        return;
                    }
                    new GameObject("PingPong (mirror)").AddComponent<PingPong>().Init(x, o, gameId, Role.Mirror);
                    break;
                }
                case OpPaddle:
                {
                    float px = Mathf.Clamp(r.ReadSingle(), -1f + PadHalfW, 1f - PadHalfW);
                    if (!g || g.role != Role.Authority) return;
                    var s = g.SideOf(sender);
                    if (s == null || !s.Remote) return;
                    s.netX = px;
                    s.histI = (s.histI + 1) % s.histX.Length;
                    s.histX[s.histI] = px;
                    s.histT[s.histI] = Time.unscaledTime;
                    break;
                }
                case OpEnd:
                {
                    int res = r.ReadByte();
                    var winner = NetGame.Find(r.ReadInt16());
                    if (!g || g.role != Role.Mirror) return;
                    if (res != 0) g.Winner = res;
                    // the authority's verdict: release ours, and if ours lost it goes off here (its owner)
                    Combatant loser = res == 1 ? g.O.c : res == 2 ? g.X.c : null;
                    g.Finish(true);
                    if (loser && !loser.remote && loser.alive) Blow(loser, winner);
                    break;
                }
                case OpReject:
                    if (g && g.role == Role.Authority) g.Finish(true);
                    break;
            }
        }
    }
}
