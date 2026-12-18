using System.Collections.Generic;
using UnityEngine;

namespace FPS.Smash
{
    /// <summary>
    /// Crisp 2D Orthographic Dark Fantasy fighting camera: smoothly frames all active fighters (2-6)
    /// with dynamic orthographic zoom, dramatic Darkest Dungeon hit-punch zoom, and directional impact shake.
    /// </summary>
    public class SmashCamera : MonoBehaviour
    {
        public Camera Cam { get; private set; }
        public Vector3 CurrentPos => curPos;

        Vector3 curPos = new Vector3(0f, 3.2f, -15f);
        float curOrthoSize = 6.2f;
        Vector3 shakeOff;
        float shakeMag;
        float shakeFreq = 58f;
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
            cam.orthographic = true;
            cam.orthographicSize = 6.2f;
            cam.nearClipPlane = 0.2f;
            cam.farClipPlane = 120f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.025f, 0.018f, 0.022f);

            var sc = go.GetComponent<SmashCamera>() ?? go.AddComponent<SmashCamera>();
            sc.Cam = cam;
            return sc;
        }

        public void AddShake(float amount, float punch = 0f)
        {
            shakeMag = Mathf.Min(1.25f, Mathf.Max(shakeMag, amount));
            zoomPunch = Mathf.Min(1.35f, Mathf.Max(zoomPunch, punch * 0.55f));
        }

        public void SnapTo(Vector3 pos)
        {
            curPos = new Vector3(pos.x, Mathf.Max(2.2f, pos.y), -15f);
            transform.position = curPos;
            transform.rotation = Quaternion.identity;
            if (Cam) Cam.orthographicSize = curOrthoSize;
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
                maxY = Mathf.Max(maxY, f.pos.y + 2.3f);
                count++;
            }

            if (count == 0)
            {
                minX = -4f; maxX = 4f; minY = 0f; maxY = 4f;
            }

            float midX = (minX + maxX) * 0.5f;
            float midY = (minY + maxY) * 0.5f + 0.55f;
            float spanX = (maxX - minX) + 8.5f;
            float spanY = (maxY - minY) + 4.8f;

            float aspect = Mathf.Max(1.25f, Cam ? Cam.aspect : 1.777f);
            float sizeY = spanY * 0.5f;
            float sizeX = (spanX * 0.5f) / aspect;
            float hw = arena ? arena.HalfWidth : 17.5f;
            float ceilY = arena ? arena.CeilingY : 16.5f;

            float targetSize = Mathf.Clamp(Mathf.Max(sizeX, sizeY), 5.2f, 10.6f) - zoomPunch;
            curOrthoSize = Mathf.Lerp(curOrthoSize, Mathf.Max(4.2f, targetSize), 1f - Mathf.Exp(-7.5f * dt));

            midX = Mathf.Clamp(midX, -hw * 0.60f, hw * 0.60f);
            midY = Mathf.Clamp(midY, 2.35f, Mathf.Max(7.8f, ceilY * 0.62f));

            Vector3 target = new Vector3(midX, midY, -15f);
            float follow = 1f - Mathf.Exp(-8.5f * dt);
            curPos = Vector3.Lerp(curPos, target, follow);

            if (shakeMag > 0.001f)
            {
                float t = Time.unscaledTime * shakeFreq;
                shakeOff = new Vector3(
                    Mathf.Sin(t * 1.13f) * shakeMag,
                    Mathf.Cos(t * 1.47f) * shakeMag * 0.8f,
                    0f);
                shakeMag = Mathf.MoveTowards(shakeMag, 0f, dt * 4.5f);
            }
            else
            {
                shakeOff = Vector3.zero;
            }
            zoomPunch = Mathf.MoveTowards(zoomPunch, 0f, dt * 4.8f);

            transform.position = curPos + shakeOff;
            transform.rotation = Quaternion.identity;
            if (Cam) Cam.orthographicSize = curOrthoSize;
        }
    }
}
