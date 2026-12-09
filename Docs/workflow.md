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
  - телефон и планшет — `phone_cdp.py` / `phone_probe.py` по USB или Wi-Fi adb; плотная сцена — `dense_bench.sh`.
- Python — из venv VSEKit: `~/Documents/VSEKit/.venv/Scripts/python.exe`.
- Планшет и S10 — рабочие устройства: их вкладки можно закрывать и перезагружать.

## Visual Benchmark и BalanceBot
- **Visual Benchmark:** окно `ProjectB/Debug/Visual Benchmark` или `VisualBenchmarkOptions` + `VisualBenchmarkLauncher.Launch(o)`. Прогон готов, когда появился `<outputRoot>/<label>/report.md`.
  - Перед запуском поставить уровень качества 2 (Web), после — вернуть 1.
  - Главный кадр для луж — сцена Reactions Lv 20.
  - Draw calls шумят на 20–50 % между прогонами — сравнивать p50.
  - Смотреть сами кадры, не только числа.
- **BalanceBot:** окно `ProjectB/Debug/Balance Bot` или `[Explicit]` PlayMode-тест (env `BALANCE_BOT_*`) → `BalanceReports/<дата>/summary.md`. Спавн не детерминирован по seed: сравнивать медианы 12+ забегов.

## Скриншоты и отчёты
- В git — только итоговые кадры «до / после» пункта (`Screenshots/Sprint<N>/<label>/`). Промежуточные итерации не коммитить.
- `BalanceReports/`, `Builds/`, `Recordings/` — локальные и в `.gitignore`. Нужные цифры переносить в отчёт в `Docs/`.

## Перед коммитом
- В коммит не должны попасть `Library/`, `*.slnx`, атлас `LiberationSans SDF - Fallback.asset` (TMP дописывает в него глифы), видео и временные кадры.
- Сообщение — Conventional Commits; коммит только после одобрения автора.

## Сейв автора
- Автору сейв не важен: сверять и восстанавливать его после работы не нужно.
- Но пути, которыми сейв меняется вне игры, — баги ([бэклог](backlog.md)).
