# Правила проекта ProjectB для ИИ (AI Agent Rules)

@CONTEXT.md, @IMPLEMENTATION_PLAN.md и @AUDIT.md часто нужны при работе над проектом.

## 1. Архитектура и Технические ограничения
* **Singleplayer Only:** Никакого сетевого кода, никаких `NetworkBehaviour`, никаких серверных проверок. Игра строго одиночная.
* **Адаптивная ориентация (Решение №8):** Основная ориентация на телефонах — портрет (`9:16`, с поддержкой вытянутых экранов `9:19.5–9:21`); ландшафт используется в Web и на планшетах. Разрешённые ориентации задаёт `OrientationPolicy` билд-профиля, а адаптацию раскладок обеспечивают `LayoutModeService`, `AdaptiveCanvasScaler`, `ResponsiveRect` и `AdaptiveLayoutGroup` / `AdaptiveGridLayout`.
* **Производительность — приоритет:** Целевой FPS — 60 на мобильных устройствах. Обязательно использовать **Object Pooling** для всех часто создаваемых объектов (враги, снаряды, XP-кристаллы, вылетающий урон). Минимизировать GC-аллокации (избегать `new` внутри `Update`/`FixedUpdate`).
* **Разделение логики и визуала:** Визуальная модель всегда должна быть дочерним объектом (child). Логика не должна зависеть от конкретного меша или его размеров.
* **Data-Driven подход:** Не хардкодить значения. Использовать `ScriptableObject` для всех балансируемых данных (данные героя, врагов, способностей, карточек, волн, мета-апгрейдов, а также общие конфиги `RunRulesConfig`, `ComboConfig`, `PickupConfig`, `SecretConfig` и `CardCatalog` в `Resources/`, внедряемые через VContainer DI в `GameLifetimeScope`).

## 2. Соглашения по коммитам (Conventions)
* **Conventional Commits:** Все коммиты должны СТРОГО следовать стандарту Conventional Commits. Формат: `<type>[optional scope]: <description>` (например, `feat(enemies): add bat shooter prefab`).
* **Коммиты только с одобрения:** Не выполнять `git commit` автоматически или самостоятельно, предлагать коммит (с сообщением).

## 3. Рабочий процесс и Инструменты
* **ОБЯЗАТЕЛЬНАЯ КОМПИЛЯЦИЯ (Ctrl+R):** После ЛЮБОГО изменения C# кода всегда вызывай `UnityEditor.AssetDatabase.Refresh();` (через MCP инструмент `eval`). Это необходимо, чтобы скрипты перекомпилировались и были доступны в Unity.
* **Unity CLI:** В проекте доступен инструмент `unity command` (CLI). Если стандартных MCP инструментов не хватает, используй `run_command` с вызовом `unity command <tool_name>`, чтобы выполнить тяжелые операции (например, `build`, `bake_navmesh`, и т.д.).
* **EditMode-тесты без диалогов:** перед `unity command "test run"` убедись через `eval`, что нет сцен с `isDirty == true` (после правок/скриншотов сохрани сцену в Portrait default и открой чистую `Boot.unity`, не используй `AdaptiveLayoutPreviewMenu.Preview*()` для скриншотов; несохранённые правки пользователя не сбрасывай — предупреди). В фоне держи включённым MCP `set_auto_tick`.
* **Плейсхолдеры:** Использование заглушек (кубов, сфер, капсул) — это нормальная практика для поддержания скорости разработки. Сначала функционал — затем воксельные модели.

## 4. Единая UI-система (Single Source of Truth)
* **Единый источник стиля (`UiTheme`):** Не использовать литералы `new Color(...)` в UI-скриптах/билдерах и не создавать параллельные спрайты или материалы для отдельных экранов. Все элементы привязываются к `Assets/Resources/UiTheme.asset` через `ThemedButton`, `ThemedGraphic`, `ThemedText`, `BadgeUI` и `CurrencyLabel`.
* **Глобальная настройка ВСЕХ кнопок сразу:**
  - Форма (скругление, толщина нижней 3D-губы, отступ, размер тени) задаётся в одном месте — `UiKitGenerator.ButtonKitSpec` (`Assets/_Scripts/Editor/UiKit/UiKitGenerator.cs`) для `kit_button`, `kit_button_pressed`, `kit_pill`, `kit_squircle`, `kit_circle`, `kit_knob`.
  - Шейдинг, прозрачность тени и глубина губы правятся без перегенерации текстур на `Assets/_UI/Kit/UiButtonSurface.mat` (шейдер `ProjectB/UI/ToySurface`; контейнеры `kit_panel`/`kit_card`/`kit_row` используют `UiToySurface.mat`).
  - Типографика и цвета кнопок задаются централизованно в `UiTheme` и `ThemedButton` (жирный плоский текст без толстой чёрной обводки на кнопках).
  - **Размер кнопки — токен `UiButtonSize` (`Small` / `Medium` / `Large`) на `ThemedButton`:** высота, кегль подписи и размер иконки берутся из `UiTheme.buttonSmall/Medium/Large`. Кнопки одного стека или ряда (например, `Resume` / `Settings` / `Quit` в паузе) получают один токен — не задавать им `LayoutElement.preferredHeight` и кегль вручную. `Custom` — только для уникальных плиток хаба и иконок.
  - Hover / press / disabled оттенки для любых `Selectable` (и `ThemedButton`, и «сырых» `Button`) — только через `UiTheme.GetInteractionColors()`. Никакого золотого тинта на hover/select.
  - **Фокус-рамка — как `:focus-visible` в вебе:** `ThemedButton` рисует её только при навигации клавиатурой/геймпадом (`InputModeService.FocusVisible`), никогда на hover мыши или после клика; цвет — `UiTheme.focusRing`.
* **Контейнеры (панели, карточки, строки) — `UiKitGenerator.SurfaceKitSpec`:** форма `kit_panel` / `kit_card` / `kit_row` / `kit_card_header` / `kit_pip` (скругление, обводка, губа, верхний блик, мягкая тень). Контейнеры намеренно спокойнее кнопок: без тёмной обводки и 3D-губы, только мягкая тень — объёмные кнопки читаются как интерактивный слой. Не рисовать рамки/тени отдельными `Image` поверх карточек.
* **Градиентные подложки меню (`kit_grad_left/top/bottom`) — `UiKitGenerator.ScrimSpec`:** мягкое затухание без плато и без границы; ширина левой подложки — `Sprint21MenuHubTool.LANDSCAPE_SCRIM_WIDTH`. Видимость по ориентации — `LayoutModeVisibility` (переключает графику, сам объект не выключает).
* **Вес текста — `UiFontBuilder.TextWeightSpec`** (dilate / обводка / тень пяти TMP-пресетов: Title, Number, CardTitle, ButtonFlat, Body), применять `UiFontBuilder.RebuildTextMaterials()` (без перепекания атласов). Шрифт по стилю — `UiTheme.GetFont`: Display / H1 / Number — Russo One, H2 / Button — Rubik Bold, Body / Caption / Micro — Rubik Medium (облегчён отрицательным dilate). **Обводок у текста нет нигде** — SDF-обводка «плывёт» на 9–15 px в маленьком iframe. Текст поверх живой арены (лого, заголовки, цифры HUD, валюта) читается за счёт жёсткой тени без размытия (пресеты Title / Number); на панелях и кнопках текст плоский (`ThemedText` сам делает Number/Title внутри кнопки плоскими). Не ставить `heavyFlat` и Bold обычным подписям.
* **Валюта (монеты / Осколки) — без подложки:** иконка + число стилем `Number` (жёсткая тень), одинаково на хабе, в Upgrades и в Созвездии; строится одним помощником `Sprint21MenuHubTool.CreateCurrencyItem` / `CreateCurrencyReadout`. Не класть под неё `kit_pill` и другие пилюли.
* **Хаб `MainMenu` (ландшафт):** лого, `PLAY`, `Upgrades`, `Constellation` и ряд иконок стоят в одной колонке `LANDSCAPE_COLUMN_X` / `LANDSCAPE_COLUMN_WIDTH` (`Sprint21MenuHubTool`) — у трёх главных кнопок одна ширина.
* **Иерархия акцентов (`ButtonStyle`):**
  - `Primary` (золото + тёмный текст) — **строго одна главная кнопка действия на экран** (`PLAY`, `RESUME`, `RESTART`, `CLAIM`, `DONE`).
  - `Accent` (фиолетовый) — активная опция переключателя или фильтра (`Settings`, вкладки).
  - `Secondary` / `Icon` (тёмный индиго) — все нейтральные/навигационные кнопки (`Back`, `Settings`, `Menu`, стрелки, плитки иконок, недоступные покупки).
  - `Success` (изумрудный) — доступная покупка за монеты (`Buy`).
  - `Ad` (голубой) — кнопки за просмотр рекламы (`CLAIM x2`, `REVIVE`).
  - `Danger` (коралловый) — деструктивные действия и счётчики уведомлений (`QUIT TO MENU`).
* **Порядок обновления после правок UI-кита:**
  1. При изменении геометрии спрайтов в `ButtonKitSpec` / `SurfaceKitSpec` / `ScrimSpec` -> `UiKitGenerator.GenerateFramesOnly()`; при изменении `TextWeightSpec` -> `UiFontBuilder.RebuildTextMaterials()`.
  2. Для применения темы ко всем сценам (`MainMenu`, `Gameplay`) и префабам (`Assets/_Prefabs/UI/`) -> `UiThemeApplier.ApplyThemeMenu()` (должен оставаться идемпотентным).
  3. При изменении раскладки хаба `MainMenu` -> `Sprint21MenuHubTool.RebuildAll()`, затем повторно `UiThemeApplier.ApplyThemeMenu()`. После сборки всегда открывать чистую `Assets/_Scenes/Boot.unity`.
