# TDD-09. Операционное состояние модулей

Актуализация: 28.12.2026, [Audit 03](DocumentationAudit_RU.md#audit-03--энергетика-и-операционное-состояние),
master `fbd540c`.

## Назначение

`ModuleOperationalEfficiencyCalculator` — read-only оценка активной работы
конкретного модуля: техническое состояние, контроль, EffectivePowerMode
(либо прогнозируемый предоставленный режим), ModuleWorkEfficiencyAssessment
(квалифицированный состав и переполнение — [TDD-08](08_WorkEfficiency.md)).
Запрос питания сам по себе не разрешает работу.

## Причины и блокировки

`ModuleOperationalIssue` — флаги, несколько причин возможны одновременно.
None означает отсутствие обнаруженной причины. Названия локализуются в UI.

| Флаг | Блокирует активную работу |
|---|---|
| Damaged | Нет, снижает эффективность |
| CriticalDamage | Нет для общей оценки; подсистемы могут блокировать |
| Destroyed | Да |
| NotFriendlyControlled | Да |
| InactivePowerMode | Да, требуется Active |
| InsufficientQualifiedPersonnel | Да, WorkEfficiency.CanOperate = false |
| Overcrowded | Нет сам по себе, снижает эффективность |

## Эффективность

| TechnicalState | Прототипный множитель |
|---|---:|
| Operational | 1.00 |
| Damaged | 0.75 |
| Critical | 0.40 |
| Destroyed | 0.00 |

При отсутствии блокировки:
`OverallEfficiencyRatio = min(1.25, WorkEfficiency.OverallEfficiencyRatio * TechnicalEfficiencyMultiplier)`.
Иначе итог 0 и CanPerformActiveWork = false.
`ModuleOperationalAssessment` содержит ID, состояния, флаги, оценку работы,
множитель, итог и CanPerformActiveWork. OverallEfficiencyPercent — производная
округлённая величина для UI.

## Границы

- Генерация имеет собственный допуск; множитель 0.75/0.40 не уменьшает
  MaximumPowerOutput автоматически ([TDD-04](04_PowerSystem.md)).
- Штатное оружейное действие отдельно отклоняет Critical, проверяет
  ресурсы, экипаж и готовность ([TDD-18](18_WeaponSystem.md), [TDD-19](19_CombatResourcesAndDeployment.md),
  [TDD-20](20_BattleSpaceAndTargeting.md)).
- Нулевой расход допускает Active без затрат, но не отменяет ручной
  Offline и потерю контроля. Присутствие не равно работе; пустая клетка
  и площадка шахты не являются рабочим местом соседнего модуля.
- Пожар, дым, температура, неисправности конкретного оборудования,
  топливо, запчасти, аварийные работы и модернизации — отдельные контракты.

Регрессии: ModuleOperationalEfficiencyTests. Работу бригад сверяем в Audit 04.
