# 19.1b + 19.3 — цифры урона: новый рендерер и модель отображения

> Спринт 19, пункты 19.1b и 19.3 (AUDIT §8.6). ТЗ — [Docs/Handoff/19.1b_19.3_damage_numbers.md](../Handoff/19.1b_19.3_damage_numbers.md). Выполнил Claude.

## 1. Что сделано

**Поток данных:** `EnemyDamagedEvent` → `DamageNumberAggregator` (сумма по цели) → `DamageNumberDisplayModel` (фильтр режима, важность, лимит, зона героя) → `DamageNumberRenderer` (один динамический меш). Всё без аллокаций; параметры — в `Resources/DamageNumberConfig.asset` (DI через `GameLifetimeScope`).

| Файл | Что делает |
|---|---|
| `Visuals/DamageNumberAggregator.cs` | Чистый C#. Хеш-таблица с открытой адресацией по `TargetId` (128 целей), окно 0.25 с для обычных и 0.4 с для боссов. Крит «прилипает» к окну, добивание закрывает окно сразу |
| `Visuals/DamageNumberDisplayModel.cs` | Чистый C#. Режимы Full / Compact / Off, размер по доле `maxHp` (лог-шкала), бонус за крит и добивание, лимит с вытеснением наименее важного, стопка свежих цифр, зона героя, криты по боссу сбоку |
| `Visuals/DamageNumberRenderer.cs` | Глифы `0–9 ! k M` из SDF-атласа Russo One (`TMP_FontAsset.characterLookupTable`), билборды постоянного экранного размера, один меш из преаллоцированных массивов |
| `_Shaders/DamageNumberSDF.shader` | URP unlit SDF: заливка цветом вершины, тёмная обводка и тень как у пресета темы «Number», `ZTest Always` поверх мира и под UI |
| `Visuals/DamageNumberConfig.cs` + ассет | Окна, лимиты, размеры, анимация, зона героя, цвета, шрифт и материал |
| `Visuals/DamageNumberSettings.cs` | Режим игрока (root-синглтон), хранится в `SaveData.damageNumberMode`, переключается на лету |

**Почему SDF-атлас шрифта темы, а не запечённый PNG.** Те же глифы и та же обводка, что у TMP-цифр раньше. Не нужен отдельный ассет, который пришлось бы перепекать при смене шрифта. Резкость сохраняется на любом размере. Обводка и дилатация в шейдере пересчитаны из параметров материала `RussoOne SDF - Number` (FaceDilate 0.14, OutlineWidth 0.32 → 0.065 / 0.148 в единицах SDF).

**Почему `MeshRenderer`, а не `Graphics.RenderMesh`.** Отправки через `Graphics.RenderMesh` из `LateUpdate` камера URP в этом проекте не рисовала: модель и меш были заполнены, на экране пусто. Тот же меш через скрытый `MeshRenderer` (`DamageNumbersMesh`, `HideFlags.DontSave`) рисуется сразу. Это по-прежнему один draw call, его видно в Frame Debugger. Когда игра не в `Playing`, рендерер выключается.

**Остальное:**
- `EnemyDamagedEvent`: новые поля `TargetId`, `TargetMaxHp`, `IsKillingBlow`, `TargetRadius` (радиус — только для боссов). Остался структурой.
- TextMeshPro остался только для редких текстовых всплывашек (лечение, Осколки, SECOND WIND, ENRAGED, синергии, COMBO, BOOM, алтарь). Их пул уменьшен с 80 до 12.
- **Сводка по боссу.** Под HP-баром босса — бегущая сумма урона «-12 345» (`BossHealthBarUI`). Считается по падению HP, держится 2 с после последнего удара и гаснет за 0.5 с. Создаётся в рантайме, сцену трогать не пришлось. Поверх тела босса цифр нет; крупные криты (≥ 0.4% max HP за окно) выводятся сбоку от силуэта, со стороны, дальней от героя.
- **Зона героя.** Две проверки:
  - мировая: радиус 1.7 м вдоль луча камеры, а не просто по XZ. Под камерой 45° цифра перед героем иначе ложится прямо на него;
  - экранная: прямоугольник ±140 px по ширине, 130 px вниз и голова + 30 px вверх, в UI-пикселях. HP-бар — UI фиксированной ширины (около 3 м мира при обычной дальности камеры), поэтому одного мирового радиуса мало.

  Обе проверки повторяются каждый тик: поднимаясь, цифра иначе «заезжает» на героя. ТЗ предлагало ~1.2 м; это не помогает при камере 45° и широком HP-баре (кадры ниже).
- Настройки: ряд «Damage numbers: Full / Compact / Off» в `SettingsPopupUI` в обеих сценах (окно стало выше на 170 px в портрете и ландшафте), ключи EN / UK / RU, смена режима применяется сразу и сохраняется.
- DEV-меню: кнопка «Dmg #: <режим>» рядом с «Land FOV».
- Visual Benchmark: опция «Damage numbers: Full / Compact / Off». Каждый режим снимается в свою папку `{pass}_dmg_{mode}` при первом FOV. Во время замеров кадра стоит Compact; после прогона восстанавливается режим игрока без записи в сейв.

## 2. Решения по отображению (после просмотра кадров)

| Правка | Почему |
|---|---|
| Добивание оценивается по доле HP не больше 20% (`killShareCap`) | Фодер умирает с одного удара, и каждое добивание выглядело как «100% HP», то есть максимального размера. Криты терялись в крупных белых цифрах |
| Крит ×1.15 к размеру, пик «попа» 1.25, максимальный размер 1.15 | На Lv 20 почти каждый удар — крит. При ×1.25 и пике 1.35 тридцать огромных цифр закрывали полэкрана |
| Лимит Compact — 20, Full — 30 | Compact — режим по умолчанию, ему нужен запас чистоты |
| Свежие цифры в радиусе 0.7 м складываются стопкой вверх (до 4 ступеней по 0.45 м) | Фодер умирает пачками в одной точке, цифры сливались в «181181123» |

## 3. Visual Benchmark «до / после»

Seed 1900, Knight, мета Full. «До» — [`after_19_2/`](../../Screenshots/Sprint19/after_19_2/report.md), «после» — [`after_19_3/`](../../Screenshots/Sprint19/after_19_3/report.md). Замер кадра — в режиме Compact.

| Сцена | Цифр среднее / макс, до → после (ландшафт) | Кадр p50 / p95, мс, до → после (ландшафт) | Кадр p95, мс, до → после (портрет) |
|---|---|---|---|
| Natural W34 | 17 / 69 → 12 / 20 | 7.66 / 9.44 → 7.65 / 9.39 | 8.92 → 8.82 |
| Horde W34 | 28 / 68 → 8 / 20 | 6.78 / 8.27 → 6.47 / 8.13 | 8.92 → 7.74 |
| Boss | 17 / 35 → 5 / 10 | 5.68 / 7.23 → 5.31 / 6.70 | 6.26 → 6.70 |
| **Synergies Lv 20** | **80 / 80 → 20 / 20** | 7.62 / 14.83 → 6.94 / **11.87** | 15.04 → **10.97** |
| **Barrels** | **80 / 80 → 19 / 20** | 7.19 / 12.48 → 6.93 / **10.56** | 11.79 → **9.55** |

p95 в Editor от прогона к прогону гуляет на 1–4 мс (в одном из промежуточных прогонов Synergies дал 16.8 мс). Тренд стабилен: Synergies и Barrels не хуже «до» во всех пяти финальных прогонах. В сценах Boss, Synergies и Barrels число кадров в окне замера упало с ~235 до ~100: внутри окна теперь три дополнительных снимка (по режимам цифр), а кадры со снимком из замера исключаются.

**Кадры трёх режимов (Synergies Lv 20, ландшафт, FOV 50°):** [Full](../../Screenshots/Sprint19/after_19_3/landscape_dmg_full/04_synergy_lv20.png) · [Compact](../../Screenshots/Sprint19/after_19_3/landscape_dmg_compact/04_synergy_lv20.png) · [Off](../../Screenshots/Sprint19/after_19_3/landscape_dmg_off/04_synergy_lv20.png). Портрет — в `portrait_dmg_*`.

**Босс:** [Compact](../../Screenshots/Sprint19/after_19_3/landscape_dmg_compact/03_boss.png) — поверх Demon Lord цифр нет, сводка «-1 176» под баром, вокруг героя и его HP-бара чисто. Для сравнения «до»: [`after_19_2/landscape_fov50/03_boss.png`](../../Screenshots/Sprint19/after_19_2/landscape_fov50/03_boss.png).

## 4. Приёмка

| Критерий | Результат | Статус |
|---|---|---|
| Цифры по врагам и герою без TMP, TMP только для редких текстов (малый пул) | Атлас + один меш; TMP-пул всплывашек 12 | ✅ |
| 0 B GC: 1 000 событий по 100 целям + 600 тиков агрегатора и рендерера | `DamageNumbers_ZeroGc_1000HitsOn100Targets_Plus600Ticks` — 0 B | ✅ |
| Тесты агрегатора и модели | 23 теста в `DamageNumberTests`: сумма в окне, крит прилипает, добивание сбрасывает окно, окно босса длиннее, лимит вытесняет наименее важное, зона героя (мировая, экранная, при подъёме), режимы, криты босса сбоку, настройки, сводка босса, ключи локализации | ✅ |
| Synergies Lv 20 в Compact ≤ 30 цифр | 20 / 20 (было 80 / 80) | ✅ |
| Босс читается: поверх тела чисел нет, сводка у HP-бара | Да (кадр выше) | ✅ |
| Кадр p95 в Synergies и Barrels не хуже прошлого замера | 14.83 → 11.87 и 12.48 → 10.56 мс (ландшафт); 15.04 → 10.97 и 11.79 → 9.55 мс (портрет) | ✅ |
| Переключатель в настройках работает в меню и в забеге, значение сохраняется; DEV-кнопка | Проверено в Play Mode (меню, EN и RU), `Settings_PersistModeInSaveData_CycleAndSanitize`; режим подхватывается на лету (`VfxFeedbackManager_RoutesEnemyDamageThroughAggregator_AndRespectsModeSwitch`) | ✅ |
| Все EditMode-тесты зелёные, ключи локализации совпадают | 452 / 452 (было 429 + 23 новых); `LocalizationTests` зелёные | ✅ |

**D5 (режим по умолчанию).** Сейчас Compact. Окончательный выбор за автором — кадры трёх режимов выше.

## 5. Что не сделано и открытые вопросы

1. **Плотный Compact на Lv 20.** Когда критует почти каждый удар, Compact мало отличается от Full: на экране 20 самых важных критов. Если нужно тише, проще всего понизить `compactMaxActive` до 12–15. Второй вариант — добавить порог важности для критов в Compact (такого поля пока нет).
2. **Цифры поверх HUD.** Цифры рисуются в мире, а HUD — Screen Space Overlay, поэтому HUD всегда сверху. Цифра у верхнего края может уйти под таймер. Раньше было так же.
3. **`Graphics.RenderMesh` не рисовался** (раздел 1). Причину не искал глубже: `MeshRenderer` с тем же мешем решает задачу одним draw call.
4. **Web-проверка.** Шейдер использует `fwidth` (есть в WebGL2), но в Web-билде цифры ещё не смотрели. Это войдёт в Web-замер 19.1.
5. **Старые сериализованные цвета** `normalDamageColor` / `bossDamageColor` / `critDamageColor` / `heroDamageColor` остались в YAML `Gameplay.unity`. Поля удалены из кода, Unity их игнорирует и уберёт при следующем сохранении сцены.

## 6. Как настроить

Все ручки — в `Assets/Resources/DamageNumberConfig.asset`:
- **Сколько цифр:** `maxActive` (Full), `compactMaxActive`, `compactShowKillingBlows`.
- **Агрегация:** `normalWindow`, `bossWindow`.
- **Размер:** `importanceMinFraction` / `importanceMaxFraction` (лог-шкала доли HP), `killShareCap`, `minScale` / `maxScale`, `critScaleMultiplier`, `fontPixelSize` (как TMP fontSize 44).
- **Жизнь и анимация:** `minLifetime` / `maxLifetime`, `minAlpha`, `riseSpeed`, `gravity`, `popPeakScale`, `critPopPeakScale`, `fadeStartFraction`.
- **Зона героя:** `heroExclusionRadius`, `heroZoneCenterHeight`, `heroScreenHalfWidth`, `heroScreenBelow`, `heroScreenAboveMargin`, `heroHeadHeight`.
- **Боссы:** `bossSideOffset`, `bossSideCritMinFraction`, `bossSummaryHoldSeconds`, `bossSummaryFadeSeconds`.
- **Цвета:** `normalColor`, `critColor`, `bossColor`, `blockedColor`, `heroColor`, `killColor`.
- **Обводка и тень:** материал `Assets/_Materials/DamageNumberSDF.mat` (`_OutlineColor`, `_FaceDilate`, `_OutlineHalfWidth`, `_ShadowColor`, `_ShadowOffset`).
