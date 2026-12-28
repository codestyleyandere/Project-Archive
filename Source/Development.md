# Как менять ArduionoGamepad

Откройте **ArduionoGamepad.sln** из этой папки. Проект для запуска в Visual Studio — **ArduionoGamepad.Desktop**, платформа x64. В исходниках есть русские комментарии в UTF-8. Если буквы отображаются неверно, переоткройте файл в UTF-8 до сохранения. Изменения в `bin`, `obj` и `Build` при пересборке могут исчезнуть. Исключение — ваша настройка установки в `Config` рядом с программой.

## Если у вас только клиент Пандарии

**Сначала попробуйте без изменения кода.** В запущенной программе выберите «Клиент → Установка и журналы». Укажите папку и нажмите «Проверить». В разделе «Клиент → Персонаж» нажмите «Пример». Вы увидите, какие сведения поддерживает окно без подключения к серверу.

| Задача | Где менять | Как проверить |
|---|---|---|
| Папка игры и выбранный журнал | В самой программе, «Клиент → Установка и журналы» | Закройте и откройте окно. Выбор сохранён, таймер остановлен |
| Другой заголовок окна, имя EXE, версия или название журнала | `Config/client-profile.jsonc` рядом с EXE, [образец](Examples/client-profile.jsonc) | Измените только отличающиеся поля, перезапустите программу и нажмите «Проверить» |
| Изменить штатный профиль для следующих сборок | [Examples/client-profile.jsonc](Examples/client-profile.jsonc) и [ClientProfile.cs](src/ArduionoGamepad.Core/Diagnostics/ClientProfile.cs) | Проверьте на чистой распаковке. Локальная копия Config при сборке остаётся вашей |
| Добавить знакомый тип строки в журнал | [ClientLog.cs](src/ArduionoGamepad.Core/Host/ClientLog.cs) | Добавьте обезличенную строку в [ClientLogTests.cs](tests/ArduionoGamepad.Tests/ClientLogTests.cs). Показывайте короткое описание события без его исходного текста |
| Изменить состав ручного снимка | [Аддон](AddOns/ArduionoGamepad/ArduionoGamepad.lua) → [проверка формата](src/ArduionoGamepad.Core/Diagnostics/CharacterSnapshot.cs) → [вывод](src/ArduionoGamepad.Desktop/ClientWorkspace.cs) | Обновите [пример](Examples/character-snapshot.txt), [тест Lua](tests/AddOnTests.lua) и [тест разбора](tests/ArduionoGamepad.Tests/CharacterSnapshotTests.cs) |
| Изменить страницу установки и журналов | [ClientPanel.cs](src/ArduionoGamepad.Desktop/ClientPanel.cs) и [ClientObserver.cs](src/ArduionoGamepad.Desktop/ClientObserver.cs) | На тестовом файле проверьте появление, дописывание, замену и удаление журнала |

**Пример адаптации.** У вашей сборки изменился заголовок окна. Замените значение `windowTitle` в своей копии профиля и оставьте `productName` прежним, если свойство файла не изменилось. В первом случае проверяется только видимое окно, во втором — выбранный EXE. Состояние входа в игровой мир из них не следует.

Если меняется порядок или смысл полей снимка, дайте формату новый номер и сохраните проверку старого. Аддон делает один снимок по явной команде игрока вне боя. Приложение отображает его независимо от демонстрационных профилей. [Установка и границы поддержки](Client.md).

## Как читать комментарии

Для всего проекта действует [правило понятного кода](../AGENTS.md). Подсказки в редакторе C# берутся из комментариев `/// <summary>`. Внутри методов ищите `//` перед проверками состояния, работы с диском и переходов. Это объяснения причины, по которой ветвь нужна. При изменении поведения обновляйте их вместе с примерами и проверками. Отдельные тесты запускаются в изолированных папках и не требуют подключения к игре.

## Проверка комментариев

В PowerShell 7.4 или новее из корня проекта запустите `./Source/tests/CheckComments.ps1`. [Сценарий](tests/CheckComments.ps1) работает и в распакованном комплекте без Git. Он выдаёт путь и номер строки, если у объявления C# нет русского пояснения, у публичного метода или типа пропущено XML-описание или в файле разметки либо скрипта нет русского комментария. Поддерживается наследование документации через `<inheritdoc/>`. Папки со скачанными пакетами и результатами компиляции исключены.

Проверка видит наличие текста. При изменении поведения перечитайте его сами, особенно описания границ хранения, условий остановки и причин отказа. Для поля внутреннего состояния и элемента перечисления достаточно пояснения в контексте соответствующего типа.

## Карта исходного кода

Пути ниже начинаются в [src](src). Файлы с `partial class Dashboard` описывают части одного окна. Общий каркас нужен при изменении состава разделов. Содержимое конкретной страницы легче менять в её собственном файле.

| Область | Файлы, с которых начать |
|---|---|
| Запуск и расположение данных | [Desktop/App.xaml.cs](src/ArduionoGamepad.Desktop/App.xaml.cs) |
| Навигация и общие команды | [Dashboard.cs](src/ArduionoGamepad.Desktop/Dashboard.cs) |
| Цвета, размеры, кнопки, значки | [Ui.cs](src/ArduionoGamepad.Desktop/Ui.cs), [Theme.xaml](src/ArduionoGamepad.Desktop/Theme.xaml), [стандарт №11](../DESIGN.md) |
| Шесть карточек профессий, кожа, ткань и разбор сумок | [ProfessionModes.cs](src/ArduionoGamepad.Desktop/ProfessionModes.cs) → [PveController.cs](src/ArduionoGamepad.Desktop/PveController.cs) → [CraftScreenTests.cs](tests/ArduionoGamepad.Desktop.Tests/CraftScreenTests.cs) |
| Профессии и учебные показатели | [ProfessionProfiles.cs](src/ArduionoGamepad.Core/Model/ProfessionProfiles.cs), [ProfessionPages.cs](src/ArduionoGamepad.Desktop/ProfessionPages.cs) |
| Редактор правил | [RotationPage.cs](src/ArduionoGamepad.Desktop/RotationPage.cs), [RuleEditor.cs](src/ArduionoGamepad.Desktop/RuleEditor.cs), [ConditionEditor.cs](src/ArduionoGamepad.Desktop/ConditionEditor.cs), [PriorityRows.cs](src/ArduionoGamepad.Desktop/PriorityRows.cs) |
| Описание условий и проверка правил | [Rotations/Model.cs](src/ArduionoGamepad.Rotations/Model.cs), [Fields.cs](src/ArduionoGamepad.Rotations/Fields.cs), [RotationPreview.cs](src/ArduionoGamepad.Rotations/RotationPreview.cs), [RotationDiagnostics.cs](src/ArduionoGamepad.Rotations/RotationDiagnostics.cs) |
| Ручной симулятор | [SimulationForm.cs](src/ArduionoGamepad.Desktop/SimulationForm.cs), [SimulatorPage.cs](src/ArduionoGamepad.Desktop/SimulatorPage.cs) |
| Тренировки PvE | [PvePage.cs](src/ArduionoGamepad.Desktop/PvePage.cs) → [PveController.cs](src/ArduionoGamepad.Desktop/PveController.cs) → [проверка профиля](src/ArduionoGamepad.Core/Logic/Pve/PveReadiness.cs) → [эффекты ротации](src/ArduionoGamepad.Rotations/TrainingDuel.cs) → [правила учебного сеанса](src/ArduionoGamepad.Core/Logic/Pve) |
| Запись и отображение маршрута | [RoutePage.cs](src/ArduionoGamepad.Desktop/RoutePage.cs), [RouteEditor.cs](src/ArduionoGamepad.Desktop/RouteEditor.cs), [RouteDiagram.cs](src/ArduionoGamepad.Desktop/RouteDiagram.cs) и [тесты окна](tests/ArduionoGamepad.Desktop.Tests/RouteScreenTests.cs) |
| Сохранённые маршруты | [RouteBook.cs](src/ArduionoGamepad.Core/Logic/Pve/RouteBook.cs) → [RouteSession.cs](src/ArduionoGamepad.Core/Logic/Pve/RouteSession.cs) → [RouteTests.cs](tests/ArduionoGamepad.Tests/RouteTests.cs) |
| Упражнения PvP | [PvpPage.cs](src/ArduionoGamepad.Desktop/PvpPage.cs) → [PvpController.cs](src/ArduionoGamepad.Desktop/PvpController.cs) → [правила матча](src/ArduionoGamepad.Core/Logic/Pvp) → [счётчики выбора цели](src/ArduionoGamepad.Core/Logic/Pvp/TeamFocus.cs) |
| Настройки и отчёты | [Хранилища в Core/Host](src/ArduionoGamepad.Core/Host), [RotationStore.cs](src/ArduionoGamepad.Rotations/RotationStore.cs) |

Для доработки одного экрана другому разработчику обычно достаточно его файла, `Ui.cs`, `Theme.xaml`, соответствующего контроллера и теста из [Desktop.Tests](tests/ArduionoGamepad.Desktop.Tests). Для изменения правил приложите также модели и [модульные тесты](tests/ArduionoGamepad.Tests). В готовом архиве исходников исключены личные настройки, отчёты, игровые журналы, учётные записи и файлы сохранений.

Имена и цвета карточек меняются в `ModuleCatalog.Jobs`, пути значков добавляются в конец списка `Ui.Paths`. Для нового пункта боевого меню используйте список `ModuleCatalog.Combat`. Порядок пунктов отличается от значений `PveMode` в профилях. `StoredPlan` хранит боевой режим, а `Plan` временно подставляет активную профессию. Сеанс и отчёт принадлежат режиму, из которого был запуск. Проверяйте переход в соседний раздел в момент паузы и остановку оттуда.

Чтобы изменить число точек, начните с `FarmRoute.MaxPoints`. Проверки названий и действий выполняет `Check`. Старые имена точек читает `RouteBook.FromHunt`. Для изолированного теста перехода создайте `PveSession.Training` с тестовым исходом и вызывайте `Step()`. Строки пути строит `AdvanceRoute`. При добавлении нового действия проверьте отмену до подтверждения, после боя и на выходе. Не начисляйте награду в обработчике кнопки или при рисовании карты.

Имя и выход материала задаёт `FarmRoute`, начальные пути — `RouteBook.MaterialExample`. Сбор ткани и кожи выполняет `Harvest` в [Hunt.cs](src/ArduionoGamepad.Core/Logic/Pve/Hunt.cs) после подтверждения. Тесты [материалов](tests/ArduionoGamepad.Tests/MaterialRouteTests.cs) и [окна](tests/ArduionoGamepad.Desktop.Tests/MaterialScreenTests.cs) различают сбор и убийство. Для изменения правил разбора начните с [SalvagePage.cs](src/ArduionoGamepad.Desktop/SalvagePage.cs). Условия защиты определяет [SalvagePlan.Exclusion](src/ArduionoGamepad.Core/Logic/Pve/SalvagePlan.cs). Их применяют повторно перед началом действия.

## Где править общие правила

- Чтобы поменять подписи места или смысл флажка, начните с [ProfessionInfo.For](src/ArduionoGamepad.Core/Model/ProfessionProfiles.cs). Позиции `First`, `Second`, `Third` уже записаны в старых файлах. Затем сверьте [примеры окна](src/ArduionoGamepad.Desktop/ProfessionPages.cs) и [вывод консоли](src/ArduionoGamepad.Host/ProfileConsole.cs).
- Правило переходов находится в [Fsm.Next](src/ArduionoGamepad.Core/Logic/Fsm.cs), время активности и паузы считает [SessionJournal](src/ArduionoGamepad.Core/Logic/SessionJournal.cs). Сначала добавьте сценарий в [SessionJournalTests](tests/ArduionoGamepad.Tests/SessionJournalTests.cs). Вызовы принимают время с начала сеанса, поэтому отметки должны возрастать или оставаться равными.
- Для изменения ограничений сбора проверьте [CollectionSession](src/ArduionoGamepad.Core/Logic/CollectionSession.cs). Для одного исхода заброса меняют [FishingSession.FinishCast](src/ArduionoGamepad.Core/Logic/FishingSession.cs), последовательность событий для ручной проверки задаёт [FishingTrial](src/ArduionoGamepad.Core/Host/FishingTrial.cs). Сценарий в консоли и кнопка «Пробная рыбалка» используют один расчёт.
- Прежде чем удалять формат данных, проверьте его читателей. Для PvE это [PveStore](src/ArduionoGamepad.Core/Host/PveStore.cs), где настройки и контрольные точки используют один документ. Для PvP это [PvpStore](src/ArduionoGamepad.Core/Host/PvpStore.cs). Завершённые отчёты открывать и переписывать при изменении профиля не требуется.
- Чтобы изменить сведения на странице установки, начните с [ClientProfile](src/ArduionoGamepad.Core/Diagnostics/ClientProfile.cs) и [ClientLog](src/ArduionoGamepad.Core/Host/ClientLog.cs). Для ручной строки персонажа есть отдельный [CharacterSnapshot](src/ArduionoGamepad.Core/Diagnostics/CharacterSnapshot.cs). Снимок относится к указанному времени и не является непрерывным наблюдением.

## Включение и удаление разделов

Для обычного отключения нажмите «Настройки» в заголовке окна. Выбор записывается в `Data/modules.json` отдельно от персонажей. Он управляет доступом к страницам, кнопкам и выбору режима. Уже сохранённые ротации можно использовать в тренировках и при выключенном редакторе.

1. [ModuleCatalog.cs](src/ArduionoGamepad.Desktop/ModuleCatalog.cs) задаёт состав меню, профессий, режимов PvE и PvP. Для смены текста исправляйте подпись. Ключи и значения перечислений остаются прежними, чтобы старые файлы открывались и после обновления.
2. Для новой страницы добавьте значение в конец `Section`, запись в `Pages`, файл страницы и ветвь `SectionContent()` в [Dashboard.cs](src/ArduionoGamepad.Desktop/Dashboard.cs). Проверьте статус и ссылки из других разделов. Вызов `Available` убирает неработающие ссылки. Выбор по умолчанию задаёт `ModuleOptions.Defaults`.
3. [ModuleSettingsPage.cs](src/ArduionoGamepad.Desktop/ModuleSettingsPage.cs) фильтрует списки, выбирает первую доступную страницу и защищает открытые задачи в `IsInUse`. Если новый раздел может оставаться занятым после перехода, добавьте здесь его проверку. Постоянный вход в настройки оставьте вне отключаемого списка.
4. Для удаления раздела из самой сборки найдите все обращения к соответствующему `Section`, включая быстрые переходы. Удалите их вместе со страницей и записью в реестре. Если код читает старые файлы, оставьте тип данных и прежние номера формата. Для удаления только из меню достаточно пользовательской настройки.
5. [LocalCatalog.cs](src/ArduionoGamepad.Core/Host/LocalCatalog.cs) читает ограниченный по размеру файл и отклоняет устаревшую запись. [ModuleScreenTests.cs](tests/ArduionoGamepad.Desktop.Tests/ModuleScreenTests.cs) показывает, как проверить запуск с пустым меню, восстановление и защиту формы.

## Из чего состоит профиль фарма

Откройте [памятку по кнопкам](Farming.md). [FarmPage.cs](src/ArduionoGamepad.Desktop/FarmPage.cs) выбирает текущий вид и связывает его со штатными формами. [FarmWorkspace.cs](src/ArduionoGamepad.Desktop/FarmWorkspace.cs) содержит кнопки, подтверждения и выбор файлов. [FarmSummary.cs](src/ArduionoGamepad.Desktop/FarmSummary.cs) задаёт текст предпросмотра. [FarmScreenTests.cs](tests/ArduionoGamepad.Desktop.Tests/FarmScreenTests.cs) использует те же команды и реальные временные файлы, минуя только системный выбор пути.

[FarmPreset.cs](src/ArduionoGamepad.Core/Model/Farming/FarmPreset.cs) хранит имя и один из трёх допустимых вариантов параметров. Поле `kind` задаёт семейство. Код `ActivityKey()` отделяет конкретный вид фарма, например два способа снятия шкур. В [PveSetup.cs](src/ArduionoGamepad.Core/Model/Farming/PveSetup.cs) методы `Capture`, `Check` и `Apply` соответственно собирают, проверяют и накладывают параметры на выбранного персонажа. Добавляя режим, поменяйте все три. Чтобы не потерять данные соседнего режима, берите за основу текущий профиль пользователя.

[FarmPresetStore.cs](src/ArduionoGamepad.Core/Host/FarmPresetStore.cs) читает локальный каталог версии 1 из `Data/farm-profiles.json`. Лимит составляет 32 записи на одно занятие в рамках персонажа и специализации и 8 МиБ на весь файл. Локальная запись включает владельца. Экспорт `*.farm.json` версии 1 содержит одну запись без владельца, истории или прогресса. При импорте действует лимит 256 КиБ. [Тесты обмена](tests/ArduionoGamepad.Tests/FarmPresetTests.cs) проверяют разные виды занятий с одинаковым названием, изменение настроек в соседнем окне и повреждённые файлы.

В [ProfileStore.Apply](src/ArduionoGamepad.Core/Host/ProfileStore.cs) место и четыре флажка базовой профессии записываются одной операцией. Изменения персонажа и настроек в другом окне проверяются перед записью. У маршрута сохраняются только выбранный путь и ссылка на ротацию. Обработка добычи и общие ограничения по сумкам используют местные параметры. Перенос фильтра вещей выполняется отдельно через профиль распыления.

## Как разобрать один учебный режим

[PveSession.Step](src/ArduionoGamepad.Core/Logic/Pve/PveSession.cs) передаёт очередной шаг нужной части того же класса. Префикс её имени в окне может отличаться от названия файла в ядре. Все примеры ниже используют локальные события.

| Изменение | Точка входа | Чем проверить |
| --- | --- | --- |
| Причина блокировки запуска до первого шага | [PveReadiness.Inspect](src/ArduionoGamepad.Core/Logic/Pve/PveReadiness.cs) | [PveReadinessTests](tests/ArduionoGamepad.Tests/PveReadinessTests.cs) |
| Выбор существа и отдельный зачёт самообороны | [PveSession.Choose и ConfirmKill](src/ArduionoGamepad.Core/Logic/Pve/Hunt.cs) | [PveHuntTests](tests/ArduionoGamepad.Tests/PveHuntTests.cs) |
| Подписи материала и расчёт количества ткани или кожи | [RouteBook](src/ArduionoGamepad.Core/Logic/Pve/RouteBook.cs), [RouteSession](src/ArduionoGamepad.Core/Logic/Pve/RouteSession.cs), [PveSession.Harvest](src/ArduionoGamepad.Core/Logic/Pve/Hunt.cs) | [MaterialRouteTests](tests/ArduionoGamepad.Tests/MaterialRouteTests.cs) |
| Допустимые вещи и сверка перед начислением | [SalvagePlan.Exclusion](src/ArduionoGamepad.Core/Logic/Pve/SalvagePlan.cs), [SalvageQueue](src/ArduionoGamepad.Core/Logic/Pve/SalvageQueue.cs), [Disenchant](src/ArduionoGamepad.Core/Logic/Pve/Disenchant.cs) | [SalvageTests](tests/ArduionoGamepad.Tests/SalvageTests.cs) |
| Новый шаг после возвращения в зону | [QuestProgress.Next](src/ArduionoGamepad.Core/Logic/Pve/QuestPlan.cs), [Quests](src/ArduionoGamepad.Core/Logic/Pve/Quests.cs), [Leveling](src/ArduionoGamepad.Core/Logic/Pve/Leveling.cs) | [QuestTests](tests/ArduionoGamepad.Tests/QuestTests.cs), [LevelingTests](tests/ArduionoGamepad.Tests/LevelingTests.cs) |
| Отличия очереди и группового примера | [DungeonQueue](src/ArduionoGamepad.Core/Logic/Pve/DungeonQueue.cs), [DungeonMap](src/ArduionoGamepad.Core/Logic/Pve/DungeonMap.cs) | [DungeonTests](tests/ArduionoGamepad.Tests/DungeonTests.cs) |
| Состояние союзников и противников в тренировке | [MatchExamples.Frame](src/ArduionoGamepad.Core/Logic/Pvp/MatchExamples.cs), [TeamFocus.Count](src/ArduionoGamepad.Core/Logic/Pvp/TeamFocus.cs) | [TeamFocusTests](tests/ArduionoGamepad.Tests/TeamFocusTests.cs) |
| Приглашения и результат серии матчей | [PvpSession.Step](src/ArduionoGamepad.Core/Logic/Pvp/PvpSession.cs) | [PvpSessionTests](tests/ArduionoGamepad.Tests/PvpSessionTests.cs) |

Например, чтобы поменять начальное количество ткани за одну цель, начните с `RouteBook.MaterialExample(false)`. Сохранённый путь уже содержит собственное значение `Units`. Для проверки начального примера используйте временную папку теста или нового персонажа, чтобы не менять личные маршруты.

## Как изменить вид окна

1. Начните с [Dashboard.cs](src/ArduionoGamepad.Desktop/Dashboard.cs). В `Draw` собирается всё окно, `SectionContent` выбирает открытую страницу, `DrawBody` обновляет её содержимое, а `SetPageMargin` задаёт внешние отступы. Чтобы поправить одну карточку, перейдите из `SectionContent` в файл её страницы.
2. Найдите нужную надпись. У кнопки `Btn` первый аргумент задаёт текст, второй — действие по нажатию. Сохраните имя в `.Id(...)`. С ним связаны проверка кнопки и средства доступности. Общие функции для элементов находятся в [Ui.cs](src/ArduionoGamepad.Desktop/Ui.cs), шаблоны и состояния — в [Theme.xaml](src/ArduionoGamepad.Desktop/Theme.xaml).
3. Для примера проследите перенос строки в [PriorityRows.cs](src/ArduionoGamepad.Desktop/PriorityRows.cs). `EnableDragging` обрабатывает жест, `Reorder` меняет очерёдность. При изменении способа управления сохраните общий путь обновления порядка.
4. Проверьте изменённую страницу на ширине 860 и 640, с длинным русским названием, пустым списком и выключенным соседним разделом. Сверьте с [дизайном №11](../DESIGN.md).

## Проверка правки

Запускайте команды из корня репозитория в PowerShell. Если кеш зависимостей ещё пуст, см. [первую сборку](README.md).

```powershell
./Source/Build.ps1 -Offline
```

Для проверки именно клиентской части после сборки откройте папку Source. В ней действует выбор SDK из global.json.

```powershell
Push-Location -LiteralPath Source
try {
    dotnet test ArduionoGamepad.sln -p:Platform=x64 -c Release --no-build --no-restore --filter "FullyQualifiedName~Client|FullyQualifiedName~Snapshot|FullyQualifiedName~Workspace"
} finally {
    Pop-Location
}
```

## Как добавить проверку профиля или раздела

Сначала проверьте поведение без окна в [FarmPresetTests.cs](tests/ArduionoGamepad.Tests/FarmPresetTests.cs). Подготовьте одно занятие, измените настройку и заново откройте каталог. Сравните сохранённое значение и убедитесь, что одноимённый профиль соседнего занятия не изменился. В тестах используйте отдельные временные папки.

В [FarmScreenTests.cs](tests/ArduionoGamepad.Desktop.Tests/FarmScreenTests.cs) показан такой же путь через кнопки, а в [ModuleScreenTests.cs](tests/ArduionoGamepad.Desktop.Tests/ModuleScreenTests.cs) — через отключение раздела. [ScreenTest.cs](tests/ArduionoGamepad.Desktop.Tests/ScreenTest.cs) содержит общие функции. `Run` создаёт изолированное окружение. `Open` строит окно со стандартными настройками, `OpenWithSimulator` явно включает симулятор. `Press` и `Choose` работают с идентификаторами элементов из `.Id(...)`. После действия проверьте и подпись на экране, и то, что восстановилось при повторном открытии.

Для быстрого прогона этих трёх групп после сборки выполните в папке `Source` следующую команду. При изменении кода сначала пересоберите решение, иначе `--no-build` оставит предыдущие библиотеки.

```powershell
dotnet test ArduionoGamepad.sln -p:Platform=x64 -c Release --no-build --no-restore --filter "FullyQualifiedName~FarmPresetTests|FullyQualifiedName~FarmScreenTests|FullyQualifiedName~ModuleScreenTests"
```

При изменении аддона выполните из корня `lua5.1 Source/tests/AddOnTests.lua`. Тест использует заменители функций WoW. Включить эталонные снимки WPF можно переменной `ARDUIONOGAMEPAD_UI_SNAPSHOTS` с полным путём к локальной папке. Проверяйте оба размера, 860 и 640 px, и возвращение на исходную вкладку после изменения настроек.

## Как добавить условие ротации

1. В конец `Metric` в [Model.cs](src/ArduionoGamepad.Rotations/Model.cs) добавьте новый показатель. Подпись, единицы и точность задайте в [Fields.Info](src/ArduionoGamepad.Rotations/Fields.cs). Если показатель связан с эффектом, проверьте также `IsEffect`, `IsDebuff` и `NeedsName`.
2. Храните ручное значение в [CombatSample](src/ArduionoGamepad.Rotations/CombatSample.cs). Укажите, нужна ли цель в `TestNeedsTarget`, а чтение реализуйте в `ReadValue`. При отсутствии цели сохраняйте результат «нет данных», чтобы отрицание НЕ случайно не включало правило.
3. Проверьте [валидацию](src/ArduionoGamepad.Rotations/RotationValidation.cs), [объяснение выбора](src/ArduionoGamepad.Rotations/RotationPreview.cs) и [проверку совместимости условий](src/ArduionoGamepad.Rotations/ConditionSearch.cs). Если достигнут предел поиска, предупреждение о неполной проверке должно остаться.
4. Свяжите поле с [редактором условий](src/ArduionoGamepad.Desktop/ConditionEditor.cs) и [формой ручного ввода](src/ArduionoGamepad.Desktop/SimulationForm.cs). В старом файле сравнения нового поля ещё нет. Определите, как читать старые записи, и добавьте пример такого файла в тест.
5. Проверьте хотя бы одно совпадение, пограничное значение, отрицание и сочетание с более высоким правилом. Для этого есть [RotationPreviewTests](tests/ArduionoGamepad.Tests/RotationPreviewTests.cs) и [RotationDiagnosticsTests](tests/ArduionoGamepad.Tests/RotationDiagnosticsTests.cs). Описание последствий учебного действия находится отдельно в [TrainingDuel](src/ArduionoGamepad.Rotations/TrainingDuel.cs).

Контракты технического стенда из [CONTRACTS.md](../CONTRACTS.md) не нужны при изменении условий, профилей и интерфейса. Проверки локальных кадров и ресурсов изолированы от пользовательских сценариев. Не подставляйте учебные значения вместо отсутствующих показателей клиента.

## Сравнение ручных состояний

Вход из [симулятора](src/ArduionoGamepad.Desktop/SimulatorPage.cs) открывает [выбор версий и шагов](src/ArduionoGamepad.Desktop/ComparisonWorkspace.cs). Карточки действий, разбор и таблица всех шагов находятся в [ComparisonDetails.cs](src/ArduionoGamepad.Desktop/ComparisonDetails.cs). Полный путь пользователя проверяют [тесты окна](tests/ArduionoGamepad.Desktop.Tests/ComparisonScreenTests.cs).

Модель [ComparisonSet и ComparisonStore](src/ArduionoGamepad.Rotations/ComparisonStore.cs) хранит до 16 состояний и снимок исходной ротации на пару персонаж и специализация. В `Data/comparisons.json` хранятся только явные ручные данные. В файле нет путей к клиенту и событий журналов. Изменение файла другим окном отменяет сохранение.

[RotationComparison](src/ArduionoGamepad.Rotations/RotationComparison.cs) проверяет оба варианта на каждой копии одного состояния. Выбор и пропуски даёт существующий `IRotationPreview`. [TrainingDuel](src/ArduionoGamepad.Rotations/TrainingDuel.cs) оценивает время только по заданным эффектам. Изменения урона, даже если первое действие совпадает, проверяйте тестом `SameFirstActionCanLeadToDifferentTimeAndASecondActionDifference` в [ComparisonTests.cs](tests/ArduionoGamepad.Tests/ComparisonTests.cs).

## Как устроена сборка решения

[Directory.Build.props](Directory.Build.props) применяет общие параметры .NET, x64 и пакетов к семи проектам. Имя файла приложения, его папка выпуска и две основные зависимости указаны в [Desktop.csproj](src/ArduionoGamepad.Desktop/ArduionoGamepad.Desktop.csproj). Поэтому имя папки проекта и имя запускаемого файла могут отличаться.

- [Core](src/ArduionoGamepad.Core/ArduionoGamepad.Core.csproj) хранит данные и правила занятий. [Rotations](src/ArduionoGamepad.Rotations/ArduionoGamepad.Rotations.csproj) проверяет условия и выбирает следующее действие. В этих библиотеках нет зависимости от WPF.
- [Host](src/ArduionoGamepad.Host/ArduionoGamepad.Host.csproj) запускает консольные примеры, [учебная утилита](src/ArduionoGamepad.Tools.OffsetProbe/ArduionoGamepad.Tools.OffsetProbe.csproj) проверяет собственный образец. Для обычного запуска окна открывайте `ArduionoGamepad.exe`.
- [Основные тесты](tests/ArduionoGamepad.Tests/ArduionoGamepad.Tests.csproj) проверяют модель и консольные примеры, [оконные](tests/ArduionoGamepad.Desktop.Tests/ArduionoGamepad.Desktop.Tests.csproj) — действия пользователя, надписи и компоновку WPF.

## Где меняется состав поставки

- [Build.ps1](Build.ps1) запускает сборку, тесты и публикацию. Если добавляете файл, нужный при запуске, решите, будет ли он образцом или пользовательской настройкой. Сверьтесь с блоком копирования `client-profile.jsonc`. При обновлении приложения уже существующая настройка сохраняется.
- [Package.ps1](Package.ps1) создаёт два архива. В список `$windows` включайте только необходимые файлы и чистые примеры. Пути в инструкциях внутри ZIP корректирует `Read-ArduionoGuide`. Для добавления исходника в комплект разработчика включите его в Git. Восстановленные пакеты и пользовательские данные туда не входят.
- Формат строки ручного снимка связывает [дополнение](AddOns/ArduionoGamepad/ArduionoGamepad.lua), [проверки Lua](tests/AddOnTests.lua) и [тесты чтения в C#](tests/ArduionoGamepad.Tests/CharacterSnapshotTests.cs). После изменения сверяйте вставку и импорт файла. В обоих случаях нынешний контракт предусматривает один снимок.
- [Сборка диагностики](firmware/Build.ps1) независима от выпуска Windows. [Проверки C++](firmware/tests/parser.cpp) возвращают номер первого сбоя [эмулятору](firmware/tests/run.cjs). При наличии локальных инструментов команда `./Source/firmware/Build.ps1` проверяет пример без подключения платы.

## Как повторить проверки после очистки

- **Приложение.** Из корня проекта выполните `./Source/Build.ps1 -Offline`. Восстанавливаемые папки `bin`, `obj` и `Source/firmware/obj` не нужны для запуска уже опубликованной версии. Локальные пакеты для сборки находятся в `Source/.packages`.
- **Макет.** [VerifyReference.cjs](tests/VerifyReference.cjs) запускается командой `node Source/tests/VerifyReference.cjs` при установленном Edge и доступном Node.js модуле Playwright. Тест открывает локальный HTML в фоновом режиме без сети, проверяет шесть профессий, остальные разделы и размеры 860 и 640. Временные снимки создаются в `Build/Checks`.
- **Дополнение.** [AddOnTests.lua](tests/AddOnTests.lua) работает с подставными ответами Lua 5.1 из корня проекта. На машине разработки доступен модуль `lupa.lua51` в `Source/.tools/LuaRuntime`. В архивы библиотека и инструменты компилятора не входят.
- **Данные.** Не удаляйте `Data` и `Config` при чистой сборке. Настройки и отчёты профессий могут находиться в `Build/ArduionoGamepad.Host/Data`. Остальные настройки и отчёты находятся в `Build/ArduionoGamepad/Data`.

Для проверки уже открытого проекта см. [инструкции упаковки и запуска](README.md).
