using System;
using UnityEngine;

namespace FPS
{
    /// <summary>
    /// Local player health: damage feedback, regeneration, death camera and respawn
    /// (at a match spawn point in Deathmatch, or at the start position elsewhere).
    /// </summary>
    [RequireComponent(typeof(Combatant))]
    public class PlayerHealth : MonoBehaviour, IDamageable
    {
        public static PlayerHealth Local { get; private set; }

        public float maxHealth = 100f;
        public float regenDelay = 5f;
        public float regenRate = 22f;
        public float respawnDelay = 3.5f;
        public float spawnProtection = 1.5f;

        public PlayerMotor motor;
        public PlayerCamera playerCam;
        public Loadout loadout;

        public float Health { get; private set; }
        public bool IsDead { get; private set; }
        public float RespawnIn => Mathf.Max(0f, deathTimer);
        public Combatant LastKiller { get; private set; }
        public string LastKillerWeapon { get; private set; }
        public bool Protected => protectTimer > 0f;
        /// <summary>0..1 while being executed from behind by another player (multiplayer), else -1.</summary>
        public float ExecutedProgress => execT;
        /// <summary>The body falls forward (executions) instead of backwards.</summary>
        public bool DeadForward { get; private set; }
        public bool BeingExecuted => execT >= 0f;
        public const float FreeFallDeathSeconds = 5f;
        public float FreeFallTime => freeFallTime;

        /// <summary>Raised on every hit: world position of the source, damage amount.</summary>
        public event Action<Vector3, float> Damaged;
        public event Action Died, Respawned;

        Combatant self;
        AbilityUser abilities;
        float lastHit = -99f, deathTimer, deathT, protectTimer, execT = -1f, freeFallTime;
        Combatant executor;
        bool execKilled;
        Vector3 startPos;
        float startYaw;

        void Awake()
        {
            Local = this;
            self = GetComponent<Combatant>();
            self.isPlayer = true;
            abilities = GetComponent<AbilityUser>();
            if (!abilities) abilities = gameObject.AddComponent<AbilityUser>();
            if (!GetComponent<ClassAbility>()) gameObject.AddComponent<ClassAbility>();
            self.chestPoint = () => transform.position + Vector3.up * (motor.EyeHeight - 0.4f);
            self.headPoint = () => transform.position + Vector3.up * (motor.EyeHeight - 0.03f);
            Health = maxHealth;
            startPos = transform.position;
            startYaw = transform.eulerAngles.y;
        }

        void Start()
        {
            MatchHUD.Ensure();
            ClassHUD.Ensure();
            TeamNameplates.Ensure();
            MiniMap.Ensure();
            PauseMenu.Ensure();
            AbilitySpawner.Ensure();
            WorldDestruction.Ensure();
            GameInput.Blocked = false;
        }

        public DamageResult TakeDamage(DamageInfo info)
        {
            if (IsDead || protectTimer > 0f || execT >= 0f || SkyArena.IsGunner(self)) return default;
            if (Teams.Friendly(info.attacker, self)) return default; // no friendly fire in team games
            if (MiniGames.Protects(self)) return default; // tic-tac-toe / ping-pong / fighting / race winner: untouchable
            if (KnifeDuel.Blocks(info, self)) return default; // knife duel: untouchable / the blades just locked
            if (PinheadMode.Blocks(info, self)) { ProcAudio.Play(Sfx.ImpactMetal, 0.35f, 0.15f); return default; }
            if (abilities && abilities.TryDeflect(info)) return default;
            float amount = info.amount * (abilities ? abilities.IncomingDamageScale : 1f); // laser eyes: hardly scratched
            if (info.attacker == self) amount *= 0.6f; // own grenade hurts less
            Health -= amount;
            lastHit = Time.time;

            Vector3 src = info.attacker ? info.attacker.transform.position : info.point - info.direction * 5f;
            Damaged?.Invoke(src, amount);
            Vector3 local = transform.InverseTransformDirection((transform.position - src).normalized);
            playerCam.Punch(new Vector3(-6f - amount * 0.25f, local.x * 10f, -local.x * 14f));
            playerCam.Shake(Mathf.Clamp01(amount / 80f));
            ProcAudio.Play(Sfx.Hurt, Mathf.Clamp(0.4f + amount / 60f, 0.4f, 1f), 0.1f);

            bool killed = Health <= 0f;
            if (killed) Die(info);
            return new DamageResult { applied = true, killed = killed, dealt = amount };
        }

        /// <summary>
        /// Another player started a knife execution on us (network): input is frozen, the body plays the
        /// victim animation (replicated to everyone) and the stab at 40% kills.
        /// </summary>
        public void BeginExecutedBy(Combatant attacker)
        {
            if (IsDead || execT >= 0f || SkyArena.IsGunner(self)) return;
            execT = 0f;
            executor = attacker;
            execKilled = false;
            if (abilities) abilities.OnDeath();
            GameInput.Blocked = true;
            motor.Locked = true;
            playerCam.Locked = true;
            if (loadout && loadout.Active) loadout.Active.ExternalLower = 1f;
            playerCam.Shake(0.5f);
            ProcAudio.Play(Sfx.Hurt, 0.9f, 0.05f);
        }

        void UpdateExecuted(float dt)
        {
            execT += dt / 1.9f;
            playerCam.SetLook(playerCam.Yaw, Mathf.Lerp(playerCam.Pitch, -25f, dt * 3f));
            if (!execKilled && execT >= 0.4f)
            {
                execKilled = true;
                ProcAudio.Play(Sfx.Stab, 1f);
                FX.Ensure().Blood(transform.position + Vector3.up * 1.5f, transform.forward, 14);
                DeadForward = true;
                Die(new DamageInfo { amount = 200f, attacker = executor, weapon = "Нож", critical = true, direction = transform.forward });
            }
            if (execT >= 1f) execT = -1f;
        }

        void Die(DamageInfo info)
        {
            if (abilities) abilities.OnDeath();
            IsDead = true;
            Health = 0f;
            self.alive = false;
            // sky arena: back on your feet at once; team game: a medic has a few seconds to bring us back (Space skips)
            deathTimer = SkyArena.Active ? 0.15f : Teams.Active ? Teams.ReviveWindow : respawnDelay;
            deathT = 0f;
            LastKiller = info.attacker;
            LastKillerWeapon = info.weapon;
            GameInput.Blocked = true;
            motor.Locked = true;
            playerCam.Locked = true;
            if (loadout && loadout.Active) loadout.Active.ExternalLower = 1f;
            MatchManager.Report(info.attacker, self, info.weapon, info.critical);
            self.streak = 0;
            KillStreak.ResetLocal(); // also outside a match
            ProcAudio.Play(Sfx.Land, 0.9f, 0.05f);
            Died?.Invoke();
        }

        public void KillInstant(string weaponReason)
        {
            if (IsDead || (MatchManager.Instance && MatchManager.Instance.Ended)) return;
            freeFallTime = 0f;
            execT = -1f;
            protectTimer = 0f;
            Die(new DamageInfo { amount = maxHealth * 10f, attacker = self, weapon = weaponReason, direction = Vector3.down, point = transform.position });
            deathTimer = SkyArena.Active ? 0.15f : respawnDelay;
        }

        public void Respawn()
        {
            Vector3 pos = startPos;
            float yaw = startYaw;
            if (MatchManager.Instance && MatchManager.Instance.GetSpawn(self, out var p, out var r)) { pos = p; yaw = r.eulerAngles.y; }
            WorldDestruction.EnsureSolidGroundAt(pos);
            freeFallTime = 0f;
            motor.Locked = false;
            motor.Teleport(pos + Vector3.up * 0.05f);
            playerCam.Locked = false;
            playerCam.SetLook(yaw, 0f);
            playerCam.DeathAmount = 0f;
            Health = maxHealth;
            IsDead = false;
            DeadForward = false;
            execT = -1f;
            self.alive = true;
            protectTimer = SkyArena.Active ? 0.5f : spawnProtection;
            GameInput.Blocked = MatchManager.Instance && MatchManager.Instance.Ended;
            if (loadout)
            {
                loadout.ApplyPlayerChoice();
                loadout.RefillAll();
                if (loadout.Active) loadout.Active.ExternalLower = 0f;
            }
            Respawned?.Invoke();
        }

        /// <summary>
        /// The player went over to the other team (Teams.RequestSwitch): it starts again on the new side as a fresh spawn,
        /// with no death on the scoreboard and no kill for anybody. In a round with one life (objective modes) it sits the
        /// rest of the round out instead and comes back with everybody at the next one.
        /// </summary>
        public void ChangedTeam()
        {
            if (MatchManager.Instance && MatchManager.Instance.Ended) return;
            if (abilities) abilities.OnDeath(); // running abilities end with the old side
            if (!ObjectiveMode.Current || ObjectiveMode.Current.CanRespawn(self)) { Respawn(); return; }
            if (IsDead) return; // already out of this round: the next one brings it back on the new side
            IsDead = true;
            Health = 0f;
            self.alive = false;
            deathTimer = 0f;
            deathT = 0f;
            execT = -1f;
            LastKiller = null;
            LastKillerWeapon = null;
            GameInput.Blocked = true;
            motor.Locked = true;
            playerCam.Locked = true;
            if (loadout && loadout.Active) loadout.Active.ExternalLower = 1f;
        }

        /// <summary>Time rewind: health as it was (a living player only).</summary>
        public void SetHealthRewind(float h)
        {
            if (IsDead) return;
            Health = Mathf.Clamp(h, 1f, maxHealth);
            protectTimer = Mathf.Max(protectTimer, 0.6f);
        }

        /// <summary>Health back (medic kit, adrenaline), up to the maximum.</summary>
        public void Heal(float amount)
        {
            if (IsDead || amount <= 0f) return;
            Health = Mathf.Min(maxHealth, Health + amount);
        }

        /// <summary>Lying in a team game, a medic can still reach us: the respawn waits (Space respawns at once).</summary>
        public bool AwaitingRevive => IsDead && Teams.Active && !SkyArena.Active && deathTimer > 0f;

        public event Action<Combatant> Revived;

        /// <summary>
        /// A medic brought us back where we fell: half health, same weapons and ammo, a moment of protection. The death
        /// stays on the scoreboard (the kill was already counted).
        /// </summary>
        public void Revive(Combatant medic)
        {
            if (!IsDead || (MatchManager.Instance && MatchManager.Instance.Ended)) return;
            motor.Locked = false;
            playerCam.Locked = false;
            playerCam.DeathAmount = 0f;
            Health = maxHealth * Revive_Health;
            IsDead = false;
            DeadForward = false;
            execT = -1f;
            self.alive = true;
            protectTimer = 1.2f;
            lastHit = Time.time;
            GameInput.Blocked = false;
            if (loadout && loadout.Active) loadout.Active.ExternalLower = 0f;
            ProcAudio.Play(Sfx.Equip, 0.8f);
            Revived?.Invoke(medic);
        }

        /// <summary>Share of the maximum health a revived soldier gets back.</summary>
        public const float Revive_Health = 0.5f;

        void Update()
        {
            float dt = Time.deltaTime;
            if (protectTimer > 0f) protectTimer -= dt;
            if (execT >= 0f) UpdateExecuted(dt);
            if (execT >= 0f && !IsDead) return;
            if (IsDead)
            {
                deathT += dt;
                playerCam.DeathAmount = Anim.Smooth(deathT / 0.9f);
                deathTimer -= dt;
                // waiting for a medic: Space (jump) respawns now
                var kb = UnityEngine.InputSystem.Keyboard.current;
                if (AwaitingRevive && deathT > 1.5f && kb != null && kb.spaceKey.wasPressedThisFrame) deathTimer = 0f;
                bool canRespawn = (!MatchManager.Instance || !MatchManager.Instance.Ended)
                                  && (!ObjectiveMode.Current || ObjectiveMode.Current.CanRespawn(self)); // one life per round
                if (deathTimer <= 0f && canRespawn) Respawn();
                return;
            }
            bool falling = motor && !motor.IsGrounded && !motor.Locked && !motor.IsNoclip && !motor.IsWallRunning
                        && !motor.IsVaulting && !motor.IsPulled && motor.Velocity.y < -0.5f
                        && !SkyArena.IsGunner(self) && !MiniGames.Busy(self) && !CarRace.InRace(self);
            if (falling)
            {
                freeFallTime += dt;
                if (freeFallTime >= FreeFallDeathSeconds)
                {
                    KillInstant("Падение");
                    return;
                }
            }
            else
            {
                freeFallTime = 0f;
            }
            if (Time.time - lastHit > regenDelay && Health < maxHealth)
                Health = Mathf.Min(maxHealth, Health + regenRate * dt);
        }
    }
}
