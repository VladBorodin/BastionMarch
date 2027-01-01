# Локальная проверка BastionMarch в Unity

## Повседневная работа

Команды выполняются из корня репозитория в PowerShell. Параметр `-ExecutionPolicy Bypass`
действует только в дочернем процессе Windows PowerShell. Менять политику пользователя
или компьютера не требуется. Основной проект может оставаться открытым в редакторе.
Сохраните изменения на диск. Во время прогона не запускайте ещё один Unity Test Runner
для этого проекта, поскольку Unity пишет и в общий пользовательский XML.

Изменения кода и ассетов сначала проверяйте выборочно. Затем запускайте оба полных
набора на том же снимке. Любой ненулевой код выхода требует проверки лога и XML.

```powershell
# Проверить сохранённую сцену, создание и защиту от перезаписи
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Tools\Run-UnityEditModeTests.ps1 -TestFilter TechnicalBattleSceneToolsTests -ExpectedCount 3

# Чертежи 8×2, маршруты, тяга, питание, пять залпов и отказы снабжения
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Tools\Run-UnityTests.ps1 -Platform EditMode -TestFilter ReferenceBattery -ExpectedCount 20

# Каталог, ходовые, крыша, бытовой объём и обе сборки 8×2
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Tools\Run-UnityTests.ps1 -Platform EditMode -TestFilter 'ReferenceBattery;StandardArmamentDefinitionsTests;BastionRoofPlacementTests;GameRunningGearTests;BastionHabitationPreviewTests' -ExpectedCount 55

# Пригодность конструкции и задания, снабжение, контур брони и макет в редакторе
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Tools\Run-UnityTests.ps1 -Platform EditMode -TestFilter 'BastionDesignValidatorTests;BastionFireValidatorTests;BastionArmorContourTests;BastionMissionContourTests;ArmorPreviewToolsTests' -ExpectedCount 75

# Машина № 17, быт, маршруты, обе батареи, допуск, сцена и локализация
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Tools\Run-UnityTests.ps1 -Platform EditMode -TestFilter 'ShowcaseScenarioTests;ReferenceBattery;BastionMissionContourTests;BastionDesignValidatorTests;BastionFireValidatorTests;BastionHabitationPreviewTests;ShowcaseSceneToolsTests;HabitationPlanTests;ShowcaseHabitationTests' -ExpectedCount 113
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Tools\Run-UnityTests.ps1 -Platform PlayMode -TestFilter 'BastionShowcaseTests;BastionLocalizationCatalogTests' -ExpectedCount 18

# Названия RU/EN и снимки четырёх ходовых
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Tools\Run-UnityTests.ps1 -Platform PlayMode -TestFilter 'BastionLocalizationCatalogTests;CapturesGameRunningGearWithoutAddingADeck' -ExpectedCount 9

# Изоляция попаданий, выбор цели и прогноз по раскрытым сведениям
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Tools\Run-UnityTests.ps1 -Platform EditMode -TestFilter BattlePlaneIsolationTests -ExpectedCount 11
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Tools\Run-UnityTests.ps1 -Platform PlayMode -TestFilter 'TechnicalBattleAimSelectionTests;TechnicalBattleTrajectoryTests' -ExpectedCount 20

# Полигон, прогноз, локализация модулей и отключение HUD после уничтожения камеры или Canvas
$filter = 'TechnicalBattleTrajectoryTests;TechnicalBattleDeliveryTests;LiveHudShowsForecastAndResolvedPathsWithoutReplayingThePhase;BastionLocalizationCatalogTests;HudCanDisableAfterSceneCameraWasDestroyed;HudCanDisableAfterCanvasWasDestroyed'
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Tools\Run-UnityTests.ps1 -Platform PlayMode -TestFilter $filter -ExpectedCount 23

# Обе полные группы последовательно
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Tools\Run-UnityTests.ps1 -Platform All
```

В [основном скрипте](../Tools/Run-UnityTests.ps1) допустимы `-Platform EditMode`,
`-Platform PlayMode` и `-Platform All` (по умолчанию). [Старый вход EditMode](../Tools/Run-UnityEditModeTests.ps1)
передаёт параметры этому же скрипту. Для одного режима доступны `-TestFilter` и
`-ExpectedCount`. Фильтр передаётся Unity одной строкой. Ожидаемое количество в примерах
относится к текущему полигону. После намеренного расширения группы сверьте новые имена
и обновите количество. Выборочный запуск никогда не заменяет полную проверку.

Для [визуальной проверки брони](Design_ArmorContour_RU.md) откройте
`BastionMarch → Design → Armor Workshop` в обычном редакторе.
Сравнительный чертёж создаёт пункт `Armor Preview` в том же меню.
Тест экспорта сохраняет SVG в `Library/BastionMarch` тестовой копии.
Точный путь есть в `EditMode.log` по строке `Armor preview:`.
Для чтения SVG запускать вторую копию в редакторе не требуется.

### Общие настройки, проход через шахту и трап

Используйте [реестр](FeatureRegister_RU.md) вместе с [назначениями](Controls_RU.md).
Команды для выборочной проверки этапа 10 выполняются по очереди.

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Tools\Run-UnityTests.ps1 -Platform EditMode -TestFilter 'GameBindingTests;ConvoyMachinesTests;OperationLiftTests;OperationRunTests;OperationLogisticsTests' -ExpectedCount 75
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Tools\Run-UnityTests.ps1 -Platform PlayMode -TestFilter 'GameInputTests;OperationSettingsTests;OperationLiftViewTests;LegacyControlsTests;BastionLocalizationCatalogTests;OperationRampTests;OperationFittingTests;ShipyardVisualTests;OperationMarchTests;OperationSectionTests;ParkingTests;ShipyardDeskTests;OperationFrontTests;BastionShowcaseTests;BastionPrototypeSceneTests.CargoShaft;ManeuverTests;TechnicalBattleCameraTests' -ExpectedCount 94
```

Для ввода в фоновом редакторе SceneInputProfile использует временную
копию InputSettings. События клавиатуры и мыши проходят обычное обновление
Unity. После проверки возвращаются исходные настройки и устройства.
Новые привязки проверяются на отдельном временном ключе PlayerPrefs.
Файлы проекта и сохранение игрока для этого не нужны.

В PlayMode.log найдите строки с `frames:` для CommandSettings,
PreferencePages, LiftInspection, LiftBoarding и Ramp с названием ходовой.
Проверьте конфликт назначения, надпись на борту при открытом меню,
видимую непрерывную лестницу, непрозрачный проход перед дверью и 40 %
непрозрачности при пересечении разреза. У стоящей машины сравните
положение обеих опор с грунтом. После выборочной проверки выполните
полные EditMode и PlayMode на том же снимке.

### Походный осмотр и полигон

Для [вооружения и живучести](Arsenal_RU.md), [манёвра](Maneuver_RU.md),
[артиллерии](Artillery_RU.md), [дуэли](Duel_RU.md),
[стоянки](Convoy_RU.md) и регрессий общего
времени из корня проекта выполните

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Tools\Run-UnityTests.ps1 -Platform EditMode -TestFilter 'Convoy;BastionRoofPlacementTests;GameRunningGearTests;FirstMarch;ShowcaseScenarioTests;ReferenceBattery;BastionMissionContourTests;BastionDesignValidatorTests;BastionFireValidatorTests;BastionHabitationPreviewTests;ShowcaseSceneToolsTests;HabitationPlanTests;ShowcaseHabitationTests;BattleCommandWindowTests;BattleTurnCoordinatorTests;BattleSessionTests;DuelRangeTests;MarchSuspensionTests;TurnCycle;BattleTime;BattlePhase;TurnPhaseResolver;BastionTurnSession;BattleSpatial;DefaultModuleWorkPhaseIntegrationTests;MoveBrigadePhaseResolverTests;Gunnery;DamageControl;RangeIntel;WeaponPreparationSessionTests;WeaponReloadSessionTests;WeaponMount;Brigade;ModuleWork;Maneuver;MobileArcTests;CrossingTests;RangeImpactTests;RangeArsenalTests;EngineerMissionTests;EnergyAccumulatorTests;BattleStationTests;RangeHazardTests;OperationRunTests;OperationCrewTests;OperationBallisticsTests;OperationFrontTests;OperationCoverTests;OperationIntelTests' -ExpectedCount 1289
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Tools\Run-UnityTests.ps1 -Platform PlayMode -TestFilter 'ConvoyTests;FirstMarchTests;BastionShowcaseTests;BastionLocalizationCatalogTests;ConvoyGearTests;ParkingTests;DuelSceneTests;TechnicalBattle;ArtilleryTests;ManeuverTests;ArsenalTests;TechnicalContactFactTests;StationSceneTests;EngineerStrideTests;OperationSceneTests;OperationPersonnelTests;OperationFrontTests;OperationMarchTests' -ExpectedCount 207
```

Для [верфи 2.0](Shipyard2_RU.md) можно сначала проверить чертежи,
арсенал и управление батареями. Выборка сохраняет кадры верфи, уступов,
тяжёлых установок и испытания. Ищите в PlayMode.log строки
`ShipyardModern frames`, `TerracedBattery frames`, `TerracedSiege frames`,
`TerracedSilo frames`, `TerracedEnergy frames`, `BatteryPage frames`
и `FireExercise frames`. Вместе с выборкой на том же снимке выполните
полные группы EditMode и PlayMode.

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Tools\Run-UnityTests.ps1 -Platform EditMode -TestFilter 'OperationArchitectureTests;OperationArsenalTests;ShieldYardTests' -ExpectedCount 73
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Tools\Run-UnityTests.ps1 -Platform PlayMode -TestFilter 'OperationBatteryPageTests;ShipyardModernTests;OperationBatteryModelTests' -ExpectedCount 11
```

Для [конструктора](Shipyard_RU.md) проверьте отдельно расчёт, снабжение,
переоборудование, органы управления и представление четырёх ходовых.
Второй фильтр включает сборку машины с нуля, выезд и выстрел.

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Tools\Run-UnityTests.ps1 -Platform EditMode -TestFilter 'OperationBlueprintTests;OperationLogisticsTests;ShipyardDrawingTests' -ExpectedCount 39
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Tools\Run-UnityTests.ps1 -Platform PlayMode -TestFilter 'ShipyardDeskTests;ShipyardVisualTests' -ExpectedCount 12
```

Для отдельной записи сборки и боя используйте команду ниже. При включённой
записи тест сохраняет `ShipyardTour/…/Shipyard.mp4` (32 секунды, 1920×1080,
30 кадров/с). При обычном прогоне вместо ролика остаются четыре кадра.
Точные пути к материалам ищите в `PlayMode.log` по строкам `ShipyardTour frames`,
`Shipyard frames`, `YardDetails frames` и [названиям шасси](ShipyardVisual_RU.md).

```powershell
$previous = $env:BASTIONMARCH_CAPTURE_YARD
try {
    $env:BASTIONMARCH_CAPTURE_YARD = '1'
    powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Tools\Run-UnityTests.ps1 -Platform PlayMode -TestFilter 'BuildFromTheKeelAndFightInTheSameVehicle' -ExpectedCount 1
} finally {
    $env:BASTIONMARCH_CAPTURE_YARD = $previous
}
```

Для проверки [люков и кабины](OperationLift_RU.md), [планировки](OperationLiving_RU.md),
[энергетических щитов](OperationShield_RU.md) и [борта](OperationLivery_RU.md)
выполните следующие команды. В обычном прогоне переменную можно пропустить.
Она включает 24-секундную запись окраски, смены разрезов и пробного цикла
кабины. Тест использует отдельный слот в Library и временную клавиатуру
Input System, удаляет её после проверки ввода и восстанавливает прежнее
устройство. Пути ищите в PlayMode.log по именам `OperationFitting`,
`OperationTripod`, `OperationLanding`, `LivingDeck`, `OperationShield`,
`YardLivery`, `YardFinishes`, `YardShort` и `YardStock`.

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Tools\Run-UnityTests.ps1 -Platform EditMode -TestFilter 'OperationCustomizationTests;OperationLivingTests;OperationLiftTests;OperationShieldTests' -ExpectedCount 40
$previous = $env:BASTIONMARCH_CAPTURE_FITTING
try {
    $env:BASTIONMARCH_CAPTURE_FITTING = '1'
    powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Tools\Run-UnityTests.ps1 -Platform PlayMode -TestFilter 'OperationFittingTests;OperationLivingVisualTests;OperationShieldArtTests;OperationLiveryTests' -ExpectedCount 10
} finally {
    $env:BASTIONMARCH_CAPTURE_FITTING = $previous
}
```

Для короткой проверки основного выезда в [операции «Рубеж»](Operation_RU.md)
запустите два фильтра ниже. Имена классов OperationFrontTests совпадают
в двух разных сборках. PlayMode сохраняет 13 кадров `Front` и два
кадра `Forward` в `Library/BastionMarch` тестовой копии. Точные каталоги
указаны в журнале PlayMode. Переменная в примере включает дополнительную
запись `Forward/…/Front.mp4` длительностью 55 секунд при 1920×1080 и
30 кадрах/с. Для обычной проверки пропустите установку переменной.

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Tools\Run-UnityTests.ps1 -Platform EditMode -TestFilter 'OperationFrontTests;OperationCoverTests;OperationIntelTests' -ExpectedCount 48
$previous = $env:BASTIONMARCH_CAPTURE_FRONT
try {
    $env:BASTIONMARCH_CAPTURE_FRONT = '1'
    powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Tools\Run-UnityTests.ps1 -Platform PlayMode -TestFilter 'OperationFrontTests;OperationMarchTests' -ExpectedCount 13
} finally {
    $env:BASTIONMARCH_CAPTURE_FRONT = $previous
}
```

Для проверки учебного боя на 3,6 км используйте прежние фильтры.
Проверка PlayMode сохраняет 19 кадров. Путь указан в журнале после
`Operation frames`. Для записи ролика `Operation.mp4` длительностью
75 секунд установите переменную как в примере. При проверке только
кадров оставьте её незаданной.

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Tools\Run-UnityTests.ps1 -Platform EditMode -TestFilter 'OperationBallisticsTests;OperationCrewTests;OperationRunTests' -ExpectedCount 90
$previous = $env:BASTIONMARCH_CAPTURE_OPERATION
try {
    $env:BASTIONMARCH_CAPTURE_OPERATION = '1'
    powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Tools\Run-UnityTests.ps1 -Platform PlayMode -TestFilter 'OperationSceneTests;OperationPersonnelTests' -ExpectedCount 11
} finally {
    $env:BASTIONMARCH_CAPTURE_OPERATION = $previous
}
```

Для записи [двух боевых постов и аварийной службы](BattleStations_RU.md)
используйте фрагмент ниже. Путь указан в `Stations frames` в журнале
PlayMode. При обычном прогоне сохраняются 16 кадров. С переменной
окружения дополнительно записывается `Stations.mp4` длительностью
75 секунд, 1920×1080 при 30 кадрах/с.

```powershell
$previous = $env:BASTIONMARCH_CAPTURE_STATIONS
try {
    $env:BASTIONMARCH_CAPTURE_STATIONS = '1'
    powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Tools\Run-UnityTests.ps1 -Platform PlayMode -TestFilter 'StationSceneTests;EngineerStrideTests' -ExpectedCount 6
} finally {
    $env:BASTIONMARCH_CAPTURE_STATIONS = $previous
}
```

Для отдельной записи [стенда 600](Arsenal_RU.md) выполните
следующий блок. После `Arsenal frames` в журнале PlayMode указан каталог
16 кадров и ролика `Arsenal.mp4` длительностью 75 секунд.
Обычный прогон сохраняет только кадры.

```powershell
$previous = $env:BASTIONMARCH_CAPTURE_ARSENAL
try {
    $env:BASTIONMARCH_CAPTURE_ARSENAL = '1'
    powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Tools\Run-UnityTests.ps1 -Platform PlayMode -TestFilter 'ArsenalTests;TechnicalContactFactTests' -ExpectedCount 14
} finally {
    $env:BASTIONMARCH_CAPTURE_ARSENAL = $previous
}
```

Пять проверок [манёвра](Maneuver_RU.md) также входят в полный прогон.
`Maneuver frames` в журнале PlayMode указывает на каталог 12 снимков.
Для минутного ролика `Maneuver.mp4` используйте отдельное окно PowerShell
либо верните прежнее значение переменной после запуска.

```powershell
$previous = $env:BASTIONMARCH_CAPTURE_MANEUVER
try {
    $env:BASTIONMARCH_CAPTURE_MANEUVER = '1'
    powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Tools\Run-UnityTests.ps1 -Platform PlayMode -TestFilter 'ManeuverTests' -ExpectedCount 5
} finally {
    $env:BASTIONMARCH_CAPTURE_MANEUVER = $previous
}
```

Для отдельной записи артиллерийского упражнения включите переменную
только на время проверки. Путь к 12 кадрам и файлу `Artillery.mp4`
длительностью 60 секунд указан после `Artillery frames` в журнале PlayMode.
Без флага сохраняются только кадры. Пять проверок открывают сохранённую
сцену, проверяют приказы, оба режима, ремонт и видимость.

```powershell
$previous = $env:BASTIONMARCH_CAPTURE_ARTILLERY
try {
    $env:BASTIONMARCH_CAPTURE_ARTILLERY = '1'
    powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Tools\Run-UnityTests.ps1 -Platform PlayMode -TestFilter 'ArtilleryTests' -ExpectedCount 5
} finally {
    $env:BASTIONMARCH_CAPTURE_ARTILLERY = $previous
}
```

Для проверки видео из двух прежних сцен запустите в отдельном процессе PowerShell

```powershell
$previous = $env:BASTIONMARCH_CAPTURE_DUEL
try {
    $env:BASTIONMARCH_CAPTURE_DUEL = '1'
    powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Tools\Run-UnityTests.ps1 -Platform PlayMode -TestFilter 'DuelSceneTests;ParkingTests;ConvoyGearTests' -ExpectedCount 11
} finally {
    $env:BASTIONMARCH_CAPTURE_DUEL = $previous
}
```

Ищите пути по строкам `Duel frames` и `Parking frames` в журнале PlayMode.
Обычная проверка оставляет PNG в отдельных папках в `Library/BastionMarch`
тестового экземпляра. При записи появятся также `Duel.mp4` и `Parking.mp4`
по 32 секунды, 1920×1080 при 30 кадрах/с. Новые сцены открываются только
через редактор. Для полной регрессии отдельно выполните `-Platform All`.

Для [четырёх машин](Convoy_RU.md) вместе с проверками прежних стендов
выполните из корня проекта

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Tools\Run-UnityTests.ps1 -Platform EditMode -TestFilter 'Convoy;BastionRoofPlacementTests;GameRunningGearTests;FirstMarch;ShowcaseScenarioTests;ReferenceBattery;BastionMissionContourTests;BastionDesignValidatorTests;BastionFireValidatorTests;BastionHabitationPreviewTests;ShowcaseSceneToolsTests;HabitationPlanTests;ShowcaseHabitationTests' -ExpectedCount 219
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Tools\Run-UnityTests.ps1 -Platform PlayMode -TestFilter 'ConvoyTests;FirstMarchTests;BastionShowcaseTests;BastionLocalizationCatalogTests' -ExpectedCount 32
```

Исторические имена двух тестов со словом `Withdrawal` сохранены для
сверки инвентаря. После обратной связи автора тесты проверяют и отход,
и движение вперёд на ограниченной скорости. Отдельная проверка в походной
сцене проходит ремонт с места через две команды шага.

Для записи 64 секунд из камеры похода в 1920×1080 при 30 кадрах/с
запустите PlayMode с переменной процесса в той же консоли.

```powershell
$previous = $env:BASTIONMARCH_CAPTURE_CONVOY
try {
    $env:BASTIONMARCH_CAPTURE_CONVOY = '1'
    powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Tools\Run-UnityTests.ps1 -Platform PlayMode -TestFilter ConvoyTests -ExpectedCount 7
    if ($LASTEXITCODE) { throw 'Convoy recording failed' }
} finally {
    $env:BASTIONMARCH_CAPTURE_CONVOY = $previous
}
```

Строка `Convoy frames:` в PlayMode.log указывает каталог 14 PNG
в `Library/BastionMarch/Convoy/<UTC-id>` тестовой копии. При включённой
записи рядом появляется `Convoy.mp4`. Проверка движения фактуры пишет
в лог среднюю абсолютную ошибку канала после переноса машины и камеры.
Затем выполните оба полных набора с проверкой предыдущих результатов.

### Марш на машине № 24

Для [проверки допуска и движения](FirstMarch_RU.md) вместе с № 17 и
обеими таблицами локализации используйте из корня проекта

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Tools\Run-UnityTests.ps1 -Platform EditMode -TestFilter 'FirstMarch;ShowcaseScenarioTests;ReferenceBattery;BastionMissionContourTests;BastionDesignValidatorTests;BastionFireValidatorTests;BastionHabitationPreviewTests;ShowcaseSceneToolsTests;HabitationPlanTests;ShowcaseHabitationTests' -ExpectedCount 145
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Tools\Run-UnityTests.ps1 -Platform PlayMode -TestFilter 'FirstMarchTests;BastionShowcaseTests;BastionLocalizationCatalogTests' -ExpectedCount 25
```

В `PlayMode.log` ищите строку `First March frames:`. Десять PNG лежат в
`Library/BastionMarch/FirstMarch/<UTC-id>` тестовой копии. Для необязательного
видео из камеры Unity с ускоренной записью 30 кадров в секунду запустите
отдельную проверку в том же окружении, где доступен MediaEncoder.

```powershell
$previous = $env:BASTIONMARCH_CAPTURE_MARCH
try {
    $env:BASTIONMARCH_CAPTURE_MARCH = '1'
    powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Tools\Run-UnityTests.ps1 -Platform PlayMode -TestFilter FirstMarchTests -ExpectedCount 7
    if ($LASTEXITCODE) { throw 'March recording failed' }
} finally {
    $env:BASTIONMARCH_CAPTURE_MARCH = $previous
}
```

### Этап 12. Тактический выезд BM4

Для [основного сценария](OperationTactics_RU.md) начните с двух выборок.
Они проверяют и переходы из прежних версий. Новые полные имена тестов
сравнивайте с последним успешным прогоном после выполнения обеих групп.

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Tools\Run-UnityTests.ps1 -Platform EditMode -TestFilter 'OperationTacticsTests;OperationAlarmTests;OperationSectorTests;OperationReconTests;OperationArchitectureTests;OperationArsenalTests;OperationFrontTests;OperationLiftTests;OperationCrewTests;OperationRunTests;OperationLogisticsTests;OperationShieldTests;GameBindingTests;Shipyard'
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Tools\Run-UnityTests.ps1 -Platform PlayMode -TestFilter 'OperationTacticsViewTests;OperationReconPanelTests;OperationShieldArtTests;OperationLiftViewTests;OperationPersonnelTests;OperationSettingsTests;OperationFittingTests;OperationLiveryTests;OperationBatteryModelTests;OperationBatteryPageTests;Shipyard;BastionLocalizationCatalogTests;OperationLivingVisualTests;OperationRampTests'
```

В логе PlayMode строки с окончанием `frames:` перед путём указывают
каталоги съёмки. Используйте `TacticalSectors` для верфи и приказа,
`TacticalApproach` для остановки ускорения, `TacticalRecon` для дозора,
`LiftInspection` и `LiftBoarding` для кабины, `FireExercise` для тревоги,
`GuardPost` и `Garrison` для сравнения гарнизонов.
Выборки не заменяют полный запуск с `-Platform All`.

### Проверка отдельного Player

После проверки исходников можно собрать только [операцию](Operation_RU.md)
в Windows x64. Работайте по очереди с редактором тестовой копии. Этот
метод запускается только в пакетном режиме в каталоге тестового проекта
с маркером `.bastionmarch`. Он не изменяет список сцен и профиль сборки.

```powershell
$runner = (Resolve-Path '..\BastionMarch-TestRunner').Path
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Tools\Run-UnityTests.ps1 -SyncOnly
if ($LASTEXITCODE) { throw 'Sync failed' }
$version = ((Get-Content .\ProjectSettings\ProjectVersion.txt -TotalCount 1) -split '\s+')[1]
$editor = "$env:ProgramFiles\Unity\Hub\Editor\$version\Editor\Unity.exe"
$log = Join-Path $runner ".bastionmarch\Player-$(Get-Date -Format yyyyMMdd-HHmmss).log"
$arguments = '-batchmode -quit -projectPath "{0}" -executeMethod BastionMarch.Presentation.EditorTools.OperationBuild.Build -logFile "{1}"' -f $runner,$log
$process = Start-Process -FilePath $editor -ArgumentList $arguments -WindowStyle Hidden -Wait -PassThru
if ($process.ExitCode) { throw "See $log" }
Select-String -LiteralPath $log -Pattern 'Operation player:'
```

Дождитесь отметки об успешной сборке. В каталоге
`.bastionmarch\Players\<время UTC>` сохраняйте EXE вместе с директорией
данных, UnityPlayer.dll и остальными зависимостями. При запуске проверяйте
обе локали и клики по машине, цели, карте и командам. В тесте сохранения
PlayMode используется отдельный файл в Library. При запуске готового
Player кнопка сохранения пишет в настоящий слот, тестировать её на
чужой партии не следует.

### Демонстрация № 17

Для [машины № 17](BastionShowcase_RU.md) PlayMode сохраняет 23 PNG в
`Library/BastionMarch/Showcase/<UTC-id>` изолированного проекта.
Путь есть в `PlayMode.log` по строке `Showcase frames:`. Съёмка идёт
с камеры Unity, включая панели в упражнениях. В основной проект эти
изображения не переносятся. Кадры 14–23 показывают быт, перестройку,
тревогу, журнал, ремонт и остановку вентиляции. В пакетном режиме
тест проверяет запись и открытие плана в `Test-17.json` в каталоге
`Library/BastionMarch/Showcase`. В интерактивном тесте проверяется
сериализация в памяти без записи в пользовательский слот.

Для записи 44-секундного ролика без звуковой дорожки
можно включить переменную окружения на время выборочного прогона.
[Сценарий записи](../Assets/BastionMarch/Tests/PlayMode/ShowcaseRecording.cs)
создаёт рядом с PNG файл `Bastion-17.mp4` (1920×1080, 30 кадров/с).
В обычной регрессии кодирование не запускается.

```powershell
$previous = $env:BASTIONMARCH_CAPTURE_SHOWCASE
try {
    $env:BASTIONMARCH_CAPTURE_SHOWCASE = '1'
    powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Tools\Run-UnityTests.ps1 -Platform PlayMode -TestFilter BastionShowcaseTests -ExpectedCount 13
    if ($LASTEXITCODE) { throw 'Showcase recording failed' }
} finally {
    $env:BASTIONMARCH_CAPTURE_SHOWCASE = $previous
}
```

Для отдельного ролика **Bastion-17-Living.mp4** о быте замените имя
переменной `BASTIONMARCH_CAPTURE_SHOWCASE` во всех трёх строках примера
на `BASTIONMARCH_CAPTURE_HABITATION`. Запись длится 42 секунды,
разрешение и частота кадров те же. При включении обеих переменных
сохраняются оба ролика.

## Изолированный экземпляр

В рабочей конфигурации исходники находятся в `D:\Unity\BastionMarch\BastionMarch`.
Соседняя папка `BastionMarch-TestRunner` создаётся автоматически. Она принадлежит
одному исходному каталогу, указанному в `.bastionmarch\Source.txt`. Скрипт отказывается
использовать чужой каталог, копию с `.git` или занятый проект. Не открывайте копию
в редакторе во время работы автоматизации. Если осталась блокировка, сначала выясните,
какой процесс работает с проектом. Не удаляйте пользовательские файлы и блокировки.

При первом импорте с пустым `Library` в Unity 6000.4.0f1 наблюдались две
диагностики `CS0246` для `GUID` в Shader Graph. В этом случае проверьте
в журнале, что `API Updater` перечислил оба файла внутри `Library/PackageCache`
и затем прошла компиляция. Повторите запуск с тем же снимком. Если диагностика
сохраняется или относится к проекту, разберите её до приёмки. Обновлённый
кэш пакетов остаётся в тестовом экземпляре.

[Синхронизация](../Tools/UnityTestSnapshot.ps1) идёт только из исходного проекта
в копию. Сравниваются все файлы и каталоги на диске в `Assets`, `Packages` и
`ProjectSettings`, включая `.meta`, новые, изменённые и удалённые пути независимо
от индекса Git. Символические ссылки и junction внутри этих деревьев отклоняются.
Проверка SHA-256 выполняется до и после синхронизации, а также после каждого запуска.
Изменение входных данных во время работы делает результат недействительным.
Если исходники изменились, после завершения тестового редактора выполните `-SyncOnly`
и повторите проверки. При переименованиях и удалениях старые файлы в копии
перемещаются в архив прогона.
То же происходит с автоправками Unity. Обратного копирования нет.

Экземпляр сохраняет собственные `Library`, `Logs` и `UserSettings`. Исходный `Library`
не используется. При первом запуске импорт занимает больше времени. Указанная в
[ProjectVersion.txt](../ProjectSettings/ProjectVersion.txt) версия и ревизия должны
совпадать с установленным Unity Editor. Для нестандартного пути есть `-UnityExecutable`.
EditMode запускается с `-nographics`. PlayMode сохраняет графическое устройство.

```powershell
# Сверить и синхронизировать без запуска Unity
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Tools\Run-UnityTests.ps1 -SyncOnly
```

## Отчёты и сохранность регрессий

Каждый запуск получает отдельный каталог `..\BastionMarch-TestRunner\.bastionmarch\Runs\<дата-время-SHA>`.
Точный путь выводится в консоли. В `Run.json` указаны HEAD, состояние Git, хеш
манифеста `Snapshot.sha256`, режимы, аргументы, длительность и результат. Для
незакоммиченных изменений различайте снимки по хешу манифеста. В каждом режиме
сохраняются `.log`, `.diagnostics.txt`, `.xml` и при проверке XML — `.validation.txt`.
В `Before` и `After-<режим>` могут оставаться вытесненные файлы тестовой копии.
Если перед запуском существовал общий `TestResults.xml` в LocalLow, его копия сохраняется
в отчётах. Скрипт возвращает прежнее содержимое только при точном совпадении нового
общего XML с результатом текущего процесса.

Полный прогон требует код выхода 0, завершение тестов в логе, отсутствие ошибок
компиляции исходников и необработанных исключений, свежий непустой NUnit XML нужного режима и ожидаемые сборки.
[Проверка XML](../Tools/Compare-UnityTestResults.ps1) сверяет счётчики и каждый случай.
Пропуски, ошибки и неопределённые исходы блокируют успешный результат. Для полных
наборов проверяется сохранность каждого теста по сборке, полному имени с параметрами
и числу повторений. Рост суммы не компенсирует исчезновение прежних случаев.

Действующая пара эталонных XML определяется файлом `.bastionmarch\Baseline.txt`
с идентификатором успешного полного прогона. Обычная проверка оставляет эталон
без изменений. После добавления регрессий можно обновить его через `-PromoteBaseline`.
При этом обязательна сверка с действующим эталоном и успешное завершение обеих групп.
Предыдущие отчёты сохраняются.

```powershell
# На новой машине с проверенной парой EditMode.xml и PlayMode.xml
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Tools\Run-UnityTests.ps1 -BaselineDirectory 'D:\Archive\AcceptedUnityRun' -PromoteBaseline

# Обновление уже действующего эталона после проверки обеих групп
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Tools\Run-UnityTests.ps1 -PromoteBaseline
```

Если на новой машине нет прежних XML, `-InitializeBaseline` создаст первую пару
из двух полных успешных запусков без исторического сравнения. Используйте этот
вариант только после отдельной сверки состава тестов. Заменить им уже действующий
эталон нельзя. Для намеренного переноса тестов параметр `-RenameMap` принимает
CSV с колонками `OldAssembly,OldFullName,NewAssembly,NewFullName` для одного режима.
Для `All` укажите каталог с `EditMode.csv` и/или `PlayMode.csv`.
Сначала проверьте соответствие тестов и их утверждений. Сопоставление имён
не заменяет проверку кода.

## Самопроверки и приёмка

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Tools\Test-UnityTestSnapshot.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Tools\Test-CompareUnityTestResults.ps1
```

Самопроверки создают собственные временные данные. Для проверки сцены откройте
[TechnicalBattle.unity](../Assets/BastionMarch/Scenes/TechnicalBattle.unity)
в основном проекте и следуйте разделу 4.2 [плана P5](P5_UnityPresentationPlan_RU.md).
Автотесты не закрывают визуальную приёмку. Дальнейшие действия с Git определены
в [AGENTS.md](../AGENTS.md).
