# 19.4 · Наземные эффекты GroundFX

## Что изменилось

| Эффект | Было | Стало |
|---|---|---|
| Black Hole | Воксельное кольцо или цилиндр | Фиолетовая спираль с тёмным центром и тонкой кромкой |
| Poison Puddle и напалм | Плашки из кубов с перекраской | Зелёный или жёлто-оранжевый диск с шумовой границей и пузырьками из общего эмиттера |
| Seismic Hammer и Glacial Shatter | Масштабируемое воксельное кольцо или кубы | Янтарная и циановая расходящиеся волны |
| Skyfall Spire | Оранжевый диск из префаба | Золотая кромка с коротким импульсом. Столп падает как прежде |
| Ice Aura | Яркая заливка, кромка и сильный импульс | Приглушённый ледяной пол, кристаллы и снег. Импульс запускается при тике, который наносит урон |
| Frost Wisp и обломки Golem | Патч из префаба или плитки из кубов | Циановая морозная зона и красная зона обломков. Красная кромка видна у обеих |
| Golem | Масштабируемый круг под боссом | Красный диск. В полёте круг привязан к рассчитанной точке приземления |
| Frost Lich | Линии и кубы шипов, меш и кубы Blizzard | Красные капсулы шипов и кольцо с безопасным центром |
| Demon Lord, Bomb Slime, Orc Charger | Линии, диски и плоские примитивы | Красные капсулы рывков и красные диски метеоров и детонации |
| Взрывы, синергии и награды | Кольца из десятков кубов | Волна GroundFX и восемь кубов из общего пула частиц. Мигрированные атаки используют своё кольцо или вспышку кромки |

Заливка вражеских предупреждений следует за временем подготовки атаки. При срабатывании кромка вспыхивает белым. Радиусы урона, урон, длительности, траектории и логика атак берутся из прежних источников. [Цветовой язык](../../CONTEXT.md#74-цветовой-язык-наземных-эффектов)

## Реализация

- `GroundFxSystem` живёт в игровом scope VContainer. Каждый эффект получает дескриптор с поколением, квады и блок параметров предварительно созданы. Пул содержит 96 квадов, 16 мест зарезервированы для опасных зон. Один общий материал поддерживает GPU instancing. `MeshRenderer` отправляет квады через обычный путь URP.
- Диск, кольцо, сектор и капсула выбираются из свойства экземпляра. Можно использовать один материал для разных форм без отдельных вариантов шейдера. Радиус задаёт границы квада и SDF в метрах, ширина кромки и шаг узора от него независимы. Клетки размером 0,25 м привязаны к XZ мира. Обычное premultiplied alpha blend и кромка с ограниченной альфой удерживают яркость. `ZWrite Off` и тест глубины оставляют непрозрачные юниты поверх.
- Предел заливки постоянных зон по умолчанию составляет 0,12. За 6 м её альфа умножается на `6 / r`. Из больших зон GroundFX заливка остаётся у двух самых новых, у остальных видна кромка.
- Ice Aura сохранила самостоятельный ледяной шейдер из-за его кристаллического рисунка. Альфа `_InnerColor` 0,08 → 0,035, `_MidColor` 0,24 → 0,10, `_RimColor` 0,90 → 0,60, `_PulseColor` 0,95 → 0,38. Кромка и полоса импульса получили ширину в метрах. Площадь дополнительно приглушается по тому же правилу 6/r. Для данных без визуального префаба используется циановый GroundFX.
- `ProjectB/GroundFX` и `ProjectB/DamageNumberSDF` добавлены в коллекцию прогрева и материалы первого кадра Web. Вариант `INSTANCING_ON` для GroundFX и проход `Normal` для DamageNumberSDF проверены в Unity. WebGL-плеер требует отдельного замера.

## Проверка

В Unity 6000.5.5f1 прошли **474 из 474** EditMode-тестов. 22 новых проверяют передачу четырёх форм и параметров в `MaterialPropertyBlock`, повторное использование квадов и защиту от устаревших дескрипторов, лимит больших заливок, цвета из конфига, вспышку при срабатывании, точки запуска способностей и атак. Тест 500 спавнов, обновлений и освобождений + 600 тиков измерил **0 B GC**.

## Visual Benchmark

Сравнение [after_19_3](../../Screenshots/Sprint19/after_19_3/report.md) и [after_19_4](../../Screenshots/Sprint19/after_19_4/report.md). Seed 1900, Knight, Full, W34, Unity Editor. В таблице среднее число draw calls и SetPass округлено до целых.

| Сцена | Ориентация | Кадр p95, мс | Draw calls | SetPass |
|---|---|---:|---:|---:|
| Synergies Lv 20 | Ландшафт | 11,87 → 12,95 | 3259 → 3366 | 162 → 167 |
| Synergies Lv 20 | Портрет | 10,97 → 11,82 | 2508 → 2409 | 160 → 153 |
| Barrels | Ландшафт | 10,56 → 9,85 | 3847 → 3538 | 167 → 164 |
| Barrels | Портрет | 9,55 → 9,36 | 2473 → 2280 | 153 → 145 |

Barrels уложился во все три ориентира в обеих раскладках. Для Synergies критерий производительности открыт. В финальном прогоне p95 выше на 1,08 мс в ландшафте и на 0,85 мс в портрете. В ландшафте также выросли draw calls и SetPass. Замеры относятся ко всему кадру. Например, в ландшафтном Synergies в окне замера было в среднем 50 → 63 живых врага, а в портретном 70 → 55.

- **Радиус и читаемость.** Проверены все четыре кадра Lv 20. Герой и HP-бар читаются во всех четырёх, когда Black Hole, Poison и Ice Aura перекрываются. Шаг рисунка на кромке сохранился на тройном радиусе. Lv в названии кадра означает уровень способностей, а индикатор в верхнем HUD показывает уровень героя. [До миграции](../../Screenshots/Sprint19_before/02_blackhole_swirl_covers_hero.png) · [Lv 1](../../Screenshots/Sprint19/after_19_4/landscape_fov50/06_groundfx_lv1.png) · [Lv 20 ×3, ландшафт](../../Screenshots/Sprint19/after_19_4/landscape_fov50/07_groundfx_lv20_radius_x3.png) · [Lv 20 ×3, портрет](../../Screenshots/Sprint19/after_19_4/portrait/07_groundfx_lv20_radius_x3.png)
- **Цвет и форма.** На одном кадре видны золотая кромка Skyfall, красные круги метеоров Demon Lord и растущая заливка внутри этих кругов. [Телеграфы](../../Screenshots/Sprint19/after_19_4/landscape_fov50/08_groundfx_danger.png)
- **Взрывы.** На пике цепочки бочек наземная волна читается отдельной кромкой, а кубы летят от места взрыва. [Barrels](../../Screenshots/Sprint19/after_19_4/landscape_fov50/05_barrels.png)

В меню `ProjectB/Debug/Visual Benchmark` опция `Ground FX Lv 1 / Lv 20 (radius x3)` добавляет отдельный забег для каждой ориентации. Для этих кадров используется профиль Full. Тройной радиус задаётся только в постановочном забеге.

## Доработка трёх способностей

У Ice Aura альфа края снижена с 0,60 до 0,20, сплошная линия распадается на мягкие пятна инея. У Poison Puddle альфа акцента снижена с 0,56 до 0,31, граница лужи плавно растворяется. Альфа заливки яда повышена с 0,12 до 0,34, чтобы пятна читались на траве. Black Hole читается по пяти рукавам и световым акцентам, которые движутся к тёмному центру. Внешняя граница вихря затухает.

Кадры и метрики `after_19_4` относятся к исходному прогону спринта.

**Повторный прогон после доработки (ревью, 30.11.2026):** [`after_19_4_review/`](../../Screenshots/Sprint19/after_19_4_review/report.md). EditMode 474 / 474. Кадр p95 Synergies Lv 20: 12,44 мс в ландшафте и 11,87 мс в портрете (в 19.3 — 11,87 и 10,97). Barrels: 9,66 и 9,93 мс (в 19.3 — 10,56 и 9,55). Разница в пределах разброса Editor между прогонами (в 19.3 тот же код давал от 11,6 до 16,8 мс). На кадре Synergies Lv 20 видно 5–6 тонких золотых и янтарных колец Skyfall и Seismic большого радиуса — это вопрос визуального масштаба способностей на высоких уровнях (19.8).

## Настройка

[GroundFxConfig.asset](../../Assets/Resources/GroundFxConfig.asset) содержит палитры `arcane`, `poison`, `fire`, `ice`, `lightning`, `gold`, `earth`, `danger`, `frostDanger` и `impactRim`. Параметры `fieldFillLimit`, `rimAlphaLimit`, `largeRadius` и `maxLargeFills` задают бюджет. `voxelSize`, `rimWidth` и `waveWidth` задаются в метрах. `fieldFadeDuration`, `skyfallPulseDuration`, `impactDuration` и `explosionDuration` задаются в секундах. `capacity`, `dangerReserve`, параметры `bubble*` и `explosionParticles` управляют пулами и частицами.

`SkyfallTelegraphMat.mat` больше не используется эффектом Skyfall и оставлен с существующей локальной правкой. Исходники удалённых моделей доступны в `ArtSources/Blender/`. Модели боссов, арена и эффекты попаданий остаются задачами следующих пунктов спринта.

## Изменённые файлы

- Новый шейдер и материал `Assets/_Shaders/GroundFX.shader`, `Assets/_Materials/GroundFX.mat`. Сервис и конфиг `Assets/_Scripts/Visuals/GroundFxSystem.cs`, `GroundFxConfig.cs`, `Assets/Resources/GroundFxConfig.asset` и метафайлы.
- Ice Aura `Assets/_Shaders/IceAuraGround.shader`, `Assets/_Materials/IceAuraFieldMat.mat`, `IceAuraAbility.cs` и `IceAuraAbilityData.cs`.
- Способности `BlackHoleAbility`, `PoisonFlaskAbility`, `PoisonPuddle`, `SeismicHammerAbility`, `GlacialShatterAbility`, `SkyfallSpireAbility`, их данные и ассеты. Передача сервиса через `HeroAbilities`, `ActiveAbility` и `GameLifetimeScope`.
- Враги `EnemyBase`, `WaveManager`, `FrostSlowZone`, `FrostWispEnemyData` и `FrostWispData.asset`, `GolemBoss`, `FrostLichBoss`, `DemonLordBoss`, `ExploderEnemy`, `ChargerEnemy`. Обновлены префабы Golem, Frost Lich, Demon Lord, Bomb Slime и Orc Charger.
- Взрывы `VfxFeedbackManager.cs` и `GameEvents.cs`. Прогрев `ShaderWarmupBuilder.cs`, `RenderPrewarmConfig.asset` и `ProjectB_GameplayWarmup.shadervariants`.
- Удалены префабы `BlackHoleVisual`, `PoisonPuddleVisual`, `SeismicRingVisual`, `GlacialWaveVisual`, `SkyfallTelegraph`, `FrostWispZoneVisual`. Удалены модели `BlackHoleRing`, `IceAuraRing`, `PoisonPuddle`, `SeismicRing` и их материалы из `Assets/_Materials/Voxels/`.
- Проверка `GroundFxTests.cs`, `Sprint9VisualsAndAudioTests.cs`, `VisualAndPassiveFixesTests.cs`, `VoxelIntegrationTests.cs`. Кадры и телеметрия `VisualBenchmarkSettings`, `VisualBenchmarkRunner`, `VisualBenchmarkWindow`, `Screenshots/Sprint19/after_19_4/`.

Предложение коммита

`feat(vfx): migrate ability zones and enemy telegraphs to GroundFX (19.4)`
