# TDD-12. Технический прототип Presentation

## 1. Назначение

Первый технический прототип подтверждает,
что чистая Simulation-модель может быть отображена
в Unity без переноса игровых правил в Presentation.

## 2. Сцена

Используется сцена:

Assets/BastionMarch/Scenes/BastionPrototype.unity

Сцена содержит:

- ортографическую камеру;
- BastionPrototypeBootstrap;
- BastionView;
- визуальную сетку;
- контейнеры модулей, переходов, бригад и маршрута;
- контроллер выбора;
- диагностический Canvas;
- контроллер камеры.

## 3. Координаты

BastionGridLayout преобразует:

- GridPosition.X в мировую координату X;
- GridPosition.Deck в мировую координату Y;
- GridSize в визуальный размер отсека.

Текущие прототипные размеры:

- клетка по горизонтали: 3 Unity units;
- высота этажа: 2 Unity units.

Это параметры Presentation, а не Simulation.

## 4. Сетка

BastionGridView получает:

- Bastion.Width;
- Bastion.DeckCount.

Сетка создаётся во время выполнения и не сохраняет
технические LineRenderer в сцене.

## 5. Модули

Для каждого ModuleInstance создаётся ModuleView.

Положение и размер берутся из:

- ModuleInstance.Position;
- ModuleDefinition.Size.

Цвет временно отображает TechnicalState:

- Operational;
- Damaged;
- Critical;
- Destroyed.

Эта цветовая схема является прототипной.

## 6. Выбор

ModuleView сообщает о клике через Presentation-событие.

ModuleSelectionController хранит текущий выбор,
подсвечивает выбранный View и не изменяет Simulation.

## 7. Диагностическая панель

Разработческая панель показывает:

- Id экземпляра;
- Id определения;
- ключ локализации;
- тип и категорию;
- позицию и размер;
- прочность;
- техническое состояние;
- контроль;
- запрошенное и фактическое питание;
- приоритет;
- присутствующие и работающие бригады.

Панель не является финальным локализованным UI.

## 8. Камера

Поддерживаются:

- перемещение WASD и стрелками;
- перемещение средней кнопкой мыши;
- масштабирование колесом под курсором;
- возврат ко всему бастиону клавишей F;
- ограничение камеры границами конструкции.

Камера не влияет на Simulation.

## 9. PlayMode-проверка

PlayMode-тесты подтверждают:

- успешную загрузку сцены;
- создание Bastion;
- привязку BastionView;
- совпадение количества ModuleView и модулей;
- совпадение размеров сетки;
- работу программного выбора модуля.

## 10. Ограничения

Актуальная граница R22: техническая сцена уже отображает переходы, маршруты и размещённые бригады, поддерживает выбор, локальное планирование и исполнение хода, локализованные подписи RU/EN и журнал фаз (см. [TDD-13](13_PresentationArchitecture.md)). Это подтверждают PlayMode-сценарии `PrototypeSceneCreatesPassageViews`, `PrototypeRouteControllerShowsReachableRoute`, `PrototypeSceneCreatesDeployedBrigadeViews`, `PrototypeUiExecutesTurnAndStartsNextTurn` и `PhaseJournalShowsBlockedMoveAndModuleWorkInBothLocales`.

Это не готовый боевой интерфейс: полноценные анимации, визуализация двух разрезов, боевые эффекты, донесения и фильтрация наблюдаемых событий относятся к P4/P5 и M2. Не считать технические представления финальными ассетами. Прямой вызов Refresh и обновление представления через контроллеры не являются универсальной системой событий Simulation.

## 11. Исторический рубеж P2

P2 предусматривал следующую архитектуру, основные элементы которой уже присутствуют:

- BastionPresenter;
- снимки отображаемого состояния;
- application/controller слой;
- обновление изменившихся View;
- PassageView;
- BrigadeView;
- RouteView;
- TurnPlanView;
- CombatEffectPresenter как точку расширения.

## 12. Снимки состояния

Presentation больше не должен постепенно усиливать
прямую зависимость View от изменяемых объектов Simulation.

Добавлены:

- BastionPresentationState;
- ModulePresentationState;
- BastionPresentationStateFactory.

Снимок является неизменяемым.

Изменение ModuleInstance после создания снимка
не изменяет уже созданный ModulePresentationState.

Модули в снимке упорядочены детерминированно:

1. Deck;
2. X;
3. ModuleId.

На следующем подэтапе BastionPresenter начнёт
передавать такие снимки в BastionView и ModuleView.