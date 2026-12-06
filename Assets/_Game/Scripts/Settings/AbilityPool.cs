using System;
using System.Collections.Generic;
using UnityEngine;

namespace FPS
{
    /// <summary>
    /// Stores which abilities are allowed to spawn on the map for the current/next match,
    /// plus built-in themed presets and user-saved custom presets persisted in PlayerPrefs.
    /// </summary>
    public static class AbilityPool
    {
        public class Preset
        {
            public string name;
            public string desc;
            public bool builtIn;
            public Color accent;
            public List<AbilityType> abilities;
        }

        [Serializable]
        class SavedPreset
        {
            public string name;
            public List<int> ids = new List<int>();
        }

        [Serializable]
        class SavedData
        {
            public string activePreset;
            public List<int> selected = new List<int>();
            public List<SavedPreset> custom = new List<SavedPreset>();
        }

        const string PrefKey = "FPS_AbilityPool_v1";

        static bool loaded;
        static readonly HashSet<AbilityType> selected = new HashSet<AbilityType>();
        static readonly List<Preset> builtIns = new List<Preset>();
        static readonly List<Preset> customPresets = new List<Preset>();
        static AbilityType[] allSpawnable;

        public static string ActivePresetName { get; private set; } = "Все способности";

        /// <summary>Every real spawnable ability in AbilityDB (excludes None and retired FartSmoke).</summary>
        public static AbilityType[] AllSpawnable
        {
            get
            {
                if (allSpawnable != null) return allSpawnable;
                var list = new List<AbilityType>();
                foreach (AbilityType t in Enum.GetValues(typeof(AbilityType)))
                {
                    if (t == AbilityType.None || t == AbilityType.FartSmoke) continue;
                    if (!string.IsNullOrEmpty(AbilityDB.Get(t).name)) list.Add(t);
                }
                allSpawnable = list.ToArray();
                return allSpawnable;
            }
        }

        public static IReadOnlyList<Preset> BuiltInPresets { get { EnsureLoaded(); return builtIns; } }
        public static IReadOnlyList<Preset> CustomPresets { get { EnsureLoaded(); return customPresets; } }
        public static int SelectedCount { get { EnsureLoaded(); return selected.Count; } }
        public static bool AnySelected { get { EnsureLoaded(); return selected.Count > 0; } }

        public static bool IsSelected(AbilityType t)
        {
            EnsureLoaded();
            return selected.Contains(t);
        }

        public static void SetSelected(AbilityType t, bool on)
        {
            EnsureLoaded();
            if (on) selected.Add(t);
            else selected.Remove(t);
            ActivePresetName = DetectMatchingPresetName();
            Save();
        }

        public static void SelectAll()
        {
            EnsureLoaded();
            selected.Clear();
            foreach (var t in AllSpawnable) selected.Add(t);
            ActivePresetName = "Все способности";
            Save();
        }

        public static void ClearAll()
        {
            EnsureLoaded();
            selected.Clear();
            ActivePresetName = "Чистый шутер";
            Save();
        }

        public static void ApplyPreset(Preset p)
        {
            EnsureLoaded();
            if (p == null) return;
            selected.Clear();
            if (p.abilities != null)
                foreach (var t in p.abilities)
                    if (t != AbilityType.None && t != AbilityType.FartSmoke)
                        selected.Add(t);
            ActivePresetName = p.name;
            Save();
        }

        public static Preset SaveCustomPreset(string name)
        {
            EnsureLoaded();
            name = (name ?? "").Trim();
            if (name.Length == 0) name = "Набор " + (customPresets.Count + 1);
            if (name.Length > 26) name = name.Substring(0, 26);

            var existing = customPresets.Find(p => string.Equals(p.name, name, StringComparison.OrdinalIgnoreCase));
            var list = new List<AbilityType>(selected);
            if (existing != null)
            {
                existing.name = name;
                existing.abilities = list;
                existing.desc = "Пользовательский пресет";
                ActivePresetName = existing.name;
                Save();
                return existing;
            }

            var created = new Preset
            {
                name = name,
                desc = "Пользовательский пресет",
                builtIn = false,
                accent = UIKit.AccentCool,
                abilities = list
            };
            customPresets.Add(created);
            ActivePresetName = created.name;
            Save();
            return created;
        }

        public static void DeleteCustomPreset(Preset p)
        {
            EnsureLoaded();
            if (p == null || p.builtIn) return;
            customPresets.Remove(p);
            if (ActivePresetName == p.name) ActivePresetName = DetectMatchingPresetName();
            Save();
        }

        public static string SummaryText()
        {
            EnsureLoaded();
            return $"{ActivePresetName} ({selected.Count}/{AllSpawnable.Length})";
        }

        static string DetectMatchingPresetName()
        {
            foreach (var p in builtIns) if (Matches(p)) return p.name;
            foreach (var p in customPresets) if (Matches(p)) return p.name;
            return "Свой набор";
        }

        static bool Matches(Preset p)
        {
            if (p.abilities == null || p.abilities.Count != selected.Count) return false;
            for (int i = 0; i < p.abilities.Count; i++)
                if (!selected.Contains(p.abilities[i])) return false;
            return true;
        }

        public static void EnsureLoaded()
        {
            if (loaded) return;
            loaded = true;
            BuildDefaultPresets();

            string raw = PlayerPrefs.GetString(PrefKey, "");
            if (!string.IsNullOrEmpty(raw))
            {
                try
                {
                    var data = JsonUtility.FromJson<SavedData>(raw);
                    if (data != null)
                    {
                        selected.Clear();
                        if (data.selected != null)
                            foreach (int id in data.selected)
                                if (Enum.IsDefined(typeof(AbilityType), id))
                                {
                                    var t = (AbilityType)id;
                                    if (t != AbilityType.None && t != AbilityType.FartSmoke && !string.IsNullOrEmpty(AbilityDB.Get(t).name))
                                        selected.Add(t);
                                }
                        customPresets.Clear();
                        if (data.custom != null)
                            foreach (var cp in data.custom)
                            {
                                if (string.IsNullOrWhiteSpace(cp.name)) continue;
                                var list = new List<AbilityType>();
                                if (cp.ids != null)
                                    foreach (int id in cp.ids)
                                        if (Enum.IsDefined(typeof(AbilityType), id))
                                        {
                                            var t = (AbilityType)id;
                                            if (t != AbilityType.None && t != AbilityType.FartSmoke && !list.Contains(t))
                                                list.Add(t);
                                        }
                                customPresets.Add(new Preset
                                {
                                    name = cp.name,
                                    desc = "Пользовательский пресет",
                                    builtIn = false,
                                    accent = UIKit.AccentCool,
                                    abilities = list
                                });
                            }
                        ActivePresetName = string.IsNullOrWhiteSpace(data.activePreset) ? DetectMatchingPresetName() : data.activePreset;
                        return;
                    }
                }
                catch (Exception e)
                {
                    Debug.LogWarning("[AbilityPool] Failed to load saved presets: " + e.Message);
                }
            }

            // First launch: default to all abilities
            selected.Clear();
            foreach (var t in AllSpawnable) selected.Add(t);
            ActivePresetName = "Все способности";
        }

        static void Save()
        {
            var data = new SavedData { activePreset = ActivePresetName };
            foreach (var t in selected) data.selected.Add((int)t);
            foreach (var cp in customPresets)
            {
                var sp = new SavedPreset { name = cp.name };
                foreach (var t in cp.abilities) sp.ids.Add((int)t);
                data.custom.Add(sp);
            }
            PlayerPrefs.SetString(PrefKey, JsonUtility.ToJson(data));
            PlayerPrefs.Save();
        }

        static void BuildDefaultPresets()
        {
            builtIns.Clear();
            builtIns.Add(new Preset
            {
                name = "Все способности",
                desc = "Полный арсенал игры без ограничений",
                builtIn = true,
                accent = new Color(1f, 0.72f, 0.22f),
                abilities = new List<AbilityType>(AllSpawnable)
            });
            builtIns.Add(new Preset
            {
                name = "Тактический штурм",
                desc = "Штурм зданий, фланги, порталы, укрытия и обман врага",
                builtIn = true,
                accent = new Color(0.28f, 0.76f, 1f),
                abilities = new List<AbilityType>
                {
                    AbilityType.Grapple, AbilityType.Parry, AbilityType.Invisibility, AbilityType.Build,
                    AbilityType.PortalBlink, AbilityType.TimeDome, AbilityType.PortalGun,
                    AbilityType.ShadowClones, AbilityType.EmptyMag
                }
            });
            builtIns.Add(new Preset
            {
                name = "Разрушение и взрывы",
                desc = "Максимальный урон по стенам, перекрытиям и укрытиям",
                builtIn = true,
                accent = new Color(1f, 0.36f, 0.18f),
                abilities = new List<AbilityType>
                {
                    AbilityType.ButtRocket, AbilityType.BombHead, AbilityType.BlackHole, AbilityType.OrbitalBeam,
                    AbilityType.LaserEyes, AbilityType.ThunderDash, AbilityType.Launch, AbilityType.Build
                }
            });
            builtIns.Add(new Preset
            {
                name = "Паркур и скорость",
                desc = "Молниеносные рывки, полёты, телепорты и вертикальный бой",
                builtIn = true,
                accent = new Color(0.32f, 0.94f, 0.62f),
                abilities = new List<AbilityType>
                {
                    AbilityType.Grapple, AbilityType.Phase, AbilityType.Hyperspeed, AbilityType.BunnyHop,
                    AbilityType.PortalBlink, AbilityType.BounceZone, AbilityType.ThunderDash,
                    AbilityType.PortalGun, AbilityType.Swap, AbilityType.Rewind
                }
            });
            builtIns.Add(new Preset
            {
                name = "Троллинг и хаос",
                desc = "Ловушки, дебаффы, скримеры, лаги и сломанное управление",
                builtIn = true,
                accent = new Color(0.96f, 0.34f, 0.76f),
                abilities = new List<AbilityType>
                {
                    AbilityType.ChickenTrap, AbilityType.FartBlind, AbilityType.BigHeads, AbilityType.Shrink,
                    AbilityType.Screamer, AbilityType.Confuse, AbilityType.BSOD, AbilityType.Spin,
                    AbilityType.Lag, AbilityType.Sidearm, AbilityType.EmptyMag, AbilityType.Pinhead
                }
            });
            builtIns.Add(new Preset
            {
                name = "Мини-игры и дуэли",
                desc = "Файтинги, гонки, пинг-понг, ножи, вид сверху и рулетка",
                builtIn = true,
                accent = new Color(0.76f, 0.5f, 1f),
                abilities = new List<AbilityType>
                {
                    AbilityType.TicTacToe, AbilityType.PingPong, AbilityType.KnifeFight, AbilityType.Brawl,
                    AbilityType.SkyArena, AbilityType.CarRace, AbilityType.TopDown, AbilityType.Roulette
                }
            });
            builtIns.Add(new Preset
            {
                name = "Чистый шутер",
                desc = "Без способностей на карте — только оружие, гранаты и тактика",
                builtIn = true,
                accent = new Color(0.62f, 0.68f, 0.76f),
                abilities = new List<AbilityType>()
            });
        }
    }
}
