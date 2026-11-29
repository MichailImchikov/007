using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace FPS
{
    /// <summary>
    /// Chase camera of the local racer: trails the car with a little lag in turns (so the slide of a drift shows),
    /// leans into corners, pulls back and widens the FOV with speed and boost, softens jumps and shakes on hits
    /// and curbs. During the countdown it sweeps in from a wide shot of the grid; C (or the right mouse button)
    /// looks back.
    /// </summary>
    public class RaceCamera : MonoBehaviour
    {
        public Camera cam;
        Vector3 camPos;
        float camYaw, roll, fov = 62f, shake, curY;
        bool snapped;

        public static RaceCamera Create(Transform parent)
        {
            var go = new GameObject("RaceCam");
            go.transform.SetParent(parent, false);
            var rc = go.AddComponent<RaceCamera>();
            rc.cam = go.AddComponent<Camera>();
            rc.cam.fieldOfView = 62f;
            rc.cam.nearClipPlane = 0.15f;
            rc.cam.farClipPlane = 3000f;
            var acd = go.AddComponent<UniversalAdditionalCameraData>();
            acd.renderPostProcessing = true;
            acd.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
            go.AddComponent<AudioListener>();
            go.SetActive(false);
            return rc;
        }

        public void Shake(float a) => shake = Mathf.Clamp01(Mathf.Max(shake, a));

        /// <summary>Starts the next frame right behind the car.</summary>
        public void Snap() => snapped = false;

        /// <summary>
        /// Places the camera for this frame. <paramref name="intro"/> 1 → 0 blends from the grid fly-by to the chase
        /// position (countdown), <paramref name="lookBack"/> shows what is behind.
        /// </summary>
        public void Tick(RaceCar car, float dt, float intro, bool lookBack)
        {
            if (!car || dt <= 0f) return;
            Vector3 fwd = car.Forward;
            float sp = car.Speed;
            float sp01 = Mathf.Clamp01(sp / 42f);
            float boost = car.Boosting ? 1f : 0f;

            // heading with lag; in a slide the camera follows the travel direction part way
            float carYaw = car.yaw;
            Vector3 vh = new Vector3(car.vel.x, 0f, car.vel.z);
            if (sp > 6f && car.FwdSpeed > 0f)
            {
                float velYaw = Mathf.Atan2(vh.x, vh.z) * Mathf.Rad2Deg;
                carYaw = Mathf.LerpAngle(carYaw, velYaw, 0.35f);
            }
            if (car.Spinning) carYaw = camYaw; // don't spin with the car
            if (!snapped)
            {
                snapped = true;
                camYaw = carYaw;
                curY = car.pos.y;
                camPos = Vector3.zero;
            }
            camYaw = Mathf.LerpAngle(camYaw, carYaw, 1f - Mathf.Exp(-(car.drifting ? 4f : 6f) * dt));
            float yawUse = camYaw + (lookBack ? 180f : 0f);
            Vector3 cf = Quaternion.Euler(0f, yawUse, 0f) * Vector3.forward;

            // soften jumps: the camera's height follows slower than the car
            curY = Mathf.Lerp(curY, car.pos.y, 1f - Mathf.Exp(-(car.grounded ? 8f : 3.5f) * dt));
            Vector3 basePos = new Vector3(car.pos.x, curY, car.pos.z);
            float dist = 6.3f + sp01 * 1.5f + boost * 0.9f;
            float height = 2.25f + sp01 * 0.35f;
            Vector3 chase = basePos + Vector3.up * height - cf * dist;
            Vector3 look = basePos + Vector3.up * 1.05f + cf * 4f;

            // countdown sweep: from a wide shot at the side of the grid in
            if (intro > 0f)
            {
                float u = Mathf.SmoothStep(0f, 1f, intro);
                Vector3 rt = new Vector3(fwd.z, 0f, -fwd.x);
                Vector3 wide = car.pos + rt * 11f + Vector3.up * 5.5f + fwd * 13f;
                chase = Vector3.Lerp(chase, wide, u);
                look = Vector3.Lerp(look, car.pos + Vector3.up * 0.8f, u);
                camPos = chase;
            }
            else
            {
                if (camPos == Vector3.zero) camPos = chase;
                camPos = Vector3.Lerp(camPos, chase, 1f - Mathf.Exp(-12f * dt));
            }

            float targetRoll = Mathf.Clamp(-car.YawRate * 0.025f, -4f, 4f);
            roll = Mathf.Lerp(roll, car.grounded ? targetRoll : 0f, 1f - Mathf.Exp(-4f * dt));

            // shakes: hits, curbs, boost rumble
            float kick = car.impactKick;
            car.impactKick = 0f;
            if (kick > 0f) Shake(kick);
            if (car.OnCurb && car.grounded && sp > 8f) shake = Mathf.Max(shake, 0.12f);
            float rumble = shake * shake + boost * 0.012f;
            shake = Mathf.MoveTowards(shake, 0f, dt * 1.6f);
            float tt = Time.time * 25f;
            Vector3 jitter = new Vector3(Mathf.PerlinNoise(tt, 0.3f) - 0.5f, Mathf.PerlinNoise(1.7f, tt) - 0.5f, 0f) * rumble * 0.6f;

            Vector3 p = camPos + transform.rotation * jitter;
            Quaternion rot = Quaternion.LookRotation(look - camPos, Vector3.up) * Quaternion.Euler(0f, 0f, roll);
            transform.SetPositionAndRotation(p, rot);

            float targetFov = 60f + 17f * Mathf.Pow(sp01, 1.3f) + boost * 8f;
            fov = Mathf.Lerp(fov, targetFov, 1f - Mathf.Exp(-4f * dt));
            cam.fieldOfView = fov;
        }
    }
}
