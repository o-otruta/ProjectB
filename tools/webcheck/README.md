# Проверка Web-сборки

Скрипты проверяют WebGL-сборку на своём ПК, до загрузки на CrazyGames. Перенесены из временной папки сессии 08.12.2026, после 21.7.

| Файл | Что делает |
|---|---|
| `serve_br.py` | Локальный сервер. Отдаёт `*.br` с заголовком `Content-Encoding: br`, как хостинг, без кэша, только на `127.0.0.1` |
| `check_webgl.py` | Открывает сборку в Chrome или Edge в окне 907×510 при DPR 1 (малый iframe CrazyGames). Играет первый забег с клавиатуры. Пишет время до геймплея, ошибки консоли, кадры Unity, скриншоты. Затем перезагружает страницу и проверяет загрузку сейва |
| `shader_timing.py` | Время компиляции и линковки программ шейдеров до скрытия загрузчика, по программам |
| `load_timeline.py` | Вход в игру по фазам на ПК (`pc`) или телефоне (`phone`): скачивание, wasm, готовность Unity, прогрев в `Boot`, кадр загрузки стартовой сцены, скрытие загрузчика, рывки первых 10 с, метрики `GetMetricsInfo`. Первый визит (холодные кэши) и повторный |
| `portal_load.py` | Вход в игру на странице портала (CrazyGames) во вкладке телефона или планшета: для нашей игры на портале и для сравнения с другими играми. Жмёт «Play now», пишет запросы, кадры экрана каждые 0,5 с с контактными листами, память Chrome (PSS по `dumpsys meminfo`) |
| `chrome_memory.py` | Память игры в Chrome на телефоне, одинаково для нашей сборки и для игры на странице портала: PSS процесса игры и рост процесса GPU после холодной загрузки, пик RSS во время неё. Бюджет для устройств с 4 ГБ (21.17) |
| `export_build_report.cs` | Выгружает список ассетов последней сборки из `Library/LastBuild.buildreport` в `buildreport_packed.json` рядом со сборкой |
| `build_size.js` | Распаковывает `*.data.br` и архив `data.unity3d` внутри него, оценивает вклад каждого ассета в размер |
| `phone_cdp.py` | Управляет сборкой в Chrome на телефоне по CDP: открыть, скриншот, тап, удержание джойстика, кадры Unity, предупреждения и ошибки консоли |
| `cdp_raw.py` | Голый клиент CDP для вкладки сборки (его берут `phone_cdp.py`, `phone_probe.py`, `record_first_run_phone.py`): один websocket, без Playwright — тот сам замедлял игру на устройстве |
| `sf_frames.py` | Кадры, которые показал экран телефона, по SurfaceFlinger, без DevTools; `--touch X,Y` держит палец на время замера |
| `record_first_run.py` | Видео первой минуты нового игрока на ПК: новый профиль Chrome или Edge, окно 907×510 при DPR 1. Сначала бег зажатой мышью по восьмёрке, потом WASD; на LevelUp кликает среднюю карту, затем ульта (Space). Пишет `.webm`, `.mp4` и `timeline.json` |
| `record_first_run_phone.py` | То же на телефоне в портрете: `adb screenrecord`, хранилище сборки очищено. Движение — настоящие касания (`adb input motionevent`), карта и ульта — касания через DevTools |
| `phone_probe.py` | Цена частей картинки на телефоне: через пробник DEV-сборки ставит плотную сцену, замораживает её и выключает части по одной (пост, bloom, тени, пол, свет, лужи, модели…) |
| `wasm_profile.py` | Профиль V8 главного потока по функциям wasm (Development-сборка): видно и то, у чего нет маркера Unity, — C# по именам IL2CPP и код движка |

## Что нужно
- Python — venv проекта `tools/.venv` (в git не входит): `python -m venv tools/.venv`, затем `tools/.venv/Scripts/python.exe -m pip install -r tools/requirements.txt` (Playwright, websockets, Pillow). Для `serve_br.py` подойдёт любой Python 3.
- Установленные Chrome и Edge: скрипты запускают их через `channel`.
- Node 18+ для `build_size.js`, пакеты не нужны.
- Открытый Unity Editor для `export_build_report.cs`.

## Порядок проверки
Результаты складывать в `Builds/webcheck/`: папка `Builds/` в `.gitignore`.

```bash
# 1. Сборка. Файлы внутри Build/ называются по имени папки.
unity command "build run" --profile-name Web --output-path Builds/WebGL_X --confirm true   # затем опрашивать "build status"

PY=tools/.venv/Scripts/python.exe

# 2. Сервер: папка с index.html и порт. Держать запущенным в фоне.
$PY tools/webcheck/serve_br.py Builds/WebGL_X 8123

# 3. Смоук-тест в двух обязательных браузерах (150 с забега).
$PY tools/webcheck/check_webgl.py http://127.0.0.1:8123/ chrome Builds/webcheck/X_chrome 150
$PY tools/webcheck/check_webgl.py http://127.0.0.1:8123/ msedge Builds/webcheck/X_edge 150

# 4. Шейдеры: каждый запуск — холодный старт, запускать дважды и сравнивать.
$PY tools/webcheck/shader_timing.py http://127.0.0.1:8123/ chrome Builds/webcheck/X_shaders_1.json
$PY tools/webcheck/shader_timing.py http://127.0.0.1:8123/ chrome Builds/webcheck/X_shaders_2.json

# 5. Размер: экспорт BuildReport в редакторе, затем разбор data.br.
unity command eval --file tools/webcheck/export_build_report.cs --timeout 120
node tools/webcheck/build_size.js Builds/WebGL_X/Build/WebGL_X.data.br --packed Builds/WebGL_X/buildreport_packed.json --folders --out Builds/webcheck/X_size.json

# 6. Первая минута нового игрока на видео (релизная сборка): ПК и телефон (настройка телефона — как для phone_cdp.py).
$PY tools/webcheck/record_first_run.py http://127.0.0.1:8123/ chrome Builds/webcheck/X_first_run_pc 60
PHONE_CDP_PORT=9335 $PY tools/webcheck/record_first_run_phone.py http://localhost:8123/ Builds/webcheck/X_first_run_phone 60 --serial <adb serial>
```

## Как читать результаты

### `check_webgl.py` → `summary.json`
- `first_load_to_game_s` — от события `load` страницы до скрытия загрузчика. Загрузчик прячет `BootRouter`, когда начинается первый забег.
- `errors`, `page_errors` — должно быть 0.
- `gpu` — видеокарта браузера. Если там SwiftShader, рендер программный и замер кадра бессмыслен.
- `unity_frames_at_60s` — пять секунд кадров Unity после 60 с забега.
  - Кадр Unity — это вызов `requestAnimationFrame` или `setTimeout`, в котором были вызовы отрисовки WebGL. `frames_via` показывает, через какой из двух способов Unity планирует кадры.
  - `fps`, `interval_ms` — частота и интервал кадров Unity. В Web-сборке `Application.targetFrameRate = -1` (`FrameRatePolicy`, так советуют CrazyGames), поэтому Unity рисует на каждом обновлении экрана через `requestAnimationFrame`: интервал 16,7 мс при 60 Гц, 8,3 мс при 120 Гц. Сборки до 08.12.2026 ставили 60 и на 120 Гц рисовали через одно обновление. Провалы видны по p95, p99 и max.
  - `main_thread_ms` — сколько главного потока занимает кадр: скрипты, физика, подготовка отрисовки, вызовы WebGL. Это цена кадра на процессоре.
  - Время видеокарты здесь не видно. Если она не успевает, растут интервалы, а не `main_thread_ms`.
  - `display_refresh_ms` — период обновления экрана: 8,33 мс при 120 Гц.
- `--uncapped` выключает vsync и ограничение частоты кадров в браузере: видно, сколько кадров сборка успела бы без привязки к экрану.
- У нового профиля браузера нет сейва, поэтому всегда идёт первый забег (FTUE). Тяжёлые сцены, например Reactions Lv 20, мерить в Visual Benchmark в редакторе или на телефоне.

> До 08.12.2026 скрипт мерил интервал собственного `requestAnimationFrame` браузера, то есть частоту экрана. Поэтому Web-кадры 8,3–9,6 мс в итогах 21.4, 21.7f и 21.7g — это частота экрана 120 Гц, а не кадр игры.

### `shader_timing.py`
- `loader_hidden_after_load_s` — время от события `load` до скрытия загрузчика.
- `compileMs` — сумма времени компиляции, линковки и первых отрисовок с компиляцией в главном потоке.
- Список `top` — программы по убыванию времени, с именами юниформов для опознания шейдера.
- Четвёртый аргумент — id программ через запятую из прошлого прогона: их GLSL сохранится рядом с json.

### `build_size.js`
- Без флагов: состав контейнера и архива, тип сжатия блоков (LZ4 / LZ4HC).
- `--packed`: оценка по ассетам. Каждый ассет сжат Brotli 9 отдельно и без LZ4, поэтому сумма меньше реального файла. Цифры годятся для ранжирования.
- `--folders`: та же оценка по папкам.
- `--whole`: Brotli 11 по всему контейнеру, с LZ4 внутри и без него. Около 3 минут.

## Телефон
Остальные скрипты работают только на ПК. План замера на телефоне — в [замерах слабых устройств](../../Docs/Perf/sprint21_weak_devices.md).

`phone_cdp.py` подключается к Chrome телефона по USB или Wi-Fi adb, через DevTools (голый CDP, `cdp_raw.py`). Проверено 08.12.2026 на Galaxy S10 с релизной сборкой.

### Две ловушки замера на устройстве (15.12.2026)

Обе занижают частоту кадров против живой игры; решения — [журнал бэклога](../../Docs/backlog.md#журнал-решений), 15.12.2026.

1. **Playwright сам замедляет игру.** Пока висела сессия Playwright `connect_over_cdp`, пустая карта на планшете шла 32–35 к/с вместо 45–48, а плотный бой — 12–16 вместо 20–24; на S10 в бою — 41–42 вместо 45–52. Поэтому `phone_cdp.py`, `phone_probe.py` и `record_first_run_phone.py` ходят через голый CDP (`cdp_raw.py`): один websocket к вкладке сборки, без `*.enable` там, где он не нужен. Его сессия ничего не стоит (45–46 к/с с ней и без неё), а кадры хуков `phone_cdp.py` совпадают с кадрами SurfaceFlinger до десятых. Чем именно мешал Playwright, не выясняли (он подключается ко всем вкладкам; на планшете открыты и игры CrazyGames). `Debugger.enable` не включать: с отладчиком Chrome переводит wasm в отладочную компиляцию (22–28 к/с, отпускает за ~20 с).
2. **Без движения пальца Android держит Chrome на малых ядрах.** Пока на экран не приходят события касания, `CrRendererMain` (кадр Unity) и `CrGpuMain` живут на малых ядрах, и лёгкая сцена стоит около 28 к/с на любом уровне лесенки 3–8. Палец, который движется, переводит их на большие ядра (пустая карта, уровень 5: 27 → 45 к/с); через 0,25 с после последнего события кадр снова 28. Палец, который лежит неподвижно (`input motionevent DOWN` без движения), событий не шлёт и ядер не даёт. Тяжёлый бой и без касания нагружает поток так, что он сам уходит на большое ядро: там касание ничего не меняет (планшет и S10). Замер вести с касанием: `adb shell input swipe 1000 650 1002 650 <мс>` равноценен живому пальцу и почти не двигает героя; где сидят потоки — `adb shell top -H -b -n 1 -o TID,%CPU,PSR,NAME`, столбец `PSR`. Частота экрана при этом не меняется (90 Гц).

Кадры, которые показал экран, без DevTools — `sf_frames.py` (SurfaceFlinger, слой страницы Chrome):

```bash
$PY tools/webcheck/sf_frames.py <serial> 10 --touch 1000,650   # 10 с с пальцем в точке 1000,650 (px устройства)
```

```bash
ADB="/c/Program Files/Unity/Hub/Editor/6000.5.5f1/Editor/Data/PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb.exe"
"$ADB" forward tcp:9333 localabstract:chrome_devtools_remote   # DevTools телефона на 127.0.0.1:9333
"$ADB" reverse tcp:8125 tcp:8125                               # телефон видит сервер ПК как localhost:8125
$PY tools/webcheck/serve_br.py Builds/WebGL_X 8125              # держать запущенным в фоне

$PY tools/webcheck/phone_cdp.py load http://localhost:8125/ Builds/webcheck/X_phone   # открыть, дождаться загрузчика
$PY tools/webcheck/phone_cdp.py frames 6                        # кадры Unity за 6 с
$PY tools/webcheck/phone_cdp.py drag 420 240 70 0 9 Builds/webcheck/X_phone move     # держать джойстик 9 с, снимать кадры
$PY tools/webcheck/phone_cdp.py tap 223 215                     # тап в CSS px страницы
$PY tools/webcheck/phone_cdp.py log                             # предупреждения и ошибки консоли
$PY tools/webcheck/phone_cdp.py trace 4 out.json                # насколько заняты главный поток вкладки и процесс GPU Chrome
$PY tools/webcheck/phone_cdp.py blank                           # остановить игру: вкладка сборки уходит на пустую страницу

"$ADB" reverse --remove tcp:8125; "$ADB" forward --remove tcp:9333   # после работы
```

- На телефоне должен быть открыт Chrome, подойдёт любая вкладка. Скрипт работает только со вкладкой сборки (`localhost` / `127.0.0.1`), другие вкладки не читает.
- `load` берёт вкладку сборки на любом локальном порту (или пустую после `blank`) и выводит её вперёд. Вкладка за другой получает около кадра в секунду, а под отладчиком всё равно отвечает `visibilityState = visible` и `hasFocus() = true`: кадры по ~1000 мс и почти пустой `trace` (кадров анимации 1–4 в секунду, главный поток занят меньше 10 %) значат, что сборка не на экране. Проверить — `adb exec-out screencap -p > screen.png`.
- Если Chrome не открывает вкладку («Could not create a Tab», например за экраном входа в аккаунт), откройте адрес интентом: `adb shell am start -a android.intent.action.VIEW -d http://localhost:8125/ -n com.android.chrome/com.google.android.apps.chrome.Main`, затем снова `load`.
- `load … --dpr 1` эмулирует плотность пикселей на время загрузки: так CrazyGames выставит DPR на iOS и Android с малой памятью, на остальных — родной. Шаблон читает её один раз, поэтому канвас сохраняет размер и после выхода скрипта. `--fresh` очищает хранилище сборки: всегда первый забег.
- Несколько устройств, в том числе по Wi-Fi adb (`adb pair`, затем `adb connect`): у каждого свой порт DevTools (`adb -s <serial> forward tcp:9334 localabstract:chrome_devtools_remote`), выбирается переменной `PHONE_CDP_PORT=9334`. Планшет Xiaoxin Pad 2024 с Adreno 610 — пример слабого устройства, замеры в бэклоге.
- У нового адреса (другого порта) своё хранилище, поэтому сборка сразу открывает первый забег (FTUE).
- Координаты тапов — в CSS px страницы. `info` показывает размер окна и DPR, скриншоты — в пикселях экрана.
- Кадры считаются как в `check_webgl.py`. На S10 главный поток занимает в несколько раз больше, чем на ПК: в начале забега 11,5–12 мс на кадр против 2,8–3,3.
- В мобильном Chrome канвас выше видимой области (`100vh` без панели адреса), низ кадра обрезан. Подробнее — в бэклоге, раздел 3.

### Вход в игру и память (`load_timeline.py`, `portal_load.py`, `chrome_memory.py`)
```bash
$PY tools/webcheck/load_timeline.py pc http://127.0.0.1:8123/ Builds/webcheck/load_pc.json --runs 3            # новый профиль Chrome, первый и повторный визит
PHONE_CDP_PORT=9334 $PY tools/webcheck/load_timeline.py phone http://localhost:8125/ Builds/webcheck/load_tablet.json --runs 3
PHONE_CDP_PORT=9334 $PY tools/webcheck/portal_load.py crazygames.com/game/<игра> Builds/webcheck/portal_<игра> --seconds 40     --tap-text "Play now" --clear-origin https://<игра>.game-files.crazygames.com --clear-origin https://games.crazygames.com --serial <adb serial>
```
- Холодный первый визит: без HTTP-кэша, со свежим хранилищем, исходники шейдеров с уникальным комментарием — кэш программ Chrome промахивается. Повторный визит — с тем же комментарием и кэшами после первого.
- `load_timeline.py` пишет фазы по меткам Unity и вызовам WebGL: скачивание, wasm, `createUnityInstance`, прогрев в `Boot`, кадр загрузки стартовой сцены, скрытие загрузчика. `--mbps` ограничивает скорость сети.
  - С 21.17 загрузчик шаблона в первом кадре Unity уступает место экрану загрузки игры (`projectBLoader.handOff`, метка `loader_hand_off_ms`), а скрывается целиком после него (`hide`, метка «игра готова»). `ready_to_hand_off_ms` — от готовности Unity до первого кадра экрана: на CrazyGames загрузчик портала, по-видимому, прячется, когда готов `createUnityInstance`, и этот отрезок игрок видит чёрным. `own_loading_screen_ms` — сколько показан экран игры. Кадр загрузки сцены ищется после передачи: первый кадр экрана выгружает шрифты и спрайты темы.
  - У сборок до 21.17 передачи нет, и весь отрезок от готовности Unity до скрытия загрузчика на CrazyGames чёрный (`black_gap_after_instance_ready_ms`).
  - Каждая линковка в `raw.links` — `[время, мс, в кадре, отпечаток]`. Отпечаток — первые свойства блока `UnityPerMaterial` и длины исходников (`_FillColor,_RimColor,…|2026/19674`). У программ без этого блока остаются только длины: двойник с тем же вершинным шейдером, но другим фрагментным — тот же шейдер с другими ключевыми словами. Так в 21.17 нашёлся `GroundFX` с инстансингом, который компилировался после загрузчика.
  - Телефон: Chrome должен быть на переднем плане. Если поверх него открыты, например, настройки Android, вкладка считается скрытой, кадров нет, и Unity ждёт запасные 30 с.
- `portal_load.py` работает с уже открытой вкладкой страницы игры. На Android портал показывает баннер «Play in the app», и его край накрывает центр «Play now»: скрипт сначала закрывает баннер (`--dismiss-aria Close`). Время отсчитывается от тапа, момент появления игры читается по контактным листам `sheet_*.jpg`. Память Chrome — PSS каждого процесса из раздела «Total PSS by process» (`dumpsys meminfo`), чужие вкладки тоже в списке.
- **Конкуренты для сравнения** (замеры 10.12.2026 — в [web_build_size.md](../../Docs/Perf/web_build_size.md#вход-в-игру)). Страницу открыть во вкладке планшета, затем:

  | Игра | Страница | `--clear-origin` |
  |---|---|---|
  | MaRo | https://www.crazygames.com/game/maro-oky | `https://maro-oky.game-files.crazygames.com` |
  | Torch Survivors | https://www.crazygames.com/game/torch-survivors-hos | `https://torch-survivors-hos.game-files.crazygames.com` |

  ```bash
  PHONE_CDP_PORT=9334 $PY tools/webcheck/portal_load.py crazygames.com/game/maro Builds/webcheck/portal_maro --seconds 35 --tap-text "Play now"       --clear-origin https://maro-oky.game-files.crazygames.com --clear-origin https://games.crazygames.com --serial <adb serial>
  ```
  Хост файлов игры (`<игра>.game-files.crazygames.com`) виден в `frame_origins` отчёта; `https://games.crazygames.com` — обёртка портала, её хранилище тоже чистить.
- `chrome_memory.py` — та же пара вкладок (наша сборка или `--portal` с подстрокой адреса и `--clear-origin`, как выше). Сравнивать `game_renderer_PSS_after_MB` и `gpu_PSS_grow_MB`. Сумма по всем процессам Chrome не годится: пока игра растёт, Android сжимает память фоновых вкладок. Подробности — в описании скрипта.
  - **Нашу сборку мерить с `--new-tab`.** Без него вкладка остаётся в процессе прошлого прогона, и его память идёт в счёт: первый замер 10.12.2026 показал 381–386 МБ PSS вместо 293–294, куча JS — 109 МБ вместо 29. Скрипт закрывает вкладки сборки и открывает новую: через CDP, а если Chrome откажет — интентом `data:text/html,projectb-blank`. Игры портала и так открываются в новом процессе iframe.
  ```bash
  PHONE_CDP_PORT=9334 $PY tools/webcheck/chrome_memory.py http://localhost:8125/ Builds/webcheck/mem_ours.json --serial <adb serial> --new-tab
  PHONE_CDP_PORT=9334 $PY tools/webcheck/chrome_memory.py crazygames.com/game/maro Builds/webcheck/mem_maro.json --portal --serial <adb serial> \
      --clear-origin https://maro-oky.game-files.crazygames.com --clear-origin https://games.crazygames.com
  ```

### Цена частей картинки (`phone_probe.py`)
Нужна DEV-сборка (`unity command "build run" --profile-name Web --output-path Builds/Web_probe --options '["Development"]' --confirm true`). В ней `DebugCheatMenu.Probe.cs` открывает в странице `window.projectBProbe("команда")`; `cmd help` выводит список команд.

```bash
$PY tools/webcheck/phone_cdp.py load http://localhost:8125/ Builds/webcheck/probe --dpr 1 --fresh   # первый забег
$PY tools/webcheck/phone_probe.py cmd status                    # время забега, живые враги, DPR, render scale, bloom
$PY tools/webcheck/phone_probe.py stage Builds/webcheck/probe 9 180 10    # бессмертие, автовыбор карт, билд реакций Lv 10, 9:00 забега, кольцо врагов
$PY tools/webcheck/phone_probe.py parts Builds/webcheck/probe/parts 6     # заморозить и выключать части по одной
$PY tools/webcheck/phone_probe.py cmd freeze 0                  # сцена снова живая
```

- **В меню** (с 22.10) пробник тоже отвечает — его держит `MenuDevProbe`: те же команды графики, лесенки и `cpu` (`DeviceProbeCore`), а забежные (`stage`, `time`, `bot`…) — только в забеге. Свои команды меню: `status` (фон, спокойный ли бой, живых врагов и плато, профиль меню, герой и карта фона, сколько раз карточки хаба меняли фон), `alive <n>` (плато врагов фона), `calm 0|1` (спокойный бой), `menuprofile 0|1` (облегчённый профиль меню, для A/B), `hero next|prev` и `map next|prev` (нажатия на карточки хаба), `restore`. Сборку с сохранённым сейвом открывать без `--fresh`: со свежим сейвом игра сразу начнёт первый забег.
- В первом забеге первый LevelUp открывается окном даже с автовыбором: выберите карту тапом, затем `stage`.
- `parts` мерит «база → часть выключена → база» и сравнивает шаг со средним двух баз вокруг него: медленный нагрев планшета и дрейф сцены не искажают разницу. Итог — `results.json` и кадр на каждый шаг.
- Третий аргумент — план: `parts` (все части по одной, по умолчанию), `floor` (варианты рельефа пола), `tier` (наборы для лёгкого уровня графики) или свой JSON — список шагов `{"name", "set": [команды], "undo": [команды]}`.
- `freeze 1` останавливает время (`Time.timeScale = 0`): кадр одинаков во всех шагах. Части дешевле разброса замера (±1–2 мс за 8 с в тихой сцене, ±5–9 мс в плотной) не различить — мерить дольше или при меньшем DPR.
- `live <папка> [секунды]` мерит незамороженную сцену с текущими настройками: кадры, `status` и кадр экрана.
- `freeze 0` возвращает скорость игры, но время остаётся на нуле, если забег за это время перешёл в другое состояние. Проверяйте `timeScale` в `status`; надёжнее заново открыть сборку (`dense_bench.sh` так и делает).
- `trace` различает, кто держит кадр. Если главный поток вкладки занят игрой на 85–90 %, упор в процессор. Если он свободен, а кадр всё равно длинный, упор в видеокарту или в процесс GPU Chrome.
- `long_tasks` в отчёте `trace` — самые долгие задачи главного потока (от 45 мс): что шло внутри и чем в это время был занят главный поток процесса GPU. Если внутри почти всё `FireAnimationFrame`, рывок — в кадре самой Unity (смотреть `cpu spike` в Development-сборке); сборку мусора JS видно как `MajorGC` / `MinorGC`.

**Две сборки для замера:**
- **Релиз с пробником** — кадры как у игрока. Профилю Web на время сборки добавляют define, затем профиль возвращают из копии:
  `unity command "build set_profile" --name Web --scripting-defines '["DEVELOPMENT_BUILD"]' --confirm true`, затем `build run` без `--options`. Пробник работает, маркеров профайлера нет.
- **Development** (`--options '["Development"]'`) медленнее релиза, зато `cpu start` / `cpu read` разбирают главный поток по маркерам Unity: `FinishFrameRendering`, `CullScriptable`, `WillRenderCanvases`, `PlayerLoop` и маркеры проекта. Пробел в имени маркера пишется как `~` (`Main~Thread`). Тики VContainer (`EnemyTickSystem` и другие `ITickable`) идут не под `Update.ScriptRunBehaviourUpdate`, а под `VContainerUpdate` / `VContainerLateUpdate`. `cpu list <фильтр>` находит имена.
- `cpu spike [n] [мс]` — n самых долгих кадров записи и маркеры от заданной длины в каждом: так ищут рывки. Сами команды пробника (`bot 1`, `stage`) тоже дают долгие кадры — не начинайте запись с них.

**Полезные команды пробника** (`cmd help` — полный список):
- `run <id карты>` — новый забег на любой карте, в том числе закрытой (`run poison_swamp`), из меню и из забега; с неизвестным id отвечает списком карт.
- `hero` — позиция героя, итоговый ввод движения и состояние игры: по двум ответам с паузой видно, идёт ли герой от касания или мыши и стоит ли после отпускания.
- `gfx` — уровень лесенки качества, DPR, render scale; `gfx level <n> [persist]` — задать уровень (с `persist` он станет стартовым), `gfx auto 0|1` — автолесенка.
- `litefx 0|1` — лёгкие эффекты луж, облаков и наземных эффектов.
- Пост-обработка (задача 49, [замеры](../../Docs/Perf/post_processing.md)): `post 0|1`, `hdr 0|1`; `bloom 0|1`, `volfx <эффект> 0|1` (`Vignette`, `Tonemapping`, `ChromaticAberration`…) выключают эффект нулевой силой в своём томе поверх всех остальных, `volfx` без аргументов — какие тома и эффекты есть; `bloomquarter`, `bloomiter`, `bloomhq` меняют блум во всех томах; `grading ldr|hdr`, `lutsize <n>` — режим и размер LUT цветокоррекции; `depthfmt default|d24s8|d32s8|d16` — формат глубины промежуточного буфера камеры. План замера — `parts <папка> 6 post`.
  - Выключить эффект флажком `active` у его тома нельзя: `ProjectB_PostFX` — ещё и профиль тома по умолчанию URP, и стек возвращается к тем же значениям. Поэтому до 14.12.2026 команда `bloom 0` блум не выключала, и замеры «без блума» (21.9 и раньше) недействительны.
  - Режим `grading hdr` в сборке без ассета URP с HDR-цветокоррекцией не мерить: вариант uber-шейдера `_HDR_GRADING` вырезан при сборке.
- `popups 0|1` — всплывающий текст в мире: подписи событий и реакций (их канвас) и цифры урона.
- `enemies 0|1` — не рисовать врагов (логика, удары и коллайдеры работают): сколько можно выиграть на их отрисовке.
- `hud 0 all` — спрятать HUD. Просто `hud 0` оставляет корневой канвас с кнопкой DEV, а это и есть HUD.
- `pickups 0|1|old` — кристаллы опыта и монеты (рисуются инстансами `PickupInstancer`); `old` — их собственные рендереры, для A/B.
- `hide 0|1 <шейдер>`, `hidemesh 0|1 <часть имени>` — спрятать всё на одном шейдере или с одним мешем; `shaders`, `meshes` — что рисуется в кадре.
- `autopause 0|1` — авто-пауза по `blur` и скрытию страницы. На Galaxy S10 Chrome снимает со страницы фокус каждый раз, когда отключается отладчик (CDP), а каждая команда скриптов подключается заново. Без `autopause 0` забег встаёт на паузу после каждой команды (в логе `phone_cdp.py log` — строка `pause`). Вдобавок в проекте выключен Run In Background (по документации Unity сборка без фокуса не продолжает работу), поэтому `autopause 0` включает и `Application.runInBackground`. `dense_bench.sh` выключает авто-паузу сам.
- `resume` — снять паузу; `pick` — выбрать первую карту открытого LevelUp (не зависит от раскладки ориентации).
- `restore` — вернуть всё, что меняли команды пробника.

### Профиль по функциям wasm (`wasm_profile.py`)
```bash
$PY tools/webcheck/phone_probe.py cmd "cpu start 10 Main~Thread"     # сначала убрать записи пробника
$PY tools/webcheck/wasm_profile.py record 8 Builds/webcheck/x/main.cpuprofile 60   # 8 с выборок каждые 200 мкс
$PY tools/webcheck/wasm_profile.py children Builds/webcheck/x/main.cpuprofile EnemyBase_Tick_m...   # на что тратит функция
$PY tools/webcheck/wasm_profile.py callers Builds/webcheck/x/main.cpuprofile EnemyBase_GetHorizontalRadius
```
- Маркеры Unity (`cpu start`) видят только то, где маркер есть. Профиль V8 видит каждую функцию: C# — по именам IL2CPP (`EnemyBase_Tick_m…`), движок — по именам C++ (`ParticleSystemGeometryJob::RenderJob`). Так 11.12.2026 нашли пересчёт вершин кубиков частиц на процессоре: инстансинга частиц-мешей в WebGL 2 нет.
- Пока живут записи пробника по категориям (`cpu start … @Render,Scripts`, ~1 200 записей до следующего `cpu start`), их обработчики (`ProfilerRecorder::SampleCallback`, `emscripten_get_now`) занимают ~20 % профиля и раздувают функции с маркерами внутри. Перед записью оставьте одну: `cpu start 10 Main~Thread`.
- Файл `.cpuprofile` открывается в Chrome DevTools (Performance → Load profile).

### Плотная сцена одной командой (`dense_bench.sh`)
```bash
tools/webcheck/dense_bench.sh Builds/Web_probe17_rel Builds/webcheck/dense_X            # 10:00 забега, 200 врагов, бот, автолесенка
GFX=8 BOT=0 MINUTE=9 ENEMIES=180 LEVEL=10 tools/webcheck/dense_bench.sh <сборка> <папка>  # прежняя постановка: герой стоит, нижний уровень лесенки (8)
PLAN=Builds/webcheck/plans/dense_gpu_l10.json tools/webcheck/dense_bench.sh <сборка> <папка>  # после замеров — части по плану
```
- Порт сервера — `PORT` (по умолчанию 8125, устройству нужен `adb reverse tcp:PORT tcp:PORT`). Если порт уже занят другим сервером, скрипт останавливается: иначе устройство откроет чужую сборку и пробник не найдётся.
- Скрипт сам поднимает сервер, открывает сборку, запускает забег на карте `MAP` (по умолчанию `night_forest`) командой пробника `run`, ставит сцену, закрывает окно LevelUp и меряет 5 окон по 10 с. В конце он возвращает переключатели и останавливает игру (`blank`).
- С `SERIAL=<serial>` каждое окно держит палец (`TOUCH`, по умолчанию `1000,650` px устройства; в портрете S10 — `540,1500`) и считает кадры SurfaceFlinger (`sf_frames.py`) рядом с кадрами хуков: строка `shown:`.
- Сборка без пробника в хабе (старые сборки): PLAY скрипт жмёт по координатам `PLAY_TAP` (CSS px, по умолчанию `197 197` — хаб в ландшафте 1280×760). В портрете PLAY стоит на 94,5 % высоты видимой области, а она зависит от панели Chrome: у S10 `205 729` при высоте 771 и `205 661` при 700 (`phone_cdp.py info`, поле `inner`). Точка ниже края экрана молча промахивается, и скрипт пишет «projectBProbe is missing». Если сохранение сразу после первой смерти, хаб подсвечивает «Созвездие» (шаг обучения): первое касание мимо цели закрывает шаг, второе запускает забег — скрипт жмёт до 8 раз.
- Перед постановкой скрипт ждёт 32 с. Шаги лесенки в первые 30 с забега становятся стартовым уровнем устройства, а плотная сцена в начале забега записала бы слишком низкий уровень. Если это уже случилось, задайте уровень заново: `cmd "gfx level 5 persist"` в забеге.
- `BOT=1` (по умолчанию): героя водит бот, он двигается и собирает предметы, как игрок. С `BOT=0` герой стоит в режиме бога, и за минуты замера вокруг копятся сотни кристаллов и монет. Это тяжелее реальной игры: на планшете 23,5–26,5 к/с против 26,4–30,2 с ботом.

### Список прогрева шейдеров (`shader_warmup_log.py`)
`WebShaderWarmup` греет варианты из `ShaderWarmupConfig` — те, что компилировались после скрытия загрузчика. Источник истины — `shader_variants_web.txt`. К вариантам шейдеров с `PROJECTB_FX_LITE` сборщик сам добавляет пару с другим состоянием слова (`WebShaderWarmupBuilder.QualityLadderKeywords`): устройство пишет только свою ступень лесенки, а новый игрок начинает с уровня 0.
- За экраном загрузки в `Boot` греются варианты первых секунд забега (бюджет 50 мс на кадр). Строки с `| later` в конце и пары с тем состоянием `PROJECTB_FX_LITE`, которое лесенка не выставила на старте, ждут тихого момента: LevelUp, пауза, Game Over, спокойное меню (20 мс на кадр, `QuietMomentService`). Помечать `later` то, что не появляется в первые ~20 с забега: лужи, облака, луч секрета, Ледяную ауру. Импорт лога сохраняет пометки уже известных строк.
- Материалы для первой отрисовки (`RenderPrewarmConfig`, `FirstDrawPrewarmer`) делятся так же: `materials` — в первых кадрах стартовой сцены, `laterMaterials` (способности, секреты, лужи и облака) — по одному в тихий момент. Их собирает `ProjectB/Rendering/Rebuild Render Prewarm Config`.

После правок шейдеров с новыми ключевыми словами или проходами список перезаписывают:
1. Включить `ShaderWarmupConfig.logCompilesInDevelopmentBuilds` и собрать Development-сборку.
2. `shader_warmup_log.py load <url> <папка> --cold` (холодный вход: свежее хранилище, без HTTP-кэша, исходники шейдеров с уникальным комментарием, чтобы кэш программ Chrome промахнулся), сыграть: первый забег, `phone_probe.py stage`, смерть, меню.
3. `shader_warmup_log.py save <папка>`.
4. В редакторе: `ProjectB/Rendering/Import Web Shader Log…` с файлом `late_uploads.txt`, затем `ProjectB/Rendering/Rebuild Web Shader Warmup`.
5. Выключить лог и прогнать `ShaderWarmupTests`.

### Предкомпиляция программ на ПК (`capture_shader_programs.py`)
Пока качаются wasm и данные, `ProjectBShaderPrecompile.jslib` компилирует и связывает в скрытом контексте WebGL2 те же программы GPU, что Unity свяжет позже, с атрибутами контекста и расширениями Unity. Связки Unity потом берутся из кэша программ Chrome, а не компилируются заново: на ПК (RTX 3080, ANGLE D3D11) первый визит до скрытия загрузчика 7,6–7,8 → 2,8–3,0 с. Работает только с `KHR_parallel_shader_compile` (Chrome и Edge на ПК): драйвер компилирует в своих потоках, страница лишь опрашивает готовность. На телефонах и планшетах скрипт не создаёт контекст вовсе: в Chrome на Android этого расширения нет, а скрытая компиляция там блокирует главный поток. Планшет узнаётся и с десктопным UA (Chrome на Android-планшетах по умолчанию просит версию для ПК): касание без мыши и тачпада (`any-hover` / `any-pointer`).
- Список программ — `Assets/StreamingAssets/ShaderPrecompile/programs.json.gz` (gzip JSON: исходники GLSL, программы, атрибуты и расширения контекста). CrazyGames не берёт у Unity-игр `index.html` и отдельные JS-файлы, а `StreamingAssets` отдаёт, поэтому код живёт в jslib, а список — там.
- Порядок: сначала скачивается список. Контекст создаётся, когда пошло скачивание данных сборки: первый контекст WebGL на странице занимает главный поток на ~0,3 с и не должен задерживать загрузку. Затем программы ставятся в очередь по 6 за задачу, а связанные удаляются. Контекст в конце не теряется через `WEBGL_lose_context`, его забирает сборщик мусора: это предосторожность для браузеров с виртуализованными контекстами (Chrome на Android). Вреда от потери не нашлось: планшет с десктопным UA в сборке v2 создавал и терял контекст, и игра стартовала нормально.
- Состояние — `window.__pbPrecompile` (`done`, число программ и связанных, метки времени). В DEV-сборке оно же выводится в лог строкой `[WebShaderPrecompile]`. `window.__pbPrecompileDisabled = true` до загрузки выключает предкомпиляцию, `window.__pbPrecompileForce = true` пропускает проверку устройства (для диагностики). `load_timeline.py pc … --no-precompile` делает то же для замера «без».

Список перезаписывают вместе со списком прогрева: после правок шейдеров, ключевых слов, проходов, настроек URP, обновления Unity и изменений прогрева в `Boot`. Устаревший список ошибок не даёт, но программы Unity перестают попадать в кэш, и выигрыш пропадает.
1. Собрать релизную Web-сборку и поднять `serve_br.py`.
2. `$PY tools/webcheck/capture_shader_programs.py http://127.0.0.1:8123/ --build-dir Builds/<папка>`: свежий профиль Chrome, без соли в шейдерах и без предкомпиляции; играется первый забег с LevelUp. Скрипт записывает программы контекста Unity в `StreamingAssets` проекта, а с `--build-dir` — и в папку сборки, чтобы замерить без пересборки.
3. Сверить вывод: около 80–90 программ, большинство связано до скрытия загрузчика, `gzip` ~215 КБ (15.12.2026: 81 программа, крупнее всех — варианты пола леса). Прогнать `ShaderPrecompileTests` и пересобрать.
4. `load_timeline.py pc <url> <out> --runs 3` с `--no-precompile` и без, в Chrome и в Edge (`--channel msedge`). У Unity в варианте с предкомпиляцией связки до скрытия загрузчика занимают десятки миллисекунд, а не секунды.
