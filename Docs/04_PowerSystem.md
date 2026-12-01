# TDD-04. Энергетическая система

## Производство

`PowerGenerationFeatureDefinition`:

- `MaximumPowerOutput`;
- `FuelConsumptionPerTurn`.

## Непрерывное потребление

`ModuleDefinition` содержит:

- `IdlePowerConsumption`;
- `ActivePowerConsumption`.

`ActivePowerConsumption` является полной активной нагрузкой, а не добавкой к `IdlePowerConsumption`.

## Проектный баланс

`BastionPowerBalance` описывает номинальную конструкцию и содержит производство, ожидание, активный спрос, резервы и признаки устойчивости нагрузки.

## Режимы

Модуль различает:

- `RequestedPowerMode` — запрос игрока;
- `EffectivePowerMode` — фактически предоставленный режим.

Режимы: `Offline`, `Standby`, `Active`.
Распределитель может только понизить режим относительно запроса.

## Приоритеты

Порядок: `Critical`, `High`, `Normal`, `Low`.
При нехватке Active система пытается сохранить Standby, затем Offline.
Модули с нулевым расходом могут получить Active без затрат, но подчиняются ручному режиму.

## Операционный баланс

Уничтоженный или не контролируемый генератор не должен обеспечивать фактическую сеть. Распределение выполняется до операционной оценки модулей.

## Энергия действий: проектируемое расширение Stage 16.5

**Различать четыре величины:**

1. Непрерывная мощность генератора и модулей — уже реализовано.
2. **Накопленная энергия** в конкретном аккумуляторе/конденсаторе — реализована на уровне `EnergyAccumulatorState`, но не подключена к энергосети.
3. **Скорость зарядки/подачи** и максимальная импульсная отдача — лимиты доменного накопителя реализованы, выдача из реальной энергосети ещё не реализована.
4. **Энергия одного действия или выстрела** (`EnergyPerShot` в weapon definition) — описана, но не списывается.

Аккумулятор и конденсаторный блок различаются значениями ёмкости, скорости пополнения и пикового расхода, а не обязательной иерархией наследования. Большой лазер может израсходовать большую долю заряда за один импульс; малая ПВО — выдавать многократные импульсы и в первую очередь ограничиваться нагревом.

**Не складывать импульс выстрела с постоянной нагрузкой без модели накопления**. Ввести согласованное соглашение о единицах `EnergyUnits` и передаче «за Action Phase». Нельзя смешивать существующие показатели «за ход» и будущие «за фазу» без явного преобразования.

Для комбинированного вооружения (например, плазмы) одновременно возможны расход накопленной энергии и рабочего вещества. Общий ресурс при конкурирующих приказах распределяется до commit и не списывается дважды.

Температура/отвод тепла — отдельный будущий механизм. `CooldownPhases` в текущем оружейном состоянии — технологическая задержка, не температура и не ёмкость батареи.

Полная спецификация: `19_CombatResourcesAndDeployment.md`.


## Stage 16.5.3: доменные накопители

`EnergyAccumulatorFeatureDefinition` описывает отдельный блок по ключу, ёмкости, максимальному заряду за Action Phase и максимальной отдаче за одно действие. Несколько накопителей одного модуля имеют независимые `EnergyAccumulatorState`; аккумуляторы и конденсаторы различаются параметрами, а не наследованием.

`TryChargeForPhase(turnNumber, actionPhase, energyUnits)` ограничивает **суммарный** заряд в одной фазе и запрещает возврат к более ранним фазам. `TryDischarge(energyUnits)` проверяет сохранённый заряд и лимит одного действия. Операции не подключены к `TurnPhaseResolver`, `PowerGenerationFeatureDefinition` или `WeaponMountState`: источник разрешённого заряда, выделение мощности, линии передачи и последствия выстрела будут введены в следующих этапах.

## Прямое питание оружия и зарядка накопителей: граница будущего этапа

Энергетическим орудиям потребуются **разные режимы питания**, которые нельзя моделировать механическим каналом боеприпасов:

- Тяжёлый лазер сначала накапливает энергию в конденсаторе; частота готовности к следующему импульсу определяется величиной требуемой энергии и реальным темпом зарядки. При обрыве линии внешний источник не заряжает накопитель, но уже накопленная энергия сохраняется, пока накопитель исправен.
- Малая турель может стрелять непосредственно за счёт доступной электрической сети без локального накопителя. При пропадании питания она теряет возможность огня, даже если оружейный механизм технически исправен. Пулемёт с запасом патронов способен продолжать огонь без этой зависимости, если его механика позволяет.
- `EnergyPerShot` сейчас описывает величину импульсного расхода, но **не** тип источника. Прямое питание, связь через конденсатор, ограничения выдачи и доступность кабелей требуют отдельного будущего описания и проверок.
- РСЗО могут допускать аварийные механические/гидравлические режимы пуска, тогда как управляемые ракеты могут требовать питание, систему наведения и целеуказание. Это **условия допустимости запуска**, а не определение длительности зарядки. Профили зависимостей обсудить при введении оружейного fire-assessment и конкретных образцов вооружения.

Линии подачи боеприпасов (`AmmoFeedLineDefinition`) не служат электрическими кабелями. На этапе 16.5.5b.3 новые проверки мощности и электрического распределения не реализуются.

## Stage 16.5.6a: weapon energy source policy

`WeaponEnergySupplyMode` distinguishes **None**, **DirectGrid**, and
**LocalAccumulator** for the *pulse energy consumed per shot*. This source
choice is separate from the existing numeric `EnergyPerShot` and from continuous
module load (`IdlePowerConsumption`, `ActivePowerConsumption`).

- **DirectGrid** (small beam turret): the energy-source check requires the
  module's effective power mode to be `Active` **and** a separately granted
  pulse-energy budget for that phase. `Active` alone is not proof that spare
  pulse power exists. A power loss blocks direct-grid shots.
- **LocalAccumulator** (heavy laser): the weapon binds an accumulator by key in
  the same installed module. Stored charge is still available when grid power
  is lost; charging it again requires future, explicit power allocation. Pulse
  readiness checks both charge and `MaxDischargeUnitsPerAction`.
- **None** (kinetic weapons): no pulse energy is required by the shot itself.
  This does **not** exempt powered aiming, fire control, feeding, targeting,
  or module-operational checks in future fire-assessment.

`WeaponEnergyReadinessAssessor` is **read-only**. Its direct-grid grant is an
*external input*, not produced or consumed here. No central simultaneous
allocation, electrical paths, automatic capacitor charging, fire Orders or
atomic energy spending were implemented by this stage.

For backward compatibility, a preexisting weapon definition with
`EnergyPerShot > 0` and no mode still defaults to `LocalAccumulator` with an
unbound key. The older `WeaponResourceReadinessAssessor` accepting an explicit
accumulator is unchanged; the new module-aware assessor reports
`AccumulatorKeyNotConfigured` until the catalog binds the source.

Later stages should explicitly allocate grid pulse energy once per Action
Phase, reserve it across simultaneous shots, and connect charge production to
`EnergyAccumulatorState.TryChargeForPhase`. Do not convert continuous generator
units to pulse energy units without a defined conversion contract.

## Stage 16.5.6b: общий конденсаторный отсек

Модель намеренно простая:

- Встроенный в оружейный модуль накопитель `LocalAccumulator` представляет собой конденсатор оружия, условно его **казённик**. Отдельная линия подключения для него не нужна.
- Выделенный отсек с `EnergyAccumulatorFeatureDefinition` выступает общим конденсаторным банком (`SharedAccumulator`) для **явно подключённых** энергоорудий. Не все орудия бастиона автоматически подключаются ко всем банкам.
- `WeaponCapacitorLink` хранит пару «модуль-источник/накопитель → модуль-получатель/оружие» и простой флаг `IsConnected`, без геометрии кабелей и симуляции сопротивления.
- `WeaponCapacitorPulseAllocation` собирает несколько заявок на импульсы и использует существующий `CombatResourceBatch` для проверки **суммарной** потребности и атомарного списания. Если общего заряда не хватает, весь пакет отклоняется без частичного расхода.
- Отсутствие поступления электроэнергии **запрещает новую зарядку**, но само по себе **не удаляет ранее накопленную энергию** и не запрещает её импульсную отдачу при исправном накопителе и соединении.
- `DirectGrid` остаётся отдельной моделью для лёгких турелей; механизированная подача боеприпасов не является электрокабелем.
- **Пока нет:** зарядки конденсаторов из реальной мощности генераторов, временных броней на импульсы, приказа на выстрел, его последствий и физической топологии проводки. `TryCommit` в этом подэтапе расходует только энергию, а не создаёт атаку.

## Stage 16.5.6c: зарядка энергетических накопителей

- Генерация и непрерывное потребление выражаются
  в абсолютных единицах мощности.
- Ёмкость и накопленный заряд выражаются
  в абсолютных единицах энергии.
- Проценты являются производными показателями
  для пользовательского интерфейса.
- Мощность нескольких генераторов суммируется.
- Остаток мощности после непрерывного потребления
  преобразуется в доступную энергию за Action Phase.
- Коэффициент преобразования прототипа равен 1.
  Физические единицы и длительность фазы будут
  определены отдельно.
- EnergyAccumulatorChargeAllocator распределяет
  доступную энергию между накопителями с учётом
  свободной ёмкости и лимитов зарядки.
- Bastion.ResolveAccumulatorCharging выполняет
  зарядку не более одного раза за Action Phase.
- BastionTurnSession автоматически выполняет зарядку
  после успешного разрешения Action Phase.
- Накопители не передают запасённую энергию
  друг другу.
- Каждый встроенный конденсатор обладает собственным
  запасом энергии.
- Отключение генерации не уничтожает ранее
  накопленный заряд.
- Уничтоженные, захваченные и отключённые модули
  не получают новый заряд.

Пока отсутствует физическая топология электросети,
моделирование повреждения кабелей, общий фазовый
бюджет зарядки и оружия с прямым питанием.