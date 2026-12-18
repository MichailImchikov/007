using System;
using System.Collections.Generic;
using UnityEngine;

namespace FPS.Smash
{
    public enum ComboTier : byte
    {
        Basic = 0,
        Advanced = 1,
        Master = 2,
    }

    /// <summary>
    /// Mortal Kombat combo step physics role: controls hitstun, stagger, floaty pop-up,
    /// air-juggle lift, ground-bounce restand, and final brutal finisher knockback.
    /// </summary>
    public enum ComboStepRole : byte
    {
        GroundStagger = 0, // Keeps enemy standing right in front with generous stagger (~0.82s)
        PopUp = 1,         // MK floaty launcher straight up & close (~1.25s juggle window)
        AirJuggle = 2,     // Keeps airborne enemy level with attacker + tiny air hang lift
        StunRestand = 3,   // Extender (Hook, Iai-Dash, Chain Spin) locks enemy stunned in front (~1.05s)
        GroundBounce = 4,  // Spikes enemy into the floor for a crisp MK ground-bounce re-launch!
        Finisher = 5,      // Full brutal knockback, slow-mo hitstop, FX & mechanical payoff
    }

    public enum DialActionKind : byte
    {
        None = 0,
        Jump = 1,
        Light = 2,
        Heavy = 3,
        Special = 4,
        Ult = 5,
    }

    public struct DialEntry
    {
        public DialActionKind kind;
        public sbyte dirX;
        public sbyte dirY;
        public float ttl;
    }

    public enum ComboFinisherKind : byte
    {
        None = 0,
        // Ronin (Инквизитор)
        InquisitorMark = 1,      // +35% dmg, shield shred, instant SpecSide reset, +16% ult
        VortexExecute = 2,       // +40% dmg, crimson bleed (burnT 3s), +20% ult
        IaiExecution = 3,        // +50% crit dmg, slowmo hitstop, instant SpecSide reset, blood cross, +25% ult
        // Titan (Палач)
        ArmorCrush = 4,          // +35% dmg, -65 shield shred, +4.0s Power rage buff, earth spikes, +16% ult
        AnvilSlam = 5,           // +42% dmg, 4 earth spikes + shockwave + double bounce, +20% ult
        SeismicVerdict = 6,      // +50% dmg, 5 earth spikes + fire censer burn + full shield restore, slowmo, +25% ult
        // Spark (Оборотень)
        FeralFrenzy = 7,         // +35% dmg, bleed + 4.5s speed frenzy buff, +16% ult
        SkyPredator = 8,         // +40% dmg, restores ALL 3 air jumps + wall bounce, +20% ult
        BloodMoonDive = 9,       // +50% dmg, +110 HP blood feast heal, bleed, reset SpecUp/SpecDown CDs, slowmo, +25% ult
        // Phantom (Жнец Костей)
        SoulHarvest = 10,        // +35% dmg, +95 HP instant soul heal, +16% ult
        ShadowReap = 11,         // +42% dmg, +115 HP heal + 4.0s chill curse, +20% ult
        ReaperExecution = 12,    // +50% dmg, +150 HP heal + chill + instant SpecSide & SpecUp CD reset, slowmo, +25% ult
        // Arcanus (Чумной Еретик)
        PlagueBeam = 13,         // +35% dmg, chill 3.5s, -1.2s SpecSide CD, +16% ult
        AbyssalAscent = 14,      // +42% dmg, burn 3.5s, -55 shield shred, +20% ult
        VoidVerdict = 15,        // +50% dmg, slowmo, burn + chill 4s, reset SpecSide & SpecUp CD, +25% ult
        // Valkyrie (Серафим Кары)
        AegisJudgement = 16,     // +35% dmg, -80 shield shred, +40 self shield, +16% ult
        SeraphimDive = 17,       // +42% dmg, restore all 3 jumps + burn 3s + shockwave, +20% ult
        HeavenlyExecution = 18,  // +50% dmg, slowmo, sky pillar + +90 HP + reset SpecUp & SpecDown CD, +25% ult
        // Pyro (Пиромант)
        InfernoBreath = 19,      // +35% dmg, burn 4.5s + 3.5s Power rage buff, +16% ult
        PyroMeteor = 20,         // +42% dmg, burn 4.5s + fiery shockwave + ground bounce, +20% ult
        CremationVerdict = 21,   // +50% dmg, slowmo, burn 5s + fire burst + reset SpecUp CD, +25% ult
        // Frost (Рыцарь Мора)
        IceShatter = 22,         // +35% dmg on top of Shatter, chill 4.5s + +40 self shield, +16% ult
        GlacierBreaker = 23,     // +42% dmg, freeze 1.0s + full shield restore, +20% ult
        PermafrostExecution = 24,// +50% dmg, slowmo, freeze 1.2s + full shield + reset SpecSide & SpecDown CD, +25% ult
        // Vector (Арбалетчик)
        SilverExecution = 25,    // +35% dmg, -60 shield shred + 3.5s speed boost, +16% ult
        AcrobaticSalvo = 26,     // +42% dmg, reset SpecNeutral & SpecUp CD, +20% ult
        HunterHeadshot = 27,     // +50% crit dmg, slowmo, full shield break -100, reset all special CDs, +25% ult
        // Chronos (Часовщик Рока)
        ParadoxStrike = 28,      // +35% dmg, chill 4s + +65 HP time-recall heal, +16% ult
        ChronoLoop = 29,         // +42% dmg, +85 HP heal + 4s speed boost, +20% ult
        TimelessExecution = 30,  // +50% dmg, slowmo, freeze 1.0s + +120 HP + reset SpecSide & SpecDown CD, +25% ult
        // Berserk (Берсерк Крови)
        BloodyRush = 31,         // +35% dmg, bleed 4s + +75 HP blood heal, +16% ult
        CrimsonCorkscrew = 32,   // +42% dmg, bleed 4s + 4s Power rage buff, +20% ult
        BerserkBloodbath = 33,   // +50% dmg, slowmo, +160 HP blood return + 5s Power/Speed + reset SpecSide & SpecUp, +25% ult
    }

    public struct ComboStep
    {
        public MoveId move;
        public string inputHint;   // e.g. "J", "S + J", "Space → J", "A/D + L"
        public string moveLabel;   // short readable move name
        public string phaseTag;    // e.g. "СТАРТ", "ПОДБРОС", "ДЖАГГЛ", "ОТСКОК", "ФИНИШЕР"
        public ComboStepRole role;
        public bool airStep;       // true if this step happens in mid-air
        public bool needJumpFirst; // true if Auto-Demo / cancel needs a Jump before this aerial step

        public ComboStep(MoveId m, string input, string label, ComboStepRole stepRole, string phase, bool air = false, bool jumpBefore = false)
        {
            move = m;
            inputHint = input;
            moveLabel = label;
            role = stepRole;
            phaseTag = phase;
            airStep = air;
            needJumpFirst = jumpBefore;
        }
    }

    /// <summary>
    /// Hero-specific cancel route that makes each fighter's MK combo flow feel effortless and unique!
    /// </summary>
    public struct ComboCancelRule
    {
        public MoveId fromMove;
        public MoveId toMove;
        public float minStateT;        // earliest time in fromMove to allow cancel (after hit confirm)
        public float startupScale;     // speeds up heavy/special startup inside a true combo
        public bool autoFaceVictim;    // e.g. Ronin turns around after dashing through with SpecSide
        public bool diveAssist;        // e.g. Titan / Spark dives cleanly toward air-launched target
        public bool groundSnap;        // e.g. Ronin DownAir (GroundBounce) -> NeutralHeavy slams cleanly to ground

        public ComboCancelRule(MoveId from, MoveId to, float minT, float startupMul = 1f, bool autoFace = false, bool dive = false, bool snapGround = false)
        {
            fromMove = from;
            toMove = to;
            minStateT = minT;
            startupScale = startupMul;
            autoFaceVictim = autoFace;
            diveAssist = dive;
            groundSnap = snapGround;
        }
    }

    public class ComboDef
    {
        public string id;
        public FighterId fighter;
        public ComboTier tier;
        public string name;
        public string finisherDesc;
        public string startTip;
        public float idealStartDist; // ideal horizontal spacing from dummy when pressing [G] in Training
        public ComboFinisherKind finisher;
        public ComboStep[] steps;

        public string TierLabel => tier switch
        {
            ComboTier.Basic => "БАЗОВОЕ",
            ComboTier.Advanced => "ПРОДВИНУТОЕ",
            ComboTier.Master => "МАСТЕРСКОЕ",
            _ => "КОМБО",
        };
    }

    /// <summary>
    /// Per-fighter live MK combo state: FIFO Dial-a-Combo input queue, input log,
    /// juggle/bounce sync timers, live Training Trial tracker, and Auto-Demo runner.
    /// Zero allocations during simulation!
    /// </summary>
    public class FighterComboState
    {
        public const int MaxHistory = 16;
        public const int MaxDialQueue = 2; // Crisp 2-slot MK buffer (next move + 1 dial-ahead): zero runaway autopilot!
        public const int MaxInputLog = 7;

        public readonly MoveId[] history = new MoveId[MaxHistory];
        public int historyLen;
        public int moveCastSeq;
        public int lastRecordedCastSeq = -1;
        public int lastVictimSlot = -1;
        public uint triggeredMask; // prevents same finisher firing twice in one combo string

        // MK Dial-a-Combo FIFO input queue (preserves exact press order + per-press direction!)
        public readonly DialEntry[] dialQueue = new DialEntry[MaxDialQueue];
        public int dialCount;

        // Live MK Input Log (last 7 pressed commands for Practice Mode UI)
        public readonly string[] inputLog = new string[MaxInputLog];
        public int inputLogCount;
        public float inputLogClearT;

        // Smart combo sync timers (prevents early aerial whiffs & waits cleanly for ground bounce)
        public float juggleJumpHoldT;   // holds queued aerial briefly while fighter rises toward launched enemy
        public float bounceHoldT;       // holds queued post-bounce finisher briefly until enemy bounces off floor
        public bool victimBouncedFlag;  // set when victim triggers GroundBounce
        public float comboWindowMaxT;   // for UI timing bar normalization
        public float comboWindowRemT;   // remaining hitstun/combo window on current victim

        // Live Training Trial tracking
        public int selectedTrialIdx;
        public int trialMatchedSteps;
        public string trialFeedback = "";
        public float trialFeedbackT;
        public bool trialFeedbackSuccess;
        public bool trialFeedbackError;
        public float celebrateT;
        public string lastFinisherName = "";
        public float lastFinisherT;

        // Auto-Demo runner state (Training Mode [H])
        public bool demoActive;
        public int demoStepIdx;
        public bool demoJumpedForStep;
        public bool demoSentMoveForStep;
        public float demoWaitT;
        public float demoStepElapsedT;
        public float demoFinishHoldT;
        public int demoExpectedMatches;

        public void ResetAll()
        {
            historyLen = 0;
            moveCastSeq = 0;
            lastRecordedCastSeq = -1;
            lastVictimSlot = -1;
            triggeredMask = 0;
            ClearDialQueue();
            inputLogCount = 0;
            inputLogClearT = 0f;
            juggleJumpHoldT = 0f;
            bounceHoldT = 0f;
            victimBouncedFlag = false;
            comboWindowMaxT = 0f;
            comboWindowRemT = 0f;
            trialMatchedSteps = 0;
            trialFeedback = "";
            trialFeedbackT = 0f;
            trialFeedbackSuccess = false;
            trialFeedbackError = false;
            celebrateT = 0f;
            lastFinisherName = "";
            lastFinisherT = 0f;
            StopDemo();
        }

        public void ResetChain()
        {
            historyLen = 0;
            lastRecordedCastSeq = -1;
            lastVictimSlot = -1;
            triggeredMask = 0;
            trialMatchedSteps = 0;
            juggleJumpHoldT = 0f;
            bounceHoldT = 0f;
            victimBouncedFlag = false;
            comboWindowMaxT = 0f;
            comboWindowRemT = 0f;
        }

        public void StopDemo()
        {
            demoActive = false;
            demoStepIdx = 0;
            demoJumpedForStep = false;
            demoSentMoveForStep = false;
            demoWaitT = 0f;
            demoStepElapsedT = 0f;
            demoFinishHoldT = 0f;
            demoExpectedMatches = 0;
        }

        public void ClearDialQueue()
        {
            dialCount = 0;
        }

        public void EnqueueDial(DialActionKind kind, sbyte dirX, sbyte dirY, float ttl, bool allowSamePair = false)
        {
            if (kind == DialActionKind.None) return;

            // Anti-mash deduplication: tapping the exact same button+direction while it is already buffered
            // refreshes its TTL instead of stacking duplicate phantom swings!
            if (dialCount > 0)
            {
                var tail = dialQueue[dialCount - 1];
                bool sameTail = tail.kind == kind && (kind == DialActionKind.Jump || (tail.dirX == dirX && tail.dirY == dirY));
                if (sameTail && (!allowSamePair || dialCount >= MaxDialQueue))
                {
                    dialQueue[dialCount - 1].ttl = ttl;
                    return;
                }
            }

            // Crisp 2-slot buffer: if full, latest player intent replaces tail (never stacks 4-5 delayed moves!)
            if (dialCount >= MaxDialQueue)
            {
                dialQueue[MaxDialQueue - 1] = new DialEntry { kind = kind, dirX = dirX, dirY = dirY, ttl = ttl };
                return;
            }
            dialQueue[dialCount++] = new DialEntry { kind = kind, dirX = dirX, dirY = dirY, ttl = ttl };
        }

        public DialEntry PopDial() => RemoveDialAt(0);

        public DialEntry RemoveDialAt(int index)
        {
            if (index < 0 || index >= dialCount) return default;
            var item = dialQueue[index];
            for (int i = index + 1; i < dialCount; i++)
                dialQueue[i - 1] = dialQueue[i];
            dialCount--;
            return item;
        }

        public void PurgeKind(DialActionKind kind)
        {
            for (int i = dialCount - 1; i >= 0; i--)
                if (dialQueue[i].kind == kind) RemoveDialAt(i);
        }

        public void PruneStale(float minRemainingTtl)
        {
            for (int i = dialCount - 1; i >= 0; i--)
                if (dialQueue[i].ttl < minRemainingTtl) RemoveDialAt(i);
        }

        public void PushInputLog(string token)
        {
            if (string.IsNullOrEmpty(token)) return;
            if (inputLogCount >= MaxInputLog)
            {
                for (int i = 1; i < MaxInputLog; i++)
                    inputLog[i - 1] = inputLog[i];
                inputLog[MaxInputLog - 1] = token;
            }
            else
            {
                inputLog[inputLogCount++] = token;
            }
            inputLogClearT = 4.0f;
        }

        public void OnMoveStarted(MoveId mid)
        {
            if (mid != MoveId.None)
                moveCastSeq++;
        }

        public void PushMove(MoveId mid)
        {
            if (historyLen >= MaxHistory)
            {
                for (int i = 1; i < MaxHistory; i++)
                    history[i - 1] = history[i];
                history[MaxHistory - 1] = mid;
            }
            else
            {
                history[historyLen++] = mid;
            }
        }
    }

    /// <summary>
    /// Mortal Kombat-style Signature Combo Database for the 4 prototype heroes:
    /// Ronin (Инквизитор), Titan (Палач), Spark (Оборотень), Phantom (Жнец Костей).
    /// Each hero has 3 escalating MK combos:
    /// - Basic (4-5 steps): rhythmic ground dial-a-combo string + special/heavy finisher
    /// - Advanced (6 steps): starter string -> launcher/extender -> aerial juggle -> finisher
    /// - Master (7-8 steps): full MK showcase with extenders (Iai-turn, Bounce, Air-Rave, Scorpion Hook/Blink)
    /// </summary>
    public static class SmashComboDB
    {
        const string PrefPrefix = "SmashComboMK_v2_";
        static Dictionary<FighterId, ComboDef[]> combosByFighter;
        static Dictionary<FighterId, ComboCancelRule[]> cancelsByFighter;
        static readonly ComboDef[] EmptyCombos = Array.Empty<ComboDef>();
        static readonly ComboCancelRule[] EmptyCancels = Array.Empty<ComboCancelRule>();

        static void EnsureInit()
        {
            if (combosByFighter != null) return;
            combosByFighter = new Dictionary<FighterId, ComboDef[]>();
            cancelsByFighter = new Dictionary<FighterId, ComboCancelRule[]>();

            RegisterRonin();
            RegisterTitan();
            RegisterSpark();
            RegisterArcanus();
            RegisterPhantom();
            RegisterValkyrie();
            RegisterPyro();
            RegisterFrost();
            RegisterVector();
            RegisterChronos();
            RegisterBerserk();
        }

        public static ComboDef[] GetCombos(FighterId fid)
        {
            EnsureInit();
            return combosByFighter.TryGetValue(fid, out var arr) ? arr : EmptyCombos;
        }

        public static ComboCancelRule[] GetCancelRules(FighterId fid)
        {
            EnsureInit();
            return cancelsByFighter.TryGetValue(fid, out var arr) ? arr : EmptyCancels;
        }

        public static bool HasCombos(FighterId fid) => GetCombos(fid).Length > 0;

        public static bool IsLearned(string comboId)
        {
            if (string.IsNullOrEmpty(comboId)) return false;
            return PlayerPrefs.GetInt(PrefPrefix + comboId, 0) == 1;
        }

        public static bool MarkLearned(string comboId)
        {
            if (string.IsNullOrEmpty(comboId)) return false;
            bool wasNew = !IsLearned(comboId);
            if (wasNew)
            {
                PlayerPrefs.SetInt(PrefPrefix + comboId, 1);
                PlayerPrefs.Save();
            }
            return wasNew;
        }

        public static int CountLearned(FighterId fid)
        {
            var list = GetCombos(fid);
            int c = 0;
            for (int i = 0; i < list.Length; i++)
                if (IsLearned(list[i].id)) c++;
            return c;
        }

        // ================================================================== 1. ИНКВИЗИТОР (Ronin)

        static void RegisterRonin()
        {
            combosByFighter[FighterId.Ronin] = new[]
            {
                new ComboDef
                {
                    id = "ronin_mk_basic_cross",
                    fighter = FighterId.Ronin,
                    tier = ComboTier.Basic,
                    name = "КРЕСТ ИНКВИЗИТОРА",
                    finisherDesc = "+35% урона, ломает блок (-45), сброс Рывка кары, +16% Кары",
                    startTip = "Спокойно набери серию на земле: [J → J → S+J → A/D+K] — можно жать заранее!",
                    idealStartDist = 1.65f,
                    finisher = ComboFinisherKind.InquisitorMark,
                    steps = new[]
                    {
                        new ComboStep(MoveId.Jab1,      "J",       "Быстрый разрез",   ComboStepRole.GroundStagger, "СТАРТ"),
                        new ComboStep(MoveId.Jab2,      "J",       "Обратный взмах",   ComboStepRole.GroundStagger, "СЕРИЯ"),
                        new ComboStep(MoveId.DownLight, "S + J",   "Нижняя подсечка",  ComboStepRole.GroundStagger, "ПОДСЕЧКА"),
                        new ComboStep(MoveId.SideHeavy, "A/D + K", "Пронзающий выпад", ComboStepRole.Finisher,      "ФИНИШЕР"),
                    }
                },
                new ComboDef
                {
                    id = "ronin_mk_adv_ascension",
                    fighter = FighterId.Ronin,
                    tier = ComboTier.Advanced,
                    name = "ВОСХОДЯЩАЯ КАЗНЬ",
                    finisherDesc = "+40% урона, кровавая метка (урон 3с), +20% Кары",
                    startTip = "Земля [J → J → W+J], затем прыгни [Space] и спокойно добей в воздухе [J → W+J → W+L]!",
                    idealStartDist = 1.60f,
                    finisher = ComboFinisherKind.VortexExecute,
                    steps = new[]
                    {
                        new ComboStep(MoveId.Jab1,       "J",         "Быстрый разрез",  ComboStepRole.GroundStagger, "СТАРТ"),
                        new ComboStep(MoveId.Jab2,       "J",         "Обратный взмах",  ComboStepRole.GroundStagger, "СЕРИЯ"),
                        new ComboStep(MoveId.UpLight,    "W + J",     "Лунный подброс",  ComboStepRole.PopUp,         "ПОДБРОС"),
                        new ComboStep(MoveId.NeutralAir, "Space → J", "Вихрь клинка",    ComboStepRole.AirJuggle,     "ДЖАГГЛ",  air: true, jumpBefore: true),
                        new ComboStep(MoveId.UpAir,      "W + J",     "Восходящий серп", ComboStepRole.AirJuggle,     "ПОДХВАТ", air: true),
                        new ComboStep(MoveId.SpecUp,     "W + L",     "Вихрь клеймора",  ComboStepRole.Finisher,      "ФИНИШЕР", air: true),
                    }
                },
                new ComboDef
                {
                    id = "ronin_mk_master_iai",
                    fighter = FighterId.Ronin,
                    tier = ComboTier.Master,
                    name = "ИАЙ: СЕМЬ ПЕЧАТЕЙ",
                    finisherDesc = "+50% КРИТ-казнь, слоу-мо, мгновенный сброс Рывка кары, кровавый крест, +25% Кары",
                    startTip = "Прорвись [A/D+L] (герой сам развернётся!), подбрось [W+J], вбей в пол [S+J] и казни [K]!",
                    idealStartDist = 1.70f,
                    finisher = ComboFinisherKind.IaiExecution,
                    steps = new[]
                    {
                        new ComboStep(MoveId.Jab1,         "J",         "Быстрый разрез",   ComboStepRole.GroundStagger, "СТАРТ"),
                        new ComboStep(MoveId.DownLight,    "S + J",     "Нижняя подсечка",  ComboStepRole.GroundStagger, "ПОДСЕЧКА"),
                        new ComboStep(MoveId.SpecSide,     "A/D + L",   "Иай-рывок",        ComboStepRole.StunRestand,   "ПРОДЛЕНИЕ"),
                        new ComboStep(MoveId.UpLight,      "W + J",     "Лунный подброс",   ComboStepRole.PopUp,         "ПОДБРОС"),
                        new ComboStep(MoveId.NeutralAir,   "Space → J", "Вихрь клинка",     ComboStepRole.AirJuggle,     "ДЖАГГЛ",  air: true, jumpBefore: true),
                        new ComboStep(MoveId.DownAir,      "S + J",     "Метеорный укол",   ComboStepRole.GroundBounce,  "ОТСКОК!", air: true),
                        new ComboStep(MoveId.NeutralHeavy, "K",         "Крестовой разрез", ComboStepRole.Finisher,      "ФИНИШЕР"),
                    }
                },
            };

            cancelsByFighter[FighterId.Ronin] = new[]
            {
                // Ground MK target-combo links (crisp early hit-confirm cancels)
                new ComboCancelRule(MoveId.Jab1, MoveId.DownLight, 0.10f, startupMul: 0.85f),
                new ComboCancelRule(MoveId.Jab2, MoveId.DownLight, 0.11f, startupMul: 0.85f),
                new ComboCancelRule(MoveId.Jab2, MoveId.UpLight,   0.11f, startupMul: 0.85f),
                new ComboCancelRule(MoveId.Jab2, MoveId.SideHeavy, 0.12f, startupMul: 0.74f),
                new ComboCancelRule(MoveId.DownLight, MoveId.SideHeavy, 0.11f, startupMul: 0.74f),
                new ComboCancelRule(MoveId.DownLight, MoveId.SpecSide,  0.11f, startupMul: 0.82f),
                // Signature Iai-Turn Extender: dash through with SpecSide -> auto-turn into UpLight / Heavy!
                new ComboCancelRule(MoveId.SpecSide, MoveId.UpLight,      0.19f, startupMul: 0.82f, autoFace: true),
                new ComboCancelRule(MoveId.SpecSide, MoveId.NeutralHeavy, 0.19f, startupMul: 0.72f, autoFace: true),
                new ComboCancelRule(MoveId.SpecSide, MoveId.SideHeavy,    0.19f, startupMul: 0.74f, autoFace: true),
                // Aerial MK juggle routes
                new ComboCancelRule(MoveId.NeutralAir, MoveId.UpAir,   0.14f, startupMul: 0.86f, autoFace: true),
                new ComboCancelRule(MoveId.NeutralAir, MoveId.DownAir, 0.14f, startupMul: 0.86f, autoFace: true),
                new ComboCancelRule(MoveId.UpAir,      MoveId.SpecUp,  0.13f, startupMul: 0.86f, autoFace: true),
                // Ground-Bounce Slam-Land Finisher: DownAir -> land cleanly -> NeutralHeavy!
                new ComboCancelRule(MoveId.DownAir, MoveId.NeutralHeavy, 0.14f, startupMul: 0.76f, autoFace: true, snapGround: true),
            };
        }

        // ================================================================== 2. ПАЛАЧ (Titan)

        static void RegisterTitan()
        {
            combosByFighter[FighterId.Titan] = new[]
            {
                new ComboDef
                {
                    id = "titan_mk_basic_crush",
                    fighter = FighterId.Titan,
                    tier = ComboTier.Basic,
                    name = "ПРОЛОМ КОСТЕЙ",
                    finisherDesc = "+35% урона, сносит щит (-65), Ярость (+35% силы на 4с) и шипы, +16% Кары",
                    startTip = "Спокойная тяжёлая серия на земле: [J → J → S+J → A/D+L] — можно набить заранее!",
                    idealStartDist = 1.80f,
                    finisher = ComboFinisherKind.ArmorCrush,
                    steps = new[]
                    {
                        new ComboStep(MoveId.Jab1,      "J",       "Удар локтем",   ComboStepRole.GroundStagger, "СТАРТ"),
                        new ComboStep(MoveId.Jab2,      "J",       "Размах молотом",ComboStepRole.GroundStagger, "СЕРИЯ"),
                        new ComboStep(MoveId.DownLight, "S + J",   "Низкий снос",   ComboStepRole.GroundStagger, "ПРОЛОМ"),
                        new ComboStep(MoveId.SpecSide,  "A/D + L", "Таран палача",  ComboStepRole.Finisher,      "ФИНИШЕР"),
                    }
                },
                new ComboDef
                {
                    id = "titan_mk_adv_anvil",
                    fighter = FighterId.Titan,
                    tier = ComboTier.Advanced,
                    name = "МОЛОТ И НАКОВАЛЬНЯ",
                    finisherDesc = "+42% урона, 4 земляных шипа + ударная волна + двойной отскок, +20% Кары",
                    startTip = "Серия [J → J → S+J], затем взлети с врагом [W+L] и вбей в плиты [A/D+J → S+J]!",
                    idealStartDist = 1.80f,
                    finisher = ComboFinisherKind.AnvilSlam,
                    steps = new[]
                    {
                        new ComboStep(MoveId.Jab1,       "J",       "Удар локтем",      ComboStepRole.GroundStagger, "СТАРТ"),
                        new ComboStep(MoveId.Jab2,       "J",       "Размах молотом",   ComboStepRole.GroundStagger, "СЕРИЯ"),
                        new ComboStep(MoveId.DownLight,  "S + J",   "Низкий снос",      ComboStepRole.PopUp,         "ПОДБИВ"),
                        new ComboStep(MoveId.SpecUp,     "W + L",   "Прыжок кары",      ComboStepRole.AirJuggle,     "ВЗЛЁТ"),
                        new ComboStep(MoveId.ForwardAir, "A/D + J", "Реактивный замах", ComboStepRole.AirJuggle,     "ДЖАГГЛ",  air: true),
                        new ComboStep(MoveId.DownAir,    "S + J",   "Молот-наковальня", ComboStepRole.Finisher,      "ФИНИШЕР", air: true),
                    }
                },
                new ComboDef
                {
                    id = "titan_mk_master_verdict",
                    fighter = FighterId.Titan,
                    tier = ComboTier.Master,
                    name = "КАЗНЬ ИНКВИЗИЦИИ",
                    finisherDesc = "+50% урона, 5 шипов, ожог кадилом (3.5с), полный щит, слоу-мо, +25% Кары",
                    startTip = "Землетрясение [S+K] → Вихрь [L] → Подброс [W+J] → прыжок [Space] → [A/D+J → S+L]!",
                    idealStartDist = 1.75f,
                    finisher = ComboFinisherKind.SeismicVerdict,
                    steps = new[]
                    {
                        new ComboStep(MoveId.Jab1,        "J",           "Удар локтем",      ComboStepRole.GroundStagger, "СТАРТ"),
                        new ComboStep(MoveId.Jab2,        "J",           "Размах молотом",   ComboStepRole.GroundStagger, "СЕРИЯ"),
                        new ComboStep(MoveId.DownHeavy,   "S + K",       "Землетрясение",    ComboStepRole.StunRestand,   "ОТСКОК!"),
                        new ComboStep(MoveId.SpecNeutral, "L",           "Вихрь цепей",      ComboStepRole.StunRestand,   "ПРОДЛЕНИЕ"),
                        new ComboStep(MoveId.UpLight,     "W + J",       "Подъём кузнеца",   ComboStepRole.PopUp,         "ПОДБРОС"),
                        new ComboStep(MoveId.ForwardAir,  "Space → A/D+J","Реактивный замах",ComboStepRole.AirJuggle,     "ДЖАГГЛ",  air: true, jumpBefore: true),
                        new ComboStep(MoveId.SpecDown,    "S + L",       "Сотрясение плит",  ComboStepRole.Finisher,      "ФИНИШЕР", air: true),
                    }
                },
            };

            cancelsByFighter[FighterId.Titan] = new[]
            {
                // Ground heavy juggernaut links (crisp early hit-confirm cancels)
                new ComboCancelRule(MoveId.Jab2,        MoveId.DownLight,   0.15f, startupMul: 0.84f),
                new ComboCancelRule(MoveId.Jab2,        MoveId.DownHeavy,   0.15f, startupMul: 0.72f),
                new ComboCancelRule(MoveId.Jab2,        MoveId.SpecSide,    0.16f, startupMul: 0.78f),
                new ComboCancelRule(MoveId.DownLight,   MoveId.SpecSide,    0.15f, startupMul: 0.78f),
                new ComboCancelRule(MoveId.DownLight,   MoveId.SpecUp,      0.15f, startupMul: 0.80f),
                new ComboCancelRule(MoveId.DownHeavy,   MoveId.SpecNeutral, 0.26f, startupMul: 0.78f, autoFace: true),
                new ComboCancelRule(MoveId.SpecNeutral, MoveId.UpLight,     0.26f, startupMul: 0.80f, autoFace: true),
                // Signature aerial anvil routes
                new ComboCancelRule(MoveId.SpecUp,      MoveId.ForwardAir,  0.20f, startupMul: 0.78f, autoFace: true),
                new ComboCancelRule(MoveId.SpecUp,      MoveId.DownAir,     0.20f, startupMul: 0.78f, autoFace: true),
                new ComboCancelRule(MoveId.ForwardAir,  MoveId.DownAir,     0.17f, startupMul: 0.78f, autoFace: true),
                new ComboCancelRule(MoveId.ForwardAir,  MoveId.SpecDown,    0.17f, startupMul: 0.74f, autoFace: true, dive: true),
            };
        }

        // ================================================================== 3. ОБОРОТЕНЬ (Spark)

        static void RegisterSpark()
        {
            combosByFighter[FighterId.Spark] = new[]
            {
                new ComboDef
                {
                    id = "spark_mk_basic_frenzy",
                    fighter = FighterId.Spark,
                    tier = ComboTier.Basic,
                    name = "КРОВАВЫЙ ШКВАЛ",
                    finisherDesc = "+35% урона, кровотечение (3.5с), ускорение (+35% на 4.5с), +16% Кары",
                    startTip = "Дикая серия на земле: [J → J → S+J → K → L] — 9 ударов в одной связке!",
                    idealStartDist = 1.50f,
                    finisher = ComboFinisherKind.FeralFrenzy,
                    steps = new[]
                    {
                        new ComboStep(MoveId.Jab1,         "J",     "Вспышка-джеб",    ComboStepRole.GroundStagger, "СТАРТ"),
                        new ComboStep(MoveId.Jab2,         "J",     "Хук-разряд",      ComboStepRole.GroundStagger, "СЕРИЯ"),
                        new ComboStep(MoveId.DownLight,    "S + J", "Подкат-подсечка", ComboStepRole.GroundStagger, "ПОДКАТ"),
                        new ComboStep(MoveId.NeutralHeavy, "K",     "Разряд-кулак",    ComboStepRole.StunRestand,   "ПРОБИТИЕ"),
                        new ComboStep(MoveId.SpecNeutral,  "L",     "Шквал когтей",    ComboStepRole.Finisher,      "ФИНИШЕР"),
                    }
                },
                new ComboDef
                {
                    id = "spark_mk_adv_predator",
                    fighter = FighterId.Spark,
                    tier = ComboTier.Advanced,
                    name = "ХИЩНЫЙ ОХОТНИК",
                    finisherDesc = "+40% урона, восстанавливает ВСЕ 3 прыжка в воздухе + отскок от стены, +20% Кары",
                    startTip = "[J → S+J → W+J] подбросит врага — прыгни [Space] и пронесись серией [J → W+J → A/D+L]!",
                    idealStartDist = 1.55f,
                    finisher = ComboFinisherKind.SkyPredator,
                    steps = new[]
                    {
                        new ComboStep(MoveId.Jab1,       "J",         "Вспышка-джеб",    ComboStepRole.GroundStagger, "СТАРТ"),
                        new ComboStep(MoveId.DownLight,  "S + J",     "Подкат-подсечка", ComboStepRole.GroundStagger, "ПОДКАТ"),
                        new ComboStep(MoveId.UpLight,    "W + J",     "Искра-апперкот",  ComboStepRole.PopUp,         "ПОДБРОС"),
                        new ComboStep(MoveId.NeutralAir, "Space → J", "Колесо когтей",   ComboStepRole.AirJuggle,     "ДЖАГГЛ",  air: true, jumpBefore: true),
                        new ComboStep(MoveId.UpAir,      "W + J",     "Двойной флип-кик",ComboStepRole.AirJuggle,     "ПОДХВАТ", air: true),
                        new ComboStep(MoveId.SpecSide,   "A/D + L",   "Хищный бросок",   ComboStepRole.Finisher,      "ФИНИШЕР", air: true),
                    }
                },
                new ComboDef
                {
                    id = "spark_mk_master_bloodmoon",
                    fighter = FighterId.Spark,
                    tier = ComboTier.Master,
                    name = "СПИРАЛЬ КРОВАВОЙ ЛУНЫ",
                    finisherDesc = "+50% урона, +110 HP отхил, кровотечение 4с, сброс W+L и S+L, слоу-мо, +25% Кары",
                    startTip = "8 шагов! Земля [J → J → S+J → W+J], затем [Space] и воздушная казнь [J → W+J → W+L → S+L]!",
                    idealStartDist = 1.50f,
                    finisher = ComboFinisherKind.BloodMoonDive,
                    steps = new[]
                    {
                        new ComboStep(MoveId.Jab1,       "J",         "Вспышка-джеб",    ComboStepRole.GroundStagger, "СТАРТ"),
                        new ComboStep(MoveId.Jab2,       "J",         "Хук-разряд",      ComboStepRole.GroundStagger, "СЕРИЯ"),
                        new ComboStep(MoveId.DownLight,  "S + J",     "Подкат-подсечка", ComboStepRole.GroundStagger, "ПОДКАТ"),
                        new ComboStep(MoveId.UpLight,    "W + J",     "Искра-апперкот",  ComboStepRole.PopUp,         "ПОДБРОС"),
                        new ComboStep(MoveId.NeutralAir, "Space → J", "Колесо когтей",   ComboStepRole.AirJuggle,     "ДЖАГГЛ 1", air: true, jumpBefore: true),
                        new ComboStep(MoveId.UpAir,      "W + J",     "Двойной флип-кик",ComboStepRole.AirJuggle,     "ДЖАГГЛ 2", air: true),
                        new ComboStep(MoveId.SpecUp,     "W + L",     "Спираль зверя",   ComboStepRole.AirJuggle,     "СПИРАЛЬ",  air: true),
                        new ComboStep(MoveId.SpecDown,   "S + L",     "Пике хищника",    ComboStepRole.Finisher,      "ФИНИШЕР",  air: true),
                    }
                },
            };

            cancelsByFighter[FighterId.Spark] = new[]
            {
                // Rushdown ground target strings (razor-sharp cancels)
                new ComboCancelRule(MoveId.Jab1,         MoveId.DownLight,    0.08f, startupMul: 0.88f),
                new ComboCancelRule(MoveId.Jab2,         MoveId.DownLight,    0.09f, startupMul: 0.88f),
                new ComboCancelRule(MoveId.DownLight,    MoveId.NeutralHeavy, 0.10f, startupMul: 0.74f),
                new ComboCancelRule(MoveId.DownLight,    MoveId.UpLight,      0.10f, startupMul: 0.86f),
                new ComboCancelRule(MoveId.NeutralHeavy, MoveId.SpecNeutral,  0.17f, startupMul: 0.82f, autoFace: true),
                // Signature 8-step air rave links
                new ComboCancelRule(MoveId.NeutralAir, MoveId.UpAir,    0.12f, startupMul: 0.86f, autoFace: true),
                new ComboCancelRule(MoveId.UpAir,      MoveId.SpecSide, 0.12f, startupMul: 0.82f, autoFace: true),
                new ComboCancelRule(MoveId.UpAir,      MoveId.SpecUp,   0.12f, startupMul: 0.84f, autoFace: true),
                new ComboCancelRule(MoveId.SpecUp,     MoveId.SpecDown, 0.19f, startupMul: 0.78f, autoFace: true, dive: true),
            };
        }

        // ================================================================== 4. ЖНЕЦ КОСТЕЙ (Phantom)

        static void RegisterPhantom()
        {
            combosByFighter[FighterId.Phantom] = new[]
            {
                new ComboDef
                {
                    id = "phantom_mk_basic_chain",
                    fighter = FighterId.Phantom,
                    tier = ComboTier.Basic,
                    name = "ПРИГОВОР ЦЕПИ",
                    finisherDesc = "+35% урона, усиленный вампиризм (+95 HP мгновенно), +16% Кары",
                    startTip = "Притяни врага крюком [A/D+L] и спокойно руби [J → J → S+J → K] — очередь сама дождётся цепи!",
                    idealStartDist = 4.4f,
                    finisher = ComboFinisherKind.SoulHarvest,
                    steps = new[]
                    {
                        new ComboStep(MoveId.SpecSide,     "A/D + L", "Крюк жнеца",        ComboStepRole.StunRestand,   "КРЮК!"),
                        new ComboStep(MoveId.Jab1,         "J",       "Взмах косой",       ComboStepRole.GroundStagger, "СЕРИЯ 1"),
                        new ComboStep(MoveId.Jab2,         "J",       "Жатва снизу",       ComboStepRole.GroundStagger, "СЕРИЯ 2"),
                        new ComboStep(MoveId.DownLight,    "S + J",   "Подрез тенью",      ComboStepRole.GroundStagger, "ПОДРЕЗ"),
                        new ComboStep(MoveId.NeutralHeavy, "K",       "Рассечение бездны", ComboStepRole.Finisher,      "ФИНИШЕР"),
                    }
                },
                new ComboDef
                {
                    id = "phantom_mk_adv_shadowreap",
                    fighter = FighterId.Phantom,
                    tier = ComboTier.Advanced,
                    name = "УДАР ИЗ МГЛЫ",
                    finisherDesc = "+42% урона, +115 HP отхил, проклятие холода (4с), +20% Кары",
                    startTip = "Земля [J → J → S+J], затем блинк за спину [W+L] → в воздухе [J → S+L]!",
                    idealStartDist = 1.85f,
                    finisher = ComboFinisherKind.ShadowReap,
                    steps = new[]
                    {
                        new ComboStep(MoveId.Jab1,       "J",     "Взмах косой",      ComboStepRole.GroundStagger, "СТАРТ"),
                        new ComboStep(MoveId.Jab2,       "J",     "Жатва снизу",      ComboStepRole.GroundStagger, "СЕРИЯ"),
                        new ComboStep(MoveId.DownLight,  "S + J", "Подрез тенью",     ComboStepRole.GroundStagger, "ПОДРЕЗ"),
                        new ComboStep(MoveId.SpecUp,     "W + L", "Шаг за спину",     ComboStepRole.PopUp,         "БЛИНК!"),
                        new ComboStep(MoveId.NeutralAir, "J",     "Кольцо жнеца",     ComboStepRole.AirJuggle,     "ДЖАГГЛ",  air: true),
                        new ComboStep(MoveId.SpecDown,   "S + L", "Высасывание душ",  ComboStepRole.Finisher,      "ФИНИШЕР", air: true),
                    }
                },
                new ComboDef
                {
                    id = "phantom_mk_master_reaper",
                    fighter = FighterId.Phantom,
                    tier = ComboTier.Master,
                    name = "КОСА ЗАГРОБНОГО МИРА",
                    finisherDesc = "+50% урона, +150 HP отхил, холод 4с, сброс Крюка и Шага, слоу-мо, +25% Кары",
                    startTip = "8 шагов Скорпиона: Крюк [A/D+L] → [J → J → W+J] → [Space → J] → Блинк [W+L] → [S+J → S+L]!",
                    idealStartDist = 4.4f,
                    finisher = ComboFinisherKind.ReaperExecution,
                    steps = new[]
                    {
                        new ComboStep(MoveId.SpecSide,   "A/D + L",   "Крюк жнеца",      ComboStepRole.StunRestand,   "КРЮК!"),
                        new ComboStep(MoveId.Jab1,       "J",         "Взмах косой",     ComboStepRole.GroundStagger, "СЕРИЯ 1"),
                        new ComboStep(MoveId.Jab2,       "J",         "Жатва снизу",     ComboStepRole.GroundStagger, "СЕРИЯ 2"),
                        new ComboStep(MoveId.UpLight,    "W + J",     "Дуга призрака",   ComboStepRole.PopUp,         "ПОДБРОС"),
                        new ComboStep(MoveId.NeutralAir, "Space → J", "Кольцо жнеца",    ComboStepRole.AirJuggle,     "ДЖАГГЛ",   air: true, jumpBefore: true),
                        new ComboStep(MoveId.SpecUp,     "W + L",     "Шаг за спину",    ComboStepRole.AirJuggle,     "БЛИНК!",   air: true),
                        new ComboStep(MoveId.DownAir,    "S + J",     "Казнь сверху",    ComboStepRole.GroundBounce,  "ОТСКОК!",  air: true),
                        new ComboStep(MoveId.SpecDown,   "S + L",     "Высасывание душ", ComboStepRole.Finisher,      "ФИНИШЕР",  air: true),
                    }
                },
            };

            cancelsByFighter[FighterId.Phantom] = new[]
            {
                // Ground scythe target strings (crisp early cancels)
                new ComboCancelRule(MoveId.Jab1,      MoveId.DownLight,    0.11f, startupMul: 0.86f),
                new ComboCancelRule(MoveId.Jab2,      MoveId.DownLight,    0.11f, startupMul: 0.86f),
                new ComboCancelRule(MoveId.Jab2,      MoveId.UpLight,      0.11f, startupMul: 0.86f),
                new ComboCancelRule(MoveId.DownLight, MoveId.NeutralHeavy, 0.12f, startupMul: 0.72f),
                new ComboCancelRule(MoveId.DownLight, MoveId.SpecUp,       0.12f, startupMul: 0.68f),
                // Signature Scorpion-style Blink & Aerial Scythe Extenders
                new ComboCancelRule(MoveId.NeutralAir, MoveId.SpecUp,     0.14f, startupMul: 0.60f, autoFace: true),
                new ComboCancelRule(MoveId.NeutralAir, MoveId.SpecDown,   0.14f, startupMul: 0.82f, autoFace: true),
                new ComboCancelRule(MoveId.SpecUp,     MoveId.NeutralAir, 0.20f, startupMul: 0.82f, autoFace: true),
                new ComboCancelRule(MoveId.SpecUp,     MoveId.DownAir,    0.20f, startupMul: 0.78f, autoFace: true),
                new ComboCancelRule(MoveId.SpecUp,     MoveId.SpecDown,   0.20f, startupMul: 0.80f, autoFace: true),
                // Ground-Bounce -> Soul Drain Finisher
                new ComboCancelRule(MoveId.DownAir,    MoveId.SpecDown,   0.14f, startupMul: 0.78f, autoFace: true, dive: true),
            };
        }

        // ================================================================== 5. ЧУМНОЙ ЕРЕТИК (Arcanus)

        static void RegisterArcanus()
        {
            combosByFighter[FighterId.Arcanus] = new[]
            {
                new ComboDef
                {
                    id = "arcanus_mk_basic_plague",
                    fighter = FighterId.Arcanus,
                    tier = ComboTier.Basic,
                    name = "ПЕЧАТЬ ЧУМЫ",
                    finisherDesc = "+35% урона, проклятие холода (3.5с), -1.2с отката Луча Скверны, +16% Кары",
                    startTip = "Спокойная серия посохом: [J → J → S+J] и прожги врага Лучом Скверны [A/D+L]!",
                    idealStartDist = 1.80f,
                    finisher = ComboFinisherKind.PlagueBeam,
                    steps = new[]
                    {
                        new ComboStep(MoveId.Jab1,      "J",       "Искра посоха",      ComboStepRole.GroundStagger, "СТАРТ"),
                        new ComboStep(MoveId.Jab2,      "J",       "Рунический всплеск",ComboStepRole.GroundStagger, "СЕРИЯ"),
                        new ComboStep(MoveId.DownLight, "S + J",   "Нижняя руна",       ComboStepRole.GroundStagger, "РУНА"),
                        new ComboStep(MoveId.SpecSide,  "A/D + L", "Луч Скверны",       ComboStepRole.Finisher,      "ФИНИШЕР"),
                    }
                },
                new ComboDef
                {
                    id = "arcanus_mk_adv_abyss",
                    fighter = FighterId.Arcanus,
                    tier = ComboTier.Advanced,
                    name = "ВОСХОД БЕЗДНЫ",
                    finisherDesc = "+42% урона, ожог скверны (3.5с), ломает блок (-55), +20% Кары",
                    startTip = "Земля [J → J → W+J], прыгни [Space], прокрути сферы [J → W+J] и выжги в воздухе [A/D+L]!",
                    idealStartDist = 1.75f,
                    finisher = ComboFinisherKind.AbyssalAscent,
                    steps = new[]
                    {
                        new ComboStep(MoveId.Jab1,       "J",         "Искра посоха",      ComboStepRole.GroundStagger, "СТАРТ"),
                        new ComboStep(MoveId.Jab2,       "J",         "Рунический всплеск",ComboStepRole.GroundStagger, "СЕРИЯ"),
                        new ComboStep(MoveId.UpLight,    "W + J",     "Столб арканы",      ComboStepRole.PopUp,         "ПОДБРОС"),
                        new ComboStep(MoveId.NeutralAir, "Space → J", "Орбита сфер",       ComboStepRole.AirJuggle,     "ДЖАГГЛ",  air: true, jumpBefore: true),
                        new ComboStep(MoveId.UpAir,      "W + J",     "Звёздная вспышка",  ComboStepRole.AirJuggle,     "ПОДХВАТ", air: true),
                        new ComboStep(MoveId.SpecSide,   "A/D + L",   "Луч Скверны",       ComboStepRole.Finisher,      "ФИНИШЕР", air: true),
                    }
                },
                new ComboDef
                {
                    id = "arcanus_mk_master_void",
                    fighter = FighterId.Arcanus,
                    tier = ComboTier.Master,
                    name = "ПРИГОВОР ОККУЛЬТИСТА",
                    finisherDesc = "+50% урона, слоу-мо, ожог + холод (4с), сброс Луча и Перехода, +25% Кары",
                    startTip = "Кольцо гравитации [S+K] → Подброс [W+J] → [Space → J] → Отскок [S+J] → Эфирный взрыв [K]!",
                    idealStartDist = 1.75f,
                    finisher = ComboFinisherKind.VoidVerdict,
                    steps = new[]
                    {
                        new ComboStep(MoveId.Jab1,         "J",         "Искра посоха",      ComboStepRole.GroundStagger, "СТАРТ"),
                        new ComboStep(MoveId.Jab2,         "J",         "Рунический всплеск",ComboStepRole.GroundStagger, "СЕРИЯ"),
                        new ComboStep(MoveId.DownHeavy,    "S + K",     "Кольцо гравитации", ComboStepRole.StunRestand,   "КОЛЬЦО!"),
                        new ComboStep(MoveId.UpLight,      "W + J",     "Столб арканы",      ComboStepRole.PopUp,         "ПОДБРОС"),
                        new ComboStep(MoveId.NeutralAir,   "Space → J", "Орбита сфер",       ComboStepRole.AirJuggle,     "ДЖАГГЛ",  air: true, jumpBefore: true),
                        new ComboStep(MoveId.DownAir,      "S + J",     "Грави-импульс",     ComboStepRole.GroundBounce,  "ОТСКОК!", air: true),
                        new ComboStep(MoveId.NeutralHeavy, "K",         "Эфирный взрыв",     ComboStepRole.Finisher,      "ФИНИШЕР"),
                    }
                },
            };

            cancelsByFighter[FighterId.Arcanus] = new[]
            {
                new ComboCancelRule(MoveId.Jab1,       MoveId.DownLight,    0.11f, startupMul: 0.86f),
                new ComboCancelRule(MoveId.Jab2,       MoveId.DownLight,    0.11f, startupMul: 0.86f),
                new ComboCancelRule(MoveId.Jab2,       MoveId.UpLight,      0.11f, startupMul: 0.86f),
                new ComboCancelRule(MoveId.Jab2,       MoveId.DownHeavy,    0.12f, startupMul: 0.74f),
                new ComboCancelRule(MoveId.DownLight,  MoveId.SpecSide,     0.11f, startupMul: 0.78f, autoFace: true),
                new ComboCancelRule(MoveId.DownHeavy,  MoveId.UpLight,      0.20f, startupMul: 0.84f, autoFace: true),
                new ComboCancelRule(MoveId.NeutralAir, MoveId.UpAir,        0.14f, startupMul: 0.86f, autoFace: true),
                new ComboCancelRule(MoveId.NeutralAir, MoveId.DownAir,      0.14f, startupMul: 0.86f, autoFace: true),
                new ComboCancelRule(MoveId.UpAir,      MoveId.SpecSide,     0.13f, startupMul: 0.76f, autoFace: true),
                new ComboCancelRule(MoveId.DownAir,    MoveId.NeutralHeavy, 0.14f, startupMul: 0.76f, autoFace: true, snapGround: true),
            };
        }

        // ================================================================== 6. СЕРАФИМ КАРЫ (Valkyrie)

        static void RegisterValkyrie()
        {
            combosByFighter[FighterId.Valkyrie] = new[]
            {
                new ComboDef
                {
                    id = "valkyrie_mk_basic_aegis",
                    fighter = FighterId.Valkyrie,
                    tier = ComboTier.Basic,
                    name = "КОПЬЁ СУДА",
                    finisherDesc = "+35% урона, ломает блок (-80), +40 щита Серафиму, +16% Кары",
                    startTip = "Быстрая серия копьём на земле: [J → J → S+J] и пробив щитом [A/D+L]!",
                    idealStartDist = 1.85f,
                    finisher = ComboFinisherKind.AegisJudgement,
                    steps = new[]
                    {
                        new ComboStep(MoveId.Jab1,      "J",       "Укол копьём",     ComboStepRole.GroundStagger, "СТАРТ"),
                        new ComboStep(MoveId.Jab2,      "J",       "Двойной выпад",   ComboStepRole.GroundStagger, "СЕРИЯ"),
                        new ComboStep(MoveId.DownLight, "S + J",   "Подсечка древком",ComboStepRole.GroundStagger, "ПОДСЕЧКА"),
                        new ComboStep(MoveId.SpecSide,  "A/D + L", "Таран Эгиды",     ComboStepRole.Finisher,      "ФИНИШЕР"),
                    }
                },
                new ComboDef
                {
                    id = "valkyrie_mk_adv_wings",
                    fighter = FighterId.Valkyrie,
                    tier = ComboTier.Advanced,
                    name = "КРЫЛЬЯ ВОЗМЕЗДИЯ",
                    finisherDesc = "+42% урона, восстанавливает ВСЕ 3 прыжка + ожог светом (3с) + ударная волна, +20% Кары",
                    startTip = "Подбрось [J → J → W+J], прыгни [Space] и проведи воздушный танец [J → W+J → S+J]!",
                    idealStartDist = 1.80f,
                    finisher = ComboFinisherKind.SeraphimDive,
                    steps = new[]
                    {
                        new ComboStep(MoveId.Jab1,       "J",         "Укол копьём",     ComboStepRole.GroundStagger, "СТАРТ"),
                        new ComboStep(MoveId.Jab2,       "J",         "Двойной выпад",   ComboStepRole.GroundStagger, "СЕРИЯ"),
                        new ComboStep(MoveId.UpLight,    "W + J",     "Небесный взмах",  ComboStepRole.PopUp,         "ПОДБРОС"),
                        new ComboStep(MoveId.NeutralAir, "Space → J", "Крылья бури",     ComboStepRole.AirJuggle,     "ДЖАГГЛ",  air: true, jumpBefore: true),
                        new ComboStep(MoveId.UpAir,      "W + J",     "Зенитный прокол", ComboStepRole.AirJuggle,     "ПОДХВАТ", air: true),
                        new ComboStep(MoveId.DownAir,    "S + J",     "Копьё возмездия", ComboStepRole.Finisher,      "ФИНИШЕР", air: true),
                    }
                },
                new ComboDef
                {
                    id = "valkyrie_mk_master_heaven",
                    fighter = FighterId.Valkyrie,
                    tier = ComboTier.Master,
                    name = "НЕБЕСНАЯ КАЗНЬ",
                    finisherDesc = "+50% урона, слоу-мо, столб кары + +90 HP + сброс Полёта и Молнии, +25% Кары",
                    startTip = "8 шагов! [J → J → S+J] → Столб [S+L] → Полёт [W+L] → [J → S+J отскок!] → Громовой пробой [K]!",
                    idealStartDist = 1.80f,
                    finisher = ComboFinisherKind.HeavenlyExecution,
                    steps = new[]
                    {
                        new ComboStep(MoveId.Jab1,         "J",     "Укол копьём",     ComboStepRole.GroundStagger, "СТАРТ"),
                        new ComboStep(MoveId.Jab2,         "J",     "Двойной выпад",   ComboStepRole.GroundStagger, "СЕРИЯ"),
                        new ComboStep(MoveId.DownLight,    "S + J", "Подсечка древком",ComboStepRole.GroundStagger, "ПОДСЕЧКА"),
                        new ComboStep(MoveId.SpecDown,     "S + L", "Небесная молния", ComboStepRole.PopUp,         "СТОЛБ!"),
                        new ComboStep(MoveId.SpecUp,       "W + L", "Полёт Валькирии", ComboStepRole.AirJuggle,     "ПОЛЁТ!",  air: true),
                        new ComboStep(MoveId.NeutralAir,   "J",     "Крылья бури",     ComboStepRole.AirJuggle,     "ДЖАГГЛ",  air: true),
                        new ComboStep(MoveId.DownAir,      "S + J", "Копьё возмездия", ComboStepRole.GroundBounce,  "ОТСКОК!", air: true),
                        new ComboStep(MoveId.NeutralHeavy, "K",     "Громовой пробой", ComboStepRole.Finisher,      "ФИНИШЕР"),
                    }
                },
            };

            cancelsByFighter[FighterId.Valkyrie] = new[]
            {
                new ComboCancelRule(MoveId.Jab1,       MoveId.DownLight,    0.10f, startupMul: 0.86f),
                new ComboCancelRule(MoveId.Jab2,       MoveId.DownLight,    0.10f, startupMul: 0.86f),
                new ComboCancelRule(MoveId.Jab2,       MoveId.UpLight,      0.10f, startupMul: 0.86f),
                new ComboCancelRule(MoveId.DownLight,  MoveId.SpecSide,     0.11f, startupMul: 0.80f, autoFace: true),
                new ComboCancelRule(MoveId.DownLight,  MoveId.SpecDown,     0.11f, startupMul: 0.82f, autoFace: true),
                new ComboCancelRule(MoveId.SpecDown,   MoveId.SpecUp,       0.18f, startupMul: 0.82f, autoFace: true),
                new ComboCancelRule(MoveId.SpecUp,     MoveId.NeutralAir,   0.26f, startupMul: 0.84f, autoFace: true),
                new ComboCancelRule(MoveId.NeutralAir, MoveId.UpAir,        0.13f, startupMul: 0.86f, autoFace: true),
                new ComboCancelRule(MoveId.NeutralAir, MoveId.DownAir,      0.13f, startupMul: 0.86f, autoFace: true),
                new ComboCancelRule(MoveId.UpAir,      MoveId.DownAir,      0.13f, startupMul: 0.82f, autoFace: true),
                new ComboCancelRule(MoveId.DownAir,    MoveId.NeutralHeavy, 0.14f, startupMul: 0.76f, autoFace: true, snapGround: true),
            };
        }

        // ================================================================== 7. ПИРОМАНТ (Pyro)

        static void RegisterPyro()
        {
            combosByFighter[FighterId.Pyro] = new[]
            {
                new ComboDef
                {
                    id = "pyro_mk_basic_inferno",
                    fighter = FighterId.Pyro,
                    tier = ComboTier.Basic,
                    name = "ДЫХАНИЕ КОСТРА",
                    finisherDesc = "+35% урона, усиленный ожог (4.5с), Ярость огня (+35% силы на 3.5с), +16% Кары",
                    startTip = "Огненная серия на земле: [J → J → S+J → A/D+K] и добей струёй Огнемёта [L]!",
                    idealStartDist = 1.65f,
                    finisher = ComboFinisherKind.InfernoBreath,
                    steps = new[]
                    {
                        new ComboStep(MoveId.Jab1,        "J",       "Удар стволом",    ComboStepRole.GroundStagger, "СТАРТ"),
                        new ComboStep(MoveId.Jab2,        "J",       "Вспышка сопла",   ComboStepRole.GroundStagger, "СЕРИЯ"),
                        new ComboStep(MoveId.DownLight,   "S + J",   "Поджог пола",     ComboStepRole.GroundStagger, "ПОДЖОГ"),
                        new ComboStep(MoveId.SideHeavy,   "A/D + K", "Огненный прорыв", ComboStepRole.StunRestand,   "ПРОРЫВ"),
                        new ComboStep(MoveId.SpecNeutral, "L",       "Огнемёт",         ComboStepRole.Finisher,      "ФИНИШЕР"),
                    }
                },
                new ComboDef
                {
                    id = "pyro_mk_adv_rocket",
                    fighter = FighterId.Pyro,
                    tier = ComboTier.Advanced,
                    name = "ВЗРЫВНОЙ ПОДЪЁМ",
                    finisherDesc = "+42% урона, ожог (4.5с) + огненная ударная волна + отскок, +20% Кары",
                    startTip = "Подбей [J → J → S+J], взлети Рокет-джампом [W+L] и сбрось заряд [J → S+J]!",
                    idealStartDist = 1.65f,
                    finisher = ComboFinisherKind.PyroMeteor,
                    steps = new[]
                    {
                        new ComboStep(MoveId.Jab1,       "J",     "Удар стволом",   ComboStepRole.GroundStagger, "СТАРТ"),
                        new ComboStep(MoveId.Jab2,       "J",     "Вспышка сопла",  ComboStepRole.GroundStagger, "СЕРИЯ"),
                        new ComboStep(MoveId.DownLight,  "S + J", "Поджог пола",    ComboStepRole.PopUp,         "ПОДБИВ"),
                        new ComboStep(MoveId.SpecUp,     "W + L", "Рокет-джамп",    ComboStepRole.AirJuggle,     "ВЗЛЁТ!"),
                        new ComboStep(MoveId.NeutralAir, "J",     "Огненное кольцо",ComboStepRole.AirJuggle,     "ДЖАГГЛ",  air: true),
                        new ComboStep(MoveId.DownAir,    "S + J", "Сброс заряда",   ComboStepRole.Finisher,      "ФИНИШЕР", air: true),
                    }
                },
                new ComboDef
                {
                    id = "pyro_mk_master_cremation",
                    fighter = FighterId.Pyro,
                    tier = ComboTier.Master,
                    name = "ПЕПЕЛ ИНКВИЗИЦИИ",
                    finisherDesc = "+50% урона, слоу-мо, костёр (5с) + волна пламени + сброс Рокет-джампа, +25% Кары",
                    startTip = "Кольцо магмы [S+K] → Факел [W+J] → [Space → J] → Сброс [S+J отскок!] → Выстрел в упор [K]!",
                    idealStartDist = 1.65f,
                    finisher = ComboFinisherKind.CremationVerdict,
                    steps = new[]
                    {
                        new ComboStep(MoveId.Jab1,         "J",         "Удар стволом",   ComboStepRole.GroundStagger, "СТАРТ"),
                        new ComboStep(MoveId.Jab2,         "J",         "Вспышка сопла",  ComboStepRole.GroundStagger, "СЕРИЯ"),
                        new ComboStep(MoveId.DownHeavy,    "S + K",     "Кольцо магмы",   ComboStepRole.StunRestand,   "МАГМА!"),
                        new ComboStep(MoveId.UpLight,      "W + J",     "Факел вверх",    ComboStepRole.PopUp,         "ПОДБРОС"),
                        new ComboStep(MoveId.NeutralAir,   "Space → J", "Огненное кольцо",ComboStepRole.AirJuggle,     "ДЖАГГЛ",  air: true, jumpBefore: true),
                        new ComboStep(MoveId.DownAir,      "S + J",     "Сброс заряда",   ComboStepRole.GroundBounce,  "ОТСКОК!", air: true),
                        new ComboStep(MoveId.NeutralHeavy, "K",         "Выстрел в упор", ComboStepRole.Finisher,      "ФИНИШЕР"),
                    }
                },
            };

            cancelsByFighter[FighterId.Pyro] = new[]
            {
                new ComboCancelRule(MoveId.Jab1,       MoveId.DownLight,    0.11f, startupMul: 0.86f),
                new ComboCancelRule(MoveId.Jab2,       MoveId.DownLight,    0.11f, startupMul: 0.86f),
                new ComboCancelRule(MoveId.Jab2,       MoveId.DownHeavy,    0.12f, startupMul: 0.74f),
                new ComboCancelRule(MoveId.DownLight,  MoveId.SideHeavy,    0.12f, startupMul: 0.74f),
                new ComboCancelRule(MoveId.DownLight,  MoveId.SpecUp,       0.12f, startupMul: 0.84f),
                new ComboCancelRule(MoveId.SideHeavy,  MoveId.SpecNeutral,  0.22f, startupMul: 0.78f, autoFace: true),
                new ComboCancelRule(MoveId.DownHeavy,  MoveId.UpLight,      0.21f, startupMul: 0.84f, autoFace: true),
                new ComboCancelRule(MoveId.SpecUp,     MoveId.NeutralAir,   0.18f, startupMul: 0.84f, autoFace: true),
                new ComboCancelRule(MoveId.NeutralAir, MoveId.DownAir,      0.14f, startupMul: 0.84f, autoFace: true),
                new ComboCancelRule(MoveId.DownAir,    MoveId.NeutralHeavy, 0.14f, startupMul: 0.74f, autoFace: true, snapGround: true),
            };
        }

        // ================================================================== 8. РЫЦАРЬ МОРА (Frost — Sub-Zero!)

        static void RegisterFrost()
        {
            combosByFighter[FighterId.Frost] = new[]
            {
                new ComboDef
                {
                    id = "frost_mk_basic_shatter",
                    fighter = FighterId.Frost,
                    tier = ComboTier.Basic,
                    name = "ЛЕДЯНОЙ СКЛЕП",
                    finisherDesc = "+35% урона ПОВЕРХ Раскола (+35%), холод (4.5с), +40 щита, +16% Кары",
                    startTip = "Классика Саб-Зиро: [J → J → S+J] → ЗАМОРОЗКА [S+L] → сокруши лёд ударом [K]!",
                    idealStartDist = 1.80f,
                    finisher = ComboFinisherKind.IceShatter,
                    steps = new[]
                    {
                        new ComboStep(MoveId.Jab1,         "J",     "Удар древком",    ComboStepRole.GroundStagger, "СТАРТ"),
                        new ComboStep(MoveId.Jab2,         "J",     "Ледяной срез",    ComboStepRole.GroundStagger, "СЕРИЯ"),
                        new ComboStep(MoveId.DownLight,    "S + J", "Иней под ноги",   ComboStepRole.GroundStagger, "ИНЕЙ"),
                        new ComboStep(MoveId.SpecDown,     "S + L", "Кольцо мерзлоты", ComboStepRole.StunRestand,   "ЗАМОРОЗКА!"),
                        new ComboStep(MoveId.NeutralHeavy, "K",     "Сокрушение льда", ComboStepRole.Finisher,      "РАСКОЛ!"),
                    }
                },
                new ComboDef
                {
                    id = "frost_mk_adv_blizzard",
                    fighter = FighterId.Frost,
                    tier = ComboTier.Advanced,
                    name = "БУРАН СЕВЕРА",
                    finisherDesc = "+42% урона, ледяная волна + заморозка (1.0с) + полный щит, +20% Кары",
                    startTip = "Подбрось алебардой [J → J → W+J], прыгни [Space] и вбей Ледоколом [J → W+J → S+J]!",
                    idealStartDist = 1.80f,
                    finisher = ComboFinisherKind.GlacierBreaker,
                    steps = new[]
                    {
                        new ComboStep(MoveId.Jab1,       "J",         "Удар древком",   ComboStepRole.GroundStagger, "СТАРТ"),
                        new ComboStep(MoveId.Jab2,       "J",         "Ледяной срез",   ComboStepRole.GroundStagger, "СЕРИЯ"),
                        new ComboStep(MoveId.UpLight,    "W + J",     "Ледяной серп",   ComboStepRole.PopUp,         "ПОДБРОС"),
                        new ComboStep(MoveId.NeutralAir, "Space → J", "Буран клинка",   ComboStepRole.AirJuggle,     "ДЖАГГЛ",  air: true, jumpBefore: true),
                        new ComboStep(MoveId.UpAir,      "W + J",     "Хрустальный пик",ComboStepRole.AirJuggle,     "ПОДХВАТ", air: true),
                        new ComboStep(MoveId.DownAir,    "S + J",     "Ледокол",        ComboStepRole.Finisher,      "ФИНИШЕР", air: true),
                    }
                },
                new ComboDef
                {
                    id = "frost_mk_master_permafrost",
                    fighter = FighterId.Frost,
                    tier = ComboTier.Master,
                    name = "ВЕЧНАЯ МЕРЗЛОТА",
                    finisherDesc = "+50% урона, слоу-мо, ледяная тюрьма + полный щит + сброс Тарана и Мерзлоты, +25% Кары",
                    startTip = "8 шагов Саб-Зиро: Заморозь Тараном [A/D+L] → Раскол-подброс [W+J] → Джаггл → Отскок [S+J] → [K]!",
                    idealStartDist = 1.80f,
                    finisher = ComboFinisherKind.PermafrostExecution,
                    steps = new[]
                    {
                        new ComboStep(MoveId.Jab1,         "J",         "Удар древком",    ComboStepRole.GroundStagger, "СТАРТ"),
                        new ComboStep(MoveId.DownLight,    "S + J",     "Иней под ноги",   ComboStepRole.GroundStagger, "ИНЕЙ"),
                        new ComboStep(MoveId.SpecSide,     "A/D + L",   "Ледяной таран",   ComboStepRole.StunRestand,   "ЗАМОРОЗКА!"),
                        new ComboStep(MoveId.UpLight,      "W + J",     "Ледяной серп",    ComboStepRole.PopUp,         "РАСКОЛ!"),
                        new ComboStep(MoveId.NeutralAir,   "Space → J", "Буран клинка",    ComboStepRole.AirJuggle,     "ДЖАГГЛ 1", air: true, jumpBefore: true),
                        new ComboStep(MoveId.UpAir,        "W + J",     "Хрустальный пик", ComboStepRole.AirJuggle,     "ДЖАГГЛ 2", air: true),
                        new ComboStep(MoveId.DownAir,      "S + J",     "Ледокол",         ComboStepRole.GroundBounce,  "ОТСКОК!",  air: true),
                        new ComboStep(MoveId.NeutralHeavy, "K",         "Сокрушение льда", ComboStepRole.Finisher,      "ФИНИШЕР"),
                    }
                },
            };

            cancelsByFighter[FighterId.Frost] = new[]
            {
                new ComboCancelRule(MoveId.Jab1,       MoveId.DownLight,    0.11f, startupMul: 0.86f),
                new ComboCancelRule(MoveId.Jab2,       MoveId.DownLight,    0.11f, startupMul: 0.86f),
                new ComboCancelRule(MoveId.Jab2,       MoveId.UpLight,      0.11f, startupMul: 0.86f),
                new ComboCancelRule(MoveId.DownLight,  MoveId.SpecDown,     0.12f, startupMul: 0.82f),
                new ComboCancelRule(MoveId.DownLight,  MoveId.SpecSide,     0.12f, startupMul: 0.82f),
                new ComboCancelRule(MoveId.SpecDown,   MoveId.NeutralHeavy, 0.18f, startupMul: 0.74f, autoFace: true),
                new ComboCancelRule(MoveId.SpecSide,   MoveId.UpLight,      0.20f, startupMul: 0.82f, autoFace: true),
                new ComboCancelRule(MoveId.NeutralAir, MoveId.UpAir,        0.14f, startupMul: 0.86f, autoFace: true),
                new ComboCancelRule(MoveId.UpAir,      MoveId.DownAir,      0.14f, startupMul: 0.82f, autoFace: true),
                new ComboCancelRule(MoveId.DownAir,    MoveId.NeutralHeavy, 0.15f, startupMul: 0.74f, autoFace: true, snapGround: true),
            };
        }

        // ================================================================== 9. АРБАЛЕТЧИК (Vector — Gun-Fu!)

        static void RegisterVector()
        {
            combosByFighter[FighterId.Vector] = new[]
            {
                new ComboDef
                {
                    id = "vector_mk_basic_silver",
                    fighter = FighterId.Vector,
                    tier = ComboTier.Basic,
                    name = "СЕРЕБРЯНЫЙ ПРИГОВОР",
                    finisherDesc = "+35% урона, пробитие щита (-60), ускорение (+35% на 3.5с), +16% Кары",
                    startTip = "Ган-фу в упор: [J → J → S+J → A/D+K] и добей лучом Рельсотрона [L]!",
                    idealStartDist = 1.65f,
                    finisher = ComboFinisherKind.SilverExecution,
                    steps = new[]
                    {
                        new ComboStep(MoveId.Jab1,        "J",       "Удар прикладом",     ComboStepRole.GroundStagger, "СТАРТ"),
                        new ComboStep(MoveId.Jab2,        "J",       "Удар коленом",       ComboStepRole.GroundStagger, "СЕРИЯ"),
                        new ComboStep(MoveId.DownLight,   "S + J",   "Такт. подсечка",     ComboStepRole.GroundStagger, "ПОДСЕЧКА"),
                        new ComboStep(MoveId.SideHeavy,   "A/D + K", "Импульсный разряд",  ComboStepRole.StunRestand,   "РАЗРЯД"),
                        new ComboStep(MoveId.SpecNeutral, "L",       "Рельсотрон",         ComboStepRole.Finisher,      "ФИНИШЕР"),
                    }
                },
                new ComboDef
                {
                    id = "vector_mk_adv_salvo",
                    fighter = FighterId.Vector,
                    tier = ComboTier.Advanced,
                    name = "ОХОТА НА НЕЧИСТЬ",
                    finisherDesc = "+42% урона, сброс отката Рельсотрона и Кошки на цепи, +20% Кары",
                    startTip = "Апперкот [J → J → W+J] → прыгни [Space] → [J → W+J] → эффектный Отстрел с сальто [A/D+L]!",
                    idealStartDist = 1.60f,
                    finisher = ComboFinisherKind.AcrobaticSalvo,
                    steps = new[]
                    {
                        new ComboStep(MoveId.Jab1,       "J",         "Удар прикладом",  ComboStepRole.GroundStagger, "СТАРТ"),
                        new ComboStep(MoveId.Jab2,       "J",         "Удар коленом",    ComboStepRole.GroundStagger, "СЕРИЯ"),
                        new ComboStep(MoveId.UpLight,    "W + J",     "Апперкот стволом",ComboStepRole.PopUp,         "ПОДБРОС"),
                        new ComboStep(MoveId.NeutralAir, "Space → J", "Круговой пинок",  ComboStepRole.AirJuggle,     "ДЖАГГЛ",  air: true, jumpBefore: true),
                        new ComboStep(MoveId.UpAir,      "W + J",     "Зенитный выстрел",ComboStepRole.AirJuggle,     "ПОДХВАТ", air: true),
                        new ComboStep(MoveId.SpecSide,   "A/D + L",   "Отстрел с сальто",ComboStepRole.Finisher,      "ФИНИШЕР", air: true),
                    }
                },
                new ComboDef
                {
                    id = "vector_mk_master_headshot",
                    fighter = FighterId.Vector,
                    tier = ComboTier.Master,
                    name = "СНАЙПЕРСКАЯ КАЗНЬ",
                    finisherDesc = "+50% КРИТ-выстрел, слоу-мо, сносит весь щит (-100), сброс всех спецов, +25% Кары",
                    startTip = "7 шагов! [J → J → S+J → W+J] → [Space → J] → Выстрел вниз [S+J отскок!] → Бронебойный [K]!",
                    idealStartDist = 1.60f,
                    finisher = ComboFinisherKind.HunterHeadshot,
                    steps = new[]
                    {
                        new ComboStep(MoveId.Jab1,         "J",         "Удар прикладом",    ComboStepRole.GroundStagger, "СТАРТ"),
                        new ComboStep(MoveId.Jab2,         "J",         "Удар коленом",      ComboStepRole.GroundStagger, "СЕРИЯ"),
                        new ComboStep(MoveId.DownLight,    "S + J",     "Такт. подсечка",    ComboStepRole.GroundStagger, "ПОДСЕЧКА"),
                        new ComboStep(MoveId.UpLight,      "W + J",     "Апперкот стволом",  ComboStepRole.PopUp,         "ПОДБРОС"),
                        new ComboStep(MoveId.NeutralAir,   "Space → J", "Круговой пинок",    ComboStepRole.AirJuggle,     "ДЖАГГЛ",  air: true, jumpBefore: true),
                        new ComboStep(MoveId.DownAir,      "S + J",     "Выстрел вниз",      ComboStepRole.GroundBounce,  "ОТСКОК!", air: true),
                        new ComboStep(MoveId.NeutralHeavy, "K",         "Бронебойный выстр.",ComboStepRole.Finisher,      "ФИНИШЕР"),
                    }
                },
            };

            cancelsByFighter[FighterId.Vector] = new[]
            {
                new ComboCancelRule(MoveId.Jab1,       MoveId.DownLight,    0.10f, startupMul: 0.86f),
                new ComboCancelRule(MoveId.Jab2,       MoveId.DownLight,    0.10f, startupMul: 0.86f),
                new ComboCancelRule(MoveId.Jab2,       MoveId.UpLight,      0.10f, startupMul: 0.86f),
                new ComboCancelRule(MoveId.DownLight,  MoveId.UpLight,      0.10f, startupMul: 0.86f),
                new ComboCancelRule(MoveId.DownLight,  MoveId.SideHeavy,    0.11f, startupMul: 0.74f),
                new ComboCancelRule(MoveId.SideHeavy,  MoveId.SpecNeutral,  0.20f, startupMul: 0.76f, autoFace: true),
                new ComboCancelRule(MoveId.NeutralAir, MoveId.UpAir,        0.13f, startupMul: 0.86f, autoFace: true),
                new ComboCancelRule(MoveId.NeutralAir, MoveId.DownAir,      0.13f, startupMul: 0.86f, autoFace: true),
                new ComboCancelRule(MoveId.UpAir,      MoveId.SpecSide,     0.13f, startupMul: 0.82f, autoFace: true),
                new ComboCancelRule(MoveId.DownAir,    MoveId.NeutralHeavy, 0.14f, startupMul: 0.72f, autoFace: true, snapGround: true),
            };
        }

        // ================================================================== 10. ЧАСОВЩИК РОКА (Chronos)

        static void RegisterChronos()
        {
            combosByFighter[FighterId.Chronos] = new[]
            {
                new ComboDef
                {
                    id = "chronos_mk_basic_paradox",
                    fighter = FighterId.Chronos,
                    tier = ComboTier.Basic,
                    name = "РАЗРЫВ СЕКУНД",
                    finisherDesc = "+35% урона, замедление (4с), +65 HP откат здоровья, +16% Кары",
                    startTip = "Со средней дистанции ворвись Сдвигом [A/D+L] и проведи серию [J → J → S+J → K]!",
                    idealStartDist = 4.8f,
                    finisher = ComboFinisherKind.ParadoxStrike,
                    steps = new[]
                    {
                        new ComboStep(MoveId.SpecSide,     "A/D + L", "Временной сдвиг", ComboStepRole.StunRestand,   "ТЕЛЕПОРТ!"),
                        new ComboStep(MoveId.Jab1,         "J",       "Секундный порез", ComboStepRole.GroundStagger, "СЕРИЯ 1"),
                        new ComboStep(MoveId.Jab2,         "J",       "Обратный ход",    ComboStepRole.GroundStagger, "СЕРИЯ 2"),
                        new ComboStep(MoveId.DownLight,    "S + J",   "Сброс темпа",     ComboStepRole.GroundStagger, "ПОДРЕЗ"),
                        new ComboStep(MoveId.NeutralHeavy, "K",       "Парадокс",        ComboStepRole.Finisher,      "ФИНИШЕР"),
                    }
                },
                new ComboDef
                {
                    id = "chronos_mk_adv_pendulum",
                    fighter = FighterId.Chronos,
                    tier = ComboTier.Advanced,
                    name = "МАЯТНИК СУДЬБЫ",
                    finisherDesc = "+42% урона, +85 HP откат здоровья, ускорение (+35% на 4с), +20% Кары",
                    startTip = "[J → J] → Печать стазиса [S+L] → Подброс [W+J] → прыгни [Space] и добей [J → W+J]!",
                    idealStartDist = 1.65f,
                    finisher = ComboFinisherKind.ChronoLoop,
                    steps = new[]
                    {
                        new ComboStep(MoveId.Jab1,       "J",         "Секундный порез", ComboStepRole.GroundStagger, "СТАРТ"),
                        new ComboStep(MoveId.Jab2,       "J",         "Обратный ход",    ComboStepRole.GroundStagger, "СЕРИЯ"),
                        new ComboStep(MoveId.SpecDown,   "S + L",     "Временной разлом",ComboStepRole.StunRestand,   "СТАЗИС!"),
                        new ComboStep(MoveId.UpLight,    "W + J",     "Маятник вверх",   ComboStepRole.PopUp,         "ПОДБРОС"),
                        new ComboStep(MoveId.NeutralAir, "Space → J", "Циферблат",       ComboStepRole.AirJuggle,     "ДЖАГГЛ",  air: true, jumpBefore: true),
                        new ComboStep(MoveId.UpAir,      "W + J",     "Хроно-виток",     ComboStepRole.Finisher,      "ФИНИШЕР", air: true),
                    }
                },
                new ComboDef
                {
                    id = "chronos_mk_master_timeless",
                    fighter = FighterId.Chronos,
                    tier = ComboTier.Master,
                    name = "ПОСЛЕДНИЙ УДАР ЧАСОВ",
                    finisherDesc = "+50% урона, слоу-мо, заморозка врага (1с) + +120 HP + сброс Сдвига и Разлома, +25% Кары",
                    startTip = "8 шагов! Телепорт [A/D+L] → [J → J] → Стазис [S+L] → [W+J → Space → J → S+J отскок!] → [K]!",
                    idealStartDist = 4.8f,
                    finisher = ComboFinisherKind.TimelessExecution,
                    steps = new[]
                    {
                        new ComboStep(MoveId.SpecSide,     "A/D + L",   "Временной сдвиг", ComboStepRole.StunRestand,   "ТЕЛЕПОРТ!"),
                        new ComboStep(MoveId.Jab1,         "J",         "Секундный порез", ComboStepRole.GroundStagger, "СЕРИЯ 1"),
                        new ComboStep(MoveId.Jab2,         "J",         "Обратный ход",    ComboStepRole.GroundStagger, "СЕРИЯ 2"),
                        new ComboStep(MoveId.SpecDown,     "S + L",     "Временной разлом",ComboStepRole.StunRestand,   "СТАЗИС!"),
                        new ComboStep(MoveId.UpLight,      "W + J",     "Маятник вверх",   ComboStepRole.PopUp,         "ПОДБРОС"),
                        new ComboStep(MoveId.NeutralAir,   "Space → J", "Циферблат",       ComboStepRole.AirJuggle,     "ДЖАГГЛ",  air: true, jumpBefore: true),
                        new ComboStep(MoveId.DownAir,      "S + J",     "Падение песка",   ComboStepRole.GroundBounce,  "ОТСКОК!", air: true),
                        new ComboStep(MoveId.NeutralHeavy, "K",         "Парадокс",        ComboStepRole.Finisher,      "ФИНИШЕР"),
                    }
                },
            };

            cancelsByFighter[FighterId.Chronos] = new[]
            {
                new ComboCancelRule(MoveId.SpecSide,   MoveId.Jab1,         0.13f, startupMul: 0.85f, autoFace: true),
                new ComboCancelRule(MoveId.Jab1,       MoveId.DownLight,    0.10f, startupMul: 0.86f),
                new ComboCancelRule(MoveId.Jab2,       MoveId.DownLight,    0.10f, startupMul: 0.86f),
                new ComboCancelRule(MoveId.Jab2,       MoveId.SpecDown,     0.11f, startupMul: 0.82f),
                new ComboCancelRule(MoveId.DownLight,  MoveId.NeutralHeavy, 0.11f, startupMul: 0.74f),
                new ComboCancelRule(MoveId.SpecDown,   MoveId.UpLight,      0.17f, startupMul: 0.84f, autoFace: true),
                new ComboCancelRule(MoveId.NeutralAir, MoveId.UpAir,        0.13f, startupMul: 0.86f, autoFace: true),
                new ComboCancelRule(MoveId.NeutralAir, MoveId.DownAir,      0.13f, startupMul: 0.86f, autoFace: true),
                new ComboCancelRule(MoveId.DownAir,    MoveId.NeutralHeavy, 0.14f, startupMul: 0.74f, autoFace: true, snapGround: true),
            };
        }

        // ================================================================== 11. БЕРСЕРК КРОВИ (Berserk)

        static void RegisterBerserk()
        {
            combosByFighter[FighterId.Berserk] = new[]
            {
                new ComboDef
                {
                    id = "berserk_mk_basic_rush",
                    fighter = FighterId.Berserk,
                    tier = ComboTier.Basic,
                    name = "КРОВАВАЯ ЖАТВА",
                    finisherDesc = "+35% урона, кровотечение (4с), +75 HP отхил кровью, +16% Кары",
                    startTip = "Свирепая серия тесаками: [J → J → S+J → K] и прорвись Натиском [A/D+L]!",
                    idealStartDist = 1.70f,
                    finisher = ComboFinisherKind.BloodyRush,
                    steps = new[]
                    {
                        new ComboStep(MoveId.Jab1,         "J",       "Рубящий удар",   ComboStepRole.GroundStagger, "СТАРТ"),
                        new ComboStep(MoveId.Jab2,         "J",       "Крест топоров",  ComboStepRole.GroundStagger, "СЕРИЯ"),
                        new ComboStep(MoveId.DownLight,    "S + J",   "Снос ног",       ComboStepRole.GroundStagger, "ПОДСЕЧКА"),
                        new ComboStep(MoveId.NeutralHeavy, "K",       "Двойной разруб", ComboStepRole.StunRestand,   "РАЗРУБ"),
                        new ComboStep(MoveId.SpecSide,     "A/D + L", "Безумный натиск",ComboStepRole.Finisher,      "ФИНИШЕР"),
                    }
                },
                new ComboDef
                {
                    id = "berserk_mk_adv_corkscrew",
                    fighter = FighterId.Berserk,
                    tier = ComboTier.Advanced,
                    name = "ШТОПОР ЯРОСТИ",
                    finisherDesc = "+42% урона, кровотечение (4с) + Ярость (+35% силы на 4с), +20% Кары",
                    startTip = "Подбрось [J → J → W+J], прыгни [Space] и прокрути Мясорубку [J → W+J → W+L]!",
                    idealStartDist = 1.70f,
                    finisher = ComboFinisherKind.CrimsonCorkscrew,
                    steps = new[]
                    {
                        new ComboStep(MoveId.Jab1,       "J",         "Рубящий удар",   ComboStepRole.GroundStagger, "СТАРТ"),
                        new ComboStep(MoveId.Jab2,       "J",         "Крест топоров",  ComboStepRole.GroundStagger, "СЕРИЯ"),
                        new ComboStep(MoveId.UpLight,    "W + J",     "Кровавый клык",  ComboStepRole.PopUp,         "ПОДБРОС"),
                        new ComboStep(MoveId.NeutralAir, "Space → J", "Мясорубка",      ComboStepRole.AirJuggle,     "ДЖАГГЛ",  air: true, jumpBefore: true),
                        new ComboStep(MoveId.UpAir,      "W + J",     "Рога бури",      ComboStepRole.AirJuggle,     "ПОДХВАТ", air: true),
                        new ComboStep(MoveId.SpecUp,     "W + L",     "Штопор берсерка",ComboStepRole.Finisher,      "ФИНИШЕР", air: true),
                    }
                },
                new ComboDef
                {
                    id = "berserk_mk_master_bloodbath",
                    fighter = FighterId.Berserk,
                    tier = ComboTier.Master,
                    name = "КРОВАВЫЙ ОБЕТ",
                    finisherDesc = "+50% урона, слоу-мо, +160 HP возврат крови + Ярость 5с + сброс Натиска и Штопора, +25% Кары",
                    startTip = "8 шагов! [J → J] → Клич ЯРОСТИ [S+L] → Натиск [A/D+L] → [W+J → Space → J → S+J отскок!] → [K]!",
                    idealStartDist = 1.70f,
                    finisher = ComboFinisherKind.BerserkBloodbath,
                    steps = new[]
                    {
                        new ComboStep(MoveId.Jab1,         "J",         "Рубящий удар",   ComboStepRole.GroundStagger, "СТАРТ"),
                        new ComboStep(MoveId.Jab2,         "J",         "Крест топоров",  ComboStepRole.GroundStagger, "СЕРИЯ"),
                        new ComboStep(MoveId.SpecDown,     "S + L",     "Боевой клич",    ComboStepRole.StunRestand,   "ЯРОСТЬ!"),
                        new ComboStep(MoveId.SpecSide,     "A/D + L",   "Безумный натиск",ComboStepRole.StunRestand,   "ПРОРЫВ!"),
                        new ComboStep(MoveId.UpLight,      "W + J",     "Кровавый клык",  ComboStepRole.PopUp,         "ПОДБРОС"),
                        new ComboStep(MoveId.NeutralAir,   "Space → J", "Мясорубка",      ComboStepRole.AirJuggle,     "ДЖАГГЛ",  air: true, jumpBefore: true),
                        new ComboStep(MoveId.DownAir,      "S + J",     "Казнь топорами", ComboStepRole.GroundBounce,  "ОТСКОК!", air: true),
                        new ComboStep(MoveId.NeutralHeavy, "K",         "Двойной разруб", ComboStepRole.Finisher,      "ФИНИШЕР"),
                    }
                },
            };

            cancelsByFighter[FighterId.Berserk] = new[]
            {
                new ComboCancelRule(MoveId.Jab1,         MoveId.DownLight,    0.10f, startupMul: 0.86f),
                new ComboCancelRule(MoveId.Jab2,         MoveId.DownLight,    0.10f, startupMul: 0.86f),
                new ComboCancelRule(MoveId.Jab2,         MoveId.UpLight,      0.10f, startupMul: 0.86f),
                new ComboCancelRule(MoveId.Jab2,         MoveId.SpecDown,     0.11f, startupMul: 0.84f),
                new ComboCancelRule(MoveId.DownLight,    MoveId.NeutralHeavy, 0.11f, startupMul: 0.74f),
                new ComboCancelRule(MoveId.NeutralHeavy, MoveId.SpecSide,     0.20f, startupMul: 0.80f, autoFace: true),
                new ComboCancelRule(MoveId.SpecDown,     MoveId.SpecSide,     0.15f, startupMul: 0.82f, autoFace: true),
                new ComboCancelRule(MoveId.SpecSide,     MoveId.UpLight,      0.20f, startupMul: 0.82f, autoFace: true),
                new ComboCancelRule(MoveId.NeutralAir,   MoveId.UpAir,        0.13f, startupMul: 0.86f, autoFace: true),
                new ComboCancelRule(MoveId.NeutralAir,   MoveId.DownAir,      0.13f, startupMul: 0.86f, autoFace: true),
                new ComboCancelRule(MoveId.UpAir,        MoveId.SpecUp,       0.13f, startupMul: 0.84f, autoFace: true),
                new ComboCancelRule(MoveId.DownAir,      MoveId.NeutralHeavy, 0.14f, startupMul: 0.74f, autoFace: true, snapGround: true),
            };
        }
    }

    /// <summary>
    /// Mortal Kombat Combo Runtime Engine wired via clean hooks from SmashSim:
    /// - FIFO Dial-a-Combo Queue (0.80s buffer, slows decay to 0.25x during active attacks/hitstop!)
    /// - Generous MK Hitstun, Floaty Juggle Pop-ups, Ground-Bounce Restands & Forward Step-In Magnetism
    /// - Smart Launch-Jump Tracking, Hook-Reel Wait & Slam-Land Execution Cancels
    /// - Live Practice Mode Trial Tracker, Input Log & Auto-Demo Runner
    /// </summary>
    public static class SmashComboSystem
    {
        // Crisp, razor-sharp MK player attacks + wide enemy hitstun/juggle windows so controls feel instant
        // while still giving the player plenty of time to press each combo step calmly!
        public const float StartupScale = 1.05f;
        public const float ActiveScale = 1.15f;
        public const float RecoveryScale = 1.16f;
        public const float CancelAtScale = 0.96f;
        public const float HitstunScale = 1.85f;
        public const float HitstopScale = 1.10f;

        // Crisp MK buffer TTL: short enough that stopping input stops swings IMMEDIATELY, wide enough for smooth cancels!
        public const float DialQueueTTL = 0.36f;

        /// <summary>
        /// Applies MK combat pacing to a MoveSpec copy when starting a move,
        /// keeping strikes readable with wide hitstun & cancel windows without mutating SmashRoster.
        /// </summary>
        public static void ApplyCombatPacing(ref MoveSpec spec)
        {
            if (spec.id == MoveId.None) return;

            if ((spec.flags & MoveFlags.Ultimate) != 0)
            {
                spec.startup *= 1.12f;
                spec.active *= 1.16f;
                spec.recovery *= 1.14f;
                spec.hitstun *= 1.30f;
                spec.hitstop *= 1.20f;
                return;
            }

            if ((spec.flags & MoveFlags.Counter) != 0)
            {
                spec.startup *= 1.10f;
                spec.active *= 1.25f;
                spec.recovery *= 1.20f;
                spec.hitstun *= 1.40f;
                spec.hitstop *= 1.25f;
                return;
            }

            spec.startup *= StartupScale;
            spec.active *= ActiveScale;
            spec.recovery *= RecoveryScale;
            if (spec.cancelAt > 0f) spec.cancelAt *= CancelAtScale;
            spec.hitstun *= HitstunScale;
            spec.hitstop *= HitstopScale;

            // Keep dash-through travel distance balanced when active window is longer
            if ((spec.flags & MoveFlags.DashThrough) != 0 && Mathf.Abs(spec.selfVx) > 10f)
                spec.selfVx *= 0.82f;
        }

        // ================================================================== FIFO Dial-a-Combo Input Latch

        public static void RecordInputs(SmashSim sim, SmashFighter f, float dt)
        {
            var cs = f.comboState;

            // Pause buffer decay ONLY while Phantom's spectral chain is reeling in an enemy;
            // slow gently on multi-hit spin moves (3+ hits) so buffered follow-ups never expire mid-spin,
            // and decay crisply everywhere else so stopping input NEVER causes phantom swings!
            bool multiHitSpin = f.state == FighterState.Attack && f.activeMoveSpec.multiHits >= 3;
            float decayRate = (sim != null && sim.HasActiveHook(f.slot))
                ? 0.0f
                : multiHitSpin
                    ? 0.38f
                    : (f.state == FighterState.Attack || f.hitstopT > 0.001f || cs.juggleJumpHoldT > 0f || cs.bounceHoldT > 0f)
                        ? 0.62f
                        : 1.25f;

            for (int i = cs.dialCount - 1; i >= 0; i--)
            {
                cs.dialQueue[i].ttl -= dt * decayRate;
                if (cs.dialQueue[i].ttl <= 0f)
                    cs.RemoveDialAt(i);
            }

            if (cs.inputLogClearT > 0f)
            {
                cs.inputLogClearT -= dt;
                if (cs.inputLogClearT <= 0f) cs.inputLogCount = 0;
            }

            sbyte dx = f.input.moveX;
            sbyte dy = f.input.moveY;
            bool upAttackPurgeJump = dy > 0 && (f.grounded || f.state == FighterState.JumpSquat);

            if (f.input.Down(SmashInputFrame.BtnUlt))
            {
                cs.EnqueueDial(DialActionKind.Ult, dx, dy, DialQueueTTL);
                if (f.isLocalHuman) cs.PushInputLog("R/F");
            }
            if (f.input.Down(SmashInputFrame.BtnSpecial))
            {
                if (upAttackPurgeJump) { cs.PurgeKind(DialActionKind.Jump); f.bufJumpT = 0f; }
                cs.EnqueueDial(DialActionKind.Special, dx, dy, DialQueueTTL);
                if (f.isLocalHuman) cs.PushInputLog(FormatInputToken("L", dx, dy));
            }
            if (f.input.Down(SmashInputFrame.BtnHeavy))
            {
                if (upAttackPurgeJump) { cs.PurgeKind(DialActionKind.Jump); f.bufJumpT = 0f; }
                cs.EnqueueDial(DialActionKind.Heavy, dx, dy, DialQueueTTL);
                if (f.isLocalHuman) cs.PushInputLog(FormatInputToken("K", dx, dy));
            }
            if (f.input.Down(SmashInputFrame.BtnLight))
            {
                if (upAttackPurgeJump) { cs.PurgeKind(DialActionKind.Jump); f.bufJumpT = 0f; }
                // Allow deliberate J -> J (Jab1 -> Jab2) while transitioning out of a Special/Hook (e.g. Phantom SpecSide -> J -> J),
                // while keeping strict anti-mash deduplication during Jab1/Jab2!
                bool allowJabPair = dx == 0 && dy == 0 && ((sim != null && sim.HasActiveHook(f.slot))
                    || (f.state == FighterState.Attack && f.activeMove != MoveId.Jab1 && f.activeMove != MoveId.Jab2 && f.activeMove != MoveId.Jab3));
                cs.EnqueueDial(DialActionKind.Light, dx, dy, DialQueueTTL, allowSamePair: allowJabPair);
                if (f.isLocalHuman) cs.PushInputLog(FormatInputToken("J", dx, dy));
            }
            if (f.input.Down(SmashInputFrame.BtnJump))
            {
                // S + Space on a one-way platform is a drop-through, NEVER queue an air jump!
                if (!(dy < 0 && f.grounded && f.standingPlatform >= 0))
                {
                    cs.EnqueueDial(DialActionKind.Jump, dx, dy, DialQueueTTL * 0.72f);
                    if (f.isLocalHuman) cs.PushInputLog("Space");
                }
            }
        }

        static string FormatInputToken(string btn, sbyte dx, sbyte dy)
        {
            if (dy > 0) return "W+" + btn;
            if (dy < 0) return "S+" + btn;
            if (dx != 0) return (dx > 0 ? "D+" : "A+") + btn;
            return btn;
        }

        public static string FormatDialQueuePreview(FighterComboState cs)
        {
            if (cs == null || cs.dialCount <= 0) return "";
            string s = "";
            for (int i = 0; i < cs.dialCount; i++)
            {
                var d = cs.dialQueue[i];
                string tok = d.kind switch
                {
                    DialActionKind.Jump => "Space",
                    DialActionKind.Light => FormatInputToken("J", d.dirX, d.dirY),
                    DialActionKind.Heavy => FormatInputToken("K", d.dirX, d.dirY),
                    DialActionKind.Special => FormatInputToken("L", d.dirX, d.dirY),
                    DialActionKind.Ult => "R/F",
                    _ => ""
                };
                if (i > 0) s += " → ";
                s += tok;
            }
            return s;
        }

        // ================================================================== FIFO Dial-a-Combo Execution (Idle & Cancel)

        /// <summary>
        /// Tries to consume an executable entry from the Crisp 2-Slot MK Buffer when fighter is free (Idle/Run/Air/Land/JumpSquat).
        /// Never suffers head-of-line blocking: impossible Jump/CD entries are evicted automatically!
        /// </summary>
        public static bool TryStartFromDialQueue(SmashSim sim, SmashFighter f)
        {
            var cs = f.comboState;
            if (cs.dialCount <= 0) return false;

            // If Phantom's spectral chain hook is actively reeling an enemy in, hold follow-up until arrival!
            if (sim.HasActiveHook(f.slot)) return false;

            for (int i = 0; i < cs.dialCount; i++)
            {
                var front = cs.dialQueue[i];

                // Jump handling: never let an impossible Jump (0 jumps in air) or JumpSquat W-tap block attacks behind it!
                if (front.kind == DialActionKind.Jump)
                {
                    if (f.state == FighterState.JumpSquat)
                        continue; // allow W + J/K/L behind it to cancel JumpSquat into an Up-Attack!
                    bool canJumpNow = f.grounded || f.coyoteT > 0f || f.jumpsLeft > 0;
                    if (!canJumpNow)
                    {
                        cs.RemoveDialAt(i);
                        i--;
                        continue;
                    }
                    // Legitimate Jump at index 0 -> let StepFighter locomotion take it right now!
                    if (i == 0) return false;
                    continue;
                }

                // Short juggle jump-up hold (max 0.10s) so pre-dialed Space -> J doesn't swing at the floor!
                if (cs.juggleJumpHoldT > 0f)
                {
                    var vic = GetLastVictim(sim, f);
                    if (vic == null || !vic.Alive || f.pos.y >= vic.pos.y - 1.15f)
                        cs.juggleJumpHoldT = 0f;
                    else
                        return false;
                }

                // Short post-GroundBounce hold (max 0.12s) until victim hits floor!
                if (cs.bounceHoldT > 0f && !cs.victimBouncedFlag)
                    return false;

                if (front.kind == DialActionKind.Ult)
                {
                    if (f.ultCharge < 99.5f) { cs.RemoveDialAt(i); i--; continue; }
                    cs.RemoveDialAt(i);
                    f.bufUltT = 0f;
                    if (front.dirX != 0) f.facing = front.dirX > 0 ? 1 : -1;
                    f.StartMove(MoveId.Ultimate);
                    return true;
                }

                MoveId desired = ResolveMoveForDial(f, front, fromAttack: false, out int specialCdIdx);
                if (desired == MoveId.None || (specialCdIdx >= 0 && f.specialCooldowns[specialCdIdx] > 0f))
                {
                    cs.RemoveDialAt(i);
                    i--;
                    continue;
                }

                // Post-GroundBounce Slam-Land forgiveness: pressing K slightly before touching floor snaps cleanly
                // to NeutralHeavy for ANY fighter who has a DownAir -> NeutralHeavy groundSnap cancel route!
                bool snapGround = false;
                if (!f.grounded && front.kind == DialActionKind.Heavy && front.dirY == 0
                    && cs.historyLen > 0 && cs.history[cs.historyLen - 1] == MoveId.DownAir && f.pos.y < 2.8f
                    && HasGroundSnapRule(f.fighterId, MoveId.DownAir, MoveId.NeutralHeavy))
                {
                    desired = MoveId.NeutralHeavy;
                    snapGround = true;
                }

                // Consume this entry and drop any stale blocked entries before it
                for (int k = i; k >= 0; k--) cs.RemoveDialAt(k);
                if (cs.dialCount > 0) cs.dialQueue[0].ttl = Mathf.Max(cs.dialQueue[0].ttl, DialQueueTTL);
                ClearLegacyBuffer(f, front.kind);

                // MK Combo Step-In Magnetism: if continuing an active combo from neutral/air, subtly face & track victim!
                SmashFighter victim = GetLastVictim(sim, f);
                bool inActiveCombo = f.comboTimer > 0f && victim != null && victim.Alive
                    && (victim.state == FighterState.Hitstun || victim.state == FighterState.Launch || victim.freezeT > 0.05f);

                if (inActiveCombo && Vector2.Distance(f.pos, victim.pos) < 4.8f)
                {
                    float dx = victim.pos.x - f.pos.x;
                    if (Mathf.Abs(dx) > 0.08f) f.facing = dx >= 0f ? 1 : -1;
                }
                else if (front.dirX != 0)
                {
                    f.facing = front.dirX > 0 ? 1 : -1;
                }

                if (snapGround)
                {
                    f.pos.y = 0f;
                    f.vel.y = 0f;
                    f.grounded = true;
                    f.standingPlatform = -1;
                }

                if (f.state == FighterState.JumpSquat && (desired == MoveId.UpLight || desired == MoveId.UpHeavy || desired == MoveId.SpecUp))
                {
                    f.grounded = true;
                    f.bufJumpT = 0f;
                }

                f.StartMove(desired);

                if (inActiveCombo)
                    ApplyComboStepIn(f, victim, desired, diveAssist: desired == MoveId.SpecDown && !f.grounded, autoFace: true, groundSnap: snapGround);

                PlaySwingSfx(front.kind);
                return true;
            }
            return false;
        }

        /// <summary>
        /// When jumping normally out of Idle/Run while an enemy is launched in an active combo,
        /// gently bias jump horizontal velocity toward the juggled victim and pop queued Jump.
        /// </summary>
        public static void OnNormalJumpTaken(SmashSim sim, SmashFighter f)
        {
            var cs = f.comboState;
            cs.PurgeKind(DialActionKind.Jump);

            var victim = GetLastVictim(sim, f);
            if (f.comboTimer > 0f && victim != null && victim.Alive && !victim.grounded
                && (victim.state == FighterState.Launch || victim.state == FighterState.Hitstun))
            {
                float dx = victim.pos.x - f.pos.x;
                if (Mathf.Abs(dx) > 0.08f) f.facing = dx >= 0f ? 1 : -1;
                f.vel.x = Mathf.Clamp(dx * 3.8f, -f.Arch.airSpeed * 1.15f, f.Arch.airSpeed * 1.15f);
                cs.juggleJumpHoldT = 0.10f;
            }
        }

        /// <summary>
        /// Tries to cancel the currently active attack from the Crisp 2-Slot MK Buffer.
        /// Zero head-of-line blocking: if slot 0 cannot legally cancel out of activeMove, checks slot 1 immediately!
        /// </summary>
        public static bool TryCancelFromDialQueue(SmashSim sim, SmashFighter f)
        {
            if (f == null || f.state != FighterState.Attack) return false;
            var cs = f.comboState;
            if (cs.dialCount <= 0) return false;

            // Wait for Phantom's Hook chain to finish reeling enemy in before firing queued follow-up!
            if (sim.HasActiveHook(f.slot)) return false;

            var mv = f.activeMoveSpec;
            SmashFighter victim = GetLastVictim(sim, f);
            var rules = SmashComboDB.GetCancelRules(f.fighterId);

            for (int idx = 0; idx < cs.dialCount; idx++)
            {
                var front = cs.dialQueue[idx];

                // 1. Launcher Jump-Cancel (W+J -> Space -> Aerial juggle!)
                if (front.kind == DialActionKind.Jump)
                {
                    bool isLauncher = (mv.flags & MoveFlags.Launcher) != 0 || f.activeMove == MoveId.UpLight || f.activeMove == MoveId.UpHeavy;
                    if (!isLauncher)
                        continue; // Non-launcher: do NOT block attack buttons behind an accidental Jump!

                    float minJumpCancelT = mv.cancelAt > 0f ? mv.cancelAt : (mv.startup + mv.active * 0.40f);
                    if (f.moveHitConfirmed && f.stateT >= minJumpCancelT)
                    {
                        for (int k = idx; k >= 0; k--) cs.RemoveDialAt(k);
                        f.bufJumpT = 0f;
                        f.grounded = false;
                        f.standingPlatform = -1;
                        f.vel.y = f.Arch.jumpVel * 0.98f;
                        f.jumpsLeft = Mathf.Max(0, f.Arch.maxJumps - 1);

                        if (victim != null && victim.Alive)
                        {
                            float dx = victim.pos.x - f.pos.x;
                            if (Mathf.Abs(dx) > 0.08f) f.facing = dx >= 0f ? 1 : -1;
                            f.vel.x = Mathf.Clamp(dx * 3.8f, -f.Arch.airSpeed * 1.15f, f.Arch.airSpeed * 1.15f);
                        }

                        cs.juggleJumpHoldT = 0.10f;
                        f.SetState(FighterState.AirRise);
                        SmashFX.I?.SpawnJumpRing(f.pos, f.Arch.accentColor);
                        ProcAudio.Play(Sfx.Vault, 0.55f);
                        return true;
                    }
                    // Launcher Jump is valid and waiting for hit/cancel frame -> preserve order (Space before Aerial!)
                    return false;
                }

                // 2. Ultimate cancel on any hit-confirm
                if (front.kind == DialActionKind.Ult)
                {
                    if (f.ultCharge < 99.5f) continue;
                    if (f.moveHitConfirmed && f.stateT >= mv.startup + 0.04f)
                    {
                        for (int k = idx; k >= 0; k--) cs.RemoveDialAt(k);
                        f.bufUltT = 0f;
                        if (victim != null && victim.Alive)
                            f.facing = victim.pos.x >= f.pos.x ? 1 : -1;
                        f.StartMove(MoveId.Ultimate);
                        return true;
                    }
                    return false;
                }

                // Wait briefly for victim ground-bounce if previous hit was a GroundBounce spike!
                if (cs.bounceHoldT > 0f && !cs.victimBouncedFlag)
                    return false;

                // 3. Resolve exact move from this buffer entry
                MoveId desired = ResolveMoveForDial(f, front, fromAttack: true, out int specialCdIdx);
                if (desired == MoveId.None || (specialCdIdx >= 0 && f.specialCooldowns[specialCdIdx] > 0f))
                    continue;

                // 4. Hero-Specific Cancel Rules (custom startup speedups, auto-face, dive assist, ground snap!)
                if (f.moveHitConfirmed && rules.Length > 0)
                {
                    for (int rIdx = 0; rIdx < rules.Length; rIdx++)
                    {
                        var r = rules[rIdx];
                        if (r.fromMove != f.activeMove) continue;

                        bool matches = r.toMove == desired
                            || (r.groundSnap && front.kind == DialActionKind.Heavy && front.dirY == 0 && r.toMove == MoveId.NeutralHeavy);
                        if (!matches) continue;

                        float reqT = Mathf.Min(r.minStateT, mv.startup + mv.active * 0.60f);
                        if (f.stateT < reqT) return false; // Valid route: wait crisply for cancel frame

                        if (mv.multiHits >= 3 && f.hitsLandedThisMove < mv.multiHits - 1 && f.stateT < mv.startup + mv.active * 0.68f)
                            return false;

                        ExecuteComboCancel(sim, f, victim, front, idx, r.toMove, r.startupScale, r.autoFaceVictim, r.diveAssist, r.groundSnap);
                        return true;
                    }
                }

                // 5. Standard Jab1 -> Jab2 -> Jab3 (and Jab1/2 -> UpLight/DownLight) allowed at cancelAt (even on whiff!)
                bool naturalJabFlow =
                    (f.activeMove == MoveId.Jab1 && (desired == MoveId.Jab2 || desired == MoveId.UpLight || desired == MoveId.DownLight))
                    || (f.activeMove == MoveId.Jab2 && (desired == MoveId.Jab3 || desired == MoveId.UpLight || desired == MoveId.DownLight));
                if (naturalJabFlow && mv.cancelAt > 0f)
                {
                    if (f.stateT < mv.cancelAt) return false;
                    ExecuteComboCancel(sim, f, victim, front, idx, desired, startupScale: 0.90f, autoFace: f.moveHitConfirmed, diveAssist: false, groundSnap: false);
                    return true;
                }

                // 6. Universal MK Hit-Confirm Cancel (Light -> Light/Heavy/Special and Heavy -> Special!)
                if (f.moveHitConfirmed)
                {
                    bool fromLight = IsLightMove(f.activeMove);
                    bool fromHeavy = IsHeavyMove(f.activeMove);
                    bool toSpecial = IsSpecialMove(desired);
                    bool toHeavy = IsHeavyMove(desired);
                    bool toLight = IsLightMove(desired);

                    bool sameMove = desired == f.activeMove;
                    bool allowed = !sameMove && (
                        (fromLight && (toHeavy || toSpecial || (toLight && desired != MoveId.Jab1)))
                        || (fromHeavy && toSpecial)
                    );

                    if (allowed)
                    {
                        float universalMinT = mv.cancelAt > 0f ? mv.cancelAt : (mv.startup + mv.active * 0.55f);
                        if (f.stateT < universalMinT) return false;
                        float su = toHeavy ? 0.78f : 0.86f;
                        ExecuteComboCancel(sim, f, victim, front, idx, desired, su, autoFace: true, diveAssist: false, groundSnap: false);
                        return true;
                    }
                }
            }

            return false;
        }

        static void ExecuteComboCancel(SmashSim sim, SmashFighter f, SmashFighter victim, DialEntry entry, int queueIndex, MoveId targetMove,
            float startupScale, bool autoFace, bool diveAssist, bool groundSnap)
        {
            var cs = f.comboState;
            for (int k = queueIndex; k >= 0; k--) cs.RemoveDialAt(k);
            if (cs.dialCount > 0) cs.dialQueue[0].ttl = Mathf.Max(cs.dialQueue[0].ttl, DialQueueTTL);
            ClearLegacyBuffer(f, entry.kind);
            cs.bounceHoldT = 0f;
            cs.victimBouncedFlag = false;

            if (autoFace && victim != null && victim.Alive)
            {
                float dx = victim.pos.x - f.pos.x;
                if (Mathf.Abs(dx) > 0.05f) f.facing = dx >= 0f ? 1 : -1;
            }
            else if (entry.dirX != 0)
            {
                f.facing = entry.dirX > 0 ? 1 : -1;
            }

            if (groundSnap && !f.grounded)
            {
                f.pos.y = 0f;
                f.vel.y = 0f;
                f.grounded = true;
                f.standingPlatform = -1;
                SmashFX.I?.SpawnDust(f.pos, 4, 0.9f);
            }

            f.StartMove(targetMove);

            if (startupScale > 0.1f && startupScale < 0.99f)
                f.activeMoveSpec.startup *= startupScale;

            ApplyComboStepIn(f, victim, targetMove, diveAssist, autoFace, groundSnap);

            SmashFX.I?.SpawnAfterimage(f.pos, f.Arch.accentColor, f.Arch.heightScale);
            PlaySwingSfx(entry.kind);
        }

        static void ApplyComboStepIn(SmashFighter f, SmashFighter victim, MoveId targetMove, bool diveAssist, bool autoFace, bool groundSnap)
        {
            if (victim == null || !victim.Alive) return;

            float dx = victim.pos.x - f.pos.x;
            float dist = Mathf.Abs(dx);
            float dy = victim.pos.y - f.pos.y;

            // Dash-through / Blink turnaround brake (Ronin Iai, Frost Ice Slide, Chronos TimeBlink, Berserk Rush):
            // Brake residual dash velocity and lunge cleanly into strike range toward the stunned/frozen victim!
            if (autoFace && dist > 0.6f && dist < 4.8f && f.grounded
                && (f.fighterId == FighterId.Ronin || f.fighterId == FighterId.Frost || f.fighterId == FighterId.Chronos || f.fighterId == FighterId.Berserk))
            {
                f.vel.x = f.facing * Mathf.Clamp((dist - 1.15f) * 6.8f, 1.8f, 15.0f);
                return;
            }

            // Dive assist (Titan ForwardAir -> SpecDown, Spark SpecUp -> SpecDown, Phantom DownAir -> SpecDown):
            // Track directly toward the airborne/bouncing victim during startup so the slam hits right as active opens!
            if (diveAssist)
            {
                Vector2 delta = (victim.pos + Vector2.up * 0.45f) - f.pos;
                f.vel.x = Mathf.Clamp(delta.x * 5.8f, -15f, 15f);
                f.vel.y = Mathf.Clamp(delta.y * 5.5f + 2.2f, -14.5f, 10.5f);
                return;
            }

            // DownAir slam-over arc: when chaining into DownAir while victim is level or slightly above,
            // give a crisp athletic hop-over lift so the downward spike crushes cleanly through the victim!
            if (!f.grounded && targetMove == MoveId.DownAir)
            {
                if (dist > 0.25f && dist < 4.5f)
                    f.vel.x = f.facing * Mathf.Clamp(dist * 4.5f, 1.5f, 11.5f);
                if (dy > -0.45f && dy < 3.0f)
                    f.vel.y = Mathf.Max(f.vel.y, Mathf.Clamp((dy + 0.95f) * 5.2f, 4.5f, 12.5f));
                return;
            }

            // Ground step-in magnetism: close small gaps (1.3m..3.6m) so long MK ground chains NEVER whiff!
            if (f.grounded && !groundSnap && targetMove != MoveId.SpecSide && dist > 1.25f && dist < 3.6f)
            {
                f.vel.x = f.facing * Mathf.Clamp((dist - 1.05f) * 5.2f, 2.0f, 10.5f);
            }
            // Mid-air juggle alignment: keep attacker gently synced horizontally & vertically with juggled victim!
            else if (!f.grounded)
            {
                if (dist > 0.25f && dist < 4.6f)
                    f.vel.x = f.facing * Mathf.Clamp(dist * 4.2f, 1.5f, 11.0f);
                if (dy > -0.6f && dy < 3.2f && targetMove != MoveId.SpecDown)
                    f.vel.y = Mathf.Max(f.vel.y, Mathf.Clamp(dy * 5.2f + 3.6f, 3.4f, 11.8f));
            }
        }

        // ================================================================== MK Combo Hit Physics & Finisher Detection

        /// <summary>
        /// Called inside SmashSim.ApplyHit right before final damage is subtracted.
        /// Tracks landed moves, detects MK combo completion, applies finishers, and returns
        /// an optional MK ComboStepRole so SmashSim applies controlled stagger/pop-up/juggle/bounce physics!
        /// </summary>
        public static ComboStepRole? OnHitLanded(SmashSim sim, SmashFighter attacker, SmashFighter victim, in MoveSpec mv, Vector2 hitPos, ref float dmg)
        {
            if (attacker == null || victim == null) return null;
            var cs = attacker.comboState;

            // Reset chain if combo started fresh or victim changed
            bool freshCombo = attacker.comboHits <= 1 || (cs.lastVictimSlot != -1 && cs.lastVictimSlot != victim.slot);
            if (freshCombo)
            {
                if (sim.IsTraining && attacker.isLocalHuman && !cs.demoActive && cs.trialMatchedSteps > 0 && cs.celebrateT <= 0f)
                {
                    SetTrialFeedback(cs, "Цепочка сброшена — манекен восстановился. Попробуй чуть ровнее!", false, true);
                }
                cs.ResetChain();
            }

            cs.lastVictimSlot = victim.slot;

            // Deduplicate multi-hit waves of the SAME attack cast so e.g. 5-hit SpecNeutral counts as 1 step
            if (cs.lastRecordedCastSeq != cs.moveCastSeq)
            {
                cs.lastRecordedCastSeq = cs.moveCastSeq;
                cs.PushMove(mv.id);
            }

            var combos = SmashComboDB.GetCombos(attacker.fighterId);
            if (combos.Length == 0) return null;

            // 1. Check if ANY signature combo's full sequence matches the tail of attacker's history!
            ComboDef completed = null;
            for (int i = 0; i < combos.Length; i++)
            {
                var c = combos[i];
                if ((cs.triggeredMask & (1u << i)) != 0) continue;
                if (MatchesSuffix(cs, c.steps))
                {
                    cs.triggeredMask |= (1u << i);
                    completed = c;
                    break;
                }
            }

            if (completed != null)
            {
                // Wipe any residual buffered taps after landing a combo finisher so fighter never swings into empty air!
                cs.ClearDialQueue();
                ApplyComboFinisher(sim, attacker, victim, completed, hitPos, ref dmg);
                sim.NotifyComboFinisher(attacker.slot, completed);
            }

            // 2. Determine the active MK ComboStepRole for controlled keep-in/juggle/bounce physics!
            ComboStepRole? activeRole = completed != null
                ? ComboStepRole.Finisher
                : DetermineBestMatchedStepRole(cs, combos, sim.IsTraining);

            if (activeRole == ComboStepRole.GroundBounce)
            {
                cs.bounceHoldT = 0.12f;
                cs.victimBouncedFlag = false;
            }

            // 3. Update live Training Mode Combo Trial step tracker
            if (sim.IsTraining && attacker.isLocalHuman)
            {
                UpdateTrainingTrialProgress(sim, attacker, mv.id, completed);
            }

            return activeRole;
        }

        /// <summary>
        /// Shapes victim knockback & hitstun according to Mortal Kombat combo physics so long
        /// 5-8 step combos stay crisp, readable, and within reach until the final Finisher!
        /// </summary>
        public static void ApplyComboHitPhysics(SmashFighter attacker, SmashFighter victim, in MoveSpec mv, int hitDir, ComboStepRole? role,
            ref float kbX, ref float kbY, ref float hitstun, ref bool wallBounce, ref bool groundBounce)
        {
            if (attacker == null || victim == null) return;

            // Even outside an exact registered combo, keep aerial hit-confirm feeling smooth!
            if (!role.HasValue)
                return;

            switch (role.Value)
            {
                case ComboStepRole.GroundStagger:
                    // Keep enemy standing right in front of attacker with wide MK stagger window!
                    kbX = hitDir * Mathf.Clamp(Mathf.Abs(kbX) * 0.42f, 1.0f, 2.4f);
                    kbY = 0f;
                    hitstun = Mathf.Max(hitstun, 0.84f);
                    wallBounce = false;
                    groundBounce = false;
                    break;

                case ComboStepRole.StunRestand:
                    // Extender (Iai-Dash, Chain Spin, Heavy Stagger, Hook): locks enemy stunned in front!
                    kbX = hitDir * Mathf.Clamp(Mathf.Abs(kbX) * 0.26f, 0.6f, 2.0f);
                    kbY = Mathf.Clamp(kbY * 0.35f, 0f, 3.2f);
                    hitstun = Mathf.Max(hitstun, 1.08f);
                    wallBounce = false;
                    groundBounce = false;
                    break;

                case ComboStepRole.PopUp:
                    // Iconic MK floaty pop-up launcher: high, close, and easy to jump-follow!
                    kbX = hitDir * Mathf.Clamp(Mathf.Abs(kbX) * 0.40f, 0.7f, 1.8f);
                    kbY = Mathf.Clamp(Mathf.Max(kbY, 12.0f), 11.6f, 13.0f);
                    hitstun = Mathf.Max(hitstun, 1.38f);
                    wallBounce = false;
                    groundBounce = false;
                    break;

                case ComboStepRole.AirJuggle:
                    // Keeps juggled victim floating cleanly right next to attacker in mid-air!
                    kbX = hitDir * Mathf.Clamp(Mathf.Abs(kbX) * 0.36f, 1.2f, 2.8f);
                    kbY = Mathf.Clamp(Mathf.Max(kbY * 0.65f, 7.2f), 6.8f, 9.6f);
                    hitstun = Mathf.Max(hitstun, 1.08f);
                    wallBounce = false;
                    groundBounce = false;
                    // Classic MK / anime air-rave lift for attacker so both fighters stay level!
                    if (!attacker.grounded)
                        attacker.vel.y = Mathf.Max(attacker.vel.y, 4.8f);
                    break;

                case ComboStepRole.GroundBounce:
                    // Spikes enemy straight into stone floor for a dramatic MK Ground Bounce re-launch!
                    kbX = hitDir * Mathf.Clamp(Mathf.Abs(kbX) * 0.45f, 0.8f, 2.2f);
                    kbY = -16.5f;
                    hitstun = Mathf.Max(hitstun, 1.25f);
                    groundBounce = true;
                    wallBounce = false;
                    break;

                case ComboStepRole.Finisher:
                    // FULL brutal MK finisher knockback!
                    kbX *= 1.18f;
                    kbY = Mathf.Max(kbY * 1.12f, 5.5f);
                    hitstun = Mathf.Max(hitstun, 0.78f);
                    break;
            }
        }

        public static void OnVictimGroundBounced(SmashSim sim, SmashFighter victim)
        {
            if (victim == null) return;
            for (int i = 0; i < sim.Fighters.Count; i++)
            {
                var f = sim.Fighters[i];
                if (f.comboState.lastVictimSlot == victim.slot)
                {
                    f.comboState.victimBouncedFlag = true;
                    f.comboState.bounceHoldT = 0f;
                }
            }
        }

        public static void OnComboReset(SmashSim sim, SmashFighter f)
        {
            if (f == null) return;
            var cs = f.comboState;
            if (sim.IsTraining && f.isLocalHuman && !cs.demoActive && cs.trialMatchedSteps > 0 && cs.celebrateT <= 0f)
            {
                var combos = SmashComboDB.GetCombos(f.fighterId);
                if (combos.Length > 0)
                {
                    int idx = Mathf.Clamp(cs.selectedTrialIdx, 0, combos.Length - 1);
                    if (cs.trialMatchedSteps < combos[idx].steps.Length)
                        SetTrialFeedback(cs, "Пауза слишком длинная — цепочка сброшена! Нажми [G] или [H] (Демо)", false, true);
                }
            }
            cs.ResetChain();
        }

        public static void TickState(SmashSim sim, SmashFighter f, float dt)
        {
            if (f == null) return;
            var cs = f.comboState;
            if (cs.trialFeedbackT > 0f) cs.trialFeedbackT = Mathf.Max(0f, cs.trialFeedbackT - dt);
            if (cs.celebrateT > 0f) cs.celebrateT = Mathf.Max(0f, cs.celebrateT - dt);
            if (cs.lastFinisherT > 0f) cs.lastFinisherT = Mathf.Max(0f, cs.lastFinisherT - dt);
            if (cs.juggleJumpHoldT > 0f) cs.juggleJumpHoldT = Mathf.Max(0f, cs.juggleJumpHoldT - dt);
            if (cs.bounceHoldT > 0f) cs.bounceHoldT = Mathf.Max(0f, cs.bounceHoldT - dt);

            // Track live combo timing window on last hit victim (including Frost's Solid Freeze!) for Practice Mode timing bar
            var victim = GetLastVictim(sim, f);
            if (victim != null && victim.Alive && victim.freezeT > 0.05f)
            {
                cs.comboWindowRemT = victim.freezeT;
                if (victim.freezeT > cs.comboWindowMaxT) cs.comboWindowMaxT = victim.freezeT;
            }
            else if (victim != null && victim.Alive && (victim.state == FighterState.Hitstun || victim.state == FighterState.Launch) && victim.hitstunT > 0f)
            {
                cs.comboWindowRemT = victim.hitstunT;
                if (victim.hitstunT > cs.comboWindowMaxT) cs.comboWindowMaxT = victim.hitstunT;
            }
            else if (sim.HasActiveHook(f.slot))
            {
                cs.comboWindowRemT = 1f;
                cs.comboWindowMaxT = 1f;
            }
            else
            {
                cs.comboWindowRemT = 0f;
                cs.comboWindowMaxT = 0f;
            }
        }

        // ================================================================== Auto-Demo Runner (Practice Mode [H])

        /// <summary>
        /// Drives the local fighter smoothly through the currently selected ComboDef in Training Mode
        /// so the player can SEE the exact rhythm, spacing, and visual flow of every MK combo!
        /// </summary>
        public static SmashInputFrame StepAutoDemo(SmashSim sim, SmashFighter f, float dt)
        {
            var inp = new SmashInputFrame();
            var cs = f.comboState;
            if (!cs.demoActive) return inp;

            var combos = SmashComboDB.GetCombos(f.fighterId);
            if (combos.Length == 0) { cs.StopDemo(); return inp; }

            var combo = combos[Mathf.Clamp(cs.selectedTrialIdx, 0, combos.Length - 1)];

            // Finished all steps: hold briefly to show off finisher, then return control!
            if (cs.demoStepIdx >= combo.steps.Length)
            {
                cs.demoFinishHoldT -= dt;
                if (cs.demoFinishHoldT <= 0f)
                {
                    cs.StopDemo();
                    SetTrialFeedback(cs, "Демо завершено! Жми [G] и повтори сам!", true, false);
                }
                return inp;
            }

            if (cs.demoWaitT > 0f)
            {
                cs.demoWaitT -= dt;
                return inp;
            }

            cs.demoStepElapsedT += dt;
            var step = combo.steps[cs.demoStepIdx];
            var dummy = sim.Fighters.Count > 1 ? sim.Fighters[1] : null;
            sbyte dirToDummy = (dummy != null && dummy.pos.x < f.pos.x) ? (sbyte)-1 : (sbyte)1;

            // Step 1: If step has already landed (matched count advanced!), advance to next step with a readable beat!
            if (cs.demoSentMoveForStep && cs.trialMatchedSteps >= cs.demoExpectedMatches)
            {
                cs.demoStepIdx++;
                cs.demoJumpedForStep = false;
                cs.demoSentMoveForStep = false;
                cs.demoStepElapsedT = 0f;
                // Wait a slight calm beat so the player clearly sees the rhythm!
                cs.demoWaitT = cs.demoStepIdx >= combo.steps.Length ? 0f : 0.08f;
                if (cs.demoStepIdx >= combo.steps.Length)
                    cs.demoFinishHoldT = 1.6f;
                return inp;
            }

            // Safety timeout if anything gets blocked/interrupted
            if (cs.demoStepElapsedT > 2.4f)
            {
                cs.StopDemo();
                SetTrialFeedback(cs, "Демо остановлено — жми [G] для сброса позиции", false, false);
                return inp;
            }

            // Step 2: If this step requires a Jump before the aerial attack, press Space first!
            if (step.needJumpFirst && !cs.demoJumpedForStep)
            {
                if (f.state == FighterState.Attack && !f.moveHitConfirmed)
                    return inp;
                inp.buttons |= SmashInputFrame.BtnJump;
                inp.pressed |= SmashInputFrame.BtnJump;
                inp.moveX = dirToDummy;
                cs.demoJumpedForStep = true;
                cs.demoWaitT = 0.06f;
                return inp;
            }

            // Step 3: Press the exact button + direction for this ComboStep!
            if (!cs.demoSentMoveForStep)
            {
                // Don't press during Phantom's active hook reel-in until hook starts reeling
                if (cs.demoStepIdx > 0 && sim.HasActiveHook(f.slot))
                    return inp;

                cs.demoExpectedMatches = cs.demoStepIdx + 1;
                FillInputForMove(step.move, dirToDummy, ref inp);
                cs.demoSentMoveForStep = true;
                return inp;
            }

            // Gently steer toward dummy in mid-air (and during Valkyrie FreeFlight) while waiting for hit confirm
            if (dummy != null && (!f.grounded || (f.state == FighterState.Attack && (f.activeMoveSpec.flags & MoveFlags.FreeFlight) != 0)))
            {
                inp.moveX = dirToDummy;
                if (f.state == FighterState.Attack && (f.activeMoveSpec.flags & MoveFlags.FreeFlight) != 0)
                    inp.moveY = dummy.pos.y >= f.pos.y - 0.3f ? (sbyte)1 : (sbyte)-1;
            }

            return inp;
        }

        static void FillInputForMove(MoveId mid, sbyte dirToDummy, ref SmashInputFrame inp)
        {
            switch (mid)
            {
                case MoveId.Jab1:
                case MoveId.Jab2:
                case MoveId.Jab3:
                case MoveId.NeutralAir:
                    inp.buttons |= SmashInputFrame.BtnLight;
                    inp.pressed |= SmashInputFrame.BtnLight;
                    break;
                case MoveId.SideLight:
                case MoveId.ForwardAir:
                    inp.moveX = dirToDummy;
                    inp.buttons |= SmashInputFrame.BtnLight;
                    inp.pressed |= SmashInputFrame.BtnLight;
                    break;
                case MoveId.UpLight:
                case MoveId.UpAir:
                    inp.moveY = 1;
                    inp.buttons |= SmashInputFrame.BtnLight;
                    inp.pressed |= SmashInputFrame.BtnLight;
                    break;
                case MoveId.DownLight:
                case MoveId.DownAir:
                    inp.moveY = -1;
                    inp.buttons |= SmashInputFrame.BtnLight;
                    inp.pressed |= SmashInputFrame.BtnLight;
                    break;
                case MoveId.NeutralHeavy:
                    inp.buttons |= SmashInputFrame.BtnHeavy;
                    inp.pressed |= SmashInputFrame.BtnHeavy;
                    break;
                case MoveId.SideHeavy:
                    inp.moveX = dirToDummy;
                    inp.buttons |= SmashInputFrame.BtnHeavy;
                    inp.pressed |= SmashInputFrame.BtnHeavy;
                    break;
                case MoveId.UpHeavy:
                    inp.moveY = 1;
                    inp.buttons |= SmashInputFrame.BtnHeavy;
                    inp.pressed |= SmashInputFrame.BtnHeavy;
                    break;
                case MoveId.DownHeavy:
                    inp.moveY = -1;
                    inp.buttons |= SmashInputFrame.BtnHeavy;
                    inp.pressed |= SmashInputFrame.BtnHeavy;
                    break;
                case MoveId.SpecNeutral:
                    inp.buttons |= SmashInputFrame.BtnSpecial;
                    inp.pressed |= SmashInputFrame.BtnSpecial;
                    break;
                case MoveId.SpecSide:
                    inp.moveX = dirToDummy;
                    inp.buttons |= SmashInputFrame.BtnSpecial;
                    inp.pressed |= SmashInputFrame.BtnSpecial;
                    break;
                case MoveId.SpecUp:
                    inp.moveY = 1;
                    inp.buttons |= SmashInputFrame.BtnSpecial;
                    inp.pressed |= SmashInputFrame.BtnSpecial;
                    break;
                case MoveId.SpecDown:
                    inp.moveY = -1;
                    inp.buttons |= SmashInputFrame.BtnSpecial;
                    inp.pressed |= SmashInputFrame.BtnSpecial;
                    break;
                case MoveId.Ultimate:
                    inp.buttons |= SmashInputFrame.BtnUlt;
                    inp.pressed |= SmashInputFrame.BtnUlt;
                    break;
            }
        }

        // ================================================================== Unique MK Finisher Payoffs

        static void ApplyComboFinisher(SmashSim sim, SmashFighter attacker, SmashFighter victim, ComboDef combo, Vector2 hitPos, ref float dmg)
        {
            var cs = attacker.comboState;
            cs.lastFinisherName = combo.name;
            cs.lastFinisherT = 2.4f;

            switch (combo.finisher)
            {
                // ---- RONIN (Инквизитор)
                case ComboFinisherKind.InquisitorMark:
                    dmg *= 1.35f;
                    victim.shieldHp = Mathf.Max(0f, victim.shieldHp - 45f);
                    attacker.specialCooldowns[1] = 0f;
                    attacker.ultCharge = Mathf.Min(100f, attacker.ultCharge + 16f);
                    sim.GlobalSlowMoT = Mathf.Max(sim.GlobalSlowMoT, 0.14f);
                    SmashFX.I?.SpawnInkSlash(hitPos, attacker.facing, true, attacker.fighterId);
                    SmashFX.I?.SpawnGroundShockwave(victim.pos, attacker.Arch.accentColor, 2.6f);
                    break;

                case ComboFinisherKind.VortexExecute:
                    dmg *= 1.40f;
                    victim.burnT = Mathf.Max(victim.burnT, 3.0f);
                    victim.burnAttacker = attacker.slot;
                    attacker.ultCharge = Mathf.Min(100f, attacker.ultCharge + 20f);
                    sim.GlobalSlowMoT = Mathf.Max(sim.GlobalSlowMoT, 0.18f);
                    SmashFX.I?.SpawnHitBurst(hitPos, new Color(0.95f, 0.16f, 0.12f), true, false, attacker.fighterId, attacker.facing);
                    SmashFX.I?.SpawnInkSlash(hitPos, attacker.facing, true, attacker.fighterId);
                    break;

                case ComboFinisherKind.IaiExecution:
                    dmg *= 1.50f;
                    attacker.specialCooldowns[1] = 0f;
                    attacker.ultCharge = Mathf.Min(100f, attacker.ultCharge + 25f);
                    sim.GlobalSlowMoT = Mathf.Max(sim.GlobalSlowMoT, 0.24f);
                    SmashFX.I?.SpawnInkSlash(hitPos, attacker.facing, true, attacker.fighterId);
                    SmashFX.I?.SpawnGroundShockwave(hitPos, new Color(1f, 0.22f, 0.12f), 3.4f);
                    SmashFX.I?.SpawnGroundBloodPool(victim.pos, true);
                    break;

                // ---- TITAN (Палач)
                case ComboFinisherKind.ArmorCrush:
                    dmg *= 1.35f;
                    victim.shieldHp = Mathf.Max(0f, victim.shieldHp - 65f);
                    attacker.powerBuffT = Mathf.Max(attacker.powerBuffT, 4.0f);
                    attacker.ultCharge = Mathf.Min(100f, attacker.ultCharge + 16f);
                    sim.GlobalSlowMoT = Mathf.Max(sim.GlobalSlowMoT, 0.14f);
                    SmashFX.I?.SpawnEarthSpikes(victim.pos, 2.2f, 3);
                    SmashFX.I?.SpawnRageBurst(attacker.pos, 2.0f);
                    break;

                case ComboFinisherKind.AnvilSlam:
                    dmg *= 1.42f;
                    victim.groundBounceAvail = true;
                    attacker.ultCharge = Mathf.Min(100f, attacker.ultCharge + 20f);
                    sim.GlobalSlowMoT = Mathf.Max(sim.GlobalSlowMoT, 0.18f);
                    SmashFX.I?.SpawnEarthSpikes(victim.pos, 2.8f, 4);
                    SmashFX.I?.SpawnGroundShockwave(victim.pos, attacker.Arch.accentColor, 3.0f);
                    break;

                case ComboFinisherKind.SeismicVerdict:
                    dmg *= 1.50f;
                    victim.burnT = Mathf.Max(victim.burnT, 3.5f);
                    victim.burnAttacker = attacker.slot;
                    attacker.shieldHp = 100f;
                    attacker.ultCharge = Mathf.Min(100f, attacker.ultCharge + 25f);
                    sim.GlobalSlowMoT = Mathf.Max(sim.GlobalSlowMoT, 0.24f);
                    SmashFX.I?.SpawnEarthSpikes(victim.pos, 3.4f, 5);
                    SmashFX.I?.SpawnGroundShockwave(victim.pos, new Color(1f, 0.45f, 0.12f), 3.8f);
                    break;

                // ---- SPARK (Оборотень)
                case ComboFinisherKind.FeralFrenzy:
                    dmg *= 1.35f;
                    victim.burnT = Mathf.Max(victim.burnT, 3.5f);
                    victim.burnAttacker = attacker.slot;
                    attacker.speedBuffT = Mathf.Max(attacker.speedBuffT, 4.5f);
                    attacker.ultCharge = Mathf.Min(100f, attacker.ultCharge + 16f);
                    sim.GlobalSlowMoT = Mathf.Max(sim.GlobalSlowMoT, 0.14f);
                    SmashFX.I?.SpawnRageBurst(attacker.pos, 2.1f);
                    SmashFX.I?.SpawnGroundBloodPool(victim.pos, false);
                    break;

                case ComboFinisherKind.SkyPredator:
                    dmg *= 1.40f;
                    attacker.jumpsLeft = attacker.Arch.maxJumps;
                    attacker.ultCharge = Mathf.Min(100f, attacker.ultCharge + 20f);
                    sim.GlobalSlowMoT = Mathf.Max(sim.GlobalSlowMoT, 0.18f);
                    SmashFX.I?.SpawnJumpRing(attacker.pos, new Color(1f, 0.46f, 0.16f));
                    SmashFX.I?.SpawnInkSlash(hitPos, attacker.facing, true, attacker.fighterId);
                    break;

                case ComboFinisherKind.BloodMoonDive:
                    dmg *= 1.50f;
                    attacker.hp = Mathf.Min(attacker.maxHp, attacker.hp + 110f);
                    attacker.displayHp = Mathf.Max(attacker.displayHp, attacker.hp);
                    victim.burnT = Mathf.Max(victim.burnT, 4.0f);
                    victim.burnAttacker = attacker.slot;
                    attacker.specialCooldowns[2] = 0f;
                    attacker.specialCooldowns[3] = 0f;
                    attacker.ultCharge = Mathf.Min(100f, attacker.ultCharge + 25f);
                    sim.GlobalSlowMoT = Mathf.Max(sim.GlobalSlowMoT, 0.24f);
                    SmashFX.I?.SpawnHealBurst(attacker.pos);
                    SmashFX.I?.SpawnGroundShockwave(victim.pos, new Color(0.95f, 0.18f, 0.12f), 3.4f);
                    SmashFX.I?.SpawnGroundBloodPool(victim.pos, true);
                    break;

                // ---- PHANTOM (Жнец Костей)
                case ComboFinisherKind.SoulHarvest:
                    dmg *= 1.35f;
                    attacker.hp = Mathf.Min(attacker.maxHp, attacker.hp + 95f);
                    attacker.displayHp = Mathf.Max(attacker.displayHp, attacker.hp);
                    attacker.ultCharge = Mathf.Min(100f, attacker.ultCharge + 16f);
                    sim.GlobalSlowMoT = Mathf.Max(sim.GlobalSlowMoT, 0.14f);
                    SmashFX.I?.SpawnHealBurst(attacker.pos);
                    SmashFX.I?.SpawnGroundBloodPool(victim.pos, true);
                    break;

                case ComboFinisherKind.ShadowReap:
                    dmg *= 1.42f;
                    attacker.hp = Mathf.Min(attacker.maxHp, attacker.hp + 115f);
                    attacker.displayHp = Mathf.Max(attacker.displayHp, attacker.hp);
                    victim.chillT = Mathf.Max(victim.chillT, 4.0f);
                    attacker.ultCharge = Mathf.Min(100f, attacker.ultCharge + 20f);
                    sim.GlobalSlowMoT = Mathf.Max(sim.GlobalSlowMoT, 0.18f);
                    SmashFX.I?.SpawnHealBurst(attacker.pos);
                    SmashFX.I?.SpawnGroundShockwave(victim.pos, new Color(0.84f, 0.16f, 0.20f), 3.0f);
                    break;

                case ComboFinisherKind.ReaperExecution:
                    dmg *= 1.50f;
                    attacker.hp = Mathf.Min(attacker.maxHp, attacker.hp + 150f);
                    attacker.displayHp = Mathf.Max(attacker.displayHp, attacker.hp);
                    victim.chillT = Mathf.Max(victim.chillT, 4.0f);
                    attacker.specialCooldowns[1] = 0f;
                    attacker.specialCooldowns[2] = 0f;
                    attacker.ultCharge = Mathf.Min(100f, attacker.ultCharge + 25f);
                    sim.GlobalSlowMoT = Mathf.Max(sim.GlobalSlowMoT, 0.24f);
                    SmashFX.I?.SpawnHealBurst(attacker.pos);
                    SmashFX.I?.SpawnGroundShockwave(victim.pos, new Color(0.90f, 0.14f, 0.18f), 3.6f);
                    SmashFX.I?.SpawnGroundBloodPool(victim.pos, true);
                    break;

                // ---- ARCANUS (Чумной Еретик)
                case ComboFinisherKind.PlagueBeam:
                    dmg *= 1.35f;
                    victim.chillT = Mathf.Max(victim.chillT, 3.5f);
                    attacker.specialCooldowns[1] = Mathf.Max(0f, attacker.specialCooldowns[1] - 1.2f);
                    attacker.ultCharge = Mathf.Min(100f, attacker.ultCharge + 16f);
                    sim.GlobalSlowMoT = Mathf.Max(sim.GlobalSlowMoT, 0.14f);
                    SmashFX.I?.SpawnGroundShockwave(victim.pos, attacker.Arch.accentColor, 2.6f);
                    break;

                case ComboFinisherKind.AbyssalAscent:
                    dmg *= 1.42f;
                    victim.burnT = Mathf.Max(victim.burnT, 3.5f);
                    victim.burnAttacker = attacker.slot;
                    victim.shieldHp = Mathf.Max(0f, victim.shieldHp - 55f);
                    attacker.ultCharge = Mathf.Min(100f, attacker.ultCharge + 20f);
                    sim.GlobalSlowMoT = Mathf.Max(sim.GlobalSlowMoT, 0.18f);
                    SmashFX.I?.SpawnHitBurst(hitPos, attacker.Arch.accentColor, true, false, attacker.fighterId, attacker.facing);
                    break;

                case ComboFinisherKind.VoidVerdict:
                    dmg *= 1.50f;
                    victim.burnT = Mathf.Max(victim.burnT, 4.0f);
                    victim.burnAttacker = attacker.slot;
                    victim.chillT = Mathf.Max(victim.chillT, 4.0f);
                    attacker.specialCooldowns[1] = 0f;
                    attacker.specialCooldowns[2] = 0f;
                    attacker.ultCharge = Mathf.Min(100f, attacker.ultCharge + 25f);
                    sim.GlobalSlowMoT = Mathf.Max(sim.GlobalSlowMoT, 0.24f);
                    SmashFX.I?.SpawnGroundShockwave(victim.pos, new Color(0.84f, 0.22f, 0.18f), 3.6f);
                    SmashFX.I?.SpawnGroundBloodPool(victim.pos, true);
                    break;

                // ---- VALKYRIE (Серафим Кары)
                case ComboFinisherKind.AegisJudgement:
                    dmg *= 1.35f;
                    victim.shieldHp = Mathf.Max(0f, victim.shieldHp - 80f);
                    attacker.shieldHp = Mathf.Min(100f, attacker.shieldHp + 40f);
                    attacker.ultCharge = Mathf.Min(100f, attacker.ultCharge + 16f);
                    sim.GlobalSlowMoT = Mathf.Max(sim.GlobalSlowMoT, 0.14f);
                    SmashFX.I?.SpawnGroundShockwave(victim.pos, attacker.Arch.accentColor, 2.8f);
                    break;

                case ComboFinisherKind.SeraphimDive:
                    dmg *= 1.42f;
                    attacker.jumpsLeft = attacker.Arch.maxJumps;
                    victim.burnT = Mathf.Max(victim.burnT, 3.0f);
                    victim.burnAttacker = attacker.slot;
                    attacker.ultCharge = Mathf.Min(100f, attacker.ultCharge + 20f);
                    sim.GlobalSlowMoT = Mathf.Max(sim.GlobalSlowMoT, 0.18f);
                    SmashFX.I?.SpawnJumpRing(attacker.pos, attacker.Arch.accentColor);
                    SmashFX.I?.SpawnGroundShockwave(victim.pos, attacker.Arch.accentColor, 3.0f);
                    break;

                case ComboFinisherKind.HeavenlyExecution:
                    dmg *= 1.50f;
                    attacker.hp = Mathf.Min(attacker.maxHp, attacker.hp + 90f);
                    attacker.displayHp = Mathf.Max(attacker.displayHp, attacker.hp);
                    attacker.specialCooldowns[2] = 0f;
                    attacker.specialCooldowns[3] = 0f;
                    attacker.ultCharge = Mathf.Min(100f, attacker.ultCharge + 25f);
                    sim.GlobalSlowMoT = Mathf.Max(sim.GlobalSlowMoT, 0.24f);
                    SmashFX.I?.SpawnHeavenSpear(victim.pos.x, 0f, 1.35f, 0.60f);
                    SmashFX.I?.SpawnHealBurst(attacker.pos);
                    SmashFX.I?.SpawnGroundShockwave(victim.pos, new Color(1f, 0.80f, 0.30f), 3.6f);
                    break;

                // ---- PYRO (Пиромант)
                case ComboFinisherKind.InfernoBreath:
                    dmg *= 1.35f;
                    victim.burnT = Mathf.Max(victim.burnT, 4.5f);
                    victim.burnAttacker = attacker.slot;
                    attacker.powerBuffT = Mathf.Max(attacker.powerBuffT, 3.5f);
                    attacker.ultCharge = Mathf.Min(100f, attacker.ultCharge + 16f);
                    sim.GlobalSlowMoT = Mathf.Max(sim.GlobalSlowMoT, 0.14f);
                    SmashFX.I?.SpawnRageBurst(attacker.pos, 2.0f);
                    break;

                case ComboFinisherKind.PyroMeteor:
                    dmg *= 1.42f;
                    victim.burnT = Mathf.Max(victim.burnT, 4.5f);
                    victim.burnAttacker = attacker.slot;
                    victim.groundBounceAvail = true;
                    attacker.ultCharge = Mathf.Min(100f, attacker.ultCharge + 20f);
                    sim.GlobalSlowMoT = Mathf.Max(sim.GlobalSlowMoT, 0.18f);
                    SmashFX.I?.SpawnGroundShockwave(victim.pos, new Color(1f, 0.45f, 0.10f), 3.2f);
                    break;

                case ComboFinisherKind.CremationVerdict:
                    dmg *= 1.50f;
                    victim.burnT = Mathf.Max(victim.burnT, 5.0f);
                    victim.burnAttacker = attacker.slot;
                    attacker.specialCooldowns[2] = 0f;
                    attacker.ultCharge = Mathf.Min(100f, attacker.ultCharge + 25f);
                    sim.GlobalSlowMoT = Mathf.Max(sim.GlobalSlowMoT, 0.24f);
                    SmashFX.I?.SpawnRageBurst(victim.pos, 3.2f);
                    SmashFX.I?.SpawnGroundShockwave(victim.pos, new Color(1f, 0.38f, 0.08f), 3.8f);
                    break;

                // ---- FROST (Рыцарь Мора)
                case ComboFinisherKind.IceShatter:
                    dmg *= 1.35f;
                    victim.chillT = Mathf.Max(victim.chillT, 4.5f);
                    attacker.shieldHp = Mathf.Min(100f, attacker.shieldHp + 40f);
                    attacker.ultCharge = Mathf.Min(100f, attacker.ultCharge + 16f);
                    sim.GlobalSlowMoT = Mathf.Max(sim.GlobalSlowMoT, 0.14f);
                    SmashFX.I?.SpawnIcePrison(victim.pos, 0.55f);
                    SmashFX.I?.SpawnGroundShockwave(victim.pos, new Color(0.55f, 0.92f, 1f), 2.8f);
                    break;

                case ComboFinisherKind.GlacierBreaker:
                    dmg *= 1.42f;
                    victim.freezeT = Mathf.Max(victim.freezeT, 1.0f);
                    attacker.shieldHp = 100f;
                    attacker.ultCharge = Mathf.Min(100f, attacker.ultCharge + 20f);
                    sim.GlobalSlowMoT = Mathf.Max(sim.GlobalSlowMoT, 0.18f);
                    SmashFX.I?.SpawnIcePrison(victim.pos, 1.0f);
                    SmashFX.I?.SpawnGroundShockwave(victim.pos, new Color(0.60f, 0.94f, 1f), 3.2f);
                    break;

                case ComboFinisherKind.PermafrostExecution:
                    dmg *= 1.50f;
                    victim.freezeT = Mathf.Max(victim.freezeT, 1.2f);
                    attacker.shieldHp = 100f;
                    attacker.specialCooldowns[1] = 0f;
                    attacker.specialCooldowns[3] = 0f;
                    attacker.ultCharge = Mathf.Min(100f, attacker.ultCharge + 25f);
                    sim.GlobalSlowMoT = Mathf.Max(sim.GlobalSlowMoT, 0.24f);
                    SmashFX.I?.SpawnIcePrison(victim.pos, 1.2f);
                    SmashFX.I?.SpawnGroundShockwave(victim.pos, new Color(0.48f, 0.95f, 1f), 3.8f);
                    break;

                // ---- VECTOR (Арбалетчик)
                case ComboFinisherKind.SilverExecution:
                    dmg *= 1.35f;
                    victim.shieldHp = Mathf.Max(0f, victim.shieldHp - 60f);
                    attacker.speedBuffT = Mathf.Max(attacker.speedBuffT, 3.5f);
                    attacker.ultCharge = Mathf.Min(100f, attacker.ultCharge + 16f);
                    sim.GlobalSlowMoT = Mathf.Max(sim.GlobalSlowMoT, 0.14f);
                    SmashFX.I?.SpawnGroundShockwave(victim.pos, attacker.Arch.accentColor, 2.6f);
                    break;

                case ComboFinisherKind.AcrobaticSalvo:
                    dmg *= 1.42f;
                    attacker.specialCooldowns[0] = 0f;
                    attacker.specialCooldowns[2] = 0f;
                    attacker.ultCharge = Mathf.Min(100f, attacker.ultCharge + 20f);
                    sim.GlobalSlowMoT = Mathf.Max(sim.GlobalSlowMoT, 0.18f);
                    SmashFX.I?.SpawnJumpRing(attacker.pos, attacker.Arch.accentColor);
                    break;

                case ComboFinisherKind.HunterHeadshot:
                    dmg *= 1.50f;
                    victim.shieldHp = 0f;
                    for (int c = 0; c < 4; c++) attacker.specialCooldowns[c] = 0f;
                    attacker.ultCharge = Mathf.Min(100f, attacker.ultCharge + 25f);
                    sim.GlobalSlowMoT = Mathf.Max(sim.GlobalSlowMoT, 0.24f);
                    SmashFX.I?.SpawnHitBurst(hitPos, new Color(1f, 0.85f, 0.35f), true, false, attacker.fighterId, attacker.facing);
                    SmashFX.I?.SpawnGroundBloodPool(victim.pos, true);
                    break;

                // ---- CHRONOS (Часовщик Рока)
                case ComboFinisherKind.ParadoxStrike:
                    dmg *= 1.35f;
                    victim.chillT = Mathf.Max(victim.chillT, 4.0f);
                    attacker.hp = Mathf.Min(attacker.maxHp, attacker.hp + 65f);
                    attacker.displayHp = Mathf.Max(attacker.displayHp, attacker.hp);
                    attacker.ultCharge = Mathf.Min(100f, attacker.ultCharge + 16f);
                    sim.GlobalSlowMoT = Mathf.Max(sim.GlobalSlowMoT, 0.14f);
                    SmashFX.I?.SpawnTimeGearBurst(victim.pos, 2.8f, 0.55f);
                    SmashFX.I?.SpawnHealBurst(attacker.pos);
                    break;

                case ComboFinisherKind.ChronoLoop:
                    dmg *= 1.42f;
                    attacker.hp = Mathf.Min(attacker.maxHp, attacker.hp + 85f);
                    attacker.displayHp = Mathf.Max(attacker.displayHp, attacker.hp);
                    attacker.speedBuffT = Mathf.Max(attacker.speedBuffT, 4.0f);
                    attacker.ultCharge = Mathf.Min(100f, attacker.ultCharge + 20f);
                    sim.GlobalSlowMoT = Mathf.Max(sim.GlobalSlowMoT, 0.18f);
                    SmashFX.I?.SpawnTimeGearBurst(attacker.pos, 2.6f, 0.55f);
                    SmashFX.I?.SpawnHealBurst(attacker.pos);
                    break;

                case ComboFinisherKind.TimelessExecution:
                    dmg *= 1.50f;
                    victim.freezeT = Mathf.Max(victim.freezeT, 1.0f);
                    attacker.hp = Mathf.Min(attacker.maxHp, attacker.hp + 120f);
                    attacker.displayHp = Mathf.Max(attacker.displayHp, attacker.hp);
                    attacker.specialCooldowns[1] = 0f;
                    attacker.specialCooldowns[3] = 0f;
                    attacker.ultCharge = Mathf.Min(100f, attacker.ultCharge + 25f);
                    sim.GlobalSlowMoT = Mathf.Max(sim.GlobalSlowMoT, 0.24f);
                    SmashFX.I?.SpawnTimeGearBurst(victim.pos, 3.8f, 0.72f);
                    SmashFX.I?.SpawnHealBurst(attacker.pos);
                    break;

                // ---- BERSERK (Берсерк Крови)
                case ComboFinisherKind.BloodyRush:
                    dmg *= 1.35f;
                    victim.burnT = Mathf.Max(victim.burnT, 4.0f);
                    victim.burnAttacker = attacker.slot;
                    attacker.hp = Mathf.Min(attacker.maxHp, attacker.hp + 75f);
                    attacker.displayHp = Mathf.Max(attacker.displayHp, attacker.hp);
                    attacker.ultCharge = Mathf.Min(100f, attacker.ultCharge + 16f);
                    sim.GlobalSlowMoT = Mathf.Max(sim.GlobalSlowMoT, 0.14f);
                    SmashFX.I?.SpawnRageBurst(attacker.pos, 2.2f);
                    SmashFX.I?.SpawnGroundBloodPool(victim.pos, true);
                    break;

                case ComboFinisherKind.CrimsonCorkscrew:
                    dmg *= 1.42f;
                    victim.burnT = Mathf.Max(victim.burnT, 4.0f);
                    victim.burnAttacker = attacker.slot;
                    attacker.powerBuffT = Mathf.Max(attacker.powerBuffT, 4.0f);
                    attacker.ultCharge = Mathf.Min(100f, attacker.ultCharge + 20f);
                    sim.GlobalSlowMoT = Mathf.Max(sim.GlobalSlowMoT, 0.18f);
                    SmashFX.I?.SpawnRageBurst(victim.pos, 2.6f);
                    SmashFX.I?.SpawnInkSlash(hitPos, attacker.facing, true, attacker.fighterId);
                    break;

                case ComboFinisherKind.BerserkBloodbath:
                    dmg *= 1.50f;
                    attacker.hp = Mathf.Min(attacker.maxHp, attacker.hp + 160f);
                    attacker.displayHp = Mathf.Max(attacker.displayHp, attacker.hp);
                    attacker.powerBuffT = Mathf.Max(attacker.powerBuffT, 5.0f);
                    attacker.speedBuffT = Mathf.Max(attacker.speedBuffT, 5.0f);
                    attacker.specialCooldowns[1] = 0f;
                    attacker.specialCooldowns[2] = 0f;
                    attacker.ultCharge = Mathf.Min(100f, attacker.ultCharge + 25f);
                    sim.GlobalSlowMoT = Mathf.Max(sim.GlobalSlowMoT, 0.24f);
                    SmashFX.I?.SpawnRageBurst(victim.pos, 3.4f);
                    SmashFX.I?.SpawnHealBurst(attacker.pos);
                    SmashFX.I?.SpawnGroundBloodPool(victim.pos, true);
                    break;
            }

            // Dramatic MK Finisher banner + audio punch!
            sim.ShowBanner($"КАЗНЬ-КОМБО: «{combo.name}»!", 1.55f);
            ProcAudio.Play(Sfx.HitCrit, 0.92f);
            ProcAudio.Play(Sfx.AbilityReady, 0.78f);
        }

        // ================================================================== Training Trial Progress

        static void UpdateTrainingTrialProgress(SmashSim sim, SmashFighter attacker, MoveId landedMove, ComboDef completedAny)
        {
            var combos = SmashComboDB.GetCombos(attacker.fighterId);
            if (combos.Length == 0) return;

            var cs = attacker.comboState;
            cs.selectedTrialIdx = Mathf.Clamp(cs.selectedTrialIdx, 0, combos.Length - 1);
            var activeTrial = combos[cs.selectedTrialIdx];

            if (completedAny != null)
            {
                // Only save player mastery when NOT in Auto-Demo!
                if (!cs.demoActive)
                    SmashComboDB.MarkLearned(completedAny.id);

                if (completedAny.id == activeTrial.id)
                {
                    cs.trialMatchedSteps = activeTrial.steps.Length;
                    if (!cs.demoActive)
                    {
                        cs.celebrateT = 2.6f;
                        SetTrialFeedback(cs, $"★ КОМБО «{activeTrial.name}» ОСВОЕНО! ★", true, false);
                    }
                    else
                    {
                        SetTrialFeedback(cs, $"▶ ДЕМО: «{activeTrial.name}» ВЫПОЛНЕНО!", true, false);
                    }
                    return;
                }
                else if (!cs.demoActive)
                {
                    SetTrialFeedback(cs, $"★ Выполнено «{completedAny.name}» (зачтено в прогресс!)", true, false);
                }
            }

            int matched = ComputePrefixSuffixMatch(cs, activeTrial.steps);
            if (matched > cs.trialMatchedSteps)
            {
                cs.trialMatchedSteps = matched;
                if (matched < activeTrial.steps.Length)
                {
                    var next = activeTrial.steps[matched];
                    string prefix = cs.demoActive ? "ДЕМО" : "ДАЛЬШЕ";
                    SetTrialFeedback(cs, $"{prefix}: [{next.inputHint}] — {next.moveLabel} ({next.phaseTag})", false, false);
                    ProcAudio.Play(Sfx.Click, 0.42f);
                }
            }
            else if (!cs.demoActive && cs.trialMatchedSteps > 0 && matched == 0 && cs.celebrateT <= 0f)
            {
                var expected = activeTrial.steps[Mathf.Min(cs.trialMatchedSteps, activeTrial.steps.Length - 1)];
                SetTrialFeedback(cs, $"Другой удар: нужен [{expected.inputHint}] ({expected.moveLabel})", false, true);
                cs.trialMatchedSteps = 0;
            }
            else
            {
                cs.trialMatchedSteps = matched;
            }
        }

        public static void SetTrialFeedback(FighterComboState cs, string msg, bool success, bool error)
        {
            cs.trialFeedback = msg;
            cs.trialFeedbackT = success ? 2.8f : 2.1f;
            cs.trialFeedbackSuccess = success;
            cs.trialFeedbackError = error;
        }

        // ================================================================== Matching & Move Resolution Helpers

        static ComboStepRole? DetermineBestMatchedStepRole(FighterComboState cs, ComboDef[] combos, bool isTraining)
        {
            // In Training Mode, prefer the currently selected trial if it matches the player's current prefix!
            if (isTraining && combos.Length > 0)
            {
                int selIdx = Mathf.Clamp(cs.selectedTrialIdx, 0, combos.Length - 1);
                var sel = combos[selIdx];
                int m = ComputePrefixSuffixMatch(cs, sel.steps);
                if (m > 0 && m <= sel.steps.Length)
                    return sel.steps[m - 1].role;
            }

            // Otherwise pick the longest matching prefix across all of this fighter's combos!
            int bestLen = 0;
            ComboStepRole? bestRole = null;
            for (int i = 0; i < combos.Length; i++)
            {
                var steps = combos[i].steps;
                int m = ComputePrefixSuffixMatch(cs, steps);
                if (m > bestLen && m <= steps.Length)
                {
                    bestLen = m;
                    bestRole = steps[m - 1].role;
                }
            }
            return bestRole;
        }

        static bool MatchesSuffix(FighterComboState cs, ComboStep[] steps)
        {
            int n = steps.Length;
            if (n == 0 || cs.historyLen < n) return false;
            int offset = cs.historyLen - n;
            for (int i = 0; i < n; i++)
            {
                if (cs.history[offset + i] != steps[i].move) return false;
            }
            return true;
        }

        static int ComputePrefixSuffixMatch(FighterComboState cs, ComboStep[] steps)
        {
            int maxLen = Mathf.Min(cs.historyLen, steps.Length);
            for (int len = maxLen; len >= 1; len--)
            {
                int offset = cs.historyLen - len;
                bool ok = true;
                for (int i = 0; i < len; i++)
                {
                    if (cs.history[offset + i] != steps[i].move) { ok = false; break; }
                }
                if (ok) return len;
            }
            return 0;
        }

        static MoveId ResolveMoveForDial(SmashFighter f, DialEntry d, bool fromAttack, out int specialCdIdx)
        {
            specialCdIdx = -1;
            if (d.kind == DialActionKind.Special)
            {
                if (d.dirY > 0) { specialCdIdx = 2; return MoveId.SpecUp; }
                if (d.dirY < 0) { specialCdIdx = 3; return MoveId.SpecDown; }
                if (d.dirX != 0) { specialCdIdx = 1; return MoveId.SpecSide; }
                specialCdIdx = 0;
                return MoveId.SpecNeutral;
            }
            if (d.kind == DialActionKind.Heavy)
            {
                if (!f.grounded)
                {
                    if (d.dirY > 0) return MoveId.UpAir;
                    if (d.dirY < 0) return MoveId.DownAir;
                    return MoveId.ForwardAir;
                }
                if (d.dirY > 0) return MoveId.UpHeavy;
                if (d.dirY < 0) return MoveId.DownHeavy;
                if (d.dirX != 0) return MoveId.SideHeavy;
                return MoveId.NeutralHeavy;
            }
            if (d.kind == DialActionKind.Light)
            {
                if (!f.grounded)
                {
                    if (d.dirY > 0) return MoveId.UpAir;
                    if (d.dirY < 0) return MoveId.DownAir;
                    // Drift-safe MK Air-Juggle Assist: if player is holding A/D to chase a launched enemy in mid-air
                    // and taps J while their active combo's next step expects NeutralAir, give them NeutralAir!
                    if (d.dirX != 0)
                    {
                        if (NextExpectedComboMove(f) == MoveId.NeutralAir)
                            return MoveId.NeutralAir;
                        return MoveId.ForwardAir;
                    }
                    return MoveId.NeutralAir;
                }
                if (d.dirY > 0) return MoveId.UpLight;
                if (d.dirY < 0) return MoveId.DownLight;
                // Natural Jab1 -> Jab2 -> Jab3 chain both during Attack cancel AND on relaxed Idle follow-ups!
                if (d.dirX == 0)
                {
                    MoveId prev = fromAttack
                        ? f.activeMove
                        : (f.comboTimer > 0f && f.comboState.historyLen > 0 ? f.comboState.history[f.comboState.historyLen - 1] : MoveId.None);
                    if (prev == MoveId.Jab1) return MoveId.Jab2;
                    if (prev == MoveId.Jab2) return MoveId.Jab3;
                }
                if (d.dirX != 0) return MoveId.SideLight;
                return MoveId.Jab1;
            }
            return MoveId.None;
        }

        static void ClearLegacyBuffer(SmashFighter f, DialActionKind kind)
        {
            switch (kind)
            {
                case DialActionKind.Jump: f.bufJumpT = 0f; break;
                case DialActionKind.Light: f.bufLightT = 0f; break;
                case DialActionKind.Heavy: f.bufHeavyT = 0f; break;
                case DialActionKind.Special: f.bufSpecT = 0f; break;
                case DialActionKind.Ult: f.bufUltT = 0f; break;
            }
        }

        static void PlaySwingSfx(DialActionKind kind)
        {
            if (kind == DialActionKind.Heavy) ProcAudio.Play(Sfx.KnifeSwing, 0.65f, 0.08f);
            else if (kind == DialActionKind.Special) ProcAudio.Play(Sfx.KnifeSwing, 0.55f, 0.12f);
            else ProcAudio.Play(Sfx.KnifeSwing, 0.45f, 0.15f);
        }

        static bool IsLightMove(MoveId m) =>
            m == MoveId.Jab1 || m == MoveId.Jab2 || m == MoveId.Jab3 || m == MoveId.SideLight || m == MoveId.UpLight || m == MoveId.DownLight
            || m == MoveId.NeutralAir || m == MoveId.ForwardAir || m == MoveId.UpAir || m == MoveId.DownAir;

        static bool IsHeavyMove(MoveId m) =>
            m == MoveId.NeutralHeavy || m == MoveId.SideHeavy || m == MoveId.UpHeavy || m == MoveId.DownHeavy;

        static bool IsSpecialMove(MoveId m) =>
            m == MoveId.SpecNeutral || m == MoveId.SpecSide || m == MoveId.SpecUp || m == MoveId.SpecDown;

        static bool HasGroundSnapRule(FighterId fid, MoveId from, MoveId to)
        {
            var rules = SmashComboDB.GetCancelRules(fid);
            for (int i = 0; i < rules.Length; i++)
                if (rules[i].groundSnap && rules[i].fromMove == from && rules[i].toMove == to) return true;
            return false;
        }

        /// <summary>
        /// Looks at the fighter's active combo history and returns the next expected MoveId of the best matching
        /// signature combo (if any), used for drift-safe aerial J -> NeutralAir forgiveness.
        /// </summary>
        static MoveId NextExpectedComboMove(SmashFighter f)
        {
            if (f == null || f.comboTimer <= 0f) return MoveId.None;
            var combos = SmashComboDB.GetCombos(f.fighterId);
            if (combos.Length == 0) return MoveId.None;
            var cs = f.comboState;

            int bestLen = 0;
            MoveId bestNext = MoveId.None;
            for (int i = 0; i < combos.Length; i++)
            {
                var steps = combos[i].steps;
                int m = ComputePrefixSuffixMatch(cs, steps);
                if (m > bestLen && m < steps.Length)
                {
                    bestLen = m;
                    bestNext = steps[m].move;
                }
            }
            return bestNext;
        }

        static SmashFighter GetLastVictim(SmashSim sim, SmashFighter attacker)
        {
            int vSlot = attacker.comboState.lastVictimSlot;
            if (vSlot >= 0 && vSlot < sim.Fighters.Count)
                return sim.Fighters[vSlot];
            return null;
        }
    }
}
