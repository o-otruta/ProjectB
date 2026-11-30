# 19.5 · Ощущение удара

| Эффект | Было | Стало |
|---|---|---|
| Отбрасывание | Четыре особых источника двигали позицию врага сразу | Прямые попадания и взрывы дают горизонтальный импульс. Сетка препятствий ограничивает смещение, а преследование ослабевает на время импульса |
| Реакция на удар | Hit-flash | `Visuals` сжимается по Y, расширяется по XZ и возвращается через небольшое растяжение. Крит сильнее. У босса и мини-босса коэффициент 0,3 |
| Смерть | Вспышка с кубами общего цвета из пула других эффектов | 11–24 обломка цвета модели и светлый куб на 75 мс. Система получает размеры тела в событии, враг сразу возвращается в пул |
| Следы | Пол очищался вместе с эффектом | Подпалины, слизь и кости живут 10–20 с. След рядом обновляет время жизни. При заполнении освобождается самый старый слот |
| Hit-stop | Три вызова по 25–30 мс | Камера и состояние игры определяют допуск. Важные события дают остановку на 40–60 мс. Между остановками минимум 0,5 с |
| Тряска | Случайный сдвиг с линейным затуханием | Квадрат trauma управляет смещением и поворотом на шуме Перлина. В меню можно выбрать Full, Reduced или Off. Урон по герою имеет отдельный интервал и потолок |

## Отбрасывание

При начальной скорости `v₀` и затухании до нуля за 0,2 с путь равен `v₀ × 0,2 / 2`. Тик интегрирует трапецию скорости за фактический шаг. Поэтому дробный последний кадр и смена частоты кадров дают одинаковую длину импульса. Сетка останавливает его у препятствия и края арены. Без сетки используется SphereCast. Повторное попадание в окне 80 мс складывает скорости в пределах потолка и продолжает текущую кривую затухания.

| Враг | Масса | Путь от одного прямого попадания, м |
|---|---:|---:|
| Fodder | 1,00 | 0,500 |
| Regular | 1,67 | 0,299 |
| Heavy, Juggernaut, Siege Golemite в панцире | 5,50 | 0,091 |
| Босс, мини-босс, Charger в рывке | — | 0 |

Дистанции описывают вклад одного импульса на свободном участке. Для щита, ульты Knight, Second Wind и Steam Blast начальная скорость пересчитывается из прежней дистанции и сопротивления притяжению. Тесты проверяют 1,4, 2,5, 3,0 и 2,6 м для врага с сопротивлением 1. Движение формации после импульса использует текущее направление стампида.

| Источник урона | `knockbackScale` или явный импульс |
|---|---|
| WeaponController, прямой Projectile, Боумеранг, орбитальные клинки, Buzzsaw Chakram, Dragon Flame, попадание лазерной турели, Phantom Blade, Soul Nova | 1 по умолчанию |
| Splash Projectile, Fireball, Seismic Hammer, Glacial Shatter, Skyfall Spire, Meteor Strike, бочки, детонация Bomb Slime | `blastScale`, 0,85 |
| Shatter Nova, Solar Eclipse, Aegis Phalanx, Toxic Inferno при воспламенении, взрыв Shadow Decoy, взрыв Gravity Shard и Phantom Legion | `blastScale`, 0,85 |
| Guardian Shield | Настраиваемая дистанция щита. При дистанции 0 применяется обычный прямой удар |
| Knight Shield Shockwave, Second Wind, Steam Blast | Явный импульс из дистанции, защита от двойного импульса при Steam Blast |
| Тики Poison / Napalm, Ice Aura, Black Hole, Arcane Tornado, Dragon Burn и Overcharged Grid | 0. Притяжение Black Hole, Tornado и Solar Eclipse проходит через `ApplyPull` |
| Chain Lightning и Thunderstorm, область Arrow Rain | 0. Эти вызовы используют AoE для расчёта попадания |
| Вызовы `TakeDamage` без позиции источника | 0 |

Для дружественного огня Bomb Slime позиция задаёт вектор импульса. Проверка щита сохраняет прежние правила расчёта урона.

## Обломки, следы и камера

`EnemyDeathColorBaker` собирает цвет по площадям граней модели, читая UV палитры и цвета вершин. Палитры Frost Wisp, Siege Golemite, Gold Goblin, Splitter Slime и Split Slimelet уточнены вручную по моделям. Для элиты основной цвет смешивается с оттенком архетипа.

`DeathDebrisSystem` использует отдельный мировой ParticleSystem с кубическим мешем. Нативная форма эмиттера раскладывает частицы по эллипсоиду тела, а кривые задают подъём, падение и уменьшение размера. Коллизии с полом заменены уменьшением частиц в конце жизни. Бюджеты составляют 160 частиц за кадр и 1 500 живых частиц. Пакет массовых смертей получает меньше фрагментов на врага, а избыток ожидает следующего кадра в заранее выделенной очереди.

`GroundMarkSystem` держит 64 инстансированных MeshRenderer с общим квадом и материалом. Свой шейдер позволяет отрисовать след под GroundFX, а его ZTest учитывает глубину непрозрачных юнитов. Воксельный рисунок привязан к мировому шагу 0,25 м. Плавное затухание вычисляется в шейдере. Пул объединяет следы одного типа в пределах 0,8 м. По умолчанию доступно до 12 новых следов в секунду, а шанс следа от Fodder составляет 30%. Шейдер входит в коллекцию прогрева и в `RenderPrewarmConfig`.

`HitStopService` учитывает реальное время остановок и общий расход времени. Бюджет пополняется на 28 мс в секунду. Пауза, LevelUp и Game Over владеют своим состоянием времени. При завершении обычной остановки сервис восстанавливает прежний `timeScale`.

`CameraController` снимает предыдущее смещение перед расчётом следующей позиции следования. Обновление размеров фрустума опирается на положение и углы камеры без эффекта. Во время удара по герою трата ограничена trauma 0,35 с интервалом 0,22 с. Reduced даёт половину амплитуды. Сохранения без поля `screenShakeMode` получают Full. В DEV-меню можно переключить силу тряски и отключить импульс, squash, новые обломки и следы для сравнения.

## Проверка

> Codex реализовал пункт и снял замеры, но у него кончились токены до прогона тестов после последних правок. Финальную проверку провёл Claude 30.11.2026.

**Тесты.** EditMode — **492 из 492** (474 до пункта и 18 новых в `HitFeelTests`). PlayMode `HitFeelStressTests` — 2 из 2: 300 врагов под попаданиями, 600 тиков — **0 B**. `Sprint19PerfStressTests` — 7 из 7, в фазах тика и separation **0 B**.

**Стресс 19.1** (`Sprint19PerfStressTests`; среднее и p95 в мс, суммы маркеров `HitFeel.*`):

| Сценарий | EnemyTickSystem mean / p95 | HitFeel mean / p95 | Knockback p95 | Squash p95 | Обломки p95 | Следы p95 |
|---|---|---|---:|---:|---:|---:|
| Population 300 | 0,909 / 1,035 | **0,177** / 0,244 | 0,173 | 0,076 | — | 0,007 |
| Churn 300, 715 смертей/с | 0,955 / 1,037 | **0,254** / 0,317 | 0,176 | 0,068 | 0,082 | 0,025 |
| Population 500 | 1,419 / 1,553 | 0,252 / 0,327 | 0,238 | 0,097 | — | 0,008 |
| Churn 500, 1 016 смертей/с | 1,578 / 1,754 | 0,396 / 0,514 | 0,301 | 0,104 | 0,107 | 0,030 |

При 300 врагах оба бюджета соблюдены: тик ≤ 2,5 мс и `HitFeel.*` ≤ 0,3 мс. В 19.1 тик при 300 был 0,849 / 0,973 мс. Рост на 0,06 мс — это knockback и squash внутри тика. [Отчёт 19.1](../Perf/sprint19_1_perf.md)

**Visual Benchmark** — [after_19_4](../../Screenshots/Sprint19/after_19_4/report.md) → [after_19_5](../../Screenshots/Sprint19/after_19_5/report.md), seed 1900, Knight, Full, W34:

| Сцена | Ориентация | Кадр p95, мс | Draw calls | SetPass |
|---|---|---:|---:|---:|
| Horde W34 | Ландшафт | 8,79 → 5,26 | 2710 → 2463 | 145 → 157 |
| Synergies Lv 20 | Ландшафт | 12,95 → 7,43 | 3366 → 4267 | 167 → 166 |
| Barrels | Ландшафт | 9,85 → 6,90 | 3538 → 4068 | 164 → 170 |
| Horde W34 | Портрет | 8,23 → 5,26 | 1838 → 1936 | 140 → 134 |
| Synergies Lv 20 | Портрет | 11,82 → 8,45 | 2409 → 3291 | 153 → 154 |
| Barrels | Портрет | 9,36 → 6,69 | 2280 → 3270 | 145 → 158 |

Критерий по p95 выполнен. Но кадр ускорился и в сценах GroundFX без врагов (5,8 → 4,1 мс), значит основная часть выигрыша — состояние машины, а не код. **Открыто:** в сценах с массовыми смертями (Synergies, Barrels, Natural W34 в ландшафте) draw calls выросли на 500–1000, а SetPass почти не изменился. Подозрение — обломки: mesh-частицы на `BurstParticleMat`, бюджет до 1 500 частиц. Проверить в Frame Debugger, собираются ли они в инстанс-батчи, и замерить на Web (19.9).

**BalanceBot** — Knight, GreedyDamage, по 36 забегов: [sprint19_5_hit_feel/runs.csv](../../BalanceReports/sprint19_5_hit_feel/runs.csv) против [19.2](../../BalanceReports/sprint19_2_final_fresh_mid/summary.md):

| Профиль | Медиана волны смерти | Окружение после 3-й минуты |
|---|---|---|
| Fresh | 13 → 14 (+7,7%) | 84,0% → 82,3% |
| Mid | 29 → 27 (−6,9%) | 63,8% → 62,5% |

Оба профиля в допуске ±10%, окружение просело меньше чем на 2 п. п. **Заметка:** 4 из 36 забегов Mid дошли до лимита времени на W45–W51 (`TimeLimitReached`), в 19.2 таких не было. В медиане они учтены волной остановки. Возможно, knockback делает сильные Mid-билды почти неуязвимыми на поздних волнах. Проверить при следующем прогоне баланса.

**Hit-stop.** 60 с естественного боя от W34 (до W46, в среднем 195 живых): 36 остановок, 1,70 с — **2,84%** времени (лимит 3%). Следов в конце — 64 из 64, пол не превращается в ковёр. [Лог](../../Recordings/Sprint19/19.5/hit_stop_w34.txt)

**Записи** (папка `Recordings/` в `.gitignore`): `Recordings/Sprint19/19.5/before_horde_w34.mp4` и `after_horde_w34.mp4` (10 с, Horde W34), кадры `before_frame.png` / `after_frame.png`, ряд настроек — `settings_main_menu_uk.png`, `settings_main_menu_ru.png`, `settings_gameplay_en.png`.

**Мелочь, не исправлена:** trauma затухает по `unscaledDeltaTime`. Если пауза или LevelUp открылись сразу после сильного удара, камера под модалкой трясётся ещё до ~0,4 с (`traumaDecay` 2,5/с). Раньше тряска на паузе замирала.

## Настройка и границы спринта

Скорости, масса, длительности, размеры, лимиты и параметры камеры лежат в [HitFeelConfig.asset](../../Assets/Resources/HitFeelConfig.asset). Цвет обломков (`deathColor`) и тип следа (`deathMark`) задаются в `EnemyData`. Цвета пересобираются меню `EnemyDeathColorBaker`. ТЗ — [Docs/Handoff/19.5_hit_feel.md](../Handoff/19.5_hit_feel.md).

Спринт 19.6 отвечает за постановку смерти крупных боссов и использует `AddTrauma` и `HitStopService` как точки расширения. Изменения кадрирования относятся к 19.7, визуал способностей — к 19.8.

## Изменённые файлы

**Новые:**
- `Data/HitFeelConfig.cs`, `Resources/HitFeelConfig.asset`;
- `Enemies/EnemyBase.HitFeel.cs` (knockback и squash);
- `Visuals/DeathDebrisSystem.cs`, `GroundMarkSystem.cs`, `HitStopService.cs`, `HitFeelOptions.cs`, `HitFeelVisibility.cs`;
- `_Shaders/GroundMark.shader`, `_Materials/GroundMark.mat`;
- `Editor/EnemyDeathColorBaker.cs`;
- тесты `EditMode/HitFeelTests.cs`, `PlayMode/HitFeelStressTests.cs`.

**Изменённые:**
- враги: `EnemyBase`, `ExploderEnemy`, `FleeingLootEnemy`, `FrostWispEnemy`, `SummonerEnemy`, `WaveManager`, `EnemyData` + 18 ассетов `EnemyData` / `BossData` (`deathColor`, `deathMark`);
- источники урона: `ActiveAbility`, `AbilityProjectile`, `Projectile`, `FireballProjectile`, `GlacialShatterAbility`, `GravityShardProjectile`, `GuardianShieldAbility`, `PoisonPuddle`, `SeismicHammerAbility`, `ShadowDecoyAbility`, `SkyfallSpireAbility`, `ExplosiveBarrel`, `HeroHealth`, `HeroUltimate`;
- ядро и визуал: `CameraController`, `GameEvents`, `GameLifetimeScope`, `RootLifetimeScope`, `VfxFeedbackManager`, `ShaderWarmupBuilder`, `RenderPrewarmConfig`, коллекция прогрева шейдеров;
- настройки: `SaveData`, `SaveManager`, `SettingsPopupUI`, `DebugCheatMenu`, локализация EN / UK / RU, ряд `ScreenShakeRow` в `Gameplay.unity` и `MainMenu.unity`;
- префабы `Enemy.prefab` и `Enemies/Slime.prefab` получили дочерний `Visuals` (раньше модель висела прямо на корне, и squash было не к чему применить);
- тесты: `Sprint1`, `Sprint3`, `Sprint7`, `Sprint8`, `Sprint11`, `Sprint19PerfStressTests`.

Предложение коммита

`feat(vfx): add knockback, voxel deaths, ground marks and camera trauma (19.5)`
