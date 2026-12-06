using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace FPS
{
    /// <summary>
    /// Global ability "Вид сверху": smoothly pulls the camera away from the player's head along a cubic Bezier arc
    /// up to an overhead 2D top-down view for all players. The mouse aims a 2D reticle and rotates the soldier 360°,
    /// while WASD moves screen-relatively.
    /// </summary>
    [DefaultExecutionOrder(270)]
    public partial class TopDownMode : MonoBehaviour
    {
        public static TopDownMode Instance { get; private set; }

        enum Phase { Off, Entering, Hold, Exiting }

        const float EnterDuration = 1.15f;
        const float ExitDuration = 0.95f;
        const float MaxCamHeight = 13.5f;
        const float MinCamHeight = 4.2f;

        public static bool Active => Instance && Instance.phase != Phase.Off;
        public static bool Controlling => Instance && Instance.phase != Phase.Off && Instance.blend > 0.001f;
        public static bool ShowBody => Instance && Instance.phase != Phase.Off && Instance.blend > 0.12f;
        public static float Fraction => Active ? Mathf.Clamp01(Instance.left / Mathf.Max(0.01f, Instance.total)) : 0f;

        Phase phase = Phase.Off;
        float enterT, exitT, left, total = 1f, blend;
        float fixedCamYaw, startPitch, currentCharYaw, camHeight = MaxCamHeight;
        Vector3 fixedFwd = Vector3.forward, fixedRight = Vector3.right;
        Vector2 reticleScreen;
        Vector3 aimWorldPoint, reticleWorldPos, dampedLookAhead;

        PlayerHealth localPH;
        PlayerMotor motor;
        PlayerCamera pcam;
        PlayerBody playerBody;
        HumanoidRig rig;
        Transform savedCamParent;
        bool shadowStateOverridden;

        // UI & World Visuals
        Canvas uiCanvas;
        CanvasGroup uiGroup;
        RectTransform reticleRt;
        Image reticleImg, bannerFill;
        Text bannerTimer;
        LineRenderer laserLine, feetRing, aimArc;
        Transform impactDot;
        bool aimLockEnemy;
        static Material lineMat;
        static Sprite reticleSprite;
        readonly RaycastHit[] hits = new RaycastHit[16];

        struct HiddenCeilState
        {
            public bool wasEnabled;
            public ShadowCastingMode origShadow;
        }

        readonly Dictionary<Renderer, HiddenCeilState> hiddenCeilings = new Dictionary<Renderer, HiddenCeilState>();
        readonly HashSet<Renderer> wantedHiddenCeilings = new HashSet<Renderer>();
        readonly List<Renderer> ceilingRestoreBuf = new List<Renderer>();
        readonly List<Renderer> tempCeilRenderers = new List<Renderer>();
        static readonly Collider[] ceilingCols = new Collider[256];
        static readonly Vector3[] losOffsets =
        {
            Vector3.zero,
            new Vector3(1.35f, 0f, 0f),
            new Vector3(-1.35f, 0f, 0f),
            new Vector3(0f, 0f, 1.35f),
            new Vector3(0f, 0f, -1.35f),
        };

        static TopDownMode Ensure()
        {
            if (Instance) return Instance;
            return new GameObject("TopDownMode").AddComponent<TopDownMode>();
        }

        void Awake()
        {
            Instance = this;
        }

        void OnDestroy()
        {
            RestoreAllHiddenCeilings();
            CleanupVisuals();
            if (Instance == this) Instance = null;
        }

        public static bool TryBegin(Combatant who, float duration)
        {
            if (!who || !who.alive || Active || SkyArena.Active || CarRace.Active || TimeRewind.Playing) return false;
            Begin(who, duration);
            return true;
        }

        public static void BeginRemote(Combatant who, float duration) => Begin(who, duration);

        public static void Begin(Combatant who, float duration)
        {
            if (SkyArena.Active || CarRace.Active) return;
            Ensure().StartMode(who, duration);
        }

        public static void Stop()
        {
            if (!Instance || Instance.phase == Phase.Off) return;
            if (Instance.phase == Phase.Exiting) return;
            Instance.BeginExit();
        }

        public static void StopImmediate()
        {
            if (Instance) Instance.FinishImmediately();
        }

        public static Vector3 GetWishDirection(Vector2 input)
        {
            if (!Instance) return Vector3.zero;
            Vector3 w = Instance.fixedRight * input.x + Instance.fixedFwd * input.y;
            if (w.sqrMagnitude > 1f) w.Normalize();
            return w;
        }

        public static bool GetAimRay(Combatant shooter, out Vector3 origin, out Vector3 dir)
        {
            origin = Vector3.zero;
            dir = Vector3.forward;
            if (!Controlling || !shooter || !shooter.isPlayer || !Instance || !Instance.motor) return false;

            Vector3 fwd = Quaternion.Euler(0f, Instance.currentCharYaw, 0f) * Vector3.forward;
            Vector3 center = Instance.motor.transform.position + Vector3.up * Mathf.Max(0.55f, Instance.motor.EyeHeight - 0.32f);
            origin = center + fwd * 0.45f;
            if (Physics.Raycast(center, fwd, out RaycastHit wall, 0.5f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                && !wall.collider.transform.IsChildOf(Instance.motor.transform))
            {
                origin = wall.point - fwd * 0.05f;
            }

            dir = fwd;
            // Subtle vertical auto-aim within a tight horizontal cone so shots hit targets on stairs/crouched
            Combatant best = null;
            float bestScore = 0.992f; // ~7.2 deg cone
            float bestDist = 45f;
            foreach (var c in Combatant.All)
            {
                if (!c || !c.alive || c == shooter || !shooter.IsEnemyOf(c)) continue;
                Vector3 tp = PinheadMode.Active ? c.Head : c.Chest;
                Vector3 delta = tp - origin;
                float d = delta.magnitude;
                if (d < 0.4f || d > bestDist || Mathf.Abs(delta.y) > 10f) continue;
                Vector3 flat = new Vector3(delta.x, 0f, delta.z);
                if (flat.sqrMagnitude < 0.01f) continue;
                float dot = Vector3.Dot(fwd, flat.normalized);
                if (dot > bestScore)
                {
                    if (Physics.Linecast(origin, tp, out RaycastHit los, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                        && !los.collider.transform.IsChildOf(c.transform) && !los.collider.transform.IsChildOf(Instance.motor.transform))
                        continue;
                    bestScore = dot;
                    bestDist = d;
                    best = c;
                }
            }
            if (best)
            {
                Vector3 tp = PinheadMode.Active ? best.Head : best.Chest;
                dir = (tp - origin).normalized;
            }
            return true;
        }

        void StartMode(Combatant who, float duration)
        {
            total = left = Mathf.Max(2f, duration);
            phase = Phase.Entering;
            enterT = 0f;
            exitT = 0f;
            blend = 0f;
            camHeight = MaxCamHeight;

            BindLocalPlayer();
            dampedLookAhead = Vector3.zero;
            if (pcam)
            {
                fixedCamYaw = pcam.Yaw;
                startPitch = pcam.Pitch;
                currentCharYaw = fixedCamYaw;
                fixedFwd = Quaternion.Euler(0f, fixedCamYaw, 0f) * Vector3.forward;
                fixedRight = Quaternion.Euler(0f, fixedCamYaw, 0f) * Vector3.right;
                reticleScreen = new Vector2(Screen.width * 0.5f, Screen.height * 0.68f);
                aimWorldPoint = motor.transform.position + fixedFwd * 6f;
                reticleWorldPos = aimWorldPoint + Vector3.up * 1.25f;
                if (pcam.cam && pcam.cam.transform.parent != null)
                {
                    savedCamParent = pcam.cam.transform.parent;
                    pcam.cam.transform.SetParent(null, true);
                }
            }

            EnsureVisuals();
            if (PlayerHealth.Local)
            {
                ProcAudio.Play(Sfx.Warp, 0.55f, 0.05f);
                var au = PlayerHealth.Local.GetComponent<AbilityUser>();
                if (au)
                {
                    var info = AbilityDB.Get(AbilityType.TopDown);
                    string whoName = who && !string.IsNullOrEmpty(who.displayName) ? who.displayName : "Кто-то";
                    au.Notify("ВИД СВЕРХУ (2D)!", $"{whoName} переключил камеру ВСЕМ! Мышь — поворот и прицел", info.color);
                }
            }
        }

        void BindLocalPlayer()
        {
            localPH = PlayerHealth.Local;
            if (!localPH) { motor = null; pcam = null; playerBody = null; rig = null; return; }
            motor = localPH.motor;
            pcam = localPH.playerCam;
            playerBody = localPH.GetComponent<PlayerBody>();
            rig = localPH.GetComponentInChildren<HumanoidRig>();
        }

        void BeginExit()
        {
            if (phase == Phase.Off || phase == Phase.Exiting) return;
            phase = Phase.Exiting;
            exitT = 0f;
            if (PlayerHealth.Local) ProcAudio.Play(Sfx.Warp, 0.45f, -0.05f);
        }

        void FinishImmediately()
        {
            phase = Phase.Off;
            blend = 0f;
            RestoreCameraAndBody();
            RestoreAllHiddenCeilings();
            RestoreAllHiddenEnemies();
            HideTargetBrackets();
            if (coneGo) coneGo.SetActive(false);
            if (fogGo) fogGo.SetActive(false);
            if (uiGroup) uiGroup.alpha = 0f;
            if (laserLine) laserLine.enabled = false;
            if (feetRing) feetRing.enabled = false;
            if (aimArc) aimArc.enabled = false;
            if (impactDot) impactDot.gameObject.SetActive(false);
        }

        void RestoreCameraAndBody()
        {
            if (shadowStateOverridden && rig)
            {
                rig.SetShadowsOnly(true);
                if (rig.weaponSocket)
                    foreach (var r in rig.weaponSocket.GetComponentsInChildren<Renderer>(true))
                        r.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
                shadowStateOverridden = false;
            }
            if (pcam && pcam.cam)
            {
                if (savedCamParent) pcam.cam.transform.SetParent(savedCamParent, false);
                savedCamParent = null;
                pcam.cam.transform.localPosition = pcam.EyeOffset;
                pcam.cam.transform.localRotation = Quaternion.identity;
                pcam.cam.fieldOfView = GameSettings.Fov;
            }
        }

        void Update()
        {
            if (phase == Phase.Off) return;
            if (SkyArena.Active || CarRace.Active || TimeRewind.Playing)
            {
                FinishImmediately();
                return;
            }

            if (!localPH && PlayerHealth.Local) BindLocalPlayer();

            float dt = Time.deltaTime;
            switch (phase)
            {
                case Phase.Entering:
                    enterT += dt / EnterDuration;
                    blend = SmoothCubic(Mathf.Clamp01(enterT));
                    if (enterT >= 1f) { phase = Phase.Hold; blend = 1f; }
                    break;
                case Phase.Hold:
                    blend = 1f;
                    left -= dt;
                    if (left <= 0f) BeginExit();
                    break;
                case Phase.Exiting:
                    exitT += dt / ExitDuration;
                    blend = 1f - SmoothCubic(Mathf.Clamp01(exitT));
                    if (exitT >= 1f) { FinishImmediately(); return; }
                    break;
            }

            UpdateLocalBodyVisibility();
            UpdateMouseAim(dt);
            UpdateUI();
        }

        void LateUpdate()
        {
            if (phase == Phase.Off || !pcam || !pcam.cam || !motor) return;

            var cam = pcam.cam;
            Vector3 playerPos = motor.transform.position;
            Vector3 headPos = playerPos + Vector3.up * Mathf.Max(0.4f, motor.EyeHeight);

            // Ceiling check: indoors we keep a comfortable overhead height and hide the ceiling/roof above the player
            float targetH = MaxCamHeight;
            int n = Physics.SphereCastNonAlloc(playerPos + Vector3.up * 1.8f, 0.35f, Vector3.up, hits, MaxCamHeight, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float bestCeil = MaxCamHeight;
            for (int i = 0; i < n; i++)
            {
                if (!hits[i].collider || hits[i].collider.transform.IsChildOf(motor.transform)) continue;
                if (hits[i].distance < bestCeil) bestCeil = hits[i].distance;
            }
            bool indoors = bestCeil < MaxCamHeight;
            if (indoors) targetH = Mathf.Clamp(10.5f, MinCamHeight, MaxCamHeight);
            camHeight = Anim.Damp(camHeight, targetH, 7f, Time.deltaTime);

            float u = blend;
            float basisYaw = phase == Phase.Exiting ? Mathf.LerpAngle(fixedCamYaw, currentCharYaw, 1f - u) : fixedCamYaw;
            Quaternion yawBasis = Quaternion.Euler(0f, basisYaw, 0f);

            float nx = Screen.width > 0 ? (reticleScreen.x / Screen.width - 0.5f) * 2f : 0f;
            float ny = Screen.height > 0 ? (reticleScreen.y / Screen.height - 0.5f) * 2f : 0f;
            Vector3 targetLookAhead = (fixedRight * nx + fixedFwd * ny) * 2.0f * u;
            dampedLookAhead = Anim.Damp(dampedLookAhead, targetLookAhead, 8f, Time.deltaTime);

            Vector3 p0 = headPos;
            Vector3 p1 = headPos + yawBasis * new Vector3(0f, 1.9f, -3.4f);
            Vector3 p2 = headPos + yawBasis * new Vector3(0f, camHeight * 0.88f, -2.1f);
            Vector3 p3 = playerPos + dampedLookAhead + Vector3.up * camHeight + yawBasis * new Vector3(0f, 0f, -0.55f);

            Vector3 camPos = Bezier3(p0, p1, p2, p3, u);
            float fromPitch = phase == Phase.Exiting ? 0f : startPitch;
            Quaternion rot0 = Quaternion.Euler(fromPitch, basisYaw, 0f);
            Quaternion rot1 = Quaternion.Euler(88f, fixedCamYaw, 0f);
            Quaternion camRot = Quaternion.Slerp(rot0, rot1, u);

            cam.transform.SetPositionAndRotation(camPos, camRot);

            UpdateCeilingCutout(camPos, playerPos, headPos, u, indoors);

            float arcSwell = Mathf.Sin(u * Mathf.PI) * 10f;
            float topFov = Mathf.Lerp(68f, 54f, Mathf.InverseLerp(4.5f, 12f, camHeight));
            cam.fieldOfView = Mathf.Lerp(GameSettings.Fov, topFov, u) + arcSwell;

            UpdateWorldLines(playerPos, u);
            UpdateVisionCone(playerPos, u);
        }

        void UpdateCeilingCutout(Vector3 camPos, Vector3 playerPos, Vector3 headPos, float u, bool indoors)
        {
            if (u < 0.25f)
            {
                if (hiddenCeilings.Count > 0) RestoreAllHiddenCeilings();
                return;
            }

            wantedHiddenCeilings.Clear();
            float cutMinY = playerPos.y + 2.05f;

            // 1. Direct line-of-sight rays from camera to player head + 4 points around the player:
            //    anything blocking the view above head height (ceilings, sloped roofs, eaves) is hidden.
            bool blockedByCeiling = indoors;
            for (int k = 0; k < losOffsets.Length; k++)
            {
                Vector3 target = headPos + losOffsets[k];
                Vector3 toTarget = target - camPos;
                float dist = toTarget.magnitude;
                if (dist < 0.2f) continue;
                int count = Physics.RaycastNonAlloc(camPos, toTarget / dist, hits, dist, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < count; i++)
                {
                    var h = hits[i];
                    if (!h.collider || h.point.y < cutMinY) continue;
                    if (ShouldSkipCeilingCollider(h.collider)) continue;
                    blockedByCeiling = true;
                    CollectColliderRenderers(h.collider, float.NegativeInfinity);
                }
            }

            // 2. When inside a building / under a roof, also hide all purely overhead ceilings, roofs,
            //    and upper-floor slabs in a radius around the player while keeping current-floor walls visible.
            if (blockedByCeiling && camPos.y > cutMinY + 0.2f)
            {
                float boxTopY = camPos.y + 1.5f;
                float boxCenterY = (cutMinY + boxTopY) * 0.5f;
                float boxHalfY = Mathf.Max(0.25f, (boxTopY - cutMinY) * 0.5f);
                Vector3 boxCenter = new Vector3(playerPos.x + dampedLookAhead.x * 0.5f, boxCenterY, playerPos.z + dampedLookAhead.z * 0.5f);
                Vector3 boxHalf = new Vector3(5.8f, boxHalfY, 5.8f);
                int colCount = Physics.OverlapBoxNonAlloc(boxCenter, boxHalf, ceilingCols, Quaternion.identity, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < colCount; i++)
                {
                    var col = ceilingCols[i];
                    if (!col || ShouldSkipCeilingCollider(col)) continue;
                    CollectColliderRenderers(col, playerPos.y + 2.0f);
                }
            }

            // Restore renderers no longer blocking the view
            ceilingRestoreBuf.Clear();
            foreach (var kv in hiddenCeilings)
            {
                if (!kv.Key || !wantedHiddenCeilings.Contains(kv.Key))
                    ceilingRestoreBuf.Add(kv.Key);
            }
            for (int i = 0; i < ceilingRestoreBuf.Count; i++)
            {
                var r = ceilingRestoreBuf[i];
                if (r && hiddenCeilings.TryGetValue(r, out var st))
                {
                    r.enabled = st.wasEnabled;
                    r.shadowCastingMode = st.origShadow;
                }
                hiddenCeilings.Remove(r);
            }

            // Hide newly blocking ceiling/roof renderers
            foreach (var r in wantedHiddenCeilings)
            {
                if (!r || hiddenCeilings.ContainsKey(r)) continue;
                var st = new HiddenCeilState { wasEnabled = r.enabled, origShadow = r.shadowCastingMode };
                hiddenCeilings[r] = st;
                if (st.origShadow == ShadowCastingMode.Off)
                    r.enabled = false;
                else
                    r.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
            }
        }

        bool ShouldSkipCeilingCollider(Collider col)
        {
            Transform tr = col.transform;
            if (motor && tr.IsChildOf(motor.transform)) return true;
            if (tr.IsChildOf(transform)) return true;
            if (FX.Instance && tr.IsChildOf(FX.Instance.transform)) return true;
            Transform cur = tr;
            while (cur)
            {
                if (cur.TryGetComponent<Combatant>(out _)) return true;
                cur = cur.parent;
            }
            return false;
        }

        void CollectColliderRenderers(Collider col, float minBoundsY)
        {
            tempCeilRenderers.Clear();
            col.GetComponentsInChildren(false, tempCeilRenderers);
            if (tempCeilRenderers.Count == 0)
            {
                var parentR = col.GetComponentInParent<Renderer>();
                if (parentR && parentR.enabled && !(parentR is ParticleSystemRenderer) && !(parentR is LineRenderer))
                {
                    if (parentR.bounds.min.y >= minBoundsY)
                        wantedHiddenCeilings.Add(parentR);
                }
                return;
            }
            for (int i = 0; i < tempCeilRenderers.Count; i++)
            {
                var r = tempCeilRenderers[i];
                if (!r || !r.enabled || r is ParticleSystemRenderer || r is LineRenderer) continue;
                if (r.bounds.min.y >= minBoundsY)
                    wantedHiddenCeilings.Add(r);
            }
        }

        void RestoreAllHiddenCeilings()
        {
            foreach (var kv in hiddenCeilings)
            {
                if (!kv.Key) continue;
                kv.Key.enabled = kv.Value.wasEnabled;
                kv.Key.shadowCastingMode = kv.Value.origShadow;
            }
            hiddenCeilings.Clear();
            wantedHiddenCeilings.Clear();
        }

        void UpdateLocalBodyVisibility()
        {
            if (!rig || !playerBody) return;
            if (playerBody.TrueFirstPerson) return; // SkinnedBody handles its own FirstPersonVisibility via TopDownMode.ShowBody
            bool show = ShowBody;
            if (show != shadowStateOverridden)
            {
                shadowStateOverridden = show;
                var mode = show ? ShadowCastingMode.On : ShadowCastingMode.ShadowsOnly;
                rig.SetShadowsOnly(!show);
                if (rig.weaponSocket)
                    foreach (var r in rig.weaponSocket.GetComponentsInChildren<Renderer>(true))
                        r.shadowCastingMode = mode;
            }
        }

        void UpdateMouseAim(float dt)
        {
            if (!pcam || !pcam.cam || !motor || !localPH) return;
            if (localPH.IsDead || blend < 0.2f) return;

            if (GameInput.Enabled)
            {
                float sens = Mathf.Max(0.55f, GameSettings.Sensitivity * 0.9f);
                if (Mouse.current != null) reticleScreen += Mouse.current.delta.ReadValue() * sens;
                if (Gamepad.current != null)
                {
                    Vector2 stick = Gamepad.current.rightStick.ReadValue();
                    reticleScreen += stick * 700f * dt;
                }
            }
            reticleScreen.x = Mathf.Clamp(reticleScreen.x, 24f, Mathf.Max(48f, Screen.width - 24f));
            reticleScreen.y = Mathf.Clamp(reticleScreen.y, 24f, Mathf.Max(48f, Screen.height - 24f));

            Vector3 playerPos = motor.transform.position;
            float planeY = playerPos.y + Mathf.Max(0.5f, motor.EyeHeight - 0.3f);
            Ray ray = pcam.cam.ScreenPointToRay(reticleScreen);
            Plane plane = new Plane(Vector3.up, new Vector3(0f, planeY, 0f));
            if (plane.Raycast(ray, out float enter) && enter > 0f && enter < 200f)
            {
                aimWorldPoint = ray.GetPoint(enter);
            }

            if (blend > 0.35f && GameInput.Enabled)
            {
                Vector3 flat = aimWorldPoint - playerPos;
                flat.y = 0f;
                if (flat.sqrMagnitude > 0.04f)
                {
                    currentCharYaw = Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg;
                    pcam.SetLook(currentCharYaw, 0f);
                    motor.transform.rotation = Quaternion.Euler(0f, currentCharYaw, 0f);
                }
            }
            else if (phase == Phase.Entering)
            {
                pcam.SetLook(pcam.Yaw, Mathf.Lerp(startPitch, 0f, Mathf.Clamp01(blend * 2.5f)));
            }
        }

        void UpdateWorldLines(Vector3 playerPos, float u)
        {
            if (!laserLine || !feetRing || !localPH || localPH.IsDead)
            {
                if (laserLine) laserLine.enabled = false;
                if (feetRing) feetRing.enabled = false;
                if (aimArc) aimArc.enabled = false;
                if (impactDot) impactDot.gameObject.SetActive(false);
                aimLockEnemy = false;
                return;
            }

            bool show = u > 0.25f;
            laserLine.enabled = show;
            feetRing.enabled = show;
            if (aimArc) aimArc.enabled = show;
            if (impactDot) impactDot.gameObject.SetActive(show);
            if (!show) { aimLockEnemy = false; return; }

            float alpha = Mathf.InverseLerp(0.25f, 0.85f, u);
            Vector3 fwd = Quaternion.Euler(0f, currentCharYaw, 0f) * Vector3.forward;
            Vector3 start = playerPos + Vector3.up * Mathf.Max(0.55f, motor.EyeHeight - 0.32f) + fwd * 0.45f;
            Vector3 end = start + fwd * 26f;
            aimLockEnemy = false;
            int n = Physics.RaycastNonAlloc(start, fwd, hits, 26f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float best = 26f;
            for (int i = 0; i < n; i++)
            {
                if (!hits[i].collider || hits[i].collider.transform.IsChildOf(motor.transform)) continue;
                if (hits[i].distance < best)
                {
                    best = hits[i].distance;
                    end = hits[i].point;
                    var comb = hits[i].collider.GetComponentInParent<Combatant>();
                    aimLockEnemy = comb && comb.alive && comb != localPH.GetComponent<Combatant>();
                }
            }
            reticleWorldPos = end;
            laserLine.SetPosition(0, start);
            laserLine.SetPosition(1, end);

            Color c = aimLockEnemy ? new Color(1f, 0.35f, 0.65f) : AbilityDB.Get(AbilityType.TopDown).color;
            laserLine.startColor = new Color(c.r, c.g, c.b, 0.78f * alpha);
            laserLine.endColor = new Color(c.r, c.g, c.b, 0.12f * alpha);

            if (impactDot)
            {
                impactDot.position = end;
                impactDot.localScale = Vector3.one * (0.14f + Mathf.Sin(Time.time * 12f) * 0.03f);
            }

            const int Segs = 32;
            const float R = 0.58f;
            for (int i = 0; i <= Segs; i++)
            {
                float a = i / (float)Segs * Mathf.PI * 2f;
                feetRing.SetPosition(i, playerPos + new Vector3(Mathf.Cos(a) * R, 0.06f, Mathf.Sin(a) * R));
            }
            feetRing.startColor = feetRing.endColor = new Color(c.r, c.g, c.b, 0.65f * alpha);

            if (aimArc)
            {
                float baseAng = currentCharYaw * Mathf.Deg2Rad;
                float halfRad = VisionHalfAngle * Mathf.Deg2Rad;
                for (int i = 0; i <= 12; i++)
                {
                    float offset = Mathf.Lerp(-halfRad, halfRad, i / 12f);
                    float a = baseAng + offset;
                    aimArc.SetPosition(i, playerPos + new Vector3(Mathf.Sin(a) * 0.88f, 0.08f, Mathf.Cos(a) * 0.88f));
                }
                Color arcCol = spottedCount > 0 ? new Color(1f, 0.32f, 0.58f, 0.95f * alpha) : new Color(1f, 0.9f, 0.35f, 0.9f * alpha);
                aimArc.startColor = aimArc.endColor = arcCol;
            }
        }

        void UpdateUI()
        {
            if (!uiGroup) return;
            float a = Mathf.InverseLerp(0.15f, 0.8f, blend);
            uiGroup.alpha = a;
            if (reticleRt)
            {
                reticleRt.position = reticleScreen;
                reticleRt.localScale = Vector3.one * ((0.85f + 0.15f * a) * (aimLockEnemy ? 1.18f : 1f));
                reticleRt.localRotation = Quaternion.Euler(0f, 0f, Time.unscaledTime * (aimLockEnemy ? 90f : 25f));
            }
            if (reticleImg)
            {
                Color baseCol = AbilityDB.Get(AbilityType.TopDown).color;
                reticleImg.color = aimLockEnemy ? new Color(1f, 0.32f, 0.65f, 0.98f) : new Color(baseCol.r, baseCol.g, baseCol.b, 0.95f);
            }
            if (bannerTimer)
            {
                bannerTimer.text = phase == Phase.Exiting ? "ВОЗВРАТ КАМЕРЫ..."
                                 : spottedCount > 0 ? $"ЦЕЛИ В КОНУСЕ: {spottedCount}  •  {Mathf.Max(0f, left):0.0} с"
                                 : $"КОНУС ОБЗОРА  •  {Mathf.Max(0f, left):0.0} с";
            }
            if (bannerFill) bannerFill.fillAmount = Fraction;
        }

        void EnsureVisuals()
        {
            if (!lineMat) lineMat = FX.MakeParticleMat("TopDownLine", Texture2D.whiteTexture, true, Color.white, true);
            Color c = AbilityDB.Get(AbilityType.TopDown).color;

            if (!laserLine)
            {
                var lgo = new GameObject("TopDownLaser");
                lgo.transform.SetParent(transform, false);
                laserLine = lgo.AddComponent<LineRenderer>();
                laserLine.sharedMaterial = lineMat;
                laserLine.useWorldSpace = true;
                laserLine.positionCount = 2;
                laserLine.startWidth = 0.035f;
                laserLine.endWidth = 0.015f;
                laserLine.shadowCastingMode = ShadowCastingMode.Off;
                laserLine.receiveShadows = false;
            }
            if (!feetRing)
            {
                var rgo = new GameObject("TopDownFeetRing");
                rgo.transform.SetParent(transform, false);
                feetRing = rgo.AddComponent<LineRenderer>();
                feetRing.sharedMaterial = lineMat;
                feetRing.useWorldSpace = true;
                feetRing.positionCount = 33;
                feetRing.startWidth = feetRing.endWidth = 0.05f;
                feetRing.shadowCastingMode = ShadowCastingMode.Off;
                feetRing.receiveShadows = false;
            }
            if (!aimArc)
            {
                var ago = new GameObject("TopDownAimArc");
                ago.transform.SetParent(transform, false);
                aimArc = ago.AddComponent<LineRenderer>();
                aimArc.sharedMaterial = lineMat;
                aimArc.useWorldSpace = true;
                aimArc.positionCount = 13;
                aimArc.startWidth = aimArc.endWidth = 0.085f;
                aimArc.shadowCastingMode = ShadowCastingMode.Off;
                aimArc.receiveShadows = false;
            }
            if (!impactDot)
            {
                impactDot = AbilityProps.Part(PrimitiveType.Sphere, transform, Vector3.zero, Vector3.one * 0.14f,
                    AbilityProps.Mat(new Color(0.25f, 0.96f, 1f), 2.8f, 0.9f), null, false);
                impactDot.gameObject.SetActive(false);
            }

            if (uiCanvas) return;
            var go = new GameObject("TopDownHUD");
            uiCanvas = go.AddComponent<Canvas>();
            uiCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            uiCanvas.sortingOrder = 16;
            uiGroup = go.AddComponent<CanvasGroup>();
            uiGroup.alpha = 0f;
            uiGroup.blocksRaycasts = false;

            if (!reticleSprite) reticleSprite = BuildReticleSprite(64);
            var ret = new GameObject("Reticle2D", typeof(RectTransform));
            ret.transform.SetParent(go.transform, false);
            reticleRt = (RectTransform)ret.transform;
            reticleRt.sizeDelta = new Vector2(44f, 44f);
            reticleImg = ret.AddComponent<Image>();
            reticleImg.sprite = reticleSprite;
            reticleImg.color = new Color(c.r, c.g, c.b, 0.95f);
            reticleImg.raycastTarget = false;

            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var banner = new GameObject("Banner2D", typeof(RectTransform));
            banner.transform.SetParent(go.transform, false);
            var brt = (RectTransform)banner.transform;
            brt.anchorMin = brt.anchorMax = new Vector2(0.5f, 1f);
            brt.pivot = new Vector2(0.5f, 1f);
            brt.anchoredPosition = new Vector2(0f, -18f);
            brt.sizeDelta = new Vector2(470f, 58f);
            var bg = banner.AddComponent<Image>();
            bg.color = new Color(0.01f, 0.05f, 0.08f, 0.72f);
            bg.raycastTarget = false;

            var t1 = CreateText(banner.transform, font, "Title", new Vector2(0f, 10f), new Vector2(450f, 26f), 20, c, true);
            t1.text = "ВИД СВЕРХУ (2D ШУТЕР)";
            bannerTimer = CreateText(banner.transform, font, "Timer", new Vector2(0f, -11f), new Vector2(450f, 22f), 16, Color.white, false);

            var barBg = new GameObject("BarBg", typeof(RectTransform));
            barBg.transform.SetParent(banner.transform, false);
            var bgrt = (RectTransform)barBg.transform;
            bgrt.anchorMin = new Vector2(0f, 0f); bgrt.anchorMax = new Vector2(1f, 0f);
            bgrt.pivot = new Vector2(0.5f, 0f);
            bgrt.anchoredPosition = Vector2.zero;
            bgrt.sizeDelta = new Vector2(0f, 4f);
            var bb = barBg.AddComponent<Image>();
            bb.color = new Color(0f, 0f, 0f, 0.55f);
            bb.raycastTarget = false;

            var barFill = new GameObject("BarFill", typeof(RectTransform));
            barFill.transform.SetParent(barBg.transform, false);
            var frt = (RectTransform)barFill.transform;
            frt.anchorMin = Vector2.zero; frt.anchorMax = Vector2.one;
            frt.offsetMin = Vector2.zero; frt.offsetMax = Vector2.zero;
            bannerFill = barFill.AddComponent<Image>();
            bannerFill.sprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, Texture2D.whiteTexture.width, Texture2D.whiteTexture.height), new Vector2(0.5f, 0.5f));
            bannerFill.type = Image.Type.Filled;
            bannerFill.fillMethod = Image.FillMethod.Horizontal;
            bannerFill.color = c;
            bannerFill.raycastTarget = false;
        }

        void CleanupVisuals()
        {
            CleanupVisionCone();
            RestoreCameraAndBody();
            if (uiCanvas) Destroy(uiCanvas.gameObject);
            uiCanvas = null;
        }

        static Text CreateText(Transform parent, Font font, string name, Vector2 pos, Vector2 size, int fontSize, Color color, bool bold)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            var t = go.AddComponent<Text>();
            t.font = font;
            t.fontSize = fontSize;
            t.alignment = TextAnchor.MiddleCenter;
            t.color = color;
            t.raycastTarget = false;
            if (bold) t.fontStyle = FontStyle.Bold;
            var sh = go.AddComponent<Shadow>();
            sh.effectColor = new Color(0f, 0f, 0f, 0.8f);
            sh.effectDistance = new Vector2(1f, -1f);
            return t;
        }

        static Sprite BuildReticleSprite(int n)
        {
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            float half = n * 0.5f;
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + 0.5f - half) / half, dy = (y + 0.5f - half) / half;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float ring = Mathf.Clamp01(1f - Mathf.Abs(r - 0.58f) / 0.1f);
                    float dot = Mathf.Clamp01(1f - r / 0.14f);
                    bool ticks = (Mathf.Abs(dx) < 0.06f && r > 0.32f && r < 0.92f) || (Mathf.Abs(dy) < 0.06f && r > 0.32f && r < 0.92f);
                    float a = Mathf.Max(dot, Mathf.Max(ring, ticks ? 0.9f : 0f));
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f));
        }

        static float SmoothCubic(float t) => t * t * (3f - 2f * t);

        static Vector3 Bezier3(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
        {
            float u = 1f - t;
            return u * u * u * p0 + 3f * u * u * t * p1 + 3f * u * t * t * p2 + t * t * t * p3;
        }
    }
}
