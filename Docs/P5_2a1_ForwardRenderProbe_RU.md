# P5.2a.1–2 — Forward и воспроизводимый гибридный стенд

База: `7b98a7b6bd2365293286462360875f10aa680726`. Эксперимент P5.2a.0 показал совместную видимость мешей и спрайтов в Renderer2D, но не выявил реакции URP Lit на DirectionalLight. При ручном сравнении 16.12.2026 с Universal Renderer (Forward) подтвердились видимость обоих образцов, спрайтов, перекрытие нижней части спрайта передней панелью, изменение освещения правого образца при повороте света и появление отбрасываемых теней при включении Soft Shadows. Левый образец Unlit не изменял освещение. Это наблюдения на технической сцене, не измерение производительности или тест всех материалов. Видимая зубчатость теней остаётся задачей настройки качества.

## Конфигурация

- `Assets/Settings/RendererForward.asset` — Universal Renderer Data, Rendering Path = Forward.
- `Assets/Settings/UniversalRP.asset` — существующий Renderer2D остаётся Default; RendererForward добавлен отдельной записью. Не менять глобальный default, QualitySettings, рабочую сцену или настройки сборки.
- `HybridRenderProbe.unity`: ProbeCamera использует RendererForward явно и Render Shadows включён; DirectionalLight имеет исходный поворот (35, -25, 0) и Soft Shadows. Спрайты остаются на проверенном Sprite-Unlit-Default; перенос остальных материалов на Forward не выполнялся.
- Генератор находит индекс по ссылке на ассет, проверяет фактически выбранный URP Asset, Forward path, уникальность ссылки и прежний default. Использует UniversalAdditionalCameraData.SetRenderer, не меняет настройки pipeline. Валидатор читает сериализованный индекс камеры, чтобы выявить ошибочный override даже при fallback URP. Существующие сцены и ассеты не исправляются и не перезаписываются автоматически.

## Приёмка

1. Сохранить вручную созданный RendererForward и его meta, UniversalRP и HybridRenderProbe.unity. Выполнить Hybrid Render Probe validation, повторить Create Hybrid Render Probe: no changes made.
2. Полный EditMode и PlayMode. Тесты проверяют сохранённую сцену, вновь создаваемую сцену через прежние тесты генерации и отказы при неверном renderer или отключённых тенях; не проверяют GPU-пиксели. Сохранить Forward как кандидат для будущей боевой сцены, не мигрировать BastionPrototype.
3. Проверить Game после повторного открытия HybridRenderProbe; вернуться в BastionPrototype и убедиться, что старый прототип работает на Renderer2D. Оценку производительности, освещения спрайтов, качества теней и материалов всей боевой сцены выполнить позднее. Далее P5.2a.3 — многоклеточные отсеки.
