using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace FPS
{
    /// <summary>
    /// Tactical raycasted vision cone & fog-of-war for TopDownMode ("Вид сверху"):
    /// dynamically clips a glowing LiDAR vision cone against walls/cover, casts dark tactical
    /// fog-of-war outside the cone and behind walls, hides enemy combatants outside sightlines,
    /// highlights spotted enemies with pulsing target-lock brackets, and flashes acoustic ripples
    /// when hidden enemies fire weapons.
    /// </summary>
    public partial class TopDownMode
    {
        const float VisionHalfAngle = 47f;   // 94 deg total forward vision cone
        const float VisionRange = 22f;       // meters
        const float CloseSenseRadius = 2.3f; // 360 deg close proximity awareness
        const float FogOuterRadius = 38f;
        const int ConeRays = 96;
        const int BackArcSteps = 48;

        // Vision cone & fog meshes
        GameObject coneGo, fogGo;
        Mesh coneMesh, fogMesh;
        Material coneMat, fogMat;
        MeshRenderer coneRenderer, fogRenderer;

        // Preallocated mesh buffers (zero GC per frame)
        readonly float[] rayDist = new float[ConeRays + 1];
        readonly float[] rayHit = new float[ConeRays + 1];
        readonly Vector3[] coneVerts = new Vector3[(ConeRays + 1) * 2];
        readonly Vector2[] coneUvs = new Vector2[(ConeRays + 1) * 2];
        readonly Color[] coneCols = new Color[(ConeRays + 1) * 2];
        int[] coneTris;

        Vector3[] fogVerts;
        Color[] fogCols;
        int[] fogTris;

        // Enemy visibility state
        readonly HashSet<Combatant> hiddenEnemies = new HashSet<Combatant>();
        readonly HashSet<Combatant> prevSpottedEnemies = new HashSet<Combatant>();
        readonly Dictionary<Combatant, List<Renderer>> hiddenRenderers = new Dictionary<Combatant, List<Renderer>>();
        readonly Dictionary<Combatant, float> lastShotPingTime = new Dictionary<Combatant, float>();
        readonly List<Combatant> spottedList = new List<Combatant>();
        readonly List<Combatant> cleanupHiddenKeys = new List<Combatant>();

        // Spotted enemy tactical bracket pools
        readonly List<LineRenderer> targetRingPool = new List<LineRenderer>();
        readonly List<LineRenderer> targetTickPool = new List<LineRenderer>();

        float alertBlend, lastSpotAudioT;
        int spottedCount;
        bool visionActive;

        /// <summary>True when TopDown vision-cone culling is hiding this combatant from the local player.</summary>
        public static bool IsHiddenByVisionCone(Combatant c)
            => Instance && Instance.visionActive && c && Instance.hiddenEnemies.Contains(c);

        void EnsureVisionConeVisuals()
        {
            if (!coneGo)
            {
                coneGo = new GameObject("TopDownVisionCone");
                coneGo.transform.SetParent(transform, false);
                var mf = coneGo.AddComponent<MeshFilter>();
                coneRenderer = coneGo.AddComponent<MeshRenderer>();
                coneMesh = new Mesh { name = "TopDownVisionConeMesh" };
                coneMesh.MarkDynamic();
                mf.sharedMesh = coneMesh;

                var sh = Shader.Find("FPS/VisionCone");
                coneMat = sh
                    ? new Material(sh) { name = "TopDownVisionConeMat" }
                    : FX.MakeParticleMat("VisionConeFallback", Texture2D.whiteTexture, false, new Color(0.15f, 0.85f, 1f, 0.22f), true);
                if (sh) coneMat.SetFloat("_MaxRange", VisionRange);
                coneRenderer.sharedMaterial = coneMat;
                coneRenderer.shadowCastingMode = ShadowCastingMode.Off;
                coneRenderer.receiveShadows = false;

                coneTris = new int[ConeRays * 6];
                for (int i = 0; i < ConeRays; i++)
                {
                    int v = i * 2;
                    int ti = i * 6;
                    coneTris[ti + 0] = v;
                    coneTris[ti + 1] = v + 1;
                    coneTris[ti + 2] = v + 3;
                    coneTris[ti + 3] = v;
                    coneTris[ti + 4] = v + 3;
                    coneTris[ti + 5] = v + 2;
                }
                coneMesh.vertices = coneVerts;
                coneMesh.uv = coneUvs;
                coneMesh.colors = coneCols;
                coneMesh.triangles = coneTris;
                coneGo.SetActive(false);
            }

            if (!fogGo)
            {
                fogGo = new GameObject("TopDownVisionFog");
                fogGo.transform.SetParent(transform, false);
                var mf = fogGo.AddComponent<MeshFilter>();
                fogRenderer = fogGo.AddComponent<MeshRenderer>();
                fogMesh = new Mesh { name = "TopDownVisionFogMesh" };
                fogMesh.MarkDynamic();
                mf.sharedMesh = fogMesh;

                var sh = Shader.Find("FPS/VisionFog");
                fogMat = sh
                    ? new Material(sh) { name = "TopDownVisionFogMat" }
                    : FX.MakeParticleMat("VisionFogFallback", Texture2D.whiteTexture, false, new Color(0.01f, 0.03f, 0.07f, 0.5f), true);
                fogRenderer.sharedMaterial = fogMat;
                fogRenderer.shadowCastingMode = ShadowCastingMode.Off;
                fogRenderer.receiveShadows = false;

                int coneFogVertCount = (ConeRays + 1) * 3;
                int backFogVertCount = (BackArcSteps + 1) * 3;
                fogVerts = new Vector3[coneFogVertCount + backFogVertCount];
                fogCols = new Color[fogVerts.Length];

                int totalQuads = ConeRays * 2 + BackArcSteps * 2;
                fogTris = new int[totalQuads * 6];
                int tIdx = 0;

                // Cone occlusion fog strip (inner -> mid -> outer)
                for (int i = 0; i < ConeRays; i++)
                {
                    int a = i * 3;
                    int b = (i + 1) * 3;
                    AddQuad(fogTris, ref tIdx, a + 0, a + 1, b + 1, b + 0);
                    AddQuad(fogTris, ref tIdx, a + 1, a + 2, b + 2, b + 1);
                }

                // Back-arc shadow skirt (inner -> mid -> outer)
                int backBase = coneFogVertCount;
                for (int i = 0; i < BackArcSteps; i++)
                {
                    int a = backBase + i * 3;
                    int b = backBase + (i + 1) * 3;
                    AddQuad(fogTris, ref tIdx, a + 0, a + 1, b + 1, b + 0);
                    AddQuad(fogTris, ref tIdx, a + 1, a + 2, b + 2, b + 1);
                }

                fogMesh.vertices = fogVerts;
                fogMesh.colors = fogCols;
                fogMesh.triangles = fogTris;
                fogGo.SetActive(false);
            }
        }

        static void AddQuad(int[] tris, ref int idx, int i0, int i1, int i2, int i3)
        {
            tris[idx++] = i0; tris[idx++] = i1; tris[idx++] = i2;
            tris[idx++] = i0; tris[idx++] = i2; tris[idx++] = i3;
        }

        void UpdateVisionCone(Vector3 playerPos, float u)
        {
            bool show = u > 0.25f && localPH && !localPH.IsDead && motor;
            if (!show)
            {
                if (coneGo) coneGo.SetActive(false);
                if (fogGo) fogGo.SetActive(false);
                HideTargetBrackets();
                RestoreAllHiddenEnemies();
                spottedCount = 0;
                return;
            }

            EnsureVisionConeVisuals();
            visionActive = true;

            float alpha = Mathf.InverseLerp(0.25f, 0.82f, u);
            Vector3 rayOrigin = playerPos + Vector3.up * Mathf.Max(0.75f, motor.EyeHeight * 0.62f);
            float meshY = playerPos.y + 0.11f;
            float fogY = playerPos.y + 0.13f;

            // 1. Cast ray fan across the forward vision cone (clipping only to world geometry, not combatants)
            for (int i = 0; i <= ConeRays; i++)
            {
                float t = i / (float)ConeRays;
                float angNorm = t * 2f - 1f;
                float yawRad = (currentCharYaw + angNorm * VisionHalfAngle) * Mathf.Deg2Rad;
                Vector3 dir = new Vector3(Mathf.Sin(yawRad), 0f, Mathf.Cos(yawRad));

                float d = VisionRange;
                float hitW = 0f;
                int n = Physics.RaycastNonAlloc(rayOrigin, dir, hits, VisionRange, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                for (int k = 0; k < n; k++)
                {
                    var col = hits[k].collider;
                    if (!col || col.transform.IsChildOf(motor.transform)) continue;
                    if (col.GetComponentInParent<Combatant>()) continue;
                    if (hits[k].distance < d)
                    {
                        d = hits[k].distance;
                        hitW = 1f;
                    }
                }

                rayDist[i] = d;
                rayHit[i] = hitW;

                int vi = i * 2;
                coneVerts[vi + 0] = new Vector3(playerPos.x + dir.x * 0.2f, meshY, playerPos.z + dir.z * 0.2f);
                coneVerts[vi + 1] = new Vector3(playerPos.x + dir.x * d, meshY, playerPos.z + dir.z * d);
                coneUvs[vi + 0] = new Vector2(angNorm, 0.2f);
                coneUvs[vi + 1] = new Vector2(angNorm, d);
                coneCols[vi + 0] = new Color(hitW, 0f, 0f, 1f);
                coneCols[vi + 1] = new Color(hitW, 1f, 0f, 1f);

                // Occluded shadow behind walls & past max vision range
                int fi = i * 3;
                float dInner = Mathf.Min(FogOuterRadius, d + 0.04f);
                float dMid = Mathf.Min(FogOuterRadius, d + (hitW > 0.5f ? 0.9f : 2.8f));
                fogVerts[fi + 0] = new Vector3(playerPos.x + dir.x * dInner, fogY, playerPos.z + dir.z * dInner);
                fogVerts[fi + 1] = new Vector3(playerPos.x + dir.x * dMid, fogY, playerPos.z + dir.z * dMid);
                fogVerts[fi + 2] = new Vector3(playerPos.x + dir.x * FogOuterRadius, fogY, playerPos.z + dir.z * FogOuterRadius);
                fogCols[fi + 0] = new Color(1f, 1f, 1f, 0f);
                fogCols[fi + 1] = new Color(1f, 1f, 1f, 1f);
                fogCols[fi + 2] = new Color(1f, 1f, 1f, 1f);
            }

            // 2. Build 360-degree back-arc fog-of-war skirt outside the forward cone
            int backBase = (ConeRays + 1) * 3;
            float backSpanDeg = 360f - VisionHalfAngle * 2f;
            float startYawDeg = currentCharYaw + VisionHalfAngle;
            for (int i = 0; i <= BackArcSteps; i++)
            {
                float t = i / (float)BackArcSteps;
                float yawRad = (startYawDeg + t * backSpanDeg) * Mathf.Deg2Rad;
                Vector3 dir = new Vector3(Mathf.Sin(yawRad), 0f, Mathf.Cos(yawRad));

                // Crisp transition right at the cone's left & right flank boundaries (no bright gap)
                float edgeSoft = Mathf.Lerp(0.35f, 1f, Mathf.Clamp01(Mathf.Min(i, BackArcSteps - i) / 0.85f));
                float innerR = CloseSenseRadius * 0.85f;
                float midR = CloseSenseRadius + 0.95f;

                int fi = backBase + i * 3;
                fogVerts[fi + 0] = new Vector3(playerPos.x + dir.x * innerR, fogY, playerPos.z + dir.z * innerR);
                fogVerts[fi + 1] = new Vector3(playerPos.x + dir.x * midR, fogY, playerPos.z + dir.z * midR);
                fogVerts[fi + 2] = new Vector3(playerPos.x + dir.x * FogOuterRadius, fogY, playerPos.z + dir.z * FogOuterRadius);
                fogCols[fi + 0] = new Color(1f, 1f, 1f, 0f);
                fogCols[fi + 1] = new Color(1f, 1f, 1f, edgeSoft);
                fogCols[fi + 2] = new Color(1f, 1f, 1f, edgeSoft);
            }

            coneMesh.vertices = coneVerts;
            coneMesh.uv = coneUvs;
            coneMesh.colors = coneCols;
            coneMesh.RecalculateBounds();
            if (!coneGo.activeSelf) coneGo.SetActive(true);

            fogMesh.vertices = fogVerts;
            fogMesh.colors = fogCols;
            fogMesh.RecalculateBounds();
            if (!fogGo.activeSelf) fogGo.SetActive(true);

            // 3. Evaluate enemy cone visibility, cull hidden enemies, and draw tactical brackets on spotted enemies
            UpdateEnemyConeCulling(playerPos, rayOrigin, u, alpha);

            // 4. Update cone & fog shader uniforms
            float targetAlert = spottedCount > 0 ? 1f : 0f;
            alertBlend = Anim.Damp(alertBlend, targetAlert, 8f, Time.deltaTime);
            if (coneMat)
            {
                if (coneMat.HasProperty("_Fade")) coneMat.SetFloat("_Fade", alpha);
                if (coneMat.HasProperty("_Alert")) coneMat.SetFloat("_Alert", alertBlend);
            }
            if (fogMat && fogMat.HasProperty("_Fade"))
                fogMat.SetFloat("_Fade", alpha);
        }

        void UpdateEnemyConeCulling(Vector3 playerPos, Vector3 rayOrigin, float u, float alpha)
        {
            spottedList.Clear();
            bool cullActive = u >= 0.34f;
            Combatant localComb = localPH ? localPH.GetComponent<Combatant>() : null;
            Vector3 fwd = Quaternion.Euler(0f, currentCharYaw, 0f) * Vector3.forward;
            float cosHalf = Mathf.Cos(VisionHalfAngle * Mathf.Deg2Rad);
            float now = Time.time;

            var all = Combatant.All;
            for (int i = 0; i < all.Count; i++)
            {
                var c = all[i];
                if (!c || c == localComb || c.isPlayer) continue;
                bool isEnemy = !localComb || localComb.IsEnemyOf(c);
                if (!isEnemy || !c.alive || !cullActive)
                {
                    if (hiddenEnemies.Contains(c)) RevealEnemy(c);
                    prevSpottedEnemies.Remove(c);
                    continue;
                }

                Vector3 ePos = c.transform.position;
                Vector3 flat = ePos - playerPos;
                flat.y = 0f;
                float dist = flat.magnitude;

                bool inGeometryCone = dist <= CloseSenseRadius;
                if (!inGeometryCone && dist <= VisionRange + 0.45f && dist > 0.001f)
                {
                    float dot = Vector3.Dot(fwd, flat / dist);
                    inGeometryCone = dot >= cosHalf;
                }

                bool hasLos = false;
                if (inGeometryCone)
                {
                    Vector3 targetPt = c.Chest;
                    Vector3 to = targetPt - rayOrigin;
                    float losDist = to.magnitude;
                    hasLos = true;
                    if (losDist > 0.25f)
                    {
                        int n = Physics.RaycastNonAlloc(rayOrigin, to / losDist, hits, losDist - 0.15f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                        for (int k = 0; k < n; k++)
                        {
                            var col = hits[k].collider;
                            if (!col || col.transform.IsChildOf(motor.transform) || col.transform.IsChildOf(c.transform)) continue;
                            if (col.GetComponentInParent<Combatant>()) continue;
                            hasLos = false;
                            break;
                        }
                    }
                }

                if (inGeometryCone && hasLos)
                {
                    if (hiddenEnemies.Contains(c)) RevealEnemy(c);

                    bool newlySpotted = prevSpottedEnemies.Add(c);
                    if (newlySpotted)
                    {
                        Shockwave.Spawn(ePos + Vector3.up * 0.12f, 1.85f, new Color(1f, 0.25f, 0.55f));
                        if (now - lastSpotAudioT > 0.28f)
                        {
                            lastSpotAudioT = now;
                            ProcAudio.Play(Sfx.Hit, 0.2f, 0.72f);
                        }
                    }
                    spottedList.Add(c);
                }
                else
                {
                    prevSpottedEnemies.Remove(c);
                    HideEnemy(c);

                    // Acoustic radar ripple if this concealed enemy fires a weapon
                    if (now - c.lastShotTime < 0.22f)
                    {
                        if (!lastShotPingTime.TryGetValue(c, out float lastPing) || now - lastPing > 0.42f)
                        {
                            lastShotPingTime[c] = now;
                            Shockwave.Spawn(ePos + Vector3.up * 0.14f, 2.75f, new Color(1f, 0.28f, 0.36f));
                        }
                    }
                }
            }

            // Cleanup any destroyed combatants still in dictionaries
            if (hiddenEnemies.Count > 0)
            {
                cleanupHiddenKeys.Clear();
                foreach (var c in hiddenEnemies)
                    if (!c) cleanupHiddenKeys.Add(c);
                for (int i = 0; i < cleanupHiddenKeys.Count; i++)
                {
                    hiddenEnemies.Remove(cleanupHiddenKeys[i]);
                    hiddenRenderers.Remove(cleanupHiddenKeys[i]);
                }
            }

            spottedCount = spottedList.Count;
            DrawTargetBrackets(alpha);
        }

        void HideEnemy(Combatant c)
        {
            bool newlyHidden = hiddenEnemies.Add(c);
            if (!hiddenRenderers.TryGetValue(c, out var list))
            {
                list = new List<Renderer>(16);
                hiddenRenderers[c] = list;
            }

            // Hide all active renderers on the enemy (SkinnedBody, HumanoidRig, held weapon, cosmetics)
            var rs = c.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < rs.Length; i++)
            {
                var r = rs[i];
                if (!r || !r.enabled || r is ParticleSystemRenderer) continue;
                r.enabled = false;
                if (!list.Contains(r)) list.Add(r);
            }

            if (newlyHidden && c.abilities) c.abilities.RefreshVisibility();
        }

        void RevealEnemy(Combatant c)
        {
            hiddenEnemies.Remove(c);
            if (hiddenRenderers.TryGetValue(c, out var list))
            {
                for (int i = 0; i < list.Count; i++)
                    if (list[i]) list[i].enabled = true;
                list.Clear();
                hiddenRenderers.Remove(c);
            }
            if (c && c.abilities) c.abilities.RefreshVisibility();
        }

        void RestoreAllHiddenEnemies()
        {
            visionActive = false;
            if (hiddenRenderers.Count > 0)
            {
                cleanupHiddenKeys.Clear();
                foreach (var kv in hiddenRenderers) cleanupHiddenKeys.Add(kv.Key);
                for (int i = 0; i < cleanupHiddenKeys.Count; i++)
                {
                    var c = cleanupHiddenKeys[i];
                    if (hiddenRenderers.TryGetValue(c, out var list))
                    {
                        for (int r = 0; r < list.Count; r++)
                            if (list[r]) list[r].enabled = true;
                    }
                    if (c && c.abilities)
                    {
                        hiddenEnemies.Remove(c);
                        c.abilities.RefreshVisibility();
                    }
                }
                hiddenRenderers.Clear();
            }
            hiddenEnemies.Clear();
            prevSpottedEnemies.Clear();
            lastShotPingTime.Clear();
        }

        void DrawTargetBrackets(float alpha)
        {
            Color crimson = new Color(1f, 0.24f, 0.52f, 0.92f * alpha);
            Color gold = new Color(1f, 0.86f, 0.35f, 0.95f * alpha);
            float pulse = 0.60f + Mathf.Sin(Time.time * 8f) * 0.055f;
            float spin = Time.time * 2.2f;

            for (int i = 0; i < spottedList.Count; i++)
            {
                var c = spottedList[i];
                if (!c) continue;
                Vector3 p = c.transform.position;
                float y = p.y + 0.09f;

                var ring = GetTargetRing(i);
                ring.enabled = true;
                const int Segs = 24;
                for (int s = 0; s <= Segs; s++)
                {
                    float a = s / (float)Segs * Mathf.PI * 2f;
                    ring.SetPosition(s, new Vector3(p.x + Mathf.Cos(a) * pulse, y, p.z + Mathf.Sin(a) * pulse));
                }
                ring.startColor = ring.endColor = crimson;

                for (int t = 0; t < 4; t++)
                {
                    var tick = GetTargetTick(i * 4 + t);
                    tick.enabled = true;
                    float a = spin + t * Mathf.PI * 0.5f;
                    float cx = Mathf.Cos(a), cz = Mathf.Sin(a);
                    tick.SetPosition(0, new Vector3(p.x + cx * (pulse * 0.72f), y + 0.01f, p.z + cz * (pulse * 0.72f)));
                    tick.SetPosition(1, new Vector3(p.x + cx * (pulse * 1.48f), y + 0.01f, p.z + cz * (pulse * 1.48f)));
                    tick.startColor = gold;
                    tick.endColor = crimson;
                }
            }

            for (int i = spottedList.Count; i < targetRingPool.Count; i++)
                if (targetRingPool[i]) targetRingPool[i].enabled = false;
            for (int i = spottedList.Count * 4; i < targetTickPool.Count; i++)
                if (targetTickPool[i]) targetTickPool[i].enabled = false;
        }

        LineRenderer GetTargetRing(int idx)
        {
            while (targetRingPool.Count <= idx)
            {
                var go = new GameObject("TopDownTargetRing_" + targetRingPool.Count);
                go.transform.SetParent(transform, false);
                var lr = go.AddComponent<LineRenderer>();
                lr.sharedMaterial = lineMat;
                lr.useWorldSpace = true;
                lr.positionCount = 25;
                lr.startWidth = lr.endWidth = 0.055f;
                lr.shadowCastingMode = ShadowCastingMode.Off;
                lr.receiveShadows = false;
                targetRingPool.Add(lr);
            }
            return targetRingPool[idx];
        }

        LineRenderer GetTargetTick(int idx)
        {
            while (targetTickPool.Count <= idx)
            {
                var go = new GameObject("TopDownTargetTick_" + targetTickPool.Count);
                go.transform.SetParent(transform, false);
                var lr = go.AddComponent<LineRenderer>();
                lr.sharedMaterial = lineMat;
                lr.useWorldSpace = true;
                lr.positionCount = 2;
                lr.startWidth = 0.048f;
                lr.endWidth = 0.022f;
                lr.shadowCastingMode = ShadowCastingMode.Off;
                lr.receiveShadows = false;
                targetTickPool.Add(lr);
            }
            return targetTickPool[idx];
        }

        void HideTargetBrackets()
        {
            for (int i = 0; i < targetRingPool.Count; i++)
                if (targetRingPool[i]) targetRingPool[i].enabled = false;
            for (int i = 0; i < targetTickPool.Count; i++)
                if (targetTickPool[i]) targetTickPool[i].enabled = false;
        }

        void CleanupVisionCone()
        {
            RestoreAllHiddenEnemies();
            HideTargetBrackets();
            if (coneGo) Destroy(coneGo);
            if (fogGo) Destroy(fogGo);
            if (coneMesh) Destroy(coneMesh);
            if (fogMesh) Destroy(fogMesh);
            if (coneMat) Destroy(coneMat);
            if (fogMat) Destroy(fogMat);
            coneGo = fogGo = null;
            coneMesh = fogMesh = null;
            coneMat = fogMat = null;
            spottedCount = 0;
            alertBlend = 0f;
        }
    }
}
