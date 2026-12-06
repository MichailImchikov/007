using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace FPS
{
    /// <summary>Esc menu: resume / loadout / settings / restart / main menu / quit.</summary>
    public class PauseMenu : MonoBehaviour
    {
        public static PauseMenu Instance { get; private set; }
        public static bool IsOpen => Instance && Instance.open;

        bool open;
        CanvasGroup group;
        RectTransform root, colRT;
        Text loadoutNote;
        float openT;

        public static PauseMenu Ensure()
        {
            if (Instance) return Instance;
            Instance = new GameObject("PauseMenu").AddComponent<PauseMenu>();
            return Instance;
        }

        public static void EnsureEventSystem()
        {
            if (FindAnyObjectByType<EventSystem>()) return;
            var es = new GameObject("EventSystem");
            es.AddComponent<EventSystem>();
            es.AddComponent<InputSystemUIInputModule>();
        }

        void Awake()
        {
            Instance = this;
            EnsureEventSystem();
            UIKit.MakeCanvas(gameObject, 50);

            root = UIKit.Rect("Panel", transform);
            UIKit.Fill(root);
            var bg = root.gameObject.AddComponent<Image>(); bg.color = new Color(0.01f, 0.015f, 0.025f, 0.84f);
            group = root.gameObject.AddComponent<CanvasGroup>();

            // Centered Floating Tactical Command Hub
            var card = UIKit.Panel(root, "PauseHub", UIKit.PanelC, 18).rectTransform;
            colRT = card;
            card.anchorMin = card.anchorMax = card.pivot = new Vector2(0.5f, 0.5f);
            card.sizeDelta = new Vector2(760f, Teams.Active ? 590f : 520f);
            card.anchoredPosition = Vector2.zero;
            UIKit.FrameBorder(card, 18, new Color(0.75f, 0.92f, 1f, 0.16f));
            var topLine = UIKit.Solid(card, "TopAccent", UIKit.Accent).rectTransform;
            topLine.anchorMin = new Vector2(0f, 1f); topLine.anchorMax = new Vector2(1f, 1f); topLine.pivot = new Vector2(0.5f, 1f);
            topLine.sizeDelta = new Vector2(-40f, 3f); topLine.anchoredPosition = Vector2.zero;

            var title = UIKit.Label(card, "ПАУЗА", 46, TextAnchor.UpperLeft, UIKit.TextC, true, FontStyle.Bold);
            title.rectTransform.SetTop(24f, 54f, 32f);
            sub = UIKit.Label(card, SubLine(), 17, TextAnchor.UpperRight, UIKit.Accent, true);
            sub.rectTransform.SetTop(38f, 30f, 32f);

            // Active loadout status bar
            var statusCard = UIKit.Panel(card, "StatusCard", UIKit.Card, 10).rectTransform;
            statusCard.SetTop(88f, 52f, 32f);
            UIKit.FrameBorder(statusCard, 10, UIKit.Border);
            loadoutNote = UIKit.Label(statusCard, "", 17, TextAnchor.MiddleLeft, UIKit.TextDim);
            UIKit.Fill(loadoutNote.rectTransform, 18f, 0f, 18f, 0f);

            // Full-width primary Resume CTA
            var resBtn = UIKit.Button(card, "ПРОДОЛЖИТЬ  ▶", Resume, UIKit.Style.Primary, 28);
            ((RectTransform)resBtn.transform).SetTop(156f, 66f, 32f);

            // 2-column action grid
            Button GridBtn(string label, float topY, int colIdx, System.Action a, UIKit.Style style = UIKit.Style.Normal)
            {
                var b = UIKit.Button(card, label, a, style, 22);
                var rt = (RectTransform)b.transform;
                rt.anchorMin = new Vector2(colIdx == 0 ? 0f : 0.5f, 1f);
                rt.anchorMax = new Vector2(colIdx == 0 ? 0.5f : 1f, 1f);
                rt.pivot = new Vector2(0.5f, 1f);
                rt.offsetMin = new Vector2(colIdx == 0 ? 32f : 8f, -(topY + 58f));
                rt.offsetMax = new Vector2(colIdx == 0 ? -8f : -32f, -topY);
                return b;
            }

            float y = 238f;
            GridBtn("Снаряжение", y, 0, () => LoadoutPanel.Open(transform, MatchManager.Instance, RefreshNote));
            GridBtn("Настройки", y, 1, () => SettingsPanel.Open(transform));
            y += 70f;

            if (Teams.Active)
            {
                teamBtn = UIKit.Button(card, "Сменить команду", SwitchTeam, UIKit.Style.Normal, 22);
                ((RectTransform)teamBtn.transform).SetTop(y, 58f, 32f);
                teamLabel = UIKit.LabelOf(teamBtn);
                y += 70f;
            }

            var restart = GridBtn("Начать заново", y, 0, () =>
            {
                Time.timeScale = 1f; GameInput.Blocked = false;
                if (Net.IsHost) { NetGame.HostLoadMap(SceneManager.GetActiveScene().name); return; }
                SceneManager.LoadScene(SceneManager.GetActiveScene().name);
            });
            if (Net.IsClient) restart.interactable = false;
            resetBtn = GridBtn("Ресет (умереть)", y, 1, ResetPlayer, UIKit.Style.Danger);
            y += 70f;

            GridBtn(Net.Active ? "Покинуть игру" : "Главное меню", y, 0, () => { Time.timeScale = 1f; GameInput.Blocked = false; NetGame.Leave(); SceneManager.LoadScene("MainMenu"); });
            GridBtn("Выход из игры", y, 1, () =>
            {
                Application.Quit();
#if UNITY_EDITOR
                UnityEditor.EditorApplication.isPlaying = false;
#endif
            }, UIKit.Style.Ghost);

            SetOpen(false);
        }

        Button Btn(RectTransform parent, string label, ref float y, System.Action a, UIKit.Style style = UIKit.Style.Normal)
        {
            var b = UIKit.Button(parent, label, a, style, style == UIKit.Style.Primary ? 28 : 24, true);
            ((RectTransform)b.transform).SetTop(y, 58f, 90f);
            y += 65f;
            return b;
        }

        Button teamBtn, resetBtn;
        Text teamLabel;

        void ResetPlayer()
        {
            var ph = PlayerHealth.Local;
            if (!ph || ph.IsDead) return;
            SetOpen(false);
            ph.KillInstant("Сброс");
        }

        void RefreshReset()
        {
            if (resetBtn)
                resetBtn.interactable = PlayerHealth.Local && !PlayerHealth.Local.IsDead && !(MatchManager.Instance && MatchManager.Instance.Ended);
        }

        void SwitchTeam()
        {
            if (!Teams.RequestSwitch()) { RefreshTeam(); return; }
            Resume();
        }

        /// <summary>The team button names the side it leads to (in that team's colour), or how long until it can be used.</summary>
        void RefreshTeam()
        {
            if (!teamBtn || !teamLabel) return;
            var me = PlayerHealth.Local ? PlayerHealth.Local.GetComponent<Combatant>() : null;
            bool show = Teams.Active && me && me.team >= 0;
            teamBtn.gameObject.SetActive(show);
            if (!show) return;
            int other = 1 - me.team;
            string to = "<color=#" + ColorUtility.ToHtmlStringRGB(Teams.ColorOf(other)) + ">" + Teams.Names[other] + "</color>";
            float wait = Teams.SwitchWait;
            teamLabel.supportRichText = true;
            teamLabel.text = wait > 0f ? "Сменить команду (" + Mathf.CeilToInt(wait) + " с)" : "Перейти к команде " + to;
            teamBtn.interactable = Teams.CanSwitch;
        }

        void RefreshNote()
        {
            if (!loadoutNote) return;
            var lo = PlayerHealth.Local ? PlayerHealth.Local.loadout : null;
            loadoutNote.text = lo && lo.ChoicePending
                ? "<color=#FFBD42>" + PlayerLoadout.Primary + " · " + PlayerLoadout.Secondary + " · " + PlayerLoadout.Melee + "</color> — при следующем возрождении."
                : "Оружие: " + PlayerLoadout.Primary + " · " + PlayerLoadout.Secondary + " · " + PlayerLoadout.Melee;
        }

        /// <summary>Legacy helper (old menus): a styled button at a position.</summary>
        public static Button MakeButton(Transform parent, string label, Vector2 pos, UnityEngine.Events.UnityAction onClick, float width = 420f, Font f = null)
        {
            var b = UIKit.Button(parent, label, () => onClick?.Invoke());
            var rt = (RectTransform)b.transform;
            rt.anchoredPosition = pos; rt.sizeDelta = new Vector2(width, 64f);
            return b;
        }

        Text sub;

        /// <summary>Map · mode · how the game is played (an internet game shows its join code for friends).</summary>
        static string SubLine()
        {
            string mapName = MatchManager.Instance ? MatchManager.Instance.mapName : SceneManager.GetActiveScene().name == "ShootingRange" ? "Полигон" : "";
            string mode = MatchManager.Instance ? "   ·   " + ObjectiveMode.ModeTitle(MatchSettings.mode) : "";
            string net = !Net.Active ? "" : NetGame.I.Online
                ? "   ·   интернет" + (NetOnline.Code != null ? "   ·   код игры: " + NetOnline.Code : "")
                : "   ·   локальная сеть";
            return (mapName + mode + net).ToUpperInvariant();
        }

        void SetOpen(bool o)
        {
            open = o;
            openT = 0f;
            group.alpha = 0f;
            group.blocksRaycasts = o;
            group.interactable = o;
            if (!o) { MenuPanel.CloseAll(); if (colRT) colRT.localScale = Vector3.one * 0.94f; }
            else { RefreshNote(); RefreshTeam(); RefreshReset(); if (sub) sub.text = SubLine(); }
            bool matchOver = MatchManager.Instance && MatchManager.Instance.Ended;
            if (!matchOver && !Net.Active) Time.timeScale = o ? 0f : 1f; // a network match never pauses
            Cursor.lockState = o ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible = o;
        }

        public void Toggle() => SetOpen(!open);
        void Resume() => SetOpen(false);

        void Update()
        {
            if (open && openT < 1f)
            {
                openT = Mathf.MoveTowards(openT, 1f, Time.unscaledDeltaTime * 8f);
                float e = 1f - (1f - openT) * (1f - openT);
                group.alpha = e;
                if (colRT) colRT.localScale = Vector3.one * Mathf.Lerp(0.94f, 1f, e);
            }
            if (open && teamBtn) RefreshTeam(); // the cooldown counts down while the menu is open
            if (open) RefreshReset();
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame && !MenuPanel.EscUsedThisFrame && !MenuPanel.AnyOpen)
            {
                if (MatchManager.Instance && MatchManager.Instance.Ended) { Time.timeScale = 1f; GameInput.Blocked = false; NetGame.Leave(); SceneManager.LoadScene("MainMenu"); return; }
                Toggle();
            }
        }

        void OnDestroy()
        {
            if (Instance == this) { Instance = null; if (open) Time.timeScale = 1f; }
        }
    }
}
