# Рабочие приёмы

> Как собирать, тестировать и мерить проект. Обязательные правила — в [AGENTS.md](../AGENTS.md), здесь подробности. Собрано из брифов Спринтов 20–21 (09.12.2026).

## Unity CLI и MCP
- Код в редакторе: `unity command "script eval" --code "...; return x;"` или `--file <cs>`.
- Консоль: `"console get" --level error --tail N`. Открытые сцены: `"scene list_open"`.
- Кадр: `"capture game_view" --source camera --overlay false --width 1920 --height 1080 --output-path ...`. Команд `screenshot game_view` и `console read` нет.
- Сервисы забега в `eval`: `VContainer.IObjectResolverExtensions.Resolve<T>(FindFirstObjectByType<ProjectB.Core.GameLifetimeScope>().Container)`.
- Ошибки FMOD в консоли Editor — шум.

## После правки кода
1. `AssetDatabase.Refresh()`.
2. Ждать, пока `EditorApplication.isCompiling` станет `false`.
3. Проверить `EditorUtility.scriptCompilationFailed`.
4. После правок под `#if DEVELOPMENT_BUILD` или `#if UNITY_WEBGL` скомпилировать релизные скрипты WebGL: Editor эти ошибки не ловит.
5. Шейдер: `AssetDatabase.ImportAsset(path, ForceUpdate)`, затем `ShaderUtil.ShaderHasError` / `GetShaderMessageCount`. Правку `VoxelLit` проверить на S10 (см. [замеры](Perf/sprint21_weak_devices.md)).

## Тесты
- **Перед прогоном:** не в Play Mode, нет сцен с `isDirty`, открыта чистая `Assets/_Scenes/Boot.unity`. Чужие несохранённые правки не сбрасывать — предупредить автора. Для скриншотов не использовать `AdaptiveLayoutPreviewMenu.Preview*()`. В фоне держать включённым MCP `set_auto_tick`.
- **EditMode:** `unity command "test run" --mode editor --timeout 1200`.
  - Без `--timeout` команда через 30 с отваливается в консоли, а прогон продолжается в редакторе. Второй прогон поверх первого даёт ложные падения.
  - `--filter` не понимает `A|B`: запускать класс целиком или весь набор.
  - Текст падений консоль не выводит. Прогон через `TestRunnerApi` с обработчиком `ICallbacks`, который пишет `FullName`, `Message` и `StackTrace` упавших тестов в файл, укладывается в 15 с.
- **PlayMode-стресс:** `unity command "test run" --mode playmode --async-tests true --filter "ProjectB.Tests.PlayMode.Sprint19PerfStressTests.Population_300_Reactions" --include-explicit true`. Статус — `"test status"`. Результат — `%USERPROFILE%\AppData\LocalLow\Windbag\Starlit Horde\TestResults.xml`.
- **Нулевые аллокации** проверять через `GcAllocs` (`Assets/_Tests/EditMode/GcAllocs.cs`, копия в PlayMode): `Assert.IsTrue(GcAllocs.CanCount())` → `GcAllocs.Begin()` → проверяемый код → `int allocations = GcAllocs.End();` и только потом `Assert`. `GC.GetAllocatedBytesForCurrentThread()` в Mono всегда возвращает 0.
  - Окно `Begin` … `End` — в пределах одного кадра, без `yield` внутри; в PlayMode суммировать по кадрам.
  - TMP в редакторе делает 2 аллокации на каждую запись текста (в сборке их нет): считать изменения текста и ждать ровно `GcAllocs.EditorAllocationsPerTextSet` на каждое, как в `Sprint13UiTests.HudUpdates_HpXpCoins_AreZeroGc`.
  - Прогрев должен пройти все ветки один раз: первое обращение к `Transform` объекта и первая публикация события нового типа выделяют память один раз. В EditMode `Time.time` стоит — снаряды сами в пул не вернутся.
- **Новые тесты** класть в системные наборы (`SurfaceSystemTests`, `GraphicsQualityTests`), а не в наборы по спринтам.

## Web
- **Сборка:** `unity command "build run" --profile-name Web --output-path Builds/<папка> --confirm true`, затем опрашивать `"build status"`.
- **Браузер** — скрипты [tools/webcheck](../tools/webcheck/README.md):
  - `serve_br.py Builds/<папка> <порт>` — папка сборки с `index.html`;
  - `check_webgl.py <url> chrome|msedge <out> 150` — кадры самой Unity, не частота экрана; `shader_timing.py` — компиляция шейдеров;
  - размер — `export_build_report.cs` в редакторе, затем `build_size.js`;
  - телефон и планшет — `phone_cdp.py` / `phone_probe.py` по USB или Wi-Fi adb; плотная сцена — `dense_bench.sh` (с `SERIAL` держит палец и сверяет кадры с SurfaceFlinger). Перед замером на устройстве прочитать [две ловушки](../tools/webcheck/README.md#две-ловушки-замера-на-устройстве-15122026): Playwright замедляет игру (скрипты поэтому ходят через голый CDP), а без движения пальца Chrome сидит на малых ядрах.
- Python — venv проекта `tools/.venv` по [tools/requirements.txt](../tools/requirements.txt) (как создать — [README webcheck](../tools/webcheck/README.md#что-нужно)). VSEKit — инструменты монтажа видео, к проекту не относится.
- Планшет и S10 — рабочие устройства: их вкладки можно закрывать и перезагружать.

## Visual Benchmark и BalanceBot
- **Visual Benchmark:** окно `ProjectB/Debug/Visual Benchmark` или `VisualBenchmarkOptions` + `VisualBenchmarkLauncher.Launch(o)`. Прогон готов, когда появился `<outputRoot>/<label>/report.md`.
  - Снимает на уровне качества Web, как в игре, и после прогона возвращает уровень редактора (PC). `webQualityLevel = false` — снимать на уровне редактора; там объекты вне SRP Batcher (герой во время вспышки, боссы) без солнца.
  - Главный кадр для луж — сцена Reactions Lv 20.
  - Draw calls шумят на 20–50 % между прогонами — сравнивать p50.
  - Смотреть сами кадры, не только числа.
- **BalanceBot:** окно `ProjectB/Debug/Balance Bot` или `[Explicit]` PlayMode-тест (env `BALANCE_BOT_*`) → `BalanceReports/<дата>/summary.md`. Спавн и выдача карт берут случайность из своих генераторов с seed забега (`SpawnRandom`, `CardRandom`), а не из общего `UnityEngine.Random`, поэтому до первого разного решения героя забеги «до» и «после» правки идут одинаково. Дальше они расходятся (другая карта меняет путь и бой): сравнивать медианы 12+ забегов.
  - Пакет держит забег без фокуса окна: редактор можно сворачивать и переключаться на другие окна. Забеги Mid и Full идут до босса на 15:00 и дальше (лимит бота 20 минут игры, около 5 минут на забег), таймаут теста пакета — 90 минут.
- **Кадры читаемости UI:** `[Explicit]` PlayMode-тест `UiReadabilityFramesTests.CaptureAllScreens` снимает все экраны меню и забега при 800×450, 907×510, 1216×684, 1280×720, 1920×1080 и в портрете 1080×1920 на сейве в памяти.
  - Запуск: `unity command "test run" --mode playmode --async-tests --include-explicit true --filter ProjectB.Tests.PlayMode.UiReadabilityFramesTests.CaptureAllScreens --timeout 1200`. Без `--include-explicit` тест не выбирается, синхронно PlayMode-тесты не запускаются. Прогон идёт около 4 минут и готов, когда появился `Logs/UiReadability/<label>/summary.txt`.
  - Кадры — в `Screenshots/Sprint21/21_12/<label>/`, в `summary.txt` — экранные тексты мельче 10 px с путём в иерархии, в остальных `.txt` — все тексты кадра.
  - Настройки — ключи EditorPrefs: `ProjectB.UiReadabilityLabel` (папка, по умолчанию `current`), `ProjectB.UiReadabilityLanguage` (`ru`, `uk`; пусто — текущий язык), `ProjectB.UiReadabilitySizes` (например, `800x450,907x510`; пусто — все размеры), `ProjectB.UiReadabilityOutput` (корень кадров, например `Screenshots/Sprint22/22_1f`; пусто — `Screenshots/Sprint21/21_12`), `ProjectB.UiReadabilityScreens` (`runtime` — только экраны со временем забега: хаб, HUD в начале, в середине и в бою с боссом, пауза, оба варианта Game Over, победа; пусто — все экраны).

## Скриншоты и отчёты
- Кадры складывать в `Screenshots/Sprint<N>/<label>/`: папка локальная и в `.gitignore` (решение автора 10.12.2026), в git кадров нет. Итоговые кадры «до / после» показывать автору путями в отчёте; картинку, которую должен показывать документ, класть в `Docs/**/img/` рядом с ним.
- `BalanceReports/`, `Builds/`, `Recordings/`, `Screenshots/` — локальные и в `.gitignore`. Нужные цифры переносить в отчёт в `Docs/`.

## Перед коммитом
- В коммит не должны попасть `Library/`, `*.slnx`, атлас `LiberationSans SDF - Fallback.asset` (TMP дописывает в него глифы), видео и временные кадры.
- Сообщение — Conventional Commits; коммит только после одобрения автора.

## Сейв автора
- Сейв автора не важен (решение автора 13.12.2026): не копировать, не сверять и не восстанавливать его ни до работы, ни после, что бы с ним ни случилось. В отчётах о сейве не писать.
- Для игроков правило другое: бой за меню (attract mode) не пишет в сейв — это поведение игры, его стережёт PlayMode `SaveIsolationTests`.
- Бот, стресс- и кадровые тесты играют на сейве в памяти (`BalanceBotSaveIsolationScope`), чтобы результат не зависел от того, что лежит в сейве. Новым тестам беречь настоящий сейв не нужно, но и зависеть от его содержимого они не должны.
