using System.Collections.Generic;
using UnityEngine;

namespace FPS.Smash
{
    /// <summary>
    /// Multi-frame 2D Darkest Dungeon style gothic sprite fighter rig (36 pure hand-drawn frames per hero!).
    /// Loads 5 dedicated normalized sprite sheets from Resources/Smash/DarkFantasy2D/Fighters/:
    ///   - {id}_Idle      (4x2): 8f pure hand-drawn breathing & cloak/hammer Idle
    ///   - {id}_Run       (4x2): 8f pure hand-drawn biomechanical Run cycle (ZERO vertical bounce!)
    ///   - {id}_JumpFlip  (4x2): 4f Single Jump (Squat/Rise/Apex/Fall) + 4f Double-Jump Somersault Flip
    ///   - {id}_Attacks   (4x2): 4f Horizontal Crimson Cleave + 4f Heavy Overhead Execution Slam
    ///   - {id}_GuardHit  (4x1): Guard, Parry, Hitstun 1, Hitstun 2
    /// Gracefully falls back to legacy single 4x2 {id}_Sheet if multi-frame sheets are not present.
    /// </summary>
    public class Smash2DSpriteRig : MonoBehaviour
    {
        class FighterSheetSet
        {
            public Sprite[] idle;      // 8: 0..7 hand-drawn Idle frames
            public Sprite[] run;       // 8: 0..7 hand-drawn 8-frame Run cycle
            public Sprite[] jumpFlip;  // 8: 0..3 Single Jump, 4..7 Double-Jump Somersault Flip
            public Sprite[] attacks;   // 8: 0..3 Horizontal Slash, 4..7 Heavy Overhead Slam
            public Sprite[] guardHit;  // 4: 0 Guard, 1 Parry, 2 Hit1, 3 Hit2
            public Sprite[] knockdown; // 4: 0 AirLaunch/Juggle, 1 FloorSlam, 2 LyingFlat/KO, 3 RisingGetup (optional)
            public bool isMultiFrame;
            public Sprite[] legacy;    // 8-frame fallback
        }

        // Smooth 6-beat ping-pong over Row 0 (frames 0..3) for heroes whose Idle sheet splits two stances
        static readonly int[] RoninIdlePingPong = { 0, 1, 2, 3, 2, 1 };

        // Legacy 4x2 fallback indices
        const int L_Idle1 = 0, L_Idle2 = 1, L_Run1 = 2, L_Run2 = 3;
        const int L_Jump = 4, L_Slash = 5, L_Heavy = 6, L_HitGuard = 7;

        static readonly Dictionary<string, FighterSheetSet> sheetCache = new Dictionary<string, FighterSheetSet>();
        static Sprite shadowSprite;
        static Sprite haloSprite;

        public Transform WeaponTip { get; private set; }
        public Transform WeaponBase { get; private set; }

        FighterArchetype arch;
        FighterSheetSet sheets;
        SpriteRenderer bodySr;
        SpriteRenderer shadowSr;
        SpriteRenderer guardSr;
        SpriteRenderer auraSr;
        Transform spritePivot;

        float baseScale = 1f;
        float flashT;
        Color flashColor = Color.white;
        bool spawnedSlashForMove;
        MoveId lastMoveId = MoveId.None;
        float lastStateT;
        float runCyclePhase;
        int curFacing = 1;

        public static Smash2DSpriteRig TryCreate(FighterArchetype arch, Transform parent)
        {
            var set = LoadSheetSet(arch.id.ToString());
            if (set == null)
                return null;

            var go = new GameObject("Sprite2D_" + arch.id);
            go.transform.SetParent(parent, false);
            var rig = go.AddComponent<Smash2DSpriteRig>();
            rig.Init(arch, set);
            return rig;
        }

        static Sprite[] SliceTexture(Texture2D tex, int cols, int rows)
        {
            if (!tex) return null;
            tex.filterMode = FilterMode.Bilinear;
            tex.wrapMode = TextureWrapMode.Clamp;

            int cw = tex.width / cols;
            int ch = tex.height / rows;
            // Feet baseline sits 20px above cell bottom (20 / 512 ≈ 0.039)
            Vector2 feetPivot = new Vector2(0.5f, 20f / Mathf.Max(1f, ch));
            float ppu = cw / 2.85f;

            var arr = new Sprite[cols * rows];
            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < cols; c++)
                {
                    int idx = r * cols + c;
                    int y = (rows - 1 - r) * ch;
                    arr[idx] = Sprite.Create(tex, new Rect(c * cw, y, cw, ch), feetPivot, ppu, 0, SpriteMeshType.FullRect);
                }
            }
            return arr;
        }

        static FighterSheetSet LoadSheetSet(string id)
        {
            if (sheetCache.TryGetValue(id, out var cached) && cached != null)
            {
                bool alive = cached.isMultiFrame
                    ? (cached.idle != null && cached.idle[0] != null)
                    : (cached.legacy != null && cached.legacy[0] != null);
                if (alive) return cached;
            }

            string prefix = $"Smash/DarkFantasy2D/Fighters/{id}";
            var tIdle = Resources.Load<Texture2D>($"{prefix}_Idle");
            var tRun  = Resources.Load<Texture2D>($"{prefix}_Run");
            var tJF   = Resources.Load<Texture2D>($"{prefix}_JumpFlip");
            var tAtk  = Resources.Load<Texture2D>($"{prefix}_Attacks");
            var tGH   = Resources.Load<Texture2D>($"{prefix}_GuardHit");
            var tKD   = Resources.Load<Texture2D>($"{prefix}_Knockdown");

            if (tIdle && tRun && tJF && tAtk && tGH)
            {
                int runCols = tRun.width >= tRun.height * 2 - 64 ? 4 : 3;
                var set = new FighterSheetSet
                {
                    idle      = SliceTexture(tIdle, 4, 2),
                    run       = SliceTexture(tRun, runCols, 2),
                    jumpFlip  = SliceTexture(tJF, 4, 2),
                    attacks   = SliceTexture(tAtk, 4, 2),
                    guardHit  = SliceTexture(tGH, 4, 1),
                    knockdown = tKD ? SliceTexture(tKD, 4, 1) : null,
                    isMultiFrame = true
                };
                sheetCache[id] = set;
                return set;
            }

            var tLegacy = Resources.Load<Texture2D>($"{prefix}_Sheet");
            if (!tLegacy) return null;

            var leg = new FighterSheetSet
            {
                legacy = SliceTexture(tLegacy, 4, 2),
                isMultiFrame = false
            };
            sheetCache[id] = leg;
            return leg;
        }

        static Sprite GetShadowSprite()
        {
            if (shadowSprite) return shadowSprite;
            int s = 64;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
            var px = new Color[s * s];
            for (int y = 0; y < s; y++)
            {
                float ny = (y / (float)(s - 1)) * 2f - 1f;
                for (int x = 0; x < s; x++)
                {
                    float nx = (x / (float)(s - 1)) * 2f - 1f;
                    float d = Mathf.Sqrt(nx * nx + ny * ny);
                    float a = Mathf.Clamp01(1f - d);
                    a = a * a * 0.72f;
                    px[y * s + x] = new Color(0.02f, 0.01f, 0.015f, a);
                }
            }
            tex.SetPixels(px);
            tex.Apply();
            shadowSprite = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), s);
            return shadowSprite;
        }

        static Sprite GetHaloSprite()
        {
            if (haloSprite) return haloSprite;
            int s = 128;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
            var px = new Color[s * s];
            for (int y = 0; y < s; y++)
            {
                float ny = (y / (float)(s - 1)) * 2f - 1f;
                for (int x = 0; x < s; x++)
                {
                    float nx = (x / (float)(s - 1)) * 2f - 1f;
                    float d = Mathf.Sqrt(nx * nx + ny * ny);
                    float ring = Mathf.Exp(-Mathf.Pow((d - 0.78f) / 0.11f, 2f));
                    float fill = Mathf.Clamp01(1f - d) * 0.22f;
                    float a = Mathf.Clamp01(ring * 0.92f + fill);
                    px[y * s + x] = new Color(1f, 1f, 1f, a);
                }
            }
            tex.SetPixels(px);
            tex.Apply();
            haloSprite = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), s);
            return haloSprite;
        }

        void Init(FighterArchetype a, FighterSheetSet set)
        {
            arch = a;
            sheets = set;
            baseScale = Mathf.Lerp(0.98f, 1.16f, Mathf.Clamp01((a.heightScale - 0.92f) / 0.28f));

            spritePivot = new GameObject("SpritePivot").transform;
            spritePivot.SetParent(transform, false);

            var bodyGo = new GameObject("SpriteBody");
            bodyGo.transform.SetParent(spritePivot, false);
            bodySr = bodyGo.AddComponent<SpriteRenderer>();
            bodySr.sprite = set.isMultiFrame ? set.idle[0] : set.legacy[L_Idle1];
            bodySr.sortingOrder = 20;
            bodySr.material = new Material(Shader.Find("Sprites/Default"));

            WeaponBase = new GameObject("WeaponBase").transform;
            WeaponBase.SetParent(spritePivot, false);
            WeaponBase.localPosition = new Vector3(0.45f, 1.15f, -0.05f);

            WeaponTip = new GameObject("WeaponTip").transform;
            WeaponTip.SetParent(spritePivot, false);
            WeaponTip.localPosition = new Vector3(1.45f, 1.25f, -0.05f);

            var shGo = new GameObject("GroundShadow2D");
            shGo.transform.SetParent(transform, false);
            shadowSr = shGo.AddComponent<SpriteRenderer>();
            shadowSr.sprite = GetShadowSprite();
            shadowSr.sortingOrder = 5;

            var gGo = new GameObject("GuardHalo2D");
            gGo.transform.SetParent(transform, false);
            gGo.transform.localPosition = new Vector3(0f, 1.12f * baseScale, 0.04f);
            guardSr = gGo.AddComponent<SpriteRenderer>();
            guardSr.sprite = SmashFX.GetOccultSigilSprite() ?? GetHaloSprite();
            guardSr.sortingOrder = 17;
            gGo.SetActive(false);

            var aGo = new GameObject("UltAura2D");
            aGo.transform.SetParent(transform, false);
            aGo.transform.localPosition = new Vector3(0f, 0.22f, 0.06f);
            auraSr = aGo.AddComponent<SpriteRenderer>();
            auraSr.sprite = GetShadowSprite();
            auraSr.sortingOrder = 14;
            aGo.SetActive(false);
        }

        public void TriggerFlash(Color col, float duration)
        {
            flashColor = col;
            flashT = Mathf.Max(flashT, duration);
        }

        static bool IsHeavyMove(in MoveSpec m)
        {
            return m.id == MoveId.Jab3
                || m.id == MoveId.NeutralHeavy
                || m.id == MoveId.SideHeavy
                || m.id == MoveId.UpHeavy
                || m.id == MoveId.DownHeavy
                || m.id == MoveId.DownAir
                || m.id == MoveId.Ultimate
                || m.anim == MoveAnimStyle.HammerSlam
                || m.anim == MoveAnimStyle.HammerOverhead
                || m.anim == MoveAnimStyle.SlashDown;
        }

        public void EvaluateAndRender(
            FighterState state, in MoveSpec activeMove, float stateT, int facing,
            float dt, Vector2 vel, bool hitstop, bool shieldOn, float shield01,
            bool parryWindow, bool superArmor, bool ultReady, float shadowY, float simTime,
            bool grounded = true, float hitstunT = 0f)
        {
            if (facing != 0) curFacing = facing >= 0 ? 1 : -1;

            if (state != FighterState.Attack || activeMove.id != lastMoveId || stateT < lastStateT - 0.02f)
            {
                spawnedSlashForMove = false;
                lastMoveId = state == FighterState.Attack ? activeMove.id : MoveId.None;
            }
            lastStateT = stateT;

            Sprite chosenSprite;
            float sx = baseScale;
            float sy = baseScale;
            float lungeX = 0f;
            float liftY = 0f;
            float tiltZ = 0f;
            Color stateTint = Color.white;
            bool isLying = false;

            if (sheets != null && sheets.isMultiFrame)
            {
                chosenSprite = EvaluateMultiFrame(
                    state, activeMove, stateT, dt, vel, hitstop, parryWindow, simTime, grounded, hitstunT,
                    ref sx, ref sy, ref lungeX, ref liftY, ref tiltZ, ref stateTint, ref isLying);
            }
            else
            {
                chosenSprite = EvaluateLegacy(
                    state, activeMove, stateT, vel, hitstop, simTime, grounded,
                    ref sx, ref sy, ref lungeX, ref liftY, ref tiltZ, ref stateTint, ref isLying);
            }

            if (bodySr && chosenSprite)
                bodySr.sprite = chosenSprite;

            spritePivot.localPosition = new Vector3(lungeX, liftY, 0f);
            spritePivot.localScale = new Vector3(curFacing * sx, sy, 1f);
            spritePivot.localRotation = Quaternion.Euler(0f, 0f, tiltZ);

            if (flashT > 0f) flashT = Mathf.Max(0f, flashT - dt);
            Color tint = stateTint;
            if (superArmor)
                tint = Color.Lerp(tint, new Color(1f, 0.78f, 0.45f, tint.a), 0.42f);
            if (flashT > 0.001f)
            {
                float f = Mathf.Clamp01(flashT / 0.12f);
                Color fc = new Color(flashColor.r, flashColor.g, flashColor.b, tint.a);
                tint = Color.Lerp(tint, fc, f * 0.88f);
            }
            if (bodySr) bodySr.color = tint;

            if (shadowSr)
            {
                float dy = Mathf.Max(0f, transform.position.y - shadowY);
                bool show = dy < 9f;
                shadowSr.gameObject.SetActive(show);
                if (show)
                {
                    shadowSr.transform.position = new Vector3(transform.position.x, shadowY + 0.03f, 0.08f);
                    float baseW = isLying ? 2.95f : 2.15f;
                    float s = Mathf.Lerp(baseW, 0.65f, Mathf.Clamp01(dy / 7f)) * arch.widthScale;
                    shadowSr.transform.localScale = new Vector3(s, s * (isLying ? 0.22f : 0.26f), 1f);
                }
            }

            if (guardSr)
            {
                guardSr.gameObject.SetActive(shieldOn);
                if (shieldOn)
                {
                    bool hasSigil = SmashFX.GetOccultSigilSprite() != null;
                    float mult = hasSigil ? 0.52f : 1.0f;
                    float sc = (parryWindow
                        ? 2.45f + Mathf.Sin(simTime * 34f) * 0.10f
                        : Mathf.Lerp(1.55f, 2.25f, shield01)) * mult;
                    guardSr.transform.localScale = Vector3.one * sc;
                    guardSr.transform.localRotation = Quaternion.Euler(0f, 0f, simTime * (parryWindow ? 120f : 32f));
                    guardSr.color = parryWindow
                        ? new Color(0.96f, 0.78f, 0.30f, 0.85f)
                        : Color.Lerp(new Color(0.75f, 0.14f, 0.10f, 0.52f), new Color(0.72f, 0.56f, 0.32f, 0.48f), shield01);
                }
            }

            if (auraSr)
            {
                auraSr.gameObject.SetActive(ultReady);
                if (ultReady)
                {
                    float pulse = 2.6f + Mathf.Sin(simTime * 7.5f) * 0.25f;
                    auraSr.transform.localScale = new Vector3(pulse, pulse * 0.42f, 1f);
                    auraSr.color = new Color(0.88f, 0.14f, 0.06f, 0.52f + 0.18f * Mathf.Sin(simTime * 9f));
                }
            }
        }

        void ApplyTorsoAnchoredTilt(float tiltDeg, ref float lungeX, ref float liftY, ref float tiltZ)
        {
            tiltZ = tiltDeg;
            float anchorH = 1.02f * baseScale;
            float rad = tiltDeg * Mathf.Deg2Rad;
            lungeX += anchorH * Mathf.Sin(rad);
            liftY += anchorH * (1f - Mathf.Cos(rad));
        }

        void ApplyLyingFlatPose(float stateT, float bounceAmp, ref float sx, ref float sy, ref float lungeX, ref float liftY, ref float tiltZ)
        {
            tiltZ = curFacing * 86f;
            lungeX = curFacing * 0.88f * baseScale;
            liftY = 0.24f * baseScale;
            if (bounceAmp > 0.001f && stateT < 0.14f)
            {
                float b = Mathf.Sin((stateT / 0.14f) * Mathf.PI);
                liftY += b * bounceAmp;
                sy = baseScale * (1f - 0.08f * b);
                sx = baseScale * (1f + 0.06f * b);
            }
        }

        Sprite EvaluateMultiFrame(
            FighterState state, in MoveSpec activeMove, float stateT, float dt,
            Vector2 vel, bool hitstop, bool parryWindow, float simTime, bool grounded, float hitstunT,
            ref float sx, ref float sy, ref float lungeX, ref float liftY, ref float tiltZ,
            ref Color stateTint, ref bool isLying)
        {
            switch (state)
            {
                case FighterState.Idle:
                case FighterState.Turn:
                case FighterState.Victory:
                {
                    if (arch.id == FighterId.Ronin)
                    {
                        // Smooth 6-beat breathing & billowing cloak wave (0->1->2->3->2->1), ZERO sword-angle jump!
                        int idx = RoninIdlePingPong[Mathf.FloorToInt(simTime * 5.2f) % RoninIdlePingPong.Length];
                        return sheets.idle[idx];
                    }
                    else
                    {
                        // Full 8-frame heavy breathing, apron sway & deep exhale loop (0..7)
                        int idx = Mathf.FloorToInt(simTime * 6.0f) % sheets.idle.Length;
                        return sheets.idle[idx];
                    }
                }

                case FighterState.Run:
                {
                    // Pure 8-frame hand-drawn biomechanical run cycle driven by ground velocity!
                    // ZERO artificial vertical bounce (liftY = 0)!
                    int count = sheets.run.Length;
                    float fps = Mathf.Clamp(Mathf.Abs(vel.x) * (count >= 8 ? 1.45f : 1.15f), 10.5f, 16.5f);
                    if (!hitstop)
                        runCyclePhase = (runCyclePhase + dt * fps) % count;
                    int f = Mathf.Clamp(Mathf.FloorToInt(runCyclePhase), 0, count - 1);
                    return sheets.run[f];
                }

                case FighterState.Crouch:
                {
                    sx = baseScale * 1.06f;
                    sy = baseScale * 0.86f;
                    return sheets.jumpFlip[0];
                }

                case FighterState.JumpSquat:
                case FighterState.Land:
                {
                    return sheets.jumpFlip[0];
                }

                case FighterState.AirRise:
                case FighterState.AirFall:
                case FighterState.Respawn:
                {
                    int f;
                    if (vel.y > 4.2f) f = 1;
                    else if (vel.y >= -3.6f) f = 2;
                    else f = 3;
                    tiltZ = -curFacing * Mathf.Clamp(vel.x * 0.45f, -5f, 5f);
                    return sheets.jumpFlip[f];
                }

                case FighterState.AirDoubleJump:
                {
                    // Dedicated 4-frame Forward Somersault Flip (frames 4 -> 5 -> 6 -> 7)!
                    float u = Mathf.Clamp01(stateT / 0.34f);
                    int f = 4 + Mathf.Clamp(Mathf.FloorToInt(u * 4f), 0, 3);
                    return sheets.jumpFlip[f];
                }

                case FighterState.Dodge:
                case FighterState.AirDodge:
                {
                    float u = Mathf.Clamp01(stateT / 0.24f);
                    int f = 4 + Mathf.Clamp(Mathf.FloorToInt(u * 3f), 0, 2);
                    stateTint = new Color(0.86f, 0.88f, 0.96f, 0.78f);
                    return sheets.jumpFlip[f];
                }

                case FighterState.Shield:
                case FighterState.CounterStance:
                {
                    return sheets.guardHit[parryWindow ? 1 : 0];
                }

                case FighterState.Hitstun:
                {
                    int f = stateT < 0.11f ? 2 : 3;
                    float shake = hitstop
                        ? Mathf.Sin(simTime * 105f) * 0.12f
                        : Mathf.Sin(stateT * 46f) * 0.045f * Mathf.Clamp01(1f - stateT * 2.4f);
                    stateTint = new Color(1.0f, 0.78f, 0.76f, 1f);
                    if (!grounded)
                    {
                        if (sheets.knockdown != null && sheets.knockdown.Length >= 4)
                        {
                            // Pure hand-drawn air-juggled / launched sprite!
                            tiltZ = curFacing * Mathf.Clamp((3f - vel.y) * 1.4f, -12f, 14f);
                            lungeX = shake;
                            return sheets.knockdown[0];
                        }
                        // Fallback: tilted airborne recoil
                        float arcDeg = Mathf.Lerp(54f, 84f, Mathf.Clamp01((6f - vel.y) / 14f));
                        ApplyTorsoAnchoredTilt(curFacing * arcDeg, ref lungeX, ref liftY, ref tiltZ);
                        lungeX += shake;
                        return sheets.guardHit[3];
                    }
                    // Grounded stagger recoil: unmistakable leaned-back stunned silhouette
                    lungeX = -curFacing * 0.14f + shake;
                    tiltZ = curFacing * Mathf.Lerp(24f, 15f, Mathf.Clamp01(stateT / 0.35f));
                    return sheets.guardHit[f];
                }

                case FighterState.Launch:
                {
                    float shake = hitstop ? Mathf.Sin(simTime * 110f) * 0.12f : 0f;
                    stateTint = new Color(0.96f, 0.72f, 0.72f, 1f);
                    bool hasKD = sheets.knockdown != null && sheets.knockdown.Length >= 4;
                    if (grounded)
                    {
                        isLying = true;
                        if (hasKD)
                        {
                            lungeX = shake;
                            return sheets.knockdown[1];
                        }
                        ApplyLyingFlatPose(stateT, 0.10f, ref sx, ref sy, ref lungeX, ref liftY, ref tiltZ);
                        lungeX += shake;
                        return sheets.guardHit[3];
                    }
                    if (hasKD)
                    {
                        // Pure hand-drawn launched/juggled tumble pose with gentle velocity-driven pitch!
                        tiltZ = curFacing * Mathf.Clamp((5f - vel.y) * 1.5f, -14f, 18f);
                        lungeX = shake;
                        return sheets.knockdown[0];
                    }
                    // Fallback airborne tumble
                    float rise01 = Mathf.Clamp01((10f - vel.y) / 20f);
                    float tumbleDeg = Mathf.Lerp(56f, 96f, rise01) + Mathf.Sin(stateT * 9f) * 6f;
                    ApplyTorsoAnchoredTilt(curFacing * tumbleDeg, ref lungeX, ref liftY, ref tiltZ);
                    lungeX += shake;
                    return sheets.guardHit[3];
                }

                case FighterState.Knockdown:
                {
                    // Pure hand-drawn floor slam (frame 1) -> lying flat knocked down (frame 2)!
                    isLying = true;
                    bool hasKD = sheets.knockdown != null && sheets.knockdown.Length >= 4;
                    if (stateT < 0.38f)
                    {
                        stateTint = new Color(0.78f, 0.72f, 0.74f, 1f);
                    }
                    else
                    {
                        // Subtle brightening cue once wake-up input is accepted!
                        float pulse = 0.5f + 0.5f * Mathf.Sin(simTime * 18f);
                        stateTint = Color.Lerp(new Color(0.86f, 0.82f, 0.82f, 1f), new Color(1.0f, 0.96f, 0.86f, 1f), pulse);
                    }
                    if (hasKD)
                    {
                        if (stateT < 0.13f)
                        {
                            float b = Mathf.Sin((stateT / 0.13f) * Mathf.PI);
                            liftY = b * 0.08f;
                            sy = baseScale * (1f - 0.07f * b);
                            sx = baseScale * (1f + 0.05f * b);
                            return sheets.knockdown[1];
                        }
                        return sheets.knockdown[2];
                    }
                    ApplyLyingFlatPose(stateT, 0.18f, ref sx, ref sy, ref lungeX, ref liftY, ref tiltZ);
                    return sheets.guardHit[3];
                }

                case FighterState.Getup:
                {
                    // Pure hand-drawn rising push-up (frame 3) -> crouched battle stance (jumpFlip[0])!
                    float u = Mathf.Clamp01(stateT / 0.30f);
                    float ease = u * u * (3f - 2f * u);
                    isLying = u < 0.35f;
                    stateTint = Color.Lerp(new Color(1.0f, 0.92f, 0.70f, 1f), Color.white, ease);
                    if (sheets.knockdown != null && sheets.knockdown.Length >= 4)
                    {
                        sy = baseScale * (0.94f + 0.09f * Mathf.Sin(u * Mathf.PI));
                        return u < 0.58f ? sheets.knockdown[3] : sheets.jumpFlip[0];
                    }
                    tiltZ = curFacing * Mathf.Lerp(86f, 0f, ease);
                    lungeX = curFacing * Mathf.Lerp(0.88f, 0f, ease) * baseScale;
                    liftY = Mathf.Lerp(0.24f, 0f, ease) * baseScale + Mathf.Sin(u * Mathf.PI) * 0.14f;
                    sy = baseScale * (0.90f + 0.14f * Mathf.Sin(u * Mathf.PI));
                    return u < 0.42f ? sheets.guardHit[3] : sheets.jumpFlip[0];
                }

                case FighterState.KO:
                {
                    isLying = true;
                    stateTint = new Color(0.54f, 0.48f, 0.50f, 0.90f);
                    if (sheets.knockdown != null && sheets.knockdown.Length >= 4)
                        return sheets.knockdown[2];
                    ApplyLyingFlatPose(1f, 0f, ref sx, ref sy, ref lungeX, ref liftY, ref tiltZ);
                    tiltZ = curFacing * 88f;
                    return sheets.guardHit[3];
                }

                case FighterState.Attack:
                {
                    bool heavy = IsHeavyMove(activeMove);
                    int rowBase = heavy ? 4 : 0;

                    float st = Mathf.Max(0.05f, activeMove.startup);
                    float act = Mathf.Max(0.08f, activeMove.active);
                    float actMid = st + act * 0.52f;
                    float actEnd = st + act;

                    bool isTeleportMove = (activeMove.flags & (MoveFlags.BackstabBlink | MoveFlags.TeleportUp | MoveFlags.TimeBlink | MoveFlags.TimeRewind)) != 0
                                          || activeMove.anim == MoveAnimStyle.TeleportBurst;

                    if (stateT < st)
                    {
                        float u = Mathf.Clamp01(stateT / st);
                        if (isTeleportMove)
                        {
                            // Unmistakable two-phase teleport windup: gather energy -> stretch & dissolve!
                            bool isChronos = arch.id == FighterId.Chronos;
                            Color chargeCol = isChronos
                                ? new Color(1.0f, 0.86f, 0.34f, 1f)
                                : new Color(0.95f, 0.24f, 0.26f, 1f);
                            Color dissolveCol = isChronos
                                ? new Color(0.96f, 0.78f, 0.30f, 0.20f)
                                : new Color(0.20f, 0.06f, 0.12f, 0.18f);
                            if (u < 0.44f)
                            {
                                float t1 = u / 0.44f;
                                lungeX = -curFacing * 0.14f * t1 + Mathf.Sin(stateT * 58f) * 0.055f;
                                tiltZ = curFacing * 15f * t1;
                                sx = baseScale * Mathf.Lerp(1.0f, 1.12f, t1);
                                sy = baseScale * Mathf.Lerp(1.0f, 0.88f, t1);
                                stateTint = Color.Lerp(Color.white, chargeCol, t1 * 0.85f);
                                return sheets.guardHit[0];
                            }
                            else
                            {
                                float t2 = Mathf.Clamp01((u - 0.44f) / 0.56f);
                                float ease = t2 * t2;
                                sx = baseScale * Mathf.Lerp(1.05f, 0.14f, ease);
                                sy = baseScale * Mathf.Lerp(0.94f, 1.48f, ease);
                                liftY = 0.28f * ease;
                                tiltZ = curFacing * Mathf.Lerp(15f, 4f, ease);
                                lungeX = Mathf.Sin(stateT * 72f) * 0.045f * (1f - ease);
                                stateTint = Color.Lerp(chargeCol, dissolveCol, ease);
                                return sheets.attacks[rowBase + 0];
                            }
                        }
                        lungeX = -curFacing * 0.14f * u;
                        return sheets.attacks[rowBase + 0];
                    }
                    else if (stateT < actMid)
                    {
                        lungeX = curFacing * (heavy ? 0.28f : 0.22f);
                        if (isTeleportMove)
                        {
                            float pop = Mathf.Clamp01((stateT - st) / 0.08f);
                            sx = baseScale * Mathf.Lerp(1.26f, 1.0f, pop);
                            sy = baseScale * Mathf.Lerp(0.84f, 1.0f, pop);
                            Color popCol = arch.id == FighterId.Chronos
                                ? new Color(1.0f, 0.90f, 0.45f, 1f)
                                : new Color(1.0f, 0.55f, 0.55f, 1f);
                            stateTint = Color.Lerp(popCol, Color.white, pop);
                        }
                        if (!spawnedSlashForMove)
                        {
                            spawnedSlashForMove = true;
                            Vector2 slashPos = new Vector2(transform.position.x + curFacing * 1.15f, transform.position.y + 1.18f);
                            SmashFX.I?.SpawnInkSlash(slashPos, curFacing, heavy || isTeleportMove, arch.id);
                        }
                        return sheets.attacks[rowBase + 1];
                    }
                    else if (stateT <= actEnd)
                    {
                        lungeX = curFacing * (heavy ? 0.24f : 0.18f);
                        return sheets.attacks[rowBase + 2];
                    }
                    else
                    {
                        float rec = Mathf.Max(0.08f, activeMove.recovery);
                        float u = Mathf.Clamp01((stateT - actEnd) / rec);
                        lungeX = curFacing * 0.14f * (1f - u);
                        return sheets.attacks[rowBase + 3];
                    }
                }

                default:
                    return sheets.idle[0];
            }
        }

        Sprite EvaluateLegacy(
            FighterState state, in MoveSpec activeMove, float stateT,
            Vector2 vel, bool hitstop, float simTime, bool grounded,
            ref float sx, ref float sy, ref float lungeX, ref float liftY, ref float tiltZ,
            ref Color stateTint, ref bool isLying)
        {
            int frameIdx = L_Idle1;
            switch (state)
            {
                case FighterState.Idle:
                    frameIdx = (Mathf.FloorToInt(simTime * 2.6f) % 2 == 0) ? L_Idle1 : L_Idle2;
                    break;
                case FighterState.Run:
                    float strideRate = Mathf.Clamp(Mathf.Abs(vel.x) * 1.05f, 6.5f, 12.5f);
                    frameIdx = (Mathf.FloorToInt(simTime * strideRate) % 2 == 0) ? L_Run1 : L_Run2;
                    break;
                case FighterState.Crouch:
                    sy = baseScale * 0.86f;
                    frameIdx = L_Idle2;
                    break;
                case FighterState.JumpSquat:
                    frameIdx = L_Idle2;
                    break;
                case FighterState.AirRise:
                case FighterState.AirFall:
                case FighterState.AirDoubleJump:
                    frameIdx = L_Jump;
                    break;
                case FighterState.Shield:
                case FighterState.CounterStance:
                    frameIdx = L_HitGuard;
                    break;
                case FighterState.Hitstun:
                    frameIdx = L_HitGuard;
                    if (!grounded) ApplyTorsoAnchoredTilt(curFacing * 68f, ref lungeX, ref liftY, ref tiltZ);
                    else tiltZ = curFacing * 20f;
                    break;
                case FighterState.Launch:
                    frameIdx = L_HitGuard;
                    if (grounded) { isLying = true; ApplyLyingFlatPose(stateT, 0.10f, ref sx, ref sy, ref lungeX, ref liftY, ref tiltZ); }
                    else ApplyTorsoAnchoredTilt(curFacing * 78f, ref lungeX, ref liftY, ref tiltZ);
                    break;
                case FighterState.Knockdown:
                case FighterState.KO:
                    frameIdx = L_HitGuard;
                    isLying = true;
                    ApplyLyingFlatPose(stateT, state == FighterState.Knockdown ? 0.16f : 0f, ref sx, ref sy, ref lungeX, ref liftY, ref tiltZ);
                    break;
                case FighterState.Getup:
                    frameIdx = L_Idle2;
                    float u = Mathf.Clamp01(stateT / 0.30f);
                    tiltZ = curFacing * Mathf.Lerp(86f, 0f, u);
                    lungeX = curFacing * Mathf.Lerp(0.88f, 0f, u) * baseScale;
                    liftY = Mathf.Lerp(0.24f, 0f, u) * baseScale;
                    break;
                case FighterState.Attack:
                    bool heavy = IsHeavyMove(activeMove);
                    float st = Mathf.Max(0.05f, activeMove.startup);
                    frameIdx = stateT < st ? (heavy ? L_Jump : L_Idle2) : (heavy ? L_Heavy : L_Slash);
                    break;
            }
            return sheets.legacy[frameIdx];
        }
    }
}
