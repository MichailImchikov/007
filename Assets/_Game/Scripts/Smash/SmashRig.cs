using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace FPS.Smash
{
    /// <summary>
    /// Stylized 3D articulated 2.5D fighter rig with analytical 2-bone IK limbs,
    /// distinct character silhouette/weapon/armor geometry, verlet secondary motion
    /// (scarf, cape, ribbons, orbiting orbs), energy shield bubble, hit-flash, and
    /// real-time 3D weapon smear ribbon.
    /// </summary>
    public class SmashRig : MonoBehaviour
    {
        public FighterArchetype Arch { get; private set; }
        public Color SlotColor { get; private set; }

        public Transform modelRoot;
        public Transform pelvis, spine, chest, neck, head;
        public Transform lShoulder, lUpperArm, lForearm, lHand;
        public Transform rShoulder, rUpperArm, rForearm, rHand;
        public Transform lThigh, lShin, lFoot;
        public Transform rThigh, rShin, rFoot;

        public Transform weaponPivot;
        public Transform weaponTip;
        public Transform weaponBase;
        public Transform shieldBubble;
        public Transform ultAuraRing;
        public Transform groundShadow;
        Transform wingL, wingR;
        SmashSkinnedRig skinnedRig;
        Smash2DSpriteRig spriteRig;
        public bool IsSkinned => skinnedRig != null;
        public bool IsSprite2D => spriteRig != null;

        FighterState cachedState;
        MoveSpec cachedMove;
        float cachedStateT;
        bool cachedHitstop;
        bool cachedGrounded = true;
        float cachedHitstunT;

        public float ArmLen { get; private set; } = 0.56f;
        public float LegLen { get; private set; } = 0.84f;
        public float StandHip { get; private set; } = 0.92f;

        readonly List<Renderer> bodyRenderers = new List<Renderer>();
        readonly List<Color> baseColors = new List<Color>();
        readonly List<Color> baseEmissions = new List<Color>();
        readonly List<Transform> orbs = new List<Transform>();
        readonly List<ClothRibbon> cloths = new List<ClothRibbon>();

        MaterialPropertyBlock mpb;
        Material shieldMat, auraMat, smearMat;
        Mesh smearMesh;
        MeshFilter smearFilter;
        MeshRenderer smearRenderer;
        readonly List<(Vector3 tip, Vector3 root, float alpha)> smearSamples = new List<(Vector3, Vector3, float)>(24);
        const int MaxSmearSamples = 14;

        float flashT, armorGlow, ultGlow;
        Color flashColor = Color.white;
        float visualYaw = 76f;
        Vector3 prevWorldPos;
        bool initializedPos;

        class ClothRibbon
        {
            public Transform anchor;
            public Transform[] segs;
            public Vector3[] worldPos;
            public Vector3[] prevPos;
            public float segLen;
            public Vector3 localOffset;
            public float gravity;
            public float drag;
        }

        // ------------------------------------------------------------------ construction

        public static SmashRig Build(FighterArchetype arch, Color slotColor, Transform parent = null)
        {
            var go = new GameObject("SmashRig_" + arch.name);
            if (parent) go.transform.SetParent(parent, false);
            var rig = go.AddComponent<SmashRig>();
            rig.Construct(arch, slotColor);
            return rig;
        }

        void Construct(FighterArchetype arch, Color slotColor)
        {
            Arch = arch;
            SlotColor = slotColor;
            mpb = new MaterialPropertyBlock();

            float h = arch.heightScale;
            float w = arch.widthScale * 1.12f;
            float lt = arch.limbThickness * 1.18f;

            LegLen = 0.82f * h;
            ArmLen = 0.56f * h;
            StandHip = LegLen * 0.98f + 0.08f * h;

            modelRoot = Child(transform, "ModelRoot", Vector3.zero);

            // Prefer Dark Fantasy 2D frame-by-frame gothic sprite rig when available!
            spriteRig = Smash2DSpriteRig.TryCreate(arch, modelRoot);
            if (spriteRig != null)
            {
                weaponTip = spriteRig.WeaponTip;
                weaponBase = spriteRig.WeaponBase;
                return;
            }

            // Prefer custom Blender-authored rigged & animated 3D fighter model when present in Resources
            skinnedRig = SmashSkinnedRig.TryCreate(arch, modelRoot);
            if (skinnedRig != null)
            {
                weaponTip = skinnedRig.WeaponTip;
                weaponBase = skinnedRig.WeaponBase;
                BuildEffects(arch, slotColor);
                CacheRenderers();
                return;
            }

            var matPrimary = MakeMat(arch.primaryColor, 0.25f, 0.45f);
            var matSecondary = MakeMat(arch.secondaryColor, 0.35f, 0.55f);
            var matAccent = MakeMat(arch.accentColor, 0.1f, 0.8f, arch.accentColor * 2.1f);
            var matDark = MakeMat(arch.primaryColor * 0.48f, 0.3f, 0.35f);
            var matSlot = MakeMat(slotColor, 0.2f, 0.7f, slotColor * 1.4f);
            var matSkin = MakeMat(arch.skinColor, 0.05f, 0.28f);

            // Pelvis & Torso
            pelvis = Child(modelRoot, "Pelvis", new Vector3(0f, StandHip, 0f));
            Part(PrimitiveType.Cube, pelvis, "PelvisBlock", new Vector3(0f, 0f, 0f), new Vector3(0.30f * w, 0.16f * h, 0.22f * w), matDark);
            Part(PrimitiveType.Cube, pelvis, "Belt", new Vector3(0f, 0.05f * h, 0f), new Vector3(0.33f * w, 0.06f * h, 0.25f * w), matSecondary);
            Part(PrimitiveType.Cube, pelvis, "BeltCore", new Vector3(0f, 0.05f * h, 0.13f * w), new Vector3(0.08f * w, 0.065f * h, 0.03f), matSlot);

            spine = Child(pelvis, "Spine", new Vector3(0f, 0.12f * h, 0f));
            Part(PrimitiveType.Cylinder, spine, "Abdomen", new Vector3(0f, 0.08f * h, 0f), new Vector3(0.24f * w, 0.10f * h, 0.19f * w), matDark);

            chest = Child(spine, "Chest", new Vector3(0f, 0.18f * h, 0f));
            Part(PrimitiveType.Cube, chest, "TorsoCore", new Vector3(0f, 0.14f * h, 0f), new Vector3(0.38f * w, 0.30f * h, 0.25f * w), matPrimary);
            Part(PrimitiveType.Cube, chest, "ChestPlate", new Vector3(0f, 0.17f * h, 0.04f * w), new Vector3(0.41f * w, 0.20f * h, 0.22f * w), matSecondary);
            Part(PrimitiveType.Cube, chest, "ChestGlow", new Vector3(0f, 0.17f * h, 0.155f * w), new Vector3(0.14f * w, 0.06f * h, 0.025f), matAccent);

            // Character-specific torso silhouettes
            if (arch.hasPauldrons)
            {
                Part(PrimitiveType.Sphere, chest, "LPauldron", new Vector3(-0.30f * w, 0.25f * h, 0f), new Vector3(0.26f * w, 0.22f * h, 0.26f * w), matSecondary);
                Part(PrimitiveType.Sphere, chest, "RPauldron", new Vector3(0.30f * w, 0.25f * h, 0f), new Vector3(0.26f * w, 0.22f * h, 0.26f * w), matSecondary);
                Part(PrimitiveType.Cube, chest, "JetPack", new Vector3(0f, 0.15f * h, -0.19f * w), new Vector3(0.32f * w, 0.28f * h, 0.16f * w), matDark);
                Part(PrimitiveType.Cylinder, chest, "ThrusterL", new Vector3(-0.11f * w, 0.02f * h, -0.22f * w), new Vector3(0.09f * w, 0.08f * h, 0.09f * w), matAccent);
                Part(PrimitiveType.Cylinder, chest, "ThrusterR", new Vector3(0.11f * w, 0.02f * h, -0.22f * w), new Vector3(0.09f * w, 0.08f * h, 0.09f * w), matAccent);
            }
            if (arch.id == FighterId.Ronin)
            {
                // Armored shoulder plates + collar + back scabbard
                Part(PrimitiveType.Cube, chest, "LGuard", new Vector3(-0.24f * w, 0.24f * h, 0f), new Vector3(0.14f * w, 0.12f * h, 0.22f * w), matSecondary, new Vector3(0f, 0f, 18f));
                Part(PrimitiveType.Cube, chest, "RGuard", new Vector3(0.24f * w, 0.24f * h, 0f), new Vector3(0.14f * w, 0.12f * h, 0.22f * w), matSecondary, new Vector3(0f, 0f, -18f));
                Part(PrimitiveType.Cube, pelvis, "Scabbard", new Vector3(-0.18f * w, -0.02f * h, -0.12f * w), new Vector3(0.04f, 0.06f, 0.92f * h), matDark, new Vector3(-18f, 8f, 0f));
            }

            // Neck & Head
            neck = Child(chest, "Neck", new Vector3(0f, 0.30f * h, 0f));
            Part(PrimitiveType.Cylinder, neck, "NeckCyl", new Vector3(0f, 0.04f * h, 0f), new Vector3(0.11f * w, 0.05f * h, 0.11f * w), matDark);

            head = Child(neck, "Head", new Vector3(0f, 0.08f * h, 0f));
            float hs = arch.headScale * h;
            BuildHead(arch, head, hs, matPrimary, matSecondary, matAccent, matDark, matSkin, matSlot);

            // Arms
            float shX = 0.24f * w;
            float shY = 0.24f * h;
            float uaLen = ArmLen * 0.50f;
            float faLen = ArmLen * 0.50f;

            lShoulder = Child(chest, "LShoulder", new Vector3(-shX, shY, 0f));
            BuildArm(lShoulder, out lUpperArm, out lForearm, out lHand, uaLen, faLen, lt, matPrimary, matSecondary, matAccent, matDark, arch.weapon == WeaponKind.ShockGauntlets);

            rShoulder = Child(chest, "RShoulder", new Vector3(shX, shY, 0f));
            BuildArm(rShoulder, out rUpperArm, out rForearm, out rHand, uaLen, faLen, lt, matPrimary, matSecondary, matAccent, matDark, arch.weapon == WeaponKind.ShockGauntlets);

            // Legs
            float hipX = 0.125f * w;
            float thLen = LegLen * 0.51f;
            float shLen = LegLen * 0.49f;

            BuildLeg(pelvis, "L", new Vector3(-hipX, -0.04f * h, 0f), out lThigh, out lShin, out lFoot, thLen, shLen, lt, matPrimary, matSecondary, matAccent, matDark, arch.weapon == WeaponKind.ShockGauntlets);
            BuildLeg(pelvis, "R", new Vector3(hipX, -0.04f * h, 0f), out rThigh, out rShin, out rFoot, thLen, shLen, lt, matPrimary, matSecondary, matAccent, matDark, arch.weapon == WeaponKind.ShockGauntlets);

            // Weapon
            BuildWeapon(arch, matPrimary, matSecondary, matAccent, matDark);

            // Secondary motion: Scarf / Cape / Ribbons / Orbiting Orbs
            if (arch.hasScarf)
            {
                BuildClothRibbon(chest, "Scarf", new Vector3(0f, 0.27f * h, -0.14f * w), 6, 0.16f * h, new Vector3(0.14f, 0.035f, 0.16f), matSecondary, 7.5f, 0.90f);
                Part(PrimitiveType.Cylinder, neck, "ScarfCollar", new Vector3(0f, 0.03f * h, 0f), new Vector3(0.22f * w, 0.06f * h, 0.22f * w), matSecondary);
            }
            if (arch.hasCape)
            {
                BuildClothRibbon(chest, "CapeCenter", new Vector3(0f, 0.26f * h, -0.16f * w), 6, 0.18f * h, new Vector3(0.36f * w, 0.03f, 0.19f), matPrimary, 9.5f, 0.88f);
                BuildClothRibbon(chest, "CapeTrim", new Vector3(0f, 0.26f * h, -0.18f * w), 6, 0.18f * h, new Vector3(0.12f * w, 0.032f, 0.19f), matSecondary, 9.0f, 0.88f);
            }
            if (arch.hasRibbons)
            {
                BuildClothRibbon(head, "RibbonL", new Vector3(-0.07f, 0.08f * hs, -0.11f), 5, 0.15f * h, new Vector3(0.055f, 0.025f, 0.15f), matAccent, 4.5f, 0.91f);
                BuildClothRibbon(head, "RibbonR", new Vector3(0.07f, 0.08f * hs, -0.11f), 5, 0.15f * h, new Vector3(0.055f, 0.025f, 0.15f), matSecondary, 4.8f, 0.91f);
            }
            if (arch.hasOrbs)
            {
                for (int i = 0; i < 3; i++)
                {
                    var o = Part(PrimitiveType.Sphere, modelRoot, "ArcaneOrb_" + i, new Vector3(0f, 1.3f, 0f), Vector3.one * 0.14f, i == 0 ? matAccent : matSecondary);
                    orbs.Add(o);
                }
            }
            if (arch.hasWings)
            {
                wingL = Child(chest, "WingL", new Vector3(-0.14f * w, 0.24f * h, -0.15f * w));
                wingR = Child(chest, "WingR", new Vector3(0.14f * w, 0.24f * h, -0.15f * w));
                for (int f = 0; f < 3; f++)
                {
                    float len = (0.72f - f * 0.14f) * h;
                    float ang = 20f + f * 18f;
                    Part(PrimitiveType.Cube, wingL, "FeatherL_" + f, new Vector3(-len * 0.52f, (0.18f - f * 0.12f) * h, -0.10f * f), new Vector3(len, 0.085f * h, 0.04f), f == 0 ? matSecondary : matAccent, new Vector3(0f, 18f, ang));
                    Part(PrimitiveType.Cube, wingR, "FeatherR_" + f, new Vector3(len * 0.52f, (0.18f - f * 0.12f) * h, -0.10f * f), new Vector3(len, 0.085f * h, 0.04f), f == 0 ? matSecondary : matAccent, new Vector3(0f, -18f, -ang));
                }
            }

            // Shield bubble, Ultimate ready aura, Ground shadow & 3D weapon smear trail
            BuildEffects(arch, slotColor);
            CacheRenderers();
        }

        void BuildHead(FighterArchetype arch, Transform headT, float hs, Material mPri, Material mSec, Material mAcc, Material mDark, Material mSkin, Material mSlot)
        {
            if (arch.id == FighterId.Ronin)
            {
                // Sleek cyber-samurai helmet + wide glowing visor + kabuto crest
                Part(PrimitiveType.Sphere, headT, "Helmet", new Vector3(0f, 0.12f * hs, 0f), new Vector3(0.24f, 0.26f, 0.26f) * hs, mPri);
                Part(PrimitiveType.Cube, headT, "Visor", new Vector3(0f, 0.12f * hs, 0.11f * hs), new Vector3(0.22f, 0.07f, 0.09f) * hs, mAcc);
                Part(PrimitiveType.Cube, headT, "JawGuard", new Vector3(0f, 0.04f * hs, 0.08f * hs), new Vector3(0.18f, 0.08f, 0.12f) * hs, mDark);
                // Kabuto V-crest horns
                Part(PrimitiveType.Cube, headT, "HornL", new Vector3(-0.08f * hs, 0.25f * hs, 0.08f * hs), new Vector3(0.03f, 0.18f, 0.04f) * hs, mSec, new Vector3(12f, 0f, 34f));
                Part(PrimitiveType.Cube, headT, "HornR", new Vector3(0.08f * hs, 0.25f * hs, 0.08f * hs), new Vector3(0.03f, 0.18f, 0.04f) * hs, mSec, new Vector3(12f, 0f, -34f));
            }
            else if (arch.id == FighterId.Titan)
            {
                // Heavy armored juggernaut helm with fierce glowing slit
                Part(PrimitiveType.Cube, headT, "HeavyHelm", new Vector3(0f, 0.12f * hs, 0f), new Vector3(0.26f, 0.25f, 0.27f) * hs, mPri);
                Part(PrimitiveType.Cube, headT, "BrowRidge", new Vector3(0f, 0.20f * hs, 0.04f * hs), new Vector3(0.29f, 0.08f, 0.24f) * hs, mSec);
                Part(PrimitiveType.Cube, headT, "VisorSlit", new Vector3(0f, 0.13f * hs, 0.13f * hs), new Vector3(0.20f, 0.045f, 0.04f) * hs, mAcc);
                Part(PrimitiveType.Cube, headT, "ChinPlate", new Vector3(0f, 0.04f * hs, 0.10f * hs), new Vector3(0.22f, 0.09f, 0.10f) * hs, mDark);
            }
            else if (arch.id == FighterId.Spark)
            {
                // Dynamic street-fighter goggles + spiky stylized silhouette
                Part(PrimitiveType.Sphere, headT, "HeadBase", new Vector3(0f, 0.12f * hs, 0f), new Vector3(0.23f, 0.24f, 0.24f) * hs, mSkin);
                Part(PrimitiveType.Cube, headT, "HairMain", new Vector3(0f, 0.21f * hs, -0.02f * hs), new Vector3(0.25f, 0.12f, 0.25f) * hs, mPri, new Vector3(-12f, 0f, 0f));
                Part(PrimitiveType.Cube, headT, "HairSpike1", new Vector3(0f, 0.27f * hs, -0.09f * hs), new Vector3(0.14f, 0.11f, 0.18f) * hs, mSec, new Vector3(-28f, 0f, 0f));
                Part(PrimitiveType.Cube, headT, "Goggles", new Vector3(0f, 0.15f * hs, 0.10f * hs), new Vector3(0.24f, 0.075f, 0.08f) * hs, mAcc);
            }
            else if (arch.id == FighterId.Phantom)
            {
                // Phantom: spectral dark cowl + glowing neon skull visor + twin reaper horns
                Part(PrimitiveType.Sphere, headT, "SkullBase", new Vector3(0f, 0.12f * hs, 0.02f * hs), new Vector3(0.21f, 0.24f, 0.22f) * hs, mDark);
                Part(PrimitiveType.Cube, headT, "ReaperHood", new Vector3(0f, 0.16f * hs, -0.04f * hs), new Vector3(0.28f, 0.27f, 0.28f) * hs, mPri, new Vector3(-12f, 0f, 0f));
                Part(PrimitiveType.Cube, headT, "SkullMask", new Vector3(0f, 0.10f * hs, 0.11f * hs), new Vector3(0.18f, 0.14f, 0.06f) * hs, mSkin);
                Part(PrimitiveType.Sphere, headT, "EyeL", new Vector3(-0.045f * hs, 0.13f * hs, 0.14f * hs), Vector3.one * (0.045f * hs), mAcc);
                Part(PrimitiveType.Sphere, headT, "EyeR", new Vector3(0.045f * hs, 0.13f * hs, 0.14f * hs), Vector3.one * (0.045f * hs), mAcc);
                Part(PrimitiveType.Cube, headT, "SpikeL", new Vector3(-0.11f * hs, 0.26f * hs, -0.02f * hs), new Vector3(0.04f, 0.20f, 0.05f) * hs, mSec, new Vector3(-16f, 0f, 22f));
                Part(PrimitiveType.Cube, headT, "SpikeR", new Vector3(0.11f * hs, 0.26f * hs, -0.02f * hs), new Vector3(0.04f, 0.20f, 0.05f) * hs, mSec, new Vector3(-16f, 0f, -22f));
            }
            else if (arch.id == FighterId.Valkyrie)
            {
                // Valkyrie: radiant white-gold winged battle helm + cyan visor + crest
                Part(PrimitiveType.Sphere, headT, "ValkHelm", new Vector3(0f, 0.12f * hs, 0f), new Vector3(0.24f, 0.26f, 0.25f) * hs, mPri);
                Part(PrimitiveType.Cube, headT, "Visor", new Vector3(0f, 0.12f * hs, 0.11f * hs), new Vector3(0.21f, 0.065f, 0.08f) * hs, mAcc);
                Part(PrimitiveType.Cube, headT, "GoldCrest", new Vector3(0f, 0.25f * hs, 0f), new Vector3(0.05f, 0.14f, 0.28f) * hs, mSec);
                Part(PrimitiveType.Cube, headT, "HelmWingL", new Vector3(-0.15f * hs, 0.18f * hs, -0.04f * hs), new Vector3(0.16f, 0.08f, 0.04f) * hs, mSec, new Vector3(0f, 22f, 28f));
                Part(PrimitiveType.Cube, headT, "HelmWingR", new Vector3(0.15f * hs, 0.18f * hs, -0.04f * hs), new Vector3(0.16f, 0.08f, 0.04f) * hs, mSec, new Vector3(0f, -22f, -28f));
            }
            else if (arch.id == FighterId.Pyro)
            {
                // Pyro: industrial hazmat gas-mask helm with twin glowing molten lenses & canisters
                Part(PrimitiveType.Sphere, headT, "HazmatDome", new Vector3(0f, 0.13f * hs, 0f), new Vector3(0.26f, 0.26f, 0.27f) * hs, mPri);
                Part(PrimitiveType.Cylinder, headT, "LensL", new Vector3(-0.06f * hs, 0.13f * hs, 0.12f * hs), new Vector3(0.075f, 0.04f, 0.075f) * hs, mAcc, new Vector3(90f, 0f, 0f));
                Part(PrimitiveType.Cylinder, headT, "LensR", new Vector3(0.06f * hs, 0.13f * hs, 0.12f * hs), new Vector3(0.075f, 0.04f, 0.075f) * hs, mAcc, new Vector3(90f, 0f, 0f));
                Part(PrimitiveType.Cylinder, headT, "Respirator", new Vector3(0f, 0.04f * hs, 0.13f * hs), new Vector3(0.14f, 0.08f, 0.12f) * hs, mSec, new Vector3(72f, 0f, 0f));
                Part(PrimitiveType.Cube, headT, "MohawkVent", new Vector3(0f, 0.26f * hs, -0.01f * hs), new Vector3(0.06f, 0.09f, 0.22f) * hs, mSec);
            }
            else if (arch.id == FighterId.Frost)
            {
                // Frost: glacial crowned ice-knight helmet with sharp frost spire crown
                Part(PrimitiveType.Cube, headT, "CryoHelm", new Vector3(0f, 0.13f * hs, 0f), new Vector3(0.24f, 0.26f, 0.25f) * hs, mPri);
                Part(PrimitiveType.Cube, headT, "IceVisor", new Vector3(0f, 0.13f * hs, 0.12f * hs), new Vector3(0.21f, 0.06f, 0.05f) * hs, mAcc);
                Part(PrimitiveType.Cube, headT, "CrownC", new Vector3(0f, 0.29f * hs, 0.05f * hs), new Vector3(0.045f, 0.18f, 0.045f) * hs, mAcc);
                Part(PrimitiveType.Cube, headT, "CrownL", new Vector3(-0.09f * hs, 0.25f * hs, 0.02f * hs), new Vector3(0.04f, 0.14f, 0.04f) * hs, mSec, new Vector3(0f, 0f, 22f));
                Part(PrimitiveType.Cube, headT, "CrownR", new Vector3(0.09f * hs, 0.25f * hs, 0.02f * hs), new Vector3(0.04f, 0.14f, 0.04f) * hs, mSec, new Vector3(0f, 0f, -22f));
            }
            else if (arch.id == FighterId.Vector)
            {
                // Vector: stealth sniper recon helm with glowing lime targeting monocle & antenna
                Part(PrimitiveType.Sphere, headT, "ReconHelm", new Vector3(0f, 0.12f * hs, 0f), new Vector3(0.23f, 0.25f, 0.25f) * hs, mPri);
                Part(PrimitiveType.Cube, headT, "ReconMask", new Vector3(0f, 0.06f * hs, 0.09f * hs), new Vector3(0.19f, 0.10f, 0.11f) * hs, mDark);
                Part(PrimitiveType.Cube, headT, "TargetVisor", new Vector3(0.04f * hs, 0.14f * hs, 0.12f * hs), new Vector3(0.14f, 0.06f, 0.06f) * hs, mAcc);
                Part(PrimitiveType.Cylinder, headT, "CommsAnt", new Vector3(-0.12f * hs, 0.22f * hs, -0.02f * hs), new Vector3(0.02f, 0.16f, 0.02f) * hs, mSec);
            }
            else if (arch.id == FighterId.Chronos)
            {
                // Chronos: regal clockwork sentinel mask + golden spinning halo ring behind head
                Part(PrimitiveType.Sphere, headT, "ChronoHead", new Vector3(0f, 0.12f * hs, 0f), new Vector3(0.22f, 0.25f, 0.23f) * hs, mPri);
                Part(PrimitiveType.Cube, headT, "GoldMask", new Vector3(0f, 0.12f * hs, 0.11f * hs), new Vector3(0.18f, 0.18f, 0.05f) * hs, mSec);
                Part(PrimitiveType.Cube, headT, "TimeSlit", new Vector3(0f, 0.14f * hs, 0.14f * hs), new Vector3(0.15f, 0.035f, 0.03f) * hs, mAcc);
                Part(PrimitiveType.Cylinder, headT, "ClockHalo", new Vector3(0f, 0.18f * hs, -0.14f * hs), new Vector3(0.42f, 0.02f, 0.42f) * hs, mSec, new Vector3(90f, 0f, 0f));
            }
            else if (arch.id == FighterId.Berserk)
            {
                // Berserk: fierce horned cyber-minotaur helm with burning ember visor
                Part(PrimitiveType.Cube, headT, "BerserkHelm", new Vector3(0f, 0.13f * hs, 0f), new Vector3(0.25f, 0.25f, 0.26f) * hs, mPri);
                Part(PrimitiveType.Cube, headT, "RageVisor", new Vector3(0f, 0.13f * hs, 0.13f * hs), new Vector3(0.21f, 0.055f, 0.04f) * hs, mAcc);
                Part(PrimitiveType.Cube, headT, "BullHornL", new Vector3(-0.15f * hs, 0.22f * hs, 0.06f * hs), new Vector3(0.055f, 0.22f, 0.055f) * hs, mSec, new Vector3(24f, 0f, 52f));
                Part(PrimitiveType.Cube, headT, "BullHornR", new Vector3(0.15f * hs, 0.22f * hs, 0.06f * hs), new Vector3(0.055f, 0.22f, 0.055f) * hs, mSec, new Vector3(24f, 0f, -52f));
            }
            else
            {
                // Arcanus: Mystical technomage hood + glowing eyes + floating halo crown
                Part(PrimitiveType.Sphere, headT, "HoodInner", new Vector3(0f, 0.12f * hs, 0f), new Vector3(0.21f, 0.23f, 0.21f) * hs, mDark);
                Part(PrimitiveType.Cube, headT, "HoodOuter", new Vector3(0f, 0.15f * hs, -0.03f * hs), new Vector3(0.28f, 0.27f, 0.28f) * hs, mPri, new Vector3(-10f, 0f, 0f));
                Part(PrimitiveType.Cube, headT, "HoodPeak", new Vector3(0f, 0.25f * hs, -0.14f * hs), new Vector3(0.18f, 0.16f, 0.20f) * hs, mPri, new Vector3(-34f, 0f, 0f));
                Part(PrimitiveType.Sphere, headT, "EyeL", new Vector3(-0.045f * hs, 0.12f * hs, 0.10f * hs), Vector3.one * (0.042f * hs), mAcc);
                Part(PrimitiveType.Sphere, headT, "EyeR", new Vector3(0.045f * hs, 0.12f * hs, 0.10f * hs), Vector3.one * (0.042f * hs), mAcc);
                Part(PrimitiveType.Cylinder, headT, "CrownHalo", new Vector3(0f, 0.30f * hs, -0.02f * hs), new Vector3(0.26f * hs, 0.018f * hs, 0.26f * hs), mSlot);
            }
        }

        void BuildArm(Transform shoulder, out Transform upper, out Transform fore, out Transform hand,
                      float uaLen, float faLen, float lt, Material mPri, Material mSec, Material mAcc, Material mDark, bool gauntlets)
        {
            upper = Child(shoulder, "UpperArm", Vector3.zero);
            Part(PrimitiveType.Capsule, upper, "UpperMesh", new Vector3(0f, -uaLen * 0.5f, 0f), new Vector3(0.11f * lt, uaLen * 0.52f, 0.11f * lt), mPri);
            Part(PrimitiveType.Sphere, upper, "ShoulderJoint", Vector3.zero, Vector3.one * (0.12f * lt), mDark);

            fore = Child(upper, "Forearm", new Vector3(0f, -uaLen, 0f));
            Part(PrimitiveType.Sphere, fore, "ElbowJoint", Vector3.zero, Vector3.one * (0.10f * lt), mDark);
            float faRad = gauntlets ? 0.145f * lt : 0.105f * lt;
            Part(PrimitiveType.Capsule, fore, "ForeMesh", new Vector3(0f, -faLen * 0.5f, 0f), new Vector3(faRad, faLen * 0.52f, faRad), gauntlets ? mSec : mPri);

            hand = Child(fore, "Hand", new Vector3(0f, -faLen, 0f));
            if (gauntlets)
            {
                Part(PrimitiveType.Cube, hand, "GauntletFist", new Vector3(0f, -0.04f, 0.02f), new Vector3(0.17f, 0.18f, 0.19f) * lt, mSec);
                Part(PrimitiveType.Cube, hand, "GauntletGlow", new Vector3(0f, -0.04f, 0.09f), new Vector3(0.15f, 0.06f, 0.07f) * lt, mAcc);
            }
            else
            {
                Part(PrimitiveType.Sphere, hand, "HandMesh", new Vector3(0f, -0.03f, 0f), new Vector3(0.11f, 0.13f, 0.11f) * lt, mDark);
            }
        }

        void BuildLeg(Transform parent, string side, Vector3 localPos, out Transform thigh, out Transform shin, out Transform foot,
                      float thLen, float shLen, float lt, Material mPri, Material mSec, Material mAcc, Material mDark, bool powerBoots)
        {
            thigh = Child(parent, side + "Thigh", localPos);
            Part(PrimitiveType.Capsule, thigh, "ThighMesh", new Vector3(0f, -thLen * 0.5f, 0f), new Vector3(0.145f * lt, thLen * 0.54f, 0.145f * lt), mPri);

            shin = Child(thigh, side + "Shin", new Vector3(0f, -thLen, 0f));
            Part(PrimitiveType.Sphere, shin, "Knee", Vector3.zero, Vector3.one * (0.125f * lt), mSec);
            Part(PrimitiveType.Capsule, shin, "ShinMesh", new Vector3(0f, -shLen * 0.5f, 0f), new Vector3(0.125f * lt, shLen * 0.53f, 0.125f * lt), powerBoots ? mSec : mDark);
            if (powerBoots)
                Part(PrimitiveType.Cube, shin, "ShinGlow", new Vector3(0f, -shLen * 0.62f, 0.06f * lt), new Vector3(0.12f, 0.05f, 0.05f) * lt, mAcc);

            foot = Child(shin, side + "Foot", new Vector3(0f, -shLen, 0f));
            Part(PrimitiveType.Cube, foot, "Boot", new Vector3(0f, -0.04f, 0.06f), new Vector3(0.13f * lt, 0.09f, 0.26f * lt), mSec);
            Part(PrimitiveType.Cube, foot, "Sole", new Vector3(0f, -0.075f, 0.06f), new Vector3(0.135f * lt, 0.035f, 0.27f * lt), mDark);
        }

        void BuildWeapon(FighterArchetype arch, Material mPri, Material mSec, Material mAcc, Material mDark)
        {
            weaponPivot = Child(rHand, "WeaponPivot", new Vector3(0f, -0.04f, 0.04f));
            if (arch.weapon == WeaponKind.Katana)
            {
                Part(PrimitiveType.Cylinder, weaponPivot, "Hilt", new Vector3(0f, -0.10f, 0f), new Vector3(0.032f, 0.14f, 0.032f), mDark);
                Part(PrimitiveType.Cylinder, weaponPivot, "Tsuba", new Vector3(0f, 0.05f, 0f), new Vector3(0.11f, 0.015f, 0.11f), mSec);
                Part(PrimitiveType.Cube, weaponPivot, "BladeBody", new Vector3(0f, 0.58f, 0.01f), new Vector3(0.022f, 1.06f, 0.055f), mPri);
                Part(PrimitiveType.Cube, weaponPivot, "BladeEdge", new Vector3(0f, 0.58f, 0.042f), new Vector3(0.014f, 1.08f, 0.024f), mAcc);
                weaponBase = Child(weaponPivot, "WBase", new Vector3(0f, 0.12f, 0.04f));
                weaponTip = Child(weaponPivot, "WTip", new Vector3(0f, 1.15f, 0.04f));
            }
            else if (arch.weapon == WeaponKind.JetHammer)
            {
                Part(PrimitiveType.Cylinder, weaponPivot, "Shaft", new Vector3(0f, 0.42f, 0f), new Vector3(0.055f, 0.72f, 0.055f), mDark);
                Part(PrimitiveType.Cube, weaponPivot, "HammerHead", new Vector3(0f, 1.08f, 0.05f), new Vector3(0.36f, 0.34f, 0.64f), mPri);
                Part(PrimitiveType.Cube, weaponPivot, "HammerFace", new Vector3(0f, 1.08f, 0.36f), new Vector3(0.39f, 0.37f, 0.08f), mSec);
                Part(PrimitiveType.Cylinder, weaponPivot, "HammerJet", new Vector3(0f, 1.08f, -0.29f), new Vector3(0.24f, 0.08f, 0.24f), mAcc, new Vector3(90f, 0f, 0f));
                weaponBase = Child(weaponPivot, "WBase", new Vector3(0f, 0.75f, 0.05f));
                weaponTip = Child(weaponPivot, "WTip", new Vector3(0f, 1.32f, 0.22f));
            }
            else if (arch.weapon == WeaponKind.ShockGauntlets)
            {
                weaponBase = Child(rHand, "WBase", new Vector3(0f, -0.02f, -0.04f));
                weaponTip = Child(rHand, "WTip", new Vector3(0f, -0.06f, 0.24f));
            }
            else if (arch.weapon == WeaponKind.Scythe)
            {
                // Massive spectral scythe with curved glowing reaper blade
                Part(PrimitiveType.Cylinder, weaponPivot, "ScytheShaft", new Vector3(0f, 0.48f, 0f), new Vector3(0.040f, 0.92f, 0.040f), mDark);
                Part(PrimitiveType.Cube, weaponPivot, "ScytheCollar", new Vector3(0f, 1.32f, 0.04f), new Vector3(0.09f, 0.16f, 0.16f), mPri);
                Part(PrimitiveType.Cube, weaponPivot, "ScytheBladeA", new Vector3(0f, 1.34f, 0.34f), new Vector3(0.03f, 0.14f, 0.62f), mSec, new Vector3(14f, 0f, 0f));
                Part(PrimitiveType.Cube, weaponPivot, "ScytheBladeB", new Vector3(0f, 1.18f, 0.72f), new Vector3(0.025f, 0.11f, 0.44f), mAcc, new Vector3(44f, 0f, 0f));
                weaponBase = Child(weaponPivot, "WBase", new Vector3(0f, 1.12f, 0.12f));
                weaponTip = Child(weaponPivot, "WTip", new Vector3(0f, 1.12f, 0.92f));
            }
            else if (arch.weapon == WeaponKind.EnergySpear)
            {
                // Ornate winged plasma spear
                Part(PrimitiveType.Cylinder, weaponPivot, "SpearShaft", new Vector3(0f, 0.45f, 0f), new Vector3(0.036f, 0.92f, 0.036f), mSec);
                Part(PrimitiveType.Cube, weaponPivot, "SpearGuard", new Vector3(0f, 1.16f, 0f), new Vector3(0.24f, 0.08f, 0.08f), mSec);
                Part(PrimitiveType.Cube, weaponPivot, "SpearHead", new Vector3(0f, 1.48f, 0f), new Vector3(0.06f, 0.56f, 0.14f), mAcc);
                weaponBase = Child(weaponPivot, "WBase", new Vector3(0f, 1.05f, 0f));
                weaponTip = Child(weaponPivot, "WTip", new Vector3(0f, 1.82f, 0f));
            }
            else if (arch.weapon == WeaponKind.FlameCannon)
            {
                // Arm-mounted Heavy Plasma Flamethrower / Grenade Launcher
                Part(PrimitiveType.Cube, weaponPivot, "CannonBody", new Vector3(0f, 0.22f, 0.05f), new Vector3(0.22f, 0.52f, 0.26f), mPri);
                Part(PrimitiveType.Cylinder, weaponPivot, "CannonBarrel", new Vector3(0f, 0.62f, 0.06f), new Vector3(0.15f, 0.34f, 0.15f), mDark);
                Part(PrimitiveType.Cylinder, weaponPivot, "MuzzleGlow", new Vector3(0f, 0.94f, 0.06f), new Vector3(0.17f, 0.06f, 0.17f), mAcc);
                Part(PrimitiveType.Cylinder, weaponPivot, "FuelTank", new Vector3(0.13f, 0.20f, 0.02f), new Vector3(0.10f, 0.22f, 0.10f), mSec);
                weaponBase = Child(weaponPivot, "WBase", new Vector3(0f, 0.55f, 0.06f));
                weaponTip = Child(weaponPivot, "WTip", new Vector3(0f, 1.12f, 0.06f));
            }
            else if (arch.weapon == WeaponKind.FrostHalberd)
            {
                // Massive Crystalline Glacial Halberd
                Part(PrimitiveType.Cylinder, weaponPivot, "HalberdShaft", new Vector3(0f, 0.50f, 0f), new Vector3(0.042f, 0.95f, 0.042f), mDark);
                Part(PrimitiveType.Cube, weaponPivot, "IceAxeBlade", new Vector3(0f, 1.24f, 0.20f), new Vector3(0.04f, 0.56f, 0.38f), mAcc, new Vector3(10f, 0f, 0f));
                Part(PrimitiveType.Cube, weaponPivot, "IceSpikeTop", new Vector3(0f, 1.62f, 0f), new Vector3(0.05f, 0.42f, 0.10f), mAcc);
                Part(PrimitiveType.Cube, weaponPivot, "IceBackPick", new Vector3(0f, 1.26f, -0.16f), new Vector3(0.04f, 0.14f, 0.24f), mSec);
                weaponBase = Child(weaponPivot, "WBase", new Vector3(0f, 1.00f, 0.05f));
                weaponTip = Child(weaponPivot, "WTip", new Vector3(0f, 1.85f, 0.18f));
            }
            else if (arch.weapon == WeaponKind.RailRifle)
            {
                // Long-Barrel Cyber Sniper Railgun
                Part(PrimitiveType.Cube, weaponPivot, "RailReceiver", new Vector3(0f, 0.24f, 0.02f), new Vector3(0.09f, 0.55f, 0.16f), mPri);
                Part(PrimitiveType.Cube, weaponPivot, "RailUpper", new Vector3(0f, 0.85f, 0.06f), new Vector3(0.05f, 0.82f, 0.05f), mDark);
                Part(PrimitiveType.Cube, weaponPivot, "RailLower", new Vector3(0f, 0.85f, -0.02f), new Vector3(0.05f, 0.82f, 0.05f), mDark);
                Part(PrimitiveType.Cube, weaponPivot, "RailCore", new Vector3(0f, 0.85f, 0.02f), new Vector3(0.03f, 0.88f, 0.03f), mAcc);
                Part(PrimitiveType.Cylinder, weaponPivot, "RailScope", new Vector3(0f, 0.35f, 0.14f), new Vector3(0.06f, 0.18f, 0.06f), mSec);
                weaponBase = Child(weaponPivot, "WBase", new Vector3(0f, 0.60f, 0.02f));
                weaponTip = Child(weaponPivot, "WTip", new Vector3(0f, 1.38f, 0.02f));
            }
            else if (arch.weapon == WeaponKind.ChronoBlades)
            {
                // Twin Golden Clockwork Chrono-Blades (Right + Left hand!)
                Part(PrimitiveType.Cylinder, weaponPivot, "ChronoRing", new Vector3(0f, 0.16f, 0f), new Vector3(0.22f, 0.025f, 0.22f), mSec, new Vector3(0f, 0f, 90f));
                Part(PrimitiveType.Cube, weaponPivot, "ChronoBladeR", new Vector3(0f, 0.56f, 0.02f), new Vector3(0.03f, 0.82f, 0.09f), mAcc);
                Part(PrimitiveType.Cube, lHand, "ChronoBladeL", new Vector3(0f, 0.42f, 0.04f), new Vector3(0.03f, 0.72f, 0.08f), mSec);
                weaponBase = Child(weaponPivot, "WBase", new Vector3(0f, 0.15f, 0.02f));
                weaponTip = Child(weaponPivot, "WTip", new Vector3(0f, 1.02f, 0.02f));
            }
            else if (arch.weapon == WeaponKind.TwinAxes)
            {
                // Brutal Twin Plasma War-Axes (Right + Left hand!)
                Part(PrimitiveType.Cylinder, weaponPivot, "AxeHaftR", new Vector3(0f, 0.34f, 0f), new Vector3(0.045f, 0.62f, 0.045f), mDark);
                Part(PrimitiveType.Cube, weaponPivot, "AxeHeadR", new Vector3(0f, 0.72f, 0.14f), new Vector3(0.05f, 0.40f, 0.34f), mSec);
                Part(PrimitiveType.Cube, weaponPivot, "AxeEdgeR", new Vector3(0f, 0.72f, 0.32f), new Vector3(0.03f, 0.44f, 0.08f), mAcc);
                // Off-hand plasma war-axe on Left Hand!
                Part(PrimitiveType.Cylinder, lHand, "AxeHaftL", new Vector3(0f, 0.28f, 0.04f), new Vector3(0.042f, 0.54f, 0.042f), mDark);
                Part(PrimitiveType.Cube, lHand, "AxeHeadL", new Vector3(0f, 0.62f, 0.16f), new Vector3(0.048f, 0.36f, 0.30f), mSec);
                Part(PrimitiveType.Cube, lHand, "AxeEdgeL", new Vector3(0f, 0.62f, 0.32f), new Vector3(0.028f, 0.40f, 0.07f), mAcc);
                weaponBase = Child(weaponPivot, "WBase", new Vector3(0f, 0.45f, 0.12f));
                weaponTip = Child(weaponPivot, "WTip", new Vector3(0f, 0.98f, 0.36f));
            }
            else // ArcaneStaff
            {
                Part(PrimitiveType.Cylinder, weaponPivot, "StaffShaft", new Vector3(0f, 0.36f, 0f), new Vector3(0.042f, 0.85f, 0.042f), mDark);
                Part(PrimitiveType.Cube, weaponPivot, "StaffCrownL", new Vector3(-0.08f, 1.24f, 0f), new Vector3(0.04f, 0.22f, 0.05f), mSec, new Vector3(0f, 0f, -20f));
                Part(PrimitiveType.Cube, weaponPivot, "StaffCrownR", new Vector3(0.08f, 1.24f, 0f), new Vector3(0.04f, 0.22f, 0.05f), mSec, new Vector3(0f, 0f, 20f));
                Part(PrimitiveType.Sphere, weaponPivot, "StaffCrystal", new Vector3(0f, 1.30f, 0f), new Vector3(0.15f, 0.22f, 0.15f), mAcc);
                weaponBase = Child(weaponPivot, "WBase", new Vector3(0f, 0.95f, 0f));
                weaponTip = Child(weaponPivot, "WTip", new Vector3(0f, 1.44f, 0f));
            }
        }

        void BuildClothRibbon(Transform anchor, string name, Vector3 localOffset, int count, float segLen, Vector3 segScale, Material mat, float gravity, float drag)
        {
            var cr = new ClothRibbon
            {
                anchor = anchor,
                segs = new Transform[count],
                worldPos = new Vector3[count],
                prevPos = new Vector3[count],
                segLen = segLen,
                localOffset = localOffset,
                gravity = gravity,
                drag = drag,
            };
            Vector3 start = anchor.TransformPoint(localOffset);
            for (int i = 0; i < count; i++)
            {
                float taper = Mathf.Lerp(1f, 0.58f, i / (float)Mathf.Max(1, count - 1));
                var seg = Part(PrimitiveType.Cube, transform, name + "_" + i, Vector3.zero, new Vector3(segScale.x * taper, segScale.y, segScale.z), mat);
                cr.segs[i] = seg;
                cr.worldPos[i] = start + new Vector3(0f, -segLen * i, -0.02f * i);
                cr.prevPos[i] = cr.worldPos[i];
                seg.position = cr.worldPos[i];
            }
            cloths.Add(cr);
        }

        static Texture2D radialRingTex, softShadowTex;

        static Texture2D GetSoftShadowTex()
        {
            if (softShadowTex) return softShadowTex;
            const int N = 64;
            softShadowTex = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float dx = (x + 0.5f) / N * 2f - 1f, dy = (y + 0.5f) / N * 2f - 1f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(1f - r) * Mathf.Clamp01(1f - r) * 0.52f;
                    softShadowTex.SetPixel(x, y, new Color(0f, 0f, 0f, a));
                }
            softShadowTex.Apply();
            return softShadowTex;
        }

        static Texture2D GetRingTex()
        {
            if (radialRingTex) return radialRingTex;
            const int N = 64;
            radialRingTex = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float dx = (x + 0.5f) / N * 2f - 1f, dy = (y + 0.5f) / N * 2f - 1f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float ring = Mathf.Exp(-Mathf.Pow((r - 0.76f) / 0.13f, 2f));
                    float inner = Mathf.Clamp01(1f - r) * 0.18f;
                    radialRingTex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(ring + inner)));
                }
            radialRingTex.Apply();
            return radialRingTex;
        }

        void BuildEffects(FighterArchetype arch, Color slotColor)
        {
            // Hexagonal Holographic Shield / Parry Bubble (FPS/Smash/HexShield shader!)
            shieldMat = SmashFX.MakeHexShieldMat(new Color(slotColor.r, slotColor.g, slotColor.b, 0.55f), 8.5f);
            shieldBubble = Part(PrimitiveType.Sphere, transform, "ShieldBubble", new Vector3(0f, 1.0f, 0f), Vector3.one * 2.1f, shieldMat);
            shieldBubble.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            shieldBubble.gameObject.SetActive(false);

            // Ultimate Ready Glowing Plasma Ring under feet (FPS/Smash/ShockwaveRing shader!)
            auraMat = SmashFX.MakeShockwaveMat(new Color(arch.accentColor.r, arch.accentColor.g, arch.accentColor.b, 0.92f), 0.16f, 14f, 3.0f);
            auraMat.SetFloat("_Progress", 0.42f);
            ultAuraRing = Part(PrimitiveType.Quad, transform, "UltAura", new Vector3(0f, 0.06f, 0f), new Vector3(2.4f, 2.4f, 1f), auraMat, new Vector3(90f, 0f, 0f));
            ultAuraRing.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            ultAuraRing.gameObject.SetActive(false);

            // Soft radial ground shadow disc
            var shadowMat = MakeTransparentMat(Color.white, Color.black, true);
            shadowMat.mainTexture = GetSoftShadowTex();
            shadowMat.SetTexture("_BaseMap", GetSoftShadowTex());
            groundShadow = Part(PrimitiveType.Quad, transform, "GroundShadow", new Vector3(0f, 0.025f, 0f), new Vector3(1.5f * arch.widthScale, 1.15f, 1f), shadowMat, new Vector3(90f, 0f, 0f));
            groundShadow.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;

            // Live 3D Weapon Smear Ribbon driven by FPS/Smash/EnergySlash HLSL shader!
            var smearGo = new GameObject("SmearTrail_" + arch.name);
            smearGo.transform.SetParent(transform, false);
            smearFilter = smearGo.AddComponent<MeshFilter>();
            smearRenderer = smearGo.AddComponent<MeshRenderer>();
            smearMesh = new Mesh { name = "SmearRibbon" };
            smearMesh.MarkDynamic();
            smearFilter.sharedMesh = smearMesh;
            smearMat = SmashFX.MakeSlashMat(arch.accentColor);
            smearRenderer.sharedMaterial = smearMat;
            smearRenderer.shadowCastingMode = ShadowCastingMode.Off;
            smearRenderer.receiveShadows = false;
        }

        void CacheRenderers()
        {
            bodyRenderers.Clear();
            baseColors.Clear();
            baseEmissions.Clear();
            foreach (var r in modelRoot.GetComponentsInChildren<Renderer>())
            {
                if (!r || !r.sharedMaterial) continue;
                bodyRenderers.Add(r);
                baseColors.Add(r.sharedMaterial.HasProperty("_BaseColor") ? r.sharedMaterial.GetColor("_BaseColor") : Color.white);
                baseEmissions.Add(r.sharedMaterial.HasProperty("_EmissionColor") ? r.sharedMaterial.GetColor("_EmissionColor") : Color.black);
            }
        }

        // ------------------------------------------------------------------ pose & IK application

        public void TriggerFlash(Color color, float duration)
        {
            flashColor = color;
            flashT = Mathf.Max(flashT, duration);
            if (spriteRig != null)
                spriteRig.TriggerFlash(color, duration);
        }

        public void ApplySkinnedAnimation(FighterState state, in MoveSpec activeMove, float stateT, float dt, Vector2 vel, bool hitstop, bool grounded = true, float hitstunT = 0f)
        {
            cachedState = state;
            cachedMove = activeMove;
            cachedStateT = stateT;
            cachedHitstop = hitstop;
            cachedGrounded = grounded;
            cachedHitstunT = hitstunT;
            if (skinnedRig != null)
                skinnedRig.Evaluate(Arch, state, activeMove, stateT, dt, vel, hitstop);
        }

        public void ApplyPose(in SmashPose pose, int facing, float dt, Vector2 vel, bool shieldOn, float shield01, bool parryWindow, bool superArmor, bool ultReady, float shadowY, float time, bool isAttacking)
        {
            // Pure 2D Dark Fantasy sprite fighter path
            if (spriteRig != null)
            {
                modelRoot.localPosition = Vector3.zero;
                modelRoot.localRotation = Quaternion.identity;
                modelRoot.localScale = Vector3.one;
                spriteRig.EvaluateAndRender(cachedState, cachedMove, cachedStateT, facing, dt, vel, cachedHitstop,
                    shieldOn, shield01, parryWindow, superArmor, ultReady, shadowY, time, cachedGrounded, cachedHitstunT);
                return;
            }

            // Smooth 3/4 facing turn so character looks dynamic instead of snapping flat
            float targetYaw = facing >= 0 ? 76f : -76f;
            visualYaw = Mathf.MoveTowardsAngle(visualYaw, targetYaw, dt * 1100f);

            // Skinned Blender-authored fighter path (drives real 35-bone skeletal animations via Playables)
            if (skinnedRig != null)
            {
                float syS = Mathf.Lerp(1f, Mathf.Clamp(pose.squash, 0.78f, 1.24f), 0.40f);
                float sxzS = 1f / Mathf.Sqrt(syS);
                modelRoot.localScale = new Vector3(sxzS, syS, sxzS);
                modelRoot.localRotation = Quaternion.Euler(0f, visualYaw, 0f);
                modelRoot.localPosition = Vector3.zero;

                UpdateSmear(pose.trailIntensity, dt);
                UpdateCommonOverlays(shieldOn, shield01, parryWindow, superArmor, ultReady, shadowY, time, dt);
                return;
            }

            // Volume-preserving squash & stretch on modelRoot
            float sy = Mathf.Clamp(pose.squash, 0.62f, 1.42f);
            float sxz = 1f / Mathf.Sqrt(sy);
            modelRoot.localScale = new Vector3(sxz, sy, sxz);

            // Whole-body spin (flips, spin-kicks, tumble) around torso center
            float pivotH = StandHip;
            Quaternion faceQ = Quaternion.Euler(0f, visualYaw, 0f);
            Quaternion spinQ = Quaternion.Euler(pose.bodySpinX, pose.bodySpinY, pose.bodySpinZ);
            modelRoot.localRotation = faceQ * spinQ;
            if (Mathf.Abs(pose.bodySpinX) > 1f || Mathf.Abs(pose.bodySpinZ) > 1f)
            {
                Vector3 centerOff = new Vector3(0f, pivotH, 0f);
                modelRoot.localPosition = centerOff - (spinQ * centerOff);
            }
            else
            {
                modelRoot.localPosition = Vector3.zero;
            }

            // Pelvis & torso orientation
            pelvis.localPosition = pose.hip;
            pelvis.localRotation = Quaternion.Euler(pose.hipPitch, pose.hipYaw, pose.hipRoll);
            spine.localRotation = Quaternion.Euler(pose.chestPitch * 0.42f, pose.chestYaw * 0.42f, pose.chestRoll * 0.42f);
            chest.localRotation = Quaternion.Euler(pose.chestPitch * 0.58f, pose.chestYaw * 0.58f, pose.chestRoll * 0.58f);
            head.localRotation = Quaternion.Euler(pose.headPitch, pose.headYaw, 0f);

            // Reset limb base rotations before analytical 2-bone IK so poles stay deterministic
            lUpperArm.localRotation = Quaternion.identity;
            lForearm.localRotation = Quaternion.identity;
            rUpperArm.localRotation = Quaternion.identity;
            rForearm.localRotation = Quaternion.identity;
            lThigh.localRotation = Quaternion.identity;
            lShin.localRotation = Quaternion.identity;
            rThigh.localRotation = Quaternion.identity;
            rShin.localRotation = Quaternion.identity;

            // Solve Arms IK (targets are relative to chest/shoulder in modelRoot frame)
            Vector3 lHandW = modelRoot.TransformPoint(pose.hip + new Vector3(0f, 0.44f * Arch.heightScale, 0f) + pose.lHand);
            Vector3 rHandW = modelRoot.TransformPoint(pose.hip + new Vector3(0f, 0.44f * Arch.heightScale, 0f) + pose.rHand);
            Vector3 lElbPole = modelRoot.TransformDirection(pose.lElbowPole);
            Vector3 rElbPole = modelRoot.TransformDirection(pose.rElbowPole);
            SolveTwoBoneIK(lUpperArm, lForearm, lHand, lHandW, lElbPole);
            SolveTwoBoneIK(rUpperArm, rForearm, rHand, rHandW, rElbPole);

            // Weapon local angle on right hand
            if (weaponPivot)
                weaponPivot.localRotation = Quaternion.Euler(pose.weaponPitch, pose.weaponYaw, pose.weaponRoll);

            // Solve Legs IK (targets are relative to modelRoot origin)
            Vector3 lFootW = modelRoot.TransformPoint(pose.lFoot);
            Vector3 rFootW = modelRoot.TransformPoint(pose.rFoot);
            Vector3 lKneePole = modelRoot.TransformDirection(pose.lKneePole);
            Vector3 rKneePole = modelRoot.TransformDirection(pose.rKneePole);
            SolveTwoBoneIK(lThigh, lShin, lFoot, lFootW, lKneePole);
            SolveTwoBoneIK(rThigh, rShin, rFoot, rFootW, rKneePole);

            // Keep feet level when grounded
            if (pose.keepFeetLevel > 0.01f)
            {
                Quaternion flatFoot = modelRoot.rotation;
                lFoot.rotation = Quaternion.Slerp(lFoot.rotation, flatFoot, pose.keepFeetLevel);
                rFoot.rotation = Quaternion.Slerp(rFoot.rotation, flatFoot, pose.keepFeetLevel);
            }

            // Orbiting arcane orbs
            if (orbs.Count > 0)
            {
                float orbSpeed = isAttacking ? 6.8f : 2.4f;
                float orbRad = isAttacking ? 1.05f : 0.72f;
                for (int i = 0; i < orbs.Count; i++)
                {
                    float ang = time * orbSpeed + i * (Mathf.PI * 2f / orbs.Count);
                    float y = 1.25f + Mathf.Sin(time * 3.1f + i * 2.1f) * 0.22f;
                    orbs[i].localPosition = new Vector3(Mathf.Cos(ang) * orbRad * 0.45f, y, Mathf.Sin(ang) * orbRad);
                    orbs[i].localScale = Vector3.one * (isAttacking ? 0.18f : 0.13f);
                }
            }

            // Animated Valkyrie energy wings
            if (wingL && wingR)
            {
                float flap = Mathf.Sin(time * (Mathf.Abs(vel.y) > 1.5f ? 16f : 5.5f)) * (Mathf.Abs(vel.y) > 1.5f ? 26f : 8f);
                float spread = isAttacking ? 22f : 0f;
                wingL.localRotation = Quaternion.Euler(0f, 16f - spread, flap);
                wingR.localRotation = Quaternion.Euler(0f, -16f + spread, -flap);
            }

            // Secondary cloth motion
            UpdateCloths(dt, vel);

            // Weapon smear ribbon
            UpdateSmear(pose.trailIntensity, dt);

            UpdateCommonOverlays(shieldOn, shield01, parryWindow, superArmor, ultReady, shadowY, time, dt);
        }

        void UpdateCommonOverlays(bool shieldOn, float shield01, bool parryWindow, bool superArmor, bool ultReady, float shadowY, float time, float dt)
        {
            // Shield / Parry bubble (bright golden-white ring during active parry window!)
            if (shieldBubble)
            {
                shieldBubble.gameObject.SetActive(shieldOn);
                if (shieldOn)
                {
                    float sc = parryWindow
                        ? 2.45f + Mathf.Sin(time * 40f) * 0.08f
                        : Mathf.Lerp(1.15f, 2.20f, shield01) + Mathf.Sin(time * 18f) * 0.03f;
                    shieldBubble.localScale = Vector3.one * sc;
                    shieldBubble.localPosition = new Vector3(0f, 1.02f * Arch.heightScale, 0f);
                    Color c = parryWindow
                        ? new Color(1f, 0.94f, 0.42f, 0.85f)
                        : Color.Lerp(new Color(1f, 0.25f, 0.2f, 0.62f), new Color(SlotColor.r, SlotColor.g, SlotColor.b, 0.55f), shield01);
                    shieldMat.color = c;
                    shieldMat.SetColor("_Color", c);
                    shieldMat.SetColor("_BaseColor", c);
                    if (shieldMat.HasProperty("_Overdrive"))
                        shieldMat.SetFloat("_Overdrive", parryWindow ? 1f : 0f);
                }
            }

            // Ultimate Ready Aura (pulsing plasma shader sigil)
            if (ultAuraRing)
            {
                ultAuraRing.gameObject.SetActive(ultReady);
                if (ultReady)
                {
                    float pulse = 2.25f + Mathf.Sin(time * 9f) * 0.24f;
                    ultAuraRing.localScale = new Vector3(pulse, pulse, 1f);
                    ultAuraRing.localRotation = Quaternion.Euler(90f, time * 140f, 0f);
                    if (auraMat && auraMat.HasProperty("_Progress"))
                        auraMat.SetFloat("_Progress", 0.35f + 0.14f * Mathf.Sin(time * 7f));
                }
            }

            // Ground shadow
            if (groundShadow)
            {
                float dy = Mathf.Max(0f, transform.position.y - shadowY);
                bool showShadow = dy < 9f;
                groundShadow.gameObject.SetActive(showShadow);
                if (showShadow)
                {
                    groundShadow.position = new Vector3(transform.position.x, shadowY + 0.025f, transform.position.z);
                    float s = Mathf.Lerp(1.65f, 0.55f, Mathf.Clamp01(dy / 7f)) * Arch.widthScale;
                    groundShadow.localScale = new Vector3(s, s * 0.72f, 1f);
                }
            }

            // Hit flash & Super Armor / Ult emission feedback
            UpdateVisualOverlays(dt, superArmor, ultReady);
        }

        void UpdateCloths(float dt, Vector2 vel)
        {
            if (cloths.Count == 0) return;
            Vector3 curRoot = transform.position;
            bool teleported = initializedPos && (curRoot - prevWorldPos).sqrMagnitude > 16f;
            prevWorldPos = curRoot;
            initializedPos = true;

            float step = Mathf.Clamp(dt, 0.001f, 0.033f);
            Vector3 wind = new Vector3(-vel.x * 0.55f, -vel.y * 0.22f, 0f);

            for (int c = 0; c < cloths.Count; c++)
            {
                var cr = cloths[c];
                Vector3 anchorPos = cr.anchor.TransformPoint(cr.localOffset);
                Vector3 backDir = -cr.anchor.forward;

                if (teleported)
                {
                    for (int i = 0; i < cr.segs.Length; i++)
                    {
                        cr.worldPos[i] = anchorPos + backDir * (cr.segLen * i);
                        cr.prevPos[i] = cr.worldPos[i];
                    }
                }

                cr.worldPos[0] = anchorPos;
                cr.prevPos[0] = anchorPos;

                for (int i = 1; i < cr.segs.Length; i++)
                {
                    Vector3 v = (cr.worldPos[i] - cr.prevPos[i]) * cr.drag;
                    cr.prevPos[i] = cr.worldPos[i];
                    Vector3 accel = new Vector3(wind.x, -cr.gravity + wind.y, backDir.z * 2.5f) + backDir * 3.8f;
                    cr.worldPos[i] += v + accel * (step * step);
                }

                // Distance constraints (2 iterations for crisp chain)
                for (int it = 0; it < 2; it++)
                {
                    cr.worldPos[0] = anchorPos;
                    for (int i = 1; i < cr.segs.Length; i++)
                    {
                        Vector3 d = cr.worldPos[i] - cr.worldPos[i - 1];
                        float len = d.magnitude;
                        if (len > 1e-4f)
                            cr.worldPos[i] = cr.worldPos[i - 1] + d * (cr.segLen / len);
                    }
                }

                for (int i = 0; i < cr.segs.Length; i++)
                {
                    Vector3 p = cr.worldPos[i];
                    Vector3 nxt = i < cr.segs.Length - 1 ? cr.worldPos[i + 1] : p + (p - cr.worldPos[Mathf.Max(0, i - 1)]);
                    Vector3 dir = nxt - p;
                    cr.segs[i].position = (p + nxt) * 0.5f;
                    if (dir.sqrMagnitude > 1e-5f)
                        cr.segs[i].rotation = Quaternion.LookRotation(dir.normalized, Vector3.up);
                }
            }
        }

        void UpdateSmear(float intensity, float dt)
        {
            if (!weaponTip || !weaponBase || !smearMesh) return;

            // Decay existing samples
            for (int i = smearSamples.Count - 1; i >= 0; i--)
            {
                float a = smearSamples[i].alpha - dt * 9.5f;
                if (a <= 0f) smearSamples.RemoveAt(i);
                else smearSamples[i] = (smearSamples[i].tip, smearSamples[i].root, a);
            }

            if (intensity > 0.08f)
            {
                Vector3 tipLocal = transform.InverseTransformPoint(weaponTip.position);
                Vector3 rootLocal = transform.InverseTransformPoint(weaponBase.position);
                smearSamples.Insert(0, (tipLocal, rootLocal, Mathf.Clamp01(intensity)));
                if (smearSamples.Count > MaxSmearSamples)
                    smearSamples.RemoveAt(smearSamples.Count - 1);
            }

            if (smearSamples.Count < 2)
            {
                smearMesh.Clear();
                return;
            }

            int n = smearSamples.Count;
            var verts = new Vector3[n * 2];
            var uvs = new Vector2[n * 2];
            var colors = new Color[n * 2];
            var tris = new int[(n - 1) * 6];

            Color cBase = Arch.accentColor;
            for (int i = 0; i < n; i++)
            {
                float u = i / (float)(n - 1);
                float fade = (1f - u) * smearSamples[i].alpha;
                verts[i * 2] = smearSamples[i].root;
                verts[i * 2 + 1] = smearSamples[i].tip;
                uvs[i * 2] = new Vector2(u, 0f);
                uvs[i * 2 + 1] = new Vector2(u, 1f);
                colors[i * 2] = new Color(cBase.r, cBase.g, cBase.b, fade * 0.55f);
                colors[i * 2 + 1] = new Color(Mathf.Min(1f, cBase.r + 0.35f), Mathf.Min(1f, cBase.g + 0.35f), Mathf.Min(1f, cBase.b + 0.35f), fade * 1.0f);
            }

            for (int i = 0; i < n - 1; i++)
            {
                int v = i * 2;
                int t = i * 6;
                tris[t + 0] = v;
                tris[t + 1] = v + 1;
                tris[t + 2] = v + 2;
                tris[t + 3] = v + 1;
                tris[t + 4] = v + 3;
                tris[t + 5] = v + 2;
            }

            smearMesh.Clear();
            smearMesh.vertices = verts;
            smearMesh.uv = uvs;
            smearMesh.colors = colors;
            smearMesh.triangles = tris;
            smearMesh.RecalculateBounds();
        }

        void UpdateVisualOverlays(float dt, bool superArmor, bool ultReady)
        {
            if (flashT > 0f) flashT = Mathf.Max(0f, flashT - dt);
            armorGlow = Mathf.MoveTowards(armorGlow, superArmor ? 1f : 0f, dt * 10f);
            ultGlow = Mathf.MoveTowards(ultGlow, ultReady ? 0.35f : 0f, dt * 4f);

            bool active = flashT > 0.001f || armorGlow > 0.01f || ultGlow > 0.01f;
            for (int i = 0; i < bodyRenderers.Count; i++)
            {
                var r = bodyRenderers[i];
                if (!r) continue;
                var mats = r.sharedMaterials;
                int subCount = mats != null ? mats.Length : 1;
                if (!active)
                {
                    if (subCount > 1)
                    {
                        for (int m = 0; m < subCount; m++) r.SetPropertyBlock(null, m);
                    }
                    else
                    {
                        r.SetPropertyBlock(null);
                    }
                    continue;
                }

                if (subCount > 1)
                {
                    // Multi-material SkinnedMeshRenderer: preserve each submesh's own base color & emission!
                    for (int m = 0; m < subCount; m++)
                    {
                        var mat = mats[m];
                        if (!mat) continue;
                        r.GetPropertyBlock(mpb, m);
                        Color col = mat.HasProperty("_BaseColor") ? mat.GetColor("_BaseColor") : Color.white;
                        Color em = mat.HasProperty("_EmissionColor") ? mat.GetColor("_EmissionColor") : Color.black;
                        if (ultGlow > 0.01f) em += Arch.accentColor * (ultGlow * 0.45f);
                        if (armorGlow > 0.01f) em += new Color(1f, 0.72f, 0.14f) * (armorGlow * 1.1f);
                        if (flashT > 0.001f)
                        {
                            float f = Mathf.Clamp01(flashT / 0.10f);
                            col = Color.Lerp(col, flashColor, f * 0.80f);
                            em += flashColor * (f * 2.0f);
                        }
                        mpb.SetColor("_BaseColor", col);
                        mpb.SetColor("_EmissionColor", em);
                        r.SetPropertyBlock(mpb, m);
                    }
                }
                else
                {
                    r.GetPropertyBlock(mpb);
                    Color em = baseEmissions[i];
                    Color col = baseColors[i];
                    if (ultGlow > 0.01f) em += Arch.accentColor * ultGlow;
                    if (armorGlow > 0.01f) em += new Color(1f, 0.72f, 0.14f) * (armorGlow * 1.4f);
                    if (flashT > 0.001f)
                    {
                        float f = Mathf.Clamp01(flashT / 0.10f);
                        col = Color.Lerp(col, flashColor, f * 0.85f);
                        em += flashColor * (f * 2.2f);
                    }
                    mpb.SetColor("_BaseColor", col);
                    mpb.SetColor("_EmissionColor", em);
                    r.SetPropertyBlock(mpb);
                }
            }
        }

        // ------------------------------------------------------------------ analytical 2-bone IK

        static void SolveTwoBoneIK(Transform a, Transform b, Transform cEnd, Vector3 target, Vector3 pole)
        {
            Vector3 pa = a.position, pb = b.position, pc = cEnd.position;
            float la = Vector3.Distance(pa, pb);
            float lb = Vector3.Distance(pb, pc);
            if (la < 1e-4f || lb < 1e-4f) return;

            Vector3 to = target - pa;
            float d = to.magnitude;
            if (d < 1e-4f) return;
            Vector3 dir = to / d;
            d = Mathf.Clamp(d, Mathf.Abs(la - lb) + 0.015f, (la + lb) * 0.998f);

            Vector3 bend = pole - Vector3.Dot(pole, dir) * dir;
            if (bend.sqrMagnitude < 1e-5f) bend = Vector3.Cross(dir, Vector3.right);
            if (bend.sqrMagnitude < 1e-5f) bend = Vector3.up;
            bend.Normalize();

            float cosA = Mathf.Clamp((la * la + d * d - lb * lb) / (2f * la * d), -1f, 1f);
            float sinA = Mathf.Sqrt(Mathf.Max(0f, 1f - cosA * cosA));
            Vector3 mid = pa + dir * (cosA * la) + bend * (sinA * la);

            Vector3 cur1 = b.position - a.position;
            Vector3 want1 = mid - a.position;
            if (cur1.sqrMagnitude > 1e-6f && want1.sqrMagnitude > 1e-6f)
                a.rotation = Quaternion.FromToRotation(cur1, want1) * a.rotation;

            Vector3 cur2 = cEnd.position - b.position;
            Vector3 want2 = target - b.position;
            if (cur2.sqrMagnitude > 1e-6f && want2.sqrMagnitude > 1e-6f)
                b.rotation = Quaternion.FromToRotation(cur2, want2) * b.rotation;
        }

        // ------------------------------------------------------------------ helpers

        static Transform Child(Transform parent, string name, Vector3 localPos)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            return go.transform;
        }

        static Transform Part(PrimitiveType type, Transform parent, string name, Vector3 pos, Vector3 scale, Material mat, Vector3 euler = default)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            if (euler != Vector3.zero) go.transform.localEulerAngles = euler;
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.On;
            r.receiveShadows = true;
            return go.transform;
        }

        public static Material MakeMat(Color color, float metallic = 0.1f, float smoothness = 0.45f, Color emission = default)
        {
            var sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var m = new Material(sh);
            m.SetColor("_BaseColor", color);
            m.SetFloat("_Metallic", metallic);
            m.SetFloat("_Smoothness", smoothness);
            if (emission.maxColorComponent > 0.01f)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", emission);
            }
            return m;
        }

        public static Material MakeTransparentMat(Color color, Color emission, bool doubleSided = false)
        {
            var sh = Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Unlit");
            var m = new Material(sh);
            m.color = color;
            m.SetColor("_Color", color);
            m.SetColor("_BaseColor", color);
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            m.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            m.SetInt("_ZWrite", 0);
            if (doubleSided) m.SetInt("_Cull", (int)CullMode.Off);
            m.renderQueue = (int)RenderQueue.Transparent;
            return m;
        }
    }
}
