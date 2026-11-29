using System.Collections.Generic;
using UnityEngine;

namespace FPS
{
    /// <summary>
    /// Buffs of the race: item boxes (a random buff by place, after a short roulette), boost pads, and what the
    /// buffs do — nitro, a homing rocket at the car ahead, an oil slick behind, a shield that eats one hit, a hop.
    /// Rockets and slicks exist on every machine; whether one got a car is decided by that car's owner, who
    /// broadcasts the hit so everybody else removes it.
    /// </summary>
    public partial class CarRace
    {
        public class Rocket
        {
            public int id;
            public Racer shooter, target;
            public float prog, lat, life, wait;
            public Vector3 pos;
            public bool direct;
            public Transform model;
            public float smokeAcc;
        }

        public class Oil
        {
            public int id;
            public Racer dropper;
            public Vector3 pos;
            public float s, lat, t;
            public Transform model;
        }

        public readonly List<Rocket> rockets = new List<Rocket>();
        public readonly List<Oil> oils = new List<Oil>();
        int localObjId;
        const float RocketSpeed = 74f, OilLife = 30f, ShieldTime = 10f;

        int NewObjId() => Net.Active ? NetGame.NewId() : ++localObjId;

        void ClearItems()
        {
            foreach (var rk in rockets) if (rk.model) Destroy(rk.model.gameObject);
            foreach (var o in oils) if (o.model) Destroy(o.model.gameObject);
            rockets.Clear();
            oils.Clear();
        }

        /// <summary>A rocket is flying at <paramref name="r"/> (AI shield, HUD warning).</summary>
        public bool RocketComing(Racer r)
        {
            foreach (var rk in rockets) if (rk.target == r && rk.life > 0.1f) return true;
            return false;
        }

        float BackFraction(Racer r)
        {
            int n = 0;
            foreach (var o in standings) if (o.Participating) n++;
            if (n <= 1) return 0f;
            return Mathf.Clamp01((PlaceOf(r) - 1f) / (n - 1f));
        }

        void UpdateItems(float dt)
        {
            if (Track == null) return;
            float t = Time.time;
            // item boxes: spin, rainbow, respawn; picked up by any car (only local ones get the buff)
            foreach (var b in Track.boxes)
            {
                if (!b.t) continue;
                if (b.respawn > 0f)
                {
                    b.respawn -= dt;
                    if (b.t.gameObject.activeSelf) b.t.gameObject.SetActive(false);
                    if (b.respawn > 0f) continue;
                    b.t.gameObject.SetActive(true);
                    b.t.localScale = Vector3.one * 0.2f;
                }
                b.t.localScale = Vector3.MoveTowards(b.t.localScale, Vector3.one, dt * 3f);
                b.t.position = b.pos + Vector3.up * Mathf.Sin(t * 2.2f + b.lat) * 0.18f;
                b.t.rotation = Quaternion.Euler(20f, t * 90f + b.lat * 20f, 20f);
                Color c = Color.HSVToRGB(Mathf.Repeat(t * 0.25f + b.lat * 0.05f, 1f), 0.6f, 1f);
                b.mat.SetColor("_BaseColor", c);
                b.mat.SetColor("_EmissionColor", c * 1.2f);
                foreach (var r in racers)
                {
                    if (!r.Visible) continue;
                    Vector3 d = r.car.pos + Vector3.up * 0.8f - b.pos;
                    if (Mathf.Abs(d.y) > 2.5f || d.x * d.x + d.z * d.z > 2.4f * 2.4f) continue;
                    b.respawn = 2.5f;
                    RaceFX.Burst(b.pos, 24, c, 7f);
                    ProcAudio.PlayAt(Sfx.Click, b.pos, 0.8f, 0.1f);
                    if (r.local && r.joined && !r.finished && r.item == RaceItem.None && r.rollT <= 0f) GiveItem(r);
                    break;
                }
            }

            // boost pads
            foreach (var r in racers)
            {
                if (!r.local || !r.joined || !r.car || !r.car.grounded || r.padCd > 0f || CurPhase < Phase.Racing) continue;
                foreach (var p in Track.pads)
                {
                    if (Mathf.Abs(Track.Delta(r.car.s, p.s)) > BoostPad.HalfLen || Mathf.Abs(r.car.lat - p.lat) > BoostPad.HalfWid + 0.7f) continue;
                    r.padCd = 0.8f;
                    r.car.Boost(1.1f, 3f);
                    SendBoost(r, 1.1f);
                    break;
                }
            }

            UpdateRockets(dt);
            UpdateOil(dt);
        }

        void GiveItem(Racer r)
        {
            r.item = RaceItems.Roll(BackFraction(r));
            r.rollT = 1f;
            r.ai?.OnNewItem();
            if (r.isMe) ProcAudio.Play(Sfx.AbilityPickup, 0.6f, 0.03f);
        }

        /// <summary>E: use the buff in the slot.</summary>
        public void UseItem(Racer r)
        {
            if (r.item == RaceItem.None || r.rollT > 0f || !r.car || !r.joined) return;
            var it = r.item;
            r.item = RaceItem.None;
            var car = r.car;
            switch (it)
            {
                case RaceItem.Nitro:
                    car.Boost(1.8f, 4f);
                    SendBoost(r, 1.8f);
                    break;
                case RaceItem.Rocket:
                {
                    var target = RacerAhead(r);
                    int id = NewObjId();
                    float prog = car.progress + 3f, lat = car.lat;
                    FireRocket(r, target, id, prog, lat);
                    SendFrom(r.c, w =>
                    {
                        w.Write(OpRocket); w.Write(id); w.Write((short)r.netId); w.Write((short)(target != null ? target.netId : 0));
                        w.Write(Track.Wrap(prog)); w.Write(lat);
                    });
                    if (r.isMe && hud) hud.Flash(target != null ? "Ракета → " + target.name : "Ракета ушла вперёд", null, RaceItems.Color(it));
                    break;
                }
                case RaceItem.Oil:
                {
                    int id = NewObjId();
                    Vector3 p = car.pos - car.Forward * 3.4f;
                    DropOil(r, id, p);
                    SendFrom(r.c, w => { w.Write(OpOil); w.Write(id); w.Write((short)r.netId); w.Write(p.x); w.Write(p.y); w.Write(p.z); });
                    break;
                }
                case RaceItem.Shield:
                    car.SetShield(true, ShieldTime);
                    ProcAudio.PlayAt(Sfx.Parry, car.pos + Vector3.up, 0.8f, 0.05f);
                    SendFrom(r.c, w => { w.Write(OpShield); w.Write((short)r.netId); w.Write(true); });
                    break;
                case RaceItem.Hop:
                    car.Hop();
                    break;
            }
        }

        void SendBoost(Racer r, float dur) => SendFrom(r.c, w => { w.Write(OpBoost); w.Write((short)r.netId); w.Write(dur); });

        // ------------------------------------------------------------------ rockets

        void FireRocket(Racer shooter, Racer target, int id, float prog, float lat)
        {
            var rk = new Rocket { id = id, shooter = shooter, target = target, prog = prog, lat = lat };
            rk.pos = Track.Point(prog, lat) + Vector3.up;
            var root = AbilityProps.Root("RaceRocket", transform);
            AbilityProps.BuildRocket(root, out _);
            root.localScale = Vector3.one * 1.6f;
            root.position = rk.pos;
            rk.model = root;
            rockets.Add(rk);
            ProcAudio.PlayAt(Sfx.RocketLaunch, rk.pos, 1f, 0.06f);
        }

        void UpdateRockets(float dt)
        {
            for (int i = rockets.Count - 1; i >= 0; i--)
            {
                var rk = rockets[i];
                rk.life += dt;
                var tc = rk.target != null && rk.target.Visible ? rk.target.car : null;
                Vector3 prev = rk.pos;
                bool remove = false;
                if (!rk.direct)
                {
                    rk.prog += RocketSpeed * dt;
                    if (tc)
                    {
                        rk.lat = Mathf.MoveTowards(rk.lat, tc.lat, 10f * dt);
                        if (tc.progress - rk.prog < 14f) rk.direct = true;
                    }
                    else if (rk.life > 4f) remove = true;
                    rk.pos = Track.Point(rk.prog, rk.lat) + Vector3.up;
                }
                else if (!tc) remove = true;
                else
                {
                    Vector3 tp = tc.pos + Vector3.up * 0.8f;
                    rk.pos = Vector3.MoveTowards(rk.pos, tp, RocketSpeed * dt);
                    if ((rk.pos - tp).sqrMagnitude < 1.7f * 1.7f)
                    {
                        if (rk.target.local)
                        {
                            bool blocked = tc.Hit(true);
                            RocketBlast(tp, blocked);
                            int id = rk.id;
                            var victim = rk.target;
                            SendFrom(victim.c, w => { w.Write(OpHit); w.Write((byte)0); w.Write(id); w.Write((short)victim.netId); w.Write(blocked); });
                            if (victim.isMe && hud) hud.Flash(blocked ? "Щит спас!" : "В ВАС ПОПАЛИ!", rk.shooter != null ? rk.shooter.name : null, blocked ? RaceItems.Color(RaceItem.Shield) : new Color(1f, 0.3f, 0.2f));
                            if (rk.shooter != null && rk.shooter.isMe && hud && !blocked) hud.Flash("ПОПАДАНИЕ!", victim.name, RaceItems.Color(RaceItem.Rocket));
                            remove = true;
                            rk.model = DestroyModel(rk.model);
                        }
                        else
                        {
                            // its owner decides; wait for the word, then let it go off anyway
                            rk.pos = tp;
                            rk.wait += dt;
                            if (rk.wait > 0.8f) { RocketBlast(tp, false); rk.model = DestroyModel(rk.model); remove = true; }
                        }
                    }
                }
                if (rk.life > 8f) remove = true;
                if (remove)
                {
                    if (rk.model) RocketBlast(rk.pos, false, true);
                    rk.model = DestroyModel(rk.model);
                    rockets.RemoveAt(i);
                    continue;
                }
                if (rk.model)
                {
                    Vector3 dir = rk.pos - prev;
                    rk.model.position = rk.pos;
                    if (dir.sqrMagnitude > 1e-4f) rk.model.rotation = Quaternion.LookRotation(dir);
                    rk.smokeAcc += dt * 40f;
                    while (rk.smokeAcc >= 1f)
                    {
                        rk.smokeAcc -= 1f;
                        RaceFX.Smoke(rk.pos - rk.model.forward * 0.6f, Vector3.zero, 0.55f, 0.35f);
                        RaceFX.Flame(rk.pos - rk.model.forward * 0.4f, -rk.model.forward * 3f, 0.4f, new Color(1f, 0.6f, 0.2f));
                    }
                }
            }
        }

        static Transform DestroyModel(Transform t)
        {
            if (t) Destroy(t.gameObject);
            return null;
        }

        void RocketBlast(Vector3 p, bool blocked, bool fizzle = false)
        {
            if (blocked) { RaceFX.Burst(p, 30, new Color(0.4f, 0.9f, 1f), 9f); return; }
            FX.Ensure().Explosion(p, Vector3.up, false);
            ProcAudio.PlayAt(Sfx.Explosion, p, fizzle ? 0.5f : 0.9f, 0.06f);
            if (rcam && camTaken && Me != null && Me.car)
            {
                float d = Vector3.Distance(p, Me.car.pos);
                rcam.Shake(Mathf.Clamp01(1f - d / 30f) * 0.8f);
            }
        }

        Rocket RocketById(int id)
        {
            foreach (var rk in rockets) if (rk.id == id) return rk;
            return null;
        }

        // ------------------------------------------------------------------ oil

        void DropOil(Racer dropper, int id, Vector3 p)
        {
            float s = Track.Project(p, dropper != null && dropper.car ? dropper.car.s : 0f, out float lat);
            lat = Mathf.Clamp(lat, -RaceTrack.HalfWidth, RaceTrack.HalfWidth);
            var o = new Oil { id = id, dropper = dropper, s = s, lat = lat };
            o.pos = Track.Point(s, lat) + Vector3.up * 0.04f;
            var root = AbilityProps.Root("RaceOil", transform);
            root.position = o.pos;
            Vector3 n = (Vector3.up - Track.Right(s) * Track.BankAt(s)).normalized;
            root.rotation = Quaternion.FromToRotation(Vector3.up, n) * Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
            var black = AbilityProps.Mat(new Color(0.03f, 0.03f, 0.04f), 0f, 0.97f, 0.6f);
            var sheen = AbilityProps.Mat(new Color(0.35f, 0.15f, 0.5f), 0.4f, 0.97f, 0.8f);
            AbilityProps.Part(PrimitiveType.Cylinder, root, Vector3.zero, new Vector3(3.6f, 0.012f, 3.1f), black, null, false);
            AbilityProps.Part(PrimitiveType.Cylinder, root, new Vector3(0.3f, 0.012f, -0.2f), new Vector3(1.6f, 0.01f, 1.2f), sheen, null, false);
            AbilityProps.Part(PrimitiveType.Cylinder, root, new Vector3(-0.9f, 0.004f, 0.8f), new Vector3(1.4f, 0.012f, 1.1f), black, null, false);
            o.model = root;
            oils.Add(o);
            ProcAudio.PlayAt(Sfx.Slip, o.pos, 0.8f, 0.1f);
        }

        void UpdateOil(float dt)
        {
            for (int i = oils.Count - 1; i >= 0; i--)
            {
                var o = oils[i];
                o.t += dt;
                if (o.t > OilLife) { o.model = DestroyModel(o.model); oils.RemoveAt(i); continue; }
                foreach (var r in racers)
                {
                    if (!r.local || !r.joined || !r.car || r.car.Ghost || !r.car.grounded || r.car.Spinning) continue;
                    if (r == o.dropper && o.t < 1.2f) continue;
                    Vector3 d = r.car.pos - o.pos;
                    if (Mathf.Abs(d.y) > 1.2f || d.x * d.x + d.z * d.z > 2.1f * 2.1f) continue;
                    bool blocked = r.car.Hit(false);
                    ProcAudio.PlayAt(Sfx.Slip, o.pos, 1f, 0.1f);
                    if (r.isMe && hud) hud.Flash(blocked ? "Щит спас!" : "МАСЛО!", null, blocked ? RaceItems.Color(RaceItem.Shield) : RaceItems.Color(RaceItem.Oil));
                    int id = o.id;
                    var victim = r;
                    SendFrom(r.c, w => { w.Write(OpHit); w.Write((byte)1); w.Write(id); w.Write((short)victim.netId); w.Write(blocked); });
                    o.model = DestroyModel(o.model);
                    oils.RemoveAt(i);
                    break;
                }
            }
        }

        void RemoveOil(int id)
        {
            for (int i = oils.Count - 1; i >= 0; i--)
                if (oils[i].id == id) { oils[i].model = DestroyModel(oils[i].model); oils.RemoveAt(i); }
        }
    }
}
