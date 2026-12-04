using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace FPS
{
    /// <summary>
    /// One-shot ability "Гонка": every fighter (on the shooting range — the player and up to five nearest dummies)
    /// is carried off to a race circuit built far above the map and drives a car there: 2 laps, countdown,
    /// item boxes (E — use the buff), boost pads, a jump, drifts with mini-turbos. When everybody has finished
    /// (or 25 s after the winner, or after 150 s) the results show and everybody goes back to where they stood.
    /// The winner is invulnerable for 20 s (a shield bubble), the last one can't shoot for 20 s.
    ///
    /// Lifecycle like SkyArena: every machine runs Begin (the caster's machine directly, the others from its
    /// broadcast with the seed and the participants), builds the same track from the seed and moves only the
    /// combatants it simulates — their own transform rides with the car, so the usual snapshots carry it to
    /// everybody else, who draw a car at the proxy (InCar flag → <see cref="RemoteInCar"/>). Each owner reports
    /// its racers' finishes; the caster's machine decides the final order and broadcasts it; every machine then
    /// applies the 20 s effects (they're keyed by combatant, so remote ones are known too). Rockets and oil are
    /// simulated everywhere; a hit is decided by the victim's owner and broadcast.
    /// </summary>
    [DefaultExecutionOrder(200)]
    public partial class CarRace : MonoBehaviour
    {
        public const int Laps = 2, MaxRacers = 12, RangeOpponents = 5;
        public const float IntroTime = 1.2f, CountTime = 3f, CapTime = 150f, AfterFirst = 25f, ResultsTime = 4.5f, RewardTime = 20f;

        public static CarRace Instance { get; private set; }

        /// <summary>A race is running (on this machine).</summary>
        public static bool Active => Instance && Instance.active;
        /// <summary>True once a CarRace has already been triggered during the current match.</summary>
        public static bool UsedThisMatch { get; private set; }
        public static void ResetMatchUsage() => UsedThisMatch = false;
        /// <summary>Network auto-test (NetAutoTest -netabilnew): the local player's car is driven by the race AI.</summary>
        public static bool TestAutopilot;

        public enum Phase { Intro, Countdown, Racing, Results }

        /// <summary>One participant of the race.</summary>
        public class Racer
        {
            public Combatant c;
            public int netId, slot;
            public Color color;
            public string name;
            public bool human, local, isMe;
            public PlayerHealth ph;
            public CombatBot bot;
            public TrainingBot dummy;
            public RaceCar car;
            public RaceAI ai;
            /// <summary>Local: sitting in the car. Remote: its owner has put it into the car.</summary>
            public bool joined;
            public bool remoteInCar, remoteSeen, gone;
            public bool finished;
            public float finishTime = -1f;
            public RaceItem item;
            public float rollT, padCd, wrongT;
            public Vector3 backPos;
            public float backYaw;
            public readonly List<Renderer> hidden = new List<Renderer>();
            public float rescan;
            /// <summary>Takes part (counts in the standings).</summary>
            public bool Participating => !gone && (local ? joined || finished : remoteSeen || finished);
            /// <summary>The car is on the track right now (drawn, collides).</summary>
            public bool Visible => car && !gone && (local ? joined : remoteVisible);
            public bool remoteVisible;
            public int Lap(float length) => Mathf.Clamp(Mathf.FloorToInt(car ? car.progress / length : 0f) + 1, 1, Laps);
        }

        static readonly Color[] Palette =
        {
            new Color(0.9f, 0.12f, 0.1f), new Color(0.1f, 0.45f, 0.95f), new Color(1f, 0.8f, 0.1f), new Color(0.15f, 0.8f, 0.3f),
            new Color(1f, 0.45f, 0.05f), new Color(0.65f, 0.25f, 0.95f), new Color(0.1f, 0.85f, 0.85f), new Color(0.95f, 0.35f, 0.65f),
            new Color(0.92f, 0.92f, 0.92f), new Color(0.2f, 0.2f, 0.22f), new Color(0.55f, 0.85f, 0.2f), new Color(0.45f, 0.3f, 0.15f),
        };

        public readonly List<Racer> racers = new List<Racer>();
        readonly Dictionary<Combatant, Racer> byC = new Dictionary<Combatant, Racer>();
        /// <summary>Current order: finished by time, then by distance.</summary>
        public readonly List<Racer> standings = new List<Racer>();
        public readonly List<Racer> finishOrder = new List<Racer>();
        public List<Racer> results;

        public RaceTrack Track { get; private set; }
        public Phase CurPhase { get; private set; }
        public float PhaseT { get; private set; }
        public float RaceTime { get; private set; }
        public Racer Me { get; private set; }
        public float FirstFinishT => firstFinishT;

        bool active, authority;
        Combatant raceCaster;
        float firstFinishT = -1f;
        int lastBeep;
        bool lookBack;

        RaceCamera rcam;
        RaceHUD hud;
        bool camTaken;
        PlayerHealth camPH;
        readonly List<Canvas> hiddenCanvases = new List<Canvas>();
        float fade, fadeTarget;

        struct Reward { public bool shield; public float end; }
        static readonly Dictionary<Combatant, Reward> rewards = new Dictionary<Combatant, Reward>();
        readonly Dictionary<Combatant, Transform> rewardFx = new Dictionary<Combatant, Transform>();
        readonly List<Combatant> tmpKeys = new List<Combatant>();
        readonly List<(Combatant c, Vector3 p, float yaw)> guard = new List<(Combatant, Vector3, float)>();
        float guardT;

        // ------------------------------------------------------------------ API

        /// <summary>This combatant is on the track (in a car).</summary>
        public static bool InRace(Combatant c) => Active && c && Instance.byC.TryGetValue(c, out var r) && !r.gone;

        /// <summary>Damage swallowed: racing, or the winner's 20 s shield after the race.</summary>
        public static bool Protects(Combatant c) => InRace(c) || WinnerShielded(c);

        /// <summary>The winner's 20 s invulnerability is running.</summary>
        public static bool WinnerShielded(Combatant c) => c && rewards.TryGetValue(c, out var w) && w.shield && Time.time < w.end;

        /// <summary>The last finisher's 20 s "can't shoot" penalty is running.</summary>
        public static bool ShootBanned(Combatant c) => c && rewards.TryGetValue(c, out var w) && !w.shield && Time.time < w.end;

        /// <summary>1 → 0 over the 20 s of whichever post-race effect <paramref name="c"/> has (HUD bar).</summary>
        public static float PenaltyFraction(Combatant c)
            => c && rewards.TryGetValue(c, out var w) && Time.time < w.end ? Mathf.Clamp01((w.end - Time.time) / RewardTime) : 0f;

        /// <summary>Caster side. False (with a reason) if a race can't start now.</summary>
        public static bool TryBegin(Combatant caster, out string why)
        {
            why = null;
            if (!caster || !caster.alive || caster.remote) { why = "Сейчас нельзя"; return false; }
            if (Active) { why = "Гонка уже идёт"; return false; }
            if (MatchManager.Instance && UsedThisMatch) { why = "Гонка уже была в этом матче"; return false; }
            if (SkyArena.Active) { why = "Идёт небесный тир"; return false; }
            if (TimeRewind.Playing) { why = "Время мотается назад"; return false; }
            if (MatchManager.Instance && MatchManager.Instance.Ended) { why = "Матч окончен"; return false; }
            var list = PickParticipants(caster);
            if (list.Count < 2) { why = "Не с кем гоняться"; return false; }
            int seed = Random.Range(1, int.MaxValue);
            Ensure().Begin(caster, seed, list, true);
            if (Net.Active && caster.abilities)
                caster.abilities.SendEventPublic(AbilityNetEvent.CarRace, w =>
                {
                    w.Write(OpStart);
                    w.Write(seed);
                    w.Write((byte)list.Count);
                    foreach (var c in list) w.Write((short)(c ? c.netId : 0));
                });
            return true;
        }

        static CarRace Ensure()
        {
            if (Instance) return Instance;
            return new GameObject("CarRace").AddComponent<CarRace>();
        }

        void Awake() => Instance = this;

        static List<Combatant> PickParticipants(Combatant caster)
        {
            bool range = !MatchManager.Instance;
            var humans = new List<Combatant>();
            var bots = new List<Combatant>();
            foreach (var c in Combatant.All)
            {
                if (!c || c == caster || c.IsClone || !c.gameObject.activeInHierarchy) continue;
                if (c.remote) { if (!Net.Active || c.netId == 0 || !c.abilities) continue; }
                else
                {
                    if (!c.GetComponent<PlayerHealth>() && !c.GetComponent<CombatBot>() && !c.GetComponent<TrainingBot>()) continue;
                    if (Net.Active && c.netId == 0) continue;
                }
                if (KnifeDuel.InDuel(c) || MiniGames.Busy(c) || SkyArena.IsGunner(c)) continue;
                if (range && !c.alive) continue;
                if (c.human) humans.Add(c); else bots.Add(c);
            }
            Vector3 from = caster.transform.position;
            bots.Sort((a, b) => (a.transform.position - from).sqrMagnitude.CompareTo((b.transform.position - from).sqrMagnitude));
            if (range && bots.Count > RangeOpponents) bots.RemoveRange(RangeOpponents, bots.Count - RangeOpponents);
            var list = new List<Combatant> { caster };
            foreach (var h in humans) if (list.Count < MaxRacers) list.Add(h);
            foreach (var b in bots) if (list.Count < MaxRacers) list.Add(b);
            // grid order: a draw
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = Random.Range(0, i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }
            return list;
        }

        // ------------------------------------------------------------------ start

        void Begin(Combatant caster, int seed, List<Combatant> list, bool isAuthority)
        {
            if (active) return;
            if (MatchManager.Instance) UsedThisMatch = true;
            TopDownMode.StopImmediate();
            PinheadMode.Stop();
            active = true;
            authority = isAuthority;
            raceCaster = caster;
            CurPhase = Phase.Intro;
            PhaseT = 0f;
            RaceTime = 0f;
            firstFinishT = -1f;
            lastBeep = 0;
            results = null;
            racers.Clear();
            byC.Clear();
            standings.Clear();
            finishOrder.Clear();
            ClearItems();
            Me = null;

            RaceFX.Ensure(transform);
            RaceFX.Clear();
            Track = RaceTrack.Build(seed, transform);

            var names = new Dictionary<string, int>();
            for (int i = 0; i < list.Count; i++)
            {
                var c = list[i];
                if (!c || byC.ContainsKey(c)) continue;
                string nm = string.IsNullOrEmpty(c.displayName) ? "Гонщик" : c.displayName;
                names.TryGetValue(nm, out int cnt);
                names[nm] = cnt + 1;
                if (cnt > 0) nm += " " + (cnt + 1);
                var r = new Racer
                {
                    c = c, netId = c.netId, slot = i, color = Palette[i % Palette.Length], name = nm, human = c.human, local = !c.remote,
                    ph = c.GetComponent<PlayerHealth>(), bot = c.GetComponent<CombatBot>(), dummy = c.GetComponent<TrainingBot>(),
                };
                r.isMe = r.local && r.ph && r.ph == PlayerHealth.Local;
                r.car = RaceCar.Create(Track, transform, r.color, r.name, i, r.local, r.isMe);
                Track.GridSlot(i, out float gs, out float gl);
                r.car.Place(gs, gl, Track.Delta(gs, 0f));
                r.car.frozen = true;
                if (r.local && !r.human)
                {
                    float skill = r.bot ? (r.bot.difficulty == 2 ? 0.99f : r.bot.difficulty == 0 ? 0.9f : 0.95f) : Random.Range(0.88f, 0.96f);
                    r.ai = new RaceAI(skill);
                }
                r.car.gameObject.SetActive(r.local);
                racers.Add(r);
                byC[c] = r;
                if (r.isMe) Me = r;
            }
            foreach (var r in racers) if (r.local && r.c.alive) Join(r);

            ProcAudio.Play(Sfx.Warp, 0.8f, 0f);
            var ph = PlayerHealth.Local;
            if (ph && Me == null)
            {
                var au = ph.GetComponent<AbilityUser>();
                if (au) au.Notify("ГОНКА!", $"{(caster ? caster.displayName : "Кто-то")} устроил гонку — ждите своей очереди", AbilityDB.Get(AbilityType.CarRace).color);
            }
        }

        // ------------------------------------------------------------------ moving people

        void Join(Racer r)
        {
            var c = r.c;
            r.joined = true;
            r.backPos = c.transform.position;
            r.backYaw = r.ph && r.ph.playerCam ? r.ph.playerCam.Yaw : c.transform.eulerAngles.y;
            FX.Ensure().Puff(r.backPos + Vector3.up, Vector3.up, 10, 1f, new Vector2(0.5f, 2.5f), new Vector2(0.5f, 1.1f), new Vector2(0.5f, 1f),
                             new Color(1f, 0.6f, 0.2f, 0.5f), new Color(0.9f, 0.4f, 0.1f, 0.4f));
            if (c.abilities) c.abilities.ClearStatus();
            if (r.ph)
            {
                if (r.ph.motor.IsPulled) r.ph.motor.StopPull();
                r.ph.motor.Locked = true;
                if (r.ph.playerCam) r.ph.playerCam.Locked = true;
            }
            else if (r.bot) { r.bot.CancelMelee(); r.bot.ExternalControl = true; }
            else if (r.dummy) r.dummy.ExternalControl = true;
            HideBody(r, true);
            if (CurPhase >= Phase.Racing)
            {
                // late (was dead at the start): from the grid, as a ghost
                Track.GridSlot(r.slot, out float gs, out float gl);
                r.car.Place(gs, gl, Track.Delta(gs, 0f));
                r.car.ghostT = 2f;
                r.car.frozen = false;
            }
            r.car.gameObject.SetActive(true);
            SyncCombatant(r);
            if (r.isMe) TakeCamera(r.ph);
        }

        void Leave(Racer r, bool restore)
        {
            if (!r.joined) return;
            r.joined = false;
            var c = r.c;
            HideBody(r, false);
            if (r.isMe) ReleaseCamera();
            if (!c) return;
            Vector3 p = r.backPos;
            float y = r.backYaw;
            if (r.ph)
            {
                if (r.ph.playerCam) r.ph.playerCam.Locked = false;
                if (!r.ph.IsDead)
                {
                    r.ph.motor.Locked = false;
                    if (restore)
                    {
                        r.ph.motor.Teleport(p + Vector3.up * 0.05f);
                        if (r.ph.playerCam) r.ph.playerCam.SetLook(y, 0f);
                    }
                }
            }
            else if (r.bot)
            {
                if (c.alive && restore) { r.bot.ArenaTeleport(p, Quaternion.Euler(0f, y, 0f)); r.bot.Stun(0.3f); }
                else r.bot.ExternalControl = false;
            }
            else if (r.dummy)
            {
                if (restore) r.dummy.transform.SetPositionAndRotation(p, Quaternion.Euler(0f, y, 0f));
                r.dummy.ExternalControl = false;
            }
            if (c.abilities) c.abilities.ClearStatus();
            if (restore)
            {
                guard.Add((c, p, y));
                guardT = 8f;
                FX.Ensure().Puff(p + Vector3.up, Vector3.up, 10, 1f, new Vector2(0.5f, 2.5f), new Vector2(0.5f, 1.1f), new Vector2(0.5f, 1f),
                                 new Color(1f, 0.6f, 0.2f, 0.5f), new Color(0.9f, 0.4f, 0.1f, 0.4f));
            }
        }

        /// <summary>The fighter's own body (and a player's viewmodel) disappears while it sits in the car.</summary>
        static void HideBody(Racer r, bool hide)
        {
            if (hide)
            {
                if (!r.c) return;
                foreach (var rd in r.c.GetComponentsInChildren<Renderer>(true))
                    if (rd && !rd.forceRenderingOff) { rd.forceRenderingOff = true; r.hidden.Add(rd); }
            }
            else
            {
                foreach (var rd in r.hidden) if (rd) rd.forceRenderingOff = false;
                r.hidden.Clear();
            }
        }

        /// <summary>The combatant's own transform rides with its car (snapshots carry it to everybody).</summary>
        void SyncCombatant(Racer r)
        {
            var c = r.c;
            if (!c || !r.car) return;
            c.transform.SetPositionAndRotation(r.car.pos, Quaternion.Euler(0f, r.car.yaw, 0f));
            if (r.ph)
            {
                r.ph.motor.Locked = true;
                if (r.ph.playerCam) { r.ph.playerCam.Locked = true; r.ph.playerCam.SetLook(r.car.yaw, 0f); }
            }
            else if (r.bot && !r.bot.ExternalControl) r.bot.ExternalControl = true;
            else if (r.dummy && !r.dummy.ExternalControl) r.dummy.ExternalControl = true;
        }

        /// <summary>Back on the map at the spot of a guard entry (time rewind after the race etc.).</summary>
        static void PlaceBack(Combatant c, Vector3 p, float yaw)
        {
            var ph = c.GetComponent<PlayerHealth>();
            if (ph) { ph.motor.Teleport(p + Vector3.up * 0.05f); if (ph.playerCam) ph.playerCam.SetLook(yaw, 0f); return; }
            var bot = c.GetComponent<CombatBot>();
            if (bot) { bot.ArenaTeleport(p, Quaternion.Euler(0f, yaw, 0f)); return; }
            c.transform.SetPositionAndRotation(p, Quaternion.Euler(0f, yaw, 0f));
        }

        // ------------------------------------------------------------------ camera / HUD

        void TakeCamera(PlayerHealth ph)
        {
            if (camTaken || !ph) return;
            camTaken = true;
            camPH = ph;
            if (!rcam) rcam = RaceCamera.Create(transform);
            var pc = ph.playerCam ? ph.playerCam.cam : null;
            if (pc)
            {
                pc.enabled = false;
                var al = pc.GetComponent<AudioListener>();
                if (al) al.enabled = false;
                pc.tag = "Untagged";
            }
            ApplySky(true); // only for the one who is looking at it: a spectator on the map keeps the map's light
            rcam.cam.clearFlags = skyMat ? CameraClearFlags.Skybox : CameraClearFlags.SolidColor;
            rcam.cam.backgroundColor = FogColor;
            rcam.gameObject.SetActive(true);
            rcam.gameObject.tag = "MainCamera";
            rcam.Snap();
            GameInput.Piloting = true;
            HideHud(true);
            if (!hud) hud = RaceHUD.Create(transform);
            hud.Build(this);
            hud.Show(true);
            fade = 1f;
            fadeTarget = 0f;
        }

        void ReleaseCamera()
        {
            if (!camTaken) return;
            camTaken = false;
            GameInput.Piloting = false;
            if (rcam) { rcam.gameObject.tag = "Untagged"; rcam.gameObject.SetActive(false); }
            if (camPH && camPH.playerCam && camPH.playerCam.cam)
            {
                var pc = camPH.playerCam.cam;
                pc.enabled = true;
                var al = pc.GetComponent<AudioListener>();
                if (al) al.enabled = true;
                pc.tag = "MainCamera";
            }
            camPH = null;
            ApplySky(false);
            HideHud(false);
            if (hud) hud.Show(false);
        }

        void HideHud(bool hide)
        {
            if (hide)
            {
                hiddenCanvases.Clear();
                HideCanvas(HUD.Instance ? HUD.Instance.GetComponent<Canvas>() : null);
                HideCanvas(MatchHUD.Instance ? MatchHUD.Instance.GetComponent<Canvas>() : null);
                HideCanvas(AbilityHUD.Instance ? AbilityHUD.Instance.GetComponent<Canvas>() : null);
                HideCanvas(MiniMap.Instance ? MiniMap.Instance.GetComponent<Canvas>() : null);
            }
            else
            {
                foreach (var c in hiddenCanvases) if (c) c.enabled = true;
                hiddenCanvases.Clear();
            }
        }

        void HideCanvas(Canvas c)
        {
            if (!c || !c.enabled) return;
            c.enabled = false;
            hiddenCanvases.Add(c);
        }

        // ------------------------------------------------------------------ update

        void Update()
        {
            float dt = Time.deltaTime;
            UpdateRewardFx();
            UpdateGuard(dt);
            if (hud)
            {
                fade = Mathf.MoveTowards(fade, fadeTarget, dt * 2.5f);
                hud.SetFade(fade);
            }
            if (!active || dt <= 0f) return;

            if (MatchManager.Instance && MatchManager.Instance.Ended)
            {
                if (authority) SendFromAny(w => w.Write(OpAbort));
                EndRace(false);
                return;
            }

            PhaseT += dt;
            ValidateRacers();
            switch (CurPhase)
            {
                case Phase.Intro:
                    if (PhaseT >= IntroTime) { CurPhase = Phase.Countdown; PhaseT = 0f; }
                    break;
                case Phase.Countdown:
                {
                    // five red lights come on one by one, then all go green
                    int lamps = Mathf.Clamp(Mathf.FloorToInt(PhaseT / CountTime * 5f) + 1, 1, 5);
                    if (lamps != lastBeep) { lastBeep = lamps; if (Me != null && Me.joined) RaceFX.Play(RaceFX.Beep, 0.8f); }
                    SetLamps(lamps, false);
                    if (PhaseT >= CountTime)
                    {
                        CurPhase = Phase.Racing;
                        PhaseT = 0f;
                        SetLamps(5, true);
                        if (Me != null && Me.joined) RaceFX.Play(RaceFX.BeepGo, 0.9f);
                        foreach (var r in racers) if (r.car) r.car.frozen = false;
                    }
                    break;
                }
                case Phase.Racing:
                    RaceTime += dt;
                    if (authority) CheckEnd();
                    else if (RaceTime > CapTime + 12f) Conclude(); // the caster's machine went quiet
                    break;
                case Phase.Results:
                    if (PhaseT >= ResultsTime - 0.45f) fadeTarget = 1f;
                    if (PhaseT >= ResultsTime) { EndRace(true); return; }
                    break;
            }

            Drive(dt);
            Simulate(dt);
            UpdateItems(dt);
            foreach (var r in racers)
            {
                if (!r.local || !r.joined || !r.car) continue;
                if (!r.finished && CurPhase == Phase.Racing && r.car.progress >= Laps * Track.Length) Finish(r, RaceTime, true);
                SyncCombatant(r);
            }
            SortStandings();
        }

        void LateUpdate()
        {
            if (!active) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            // remote cars ride on their (already interpolated) proxies
            foreach (var r in racers)
            {
                if (r.local || !r.car || r.gone) continue;
                bool there = r.c && r.remoteInCar && Mathf.Abs(r.c.transform.position.y - RaceTrack.Center.y) < 120f;
                r.remoteVisible = there;
                if (r.car.gameObject.activeSelf != there) r.car.gameObject.SetActive(there);
                if (there)
                {
                    r.remoteSeen = true;
                    r.car.FollowProxy(r.c.transform.position, r.c.transform.eulerAngles.y, dt);
                    HideRescan(r, dt);
                }
            }
            foreach (var r in racers) if (r.local && r.joined) HideRescan(r, dt);

            Camera cam = rcam && camTaken ? rcam.cam : Camera.main;
            if (camTaken && Me != null && Me.car)
            {
                float intro = CurPhase == Phase.Intro ? 1f : CurPhase == Phase.Countdown ? 1f - PhaseT / CountTime : 0f;
                rcam.Tick(Me.car, dt, intro, lookBack);
            }
            foreach (var r in racers) if (r.car && r.car.gameObject.activeSelf) r.car.UpdateVisual(dt, cam);
            if (hud && camTaken) hud.Tick(this, dt);
        }

        void HideRescan(Racer r, float dt)
        {
            r.rescan -= dt;
            if (r.rescan > 0f || !r.c) return;
            r.rescan = 1f;
            foreach (var rd in r.c.GetComponentsInChildren<Renderer>(true))
                if (rd && !rd.forceRenderingOff) { rd.forceRenderingOff = true; r.hidden.Add(rd); }
        }

        void ValidateRacers()
        {
            foreach (var r in racers)
            {
                if (r.gone) continue;
                if (!r.c)
                {
                    r.gone = true;
                    r.joined = false;
                    if (r.car) r.car.gameObject.SetActive(false);
                    continue;
                }
                if (!r.local) continue;
                if (!r.joined && r.c.alive && CurPhase != Phase.Results && !r.finished) Join(r);
                else if (r.joined && !r.c.alive) Leave(r, false);
            }
        }

        // ------------------------------------------------------------------ driving

        void Drive(float dt)
        {
            bool go = CurPhase == Phase.Racing || CurPhase == Phase.Results;
            float humanRef = float.MinValue;
            foreach (var r in racers) if (r.human && r.Participating && !r.finished && r.car) humanRef = Mathf.Max(humanRef, r.car.progress);
            lookBack = false;
            foreach (var r in racers)
            {
                if (!r.local || !r.joined || !r.car) continue;
                var car = r.car;
                car.frozen = !go;
                if (r.padCd > 0f) r.padCd -= dt;
                if (r.rollT > 0f)
                {
                    r.rollT -= dt;
                    if (r.rollT <= 0f && r.isMe) ProcAudio.Play(Sfx.AbilityReady, 0.5f, 0.02f);
                }
                if (r.isMe && !r.finished && CurPhase != Phase.Results && !TestAutopilot)
                {
                    car.input = ReadKeys(out bool use, out bool reset, out lookBack);
                    car.topMul = 1f;
                    if (CurPhase == Phase.Racing)
                    {
                        if (use) UseItem(r);
                        if (reset) ResetCar(r);
                        // facing the wrong way for a while
                        float off = Mathf.Abs(Mathf.DeltaAngle(car.yaw, Track.TangentYaw(car.s)));
                        r.wrongT = off > 110f && car.Speed > 3f ? r.wrongT + dt : 0f;
                    }
                    continue;
                }
                if (r.ai == null) r.ai = new RaceAI(0.92f);
                car.input = r.ai.Drive(this, r, dt, r.finished || CurPhase == Phase.Results, out bool wantReset);
                if (wantReset && go) ResetCar(r);
                // rubber band toward the best human still racing
                float rb = 1f;
                if (humanRef > float.MinValue && !r.finished) rb = 1f + Mathf.Clamp((humanRef - car.progress) / 450f, -0.12f, 0.12f);
                car.topMul = Mathf.Lerp(car.topMul, rb * r.ai.skill, 1f - Mathf.Exp(-dt));
                if (go && !r.finished && r.item != RaceItem.None && r.rollT <= 0f && r.ai.WantItem(this, r, dt)) UseItem(r);
            }
        }

        static CarInput ReadKeys(out bool use, out bool reset, out bool back)
        {
            var i = new CarInput();
            use = reset = back = false;
            if (!GameInput.DroneEnabled) return i;
            Vector2 mv = GameInput.DroneKeys.Cyclic;
            float thr = mv.y, st = mv.x;
            var k = Keyboard.current;
            var g = Gamepad.current;
            var m = Mouse.current;
            if (k != null)
            {
                if (k.upArrowKey.isPressed) thr += 1f;
                if (k.downArrowKey.isPressed) thr -= 1f;
                if (k.leftArrowKey.isPressed) st -= 1f;
                if (k.rightArrowKey.isPressed) st += 1f;
                i.handbrake = k.spaceKey.isPressed;
                use = k.eKey.wasPressedThisFrame;
                reset = k.rKey.wasPressedThisFrame;
                back = k.cKey.isPressed;
            }
            if (g != null)
            {
                thr += g.rightTrigger.ReadValue() - g.leftTrigger.ReadValue();
                i.handbrake |= g.buttonSouth.isPressed || g.rightShoulder.isPressed;
                use |= g.buttonWest.wasPressedThisFrame || g.leftShoulder.wasPressedThisFrame;
                reset |= g.buttonNorth.wasPressedThisFrame;
                back |= g.rightStickButton.isPressed;
            }
            if (m != null)
            {
                use |= m.leftButton.wasPressedThisFrame;
                back |= m.rightButton.isPressed;
            }
            i.throttle = Mathf.Clamp(thr, -1f, 1f);
            i.steer = Mathf.Clamp(st, -1f, 1f);
            return i;
        }

        /// <summary>R: back to the last checkpoint passed (the grid before the start line).</summary>
        void ResetCar(Racer r)
        {
            var car = r.car;
            float cp = Track.Length / RaceTrack.Checkpoints;
            if (car.progress < 0f)
            {
                Track.GridSlot(r.slot, out float gs, out float gl);
                car.ResetTo(gs, gl);
            }
            else
            {
                int k = Mathf.FloorToInt(car.progress / cp);
                float s = k * cp + 1.5f;
                if (Track.OnRamp(s) || Track.OnRamp(s + 6f)) s = Track.RampS - 8f;
                car.ResetTo(s, Track.LineLat(s) * 0.5f);
            }
            if (r.isMe) ProcAudio.Play(Sfx.Warp, 0.5f, 0.05f);
        }

        void Simulate(float dt)
        {
            int steps = Mathf.Clamp(Mathf.CeilToInt(dt * 120f), 1, 8);
            float h = dt / steps;
            for (int k = 0; k < steps; k++)
            {
                foreach (var r in racers) if (r.local && r.joined && r.car) r.car.Step(h);
                Collide();
            }
        }

        void Collide()
        {
            for (int i = 0; i < racers.Count; i++)
            {
                var a = racers[i];
                if (!a.Visible || a.car.Ghost) continue;
                for (int j = i + 1; j < racers.Count; j++)
                {
                    var b = racers[j];
                    if (!b.Visible || b.car.Ghost) continue;
                    bool al = a.local && a.joined, bl = b.local && b.joined;
                    if (!al && !bl) continue;
                    CollidePair(a.car, al, b.car, bl);
                }
            }
        }

        static void CollidePair(RaceCar a, bool aLocal, RaceCar b, bool bLocal)
        {
            if (Mathf.Abs(a.pos.y - b.pos.y) > 1.6f) return;
            Vector3 dd = a.pos - b.pos;
            dd.y = 0f;
            if (dd.sqrMagnitude > 36f) return;
            Vector3 af = a.Forward, bf = b.Forward;
            const float R2 = 2.2f;
            for (int ia = -1; ia <= 1; ia += 2)
                for (int ib = -1; ib <= 1; ib += 2)
                {
                    Vector3 pa = a.pos + af * (ia * 1.05f), pb = b.pos + bf * (ib * 1.05f);
                    Vector3 d = pa - pb;
                    d.y = 0f;
                    float dist = d.magnitude;
                    if (dist >= R2 || dist < 1e-4f) continue;
                    Vector3 n = d / dist;
                    float pen = R2 - dist;
                    Vector3 rv = a.vel - b.vel;
                    rv.y = 0f;
                    float vrel = Vector3.Dot(rv, n);
                    float j = vrel < 0f ? -vrel * 0.75f : 0f;
                    float spinA = Vector3.Dot(n, new Vector3(af.z, 0f, -af.x)) * ia * j * 5f;
                    float spinB = Vector3.Dot(-n, new Vector3(bf.z, 0f, -bf.x)) * ib * j * 5f;
                    if (aLocal && bLocal)
                    {
                        a.Push(n, pen * 0.5f, n * j, spinA);
                        b.Push(-n, pen * 0.5f, -n * j, spinB);
                    }
                    else if (aLocal) a.Push(n, pen, n * j * 1.5f, spinA * 1.5f);
                    else b.Push(-n, pen, -n * j * 1.5f, spinB * 1.5f);
                    if (j > 2.5f)
                    {
                        Vector3 cp = (pa + pb) * 0.5f + Vector3.up * 0.6f;
                        ProcAudio.PlayAt(Sfx.ImpactMetal, cp, Mathf.Clamp01(j / 10f), 0.1f);
                        RaceFX.Burst(cp, Mathf.Clamp((int)(j * 2f), 4, 24), new Color(1f, 0.8f, 0.4f), 5f);
                        a.impactKick = Mathf.Max(a.impactKick, Mathf.Clamp01(j / 14f));
                        b.impactKick = Mathf.Max(b.impactKick, Mathf.Clamp01(j / 14f));
                    }
                    return;
                }
        }

        // ------------------------------------------------------------------ order, finish, end

        void SortStandings()
        {
            standings.Clear();
            foreach (var r in racers) if (r.car && !r.gone) standings.Add(r);
            standings.Sort((x, y) =>
            {
                if (x.finished != y.finished) return x.finished ? -1 : 1;
                if (x.finished) return finishOrder.IndexOf(x).CompareTo(finishOrder.IndexOf(y));
                if (x.Participating != y.Participating) return x.Participating ? -1 : 1;
                return y.car.progress.CompareTo(x.car.progress);
            });
        }

        public int PlaceOf(Racer r) => standings.IndexOf(r) + 1;

        /// <summary>The racer right in front of <paramref name="r"/> still on the track (rocket target).</summary>
        public Racer RacerAhead(Racer r)
        {
            int i = standings.IndexOf(r);
            for (int k = i - 1; k >= 0; k--)
            {
                var o = standings[k];
                if (o.Visible && !o.finished) return o;
            }
            return null;
        }

        void Finish(Racer r, float time, bool report)
        {
            if (r.finished) return;
            r.finished = true;
            r.finishTime = time;
            if (!finishOrder.Contains(r)) finishOrder.Add(r);
            if (firstFinishT < 0f) firstFinishT = RaceTime;
            if (report) SendFrom(r.c, w => { w.Write(OpFinish); w.Write((short)r.netId); w.Write(time); });
            if (r.car && r.car.gameObject.activeSelf) RaceFX.Burst(r.car.pos + Vector3.up * 2f, 40, r.color, 10f);
            if (r.isMe)
            {
                RaceFX.Play(RaceFX.Fanfare, 0.8f);
                if (hud) hud.Flash("ФИНИШ!", $"{finishOrder.IndexOf(r) + 1}-е место  •  {RaceHUD.FormatTime(time)}", r.color);
            }
            else if (Me != null && hud && camTaken && finishOrder.Count == 1)
                hud.Flash(r.name + " финишировал!", "Осталось " + AfterFirst.ToString("0") + " сек.", r.color);
        }

        void CheckEnd()
        {
            bool all = true;
            int n = 0;
            foreach (var r in racers)
            {
                if (!r.Participating) continue;
                n++;
                if (!r.finished) all = false;
            }
            if ((n > 0 && all) || (firstFinishT >= 0f && RaceTime - firstFinishT >= AfterFirst) || RaceTime >= CapTime) Conclude();
        }

        /// <summary>The final order is fixed (authority — or anybody whose authority went silent).</summary>
        void Conclude()
        {
            SortStandings();
            var order = new List<Racer>();
            foreach (var r in standings) if (r.Participating) order.Add(r);
            if (authority)
                SendFromAny(w =>
                {
                    w.Write(OpResults);
                    w.Write((byte)order.Count);
                    foreach (var r in order) w.Write((short)r.netId);
                });
            ApplyResults(order);
        }

        void ApplyResults(List<Racer> order)
        {
            if (CurPhase == Phase.Results) return;
            results = order;
            CurPhase = Phase.Results;
            PhaseT = 0f;
            if (hud && camTaken) hud.ShowResults(this);
            RaceFX.Play(RaceFX.Fanfare, 0.5f, 0.9f);
        }

        void EndRace(bool withRewards)
        {
            if (!active) return;
            bool hadCam = camTaken;
            foreach (var r in racers)
            {
                if (r.local) Leave(r, true);
                else HideBody(r, false);
                if (r.car) { r.car.Mute(); Destroy(r.car.gameObject); r.car = null; }
            }
            ReleaseCamera();
            ApplySky(false);
            ClearItems();
            RaceFX.Clear();
            if (Track != null) Track.Destroy();
            Track = null;
            active = false;
            byC.Clear();
            if (hadCam) fade = 1f; // the black of the results fade lifts over the map
            fadeTarget = 0f;

            if (withRewards && results != null && results.Count > 0)
            {
                var win = results[0];
                if (win.c) rewards[win.c] = new Reward { shield = true, end = Time.time + RewardTime };
                Racer lose = results.Count >= 2 ? results[results.Count - 1] : null;
                if (lose != null && lose.c) rewards[lose.c] = new Reward { shield = false, end = Time.time + RewardTime };
                var ph = PlayerHealth.Local;
                var meC = ph ? ph.GetComponent<Combatant>() : null;
                var au = ph ? ph.GetComponent<AbilityUser>() : null;
                if (au)
                {
                    if (meC == win.c) au.Notify("ПОБЕДА В ГОНКЕ!", $"Неуязвимость на {RewardTime:0} сек.", new Color(1f, 0.85f, 0.25f));
                    else if (lose != null && meC == lose.c) au.Notify("ПОСЛЕДНИЙ В ГОНКЕ", $"{RewardTime:0} сек. без стрельбы", new Color(1f, 0.35f, 0.3f));
                    else au.Notify("Гонка окончена", $"Победил {win.name}" + (lose != null ? $", последний — {lose.name}" : ""), AbilityDB.Get(AbilityType.CarRace).color);
                }
            }
            racers.Clear();
            standings.Clear();
            finishOrder.Clear();
            results = null;
            Me = null;
            ProcAudio.Play(Sfx.Warp, 0.6f, 0f);
        }

        void OnDestroy()
        {
            if (Instance != this) return;
            if (active)
            {
                ApplySky(false);
                if (camTaken) GameInput.Piloting = false;
                foreach (var r in racers) HideBody(r, false);
            }
            rewards.Clear();
            Instance = null;
        }

        // ------------------------------------------------------------------ after the race

        void UpdateGuard(float dt)
        {
            if (guard.Count == 0) return;
            guardT -= dt;
            if (guardT <= 0f) { guard.Clear(); return; }
            if (active) return;
            // something (a time rewind) put a fighter back up where the track was: down to its spot again
            foreach (var g in guard)
            {
                var c = g.c;
                if (!c || c.remote || !c.alive) continue;
                if (c.transform.position.y > RaceTrack.Center.y - 300f) PlaceBack(c, g.p, g.yaw);
            }
        }

        /// <summary>The winner's shield bubble and the loser's "no shooting" sign, for everybody to see.</summary>
        void UpdateRewardFx()
        {
            if (rewards.Count == 0 && rewardFx.Count == 0) return;
            tmpKeys.Clear();
            foreach (var kv in rewards) if (!kv.Key || Time.time >= kv.Value.end) tmpKeys.Add(kv.Key);
            foreach (var k in tmpKeys) rewards.Remove(k);
            tmpKeys.Clear();
            foreach (var kv in rewardFx) if (!kv.Key || !rewards.ContainsKey(kv.Key) || !kv.Key.alive) tmpKeys.Add(kv.Key);
            foreach (var k in tmpKeys)
            {
                if (rewardFx.TryGetValue(k, out var t) && t) Destroy(t.gameObject);
                rewardFx.Remove(k);
            }
            foreach (var kv in rewards)
            {
                var c = kv.Key;
                if (!c.alive) continue;
                if (!rewardFx.TryGetValue(c, out var t) || !t)
                {
                    t = kv.Value.shield ? MakeShieldFx() : MakeBanFx();
                    rewardFx[c] = t;
                }
                float left = kv.Value.end - Time.time;
                bool blink = left < 3f && Mathf.Repeat(Time.time * 6f, 1f) < 0.4f;
                if (t.gameObject.activeSelf == blink) t.gameObject.SetActive(!blink);
                if (kv.Value.shield)
                {
                    t.position = c.transform.position + Vector3.up * 1f;
                    t.localScale = Vector3.one * (2.5f + Mathf.Sin(Time.time * 5f) * 0.06f);
                    t.Rotate(0f, 40f * Time.deltaTime, 0f);
                }
                else
                {
                    t.position = c.Head + Vector3.up * 0.65f;
                    var cam = Camera.main;
                    if (cam) t.rotation = Quaternion.LookRotation(t.position - cam.transform.position);
                }
            }
        }

        Transform MakeShieldFx()
        {
            var m = FX.MakeParticleMat("RaceWinShield", Texture2D.whiteTexture, true, new Color(1f, 0.8f, 0.3f, 0.2f));
            var t = AbilityProps.Part(PrimitiveType.Sphere, transform, Vector3.zero, Vector3.one * 2.5f, m, null, false);
            t.name = "RaceWinnerShield";
            return t;
        }

        Transform MakeBanFx()
        {
            var root = AbilityProps.Root("RaceShootBan", transform);
            var red = AbilityProps.Mat(new Color(1f, 0.1f, 0.08f), 3f);
            for (int i = 0; i < 16; i++)
            {
                float a = i / 16f * Mathf.PI * 2f;
                AbilityProps.Part(PrimitiveType.Cube, root, new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f) * 0.32f, new Vector3(0.13f, 0.13f, 0.03f), red, new Vector3(0f, 0f, a * Mathf.Rad2Deg), false);
            }
            AbilityProps.Part(PrimitiveType.Cube, root, Vector3.zero, new Vector3(0.62f, 0.09f, 0.03f), red, new Vector3(0f, 0f, 45f), false);
            AbilityProps.Part(PrimitiveType.Cube, root, new Vector3(0f, 0f, 0.02f), new Vector3(0.36f, 0.12f, 0.02f), AbilityProps.Mat(new Color(0.15f, 0.15f, 0.16f)), null, false);
            return root;
        }

        // ------------------------------------------------------------------ sky / lighting

        static readonly Color FogColor = new Color(0.66f, 0.78f, 0.9f);
        Material savedSky, skyMat;
        bool savedFog, skyApplied;
        Color savedFogColor, savedAmbSky, savedAmbEq, savedAmbGround, savedAmbLight;
        FogMode savedFogMode;
        float savedFogStart, savedFogEnd, savedFogDensity, savedAmbInt;
        AmbientMode savedAmbMode;
        Light savedSunRef, sun;
        readonly List<Light> offLights = new List<Light>();

        void ApplySky(bool on)
        {
            if (on == skyApplied) return;
            skyApplied = on;
            if (on)
            {
                savedSky = RenderSettings.skybox;
                savedFog = RenderSettings.fog; savedFogColor = RenderSettings.fogColor; savedFogMode = RenderSettings.fogMode;
                savedFogStart = RenderSettings.fogStartDistance; savedFogEnd = RenderSettings.fogEndDistance; savedFogDensity = RenderSettings.fogDensity;
                savedAmbMode = RenderSettings.ambientMode; savedAmbSky = RenderSettings.ambientSkyColor; savedAmbEq = RenderSettings.ambientEquatorColor;
                savedAmbGround = RenderSettings.ambientGroundColor; savedAmbLight = RenderSettings.ambientLight; savedAmbInt = RenderSettings.ambientIntensity;
                savedSunRef = RenderSettings.sun;

                if (!skyMat)
                {
                    var sh = Shader.Find("Skybox/Procedural");
                    if (sh)
                    {
                        skyMat = new Material(sh) { name = "RaceSky" };
                        if (skyMat.HasProperty("_SunDisk")) skyMat.SetFloat("_SunDisk", 2f);
                        skyMat.SetFloat("_SunSize", 0.035f);
                        if (skyMat.HasProperty("_SunSizeConvergence")) skyMat.SetFloat("_SunSizeConvergence", 6f);
                        skyMat.SetFloat("_AtmosphereThickness", 0.9f);
                        skyMat.SetColor("_SkyTint", new Color(0.45f, 0.55f, 0.7f));
                        skyMat.SetColor("_GroundColor", new Color(0.42f, 0.47f, 0.4f));
                        skyMat.SetFloat("_Exposure", 1.25f);
                    }
                }
                RenderSettings.skybox = skyMat;
                RenderSettings.fog = true;
                RenderSettings.fogMode = FogMode.Linear;
                RenderSettings.fogColor = FogColor;
                RenderSettings.fogStartDistance = 280f;
                RenderSettings.fogEndDistance = 1600f;
                RenderSettings.ambientMode = AmbientMode.Trilight;
                RenderSettings.ambientSkyColor = new Color(0.55f, 0.65f, 0.82f);
                RenderSettings.ambientEquatorColor = new Color(0.58f, 0.6f, 0.58f);
                RenderSettings.ambientGroundColor = new Color(0.26f, 0.28f, 0.22f);
                RenderSettings.ambientIntensity = 1f;

                offLights.Clear();
                foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
                    if (l && l != sun && l.enabled && l.type == LightType.Directional) { l.enabled = false; offLights.Add(l); }
                if (!sun)
                {
                    var go = new GameObject("RaceSun");
                    go.transform.SetParent(transform, false);
                    sun = go.AddComponent<Light>();
                    sun.type = LightType.Directional;
                    sun.color = new Color(1f, 0.95f, 0.86f);
                    sun.intensity = 1.3f;
                    sun.shadows = LightShadows.Soft;
                    sun.shadowStrength = 0.75f;
                }
                sun.transform.rotation = Quaternion.Euler(42f, Track != null ? Track.SunYaw : 30f, 0f);
                sun.enabled = true;
                RenderSettings.sun = sun;
            }
            else
            {
                RenderSettings.skybox = savedSky;
                RenderSettings.fog = savedFog; RenderSettings.fogColor = savedFogColor; RenderSettings.fogMode = savedFogMode;
                RenderSettings.fogStartDistance = savedFogStart; RenderSettings.fogEndDistance = savedFogEnd; RenderSettings.fogDensity = savedFogDensity;
                RenderSettings.ambientMode = savedAmbMode; RenderSettings.ambientSkyColor = savedAmbSky; RenderSettings.ambientEquatorColor = savedAmbEq;
                RenderSettings.ambientGroundColor = savedAmbGround; RenderSettings.ambientLight = savedAmbLight; RenderSettings.ambientIntensity = savedAmbInt;
                if (sun) sun.enabled = false;
                foreach (var l in offLights) if (l) l.enabled = true;
                offLights.Clear();
                RenderSettings.sun = savedSunRef;
            }
        }

        void SetLamps(int lit, bool green)
        {
            var lamps = Track != null ? Track.StartLamps : null;
            if (lamps == null) return;
            for (int i = 0; i < lamps.Length; i++)
            {
                if (!lamps[i]) continue;
                var m = green ? RaceTrack.LampGreen : i < lit ? RaceTrack.LampRed : RaceTrack.LampOff;
                if (lamps[i].sharedMaterial != m) lamps[i].sharedMaterial = m;
            }
        }
    }
}
