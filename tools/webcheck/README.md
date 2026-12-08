# Проверка Web-сборки

Скрипты проверяют WebGL-сборку на своём ПК, до загрузки на CrazyGames. Перенесены из временной папки сессии 08.12.2026, после 21.7.

| Файл | Что делает |
|---|---|
| `serve_br.py` | Локальный сервер. Отдаёт `*.br` с заголовком `Content-Encoding: br`, как хостинг, без кэша, только на `127.0.0.1` |
| `check_webgl.py` | Открывает сборку в Chrome или Edge в окне 907×510 при DPR 1 (малый iframe CrazyGames). Играет первый забег с клавиатуры. Пишет время до геймплея, ошибки консоли, кадры Unity, скриншоты. Затем перезагружает страницу и проверяет загрузку сейва |
| `shader_timing.py` | Время компиляции и линковки программ шейдеров до скрытия загрузчика, по программам |
| `export_build_report.cs` | Выгружает список ассетов последней сборки из `Library/LastBuild.buildreport` в `buildreport_packed.json` рядом со сборкой |
| `build_size.js` | Распаковывает `*.data.br` и архив `data.unity3d` внутри него, оценивает вклад каждого ассета в размер |
| `phone_cdp.py` | Управляет сборкой в Chrome на телефоне по CDP: открыть, скриншот, тап, удержание джойстика, кадры Unity, предупреждения и ошибки консоли |

## Что нужно
- Python с Playwright — venv VSEKit: `~/Documents/VSEKit/.venv/Scripts/python.exe`. Для `serve_br.py` подойдёт любой Python 3.
- Установленные Chrome и Edge: скрипты запускают их через `channel`.
- Node 18+ для `build_size.js`, пакеты не нужны.
- Открытый Unity Editor для `export_build_report.cs`.

## Порядок проверки
Результаты складывать в `Builds/webcheck/`: папка `Builds/` в `.gitignore`.

```bash
# 1. Сборка. Файлы внутри Build/ называются по имени папки.
unity command "build run" --profile-name Web --output-path Builds/WebGL_X --confirm true   # затем опрашивать "build status"

PY=~/Documents/VSEKit/.venv/Scripts/python.exe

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
```

## Как читать результаты

### `check_webgl.py` → `summary.json`
- `first_load_to_game_s` — от события `load` страницы до скрытия загрузчика. Загрузчик прячет `BootRouter`, когда начинается первый забег.
- `errors`, `page_errors` — должно быть 0.
- `gpu` — видеокарта браузера. Если там SwiftShader, рендер программный и замер кадра бессмыслен.
- `unity_frames_at_60s` — пять секунд кадров Unity после 60 с забега.
  - Кадр Unity — это вызов `requestAnimationFrame` или `setTimeout`, в котором были вызовы отрисовки WebGL. `frames_via` показывает, через какой из двух способов Unity планирует кадры.
  - `fps`, `interval_ms` — частота и интервал кадров Unity. Игра ставит `Application.targetFrameRate = 60` (`RootLifetimeScope`, `GameManager`), поэтому интервал около 16,7 мс. Unity планирует кадры через `requestAnimationFrame` и пропускает обновления экрана: на 120 Гц рисует через одно. Провалы видны по p95, p99 и max.
  - `main_thread_ms` — сколько главного потока занимает кадр: скрипты, физика, подготовка отрисовки, вызовы WebGL. Это цена кадра на процессоре.
  - Время видеокарты здесь не видно. Если она не успевает, растут интервалы, а не `main_thread_ms`.
  - `display_refresh_ms` — период обновления экрана: 8,33 мс при 120 Гц.
- `--uncapped` выключает vsync и ограничение частоты кадров в браузере. Имеет смысл только для сборки с `targetFrameRate = -1`.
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
Остальные скрипты работают только на ПК. План замера на телефоне — в [бэклоге после 21.7](../../Docs/Handoff/21_backlog.md#3-производительность-на-телефоне).

`phone_cdp.py` подключается к Chrome телефона по USB, через DevTools. Проверено 08.12.2026 на Galaxy S10 с релизной сборкой.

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

"$ADB" reverse --remove tcp:8125; "$ADB" forward --remove tcp:9333   # после работы
```

- На телефоне должен быть открыт Chrome, подойдёт любая вкладка. Скрипт работает только со вкладкой сборки (`localhost` / `127.0.0.1`), другие вкладки не читает.
- Если Chrome не открывает вкладку («Could not create a Tab», например за экраном входа в аккаунт), откройте адрес интентом: `adb shell am start -a android.intent.action.VIEW -d http://localhost:8125/ -n com.android.chrome/com.google.android.apps.chrome.Main`, затем снова `load`.
- `load … --dpr 1` эмулирует плотность пикселей на время загрузки: так CrazyGames выставит DPR на iOS и Android с малой памятью, на остальных — родной. Шаблон читает её один раз, поэтому канвас сохраняет размер и после выхода скрипта. `--fresh` очищает хранилище сборки: всегда первый забег.
- Несколько устройств, в том числе по Wi-Fi adb (`adb pair`, затем `adb connect`): у каждого свой порт DevTools (`adb -s <serial> forward tcp:9334 localabstract:chrome_devtools_remote`), выбирается переменной `PHONE_CDP_PORT=9334`. Планшет Xiaoxin Pad 2024 с Adreno 610 — пример слабого устройства, замеры в бэклоге.
- У нового адреса (другого порта) своё хранилище, поэтому сборка сразу открывает первый забег (FTUE).
- Координаты тапов — в CSS px страницы. `info` показывает размер окна и DPR, скриншоты — в пикселях экрана.
- Кадры считаются как в `check_webgl.py`. На S10 главный поток занимает в несколько раз больше, чем на ПК: в начале забега 11,5–12 мс на кадр против 2,8–3,3.
- В мобильном Chrome канвас выше видимой области (`100vh` без панели адреса), низ кадра обрезан. Подробнее — в бэклоге, раздел 3.
