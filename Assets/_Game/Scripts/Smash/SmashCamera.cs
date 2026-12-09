using System.Collections.Generic;
using UnityEngine;

namespace FPS.Smash
{
    /// <summary>
    /// Dynamic 2.5D Smash camera: frames all active fighters (2–6) smoothly with automatic zoom,
    /// subtle vertical look-ahead, and punchy directional impact shake on heavy hits, wall bounces & KOs.
    /// </summary>
    public class SmashCamera : MonoBehaviour
    {
        public Camera Cam { get; private set; }

        Vector3 curPos = new Vector3(0f, 3.6f, -15f);
        Vector3 shakeOff;
        float shakeMag;
        float shakeFreq = 52f;
        float zoomPunch;

        public static SmashCamera Ensure()
        {
            var cam = Camera.main;
            GameObject go;
            if (cam)
            {
                go = cam.gameObject;
            }
            else
            {
                go = new GameObject("SmashMainCamera");
                go.tag = "MainCamera";
                cam = go.AddComponent<Camera>();
                go.AddComponent<AudioListener>();
            }
            cam.fieldOfView = 38f;
            cam.nearClipPlane = 0.2f;
            cam.farClipPlane = 120f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.03f, 0.04f, 0.08f);

            var sc = go.GetComponent<SmashCamera>() ?? go.AddComponent<SmashCamera>();
            sc.Cam = cam;
            return sc;
        }

        public void AddShake(float amount, float punch = 0f)
        {
            shakeMag = Mathf.Min(1.2f, Mathf.Max(shakeMag, amount));
            zoomPunch = Mathf.Min(1.8f, Mathf.Max(zoomPunch, punch));
        }

        public void SnapTo(Vector3 pos)
        {
            curPos = pos;
            transform.position = pos;
            transform.LookAt(new Vector3(pos.x, pos.y - 0.55f, 0f));
        }

        public void UpdateTracking(List<SmashFighter> fighters, SmashArena arena, float dt)
        {
            if (fighters == null || fighters.Count == 0) return;

            float minX = float.MaxValue, maxX = float.MinValue;
            float minY = float.MaxValue, maxY = float.MinValue;
            int count = 0;

            for (int i = 0; i < fighters.Count; i++)
            {
                var f = fighters[i];
                if (f.Eliminated) continue;
                minX = Mathf.Min(minX, f.pos.x);
                maxX = Mathf.Max(maxX, f.pos.x);
                minY = Mathf.Min(minY, f.pos.y);
                maxY = Mathf.Max(maxY, f.pos.y + 1.9f);
                count++;
            }

            if (count == 0)
            {
                minX = -4f; maxX = 4f; minY = 0f; maxY = 4f;
            }

            float midX = (minX + maxX) * 0.5f;
            float midY = (minY + maxY) * 0.5f + 0.45f;
            float spanX = (maxX - minX) + 7.2f;
            float spanY = (maxY - minY) + 4.4f;

            float halfFovRad = Cam.fieldOfView * 0.5f * Mathf.Deg2Rad;
            float aspect = Mathf.Max(1.2f, Cam.aspect);
            float distY = (spanY * 0.5f) / Mathf.Tan(halfFovRad);
            float distX = (spanX * 0.5f) / (Mathf.Tan(halfFovRad) * aspect);
            float hw = arena ? arena.HalfWidth : 17.5f;
            float ceilY = arena ? arena.CeilingY : 16.5f;
            float maxDist = Mathf.Clamp(hw * 1.95f, 24f, 40f);
            float dist = Mathf.Clamp(Mathf.Max(distX, distY), 12.2f, maxDist) - zoomPunch;

            midX = Mathf.Clamp(midX, -hw * 0.64f, hw * 0.64f);
            midY = Mathf.Clamp(midY, 2.4f, Mathf.Max(8.5f, ceilY * 0.65f));

            Vector3 target = new Vector3(midX, midY + 0.55f, -dist);
            float k = 1f - Mathf.Exp(-6.8f * dt);
            curPos = Vector3.Lerp(curPos, target, k);

            zoomPunch = Mathf.MoveTowards(zoomPunch, 0f, dt * 6.5f);
            if (shakeMag > 0.002f)
            {
                float t = Time.unscaledTime * shakeFreq;
                shakeOff = new Vector3(Mathf.Sin(t * 1.1f), Mathf.Cos(t * 1.37f), 0f) * shakeMag;
                shakeMag = Mathf.MoveTowards(shakeMag, 0f, dt * 3.8f);
            }
            else
            {
                shakeOff = Vector3.zero;
            }

            transform.position = curPos + shakeOff;
            transform.LookAt(new Vector3(curPos.x, curPos.y - 0.52f, 0f));
        }
    }
}
