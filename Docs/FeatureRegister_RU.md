# Реестр возможностей BastionMarch

Точка входа игрока — [операция «Рубеж»](Operation_RU.md) в [BastionOperation](../Assets/BastionMarch/Scenes/BastionOperation.unity).
Основной выезд на 5 км использует осмотренный чертёж. Сохранены также прежняя
машина на 5 км и учебное столкновение на 3,6 км. Их геометрия и записи
команд могут отличаться. Наличие механики на стенде ещё не означает, что
она доступна на каждом чертеже.

## Перед изменением

1. Найти в таблице принятый сценарий. Сверить дизайн, реализацию, действующие
   тесты и границы применения. Вписать новую строку, если её ещё нет.
2. Найти, кто принимает команду и где живёт состояние. Подключить экран
   к этому пути. Если отсутствует только вид или действие в интерфейсе,
   исправить представление. Не заводить в сцене отдельный расчёт результата.
3. При несовместимых правилах показать автору конкретный пример, влияние
   на существующие машины и старые записи. До согласования сохранить
   действующий контракт. После согласования исправить общий источник,
   проверить всех потребителей и объяснить замену здесь.
4. Проверить исходный стенд и «Рубеж», смену слоя и языка, показ во время
   движения и паузы, повторный вход, доступность данных наблюдателю.
   Обновить таблицу, тесты и инструкцию игрока вместе с изменением.

## Сцены и проверяемые действия

| Сцена | Что сохранить | Где проверять |
|---|---|---|
| BastionPrototype | Выделение бригад по одной и рамкой, контекст, маршруты, проход через шахту, лестницы и вид коридора | [Планирование](07_CrewPlanning.md), [тесты прототипа](../Assets/BastionMarch/Tests/PlayMode/BastionPrototypeSceneTests.cs) |
| TechnicalBattle | Выбор наблюдаемых целей, прогноз, изоляция UI от приказов миру, состояние после отключения вида | [Интеграция](../Assets/BastionMarch/Tests/PlayMode/TechnicalBattleIntegrationTests.cs), [границы представления](27_CombatPresentationAndSimulationDepth.md) |
| BastionShowcase | № 17, тревога, подача, обе батареи, маршруты, бытовой разрез и переключение шахты. Цифры здесь выбирают демонстрационную фазу | [Порядок осмотра](BastionShowcase_RU.md), [проверки](../Assets/BastionMarch/Tests/PlayMode/BastionShowcaseTests.cs) |
| BastionMarchDemo | № 24, допуск к движению, аварии и ремонт, посадка на стоянке, трап | [Первый марш](FirstMarch_RU.md), [выход](ConvoyHatch_RU.md) |
| BastionConvoy | Четыре ходовые, различный грунт, просвет, форсирование, походный осмотр без боевых фаз | [Колонна](Convoy_RU.md), [вахта](ConvoyWatch_RU.md), [ходовые](ConvoyMachines_RU.md) |
| BastionDuel | Совместное исполнение приказов, пауза и прерывание. Приближение внутри текущего кадра | [Дуэль](Duel_RU.md) |
| BastionArtillery и BastionManeuver | Разведка, заметность, прицеливание, полёт, огневые посты, последствия. V сопровождает дозор, вид шахты меняет кнопка | [Артиллерия](Artillery_RU.md), [проверка управления на восьми стендах](../Assets/BastionMarch/Tests/PlayMode/LegacyControlsTests.cs) |
| BastionOperation | Ангар, верфь, карта, поход, бой, личный состав, отчёт и восстановление операции из команд | [Операция](Operation_RU.md), [верфь](Shipyard_RU.md), [тест полного пути](../Assets/BastionMarch/Tests/PlayMode/OperationSceneTests.cs) |

HybridRenderProbe проверяет материалы. В нём нет игрового цикла управления.

## Источники состояния и границы переноса

| Возможность | Источник и представление | Что проверять при изменении |
|---|---|---|
| Приказ и время | [OperationRun](../Assets/BastionMarch/Scripts/Simulation/Combat/BattleSpace/OperationRun.cs), [OperationEngagement](../Assets/BastionMarch/Scripts/Simulation/Combat/BattleSpace/OperationEngagement.cs), [общий цикл](21_CombatTemporalModel.md) | Повторный токен не расходует фазу. Смена языка, настроек, слоя, увеличение и сухая проба не исполняют приказ. Поход расходует время просмотра. Сохранения BM1–BM3 проверяются в OperationRunTests и OperationLiftTests. |
| Конструкция и снабжение | [OperationShipyard](../Assets/BastionMarch/Scripts/Simulation/Combat/BattleSpace/OperationShipyard.cs), [логистика](ShipyardLogistics_RU.md), [окраска](OperationLivery_RU.md) | Проверки обязательных модулей, маршрутов, массы, снабжения и палуб действуют и после отмены. Проба не обязана менять чертёж. Сверять ShipyardDeskTests и OperationFittingTests. |
| [Верфь 2.0](Shipyard2_RU.md) | [Каркас и установка](../Assets/BastionMarch/Scripts/Simulation/Combat/BattleSpace/OperationFittings.cs), [границы и палубы](../Assets/BastionMarch/Scripts/Simulation/Combat/BattleSpace/OperationLayout.cs), [запас хода](../Assets/BastionMarch/Scripts/Simulation/Combat/BattleSpace/OperationDriveBudget.cs) | Единственная верфь открывается сразу. Поддержано чтение D1–D3, ручные ориентации сохраняются в D4. Снятие всего модуля через Ctrl с выбором, отмена при перетаскивании, отдельный резак. Проверки OperationArchitectureTests, ShipyardModernTests и ShieldYardTests. |
| [Размеры и этажи](Shipyard2_RU.md) | [Блоки чертежа](../Assets/BastionMarch/Scripts/Simulation/Combat/BattleSpace/OperationBlocks.cs), OperationLayout, OperationDraft | Кисть, перенос, Alt и Ctrl работают со всем блоком. D5 записывает новые связи, прежние чертежи сохраняют формат. Доступ, штат и повреждения проверяются на каждой палубе. OperationBlockTests, ShipyardBlockTests. |
| [Сборка и художественная отделка](OperationWorkshopArt_RU.md) | [Оборудование](../Assets/BastionMarch/Scripts/Presentation/Bastion/OperationStationArt.cs), [посты](../Assets/BastionMarch/Scripts/Presentation/Bastion/OperationWorkstations.cs), [ходовая](ConvoyGear_RU.md), [обшивка](OperationLivery_RU.md) | Верфь, поход и бой читают один чертёж. 1×1 и 2×1 используют разную графику. Ходовая получает позу из движения, свет из состояния отсека. OperationStationTests, OperationGearArtTests, OperationPlatingTests, OperationBatteryModelTests. |
| [Тактика BM4](OperationTactics_RU.md) | [Выезд и тяга](../Assets/BastionMarch/Scripts/Simulation/Combat/BattleSpace/OperationTactics.cs), [мораль](../Assets/BastionMarch/Scripts/Simulation/Combat/BattleSpace/OperationMorale.cs), [сектора](../Assets/BastionMarch/Scripts/Simulation/Combat/BattleSpace/OperationSectors.cs) | Удельная мощность, инерция, слепые зоны, коррекция огня, резерв на отход и три варианта гарнизона. Последовательность BM1–BM3 меняет правила только при новой перестройке. Проверки OperationTacticsTests, OperationSectorTests и OperationTacticsViewTests. |
| Дозор и сенсоры | [Гараж](../Assets/BastionMarch/Scripts/Simulation/Combat/BattleSpace/OperationPatrolFleet.cs), [наблюдение](OperationIntel_RU.md), [выбор на шкале](../Assets/BastionMarch/Scripts/Presentation/Bastion/OperationControls.cs) | Расход техники из отсека, возврат людей, ремонт и потери. Радиосигнал, район и наблюдение имеют разные права на показ. Выбор своего бастиона возвращает управление, сохраняя задание дозора. Проверки OperationReconTests, OperationReconPanelTests и OperationSettingsTests. |
| [Высадка BM5](OperationField_RU.md) | [Остановка и выход](../Assets/BastionMarch/Scripts/Simulation/Combat/BattleSpace/OperationLanding.cs), [ворота](../Assets/BastionMarch/Scripts/Presentation/Bastion/OperationGates.cs) | Задание сохраняется через смену хода, машина и люди выходят после открытия, подъём корпуса только после закрытия. Проверки OperationLandingTests и OperationReconPanelTests. |
| Встреча и прикрытие | [Манёвр](../Assets/BastionMarch/Scripts/Simulation/Combat/BattleSpace/RangePatrolMotion.cs), [огонь](../Assets/BastionMarch/Scripts/Simulation/Combat/BattleSpace/OperationFieldSupport.cs), [гарнизон](../Assets/BastionMarch/Scripts/Simulation/Combat/BattleSpace/OperationFieldPosts.cs) | Взаимная видимость, дым, остановка огня, собственные потери и конечные расчёты. Наблюдение не меняет задания. Проверки OperationPatrolMotionTests, OperationFieldSupportTests и OperationReconPanelTests. |
| Камера и опоры | [Проекция](../Assets/BastionMarch/Scripts/Presentation/Bastion/OperationGround.cs), [дорога](../Assets/BastionMarch/Art/Presentation/FirstMarchRoad.shader) | Тень, панорама, независимая от наведения интерполяция движения, рабочая линия щита и ореол. Проверки OperationGroundTests и OperationReconPanelTests. |
| Тревога и перевозка | [Резерв](../Assets/BastionMarch/Scripts/Simulation/Combat/BattleSpace/OperationDamageAlarm.cs), [подъёмник](OperationLift_RU.md), [пожары](OperationCrew_RU.md) | Общий приказ тревоги и личный приоритет, вода и пена, очереди, занятость кабины, проекция экипажа. Проверки OperationAlarmTests, OperationLiftViewTests и OperationSettingsTests. |
| Батареи и испытательный выезд | [Профили](../Assets/BastionMarch/Scripts/Simulation/Combat/BattleSpace/OpWeapons.cs), [посты](../Assets/BastionMarch/Scripts/Simulation/Combat/BattleSpace/OperationArmament.cs), [уступы](../Assets/BastionMarch/Scripts/Simulation/Combat/BattleSpace/OperationTerraces.cs), [испытание](../Assets/BastionMarch/Scripts/Simulation/Combat/BattleSpace/OperationTraining.cs) | Одна геометрия для модели и трассировки. Сохранить групповые и личные приказы, приоритет зарядки, отсутствие постов у транспорта. Учебная авария принадлежит пробному выезду. Сверять OperationArsenalTests, OperationBatteryPageTests и OperationBatteryModelTests. |
| Грузовой лифт | [OpLift и команды](../Assets/BastionMarch/Scripts/Simulation/Combat/BattleSpace/OperationLift.cs), [FreightHoist](../Assets/BastionMarch/Scripts/Presentation/Bastion/OperationModelLift.cs) | На каждой реальной шахте одна кабина. Переключатель меняет пол, двери, лестницы и прозрачность проходящих. Он не меняет груз, пассажиров и координаты. Старые BM1/BM2 с локальной подачей без OpLift не получают вымышленную шахту. [Проверки](../Assets/BastionMarch/Tests/PlayMode/OperationLiftViewTests.cs). |
| Грунт, ходовая и остановка | [Трасса](../Assets/BastionMarch/Scripts/Presentation/Bastion/OperationRoad.cs), [подвеска](../Assets/BastionMarch/Scripts/Simulation/Bastions/MarchSuspension.cs), [поход](OperationMarch_RU.md) | Колёса, гусеницы, опоры и парение следуют рельефу. Осмотр стоящей машины не тратит запас операции. Сверять OperationMarchTests. |
| Трап | [Общий механизм](../Assets/BastionMarch/Scripts/Presentation/Bastion/ConvoyHatch.cs), [исходная стоянка](ConvoyHatch_RU.md), [проверки четырёх ходовых](../Assets/BastionMarch/Tests/PlayMode/OperationRampTests.cs) | На стоянке проверять ось реальной шахты, контакт опор и блокировку до полного закрытия. На старых выездах BM1/BM2 нет грузовой кабины. |
| Быт, вахта и тревога | [Бытовая раскладка](OperationLiving_RU.md), [OperationWatch](../Assets/BastionMarch/Scripts/Presentation/Bastion/OperationWatch.cs) | При переключении слоёв сохраняются помещения, смена и обстановка. По тревоге люди покидают быт. Сверять OperationLivingTests и OperationLivingVisualTests. |
| Орудия, броня, щит и разведка | [Доступные сведения](OperationIntel_RU.md), [огонь](OperationFire_RU.md), [баллистика](OperationBallistics_RU.md), [перехват](OperationShield_RU.md) | Ствол направлен по касательной. След закреплён на поражённой поверхности. Оптика, радио и отметка попадания подчиняются раскрытию цели. Сверять OperationFrontTests, OperationSurfaceTests и OperationShieldArtTests. |
| Бригады | [OperationCrewOrders](../Assets/BastionMarch/Scripts/Simulation/Combat/BattleSpace/OperationCrewOrders.cs), [служебные данные](OperationCrew_RU.md) | Автоматическое распределение и приоритет командира, реальные раненые и погибшие, отображение пассажиров и эвакуация. Сверять OperationCrewTests и OperationPersonnelTests. |
| Управление | [GameInput](../Assets/BastionMarch/Scripts/Presentation/GameInput.cs), [профиль](../Assets/BastionMarch/Scripts/Presentation/Bastion/GamePreferences.cs), [настройки](Controls_RU.md) | Новая команда получает ключ RU/EN, область действия и тест конфликта. Проверять повторную загрузку и физический ввод в GameBindingTests, GameInputTests, LegacyControlsTests и OperationSettingsTests. |

## Решения, требующие согласования с автором

- **Тяга после повреждения.** [Старый допуск](../Assets/BastionMarch/Scripts/Simulation/Bastions/FirstMarchReadiness.cs)
  сопоставляет массу и суммарную мощность. [Боевая модель](../Assets/BastionMarch/Scripts/Simulation/Combat/BattleSpace/OperationConsequences.cs)
  допускает аварийный ход при уцелевшем обслуживаемом приводе. Требуется
  решить, когда перегрузка полностью исключает отход. BM4 снижает скорость с потерей тяги, старые записи сохраняют прежний расчёт.
- **Перекрытие дверей.** № 17 позволяет перекрыть подачу. В «Рубеже»
  закрытая переборка уже влияет на маршрут, дым и попадание. Для отдельного
  приказа игрока нужны правила доступа, времени и записи команды.
- **Бытовые повреждения.** [HabitationPlan](../Assets/BastionMarch/Scripts/Simulation/Bastions/HabitationPlan.cs)
  на стенде хранит отдельный урон и дешёвый ремонт. В «Рубеже» состояние
  помещения пока связано с передним отсеком. Отдельный ремонт потребует
  решения, как распределяются рабочее время и материалы.
- **Групповые маршруты.** Прототип поддерживает прямой приказ движения
  группе. В операции действуют назначение аварийной задачи и автоматический
  поиск пути. Нужен приоритет при конфликте ручного маршрута, тревоги и
  приказа о спасении. Нельзя перемещать персонажа отдельно от его бригады.

Именно эти различия следует проверять при планировании следующей задачи.
Унификация управления их не разрешает.
