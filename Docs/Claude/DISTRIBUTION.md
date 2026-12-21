# Раздача тренажёра: архив, установка, обновления

## Что уходит другу

`tools/pack.ps1` собирает `dist/DeadlockTrainer-<версия>.zip` (около 0,4 МБ, папка `dist/` вне git):
лаунчер WinForms (`win-x64`, без встроенного рантайма), `plugin/DeadlockTrainer.dll`, `README.txt`
(исходник — `tools/release/README.txt`, UTF-8 с BOM). Версия — `src/Directory.Build.props`
(`Version`), репозиторий обновлений — там же (`UpdateRepo`, вшивается в сборку как
`AssemblyMetadata`; ключ скрипта `-Repo owner/name` его перекрывает).

Другу нужны Deadlock в Steam и .NET 10 Desktop Runtime x64 (в него входит и обычный рантайм,
которого требует сервер). Нет рантайма — Windows сама показывает окно со ссылкой.

Архив Deadworks клиентского `pak01_dir.vpk` не содержит: меню в игре у друга появится только после
установки клиента с deadworks.net. Без него работают чат-команды, лаунчер показывает ссылку
«Меню в игре: нужен клиент Deadworks».

## Пути без привязки к машине

- Лаунчер (`LauncherSettings`): Steam — из реестра, Deadlock — по `steamapps/libraryfolders.vdf`
  (`SteamLocator`); не нашёл — спрашивает папку и пишет её в `launcher.json` рядом с exe.
- Папки данных и журналов лаунчера: `launcher.json` → явные `DataDir`/`LogDir` из
  `configs/TrainerPlugin/TrainerPlugin.jsonc` → `data` и `logs` рядом с exe.
- Плагин (`TrainerPaths.Apply` в `OnLoad` и `OnConfigReloaded`): явные значения конфига →
  `configs/TrainerPlugin/paths.json` (пишет лаунчер перед запуском) → `trainer/data|logs` рядом с
  `deadworks.exe`. По умолчанию в `TrainerConfig` пути пустые.
- На машине владельца в `TrainerPlugin.jsonc` пути прописаны явно, поэтому и плагин, и любой
  лаунчер (в том числе из архива) работают с `C:\Projects\DeadlockTrainer\data`.

## Первый запуск (`GameInstall.PrepareAsync`)

Перед каждым запуском: нет `deadworks.exe` — спрашивает и ставит последний релиз
`Deadworks-net/deadworks` (ассет `deadworks-*.zip`, сверка SHA-256 по полю `digest` из API,
распаковка только путей `game/…` внутри папки игры, существующие файлы в `configs/` не
перезаписываются); копирует `plugin/DeadlockTrainer.dll`, если он отличается от установленного;
пишет `paths.json`. Что поставлено, помнит `<DataDir>/install.json`: тег Deadworks, список его файлов,
флаги «плагин скопирован» и «gameinfo.gi пропатчен».

«Удалить из игры» убирает только записанное в `install.json` и снимает блок `Deadworks Launcher`
из `gameinfo.gi` (не восстанавливает старую копию: она устаревает после патча игры). Конфиги
плагинов и пустая `citadel/deadworks_mods` остаются.

## Обновления

- Лаунчер и плагин: при показе окна `SelfUpdate.CheckAsync` берёт
  `api.github.com/repos/<UpdateRepo>/releases/latest`; тег `vX.Y.Z` новее версии сборки и есть ассет
  `DeadlockTrainer-*.zip` — внизу окна ссылка «Обновить до …». Установка: архив во временную папку,
  сверка SHA-256, работающие файлы переименовываются в `*.old`, новые встают на место, лаунчер
  перезапускается (`--updated`), `*.old` удаляются при старте. `launcher.json`, `data`, `logs` не
  трогаются. Новый плагин попадает в игру при следующем «Запустить». При работающем сервере
  обновление не ставится.
- Deadworks: тег последнего релиза не равен записанному — ссылка «Обновить Deadworks до …». Версия в
  файлах Deadworks не записана (`ProductVersion` пустой, у сборок `1.0.0`), поэтому для установки,
  сделанной не лаунчером, тег неизвестен и ссылка звучит «Deadworks: поставить …».
- Отключить проверку: `"CheckUpdates": false` в `launcher.json`.

## Выпуск версии

1. Поднять `Version` в `src/Directory.Build.props`.
2. `powershell -ExecutionPolicy Bypass -File tools/pack.ps1`.
3. Релиз в репозитории `UpdateRepo` с тегом `v<версия>` и архивом из `dist/` как ассетом
   (`gh release create v<версия> dist/DeadlockTrainer-<версия>.zip`). Тег без `v` или архив с другим
   именем лаунчер не увидит.

## Проверка без игры

Ключи лаунчера (пишут в `logs/launcher.log`, код возврата 0/1): `--setup` (установка без окон и
вопросов), `--uninstall`, `--check-update [--apply]`. Поддельная игра: пустая папка с
`game/citadel/gameinfo.gi` и `"DeadlockDir"` в `launcher.json`; поддельные релизы — `"ReleaseApi"` на
локальный веб-сервер с файлом `repos/<owner>/<repo>/releases/latest`. Сервер нужен с keep-alive
(`python -m http.server --protocol HTTP/1.1`): через AdGuard ответы с `Connection: close` на этой
машине зависают.

Проверено так 20.12.2026: установка v0.6.8, обновление 0.2.0 → 0.3.0, удаление (`gameinfo.gi` после
удаления совпал с исходным). Не проверено: запуск игры новым лаунчером, чистая машина без .NET,
SmartScreen.

21.12.2026: настоящий релиз v0.3.0 на GitHub — копия лаунчера 0.2.0 ключом `--check-update --apply`
нашла его, скачала, сверила SHA-256 и встала на 0.3.0. Ссылка «Обновить до …» в окне не нажималась.
