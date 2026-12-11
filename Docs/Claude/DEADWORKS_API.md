# Deadworks API — заметки под тренировочный плагин

Источник: docs.deadworks.net и локальные `DeadworksManaged.Api.xml` / `DeadworksManaged.Game.xml`
(v0.6.8). Помеченное «не проверено» найдено в справочнике, но не прогонялось на сервере.

## Основа

- Жизненный цикл: `OnLoad(bool isReload)`, `OnUnload()`, `OnPrecacheResources()`, `OnStartupServer()`,
  `OnConfigReloaded()`, `OnGameFrame(simulating, firstTick, lastTick)`.
- Команды: `[Command("name", Description = "...")]`, первый параметр `Caller caller`, ответ
  `caller.Reply(...)`. Чат: `Chat.PrintToChat(controller, text)`, `Chat.PrintToChatAll(text)`.
- Таймеры: `Timer.Once(5.Seconds(), ...)`, `Timer.Every(...)`, `Timer.NextTick(...)`, `Timer.Sequence(...)`.
- Конфиг: свойство с `[PluginConfig]`, файл `configs/<Plugin>/<Plugin>.jsonc`, `dw_reloadconfig`.

## Игрок и герой

- `controller.GetHeroPawn()`, `controller.SelectHero(Heroes.X)`, `pawn.Teleport(position:, angles:, velocity:)`.
- Души: `pawn.GetCurrency/SetCurrency(ECurrencyType.EGold, ...)`. Хук `OnModifyCurrency(ModifyCurrencyEvent)`.
- Кулдауны: `pawn.ResetAllAbilityCooldowns()`, `pawn.ResetAbilityCooldown(EAbilitySlot.X)`.
- Стамина: `pawn.SetStamina(...)`. Предметы: `pawn.AddItem("upgrade_...")`. Уровень: `pawn.Level`.

## Боты и крипы

- Бот-герой: `Bots.Add(Heroes.X, team: 2, spawn, BotDifficulty.Hard)` → pawn или null. Без лобби стоит
  на месте, AI включается `Bots.SetAiEnabled(true)`.
- Движение бота: `bot.BotBrain?.MoveTo(goal)` либо ручной ввод `Bots.SetMoveInput(cmd, pawn, next, jump:)`
  в `OnProcessUsercmds`.
- Крип: `CNPC_Trooper.Create(position, team: 3, TrooperType.Melee)` — уходит на ближайшую линию.
- NPC: `MoveTo`, `Stop`, `SetEnemy`, `SetSchedule`; приказы длиннее ~3000 единиц пути проваливаются.
- Конвары игры: `citadel_bot_parry`, `citadel_bot_drill_parry_charge_percent` (не проверено).

## Урон, попадания, сферы — проверено на сервере 11.12.2026 (сборка 6909, лог `logs/probe.log`)

- Урон: `OnTakeDamage` приходит один раз на выстрел (дробь уже сложена): `Info.Attacker`, `Info.Damage`,
  `Info.Ability` (`citadel_ability_primary_weapon`), `Info.CitadelDamageType` (`Bullet` / `Melee`),
  `Info.DamageFlags` (`HeavyMelee` у тяжёлой атаки).
- Попадание пули: `NetMessages.HookOutgoing<CCitadelUserMessage_BulletHit>` — по сообщению на дробину,
  `Shotid` общий на выстрел, `WeaponEntindex` = оружие стрелка, `HitEntindex` = цель, `0` = попал в мир.
- Зона и хедшот: `CCitadelUserMessage_Damage` — `EntindexAttacker`, `EntindexVictim`, `HitgroupId`
  (1 = голова, 2 и 3 = корпус, -1 = не пуля), `CritDamage > 0` только при хедшоте. Сообщение идёт по
  всем боям на карте, фильтровать по атакующему.
- Счётчик выстрелов: событие модификатора `GunFired` (`OnModifierEvent`, `args.Event`). Игровое событие
  `player_used_ability` с `citadel_weapon_*` приходит не на каждый выстрел — для точности не годится.
  Не проверено: приходит ли `BulletHit` при выстреле в небо.
- Ближний бой: события модификатора `MeleeAttackStarted`, `MeleeAttack`; `player_used_ability` с
  `Annotation = heavy_melee`.
- Сфера душ крипа — сущность `item_xp`. Выстрел по ней виден в `OnTakeDamage` (victim = `item_xp`).
  Души: `OnModifyCurrency` с `Source = ELaneTrooperKill` (убийство) и `EOrbLaneTrooper` (сфера взята);
  есть событие модификатора `OrbClaimed`. `OnEntitySpawned` для `item_xp` не приходил.
- `OnModifyCurrency` шумит: `ETeamBonus`, `EDeathPenaltyGold`, `EOrbSpawner` — отфильтровывать.

## Парри — не проверено

- В лог парри не попало. Кандидаты: событие модификатора `CheckForParry` (идёт постоянно, в том числе
  от крипов), `Stunned`, модификаторы `citadel_ability_melee_parry__modifier_citadel_parry` и
  `..._parried_stun` в `OnAddModifier`.

## Боты и трассировка — проверено

- `Bots.SetAiEnabled(true)` отдаёт бота матчевому ИИ: он покупает предметы, уходит на базу и на линию.
  Для упражнений ИИ держать выключенным и вести бота вручную.
- Направление взгляда — `pawn.CameraAngles`. `Trace.Ray` с маской по умолчанию упирается в триггеры
  (`citadel_trigger_*`) прямо в точке старта. Для луча по миру — `Trace.SimpleTrace` с
  `RnQueryObjectSet.Static` (собрано, в игре ещё не проверено — смотреть `mode=aim` в `logs/spawn.log`).
- На сервере без лобби матч идёт сам: крипы на линиях есть.

## HUD

- `DeadworksManaged.Api.UI`: `UI.Panel("id").BuildLayout(controller.Recipients, layout)`, `.Set("key", "text")`,
  кнопки `UI.Button(...).OnClick("event")` + `UI.Panel(...).On("event", e => ...)`.
- Панели видны только клиенту, зашедшему через лаунчер Deadworks. Готовой сборки лаунчера в доках нет,
  в репозитории он собирается из исходников (`launcher`, Tauri + bun).

## Управление ботом и движение (проверено замером скорости, билд 6909)

- Ручное управление работает: `Bots.SetAiEnabled(false)`, затем в `OnProcessUsercmds` для слота бота
  `Bots.SetMoveInput(usercmd, bot, moveTo, lookAt, jump)` и кнопки в `usercmd.Base.ButtonsPb.Buttonstate1`.
- Рывок — `InputButton.Innate1` (на земле 315 → 547, в воздухе тоже). `InputButton.Speed` — не рывок,
  бот от него замедляется. По той же схеме `Innate3`, вероятно, парри (не проверено).
- Прыжок — `Jump | Mantle` вместе с `jump: true`. Один `Jump` без `Mantle` не срабатывал.
- Прыжок после рывка: кнопка прыжка не раньше ~450 мс после рывка (раньше игнорируется), ставим 480.
  Скорость в воздухе ~674. `Duck` на приземлении после этого даёт скольжение (~570 на земле,
  обычный присед 187).
- Отскок от стены: прыжок, затем в воздухе в 75 юнитах от стены ещё раз `Jump | Mantle` — вертикальная
  скорость становится +362.
- Арена мидбосса на `dl_midtown`: центр (0, 0, -832), ходить можно в радиусе ~560, стены на 610–690,
  колонны у (0, ±360), четыре выхода у (±700, ±300).

## Панели (`DeadworksManaged.Api.UI`)

- Клиент с бутстрапом Deadworks строит панели из кода: `UI.Panel(id).BuildLayout(to, root)`; хост
  панели — 100% экрана, выравнивание задаётся стилями корня. Исходник клиента —
  `client-bootstrap/panorama/scripts/dw_bootstrap.js` в репозитории Deadworks.
- Кнопка с дочерними узлами кликабельна целиком (текст кнопки тогда не рисуется): так сделаны
  карточки героев. Аргументы клика режутся по запятой.
- Картинки героев: `file://{images}/heroes/<имя>_card.psd` (280×380), имена: Абрамс `bull`, Венатор
  `priest`, Хейз `haze`. В `Heroes`: Абрамс `Atlas`, Венатор `Priest`.
- `RequestCursor` освобождает курсор и блокирует движение, пока не `ReleaseCursor`/`DestroyLayout`.
