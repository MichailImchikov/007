using UnityEngine;
using UnityEngine.Rendering;

namespace FPS
{
    /// <summary>
    /// Holographic table floating between the two players of a <see cref="PingPong"/> game, so everybody around
    /// (and spectators on other machines) can watch the rally: a glowing court, both paddles, a net and the ball
    /// arcing over it with a trail. The caster's end (court y = -1) faces the caster. Plays 3D sounds only when the
    /// local player is not one of the two (the players hear the HUD's own).
    /// </summary>
    public class PingPongHolo : MonoBehaviour
    {
        static readonly Color HoloCol = new Color(0.3f, 1f, 0.55f);
        static readonly Color XCol = new Color(0.3f, 1f, 0.55f);
        static readonly Color OCol = new Color(1f, 0.38f, 0.3f);
        static Texture2D courtTex;

        PingPong game;
        Transform root, padX, padO, ballT;
        Material courtMat, netMat, ballMat, trailMat;
        TrailRenderer trail;
        AudioSource src;
        float half = 0.8f, appear, vanish = -1f, missFlash;
        bool sounds;

        public static PingPongHolo Create(PingPong g)
        {
            var go = new GameObject("PingPongHolo");
            var h = go.AddComponent<PingPongHolo>();
            h.Build(g);
            return h;
        }

        void Build(PingPong g)
        {
            game = g;
            sounds = !g.HasLocalHuman;
            root = transform;
            Place(true);

            var tex = CourtTex();
            courtMat = FX.MakeParticleMat("PingPongCourt", tex, true, HoloCol * 1.6f, true);
            var court = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Destroy(court.GetComponent<Collider>());
            court.transform.SetParent(root, false);
            court.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            court.transform.localScale = new Vector3(2f, 2f, 1f);
            var cr = court.GetComponent<Renderer>();
            cr.sharedMaterial = courtMat;
            cr.shadowCastingMode = ShadowCastingMode.Off;

            netMat = FX.MakeParticleMat("PingPongNet", Texture2D.whiteTexture, true, new Color(0.6f, 1f, 0.8f, 0.35f), true);
            var net = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Destroy(net.GetComponent<Collider>());
            net.transform.SetParent(root, false);
            net.transform.localPosition = new Vector3(0f, 0.05f, 0f);
            net.transform.localScale = new Vector3(2f, 0.1f, 1f);
            var nr = net.GetComponent<Renderer>();
            nr.sharedMaterial = netMat;
            nr.shadowCastingMode = ShadowCastingMode.Off;

            padX = AbilityProps.Part(PrimitiveType.Cube, root, Vector3.zero, new Vector3(PingPong.PadHalfW * 2f, 0.05f, 0.05f), AbilityProps.Mat(XCol, 2.5f), null, false);
            padO = AbilityProps.Part(PrimitiveType.Cube, root, Vector3.zero, new Vector3(PingPong.PadHalfW * 2f, 0.05f, 0.05f), AbilityProps.Mat(OCol, 2.5f), null, false);
            ballMat = new Material(AbilityProps.Mat(Color.white, 3f));
            ballT = AbilityProps.Part(PrimitiveType.Sphere, root, Vector3.zero, Vector3.one * (PingPong.BallR * 2.4f), ballMat, null, false);
            trailMat = FX.MakeParticleMat("PingPongTrail", Texture2D.whiteTexture, true, new Color(1f, 0.9f, 0.6f, 0.6f));
            trail = ballT.gameObject.AddComponent<TrailRenderer>();
            trail.sharedMaterial = trailMat;
            trail.time = 0.22f;
            trail.minVertexDistance = 0.01f;
            trail.widthMultiplier = 0.05f;
            trail.widthCurve = AnimationCurve.Linear(0f, 1f, 1f, 0f);
            trail.shadowCastingMode = ShadowCastingMode.Off;
            trail.emitting = false;

            src = gameObject.AddComponent<AudioSource>();
            src.playOnAwake = false; src.spatialBlend = 1f; src.minDistance = 3f; src.maxDistance = 60f;
            src.rolloffMode = AudioRolloffMode.Logarithmic; src.dopplerLevel = 0f;
            PingPongSound.Ensure();

            g.PaddleHit += OnHit;
            g.WallHit += OnWall;
            g.Missed += OnMiss;
            g.Served += OnServe;
            root.localScale = Vector3.zero;
            FX.Ensure().Puff(root.position, Vector3.up, 12, 1f, new Vector2(0.3f, 1.2f), new Vector2(0.3f, 0.7f), new Vector2(0.4f, 0.8f),
                             new Color(0.5f, 1f, 0.7f, 0.45f), new Color(0.3f, 0.9f, 0.5f, 0.35f));
        }

        /// <summary>Midway between the two fighters, a meter off the ground, the caster's end toward the caster.</summary>
        void Place(bool sizeToo)
        {
            if (game == null || !game.X.c || !game.O.c) return;
            Vector3 a = game.X.c.transform.position, b = game.O.c.transform.position;
            Vector3 to = b - a; to.y = 0f;
            float d = to.magnitude;
            if (sizeToo) half = Mathf.Clamp(d * 0.25f, 0.35f, 1.1f);
            Vector3 mid = (a + b) * 0.5f;
            mid.y = Mathf.Min(a.y, b.y) + 1.0f;
            root.position = mid;
            if (d > 0.01f) root.rotation = Quaternion.LookRotation(to / d);
        }

        static Texture2D CourtTex()
        {
            if (courtTex) return courtTex;
            const int N = 128;
            courtTex = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "PingPongCourt" };
            var px = new Color32[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float a = 0.08f;                                            // faint floor
                    if (x < 3 || x >= N - 3 || y < 3 || y >= N - 3) a = 1f;      // border
                    else if (Mathf.Abs(y - N / 2) < 1 && (x / 6) % 2 == 0) a = 0.6f; // dashed center line
                    else if (x % 16 == 0 || y % 16 == 0) a = 0.16f;             // grid
                    px[y * N + x] = new Color32(255, 255, 255, (byte)(a * 255));
                }
            courtTex.SetPixels32(px);
            courtTex.Apply();
            return courtTex;
        }

        Vector3 Local(Vector2 c, float h) => new Vector3(c.x, h, c.y);

        void LateUpdate()
        {
            float dt = Time.unscaledDeltaTime;
            if (vanish >= 0f)
            {
                vanish += dt / 0.3f;
                root.localScale = Vector3.one * half * Mathf.Max(0f, 1f - vanish);
                if (vanish >= 1f) Destroy(gameObject);
                return;
            }
            if (!game) { Vanish(); return; }
            Place(false);
            appear = Mathf.Min(1f, appear + dt / 0.35f);
            float e = 1f - Mathf.Pow(1f - appear, 3f);
            root.localScale = Vector3.one * half * (e + Mathf.Sin(appear * Mathf.PI) * 0.12f);

            padX.localPosition = Local(new Vector2(game.PadView(0), -PingPong.PadY), 0.04f);
            padO.localPosition = Local(new Vector2(game.PadView(1), PingPong.PadY), 0.04f);
            // the ball arcs over the net like a real table-tennis ball
            Vector2 b = game.BallView;
            float k = Mathf.Clamp01(Mathf.Abs(b.y) / PingPong.PadY);
            float h = 0.05f + (game.Stage == PingPong.Phase.Play ? 0.3f * (1f - k * k) : 0f);
            ballT.localPosition = Local(b, h);
            trail.emitting = game.Stage != PingPong.Phase.Countdown;

            float sp = Mathf.InverseLerp(1f, PingPong.MaxSpeedMul, game.SpeedMul);
            Color bc = Color.Lerp(Color.white, new Color(1f, 0.45f, 0.2f), sp);
            missFlash = Mathf.MoveTowards(missFlash, 0f, dt * 2f);
            ballMat.SetColor("_BaseColor", bc);
            ballMat.SetColor("_EmissionColor", bc * 3f);
            courtMat.SetColor("_BaseColor", Color.Lerp(HoloCol * 1.6f, new Color(2f, 0.5f, 0.4f, 1f), missFlash) * (0.85f + 0.15f * Mathf.Sin(Time.time * 7f)));
        }

        void Play(AudioClip c, float vol, float pitch = 1f)
        {
            if (!sounds || !c || !src) return;
            src.pitch = pitch;
            src.PlayOneShot(c, vol * ProcAudio.MasterVolume);
        }

        Vector3 World(Vector2 c) => root.TransformPoint(Local(c, 0.05f));

        void OnHit(int side, Vector2 p)
        {
            FX.Ensure().SparkBurst(World(p), root.forward * (side == 0 ? 1f : -1f) + Vector3.up * 0.5f, 5, 2.5f);
            Play(PingPongSound.Pock, 0.8f, 0.85f + 0.12f * game.SpeedMul);
        }

        void OnWall(Vector2 p) => Play(PingPongSound.Wall, 0.5f);
        void OnServe() => Play(PingPongSound.Go, 0.5f);

        void OnMiss(int loser)
        {
            missFlash = 1f;
            Play(PingPongSound.Miss, 0.8f);
        }

        /// <summary>The game is over: shrink away and clean up.</summary>
        public void Vanish()
        {
            if (vanish >= 0f) return;
            if (game)
            {
                game.PaddleHit -= OnHit; game.WallHit -= OnWall; game.Missed -= OnMiss; game.Served -= OnServe;
            }
            game = null;
            vanish = 0f;
            if (trail) trail.emitting = false;
        }

        void OnDestroy()
        {
            if (courtMat) Destroy(courtMat);
            if (netMat) Destroy(netMat);
            if (ballMat) Destroy(ballMat);
            if (trailMat) Destroy(trailMat);
        }
    }
}
