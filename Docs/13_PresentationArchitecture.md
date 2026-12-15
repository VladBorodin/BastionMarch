# TDD-13. Базовая архитектура Presentation

## 1. Назначение

Presentation не должен использовать изменяемые объекты
Simulation непосредственно внутри View.

Основной поток:

Simulation
→ Presentation State
→ Presenter
→ View

## 2. BastionPresenter

BastionPresenter хранит ссылку на исходный Bastion.

При обновлении он:

1. создаёт BastionPresentationState;
2. сохраняет его как CurrentState;
3. передаёт снимок в BastionView;
4. публикует StatePresented.

Presenter не выполняет игровых расчётов.

## 3. BastionView

BastionView хранит только BastionPresentationState.

При получении нового снимка он:

- обновляет размеры сетки;
- сохраняет существующие ModuleView;
- передаёт им новые снимки;
- создаёт View для новых модулей;
- удаляет View отсутствующих модулей.

## 4. ModuleView

ModuleView хранит ModulePresentationState.

Он не имеет прямой ссылки на ModuleInstance.

Изменение Simulation не проявляется во View,
пока Presenter явно не создаст и не передаст новый снимок.

## 5. Выбор

ModuleSelectionController публикует
ModulePresentationState.

Если выбранный модуль существует в новом снимке,
выбор сохраняется и диагностический UI обновляется.

Если модуль удалён, выбор очищается.

## 6. Диагностический UI

ModuleDebugPanel получает неизменяемый снимок.

Панель не читает ModuleInstance и не изменяет Simulation.

## 7. Прототипная сцена

BastionPrototypeBootstrap создаёт тестовую модель.

Затем BastionPresenter выполняет её первичное отображение.

Bootstrap не передаёт Bastion напрямую во View.

## 8. Обновление

На текущем этапе обновление выполняется явным вызовом:

BastionPresenter.RefreshPresentation()

Автоматические события Simulation пока не добавляются.

Явное обновление упрощает детерминированное
разрешение будущих фаз хода.

## 9. Следующие подэтапы

- PassagePresentationState и PassageView;
- BrigadePresentationState и BrigadeView;
- RoutePresentationState и RouteView;
- TurnPlanView;
- CombatEffectPresenter.

## 10. Снимки переходов

PassagePresentationState содержит:

- PassageId;
- SourceModuleId;
- TargetModuleId;
- GridBoundarySegment;
- ModulePassageType;
- ModulePassageTraversalMode;
- ModulePassageState.

Снимок перехода неизменяем.

Изменение ModulePassage после захвата не изменяет
уже переданный объект Presentation.

BastionPresentationState теперь содержит одновременно:

- Modules;
- Passages.

Переходы упорядочиваются детерминированно
по координатам общей границы, затем по PassageId.

## 11. Снимки бригад

BrigadePresentationState содержит:

- BrigadeId;
- номер и тип бригады;
- текущую и максимальную численность;
- опыт и максимальный достигнутый опыт;
- мораль;
- усталость;
- прозвище;
- ветеранскую традицию;
- признак расформирования;
- текущий ModuleId;
- признаки присутствия и работы.

Собственное состояние Brigade и её оперативное
расположение захватываются в один неизменяемый
Presentation-снимок.

Изменение численности, морали, усталости или работы
после захвата не изменяет уже переданный снимок.

Бригады упорядочиваются детерминированно:

1. Number;
2. BrigadeId.

Отдельные будущие визуальные представители не являются
самостоятельными объектами Simulation.

## 12. BrigadeView

Для каждой развёрнутой бригады создаётся BrigadeView.

BrigadeView:

- получает BrigadePresentationState;
- получает ModulePresentationState текущего отсека;
- не хранит Brigade;
- не выполняет игровые расчёты;
- может быть повторно использован при переходе бригады
  в другой отсек;
- визуально различает Idle и Working.

Несколько бригад внутри одного модуля получают
детерминированные технические слоты.

Порядок слотов:

1. Brigade.Number;
2. BrigadeId.

Неразвёрнутые бригады остаются в PresentationState,
но не получают объект BrigadeView на боковом разрезе.

### RouteView

RouteView отображает успешный ModuleRoute как ломаную:

Module center
→ passage boundary
→ next module center
→ ...

RouteView не выполняет поиск пути и не изменяет Simulation.

Неуспешный маршрут не рисует линию.
BlockingAssessments сохраняются отдельно для будущего
отображения причин невозможности перемещения.

PrototypeRouteController используется только тестовой
Presentation-сценой для визуальной проверки маршрутизации.

## Журнал фаз текущего хода

Граница R22: этот журнал отображает локальные `PhaseResolutionResult` автономного прототипа, а не все события общей боевой фазы. `BattleSpatialPhaseResult` и `BattleTurnCoordinator.FireJournal` принадлежат Simulation; визуальные эффекты и фильтрованный журнал двух сторон ещё предстоит подключить (см. [TDD-27](27_CombatPresentationAndSimulationDepth.md)). View не исполняет боевые действия, а смена языка или повторное отображение не продвигают время.

После выполнения фазы панель хода показывает результат каждого приказа.
Для перехода указаны номер бригады, целевой отсек и координаты.
Если переход сорвался, журнал берёт причину из результата Simulation.
Например, если проход закрыли после подтверждения плана, запись объясняет,
почему бригада осталась на месте.

В журнал попадает работа, подтверждённая `ModuleWorkActivityTick`.
Запись содержит номер бригады, отсек и фактическое число работников.
У фазы без приказов и работы есть отдельная строка.

`PhaseJournalPresentationState` связывает `PhaseResolutionResult`
с подтверждённым планом и снимком отсеков для данной фазы.
Записи остаются доступны до конца хода. При смене языка подписи уже
выполненных фаз переводятся заново. При успешном начале следующего хода
панель открывает новый журнал.
