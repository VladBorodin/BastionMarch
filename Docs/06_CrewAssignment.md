# TDD-06. Реестр экипажа и укомплектованность

## Владение

Bastion владеет реестром бригад. Расформированную бригаду нельзя добавить. Удаление бригады очищает её расположение и работу.

## Присутствие и работа

- OccupyingBrigadeIds — бригады, физически находящиеся в отсеке;
- WorkingBrigadeIds — бригады, занявшие рабочие места.

Работающая бригада всегда присутствует в том же отсеке.

## ModuleStaffingAssessment

Оценка разделяет:

- OccupyingBrigadeCount;
- WorkingBrigadeCount;
- TotalOccupyingPersonnel;
- TotalWorkingPersonnel;
- MinimumPersonnel;
- OptimalPersonnel;
- MaximumUsefulPersonnel;
- средний опыт, мораль и усталость работающих.

Средние показатели взвешиваются по численности работающих людей. `TotalWorkingPersonnel` учитывает способных работать людей назначенных бригад (`WorkCapablePersonnel`); `TotalOccupyingPersonnel` — весь живой присутствующий состав. Назначение не равно трудоспособности (см. [TDD-08](08_WorkEfficiency.md)).

## ModuleStaffingState

- NotRequired;
- Unstaffed;
- BelowMinimum;
- Functional;
- Optimal;
- AboveOptimal.

Состояние определяется работающим персоналом.

## Переполнение

Переполнение не является значением ModuleStaffingState.

IsOvercrowded считается по всем людям в отсеке. Поэтому модуль может иметь оптимальный расчёт и одновременно быть переполненным резервом.

## Несколько бригад

В одном отсеке могут работать несколько бригад. Они не делятся на отдельных людей. Вклад складывается через численность, пригодность, опыт, мораль и усталость.

## Ограничения

Эта оценка не исполняет маршруты, приказы или расход материалов. Их реализованные контракты находятся в [TDD-11](11_ModuleConnectivity.md), [TDD-17](17_InitialOrdersAndActivities.md) и [TDD-19](19_CombatResourcesAndDeployment.md); агрегированные ранения учитываются согласно [TDD-26](26_CrewCasualtiesAndDamageControl.md). Полноценный бой за отсек остаётся будущей задачей.
