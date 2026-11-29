using System.IO;
using UnityEngine;
using UnityEngine.UI;

namespace FPS
{
    /// <summary>
    /// "Распрыжка": 30 s of bunny hopping for whoever activates it.
    /// Player: holding jump hops again the instant the feet land (no ground friction, no landing slide) and a hop keeps its
    /// speed; in the air Quake/Source-style strafing works — a strafe key with the mouse turning the same way builds speed
    /// hop after hop up to <see cref="BhopCapMul"/> × sprint speed; W alone steers the flight toward the view, S brakes.
    /// Letting go of jump lands, and the ground friction bleeds the speed off as usual. The movement runs inside
    /// PlayerMotor through its <c>BunnyHopAir</c> / <c>BunnyHopCap</c> hook (null / 0 outside the ability: normal movement
    /// is untouched). Feedback: wider FOV with speed, wind rush, a tick on every chained hop (rising in pitch along the
    /// chain), a speedometer under the crosshair with faint speed lines, a trail. Bots hop along their path (the body is
    /// lifted, the NavMeshAgent is never touched) and run faster. Other machines get a start / end event: the caster's
    /// mirror shows the trail and the hops for the duration.
    /// </summary>
    public partial class AbilityUser
    {
        /// <summary>Top bunny hop speed as a multiple of the sprint speed.</summary>
        public const float BhopCapMul = 2.4f;
        // air strafing (BunnyAirMove): speed gained per radian of mouse turn in sync with the strafe (Quake's 30 units),
        // the push toward the wish direction (also the brake on S), W-only steering rate, the push up to sprint speed
        const float BhopAirWish = 0.85f, BhopAirAccel = 50f, BhopAirSteer = 3.2f, BhopFloorAccel = 14f;
        /// <summary>Bots run this much faster while hopping.</summary>
        const float BhopBotSpeed = 1.45f;

        float bhopT, bhopDur = 1f, bhopFov, bhopYaw, bhopGround, remoteBhopUntil;
        int bhopChain;
        bool bhopOn;
        System.Func<Vector3, Vector3, float, Vector3> bhopAir;
        System.Action<float> bhopLanded;
        BunnyHopFX bhopFx;
        AudioSource bhopWind, bhopTick;
        static AudioClip bhopWindClip, bhopTickClip;

        /// <summary>"Распрыжка" is running on this combatant (on a mirror: for the duration announced by the caster).</summary>
        public bool BunnyHopping => Remote ? Time.time < remoteBhopUntil && self && self.alive : bhopT > 0f;
        float BunnyHopFraction => bhopDur > 0f ? Mathf.Clamp01(bhopT / bhopDur) : 0f;

        bool StartBunnyHop(float duration)
        {
            if (!isPlayer && !bot) return false;
            var info = AbilityDB.Get(AbilityType.BunnyHop);
            bhopT = bhopDur = Mathf.Max(1f, duration);
            bhopOn = true;
            bhopChain = 0;
            bhopGround = 0f;
            if (isPlayer)
            {
                if (bhopAir == null) bhopAir = BunnyAirMove;
                if (bhopLanded == null) bhopLanded = OnBunnyLanded;
                motor.BunnyHopAir = bhopAir;
                motor.BunnyHopCap = motor.sprintSpeed * BhopCapMul;
                motor.Landed -= bhopLanded;
                motor.Landed += bhopLanded;
                bhopYaw = transform.eulerAngles.y;
                EnsureBhopAudio();
                if (!bhopWind.isPlaying) { bhopWind.volume = 0f; bhopWind.Play(); }
                Say(info.name, "Держите ПРОБЕЛ — прыжки сами. В воздухе A/D + мышь в ту же сторону — разгон", info.color);
            }
            bhopFx = BunnyHopFX.For(this);
            bhopFx.Begin(bhopDur, isPlayer ? BunnyHopFX.Kind.Local : BunnyHopFX.Kind.Bot, info.color, !isPlayer);
            BunnyStartFx();
            float dur = bhopDur;
            SendEvent(AbilityNetEvent.BunnyHop, w => { w.Write((byte)0); w.Write(dur); });
            return true;
        }

        void BunnyStartFx()
        {
            var c = AbilityDB.Get(AbilityType.BunnyHop).color;
            ProcAudio.PlayAt(Sfx.Boing, transform.position + Vector3.up, 0.7f, 0.05f);
            FX.Ensure().DustBurst(transform.position, Vector3.up, 8, new Color(0.62f, 0.6f, 0.56f, 0.55f), new Color(0.5f, 0.5f, 0.48f, 0.4f), 0.7f);
            FX.Ensure().Puff(transform.position + Vector3.up * 0.3f, Vector3.up, 6, 1f, new Vector2(0.5f, 1.8f), new Vector2(0.3f, 0.6f), new Vector2(0.4f, 0.8f),
                             new Color(c.r, c.g, c.b, 0.4f), new Color(1f, 1f, 1f, 0.3f));
        }

        void UpdateBunnyHop(float dt)
        {
            // the view's yaw this frame: BunnyAirMove next frame sweeps the wish direction from here
            if (isPlayer) bhopYaw = transform.eulerAngles.y;
            if (bhopT > 0f)
            {
                bhopT -= dt;
                if (!self.alive) bhopT = 0f;
                if (bhopT <= 0f) StopBunnyHop(true);
            }
            if (isPlayer && motor) UpdateBunnyHopPlayer(dt);
            else if (bot && bhopOn && self.alive)
                bot.HyperMul = (Hyper ? HyperMul : 1f) * BhopBotSpeed; // (UpdateHyper resets it every frame before this)
        }

        void UpdateBunnyHopPlayer(float dt)
        {
            float spd = motor.HorizontalSpeed;
            float cap = motor.sprintSpeed * BhopCapMul;
            float k = Mathf.InverseLerp(motor.sprintSpeed * 1.02f, cap, spd);
            if (bhopOn)
            {
                // standing on the ground a moment: the chain is broken
                if (motor.IsGrounded) { bhopGround += dt; if (bhopGround > 0.25f) bhopChain = 0; }
                else bhopGround = 0f;
                if (self.alive)
                    BunnyHopHUD.Push(spd, cap, bhopChain, bhopChain == 0 && bhopDur - bhopT < 8f, AbilityDB.Get(AbilityType.BunnyHop).color);
            }
            else if (motor.BunnyHopCap > 0f)
            {
                // wound down after the end: the cap sinks back to the normal one instead of chopping the speed mid-air
                motor.BunnyHopCap -= 7f * dt;
                if (motor.BunnyHopCap <= motor.maxHorizontalSpeed) motor.BunnyHopCap = 0f;
            }
            bhopFov = Anim.Damp(bhopFov, bhopOn ? 8f * k : 0f, 5f, dt);
            if (bhopWind)
            {
                float vol = bhopOn && self.alive ? (0.06f + 0.4f * k) * ProcAudio.MasterVolume : 0f;
                bhopWind.volume = Mathf.MoveTowards(bhopWind.volume, vol, dt * 1.2f);
                bhopWind.pitch = 0.8f + 0.55f * k;
                if (!bhopOn && bhopWind.volume <= 0.001f && bhopWind.isPlaying) bhopWind.Stop();
            }
        }

        /// <summary>
        /// PlayerMotor.BunnyHopAir: one frame of air movement while bunny hopping, in sub-steps of at most 4 ms with the
        /// view's yaw swept from last frame's to this one's, so the gain does not depend on the frame rate.
        /// A strafe key (with or without W/S): Quake/Source air acceleration — the push toward the wish direction stops once
        /// the velocity's share along it reaches <see cref="BhopAirWish"/>, so speed only grows while the mouse keeps turning
        /// the wish direction ahead of the flight (≈ BhopAirWish m/s per radian turned in sync, softly up to the cap);
        /// turning faster than the push can follow, or pressing against the flight (S), brakes.
        /// W alone: the flight turns toward the view, keeping its speed. Below the sprint speed any key still speeds up
        /// toward it (never stuck hopping in place). No keys: the flight goes on untouched.
        /// </summary>
        Vector3 BunnyAirMove(Vector3 hv, Vector3 wish, float dt)
        {
            Vector2 inp = motor.MoveInput;
            float im = inp.magnitude;
            if (im < 0.05f || dt <= 0f) return hv;
            float mag = Mathf.Min(1f, im);
            Vector3 local = new Vector3(inp.x, 0f, inp.y) / im;
            bool forwardOnly = Mathf.Abs(inp.x) < 0.15f && inp.y > 0.15f;
            float cap = Mathf.Max(motor.BunnyHopCap, motor.sprintSpeed);
            float floor = motor.sprintSpeed * Mathf.Clamp(motor.SpeedMultiplier, 0.5f, 1.5f) * SkyArena.SpeedScale;
            float yaw = transform.eulerAngles.y;
            float turn = Mathf.DeltaAngle(bhopYaw, yaw);
            int n = Mathf.Clamp(Mathf.CeilToInt(dt / 0.004f), 1, 24);
            float h = dt / n;
            for (int i = 1; i <= n; i++)
            {
                Vector3 wd = Quaternion.Euler(0f, yaw - turn * (1f - i / (float)n), 0f) * local;
                float spd = hv.magnitude;
                float along = Vector3.Dot(hv, wd);
                if (forwardOnly && (spd < 0.01f || along > 0f))
                {
                    // W alone: steer the flight toward the view (stronger the closer it already is)
                    float dot = spd > 0.01f ? along / spd : 1f;
                    if (spd > 0.01f) hv = Vector3.RotateTowards(hv, wd * spd, BhopAirSteer * dot * dot * h, 0f);
                }
                else
                {
                    float add = BhopAirWish * mag - along;
                    if (add > 0f)
                    {
                        Vector3 nv = hv + wd * Mathf.Min(BhopAirAccel * mag * h, add);
                        float nm = nv.magnitude, ns = nm;
                        // nearing the cap a strafe still turns the flight but adds less and less speed
                        if (ns > spd) ns = spd + (ns - spd) * Mathf.Clamp01((cap - spd) / 1.5f);
                        hv = nm > 1e-4f ? nv * (ns / nm) : nv;
                    }
                }
                // slow (a standing jump, after braking): the keys get you up to the sprint speed in the air
                if (hv.magnitude < floor)
                {
                    float up = floor * mag - Vector3.Dot(hv, wd);
                    if (up > 0f) hv += wd * Mathf.Min(BhopFloorAccel * h, up);
                }
            }
            return hv;
        }

        /// <summary>The feet touched down (PlayerMotor.Landed): with jump held it is a chained hop.</summary>
        void OnBunnyLanded(float landSpeed)
        {
            if (!bhopOn || !self.alive) return;
            if (!GameInput.JumpHeld || motor.InputBlocked) { bhopChain = 0; return; }
            bhopChain++;
            // take most of the landing's camera dip out again (mirrors PlayerCamera.OnLanded): a chain of hops should
            // flow, not stomp
            float s = Mathf.Clamp01((landSpeed - 2f) / 10f);
            if (pcam)
            {
                pcam.Punch(new Vector3(-(18f + 70f * s) * 0.65f, 0f, 0f));
                pcam.PunchPos(new Vector3(0f, (0.9f + 2.6f * s) * 0.6f, 0f));
            }
            if (bhopTick)
            {
                bhopTick.pitch = 1f + Mathf.Min(bhopChain, 12) * 0.045f;
                bhopTick.PlayOneShot(bhopTickClip, 0.3f * ProcAudio.MasterVolume);
            }
            float k = Mathf.InverseLerp(motor.sprintSpeed, motor.sprintSpeed * BhopCapMul, motor.HorizontalSpeed);
            if (bhopFx) bhopFx.Hop(transform.position, k);
        }

        /// <summary>The ability is over: natural (time up — the speed cap winds down, wind fades) or reset (death etc.).</summary>
        void StopBunnyHop(bool natural)
        {
            bool was = bhopOn;
            bhopT = 0f;
            bhopOn = false;
            bhopChain = 0;
            if (isPlayer && motor)
            {
                motor.BunnyHopAir = null;
                if (!natural) motor.BunnyHopCap = 0f;
                if (bhopLanded != null) motor.Landed -= bhopLanded;
                if (!natural)
                {
                    bhopFov = 0f;
                    if (bhopWind) { bhopWind.Stop(); bhopWind.volume = 0f; }
                }
                else if (was) ProcAudio.Play(Sfx.ShrinkDown, 0.3f, 0.02f);
            }
            if (bhopFx) bhopFx.Stop(!natural);
            // cut short on our machine: the mirrors stop too (a natural end runs out there by itself)
            if (was && !natural) SendEvent(AbilityNetEvent.BunnyHop, w => w.Write((byte)1));
        }

        void EndBunnyHop()
        {
            remoteBhopUntil = 0f;
            StopBunnyHop(false);
        }

        /// <summary>AbilityNetEvent.BunnyHop from the caster's machine (on its mirror): 0 = start (duration), 1 = cut short.</summary>
        void OnBunnyHopNet(BinaryReader r)
        {
            byte op = r.ReadByte();
            if (op == 0)
            {
                float dur = r.ReadSingle();
                remoteBhopUntil = Time.time + dur;
                var np = GetComponent<NetProxy>();
                bhopFx = BunnyHopFX.For(this);
                bhopFx.Begin(dur, BunnyHopFX.Kind.Mirror, AbilityDB.Get(AbilityType.BunnyHop).color, np && np.bot);
                BunnyStartFx();
            }
            else
            {
                remoteBhopUntil = 0f;
                if (bhopFx) bhopFx.Stop(false);
            }
        }

        // ------------------------------------------------------------------ local audio

        void EnsureBhopAudio()
        {
            if (bhopWind) return;
            if (!bhopWindClip) bhopWindClip = MakeBhopWind();
            if (!bhopTickClip) bhopTickClip = MakeBhopTick();
            var go = new GameObject("BunnyHopAudio");
            go.transform.SetParent(transform, false);
            bhopWind = go.AddComponent<AudioSource>();
            bhopWind.clip = bhopWindClip;
            bhopWind.loop = true;
            bhopWind.playOnAwake = false;
            bhopWind.spatialBlend = 0f;
            bhopWind.volume = 0f;
            bhopTick = go.AddComponent<AudioSource>();
            bhopTick.playOnAwake = false;
            bhopTick.spatialBlend = 0f;
        }

        /// <summary>Rushing air: low-passed noise with slow gusts, a seamless 2 s loop.</summary>
        static AudioClip MakeBhopWind()
        {
            const int SR = 44100;
            int n = SR * 2, fade = SR / 4;
            var raw = new float[n + fade];
            var rnd = new System.Random(77);
            float lp1 = 0f, lp2 = 0f;
            for (int i = 0; i < raw.Length; i++)
            {
                float w = (float)(rnd.NextDouble() * 2.0 - 1.0);
                lp1 += (w - lp1) * 0.09f;
                lp2 += (lp1 - lp2) * 0.09f;
                float t = i / (float)SR;
                // gust periods divide the 2 s loop
                float gust = 0.72f + 0.18f * Mathf.Sin(t * Mathf.PI * 2f * 0.5f) + 0.1f * Mathf.Sin(t * Mathf.PI * 2f * 1.5f + 1f);
                raw[i] = (lp2 * 1.6f + (lp1 - lp2) * 0.35f) * gust;
            }
            var d = new float[n];
            for (int i = 0; i < n; i++) d[i] = raw[i];
            for (int i = 0; i < fade; i++) { float a = i / (float)fade; d[i] = raw[n + i] * (1f - a) + raw[i] * a; }
            float peak = 0.0001f;
            for (int i = 0; i < n; i++) peak = Mathf.Max(peak, Mathf.Abs(d[i]));
            for (int i = 0; i < n; i++) d[i] *= 0.8f / peak;
            var c = AudioClip.Create("BhopWind", n, 1, SR, false);
            c.SetData(d, 0);
            return c;
        }

        /// <summary>A short crisp tick (pitched up along the hop chain).</summary>
        static AudioClip MakeBhopTick()
        {
            const int SR = 44100;
            int n = SR * 6 / 100;
            var d = new float[n];
            var rnd = new System.Random(5);
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)SR;
                float env = Mathf.Exp(-t / 0.011f);
                float click = (float)(rnd.NextDouble() * 2.0 - 1.0) * Mathf.Exp(-t / 0.0015f);
                d[i] = (Mathf.Sin(t * Mathf.PI * 2f * 2300f) * 0.7f + Mathf.Sin(t * Mathf.PI * 2f * 3450f) * 0.25f) * env + click * 0.35f;
            }
            int fade = 40;
            for (int i = 0; i < fade; i++) d[n - 1 - i] *= i / (float)fade;
            var c = AudioClip.Create("BhopTick", n, 1, SR, false);
            c.SetData(d, 0);
            return c;
        }
    }

    /// <summary>
    /// What "Распрыжка" looks like on one combatant, on every machine: a pale speed trail while it moves fast, dust and a
    /// tap on each hop. Bots (and their mirrors) hop along their path: the body is lifted along a hop arc while they move —
    /// the NavMeshAgent and the replicated root are never touched. A remote human's real hops are spotted in the
    /// replicated height. Begun / stopped by AbilityUser (the caster's machine) or by the network event (mirrors, timed
    /// out by the announced duration).
    /// </summary>
    [DefaultExecutionOrder(70)]
    public class BunnyHopFX : MonoBehaviour
    {
        public enum Kind { Local, Bot, Mirror }

        const float HopTime = 0.55f, HopHeight = 0.5f;
        static Material trailMat;

        Kind kind;
        bool active, fakeHop, hopping, bodyLifted, havePos;
        float until, hopP, speed, vy, minVy, trailMin;
        Vector3 lastPos;
        TrailRenderer trail;
        Transform body;
        CharacterAnimator anim;
        Combatant owner;
        Color color = Color.white;

        public bool Active => active;

        public static BunnyHopFX For(Component c)
        {
            var fx = c.GetComponent<BunnyHopFX>();
            return fx ? fx : c.gameObject.AddComponent<BunnyHopFX>();
        }

        /// <param name="botBody">Fake the hops by lifting the body (bots: their real movement stays on the NavMesh).</param>
        public void Begin(float duration, Kind k, Color c, bool botBody)
        {
            kind = k;
            color = c;
            active = true;
            enabled = true;
            until = Time.time + duration + 0.25f;
            owner = GetComponent<Combatant>();
            fakeHop = botBody;
            if (fakeHop && !body)
            {
                var rig = GetComponentInChildren<HumanoidRig>();
                if (rig && rig.transform != transform) body = rig.transform;
                anim = GetComponentInChildren<CharacterAnimator>();
            }
            if (!body) fakeHop = false;
            trailMin = fakeHop ? 2.5f : 8.5f;
            EnsureTrail();
            trail.Clear();
            havePos = false;
            minVy = 0f;
        }

        /// <summary>Ends the effect; not <paramref name="now"/>: a hop in the air lands first and the trail fades out.</summary>
        public void Stop(bool now)
        {
            active = false;
            if (now)
            {
                hopping = false;
                hopP = 0f;
                SetBody(0f);
                if (trail) trail.emitting = false;
            }
        }

        /// <summary>A hop's touch-down: a little dust (and a tap for everybody else to hear).</summary>
        public void Hop(Vector3 feet, float strength)
        {
            strength = Mathf.Clamp01(strength);
            FX.Ensure().DustBurst(feet + Vector3.up * 0.05f, Vector3.up, 3 + Mathf.RoundToInt(4f * strength),
                                  new Color(0.62f, 0.6f, 0.56f, 0.45f), new Color(0.5f, 0.5f, 0.48f, 0.35f), 0.4f + 0.3f * strength);
            if (kind != Kind.Local) ProcAudio.PlayAt(Sfx.Step, feet + Vector3.up * 0.1f, 0.55f, 0.12f);
        }

        void EnsureTrail()
        {
            if (trail) return;
            if (!trailMat) trailMat = FX.MakeParticleMat("BunnyHopTrail", Texture2D.whiteTexture, true, new Color(0.7f, 0.85f, 1.4f, 0.6f), true);
            var go = new GameObject("BunnyHopTrail");
            go.transform.SetParent(body ? body : transform, false);
            go.transform.localPosition = Vector3.up * 0.95f;
            trail = go.AddComponent<TrailRenderer>();
            trail.sharedMaterial = trailMat;
            trail.time = 0.3f;
            trail.startWidth = 0.5f;
            trail.endWidth = 0.02f;
            trail.minVertexDistance = 0.15f;
            trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            trail.emitting = false;
        }

        void SetBody(float off)
        {
            if (!body) return;
            if (off <= 0.0001f && !bodyLifted) return;
            bodyLifted = off > 0.0001f;
            body.localPosition = Vector3.up * off;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            bool alive = !owner || owner.alive;
            if (active && (!alive || Time.time > until)) Stop(!alive);

            // own speed from the movement of the root (works the same for the local player, bots and mirrors)
            Vector3 p = transform.position;
            if (havePos)
            {
                Vector3 d = (p - lastPos) / dt;
                if (d.sqrMagnitude > 60f * 60f) d = Vector3.zero; // a teleport
                speed = Anim.Damp(speed, new Vector2(d.x, d.z).magnitude, 10f, dt);
                if (kind == Kind.Mirror && !fakeHop && active)
                {
                    // a real hop of a remote player: the replicated height turns from a fall into a rise
                    if (d.y < minVy) minVy = d.y;
                    if (vy <= 0.5f && d.y > 2f && minVy < -2.5f) { Hop(p, speed / 15f); minVy = 0f; }
                }
                vy = d.y;
            }
            lastPos = p;
            havePos = true;

            // bots: the hop arc while moving (an airborne hop finishes after the end)
            if (fakeHop)
            {
                bool moving = active && alive && speed > 1.3f;
                if (!alive) { hopping = false; hopP = 0f; }
                else if (hopping || moving)
                {
                    hopping = true;
                    hopP += dt / HopTime;
                    if (hopP >= 1f)
                    {
                        Hop(p, 0.5f);
                        if (moving) hopP -= 1f;
                        else { hopP = 0f; hopping = false; }
                    }
                }
                float off = hopping ? 4f * HopHeight * hopP * (1f - hopP) : 0f;
                SetBody(off);
                if (anim && kind == Kind.Bot && hopping) anim.grounded = off < 0.08f; // airborne tuck (after CombatBot set it)
            }

            if (trail)
            {
                float a = active && alive ? Mathf.InverseLerp(trailMin, trailMin + 7f, speed) : 0f;
                trail.emitting = a > 0.02f;
                trail.startColor = new Color(color.r, color.g, color.b, 0.45f * a);
                trail.endColor = new Color(color.r, color.g, color.b, 0f);
            }
            if (!active && !hopping && (!trail || trail.positionCount == 0)) enabled = false;
        }

        void OnDisable()
        {
            hopping = false;
            hopP = 0f;
            SetBody(0f);
        }
    }

    /// <summary>
    /// "Распрыжка" speedometer under the crosshair (speed, a bar up to the cap, the hop chain or a hint) and faint speed
    /// lines at the screen edges that grow with the speed. Visible while the local player's AbilityUser pushes values
    /// (every frame of the ability); fades out when it stops.
    /// </summary>
    [DefaultExecutionOrder(125)]
    public class BunnyHopHUD : MonoBehaviour
    {
        static BunnyHopHUD inst;

        Font font;
        Sprite white;
        CanvasGroup group;
        Text speedText, subText;
        Image barFill, lines;
        RectTransform linesRt;
        float speed, cap = 1f, shown, jitterT;
        int chain, pushFrame = -10;
        bool hint;
        Color color = Color.white;

        /// <summary>One frame of the readout (call every frame while it should show).</summary>
        public static void Push(float speed, float cap, int chain, bool hint, Color color)
        {
            if (!inst) inst = new GameObject("BunnyHopHUD").AddComponent<BunnyHopHUD>();
            inst.speed = speed;
            inst.cap = Mathf.Max(0.1f, cap);
            inst.chain = chain;
            inst.hint = hint;
            inst.color = color;
            inst.pushFrame = Time.frameCount;
        }

        void OnDestroy() { if (inst == this) inst = null; }

        void Awake()
        {
            inst = this;
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 13;
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            var tex = Texture2D.whiteTexture;
            white = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f));
            group = gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            group.interactable = false;
            group.blocksRaycasts = false;

            linesRt = Rect("SpeedLines", new Vector2(0f, 0f), new Vector2(2300f, 2300f));
            lines = Img(linesRt, new Color(0.85f, 0.92f, 1f, 0f), LinesSprite());

            speedText = Txt(Rect("Speed", new Vector2(0f, -84f), new Vector2(320f, 40f)), 30);
            var back = Rect("Bar", new Vector2(0f, -106f), new Vector2(200f, 4f));
            Img(back, new Color(0f, 0f, 0f, 0.45f));
            var fill = Rect("Fill", Vector2.zero, new Vector2(200f, 4f));
            fill.SetParent(back, false);
            barFill = Img(fill, Color.white);
            barFill.type = Image.Type.Filled;
            barFill.fillMethod = Image.FillMethod.Horizontal;
            subText = Txt(Rect("Sub", new Vector2(0f, -124f), new Vector2(420f, 26f)), 18);
        }

        RectTransform Rect(string name, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(transform, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            return rt;
        }

        Image Img(RectTransform rt, Color c, Sprite s = null)
        {
            var i = rt.gameObject.AddComponent<Image>();
            i.sprite = s ? s : white;
            i.color = c;
            i.raycastTarget = false;
            return i;
        }

        Text Txt(RectTransform rt, int size)
        {
            var t = rt.gameObject.AddComponent<Text>();
            t.font = font; t.fontSize = size; t.alignment = TextAnchor.MiddleCenter; t.color = Color.white; t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Overflow; t.verticalOverflow = VerticalWrapMode.Overflow;
            t.fontStyle = FontStyle.Bold;
            t.supportRichText = true;
            var sh = rt.gameObject.AddComponent<Shadow>(); sh.effectColor = new Color(0, 0, 0, 0.75f); sh.effectDistance = new Vector2(2, -2);
            return t;
        }

        /// <summary>Thin radial streaks fading in toward the edges, clear in the middle.</summary>
        static Sprite LinesSprite()
        {
            const int N = 256, Spokes = 160;
            var rnd = new System.Random(11);
            var spoke = new float[Spokes];
            for (int i = 0; i < Spokes; i++) spoke[i] = rnd.NextDouble() < 0.4 ? (float)(0.4 + 0.6 * rnd.NextDouble()) : 0f;
            var t = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float dx = (x + 0.5f) / N * 2f - 1f, dy = (y + 0.5f) / N * 2f - 1f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float ang = (Mathf.Atan2(dy, dx) / (Mathf.PI * 2f) + 0.5f) * Spokes;
                    int si = Mathf.Clamp((int)ang, 0, Spokes - 1);
                    float across = Mathf.Abs(ang - si - 0.5f) * 2f; // 0 at the spoke's middle
                    float a = spoke[si] * Mathf.Clamp01(1f - across * 1.6f) * Mathf.SmoothStep(0f, 1f, (r - 0.42f) / 0.5f);
                    px[y * N + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(a) * 255));
                }
            t.SetPixels32(px);
            t.Apply();
            return Sprite.Create(t, new Rect(0, 0, N, N), new Vector2(0.5f, 0.5f));
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            bool on = Time.frameCount - pushFrame <= 1;
            group.alpha = Mathf.MoveTowards(group.alpha, on ? 1f : 0f, dt * (on ? 6f : 2.5f));
            if (group.alpha <= 0f) return;

            shown = Mathf.Lerp(shown, speed, 1f - Mathf.Exp(-14f * dt));
            float frac = Mathf.Clamp01(shown / cap);
            float sprint = cap / AbilityUser.BhopCapMul;
            float k = Mathf.InverseLerp(sprint, cap, shown);
            Color gold = new Color(1f, 0.82f, 0.3f);
            Color c = k > 0.97f ? gold : Color.Lerp(Color.white, color, k);
            speedText.text = $"{shown:0.0}<size=18> м/с</size>";
            speedText.color = new Color(c.r, c.g, c.b, 0.9f);
            barFill.fillAmount = frac;
            barFill.color = c;
            subText.text = chain >= 2 ? $"серия ×{chain}" : hint ? "держите ПРОБЕЛ" : "";
            subText.color = new Color(1f, 1f, 1f, chain >= 2 ? 0.8f : 0.55f);

            lines.color = new Color(0.85f, 0.92f, 1f, 0.17f * k * k);
            jitterT -= dt;
            if (jitterT <= 0f && k > 0.01f)
            {
                jitterT = 0.045f;
                linesRt.localRotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
                linesRt.localScale = Vector3.one * Random.Range(1f, 1.12f);
            }
        }
    }
}
