using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace FPS
{
    /// <summary>
    /// Global ability "Игольное ушко": shrinks every combatant's head, draws floating crimson-gold
    /// holographic head-lock reticles on enemy heads, and rejects all non-headshot damage.
    /// </summary>
    [DefaultExecutionOrder(65)]
    public class PinheadMode : MonoBehaviour
    {
        public static PinheadMode Instance { get; private set; }

        public const float TinyHeadScale = 0.32f;

        public static bool Active => Instance && Instance.left > 0f;
        public static float Fraction => Active ? Mathf.Clamp01(Instance.left / Mathf.Max(0.01f, Instance.total)) : 0f;

        float left, total = 1f;
        Combatant caster;

        Canvas uiCanvas;
        CanvasGroup bannerGroup;
        Text titleText, timerText;
        Image fillImg;

        readonly List<LineRenderer> haloPool = new List<LineRenderer>();
        readonly List<LineRenderer> tickPool = new List<LineRenderer>();
        static Material haloMat;

        static PinheadMode Ensure()
        {
            if (Instance) return Instance;
            return new GameObject("PinheadMode").AddComponent<PinheadMode>();
        }

        void Awake()
        {
            Instance = this;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (uiCanvas) Destroy(uiCanvas.gameObject);
            ClearHalos();
        }

        public static bool TryBegin(Combatant who, float duration)
        {
            if (!who || !who.alive || Active || SkyArena.Active || CarRace.Active) return false;
            Begin(who, duration);
            return true;
        }

        public static void BeginRemote(Combatant who, float duration) => Begin(who, duration);

        public static void Begin(Combatant who, float duration)
        {
            Ensure().StartMode(who, duration);
        }

        public static void Stop()
        {
            if (Instance && Instance.left > 0f) Instance.EndMode(true);
        }

        /// <summary>True when PinheadMode blocks this damage (anything other than a headshot/critical hit or minigame finisher).</summary>
        public static bool Blocks(in DamageInfo info, Combatant victim)
        {
            if (!Active) return false;
            if (info.critical) return false;
            if (info.attacker == null && info.amount >= 999f) return false;
            if (info.weapon == TicTacToe.Weapon || info.weapon == PingPong.Weapon || info.weapon == Brawl.Weapon) return false;
            if (info.weapon == AbilityDB.BombHeadWeapon && info.amount >= 999f) return false;
            return true;
        }

        void StartMode(Combatant who, float duration)
        {
            caster = who;
            left = total = Mathf.Max(1f, duration);
            EnsureBanner();
            if (PlayerHealth.Local)
            {
                ProcAudio.Play(Sfx.ShrinkDown, 0.7f, 0.05f);
                var info = AbilityDB.Get(AbilityType.Pinhead);
                Shockwave.Spawn(PlayerHealth.Local.transform.position + Vector3.up * 1.4f, 6.5f, info.color);
                var au = PlayerHealth.Local.GetComponent<AbilityUser>();
                if (au)
                {
                    string whoName = who && !string.IsNullOrEmpty(who.displayName) ? who.displayName : "Кто-то";
                    au.Notify("ИГОЛЬНОЕ УШКО!", $"{whoName} уменьшил головы ВСЕМ — урон проходит только в голову!", info.color);
                }
            }
        }

        void EndMode(bool silent)
        {
            left = 0f;
            if (bannerGroup) bannerGroup.alpha = 0f;
            HideHalos();
            if (!silent && PlayerHealth.Local) ProcAudio.Play(Sfx.GrowUp, 0.6f, 0.05f);
        }

        void LateUpdate()
        {
            if (left <= 0f) { HideHalos(); return; }
            var cam = Camera.main;
            if (!cam) { HideHalos(); return; }

            if (!haloMat) haloMat = FX.MakeParticleMat("PinheadHaloMat", Texture2D.whiteTexture, true, Color.white, true);
            Color col = AbilityDB.Get(AbilityType.Pinhead).color;
            Color gold = new Color(1f, 0.88f, 0.35f);
            float pulse = 0.22f + Mathf.Sin(Time.time * 9f) * 0.03f;

            int idx = 0;
            var all = Combatant.All;
            for (int i = 0; i < all.Count; i++)
            {
                var c = all[i];
                if (!c || !c.alive || c.isPlayer || TopDownMode.IsHiddenByVisionCone(c)) continue;
                var lr = GetHalo(idx++);
                lr.enabled = true;
                Vector3 center = c.Head;
                Vector3 toCam = (cam.transform.position - center).normalized;
                Vector3 right = Vector3.Cross(Vector3.up, toCam);
                if (right.sqrMagnitude < 0.001f) right = Vector3.right;
                right.Normalize();
                Vector3 up = Vector3.Cross(toCam, right).normalized;

                const int Segs = 16;
                float spin = Time.time * 2.5f + i;
                for (int s = 0; s <= Segs; s++)
                {
                    float a = spin + s / (float)Segs * Mathf.PI * 2f;
                    lr.SetPosition(s, center + (right * Mathf.Cos(a) + up * Mathf.Sin(a)) * pulse);
                }
                lr.startColor = Color.Lerp(col, gold, 0.35f + 0.35f * Mathf.Sin(Time.time * 7f));
                lr.endColor = lr.startColor;

                // 4 rotating tactical sniper lock-on crosshair ticks converging on the tiny head
                for (int t = 0; t < 4; t++)
                {
                    var tlr = GetTick((idx - 1) * 4 + t);
                    tlr.enabled = true;
                    float ta = -spin * 1.3f + t * Mathf.PI * 0.5f;
                    Vector3 dir = right * Mathf.Cos(ta) + up * Mathf.Sin(ta);
                    tlr.SetPosition(0, center + dir * (pulse * 0.58f));
                    tlr.SetPosition(1, center + dir * (pulse * 1.48f));
                    tlr.startColor = gold;
                    tlr.endColor = col;
                }
            }
            for (int k = idx; k < haloPool.Count; k++)
                if (haloPool[k]) haloPool[k].enabled = false;
            for (int k = idx * 4; k < tickPool.Count; k++)
                if (tickPool[k]) tickPool[k].enabled = false;
        }

        LineRenderer GetTick(int idx)
        {
            while (tickPool.Count <= idx)
            {
                var go = new GameObject("PinheadTick_" + tickPool.Count);
                go.transform.SetParent(transform, false);
                var lr = go.AddComponent<LineRenderer>();
                lr.sharedMaterial = haloMat;
                lr.useWorldSpace = true;
                lr.positionCount = 2;
                lr.startWidth = 0.022f;
                lr.endWidth = 0.012f;
                lr.shadowCastingMode = ShadowCastingMode.Off;
                lr.receiveShadows = false;
                tickPool.Add(lr);
            }
            return tickPool[idx];
        }

        LineRenderer GetHalo(int idx)
        {
            while (haloPool.Count <= idx)
            {
                var go = new GameObject("PinheadHalo_" + haloPool.Count);
                go.transform.SetParent(transform, false);
                var lr = go.AddComponent<LineRenderer>();
                lr.sharedMaterial = haloMat;
                lr.useWorldSpace = true;
                lr.positionCount = 17;
                lr.startWidth = lr.endWidth = 0.025f;
                lr.shadowCastingMode = ShadowCastingMode.Off;
                lr.receiveShadows = false;
                haloPool.Add(lr);
            }
            return haloPool[idx];
        }

        void HideHalos()
        {
            for (int i = 0; i < haloPool.Count; i++)
                if (haloPool[i]) haloPool[i].enabled = false;
            for (int i = 0; i < tickPool.Count; i++)
                if (tickPool[i]) tickPool[i].enabled = false;
        }

        void ClearHalos()
        {
            for (int i = 0; i < haloPool.Count; i++)
                if (haloPool[i]) Destroy(haloPool[i].gameObject);
            haloPool.Clear();
            for (int i = 0; i < tickPool.Count; i++)
                if (tickPool[i]) Destroy(tickPool[i].gameObject);
            tickPool.Clear();
        }

        void Update()
        {
            if (left <= 0f)
            {
                if (bannerGroup && bannerGroup.alpha > 0f) bannerGroup.alpha = Mathf.MoveTowards(bannerGroup.alpha, 0f, Time.unscaledDeltaTime * 6f);
                return;
            }
            if (SkyArena.Active || CarRace.Active)
            {
                EndMode(true);
                return;
            }
            left -= Time.deltaTime;
            if (left <= 0f)
            {
                EndMode(false);
                return;
            }
            if (bannerGroup)
            {
                bannerGroup.alpha = Mathf.MoveTowards(bannerGroup.alpha, 1f, Time.unscaledDeltaTime * 8f);
                if (timerText) timerText.text = $"ТОЛЬКО ХЕДШОТЫ  •  {left:0.0} с";
                if (fillImg) fillImg.fillAmount = Fraction;
            }
        }

        void EnsureBanner()
        {
            if (uiCanvas) return;
            var go = new GameObject("PinheadHUD");
            uiCanvas = go.AddComponent<Canvas>();
            uiCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            uiCanvas.sortingOrder = 15;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;

            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var col = AbilityDB.Get(AbilityType.Pinhead).color;

            var panel = new GameObject("Banner", typeof(RectTransform));
            panel.transform.SetParent(go.transform, false);
            var rt = (RectTransform)panel.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = new Vector2(0f, -18f);
            rt.sizeDelta = new Vector2(440f, 58f);
            bannerGroup = panel.AddComponent<CanvasGroup>();
            bannerGroup.alpha = 0f;
            bannerGroup.blocksRaycasts = false;

            var bg = panel.AddComponent<Image>();
            bg.color = new Color(0.06f, 0.02f, 0.05f, 0.72f);
            bg.raycastTarget = false;

            titleText = CreateText(panel.transform, font, "Title", new Vector2(0f, 10f), new Vector2(420f, 28f), 20, col, true);
            titleText.text = "ИГОЛЬНОЕ УШКО (ВСЕ ИГРОКИ)";

            timerText = CreateText(panel.transform, font, "Timer", new Vector2(0f, -11f), new Vector2(420f, 22f), 16, Color.white, false);

            var barBg = new GameObject("BarBg", typeof(RectTransform));
            barBg.transform.SetParent(panel.transform, false);
            var brt = (RectTransform)barBg.transform;
            brt.anchorMin = new Vector2(0f, 0f); brt.anchorMax = new Vector2(1f, 0f);
            brt.pivot = new Vector2(0.5f, 0f);
            brt.anchoredPosition = Vector2.zero;
            brt.sizeDelta = new Vector2(0f, 4f);
            var bImg = barBg.AddComponent<Image>();
            bImg.color = new Color(0f, 0f, 0f, 0.55f);
            bImg.raycastTarget = false;

            var barFill = new GameObject("BarFill", typeof(RectTransform));
            barFill.transform.SetParent(barBg.transform, false);
            var frt = (RectTransform)barFill.transform;
            frt.anchorMin = Vector2.zero; frt.anchorMax = Vector2.one;
            frt.offsetMin = Vector2.zero; frt.offsetMax = Vector2.zero;
            fillImg = barFill.AddComponent<Image>();
            fillImg.sprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, Texture2D.whiteTexture.width, Texture2D.whiteTexture.height), new Vector2(0.5f, 0.5f));
            fillImg.type = Image.Type.Filled;
            fillImg.fillMethod = Image.FillMethod.Horizontal;
            fillImg.color = col;
            fillImg.raycastTarget = false;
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
    }
}
