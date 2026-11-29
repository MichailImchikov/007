using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace FPS
{
    /// <summary>
    /// "Поножовщина" ability: everybody around the caster is thrown into a <see cref="KnifeDuel"/> at once — no clash
    /// needed. The caster locks blades with the nearest enemy within the radius; the other fighters in the radius are
    /// paired off by proximity (closest pairs first) into duels against each other. Both fighters of a pair must be
    /// enemies of each other: in free-for-all anybody fights anybody, in team modes an enemy of the caster is paired
    /// with one of the caster's teammates nearby (<see cref="AlliesJoin"/>). An odd one out stays free. A fighter is
    /// dragged in only if it can be pulled straight over: nothing solid in between at chest height, no more than
    /// <see cref="MaxRise"/> above or below, and a pair no farther apart than the radius. The opponent is pulled to the
    /// first fighter's spot (the caster stays where he is).
    ///
    /// Online: the machine that starts a duel is its authority and has to simulate one of its two fighters
    /// (<see cref="KnifeDuel.CanForce"/>). A pair whose fighters both live on other machines is handed to the owner of
    /// one of them — a human's machine if there is one (AbilityNetEffect.KnifeFight → <see cref="OnNetEffect"/>), which
    /// checks the pair again and starts the duel there. The shockwave others see is the caster's AbilityNetEvent.Area.
    /// </summary>
    public static class KnifeFight
    {
        /// <summary>Team modes: the caster's teammates in the radius are paired with the enemies left over (opposite teams only).</summary>
        public const bool AlliesJoin = true;
        /// <summary>Largest height difference between two fighters that can still be pulled together (metres).</summary>
        public const float MaxRise = 2.5f;

        const byte OpStart = 1; // AbilityNetEffect.KnifeFight: start a duel here (B's net id, radius)

        static readonly List<Combatant> pool = new List<Combatant>();
        static readonly List<(float d, int i, int j)> candidates = new List<(float d, int i, int j)>();
        static readonly RaycastHit[] hits = new RaycastHit[16];

        /// <summary>Caster side. <paramref name="pairs"/> = duels started. False (with a reason) if nobody is in range.</summary>
        public static bool Begin(Combatant caster, float radius, out int pairs, out string why)
        {
            pairs = 0;
            why = null;
            if (!caster || !caster.alive || caster.remote) return false;
            if (KnifeDuel.Suspended || TimeRewind.Playing) { why = "Сейчас не до ножей"; return false; }
            Vector3 cp = caster.transform.position;

            // everybody who can be dragged in (enemies, and the caster's teammates as their partners)
            pool.Clear();
            bool enemyNear = false, enemyFree = false;
            foreach (var c in Combatant.All)
            {
                if (!c || c == caster || !c.alive || c.IsClone) continue;
                bool enemy = caster.IsEnemyOf(c);
                if (!enemy && !(AlliesJoin && c.team >= 0)) continue;
                if (Vector3.Distance(c.transform.position, cp) > radius) continue;
                if (enemy) enemyNear = true;
                if (!Eligible(c)) continue;
                if (enemy) enemyFree = true;
                pool.Add(c);
            }
            if (!enemyNear) { why = $"Нет врагов рядом ({radius:0} м)"; return false; }
            if (!enemyFree) { why = "Все враги рядом заняты"; return false; }

            // the caster's own duel: the nearest enemy that can be pulled over
            if (Eligible(caster))
            {
                Combatant best = null;
                float bestD = float.MaxValue;
                foreach (var c in pool)
                {
                    if (!caster.IsEnemyOf(c)) continue;
                    float d = Vector3.Distance(c.transform.position, cp);
                    if (d < bestD && Reachable(caster, c, radius)) { bestD = d; best = c; }
                }
                if (best && KnifeDuel.Force(caster, best)) { pairs++; pool.Remove(best); }
            }

            // the rest: the closest pairs of enemies first
            candidates.Clear();
            for (int i = 0; i < pool.Count; i++)
                for (int j = i + 1; j < pool.Count; j++)
                {
                    Combatant x = pool[i], y = pool[j];
                    if (!x.IsEnemyOf(y) || (!caster.IsEnemyOf(x) && !caster.IsEnemyOf(y))) continue;
                    float d = Vector3.Distance(x.transform.position, y.transform.position);
                    if (d > radius || !Reachable(x, y, radius)) continue;
                    candidates.Add((d, i, j));
                }
            candidates.Sort((p, q) => p.d.CompareTo(q.d));
            var taken = new bool[pool.Count];
            foreach (var (_, i, j) in candidates)
            {
                if (taken[i] || taken[j]) continue;
                if (!StartPair(caster, pool[i], pool[j], radius)) continue;
                taken[i] = taken[j] = true;
                pairs++;
            }
            pool.Clear();
            candidates.Clear();

            if (pairs == 0) { why = "Врагов не достать: стены или перепад высот"; return false; }
            return true;
        }

        /// <summary>Free to be thrown into a duel: <see cref="KnifeDuel.CanFight"/>, and not the sky arena's gunner.</summary>
        static bool Eligible(Combatant c) => KnifeDuel.CanFight(c) && !SkyArena.IsGunner(c);

        /// <summary>Close enough, not too far above / below, and nothing solid between them at chest height (bodies don't count).</summary>
        static bool Reachable(Combatant a, Combatant b, float maxDist)
        {
            Vector3 pa = a.transform.position, pb = b.transform.position;
            if (Mathf.Abs(pa.y - pb.y) > MaxRise) return false;
            Vector3 from = pa + Vector3.up * 1.2f, to = pb + Vector3.up * 1.2f;
            Vector3 dir = to - from;
            float len = dir.magnitude;
            if (len > maxDist) return false;
            if (len < 0.05f) return true;
            int n = Physics.RaycastNonAlloc(from, dir / len, hits, len, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
                if (!hits[i].collider.GetComponentInParent<Combatant>()) return false;
            return true;
        }

        /// <summary>
        /// Starts one pair where it can run: here if one of the two is simulated here, otherwise on the owner of one of
        /// them (a human's machine first). True = started, or handed over (counted optimistically).
        /// </summary>
        static bool StartPair(Combatant caster, Combatant x, Combatant y, float radius)
        {
            if (!x.remote) return KnifeDuel.Force(x, y);
            if (!y.remote) return KnifeDuel.Force(y, x);
            if (!Net.Active || x.netId == 0 || y.netId == 0) return false;
            var a = y.human && !x.human ? y : x;
            var b = a == x ? y : x;
            short bid = (short)b.netId;
            NetGame.SendAbilityEffect(a, caster, AbilityNetEffect.KnifeFight, w => { w.Write(OpStart); w.Write(bid); w.Write(radius); });
            return true;
        }

        /// <summary>Broadcast channel (unused: the shockwave goes out as AbilityNetEvent.Area, the duels as DuelStart).</summary>
        public static void OnNetEvent(Combatant caster, BinaryReader r) { }

        /// <summary>
        /// Owner of <paramref name="self"/>: a caster elsewhere threw our fighter into a duel with a fighter that is not
        /// simulated on the caster's machine. Checked again here (things change on the way), then started with ours as A.
        /// </summary>
        public static void OnNetEffect(Combatant self, Combatant sender, BinaryReader r)
        {
            byte op = r.ReadByte();
            if (op != OpStart) return;
            var other = NetGame.Find(r.ReadInt16());
            float radius = r.ReadSingle();
            if (!self || self.remote || !other || other == self) return;
            if (!Eligible(self) || !Eligible(other) || !Reachable(self, other, radius * 1.25f)) return;
            KnifeDuel.Force(self, other);
        }
    }
}
