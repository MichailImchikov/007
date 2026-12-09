using System;
using UnityEngine;

namespace FPS.Smash
{
    public enum FighterId : byte
    {
        Ronin = 0,
        Titan = 1,
        Spark = 2,
        Arcanus = 3,
        Phantom = 4,
        Valkyrie = 5,
        Pyro = 6,
        Frost = 7,
        Vector = 8,
        Chronos = 9,
        Berserk = 10,
    }

    public enum ArenaId : byte
    {
        NeonRoof = 0,
        SkyTemple = 1,
        TechnoFoundry = 2,
        CyberColosseum = 3,
        CryoCitadel = 4,
        OrbitalStation = 5,
    }

    public enum PickupKind : byte
    {
        Medkit = 0,      // +220 HP heal
        PowerCore = 1,   // +35% damage & knockback for 8s
        SpeedBoost = 2,  // +35% run/air speed & jump boost for 8s
        UltBattery = 3,  // +45% Ultimate meter instant charge
        ShockMine = 4,   // Instant radial shockwave blast damaging & knocking nearby foes
    }

    public enum FighterState : byte
    {
        Idle = 0,
        Run = 1,
        Turn = 2,
        Crouch = 3,
        JumpSquat = 4,
        AirRise = 5,
        AirDoubleJump = 6,
        AirFall = 7,
        Land = 8,
        Attack = 9,
        Shield = 10,
        Dodge = 11,
        AirDodge = 12,
        Hitstun = 13,
        Launch = 14,
        Knockdown = 15,
        Getup = 16,
        KO = 17,
        Respawn = 18,
        Victory = 19,
        CounterStance = 20,
    }

    public enum MoveId : byte
    {
        None = 0,
        Jab1,
        Jab2,
        Jab3,
        SideLight,
        UpLight,
        DownLight,
        NeutralAir,
        ForwardAir,
        UpAir,
        DownAir,
        NeutralHeavy,
        SideHeavy,
        UpHeavy,
        DownHeavy,
        SpecNeutral,
        SpecSide,
        SpecUp,
        SpecDown,
        Ultimate,
    }

    public enum WeaponKind : byte
    {
        Katana = 0,
        JetHammer = 1,
        ShockGauntlets = 2,
        ArcaneStaff = 3,
        Scythe = 4,
        EnergySpear = 5,
        FlameCannon = 6,
        FrostHalberd = 7,
        RailRifle = 8,
        ChronoBlades = 9,
        TwinAxes = 10,
    }

    public enum MoveAnimStyle : byte
    {
        SlashHoriz,
        SlashDiagUp,
        SlashSpin,
        SlashThrust,
        SlashDown,
        HammerSwing,
        HammerOverhead,
        HammerUpper,
        HammerSlam,
        HammerSpin,
        PunchQuick,
        PunchHook,
        Uppercut,
        KickFront,
        KickSpin,
        KickDive,
        KickSweep,
        StaffCast,
        StaffWave,
        StaffNova,
        CounterPose,
        TeleportBurst,
        UltimateRush,
        UltimateMeteor,
        UltimateStorm,
        UltimateSupernova,
    }

    [Flags]
    public enum MoveFlags : ulong
    {
        None = 0,
        SuperArmor = 1ul << 0,
        WallBounce = 1ul << 1,
        GroundBounce = 1ul << 2,
        Launcher = 1ul << 3,
        Spike = 1ul << 4,
        Projectile = 1ul << 5,
        Counter = 1ul << 6,
        TeleportUp = 1ul << 7,
        PlaceRune = 1ul << 8,
        InvulnerableActive = 1ul << 9,
        DashThrough = 1ul << 10,
        ShockwaveGround = 1ul << 11,
        Ultimate = 1ul << 12,
        PullIn = 1ul << 13,
        // Unique hero mechanics!
        HomingFan = 1ul << 14,       // Arcanus: 3 homing arcane orbs in a fan
        BeamHitscan = 1ul << 15,     // Arcanus / Vector: instant piercing beam across arena
        Lifesteal = 1ul << 16,       // Phantom: heals attacker for 30% of damage dealt
        Boomerang = 1ul << 17,       // Phantom / Berserk: thrown weapon returns
        HookPull = 1ul << 18,        // Phantom: spectral chain yanks enemy in front
        BackstabBlink = 1ul << 19,   // Phantom: blinks directly behind nearest enemy
        ChainTeleportUlt = 1ul << 20,// Phantom: 3-strike blink hunt ultimate
        SpearBarrage = 1ul << 21,    // Valkyrie: hops and throws 3 angled light spears
        FreeFlight = 1ul << 22,      // Valkyrie / Berserk: steerable 360-degree flight/cyclone
        SkyLightning = 1ul << 23,    // Valkyrie / Frost: vertical sky-to-ground elemental pillar
        HeavenSpearsUlt = 1ul << 24, // Valkyrie: rains 3 giant sky-spear beams
        // New 5 fighter mechanics!
        BurnDot = 1ul << 25,         // Pyro: ignites enemy (3.5s fire DOT)
        FlameStream = 1ul << 26,     // Pyro: 3-burst mid-range plasma flame stream
        LobGrenade = 1ul << 27,      // Pyro: parabolic bouncing explosive grenade
        RocketJump = 1ul << 28,      // Pyro: explosive downward blast + sky rocket jump
        MeteorRainUlt = 1ul << 29,   // Pyro: rains 5 fiery diagonal meteors across arena
        ChillSlow = 1ul << 30,       // Frost / Chronos: slows movement by 45% for 3s
        FreezeTarget = 1ul << 31,    // Frost: freezes enemy solid (shatter deals +35% bonus dmg!)
        RecoilBack = 1ul << 32,      // Vector: strong backward recoil kick on shot
        BackflipShot = 1ul << 33,    // Vector: backflips away while firing 3 energy slugs
        GrappleZip = 1ul << 34,      // Vector: diagonal grapple line zip upward-forward
        OrbitalSnipeUlt = 1ul << 35, // Vector: 3 tracked piercing railgun beams on nearest foe
        TimeBlink = 1ul << 36,       // Chronos: instant 5.5m phase blink + delayed echo blast
        TimeRewind = 1ul << 37,      // Chronos: rewinds pos & HP back 1.5s (Recall!)
        TimeBubble = 1ul << 38,      // Chronos: slows all nearby enemies in a huge temporal field
        TimeStopUlt = 1ul << 39,     // Chronos: freezes ALL enemies then teleports & detonates
        BloodlustRoar = 1ul << 40,   // Berserk: sacrifices 60 HP for Power+Speed+Ult buff + roar
    }

    public struct MoveSpec
    {
        public MoveId id;
        public string displayName;
        public MoveAnimStyle anim;
        public MoveFlags flags;

        public float startup;
        public float active;
        public float recovery;
        public float cancelAt; // 0 = cannot cancel early, >0 = time when cancel into next chain/heavy/special opens

        public float damage;
        public float shieldDamage;
        public float hitstun;
        public float hitstop;
        public float kbX;
        public float kbY;

        public float selfVx;
        public float selfVy;
        public float hitOffsetX;
        public float hitOffsetY;
        public float hitRadius;
        public float hitForwardReach;
        public int multiHits;

        public float ultGain;
        public float cooldown;
        public float projSpeed;
        public float projLife;
        public float projRadius;

        public float TotalDuration => startup + active + recovery;
    }

    public class FighterArchetype
    {
        public FighterId id;
        public string name;
        public string title;
        public string archetypeTag;
        public string description;
        public string[] moveHints;

        public WeaponKind weapon;
        public Color primaryColor;
        public Color secondaryColor;
        public Color accentColor;
        public Color skinColor;

        // Body proportions for distinct silhouette
        public float heightScale = 1f;
        public float widthScale = 1f;
        public float limbThickness = 1f;
        public float headScale = 1f;
        public bool hasScarf;
        public bool hasCape;
        public bool hasOrbs;
        public bool hasRibbons;
        public bool hasPauldrons;
        public bool hasWings;

        // Combat & movement stats
        public float maxHp = 1000f;
        public float runSpeed = 10.5f;
        public float accel = 78f;
        public float airSpeed = 8.4f;
        public float airAccel = 48f;
        public float jumpVel = 15.2f;
        public float doubleJumpVel = 13.8f;
        public int maxJumps = 2;
        public float gravity = 38f;
        public float fastFallGravity = 64f;
        public float weight = 1f; // higher = resists knockback more

        // Rating 1..10 for Character Select UI
        public int statSpeed = 7;
        public int statPower = 7;
        public int statCombo = 7;
        public int statDefense = 6;

        public MoveSpec[] moves;

        public MoveSpec GetMove(MoveId mid)
        {
            if (moves != null)
            {
                for (int i = 0; i < moves.Length; i++)
                    if (moves[i].id == mid) return moves[i];
            }
            return default;
        }
    }

    public struct SmashInputFrame
    {
        public sbyte moveX; // -1, 0, +1
        public sbyte moveY; // -1, 0, +1
        public ushort buttons; // bitmask of held buttons
        public ushort pressed; // bitmask of edge-pressed buttons this tick

        public const ushort BtnJump = 1 << 0;
        public const ushort BtnLight = 1 << 1;
        public const ushort BtnHeavy = 1 << 2;
        public const ushort BtnSpecial = 1 << 3;
        public const ushort BtnShield = 1 << 4;
        public const ushort BtnUlt = 1 << 5;
        public const ushort BtnDrop = 1 << 6;

        public bool Held(ushort b) => (buttons & b) != 0;
        public bool Down(ushort b) => (pressed & b) != 0;
    }

    public enum DummyBehavior : byte
    {
        Stand = 0,
        Shield = 1,
        Jump = 2,
    }

    public static class SmashSettings
    {
        public const string SceneName = "Mode_Smash";
        public const int MaxFighters = 6;

        public static FighterId LocalFighter = FighterId.Ronin;
        public static ArenaId SelectedArena = ArenaId.NeonRoof;
        public static int BotCount = 3;      // default 4 total fighters (player + 3 bots)
        public static int Stocks = 3;        // 1..5 lives
        public static int Difficulty = 1;    // 0 Easy, 1 Normal, 2 Hard
        public static float MatchTime = 240f; // 4 min
        public static bool ShowControls = true;
        public static bool TrainingMode = false;
        public static DummyBehavior TrainingDummy = DummyBehavior.Stand;

        public static string DummyModeName(DummyBehavior b) => b switch
        {
            DummyBehavior.Shield => "Держит щит",
            DummyBehavior.Jump => "Подпрыгивает",
            _ => "Стоит спокойно",
        };

        public static string ArenaName(ArenaId id) => id switch
        {
            ArenaId.NeonRoof => "НЕОНОВАЯ КРЫША",
            ArenaId.SkyTemple => "НЕБЕСНЫЙ ХРАМ",
            ArenaId.TechnoFoundry => "ТЕХНО-ЛИТЕЙНАЯ",
            ArenaId.CyberColosseum => "КИБЕР-КОЛИЗЕЙ",
            ArenaId.CryoCitadel => "КРИО-ЦИТАДЕЛЬ",
            ArenaId.OrbitalStation => "ОРБИТАЛЬНАЯ СТАНЦИЯ",
            _ => "АРЕНА",
        };

        public static string ArenaDesc(ArenaId id) => id switch
        {
            ArenaId.NeonRoof => "Большая крыша мегаполиса · 5 платформ в 3 яруса · энерго-стены с отскоками",
            ArenaId.SkyTemple => "Высокая небесная пагода · 6 ярусных платформ · простор для воздушных комбо",
            ArenaId.TechnoFoundry => "Гигантский реакторный цех · 2 движущихся конвейера и мосты над печами",
            ArenaId.CyberColosseum => "Грандиозная арена для 4–6 бойцов · ярусы амфитеатра и центральный мост",
            ArenaId.CryoCitadel => "Ледяная цитадель · высокие шпили, асимметричные башни и 2 летящие платформы",
            ArenaId.OrbitalStation => "Самая большая карта · космический док с 7 платформами и 3 шаттлами",
            _ => "",
        };

        public static string PickupLabel(PickupKind k) => k switch
        {
            PickupKind.Medkit => "+220 HP АПТЕЧКА!",
            PickupKind.PowerCore => "УРОН +35% (8с)!",
            PickupKind.SpeedBoost => "УСКОРЕНИЕ +35% (8с)!",
            PickupKind.UltBattery => "+45% ЗАРЯД УЛЬТЫ!",
            PickupKind.ShockMine => "ПЛАЗМО-ВОЛНА!",
            _ => "ПРЕДМЕТ!",
        };

        public static Color PickupColor(PickupKind k) => k switch
        {
            PickupKind.Medkit => new Color(0.18f, 1.00f, 0.48f),
            PickupKind.PowerCore => new Color(1.00f, 0.28f, 0.16f),
            PickupKind.SpeedBoost => new Color(0.12f, 0.90f, 1.00f),
            PickupKind.UltBattery => new Color(1.00f, 0.84f, 0.16f),
            PickupKind.ShockMine => new Color(0.78f, 0.24f, 1.00f),
            _ => Color.white,
        };
    }
}
