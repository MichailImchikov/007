using UnityEngine;

namespace FPS
{
    /// <summary>
    /// AI driver of the race (bots, training dummies, players' cars after their finish): follows the track's racing
    /// line with pure-pursuit steering, brakes for the corners by the precomputed target speeds, overtakes cars in
    /// its way, steers around oil, resets itself when stuck, and uses its buffs with some sense (nitro on
    /// straights, rocket when someone is close ahead, oil when chased, shield when a rocket comes).
    /// Rubber-banding is applied by the race through <see cref="RaceCar.topMul"/>.
    /// </summary>
    public class RaceAI
    {
        public readonly float skill;
        float laneBias, laneT, stuckT, wrongT, holdT, think;

        public RaceAI(float skill)
        {
            this.skill = skill;
            laneBias = Random.Range(-1.5f, 1.5f);
            laneT = Random.Range(1f, 4f);
        }

        public void OnNewItem() => holdT = 0f;

        public CarInput Drive(CarRace race, CarRace.Racer me, float dt, bool cruise, out bool wantReset)
        {
            var car = me.car;
            var t = car.track;
            wantReset = false;
            var inp = new CarInput();
            float v = Mathf.Max(0f, car.FwdSpeed);

            laneT -= dt;
            if (laneT <= 0f) { laneT = Random.Range(2f, 5f); laneBias = Random.Range(-1.6f, 1.6f); }

            float look = 6f + v * 0.38f;
            float sT = car.s + look;
            float targetLat = t.LineLat(sT) + laneBias;

            // overtake slower cars right ahead, steer around oil
            foreach (var o in race.racers)
            {
                if (o == me || !o.car || !o.Visible) continue;
                float d = t.Delta(o.car.s, car.s);
                if (d > 0f && d < 15f && Mathf.Abs(o.car.lat - targetLat) < 2.6f && o.car.Speed < v + 3f)
                    targetLat = o.car.lat + (targetLat >= o.car.lat ? 3f : -3f);
            }
            foreach (var oil in race.oils)
            {
                float d = t.Delta(oil.s, car.s);
                if (d > 0f && d < 32f && Mathf.Abs(oil.lat - targetLat) < 2.5f)
                    targetLat = oil.lat + (targetLat >= oil.lat ? 3.2f : -3.2f);
            }
            targetLat = Mathf.Clamp(targetLat, -(RaceTrack.HalfWidth - 1.2f), RaceTrack.HalfWidth - 1.2f);

            Vector3 tp = t.Point(sT, targetLat);
            Vector3 to = tp - car.pos;
            to.y = 0f;
            float ang = Vector3.SignedAngle(car.Forward, to, Vector3.up);
            inp.steer = Mathf.Clamp(ang / 22f, -1f, 1f);

            float vt = Mathf.Min(t.AISpeed(car.s), t.AISpeed(car.s + 8f + v * 0.5f)) * skill;
            if (cruise) vt *= 0.55f;
            inp.throttle = v < vt - 1.5f ? 1f : v > vt + 2.5f ? -1f : 0.35f;
            if (Mathf.Abs(ang) > 70f && v > 8f) inp.throttle = 0.3f;

            // stuck against something / facing the wrong way: back onto the track
            float off = Mathf.Abs(Mathf.DeltaAngle(car.yaw, t.TangentYaw(car.s)));
            if (!car.frozen && !car.Spinning && v < 2f) stuckT += dt; else stuckT = Mathf.Max(0f, stuckT - dt * 2f);
            if (!car.frozen && off > 110f) wrongT += dt; else wrongT = 0f;
            if (stuckT > 2.5f || wrongT > 2f) { wantReset = true; stuckT = 0f; wrongT = 0f; }
            return inp;
        }

        /// <summary>Should the AI use what it holds now?</summary>
        public bool WantItem(CarRace race, CarRace.Racer me, float dt)
        {
            holdT += dt;
            think -= dt;
            if (think > 0f) return false;
            think = 0.25f;
            var car = me.car;
            var t = car.track;
            switch (me.item)
            {
                case RaceItem.Nitro:
                    return holdT > 0.8f && t.AISpeed(car.s + 25f) > 33f && t.AISpeed(car.s + 50f) > 30f;
                case RaceItem.Rocket:
                {
                    var ahead = race.RacerAhead(me);
                    return (ahead != null && ahead.car.progress - car.progress < 160f && holdT > 0.8f) || holdT > 7f;
                }
                case RaceItem.Oil:
                {
                    foreach (var o in race.racers)
                    {
                        if (o == me || !o.car || !o.Visible) continue;
                        float d = car.progress - o.car.progress;
                        if (d > 3f && d < 35f) return true;
                    }
                    return holdT > 6f;
                }
                case RaceItem.Shield:
                    return race.RocketComing(me) || holdT > 3.5f;
                case RaceItem.Hop:
                {
                    foreach (var oil in race.oils)
                    {
                        float d = t.Delta(oil.s, car.s);
                        if (d > 3f && d < 12f && Mathf.Abs(oil.lat - car.lat) < 2.5f) return true;
                    }
                    return holdT > 5f;
                }
            }
            return false;
        }
    }
}
