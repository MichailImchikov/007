using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace FPS
{
    /// <summary>
    /// Network side of the race, all on the AbilityNetEvent.CarRace channel (broadcast by a combatant this
    /// machine simulates, received on its mirror elsewhere). Sub-opcodes: Start (seed + participants, from the
    /// caster), Finish (an owner's racer crossed the line), Results (the caster's final order), Rocket / Oil
    /// (a buff was used), Hit (the victim's owner decided a rocket / slick got its car), Shield, Boost (visuals),
    /// Abort (the match ended).
    /// </summary>
    public partial class CarRace
    {
        const byte OpStart = 0, OpFinish = 1, OpResults = 2, OpRocket = 3, OpOil = 4, OpHit = 5, OpShield = 6, OpAbort = 7, OpBoost = 8;

        /// <summary>Broadcast as <paramref name="from"/> (a combatant simulated here); no-op offline.</summary>
        void SendFrom(Combatant from, Action<BinaryWriter> body)
        {
            if (!Net.Active) return;
            if (!from || from.remote || !from.abilities || from.netId == 0) { SendFromAny(body); return; }
            from.abilities.SendEventPublic(AbilityNetEvent.CarRace, body);
        }

        /// <summary>Broadcast as the caster if it is ours, otherwise as any fighter this machine simulates.</summary>
        void SendFromAny(Action<BinaryWriter> body)
        {
            if (!Net.Active) return;
            Combatant from = raceCaster && !raceCaster.remote && raceCaster.abilities && raceCaster.netId != 0 ? raceCaster : null;
            if (!from)
                foreach (var r in racers)
                    if (r.c && r.local && r.c.abilities && r.c.netId != 0) { from = r.c; break; }
            if (!from)
                foreach (var c in Combatant.All)
                    if (c && !c.remote && c.abilities && c.netId != 0) { from = c; break; }
            if (from) from.abilities.SendEventPublic(AbilityNetEvent.CarRace, body);
        }

        Racer ByNet(int netId)
        {
            if (netId == 0) return null;
            foreach (var r in racers) if (r.netId == netId) return r;
            return null;
        }

        /// <summary>AbilityNetEvent.CarRace from another machine (on the sender's mirror).</summary>
        public static void OnNetEvent(Combatant caster, BinaryReader r)
        {
            byte op = r.ReadByte();
            if (op == OpStart)
            {
                int seed = r.ReadInt32();
                int n = r.ReadByte();
                var list = new List<Combatant>(n);
                for (int i = 0; i < n; i++) list.Add(NetGame.Find(r.ReadInt16()));
                if (Active) return;
                Ensure().Begin(caster, seed, list, false);
                return;
            }
            if (!Active) return;
            var me = Instance;
            switch (op)
            {
                case OpFinish:
                {
                    var rc = me.ByNet(r.ReadInt16());
                    float t = r.ReadSingle();
                    if (rc != null && !rc.local) me.Finish(rc, t, false);
                    break;
                }
                case OpResults:
                {
                    int n = r.ReadByte();
                    var order = new List<Racer>(n);
                    for (int i = 0; i < n; i++) { var rc = me.ByNet(r.ReadInt16()); if (rc != null) order.Add(rc); }
                    if (!me.authority) me.ApplyResults(order);
                    break;
                }
                case OpRocket:
                {
                    int id = r.ReadInt32();
                    var shooter = me.ByNet(r.ReadInt16());
                    var target = me.ByNet(r.ReadInt16());
                    float s = r.ReadSingle(), lat = r.ReadSingle();
                    if (me.RocketById(id) != null) break;
                    // the sender's unwrapped distance, re-based on our view of the shooter
                    float prog = shooter != null && shooter.car ? shooter.car.progress + me.Track.Delta(s, shooter.car.s) : s;
                    me.FireRocket(shooter, target, id, prog, lat);
                    break;
                }
                case OpOil:
                {
                    int id = r.ReadInt32();
                    var dropper = me.ByNet(r.ReadInt16());
                    Vector3 p = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                    me.DropOil(dropper, id, p);
                    break;
                }
                case OpHit:
                {
                    int kind = r.ReadByte();
                    int id = r.ReadInt32();
                    var victim = me.ByNet(r.ReadInt16());
                    bool blocked = r.ReadBoolean();
                    if (kind == 0)
                    {
                        var rk = me.RocketById(id);
                        Vector3 p = victim != null && victim.car ? victim.car.pos + Vector3.up * 0.8f : rk != null ? rk.pos : Vector3.zero;
                        if (rk != null) { rk.model = DestroyModel(rk.model); me.rockets.Remove(rk); }
                        if (p != Vector3.zero) me.RocketBlast(p, blocked);
                        if (rk != null && rk.shooter != null && rk.shooter.isMe && me.hud && !blocked && victim != null) me.hud.Flash("ПОПАДАНИЕ!", victim.name, RaceItems.Color(RaceItem.Rocket));
                    }
                    else me.RemoveOil(id);
                    if (blocked && victim != null && victim.car) victim.car.shieldUp = false;
                    break;
                }
                case OpShield:
                {
                    var rc = me.ByNet(r.ReadInt16());
                    bool on = r.ReadBoolean();
                    if (rc != null && rc.car && !rc.local) rc.car.SetShield(on, ShieldTime);
                    break;
                }
                case OpBoost:
                {
                    var rc = me.ByNet(r.ReadInt16());
                    float dur = r.ReadSingle();
                    if (rc != null && rc.car && !rc.local) rc.car.remoteBoostT = dur;
                    break;
                }
                case OpAbort:
                    me.EndRace(false);
                    break;
            }
        }

        /// <summary>AbilityNetEffect.CarRace (unused: race hits travel as broadcast events decided by the victim's owner).</summary>
        public static void OnNetEffect(Combatant self, Combatant sender, BinaryReader r) { }

        /// <summary>NetProxy snapshot: the remote combatant is (not) driving — show / hide its car.</summary>
        public static void RemoteInCar(Combatant c, bool inCar)
        {
            if (!Active || !c) return;
            if (Instance.byC.TryGetValue(c, out var r) && !r.local) r.remoteInCar = inCar;
        }
    }
}
