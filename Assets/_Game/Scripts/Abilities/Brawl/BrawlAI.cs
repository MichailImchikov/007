using UnityEngine;

namespace FPS
{
    /// <summary>
    /// Fighting AI for bots and shooting-range dummies (runs on the authority, presses the same buttons a human does).
    /// It closes the distance, keeps spacing with kicks, pokes and mixes high / low up close, finishes its chains
    /// on contact, reacts to the opponent's attacks after a human-like delay (blocking at the right height with a
    /// probability), punishes whiffed attacks and spends a full meter on the super. All by CombatBot.difficulty.
    /// </summary>
    public partial class Brawl
    {
        float simTime;

        void AIThink(Fighter me, Fighter op, float dt)
        {
            int d = Mathf.Clamp(me.difficulty, 0, 2);
            float reaction = d == 0 ? 0.34f : d == 2 ? 0.13f : 0.21f;
            float blockP = d == 0 ? 0.3f : d == 2 ? 0.8f : 0.55f;
            float readP = d == 0 ? 0.45f : d == 2 ? 0.9f : 0.7f;
            float punishP = d == 0 ? 0.3f : d == 2 ? 0.9f : 0.6f;
            float chainP = d == 0 ? 0.45f : d == 2 ? 0.95f : 0.75f;
            float aggr = d == 0 ? 0.45f : d == 2 ? 0.8f : 0.62f;
            float dist = Mathf.Abs(op.x - me.x);
            int toward = op.x > me.x ? 1 : -1;
            byte towardBit = toward > 0 ? BrawlInput.R : BrawlInput.L, awayBit = toward > 0 ? BrawlInput.L : BrawlInput.R;
            byte holds = 0, edges = 0;

            // a new attack of the opponent: decide (once) how to answer it, after the reaction time
            if (IsAttack(op.act) && op.attackSerial != me.aiSeenAttack)
            {
                me.aiSeenAttack = op.attackSerial;
                var m = M(op.act);
                if (dist < m.reach + 1.3f || op.act == BrawlAct.Special)
                {
                    float r = Random.value;
                    if (r < blockP)
                    {
                        me.aiReactAt = simTime + reaction * Random.Range(0.8f, 1.3f);
                        me.aiHoldBlockUntil = simTime + m.Total + 0.15f;
                        bool low = m.h == Hgt.Low;
                        bool right = Random.value < readP;
                        me.aiBlockLow = m.h == Hgt.Over ? !right : right ? low : !low;
                        me.aiPlan = 4;
                    }
                    else if (op.act == BrawlAct.Kick && Random.value < readP * 0.5f)
                    {
                        // duck under the high kick, then sweep the standing leg
                        me.aiReactAt = simTime + reaction;
                        me.aiHoldBlockUntil = simTime + m.Total;
                        me.aiBlockLow = true;
                        me.aiPlan = 5;
                    }
                }
            }
            if (me.aiReactAt >= 0f && simTime >= me.aiHoldBlockUntil)
            {
                bool ducked = me.aiPlan == 5;
                me.aiReactAt = -1f;
                me.aiPlan = 0;
                me.aiThink = 0f;
                if (ducked && dist < 1.4f && Random.value < punishP) { me.input.holds = BrawlInput.D; me.input.edges |= BrawlInput.Kick; return; }
            }
            if (me.aiReactAt >= 0f && simTime >= me.aiReactAt)
            {
                holds = me.aiPlan == 5 ? BrawlInput.D : (byte)(BrawlInput.B | (me.aiBlockLow ? BrawlInput.D : 0));
                me.input.holds = holds;
                return;
            }

            // own attack: finish the chain when it connected
            if (IsAttack(me.act))
            {
                if (me.contact && me.aiChainSerial != me.attackSerial)
                {
                    me.aiChainSerial = me.attackSerial;
                    if (Random.value < chainP)
                    {
                        if (me.meter >= MaxMeter && Random.value < 0.4f) edges |= BrawlInput.Special;
                        else edges |= Random.value < 0.75f ? BrawlInput.Punch : BrawlInput.Kick;
                    }
                }
                me.input.holds = me.act == BrawlAct.LowPunch || me.act == BrawlAct.Sweep ? BrawlInput.D : (byte)0;
                me.input.edges |= edges;
                return;
            }
            if (me.act == BrawlAct.Jump)
            {
                if (!me.airAttacked && dist < 1.5f && me.vy < 2f) me.input.edges |= Random.value < 0.6f ? BrawlInput.Kick : BrawlInput.Punch;
                me.input.holds = 0;
                return;
            }
            if (!IsFree(me.act)) { me.input.holds = 0; return; }

            me.aiThink -= dt;
            if (me.aiThink <= 0f)
            {
                me.aiThink = Random.Range(0.12f, 0.3f) * (d == 2 ? 0.7f : d == 0 ? 1.4f : 1f);
                var om = M(op.act);
                bool whiffed = IsAttack(op.act) && !op.contact && op.actT > om.su + om.ac;
                bool wallBehind = Mathf.Abs(me.x) > StageHalf - 1.3f && Mathf.Sign(me.x) == -toward;
                float r = Random.value;
                me.aiPlan = 0;
                if (whiffed && dist < 1.5f && r < punishP)
                    edges |= dist < 1.05f ? BrawlInput.Punch : BrawlInput.Kick;
                else if (me.meter >= MaxMeter && dist < 3.2f && r < 0.25f + 0.1f * d)
                    edges |= BrawlInput.Special;
                else if (wallBehind && dist < 1.5f && r < 0.3f)
                {
                    edges |= BrawlInput.Jump;
                    holds |= towardBit;
                }
                else if (dist > 2.4f)
                {
                    if (r < 0.2f) edges |= toward > 0 ? BrawlInput.DashR : BrawlInput.DashL;
                    else if (r < 0.3f && dist < 3.3f) { edges |= BrawlInput.Jump; holds |= towardBit; }
                    else me.aiPlan = 1;
                }
                else if (dist > 1.15f)
                {
                    if (r < aggr * 0.45f && dist < 1.45f) edges |= BrawlInput.Kick;
                    else if (r < aggr * 0.6f && dist < 1.4f) { edges |= BrawlInput.Kick; holds |= BrawlInput.D; }
                    else if (r < 0.75f) me.aiPlan = 1;
                    else if (r < 0.9f) me.aiPlan = 2;
                }
                else
                {
                    if (r < aggr)
                    {
                        float k = Random.value;
                        if (k < 0.45f) edges |= BrawlInput.Punch;
                        else if (k < 0.65f) { edges |= BrawlInput.Punch; holds |= BrawlInput.D; }
                        else if (k < 0.8f) { edges |= BrawlInput.Kick; holds |= BrawlInput.D; }
                        else edges |= dist > 0.8f ? BrawlInput.Kick : BrawlInput.Punch;
                    }
                    else if (r < aggr + (1f - aggr) * 0.5f) { me.aiPlan = 4; me.aiPlanUntil = simTime + Random.Range(0.25f, 0.6f); }
                    else me.aiPlan = 2;
                }
                if (me.aiPlan != 4) me.aiPlanUntil = simTime + me.aiThink;
            }
            switch (me.aiPlan)
            {
                case 1: holds |= towardBit; break;
                case 2: holds |= awayBit; break;
                case 4: if (simTime < me.aiPlanUntil) holds |= BrawlInput.B; else me.aiPlan = 0; break;
            }
            me.input.holds = holds;
            me.input.edges |= edges;
        }
    }
}
