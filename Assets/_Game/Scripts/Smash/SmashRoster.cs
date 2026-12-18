using System.Collections.Generic;
using UnityEngine;

namespace FPS.Smash
{
    /// <summary>
    /// Starter roster of 4 distinct platform fighters with tailored stats, proportions,
    /// and complete movesets (ground lights, aerials, heavies, 4 directional specials, ultimate).
    /// Designed to be easily expanded with more detailed custom fighters later.
    /// </summary>
    public static class SmashRoster
    {
        static FighterArchetype[] all;

        public static FighterArchetype[] All
        {
            get
            {
                if (all == null) Build();
                return all;
            }
        }

        public static FighterArchetype Get(FighterId id)
        {
            var list = All;
            int idx = (int)id;
            if (idx < 0 || idx >= list.Length) idx = 0;
            return list[idx];
        }

        static void Build()
        {
            all = new[]
            {
                BuildRonin(),
                BuildTitan(),
                BuildSpark(),
                BuildArcanus(),
                BuildPhantom(),
                BuildValkyrie(),
                BuildPyro(),
                BuildFrost(),
                BuildVector(),
                BuildChronos(),
                BuildBerserk(),
            };
        }

        // ================================================================== 1. RONIN (Cyber Samurai)

        static FighterArchetype BuildRonin()
        {
            var m = new List<MoveSpec>
            {
                // Ground Lights (3-hit flowing katana combo)
                new MoveSpec { id = MoveId.Jab1, displayName = "Быстрый разрез", anim = MoveAnimStyle.SlashHoriz, startup = 0.08f, active = 0.08f, recovery = 0.14f, cancelAt = 0.11f, damage = 48, shieldDamage = 20, hitstun = 0.28f, hitstop = 0.045f, kbX = 2.4f, kbY = 1.2f, selfVx = 2.2f, hitOffsetX = 1.05f, hitOffsetY = 1.05f, hitRadius = 0.85f, ultGain = 6f },
                new MoveSpec { id = MoveId.Jab2, displayName = "Обратный взмах", anim = MoveAnimStyle.SlashDiagUp, startup = 0.08f, active = 0.09f, recovery = 0.16f, cancelAt = 0.12f, damage = 56, shieldDamage = 24, hitstun = 0.32f, hitstop = 0.055f, kbX = 3.2f, kbY = 3.4f, selfVx = 3.0f, hitOffsetX = 1.15f, hitOffsetY = 1.1f, hitRadius = 0.92f, ultGain = 7f },
                new MoveSpec { id = MoveId.Jab3, displayName = "Финальный выпад", anim = MoveAnimStyle.SlashThrust, flags = MoveFlags.WallBounce, startup = 0.11f, active = 0.10f, recovery = 0.24f, damage = 84, shieldDamage = 34, hitstun = 0.44f, hitstop = 0.085f, kbX = 13.5f, kbY = 5.5f, selfVx = 5.5f, hitOffsetX = 1.35f, hitOffsetY = 1.05f, hitRadius = 0.95f, ultGain = 10f },
                new MoveSpec { id = MoveId.SideLight, displayName = "Скользящий клинок", anim = MoveAnimStyle.SlashThrust, startup = 0.10f, active = 0.10f, recovery = 0.18f, cancelAt = 0.16f, damage = 68, shieldDamage = 26, hitstun = 0.34f, hitstop = 0.06f, kbX = 7.2f, kbY = 3.2f, selfVx = 7.5f, hitOffsetX = 1.3f, hitOffsetY = 1.0f, hitRadius = 0.9f, ultGain = 8f },
                new MoveSpec { id = MoveId.UpLight, displayName = "Лунный подброс", anim = MoveAnimStyle.SlashDiagUp, flags = MoveFlags.Launcher, startup = 0.09f, active = 0.11f, recovery = 0.18f, cancelAt = 0.16f, damage = 64, shieldDamage = 24, hitstun = 0.46f, hitstop = 0.065f, kbX = 1.6f, kbY = 12.8f, hitOffsetX = 0.85f, hitOffsetY = 1.55f, hitRadius = 1.05f, ultGain = 8f },
                new MoveSpec { id = MoveId.DownLight, displayName = "Нижняя подсечка", anim = MoveAnimStyle.SlashDown, startup = 0.09f, active = 0.09f, recovery = 0.17f, cancelAt = 0.15f, damage = 58, shieldDamage = 22, hitstun = 0.38f, hitstop = 0.055f, kbX = 3.5f, kbY = 7.2f, selfVx = 3.2f, hitOffsetX = 1.15f, hitOffsetY = 0.42f, hitRadius = 0.85f, ultGain = 7f },

                // Aerials
                new MoveSpec { id = MoveId.NeutralAir, displayName = "Вихрь клинка", anim = MoveAnimStyle.SlashSpin, startup = 0.08f, active = 0.18f, recovery = 0.14f, damage = 62, shieldDamage = 24, hitstun = 0.32f, hitstop = 0.055f, kbX = 5.4f, kbY = 4.6f, hitOffsetX = 0.1f, hitOffsetY = 1.0f, hitRadius = 1.32f, multiHits = 2, ultGain = 8f },
                new MoveSpec { id = MoveId.ForwardAir, displayName = "Небесная дуга", anim = MoveAnimStyle.SlashHoriz, startup = 0.10f, active = 0.11f, recovery = 0.16f, damage = 78, shieldDamage = 30, hitstun = 0.38f, hitstop = 0.075f, kbX = 10.2f, kbY = 4.2f, hitOffsetX = 1.25f, hitOffsetY = 1.05f, hitRadius = 1.05f, ultGain = 9f },
                new MoveSpec { id = MoveId.UpAir, displayName = "Восходящий серп", anim = MoveAnimStyle.SlashDiagUp, flags = MoveFlags.Launcher, startup = 0.09f, active = 0.11f, recovery = 0.16f, damage = 74, shieldDamage = 26, hitstun = 0.40f, hitstop = 0.065f, kbX = 1.5f, kbY = 11.2f, hitOffsetX = 0.4f, hitOffsetY = 1.85f, hitRadius = 1.12f, ultGain = 9f },
                new MoveSpec { id = MoveId.DownAir, displayName = "Метеорный укол", anim = MoveAnimStyle.SlashDown, flags = MoveFlags.Spike | MoveFlags.GroundBounce, startup = 0.12f, active = 0.12f, recovery = 0.20f, damage = 86, shieldDamage = 34, hitstun = 0.44f, hitstop = 0.085f, kbX = 2.2f, kbY = -14.5f, selfVy = 3.2f, hitOffsetX = 0.45f, hitOffsetY = 0.25f, hitRadius = 1.0f, ultGain = 10f },

                // Heavies
                new MoveSpec { id = MoveId.NeutralHeavy, displayName = "Крестовой разрез", anim = MoveAnimStyle.SlashHoriz, flags = MoveFlags.WallBounce, startup = 0.20f, active = 0.12f, recovery = 0.26f, damage = 128, shieldDamage = 52, hitstun = 0.50f, hitstop = 0.11f, kbX = 16.5f, kbY = 5.5f, selfVx = 4.5f, hitOffsetX = 1.45f, hitOffsetY = 1.1f, hitRadius = 1.15f, ultGain = 14f },
                new MoveSpec { id = MoveId.SideHeavy, displayName = "Пронзающий выпад", anim = MoveAnimStyle.SlashThrust, flags = MoveFlags.WallBounce, startup = 0.22f, active = 0.12f, recovery = 0.28f, damage = 136, shieldDamage = 58, hitstun = 0.52f, hitstop = 0.115f, kbX = 18.5f, kbY = 4.8f, selfVx = 10.5f, hitOffsetX = 1.65f, hitOffsetY = 1.05f, hitRadius = 1.05f, ultGain = 15f },
                new MoveSpec { id = MoveId.UpHeavy, displayName = "Драконий взлёт", anim = MoveAnimStyle.SlashDiagUp, flags = MoveFlags.Launcher, startup = 0.17f, active = 0.13f, recovery = 0.26f, damage = 122, shieldDamage = 46, hitstun = 0.54f, hitstop = 0.105f, kbX = 2.4f, kbY = 17.0f, selfVy = 4.5f, hitOffsetX = 0.85f, hitOffsetY = 1.75f, hitRadius = 1.25f, ultGain = 14f },
                new MoveSpec { id = MoveId.DownHeavy, displayName = "Круговой раскол", anim = MoveAnimStyle.SlashSpin, flags = MoveFlags.GroundBounce, startup = 0.18f, active = 0.13f, recovery = 0.26f, damage = 118, shieldDamage = 48, hitstun = 0.46f, hitstop = 0.10f, kbX = 11.0f, kbY = 9.5f, hitOffsetX = 0.0f, hitOffsetY = 0.65f, hitRadius = 1.55f, ultGain = 13f },

                // Specials
                new MoveSpec { id = MoveId.SpecNeutral, displayName = "Энерго-серп", anim = MoveAnimStyle.SlashHoriz, flags = MoveFlags.Projectile, startup = 0.16f, active = 0.08f, recovery = 0.22f, damage = 78, shieldDamage = 28, hitstun = 0.34f, hitstop = 0.06f, kbX = 8.5f, kbY = 4.0f, hitOffsetX = 1.1f, hitOffsetY = 1.1f, projSpeed = 20f, projLife = 1.35f, projRadius = 0.62f, cooldown = 1.1f, ultGain = 9f },
                new MoveSpec { id = MoveId.SpecSide, displayName = "Иай-рывок", anim = MoveAnimStyle.SlashThrust, flags = MoveFlags.DashThrough | MoveFlags.WallBounce, startup = 0.14f, active = 0.18f, recovery = 0.22f, damage = 105, shieldDamage = 40, hitstun = 0.48f, hitstop = 0.095f, kbX = 14.0f, kbY = 6.2f, selfVx = 24.0f, hitOffsetX = 1.0f, hitOffsetY = 1.0f, hitRadius = 1.15f, cooldown = 1.8f, ultGain = 12f },
                new MoveSpec { id = MoveId.SpecUp, displayName = "Вихрь клинков", anim = MoveAnimStyle.SlashSpin, flags = MoveFlags.Launcher, startup = 0.10f, active = 0.28f, recovery = 0.24f, damage = 96, shieldDamage = 32, hitstun = 0.42f, hitstop = 0.06f, kbX = 4.5f, kbY = 14.5f, selfVx = 3.2f, selfVy = 17.5f, hitOffsetX = 0.35f, hitOffsetY = 1.15f, hitRadius = 1.35f, multiHits = 3, cooldown = 1.5f, ultGain = 11f },
                new MoveSpec { id = MoveId.SpecDown, displayName = "Стойка парирования", anim = MoveAnimStyle.CounterPose, flags = MoveFlags.Counter | MoveFlags.WallBounce, startup = 0.06f, active = 0.36f, recovery = 0.22f, damage = 135, shieldDamage = 55, hitstun = 0.56f, hitstop = 0.13f, kbX = 16.5f, kbY = 8.0f, hitOffsetX = 1.2f, hitOffsetY = 1.05f, hitRadius = 1.75f, cooldown = 2.4f, ultGain = 16f },

                // Ultimate
                new MoveSpec { id = MoveId.Ultimate, displayName = "ШКВАЛ КЛИНКОВ", anim = MoveAnimStyle.UltimateRush, flags = MoveFlags.Ultimate | MoveFlags.InvulnerableActive | MoveFlags.DashThrough | MoveFlags.WallBounce, startup = 0.24f, active = 0.56f, recovery = 0.24f, damage = 240, shieldDamage = 120, hitstun = 0.72f, hitstop = 0.14f, kbX = 21.0f, kbY = 11.5f, selfVx = 28.0f, hitOffsetX = 0.9f, hitOffsetY = 1.1f, hitRadius = 2.4f, multiHits = 5, ultGain = 0f },
            };

            return new FighterArchetype
            {
                id = FighterId.Ronin,
                name = "ИНКВИЗИТОР",
                title = "Охотник на ведьм",
                archetypeTag = "КЛЕЙМОР · КАЗНЬ",
                description = "Беспощадный охотник Инквизиции с окровавленным клеймором. Мастер быстрых рассечений, рывков сквозь еретиков и священных парирований.",
                moveHints = new[]
                {
                    "Спец (Нейтрал): Кровавый серп — дальний тушевой разрез",
                    "Спец (Вбок): Рывок кары — молниеносный прорыв сквозь врага",
                    "Спец (Вверх): Вихрь клеймора — восходящий 3-ударный подброс",
                    "Спец (Вниз): Священное парирование — отражает удар смертельной контратакой",
                    "Ульта [R/F]: СУД ИНКВИЗИЦИИ — кровавый шквал крестовых разрезов",
                },
                weapon = WeaponKind.Katana,
                primaryColor = new Color(0.10f, 0.09f, 0.11f),
                secondaryColor = new Color(0.68f, 0.10f, 0.10f),
                accentColor = new Color(0.88f, 0.14f, 0.10f),
                skinColor = new Color(0.92f, 0.78f, 0.68f),
                heightScale = 1.03f,
                widthScale = 0.94f,
                limbThickness = 0.92f,
                headScale = 0.98f,
                hasScarf = true,
                maxHp = 1000f,
                runSpeed = 11.4f,
                accel = 86f,
                airSpeed = 9.0f,
                airAccel = 52f,
                jumpVel = 15.6f,
                doubleJumpVel = 14.4f,
                maxJumps = 2,
                gravity = 38f,
                fastFallGravity = 66f,
                weight = 0.96f,
                statSpeed = 9,
                statPower = 7,
                statCombo = 9,
                statDefense = 6,
                moves = m.ToArray(),
            };
        }

        // ================================================================== 2. TITAN (Jet Hammer Juggernaut - Balanced)

        static FighterArchetype BuildTitan()
        {
            var m = new List<MoveSpec>
            {
                // Ground Lights (balanced heavy hitter, slightly slower whiff recovery)
                new MoveSpec { id = MoveId.Jab1, displayName = "Удар локтем", anim = MoveAnimStyle.PunchQuick, startup = 0.12f, active = 0.09f, recovery = 0.19f, cancelAt = 0.16f, damage = 54, shieldDamage = 26, hitstun = 0.32f, hitstop = 0.06f, kbX = 3.4f, kbY = 1.4f, selfVx = 1.8f, hitOffsetX = 1.0f, hitOffsetY = 1.15f, hitRadius = 0.88f, ultGain = 6.5f },
                new MoveSpec { id = MoveId.Jab2, displayName = "Размах молотом", anim = MoveAnimStyle.HammerSwing, startup = 0.14f, active = 0.10f, recovery = 0.22f, cancelAt = 0.20f, damage = 68, shieldDamage = 32, hitstun = 0.36f, hitstop = 0.075f, kbX = 4.8f, kbY = 3.8f, selfVx = 2.4f, hitOffsetX = 1.25f, hitOffsetY = 1.15f, hitRadius = 1.05f, ultGain = 8f },
                new MoveSpec { id = MoveId.Jab3, displayName = "Сокрушение", anim = MoveAnimStyle.HammerOverhead, flags = MoveFlags.GroundBounce | MoveFlags.SuperArmor, startup = 0.19f, active = 0.11f, recovery = 0.32f, damage = 94, shieldDamage = 46, hitstun = 0.44f, hitstop = 0.10f, kbX = 13.5f, kbY = 6.2f, selfVx = 3.4f, hitOffsetX = 1.38f, hitOffsetY = 1.0f, hitRadius = 1.12f, ultGain = 10.5f },
                new MoveSpec { id = MoveId.SideLight, displayName = "Толчок молотом", anim = MoveAnimStyle.HammerSwing, flags = MoveFlags.WallBounce, startup = 0.16f, active = 0.10f, recovery = 0.24f, cancelAt = 0.22f, damage = 72, shieldDamage = 34, hitstun = 0.36f, hitstop = 0.075f, kbX = 11.2f, kbY = 3.6f, selfVx = 4.4f, hitOffsetX = 1.35f, hitOffsetY = 1.1f, hitRadius = 1.06f, ultGain = 9f },
                new MoveSpec { id = MoveId.UpLight, displayName = "Подъём кузнеца", anim = MoveAnimStyle.HammerUpper, flags = MoveFlags.Launcher, startup = 0.15f, active = 0.11f, recovery = 0.24f, cancelAt = 0.22f, damage = 68, shieldDamage = 30, hitstun = 0.44f, hitstop = 0.075f, kbX = 1.8f, kbY = 13.0f, hitOffsetX = 0.92f, hitOffsetY = 1.60f, hitRadius = 1.12f, ultGain = 8.5f },
                new MoveSpec { id = MoveId.DownLight, displayName = "Низкий снос", anim = MoveAnimStyle.HammerSlam, startup = 0.15f, active = 0.10f, recovery = 0.23f, cancelAt = 0.20f, damage = 64, shieldDamage = 30, hitstun = 0.38f, hitstop = 0.07f, kbX = 5.6f, kbY = 7.0f, hitOffsetX = 1.25f, hitOffsetY = 0.55f, hitRadius = 1.05f, ultGain = 8f },

                // Aerials
                new MoveSpec { id = MoveId.NeutralAir, displayName = "Стальной таран", anim = MoveAnimStyle.HammerSpin, startup = 0.13f, active = 0.18f, recovery = 0.20f, damage = 68, shieldDamage = 30, hitstun = 0.32f, hitstop = 0.07f, kbX = 7.4f, kbY = 4.8f, hitOffsetX = 0.15f, hitOffsetY = 1.05f, hitRadius = 1.35f, ultGain = 8.5f },
                new MoveSpec { id = MoveId.ForwardAir, displayName = "Реактивный замах", anim = MoveAnimStyle.HammerOverhead, flags = MoveFlags.WallBounce, startup = 0.17f, active = 0.11f, recovery = 0.25f, damage = 92, shieldDamage = 40, hitstun = 0.42f, hitstop = 0.095f, kbX = 13.5f, kbY = 4.0f, hitOffsetX = 1.35f, hitOffsetY = 1.15f, hitRadius = 1.15f, ultGain = 10.5f },
                new MoveSpec { id = MoveId.UpAir, displayName = "Купол титана", anim = MoveAnimStyle.HammerUpper, flags = MoveFlags.Launcher, startup = 0.15f, active = 0.11f, recovery = 0.23f, damage = 78, shieldDamage = 34, hitstun = 0.40f, hitstop = 0.08f, kbX = 1.8f, kbY = 12.2f, hitOffsetX = 0.3f, hitOffsetY = 1.90f, hitRadius = 1.22f, ultGain = 9.5f },
                new MoveSpec { id = MoveId.DownAir, displayName = "Молот-наковальня", anim = MoveAnimStyle.HammerSlam, flags = MoveFlags.Spike | MoveFlags.GroundBounce, startup = 0.18f, active = 0.12f, recovery = 0.28f, damage = 96, shieldDamage = 46, hitstun = 0.46f, hitstop = 0.105f, kbX = 2.6f, kbY = -15.5f, selfVy = 1.8f, hitOffsetX = 0.55f, hitOffsetY = 0.25f, hitRadius = 1.18f, ultGain = 11f },

                // Heavies (Super Armor retained on core heavies, trimmed dmg + longer recovery)
                new MoveSpec { id = MoveId.NeutralHeavy, displayName = "Реактивный молот", anim = MoveAnimStyle.HammerOverhead, flags = MoveFlags.SuperArmor | MoveFlags.WallBounce | MoveFlags.GroundBounce, startup = 0.29f, active = 0.13f, recovery = 0.36f, damage = 138, shieldDamage = 64, hitstun = 0.52f, hitstop = 0.12f, kbX = 18.0f, kbY = 7.2f, selfVx = 4.6f, hitOffsetX = 1.52f, hitOffsetY = 1.15f, hitRadius = 1.30f, ultGain = 14f },
                new MoveSpec { id = MoveId.SideHeavy, displayName = "Пролом брони", anim = MoveAnimStyle.HammerSwing, flags = MoveFlags.SuperArmor | MoveFlags.WallBounce, startup = 0.30f, active = 0.13f, recovery = 0.37f, damage = 144, shieldDamage = 70, hitstun = 0.54f, hitstop = 0.125f, kbX = 19.5f, kbY = 5.4f, selfVx = 7.2f, hitOffsetX = 1.65f, hitOffsetY = 1.1f, hitRadius = 1.28f, ultGain = 14.5f },
                new MoveSpec { id = MoveId.UpHeavy, displayName = "Небесный выброс", anim = MoveAnimStyle.HammerUpper, flags = MoveFlags.SuperArmor | MoveFlags.Launcher, startup = 0.25f, active = 0.13f, recovery = 0.34f, damage = 128, shieldDamage = 54, hitstun = 0.52f, hitstop = 0.115f, kbX = 2.6f, kbY = 17.2f, selfVy = 3.0f, hitOffsetX = 0.90f, hitOffsetY = 1.80f, hitRadius = 1.35f, ultGain = 13.5f },
                new MoveSpec { id = MoveId.DownHeavy, displayName = "Землетрясение", anim = MoveAnimStyle.HammerSlam, flags = MoveFlags.SuperArmor | MoveFlags.GroundBounce | MoveFlags.ShockwaveGround, startup = 0.27f, active = 0.14f, recovery = 0.36f, damage = 126, shieldDamage = 60, hitstun = 0.48f, hitstop = 0.12f, kbX = 10.5f, kbY = 11.0f, hitOffsetX = 0.2f, hitOffsetY = 0.5f, hitRadius = 1.95f, ultGain = 13.5f },

                // Specials (balanced cooldowns & damage)
                new MoveSpec { id = MoveId.SpecNeutral, displayName = "Ураган молота", anim = MoveAnimStyle.HammerSpin, flags = MoveFlags.WallBounce, startup = 0.19f, active = 0.34f, recovery = 0.28f, damage = 112, shieldDamage = 44, hitstun = 0.44f, hitstop = 0.075f, kbX = 13.8f, kbY = 6.5f, selfVx = 4.6f, hitOffsetX = 0.2f, hitOffsetY = 1.1f, hitRadius = 1.60f, multiHits = 3, cooldown = 2.1f, ultGain = 12f },
                new MoveSpec { id = MoveId.SpecSide, displayName = "Реактивный таран", anim = MoveAnimStyle.HammerSwing, flags = MoveFlags.SuperArmor | MoveFlags.WallBounce, startup = 0.21f, active = 0.24f, recovery = 0.30f, damage = 116, shieldDamage = 56, hitstun = 0.48f, hitstop = 0.105f, kbX = 17.0f, kbY = 5.8f, selfVx = 18.0f, hitOffsetX = 1.12f, hitOffsetY = 1.1f, hitRadius = 1.22f, cooldown = 2.3f, ultGain = 12f },
                new MoveSpec { id = MoveId.SpecUp, displayName = "Реактивный взлёт", anim = MoveAnimStyle.HammerUpper, flags = MoveFlags.SuperArmor | MoveFlags.Launcher, startup = 0.15f, active = 0.28f, recovery = 0.28f, damage = 98, shieldDamage = 38, hitstun = 0.44f, hitstop = 0.085f, kbX = 5.4f, kbY = 14.0f, selfVx = 3.5f, selfVy = 16.8f, hitOffsetX = 0.45f, hitOffsetY = 1.3f, hitRadius = 1.35f, cooldown = 2.0f, ultGain = 10.5f },
                new MoveSpec { id = MoveId.SpecDown, displayName = "Ударная волна", anim = MoveAnimStyle.HammerSlam, flags = MoveFlags.SuperArmor | MoveFlags.ShockwaveGround | MoveFlags.GroundBounce, startup = 0.25f, active = 0.15f, recovery = 0.32f, damage = 108, shieldDamage = 54, hitstun = 0.50f, hitstop = 0.105f, kbX = 6.8f, kbY = 12.6f, selfVy = -13.5f, hitOffsetX = 0.0f, hitOffsetY = 0.45f, hitRadius = 2.35f, cooldown = 2.5f, ultGain = 12f },

                // Ultimate (balanced radius & damage)
                new MoveSpec { id = MoveId.Ultimate, displayName = "СЕЙСМИЧЕСКИЙ РАЗЛОМ", anim = MoveAnimStyle.UltimateMeteor, flags = MoveFlags.Ultimate | MoveFlags.InvulnerableActive | MoveFlags.ShockwaveGround | MoveFlags.GroundBounce | MoveFlags.WallBounce, startup = 0.36f, active = 0.40f, recovery = 0.36f, damage = 235, shieldDamage = 125, hitstun = 0.68f, hitstop = 0.14f, kbX = 19.5f, kbY = 14.5f, selfVy = 11.5f, hitOffsetX = 0.2f, hitOffsetY = 0.9f, hitRadius = 3.5f, multiHits = 3, ultGain = 0f },
            };

            return new FighterArchetype
            {
                id = FighterId.Titan,
                name = "ПАЛАЧ",
                title = "Каратель Инквизиции",
                archetypeTag = "МОЛОТ-КАДИЛО · БРОНЯ",
                description = "Чудовищный закованный в цепи палач с раскалённым молотом-кадилом. Выдерживает удары броней и вбивает жертв в каменные стены собора.",
                moveHints = new[]
                {
                    "Спец (Нейтрал): Вихрь цепей — 3-ударное круговое сокрушение",
                    "Спец (Вбок): Таран палача — ломает блок и швыряет в стену",
                    "Спец (Вверх): Прыжок кары — сокрушительный взлёт с молотом",
                    "Спец (Вниз): Сотрясение плит — ломает камень и подбрасывает врагов",
                    "Ульта [R/F]: МОЛОТ ИНКВИЗИЦИИ — огненная казнь по площади",
                },
                weapon = WeaponKind.JetHammer,
                primaryColor = new Color(0.18f, 0.16f, 0.17f),
                secondaryColor = new Color(0.76f, 0.16f, 0.08f),
                accentColor = new Color(0.95f, 0.50f, 0.12f),
                skinColor = new Color(0.84f, 0.68f, 0.56f),
                heightScale = 1.15f,
                widthScale = 1.24f,
                limbThickness = 1.26f,
                headScale = 0.96f,
                hasPauldrons = true,
                maxHp = 1120f,
                runSpeed = 8.1f,
                accel = 58f,
                airSpeed = 6.4f,
                airAccel = 34f,
                jumpVel = 14.0f,
                doubleJumpVel = 12.8f,
                maxJumps = 2,
                gravity = 43f,
                fastFallGravity = 72f,
                weight = 1.20f,
                statSpeed = 4,
                statPower = 9,
                statCombo = 5,
                statDefense = 9,
                moves = m.ToArray(),
            };
        }

        // ================================================================== 3. SPARK (Lightning Brawler)

        static FighterArchetype BuildSpark()
        {
            var m = new List<MoveSpec>
            {
                // Ground Lights (Blazing fast 3-hit martial arts combo)
                new MoveSpec { id = MoveId.Jab1, displayName = "Вспышка-джеб", anim = MoveAnimStyle.PunchQuick, startup = 0.055f, active = 0.07f, recovery = 0.11f, cancelAt = 0.085f, damage = 38, shieldDamage = 16, hitstun = 0.26f, hitstop = 0.038f, kbX = 1.8f, kbY = 1.0f, selfVx = 2.6f, hitOffsetX = 0.85f, hitOffsetY = 1.05f, hitRadius = 0.78f, ultGain = 5.5f },
                new MoveSpec { id = MoveId.Jab2, displayName = "Хук-разряд", anim = MoveAnimStyle.PunchHook, startup = 0.06f, active = 0.075f, recovery = 0.12f, cancelAt = 0.095f, damage = 46, shieldDamage = 20, hitstun = 0.30f, hitstop = 0.045f, kbX = 2.5f, kbY = 2.8f, selfVx = 3.2f, hitOffsetX = 0.92f, hitOffsetY = 1.08f, hitRadius = 0.82f, ultGain = 6.5f },
                new MoveSpec { id = MoveId.Jab3, displayName = "Удар с разворота", anim = MoveAnimStyle.KickSpin, flags = MoveFlags.WallBounce, startup = 0.09f, active = 0.09f, recovery = 0.19f, damage = 76, shieldDamage = 30, hitstun = 0.42f, hitstop = 0.075f, kbX = 12.8f, kbY = 5.2f, selfVx = 5.0f, hitOffsetX = 1.15f, hitOffsetY = 1.08f, hitRadius = 0.92f, ultGain = 9f },
                new MoveSpec { id = MoveId.SideLight, displayName = "Электро-пинок", anim = MoveAnimStyle.KickFront, startup = 0.075f, active = 0.09f, recovery = 0.15f, cancelAt = 0.13f, damage = 58, shieldDamage = 24, hitstun = 0.34f, hitstop = 0.055f, kbX = 6.8f, kbY = 3.2f, selfVx = 7.2f, hitOffsetX = 1.1f, hitOffsetY = 1.0f, hitRadius = 0.86f, ultGain = 7.5f },
                new MoveSpec { id = MoveId.UpLight, displayName = "Искра-апперкот", anim = MoveAnimStyle.Uppercut, flags = MoveFlags.Launcher, startup = 0.07f, active = 0.09f, recovery = 0.15f, cancelAt = 0.13f, damage = 56, shieldDamage = 22, hitstun = 0.45f, hitstop = 0.06f, kbX = 1.5f, kbY = 13.5f, selfVy = 3.8f, hitOffsetX = 0.65f, hitOffsetY = 1.45f, hitRadius = 0.95f, ultGain = 8f },
                new MoveSpec { id = MoveId.DownLight, displayName = "Подкат-подсечка", anim = MoveAnimStyle.KickSweep, startup = 0.075f, active = 0.09f, recovery = 0.15f, cancelAt = 0.13f, damage = 52, shieldDamage = 20, hitstun = 0.38f, hitstop = 0.05f, kbX = 2.8f, kbY = 8.4f, selfVx = 6.5f, hitOffsetX = 1.0f, hitOffsetY = 0.38f, hitRadius = 0.84f, ultGain = 7f },

                // Aerials (Combo heaven!)
                new MoveSpec { id = MoveId.NeutralAir, displayName = "Электро-колесо", anim = MoveAnimStyle.KickSpin, startup = 0.06f, active = 0.16f, recovery = 0.12f, damage = 56, shieldDamage = 20, hitstun = 0.34f, hitstop = 0.048f, kbX = 4.6f, kbY = 4.8f, hitOffsetX = 0.1f, hitOffsetY = 0.95f, hitRadius = 1.15f, multiHits = 2, ultGain = 7.5f },
                new MoveSpec { id = MoveId.ForwardAir, displayName = "Колено-молния", anim = MoveAnimStyle.KickFront, flags = MoveFlags.WallBounce, startup = 0.08f, active = 0.10f, recovery = 0.14f, damage = 78, shieldDamage = 30, hitstun = 0.40f, hitstop = 0.08f, kbX = 12.2f, kbY = 3.8f, selfVx = 4.0f, hitOffsetX = 1.05f, hitOffsetY = 1.0f, hitRadius = 0.92f, ultGain = 9f },
                new MoveSpec { id = MoveId.UpAir, displayName = "Двойной флип-кик", anim = MoveAnimStyle.KickSpin, flags = MoveFlags.Launcher, startup = 0.07f, active = 0.12f, recovery = 0.14f, damage = 68, shieldDamage = 24, hitstun = 0.40f, hitstop = 0.06f, kbX = 1.2f, kbY = 11.8f, hitOffsetX = 0.25f, hitOffsetY = 1.65f, hitRadius = 1.05f, multiHits = 2, ultGain = 8.5f },
                new MoveSpec { id = MoveId.DownAir, displayName = "Пятка-молния", anim = MoveAnimStyle.KickDive, flags = MoveFlags.Spike | MoveFlags.GroundBounce, startup = 0.09f, active = 0.14f, recovery = 0.16f, damage = 78, shieldDamage = 30, hitstun = 0.42f, hitstop = 0.08f, kbX = 3.5f, kbY = -14.0f, selfVx = 6.0f, selfVy = -11.0f, hitOffsetX = 0.45f, hitOffsetY = 0.3f, hitRadius = 0.95f, ultGain = 9.5f },

                // Heavies
                new MoveSpec { id = MoveId.NeutralHeavy, displayName = "Разряд-кулак", anim = MoveAnimStyle.PunchHook, flags = MoveFlags.WallBounce, startup = 0.16f, active = 0.10f, recovery = 0.22f, damage = 114, shieldDamage = 46, hitstun = 0.48f, hitstop = 0.10f, kbX = 16.5f, kbY = 5.0f, selfVx = 6.5f, hitOffsetX = 1.15f, hitOffsetY = 1.05f, hitRadius = 1.02f, ultGain = 13f },
                new MoveSpec { id = MoveId.SideHeavy, displayName = "Пробивной вертушка", anim = MoveAnimStyle.KickSpin, flags = MoveFlags.WallBounce, startup = 0.17f, active = 0.11f, recovery = 0.23f, damage = 120, shieldDamage = 48, hitstun = 0.50f, hitstop = 0.105f, kbX = 18.0f, kbY = 5.5f, selfVx = 9.0f, hitOffsetX = 1.25f, hitOffsetY = 1.08f, hitRadius = 1.05f, ultGain = 13f },
                new MoveSpec { id = MoveId.UpHeavy, displayName = "Громовой апперкот", anim = MoveAnimStyle.Uppercut, flags = MoveFlags.Launcher, startup = 0.14f, active = 0.12f, recovery = 0.22f, damage = 112, shieldDamage = 42, hitstun = 0.52f, hitstop = 0.10f, kbX = 2.0f, kbY = 17.5f, selfVy = 7.0f, hitOffsetX = 0.7f, hitOffsetY = 1.65f, hitRadius = 1.12f, ultGain = 13f },
                new MoveSpec { id = MoveId.DownHeavy, displayName = "Электро-шпагат", anim = MoveAnimStyle.KickSweep, flags = MoveFlags.GroundBounce, startup = 0.15f, active = 0.11f, recovery = 0.22f, damage = 108, shieldDamage = 42, hitstun = 0.46f, hitstop = 0.095f, kbX = 10.0f, kbY = 10.5f, hitOffsetX = 0.0f, hitOffsetY = 0.5f, hitRadius = 1.45f, ultGain = 12f },

                // Specials
                new MoveSpec { id = MoveId.SpecNeutral, displayName = "Шквал кулаков", anim = MoveAnimStyle.PunchQuick, startup = 0.08f, active = 0.34f, recovery = 0.18f, damage = 96, shieldDamage = 36, hitstun = 0.40f, hitstop = 0.04f, kbX = 9.0f, kbY = 4.5f, selfVx = 3.5f, hitOffsetX = 1.05f, hitOffsetY = 1.05f, hitRadius = 1.05f, multiHits = 5, cooldown = 1.3f, ultGain = 12f },
                new MoveSpec { id = MoveId.SpecSide, displayName = "Летящий удар ногой", anim = MoveAnimStyle.KickFront, flags = MoveFlags.WallBounce, startup = 0.10f, active = 0.22f, recovery = 0.18f, damage = 98, shieldDamage = 38, hitstun = 0.44f, hitstop = 0.09f, kbX = 15.5f, kbY = 5.0f, selfVx = 23.0f, selfVy = 2.2f, hitOffsetX = 1.05f, hitOffsetY = 1.0f, hitRadius = 1.0f, cooldown = 1.4f, ultGain = 11f },
                new MoveSpec { id = MoveId.SpecUp, displayName = "Спираль молнии", anim = MoveAnimStyle.Uppercut, flags = MoveFlags.Launcher, startup = 0.08f, active = 0.26f, recovery = 0.20f, damage = 94, shieldDamage = 34, hitstun = 0.46f, hitstop = 0.075f, kbX = 3.8f, kbY = 16.0f, selfVx = 4.5f, selfVy = 18.8f, hitOffsetX = 0.55f, hitOffsetY = 1.35f, hitRadius = 1.15f, multiHits = 3, cooldown = 1.3f, ultGain = 11f },
                new MoveSpec { id = MoveId.SpecDown, displayName = "Пике-кометa", anim = MoveAnimStyle.KickDive, flags = MoveFlags.GroundBounce | MoveFlags.Spike, startup = 0.10f, active = 0.24f, recovery = 0.18f, damage = 92, shieldDamage = 36, hitstun = 0.44f, hitstop = 0.085f, kbX = 7.5f, kbY = -12.0f, selfVx = 12.5f, selfVy = -19.0f, hitOffsetX = 0.6f, hitOffsetY = 0.5f, hitRadius = 1.08f, cooldown = 1.3f, ultGain = 11f },

                // Ultimate
                new MoveSpec { id = MoveId.Ultimate, displayName = "ГРОЗОВОЙ ШТОРМ", anim = MoveAnimStyle.UltimateStorm, flags = MoveFlags.Ultimate | MoveFlags.InvulnerableActive | MoveFlags.WallBounce, startup = 0.20f, active = 0.60f, recovery = 0.22f, damage = 230, shieldDamage = 115, hitstun = 0.70f, hitstop = 0.13f, kbX = 19.5f, kbY = 13.5f, selfVx = 24.0f, selfVy = 6.0f, hitOffsetX = 0.5f, hitOffsetY = 1.1f, hitRadius = 2.6f, multiHits = 6, ultGain = 0f },
            };

            return new FighterArchetype
            {
                id = FighterId.Spark,
                name = "ОБОРОТЕНЬ",
                title = "Кровавый зверь в цепях",
                archetypeTag = "КОГТИ · 3 ПРЫЖКА",
                description = "Сорвавшийся с инквизиторских цепей проклятый зверь. Сверхбыстрые серии когтей, тройной звериный прыжок и хищные наскоки с воздуха.",
                moveHints = new[]
                {
                    "Спец (Нейтрал): Шквал когтей — 5-ударная кровавая серия",
                    "Спец (Вбок): Хищный бросок — стремительный наскок через арену",
                    "Спец (Вверх): Спираль зверя — 3-ударный восходящий выпад когтями",
                    "Спец (Вниз): Пике хищника — резкий удар когтями с воздуха в камень",
                    "Ульта [R/F]: КРОВАВАЯ ЛУНА — звериный шквал рвущих ударов",
                },
                weapon = WeaponKind.ShockGauntlets,
                primaryColor = new Color(0.14f, 0.11f, 0.11f),
                secondaryColor = new Color(0.74f, 0.14f, 0.10f),
                accentColor = new Color(0.92f, 0.42f, 0.14f),
                skinColor = new Color(0.32f, 0.28f, 0.27f),
                heightScale = 0.92f,
                widthScale = 0.88f,
                limbThickness = 0.88f,
                headScale = 1.02f,
                hasRibbons = true,
                maxHp = 920f,
                runSpeed = 13.0f,
                accel = 102f,
                airSpeed = 10.4f,
                airAccel = 66f,
                jumpVel = 16.0f,
                doubleJumpVel = 14.8f,
                maxJumps = 3,
                gravity = 36f,
                fastFallGravity = 64f,
                weight = 0.86f,
                statSpeed = 10,
                statPower = 6,
                statCombo = 10,
                statDefense = 5,
                moves = m.ToArray(),
            };
        }

        // ================================================================== 4. ARCANUS (Battle Technomage)

        static FighterArchetype BuildArcanus()
        {
            var m = new List<MoveSpec>
            {
                // Ground Lights
                new MoveSpec { id = MoveId.Jab1, displayName = "Искра посоха", anim = MoveAnimStyle.StaffCast, startup = 0.09f, active = 0.08f, recovery = 0.14f, cancelAt = 0.12f, damage = 44, shieldDamage = 18, hitstun = 0.28f, hitstop = 0.045f, kbX = 2.6f, kbY = 1.5f, hitOffsetX = 1.15f, hitOffsetY = 1.1f, hitRadius = 0.88f, ultGain = 6f },
                new MoveSpec { id = MoveId.Jab2, displayName = "Рунический всплеск", anim = MoveAnimStyle.StaffWave, startup = 0.09f, active = 0.09f, recovery = 0.16f, cancelAt = 0.13f, damage = 54, shieldDamage = 24, hitstun = 0.34f, hitstop = 0.055f, kbX = 4.2f, kbY = 3.8f, hitOffsetX = 1.35f, hitOffsetY = 1.12f, hitRadius = 0.96f, ultGain = 7f },
                new MoveSpec { id = MoveId.Jab3, displayName = "Отброс эфира", anim = MoveAnimStyle.StaffNova, flags = MoveFlags.WallBounce, startup = 0.12f, active = 0.10f, recovery = 0.22f, damage = 80, shieldDamage = 34, hitstun = 0.44f, hitstop = 0.085f, kbX = 14.0f, kbY = 6.0f, hitOffsetX = 1.45f, hitOffsetY = 1.1f, hitRadius = 1.15f, ultGain = 10f },
                new MoveSpec { id = MoveId.SideLight, displayName = "Копьё маны", anim = MoveAnimStyle.StaffCast, startup = 0.10f, active = 0.10f, recovery = 0.18f, cancelAt = 0.16f, damage = 66, shieldDamage = 26, hitstun = 0.36f, hitstop = 0.06f, kbX = 8.4f, kbY = 3.2f, selfVx = 3.0f, hitOffsetX = 1.5f, hitOffsetY = 1.08f, hitRadius = 0.95f, ultGain = 8f },
                new MoveSpec { id = MoveId.UpLight, displayName = "Столб арканы", anim = MoveAnimStyle.StaffWave, flags = MoveFlags.Launcher, startup = 0.10f, active = 0.11f, recovery = 0.19f, cancelAt = 0.17f, damage = 66, shieldDamage = 26, hitstun = 0.48f, hitstop = 0.068f, kbX = 1.5f, kbY = 13.8f, hitOffsetX = 0.7f, hitOffsetY = 1.75f, hitRadius = 1.15f, ultGain = 8.5f },
                new MoveSpec { id = MoveId.DownLight, displayName = "Нижняя руна", anim = MoveAnimStyle.StaffNova, startup = 0.10f, active = 0.10f, recovery = 0.18f, cancelAt = 0.16f, damage = 60, shieldDamage = 24, hitstun = 0.40f, hitstop = 0.06f, kbX = 4.0f, kbY = 8.6f, hitOffsetX = 1.2f, hitOffsetY = 0.45f, hitRadius = 1.05f, ultGain = 7.5f },

                // Aerials
                new MoveSpec { id = MoveId.NeutralAir, displayName = "Орбита сфер", anim = MoveAnimStyle.StaffNova, startup = 0.09f, active = 0.18f, recovery = 0.14f, damage = 64, shieldDamage = 24, hitstun = 0.34f, hitstop = 0.055f, kbX = 6.2f, kbY = 5.2f, hitOffsetX = 0.0f, hitOffsetY = 1.05f, hitRadius = 1.48f, multiHits = 2, ultGain = 8.5f },
                new MoveSpec { id = MoveId.ForwardAir, displayName = "Взрыв посоха", anim = MoveAnimStyle.StaffCast, startup = 0.11f, active = 0.11f, recovery = 0.17f, damage = 82, shieldDamage = 32, hitstun = 0.40f, hitstop = 0.075f, kbX = 11.8f, kbY = 4.6f, hitOffsetX = 1.4f, hitOffsetY = 1.1f, hitRadius = 1.12f, ultGain = 9.5f },
                new MoveSpec { id = MoveId.UpAir, displayName = "Звёздная вспышка", anim = MoveAnimStyle.StaffWave, flags = MoveFlags.Launcher, startup = 0.10f, active = 0.12f, recovery = 0.17f, damage = 76, shieldDamage = 28, hitstun = 0.42f, hitstop = 0.07f, kbX = 1.6f, kbY = 12.2f, hitOffsetX = 0.2f, hitOffsetY = 1.9f, hitRadius = 1.25f, ultGain = 9f },
                new MoveSpec { id = MoveId.DownAir, displayName = "Грави-импульс", anim = MoveAnimStyle.StaffNova, flags = MoveFlags.Spike | MoveFlags.GroundBounce, startup = 0.13f, active = 0.12f, recovery = 0.20f, damage = 84, shieldDamage = 36, hitstun = 0.44f, hitstop = 0.085f, kbX = 2.0f, kbY = -14.8f, selfVy = 4.0f, hitOffsetX = 0.25f, hitOffsetY = 0.2f, hitRadius = 1.2f, ultGain = 10f },

                // Heavies
                new MoveSpec { id = MoveId.NeutralHeavy, displayName = "Эфирный взрыв", anim = MoveAnimStyle.StaffNova, flags = MoveFlags.WallBounce, startup = 0.20f, active = 0.13f, recovery = 0.26f, damage = 132, shieldDamage = 54, hitstun = 0.52f, hitstop = 0.115f, kbX = 17.0f, kbY = 7.5f, hitOffsetX = 1.1f, hitOffsetY = 1.1f, hitRadius = 1.65f, ultGain = 14f },
                new MoveSpec { id = MoveId.SideHeavy, displayName = "Лучевой удар", anim = MoveAnimStyle.StaffCast, flags = MoveFlags.WallBounce, startup = 0.22f, active = 0.12f, recovery = 0.27f, damage = 138, shieldDamage = 56, hitstun = 0.52f, hitstop = 0.115f, kbX = 18.5f, kbY = 5.5f, hitOffsetX = 2.0f, hitOffsetY = 1.1f, hitRadius = 1.25f, ultGain = 15f },
                new MoveSpec { id = MoveId.UpHeavy, displayName = "Восход кометы", anim = MoveAnimStyle.StaffWave, flags = MoveFlags.Launcher, startup = 0.19f, active = 0.13f, recovery = 0.26f, damage = 126, shieldDamage = 48, hitstun = 0.54f, hitstop = 0.11f, kbX = 2.2f, kbY = 18.0f, hitOffsetX = 0.5f, hitOffsetY = 2.0f, hitRadius = 1.4f, ultGain = 14f },
                new MoveSpec { id = MoveId.DownHeavy, displayName = "Кольцо гравитации", anim = MoveAnimStyle.StaffNova, flags = MoveFlags.GroundBounce, startup = 0.20f, active = 0.13f, recovery = 0.26f, damage = 124, shieldDamage = 50, hitstun = 0.50f, hitstop = 0.105f, kbX = 10.5f, kbY = 11.5f, hitOffsetX = 0.0f, hitOffsetY = 0.7f, hitRadius = 1.85f, ultGain = 14f },

                // Specials (Unique Zoning Technomage: Homing Fan, Instant Laser Beam, Blink, Gravity Mine)
                new MoveSpec { id = MoveId.SpecNeutral, displayName = "Залп 3 сфер", anim = MoveAnimStyle.StaffCast, flags = MoveFlags.HomingFan, startup = 0.16f, active = 0.08f, recovery = 0.22f, damage = 48, shieldDamage = 18, hitstun = 0.32f, hitstop = 0.05f, kbX = 6.5f, kbY = 4.2f, hitOffsetX = 1.15f, hitOffsetY = 1.15f, projSpeed = 12.5f, projLife = 2.1f, projRadius = 0.48f, cooldown = 1.4f, ultGain = 6f },
                new MoveSpec { id = MoveId.SpecSide, displayName = "Арканный луч", anim = MoveAnimStyle.StaffCast, flags = MoveFlags.BeamHitscan | MoveFlags.WallBounce, startup = 0.22f, active = 0.10f, recovery = 0.26f, damage = 112, shieldDamage = 52, hitstun = 0.46f, hitstop = 0.095f, kbX = 16.5f, kbY = 4.5f, hitOffsetX = 1.2f, hitOffsetY = 1.15f, cooldown = 2.0f, ultGain = 12f },
                new MoveSpec { id = MoveId.SpecUp, displayName = "Портал-блинк", anim = MoveAnimStyle.TeleportBurst, flags = MoveFlags.TeleportUp | MoveFlags.Launcher | MoveFlags.InvulnerableActive, startup = 0.12f, active = 0.14f, recovery = 0.22f, damage = 88, shieldDamage = 34, hitstun = 0.44f, hitstop = 0.08f, kbX = 7.5f, kbY = 12.5f, selfVx = 3.5f, selfVy = 6.0f, hitOffsetX = 0.0f, hitOffsetY = 1.1f, hitRadius = 1.85f, cooldown = 1.8f, ultGain = 10f },
                new MoveSpec { id = MoveId.SpecDown, displayName = "Грави-мина", anim = MoveAnimStyle.StaffNova, flags = MoveFlags.PlaceRune | MoveFlags.Launcher, startup = 0.14f, active = 0.10f, recovery = 0.20f, damage = 96, shieldDamage = 40, hitstun = 0.56f, hitstop = 0.085f, kbX = 2.0f, kbY = 15.8f, hitOffsetX = 1.35f, hitOffsetY = 0.6f, hitRadius = 1.45f, cooldown = 2.4f, ultGain = 11f },

                // Ultimate
                new MoveSpec { id = MoveId.Ultimate, displayName = "СВЕРХНОВАЯ", anim = MoveAnimStyle.UltimateSupernova, flags = MoveFlags.Ultimate | MoveFlags.InvulnerableActive | MoveFlags.PullIn | MoveFlags.WallBounce | MoveFlags.GroundBounce, startup = 0.28f, active = 0.55f, recovery = 0.28f, damage = 260, shieldDamage = 140, hitstun = 0.76f, hitstop = 0.15f, kbX = 21.0f, kbY = 14.5f, hitOffsetX = 0.0f, hitOffsetY = 1.2f, hitRadius = 4.6f, multiHits = 4, ultGain = 0f },
            };

            return new FighterArchetype
            {
                id = FighterId.Arcanus,
                name = "ЧУМНОЙ ЕРЕТИК",
                title = "Оккультист Бездны",
                archetypeTag = "ПРОКЛЯТИЯ · РУНЫ",
                description = "Чумной колдун в вороньей маске с кадилом-посохом. Мечет проклятые черепа, бьёт потоком скверны, ставит кровавые печати и рвёт плоть вихрем Бездны.",
                moveHints = new[]
                {
                    "Спец (Нейтрал): Залп 3 черепов — самонаводящийся веер проклятий",
                    "Спец (Вбок): Луч Скверны — пробивающий поток тёмного пламени",
                    "Спец (Вверх): Теневой переход — телепорт сквозь дым со вспышкой",
                    "Спец (Вниз): Печать крови — руническая ловушка, подбрасывающая врагов",
                    "Ульта [R/F]: ВИХРЬ БЕЗДНЫ — стягивает еретиков и разрывает печатью",
                },
                weapon = WeaponKind.ArcaneStaff,
                primaryColor = new Color(0.12f, 0.11f, 0.13f),
                secondaryColor = new Color(0.56f, 0.14f, 0.26f),
                accentColor = new Color(0.84f, 0.22f, 0.18f),
                skinColor = new Color(0.76f, 0.72f, 0.68f),
                heightScale = 1.04f,
                widthScale = 0.92f,
                limbThickness = 0.90f,
                headScale = 1.04f,
                hasCape = true,
                hasOrbs = true,
                maxHp = 940f,
                runSpeed = 9.8f,
                accel = 72f,
                airSpeed = 8.8f,
                airAccel = 56f,
                jumpVel = 15.2f,
                doubleJumpVel = 14.5f,
                maxJumps = 2,
                gravity = 32f,
                fastFallGravity = 58f,
                weight = 0.90f,
                statSpeed = 7,
                statPower = 8,
                statCombo = 8,
                statDefense = 6,
                moves = m.ToArray(),
            };
        }

        // ================================================================== 5. PHANTOM (Spectral Scythe Reaper)

        static FighterArchetype BuildPhantom()
        {
            var m = new List<MoveSpec>
            {
                // Ground Lights (Wide sweeping scythe chains)
                new MoveSpec { id = MoveId.Jab1, displayName = "Взмах косой", anim = MoveAnimStyle.SlashHoriz, startup = 0.085f, active = 0.09f, recovery = 0.14f, cancelAt = 0.12f, damage = 52, shieldDamage = 22, hitstun = 0.30f, hitstop = 0.05f, kbX = 2.6f, kbY = 1.4f, selfVx = 2.0f, hitOffsetX = 1.35f, hitOffsetY = 1.05f, hitRadius = 1.02f, ultGain = 6.5f },
                new MoveSpec { id = MoveId.Jab2, displayName = "Жатва снизу", anim = MoveAnimStyle.SlashDiagUp, startup = 0.09f, active = 0.095f, recovery = 0.16f, cancelAt = 0.13f, damage = 60, shieldDamage = 26, hitstun = 0.35f, hitstop = 0.06f, kbX = 3.0f, kbY = 4.2f, selfVx = 2.8f, hitOffsetX = 1.42f, hitOffsetY = 1.15f, hitRadius = 1.05f, ultGain = 7.5f },
                new MoveSpec { id = MoveId.Jab3, displayName = "Крюк жнеца", anim = MoveAnimStyle.SlashHoriz, flags = MoveFlags.WallBounce, startup = 0.12f, active = 0.11f, recovery = 0.24f, damage = 92, shieldDamage = 38, hitstun = 0.46f, hitstop = 0.09f, kbX = 14.5f, kbY = 6.0f, selfVx = 4.8f, hitOffsetX = 1.55f, hitOffsetY = 1.1f, hitRadius = 1.12f, ultGain = 10.5f },
                new MoveSpec { id = MoveId.SideLight, displayName = "Теневой захват", anim = MoveAnimStyle.SlashThrust, startup = 0.10f, active = 0.10f, recovery = 0.18f, cancelAt = 0.16f, damage = 70, shieldDamage = 28, hitstun = 0.36f, hitstop = 0.065f, kbX = 6.5f, kbY = 3.6f, selfVx = 6.5f, hitOffsetX = 1.55f, hitOffsetY = 1.05f, hitRadius = 1.02f, ultGain = 8f },
                new MoveSpec { id = MoveId.UpLight, displayName = "Дуга призрака", anim = MoveAnimStyle.SlashDiagUp, flags = MoveFlags.Launcher, startup = 0.095f, active = 0.11f, recovery = 0.18f, cancelAt = 0.16f, damage = 68, shieldDamage = 26, hitstun = 0.48f, hitstop = 0.07f, kbX = 1.5f, kbY = 13.4f, hitOffsetX = 0.95f, hitOffsetY = 1.65f, hitRadius = 1.2f, ultGain = 8.5f },
                new MoveSpec { id = MoveId.DownLight, displayName = "Подрез тенью", anim = MoveAnimStyle.SlashDown, startup = 0.095f, active = 0.10f, recovery = 0.17f, cancelAt = 0.15f, damage = 62, shieldDamage = 24, hitstun = 0.40f, hitstop = 0.06f, kbX = 3.2f, kbY = 8.0f, selfVx = 3.5f, hitOffsetX = 1.35f, hitOffsetY = 0.45f, hitRadius = 1.0f, ultGain = 7.5f },

                // Aerials (Long-reach reaper air game)
                new MoveSpec { id = MoveId.NeutralAir, displayName = "Кольцо жнеца", anim = MoveAnimStyle.SlashSpin, startup = 0.085f, active = 0.19f, recovery = 0.14f, damage = 68, shieldDamage = 26, hitstun = 0.34f, hitstop = 0.06f, kbX = 6.2f, kbY = 4.8f, hitOffsetX = 0.1f, hitOffsetY = 1.05f, hitRadius = 1.55f, multiHits = 2, ultGain = 8.5f },
                new MoveSpec { id = MoveId.ForwardAir, displayName = "Коса заката", anim = MoveAnimStyle.SlashHoriz, flags = MoveFlags.WallBounce, startup = 0.11f, active = 0.11f, recovery = 0.17f, damage = 86, shieldDamage = 34, hitstun = 0.42f, hitstop = 0.08f, kbX = 12.2f, kbY = 4.0f, hitOffsetX = 1.5f, hitOffsetY = 1.05f, hitRadius = 1.18f, ultGain = 9.5f },
                new MoveSpec { id = MoveId.UpAir, displayName = "Полумесяц душ", anim = MoveAnimStyle.SlashDiagUp, flags = MoveFlags.Launcher, startup = 0.10f, active = 0.12f, recovery = 0.16f, damage = 80, shieldDamage = 28, hitstun = 0.42f, hitstop = 0.07f, kbX = 1.6f, kbY = 12.2f, hitOffsetX = 0.3f, hitOffsetY = 1.95f, hitRadius = 1.3f, ultGain = 9.5f },
                new MoveSpec { id = MoveId.DownAir, displayName = "Казнь сверху", anim = MoveAnimStyle.SlashDown, flags = MoveFlags.Spike | MoveFlags.GroundBounce, startup = 0.13f, active = 0.12f, recovery = 0.21f, damage = 96, shieldDamage = 40, hitstun = 0.48f, hitstop = 0.095f, kbX = 2.5f, kbY = -16.0f, selfVy = 3.0f, hitOffsetX = 0.55f, hitOffsetY = 0.20f, hitRadius = 1.22f, ultGain = 11f },

                // Heavies (All Phantom Heavies & Specials drain life!)
                new MoveSpec { id = MoveId.NeutralHeavy, displayName = "Рассечение бездны", anim = MoveAnimStyle.HammerOverhead, flags = MoveFlags.WallBounce | MoveFlags.GroundBounce | MoveFlags.Lifesteal, startup = 0.22f, active = 0.13f, recovery = 0.27f, damage = 138, shieldDamage = 58, hitstun = 0.54f, hitstop = 0.12f, kbX = 18.0f, kbY = 6.5f, selfVx = 4.8f, hitOffsetX = 1.75f, hitOffsetY = 1.15f, hitRadius = 1.32f, ultGain = 15f },
                new MoveSpec { id = MoveId.SideHeavy, displayName = "Длинный жнец", anim = MoveAnimStyle.SlashHoriz, flags = MoveFlags.WallBounce | MoveFlags.Lifesteal, startup = 0.22f, active = 0.13f, recovery = 0.28f, damage = 144, shieldDamage = 60, hitstun = 0.54f, hitstop = 0.12f, kbX = 19.5f, kbY = 5.0f, selfVx = 8.0f, hitOffsetX = 1.95f, hitOffsetY = 1.05f, hitRadius = 1.25f, ultGain = 15.5f },
                new MoveSpec { id = MoveId.UpHeavy, displayName = "Вихрь теней", anim = MoveAnimStyle.SlashDiagUp, flags = MoveFlags.Launcher | MoveFlags.Lifesteal, startup = 0.18f, active = 0.14f, recovery = 0.26f, damage = 128, shieldDamage = 48, hitstun = 0.54f, hitstop = 0.11f, kbX = 2.4f, kbY = 18.0f, selfVy = 4.2f, hitOffsetX = 0.9f, hitOffsetY = 1.85f, hitRadius = 1.4f, ultGain = 14.5f },
                new MoveSpec { id = MoveId.DownHeavy, displayName = "Мёртвая петля", anim = MoveAnimStyle.SlashSpin, flags = MoveFlags.GroundBounce | MoveFlags.Lifesteal, startup = 0.19f, active = 0.14f, recovery = 0.26f, damage = 126, shieldDamage = 52, hitstun = 0.48f, hitstop = 0.105f, kbX = 12.0f, kbY = 10.5f, hitOffsetX = 0.0f, hitOffsetY = 0.65f, hitRadius = 1.78f, ultGain = 14f },

                // Specials (Unique Assassin-Reaper: Boomerang Scythe, Scorpion Hook Pull, Backstab Blink, Soul Drain Slash)
                new MoveSpec { id = MoveId.SpecNeutral, displayName = "Коса-бумеранг", anim = MoveAnimStyle.SlashHoriz, flags = MoveFlags.Boomerang | MoveFlags.Lifesteal, startup = 0.16f, active = 0.09f, recovery = 0.20f, damage = 78, shieldDamage = 30, hitstun = 0.36f, hitstop = 0.06f, kbX = 6.5f, kbY = 4.5f, hitOffsetX = 1.25f, hitOffsetY = 1.15f, projSpeed = 18.5f, projLife = 1.45f, projRadius = 0.72f, cooldown = 1.5f, ultGain = 9f },
                new MoveSpec { id = MoveId.SpecSide, displayName = "Крюк жнеца", anim = MoveAnimStyle.SlashThrust, flags = MoveFlags.HookPull | MoveFlags.Lifesteal, startup = 0.15f, active = 0.10f, recovery = 0.22f, damage = 68, shieldDamage = 38, hitstun = 0.62f, hitstop = 0.08f, kbX = 1.5f, kbY = 3.5f, hitOffsetX = 1.2f, hitOffsetY = 1.05f, cooldown = 2.0f, ultGain = 10f },
                new MoveSpec { id = MoveId.SpecUp, displayName = "Шаг за спину", anim = MoveAnimStyle.TeleportBurst, flags = MoveFlags.BackstabBlink | MoveFlags.Launcher | MoveFlags.Lifesteal, startup = 0.30f, active = 0.16f, recovery = 0.22f, damage = 96, shieldDamage = 34, hitstun = 0.46f, hitstop = 0.085f, kbX = 6.5f, kbY = 11.5f, hitOffsetX = 1.15f, hitOffsetY = 1.1f, hitRadius = 1.45f, cooldown = 1.9f, ultGain = 11f },
                new MoveSpec { id = MoveId.SpecDown, displayName = "Высасывание душ", anim = MoveAnimStyle.SlashSpin, flags = MoveFlags.Lifesteal | MoveFlags.GroundBounce, startup = 0.13f, active = 0.22f, recovery = 0.22f, damage = 108, shieldDamage = 42, hitstun = 0.48f, hitstop = 0.095f, kbX = 10.5f, kbY = 8.5f, selfVy = 6.5f, hitOffsetX = 0.0f, hitOffsetY = 1.0f, hitRadius = 2.15f, multiHits = 2, cooldown = 2.0f, ultGain = 12f },

                // Ultimate (3-Strike Blink Hunt with Lifesteal!)
                new MoveSpec { id = MoveId.Ultimate, displayName = "ЖАТВА ДУШ", anim = MoveAnimStyle.UltimateRush, flags = MoveFlags.Ultimate | MoveFlags.InvulnerableActive | MoveFlags.ChainTeleportUlt | MoveFlags.Lifesteal | MoveFlags.WallBounce, startup = 0.22f, active = 0.66f, recovery = 0.26f, damage = 250, shieldDamage = 130, hitstun = 0.72f, hitstop = 0.12f, kbX = 20.5f, kbY = 12.0f, hitOffsetX = 0.9f, hitOffsetY = 1.1f, hitRadius = 2.35f, multiHits = 3, ultGain = 0f },
            };

            return new FighterArchetype
            {
                id = FighterId.Phantom,
                name = "ЖНЕЦ КОСТЕЙ",
                title = "Вестник Мора",
                archetypeTag = "ЦЕПЬ-КРЮК · ВАМПИРИЗМ",
                description = "Погребальный жнец в рваном саване с ржавой косой и железной цепью. Притягивает жертву крюком, шагает за спину сквозь мглу и пьёт кровь (30% вампиризм!).",
                moveHints = new[]
                {
                    "Пассивка: Тяжёлые и спецприёмы ЛЕЧАТ Жнеца на 30% от урона!",
                    "Спец (Нейтрал): Бросок косы — возвращается и режет дважды",
                    "Спец (Вбок): Цепь с крюком — ПРИТЯГИВАЕТ врага прямо под косу!",
                    "Спец (Вверх): Шаг сквозь мглу — телепорт за спину врагу с ударом",
                    "Спец (Вниз): Жатва крови — круговой вихрь косы с мощным отхилом",
                    "Ульта [R/F]: ЖАТВА ДУШ — 3 телепорт-казни с исцелением",
                },
                weapon = WeaponKind.Scythe,
                primaryColor = new Color(0.08f, 0.08f, 0.09f),
                secondaryColor = new Color(0.58f, 0.10f, 0.12f),
                accentColor = new Color(0.82f, 0.18f, 0.16f),
                skinColor = new Color(0.78f, 0.75f, 0.68f),
                heightScale = 1.08f,
                widthScale = 0.90f,
                limbThickness = 0.88f,
                headScale = 1.02f,
                hasCape = true,
                maxHp = 980f,
                runSpeed = 11.0f,
                accel = 84f,
                airSpeed = 9.2f,
                airAccel = 56f,
                jumpVel = 15.8f,
                doubleJumpVel = 14.8f,
                maxJumps = 2,
                gravity = 35f,
                fastFallGravity = 64f,
                weight = 0.94f,
                statSpeed = 8,
                statPower = 8,
                statCombo = 9,
                statDefense = 6,
                moves = m.ToArray(),
            };
        }

        // ================================================================== 6. VALKYRIE (Winged Plasma Lancer)

        static FighterArchetype BuildValkyrie()
        {
            var m = new List<MoveSpec>
            {
                // Ground Lights (Precision spear thrusts & sweeps)
                new MoveSpec { id = MoveId.Jab1, displayName = "Укол копьём", anim = MoveAnimStyle.SlashThrust, startup = 0.075f, active = 0.08f, recovery = 0.13f, cancelAt = 0.105f, damage = 46, shieldDamage = 20, hitstun = 0.28f, hitstop = 0.045f, kbX = 2.4f, kbY = 1.2f, selfVx = 2.6f, hitOffsetX = 1.38f, hitOffsetY = 1.08f, hitRadius = 0.86f, ultGain = 6f },
                new MoveSpec { id = MoveId.Jab2, displayName = "Двойной выпад", anim = MoveAnimStyle.SlashThrust, startup = 0.08f, active = 0.09f, recovery = 0.15f, cancelAt = 0.12f, damage = 56, shieldDamage = 24, hitstun = 0.32f, hitstop = 0.055f, kbX = 3.4f, kbY = 3.2f, selfVx = 3.6f, hitOffsetX = 1.52f, hitOffsetY = 1.12f, hitRadius = 0.92f, ultGain = 7f },
                new MoveSpec { id = MoveId.Jab3, displayName = "Пробой щита", anim = MoveAnimStyle.SlashThrust, flags = MoveFlags.WallBounce, startup = 0.105f, active = 0.10f, recovery = 0.22f, damage = 88, shieldDamage = 44, hitstun = 0.44f, hitstop = 0.088f, kbX = 15.0f, kbY = 5.4f, selfVx = 6.8f, hitOffsetX = 1.68f, hitOffsetY = 1.08f, hitRadius = 0.96f, ultGain = 10f },
                new MoveSpec { id = MoveId.SideLight, displayName = "Стрела света", anim = MoveAnimStyle.SlashThrust, startup = 0.09f, active = 0.10f, recovery = 0.16f, cancelAt = 0.14f, damage = 66, shieldDamage = 28, hitstun = 0.34f, hitstop = 0.06f, kbX = 8.0f, kbY = 3.0f, selfVx = 8.2f, hitOffsetX = 1.60f, hitOffsetY = 1.05f, hitRadius = 0.92f, ultGain = 8f },
                new MoveSpec { id = MoveId.UpLight, displayName = "Небесный взмах", anim = MoveAnimStyle.SlashDiagUp, flags = MoveFlags.Launcher, startup = 0.085f, active = 0.11f, recovery = 0.17f, cancelAt = 0.15f, damage = 64, shieldDamage = 26, hitstun = 0.46f, hitstop = 0.065f, kbX = 1.6f, kbY = 13.8f, selfVy = 3.5f, hitOffsetX = 0.90f, hitOffsetY = 1.70f, hitRadius = 1.15f, ultGain = 8.5f },
                new MoveSpec { id = MoveId.DownLight, displayName = "Подсечка древком", anim = MoveAnimStyle.KickSweep, startup = 0.085f, active = 0.09f, recovery = 0.16f, cancelAt = 0.14f, damage = 58, shieldDamage = 24, hitstun = 0.38f, hitstop = 0.055f, kbX = 4.0f, kbY = 7.8f, selfVx = 4.2f, hitOffsetX = 1.25f, hitOffsetY = 0.42f, hitRadius = 0.92f, ultGain = 7.5f },

                // Aerials (3 jumps + aerial dominance!)
                new MoveSpec { id = MoveId.NeutralAir, displayName = "Крылья бури", anim = MoveAnimStyle.SlashSpin, startup = 0.075f, active = 0.18f, recovery = 0.13f, damage = 64, shieldDamage = 24, hitstun = 0.34f, hitstop = 0.055f, kbX = 5.8f, kbY = 5.0f, hitOffsetX = 0.1f, hitOffsetY = 1.05f, hitRadius = 1.42f, multiHits = 2, ultGain = 8f },
                new MoveSpec { id = MoveId.ForwardAir, displayName = "Воздушный выпад", anim = MoveAnimStyle.SlashThrust, flags = MoveFlags.WallBounce, startup = 0.095f, active = 0.11f, recovery = 0.16f, damage = 84, shieldDamage = 34, hitstun = 0.40f, hitstop = 0.08f, kbX = 13.5f, kbY = 4.0f, selfVx = 4.5f, hitOffsetX = 1.55f, hitOffsetY = 1.05f, hitRadius = 1.02f, ultGain = 9.5f },
                new MoveSpec { id = MoveId.UpAir, displayName = "Зенитный прокол", anim = MoveAnimStyle.SlashDiagUp, flags = MoveFlags.Launcher, startup = 0.085f, active = 0.11f, recovery = 0.15f, damage = 78, shieldDamage = 28, hitstun = 0.42f, hitstop = 0.07f, kbX = 1.4f, kbY = 12.6f, hitOffsetX = 0.3f, hitOffsetY = 2.0f, hitRadius = 1.18f, ultGain = 9f },
                new MoveSpec { id = MoveId.DownAir, displayName = "Копьё возмездия", anim = MoveAnimStyle.KickDive, flags = MoveFlags.Spike | MoveFlags.GroundBounce, startup = 0.11f, active = 0.14f, recovery = 0.19f, damage = 90, shieldDamage = 38, hitstun = 0.46f, hitstop = 0.09f, kbX = 3.0f, kbY = -16.0f, selfVx = 5.0f, selfVy = -11.5f, hitOffsetX = 0.55f, hitOffsetY = 0.25f, hitRadius = 1.08f, ultGain = 10.5f },

                // Heavies
                new MoveSpec { id = MoveId.NeutralHeavy, displayName = "Громовой пробой", anim = MoveAnimStyle.SlashThrust, flags = MoveFlags.WallBounce | MoveFlags.SuperArmor, startup = 0.19f, active = 0.12f, recovery = 0.25f, damage = 138, shieldDamage = 62, hitstun = 0.52f, hitstop = 0.115f, kbX = 18.5f, kbY = 5.5f, selfVx = 9.5f, hitOffsetX = 1.85f, hitOffsetY = 1.08f, hitRadius = 1.12f, ultGain = 14.5f },
                new MoveSpec { id = MoveId.SideHeavy, displayName = "Штурм Валькирии", anim = MoveAnimStyle.SlashThrust, flags = MoveFlags.WallBounce, startup = 0.20f, active = 0.13f, recovery = 0.26f, damage = 144, shieldDamage = 64, hitstun = 0.54f, hitstop = 0.12f, kbX = 20.0f, kbY = 5.0f, selfVx = 12.0f, hitOffsetX = 1.95f, hitOffsetY = 1.05f, hitRadius = 1.12f, ultGain = 15f },
                new MoveSpec { id = MoveId.UpHeavy, displayName = "Восход зари", anim = MoveAnimStyle.SlashDiagUp, flags = MoveFlags.Launcher, startup = 0.16f, active = 0.13f, recovery = 0.25f, damage = 128, shieldDamage = 48, hitstun = 0.54f, hitstop = 0.11f, kbX = 2.2f, kbY = 18.2f, selfVy = 6.5f, hitOffsetX = 0.85f, hitOffsetY = 1.85f, hitRadius = 1.3f, ultGain = 14f },
                new MoveSpec { id = MoveId.DownHeavy, displayName = "Раскол земли", anim = MoveAnimStyle.HammerSlam, flags = MoveFlags.GroundBounce | MoveFlags.ShockwaveGround, startup = 0.19f, active = 0.13f, recovery = 0.26f, damage = 128, shieldDamage = 54, hitstun = 0.50f, hitstop = 0.11f, kbX = 11.0f, kbY = 11.5f, hitOffsetX = 0.4f, hitOffsetY = 0.55f, hitRadius = 1.85f, ultGain = 14f },

                // Specials (Unique Aerial Paladin: Wing Glide Passive, 3-Spear Barrage, Aegis Shield Bash, Free 360 Flight, Sky Lightning Pillar)
                new MoveSpec { id = MoveId.SpecNeutral, displayName = "Град из 3 копий", anim = MoveAnimStyle.StaffCast, flags = MoveFlags.SpearBarrage, startup = 0.15f, active = 0.08f, recovery = 0.20f, damage = 52, shieldDamage = 20, hitstun = 0.32f, hitstop = 0.055f, kbX = 7.5f, kbY = 3.5f, selfVy = 6.2f, hitOffsetX = 1.1f, hitOffsetY = 1.25f, projSpeed = 23f, projLife = 0.95f, projRadius = 0.48f, cooldown = 1.35f, ultGain = 6f },
                new MoveSpec { id = MoveId.SpecSide, displayName = "Таран Эгиды", anim = MoveAnimStyle.SlashThrust, flags = MoveFlags.SuperArmor | MoveFlags.WallBounce, startup = 0.15f, active = 0.22f, recovery = 0.22f, damage = 108, shieldDamage = 88, hitstun = 0.48f, hitstop = 0.105f, kbX = 18.5f, kbY = 5.5f, selfVx = 21.0f, hitOffsetX = 1.25f, hitOffsetY = 1.05f, hitRadius = 1.22f, cooldown = 1.85f, ultGain = 12f },
                new MoveSpec { id = MoveId.SpecUp, displayName = "Полёт Валькирии", anim = MoveAnimStyle.Uppercut, flags = MoveFlags.FreeFlight | MoveFlags.Launcher | MoveFlags.SuperArmor, startup = 0.09f, active = 0.42f, recovery = 0.20f, damage = 96, shieldDamage = 36, hitstun = 0.46f, hitstop = 0.075f, kbX = 7.5f, kbY = 14.5f, hitOffsetX = 0.65f, hitOffsetY = 1.25f, hitRadius = 1.38f, multiHits = 3, cooldown = 1.7f, ultGain = 11f },
                new MoveSpec { id = MoveId.SpecDown, displayName = "Небесная молния", anim = MoveAnimStyle.StaffWave, flags = MoveFlags.SkyLightning | MoveFlags.Launcher, startup = 0.18f, active = 0.12f, recovery = 0.24f, damage = 116, shieldDamage = 48, hitstun = 0.54f, hitstop = 0.11f, kbX = 4.0f, kbY = 16.5f, hitOffsetX = 2.8f, hitOffsetY = 1.0f, cooldown = 2.0f, ultGain = 13f },

                // Ultimate (3 Giant Heaven-Spear Beams across arena!)
                new MoveSpec { id = MoveId.Ultimate, displayName = "КОПЬЁ НЕБЕС", anim = MoveAnimStyle.UltimateSupernova, flags = MoveFlags.Ultimate | MoveFlags.InvulnerableActive | MoveFlags.HeavenSpearsUlt | MoveFlags.WallBounce, startup = 0.26f, active = 0.32f, recovery = 0.28f, damage = 245, shieldDamage = 140, hitstun = 0.74f, hitstop = 0.15f, kbX = 19.0f, kbY = 17.5f, selfVy = 11.5f, hitOffsetX = 0f, hitOffsetY = 1.0f, ultGain = 0f },
            };

            return new FighterArchetype
            {
                id = FighterId.Valkyrie,
                name = "СЕРАФИМ КАРЫ",
                title = "Падший ангел ордена",
                archetypeTag = "КРЫЛЬЯ · КОПЬЁ СУДА",
                description = "Закованная в почерневшие латы крылатая воительница Инквизиции. Парит на пепельных крыльях (держи Space!), мечет веер копий и призывает столбы кары с небес.",
                moveHints = new[]
                {
                    "Пассивка: Удерживай [Space] в воздухе, чтобы ПАРИТЬ на крыльях!",
                    "Спец (Нейтрал): Град из 3 копий — подпрыгивает и мечет веер вниз",
                    "Спец (Вбок): Таран щитом — броне-прорыв с супербронёй, ломает блок",
                    "Спец (Вверх): Взлёт Серафима — управляемый полёт по WASD!",
                    "Спец (Вниз): Столб Кары — огненно-золотое копьё с небес",
                    "Ульта [R/F]: СУД НЕБЕС — 3 гигантских копья кары по всей арене",
                },
                weapon = WeaponKind.EnergySpear,
                primaryColor = new Color(0.22f, 0.20f, 0.21f),
                secondaryColor = new Color(0.84f, 0.62f, 0.20f),
                accentColor = new Color(0.95f, 0.74f, 0.28f),
                skinColor = new Color(0.90f, 0.80f, 0.72f),
                heightScale = 1.02f,
                widthScale = 0.94f,
                limbThickness = 0.92f,
                headScale = 0.98f,
                hasWings = true,
                maxHp = 1040f,
                runSpeed = 11.2f,
                accel = 88f,
                airSpeed = 9.8f,
                airAccel = 60f,
                jumpVel = 15.8f,
                doubleJumpVel = 14.8f,
                maxJumps = 3,
                gravity = 35f,
                fastFallGravity = 64f,
                weight = 1.02f,
                statSpeed = 9,
                statPower = 8,
                statCombo = 8,
                statDefense = 8,
                moves = m.ToArray(),
            };
        }

        // ================================================================== 7. PYRO (Incendiary Grenadier)

        static FighterArchetype BuildPyro()
        {
            var m = new List<MoveSpec>
            {
                new MoveSpec { id = MoveId.Jab1, displayName = "Удар стволом", anim = MoveAnimStyle.PunchQuick, startup = 0.085f, active = 0.08f, recovery = 0.15f, cancelAt = 0.12f, damage = 48, shieldDamage = 20, hitstun = 0.28f, hitstop = 0.05f, kbX = 2.6f, kbY = 1.4f, selfVx = 2.2f, hitOffsetX = 1.0f, hitOffsetY = 1.05f, hitRadius = 0.88f, ultGain = 6f },
                new MoveSpec { id = MoveId.Jab2, displayName = "Вспышка сопла", anim = MoveAnimStyle.PunchHook, flags = MoveFlags.BurnDot, startup = 0.09f, active = 0.09f, recovery = 0.16f, cancelAt = 0.13f, damage = 58, shieldDamage = 24, hitstun = 0.34f, hitstop = 0.055f, kbX = 3.8f, kbY = 3.4f, selfVx = 3.0f, hitOffsetX = 1.15f, hitOffsetY = 1.08f, hitRadius = 0.96f, ultGain = 7f },
                new MoveSpec { id = MoveId.Jab3, displayName = "Огненный залп", anim = MoveAnimStyle.StaffCast, flags = MoveFlags.WallBounce | MoveFlags.BurnDot, startup = 0.12f, active = 0.11f, recovery = 0.24f, damage = 86, shieldDamage = 36, hitstun = 0.44f, hitstop = 0.09f, kbX = 14.0f, kbY = 6.0f, selfVx = -2.2f, hitOffsetX = 1.45f, hitOffsetY = 1.05f, hitRadius = 1.15f, ultGain = 10f },
                new MoveSpec { id = MoveId.SideLight, displayName = "Пиро-толчок", anim = MoveAnimStyle.PunchHook, flags = MoveFlags.BurnDot, startup = 0.10f, active = 0.10f, recovery = 0.18f, cancelAt = 0.16f, damage = 66, shieldDamage = 28, hitstun = 0.34f, hitstop = 0.065f, kbX = 8.0f, kbY = 3.5f, selfVx = 4.5f, hitOffsetX = 1.25f, hitOffsetY = 1.05f, hitRadius = 1.0f, ultGain = 8f },
                new MoveSpec { id = MoveId.UpLight, displayName = "Факел вверх", anim = MoveAnimStyle.Uppercut, flags = MoveFlags.Launcher | MoveFlags.BurnDot, startup = 0.095f, active = 0.11f, recovery = 0.19f, cancelAt = 0.16f, damage = 64, shieldDamage = 26, hitstun = 0.46f, hitstop = 0.07f, kbX = 1.8f, kbY = 13.0f, hitOffsetX = 0.85f, hitOffsetY = 1.55f, hitRadius = 1.15f, ultGain = 8f },
                new MoveSpec { id = MoveId.DownLight, displayName = "Поджог пола", anim = MoveAnimStyle.KickSweep, flags = MoveFlags.BurnDot, startup = 0.095f, active = 0.10f, recovery = 0.18f, cancelAt = 0.15f, damage = 58, shieldDamage = 24, hitstun = 0.38f, hitstop = 0.06f, kbX = 3.6f, kbY = 7.4f, hitOffsetX = 1.2f, hitOffsetY = 0.45f, hitRadius = 1.0f, ultGain = 7.5f },

                new MoveSpec { id = MoveId.NeutralAir, displayName = "Огненное кольцо", anim = MoveAnimStyle.StaffNova, flags = MoveFlags.BurnDot, startup = 0.09f, active = 0.18f, recovery = 0.15f, damage = 62, shieldDamage = 24, hitstun = 0.34f, hitstop = 0.06f, kbX = 6.5f, kbY = 5.0f, hitOffsetX = 0.0f, hitOffsetY = 1.0f, hitRadius = 1.48f, multiHits = 2, ultGain = 8f },
                new MoveSpec { id = MoveId.ForwardAir, displayName = "Залп в полёте", anim = MoveAnimStyle.StaffCast, flags = MoveFlags.WallBounce | MoveFlags.BurnDot, startup = 0.11f, active = 0.11f, recovery = 0.18f, damage = 80, shieldDamage = 34, hitstun = 0.40f, hitstop = 0.08f, kbX = 11.5f, kbY = 4.2f, selfVx = -3.0f, hitOffsetX = 1.35f, hitOffsetY = 1.05f, hitRadius = 1.12f, ultGain = 9f },
                new MoveSpec { id = MoveId.UpAir, displayName = "Взрывной выхлоп", anim = MoveAnimStyle.Uppercut, flags = MoveFlags.Launcher | MoveFlags.BurnDot, startup = 0.10f, active = 0.11f, recovery = 0.17f, damage = 74, shieldDamage = 28, hitstun = 0.42f, hitstop = 0.07f, kbX = 1.8f, kbY = 12.0f, hitOffsetX = 0.35f, hitOffsetY = 1.85f, hitRadius = 1.22f, ultGain = 9f },
                new MoveSpec { id = MoveId.DownAir, displayName = "Сброс заряда", anim = MoveAnimStyle.HammerSlam, flags = MoveFlags.Spike | MoveFlags.GroundBounce | MoveFlags.BurnDot, startup = 0.13f, active = 0.12f, recovery = 0.22f, damage = 88, shieldDamage = 38, hitstun = 0.46f, hitstop = 0.09f, kbX = 2.6f, kbY = -14.8f, selfVy = 4.5f, hitOffsetX = 0.35f, hitOffsetY = 0.25f, hitRadius = 1.18f, ultGain = 10f },

                new MoveSpec { id = MoveId.NeutralHeavy, displayName = "Выстрел в упор", anim = MoveAnimStyle.StaffCast, flags = MoveFlags.WallBounce | MoveFlags.BurnDot, startup = 0.21f, active = 0.12f, recovery = 0.27f, damage = 132, shieldDamage = 58, hitstun = 0.52f, hitstop = 0.115f, kbX = 17.5f, kbY = 6.2f, selfVx = -4.2f, hitOffsetX = 1.65f, hitOffsetY = 1.05f, hitRadius = 1.35f, ultGain = 14f },
                new MoveSpec { id = MoveId.SideHeavy, displayName = "Огненный прорыв", anim = MoveAnimStyle.HammerSwing, flags = MoveFlags.WallBounce | MoveFlags.BurnDot, startup = 0.22f, active = 0.13f, recovery = 0.28f, damage = 136, shieldDamage = 60, hitstun = 0.54f, hitstop = 0.12f, kbX = 18.5f, kbY = 5.5f, selfVx = 6.5f, hitOffsetX = 1.55f, hitOffsetY = 1.05f, hitRadius = 1.28f, ultGain = 14.5f },
                new MoveSpec { id = MoveId.UpHeavy, displayName = "Извержение", anim = MoveAnimStyle.HammerUpper, flags = MoveFlags.Launcher | MoveFlags.BurnDot, startup = 0.18f, active = 0.13f, recovery = 0.26f, damage = 122, shieldDamage = 48, hitstun = 0.54f, hitstop = 0.11f, kbX = 2.2f, kbY = 17.2f, hitOffsetX = 0.75f, hitOffsetY = 1.85f, hitRadius = 1.4f, ultGain = 13.5f },
                new MoveSpec { id = MoveId.DownHeavy, displayName = "Кольцо магмы", anim = MoveAnimStyle.HammerSlam, flags = MoveFlags.GroundBounce | MoveFlags.ShockwaveGround | MoveFlags.BurnDot, startup = 0.20f, active = 0.14f, recovery = 0.28f, damage = 124, shieldDamage = 54, hitstun = 0.50f, hitstop = 0.11f, kbX = 11.5f, kbY = 10.5f, hitOffsetX = 0.0f, hitOffsetY = 0.55f, hitRadius = 1.95f, ultGain = 13.5f },

                // Specials (Flame Stream, Bouncing Parabolic Grenade, Rocket Jump, Napalm Mine)
                new MoveSpec { id = MoveId.SpecNeutral, displayName = "Огнемёт", anim = MoveAnimStyle.StaffCast, flags = MoveFlags.FlameStream | MoveFlags.BurnDot, startup = 0.14f, active = 0.12f, recovery = 0.22f, damage = 44, shieldDamage = 18, hitstun = 0.30f, hitstop = 0.045f, kbX = 5.5f, kbY = 3.2f, hitOffsetX = 1.2f, hitOffsetY = 1.05f, projSpeed = 16.5f, projLife = 0.75f, projRadius = 0.56f, cooldown = 1.25f, ultGain = 6f },
                new MoveSpec { id = MoveId.SpecSide, displayName = "Рикошет-граната", anim = MoveAnimStyle.StaffWave, flags = MoveFlags.LobGrenade | MoveFlags.BurnDot | MoveFlags.WallBounce, startup = 0.15f, active = 0.10f, recovery = 0.22f, damage = 102, shieldDamage = 48, hitstun = 0.46f, hitstop = 0.095f, kbX = 14.5f, kbY = 9.5f, hitOffsetX = 1.1f, hitOffsetY = 1.25f, projSpeed = 14.5f, projLife = 2.0f, projRadius = 0.55f, cooldown = 1.65f, ultGain = 11f },
                new MoveSpec { id = MoveId.SpecUp, displayName = "Рокет-джамп", anim = MoveAnimStyle.Uppercut, flags = MoveFlags.RocketJump | MoveFlags.BurnDot | MoveFlags.ShockwaveGround, startup = 0.10f, active = 0.22f, recovery = 0.22f, damage = 96, shieldDamage = 42, hitstun = 0.46f, hitstop = 0.09f, kbX = 9.5f, kbY = 13.0f, selfVy = 20.5f, hitOffsetX = 0.0f, hitOffsetY = 0.4f, hitRadius = 2.15f, cooldown = 1.7f, ultGain = 11f },
                new MoveSpec { id = MoveId.SpecDown, displayName = "Напалмовая мина", anim = MoveAnimStyle.StaffWave, flags = MoveFlags.PlaceRune | MoveFlags.BurnDot | MoveFlags.GroundBounce, startup = 0.14f, active = 0.10f, recovery = 0.18f, damage = 110, shieldDamage = 48, hitstun = 0.50f, hitstop = 0.10f, kbX = 8.5f, kbY = 14.5f, hitOffsetX = 1.2f, hitOffsetY = 0.3f, hitRadius = 1.85f, cooldown = 2.1f, ultGain = 12f },

                new MoveSpec { id = MoveId.Ultimate, displayName = "МЕТЕОРИТНЫЙ ДОЖДЬ", anim = MoveAnimStyle.UltimateSupernova, flags = MoveFlags.Ultimate | MoveFlags.InvulnerableActive | MoveFlags.MeteorRainUlt | MoveFlags.BurnDot, startup = 0.26f, active = 0.55f, recovery = 0.28f, damage = 115, shieldDamage = 65, hitstun = 0.56f, hitstop = 0.10f, kbX = 16.5f, kbY = 13.5f, selfVy = 7.5f, hitOffsetX = 0f, hitOffsetY = 1.1f, projSpeed = 20f, projLife = 1.8f, projRadius = 0.85f, ultGain = 0f },
            };

            return new FighterArchetype
            {
                id = FighterId.Pyro,
                name = "ПИРОМАНТ",
                title = "Палач Костра",
                archetypeTag = "АДСКИЙ ОГОНЬ · БОМБЫ",
                description = "Опалённый инквизитор в железной маске с медной жаровней-огнемётом. Поджигает еретиков, бросает алхимические бомбы и обрушивает огненный дождь.",
                moveHints = new[]
                {
                    "Пассивка: Тяжёлые и спецы ПОДЖИГАЮТ врага (урон огнём 3.5с)!",
                    "Спец (Нейтрал): Струя серы — тройная волна адского огня",
                    "Спец (Вбок): Алхимическая бомба — летит по дуге, отскакивает и взрывается",
                    "Спец (Вверх): Взрывной прыжок — подрыв серы под ногами и взлёт",
                    "Спец (Вниз): Пороховая мина — огненная ловушка на каменной плите",
                    "Ульта [R/F]: ДОЖДЬ КОСТРОВ — 5 пылающих метеоров по всей арене",
                },
                weapon = WeaponKind.FlameCannon,
                primaryColor = new Color(0.14f, 0.10f, 0.09f),
                secondaryColor = new Color(0.86f, 0.24f, 0.06f),
                accentColor = new Color(0.98f, 0.56f, 0.12f),
                skinColor = new Color(0.80f, 0.66f, 0.56f),
                heightScale = 1.05f,
                widthScale = 1.08f,
                limbThickness = 1.08f,
                headScale = 1.02f,
                hasPauldrons = true,
                maxHp = 1040f,
                runSpeed = 9.6f,
                accel = 72f,
                airSpeed = 8.4f,
                airAccel = 48f,
                jumpVel = 15.0f,
                doubleJumpVel = 14.0f,
                maxJumps = 2,
                gravity = 38f,
                fastFallGravity = 66f,
                weight = 1.08f,
                statSpeed = 6,
                statPower = 9,
                statCombo = 7,
                statDefense = 7,
                moves = m.ToArray(),
            };
        }

        // ================================================================== 8. FROST (Cryo Knight - Freeze & Shatter!)

        static FighterArchetype BuildFrost()
        {
            var m = new List<MoveSpec>
            {
                new MoveSpec { id = MoveId.Jab1, displayName = "Удар древком", anim = MoveAnimStyle.SlashHoriz, startup = 0.09f, active = 0.09f, recovery = 0.15f, cancelAt = 0.12f, damage = 50, shieldDamage = 22, hitstun = 0.30f, hitstop = 0.05f, kbX = 2.6f, kbY = 1.3f, selfVx = 2.0f, hitOffsetX = 1.35f, hitOffsetY = 1.05f, hitRadius = 0.96f, ultGain = 6f },
                new MoveSpec { id = MoveId.Jab2, displayName = "Ледяной срез", anim = MoveAnimStyle.SlashDiagUp, flags = MoveFlags.ChillSlow, startup = 0.095f, active = 0.095f, recovery = 0.17f, cancelAt = 0.14f, damage = 60, shieldDamage = 26, hitstun = 0.36f, hitstop = 0.06f, kbX = 3.4f, kbY = 3.8f, selfVx = 2.8f, hitOffsetX = 1.45f, hitOffsetY = 1.12f, hitRadius = 1.02f, ultGain = 7.5f },
                new MoveSpec { id = MoveId.Jab3, displayName = "Раскол алебардой", anim = MoveAnimStyle.HammerOverhead, flags = MoveFlags.WallBounce | MoveFlags.ChillSlow, startup = 0.13f, active = 0.11f, recovery = 0.25f, damage = 94, shieldDamage = 40, hitstun = 0.46f, hitstop = 0.095f, kbX = 14.5f, kbY = 6.0f, selfVx = 4.2f, hitOffsetX = 1.60f, hitOffsetY = 1.1f, hitRadius = 1.14f, ultGain = 10.5f },
                new MoveSpec { id = MoveId.SideLight, displayName = "Морозный выпад", anim = MoveAnimStyle.SlashThrust, flags = MoveFlags.ChillSlow, startup = 0.105f, active = 0.10f, recovery = 0.18f, cancelAt = 0.16f, damage = 70, shieldDamage = 28, hitstun = 0.36f, hitstop = 0.065f, kbX = 7.5f, kbY = 3.4f, selfVx = 5.5f, hitOffsetX = 1.55f, hitOffsetY = 1.05f, hitRadius = 1.0f, ultGain = 8f },
                new MoveSpec { id = MoveId.UpLight, displayName = "Ледяной серп", anim = MoveAnimStyle.SlashDiagUp, flags = MoveFlags.Launcher | MoveFlags.ChillSlow, startup = 0.10f, active = 0.11f, recovery = 0.19f, cancelAt = 0.16f, damage = 66, shieldDamage = 26, hitstun = 0.48f, hitstop = 0.07f, kbX = 1.6f, kbY = 13.2f, hitOffsetX = 0.95f, hitOffsetY = 1.68f, hitRadius = 1.18f, ultGain = 8.5f },
                new MoveSpec { id = MoveId.DownLight, displayName = "Иней под ноги", anim = MoveAnimStyle.SlashDown, flags = MoveFlags.ChillSlow, startup = 0.10f, active = 0.10f, recovery = 0.18f, cancelAt = 0.15f, damage = 60, shieldDamage = 24, hitstun = 0.40f, hitstop = 0.06f, kbX = 3.4f, kbY = 7.6f, hitOffsetX = 1.35f, hitOffsetY = 0.45f, hitRadius = 1.02f, ultGain = 7.5f },

                new MoveSpec { id = MoveId.NeutralAir, displayName = "Буран клинка", anim = MoveAnimStyle.SlashSpin, flags = MoveFlags.ChillSlow, startup = 0.09f, active = 0.19f, recovery = 0.15f, damage = 66, shieldDamage = 26, hitstun = 0.34f, hitstop = 0.06f, kbX = 6.2f, kbY = 4.8f, hitOffsetX = 0.1f, hitOffsetY = 1.05f, hitRadius = 1.50f, multiHits = 2, ultGain = 8f },
                new MoveSpec { id = MoveId.ForwardAir, displayName = "Северный удар", anim = MoveAnimStyle.HammerOverhead, flags = MoveFlags.WallBounce | MoveFlags.ChillSlow, startup = 0.12f, active = 0.11f, recovery = 0.19f, damage = 86, shieldDamage = 36, hitstun = 0.42f, hitstop = 0.085f, kbX = 13.0f, kbY = 4.2f, hitOffsetX = 1.55f, hitOffsetY = 1.08f, hitRadius = 1.15f, ultGain = 9.5f },
                new MoveSpec { id = MoveId.UpAir, displayName = "Хрустальный пик", anim = MoveAnimStyle.SlashDiagUp, flags = MoveFlags.Launcher | MoveFlags.ChillSlow, startup = 0.10f, active = 0.11f, recovery = 0.17f, damage = 78, shieldDamage = 28, hitstun = 0.42f, hitstop = 0.07f, kbX = 1.6f, kbY = 12.2f, hitOffsetX = 0.35f, hitOffsetY = 1.95f, hitRadius = 1.25f, ultGain = 9f },
                new MoveSpec { id = MoveId.DownAir, displayName = "Ледокол", anim = MoveAnimStyle.HammerSlam, flags = MoveFlags.Spike | MoveFlags.GroundBounce | MoveFlags.ChillSlow, startup = 0.14f, active = 0.12f, recovery = 0.22f, damage = 94, shieldDamage = 42, hitstun = 0.48f, hitstop = 0.10f, kbX = 2.6f, kbY = -16.0f, selfVy = 2.6f, hitOffsetX = 0.50f, hitOffsetY = 0.22f, hitRadius = 1.20f, ultGain = 10.5f },

                // Heavies (Huge Shatter finishers!)
                new MoveSpec { id = MoveId.NeutralHeavy, displayName = "Сокрушение льда", anim = MoveAnimStyle.HammerOverhead, flags = MoveFlags.WallBounce | MoveFlags.GroundBounce | MoveFlags.SuperArmor, startup = 0.23f, active = 0.13f, recovery = 0.29f, damage = 142, shieldDamage = 62, hitstun = 0.54f, hitstop = 0.125f, kbX = 18.5f, kbY = 6.8f, selfVx = 4.5f, hitOffsetX = 1.72f, hitOffsetY = 1.12f, hitRadius = 1.32f, ultGain = 14.5f },
                new MoveSpec { id = MoveId.SideHeavy, displayName = "Глетчер", anim = MoveAnimStyle.HammerSwing, flags = MoveFlags.WallBounce | MoveFlags.ChillSlow, startup = 0.24f, active = 0.13f, recovery = 0.29f, damage = 146, shieldDamage = 64, hitstun = 0.54f, hitstop = 0.125f, kbX = 19.5f, kbY = 5.2f, selfVx = 7.2f, hitOffsetX = 1.85f, hitOffsetY = 1.05f, hitRadius = 1.28f, ultGain = 15f },
                new MoveSpec { id = MoveId.UpHeavy, displayName = "Ледяной клык", anim = MoveAnimStyle.HammerUpper, flags = MoveFlags.Launcher | MoveFlags.ChillSlow, startup = 0.19f, active = 0.13f, recovery = 0.27f, damage = 128, shieldDamage = 50, hitstun = 0.54f, hitstop = 0.115f, kbX = 2.4f, kbY = 17.8f, hitOffsetX = 0.90f, hitOffsetY = 1.85f, hitRadius = 1.38f, ultGain = 14f },
                new MoveSpec { id = MoveId.DownHeavy, displayName = "Морозный раскол", anim = MoveAnimStyle.HammerSlam, flags = MoveFlags.GroundBounce | MoveFlags.ShockwaveGround | MoveFlags.ChillSlow, startup = 0.21f, active = 0.14f, recovery = 0.28f, damage = 126, shieldDamage = 54, hitstun = 0.50f, hitstop = 0.11f, kbX = 11.2f, kbY = 11.0f, hitOffsetX = 0.2f, hitOffsetY = 0.55f, hitRadius = 1.95f, ultGain = 14f },

                // Specials (Cryo Lance Slow, Ice Slide Freeze, Cryo Geyser, Permafrost Freeze Nova!)
                new MoveSpec { id = MoveId.SpecNeutral, displayName = "Ледяное копьё", anim = MoveAnimStyle.StaffCast, flags = MoveFlags.Projectile | MoveFlags.ChillSlow, startup = 0.15f, active = 0.08f, recovery = 0.20f, damage = 72, shieldDamage = 28, hitstun = 0.34f, hitstop = 0.06f, kbX = 8.0f, kbY = 3.6f, hitOffsetX = 1.2f, hitOffsetY = 1.1f, projSpeed = 24.5f, projLife = 1.45f, projRadius = 0.54f, cooldown = 1.2f, ultGain = 8.5f },
                new MoveSpec { id = MoveId.SpecSide, displayName = "Ледяной скользящий таран", anim = MoveAnimStyle.SlashThrust, flags = MoveFlags.DashThrough | MoveFlags.FreezeTarget, startup = 0.15f, active = 0.22f, recovery = 0.24f, damage = 76, shieldDamage = 36, hitstun = 0.44f, hitstop = 0.085f, kbX = 4.5f, kbY = 2.5f, selfVx = 21.5f, hitOffsetX = 1.15f, hitOffsetY = 1.0f, hitRadius = 1.22f, cooldown = 2.2f, ultGain = 10f },
                new MoveSpec { id = MoveId.SpecUp, displayName = "Крио-гейзер", anim = MoveAnimStyle.StaffWave, flags = MoveFlags.SkyLightning | MoveFlags.ChillSlow | MoveFlags.Launcher, startup = 0.17f, active = 0.14f, recovery = 0.24f, damage = 104, shieldDamage = 44, hitstun = 0.52f, hitstop = 0.10f, kbX = 3.2f, kbY = 15.8f, selfVy = 15.5f, hitOffsetX = 2.4f, hitOffsetY = 1.0f, cooldown = 1.9f, ultGain = 12f },
                new MoveSpec { id = MoveId.SpecDown, displayName = "Кольцо мерзлоты", anim = MoveAnimStyle.StaffNova, flags = MoveFlags.FreezeTarget | MoveFlags.ShockwaveGround, startup = 0.16f, active = 0.14f, recovery = 0.24f, damage = 64, shieldDamage = 38, hitstun = 0.42f, hitstop = 0.09f, kbX = 2.2f, kbY = 2.5f, hitOffsetX = 0.0f, hitOffsetY = 1.0f, hitRadius = 2.75f, cooldown = 2.5f, ultGain = 11f },

                new MoveSpec { id = MoveId.Ultimate, displayName = "АБСОЛЮТНЫЙ НОЛЬ", anim = MoveAnimStyle.UltimateSupernova, flags = MoveFlags.Ultimate | MoveFlags.InvulnerableActive | MoveFlags.FreezeTarget | MoveFlags.PullIn | MoveFlags.WallBounce, startup = 0.26f, active = 0.52f, recovery = 0.28f, damage = 240, shieldDamage = 135, hitstun = 0.72f, hitstop = 0.15f, kbX = 20.5f, kbY = 14.5f, hitOffsetX = 0.0f, hitOffsetY = 1.1f, hitRadius = 4.6f, multiHits = 3, ultGain = 0f },
            };

            return new FighterArchetype
            {
                id = FighterId.Frost,
                name = "РЫЦАРЬ МОРА",
                title = "Проклятый стужей",
                archetypeTag = "ОКОЧЕНЕНИЕ · РАСКОЛ",
                description = "Обмороженный рыцарь-мертвец в треснутых северных латах с алебардой. Замораживает врагов в ледяной склеп — повторный удар наносит +35% урона «РАСКОЛ»!",
                moveHints = new[]
                {
                    "Пассивка: Удар по ЗАМОРОЖЕННОМУ врагу наносит +35% урона РАСКОЛ!",
                    "Спец (Нейтрал): Ледяной шип — быстрый бросок, сковывающий цель",
                    "Спец (Вбок): Таран стужи — прорывается и ЗАМОРАЖИВАЕТ врага",
                    "Спец (Вверх): Ледяной столп — шип из-под земли подбрасывает врагов",
                    "Спец (Вниз): Дыхание склепа — замораживает всех вокруг под казнь",
                    "Ульта [R/F]: МЁРТВАЯ ЗИМА — стягивает, замораживает и раскалывает всех",
                },
                weapon = WeaponKind.FrostHalberd,
                primaryColor = new Color(0.14f, 0.17f, 0.21f),
                secondaryColor = new Color(0.38f, 0.52f, 0.64f),
                accentColor = new Color(0.68f, 0.82f, 0.90f),
                skinColor = new Color(0.76f, 0.80f, 0.84f),
                heightScale = 1.09f,
                widthScale = 1.04f,
                limbThickness = 1.04f,
                headScale = 1.0f,
                hasCape = true,
                maxHp = 1080f,
                runSpeed = 9.4f,
                accel = 70f,
                airSpeed = 8.0f,
                airAccel = 46f,
                jumpVel = 14.8f,
                doubleJumpVel = 13.8f,
                maxJumps = 2,
                gravity = 38f,
                fastFallGravity = 66f,
                weight = 1.12f,
                statSpeed = 6,
                statPower = 8,
                statCombo = 8,
                statDefense = 9,
                moves = m.ToArray(),
            };
        }

        // ================================================================== 9. VECTOR (Cyber Marksman / Railgun)

        static FighterArchetype BuildVector()
        {
            var m = new List<MoveSpec>
            {
                new MoveSpec { id = MoveId.Jab1, displayName = "Удар прикладом", anim = MoveAnimStyle.PunchQuick, startup = 0.075f, active = 0.08f, recovery = 0.13f, cancelAt = 0.11f, damage = 44, shieldDamage = 18, hitstun = 0.28f, hitstop = 0.045f, kbX = 2.8f, kbY = 1.2f, selfVx = 2.0f, hitOffsetX = 1.05f, hitOffsetY = 1.05f, hitRadius = 0.85f, ultGain = 6f },
                new MoveSpec { id = MoveId.Jab2, displayName = "Удар коленом", anim = MoveAnimStyle.KickFront, startup = 0.08f, active = 0.085f, recovery = 0.15f, cancelAt = 0.12f, damage = 52, shieldDamage = 22, hitstun = 0.32f, hitstop = 0.055f, kbX = 4.2f, kbY = 3.2f, selfVx = 2.5f, hitOffsetX = 1.1f, hitOffsetY = 1.05f, hitRadius = 0.88f, ultGain = 7f },
                new MoveSpec { id = MoveId.Jab3, displayName = "Выстрел в упор", anim = MoveAnimStyle.StaffCast, flags = MoveFlags.WallBounce | MoveFlags.RecoilBack, startup = 0.11f, active = 0.10f, recovery = 0.22f, damage = 82, shieldDamage = 36, hitstun = 0.44f, hitstop = 0.085f, kbX = 14.5f, kbY = 5.2f, hitOffsetX = 1.55f, hitOffsetY = 1.05f, hitRadius = 1.05f, ultGain = 9.5f },
                new MoveSpec { id = MoveId.SideLight, displayName = "Короткий выстрел", anim = MoveAnimStyle.StaffCast, flags = MoveFlags.Projectile, startup = 0.11f, active = 0.08f, recovery = 0.18f, cancelAt = 0.16f, damage = 56, shieldDamage = 22, hitstun = 0.30f, hitstop = 0.05f, kbX = 6.5f, kbY = 2.6f, hitOffsetX = 1.2f, hitOffsetY = 1.1f, projSpeed = 28f, projLife = 0.9f, projRadius = 0.40f, ultGain = 7f },
                new MoveSpec { id = MoveId.UpLight, displayName = "Апперкот стволом", anim = MoveAnimStyle.Uppercut, flags = MoveFlags.Launcher, startup = 0.085f, active = 0.10f, recovery = 0.17f, cancelAt = 0.15f, damage = 60, shieldDamage = 24, hitstun = 0.44f, hitstop = 0.065f, kbX = 1.6f, kbY = 12.6f, hitOffsetX = 0.85f, hitOffsetY = 1.55f, hitRadius = 1.05f, ultGain = 8f },
                new MoveSpec { id = MoveId.DownLight, displayName = "Тактическая подсечка", anim = MoveAnimStyle.KickSweep, startup = 0.08f, active = 0.09f, recovery = 0.16f, cancelAt = 0.14f, damage = 54, shieldDamage = 22, hitstun = 0.38f, hitstop = 0.055f, kbX = 4.2f, kbY = 7.4f, selfVx = 4.2f, hitOffsetX = 1.15f, hitOffsetY = 0.42f, hitRadius = 0.90f, ultGain = 7f },

                new MoveSpec { id = MoveId.NeutralAir, displayName = "Круговой пинок", anim = MoveAnimStyle.KickSpin, startup = 0.075f, active = 0.16f, recovery = 0.14f, damage = 58, shieldDamage = 22, hitstun = 0.32f, hitstop = 0.055f, kbX = 6.0f, kbY = 4.5f, hitOffsetX = 0.1f, hitOffsetY = 1.0f, hitRadius = 1.32f, multiHits = 2, ultGain = 7.5f },
                new MoveSpec { id = MoveId.ForwardAir, displayName = "Выстрел с отдачи", anim = MoveAnimStyle.StaffCast, flags = MoveFlags.Projectile | MoveFlags.RecoilBack, startup = 0.11f, active = 0.09f, recovery = 0.17f, damage = 70, shieldDamage = 28, hitstun = 0.36f, hitstop = 0.065f, kbX = 9.5f, kbY = 3.8f, hitOffsetX = 1.2f, hitOffsetY = 1.05f, projSpeed = 27f, projLife = 0.95f, projRadius = 0.44f, ultGain = 8.5f },
                new MoveSpec { id = MoveId.UpAir, displayName = "Зенитный выстрел", anim = MoveAnimStyle.Uppercut, flags = MoveFlags.Launcher, startup = 0.09f, active = 0.11f, recovery = 0.16f, damage = 72, shieldDamage = 26, hitstun = 0.40f, hitstop = 0.065f, kbX = 1.4f, kbY = 11.8f, hitOffsetX = 0.3f, hitOffsetY = 1.9f, hitRadius = 1.15f, ultGain = 8.5f },
                new MoveSpec { id = MoveId.DownAir, displayName = "Выстрел вниз", anim = MoveAnimStyle.KickDive, flags = MoveFlags.Spike | MoveFlags.GroundBounce, startup = 0.11f, active = 0.12f, recovery = 0.19f, damage = 84, shieldDamage = 36, hitstun = 0.44f, hitstop = 0.085f, kbX = 2.4f, kbY = -15.0f, selfVy = 6.5f, hitOffsetX = 0.35f, hitOffsetY = 0.25f, hitRadius = 1.08f, ultGain = 10f },

                new MoveSpec { id = MoveId.NeutralHeavy, displayName = "Бронебойный выстрел", anim = MoveAnimStyle.StaffCast, flags = MoveFlags.BeamHitscan | MoveFlags.WallBounce | MoveFlags.RecoilBack, startup = 0.22f, active = 0.10f, recovery = 0.28f, damage = 128, shieldDamage = 64, hitstun = 0.50f, hitstop = 0.11f, kbX = 17.5f, kbY = 5.5f, hitOffsetX = 1.2f, hitOffsetY = 1.1f, ultGain = 14f },
                new MoveSpec { id = MoveId.SideHeavy, displayName = "Импульсный разряд", anim = MoveAnimStyle.StaffWave, flags = MoveFlags.WallBounce | MoveFlags.RecoilBack, startup = 0.20f, active = 0.12f, recovery = 0.26f, damage = 132, shieldDamage = 58, hitstun = 0.50f, hitstop = 0.11f, kbX = 18.0f, kbY = 5.0f, hitOffsetX = 1.85f, hitOffsetY = 1.05f, hitRadius = 1.28f, ultGain = 14f },
                new MoveSpec { id = MoveId.UpHeavy, displayName = "ПВО-залп", anim = MoveAnimStyle.Uppercut, flags = MoveFlags.Launcher, startup = 0.17f, active = 0.13f, recovery = 0.25f, damage = 118, shieldDamage = 44, hitstun = 0.52f, hitstop = 0.10f, kbX = 2.2f, kbY = 17.0f, hitOffsetX = 0.65f, hitOffsetY = 1.85f, hitRadius = 1.32f, ultGain = 13f },
                new MoveSpec { id = MoveId.DownHeavy, displayName = "Подрывной отскок", anim = MoveAnimStyle.HammerSlam, flags = MoveFlags.GroundBounce | MoveFlags.ShockwaveGround, startup = 0.19f, active = 0.13f, recovery = 0.26f, damage = 116, shieldDamage = 50, hitstun = 0.48f, hitstop = 0.10f, kbX = 11.0f, kbY = 10.5f, selfVy = 6.0f, hitOffsetX = 0.0f, hitOffsetY = 0.55f, hitRadius = 1.75f, ultGain = 13f },

                // Specials (Railgun Sniper Beam, Backflip 3-Shot, Grapple Zip, Stun Mine)
                new MoveSpec { id = MoveId.SpecNeutral, displayName = "Рельсотрон", anim = MoveAnimStyle.StaffCast, flags = MoveFlags.BeamHitscan | MoveFlags.RecoilBack | MoveFlags.WallBounce, startup = 0.20f, active = 0.10f, recovery = 0.24f, damage = 108, shieldDamage = 54, hitstun = 0.44f, hitstop = 0.095f, kbX = 16.0f, kbY = 5.0f, hitOffsetX = 1.2f, hitOffsetY = 1.12f, cooldown = 1.55f, ultGain = 12f },
                new MoveSpec { id = MoveId.SpecSide, displayName = "Отстрел с сальто", anim = MoveAnimStyle.StaffWave, flags = MoveFlags.BackflipShot, startup = 0.12f, active = 0.12f, recovery = 0.20f, damage = 44, shieldDamage = 18, hitstun = 0.30f, hitstop = 0.045f, kbX = 6.5f, kbY = 3.2f, hitOffsetX = 1.1f, hitOffsetY = 1.1f, projSpeed = 26f, projLife = 0.85f, projRadius = 0.42f, cooldown = 1.5f, ultGain = 6f },
                new MoveSpec { id = MoveId.SpecUp, displayName = "Энерго-трос", anim = MoveAnimStyle.Uppercut, flags = MoveFlags.GrappleZip | MoveFlags.Launcher, startup = 0.09f, active = 0.26f, recovery = 0.18f, damage = 82, shieldDamage = 30, hitstun = 0.42f, hitstop = 0.075f, kbX = 6.5f, kbY = 12.5f, hitOffsetX = 0.6f, hitOffsetY = 1.2f, hitRadius = 1.25f, cooldown = 1.6f, ultGain = 9.5f },
                new MoveSpec { id = MoveId.SpecDown, displayName = "Светошумовая мина", anim = MoveAnimStyle.StaffWave, flags = MoveFlags.PlaceRune | MoveFlags.GroundBounce, startup = 0.13f, active = 0.10f, recovery = 0.18f, damage = 96, shieldDamage = 52, hitstun = 0.64f, hitstop = 0.095f, kbX = 6.5f, kbY = 13.5f, hitOffsetX = 1.2f, hitOffsetY = 0.3f, hitRadius = 1.90f, cooldown = 2.0f, ultGain = 11f },

                new MoveSpec { id = MoveId.Ultimate, displayName = "ОРБИТАЛЬНЫЙ ЗАЛП", anim = MoveAnimStyle.UltimateSupernova, flags = MoveFlags.Ultimate | MoveFlags.InvulnerableActive | MoveFlags.OrbitalSnipeUlt | MoveFlags.WallBounce, startup = 0.24f, active = 0.68f, recovery = 0.26f, damage = 110, shieldDamage = 75, hitstun = 0.56f, hitstop = 0.10f, kbX = 18.0f, kbY = 11.0f, hitOffsetX = 0f, hitOffsetY = 1.1f, multiHits = 3, ultGain = 0f },
            };

            return new FighterArchetype
            {
                id = FighterId.Vector,
                name = "АРБАЛЕТЧИК",
                title = "Охотник на Нечисть",
                archetypeTag = "АРБАЛЕТ · КАЙТ · КРЮК",
                description = "Мрачный следопыт с тяжёлым многозарядным арбалетом и кошкой на цепи. Пробивает еретиков серебряными болтами, уходит сальто-отстрелом и ставит капканы.",
                moveHints = new[]
                {
                    "Спец (Нейтрал): Серебряный болт — пробивающий выстрел с отдачей назад",
                    "Спец (Вбок): Отстрел с сальто — выпускает 3 болта и отпрыгивает назад!",
                    "Спец (Вверх): Кошка на цепи — цепляется крюком и взлетает вверх",
                    "Спец (Вниз): Железный капкан — оглушающая ловушка против ближников",
                    "Ульта [R/F]: ЗАЛП ОХОТНИКА — 3 прицельных серебряных залпа",
                },
                weapon = WeaponKind.RailRifle,
                primaryColor = new Color(0.16f, 0.14f, 0.12f),
                secondaryColor = new Color(0.62f, 0.44f, 0.22f),
                accentColor = new Color(0.88f, 0.72f, 0.38f),
                skinColor = new Color(0.88f, 0.76f, 0.66f),
                heightScale = 1.03f,
                widthScale = 0.90f,
                limbThickness = 0.88f,
                headScale = 0.98f,
                hasScarf = true,
                maxHp = 920f,
                runSpeed = 11.4f,
                accel = 88f,
                airSpeed = 9.4f,
                airAccel = 56f,
                jumpVel = 15.6f,
                doubleJumpVel = 14.6f,
                maxJumps = 2,
                gravity = 36f,
                fastFallGravity = 64f,
                weight = 0.88f,
                statSpeed = 9,
                statPower = 8,
                statCombo = 7,
                statDefense = 5,
                moves = m.ToArray(),
            };
        }

        // ================================================================== 10. CHRONOS (Time Weaver - Rewind & Time Stop!)

        static FighterArchetype BuildChronos()
        {
            var m = new List<MoveSpec>
            {
                new MoveSpec { id = MoveId.Jab1, displayName = "Секундный порез", anim = MoveAnimStyle.SlashHoriz, startup = 0.075f, active = 0.08f, recovery = 0.13f, cancelAt = 0.105f, damage = 45, shieldDamage = 18, hitstun = 0.28f, hitstop = 0.045f, kbX = 2.2f, kbY = 1.2f, selfVx = 2.2f, hitOffsetX = 1.05f, hitOffsetY = 1.05f, hitRadius = 0.86f, ultGain = 6f },
                new MoveSpec { id = MoveId.Jab2, displayName = "Обратный ход", anim = MoveAnimStyle.SlashDiagUp, startup = 0.08f, active = 0.085f, recovery = 0.15f, cancelAt = 0.115f, damage = 54, shieldDamage = 22, hitstun = 0.32f, hitstop = 0.055f, kbX = 3.0f, kbY = 3.6f, selfVx = 3.0f, hitOffsetX = 1.15f, hitOffsetY = 1.12f, hitRadius = 0.94f, ultGain = 7f },
                new MoveSpec { id = MoveId.Jab3, displayName = "Разрыв цикла", anim = MoveAnimStyle.SlashSpin, flags = MoveFlags.WallBounce | MoveFlags.ChillSlow, startup = 0.11f, active = 0.10f, recovery = 0.22f, damage = 84, shieldDamage = 34, hitstun = 0.44f, hitstop = 0.085f, kbX = 13.5f, kbY = 5.6f, selfVx = 4.5f, hitOffsetX = 1.3f, hitOffsetY = 1.08f, hitRadius = 1.08f, ultGain = 10f },
                new MoveSpec { id = MoveId.SideLight, displayName = "Стрелка времени", anim = MoveAnimStyle.SlashThrust, startup = 0.09f, active = 0.095f, recovery = 0.17f, cancelAt = 0.15f, damage = 64, shieldDamage = 24, hitstun = 0.34f, hitstop = 0.06f, kbX = 6.8f, kbY = 3.2f, selfVx = 7.2f, hitOffsetX = 1.35f, hitOffsetY = 1.05f, hitRadius = 0.94f, ultGain = 8f },
                new MoveSpec { id = MoveId.UpLight, displayName = "Маятник вверх", anim = MoveAnimStyle.SlashDiagUp, flags = MoveFlags.Launcher, startup = 0.085f, active = 0.11f, recovery = 0.17f, cancelAt = 0.15f, damage = 62, shieldDamage = 24, hitstun = 0.46f, hitstop = 0.065f, kbX = 1.5f, kbY = 13.2f, hitOffsetX = 0.85f, hitOffsetY = 1.6f, hitRadius = 1.12f, ultGain = 8f },
                new MoveSpec { id = MoveId.DownLight, displayName = "Сброс темпа", anim = MoveAnimStyle.SlashDown, flags = MoveFlags.ChillSlow, startup = 0.085f, active = 0.095f, recovery = 0.16f, cancelAt = 0.14f, damage = 56, shieldDamage = 22, hitstun = 0.40f, hitstop = 0.055f, kbX = 3.4f, kbY = 7.6f, hitOffsetX = 1.2f, hitOffsetY = 0.45f, hitRadius = 0.94f, ultGain = 7.5f },

                new MoveSpec { id = MoveId.NeutralAir, displayName = "Циферблат", anim = MoveAnimStyle.SlashSpin, startup = 0.075f, active = 0.18f, recovery = 0.14f, damage = 62, shieldDamage = 24, hitstun = 0.34f, hitstop = 0.055f, kbX = 5.6f, kbY = 4.6f, hitOffsetX = 0.05f, hitOffsetY = 1.02f, hitRadius = 1.42f, multiHits = 2, ultGain = 8f },
                new MoveSpec { id = MoveId.ForwardAir, displayName = "Срез эпохи", anim = MoveAnimStyle.SlashHoriz, flags = MoveFlags.WallBounce, startup = 0.10f, active = 0.10f, recovery = 0.16f, damage = 78, shieldDamage = 30, hitstun = 0.40f, hitstop = 0.075f, kbX = 11.8f, kbY = 4.0f, hitOffsetX = 1.35f, hitOffsetY = 1.05f, hitRadius = 1.06f, ultGain = 9f },
                new MoveSpec { id = MoveId.UpAir, displayName = "Хроно-виток", anim = MoveAnimStyle.SlashDiagUp, flags = MoveFlags.Launcher, startup = 0.085f, active = 0.11f, recovery = 0.15f, damage = 74, shieldDamage = 26, hitstun = 0.42f, hitstop = 0.065f, kbX = 1.5f, kbY = 12.0f, hitOffsetX = 0.35f, hitOffsetY = 1.9f, hitRadius = 1.18f, ultGain = 9f },
                new MoveSpec { id = MoveId.DownAir, displayName = "Падение песка", anim = MoveAnimStyle.SlashDown, flags = MoveFlags.Spike | MoveFlags.GroundBounce, startup = 0.12f, active = 0.12f, recovery = 0.19f, damage = 86, shieldDamage = 34, hitstun = 0.46f, hitstop = 0.085f, kbX = 2.2f, kbY = -15.2f, selfVy = 3.5f, hitOffsetX = 0.45f, hitOffsetY = 0.22f, hitRadius = 1.06f, ultGain = 10f },

                new MoveSpec { id = MoveId.NeutralHeavy, displayName = "Парадокс", anim = MoveAnimStyle.StaffNova, flags = MoveFlags.WallBounce | MoveFlags.ChillSlow, startup = 0.20f, active = 0.12f, recovery = 0.26f, damage = 128, shieldDamage = 52, hitstun = 0.52f, hitstop = 0.11f, kbX = 16.5f, kbY = 6.0f, hitOffsetX = 1.45f, hitOffsetY = 1.1f, hitRadius = 1.35f, ultGain = 14f },
                new MoveSpec { id = MoveId.SideHeavy, displayName = "Фазовый выпад", anim = MoveAnimStyle.SlashThrust, flags = MoveFlags.WallBounce, startup = 0.20f, active = 0.12f, recovery = 0.26f, damage = 132, shieldDamage = 56, hitstun = 0.52f, hitstop = 0.11f, kbX = 18.0f, kbY = 4.8f, selfVx = 10.5f, hitOffsetX = 1.65f, hitOffsetY = 1.05f, hitRadius = 1.12f, ultGain = 14.5f },
                new MoveSpec { id = MoveId.UpHeavy, displayName = "Восход часов", anim = MoveAnimStyle.SlashDiagUp, flags = MoveFlags.Launcher, startup = 0.17f, active = 0.13f, recovery = 0.25f, damage = 120, shieldDamage = 46, hitstun = 0.54f, hitstop = 0.105f, kbX = 2.2f, kbY = 17.5f, selfVy = 5.0f, hitOffsetX = 0.85f, hitOffsetY = 1.8f, hitRadius = 1.28f, ultGain = 13.5f },
                new MoveSpec { id = MoveId.DownHeavy, displayName = "Обратный импульс", anim = MoveAnimStyle.StaffWave, flags = MoveFlags.GroundBounce | MoveFlags.ChillSlow, startup = 0.18f, active = 0.13f, recovery = 0.25f, damage = 118, shieldDamage = 48, hitstun = 0.48f, hitstop = 0.10f, kbX = 11.0f, kbY = 10.5f, hitOffsetX = 0.0f, hitOffsetY = 0.65f, hitRadius = 1.75f, ultGain = 13f },

                // Specials (Stasis Orb, Phase Time-Blink + Echo, REWIND Recall!, Time-Slow Bubble!)
                new MoveSpec { id = MoveId.SpecNeutral, displayName = "Сфера стазиса", anim = MoveAnimStyle.StaffCast, flags = MoveFlags.Projectile | MoveFlags.ChillSlow, startup = 0.15f, active = 0.08f, recovery = 0.20f, damage = 68, shieldDamage = 28, hitstun = 0.36f, hitstop = 0.06f, kbX = 5.5f, kbY = 4.0f, hitOffsetX = 1.1f, hitOffsetY = 1.1f, projSpeed = 12.5f, projLife = 2.0f, projRadius = 0.78f, cooldown = 1.45f, ultGain = 9f },
                new MoveSpec { id = MoveId.SpecSide, displayName = "Временной сдвиг", anim = MoveAnimStyle.TeleportBurst, flags = MoveFlags.TimeBlink | MoveFlags.InvulnerableActive | MoveFlags.WallBounce, startup = 0.24f, active = 0.14f, recovery = 0.18f, damage = 86, shieldDamage = 34, hitstun = 0.44f, hitstop = 0.08f, kbX = 12.5f, kbY = 5.8f, hitOffsetX = 0.0f, hitOffsetY = 1.0f, hitRadius = 1.85f, cooldown = 1.85f, ultGain = 10.5f },
                new MoveSpec { id = MoveId.SpecUp, displayName = "Перемотка времени", anim = MoveAnimStyle.TeleportBurst, flags = MoveFlags.TimeRewind | MoveFlags.InvulnerableActive, startup = 0.30f, active = 0.16f, recovery = 0.16f, damage = 70, shieldDamage = 28, hitstun = 0.38f, hitstop = 0.07f, kbX = 9.0f, kbY = 8.5f, hitOffsetX = 0.0f, hitOffsetY = 1.0f, hitRadius = 2.0f, cooldown = 4.5f, ultGain = 9f },
                new MoveSpec { id = MoveId.SpecDown, displayName = "Временной разлом", anim = MoveAnimStyle.StaffNova, flags = MoveFlags.TimeBubble | MoveFlags.ChillSlow, startup = 0.15f, active = 0.14f, recovery = 0.22f, damage = 62, shieldDamage = 30, hitstun = 0.40f, hitstop = 0.075f, kbX = 4.5f, kbY = 5.0f, hitOffsetX = 0.0f, hitOffsetY = 1.0f, hitRadius = 5.8f, cooldown = 3.2f, ultGain = 11f },

                new MoveSpec { id = MoveId.Ultimate, displayName = "ОСТАНОВКА ВРЕМЕНИ", anim = MoveAnimStyle.UltimateSupernova, flags = MoveFlags.Ultimate | MoveFlags.InvulnerableActive | MoveFlags.TimeStopUlt | MoveFlags.WallBounce, startup = 0.24f, active = 0.62f, recovery = 0.26f, damage = 235, shieldDamage = 130, hitstun = 0.72f, hitstop = 0.14f, kbX = 19.5f, kbY = 13.5f, hitOffsetX = 0f, hitOffsetY = 1.0f, hitRadius = 3.2f, ultGain = 0f },
            };

            return new FighterArchetype
            {
                id = FighterId.Chronos,
                name = "ЧАСОВЩИК РОКА",
                title = "Хранитель Пепла",
                archetypeTag = "ОТКАТ ВРЕМЕНИ · ПЕЧАТЬ",
                description = "Жуткий ассасин в латунной маске с парными клинками-стрелками. Откатывает себя на 1.5с назад (возвращая позицию и +110 HP!), замедляет врагов и останавливает время.",
                moveHints = new[]
                {
                    "Спец (Нейтрал): Проклятый маятник — крупный снаряд, замедляющий врага",
                    "Спец (Вбок): Шаг сквозь миг — мгновенный проскок сквозь удары",
                    "Спец (Вверх): ОТКАТ РОКА — возвращает на 1.5с назад и лечит +110 HP!",
                    "Спец (Вниз): Печать стазиса — замедляет ВСЕХ врагов в радиусе 6м!",
                    "Ульта [R/F]: ПОСЛЕДНИЙ ЧАС — останавливает время и казнит врагов",
                },
                weapon = WeaponKind.ChronoBlades,
                primaryColor = new Color(0.14f, 0.11f, 0.14f),
                secondaryColor = new Color(0.78f, 0.58f, 0.20f),
                accentColor = new Color(0.92f, 0.72f, 0.26f),
                skinColor = new Color(0.84f, 0.78f, 0.72f),
                heightScale = 1.04f,
                widthScale = 0.92f,
                limbThickness = 0.90f,
                headScale = 1.0f,
                hasRibbons = true,
                hasOrbs = true,
                maxHp = 960f,
                runSpeed = 11.0f,
                accel = 84f,
                airSpeed = 9.4f,
                airAccel = 58f,
                jumpVel = 15.6f,
                doubleJumpVel = 14.6f,
                maxJumps = 2,
                gravity = 33f,
                fastFallGravity = 60f,
                weight = 0.92f,
                statSpeed = 9,
                statPower = 7,
                statCombo = 9,
                statDefense = 7,
                moves = m.ToArray(),
            };
        }

        // ================================================================== 11. BERSERK (Cyber Berserker - Rage Scaling!)

        static FighterArchetype BuildBerserk()
        {
            var m = new List<MoveSpec>
            {
                new MoveSpec { id = MoveId.Jab1, displayName = "Рубящий удар", anim = MoveAnimStyle.SlashHoriz, startup = 0.08f, active = 0.085f, recovery = 0.14f, cancelAt = 0.115f, damage = 50, shieldDamage = 24, hitstun = 0.30f, hitstop = 0.05f, kbX = 2.8f, kbY = 1.5f, selfVx = 2.8f, hitOffsetX = 1.15f, hitOffsetY = 1.08f, hitRadius = 0.94f, ultGain = 6.5f },
                new MoveSpec { id = MoveId.Jab2, displayName = "Крест топоров", anim = MoveAnimStyle.SlashDiagUp, startup = 0.085f, active = 0.09f, recovery = 0.16f, cancelAt = 0.125f, damage = 60, shieldDamage = 28, hitstun = 0.34f, hitstop = 0.06f, kbX = 3.8f, kbY = 3.8f, selfVx = 3.6f, hitOffsetX = 1.25f, hitOffsetY = 1.12f, hitRadius = 1.02f, ultGain = 7.5f },
                new MoveSpec { id = MoveId.Jab3, displayName = "Раскол черепа", anim = MoveAnimStyle.HammerOverhead, flags = MoveFlags.WallBounce | MoveFlags.GroundBounce, startup = 0.12f, active = 0.11f, recovery = 0.24f, damage = 94, shieldDamage = 44, hitstun = 0.46f, hitstop = 0.095f, kbX = 15.0f, kbY = 6.5f, selfVx = 5.5f, hitOffsetX = 1.40f, hitOffsetY = 1.05f, hitRadius = 1.12f, ultGain = 10.5f },
                new MoveSpec { id = MoveId.SideLight, displayName = "Яростный выпад", anim = MoveAnimStyle.HammerSwing, startup = 0.10f, active = 0.10f, recovery = 0.18f, cancelAt = 0.16f, damage = 70, shieldDamage = 32, hitstun = 0.36f, hitstop = 0.065f, kbX = 8.4f, kbY = 3.6f, selfVx = 8.5f, hitOffsetX = 1.35f, hitOffsetY = 1.05f, hitRadius = 1.02f, ultGain = 8.5f },
                new MoveSpec { id = MoveId.UpLight, displayName = "Кровавый клык", anim = MoveAnimStyle.HammerUpper, flags = MoveFlags.Launcher, startup = 0.095f, active = 0.11f, recovery = 0.18f, cancelAt = 0.16f, damage = 68, shieldDamage = 28, hitstun = 0.48f, hitstop = 0.07f, kbX = 2.0f, kbY = 13.8f, selfVy = 3.2f, hitOffsetX = 0.90f, hitOffsetY = 1.65f, hitRadius = 1.18f, ultGain = 8.5f },
                new MoveSpec { id = MoveId.DownLight, displayName = "Снос ног", anim = MoveAnimStyle.SlashDown, startup = 0.09f, active = 0.095f, recovery = 0.17f, cancelAt = 0.15f, damage = 62, shieldDamage = 26, hitstun = 0.40f, hitstop = 0.06f, kbX = 4.0f, kbY = 7.8f, selfVx = 4.2f, hitOffsetX = 1.25f, hitOffsetY = 0.45f, hitRadius = 0.98f, ultGain = 7.5f },

                new MoveSpec { id = MoveId.NeutralAir, displayName = "Мясорубка", anim = MoveAnimStyle.HammerSpin, startup = 0.08f, active = 0.19f, recovery = 0.14f, damage = 68, shieldDamage = 28, hitstun = 0.34f, hitstop = 0.06f, kbX = 6.8f, kbY = 5.0f, hitOffsetX = 0.1f, hitOffsetY = 1.05f, hitRadius = 1.48f, multiHits = 2, ultGain = 8.5f },
                new MoveSpec { id = MoveId.ForwardAir, displayName = "Удар зверя", anim = MoveAnimStyle.HammerOverhead, flags = MoveFlags.WallBounce, startup = 0.11f, active = 0.11f, recovery = 0.18f, damage = 86, shieldDamage = 36, hitstun = 0.42f, hitstop = 0.085f, kbX = 13.5f, kbY = 4.2f, hitOffsetX = 1.40f, hitOffsetY = 1.08f, hitRadius = 1.15f, ultGain = 9.5f },
                new MoveSpec { id = MoveId.UpAir, displayName = "Рога бури", anim = MoveAnimStyle.HammerUpper, flags = MoveFlags.Launcher, startup = 0.095f, active = 0.11f, recovery = 0.16f, damage = 80, shieldDamage = 30, hitstun = 0.42f, hitstop = 0.075f, kbX = 1.8f, kbY = 12.6f, hitOffsetX = 0.35f, hitOffsetY = 1.92f, hitRadius = 1.24f, ultGain = 9.5f },
                new MoveSpec { id = MoveId.DownAir, displayName = "Казнь топорами", anim = MoveAnimStyle.HammerSlam, flags = MoveFlags.Spike | MoveFlags.GroundBounce, startup = 0.13f, active = 0.12f, recovery = 0.21f, damage = 96, shieldDamage = 44, hitstun = 0.48f, hitstop = 0.095f, kbX = 2.8f, kbY = -16.2f, selfVy = 2.4f, hitOffsetX = 0.48f, hitOffsetY = 0.24f, hitRadius = 1.18f, ultGain = 11f },

                new MoveSpec { id = MoveId.NeutralHeavy, displayName = "Двойной разруб", anim = MoveAnimStyle.HammerOverhead, flags = MoveFlags.WallBounce | MoveFlags.GroundBounce, startup = 0.21f, active = 0.13f, recovery = 0.27f, damage = 140, shieldDamage = 62, hitstun = 0.54f, hitstop = 0.12f, kbX = 18.5f, kbY = 6.8f, selfVx = 5.5f, hitOffsetX = 1.55f, hitOffsetY = 1.12f, hitRadius = 1.32f, ultGain = 15f },
                new MoveSpec { id = MoveId.SideHeavy, displayName = "Рассечение ярости", anim = MoveAnimStyle.HammerSwing, flags = MoveFlags.WallBounce, startup = 0.21f, active = 0.13f, recovery = 0.28f, damage = 144, shieldDamage = 64, hitstun = 0.54f, hitstop = 0.12f, kbX = 19.8f, kbY = 5.2f, selfVx = 9.5f, hitOffsetX = 1.65f, hitOffsetY = 1.05f, hitRadius = 1.25f, ultGain = 15.5f },
                new MoveSpec { id = MoveId.UpHeavy, displayName = "Взрыв ярости", anim = MoveAnimStyle.HammerUpper, flags = MoveFlags.Launcher, startup = 0.17f, active = 0.13f, recovery = 0.25f, damage = 128, shieldDamage = 50, hitstun = 0.54f, hitstop = 0.11f, kbX = 2.4f, kbY = 18.0f, selfVy = 5.2f, hitOffsetX = 0.85f, hitOffsetY = 1.85f, hitRadius = 1.38f, ultGain = 14f },
                new MoveSpec { id = MoveId.DownHeavy, displayName = "Круговой раскол", anim = MoveAnimStyle.HammerSpin, flags = MoveFlags.GroundBounce | MoveFlags.ShockwaveGround, startup = 0.19f, active = 0.14f, recovery = 0.26f, damage = 128, shieldDamage = 56, hitstun = 0.50f, hitstop = 0.11f, kbX = 12.0f, kbY = 11.2f, hitOffsetX = 0.0f, hitOffsetY = 0.65f, hitRadius = 1.92f, ultGain = 14f },

                // Specials (Spinning Axe Boomerang, Reckless Axe Rush, Corkscrew Uppercut, Bloodlust Roar!)
                new MoveSpec { id = MoveId.SpecNeutral, displayName = "Бросок топора", anim = MoveAnimStyle.SlashHoriz, flags = MoveFlags.Boomerang, startup = 0.15f, active = 0.09f, recovery = 0.20f, damage = 78, shieldDamage = 34, hitstun = 0.36f, hitstop = 0.065f, kbX = 8.0f, kbY = 4.6f, hitOffsetX = 1.2f, hitOffsetY = 1.15f, projSpeed = 19.5f, projLife = 1.35f, projRadius = 0.68f, cooldown = 1.45f, ultGain = 9f },
                new MoveSpec { id = MoveId.SpecSide, displayName = "Безумный натиск", anim = MoveAnimStyle.HammerSpin, flags = MoveFlags.DashThrough | MoveFlags.WallBounce, startup = 0.14f, active = 0.24f, recovery = 0.22f, damage = 112, shieldDamage = 48, hitstun = 0.48f, hitstop = 0.09f, kbX = 16.5f, kbY = 6.5f, selfVx = 23.0f, hitOffsetX = 1.0f, hitOffsetY = 1.05f, hitRadius = 1.30f, multiHits = 2, cooldown = 1.8f, ultGain = 12f },
                new MoveSpec { id = MoveId.SpecUp, displayName = "Штопор берсерка", anim = MoveAnimStyle.HammerUpper, flags = MoveFlags.Launcher, startup = 0.10f, active = 0.28f, recovery = 0.22f, damage = 100, shieldDamage = 36, hitstun = 0.46f, hitstop = 0.075f, kbX = 5.5f, kbY = 15.2f, selfVx = 4.5f, selfVy = 18.2f, hitOffsetX = 0.45f, hitOffsetY = 1.25f, hitRadius = 1.42f, multiHits = 3, cooldown = 1.6f, ultGain = 11f },
                new MoveSpec { id = MoveId.SpecDown, displayName = "Боевой клич (-60 HP)", anim = MoveAnimStyle.StaffNova, flags = MoveFlags.BloodlustRoar | MoveFlags.ShockwaveGround, startup = 0.12f, active = 0.14f, recovery = 0.20f, damage = 58, shieldDamage = 36, hitstun = 0.42f, hitstop = 0.08f, kbX = 12.0f, kbY = 8.5f, hitOffsetX = 0.0f, hitOffsetY = 1.0f, hitRadius = 3.1f, cooldown = 4.2f, ultGain = 20f },

                new MoveSpec { id = MoveId.Ultimate, displayName = "КРОВАВЫЙ ВИХРЬ", anim = MoveAnimStyle.UltimateStorm, flags = MoveFlags.Ultimate | MoveFlags.InvulnerableActive | MoveFlags.FreeFlight | MoveFlags.PullIn | MoveFlags.WallBounce, startup = 0.22f, active = 0.72f, recovery = 0.24f, damage = 255, shieldDamage = 135, hitstun = 0.72f, hitstop = 0.10f, kbX = 21.0f, kbY = 13.0f, hitOffsetX = 0.0f, hitOffsetY = 1.1f, hitRadius = 2.65f, multiHits = 5, ultGain = 0f },
            };

            return new FighterArchetype
            {
                id = FighterId.Berserk,
                name = "БЕРСЕРК КРОВИ",
                title = "Безумный Фанатик",
                archetypeTag = "ЯРОСТЬ · ТЕСАКИ · КРОВЬ",
                description = "Изувеченный фанатик в цепях с парными окровавленными тесаками. Чем меньше HP, тем страшнее его удары (+45% урона и +25% скорости!). Кровавый клич жертвует HP ради безумия.",
                moveHints = new[]
                {
                    "Пассивка ЯРОСТЬ: Чем ниже HP, тем выше урон (до +45%) и скорость (+25%)!",
                    "Спец (Нейтрал): Бросок тесака — вращающийся топор-бумеранг",
                    "Спец (Вбок): Безумный натиск — свирепый 2-ударный прорыв сквозь врага",
                    "Спец (Вверх): Вихрь тесаков — 3-ударный вертикальный смерч клинков",
                    "Спец (Вниз): КРОВАВЫЙ ОБЕТ — тратит 60 HP, даёт +35% урон/скорость и +20% Ульты!",
                    "Ульта [R/F]: КРОВАВАЯ БОЙНЯ — управляемый WASD-ураган тесаков",
                },
                weapon = WeaponKind.TwinAxes,
                primaryColor = new Color(0.14f, 0.08f, 0.08f),
                secondaryColor = new Color(0.82f, 0.10f, 0.10f),
                accentColor = new Color(0.96f, 0.22f, 0.12f),
                skinColor = new Color(0.84f, 0.68f, 0.58f),
                heightScale = 1.08f,
                widthScale = 1.10f,
                limbThickness = 1.12f,
                headScale = 0.98f,
                hasPauldrons = true,
                maxHp = 1060f,
                runSpeed = 10.6f,
                accel = 80f,
                airSpeed = 8.8f,
                airAccel = 52f,
                jumpVel = 15.2f,
                doubleJumpVel = 14.2f,
                maxJumps = 2,
                gravity = 38f,
                fastFallGravity = 66f,
                weight = 1.06f,
                statSpeed = 8,
                statPower = 9,
                statCombo = 8,
                statDefense = 6,
                moves = m.ToArray(),
            };
        }
    }
}
