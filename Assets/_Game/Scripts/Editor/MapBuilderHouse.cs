using UnityEditor;
using UnityEngine;

namespace FPS.EditorTools
{
    /// <summary>
    /// "Резиденция" (Map_House): a large, tactical 3-story destructible mansion + landscaped compound designed
    /// specifically for full-world destruction (inspired by Rainbow Six Siege's House/Villa & The Finals).
    ///
    /// Every wall, inter-story floor slab, roof panel, parapet, barricade, and piece of furniture is constructed from
    /// solid BoxCollider cube primitives (WorldDestruction BoxCarve / WholeProp) plus Destructible crates & sandbags —
    /// zero hollow imported shells, so every breach leaves clean volumetric cross-sections and solid debris.
    ///
    /// Layout (compound 58 x 50 m; mansion 36 x 24 m across 3 playable levels):
    ///  - Floor 1 (y = 0.0): Grand Foyer & central staircase, Living Room, Kitchen & Dining, Central Hall,
    ///    Study/Library, 2-Car Garage & Workshop with East staircase.
    ///  - Floor 2 (y = 3.6, destructible wood/plaster floor slabs): Atrium Gallery, Master Bedroom + West Balcony,
    ///    Billiard & Bar Lounge, Tactical Server/War Room + East Balcony, Armory/Gym.
    ///  - Floor 3 (y = 7.2, destructible floor slabs): Penthouse Lounge, Observatory/Sniper Den, and wrap-around
    ///    Open Roof Terraces with waist-high parapets and breachable skylights.
    ///  - Yard: Front driveway with Security Gatehouse & armored van, Back Patio & BBQ Pergola, West Garden Shed,
    ///    East Staging Yard, plus exterior flanking stairs up to both Floor 2 balconies.
    /// </summary>
    public static partial class RangeBuilder
    {
        const float HouseH1 = 3.6f;
        const float HouseH2 = 7.2f;
        const float HouseH3 = 10.8f;

        [MenuItem("Tools/FPS/Maps/House (Destruction)")]
        public static void MHouse() => BuildHouse();

        static void BuildHouse()
        {
            var light = new LightPreset
            {
                name = "House",
                sunIntensity = 1.65f,
                sunColor = new Color(1f, 0.87f, 0.7f),
                sunEuler = new Vector3(28f, 138f, 0f),
                ambSky = new Color(0.52f, 0.6f, 0.74f),
                ambEquator = new Color(0.48f, 0.45f, 0.42f),
                ambGround = new Color(0.24f, 0.22f, 0.2f),
                fogColor = new Color(0.68f, 0.64f, 0.58f),
                fogStart = 45f,
                fogEnd = 210f,
                skyTint = new Color(0.55f, 0.54f, 0.56f),
                atmosphere = 1.25f,
                skyExposure = 1.18f,
                exposure = 0.25f,
                contrast = 14f,
                saturation = 8f,
                bloom = 0.65f,
                probeCenter = new Vector3(0f, 5f, 0f),
                probeSize = new Vector3(90f, 34f, 90f)
            };

            (float, float, float, float)[] spawns =
            {
                // Yard (South, North, West, East)
                (-16f, 0f, -20.5f, 25f),
                (16f, 0f, -20.5f, -25f),
                (0f, 0f, -21.5f, 0f),
                (-15f, 0f, 19.5f, 155f),
                (15f, 0f, 19.5f, -155f),
                (0f, 0f, 20.5f, 180f),
                (-24.5f, 0f, -6f, 90f),
                (24.5f, 0f, -6f, -90f),
                // Floor 1 interior
                (-12f, 0f, -7.5f, 45f),   // Living Room
                (-12f, 0f, 6.5f, 135f),   // Kitchen
                (11.5f, 0f, 7.5f, -135f), // Library
                (11.5f, 0f, -8.5f, -45f), // Garage
                // Floor 2 interior
                (-12f, HouseH1, -8.5f, 35f),   // Master Bedroom
                (-12f, HouseH1, 7.5f, 145f),   // Billiard Lounge
                (11.5f, HouseH1, 7.5f, -145f), // Server / War Room
                (11.5f, HouseH1, -8.5f, -35f), // Armory / Gym
                // Floor 3 Penthouse & Roof
                (-7f, HouseH2, 1f, 90f),       // Penthouse Lounge
                (8f, HouseH2, 2f, -90f),       // Observatory
            };

            BuildDM("Map_House", "Резиденция", light, HouseLayout, spawns);
            Debug.Log("[FPS] Map_House built");
        }

        static void HouseLayout(Transform env)
        {
            // ---- Procedural URP materials (clean, solid, readable in sunlight & interiors)
            var grass = TexLit("HSE_Grass", NoiseTexture("HSE_GrassTex", new Color(0.24f, 0.36f, 0.19f), new Color(0.32f, 0.45f, 0.24f), 6f, 31), new Vector2(22f, 22f), 0.08f);
            var driveway = TexLit("HSE_Driveway", NoiseTexture("HSE_DriveTex", new Color(0.28f, 0.28f, 0.3f), new Color(0.36f, 0.36f, 0.38f), 5f, 32), new Vector2(12f, 12f), 0.14f);
            var stone = TexLit("HSE_Stone", NoiseTexture("HSE_StoneTex", new Color(0.56f, 0.53f, 0.48f), new Color(0.66f, 0.63f, 0.58f), 4f, 33), new Vector2(10f, 10f), 0.15f);
            var extPlaster = TexLit("HSE_PlasterExt", NoiseTexture("HSE_PlasterExtTex", new Color(0.84f, 0.79f, 0.71f), new Color(0.91f, 0.87f, 0.79f), 3f, 34), new Vector2(6f, 3f), 0.12f);
            var brick = TexLit("HSE_Brick", NoiseTexture("HSE_BrickTex", new Color(0.58f, 0.31f, 0.23f), new Color(0.68f, 0.38f, 0.29f), 8f, 35), new Vector2(8f, 4f), 0.15f);
            var oakFloor = TexLit("HSE_WoodFloor", NoiseTexture("HSE_WoodFloorTex", new Color(0.52f, 0.36f, 0.22f), new Color(0.62f, 0.45f, 0.29f), 7f, 36), new Vector2(8f, 8f), 0.26f);
            var garageFloor = TexLit("HSE_ConcreteFloor", NoiseTexture("HSE_ConcFloorTex", new Color(0.45f, 0.46f, 0.48f), new Color(0.53f, 0.54f, 0.56f), 5f, 37), new Vector2(6f, 6f), 0.18f);
            var tileFloor = TexLit("HSE_TileFloor", NoiseTexture("HSE_TileTex", new Color(0.76f, 0.74f, 0.7f), new Color(0.84f, 0.82f, 0.78f), 9f, 38), new Vector2(8f, 8f), 0.34f);

            // Room-coded drywall / plaster interior walls (makes callouts & orientation instant!)
            var wallCream = Lit("HSE_PlasterCream", new Color(0.85f, 0.81f, 0.74f), 0f, 0.14f);
            var wallSage = Lit("HSE_PlasterSage", new Color(0.64f, 0.73f, 0.65f), 0f, 0.14f);
            var wallSlate = Lit("HSE_PlasterSlate", new Color(0.54f, 0.6f, 0.68f), 0f, 0.16f);
            var wallWarm = Lit("HSE_PlasterWarm", new Color(0.82f, 0.67f, 0.54f), 0f, 0.14f);

            // Wood, furniture, tactical accents
            var wood = Lit("HSE_Wood", new Color(0.54f, 0.37f, 0.22f), 0f, 0.24f);
            var darkWood = Lit("HSE_WoodDark", new Color(0.32f, 0.21f, 0.13f), 0f, 0.28f);
            var plank = Lit("HSE_WoodPlank", new Color(0.66f, 0.49f, 0.31f), 0f, 0.2f);
            var steel = Lit("HSE_MetalSteel", new Color(0.28f, 0.3f, 0.34f), 0.68f, 0.4f);
            var darkMetal = Lit("HSE_MetalDark", new Color(0.14f, 0.15f, 0.17f), 0.72f, 0.42f);
            var roofMat = Lit("HSE_RoofConcrete", new Color(0.42f, 0.43f, 0.46f), 0f, 0.14f);
            var trim = Lit("HSE_Trim", new Color(0.92f, 0.9f, 0.86f), 0f, 0.2f);
            var leather = Lit("HSE_WoodLeather", new Color(0.36f, 0.17f, 0.13f), 0f, 0.38f);
            var fabricBlue = Lit("HSE_WoodFabric", new Color(0.22f, 0.34f, 0.48f), 0f, 0.15f);
            var feltGreen = Lit("HSE_WoodFelt", new Color(0.14f, 0.46f, 0.25f), 0f, 0.12f);
            var marble = Lit("HSE_Marble", new Color(0.88f, 0.87f, 0.85f), 0.05f, 0.55f);
            var hedge = Lit("HSE_WoodHedge", new Color(0.2f, 0.38f, 0.18f), 0f, 0.08f);
            var sandbagM = Lit("HSE_Sandbag", new Color(0.58f, 0.52f, 0.39f), 0f, 0.1f);
            var vanBody = Lit("HSE_MetalVan", new Color(0.18f, 0.24f, 0.32f), 0.55f, 0.48f);
            var bulbWarm = Emissive("HSE_BulbWarm", new Color(1f, 0.88f, 0.68f), 3.6f);
            var bulbCool = Emissive("HSE_BulbCool", new Color(0.84f, 0.92f, 1f), 3.2f);
            var skylightMat = Lit("HSE_GlassSkylight", new Color(0.62f, 0.8f, 0.92f), 0.1f, 0.75f);

            var root = new GameObject("HouseCompound").transform;
            root.SetParent(env, false);

            // ---- Solid foundation earth (named BaseGround -> indestructible in WorldDestruction so you never fall into void)
            var baseGround = Prim(PrimitiveType.Cube, "BaseGround", root, new Vector3(0f, -0.5f, 0f), new Vector3(130f, 1f, 130f), grass, null, true, true);
            baseGround.AddComponent<SurfaceTag>().kind = SurfaceKind.Concrete;

            // Driveway & patio decorative thin non-colliding surfaces on BaseGround
            Prim(PrimitiveType.Cube, "DrivewayVis", root, new Vector3(12f, 0.008f, -18.5f), new Vector3(14f, 0.016f, 13f), driveway, null, false, true);
            Prim(PrimitiveType.Cube, "FrontWalkVis", root, new Vector3(0f, 0.008f, -18.5f), new Vector3(6.4f, 0.016f, 13f), stone, null, false, true);
            Prim(PrimitiveType.Cube, "BackPatioVis", root, new Vector3(0f, 0.008f, 17.5f), new Vector3(26f, 0.016f, 11f), stone, null, false, true);
            Prim(PrimitiveType.Cube, "HouseFloor1Vis", root, new Vector3(-6f, 0.01f, 0f), new Vector3(24f, 0.02f, 24f), oakFloor, null, false, true);
            Prim(PrimitiveType.Cube, "GarageFloor1Vis", root, new Vector3(12f, 0.01f, -5f), new Vector3(12f, 0.02f, 14f), garageFloor, null, false, true);
            Prim(PrimitiveType.Cube, "KitchenFloor1Vis", root, new Vector3(-12f, 0.012f, 6f), new Vector3(12f, 0.02f, 12f), tileFloor, null, false, true);

            // ---- Arena bounds & outside NoNav
            var area = Rect.MinMaxRect(-29.2f, -25.2f, 29.2f, 25.2f);
            PackBounds(root, area, -1f, 28f);
            void NoNav(float x0, float z0, float x1, float z1)
            {
                var go = new GameObject("NoNav");
                go.transform.SetParent(root, false);
                go.transform.position = new Vector3((x0 + x1) * 0.5f, 6f, (z0 + z1) * 0.5f);
                var v = go.AddComponent<Unity.AI.Navigation.NavMeshModifierVolume>();
                v.center = Vector3.zero;
                v.size = new Vector3(x1 - x0, 18f, z1 - z0);
                v.area = 1;
            }
            NoNav(-65f, -65f, area.xMin, 65f);
            NoNav(area.xMax, -65f, 65f, 65f);
            NoNav(area.xMin, -65f, area.xMax, area.yMin);
            NoNav(area.xMin, area.yMax, area.xMax, 65f);

            // ---- Helpers for solid destructible architectural pieces
            GameObject SolidPiece(string name, Transform parent, Vector3 pos, Vector3 size, Material mat, SurfaceKind kind, float yaw = 0f)
            {
                var go = Prim(PrimitiveType.Cube, name, parent, pos, size, mat, yaw != 0f ? Quaternion.Euler(0f, yaw, 0f) : null, true, true);
                go.AddComponent<SurfaceTag>().kind = kind;
                return go;
            }

            void WoodSlab(string name, Transform parent, float minX, float minZ, float maxX, float maxZ, float topY, Material mat, float thick = 0.28f)
            {
                var go = Prim(PrimitiveType.Cube, name, parent,
                    new Vector3((minX + maxX) * 0.5f, topY - thick * 0.5f, (minZ + maxZ) * 0.5f),
                    new Vector3(maxX - minX, thick, maxZ - minZ), mat, null, true, true);
                go.AddComponent<SurfaceTag>().kind = SurfaceKind.Wood;
            }

            void CeilingLight(Transform parent, Vector3 pos, Color color, float intensity, float range, Material bulb)
            {
                Prim(PrimitiveType.Cube, "CeilingFixture", parent, pos + Vector3.up * 0.04f, new Vector3(0.55f, 0.08f, 0.55f), bulb, null, false, true);
                var lgo = new GameObject("RoomLight");
                lgo.transform.SetParent(parent, false);
                lgo.transform.position = pos - Vector3.up * 0.25f;
                var l = lgo.AddComponent<Light>();
                l.type = LightType.Point;
                l.color = color;
                l.intensity = intensity;
                l.range = range;
                l.shadows = LightShadows.None;
            }

            void WoodWall(Transform parent, Vector3 a, Vector3 b, float baseY, float h, float t, Material m, params Vector4[] openings)
            {
                var holder = new GameObject("WoodPartition").transform;
                holder.SetParent(parent, false);
                holder.gameObject.AddComponent<SurfaceTag>().kind = SurfaceKind.Wood;
                Wall(holder, a, b, baseY, h, t, m, openings);
            }

            // ================================================================ PERIMETER COMPOUND WALL
            Room(root, -29f, -25f, 29f, 25f, 0f, 3.2f, 0.45f, brick);
            // Decorative pillars along perimeter
            for (float x = -24f; x <= 24f; x += 12f)
            {
                SolidPiece("FencePillar", root, new Vector3(x, 1.75f, -24.8f), new Vector3(0.75f, 3.5f, 0.75f), stone, SurfaceKind.Concrete);
                SolidPiece("FencePillar", root, new Vector3(x, 1.75f, 24.8f), new Vector3(0.75f, 3.5f, 0.75f), stone, SurfaceKind.Concrete);
            }

            // ================================================================ FLOOR 1 (y = 0 .. 3.6)
            var f1 = new GameObject("Floor1").transform;
            f1.SetParent(root, false);

            // Exterior shell of Mansion Floor 1 (x: -18..18, z: -12..12)
            // South wall: Living Room windows, Grand Foyer double entrance (center at x=0 => along=18), Garage wide openings (along=27, 32.5)
            // North wall: Kitchen windows + patio door (along=10), Central Hall double patio doors (along=18), Library windows (along=26, 31)
            // West wall: Living Room door/window (along=6), Kitchen door (along=18)
            // East wall: Garage side door (along=6), Library window/door (along=18)
            Room(f1, -18f, -12f, 18f, 12f, 0f, HouseH1, 0.34f, extPlaster,
                south: new[]
                {
                    Window(6f, 2.8f, 0.95f, 2.45f),
                    Window(11f, 2.2f, 0.95f, 2.45f),
                    Door(18f, 2.8f, 2.75f),
                    Door(27f, 3.2f, 2.75f),
                    Door(32.5f, 3.2f, 2.75f),
                },
                north: new[]
                {
                    Window(5f, 2.6f, 1.0f, 2.45f),
                    Door(10f, 1.6f, 2.5f),
                    Door(18f, 2.8f, 2.7f),
                    Window(26f, 2.4f, 0.95f, 2.45f),
                    Door(31.5f, 1.6f, 2.5f),
                },
                west: new[]
                {
                    Window(6f, 2.6f, 0.95f, 2.45f),
                    Door(18f, 1.8f, 2.5f),
                },
                east: new[]
                {
                    Door(5.5f, 1.8f, 2.5f),
                    Window(18f, 2.6f, 0.95f, 2.45f),
                });

            // Breaching-ready wooden barricade over the second garage bay (east bay, x = 14.5, z = -12)
            SolidPiece("GarageBarricade_Wood", f1, new Vector3(14.5f, 1.35f, -12f), new Vector3(3.1f, 2.7f, 0.16f), plank, SurfaceKind.Wood);

            // Interior Floor 1 destructible partitions (Wood/Plaster, 0.24m thick -> 1-hit Hammer or fast gun breach!)
            // West wing divider (x = -6, z = -12..12) with doors to Living Room (-7) and Kitchen (+6)
            WoodWall(f1, new Vector3(-6f, 0f, -12f), new Vector3(-6f, 0f, 12f), 0f, HouseH1, 0.24f, wallCream,
                Door(5f, 2.0f, 2.5f), Door(18f, 2.0f, 2.5f));
            // East wing divider (x = 6, z = -12..12) with doors to Garage (-7) and Library (+7)
            WoodWall(f1, new Vector3(6f, 0f, -12f), new Vector3(6f, 0f, 12f), 0f, HouseH1, 0.24f, wallSage,
                Door(5f, 2.0f, 2.5f), Door(19f, 2.0f, 2.5f));
            // Living Room <-> Kitchen divider (z = 0, x = -18..-6) with doorway in middle
            WoodWall(f1, new Vector3(-18f, 0f, 0f), new Vector3(-6f, 0f, 0f), 0f, HouseH1, 0.24f, wallWarm,
                Door(6f, 2.0f, 2.5f));
            // Garage <-> Library divider (z = 2, x = 6..18) with doorway on left
            WoodWall(f1, new Vector3(6f, 0f, 2f), new Vector3(18f, 0f, 2f), 0f, HouseH1, 0.24f, wallSlate,
                Door(3.5f, 1.8f, 2.5f));

            // ---- Floor 1 Staircases
            // 1. Grand Foyer Staircase (center x=0, z=-5.2 -> +0.2, width 2.6)
            Stairs(f1, new Vector3(0f, 0f, -5.2f), Vector3.forward, 2.6f, HouseH1, darkWood);
            // 2. Garage East Staircase (x=16.0, z=-3.5 -> +1.9, width 2.0)
            Stairs(f1, new Vector3(16.0f, 0f, -3.5f), Vector3.forward, 2.0f, HouseH1, steel);

            // ---- Floor 1 Furniture & Tactical Cover (100% solid cubes + Destructible crates/sandbags)
            // Grand Foyer: reception counter + twin columns
            SolidPiece("FoyerDesk_Wood", f1, new Vector3(0f, 0.55f, -8.8f), new Vector3(3.0f, 1.1f, 0.85f), darkWood, SurfaceKind.Wood);
            SolidPiece("FoyerPillar", f1, new Vector3(-3.4f, 1.8f, -8.5f), new Vector3(0.45f, HouseH1, 0.45f), marble, SurfaceKind.Concrete);
            SolidPiece("FoyerPillar", f1, new Vector3(3.4f, 1.8f, -8.5f), new Vector3(0.45f, HouseH1, 0.45f), marble, SurfaceKind.Concrete);
            // Living Room: L-sofa, coffee table, fireplace, TV console
            SolidPiece("SofaMain_Wood", f1, new Vector3(-12.5f, 0.48f, -4.5f), new Vector3(3.4f, 0.96f, 1.05f), leather, SurfaceKind.Wood);
            SolidPiece("SofaSide_Wood", f1, new Vector3(-14.6f, 0.48f, -6.4f), new Vector3(1.05f, 0.96f, 2.8f), leather, SurfaceKind.Wood);
            SolidPiece("CoffeeTable_Wood", f1, new Vector3(-12.2f, 0.28f, -6.5f), new Vector3(1.8f, 0.56f, 1.1f), darkWood, SurfaceKind.Wood);
            SolidPiece("Fireplace_Brick", f1, new Vector3(-17.3f, 1.8f, -6f), new Vector3(1.0f, HouseH1, 2.6f), brick, SurfaceKind.Concrete);
            SolidPiece("TVConsole_Wood", f1, new Vector3(-9.5f, 0.45f, -11.1f), new Vector3(2.8f, 0.9f, 0.7f), darkWood, SurfaceKind.Wood);
            // Kitchen & Dining: central island, dining table, cabinets
            SolidPiece("KitchenIsland_Wood", f1, new Vector3(-12.5f, 0.52f, 5.2f), new Vector3(3.8f, 1.04f, 1.35f), marble, SurfaceKind.Concrete);
            SolidPiece("KitchenCounter_Wood", f1, new Vector3(-13.5f, 0.5f, 11.1f), new Vector3(6.5f, 1.0f, 0.9f), wood, SurfaceKind.Wood);
            SolidPiece("DiningTable_Wood", f1, new Vector3(-9.2f, 0.42f, 8.6f), new Vector3(2.8f, 0.84f, 1.3f), darkWood, SurfaceKind.Wood);
            Crate(f1, new Vector3(-16.2f, 0f, 2.2f), 1.05f, 8f, plank);
            // Central North Hall: sandbag choke cover + crates
            Sandbags(f1, new Vector3(0f, 0f, 6.2f), 0f, 3.2f, sandbagM, 4);
            Crate(f1, new Vector3(-3.8f, 0f, 9.2f), 1.1f, 15f, plank);
            Crate(f1, new Vector3(3.8f, 0f, 9.2f), 1.1f, -12f, plank);
            // Study / Library: tall destructible bookshelves + executive desk
            SolidPiece("Bookshelf_Wood", f1, new Vector3(9.2f, 1.25f, 7.2f), new Vector3(0.7f, 2.5f, 3.8f), darkWood, SurfaceKind.Wood);
            SolidPiece("Bookshelf_Wood", f1, new Vector3(13.8f, 1.25f, 7.2f), new Vector3(0.7f, 2.5f, 3.8f), darkWood, SurfaceKind.Wood);
            SolidPiece("ExecDesk_Wood", f1, new Vector3(11.5f, 0.45f, 4.4f), new Vector3(2.4f, 0.9f, 1.1f), darkWood, SurfaceKind.Wood);
            // Garage: solid-block armored SUV + workbench + crates
            HouseVehicle(f1, new Vector3(10.8f, 0f, -6.2f), 0f, vanBody, darkMetal, steel);
            SolidPiece("Workbench_Wood", f1, new Vector3(7.1f, 0.5f, -3.5f), new Vector3(1.0f, 1.0f, 3.8f), wood, SurfaceKind.Wood);
            Crate(f1, new Vector3(13.5f, 0f, -0.5f), 1.15f, 12f, plank);
            Crate(f1, new Vector3(13.5f, 1.15f, -0.5f), 0.95f, -8f, plank);

            // Floor 1 warm interior lights
            Color warmL = new Color(1f, 0.86f, 0.66f), coolL = new Color(0.84f, 0.92f, 1f);
            CeilingLight(f1, new Vector3(0f, HouseH1 - 0.3f, -7.5f), warmL, 3.4f, 14f, bulbWarm);
            CeilingLight(f1, new Vector3(0f, HouseH1 - 0.3f, 6f), warmL, 3.0f, 14f, bulbWarm);
            CeilingLight(f1, new Vector3(-12f, HouseH1 - 0.3f, -6f), warmL, 3.2f, 14f, bulbWarm);
            CeilingLight(f1, new Vector3(-12f, HouseH1 - 0.3f, 6f), coolL, 3.2f, 14f, bulbCool);
            CeilingLight(f1, new Vector3(12f, HouseH1 - 0.3f, 7f), warmL, 3.0f, 14f, bulbWarm);
            CeilingLight(f1, new Vector3(11.5f, HouseH1 - 0.3f, -5f), coolL, 3.4f, 15f, bulbCool);

            // ================================================================ FLOOR 2 SLABS (y = 3.6, 100% DESTRUCTIBLE!)
            var f2 = new GameObject("Floor2").transform;
            f2.SetParent(root, false);

            // Room-by-room destructible oak floor slabs (leaving clean stairwell openings for Grand & Garage stairs!)
            WoodSlab("Floor2_MasterBed_Wood", f2, -18f, -12f, -6f, 0f, HouseH1, oakFloor);
            WoodSlab("Floor2_Billiard_Wood", f2, -18f, 0f, -6f, 12f, HouseH1, oakFloor);
            WoodSlab("Floor2_ServerRoom_Wood", f2, 6f, 2f, 18f, 12f, HouseH1, oakFloor);
            // Armory slab (stops at x = 14.8 for Garage stairs z=-3.8..1.9, plus south-east strip z=-12..-3.8)
            WoodSlab("Floor2_ArmoryMain_Wood", f2, 6f, -12f, 14.8f, 2f, HouseH1, oakFloor);
            WoodSlab("Floor2_ArmorySE_Wood", f2, 14.8f, -12f, 18f, -3.8f, HouseH1, oakFloor);
            // Center Atrium Gallery around Grand Stairwell (stair opening: x=-1.6..1.6, z=-5.6..0.2)
            WoodSlab("Floor2_AtriumSouth_Wood", f2, -6f, -12f, 6f, -5.6f, HouseH1, oakFloor);
            WoodSlab("Floor2_AtriumNorth_Wood", f2, -6f, 0.2f, 6f, 12f, HouseH1, oakFloor);
            WoodSlab("Floor2_AtriumWest_Wood", f2, -6f, -5.6f, -1.6f, 0.2f, HouseH1, oakFloor);
            WoodSlab("Floor2_AtriumEast_Wood", f2, 1.6f, -5.6f, 6f, 0.2f, HouseH1, oakFloor);

            // Railings around Grand Stairwell & Garage Stairwell on Floor 2
            Railing(f2, new Vector3(-1.6f, 0f, -5.6f), new Vector3(-1.6f, 0f, 0.2f), HouseH1, darkWood);
            Railing(f2, new Vector3(1.6f, 0f, -5.6f), new Vector3(1.6f, 0f, 0.2f), HouseH1, darkWood);
            Railing(f2, new Vector3(-1.6f, 0f, -5.6f), new Vector3(1.6f, 0f, -5.6f), HouseH1, darkWood);
            Railing(f2, new Vector3(14.8f, 0f, -3.8f), new Vector3(14.8f, 0f, 1.9f), HouseH1, steel);
            Railing(f2, new Vector3(14.8f, 0f, -3.8f), new Vector3(17.8f, 0f, -3.8f), HouseH1, steel);

            // Exterior West & East Balconies on Floor 2
            WoodSlab("BalconyWest_Wood", f2, -22f, -10.5f, -18f, -0.8f, HouseH1, plank);
            Railing(f2, new Vector3(-21.9f, 0f, -10.4f), new Vector3(-21.9f, 0f, -0.9f), HouseH1, darkMetal);
            Railing(f2, new Vector3(-21.9f, 0f, -10.4f), new Vector3(-18.1f, 0f, -10.4f), HouseH1, darkMetal);
            SolidPiece("BalconyCol", f2, new Vector3(-21.6f, HouseH1 * 0.5f, -10.1f), new Vector3(0.35f, HouseH1, 0.35f), stone, SurfaceKind.Concrete);
            SolidPiece("BalconyCol", f2, new Vector3(-21.6f, HouseH1 * 0.5f, -1.2f), new Vector3(0.35f, HouseH1, 0.35f), stone, SurfaceKind.Concrete);

            WoodSlab("BalconyEast_Wood", f2, 18f, 3.8f, 22f, 10.5f, HouseH1, plank);
            Railing(f2, new Vector3(21.9f, 0f, 3.9f), new Vector3(21.9f, 0f, 10.4f), HouseH1, darkMetal);
            Railing(f2, new Vector3(18.1f, 0f, 10.4f), new Vector3(21.9f, 0f, 10.4f), HouseH1, darkMetal);
            SolidPiece("BalconyCol", f2, new Vector3(21.6f, HouseH1 * 0.5f, 4.1f), new Vector3(0.35f, HouseH1, 0.35f), stone, SurfaceKind.Concrete);
            SolidPiece("BalconyCol", f2, new Vector3(21.6f, HouseH1 * 0.5f, 10.1f), new Vector3(0.35f, HouseH1, 0.35f), stone, SurfaceKind.Concrete);

            // Exterior flanking stairs from Yard up to West & East Balconies
            Stairs(f2, new Vector3(-20.2f, 0f, 4.6f), Vector3.back, 2.0f, HouseH1, steel);
            Stairs(f2, new Vector3(20.2f, 0f, -1.6f), Vector3.forward, 2.0f, HouseH1, steel);

            // ---- Floor 2 Exterior Walls (y = 3.6 .. 7.2)
            Room(f2, -18f, -12f, 18f, 12f, HouseH1, HouseH1, 0.32f, extPlaster,
                south: new[]
                {
                    Window(6f, 2.8f, 0.95f, 2.45f),
                    Window(18f, 3.6f, 0.95f, 2.55f),
                    Window(29f, 2.8f, 0.95f, 2.45f),
                },
                north: new[]
                {
                    Window(6f, 2.8f, 0.95f, 2.45f),
                    Window(18f, 3.2f, 0.95f, 2.45f),
                    Window(30f, 2.8f, 0.95f, 2.45f),
                },
                west: new[]
                {
                    Door(5.5f, 1.8f, 2.5f),        // out to West Balcony
                    Window(18f, 2.6f, 0.95f, 2.45f),
                },
                east: new[]
                {
                    Window(6f, 2.4f, 0.95f, 2.45f),
                    Door(19f, 1.8f, 2.5f),         // out to East Balcony
                });

            // Floor 2 Interior Destructible Partitions
            WoodWall(f2, new Vector3(-6f, 0f, -12f), new Vector3(-6f, 0f, 12f), HouseH1, HouseH1, 0.24f, wallWarm,
                Door(5f, 2.0f, 2.5f), Door(18f, 2.0f, 2.5f));
            WoodWall(f2, new Vector3(6f, 0f, -12f), new Vector3(6f, 0f, 12f), HouseH1, HouseH1, 0.24f, wallSlate,
                Door(5f, 2.0f, 2.5f), Door(19f, 2.0f, 2.5f));
            WoodWall(f2, new Vector3(-18f, 0f, 0f), new Vector3(-6f, 0f, 0f), HouseH1, HouseH1, 0.24f, wallCream,
                Door(7.5f, 2.0f, 2.5f));
            WoodWall(f2, new Vector3(6f, 0f, 2f), new Vector3(18f, 0f, 2f), HouseH1, HouseH1, 0.24f, wallSage,
                Door(4.5f, 2.0f, 2.5f));

            // ---- Floor 2 -> Floor 3 Staircases (West Wing & East Wing)
            // West Staircase (x = -15.8, z = -3.5 -> +1.9, width 2.0)
            Stairs(f2, new Vector3(-15.8f, HouseH1, -3.5f), Vector3.forward, 2.0f, HouseH1, darkWood);
            // East Staircase (x = 15.8, z = 2.6 -> +8.0, width 2.0)
            Stairs(f2, new Vector3(15.8f, HouseH1, 2.6f), Vector3.forward, 2.0f, HouseH1, steel);

            // ---- Floor 2 Furniture & Tactical Cover
            // Master Bedroom (SW): king bed, wardrobe, dresser
            SolidPiece("MasterBed_Wood", f2, new Vector3(-10.5f, HouseH1 + 0.36f, -8.8f), new Vector3(2.8f, 0.72f, 2.4f), fabricBlue, SurfaceKind.Wood);
            SolidPiece("Headboard_Wood", f2, new Vector3(-10.5f, HouseH1 + 0.8f, -10.1f), new Vector3(3.0f, 1.6f, 0.25f), darkWood, SurfaceKind.Wood);
            SolidPiece("Wardrobe_Wood", f2, new Vector3(-6.9f, HouseH1 + 1.25f, -3.0f), new Vector3(0.85f, 2.5f, 2.6f), darkWood, SurfaceKind.Wood);
            // Billiard & Bar Lounge (NW): pool table + corner bar
            SolidPiece("PoolTableBase_Wood", f2, new Vector3(-11.5f, HouseH1 + 0.44f, 6.2f), new Vector3(3.2f, 0.88f, 1.75f), darkWood, SurfaceKind.Wood);
            SolidPiece("PoolTableFelt_Wood", f2, new Vector3(-11.5f, HouseH1 + 0.91f, 6.2f), new Vector3(2.9f, 0.08f, 1.45f), feltGreen, SurfaceKind.Wood);
            SolidPiece("BarCounter_Wood", f2, new Vector3(-16.2f, HouseH1 + 0.55f, 8.8f), new Vector3(2.4f, 1.1f, 0.9f), wood, SurfaceKind.Wood);
            Crate(f2, new Vector3(-8.2f, HouseH1, 10.2f), 1.0f, 20f, plank);
            // Server / War Room (NE): server racks + conference table
            SolidPiece("ServerRack_Metal", f2, new Vector3(8.5f, HouseH1 + 1.15f, 9.6f), new Vector3(1.1f, 2.3f, 2.2f), darkMetal, SurfaceKind.Metal);
            SolidPiece("ServerRack_Metal", f2, new Vector3(10.8f, HouseH1 + 1.15f, 9.6f), new Vector3(1.1f, 2.3f, 2.2f), darkMetal, SurfaceKind.Metal);
            SolidPiece("ConfTable_Wood", f2, new Vector3(10.5f, HouseH1 + 0.44f, 5.2f), new Vector3(3.4f, 0.88f, 1.4f), darkWood, SurfaceKind.Wood);
            // Armory / Gym (SE): lockers + sandbags + crates
            SolidPiece("ArmoryLocker_Metal", f2, new Vector3(7.0f, HouseH1 + 1.15f, -9.5f), new Vector3(0.85f, 2.3f, 3.2f), steel, SurfaceKind.Metal);
            Sandbags(f2, new Vector3(11.0f, HouseH1, -5.5f), 0f, 2.8f, sandbagM, 4);
            Crate(f2, new Vector3(10.5f, HouseH1, -1.2f), 1.1f, -15f, plank);
            // Atrium Gallery: tactical crates & sandbags
            Sandbags(f2, new Vector3(0f, HouseH1, 5.5f), 0f, 3.0f, sandbagM, 4);
            Crate(f2, new Vector3(-3.8f, HouseH1, -8.5f), 1.05f, 10f, plank);
            Crate(f2, new Vector3(3.8f, HouseH1, -8.5f), 1.05f, -18f, plank);

            // Floor 2 interior lights
            CeilingLight(f2, new Vector3(0f, HouseH2 - 0.3f, 5.5f), warmL, 3.2f, 14f, bulbWarm);
            CeilingLight(f2, new Vector3(0f, HouseH2 - 0.3f, -8.5f), warmL, 3.0f, 14f, bulbWarm);
            CeilingLight(f2, new Vector3(-12f, HouseH2 - 0.3f, -6f), warmL, 3.2f, 14f, bulbWarm);
            CeilingLight(f2, new Vector3(-12f, HouseH2 - 0.3f, 6f), warmL, 3.2f, 14f, bulbWarm);
            CeilingLight(f2, new Vector3(11f, HouseH2 - 0.3f, 7f), coolL, 3.2f, 14f, bulbCool);
            CeilingLight(f2, new Vector3(11f, HouseH2 - 0.3f, -6f), coolL, 3.2f, 14f, bulbCool);

            // ================================================================ FLOOR 3: PENTHOUSE & ROOF TERRACES (y = 7.2 .. 10.8)
            var f3 = new GameObject("Floor3").transform;
            f3.SetParent(root, false);

            // Destructible Floor 3 slabs (leaving openings for West stairs x=-17..-14.6, z=-3.8..1.9 and East stairs x=14.6..17, z=2.3..8.0)
            WoodSlab("Floor3_Center_Wood", f3, -14.6f, -12f, 14.6f, 12f, HouseH2, roofMat);
            // West strips around West stairs
            WoodSlab("Floor3_WestSouth_Wood", f3, -18f, -12f, -14.6f, -3.8f, HouseH2, roofMat);
            WoodSlab("Floor3_WestNorth_Wood", f3, -18f, 1.9f, -14.6f, 12f, HouseH2, roofMat);
            WoodSlab("Floor3_WestRim_Wood", f3, -18f, -3.8f, -17.0f, 1.9f, HouseH2, roofMat);
            // East strips around East stairs
            WoodSlab("Floor3_EastSouth_Wood", f3, 14.6f, -12f, 18f, 2.3f, HouseH2, roofMat);
            WoodSlab("Floor3_EastNorth_Wood", f3, 14.6f, 8.0f, 18f, 12f, HouseH2, roofMat);
            WoodSlab("Floor3_EastRim_Wood", f3, 17.0f, 2.3f, 18f, 8.0f, HouseH2, roofMat);

            // Railings around Floor 3 stairwells
            Railing(f3, new Vector3(-14.6f, 0f, -3.8f), new Vector3(-14.6f, 0f, 1.9f), HouseH2, darkWood);
            Railing(f3, new Vector3(-17.0f, 0f, -3.8f), new Vector3(-14.6f, 0f, -3.8f), HouseH2, darkWood);
            Railing(f3, new Vector3(14.6f, 0f, 2.3f), new Vector3(14.6f, 0f, 8.0f), HouseH2, steel);
            Railing(f3, new Vector3(14.6f, 0f, 2.3f), new Vector3(17.0f, 0f, 2.3f), HouseH2, steel);

            // Waist-high destructible Roof Parapet around entire mansion perimeter (y = 7.2 .. 8.4)
            Room(f3, -18f, -12f, 18f, 12f, HouseH2, 1.15f, 0.3f, extPlaster);

            // Penthouse Superstructure (x: -12..12, z: -6..7) — divided into Penthouse Lounge (west) & Observatory (east)
            Room(f3, -12f, -6f, 12f, 7f, HouseH2, HouseH1, 0.28f, extPlaster,
                south: new[] { Door(5f, 2.0f, 2.5f), Window(12f, 3.2f, 0.9f, 2.4f), Door(19f, 2.0f, 2.5f) },
                north: new[] { Window(6f, 2.8f, 0.9f, 2.4f), Door(12f, 2.2f, 2.5f), Window(18f, 2.8f, 0.9f, 2.4f) },
                west: new[] { Door(6.5f, 2.0f, 2.5f) },
                east: new[] { Door(6.5f, 2.0f, 2.5f) });
            // Destructible divider between Penthouse Lounge & Observatory
            WoodWall(f3, new Vector3(1f, 0f, -6f), new Vector3(1f, 0f, 7f), HouseH2, HouseH1, 0.24f, wallCream,
                Door(6.5f, 2.0f, 2.5f));
            // Penthouse roof (with central breachable skylight panel!)
            WoodSlab("PenthouseRoofW_Wood", f3, -12.3f, -6.3f, -2.5f, 7.3f, HouseH3, roofMat);
            WoodSlab("PenthouseRoofE_Wood", f3, 2.5f, -6.3f, 12.3f, 7.3f, HouseH3, roofMat);
            WoodSlab("PenthouseRoofS_Wood", f3, -2.5f, -6.3f, 2.5f, -2.0f, HouseH3, roofMat);
            WoodSlab("PenthouseRoofN_Wood", f3, -2.5f, 3.0f, 2.5f, 7.3f, HouseH3, roofMat);
            SolidPiece("Skylight_Glass", f3, new Vector3(0f, HouseH3 - 0.1f, 0.5f), new Vector3(5.0f, 0.16f, 5.0f), skylightMat, SurfaceKind.Concrete);

            // Penthouse & Roof Terrace tactical props
            SolidPiece("PentSofa_Wood", f3, new Vector3(-6.5f, HouseH2 + 0.48f, 3.8f), new Vector3(3.2f, 0.96f, 1.0f), leather, SurfaceKind.Wood);
            SolidPiece("ObsDesk_Wood", f3, new Vector3(7.0f, HouseH2 + 0.45f, -1.5f), new Vector3(2.4f, 0.9f, 1.1f), darkWood, SurfaceKind.Wood);
            Sandbags(f3, new Vector3(6.5f, HouseH2, 4.2f), 0f, 2.6f, sandbagM, 4);
            Crate(f3, new Vector3(-9.5f, HouseH2, -3.5f), 1.05f, 12f, plank);
            Crate(f3, new Vector3(0f, HouseH2, -9.5f), 1.1f, 0f, plank);
            Crate(f3, new Vector3(1.2f, HouseH2, -9.5f), 0.95f, 22f, plank);
            // Roof HVAC units (solid metal blocks)
            SolidPiece("HVAC_Metal", f3, new Vector3(-8.5f, HouseH2 + 0.65f, 9.6f), new Vector3(2.2f, 1.3f, 1.4f), steel, SurfaceKind.Metal);
            SolidPiece("HVAC_Metal", f3, new Vector3(8.5f, HouseH2 + 0.65f, -9.4f), new Vector3(2.2f, 1.3f, 1.4f), steel, SurfaceKind.Metal);

            CeilingLight(f3, new Vector3(-5.5f, HouseH3 - 0.3f, 0.5f), warmL, 3.2f, 14f, bulbWarm);
            CeilingLight(f3, new Vector3(6.5f, HouseH3 - 0.3f, 0.5f), coolL, 3.2f, 14f, bulbCool);

            // ================================================================ EXTERIOR TACTICAL GROUNDS
            var yard = new GameObject("Yard").transform;
            yard.SetParent(root, false);

            // South Front Courtyard: Security Gatehouse (SW), Armored Van (SE Driveway), Low Garden Walls & Hedges
            Room(yard, -13f, -24f, -7.5f, -19.5f, 0f, 3.0f, 0.26f, brick,
                north: new[] { Door(2.75f, 1.4f, 2.3f) },
                east: new[] { Window(2.25f, 1.8f, 1.0f, 2.2f) },
                west: new[] { Window(2.25f, 1.8f, 1.0f, 2.2f) });
            WoodSlab("GatehouseRoof_Wood", yard, -13.3f, -24.3f, -7.2f, -19.2f, 3.25f, darkWood, 0.25f);
            HouseVehicle(yard, new Vector3(12f, 0f, -18.5f), 14f, vanBody, darkMetal, steel);

            // Low tactical cover walls & hedges in front yard
            SolidPiece("GardenWall_Brick", yard, new Vector3(-4.5f, 0.6f, -17.5f), new Vector3(3.8f, 1.2f, 0.4f), brick, SurfaceKind.Concrete);
            SolidPiece("GardenWall_Brick", yard, new Vector3(4.5f, 0.6f, -17.5f), new Vector3(3.8f, 1.2f, 0.4f), brick, SurfaceKind.Concrete);
            SolidPiece("Hedge_Wood", yard, new Vector3(-21f, 0.65f, -16f), new Vector3(5.5f, 1.3f, 1.1f), hedge, SurfaceKind.Wood);
            SolidPiece("Hedge_Wood", yard, new Vector3(22f, 0.65f, -16f), new Vector3(4.5f, 1.3f, 1.1f), hedge, SurfaceKind.Wood);
            Sandbags(yard, new Vector3(0f, 0f, -16.8f), 0f, 3.0f, sandbagM, 4);

            // North Back Patio: Brick BBQ Bar, Pergola, Patio Tables & Crates
            SolidPiece("BBQBar_Brick", yard, new Vector3(0f, 0.6f, 17.5f), new Vector3(4.2f, 1.2f, 1.1f), brick, SurfaceKind.Concrete);
            // Pergola pillars + roof beams (destructible wood)
            foreach (float px in new[] { -10f, -4f })
                foreach (float pz in new[] { 15.5f, 20.5f })
                    SolidPiece("PergolaPost_Wood", yard, new Vector3(px, 1.55f, pz), new Vector3(0.28f, 3.1f, 0.28f), darkWood, SurfaceKind.Wood);
            for (float bz = 15.5f; bz <= 20.6f; bz += 1.25f)
                SolidPiece("PergolaBeam_Wood", yard, new Vector3(-7f, 3.15f, bz), new Vector3(6.6f, 0.18f, 0.22f), darkWood, SurfaceKind.Wood);
            SolidPiece("PatioTable_Wood", yard, new Vector3(-7f, 0.42f, 18f), new Vector3(2.4f, 0.84f, 1.2f), wood, SurfaceKind.Wood);
            SolidPiece("PatioBench_Wood", yard, new Vector3(8.5f, 0.55f, 17.5f), new Vector3(3.2f, 1.1f, 1.0f), stone, SurfaceKind.Concrete);
            Crate(yard, new Vector3(13f, 0f, 16.5f), 1.15f, 18f, plank);
            Crate(yard, new Vector3(-13.5f, 0f, 16.5f), 1.15f, -14f, plank);

            // West Garden Shed (fully destructible wood!) + lumber cover
            Room(yard, -27.5f, 5.5f, -22.5f, 11.5f, 0f, 2.9f, 0.22f, plank,
                east: new[] { Door(3f, 1.5f, 2.3f) },
                south: new[] { Window(2.5f, 1.5f, 1.0f, 2.1f) });
            WoodSlab("ShedRoof_Wood", yard, -27.8f, 5.2f, -22.2f, 11.8f, 3.12f, darkWood, 0.22f);
            Crate(yard, new Vector3(-25f, 0f, -1.5f), 1.2f, 10f, plank);
            Crate(yard, new Vector3(-25f, 1.2f, -1.5f), 0.95f, -15f, plank);
            SolidPiece("WestWall_Brick", yard, new Vector3(-24.5f, 0.65f, -11.5f), new Vector3(0.4f, 1.3f, 4.2f), brick, SurfaceKind.Concrete);

            // East Staging Yard: crates, concrete jersey barriers, storage alcove
            SolidPiece("EastBarrier_Conc", yard, new Vector3(24.5f, 0.6f, -10f), new Vector3(0.5f, 1.2f, 4.2f), stone, SurfaceKind.Concrete);
            SolidPiece("EastBarrier_Conc", yard, new Vector3(24.5f, 0.6f, 5.5f), new Vector3(3.6f, 1.2f, 0.5f), stone, SurfaceKind.Concrete);
            Crate(yard, new Vector3(25.2f, 0f, 12f), 1.2f, -8f, plank);
            Crate(yard, new Vector3(23.8f, 0f, 12.2f), 1.1f, 15f, plank);
            Sandbags(yard, new Vector3(24.5f, 0f, -1.5f), 90f, 2.8f, sandbagM, 4);

            // Yard lamps for sunset-dusk contrast
            Lamp(yard, new Vector3(-16f, 0f, -15f), 4.8f, warmL, 2.2f, 16f, darkMetal, bulbWarm);
            Lamp(yard, new Vector3(16f, 0f, -15f), 4.8f, warmL, 2.2f, 16f, darkMetal, bulbWarm);
            Lamp(yard, new Vector3(-16f, 0f, 15f), 4.8f, warmL, 2.2f, 16f, darkMetal, bulbWarm);
            Lamp(yard, new Vector3(16f, 0f, 15f), 4.8f, warmL, 2.2f, 16f, darkMetal, bulbWarm);
            // Decorative exterior cornice bands around the facade perimeter only (never crossing interior/stairwells)
            foreach (float ty in new[] { HouseH1, HouseH2 })
            {
                Prim(PrimitiveType.Cube, "TrimS", root, new Vector3(0f, ty, -12.22f), new Vector3(36.5f, 0.18f, 0.12f), trim, null, false, true);
                Prim(PrimitiveType.Cube, "TrimN", root, new Vector3(0f, ty, 12.22f), new Vector3(36.5f, 0.18f, 0.12f), trim, null, false, true);
                Prim(PrimitiveType.Cube, "TrimW", root, new Vector3(-18.22f, ty, 0f), new Vector3(0.12f, 0.18f, 24.5f), trim, null, false, true);
                Prim(PrimitiveType.Cube, "TrimE", root, new Vector3(18.22f, ty, 0f), new Vector3(0.12f, 0.18f, 24.5f), trim, null, false, true);
            }
        }

        /// <summary>Solid-block tactical SUV/van built from BoxCollider cube primitives so it fractures cleanly.</summary>
        static void HouseVehicle(Transform parent, Vector3 pos, float yaw, Material body, Material dark, Material steel)
        {
            var root = new GameObject("TacticalVan").transform;
            root.SetParent(parent, false);
            root.position = pos;
            root.rotation = Quaternion.Euler(0f, yaw, 0f);
            root.gameObject.AddComponent<SurfaceTag>().kind = SurfaceKind.Metal;

            // Lower chassis + upper cabin + hood (all solid cubes)
            Prim(PrimitiveType.Cube, "VanChassis_Metal", root, new Vector3(0f, 0.68f, 0f), new Vector3(2.15f, 0.85f, 4.7f), body, null, true, true);
            Prim(PrimitiveType.Cube, "VanCabin_Metal", root, new Vector3(0f, 1.48f, -0.45f), new Vector3(1.98f, 0.8f, 2.95f), body, null, true, true);
            Prim(PrimitiveType.Cube, "VanBumperF_Metal", root, new Vector3(0f, 0.45f, 2.42f), new Vector3(2.18f, 0.35f, 0.25f), steel, null, false, true);
            Prim(PrimitiveType.Cube, "VanBumperR_Metal", root, new Vector3(0f, 0.45f, -2.42f), new Vector3(2.18f, 0.35f, 0.25f), steel, null, false, true);
            // Wheels (visual cubes/cylinders, non-colliding so players don't snag)
            foreach (float wx in new[] { -1.02f, 1.02f })
                foreach (float wz in new[] { -1.45f, 1.45f })
                    Prim(PrimitiveType.Cube, "Wheel", root, new Vector3(wx, 0.38f, wz), new Vector3(0.28f, 0.76f, 0.76f), dark, null, false, true);
        }
    }
}
