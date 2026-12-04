using System.Collections.Generic;
using UnityEngine;

namespace FPS
{
    public enum AbilityType
    {
        None, Grapple, Parry, ButtRocket, ChickenTrap, Invisibility, Phase, FartBlind, FartSmoke, Swap,
        Shrink, BigHeads, Screamer, Confuse, Launch, TicTacToe, Build, BSOD, Spin, SkyArena,
        Rewind, Sidearm, Lag, EmptyMag, ShadowClones, LaserEyes, Hyperspeed,
        // (appended: the byte value of every older ability stays the same on the wire)
        PingPong, KnifeFight, Brawl, CarRace, BunnyHop, BombHead,
        Pinhead, TopDown, BlackHole, PortalBlink, BounceZone, TimeDome, OrbitalBeam, ThunderDash, Roulette, PortalGun
    }

    public struct AbilityInfo
    {
        public string name, desc, glyph;
        public Color color;
        public float cooldown;   // seconds, counted from activation
        public float duration;   // for timed abilities
        public int uses;         // 0 = unlimited (limited-use mode later: set > 0)
        public float radius;     // area abilities: affects enemies within this distance
        public float weight;     // spawn weight
    }

    /// <summary>Static description of every ability: names, colors, cooldowns, durations, spawn weights.</summary>
    public static class AbilityDB
    {
        static readonly Dictionary<AbilityType, AbilityInfo> map = new Dictionary<AbilityType, AbilityInfo>
        {
            [AbilityType.Grapple] = new AbilityInfo
            {
                name = "Крюк-кошка", glyph = "К", color = new Color(1f, 0.55f, 0.12f), cooldown = 7f, weight = 1f,
                desc = "Попал во врага — притянет его к вам. Мимо — притянет вас к точке."
            },
            [AbilityType.Parry] = new AbilityInfo
            {
                name = "Меч парирования", glyph = "М", color = new Color(0.6f, 0.82f, 1f), cooldown = 16f, duration = 5f, weight = 1f,
                desc = "5 сек. отбиваете все пули спереди (рикошетом в стрелка). Стрелять нельзя, ЛКМ — удар мечом."
            },
            [AbilityType.ButtRocket] = new AbilityInfo
            {
                name = "Гранатомёт", glyph = "Р", color = new Color(1f, 0.22f, 0.15f), cooldown = 12f, weight = 1f,
                desc = "Мощный реактивный заряд прямо в прицел. Откуда он вылетает — лучше не спрашивать."
            },
            [AbilityType.ChickenTrap] = new AbilityInfo
            {
                name = "Ловушка", glyph = "?", color = Color.white, duration = 8f, weight = 0.9f,
                desc = "Ко-ко-ко! Вы курица: вид от третьего лица, управление инвертировано."
            },
            [AbilityType.Invisibility] = new AbilityInfo
            {
                name = "Невидимость", glyph = "Н", color = new Color(0.3f, 1f, 0.95f), cooldown = 22f, duration = 10f, weight = 1f,
                desc = "10 сек. ваше тело невидимо. Оружие — нет. Выстрелы выдают вас."
            },
            [AbilityType.Phase] = new AbilityInfo
            {
                name = "Сквозь стены", glyph = "С", color = new Color(0.72f, 0.38f, 1f), cooldown = 20f, duration = 6f, weight = 1f,
                desc = "6 сек. летаете сквозь стены (Space/Ctrl — вверх/вниз). Потом вас отбросит обратно."
            },
            [AbilityType.FartBlind] = new AbilityInfo
            {
                name = "Громадный пук", glyph = "П", color = new Color(0.55f, 0.78f, 0.16f), cooldown = 18f, duration = 10f, radius = 5f, weight = 1f,
                desc = "Облако газа на 10 сек. Враги в нём получают урон, а вы, стоя внутри, быстро лечитесь."
            },
            [AbilityType.Swap] = new AbilityInfo
            {
                name = "Рокировка", glyph = "О", color = new Color(1f, 0.3f, 0.8f), cooldown = 14f, weight = 0.9f,
                desc = "Мгновенно меняет вас местами с врагом в прицеле."
            },
            [AbilityType.Shrink] = new AbilityInfo
            {
                name = "Мини-я", glyph = "↓", color = new Color(0.45f, 0.95f, 0.4f), cooldown = 24f, duration = 12f, weight = 0.8f,
                desc = "12 сек. вы крошечный — в вас трудно попасть. Оружие остаётся полноразмерным."
            },
            [AbilityType.BigHeads] = new AbilityInfo
            {
                name = "Большие головы", glyph = "Г", color = new Color(1f, 0.6f, 0.72f), cooldown = 20f, duration = 12f, radius = 18f, weight = 0.8f,
                desc = "Врагам рядом раздувает головы — хедшоты проще простого."
            },
            [AbilityType.Screamer] = new AbilityInfo
            {
                name = "Скример", glyph = "!", color = new Color(0.9f, 0.12f, 0.1f), cooldown = 18f, radius = 12f, weight = 0.8f,
                desc = "Всем врагам рядом — орущее лицо прямо в глаза."
            },
            [AbilityType.Confuse] = new AbilityInfo
            {
                name = "Путаница", glyph = "↔", color = new Color(1f, 0.55f, 0.1f), cooldown = 18f, duration = 7f, radius = 14f, weight = 0.8f,
                desc = "У врагов рядом всё управление задом наперёд."
            },
            [AbilityType.Launch] = new AbilityInfo
            {
                name = "Катапульта", glyph = "↑", color = new Color(0.35f, 0.6f, 1f), cooldown = 16f, radius = 10f, weight = 0.8f,
                desc = "Враги рядом улетают высоко в небо."
            },
            [AbilityType.TicTacToe] = new AbilityInfo
            {
                name = "Крестики-нолики", glyph = "#", color = new Color(0.75f, 0.85f, 1f), cooldown = 25f, radius = 14f, weight = 0.7f,
                desc = "Ближайший враг (до 14 м) садится с вами за партию. Оба замирают и неуязвимы. Проигравший взрывается, ничья — расходитесь."
            },
            [AbilityType.Build] = new AbilityInfo
            {
                name = "Стройка", glyph = "Д", color = new Color(0.85f, 0.6f, 0.3f), cooldown = 25f, duration = 12f, weight = 0.9f,
                desc = "12 сек. строите: ЛКМ — стена, ПКМ — пандус, R — повернуть. До 6 построек."
            },
            [AbilityType.BSOD] = new AbilityInfo
            {
                name = "Синий экран", glyph = ":(", color = new Color(0.1f, 0.5f, 0.95f), cooldown = 20f, duration = 4.5f, radius = 14f, weight = 0.7f,
                desc = "Враги рядом ловят синий экран смерти и зависают."
            },
            [AbilityType.Spin] = new AbilityInfo
            {
                name = "Карусель", glyph = "@", color = new Color(0.95f, 0.85f, 0.25f), cooldown = 18f, duration = 3f, radius = 14f, weight = 0.8f,
                desc = "У врагов рядом камеру крутит на 360° — снова и снова, 3 секунды."
            },
            [AbilityType.SkyArena] = new AbilityInfo
            {
                name = "Небесный тир", glyph = "+", color = new Color(0.85f, 0.15f, 1f), cooldown = 1f, duration = 20f, uses = 1, weight = 0.35f,
                desc = "Одноразовая. Все остальные — на тёмную арену: только бег и ножи, мгновенное воскрешение, скорость ×2. Вы сверху с пулемётом. 20 сек."
            },
            [AbilityType.Rewind] = new AbilityInfo
            {
                name = "Перемотка", glyph = "«", color = new Color(0.25f, 0.85f, 1f), cooldown = 30f, duration = 5f, weight = 0.6f,
                desc = "Всё поле перематывается на 5 секунд назад: позиции, здоровье, патроны. Даже павшие встают."
            },
            [AbilityType.Hyperspeed] = new AbilityInfo
            {
                name = "Гиперскорость", glyph = ">>", color = new Color(0.35f, 0.9f, 1f), cooldown = 20f, duration = 7f, weight = 0.8f,
                desc = $"7 сек. вы бегаете в {AbilityUser.HyperMul:0.#} раза быстрее — но как по льду: заносит, тормозить приходится заранее."
            },
            [AbilityType.LaserEyes] = new AbilityInfo
            {
                name = "Лазерный взгляд", glyph = "°°", color = new Color(1f, 0.2f, 0.12f), cooldown = 28f, duration = 8f, weight = 0.6f,
                desc = "8 сек. вы парите в воздухе и жжёте всё, на что смотрите, лазерами из глаз. Урон по вам — всего 25%."
            },
            [AbilityType.ShadowClones] = new AbilityInfo
            {
                name = "Теневые клоны", glyph = "x3", color = new Color(1f, 0.6f, 0.15f), cooldown = 26f, duration = 14f, weight = 0.7f,
                desc = "В облаке дыма появляются 3 ваши точные копии с вашим оружием. Стреляют понарошку — урона не наносят, но враги отвлекаются на них. От любого попадания — пуф! 14 сек."
            },
            [AbilityType.Sidearm] = new AbilityInfo
            {
                name = "Табельное", glyph = "2", color = new Color(1f, 0.78f, 0.2f), cooldown = 20f, duration = 6f, radius = 40f, weight = 0.8f,
                desc = "Врагам рядом насильно достаёт пистолет (слот 2). 6 сек. основное оружие не взять."
            },
            [AbilityType.Lag] = new AbilityInfo
            {
                name = "Лагалка", glyph = "10", color = new Color(0.55f, 1f, 0.35f), cooldown = 22f, duration = 6f, radius = 30f, weight = 0.7f,
                desc = "У врагов рядом падает FPS до 10 кадров. 6 сек. слайд-шоу."
            },
            [AbilityType.EmptyMag] = new AbilityInfo
            {
                name = "Пустой магазин", glyph = "0", color = new Color(0.95f, 0.45f, 0.3f), cooldown = 16f, radius = 30f, weight = 0.8f,
                desc = "Врагам рядом мгновенно опустошает магазины — всем придётся перезаряжаться."
            },
            [AbilityType.PingPong] = new AbilityInfo
            {
                name = "Пинг-понг", glyph = "o|", color = new Color(0.3f, 1f, 0.55f), cooldown = 25f, radius = 14f, weight = 0.7f,
                desc = "Ближайший враг (до 14 м) садится с вами за пинг-понг. A/D — ракетка влево-вправо, с каждым отбиванием мяч быстрее. Пропустил мяч — взорвался."
            },
            [AbilityType.KnifeFight] = new AbilityInfo
            {
                name = "Поножовщина", glyph = "/\\", color = new Color(0.95f, 0.3f, 0.35f), cooldown = 22f, radius = 16f, weight = 0.8f,
                desc = "Враги рядом (до 16 м) мгновенно сцепляются в бою на ножах: вы — с ближайшим, остальные — друг с другом."
            },
            [AbilityType.Brawl] = new AbilityInfo
            {
                name = "Файтинг", glyph = "VS", color = new Color(1f, 0.75f, 0.15f), cooldown = 30f, radius = 18f, weight = 0.6f,
                desc = "Вы и ближайший враг (до 18 м) — на арене файтинга, камера сбоку. A/D — ходить (дважды — рывок), W — прыжок, S — присесть, ЛКМ — удар, Q/E — пинок, ПКМ — блок, Пробел — супер-удар. Один раунд, проигравший погибает."
            },
            [AbilityType.CarRace] = new AbilityInfo
            {
                name = "Гонка", glyph = "=>", color = new Color(1f, 0.45f, 0.1f), cooldown = 1f, uses = 1, weight = 0.3f,
                desc = "Одноразовая. Все игроки — на гоночную трассу, каждый за рулём. E — использовать подобранный бонус. Первый на финише — 20 сек. неуязвимости, последний — 20 сек. без стрельбы."
            },
            [AbilityType.BunnyHop] = new AbilityInfo
            {
                name = "Распрыжка", glyph = "^^", color = new Color(0.55f, 0.75f, 1f), cooldown = 40f, duration = 30f, weight = 0.8f,
                desc = "30 сек. распрыжки: держите пробел — прыжки сами собой, стрейф мышью в воздухе разгоняет всё сильнее."
            },
            [AbilityType.BombHead] = new AbilityInfo
            {
                name = "Камикадзе", glyph = "*!", color = new Color(1f, 0.35f, 0.1f), cooldown = 30f, duration = 8f, radius = 7f, weight = 0.6f,
                desc = "Вместо головы — бомба с горящим фитилём. Вы с воплем несётесь вперёд (мышь — рулить) и взрываетесь от первого же касания стены или врага."
            },
            [AbilityType.Pinhead] = new AbilityInfo
            {
                name = "Игольное ушко", glyph = "·", color = new Color(1f, 0.25f, 0.55f), cooldown = 32f, duration = 15f, weight = 0.65f,
                desc = "15 сек. у всех игроков микроскопические головы, и урон проходит ТОЛЬКО в голову."
            },
            [AbilityType.TopDown] = new AbilityInfo
            {
                name = "Вид сверху", glyph = "2D", color = new Color(0.2f, 0.92f, 1f), cooldown = 32f, duration = 16f, weight = 0.65f,
                desc = "16 сек. у всех вид сверху как в 2D-шутере: мышь крутит персонажа и целится, WASD — движение по экрану."
            },
            [AbilityType.BlackHole] = new AbilityInfo
            {
                name = "Чёрная дыра", glyph = "()", color = new Color(0.58f, 0.2f, 1f), cooldown = 24f, duration = 6.5f, radius = 9.5f, weight = 0.75f,
                desc = "Запускает чёрную дыру: 6.5 сек. затягивает ближайших врагов и предметы в вихрь и сжимает их."
            },
            [AbilityType.PortalBlink] = new AbilityInfo
            {
                name = "Зеркальный маяк", glyph = "<>", color = new Color(0.18f, 0.95f, 0.65f), cooldown = 16f, duration = 18f, weight = 0.85f,
                desc = "1-е нажатие [V] — бросить маяк (враги могут его сломать). 2-е [V] — мгновенный возврат, полная обойма и +30 HP."
            },
            [AbilityType.BounceZone] = new AbilityInfo
            {
                name = "Батутная сфера", glyph = "^o", color = new Color(1f, 0.72f, 0.15f), cooldown = 18f, duration = 10f, radius = 3.8f, weight = 0.85f,
                desc = "Ставит упругую сферу на 10 сек.: вас и союзников подбрасывает в небо, а врагов и гранаты отбивает как в пинболе."
            },
            [AbilityType.TimeDome] = new AbilityInfo
            {
                name = "Хроно-купол", glyph = "()", color = new Color(0.22f, 0.78f, 1f), cooldown = 22f, duration = 8.5f, radius = 6.2f, weight = 0.85f,
                desc = "Ставит купол времени на 8.5 сек.: враги, пули и предметы внутри замедляются в 4 раза, а вы ускоряетесь и лечитесь."
            },
            [AbilityType.OrbitalBeam] = new AbilityInfo
            {
                name = "Орбитальный луч", glyph = "||", color = new Color(1f, 0.62f, 0.14f), cooldown = 26f, duration = 3.6f, radius = 5.2f, weight = 0.75f,
                desc = "Наводит орбитальный удар в точку прицела: через 1.1 сек. с неба бьёт столб плазмы, сжигающий врагов и укрытия."
            },
            [AbilityType.ThunderDash] = new AbilityInfo
            {
                name = "Грозовой рывок", glyph = ">!", color = new Color(0.28f, 0.9f, 1f), cooldown = 13f, radius = 3.8f, weight = 0.9f,
                desc = "Мгновенный рывок молнией в любом направлении (даже вверх!). Бьёт током врагов по пути; убийство сбрасывает откат."
            },
            [AbilityType.Roulette] = new AbilityInfo
            {
                name = "Рулетка", glyph = "??", color = new Color(1f, 0.78f, 0.16f), cooldown = 15f, weight = 0.9f,
                desc = "Крутит случайную способность: при нажатии [V] выпадает и срабатывает случайная способность, а откат равен её перезарядке."
            },
            [AbilityType.PortalGun] = new AbilityInfo
            {
                name = "Порталы", glyph = "OO", color = new Color(0.18f, 0.72f, 1f), cooldown = 16f, weight = 0.9f,
                desc = "1-е нажатие [V] — синий портал, 2-е [V] — оранжевый (и перезарядка). Не мешает стрелять: видите сквозь порталы, пролетаете с сохранением импульса и стреляете через них!"
            },
        };

        public static AbilityInfo Get(AbilityType t) => map.TryGetValue(t, out var i) ? i : default;

        /// <summary>FartSmoke is a retired second version: it behaves exactly like FartBlind and never spawns.</summary>
        public static bool IsFart(AbilityType t) => t == AbilityType.FartBlind || t == AbilityType.FartSmoke;

        /// <summary>Weighted random ability for a pickup; trap returns a disguise of a real one.</summary>
        public static AbilityType RandomSpawn(out AbilityType shown)
        {
            bool skipCarRace = MatchManager.Instance && CarRace.UsedThisMatch;
            float total = 0f;
            foreach (var kv in map)
            {
                if (skipCarRace && kv.Key == AbilityType.CarRace) continue;
                total += kv.Value.weight;
            }
            float r = Random.value * total;
            AbilityType pick = AbilityType.Grapple;
            foreach (var kv in map)
            {
                if (skipCarRace && kv.Key == AbilityType.CarRace) continue;
                r -= kv.Value.weight;
                if (r <= 0f) { pick = kv.Key; break; }
            }
            shown = pick == AbilityType.ChickenTrap ? RandomDisguise() : pick;
            return pick;
        }

        public static AbilityType RandomDisguise()
        {
            var real = new[]
            {
                AbilityType.Grapple, AbilityType.Parry, AbilityType.ButtRocket, AbilityType.Invisibility, AbilityType.Phase, AbilityType.FartBlind,
                AbilityType.Swap, AbilityType.Shrink, AbilityType.BigHeads, AbilityType.Screamer,
                AbilityType.Confuse, AbilityType.Launch, AbilityType.TicTacToe, AbilityType.Build, AbilityType.BSOD, AbilityType.Spin, AbilityType.SkyArena,
                AbilityType.Rewind, AbilityType.Sidearm, AbilityType.Lag, AbilityType.EmptyMag, AbilityType.ShadowClones, AbilityType.LaserEyes, AbilityType.Hyperspeed,
                AbilityType.PingPong, AbilityType.KnifeFight, AbilityType.Brawl, AbilityType.CarRace, AbilityType.BunnyHop, AbilityType.BombHead,
                AbilityType.Pinhead, AbilityType.TopDown, AbilityType.BlackHole, AbilityType.PortalBlink, AbilityType.BounceZone,
                AbilityType.TimeDome, AbilityType.OrbitalBeam, AbilityType.ThunderDash, AbilityType.Roulette, AbilityType.PortalGun
            };
            return real[Random.Range(0, real.Length)];
        }

        public static readonly AbilityType[] RoulettePool = BuildRoulettePool();

        static AbilityType[] BuildRoulettePool()
        {
            var list = new List<AbilityType>(map.Count);
            foreach (var kv in map)
            {
                var k = kv.Key;
                if (k == AbilityType.None || k == AbilityType.Roulette || k == AbilityType.ChickenTrap
                    || k == AbilityType.FartSmoke || k == AbilityType.PortalBlink
                    || k == AbilityType.PortalGun || k == AbilityType.CarRace)
                    continue;
                list.Add(k);
            }
            return list.ToArray();
        }

        /// <summary>Weapon names that are not bullets (cannot be parried).</summary>
        public static bool IsBullet(string weapon)
            => !(weapon == "Граната" || weapon == "Нож" || weapon == "Меч" || weapon == "Ягодичная ракета" || weapon == "Рикошет" || weapon == "Лазерный взгляд" || weapon == "Газ" || weapon == TicTacToe.Weapon || weapon == PingPong.Weapon || weapon == Brawl.Weapon || weapon == BombHeadWeapon || weapon == BlackHoleWeapon || weapon == OrbitalBeamWeapon || weapon == ThunderDashWeapon || string.IsNullOrEmpty(weapon));

        /// <summary>Kill-feed weapon name of the kamikaze blast.</summary>
        public const string BombHeadWeapon = "Камикадзе";
        public const string BlackHoleWeapon = "Чёрная дыра";
        public const string OrbitalBeamWeapon = "Орбитальный луч";
        public const string ThunderDashWeapon = "Грозовой рывок";
    }
}
