using System.IO;
using UnityEngine;
using UnityEngine.AI;

namespace FPS
{
    /// <summary>
    /// "Камикадзе": the head turns into a big black bomb with a burning fuse (KamikazeBomb), the fighter screams and
    /// charges forward on its own at ×<see cref="BombHeadSpeedMul"/> sprint speed — the mouse steers, Space jumps, V
    /// blows up at once — and explodes at the first contact with a wall or an enemy, or when the fuse runs out (8 s).
    /// The blast (radius 7 m, lethal near the middle, falloff, line of sight) is credited to the caster as
    /// <see cref="AbilityDB.BombHeadWeapon"/>, throws survivors back, and the kamikaze dies in it — with no attacker,
    /// so it costs a death but no point. Killed before that, the fuse just fizzles out.
    /// Bots charge their target along the NavMesh (ExternalControl) and blow up the same way.
    /// Online: the caster's machine runs everything; mirrors show the bomb and the scream from CharState.BombHead,
    /// the blast comes through NetGame.SendExplosion (+ AbilityNetEvent.BombHead for the exact point), damage to
    /// remote victims goes through NetProxy, the knock-back through AbilityNetEffect.BombHead.
    /// </summary>
    public partial class AbilityUser
    {
        /// <summary>The player's run speed while it lasts, × the sprint speed.</summary>
        public const float BombHeadSpeedMul = 1.65f;
        const float BombBotSpeed = 9.5f, BombArmTime = 0.3f, BombContactDist = 1.25f, BombDamage = 260f, BombPush = 12f;
        const byte BombOpBlast = 1, BombOpKnock = 0;

        float bombT, bombDur = 1f, bombStuckT, bombMaxH = -1f, bombPathT, bombVy, bombSpeed;
        bool bombLive, bombForcedInput, bombHeadHidden, bombCorpseHeadless, remoteBomb, remoteBombBlown;
        KamikazeBomb bombProp;
        Combatant bombTarget;
        NavMeshPath bombPath;
        readonly Vector3[] bombCorners = new Vector3[16];
        int bombCornerN;

        public bool BombHeaded => bombLive || remoteBomb;
        float BombHeadFraction => Mathf.Clamp01(bombT / Mathf.Max(0.01f, bombDur));

        // ------------------------------------------------------------------ start

        bool StartBombHead(AbilityInfo info)
        {
            if (!self || !self.alive || BombHeaded || !rig || !rig.neck) return false;
            if (!isPlayer && !bot) return false;
            if (isPlayer && (motor.Noclip || motor.Locked)) return false;
            if (bot)
            {
                bombTarget = bot.Target && bot.Target.alive ? bot.Target : BombNearestEnemy();
                if (!bombTarget) return false;
            }
            bombDur = bombT = Mathf.Max(1f, info.duration);
            bombLive = true;
            bombStuckT = 0f; bombVy = 0f; bombSpeed = 0f; bombPathT = 0f; bombCornerN = 0;
            bombCorpseHeadless = false;
            BombAttach();
            if (isPlayer)
            {
                if (motor.IsPulled) motor.StopPull();
                bombMaxH = motor.maxHorizontalSpeed;
                motor.maxHorizontalSpeed = Mathf.Max(bombMaxH, motor.sprintSpeed * BombHeadSpeedMul + 0.5f);
                bombForcedInput = true;
                Say(info.name, "Мышь — рулить, пробел — прыжок, V — взорваться. Бах — от касания стены или врага!", info.color);
            }
            else
            {
                bot.YawOverride = null;
                bot.ExternalControl = true;
            }
            AIEvents.Emit(transform.position, 35f, self); // everybody hears it coming
            return true;
        }

        /// <summary>The bomb onto the neck, the head away, ignition sparks and the first scream.</summary>
        void BombAttach()
        {
            BombDestroyProp();
            bool hb = !isPlayer && rig.GetComponentInChildren<Hitbox>(true); // bots / mirrors: the bomb is the head hit box now
            bombProp = KamikazeBomb.Create(rig, anim, bombDur, isPlayer ? pcam : null, isPlayer ? loadout : null, hb);
            BombHideHead(true);
            Vector3 c = rig.head ? rig.head.position + Vector3.up * 0.15f : transform.position + Vector3.up * 1.9f;
            FX.Ensure().Puff(c, Vector3.up, 8, 0.9f, new Vector2(0.5f, 2f), new Vector2(0.3f, 0.7f), new Vector2(0.6f, 1.2f),
                             new Color(0.15f, 0.15f, 0.15f, 0.55f), new Color(0.3f, 0.3f, 0.3f, 0.45f));
            FX.Ensure().SparkBurst(c, Vector3.up, 18, 6f);
            ProcAudio.PlayAt(Sfx.GrenadePin, c, 1f, 0.05f);
            ProcAudio.PlayAt(Sfx.Scream, c, 0.9f, 0.1f);
            if (isPlayer) ProcAudio.Play(Sfx.GrenadePin, 0.5f, 0.05f);
        }

        void BombDestroyProp()
        {
            if (!bombProp) { bombProp = null; return; }
            var go = bombProp.gameObject;
            go.transform.SetParent(null, true); // out of the rig before a death ragdoll looks at its colliders
            go.SetActive(false);
            Destroy(go);
            bombProp = null;
        }

        void BombHideHead(bool hide)
        {
            bombHeadHidden = hide;
            if (rig && rig.head) rig.head.localScale = Vector3.one * (hide ? KamikazeBomb.HeadScale : headScale);
        }

        // ------------------------------------------------------------------ run (caster's machine)

        void UpdateBombHead(float dt)
        {
            // blown up: the body lies headless until it is back on its feet
            if (bombCorpseHeadless && !bombLive && self && self.alive) { bombCorpseHeadless = false; BombHideHead(false); }
            if (!bombLive) return;
            if (!self.alive) { EndBombHead(); return; }
            float elapsed = bombDur - bombT;
            bombT -= dt;
            bool armed = elapsed >= BombArmTime;

            if (isPlayer) BombPlayerRun(dt, armed);
            else if (bot) BombBotRun(dt, armed);
            if (!bombLive) return; // hit a wall

            if (bombT <= 0f || BombContact()) BombDetonate();
        }

        void BombPlayerRun(float dt, bool armed)
        {
            // forced forward sprint (A/D still nudge sideways), faster than any sprint
            float strafe = 0f;
            if (GameInput.Enabled) strafe = (GameSettings.Held(BindAction.MoveRight) ? 1f : 0f) - (GameSettings.Held(BindAction.MoveLeft) ? 1f : 0f);
            GameInput.ForceMove = new Vector2(strafe * 0.5f, 1f);
            GameInput.ForceSprint = true;
            motor.BlockSprint = false; // (the weapon blocks it while the trigger is held)
            motor.SpeedMultiplier *= BombHeadSpeedMul;

            if (armed && GameInput.AbilityPressed) { BombDetonate(); return; } // V: now
            if (!armed || motor.IsVaulting || motor.Locked || motor.IsPulled || motor.IsNoclip) { bombStuckT = 0f; return; }
            var cc = motor.Controller;
            Vector3 hv = motor.Velocity; hv.y = 0f;
            Vector3 dir = hv.sqrMagnitude > 1f ? hv.normalized : Facing;
            if (BombWallAhead(dir, cc ? cc.radius : 0.4f, cc ? cc.height : 1.8f)) { BombDetonate(); return; }
            // pressed against something the probe missed (a low block, the edge of a pillar): a contact too
            bombStuckT = motor.HorizontalSpeed < 1.5f ? bombStuckT + dt : 0f;
            if (bombStuckT > 0.3f) BombDetonate();
        }

        void BombBotRun(float dt, bool armed)
        {
            if (!bot.ExternalControl) bot.ExternalControl = true; // (something let go of it)
            if (!bombTarget || !bombTarget.alive || !self.IsEnemyOf(bombTarget) || MiniGames.Busy(bombTarget))
            {
                bombTarget = BombNearestEnemy();
                bombPathT = 0f;
            }
            Vector3 pos = transform.position;
            Vector3 goal = pos + transform.forward * 5f;
            if (bombTarget)
            {
                goal = bombTarget.transform.position;
                bombPathT -= dt;
                if (bombPathT <= 0f) { bombPathT = 0.25f; BombRepath(pos, goal); }
                for (int i = 1; i < bombCornerN; i++)
                {
                    Vector3 dd = bombCorners[i] - pos; dd.y = 0f;
                    if (dd.sqrMagnitude > 0.7f * 0.7f) { goal = bombCorners[i]; break; }
                }
            }
            Vector3 to = goal - pos; to.y = 0f;
            if (to.sqrMagnitude > 0.01f)
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(to), 540f * dt);
            bombSpeed = Mathf.MoveTowards(bombSpeed, BombBotSpeed, 25f * dt);
            Vector3 fwd = transform.forward;
            if (armed && BombWallAhead(fwd, 0.35f, 1.8f)) { BombDetonate(); return; }

            Vector3 np = pos + fwd * bombSpeed * dt;
            float gy = GroundY(np, transform, -9999f);
            if (gy < -9000f) { bombVy -= 24f * dt; np.y = pos.y + bombVy * dt; }            // off the edge of the world
            else if (gy > pos.y + 0.6f) { if (armed) { BombDetonate(); return; } np = pos; } // a step that high is a wall
            else if (np.y > gy + 0.02f)
            {
                bombVy -= 24f * dt;                                                           // falling off a ledge
                np.y = Mathf.Max(gy, pos.y + bombVy * dt);
                if (np.y <= gy) bombVy = 0f;
            }
            else { np.y = gy; bombVy = 0f; }
            transform.position = np;
        }

        void BombRepath(Vector3 from, Vector3 to)
        {
            bombCornerN = 0;
            if (bombPath == null) bombPath = new NavMeshPath();
            if (!NavMesh.SamplePosition(from, out var a, 2.5f, NavMesh.AllAreas)) return;
            if (!NavMesh.SamplePosition(to, out var b, 3f, NavMesh.AllAreas)) return;
            if (!NavMesh.CalculatePath(a.position, b.position, NavMesh.AllAreas, bombPath) || bombPath.status == NavMeshPathStatus.PathInvalid) return;
            bombCornerN = bombPath.GetCornersNonAlloc(bombCorners);
        }

        Combatant BombNearestEnemy()
        {
            Combatant best = null;
            float bd = 60f * 60f;
            foreach (var c in Combatant.All)
            {
                if (!c || !c.alive || !self.IsEnemyOf(c) || MiniGames.Busy(c) || KnifeDuel.InDuel(c)) continue;
                float d = (c.transform.position - transform.position).sqrMagnitude;
                if (d < bd) { bd = d; best = c; }
            }
            return best;
        }

        /// <summary>
        /// A wall right ahead at chest height (a short sphere cast just past the body): static or kinematic geometry,
        /// facing us — not the floor, a slope, a ceiling, a person or a loose prop.
        /// </summary>
        bool BombWallAhead(Vector3 dir, float radius, float height)
        {
            const float r = 0.22f;
            Vector3 o = transform.position + Vector3.up * Mathf.Clamp(height * 0.6f, 0.5f, 1.1f);
            float dist = Mathf.Max(0.05f, radius - r) + 0.25f;
            int n = Physics.SphereCastNonAlloc(o, r, dir, hits, dist, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var h = hits[i];
                var col = h.collider;
                if (!col || col.transform.IsChildOf(transform)) continue;
                if (CombatantOf(col)) continue;                 // enemies are a contact of their own, friends don't count
                var rb = col.attachedRigidbody;
                if (rb && !rb.isKinematic) continue;            // loose props just get kicked
                Vector3 nrm = h.distance <= 0f && h.point == Vector3.zero ? -dir : h.normal; // (started inside it)
                if (Mathf.Abs(nrm.y) > 0.6f) continue;
                if (Vector3.Dot(nrm, -dir) < 0.25f) continue;   // only grazing along it
                return true;
            }
            return false;
        }

        /// <summary>An enemy within arm's reach.</summary>
        bool BombContact()
        {
            Vector3 p = transform.position;
            foreach (var c in Combatant.All)
            {
                if (!c || !c.alive || c == self || !self.IsEnemyOf(c) || MiniGames.Busy(c) || KnifeDuel.InDuel(c)) continue;
                if (c.abilities && c.abilities.Phasing) continue;
                Vector3 d = c.transform.position - p;
                if (Mathf.Abs(d.y) > 1.9f) continue;
                d.y = 0f;
                if (d.sqrMagnitude <= BombContactDist * BombContactDist) return true;
            }
            return false;
        }

        // ------------------------------------------------------------------ the blast

        void BombDetonate()
        {
            if (!bombLive) return;
            var info = AbilityDB.Get(AbilityType.BombHead);
            float radius = info.radius > 0f ? info.radius : 7f;
            Vector3 head = bombProp ? bombProp.Center : transform.position + Vector3.up * 1.9f;
            Vector3 pos = transform.position + Vector3.up * 1f;
            BombBlastFx(head, transform.position, radius);
            SendEvent(AbilityNetEvent.BombHead, w => { w.Write(BombOpBlast); W(w, head); W(w, transform.position); });
            bombCorpseHeadless = true; // the head went with the bomb
            BombStop(false);
            Explosions.Detonate(pos, radius, BombDamage, BombPush, self, AbilityDB.BombHeadWeapon, transform);
            BombKnockback(pos, radius);
            // ...and the kamikaze with it. No attacker: a death, but no point taken off (MatchManager)
            var me = GetComponent<IDamageable>();
            if (me != null && self.alive)
                me.TakeDamage(new DamageInfo { amount = 10000f, point = head, normal = Vector3.up, direction = Vector3.up, attacker = null, weapon = AbilityDB.BombHeadWeapon });
            if (self.alive) { bombCorpseHeadless = false; BombHideHead(false); } // spawn protection: survived its own bomb
        }

        /// <summary>The bomb-specific part of the blast (everybody): shell shards, black smoke, sparks, the radius ring.</summary>
        static void BombBlastFx(Vector3 head, Vector3 feet, float radius)
        {
            var fx = FX.Ensure();
            fx.Chunks(head, Vector3.up, 26, new Color(0.06f, 0.06f, 0.07f), new Color(0.25f, 0.25f, 0.27f), 10f);
            fx.SparkBurst(head, Vector3.up, 30, 14f);
            fx.Puff(head, Vector3.up, 12, 1f, new Vector2(2f, 6f), new Vector2(0.8f, 1.6f), new Vector2(1.5f, 2.6f),
                    new Color(0.05f, 0.05f, 0.05f, 0.7f), new Color(0.15f, 0.14f, 0.14f, 0.6f));
            Shockwave.Spawn(feet + Vector3.up * 0.1f, radius, AbilityDB.Get(AbilityType.BombHead).color);
        }

        /// <summary>Survivors in the radius (with line of sight) are thrown away from the blast.</summary>
        void BombKnockback(Vector3 pos, float radius)
        {
            var all = Combatant.All;
            for (int i = all.Count - 1; i >= 0; i--)
            {
                var c = all[i];
                if (!c || c == self || !c.alive || !c.abilities) continue;
                Vector3 d = c.Chest - pos;
                float dist = d.magnitude;
                if (dist > radius) continue;
                if (Physics.Linecast(pos, c.Chest, out RaycastHit h, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                    && !h.collider.transform.IsChildOf(c.transform) && !h.collider.transform.IsChildOf(transform)) continue;
                float f = 1f - dist / radius;
                Vector3 flat = d; flat.y = 0f;
                flat = flat.sqrMagnitude > 0.01f ? flat.normalized : transform.forward;
                Vector3 v = flat * (13f * f) + Vector3.up * (4f + 5f * f);
                var cu = c.abilities;
                EffectOn(c, AbilityNetEffect.BombHead, w => { w.Write(BombOpKnock); W(w, v); }, () => cu.BombKnock(v));
            }
        }

        void BombKnock(Vector3 v)
        {
            if (!self || !self.alive || Remote) return;
            if (isPlayer && motor)
            {
                if (motor.IsPulled) motor.StopPull();
                motor.AddImpulse(v);
                if (pcam) pcam.Shake(0.6f);
            }
            else if (puppet != null && !puppet.ExternalControl) puppet.Stun(0.6f);
        }

        // ------------------------------------------------------------------ end / cleanup

        /// <summary>Stops the run: prop gone, input / speed / bot control given back. The head is the caller's business.</summary>
        void BombStop(bool fizzle)
        {
            bool was = bombLive;
            bombLive = false;
            bombT = 0f;
            if (bombProp && fizzle) bombProp.Fizzle();
            BombDestroyProp();
            if (!was) return;
            if (isPlayer)
            {
                if (bombForcedInput) { GameInput.ForceMove = Vector2.zero; GameInput.ForceSprint = false; bombForcedInput = false; }
                if (bombMaxH > 0f && motor) { motor.maxHorizontalSpeed = bombMaxH; bombMaxH = -1f; }
            }
            else if (bot && bot.ExternalControl) bot.ExternalControl = false;
            bombTarget = null;
        }

        /// <summary>Death, respawn, status reset: everything back (killed mid-run, the fuse fizzles out).</summary>
        void EndBombHead()
        {
            if (bombLive) BombStop(true);
            if (remoteBomb)
            {
                remoteBomb = false;
                if (bombProp && !remoteBombBlown) bombProp.Fizzle();
                BombDestroyProp();
            }
            if (!bombHeadHidden) return;
            if (bombCorpseHeadless && self && !self.alive) BombHideHead(true); // (ResetExtra just scaled it back)
            else
            {
                bombCorpseHeadless = false;
                BombHideHead(false);
            }
        }

        // ------------------------------------------------------------------ network mirror

        /// <summary>Mirror: snapshot flag CharState.BombHead.</summary>
        void RemoteBombHead(bool on)
        {
            if (on)
            {
                if (remoteBomb || remoteBombBlown || !self || !self.alive || !rig || !rig.neck) return;
                remoteBomb = true;
                bombDur = Mathf.Max(1f, AbilityDB.Get(AbilityType.BombHead).duration);
                BombAttach();
                return;
            }
            remoteBombBlown = false;
            if (remoteBomb)
            {
                remoteBomb = false; // the flag dropped without a blast: it fizzled
                if (bombProp) bombProp.Fizzle();
                BombDestroyProp();
            }
            if (bombCorpseHeadless && self && self.alive) bombCorpseHeadless = false;
            if (bombHeadHidden && !bombCorpseHeadless) BombHideHead(false);
        }

        void RemoteBombHeadUpdate(float dt)
        {
            if (remoteBomb && self && !self.alive) EndBombHead();
        }

        /// <summary>AbilityNetEvent.BombHead from the caster's machine (on its mirror).</summary>
        void OnBombHeadNet(BinaryReader r)
        {
            byte op = r.ReadByte();
            if (op != BombOpBlast) return;
            Vector3 head = RV(r), feet = RV(r);
            BombBlastFx(head, feet, AbilityDB.Get(AbilityType.BombHead).radius);
            remoteBombBlown = true;
            remoteBomb = false;
            BombDestroyProp();
            bombCorpseHeadless = true;
            BombHideHead(true);
        }

        /// <summary>AbilityNetEffect.BombHead sent to this combatant's owner: the blast's knock-back.</summary>
        void OnBombHeadEffect(Combatant caster, BinaryReader r)
        {
            byte op = r.ReadByte();
            if (op == BombOpKnock) BombKnock(RV(r));
        }
    }
}
