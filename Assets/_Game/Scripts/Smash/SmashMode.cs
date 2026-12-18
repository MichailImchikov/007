using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace FPS.Smash
{
    /// <summary>
    /// Root scene controller for the 2.5D Platform Fighter mode (Mode_Smash).
    /// Supports Solo (player + 1..5 AI bots = up to 6 fighters) AND full LAN / Internet (Unity Relay)
    /// multiplayer via NetGame (host-authoritative 60 Hz sim, 30 Hz state sync, client input & fighter pick).
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public class SmashMode : MonoBehaviour
    {
        public static SmashMode Instance { get; private set; }

        // Network sub-opcodes routed through NetGame Msg.Smash
        const byte OpPick = 0;      // Client -> Host: chosen FighterId + nick
        const byte OpInput = 1;     // Client -> Host: SmashInputFrame
        const byte OpRoster = 2;    // Host -> All: arena, stocks, fighter slots list
        const byte OpSnap = 3;      // Host -> All: 30 Hz positions, states, hp, ult, projectiles, hooks
        const byte OpFx = 4;        // Host -> All: hit burst, wall bounce, KO, shockwave, pickup
        const byte OpRestart = 5;   // Host -> All: restart match
        const byte OpFxEx = 6;      // Host -> All (reliable): beams, sky pillars, grapple, teleport telegraph, banners
        const byte OpProjSpawn = 7; // Host -> All (reliable): immediate projectile creation with velocity & flags
        const byte OpProjEnd = 8;   // Host -> All (reliable): immediate projectile end position
        const byte OpCombo = 9;     // Host -> All (reliable): combo counter banner sync

        public SmashArena Arena { get; private set; }
        public SmashSim Sim { get; private set; }
        public SmashCamera Cam { get; private set; }
        public SmashHUD Hud { get; private set; }

        readonly Dictionary<int, SmashInputFrame> remoteInputs = new Dictionary<int, SmashInputFrame>();
        readonly Dictionary<int, FighterId> remotePicks = new Dictionary<int, FighterId>();
        readonly Dictionary<int, string> remoteNicks = new Dictionary<int, string>();

        float accum;
        float netSnapT;
        float netInputT;
        float clientPickRetryT;
        bool paused;
        ushort prevHeld;
        ushort pendingLocalPressed;
        bool sentLocalPick;

        class ClientProjMirror
        {
            public int id;
            public FighterId ownerFighter;
            public GameObject go;
            public Vector2 pos;
            public Vector2 netTargetPos;
            public Vector2 vel;
            public bool gravityLob;
            public float age;
            public bool ended;
            public float endGraceT;
        }

        // Client mirror visuals for host-simulated projectiles, spectral chains, gravity runes & arena pickups
        readonly Dictionary<int, ClientProjMirror> clientProjMirrors = new Dictionary<int, ClientProjMirror>();
        readonly Dictionary<int, int> clientHookHandles = new Dictionary<int, int>();
        readonly Dictionary<int, GameObject> clientRuneVisuals = new Dictionary<int, GameObject>();
        readonly Dictionary<int, GameObject> clientPickupVisuals = new Dictionary<int, GameObject>();

        static readonly string[] BotNames = { "Ворон", "Кобра", "Гром", "Валькирия", "Призрак", "Беркут", "Шторм", "Тень" };

        void Awake()
        {
            Instance = this;
            Time.timeScale = 1f;
            GameInput.Blocked = false;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            ProcAudio.Init();
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void Start()
        {
            SmashFX.Ensure();
            Cam = SmashCamera.Ensure();
            Sim = new SmashSim();
            Hud = SmashHUD.Build(this);

            Sim.OnFxEvent += HandleSimFx;
            Sim.OnExtraFx += HandleSimExtraFx;
            Sim.OnProjectileSpawned += HandleSimProjSpawn;
            Sim.OnProjectileEnded += HandleSimProjEnd;
            Sim.OnComboChanged += HandleCombo;
            Sim.OnKO += HandleKO;

            if (!Net.IsClient)
            {
                BuildMatchHost();
            }
            else
            {
                // Client: build local placeholder arena & immediately send our chosen fighter to host
                Arena = SmashArena.Build(SmashSettings.SelectedArena);
                Sim.Init(Arena, transform);
                SendClientPick();
            }
        }

        // ================================================================== Match Setup (Solo or Host)

        void BuildMatchHost()
        {
            if (Arena) Destroy(Arena.gameObject);
            Arena = SmashArena.Build(SmashSettings.SelectedArena);
            Sim.IsTraining = SmashSettings.TrainingMode && !Net.Active;
            Sim.DummyMode = SmashSettings.TrainingDummy;
            Sim.Init(Arena, transform);

            // Clear old rigs
            for (int i = transform.childCount - 1; i >= 0; i--)
                Destroy(transform.GetChild(i).gameObject);

            if (Sim.IsTraining)
            {
                AddFighterAt(0, 0, CharacterLook.Local.nick, SmashSettings.LocalFighter, false, true, new Vector2(-3.2f, 0.05f));
                FighterId dummyChar = SmashSettings.LocalFighter == FighterId.Titan ? FighterId.Ronin : FighterId.Titan;
                AddFighterAt(1, 1000, "МАНЕКЕН", dummyChar, true, false, new Vector2(2.6f, 0.05f));
                Hud.RebuildFighters(Sim.Fighters);
                Cam.SnapTo(new Vector3(0f, 3.6f, -14.5f));
                Debug.Log($"[Smash] Training started on {Arena.Id} as {SmashSettings.LocalFighter}");
                return;
            }

            int slot = 0;

            // 1. Local human (offline player or network host)
            int localNetId = Net.Active ? NetGame.I.LocalId : 0;
            AddFighter(slot++, localNetId, CharacterLook.Local.nick, SmashSettings.LocalFighter, false, true);

            // 2. Already connected remote human players (LAN / Internet)
            if (Net.IsHost && NetGame.I)
            {
                foreach (var kv in remotePicks)
                {
                    if (slot >= SmashSettings.MaxFighters) break;
                    string nick = remoteNicks.TryGetValue(kv.Key, out var n) ? n : "Игрок " + kv.Key;
                    AddFighter(slot++, kv.Key, nick, kv.Value, false, false);
                }
            }

            // 3. AI Bots (fill up to requested bot count, max 6 total fighters!)
            int botsWanted = Mathf.Clamp(SmashSettings.BotCount, Net.IsHost ? 0 : 1, SmashSettings.MaxFighters - slot);
            var usedIds = new HashSet<FighterId> { SmashSettings.LocalFighter };
            for (int b = 0; b < botsWanted && slot < SmashSettings.MaxFighters; b++)
            {
                FighterId botChar = PickBotFighter(b, usedIds);
                usedIds.Add(botChar);
                AddFighter(slot++, 1000 + b, BotNames[b % BotNames.Length], botChar, true, false);
            }

            Hud.RebuildFighters(Sim.Fighters);
            Cam.SnapTo(new Vector3(0f, 4.0f, -16f));

            if (Net.IsHost) BroadcastRoster();
            Debug.Log($"[Smash] Match started on {Arena.Id} with {Sim.Fighters.Count} fighters (Net={Net.Active}, Host={Net.IsHost})");
        }

        FighterId PickBotFighter(int idx, HashSet<FighterId> used)
        {
            var all = SmashRoster.All;
            int start = Random.Range(0, all.Length);
            for (int i = 0; i < all.Length; i++)
            {
                var id = all[(start + idx + i) % all.Length].id;
                if (!used.Contains(id)) return id;
            }
            return all[(start + idx) % all.Length].id;
        }

        void AddFighter(int slot, int netId, string nick, FighterId fid, bool isBot, bool isLocalHuman)
        {
            Vector2 sp = Arena.SpawnPoints[slot % Arena.SpawnPoints.Count];
            AddFighterAt(slot, netId, nick, fid, isBot, isLocalHuman, sp);
        }

        void AddFighterAt(int slot, int netId, string nick, FighterId fid, bool isBot, bool isLocalHuman, Vector2 sp)
        {
            var f = new SmashFighter();
            f.Init(slot, netId, nick, fid, isBot, isLocalHuman, SmashSettings.Stocks, sp);
            f.SpawnRig(transform);
            Sim.Fighters.Add(f);
        }

        /// <summary>Training Mode helper: hot-swap local fighter without reloading the scene.</summary>
        public void TrainingSwitchFighter(FighterId fid)
        {
            if (!Sim.IsTraining || Sim.Fighters.Count == 0) return;
            SmashSettings.LocalFighter = fid;
            var me = Sim.Fighters[0];
            Vector2 keepPos = me.pos;
            float keepUlt = me.ultCharge;
            me.Init(0, 0, CharacterLook.Local.nick, fid, false, true, SmashSettings.Stocks, keepPos);
            me.ultCharge = keepUlt;
            me.SpawnRig(transform);
            SmashFX.I?.SpawnJumpRing(me.pos, me.Arch.accentColor);
            ProcAudio.Play(Sfx.Switch, 0.7f);
            Hud.RebuildFighters(Sim.Fighters);
            Sim.ShowBanner("БОЕЦ: " + me.Arch.name, 1.0f);
        }

        /// <summary>Training Mode helper: cycle passive dummy behavior (Stand / Shield / Jump).</summary>
        public void TrainingCycleDummy()
        {
            if (!Sim.IsTraining) return;
            Sim.DummyMode = (DummyBehavior)(((int)Sim.DummyMode + 1) % 3);
            SmashSettings.TrainingDummy = Sim.DummyMode;
            ProcAudio.Play(Sfx.Switch, 0.6f);
            Sim.ShowBanner("МАНЕКЕН: " + SmashSettings.DummyModeName(Sim.DummyMode).ToUpperInvariant(), 1.1f);
        }

        /// <summary>Training Mode helper: fill Ultimate to 100% and reset positions neatly to center.</summary>
        public void TrainingFillUltAndReset()
        {
            if (!Sim.IsTraining || Sim.Fighters.Count < 2) return;
            var me = Sim.Fighters[0];
            var dm = Sim.Fighters[1];
            me.ultCharge = 100f;
            me.hp = me.maxHp;
            me.pos = new Vector2(-3.0f, 0.05f); me.vel = Vector2.zero; me.facing = 1; me.SetState(FighterState.Idle);
            dm.hp = dm.maxHp; dm.displayHp = dm.maxHp; dm.shieldHp = 100f;
            dm.pos = new Vector2(2.4f, 0.05f); dm.vel = Vector2.zero; dm.facing = -1; dm.SetState(FighterState.Idle);
            SmashFX.I?.SpawnUltActivation(me.pos, me.Arch.accentColor, me.fighterId);
            ProcAudio.Play(Sfx.AbilityReady, 0.8f);
            Sim.ShowBanner("УЛЬТА 100% · ЖМИ [R] ИЛИ [F]!", 1.3f);
        }

        /// <summary>Training Mode helper: select a specific Combo Trial by index (0..N-1) and reset attempt state.</summary>
        public void TrainingSelectCombo(int idx)
        {
            if (!Sim.IsTraining || Sim.Fighters.Count == 0) return;
            var me = Sim.Fighters[0];
            var list = SmashComboDB.GetCombos(me.fighterId);
            if (list.Length == 0) return;
            idx = ((idx % list.Length) + list.Length) % list.Length;
            me.comboState.StopDemo();
            me.comboState.selectedTrialIdx = idx;
            me.comboState.ResetChain();
            me.comboState.ClearDialQueue();
            me.comboState.trialFeedback = "";
            me.comboState.trialFeedbackT = 0f;
            me.comboState.celebrateT = 0f;
            ProcAudio.Play(Sfx.Switch, 0.55f);
        }

        /// <summary>Training Mode helper: cycle Combo Trial forward/backward.</summary>
        public void TrainingCycleCombo(int delta)
        {
            if (!Sim.IsTraining || Sim.Fighters.Count == 0) return;
            var me = Sim.Fighters[0];
            TrainingSelectCombo(me.comboState.selectedTrialIdx + delta);
        }

        /// <summary>Training Mode helper: start/stop Auto-Demo showing the exact rhythm of the selected MK combo [H].</summary>
        public void TrainingToggleComboDemo()
        {
            if (!Sim.IsTraining || Sim.Fighters.Count < 2) return;
            var me = Sim.Fighters[0];
            var list = SmashComboDB.GetCombos(me.fighterId);
            if (list.Length == 0) return;

            if (me.comboState.demoActive)
            {
                me.comboState.StopDemo();
                SmashComboSystem.SetTrialFeedback(me.comboState, "Демо остановлено — теперь твоя очередь!", false, false);
                ProcAudio.Play(Sfx.Switch, 0.55f);
                return;
            }

            TrainingResetForCombo();
            me.comboState.demoActive = true;
            me.comboState.demoStepIdx = 0;
            me.comboState.demoJumpedForStep = false;
            me.comboState.demoSentMoveForStep = false;
            me.comboState.demoWaitT = 0.22f;
            me.comboState.demoStepElapsedT = 0f;
            me.comboState.demoFinishHoldT = 0f;
            me.comboState.demoExpectedMatches = 0;
            int idx = Mathf.Clamp(me.comboState.selectedTrialIdx, 0, list.Length - 1);
            SmashComboSystem.SetTrialFeedback(me.comboState, $"▶ ДЕМО: смотрим ритм «{list[idx].name}»…", false, false);
            Sim.ShowBanner("ДЕМО КОМБО", 0.9f);
        }

        /// <summary>Training Mode helper: place player & dummy at the ideal distance for the active Combo Trial and clear cooldowns.</summary>
        public void TrainingResetForCombo()
        {
            if (!Sim.IsTraining || Sim.Fighters.Count < 2) return;
            var me = Sim.Fighters[0];
            var dm = Sim.Fighters[1];
            float dist = 1.75f;
            var list = SmashComboDB.GetCombos(me.fighterId);
            if (list.Length > 0)
            {
                int idx = Mathf.Clamp(me.comboState.selectedTrialIdx, 0, list.Length - 1);
                dist = Mathf.Clamp(list[idx].idealStartDist, 1.3f, 6.5f);
            }
            me.hp = me.maxHp; me.displayHp = me.maxHp; me.shieldHp = 100f;
            me.burnT = 0f; me.chillT = 0f; me.freezeT = 0f; me.comboHits = 0; me.comboTimer = 0f;
            for (int c = 0; c < 4; c++) me.specialCooldowns[c] = 0f;
            me.pos = new Vector2(-dist * 0.5f, 0.05f); me.vel = Vector2.zero; me.facing = 1; me.grounded = true; me.standingPlatform = -1;
            me.jumpsLeft = me.Arch.maxJumps;
            me.SetState(FighterState.Idle);
            me.comboState.StopDemo();
            me.comboState.ResetChain();
            me.comboState.ClearDialQueue();
            me.comboState.celebrateT = 0f;

            dm.hp = dm.maxHp; dm.displayHp = dm.maxHp; dm.shieldHp = 100f;
            dm.burnT = 0f; dm.chillT = 0f; dm.freezeT = 0f; dm.hitstunT = 0f;
            dm.pos = new Vector2(dist * 0.5f, 0.05f); dm.vel = Vector2.zero; dm.facing = -1; dm.grounded = true; dm.standingPlatform = -1;
            dm.SetState(FighterState.Idle);

            SmashFX.I?.SpawnJumpRing(me.pos, me.Arch.accentColor);
            ProcAudio.Play(Sfx.Switch, 0.65f);
        }

        // ================================================================== Update Loop

        void Update()
        {
            var kb = Keyboard.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame)
                TogglePause(!paused);

            if (paused && !Net.Active) return;

            // Training Mode instant hotkeys (1-9, 0, - switch hero, T fill Ult, Y dummy mode, Tab toggle guide)
            if (Sim.IsTraining && kb != null && !paused)
            {
                if (kb.digit1Key.wasPressedThisFrame) TrainingSwitchFighter(FighterId.Ronin);
                else if (kb.digit2Key.wasPressedThisFrame) TrainingSwitchFighter(FighterId.Titan);
                else if (kb.digit3Key.wasPressedThisFrame) TrainingSwitchFighter(FighterId.Spark);
                else if (kb.digit4Key.wasPressedThisFrame) TrainingSwitchFighter(FighterId.Arcanus);
                else if (kb.digit5Key.wasPressedThisFrame) TrainingSwitchFighter(FighterId.Phantom);
                else if (kb.digit6Key.wasPressedThisFrame) TrainingSwitchFighter(FighterId.Valkyrie);
                else if (kb.digit7Key.wasPressedThisFrame) TrainingSwitchFighter(FighterId.Pyro);
                else if (kb.digit8Key.wasPressedThisFrame) TrainingSwitchFighter(FighterId.Frost);
                else if (kb.digit9Key.wasPressedThisFrame) TrainingSwitchFighter(FighterId.Vector);
                else if (kb.digit0Key.wasPressedThisFrame) TrainingSwitchFighter(FighterId.Chronos);
                else if (kb.minusKey.wasPressedThisFrame) TrainingSwitchFighter(FighterId.Berserk);
                else if (kb.tKey.wasPressedThisFrame) TrainingFillUltAndReset();
                else if (kb.yKey.wasPressedThisFrame) TrainingCycleDummy();
                else if (kb.gKey.wasPressedThisFrame) TrainingResetForCombo();
                else if (kb.hKey.wasPressedThisFrame) TrainingToggleComboDemo();
                else if (kb.leftBracketKey.wasPressedThisFrame) TrainingCycleCombo(-1);
                else if (kb.rightBracketKey.wasPressedThisFrame) TrainingCycleCombo(1);
                else if (kb.tabKey.wasPressedThisFrame) Hud?.ToggleTrainingGuide();
            }

            float rawDt = Mathf.Min(Time.deltaTime, 0.05f);
            float slowMult = Sim.GlobalSlowMoT > 0f ? 0.30f : 1f;
            float dt = rawDt * slowMult;

            // Read local player input and latch edge presses so high FPS (>120) NEVER drops a keypress!
            SmashInputFrame localInput = paused ? default : ReadLocalInput();
            // Any human combat or movement input immediately cancels Training Auto-Demo and hands control back!
            if (Sim.IsTraining && Sim.Fighters.Count > 0 && Sim.Fighters[0].comboState.demoActive
                && (localInput.pressed != 0 || localInput.moveX != 0 || localInput.moveY != 0))
            {
                Sim.Fighters[0].comboState.StopDemo();
                Sim.Fighters[0].comboState.ClearDialQueue();
            }
            pendingLocalPressed |= localInput.pressed;

            if (Net.IsClient)
            {
                // Self-healing handshake: keep requesting roster every 0.5s until fighters are populated!
                if (!sentLocalPick || Sim.Fighters.Count == 0)
                {
                    clientPickRetryT -= rawDt;
                    if (clientPickRetryT <= 0f && NetGame.I && NetGame.I.Running)
                    {
                        clientPickRetryT = 0.5f;
                        SendClientPick();
                    }
                }

                // Client sends input to host (~60 Hz or immediately on button press)
                netInputT -= rawDt;
                if (pendingLocalPressed != 0 || netInputT <= 0f)
                {
                    netInputT = 1f / 60f;
                    var sendFrame = localInput;
                    sendFrame.pressed = pendingLocalPressed;
                    pendingLocalPressed = 0;
                    SendClientInput(sendFrame);
                }

                // Client advances local clock, arena platforms, mirror projectiles & animation poses smoothly
                Sim.AdvanceClientClock(dt);
                TickClientMirrorVisuals(rawDt);
                for (int i = 0; i < Sim.Fighters.Count; i++)
                {
                    var f = Sim.Fighters[i];
                    f.stateT += dt;
                    f.UpdateVisual(rawDt, Sim.SimTime, Arena);
                }
                Cam.UpdateTracking(Sim.Fighters, Arena, rawDt);
                Hud.TickHUD(Sim, Cam.Cam, rawDt);
                return;
            }

            // Host / Solo: feed inputs & step 120 Hz deterministic simulation
            var fedLocal = localInput;
            fedLocal.pressed = pendingLocalPressed;
            for (int i = 0; i < Sim.Fighters.Count; i++)
            {
                var f = Sim.Fighters[i];
                if (f.isLocalHuman)
                {
                    f.input = fedLocal;
                }
                else if (!f.isBot && remoteInputs.TryGetValue(f.netId, out var ri))
                {
                    f.input = ri;
                }
            }

            accum += dt;
            int guard = 0;
            bool stepped = false;
            while (accum >= SmashSim.FixedDt && guard < 8)
            {
                Sim.Step(SmashSim.FixedDt);
                accum -= SmashSim.FixedDt;
                guard++;
                stepped = true;
                // Clear edge-presses ONLY once a sim step actually consumed them!
                pendingLocalPressed = 0;
                for (int i = 0; i < Sim.Fighters.Count; i++)
                {
                    var f = Sim.Fighters[i];
                    if (!f.isBot)
                    {
                        f.input.pressed = 0;
                        if (!f.isLocalHuman && remoteInputs.TryGetValue(f.netId, out var rri))
                        {
                            rri.pressed = 0;
                            remoteInputs[f.netId] = rri;
                        }
                    }
                }
            }
            if (!stepped && pendingLocalPressed != 0)
            {
                // Execute an immediate step on button-press frames for sub-frame input latency!
                Sim.Step(Mathf.Max(0.002f, accum));
                accum = 0f;
                pendingLocalPressed = 0;
                for (int i = 0; i < Sim.Fighters.Count; i++)
                    if (!Sim.Fighters[i].isBot) Sim.Fighters[i].input.pressed = 0;
            }

            // Update 3D articulated rigs, cloth physics, weapon smear trails
            for (int i = 0; i < Sim.Fighters.Count; i++)
                Sim.Fighters[i].UpdateVisual(rawDt, Sim.SimTime, Arena);

            Cam.UpdateTracking(Sim.Fighters, Arena, rawDt);
            Hud.TickHUD(Sim, Cam.Cam, rawDt);

            // Host broadcasts state snapshots at 30 Hz
            if (Net.IsHost)
            {
                netSnapT -= rawDt;
                if (netSnapT <= 0f)
                {
                    netSnapT = 1f / 30f;
                    BroadcastSnapshot();
                }
            }
        }

        // ================================================================== Input Reading (Keyboard + Mouse)

        SmashInputFrame ReadLocalInput()
        {
            var inp = new SmashInputFrame();
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            if (kb == null) return inp;

            int mx = 0, my = 0;
            if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) mx -= 1;
            if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) mx += 1;
            if (kb.wKey.isPressed || kb.upArrowKey.isPressed) my += 1;
            if (kb.sKey.isPressed || kb.downArrowKey.isPressed) my -= 1;
            inp.moveX = (sbyte)mx;
            inp.moveY = (sbyte)my;

            ushort held = 0;
            bool spaceHeld = kb.spaceKey.isPressed;
            bool wOrUpHeld = kb.wKey.isPressed || kb.upArrowKey.isPressed;
            if (spaceHeld || wOrUpHeld) held |= SmashInputFrame.BtnJump;
            if (kb.jKey.isPressed || (mouse != null && mouse.leftButton.isPressed)) held |= SmashInputFrame.BtnLight;
            if (kb.kKey.isPressed || (mouse != null && mouse.rightButton.isPressed)) held |= SmashInputFrame.BtnHeavy;
            if (kb.lKey.isPressed || kb.qKey.isPressed) held |= SmashInputFrame.BtnSpecial;
            if (kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed || kb.eKey.isPressed) held |= SmashInputFrame.BtnShield;
            if (kb.rKey.isPressed || kb.fKey.isPressed || kb.uKey.isPressed) held |= SmashInputFrame.BtnUlt;

            bool anyAttackHeld = (held & (SmashInputFrame.BtnLight | SmashInputFrame.BtnHeavy | SmashInputFrame.BtnSpecial)) != 0;

            // Avoid accidental jump when pressing W + Light/Heavy/Special for Up-Attacks!
            if (anyAttackHeld && !spaceHeld)
                held &= unchecked((ushort)~SmashInputFrame.BtnJump);

            ushort pressed = (ushort)(held & ~prevHeld);

            // CRITICAL FIX: Never generate a phantom BtnJump edge-press when releasing J/K/L while W is still held!
            // Only emit BtnJump pressed on an actual Space or W/Up key-down frame.
            bool rawJumpDown = kb.spaceKey.wasPressedThisFrame
                || (!anyAttackHeld && (kb.wKey.wasPressedThisFrame || kb.upArrowKey.wasPressedThisFrame));
            if ((pressed & SmashInputFrame.BtnJump) != 0 && !rawJumpDown)
                pressed &= unchecked((ushort)~SmashInputFrame.BtnJump);

            inp.buttons = held;
            inp.pressed = pressed;
            prevHeld = held;
            return inp;
        }

        // ================================================================== FX, Audio & Camera Juice

        void HandleSimFx(SmashFxEvent ev, Vector2 pos, int slot, Color color)
        {
            PlayFxLocal(ev, pos, slot, color);
            if (Net.IsHost) BroadcastFx(ev, pos, slot, color);
        }

        void HandleSimExtraFx(SmashExtraFx fx)
        {
            PlayExtraFxLocal(fx, isRemoteClient: false);
            if (Net.IsHost) BroadcastExtraFx(fx);
        }

        void HandleSimProjSpawn(SmashProjectile p)
        {
            if (!Net.IsHost || p == null) return;
            var ms = new MemoryStream();
            var w = new BinaryWriter(ms);
            w.Write(OpProjSpawn);
            w.Write(p.id);
            w.Write((byte)p.ownerFighter);
            w.Write(p.pos.x); w.Write(p.pos.y);
            w.Write(p.vel.x); w.Write(p.vel.y);
            w.Write(p.radius);
            byte pFlags = 0;
            if ((p.spec.flags & MoveFlags.LobGrenade) != 0) pFlags |= 1;
            if (p.gravityLob) pFlags |= 2;
            w.Write(pFlags);
            NetGame.SendSmash(ms.ToArray(), true);
        }

        void HandleSimProjEnd(int id, Vector2 endPos, Color col, bool heavy, int ownerFighterId, int facing)
        {
            if (!Net.IsHost) return;
            var ms = new MemoryStream();
            var w = new BinaryWriter(ms);
            w.Write(OpProjEnd);
            w.Write(id);
            w.Write(endPos.x); w.Write(endPos.y);
            NetGame.SendSmash(ms.ToArray(), true);
        }

        void PlayExtraFxLocal(in SmashExtraFx fx, bool isRemoteClient)
        {
            switch (fx.kind)
            {
                case SmashExtraFxKind.Beam:
                    SmashFX.I?.SpawnBeam(fx.p0, fx.p1, fx.color, fx.a, fx.b);
                    if (isRemoteClient)
                    {
                        if (fx.i0 == 1) ProcAudio.Play(Sfx.ShotSniper, 0.72f, 0.1f);
                        else if (fx.i0 == 2) ProcAudio.Play(Sfx.Warp, 0.75f, 0.1f);
                    }
                    break;
                case SmashExtraFxKind.SkyPillar:
                    SmashFX.I?.SpawnSkyPillar(fx.p0.x, fx.p0.y, fx.color, fx.a, fx.b);
                    if (fx.i0 == (int)FighterId.Valkyrie) SmashFX.I?.SpawnHeavenSpear(fx.p0.x, 0f, fx.a * 0.65f, 0.52f);
                    else if (fx.i0 == (int)FighterId.Frost) SmashFX.I?.SpawnIcePrison(new Vector2(fx.p0.x, 0f), 0.58f);
                    if (isRemoteClient) ProcAudio.Play(Sfx.Explosion, 0.72f, 0.16f);
                    break;
                case SmashExtraFxKind.GrappleChain:
                    SmashFX.I?.SpawnGrappleChain(fx.p0, fx.p1, fx.color, fx.b);
                    if (isRemoteClient) ProcAudio.Play(Sfx.HookFire, 0.78f);
                    break;
                case SmashExtraFxKind.EarthSpikes:
                    SmashFX.I?.SpawnEarthSpikes(fx.p0, fx.a, fx.i0);
                    break;
                case SmashExtraFxKind.LightningArcs:
                    SmashFX.I?.SpawnLightningArcs(fx.p0, fx.i0);
                    break;
                case SmashExtraFxKind.IcePrison:
                    SmashFX.I?.SpawnIcePrison(fx.p0, fx.b);
                    break;
                case SmashExtraFxKind.TimeGearBurst:
                    SmashFX.I?.SpawnTimeGearBurst(fx.p0, fx.a, fx.b);
                    break;
                case SmashExtraFxKind.RageBurst:
                    SmashFX.I?.SpawnRageBurst(fx.p0, fx.a, fx.b);
                    break;
                case SmashExtraFxKind.HealBurst:
                    SmashFX.I?.SpawnHealBurst(fx.p0);
                    break;
                case SmashExtraFxKind.JumpRing:
                    SmashFX.I?.SpawnJumpRing(fx.p0, fx.color);
                    break;
                case SmashExtraFxKind.HitBurstRaw:
                    SmashFX.I?.SpawnHitBurst(fx.p0, fx.color, fx.a > 0.5f, false, fx.i0 >= 0 ? (FighterId?)fx.i0 : null, fx.i1 != 0 ? fx.i1 : 1);
                    break;
                case SmashExtraFxKind.TeleportTelegraph:
                    SmashFX.I?.SpawnTeleportTelegraph(fx.p0, fx.p1, fx.a > 0.5f, fx.color, fx.b, (FighterId)Mathf.Max(0, fx.i0));
                    if (isRemoteClient)
                        ProcAudio.Play(fx.i0 == (int)FighterId.Chronos ? Sfx.ReassembleStart : Sfx.Trap, 0.58f, -0.12f);
                    break;
                case SmashExtraFxKind.PickupBurst:
                    SmashFX.I?.SpawnPickupBurst(fx.p0, fx.color);
                    break;
                case SmashExtraFxKind.InkSlash:
                    SmashFX.I?.SpawnInkSlash(fx.p0, fx.i1 != 0 ? fx.i1 : 1, fx.a > 0.5f, (FighterId)Mathf.Max(0, fx.i0));
                    break;
                case SmashExtraFxKind.GroundBlood:
                    SmashFX.I?.SpawnGroundBloodPool(fx.p0, fx.a > 0.5f);
                    break;
                case SmashExtraFxKind.Dust:
                    SmashFX.I?.SpawnDust(fx.p0, fx.i0, fx.a);
                    break;
                case SmashExtraFxKind.Banner:
                    if (isRemoteClient && !string.IsNullOrEmpty(fx.text))
                        Sim?.ShowBanner(fx.text, fx.b);
                    break;
            }
        }

        void ResolveFighterFromSlot(int slot, out FighterId? fid, out int facing)
        {
            fid = null;
            facing = 1;
            if (Sim != null && slot >= 0 && slot < Sim.Fighters.Count)
            {
                var f = Sim.Fighters[slot];
                if (f != null)
                {
                    fid = f.fighterId;
                    facing = f.facing >= 0 ? 1 : -1;
                }
            }
        }

        void PlayFxLocal(SmashFxEvent ev, Vector2 pos, int slot, Color color)
        {
            ResolveFighterFromSlot(slot, out var fid, out var facing);
            switch (ev)
            {
                case SmashFxEvent.HitLight:
                    SmashFX.I?.SpawnHitBurst(pos, color, false, false, fid, facing);
                    Cam?.AddShake(0.14f, 0.15f);
                    ProcAudio.Play(Sfx.KnifeHit, 0.65f, 0.14f);
                    break;
                case SmashFxEvent.HitHeavy:
                    SmashFX.I?.SpawnHitBurst(pos, color, true, false, fid, facing);
                    Cam?.AddShake(0.42f, 0.65f);
                    ProcAudio.Play(Sfx.Hammer, 0.85f, 0.08f);
                    break;
                case SmashFxEvent.Block:
                    SmashFX.I?.SpawnHitBurst(pos, color, false, true, fid, facing);
                    Cam?.AddShake(0.10f);
                    ProcAudio.Play(Sfx.Parry, 0.65f, 0.12f);
                    break;
                case SmashFxEvent.Jump:
                    SmashFX.I?.SpawnDust(pos, 4, 0.85f);
                    ProcAudio.Play(Sfx.Vault, 0.45f, 0.15f);
                    break;
                case SmashFxEvent.DoubleJump:
                    SmashFX.I?.SpawnJumpRing(pos, color);
                    ProcAudio.Play(Sfx.Boing, 0.42f, 0.14f);
                    break;
                case SmashFxEvent.Land:
                    SmashFX.I?.SpawnDust(pos, 5, 1.1f);
                    ProcAudio.Play(Sfx.Land, 0.48f, 0.1f);
                    break;
                case SmashFxEvent.WallBounce:
                    SmashFX.I?.SpawnWallBounce(pos, pos.x >= 0f ? 1 : -1, color);
                    Cam?.AddShake(0.45f, 0.5f);
                    ProcAudio.Play(Sfx.ConcreteBreak, 0.78f, 0.1f);
                    break;
                case SmashFxEvent.GroundBounce:
                    SmashFX.I?.SpawnGroundShockwave(pos, color, 1.6f);
                    Cam?.AddShake(0.38f, 0.45f);
                    ProcAudio.Play(Sfx.ImpactConcrete, 0.8f, 0.08f);
                    break;
                case SmashFxEvent.Shockwave:
                    SmashFX.I?.SpawnGroundShockwave(pos, color, 2.5f);
                    Cam?.AddShake(0.48f, 0.4f);
                    ProcAudio.Play(Sfx.Explosion, 0.68f, 0.12f);
                    break;
                case SmashFxEvent.CounterTrigger:
                    SmashFX.I?.SpawnUltActivation(pos, color, fid);
                    Cam?.AddShake(0.50f, 0.9f);
                    ProcAudio.Play(Sfx.KnifeClang, 0.95f, 0.06f);
                    break;
                case SmashFxEvent.UltActivate:
                    SmashFX.I?.SpawnUltActivation(pos, color, fid);
                    Cam?.AddShake(0.55f, 1.0f);
                    ProcAudio.Play(Sfx.AbilityReady, 0.95f);
                    break;
                case SmashFxEvent.KO:
                    SmashFX.I?.SpawnKOExplosion(pos, color, fid);
                    Cam?.AddShake(0.75f, 1.3f);
                    ProcAudio.Play(Sfx.Explosion, 0.95f, 0.06f);
                    break;
                case SmashFxEvent.ShieldBreak:
                    SmashFX.I?.SpawnHitBurst(pos, Color.red, true, false, fid, facing);
                    Cam?.AddShake(0.45f, 0.7f);
                    ProcAudio.Play(Sfx.GlassBreak, 0.88f);
                    break;
                case SmashFxEvent.Pickup:
                    SmashFX.I?.SpawnPickupBurst(pos, color);
                    ProcAudio.Play(Sfx.AbilityReady, 0.75f, 0.14f);
                    break;
            }
        }

        void HandleCombo(int attackerSlot, int count, int victimSlot)
        {
            if (attackerSlot >= 0 && attackerSlot < Sim.Fighters.Count)
            {
                var f = Sim.Fighters[attackerSlot];
                Hud?.ShowCombo(f.displayName, count, f.slotColor);
                if (Net.IsHost)
                {
                    var ms = new MemoryStream();
                    var w = new BinaryWriter(ms);
                    w.Write(OpCombo);
                    w.Write((byte)attackerSlot);
                    w.Write((byte)Mathf.Clamp(count, 0, 255));
                    NetGame.SendSmash(ms.ToArray(), true);
                }
            }
        }

        void HandleKO(int killerSlot, int victimSlot)
        {
            // Extra polish handled via Sim Banner + FxEvent.KO
        }

        // ================================================================== Pause, Restart & Menu

        public void TogglePause(bool open)
        {
            paused = open;
            Hud?.SetPaused(paused);
        }

        public void RequestRestart()
        {
            if (Net.IsClient) return;
            BuildMatchHost();
            if (Net.IsHost)
            {
                var ms = new MemoryStream();
                var w = new BinaryWriter(ms);
                w.Write(OpRestart);
                NetGame.SendSmash(ms.ToArray(), true);
            }
        }

        public void ReturnToMenu()
        {
            Time.timeScale = 1f;
            GameInput.Blocked = false;
            NetGame.Leave();
            SceneManager.LoadScene("MainMenu");
        }

        // ================================================================== Multiplayer Plumbing (LAN & Internet Relay)

        void SendClientPick()
        {
            if (!Net.IsClient || !NetGame.I) return;
            sentLocalPick = true;
            var ms = new MemoryStream();
            var w = new BinaryWriter(ms);
            w.Write(OpPick);
            w.Write((short)NetGame.I.LocalId);
            w.Write((byte)SmashSettings.LocalFighter);
            w.Write(CharacterLook.Local.nick ?? "Игрок");
            NetGame.SendSmash(ms.ToArray(), true);
        }

        void SendClientInput(SmashInputFrame inp)
        {
            if (!Net.IsClient || !NetGame.I) return;
            var ms = new MemoryStream();
            var w = new BinaryWriter(ms);
            w.Write(OpInput);
            w.Write((short)NetGame.I.LocalId);
            w.Write(inp.moveX);
            w.Write(inp.moveY);
            w.Write(inp.buttons);
            w.Write(inp.pressed);
            NetGame.SendSmash(ms.ToArray(), inp.pressed != 0);
        }

        byte[] BuildRosterPacket()
        {
            var ms = new MemoryStream();
            var w = new BinaryWriter(ms);
            w.Write(OpRoster);
            w.Write((byte)Arena.Id);
            w.Write((byte)SmashSettings.Stocks);
            w.Write((byte)Sim.Fighters.Count);
            for (int i = 0; i < Sim.Fighters.Count; i++)
            {
                var f = Sim.Fighters[i];
                w.Write((byte)f.slot);
                w.Write((short)f.netId);
                w.Write((byte)f.fighterId);
                w.Write(f.isBot);
                w.Write(f.displayName);
            }
            return ms.ToArray();
        }

        void BroadcastRoster()
        {
            if (!Net.IsHost) return;
            NetGame.SendSmash(BuildRosterPacket(), true);
        }

        public static void OnPeerReady(int playerNetId)
        {
            if (!Instance || !Net.IsHost) return;
            NetGame.SendSmashTo(playerNetId, Instance.BuildRosterPacket(), true);
        }

        public static void OnPeerLeft(int playerNetId)
        {
            if (!Instance || !Net.IsHost) return;
            Instance.remoteInputs.Remove(playerNetId);
            Instance.remotePicks.Remove(playerNetId);
            Instance.remoteNicks.Remove(playerNetId);
            // Turn departing human slot into an AI bot so match continues cleanly
            for (int i = 0; i < Instance.Sim.Fighters.Count; i++)
            {
                var f = Instance.Sim.Fighters[i];
                if (f.netId == playerNetId && !f.isBot)
                {
                    f.isBot = true;
                    f.netId = 1000 + i;
                    f.displayName = BotNames[i % BotNames.Length];
                    f.ai = new SmashAI(SmashSettings.Difficulty);
                    Instance.Hud?.RebuildFighters(Instance.Sim.Fighters);
                    Instance.BroadcastRoster();
                    break;
                }
            }
        }

        void BroadcastSnapshot()
        {
            if (!Net.IsHost) return;
            var ms = new MemoryStream();
            var w = new BinaryWriter(ms);
            w.Write(OpSnap);
            w.Write(Sim.SimTime);
            w.Write(Sim.TimeLeft);
            w.Write(Sim.CountdownT);
            w.Write(Sim.MatchEnded);
            w.Write((sbyte)Sim.WinnerSlot);
            w.Write((byte)Sim.Fighters.Count);
            for (int i = 0; i < Sim.Fighters.Count; i++)
            {
                var f = Sim.Fighters[i];
                w.Write((byte)f.slot);
                w.Write(f.pos.x); w.Write(f.pos.y);
                w.Write(f.vel.x); w.Write(f.vel.y);
                w.Write((sbyte)f.facing);
                w.Write((byte)f.state);
                w.Write((byte)f.activeMove);
                w.Write(f.stateT);
                w.Write((ushort)Mathf.Clamp(Mathf.RoundToInt(f.hp), 0, 65000));
                w.Write((byte)Mathf.Clamp(f.stocks, 0, 20));
                w.Write((byte)Mathf.Clamp(Mathf.RoundToInt(f.ultCharge), 0, 100));
                w.Write((byte)Mathf.Clamp(Mathf.RoundToInt(f.shieldHp), 0, 100));
                w.Write((byte)Mathf.Clamp(f.kills, 0, 255));
                w.Write((ushort)Mathf.Clamp(Mathf.RoundToInt(f.damageDealt), 0, 65000));
                w.Write((byte)Mathf.Clamp(f.maxCombo, 0, 255));
                w.Write((byte)Mathf.Clamp(Mathf.RoundToInt(f.invulnT * 20f), 0, 255));
                byte sFlags = 0;
                if (f.grounded) sFlags |= 1 << 0;
                if (f.parryWindowT > 0.01f) sFlags |= 1 << 1;
                if (f.hitstopT > 0.001f) sFlags |= 1 << 2;
                if (f.burnT > 0.05f) sFlags |= 1 << 3;
                if (f.chillT > 0.05f) sFlags |= 1 << 4;
                if (f.freezeT > 0.05f) sFlags |= 1 << 5;
                if (f.powerBuffT > 0.05f) sFlags |= 1 << 6;
                if (f.speedBuffT > 0.05f) sFlags |= 1 << 7;
                w.Write(sFlags);
                w.Write((byte)Mathf.Clamp(Mathf.RoundToInt(f.hitstunT * 50f), 0, 255));
                byte suCs = f.activeMove != MoveId.None
                    ? (byte)Mathf.Clamp(Mathf.RoundToInt(f.activeMoveSpec.startup * 200f), 1, 255)
                    : (byte)0;
                w.Write(suCs);
            }
            // Active projectiles (with velocity & visual flags), gravity runes, pickups & live chains!
            w.Write((byte)Mathf.Min(32, Sim.Projectiles.Count));
            for (int i = 0; i < Sim.Projectiles.Count && i < 32; i++)
            {
                var p = Sim.Projectiles[i];
                w.Write(p.id);
                w.Write((byte)p.ownerFighter);
                w.Write(p.pos.x); w.Write(p.pos.y);
                w.Write(p.vel.x); w.Write(p.vel.y);
                w.Write(p.radius);
                byte pFlags = 0;
                if ((p.spec.flags & MoveFlags.LobGrenade) != 0) pFlags |= 1;
                if (p.gravityLob) pFlags |= 2;
                w.Write(pFlags);
            }
            w.Write((byte)Mathf.Min(16, Sim.Runes.Count));
            for (int i = 0; i < Sim.Runes.Count && i < 16; i++)
            {
                var rn = Sim.Runes[i];
                w.Write(rn.id);
                w.Write(rn.pos.x); w.Write(rn.pos.y);
                w.Write(rn.radius);
            }
            w.Write((byte)Mathf.Min(16, Sim.Pickups.Count));
            for (int i = 0; i < Sim.Pickups.Count && i < 16; i++)
            {
                var pk = Sim.Pickups[i];
                w.Write(pk.id);
                w.Write((byte)pk.kind);
                w.Write(pk.pos.x); w.Write(pk.pos.y);
            }
            int hookCount = Mathf.Min(8, Sim.ActiveHookCount);
            int validHooks = 0;
            for (int i = 0; i < hookCount; i++)
                if (Sim.TryGetHookSnap(i, out _)) validHooks++;
            w.Write((byte)validHooks);
            for (int i = 0; i < hookCount; i++)
            {
                if (!Sim.TryGetHookSnap(i, out var hs)) continue;
                w.Write(hs.handle);
                w.Write(hs.start.x); w.Write(hs.start.y);
                w.Write(hs.tip.x); w.Write(hs.tip.y);
                w.Write(hs.whip);
                w.Write(hs.phase);
                w.Write(hs.hookScale);
            }
            NetGame.SendSmash(ms.ToArray(), false);
        }

        void BroadcastFx(SmashFxEvent ev, Vector2 pos, int slot, Color color)
        {
            if (!Net.IsHost) return;
            var ms = new MemoryStream();
            var w = new BinaryWriter(ms);
            w.Write(OpFx);
            w.Write((byte)ev);
            w.Write(pos.x); w.Write(pos.y);
            w.Write((sbyte)slot);
            w.Write(color.r); w.Write(color.g); w.Write(color.b);
            NetGame.SendSmash(ms.ToArray(), true);
        }

        void BroadcastExtraFx(in SmashExtraFx fx)
        {
            if (!Net.IsHost) return;
            var ms = new MemoryStream();
            var w = new BinaryWriter(ms);
            w.Write(OpFxEx);
            w.Write((byte)fx.kind);
            w.Write(fx.p0.x); w.Write(fx.p0.y);
            w.Write(fx.p1.x); w.Write(fx.p1.y);
            w.Write(fx.color.r); w.Write(fx.color.g); w.Write(fx.color.b);
            w.Write(fx.a); w.Write(fx.b);
            w.Write((short)fx.i0); w.Write((short)fx.i1);
            if (fx.kind == SmashExtraFxKind.Banner)
                w.Write(fx.text ?? "");
            NetGame.SendSmash(ms.ToArray(), true);
        }

        /// <summary>Entry point invoked by NetGame when a Msg.Smash packet arrives.</summary>
        public static void OnNetPacket(int senderNetId, byte[] payload)
        {
            if (!Instance || payload == null || payload.Length < 1) return;
            Instance.HandleNetPacket(senderNetId, payload);
        }

        void HandleNetPacket(int senderNetId, byte[] payload)
        {
            using var r = new BinaryReader(new MemoryStream(payload));
            byte op = r.ReadByte();

            if (Net.IsHost)
            {
                if (op == OpPick)
                {
                    int pid = r.ReadInt16();
                    var fid = (FighterId)r.ReadByte();
                    string nick = r.ReadString();
                    if (senderNetId > 0) pid = senderNetId;
                    remotePicks[pid] = fid;
                    remoteNicks[pid] = nick;
                    // Add joining human player immediately (or replace a bot if full)
                    JoinHumanOnHost(pid, nick, fid);
                    BroadcastRoster();
                }
                else if (op == OpInput)
                {
                    int pid = r.ReadInt16();
                    if (senderNetId > 0) pid = senderNetId;
                    var inp = new SmashInputFrame
                    {
                        moveX = r.ReadSByte(),
                        moveY = r.ReadSByte(),
                        buttons = r.ReadUInt16(),
                        pressed = r.ReadUInt16(),
                    };
                    if (remoteInputs.TryGetValue(pid, out var prev))
                        inp.pressed |= prev.pressed; // never drop edge presses between ticks
                    remoteInputs[pid] = inp;
                }
                return;
            }

            // Client side
            switch (op)
            {
                case OpRoster:
                {
                    var arenaId = (ArenaId)r.ReadByte();
                    SmashSettings.Stocks = r.ReadByte();
                    int count = r.ReadByte();
                    if (!Arena || Arena.Id != arenaId)
                    {
                        if (Arena) Destroy(Arena.gameObject);
                        Arena = SmashArena.Build(arenaId);
                    }
                    ClearClientMirrorFX();
                    Sim.Init(Arena, transform);
                    for (int i = transform.childCount - 1; i >= 0; i--)
                        Destroy(transform.GetChild(i).gameObject);

                    for (int i = 0; i < count; i++)
                    {
                        int slot = r.ReadByte();
                        int nid = r.ReadInt16();
                        var fid = (FighterId)r.ReadByte();
                        bool isBot = r.ReadBoolean();
                        string nick = r.ReadString();
                        bool isMe = NetGame.I && nid == NetGame.I.LocalId;
                        var f = new SmashFighter();
                        f.Init(slot, nid, nick, fid, isBot, isMe, SmashSettings.Stocks, Arena.SpawnPoints[slot % Arena.SpawnPoints.Count]);
                        f.isNetworkMirror = true;
                        f.SpawnRig(transform);
                        Sim.Fighters.Add(f);
                    }
                    Hud.RebuildFighters(Sim.Fighters);
                    Cam.SnapTo(new Vector3(0f, 4.0f, -16f));
                    Debug.Log($"[Smash] Client received OpRoster: {count} fighters on {arenaId}");
                    break;
                }
                case OpSnap:
                {
                    float simT = r.ReadSingle();
                    float timeLeft = r.ReadSingle();
                    float countdownT = r.ReadSingle();
                    bool ended = r.ReadBoolean();
                    int winner = r.ReadSByte();
                    int count = r.ReadByte();

                    // If client hasn't built its roster yet (or count drifted), request roster immediately!
                    if (Sim.Fighters.Count != count)
                    {
                        clientPickRetryT = 0f;
                        return;
                    }

                    bool wasEnded = Sim.MatchEnded;
                    Sim.SyncClientMeta(simT, timeLeft, countdownT, ended, winner);

                    for (int i = 0; i < count; i++)
                    {
                        int slot = r.ReadByte();
                        Vector2 p = new Vector2(r.ReadSingle(), r.ReadSingle());
                        Vector2 v = new Vector2(r.ReadSingle(), r.ReadSingle());
                        int fac = r.ReadSByte();
                        var st = (FighterState)r.ReadByte();
                        var mv = (MoveId)r.ReadByte();
                        float stT = r.ReadSingle();
                        float hp = r.ReadUInt16();
                        int stocks = r.ReadByte();
                        float ult = r.ReadByte();
                        float shield = r.ReadByte();
                        int kills = r.ReadByte();
                        float dmg = r.ReadUInt16();
                        int maxC = r.ReadByte();
                        float invuln = r.ReadByte() / 20f;
                        byte sFlags = r.ReadByte();
                        float hitstun = r.ReadByte() / 50f;
                        byte suCs = r.ReadByte();

                        if (slot >= 0 && slot < Sim.Fighters.Count)
                        {
                            var f = Sim.Fighters[slot];
                            f.netTargetPos = p;
                            if ((f.pos - p).sqrMagnitude > 25f) f.pos = p;
                            f.vel = v;
                            f.facing = fac;
                            f.state = st;
                            f.activeMove = mv;
                            if (mv != MoveId.None)
                            {
                                var spec = f.Arch.GetMove(mv);
                                SmashComboSystem.ApplyCombatPacing(ref spec);
                                if (suCs > 0) spec.startup = suCs / 200f;
                                f.activeMoveSpec = spec;
                            }
                            else
                            {
                                f.activeMoveSpec = default;
                            }
                            f.stateT = stT;
                            f.hp = hp;
                            f.stocks = stocks;
                            f.ultCharge = ult;
                            f.shieldHp = shield;
                            f.kills = kills;
                            f.damageDealt = dmg;
                            f.maxCombo = maxC;
                            f.invulnT = invuln;
                            f.grounded = (sFlags & (1 << 0)) != 0;
                            f.parryWindowT = (sFlags & (1 << 1)) != 0 ? 0.1f : 0f;
                            f.hitstopT = (sFlags & (1 << 2)) != 0 ? 0.05f : 0f;
                            f.burnT = (sFlags & (1 << 3)) != 0 ? 1.0f : 0f;
                            f.chillT = (sFlags & (1 << 4)) != 0 ? 1.0f : 0f;
                            f.freezeT = (sFlags & (1 << 5)) != 0 ? 1.0f : 0f;
                            f.powerBuffT = (sFlags & (1 << 6)) != 0 ? 1.0f : 0f;
                            f.speedBuffT = (sFlags & (1 << 7)) != 0 ? 1.0f : 0f;
                            f.hitstunT = hitstun;
                        }
                    }

                    // Sync mirror projectile, gravity rune, collectible pickup & live spectral chain visuals
                    SyncClientProjectiles(r);
                    SyncClientRunes(r);
                    if (r.BaseStream.Position < r.BaseStream.Length)
                        SyncClientPickups(r);
                    if (r.BaseStream.Position < r.BaseStream.Length)
                        SyncClientHooks(r);

                    if (ended && !wasEnded)
                        Sim.ShowBanner(winner >= 0 && winner < Sim.Fighters.Count ? "ПОБЕДА: " + Sim.Fighters[winner].displayName : "МАТЧ ОКОНЧЕН", 5f);
                    break;
                }
                case OpFx:
                {
                    var ev = (SmashFxEvent)r.ReadByte();
                    Vector2 pos = new Vector2(r.ReadSingle(), r.ReadSingle());
                    int slot = r.ReadSByte();
                    Color col = new Color(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), 1f);
                    PlayFxLocal(ev, pos, slot, col);
                    break;
                }
                case OpFxEx:
                {
                    var fx = new SmashExtraFx
                    {
                        kind = (SmashExtraFxKind)r.ReadByte(),
                        p0 = new Vector2(r.ReadSingle(), r.ReadSingle()),
                        p1 = new Vector2(r.ReadSingle(), r.ReadSingle()),
                        color = new Color(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), 1f),
                        a = r.ReadSingle(),
                        b = r.ReadSingle(),
                        i0 = r.ReadInt16(),
                        i1 = r.ReadInt16(),
                    };
                    if (fx.kind == SmashExtraFxKind.Banner && r.BaseStream.Position < r.BaseStream.Length)
                        fx.text = r.ReadString();
                    PlayExtraFxLocal(fx, isRemoteClient: true);
                    break;
                }
                case OpProjSpawn:
                {
                    int id = r.ReadInt32();
                    var fid = (FighterId)r.ReadByte();
                    Vector2 p = new Vector2(r.ReadSingle(), r.ReadSingle());
                    Vector2 v = new Vector2(r.ReadSingle(), r.ReadSingle());
                    float rad = r.ReadSingle();
                    byte pFlags = r.ReadByte();
                    SpawnOrUpdateClientProj(id, fid, p, v, rad, pFlags, fromReliableSpawn: true);
                    ProcAudio.Play(Sfx.Throw, 0.48f, 0.1f);
                    break;
                }
                case OpProjEnd:
                {
                    int id = r.ReadInt32();
                    Vector2 endPos = new Vector2(r.ReadSingle(), r.ReadSingle());
                    if (clientProjMirrors.TryGetValue(id, out var m))
                    {
                        m.netTargetPos = endPos;
                        m.ended = true;
                        // Keep ultra-fast point-blank shots visible for at least 55ms so client always sees the bolt zip!
                        m.endGraceT = Mathf.Max(0f, 0.055f - m.age);
                    }
                    break;
                }
                case OpCombo:
                {
                    int slot = r.ReadByte();
                    int cnt = r.ReadByte();
                    if (slot >= 0 && slot < Sim.Fighters.Count)
                    {
                        var f = Sim.Fighters[slot];
                        Hud?.ShowCombo(f.displayName, cnt, f.slotColor);
                    }
                    break;
                }
                case OpRestart:
                    sentLocalPick = false;
                    clientPickRetryT = 0f;
                    SendClientPick();
                    break;
            }
        }

        void ClearClientMirrorFX()
        {
            foreach (var kv in clientProjMirrors) if (kv.Value.go) Destroy(kv.Value.go);
            foreach (var kv in clientHookHandles) SmashFX.I?.DestroyLiveSpectralChain(kv.Value);
            foreach (var kv in clientRuneVisuals) if (kv.Value) Destroy(kv.Value);
            foreach (var kv in clientPickupVisuals) if (kv.Value) Destroy(kv.Value);
            clientProjMirrors.Clear();
            clientHookHandles.Clear();
            clientRuneVisuals.Clear();
            clientPickupVisuals.Clear();
        }

        void SpawnOrUpdateClientProj(int id, FighterId fid, Vector2 p, Vector2 v, float rad, byte pFlags, bool fromReliableSpawn)
        {
            bool isLobGrenade = (pFlags & 1) != 0;
            bool gravityLob = (pFlags & 2) != 0;
            if (!clientProjMirrors.TryGetValue(id, out var m) || !m.go)
            {
                var arch = SmashRoster.Get(fid);
                MoveFlags mf = isLobGrenade ? MoveFlags.LobGrenade : MoveFlags.None;
                var go = SmashFX.I?.CreateProjectileVisual(fid, arch.accentColor, rad, mf);
                if (!go) return;
                go.transform.SetParent(transform, false);
                go.transform.position = new Vector3(p.x, p.y, 0f);
                SmashFX.OrientProjectileVisual(go.transform, fid, v, 0f);
                clientProjMirrors[id] = new ClientProjMirror
                {
                    id = id,
                    ownerFighter = fid,
                    go = go,
                    pos = p,
                    netTargetPos = p,
                    vel = v,
                    gravityLob = gravityLob,
                    age = 0f,
                    ended = false,
                    endGraceT = 0f,
                };
            }
            else
            {
                m.netTargetPos = p;
                if ((m.pos - p).sqrMagnitude > 16f || fromReliableSpawn) m.pos = p;
                m.vel = v;
                m.gravityLob = gravityLob;
            }
        }

        void TickClientMirrorVisuals(float dt)
        {
            if (clientProjMirrors.Count > 0)
            {
                List<int> removeIds = null;
                foreach (var kv in clientProjMirrors)
                {
                    var m = kv.Value;
                    if (!m.go)
                    {
                        (removeIds ??= new List<int>()).Add(kv.Key);
                        continue;
                    }
                    m.age += dt;
                    if (m.ended)
                    {
                        m.endGraceT -= dt;
                        m.pos = Vector2.Lerp(m.pos, m.netTargetPos, 1f - Mathf.Exp(-38f * dt));
                        m.go.transform.position = new Vector3(m.pos.x, m.pos.y, 0f);
                        SmashFX.OrientProjectileVisual(m.go.transform, m.ownerFighter, m.vel, dt);
                        if (m.endGraceT <= 0f)
                        {
                            Destroy(m.go);
                            (removeIds ??= new List<int>()).Add(kv.Key);
                        }
                        continue;
                    }
                    if (m.gravityLob) m.vel.y -= 28f * dt;
                    m.pos += m.vel * dt;
                    m.pos = Vector2.Lerp(m.pos, m.netTargetPos, 1f - Mathf.Exp(-14f * dt));
                    m.go.transform.position = new Vector3(m.pos.x, m.pos.y, 0f);
                    SmashFX.OrientProjectileVisual(m.go.transform, m.ownerFighter, m.vel, dt);
                }
                if (removeIds != null)
                    for (int i = 0; i < removeIds.Count; i++)
                        clientProjMirrors.Remove(removeIds[i]);
            }

            foreach (var kv in clientRuneVisuals)
                if (kv.Value) kv.Value.transform.Rotate(0f, 140f * dt, 0f);
            foreach (var kv in clientPickupVisuals)
                if (kv.Value) kv.Value.transform.Rotate(0f, 115f * dt, 0f);
        }

        void SyncClientProjectiles(BinaryReader r)
        {
            int n = r.ReadByte();
            var alive = new HashSet<int>();
            for (int i = 0; i < n; i++)
            {
                int id = r.ReadInt32();
                var fid = (FighterId)r.ReadByte();
                Vector2 p = new Vector2(r.ReadSingle(), r.ReadSingle());
                Vector2 v = new Vector2(r.ReadSingle(), r.ReadSingle());
                float rad = r.ReadSingle();
                byte pFlags = r.ReadByte();
                alive.Add(id);
                SpawnOrUpdateClientProj(id, fid, p, v, rad, pFlags, fromReliableSpawn: false);
            }
            List<int> gone = null;
            foreach (var kv in clientProjMirrors)
            {
                var m = kv.Value;
                // Do NOT let an older out-of-order unreliable snapshot destroy a freshly spawned reliable projectile!
                if (!alive.Contains(kv.Key) && (m.ended ? m.endGraceT <= 0f : m.age > 0.14f))
                    (gone ??= new List<int>()).Add(kv.Key);
            }
            if (gone != null)
            {
                for (int i = 0; i < gone.Count; i++)
                {
                    int id = gone[i];
                    if (clientProjMirrors[id].go) Destroy(clientProjMirrors[id].go);
                    clientProjMirrors.Remove(id);
                }
            }
        }

        void SyncClientHooks(BinaryReader r)
        {
            int n = r.ReadByte();
            var alive = new HashSet<int>();
            for (int i = 0; i < n; i++)
            {
                int hostHandle = r.ReadInt32();
                Vector2 start = new Vector2(r.ReadSingle(), r.ReadSingle());
                Vector2 tip = new Vector2(r.ReadSingle(), r.ReadSingle());
                float whip = r.ReadSingle();
                float phase = r.ReadSingle();
                float hScale = r.ReadSingle();
                alive.Add(hostHandle);
                if (!clientHookHandles.TryGetValue(hostHandle, out int localHandle) || localHandle < 0)
                {
                    var arch = SmashRoster.Get(FighterId.Phantom);
                    localHandle = SmashFX.I ? SmashFX.I.SpawnLiveSpectralChain(start, tip, arch.accentColor) : -1;
                    clientHookHandles[hostHandle] = localHandle;
                    ProcAudio.Play(Sfx.HookFire, 0.70f);
                }
                SmashFX.I?.UpdateLiveSpectralChain(localHandle, start, tip, whip, phase, hScale);
            }
            List<int> gone = null;
            foreach (var kv in clientHookHandles)
                if (!alive.Contains(kv.Key)) (gone ??= new List<int>()).Add(kv.Key);
            if (gone != null)
            {
                for (int i = 0; i < gone.Count; i++)
                {
                    SmashFX.I?.DestroyLiveSpectralChain(clientHookHandles[gone[i]]);
                    clientHookHandles.Remove(gone[i]);
                }
            }
        }

        void SyncClientRunes(BinaryReader r)
        {
            int n = r.ReadByte();
            var alive = new HashSet<int>();
            for (int i = 0; i < n; i++)
            {
                int id = r.ReadInt32();
                Vector2 p = new Vector2(r.ReadSingle(), r.ReadSingle());
                float rad = r.ReadSingle();
                alive.Add(id);
                if (!clientRuneVisuals.TryGetValue(id, out var go) || !go)
                {
                    var arch = SmashRoster.Get(FighterId.Arcanus);
                    go = SmashFX.I?.CreateRuneVisual(arch.accentColor, rad);
                    if (go) { go.transform.SetParent(transform, false); clientRuneVisuals[id] = go; }
                }
                if (go) go.transform.position = new Vector3(p.x, p.y, 0f);
            }
            var gone = new List<int>();
            foreach (var kv in clientRuneVisuals) if (!alive.Contains(kv.Key)) gone.Add(kv.Key);
            foreach (int id in gone) { if (clientRuneVisuals[id]) Destroy(clientRuneVisuals[id]); clientRuneVisuals.Remove(id); }
        }

        void SyncClientPickups(BinaryReader r)
        {
            int n = r.ReadByte();
            var alive = new HashSet<int>();
            for (int i = 0; i < n; i++)
            {
                int id = r.ReadInt32();
                var kind = (PickupKind)r.ReadByte();
                Vector2 p = new Vector2(r.ReadSingle(), r.ReadSingle());
                alive.Add(id);
                if (!clientPickupVisuals.TryGetValue(id, out var go) || !go)
                {
                    go = SmashFX.I?.CreatePickupVisual(kind);
                    if (go) { go.transform.SetParent(transform, false); clientPickupVisuals[id] = go; }
                }
                if (go) go.transform.position = new Vector3(p.x, p.y, 0f);
            }
            var gone = new List<int>();
            foreach (var kv in clientPickupVisuals) if (!alive.Contains(kv.Key)) gone.Add(kv.Key);
            foreach (int id in gone) { if (clientPickupVisuals[id]) Destroy(clientPickupVisuals[id]); clientPickupVisuals.Remove(id); }
        }

        void JoinHumanOnHost(int pid, string nick, FighterId fid)
        {
            for (int i = 0; i < Sim.Fighters.Count; i++)
            {
                if (Sim.Fighters[i].netId == pid)
                {
                    Sim.Fighters[i].Init(i, pid, nick, fid, false, false, SmashSettings.Stocks, Arena.SpawnPoints[i % Arena.SpawnPoints.Count]);
                    Sim.Fighters[i].SpawnRig(transform);
                    Hud.RebuildFighters(Sim.Fighters);
                    return;
                }
            }
            if (Sim.Fighters.Count < SmashSettings.MaxFighters)
            {
                AddFighter(Sim.Fighters.Count, pid, nick, fid, false, false);
                Hud.RebuildFighters(Sim.Fighters);
                return;
            }
            // Replace last bot slot if already at 6
            for (int i = Sim.Fighters.Count - 1; i >= 0; i--)
            {
                if (Sim.Fighters[i].isBot)
                {
                    Sim.Fighters[i].Init(i, pid, nick, fid, false, false, SmashSettings.Stocks, Arena.SpawnPoints[i % Arena.SpawnPoints.Count]);
                    Sim.Fighters[i].SpawnRig(transform);
                    Hud.RebuildFighters(Sim.Fighters);
                    return;
                }
            }
        }
    }
}
