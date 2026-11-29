using UnityEngine;
using UnityEngine.Rendering;

namespace FPS
{
    /// <summary>What a driver (player keys or AI) asks of the car this frame.</summary>
    public struct CarInput
    {
        /// <summary>+1 gas, −1 brake / reverse.</summary>
        public float throttle;
        /// <summary>−1 left … +1 right.</summary>
        public float steer;
        public bool handbrake;
    }

    /// <summary>
    /// One race car. A car simulated on this machine runs a kinematic arcade model in track space (see
    /// <see cref="RaceTrack"/>): instant steering that eases off with speed, punchy acceleration curve, grip that
    /// bleeds lateral speed into forward speed (corners don't kill momentum), handbrake drifts that charge a
    /// mini-turbo, air control on jumps, walls that bounce and let the car slide along them. It can't flip.
    /// A car of a combatant simulated elsewhere just follows that combatant's NetProxy and derives everything
    /// visual (tilt, wheel spin, smoke, engine pitch) from its motion.
    /// Visuals: a little open-cockpit racer built from primitives in the racer's colour, suspension wobble,
    /// tyre smoke and skid marks, drift sparks (blue → orange as the turbo charges), boost flames, a shield bubble,
    /// the driver's name above it and an engine whose pitch follows the revs through virtual gears.
    /// </summary>
    public class RaceCar : MonoBehaviour
    {
        public const float HalfLen = 2.05f, HalfWid = 1.0f;
        public const float G = 25f, Accel = 15f, MaxYaw = 150f;

        // ------------------------------------------------------------------ state
        public RaceTrack track;
        public int id;
        public bool simulated, isMe;
        public float TopSpeed = 40f;
        /// <summary>Rubber-banding / skill multiplier of the top speed.</summary>
        public float topMul = 1f;
        public bool frozen;
        public CarInput input;

        public Vector3 pos;
        public float yaw;
        public Vector3 vel;
        public bool grounded = true;
        public float s, lat;
        /// <summary>Unwrapped distance along the track since the start line (negative on the grid).</summary>
        public float progress;
        public float steerVis;
        public bool drifting;
        int driftDir;
        public float driftCharge;
        public float boostT, spinT, ghostT, shieldT;
        public bool shieldUp;
        float spinSpeed, yawImpulse, airT;
        public float YawRate { get; private set; }
        /// <summary>A mini-turbo was just earned (1 / 2), read and reset by the HUD.</summary>
        public int turboEvent;
        /// <summary>Impact strength for the camera shake, read and reset by the camera.</summary>
        public float impactKick;
        /// <summary>Remote cars: boost flames shown by a network event.</summary>
        public float remoteBoostT;

        public Vector3 Forward { get { float r = yaw * Mathf.Deg2Rad; return new Vector3(Mathf.Sin(r), 0f, Mathf.Cos(r)); } }
        public float Speed => new Vector2(vel.x, vel.z).magnitude;
        public float FwdSpeed => Vector3.Dot(new Vector3(vel.x, 0f, vel.z), Forward);
        public int DriftLevel => !drifting ? 0 : driftCharge >= 2f ? 2 : driftCharge >= 0.9f ? 1 : 0;
        public bool Boosting => boostT > 0f || remoteBoostT > 0f;
        public bool Spinning => spinT > 0f;
        public bool Ghost => ghostT > 0f;
        public bool OnCurb => Mathf.Abs(lat) > RaceTrack.HalfWidth;
        public float Slip { get; private set; }

        // ------------------------------------------------------------------ visuals
        Transform visRoot, body, nameT, bubble;
        Transform[] wheelPivot = new Transform[4], wheel = new Transform[4];
        Renderer[] tails = new Renderer[2];
        Material tailOn, tailOff;
        TextMesh nameText;
        AudioSource engineSrc, screechSrc;
        float wheelSpin, visPitch, visRoll, bp, bpV, br, brV, by, byV, accF, accL, smokeAcc, sparkAcc, flameAcc, enginePitch = 0.7f, scrape;
        Vector3 lastVel, remoteVelEst;
        bool remoteInit;
        static readonly Vector3[] WheelPos = { new Vector3(-0.98f, 0.36f, 1.32f), new Vector3(0.98f, 0.36f, 1.32f), new Vector3(-0.98f, 0.37f, -1.3f), new Vector3(0.98f, 0.37f, -1.3f) };

        // ------------------------------------------------------------------ construction

        public static RaceCar Create(RaceTrack track, Transform parent, Color color, string driver, int id, bool simulated, bool isMe)
        {
            var go = new GameObject("RaceCar_" + driver);
            go.transform.SetParent(parent, false);
            var car = go.AddComponent<RaceCar>();
            car.track = track;
            car.id = id;
            car.simulated = simulated;
            car.isMe = isMe;
            car.Build(color, driver);
            return car;
        }

        void Build(Color color, string driver)
        {
            visRoot = AbilityProps.Root("Vis", transform);
            body = AbilityProps.Root("Body", visRoot);
            var paint = AbilityProps.Mat(color, 0f, 0.78f, 0.35f);
            var dark = AbilityProps.Mat(new Color(0.08f, 0.08f, 0.09f), 0f, 0.5f, 0.2f);
            var chrome = AbilityProps.Mat(new Color(0.8f, 0.8f, 0.82f), 0f, 0.9f, 1f);
            var glass = AbilityProps.Mat(new Color(0.1f, 0.15f, 0.2f), 0f, 0.95f, 0.5f);
            var white = AbilityProps.Mat(new Color(0.95f, 0.95f, 0.95f), 0f, 0.6f);
            var headM = AbilityProps.Mat(new Color(1f, 0.95f, 0.8f), 3f);
            tailOff = AbilityProps.Mat(new Color(0.8f, 0.08f, 0.05f), 1.2f);
            tailOn = AbilityProps.Mat(new Color(1f, 0.1f, 0.05f), 5f);
            var rubber = AbilityProps.Mat(new Color(0.05f, 0.05f, 0.05f), 0f, 0.3f);
            var rimM = AbilityProps.Mat(new Color(0.75f, 0.75f, 0.78f), 0f, 0.8f, 0.9f);
            var suit = AbilityProps.Mat(color * 0.45f + new Color(0.05f, 0.05f, 0.05f), 0f, 0.3f);

            P(PrimitiveType.Cube, new Vector3(0f, 0.42f, 0f), new Vector3(1.9f, 0.32f, 4.1f), dark);
            P(PrimitiveType.Cube, new Vector3(0f, 0.68f, 0.05f), new Vector3(2f, 0.42f, 3.9f), paint);
            P(PrimitiveType.Cube, new Vector3(0f, 0.93f, 1.15f), new Vector3(1.8f, 0.2f, 1.45f), paint, new Vector3(6f, 0f, 0f));
            P(PrimitiveType.Cube, new Vector3(0f, 1.045f, 1.15f), new Vector3(0.42f, 0.03f, 1.4f), white, new Vector3(6f, 0f, 0f));
            for (int sd = -1; sd <= 1; sd += 2) P(PrimitiveType.Cube, new Vector3(sd * 0.92f, 0.86f, -0.4f), new Vector3(0.32f, 0.36f, 1.8f), paint);
            P(PrimitiveType.Cube, new Vector3(0f, 0.98f, -0.35f), new Vector3(1.4f, 0.3f, 1.4f), dark);
            P(PrimitiveType.Cube, new Vector3(0f, 1.16f, 0.38f), new Vector3(1.35f, 0.42f, 0.06f), glass, new Vector3(-30f, 0f, 0f));
            P(PrimitiveType.Cube, new Vector3(0f, 1.15f, -0.45f), new Vector3(0.62f, 0.5f, 0.42f), suit);
            P(PrimitiveType.Sphere, new Vector3(0f, 1.56f, -0.45f), Vector3.one * 0.44f, paint);
            P(PrimitiveType.Cube, new Vector3(0f, 1.58f, -0.25f), new Vector3(0.32f, 0.12f, 0.07f), glass);
            P(PrimitiveType.Cube, new Vector3(0f, 1.5f, -0.95f), new Vector3(1.2f, 0.08f, 0.08f), chrome);
            for (int sd = -1; sd <= 1; sd += 2) P(PrimitiveType.Cube, new Vector3(sd * 0.56f, 1.25f, -0.95f), new Vector3(0.08f, 0.5f, 0.08f), chrome);
            P(PrimitiveType.Cube, new Vector3(0f, 0.98f, -1.45f), new Vector3(1.8f, 0.26f, 1f), paint);
            for (int sd = -1; sd <= 1; sd += 2)
            {
                P(PrimitiveType.Cube, new Vector3(sd * 0.6f, 1.25f, -1.85f), new Vector3(0.08f, 0.36f, 0.16f), dark);
                P(PrimitiveType.Cube, new Vector3(sd * 1f, 1.42f, -1.9f), new Vector3(0.05f, 0.3f, 0.56f), dark);
                P(PrimitiveType.Cube, new Vector3(sd * 0.62f, 0.78f, 2.01f), new Vector3(0.36f, 0.12f, 0.05f), headM, null, false);
                tails[sd < 0 ? 0 : 1] = P(PrimitiveType.Cube, new Vector3(sd * 0.6f, 0.86f, -1.99f), new Vector3(0.42f, 0.1f, 0.05f), tailOff, null, false).GetComponent<Renderer>();
                P(PrimitiveType.Cylinder, new Vector3(sd * 0.3f, 0.5f, -2.05f), new Vector3(0.14f, 0.12f, 0.14f), chrome, new Vector3(90f, 0f, 0f), false);
            }
            P(PrimitiveType.Cube, new Vector3(0f, 1.46f, -1.9f), new Vector3(2.02f, 0.07f, 0.52f), paint);
            P(PrimitiveType.Cube, new Vector3(0f, 0.36f, 2.05f), new Vector3(2.05f, 0.12f, 0.42f), dark);

            for (int i = 0; i < 4; i++)
            {
                wheelPivot[i] = AbilityProps.Root("WheelPivot" + i, visRoot);
                wheelPivot[i].localPosition = WheelPos[i];
                wheel[i] = AbilityProps.Root("Wheel" + i, wheelPivot[i]);
                AbilityProps.Part(PrimitiveType.Cylinder, wheel[i], Vector3.zero, new Vector3(0.72f, 0.2f, 0.72f), rubber, new Vector3(0f, 0f, 90f));
                AbilityProps.Part(PrimitiveType.Cylinder, wheel[i], new Vector3(i % 2 == 0 ? -0.02f : 0.02f, 0f, 0f), new Vector3(0.46f, 0.205f, 0.46f), rimM, new Vector3(0f, 0f, 90f), false);
                AbilityProps.Part(PrimitiveType.Cube, wheel[i], new Vector3(i % 2 == 0 ? -0.21f : 0.21f, 0f, 0f), new Vector3(0.02f, 0.5f, 0.08f), dark, null, false);
            }

            // shield bubble
            var bm = FX.MakeParticleMat("RaceShield", Texture2D.whiteTexture, true, new Color(0.3f, 0.85f, 1f, 0.22f), true);
            bubble = AbilityProps.Part(PrimitiveType.Sphere, transform, new Vector3(0f, 1f, 0f), new Vector3(3.2f, 2.6f, 5.4f), bm, null, false);
            bubble.gameObject.SetActive(false);

            // driver name
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var ng = new GameObject("Name");
            ng.transform.SetParent(transform, false);
            nameText = ng.AddComponent<TextMesh>();
            nameText.font = font;
            nameText.text = driver;
            nameText.fontSize = 48;
            nameText.characterSize = 0.06f;
            nameText.anchor = TextAnchor.LowerCenter;
            nameText.alignment = TextAlignment.Center;
            nameText.color = Color.Lerp(color, Color.white, 0.45f);
            nameText.fontStyle = FontStyle.Bold;
            var mr = ng.GetComponent<MeshRenderer>();
            mr.sharedMaterial = font.material;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            nameT = ng.transform;
            ng.SetActive(!isMe);

            engineSrc = gameObject.AddComponent<AudioSource>();
            engineSrc.clip = RaceFX.Engine;
            screechSrc = gameObject.AddComponent<AudioSource>();
            screechSrc.clip = RaceFX.Screech;
            foreach (var a in new[] { engineSrc, screechSrc })
            {
                a.loop = true;
                a.playOnAwake = false;
                a.spatialBlend = isMe ? 0.1f : 1f;
                a.minDistance = 6f;
                a.maxDistance = 140f;
                a.rolloffMode = AudioRolloffMode.Logarithmic;
                a.dopplerLevel = isMe ? 0f : 0.5f;
                a.volume = 0f;
                a.time = Random.Range(0f, 0.9f);
                a.Play();
            }
        }

        Transform P(PrimitiveType t, Vector3 p, Vector3 sc, Material m, Vector3? e = null, bool shadows = true)
            => AbilityProps.Part(t, body, p, sc, m, e, shadows);

        // ------------------------------------------------------------------ placement

        /// <summary>Puts the car standing at track coordinates (grid, respawn).</summary>
        public void Place(float ps, float plat, float prog)
        {
            s = track.Wrap(ps);
            lat = plat;
            progress = prog;
            pos = track.Point(s, lat);
            yaw = track.TangentYaw(s);
            vel = Vector3.zero;
            lastVel = Vector3.zero;
            grounded = true;
            drifting = false;
            driftCharge = 0f;
            spinT = 0f;
            boostT = 0f;
            steerVis = 0f;
            visPitch = visRoll = 0f;
            BreakSkids();
            transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
        }

        /// <summary>R / auto-reset: back onto the track at <paramref name="ps"/>, briefly a ghost.</summary>
        public void ResetTo(float ps, float plat)
        {
            float prog = progress + track.Delta(ps, s);
            Place(ps, plat, prog);
            ghostT = 1.6f;
        }

        void BreakSkids()
        {
            if (!RaceFX.Skids) return;
            for (int w = 0; w < 4; w++) RaceFX.Skids.Break(id * 4 + w);
        }

        // ------------------------------------------------------------------ gameplay hooks

        public void Boost(float dur, float kick)
        {
            boostT = Mathf.Max(boostT, dur);
            Vector3 f = Forward;
            vel += f * kick;
            if (isMe) RaceFX.Play(RaceFX.Whoosh, 0.7f, Random.Range(0.95f, 1.08f));
        }

        /// <summary>A rocket / an oil slick got this car. True if the shield took it.</summary>
        public bool Hit(bool rocket)
        {
            if (shieldUp)
            {
                shieldUp = false;
                shieldT = 0f;
                RaceFX.Burst(pos + Vector3.up, 30, new Color(0.4f, 0.9f, 1f), 9f);
                ProcAudio.PlayAt(Sfx.Parry, pos + Vector3.up, 1f, 0.05f);
                return true;
            }
            spinT = 1.15f;
            spinSpeed = (Random.value < 0.5f ? -1f : 1f) * 780f;
            vel.x *= 0.3f; vel.z *= 0.3f;
            drifting = false;
            driftCharge = 0f;
            boostT = 0f;
            if (rocket) { vel.y = 7f; grounded = false; }
            impactKick = Mathf.Max(impactKick, 1f);
            return false;
        }

        public void Hop()
        {
            if (grounded) { vel.y = 8.5f; grounded = false; airT = 0f; }
            Boost(0.5f, 2f);
            ProcAudio.PlayAt(Sfx.Boing, pos, 0.9f, 0.05f);
        }

        public void SetShield(bool on, float seconds = 10f)
        {
            shieldUp = on;
            shieldT = on ? seconds : 0f;
        }

        // ------------------------------------------------------------------ simulation (local cars)

        public void Step(float dt)
        {
            if (shieldUp) { shieldT -= dt; if (shieldT <= 0f) shieldUp = false; }
            if (ghostT > 0f) ghostT -= dt;
            if (frozen)
            {
                vel = Vector3.zero;
                YawRate = 0f;
                steerVis = Mathf.MoveTowards(steerVis, input.steer, 8f * dt);
                return;
            }
            float yr = yaw * Mathf.Deg2Rad;
            Vector3 fwd = new Vector3(Mathf.Sin(yr), 0f, Mathf.Cos(yr)), rt = new Vector3(fwd.z, 0f, -fwd.x);
            Vector3 vh = new Vector3(vel.x, 0f, vel.z);
            float vF = Vector3.Dot(vh, fwd), vL = Vector3.Dot(vh, rt);
            bool control = spinT <= 0f;
            float thr = control ? input.throttle : 0f, st = control ? input.steer : 0f;
            bool hb = control && input.handbrake;

            // steering: in fast, back to centre faster
            float rate = Mathf.Abs(st) > Mathf.Abs(steerVis) && st * steerVis >= 0f ? 6.5f : 11f;
            steerVis = Mathf.MoveTowards(steerVis, st, rate * dt);
            float top = TopSpeed * topMul * (boostT > 0f ? 1.32f : 1f);
            if (boostT > 0f) boostT -= dt;
            if (spinT > 0f)
            {
                spinT -= dt;
                yaw += spinSpeed * dt;
                spinSpeed = Mathf.MoveTowards(spinSpeed, 0f, 560f * dt);
            }
            yawImpulse *= Mathf.Exp(-5f * dt);

            float yawRate = 0f;
            if (grounded)
            {
                float a;
                if (thr > 0.05f)
                    a = vF < -1f ? 30f * thr : (vF < top ? (Accel * Mathf.Clamp01(1f - (vF / top) * (vF / top)) + 2f) * thr : 0f);
                else if (thr < -0.05f)
                    a = vF > 1f ? -32f * -thr : (vF > -13f ? -11f * -thr : 0f);
                else a = -Mathf.Sign(vF) * Mathf.Min(Mathf.Abs(vF) / dt, 2.5f);
                if (boostT > 0f && vF < top) a += 22f;
                if (vF > top) a -= (vF - top) * 1.2f + 1.5f;
                if (hb && !drifting) a -= Mathf.Sign(vF) * Mathf.Min(Mathf.Abs(vF) / dt, 10f);
                if (spinT > 0f) a -= Mathf.Sign(vF) * Mathf.Min(Mathf.Abs(vF) / dt, 14f);
                a -= G * 0.5f * track.Slope(s) * Vector3.Dot(fwd, track.Tangent(s));
                a -= 0.0012f * vF * Mathf.Abs(vF);
                vF += a * dt;

                // handbrake + steer at speed: a drift that charges a mini-turbo
                if (!drifting && hb && Mathf.Abs(st) > 0.25f && vF > 11f)
                {
                    drifting = true;
                    driftDir = st > 0f ? 1 : -1;
                    driftCharge = 0f;
                    yawImpulse += driftDir * 45f;
                    byV += 1.6f;
                }
                if (drifting && (!hb || vF < 7f || !control)) EndDrift(control && !hb);

                float g = Mathf.Clamp01(Mathf.Abs(vF) / 7f) * Mathf.Lerp(1f, 0.48f, Mathf.Clamp01(Mathf.Abs(vF) / 45f));
                if (drifting)
                {
                    float agree = st * driftDir;
                    driftCharge += dt * (1f + 0.6f * Mathf.Max(0f, agree));
                    // into the drift — tighter, against it — wider; always a bit sharper than gripping
                    yawRate = driftDir * (0.7f + 0.5f * agree) * MaxYaw * Mathf.Max(0.7f, g) * 1.15f;
                }
                else yawRate = steerVis * MaxYaw * g * (vF < -0.5f ? -1f : 1f);
            }
            else
            {
                airT += dt;
                yawRate = steerVis * 75f; // air control
            }
            if (spinT > 0f) yawRate = 0f;
            YawRate = yawRate + yawImpulse;
            yaw += YawRate * dt;

            float nyr = yaw * Mathf.Deg2Rad;
            Vector3 nf = new Vector3(Mathf.Sin(nyr), 0f, Mathf.Cos(nyr)), nr = new Vector3(nf.z, 0f, -nf.x);
            Vector3 v2 = fwd * vF + rt * vL;
            if (grounded)
            {
                float f2 = Vector3.Dot(v2, nf), l2 = Vector3.Dot(v2, nr);
                float grip = spinT > 0f ? 1.2f : drifting ? 3.4f : hb ? 3.5f : 15f;
                float nl = l2 * Mathf.Exp(-grip * dt);
                float removed = Mathf.Abs(l2) - Mathf.Abs(nl);
                // most of the sideways speed the tyres take away goes into the new heading: corners keep momentum
                if (Mathf.Abs(f2) > 1f && spinT <= 0f) f2 += Mathf.Sign(f2) * removed * (drifting ? 0.85f : 0.65f);
                v2 = nf * f2 + nr * nl;
                Slip = Mathf.Abs(nl);
            }
            else Slip = 0f;
            vel.x = v2.x;
            vel.z = v2.z;

            // move, track coordinates, walls, ground
            float y0 = pos.y;
            pos.x += vel.x * dt;
            pos.z += vel.z * dt;
            float sOld = s;
            s = track.Project(pos, s, out lat);
            progress += track.Delta(s, sOld);
            Walls(dt);
            float gH = track.Height(s, lat);
            if (grounded)
            {
                float yb = y0 + vel.y * dt - 0.5f * G * dt * dt;
                if (yb > gH + 0.06f) // the ground falls away faster than gravity: off the lip
                {
                    grounded = false;
                    airT = 0f;
                    pos.y = yb;
                    vel.y -= G * dt;
                }
                else
                {
                    vel.y = Mathf.Clamp((gH - y0) / dt, -25f, 25f);
                    pos.y = gH;
                }
            }
            else
            {
                vel.y -= G * dt;
                pos.y += vel.y * dt;
                if (pos.y <= gH)
                {
                    float impact = -vel.y;
                    pos.y = gH;
                    vel.y = 0f;
                    grounded = true;
                    Land(impact);
                }
            }
        }

        void EndDrift(bool reward)
        {
            int lvl = DriftLevel;
            drifting = false;
            driftCharge = 0f;
            if (!reward || lvl == 0) return;
            Boost(lvl == 2 ? 1.3f : 0.7f, lvl == 2 ? 5f : 3f);
            turboEvent = lvl;
            RaceFX.Burst(pos + Vector3.up * 0.4f - Forward * 2f, 18, lvl == 2 ? new Color(1f, 0.55f, 0.1f) : new Color(0.3f, 0.6f, 1f), 7f);
        }

        void Land(float impact)
        {
            if (impact < 4f) return;
            byV -= Mathf.Min(impact, 16f) * 0.12f;
            impactKick = Mathf.Max(impactKick, Mathf.Clamp01(impact / 14f) * 0.6f);
            ProcAudio.PlayAt(Sfx.Land, pos, Mathf.Clamp01(impact / 10f), 0.1f);
            for (int i = 0; i < 6; i++) RaceFX.Dust(pos + Random.insideUnitSphere * 1.5f, Vector3.zero, 1.2f, new Color(0.6f, 0.6f, 0.6f, 0.45f));
        }

        void Walls(float dt)
        {
            Vector3 trR = track.Right(s), trT = track.Tangent(s);
            Vector3 fwd = Forward, rt = new Vector3(fwd.z, 0f, -fwd.x);
            float maxL = float.MinValue, minL = float.MaxValue;
            for (int i = 0; i < 4; i++)
            {
                Vector3 o = fwd * (i < 2 ? HalfLen : -HalfLen) + rt * (i % 2 == 0 ? -HalfWid : HalfWid);
                float l = lat + Vector3.Dot(o, trR);
                maxL = Mathf.Max(maxL, l);
                minL = Mathf.Min(minL, l);
            }
            float lim = RaceTrack.WallLat - 0.05f;
            if (maxL > lim) WallHit(1, maxL - lim, trR, trT, fwd, dt);
            if (minL < -lim) WallHit(-1, -lim - minL, trR, trT, fwd, dt);
        }

        void WallHit(int side, float pen, Vector3 trR, Vector3 trT, Vector3 fwd, float dt)
        {
            Vector3 n = trR * side;
            pos -= n * pen;
            lat -= side * pen;
            Vector3 vh = new Vector3(vel.x, 0f, vel.z);
            float vn = Vector3.Dot(vh, n);
            if (vn > 0f)
            {
                vh -= n * vn * 1.3f; // bounce off a little
                Vector3 vt = vh - n * Vector3.Dot(vh, n);
                vh -= vt * Mathf.Min(0.3f, vn * 0.015f); // and scrape some speed
                vel.x = vh.x;
                vel.z = vh.z;
                if (vn > 2.5f)
                {
                    Vector3 cp = pos + n * HalfWid + Vector3.up * 0.6f;
                    ProcAudio.PlayAt(Sfx.ImpactMetal, cp, Mathf.Clamp01(vn / 12f), 0.1f);
                    RaceFX.Burst(cp, Mathf.Clamp((int)(vn * 2f), 4, 30), new Color(1f, 0.75f, 0.35f), 6f);
                    impactKick = Mathf.Max(impactKick, Mathf.Clamp01(vn / 16f));
                    brV -= side * vn * 1.5f;
                    if (drifting && vn > 7f) { drifting = false; driftCharge = 0f; }
                }
                scrape = Mathf.Max(scrape, Mathf.Clamp01(Speed / 20f));
            }
            // a glancing hit turns the nose along the wall: the car slides on instead of stopping dead
            if (Vector3.Dot(fwd, n) > 0f && spinT <= 0f)
            {
                float ty = Mathf.Atan2(trT.x, trT.z) * Mathf.Rad2Deg;
                if (Vector3.Dot(fwd, trT) < 0f) ty += 180f;
                float d = Mathf.DeltaAngle(yaw, ty);
                if (Mathf.Abs(d) < 65f) yaw += d * Mathf.Min(1f, 7f * dt);
            }
        }

        /// <summary>Car-to-car push (called by the race for overlapping pairs): moves this car and changes its velocity.</summary>
        public void Push(Vector3 n, float pen, Vector3 dv, float spin)
        {
            pos += n * pen;
            vel += dv;
            yawImpulse += spin;
        }

        // ------------------------------------------------------------------ remote cars

        /// <summary>A car of a remote combatant: follows its NetProxy (already interpolated).</summary>
        public void FollowProxy(Vector3 p, float proxyYaw, float dt)
        {
            if (!remoteInit || (p - pos).sqrMagnitude > 64f)
            {
                remoteInit = true;
                float l0;
                float s0 = track.Project(p, s, out l0);
                if (Mathf.Abs(l0) > RaceTrack.WallLat + 6f) s0 = track.ProjectGlobal(p, out l0);
                progress += track.Delta(s0, s);
                s = s0;
                lat = l0;
                pos = p;
                remoteVelEst = Vector3.zero;
            }
            Vector3 v = (p - pos) / Mathf.Max(dt, 1e-4f);
            remoteVelEst = Vector3.Lerp(remoteVelEst, v, 1f - Mathf.Exp(-10f * dt));
            float prevYaw = yaw;
            pos = p;
            yaw = proxyYaw;
            YawRate = Mathf.Lerp(YawRate, Mathf.DeltaAngle(prevYaw, yaw) / Mathf.Max(dt, 1e-4f), 1f - Mathf.Exp(-8f * dt));
            float sOld = s;
            s = track.Project(p, s, out lat);
            progress += track.Delta(s, sOld);
            grounded = p.y - track.Height(s, lat) < 0.35f;
            vel = remoteVelEst;
            steerVis = Mathf.Clamp(YawRate / 80f, -1f, 1f);
            if (remoteBoostT > 0f) remoteBoostT -= dt;
            if (shieldUp) { shieldT -= dt; if (shieldT <= 0f) shieldUp = false; }
            Vector3 vh = new Vector3(vel.x, 0f, vel.z);
            Slip = Mathf.Abs(Vector3.Dot(vh, new Vector3(Forward.z, 0f, -Forward.x)));
        }

        // ------------------------------------------------------------------ visuals

        public void UpdateVisual(float dt, Camera cam)
        {
            if (dt <= 0f) return;
            float sdt = Mathf.Min(dt, 0.05f);
            Vector3 fwd = Forward, rt = new Vector3(fwd.z, 0f, -fwd.x);

            // tilt with the road (or with the flight path in the air)
            float pitch, roll;
            if (grounded)
            {
                Vector3 tg = track.Tangent(s), tr = track.Right(s);
                float H(Vector3 o) => track.Height(s + Vector3.Dot(o, tg), lat + Vector3.Dot(o, tr));
                pitch = -Mathf.Atan2(H(fwd * 1.4f) - H(-fwd * 1.4f), 2.8f) * Mathf.Rad2Deg;
                roll = Mathf.Atan2(H(rt * 0.95f) - H(-rt * 0.95f), 1.9f) * Mathf.Rad2Deg;
            }
            else
            {
                pitch = Mathf.Clamp(-Mathf.Atan2(vel.y, Mathf.Max(6f, Speed)) * Mathf.Rad2Deg * 0.7f, -22f, 22f);
                roll = 0f;
            }
            float k = 1f - Mathf.Exp(-(grounded ? 16f : 3f) * dt);
            visPitch = Mathf.LerpAngle(visPitch, pitch, k);
            visRoll = Mathf.LerpAngle(visRoll, roll, k);
            transform.SetPositionAndRotation(pos, Quaternion.Euler(visPitch, yaw, visRoll));

            // suspension: squat under throttle, dive under braking, lean out of turns, bounce on landings
            Vector3 acc = (vel - lastVel) / dt;
            lastVel = vel;
            accF = Mathf.Lerp(accF, Vector3.Dot(acc, fwd), 1f - Mathf.Exp(-8f * dt));
            accL = Mathf.Lerp(accL, Vector3.Dot(acc, rt), 1f - Mathf.Exp(-8f * dt));
            float tBP = grounded ? Mathf.Clamp(-accF * 0.22f, -4f, 4f) : 0f;
            float tBR = grounded ? Mathf.Clamp(accL * 0.28f, -5f, 5f) : 0f;
            if (OnCurb && grounded && Speed > 8f) byV += Random.Range(-1f, 1f) * 0.6f;
            bpV += ((tBP - bp) * 140f - bpV * 12f) * sdt; bp += bpV * sdt;
            brV += ((tBR - br) * 140f - brV * 12f) * sdt; br += brV * sdt;
            byV += ((0f - by) * 170f - byV * 11f) * sdt; by += byV * sdt;
            body.localPosition = new Vector3(0f, Mathf.Clamp(by, -0.25f, 0.35f), 0f);
            body.localRotation = Quaternion.Euler(Mathf.Clamp(bp, -8f, 8f), 0f, Mathf.Clamp(br, -9f, 9f));

            float vf = FwdSpeed;
            wheelSpin += vf / 0.36f * Mathf.Rad2Deg * dt;
            for (int i = 0; i < 4; i++)
            {
                if (i < 2) wheelPivot[i].localRotation = Quaternion.Euler(0f, steerVis * 26f, 0f);
                wheel[i].localRotation = Quaternion.Euler(wheelSpin, 0f, 0f);
            }
            bool braking = simulated ? (input.throttle < -0.1f && vf > 1f) || input.handbrake : accF < -6f;
            var tm = braking ? tailOn : tailOff;
            foreach (var t in tails) if (t && t.sharedMaterial != tm) t.sharedMaterial = tm;

            // ghost after a reset: flicker
            bool show = ghostT <= 0f || Mathf.Repeat(Time.time * 10f, 1f) < 0.6f;
            if (visRoot.gameObject.activeSelf != show) visRoot.gameObject.SetActive(show);

            if (bubble)
            {
                bool on = shieldUp;
                if (bubble.gameObject.activeSelf != on) bubble.gameObject.SetActive(on);
                if (on) bubble.localScale = new Vector3(3.2f, 2.6f, 5.4f) * (1f + Mathf.Sin(Time.time * 6f) * 0.03f);
            }

            if (nameT && nameT.gameObject.activeSelf && cam)
            {
                Vector3 top = pos + Vector3.up * 2.35f;
                Vector3 to = top - cam.transform.position;
                float d = to.magnitude;
                nameT.position = top;
                if (d > 0.1f) nameT.rotation = Quaternion.LookRotation(to);
                nameT.localScale = Vector3.one * Mathf.Clamp(d / 14f, 0.6f, 3.5f);
            }

            Effects(dt, fwd, rt);
            Audio(dt);
        }

        void Effects(float dt, Vector3 fwd, Vector3 rt)
        {
            float sp = Speed;
            float slipDeg = sp > 4f ? Vector3.Angle(new Vector3(vel.x, 0f, vel.z), fwd) : 0f;
            if (slipDeg > 90f) slipDeg = 180f - slipDeg;
            bool skid = grounded && sp > 5f && (drifting || slipDeg > 12f || spinT > 0f || (simulated && input.handbrake));
            Quaternion rot = transform.rotation;
            var skids = RaceFX.Skids;
            for (int w = 2; w < 4; w++)
            {
                Vector3 wp = transform.TransformPoint(new Vector3(WheelPos[w].x, 0f, WheelPos[w].z));
                if (skid && skids) skids.Add(id * 4 + w, wp, rt, Mathf.Clamp01(0.4f + slipDeg / 40f));
                else if (skids) skids.Break(id * 4 + w);
            }
            if (skid)
            {
                smokeAcc += dt * Mathf.Lerp(14f, 34f, Mathf.Clamp01(slipDeg / 35f));
                while (smokeAcc >= 1f)
                {
                    smokeAcc -= 1f;
                    int w = Random.value < 0.5f ? 2 : 3;
                    Vector3 wp = transform.TransformPoint(WheelPos[w]) - Vector3.up * 0.2f;
                    RaceFX.Smoke(wp, -fwd * sp * 0.15f, 1.1f, 0.45f);
                }
            }
            else smokeAcc = 0f;

            int lvl = DriftLevel;
            if (lvl > 0 && grounded)
            {
                sparkAcc += dt * 45f;
                Color c = lvl == 2 ? new Color(1f, 0.55f, 0.12f) : new Color(0.3f, 0.6f, 1f);
                while (sparkAcc >= 1f)
                {
                    sparkAcc -= 1f;
                    int w = Random.value < 0.5f ? 2 : 3;
                    RaceFX.Spark(transform.TransformPoint(WheelPos[w]) - Vector3.up * 0.3f, -fwd * 4f, c);
                }
            }

            if (scrape > 0f)
            {
                scrape = Mathf.MoveTowards(scrape, 0f, dt * 4f);
                if (Random.value < scrape * 0.6f)
                {
                    float side = lat > 0f ? 1f : -1f;
                    RaceFX.Spark(pos + track.Right(s) * side * HalfWid + Vector3.up * 0.5f, vel * 0.5f, new Color(1f, 0.75f, 0.35f));
                }
            }

            if (Boosting)
            {
                flameAcc += dt * 70f;
                while (flameAcc >= 1f)
                {
                    flameAcc -= 1f;
                    for (int sd = -1; sd <= 1; sd += 2)
                    {
                        Vector3 ex = transform.TransformPoint(new Vector3(sd * 0.3f, 0.5f + by, -2.15f));
                        RaceFX.Flame(ex, -fwd * 7f + vel * 0.9f, 0.45f, Random.value < 0.5f ? new Color(1f, 0.6f, 0.2f, 1f) : new Color(0.4f, 0.6f, 1f, 1f));
                    }
                }
            }
        }

        void Audio(float dt)
        {
            float v = Mathf.Abs(FwdSpeed);
            float[] gears = { 0f, 9f, 17f, 25f, 33f, 41f, 70f };
            int gi = 0;
            while (gi < 5 && v > gears[gi + 1]) gi++;
            float r = Mathf.InverseLerp(gears[gi], gears[gi + 1], v);
            float thr = simulated ? Mathf.Abs(input.throttle) : Mathf.Clamp01(Mathf.Abs(accF) / 8f + 0.3f);
            float target = 0.62f + r * 0.8f + gi * 0.07f + (grounded ? 0f : 0.25f * thr) + (Boosting ? 0.12f : 0f);
            if (frozen) target = 0.6f + thr * 0.9f; // revving on the grid
            enginePitch = Mathf.Lerp(enginePitch, target, 1f - Mathf.Exp(-(target < enginePitch ? 9f : 6f) * dt));
            float master = ProcAudio.MasterVolume;
            if (engineSrc)
            {
                engineSrc.pitch = enginePitch;
                engineSrc.volume = (0.22f + 0.33f * thr) * (isMe ? 0.5f : 0.85f) * master;
            }
            if (screechSrc)
            {
                float sq = grounded && Speed > 6f ? Mathf.Clamp01((Slip - 2f) / 9f) : 0f;
                if (drifting) sq = Mathf.Max(sq, 0.6f);
                screechSrc.volume = Mathf.Lerp(screechSrc.volume, sq * (isMe ? 0.32f : 0.5f) * master, 1f - Mathf.Exp(-10f * dt));
                screechSrc.pitch = 0.9f + Mathf.Clamp01(Speed / 40f) * 0.25f;
            }
        }

        public void Mute()
        {
            if (engineSrc) engineSrc.volume = 0f;
            if (screechSrc) screechSrc.volume = 0f;
        }
    }
}
