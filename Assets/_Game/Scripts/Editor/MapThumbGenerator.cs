using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace FPS.EditorTools
{
    /// <summary>
    /// Renders 16:9 preview thumbnails for every available map into Assets/Resources/MapThumbs/&lt;scene&gt;.png
    /// so MainMenu displays a live picture of the selected map.
    /// </summary>
    public static class MapThumbGenerator
    {
        const string OutDir = "Assets/Resources/MapThumbs";
        const int Width = 640;
        const int Height = 360;

        // Hero viewpoints for maps where a specific angle showcases the architecture best.
        static readonly Dictionary<string, (Vector3 pos, Vector3 lookAt)> HeroViews = new Dictionary<string, (Vector3, Vector3)>
        {
            { "Map_House", (new Vector3(-23f, 11.5f, -24f), new Vector3(1f, 3.8f, 0f)) },
            { "Map_Factory", (new Vector3(-16f, 6.2f, -10f), new Vector3(4f, 1.8f, 2f)) },
            { "Map_Port", (new Vector3(-24f, 12f, -24f), new Vector3(2f, 2f, 2f)) },
            { "Map_Town", (new Vector3(-22f, 11f, -22f), new Vector3(0f, 2.5f, 0f)) },
            { "Map_Warehouse", (new Vector3(-18f, 6.5f, -14f), new Vector3(2f, 1.5f, 2f)) },
            { "Map_Plant", (new Vector3(-18f, 8f, -14f), new Vector3(2f, 2f, 2f)) },
            { "Map_Disco", (new Vector3(-18f, 10f, -18f), new Vector3(0f, 2f, 0f)) },
            { "ShootingRange", (new Vector3(0f, 5.5f, -16f), new Vector3(0f, 1.8f, 12f)) },
        };

        [MenuItem("Tools/FPS/Generate Map Thumbnails", priority = 25)]
        public static void GenerateAll()
        {
            Directory.CreateDirectory(OutDir);
            string prevScene = EditorSceneManager.GetActiveScene().path;
            var visited = new HashSet<string>();
            int count = 0;

            foreach (var entry in MainMenu.Maps)
            {
                string sceneName = entry.scene;
                if (string.IsNullOrEmpty(sceneName) || !visited.Add(sceneName)) continue;
                // Never open Map_Flooded when Flooded_Grounds pack is missing
                if (sceneName == "Map_Flooded" && !AssetDatabase.IsValidFolder("Assets/Flooded_Grounds")) continue;

                string scenePath = "Assets/Scenes/" + sceneName + ".unity";
                if (!File.Exists(scenePath)) continue;

                EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
                RenderSceneThumbnail(sceneName);
                count++;
            }

            AssetDatabase.Refresh();
            foreach (var sceneName in visited)
            {
                string path = OutDir + "/" + sceneName + ".png";
                var imp = AssetImporter.GetAtPath(path) as TextureImporter;
                if (!imp) continue;
                imp.textureType = TextureImporterType.Default;
                imp.mipmapEnabled = false;
                imp.wrapMode = TextureWrapMode.Clamp;
                imp.filterMode = FilterMode.Bilinear;
                imp.maxTextureSize = 1024;
                imp.sRGBTexture = true;
                imp.SaveAndReimport();
            }

            if (!string.IsNullOrEmpty(prevScene) && File.Exists(prevScene))
                EditorSceneManager.OpenScene(prevScene, OpenSceneMode.Single);
            else if (File.Exists("Assets/Scenes/MainMenu.unity"))
                EditorSceneManager.OpenScene("Assets/Scenes/MainMenu.unity", OpenSceneMode.Single);

            Debug.Log($"[FPS] Generated {count} map thumbnails in {OutDir}");
        }

        static void RenderSceneThumbnail(string sceneName)
        {
            var camGO = new GameObject("ThumbCamera");
            var cam = camGO.AddComponent<Camera>();
            cam.fieldOfView = 56f;
            cam.nearClipPlane = 0.2f;
            cam.farClipPlane = 400f;
            var urp = cam.GetUniversalAdditionalCameraData();
            if (urp != null) urp.renderPostProcessing = true;

            if (HeroViews.TryGetValue(sceneName, out var hero))
            {
                cam.transform.position = hero.pos;
                cam.transform.LookAt(hero.lookAt);
            }
            else
            {
                ComputeAutoView(out Vector3 pos, out Vector3 lookAt);
                cam.transform.position = pos;
                cam.transform.LookAt(lookAt);
            }

            var rt = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32);
            rt.antiAliasing = 4;
            cam.targetTexture = rt;
            cam.Render();

            var prevRT = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(Width, Height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
            tex.Apply();
            RenderTexture.active = prevRT;

            cam.targetTexture = null;
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(camGO);

            File.WriteAllBytes(OutDir + "/" + sceneName + ".png", tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
        }

        static void ComputeAutoView(out Vector3 pos, out Vector3 lookAt)
        {
            var spawns = Object.FindObjectsByType<SpawnPoint>();
            if (spawns.Length == 0)
            {
                pos = new Vector3(-20f, 10f, -20f);
                lookAt = new Vector3(0f, 2f, 0f);
                return;
            }

            Vector3 center = Vector3.zero;
            float minY = float.MaxValue;
            foreach (var s in spawns)
            {
                center += s.transform.position;
                if (s.transform.position.y < minY) minY = s.transform.position.y;
            }
            center /= spawns.Length;

            // Pick a spawn near the perimeter that has a clean line of sight toward the center
            SpawnPoint best = spawns[0];
            float bestScore = -1f;
            foreach (var s in spawns)
            {
                Vector3 sp = s.transform.position;
                float dist = Vector3.Distance(sp, center);
                Vector3 eye = sp + Vector3.up * 5.5f;
                Vector3 dir = (center + Vector3.up * 2f - eye).normalized;
                bool clear = !Physics.Raycast(eye, dir, Mathf.Min(dist * 0.45f, 14f));
                float score = dist * (clear ? 1.5f : 0.4f);
                if (score > bestScore) { bestScore = score; best = s; }
            }

            Vector3 bp = best.transform.position;
            Vector3 toCenter = (center - bp);
            toCenter.y = 0f;
            float len = Mathf.Max(1f, toCenter.magnitude);
            // Pull slightly inward and elevated so we aren't clipped inside a ceiling or perimeter wall
            pos = bp + (toCenter / len) * 2.5f + Vector3.up * 4.2f;
            // If there's a low ceiling above this spawn (indoor map like Depot), keep camera under the ceiling
            if (Physics.Raycast(bp + Vector3.up * 1.2f, Vector3.up, out RaycastHit ceil, 6f))
                pos.y = Mathf.Min(pos.y, ceil.point.y - 0.65f);
            lookAt = center + Vector3.up * 1.8f;
        }
    }
}
