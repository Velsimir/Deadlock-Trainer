# Deadlock Trainer

Личный тренировочный плагин для Deadlock: серверный C#-плагин под Deadworks, запускается только на
локальном сервере. В матчмейкинг не идёт.

## Стек

- **Deadworks v0.6.8** (github.com/Deadworks-net/deadworks, MIT) — серверный фреймворк модов. Ранняя
  разработка: API меняется между релизами, после патча игры нужен новый релиз Deadworks.
- **C# / .NET 10** (`net10.0`), SDK 10.0.401. Плагин — class library, наследник
  `DeadworksManaged.Api.DeadworksPluginBase`.
- Документация: docs.deadworks.net. Полный справочник API лежит локально в XML рядом с DLL (см. ниже)
  — он точнее и новее сайта.

## Где что лежит

- `src/DeadlockTrainer/` — код плагина.
- `run-server.bat` — запуск локального dedicated-сервера (порт 27067). Только CRLF.
- Игра: `C:\Program Files (x86)\Steam\steamapps\common\Deadlock`. Deadworks распакован поверх неё:
  - `game\bin\win64\deadworks.exe` — сервер;
  - `game\bin\win64\managed\` — `DeadworksManaged.Api.dll`, `DeadworksManaged.Game.dll` и их `.xml`;
  - `game\bin\win64\managed\plugins\` — сюда сборка сама копирует `DeadlockTrainer.dll`;
  - `game\bin\win64\configs\TrainerPlugin\TrainerPlugin.jsonc` — конфиг плагина (имя по классу, создаётся
    сам из `TrainerConfig`; применить правки — `dw_reloadconfig TrainerPlugin` в консоли сервера).
- `data/` — сохранённая точка упражнений (`spot.json`) и результаты (`results.jsonl`); `logs/` — журналы.
  Обе папки вне git.
- `game\citadel\deadworks_mods\` — файлы приложения OSIC (чужой проприетарный продукт). Не трогать, не
  разбирать, не декомпилировать.

## Как собрать и запустить

- Сборка и деплой: `dotnet build src/DeadlockTrainer/DeadlockTrainer.csproj` — DLL копируется в
  `managed\plugins`, работающий сервер подхватывает её без рестарта (hot-reload).
- Сервер: `run-server.bat`. Клиент: консоль Deadlock → `connect localhost:27067`.
- Команды плагина: `/имя` или `!имя` в чате, `dw_имя` в консоли. Служебные: `dw_plugin list`,
  `dw_reloadconfig <Plugin>`, `dw_help`.
- Путь к игре переопределяется свойством MSBuild `DeadlockDir`.

## Конвенции

- Перед использованием API — проверить имя в `DeadworksManaged.Api.xml` / `DeadworksManaged.Game.xml`
  (grep по `name="`), не писать по памяти и не доверять сайту вслепую.
- Перед работой с попаданиями, парри, сферами душ, ботами и HUD — прочитай `Docs/Claude/DEADWORKS_API.md`.
- Каждое упражнение — отдельный класс с общим интерфейсом (старт, сброс, тик, итог); числа — в конфиге.

## Состояние

- Этап 0 закрыт: сервер, вход клиентом и `/hello` работают.
- Карта из доков `dl_midtownpause` в игре не существует («invalid map name», сервер остаётся в Idle
  без порта). Карты смотреть в `game\citadel\maps\*.vpk`: `dl_midtown`, `hero_testing`, `dl_hideout`.
  Сменить карту на работающем сервере — `map <имя>` в его консоли.
- Deadworks v0.6.8 (под сборку 6905) на игре 6909 стартует, хуки и сигнатуры ставятся. Если после
  патча в окне сервера появятся ошибки сигнатур — сверить `ServerVersion` в `game\citadel\steam.inf`
  с коммитом «update sigs and offsets for Deadlock NNNN» и ждать релиза.
- Признак живого сервера: `deadworks.exe` слушает UDP 27067 и занимает гигабайты памяти, не ~90 МБ.
  Лог-файла нет, вывод только в окне сервера.
- В оболочках приложения Claude стоит `NoDefaultCurrentDirectoryInExePath=1`: cmd не запускает exe из
  текущей папки по голому имени, поэтому в `.bat` — только `.\deadworks.exe`.
- Проверочный режим: `/probe` пишет события в `logs/probe.log`, `/bot`, `/creep`, `/botai`, `/mark`;
  расчёт точки появления — в `logs/spawn.log`. Попадания, хедшоты и сферы душ подтверждены, парри нет.
- `tools/ApiDump` — печатает реальные члены типов из DLL Deadworks (в XML описаны не все):
  `dotnet tools/ApiDump/bin/Release/net10.0/ApiDump.dll <dll> <regex типа> [regex члена]`.
- Каркас упражнений: `Drills/DrillBase` (события от плагина), `Drills/AimDrill` + `Drills/BotMover`,
  `MapCleaner`, `SavedSpot`, `TrainerUi` (меню и экранный счётчик на `DeadworksManaged.Api.UI`).
  Команды: `/menu` (в консоли клиента `dw_menu`, можно `bind`), `/drill aim|stop`, `/clean [off]`,
  `/spot save|clear|mid`, `/kickbots`. Кнопки меню и чат-команды идут через одни методы плагина
  (`Run(name, action)` пишет каждую команду и её ответ в `logs/drill.log`).
- Aim: меню «Выбрать тренировку» → герой (`AimCatalog.Targets`: Абрамс/Венатор/Хейз) → уровень движения
  (`AimCatalog.Moves`: easy/medium/hard) → телепорт в `spot.json` или `Config.MidSpot` → бот → отсчёт →
  60 с. Бот ходит по всему кругу арены мидбосса (`Aim.ArenaX/Y/Z/Radius`, цели проверяются по навмешу),
  за кругом разворачивается, далеко за кругом — телепорт назад. Движение проверено по скорости бота
  (строки `move:` в `logs/drill.log`), вид меню и картинок — только глазами игрока.
- Мост для проверки без игрока в чате: строка в `data/remote.txt` (`status`, `menu`, `ui <кнопка>`),
  плагин читает раз в секунду и отвечает в `logs/drill.log`. `UI.ClientPanels` — не список построенных
  панелей, пустой список нормален; поддержку панелей показывает `UI.HasClientBootstrap`.
- Конвары писать через `Server.ExecuteCommand`, не через `ConVar.SetFloat`: в репозитории Deadworks
  открыты жалобы на порчу float-конваров (issues 100, 103).
- Дальше: проверить `/drill aim` в игре → мантлинг и перемещение бота по арене → парри → HUD.
