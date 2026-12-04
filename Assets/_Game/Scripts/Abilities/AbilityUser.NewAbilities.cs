using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;

namespace FPS
{
    /// <summary>
    /// Additional tactical abilities: Pinhead, TopDown, BlackHole, PortalBlink, BounceZone,
    /// TimeDome, OrbitalBeam, ThunderDash, Roulette, PortalGun.
    /// </summary>
    public partial class AbilityUser
    {
        public const float RouletteFreezeDur = 1.45f;

        public bool PortalActive => portalBeacon != null;
        public float PortalDistance => portalBeacon ? Vector3.Distance(transform.position, portalBeacon.transform.position) : 0f;
        public float PortalFraction => portalDur > 0f && portalBeacon ? Mathf.Clamp01(portalTimeLeft / portalDur) : 0f;
        public bool TimeSlowed { get; private set; }
        public bool TimeHasted { get; private set; }
        public float ThunderFlash => thunderFlash;
        public bool RouletteFrozen => rouletteFreezeT > 0f;
        public float RouletteFreezeElapsed => Mathf.Max(0f, RouletteFreezeDur - rouletteFreezeT);
        public AbilityType RouletteRolled => rouletteRolled;
        public float RoulettePendingCooldown => roulettePendingCd;
        public bool PortalGunActive => portalGunT > 0f;
        public float PortalGunFraction => portalGunDur > 0f ? Mathf.Clamp01(portalGunT / portalGunDur) : 0f;
        public bool BluePortalPlaced { get; private set; }
        public bool OrangePortalPlaced { get; private set; }

        PortalBeacon portalBeacon, remotePortalBeacon;
        float portalTimeLeft, portalDur = 18f;

        float domeSpeedScale = 1f;
        float thunderFov, thunderFlash, thunderDashT;
        bool thunderDashActive, thunderKillResetPending;
        Vector3 thunderLastPos, thunderDashTarget;
        readonly HashSet<Combatant> thunderZapped = new HashSet<Combatant>();
        static readonly Collider[] dashPropCols = new Collider[256];
        static readonly RaycastHit[] dashHits = new RaycastHit[16];

        float rouletteFreezeT, roulettePendingCd;
        AbilityType rouletteRolled;

        float portalGunT, portalGunDur = 14f;

        // ------------------------------------------------------------------ execute

        bool ExecuteNewAbility(AbilityType t, AbilityInfo info)
        {
            switch (t)
            {
                case AbilityType.Pinhead:
                {
                    if (!PinheadMode.TryBegin(self, info.duration))
                    {
                        if (isPlayer) Say("Не сейчас", "Режим уже активен или идёт другая арена", new Color(1f, 0.4f, 0.4f));
                        return false;
                    }
                    float dur = info.duration;
                    SendEvent(AbilityNetEvent.Pinhead, w => w.Write(dur));
                    return true;
                }
                case AbilityType.TopDown:
                {
                    if (!TopDownMode.TryBegin(self, info.duration))
                    {
                        if (isPlayer) Say("Не сейчас", "Камера уже в 2D-режиме или идёт другая арена", new Color(1f, 0.4f, 0.4f));
                        return false;
                    }
                    float dur = info.duration;
                    SendEvent(AbilityNetEvent.TopDown, w => w.Write(dur));
                    return true;
                }
                case AbilityType.BlackHole: return StartBlackHole(info);
                case AbilityType.BounceZone: return StartBounceZone(info);
                case AbilityType.TimeDome: return StartTimeDome(info);
                case AbilityType.OrbitalBeam: return StartOrbitalBeam(info);
                case AbilityType.ThunderDash: return StartThunderDash(info);
                case AbilityType.PortalGun: return StartPortalGun(info);
            }
            return false;
        }

        // ------------------------------------------------------------------ BlackHole

        bool StartBlackHole(AbilityInfo info)
        {
            Vector3 dir;
            if (isPlayer) dir = Cam.forward;
            else if (!BotAim(out dir, 1.5f)) dir = transform.forward;
            Vector3 o = isPlayer ? Cam.position + dir * 0.8f : AimOrigin + dir * 0.5f;
            float dur = info.duration, rad = info.radius;
            BlackHoleVortex.Launch(self, o, dir, dur, rad, false);
            SendEvent(AbilityNetEvent.BlackHole, w => { W(w, o); W(w, dir); w.Write(dur); w.Write(rad); });
            if (isPlayer) Say(info.name, "Сингулярность открыта!", info.color);
            ProcAudio.PlayAt(Sfx.Warp, o, 0.8f, -0.1f);
            return true;
        }

        public void SendBlackHolePull(Combatant target, Vector3 impulse)
            => EffectOn(target, AbilityNetEffect.BlackHole, w => W(w, impulse), null);

        void OnBlackHoleNet(BinaryReader r)
        {
            Vector3 o = RV(r), dir = RV(r);
            float dur = r.ReadSingle(), rad = r.ReadSingle();
            BlackHoleVortex.Launch(self, o, dir, dur, rad, true);
        }

        void OnBlackHoleEffect(Combatant caster, BinaryReader r)
        {
            Vector3 imp = RV(r);
            if (!self.alive || Phasing || MiniGames.Busy(self) || KnifeDuel.InDuel(self)) return;
            if (isPlayer && motor)
            {
                if (motor.IsPulled) motor.StopPull();
                motor.AddImpulse(imp);
                if (pcam) pcam.Shake(0.15f);
            }
            else if (puppet != null && !puppet.ExternalControl)
            {
                Vector3 next = transform.position + imp * 0.35f;
                if (!Physics.Linecast(self.Chest, next + Vector3.up * 0.9f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                    transform.position = next;
                puppet.Stun(0.45f);
            }
        }

        // ------------------------------------------------------------------ PortalBlink

        public bool ExecutePortalBlink(AbilityInfo info, out bool startCooldown)
        {
            if (!portalBeacon)
            {
                Vector3 dir = isPlayer ? Cam.forward : Facing;
                Vector3 o = (isPlayer ? Cam.position : AimOrigin) + dir * 0.55f;
                float dur = Mathf.Max(4f, info.duration);
                portalDur = portalTimeLeft = dur;
                portalBeacon = PortalBeacon.Throw(self, o, dir, dur, false, OnPortalBeaconLost);
                SendEvent(AbilityNetEvent.PortalBlink, w => { w.Write((byte)0); W(w, o); W(w, dir); w.Write(dur); });
                ProcAudio.PlayAt(Sfx.Throw, o, 0.8f, 0.1f);
                if (isPlayer) Say(info.name, "Маяк брошен! Нажмите [V] ещё раз для возврата", info.color);
                startCooldown = false;
                return true;
            }

            Vector3 from = transform.position;
            Vector3 dest = portalBeacon.transform.position;
            Destroy(portalBeacon.gameObject);
            portalBeacon = null;
            portalTimeLeft = 0f;

            Teleport(this, dest);
            PortalBeacon.WarpFX(from, dest);
            SendEvent(AbilityNetEvent.PortalBlink, w => { w.Write((byte)1); W(w, from); W(w, dest); });

            if (isPlayer)
            {
                var ph = GetComponent<PlayerHealth>();
                if (ph) ph.Heal(30f);
                if (loadout && loadout.Active) loadout.Active.InstantReloadMagazine();
                if (pcam) pcam.Shake(0.25f);
                ProcAudio.Play(Sfx.Warp, 0.7f, 0.1f);
                Say("Возврат!", "Полная обойма и +30 HP", info.color);
            }
            else if (bot)
            {
                bot.Heal(30f);
            }

            startCooldown = true;
            return true;
        }

        void OnPortalBeaconLost()
        {
            portalBeacon = null;
            portalTimeLeft = 0f;
            SendEvent(AbilityNetEvent.PortalBlink, w => w.Write((byte)2));
            if (Type == AbilityType.PortalBlink && Cooldown <= 0f)
                Cooldown = CooldownTotal = 8f;
            if (isPlayer && self && self.alive)
                Say("Маяк потерян!", "Перезарядка 8 с", new Color(1f, 0.45f, 0.35f));
        }

        void OnPortalNet(BinaryReader r)
        {
            byte op = r.ReadByte();
            if (op == 0)
            {
                Vector3 o = RV(r), dir = RV(r);
                float dur = r.ReadSingle();
                if (remotePortalBeacon) Destroy(remotePortalBeacon.gameObject);
                remotePortalBeacon = PortalBeacon.Throw(self, o, dir, dur, true, null);
                ProcAudio.PlayAt(Sfx.Throw, o, 0.7f, 0.1f);
            }
            else if (op == 1)
            {
                if (remotePortalBeacon) { Destroy(remotePortalBeacon.gameObject); remotePortalBeacon = null; }
                Vector3 from = RV(r), to = RV(r);
                PortalBeacon.WarpFX(from, to);
            }
            else if (op == 2)
            {
                if (remotePortalBeacon)
                {
                    remotePortalBeacon.FizzleAndDestroy();
                    remotePortalBeacon = null;
                }
            }
        }

        void OnPortalBeaconHitEffect(Combatant attacker, BinaryReader r)
        {
            float dmg = r.ReadSingle();
            if (!portalBeacon) return;
            portalBeacon.TakeDamage(new DamageInfo
            {
                amount = dmg,
                point = portalBeacon.transform.position + Vector3.up * 0.4f,
                normal = Vector3.up,
                direction = Vector3.down,
                attacker = attacker
            });
        }

        // ------------------------------------------------------------------ BounceZone

        bool StartBounceZone(AbilityInfo info)
        {
            Vector3 f = Facing;
            Vector3 p = transform.position + f * 2.1f;
            p.y = GroundY(p, transform, transform.position.y);
            float rad = info.radius, dur = info.duration;
            BounceZoneProp.Spawn(self, p, rad, dur, false);
            SendEvent(AbilityNetEvent.BounceZone, w => { W(w, p); w.Write(rad); w.Write(dur); });
            if (isPlayer) Say(info.name, "Союзников подбрасывает в небо, врагов отбивает как в пинболе!", info.color);
            return true;
        }

        public void SendBounceImpulse(Combatant target, Vector3 impulse)
            => EffectOn(target, AbilityNetEffect.BounceZone, w => W(w, impulse), null);

        public void ApplyBounceImpulse(Vector3 impulse)
        {
            if (!self || !self.alive || Phasing || MiniGames.Busy(self) || KnifeDuel.InDuel(self)) return;
            if (isPlayer && motor)
            {
                if (motor.IsPulled) motor.StopPull();
                motor.AddImpulse(impulse);
                if (pcam) pcam.Shake(0.25f);
                ProcAudio.Play(Sfx.Boing, 0.65f, 0.1f);
            }
            else if (puppet != null && !puppet.ExternalControl)
            {
                launched = true;
                launchT = 0f;
                launchVel = impulse;
                puppet.ExternalControl = true;
            }
        }

        void OnBounceZoneNet(BinaryReader r)
        {
            Vector3 p = RV(r);
            float rad = r.ReadSingle(), dur = r.ReadSingle();
            BounceZoneProp.Spawn(self, p, rad, dur, true);
        }

        void OnBounceZoneEffect(Combatant caster, BinaryReader r) => ApplyBounceImpulse(RV(r));

        // ------------------------------------------------------------------ TimeDome

        bool StartTimeDome(AbilityInfo info)
        {
            Vector3 dir;
            if (isPlayer) dir = Cam.forward;
            else if (!BotAim(out dir, 1.5f)) dir = Facing;
            Vector3 o = isPlayer ? Cam.position + dir * 0.7f : AimOrigin + dir * 0.45f;
            float dur = info.duration, rad = info.radius;
            TimeDomeProp.Launch(self, o, dir, dur, rad, false);
            SendEvent(AbilityNetEvent.TimeDome, w => { W(w, o); W(w, dir); w.Write(dur); w.Write(rad); });
            if (isPlayer) Say(info.name, "Время внутри купола искривлено!", info.color);
            ProcAudio.PlayAt(Sfx.Throw, o, 0.75f, 0.1f);
            return true;
        }

        void OnTimeDomeNet(BinaryReader r)
        {
            Vector3 o = RV(r), dir = RV(r);
            float dur = r.ReadSingle(), rad = r.ReadSingle();
            TimeDomeProp.Launch(self, o, dir, dur, rad, true);
        }

        // ------------------------------------------------------------------ OrbitalBeam

        bool StartOrbitalBeam(AbilityInfo info)
        {
            Vector3 dir;
            if (isPlayer) dir = Cam.forward;
            else if (!BotAim(out dir, 1.2f)) dir = Facing;
            Vector3 o = isPlayer ? Cam.position : AimOrigin;
            Vector3 targetPos = OrbitalBeamStrike.FindTargetPoint(o, dir, transform);
            float rad = info.radius, dur = info.duration;
            OrbitalBeamStrike.Call(self, targetPos, rad, dur, false);
            SendEvent(AbilityNetEvent.OrbitalBeam, w => { W(w, targetPos); w.Write(rad); w.Write(dur); });
            if (isPlayer) Say(info.name, "Луч наведён — удар через 1.1 с!", info.color);
            return true;
        }

        void OnOrbitalBeamNet(BinaryReader r)
        {
            Vector3 p = RV(r);
            float rad = r.ReadSingle(), dur = r.ReadSingle();
            OrbitalBeamStrike.Call(self, p, rad, dur, true);
        }

        // ------------------------------------------------------------------ Roulette

        bool ExecuteRoulette()
        {
            var pool = AbilityDB.RoulettePool;
            if (pool == null || pool.Length == 0) return false;

            var candidates = (AbilityType[])pool.Clone();
            for (int i = candidates.Length - 1; i > 0; i--)
            {
                int j = Random.Range(0, i + 1);
                var tmp = candidates[i];
                candidates[i] = candidates[j];
                candidates[j] = tmp;
            }

            AbilityType rolled = AbilityType.None;
            suppressSay = true;
            try
            {
                for (int i = 0; i < candidates.Length; i++)
                {
                    var cand = candidates[i];
                    if (Execute(cand))
                    {
                        rolled = cand;
                        break;
                    }
                }
            }
            finally
            {
                suppressSay = false;
            }

            if (rolled == AbilityType.None) return false;

            var rInfo = AbilityDB.Get(rolled);
            float cd = rInfo.uses > 0 ? Mathf.Max(28f, rInfo.cooldown) : Mathf.Max(0.5f, rInfo.cooldown);
            if (thunderKillResetPending)
            {
                cd = 0f;
                thunderKillResetPending = false;
            }

            rouletteRolled = rolled;
            rouletteFreezeT = RouletteFreezeDur;
            roulettePendingCd = cd;
            Cooldown = 0f;

            if (isPlayer)
            {
                ProcAudio.Play(Sfx.AbilityPickup, 0.75f, 0.08f);
                FX.Ensure().SparkBurst(self.Chest + Vector3.up * 0.4f, Vector3.up, 22, 9f);
                Say($"РУЛЕТКА: {rInfo.name}!", rInfo.desc, rInfo.color);
            }
            return true;
        }

        void ClearRouletteState()
        {
            rouletteFreezeT = 0f;
            roulettePendingCd = 0f;
            rouletteRolled = AbilityType.None;
        }

        // ------------------------------------------------------------------ ThunderDash

        bool StartThunderDash(AbilityInfo info)
        {
            thunderKillResetPending = false;
            Vector3 dir;
            if (isPlayer) dir = Cam.forward;
            else if (BotAim(out var aim, 1.5f)) dir = (aim + Vector3.up * 0.08f).normalized;
            else dir = Facing;

            Vector3 startPos = transform.position;
            Vector3 castOrigin = startPos + Vector3.up * 0.9f;
            const float DashDist = 14.5f;

            int hitCount = Physics.SphereCastNonAlloc(castOrigin, 0.35f, dir, dashHits, DashDist, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float bestDist = DashDist;
            for (int i = 0; i < hitCount; i++)
            {
                var h = dashHits[i];
                if (!h.collider || h.collider.transform.IsChildOf(transform)) continue;
                if (h.collider.GetComponentInParent<Combatant>()) continue; // dash straight through combatants
                if (h.distance < bestDist) bestDist = h.distance;
            }

            float travel = Mathf.Max(0.8f, bestDist - 0.65f);
            Vector3 endPos = castOrigin + dir * travel - Vector3.up * 0.9f;
            if (Physics.Raycast(endPos + Vector3.up * 1.4f, Vector3.down, out RaycastHit floorHit, 1.4f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                endPos.y = Mathf.Max(endPos.y, floorHit.point.y + 0.04f);

            Vector3 horizDir = new Vector3(dir.x, 0f, dir.z);
            Quaternion rot = Quaternion.LookRotation(horizDir.sqrMagnitude > 0.01f ? horizDir.normalized : Facing);

            ThunderDashFX.SpawnDashTrail(startPos, endPos, rot);
            SendEvent(AbilityNetEvent.ThunderDash, w => { W(w, startPos); W(w, endPos); W(w, rot); });

            thunderDashActive = true;
            thunderDashT = 0.28f;
            thunderLastPos = startPos;
            thunderDashTarget = endPos;
            thunderZapped.Clear();

            if (isPlayer && motor)
            {
                if (motor.IsPulled) motor.StopPull();
                motor.StartPull(() => thunderDashTarget + Vector3.up * 0.9f, 52f, 0.30f, FinishThunderDash);
                thunderFov = 18f;
                thunderFlash = 1f;
                if (pcam) pcam.Shake(0.32f);
                ProcAudio.Play(Sfx.Warp, 0.72f, 0.32f);
            }
            else if (puppet != null)
            {
                if (!puppet.ExternalControl) puppet.ExternalControl = true;
            }

            return true;
        }

        void UpdateThunderDash(float dt)
        {
            if (!thunderDashActive) return;
            thunderDashT -= dt;

            if (!isPlayer && bot)
            {
                Vector3 next = Vector3.MoveTowards(transform.position, thunderDashTarget, 52f * dt);
                transform.position = next;
            }

            SweepThunderZap(thunderLastPos, transform.position);
            thunderLastPos = transform.position;

            if (thunderDashT <= 0f || (!isPlayer && (transform.position - thunderDashTarget).sqrMagnitude < 0.2f))
                FinishThunderDash();
        }

        void FinishThunderDash()
        {
            if (!thunderDashActive) return;
            thunderDashActive = false;

            SweepThunderZap(thunderLastPos, transform.position);

            if (!isPlayer && puppet != null) puppet.ExternalControl = false;

            // Shockwave kick on nearby physics props at arrival point
            Vector3 center = transform.position + Vector3.up * 0.8f;
            int n = Physics.OverlapSphereNonAlloc(center, 4.5f, dashPropCols, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var col = dashPropCols[i];
                if (!col) continue;
                var rb = col.attachedRigidbody;
                if (!rb || rb.isKinematic || col.GetComponentInParent<Combatant>()) continue;
                Vector3 outDir = (rb.worldCenterOfMass - center);
                outDir = (outDir.sqrMagnitude > 0.01f ? outDir.normalized : Vector3.up) * 11f + Vector3.up * 4.5f;
                rb.AddForce(outDir, ForceMode.Impulse);
            }
        }

        void SweepThunderZap(Vector3 segA, Vector3 segB)
        {
            Vector3 a = segA + Vector3.up * 0.9f;
            Vector3 b = segB + Vector3.up * 0.9f;
            Vector3 ab = b - a;
            float abLen2 = ab.sqrMagnitude;
            float rad2 = 3.8f * 3.8f;

            foreach (var c in Combatant.All)
            {
                if (!c || !c.alive || c == self || Teams.Friendly(self, c)) continue;
                if (thunderZapped.Contains(c)) continue;

                Vector3 p = c.Chest;
                float t = abLen2 > 0.0001f ? Mathf.Clamp01(Vector3.Dot(p - a, ab) / abLen2) : 0f;
                Vector3 closest = a + ab * t;
                if ((p - closest).sqrMagnitude > rad2) continue;

                thunderZapped.Add(c);
                ThunderDashFX.SpawnChainArc(closest, p);

                if (c.remote)
                    EffectOn(c, AbilityNetEffect.ThunderDash, w => { W(w, closest); W(w, p); }, null);

                var dmg = c.GetComponent<IDamageable>() ?? c.GetComponentInParent<IDamageable>();
                if (dmg == null) continue;
                var res = dmg.TakeDamage(new DamageInfo
                {
                    amount = 48f,
                    point = p,
                    normal = (closest - p).normalized,
                    direction = (p - closest).normalized,
                    attacker = self,
                    weapon = AbilityDB.ThunderDashWeapon
                });
                if (res.applied && isPlayer) HUD.Ensure().ShowHitmarker(res.killed, false);

                if (res.killed)
                {
                    thunderKillResetPending = true;
                    if (Type == AbilityType.ThunderDash)
                    {
                        Cooldown = 0f;
                        CooldownTotal = 1f;
                    }
                    else if (Type == AbilityType.Roulette)
                    {
                        roulettePendingCd = 0f;
                    }
                    if (isPlayer) Say("ПЕРЕЗАГРУЗКА МОЛНИИ!", "Убийство в рывке — мгновенный откат!", AbilityDB.Get(AbilityType.ThunderDash).color);
                }
                else if (!c.remote)
                {
                    var u = c.abilities;
                    if (u && u.puppet != null && !u.puppet.ExternalControl) u.puppet.Stun(0.55f);
                }
            }
        }

        void OnThunderDashNet(BinaryReader r)
        {
            Vector3 start = RV(r), end = RV(r);
            Quaternion rot = RQ(r);
            ThunderDashFX.SpawnDashTrail(start, end, rot);
        }

        void OnThunderDashEffect(Combatant caster, BinaryReader r)
        {
            Vector3 from = RV(r), to = RV(r);
            ThunderDashFX.SpawnChainArc(from, to);
            if (!self.alive) return;
            if (isPlayer && pcam) pcam.Shake(0.28f);
        }

        // ------------------------------------------------------------------ PortalGun

        bool StartPortalGun(AbilityInfo info)
        {
            portalGunT = portalGunDur = Mathf.Max(4f, info.duration);
            if (isPlayer)
            {
                Say(info.name, "ЛКМ — синий портал, ПКМ — оранжевый, [V] — убрать пушку", info.color);
                ProcAudio.Play(Sfx.Equip, 0.7f, 0.1f);
            }
            else
            {
                // Bot immediately shoots two tactical portals: one near self, one near target
                Vector3 dir = Facing;
                FirePortalOrb(false, AimOrigin, (dir + Vector3.down * 0.15f).normalized);
                if (bot && bot.Target)
                {
                    Vector3 toTgt = (bot.Target.Chest - AimOrigin).normalized;
                    FirePortalOrb(true, AimOrigin, toTgt);
                }
                portalGunT = 0f;
            }
            return true;
        }

        void UpdatePortalGun(float dt)
        {
            if (portalGunT <= 0f) return;
            portalGunT -= dt;
            if (!self.alive || portalGunT <= 0f)
            {
                EndPortalGun();
                return;
            }
            if (isPlayer && GameInput.Enabled && Mouse.current != null)
            {
                if (Mouse.current.leftButton.wasPressedThisFrame)
                    FirePortalOrb(false, Cam.position + Cam.forward * 0.55f, Cam.forward);
                else if (Mouse.current.rightButton.wasPressedThisFrame)
                    FirePortalOrb(true, Cam.position + Cam.forward * 0.55f, Cam.forward);
            }
        }

        public void EndPortalGun()
        {
            portalGunT = 0f;
        }

        public void FirePortalOrb(bool isOrange, Vector3 origin, Vector3 dir)
        {
            if (isOrange) OrangePortalPlaced = true;
            else BluePortalPlaced = true;

            PortalOrbProjectile.Fire(self, origin, dir, isOrange, false);
            SendEvent(AbilityNetEvent.PortalGun, w => { w.Write(isOrange); W(w, origin); W(w, dir); });
            if (isPlayer && pcam) pcam.Punch(new Vector3(-3.5f, 0f, isOrange ? 1.5f : -1.5f));
            ProcAudio.PlayAt(Sfx.Parry, origin, 0.75f, isOrange ? 0.2f : -0.1f);
        }

        void OnPortalGunNet(BinaryReader r)
        {
            bool orange = r.ReadBoolean();
            Vector3 o = RV(r), dir = RV(r);
            PortalOrbProjectile.Fire(self, o, dir, orange, true);
            ProcAudio.PlayAt(Sfx.Parry, o, 0.65f, orange ? 0.2f : -0.1f);
        }

        // ------------------------------------------------------------------ update & cleanup

        void UpdateNewAbilities(float dt)
        {
            if (rouletteFreezeT > 0f)
            {
                rouletteFreezeT -= dt;
                if (rouletteFreezeT <= 0f)
                {
                    rouletteFreezeT = 0f;
                    if (Type == AbilityType.Roulette && roulettePendingCd > 0f)
                        Cooldown = CooldownTotal = roulettePendingCd;
                    roulettePendingCd = 0f;
                }
            }

            if (portalBeacon && portalTimeLeft > 0f)
            {
                portalTimeLeft -= dt;
                if (bot && self.alive && !Busy && (bot.Health01 < 0.45f || portalTimeLeft < 2.2f))
                    TryActivate();
            }

            UpdatePortalGun(dt);
            UpdateThunderDash(dt);
            thunderFov = Anim.Damp(thunderFov, 0f, 8f, dt);
            thunderFlash = Mathf.MoveTowards(thunderFlash, 0f, dt * 3.5f);

            float ts = TimeDomeProp.SampleTimeScale(self, out bool slowed, out bool hasted);
            TimeSlowed = slowed;
            TimeHasted = hasted;
            domeSpeedScale = ts;
            if (bot) bot.TimeScale = ts;
        }

        void ResetNewAbilities()
        {
            ClearRouletteState();
            portalGunT = 0f;
            BluePortalPlaced = false;
            OrangePortalPlaced = false;
            if (portalBeacon)
            {
                Destroy(portalBeacon.gameObject);
                portalBeacon = null;
            }
            if (remotePortalBeacon)
            {
                Destroy(remotePortalBeacon.gameObject);
                remotePortalBeacon = null;
            }
            portalTimeLeft = 0f;

            if (thunderDashActive)
            {
                thunderDashActive = false;
                if (!isPlayer && puppet != null) puppet.ExternalControl = false;
            }
            thunderKillResetPending = false;
            thunderFov = 0f;
            thunderFlash = 0f;
            TimeSlowed = false;
            TimeHasted = false;
            domeSpeedScale = 1f;
            if (bot) bot.TimeScale = 1f;
        }

        bool BotWantsNewAbility(AbilityType logic, Combatant t, bool vis, float dist)
        {
            switch (logic)
            {
                case AbilityType.Pinhead:
                    return !PinheadMode.Active && vis && Random.value < 0.28f;
                case AbilityType.TopDown:
                    return !TopDownMode.Active && vis && Random.value < 0.22f;
                case AbilityType.BlackHole:
                    return t && vis && dist > 4f && dist < 24f && Random.value < 0.45f;
                case AbilityType.PortalBlink:
                    if (portalBeacon) return bot.Health01 < 0.45f;
                    return t && vis && dist < 30f && Random.value < 0.35f;
                case AbilityType.BounceZone:
                    return t && vis && dist < 14f && Random.value < 0.35f;
                case AbilityType.TimeDome:
                    return t && vis && dist < 16f && Random.value < 0.38f;
                case AbilityType.OrbitalBeam:
                    return t && vis && dist > 5f && dist < 34f && Random.value < 0.36f;
                case AbilityType.ThunderDash:
                    return t && vis && dist > 3.5f && dist < 16f && Random.value < 0.4f;
                case AbilityType.Roulette:
                    return !RouletteFrozen && t && vis && dist < 28f && Random.value < 0.42f;
                case AbilityType.PortalGun:
                    return t && vis && dist > 6f && dist < 32f && Random.value < 0.3f;
            }
            return false;
        }
    }
}
