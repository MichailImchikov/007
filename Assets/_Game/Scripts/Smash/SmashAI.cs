using UnityEngine;

namespace FPS.Smash
{
    /// <summary>
    /// Multi-fighter platform-brawler AI (Easy / Normal / Hard):
    /// navigates one-way & moving platforms, picks dynamic targets in 3–6 player brawls,
    /// executes combos, air juggles, directional specials, defensive shields/dodges, and Ultimates.
    /// </summary>
    public class SmashAI
    {
        readonly int diff; // 0 easy, 1 normal, 2 hard
        int targetSlot = -1;
        float retargetT;
        float thinkT;
        float shieldHoldT;
        float actionCooldown;
        int strafeDir = 1;

        public SmashAI(int difficulty)
        {
            diff = Mathf.Clamp(difficulty, 0, 2);
            retargetT = Random.Range(0.2f, 0.9f);
        }

        public SmashInputFrame Think(SmashFighter me, SmashSim sim, float dt)
        {
            var inp = new SmashInputFrame();
            if (!me.Alive || sim.MatchEnded) return inp;

            retargetT -= dt;
            thinkT -= dt;
            if (actionCooldown > 0f) actionCooldown -= dt;
            if (shieldHoldT > 0f) shieldHoldT -= dt;

            SmashFighter target = PickTarget(me, sim);
            if (target == null) return inp;

            // Opportunistically chase nearby arena pickups (especially Medkits when hurt!)
            if (sim.Pickups.Count > 0 && diff >= 1)
            {
                SmashPickup bestPk = null;
                float bestScore = 999f;
                for (int i = 0; i < sim.Pickups.Count; i++)
                {
                    var pk = sim.Pickups[i];
                    float d = Vector2.Distance(me.pos + Vector2.up * 0.9f, pk.pos);
                    float maxSeek = (pk.kind == PickupKind.Medkit && me.hp < me.maxHp * 0.72f) ? 11f : 6.5f;
                    if (d < maxSeek && d < bestScore) { bestScore = d; bestPk = pk; }
                }
                if (bestPk != null)
                {
                    Vector2 pd = bestPk.pos - (me.pos + Vector2.up * 0.9f);
                    inp.moveX = pd.x >= 0f ? (sbyte)1 : (sbyte)-1;
                    if (pd.y > 1.1f && (me.grounded || me.jumpsLeft > 0) && Random.value < 0.14f)
                    {
                        inp.buttons |= SmashInputFrame.BtnJump;
                        inp.pressed |= SmashInputFrame.BtnJump;
                    }
                    return inp;
                }
            }

            Vector2 delta = target.pos - me.pos;
            float distX = Mathf.Abs(delta.x);
            float distY = delta.y;
            sbyte dirToTarget = delta.x >= 0f ? (sbyte)1 : (sbyte)-1;

            // Defensive reaction against incoming close attacks
            bool threatClose = target.state == FighterState.Attack && distX < 2.6f && Mathf.Abs(distY) < 1.8f;
            if (threatClose && shieldHoldT <= 0f && thinkT <= 0f)
            {
                float defendChance = diff == 0 ? 0.14f : diff == 1 ? 0.36f : 0.62f;
                if (Random.value < defendChance)
                {
                    if (Random.value < 0.45f && me.dodgeCooldownT <= 0f)
                    {
                        inp.moveX = (sbyte)-dirToTarget;
                        inp.buttons |= SmashInputFrame.BtnShield;
                        inp.pressed |= SmashInputFrame.BtnShield;
                        thinkT = 0.25f;
                        return inp;
                    }
                    shieldHoldT = Random.Range(0.22f, 0.42f);
                }
                thinkT = 0.18f;
            }

            if (shieldHoldT > 0f && me.grounded && me.shieldHp > 20f)
            {
                inp.buttons |= SmashInputFrame.BtnShield;
                return inp;
            }

            // Ultimate trigger when ready and someone is in range
            float ultRange = (me.fighterId == FighterId.Vector || me.fighterId == FighterId.Pyro ||
                              me.fighterId == FighterId.Chronos || me.fighterId == FighterId.Arcanus ||
                              me.fighterId == FighterId.Valkyrie) ? 10.5f : 5.5f;
            if (me.ultCharge >= 99.5f && distX < ultRange && Mathf.Abs(distY) < 4.5f && actionCooldown <= 0f)
            {
                inp.moveX = dirToTarget;
                inp.buttons |= SmashInputFrame.BtnUlt;
                inp.pressed |= SmashInputFrame.BtnUlt;
                actionCooldown = 0.4f;
                return inp;
            }

            // Platform navigation & horizontal chase
            float preferredRange = me.fighterId switch
            {
                FighterId.Vector => 5.6f,
                FighterId.Pyro => 3.5f,
                FighterId.Arcanus => 3.3f,
                FighterId.Frost => 2.1f,
                FighterId.Chronos => 2.2f,
                FighterId.Berserk => 1.35f,
                _ => 1.55f,
            };
            if (distX > preferredRange)
            {
                inp.moveX = dirToTarget;
            }
            else if (distX < 0.75f)
            {
                inp.moveX = (sbyte)(Random.value < 0.5f ? strafeDir : -dirToTarget);
            }
            else
            {
                inp.moveX = dirToTarget;
            }

            // Jump up onto higher platforms or chase airborne enemies
            if (distY > 1.35f && (me.grounded || me.jumpsLeft > 0) && Random.value < (diff == 0 ? 0.05f : 0.12f))
            {
                inp.buttons |= SmashInputFrame.BtnJump;
                inp.pressed |= SmashInputFrame.BtnJump;
            }
            // Drop through platform if enemy is below
            else if (distY < -1.4f && me.grounded && me.standingPlatform >= 0 && Random.value < 0.09f)
            {
                inp.moveY = -1;
                inp.pressed |= SmashInputFrame.BtnDrop;
            }
            // Fast-fall to pursue lower enemy
            else if (!me.grounded && distY < -1.0f && me.vel.y < 0f)
            {
                inp.moveY = -1;
            }

            // Combo follow-up while attacking!
            if (me.state == FighterState.Attack && me.activeMoveSpec.cancelAt > 0f && me.stateT >= me.activeMoveSpec.cancelAt)
            {
                float chainChance = diff == 0 ? 0.25f : diff == 1 ? 0.58f : 0.85f;
                if (Random.value < chainChance)
                {
                    if (me.activeMove == MoveId.Jab1 || me.activeMove == MoveId.Jab2)
                    {
                        inp.moveX = dirToTarget;
                        inp.moveY = (sbyte)(Random.value < 0.28f ? 1 : 0);
                        inp.pressed |= SmashInputFrame.BtnLight;
                        inp.buttons |= SmashInputFrame.BtnLight;
                        return inp;
                    }
                    if (me.moveHitConfirmed && (me.activeMoveSpec.flags & MoveFlags.Launcher) != 0)
                    {
                        inp.pressed |= SmashInputFrame.BtnJump;
                        inp.buttons |= SmashInputFrame.BtnJump;
                        return inp;
                    }
                }
            }

            // Offensive attack selection
            if (actionCooldown <= 0f)
            {
                float attackRate = diff == 0 ? 0.045f : diff == 1 ? 0.095f : 0.17f;

                // Close-range melee / aerials / heavies
                if (distX < 2.25f && Mathf.Abs(distY) < 1.95f && Random.value < attackRate * 2.2f)
                {
                    inp.moveX = dirToTarget;
                    float r = Random.value;
                    if (!me.grounded)
                    {
                        inp.moveY = (sbyte)(distY > 0.6f ? 1 : distY < -0.7f ? -1 : 0);
                        inp.pressed |= SmashInputFrame.BtnLight;
                        inp.buttons |= SmashInputFrame.BtnLight;
                    }
                    else if (r < 0.56f)
                    {
                        inp.moveY = (sbyte)(distY > 0.8f ? 1 : Random.value < 0.2f ? -1 : 0);
                        inp.pressed |= SmashInputFrame.BtnLight;
                        inp.buttons |= SmashInputFrame.BtnLight;
                    }
                    else if (r < 0.82f)
                    {
                        inp.moveY = (sbyte)(distY > 0.9f ? 1 : Random.value < 0.25f ? -1 : 0);
                        inp.pressed |= SmashInputFrame.BtnHeavy;
                        inp.buttons |= SmashInputFrame.BtnHeavy;
                    }
                    else
                    {
                        inp.moveY = (sbyte)(distY > 1.0f ? 1 : Random.value < 0.35f ? -1 : 0);
                        inp.pressed |= SmashInputFrame.BtnSpecial;
                        inp.buttons |= SmashInputFrame.BtnSpecial;
                    }
                    actionCooldown = diff == 0 ? 0.34f : diff == 1 ? 0.18f : 0.08f;
                }
                // Mid-long range specials (projectiles / dashes / runes / sniper / rewind)
                float maxSpecRange = (me.fighterId == FighterId.Vector || me.fighterId == FighterId.Pyro) ? 13.5f : 9.5f;
                if (me.fighterId == FighterId.Chronos && me.hp < me.maxHp * 0.52f && Random.value < attackRate * 0.35f)
                {
                    // Chronos emergency Time Rewind heal!
                    inp.moveY = 1;
                    inp.pressed |= SmashInputFrame.BtnSpecial;
                    inp.buttons |= SmashInputFrame.BtnSpecial;
                    actionCooldown = 0.75f;
                }
                else if (distX >= 2.4f && distX < maxSpecRange && Mathf.Abs(distY) < 2.6f && Random.value < attackRate * 0.72f)
                {
                    inp.moveX = dirToTarget;
                    float r = Random.value;
                    if (r < 0.45f) inp.moveX = 0; // Neutral special (projectile / railgun / flamethrower)
                    else if (r < 0.82f) inp.moveX = dirToTarget; // Side special (dash / grenade / blink / rush)
                    else inp.moveY = -1; // Down special (shockwave / mine / freeze ring / roar)
                    inp.pressed |= SmashInputFrame.BtnSpecial;
                    inp.buttons |= SmashInputFrame.BtnSpecial;
                    actionCooldown = diff == 0 ? 0.65f : diff == 1 ? 0.38f : 0.22f;
                }
            }

            return inp;
        }

        SmashFighter PickTarget(SmashFighter me, SmashSim sim)
        {
            if (retargetT <= 0f || targetSlot < 0 || targetSlot >= sim.Fighters.Count || !sim.Fighters[targetSlot].Alive)
            {
                retargetT = Random.Range(1.4f, 3.0f);
                strafeDir = Random.value < 0.5f ? -1 : 1;
                float bestScore = float.MaxValue;
                int bestIdx = -1;
                for (int i = 0; i < sim.Fighters.Count; i++)
                {
                    var cand = sim.Fighters[i];
                    if (cand.slot == me.slot || !cand.Alive) continue;
                    // Prefer closer + lower HP enemies
                    float d = Vector2.Distance(me.pos, cand.pos) + (cand.hp / Mathf.Max(1f, cand.maxHp)) * 2.5f + Random.Range(0f, 2.0f);
                    if (d < bestScore) { bestScore = d; bestIdx = i; }
                }
                targetSlot = bestIdx;
            }
            return targetSlot >= 0 && targetSlot < sim.Fighters.Count ? sim.Fighters[targetSlot] : null;
        }
    }
}
