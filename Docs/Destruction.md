# Документация системы разрушаемости

> **Правило экономии токенов для агента:** НЕ читай `WorldDestruction.cs` (3553 строки) и `FractureMeshGen.cs` (1899 строк) целиком. Определи нужный блок по карте ниже и читай точечно через `read_file` с `StartLine` / `EndLine`.

---

## 1. Архитектура и режимы разрушения

Все статические и полу-статические объекты сцен обрабатывает `FPS.WorldDestruction` (`Singleton`), а укрытия с компонентом `FPS.Destructible` используют те же трещины и очистку следов.

При первом попадании в коллайдер `WorldDestruction.GetOrCreateState` выбирает один из трёх режимов (`StructureMode`):

| Режим | Когда выбирается | Поведение | Восстановление |
| :--- | :--- | :--- | :--- |
| **`WholeProp`** | `!isStructural` и `maxDim <= 3.2м`, `boxVol <= 12м³` (или fallback без меша) | Накапливает трещины на меше → при `hp <= 0` отключает коллайдер/рендеры, роняет объекты сверху и спавнит 5–18 Voronoi-осколков | Через `10.5–12.5 с`: `Telegraph` → `Flying` → `FinishReassembly` |
| **`BoxCarve`** | Крупный объект с `BoxCollider` и кубо-мешем (`<=24` вершин) либо статически сбатченный `BoxCollider` без индивидуального `MeshCollider` | Накапливает локальные `DamageZone` → вырезает пробоину (`SubtractBox`), создаёт `CarvedPart_*` с `SubColliderLink`, отсекает висящие куски | Через `10.5–12.5 с` собирает осколки обратно и пересобирает коробку |
| **`MeshCarve`** | Крупный 3D-меш (`MeshCollider`, `CapsuleCollider`, LODGroup, многочастные префабы) | Адаптивно подразделяет треугольники в метрическом пространстве, вырезает зубчатую дыру вокруг зоны удара, отсекает оторванные острова (`CarvedMeshVisual`) | Через `10.5–12.5 с` возвращает оригинальный меш и восстанавливает скрытые детали |

### Как работают трещины и следы
1. **Трещины прямо на меше (`MeshCrackOverlay`)**: при каждом повреждении `WorldDestruction.AddOrUpdateCrackImpact` (или `RecordCoverCrack` для `Destructible`) обновляет до 8 зон попадания (`_Hits[8]`, `_HitParams[8]`, `_HitCount`, `_ObjScale`) в `MaterialPropertyBlock` на дочернем рендере с материалом [DestructionCrackMat.mat](file:///C:/Users/Gangster777/Desktop/007/Assets/Resources/DestructionCrackMat.mat) и 3D-трипланарным шейдером `FPS/DestructionCrack` (совместим с URP SRP Batcher). Мировые квады трещин больше не создаются.
2. **Очистка следов**:
   - `FX.PlaceDecal` и `FX.PlaceScorch` проверяют опору в 5 точках и запоминают `host`-коллайдер; `FX.Update()` валидирует по 12 декалей и все 12 следов взрыва, а `FX.PruneFloatingDecals(bounds)` сносит их мгновенно при поломке/дыре.
   - `Explosions.Detonate`/`Visual` ставят нагар **после** `WorldDestruction.OnExplosion` + `Physics.SyncTransforms()`.
   - `PortalSurface` (`PortalGunAbility.cs`) проверяет опору за порталом каждые `0.25 с` и схлопывается при проломе стены.
   - `OrbitalBeamStrike` (`OrbitalBeamAbility.cs`) проверяет пол под лучом и скрывает `groundQuad`, если пол пробит.

---

## 2. Карта файлов и диапазоны строк

### [WorldDestruction.cs](file:///C:/Users/Gangster777/Desktop/007/Assets/_Game/Scripts/Destruction/WorldDestruction.cs) (3553 строки)
* `281–389`: Lifecycle (`Ensure`, `Awake`, `OnDestroy`, `InitCrackAssets`, `CleanupAllRuntimeAssets`) и кэш прокси-мешей (`GetCachedCubeMesh`, `GetCachedCylinderMesh`).
* `390–750`: `ScanSceneOnLoad` — поиск границ карты (`Bounds`/`Boundary`, fallback `SpawnPoint`), групповые коллайдеры (`LogPileCollider`), добавление `BoxCollider` пробам без коллайдеров (`AddFittedBoxCollider`, `WalkThroughPropTag`), привязка декоративных элементов (`Rib`, `Crown`, `Needles`, `Frame` и др. в `uncollidedAttachments`), исключение `Destructible.pieces`.
* `751–829`: Публичные хуки (`OnHit`, `OnExplosion`, `RecordCoverCrack`, `UpdateCoverCrackProgress`, `ClearCoverCracks`, `NotifyStructureBrokenAbove`).
* `830–998`: Баланс урона/материалов (`GetWeaponMultiplier`, `GetBreachRadius`, `BaseHealthForMaterial`: `Glass`, `Wood`, `PlasterBrick`, `Concrete`, `Metal`).
* `999–1471`: Фильтрация `IsDestructibleCollider`, классификация `GetOrCreateState`, сбор мешей `PopulateMeshCarveParts` (обход `Combined Mesh`).
* `1472–1634`: Обработка попаданий `ProcessHit` и взрывов `ProcessExplosion` (`overlapBuf[128]`, до `28` целей, разброс осколков).
* `1635–2051`: On-mesh трещины (`AddOrUpdateCrackImpact`, `TryResolveOverlayTarget`, `SyncCrackOverlays`, `SyncCoverCracks`, `SyncOverlayList`).
* `2052–2299`: `BreakWholeProp`, `TriggerSupportCascadeAbove` (каскад падения верхних пропов и полок стеллажей), `LoosenWholeProp` (`TempLoosenCollider` для вогнутых `MeshCollider`), `RestoreLoosenedPropsOver`.
* `2300–2957`: Вырезание `CarveHole` (`deepThrough = ws[thinAxis] <= 1.15f`; для толстых 3D-объектов глубина и радиус ограничены по оси `hitNormal`), `RebuildCarvedBoxGeometry` (`CarvedPart_*` + `SubColliderLink`), `RebuildCarvedReadableMesh` (`CarvedMeshVisual`).
* `2958–3553`: Спавн осколков (`SpawnShardObjects`, жёсткий лимит `MaxShardDim = 0.62м` через `ShardItem.baseScale`, в `MeshCarve` глубина обломков ограничена `0.34м` по `depthAxis`), цикл восстановления `Update` → `BeginTelegraph` → `BeginFlight` → `FinishReassembly`, выталкивание игрока и отключение `Catch`-пола при пробое пола.

### [FractureMeshGen.cs](file:///C:/Users/Gangster777/Desktop/007/Assets/_Game/Scripts/Destruction/FractureMeshGen.cs) (1899 строк)
* `44–506`: 3D Voronoi-осколки (`GenerateVoronoiShards`, `GenerateVoronoiBreach`), расширение тонких осей (`< 0.032м`) в `TryBuildShardMesh`.
* `507–1006`: Булево вычитание боксов (`SubtractBox`, `BuildSubBoxMesh`, `PruneFloatingRemainderBoxes`, `PruneUnsupportedBorderCells`).
* `1007–1693`: `CaptureMeshData(Mesh)` (CPU + GPU readback через `AsyncGPUReadback` для `isReadable == false` FBX-мешей, кэш `meshCache`), метрическое вырезание `CarveReadableMesh` (4 прохода адаптивного деления, удаление контура) и отсечение оторванных островов `PruneFloatingMeshIslands` (`severedMetricIslands`).
* `1694–1899`: Процедурная RGBA-карта трещин `GetCrackTexture` (`512x512`) и материалы сколов `GetInteriorMaterial` / `GetExteriorMaterial`.

### Остальные связанные файлы
* [DestructionCrack.shader](file:///C:/Users/Gangster777/Desktop/007/Assets/_Game/Shaders/DestructionCrack.shader) и [DestructionCrackMat.mat](file:///C:/Users/Gangster777/Assets/Resources/DestructionCrackMat.mat): шейдер трещин на меше (`_Hits`, `_HitParams`, `_HitCount`, `_ObjScale` вне `CBUFFER_START(UnityPerMaterial)`).
* [Destructible.cs](file:///C:/Users/Gangster777/Desktop/007/Assets/_Game/Scripts/Destructible.cs): укрытия (`Crate`, `Sandbags`/`pieces`), вызывают `WorldDestruction.RecordCoverCrack` и `NotifyStructureBrokenAbove`.
* [FX.cs](file:///C:/Users/Gangster777/Desktop/007/Assets/_Game/Scripts/FX.cs) (строки `232–390`): 5-точечная проверка декалей, слежение за `host`, `PruneFloatingDecals`.
* [Explosions.cs](file:///C:/Users/Gangster777/Desktop/007/Assets/_Game/Scripts/Explosions.cs): вызов `WorldDestruction.OnExplosion` перед постановкой нагара.
* [PortalGunAbility.cs](file:///C:/Users/Gangster777/Desktop/007/Assets/_Game/Scripts/Abilities/PortalGunAbility.cs) и [OrbitalBeamAbility.cs](file:///C:/Users/Gangster777/Desktop/007/Assets/_Game/Scripts/Abilities/OrbitalBeamAbility.cs): очистка порталов и наземного `groundQuad` при пробое опоры.
* Точки входа урона: `WeaponController.cs`, `MeleeController.cs`, `CombatBot.cs`, `AbilityUser.cs`, `AbilityUser.Laser.cs`, `BlackHoleAbility.cs`, сеть `NetGame.SendWorldDamage`.

---

## 3. Критические инварианты (не нарушать при правках)

1. **Static Batching (`Combined Mesh (root: scene)`)**: в Play Mode Unity заменяет `MeshFilter.sharedMesh` статических объектов общим батч-мешем всей сцены (~60k вершин), но `MeshCollider.sharedMesh` остаётся индивидуальным. Никогда не передавай `Combined Mesh` в `CaptureMeshData` и `MeshCrackOverlay`; локальные границы сбатченного `MeshRenderer` пересчитывай из `mr.bounds` через `InverseTransformPoint`/`InverseTransformVector`.
2. **Никаких `??` и `?.` для `UnityEngine.Object`**: в Unity 6 отсутствующий компонент в Editor может вернуть fake-null обёртку (`m_CachedPtr == 0`), из-за чего `??` пропускает `AddComponent<T>()` и вызывает `MissingComponentException`. Всегда используй `if (!comp)`.
3. **PhysX: вогнутый `MeshCollider` + динамический `Rigidbody`**: нельзя включать некинематический `Rigidbody` при активном `MeshCollider` с `convex == false` и нельзя бездумно ставить `convex = true` на плоские/сложные FBX. Используй механизм `TempLoosenCollider` (`LoosenWholeProp`).
4. **Сцены для проверки**: в проекте 15 рабочих игровых сцен + `MainMenu`. Сцену `Map_Flooded.unity` в автотестах открывать **нельзя**, пока в `Assets/` не импортирован пакет `Assets/Flooded_Grounds` (указан в `.gitignore`).
