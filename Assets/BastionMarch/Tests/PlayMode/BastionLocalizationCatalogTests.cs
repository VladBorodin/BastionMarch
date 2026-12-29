using System;
using System.Collections;
using System.Collections.Generic;
using BastionMarch.Presentation.Battle;
using BastionMarch.Presentation.Localization;
using BastionMarch.Presentation.Bastions;
using BastionMarch.Simulation.Bastions;
using BastionMarch.Simulation.Combat;
using BastionMarch.Simulation.Crew;
using BastionMarch.Simulation.Modules;
using BastionMarch.Simulation.Modules.Catalog;
using BastionMarch.Simulation.Power;
using BastionMarch.Simulation.Turns.Planning;
using BastionMarch.Simulation.Turns.Resolution;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace BastionMarch.Presentation.PlayModeTests
{
    [TestFixture]
    public sealed class BastionLocalizationCatalogTests
    {
        [UnityTest]
        public IEnumerator WeaponFireFailureReasonsAreLocalizedInBothLanguages()
        {
            yield return PresentationTestWait.Localization();
            string original = PresentationTestWait.CaptureLanguage();
            try
            {
                var russian = new Dictionary<TechnicalBattleFireFailureReason, string>();
                foreach (string code in new[] { "ru", "en" })
                {
                    Assert.That(BastionTexts.TrySetLanguage(code), Is.True);
                    Assert.That(BastionTexts.FireFailure(TechnicalBattleFireFailureReason.None), Is.Empty);
                    var seen = new HashSet<string>();
                    foreach (TechnicalBattleFireFailureReason reason in Enum.GetValues(typeof(TechnicalBattleFireFailureReason)))
                    {
                        if (reason == TechnicalBattleFireFailureReason.None)
                            continue;
                        var text = BastionTexts.FireFailure(reason);
                        Assert.That(text, Is.Not.Null.And.Not.Empty, reason.ToString());
                        Assert.That(text, Does.Not.StartWith("battle.").And.Not.Contain("No translation found"));
                        Assert.That(text, Is.Not.EqualTo(reason.ToString()));
                        Assert.That(seen.Add(text), Is.True, $"Indistinguishable fire failure: {code} {reason}");
                        if (code == "ru")
                            russian.Add(reason, text);
                        else
                            Assert.That(text, Is.Not.EqualTo(russian[reason]), reason.ToString());
                    }
                    Assert.That(BastionTexts.FireFailure(TechnicalBattleFireFailureReason.MagazineNotLoaded),
                        Is.EqualTo(code == "ru" ? "Нет заряженного боеприпаса" : "No loaded ammunition"));
                    Assert.That(BastionTexts.FireFailure(TechnicalBattleFireFailureReason.SharedGridShortage),
                        Is.EqualTo(code == "ru" ? "Энергии сети не хватило на все выстрелы" : "Grid energy insufficient for all shots"));
                }
            }
            finally
            {
                PresentationTestWait.RestoreLanguage(original);
            }
        }

        [UnityTest]
        public IEnumerator TablesTranslateAllDisplayedEnumValues()
        {
            yield return PresentationTestWait.Localization();

            string original = PresentationTestWait.CaptureLanguage();
            try
            {
                foreach (string code in new[] { "ru", "en", "en", "ru" })
                {
                    Assert.That(BastionTexts.TrySetLanguage(code), Is.True);
                    CheckEnum<BrigadeType>();
                    CheckEnum<BrigadeVisualActivity>();
                    CheckEnum<ModuleType>();
                    CheckEnum<ModuleCategory>();
                    CheckEnum<ModuleTechnicalState>();
                    CheckEnum<ModuleControlState>();
                    CheckEnum<ModulePowerMode>();
                    CheckEnum<PowerPriority>();
                    CheckEnum<MovePlanningFailureReason>();
                    CheckEnum<ModulePassageTraversalFailureReason>();
                    CheckEnum<BrigadeMoveFailureReason>();
                    CheckEnum<OrderPhaseAssessmentFailureReason>();
                    CheckEnum<WeaponMountStage>();
                    CheckEnum<WeaponMountPreparationFailureReason>();
                    CheckEnum<WeaponMountReloadFailureReason>();
                    CheckEnum<TechnicalBattlePlanningFailure>();
                    CheckEnum<TechnicalBattleForecastKind>();
                    CheckEnum<TechnicalBattleDeliveryStatus>();
                    Assert.That(BastionTexts.Ui(UiTextKeys.BattleForecast),
                        Is.EqualTo(code == "ru" ? "Прогноз без гарантии попадания" : "Forecast only"));
                    Assert.That(BastionTexts.Ui(UiTextKeys.BattleObservedStep),
                        Is.EqualTo(code == "ru" ? "Факт Х/Ф" : "Observed T/P"));
                    Assert.That(BastionTexts.Ui(UiTextKeys.BattleAimRecall),
                        Is.EqualTo(code == "ru" ? "Вернуть прицел" : "Recall aim"));
                    Assert.That(BastionTexts.Ui(UiTextKeys.BattleWorkApplied),
                        Is.EqualTo(code == "ru" ? "Шаг выполнен" : "Step completed"));
                    Assert.That(BastionTexts.Ui(UiTextKeys.BattleOrdersCompleted),
                        Is.EqualTo(code == "ru" ? "Выполнено" : "Completed"));
                    Assert.That(BastionTexts.EnumLabel(TechnicalBattlePlanningFailure.DuplicateBrigade),
                        Is.EqualTo(code == "ru" ? "Расчёт уже занят в этой фазе" : "Crew already busy this phase"));
                }
            }
            finally
            {
                PresentationTestWait.RestoreLanguage(original);
            }
        }

        [UnityTest]
        public IEnumerator GameCatalogModulesResolveTheirOwnNamesInBothLanguages()
        {
            yield return PresentationTestWait.Localization();
            var catalog = GameModuleDefinitions.CreateCatalog();
            var names = new Dictionary<string, (string Ru, string En)>
            {
                [ModuleDefinitionIds.StandardGeneratorRoom] = ("Генераторный отсек", "Generator room"),
                [ModuleDefinitionIds.StandardRepairBay] = ("Ремонтный отсек", "Repair bay"),
                [ModuleDefinitionIds.StandardAmmoStorage] = ("Склад боеприпасов", "Ammunition storage"),
                [ModuleDefinitionIds.StandardCrewQuarters] = ("Жилой отсек", "Crew quarters"),
                [ModuleDefinitionIds.StandardVentilation] = ("Вентиляционный отсек", "Ventilation room"),
                [ModuleDefinitionIds.TwoDeckCargoShaft] = ("Грузовая шахта", "Cargo shaft"),
                [ModuleDefinitionIds.TrackedMachineRoom] = ("Двигатель гусеничной ходовой", "Tracked drive motor"),
                [ModuleDefinitionIds.ProjectileWeaponPlatform] = ("Снарядное орудие", "Projectile gun"),
                [ModuleDefinitionIds.BeamWeaponPlatform] = ("Лучевая установка", "Beam emitter"),
                [ModuleDefinitionIds.CrewedTurretStation] = ("Подбашенный пост", "Turret crew station"),
                [ModuleDefinitionIds.WheeledMachineRoom] = ("Двигатель колёсной ходовой", "Wheeled drive motor"),
                [ModuleDefinitionIds.WalkingMachineRoom] = ("Двигатель шагающей ходовой", "Walking drive motor"),
                [ModuleDefinitionIds.GravityMachineRoom] = ("Гравидвигатель", "Gravity drive")
            };
            string original = PresentationTestWait.CaptureLanguage();
            try
            {
                foreach (string code in new[] { "ru", "en" })
                {
                    Assert.That(BastionTexts.TrySetLanguage(code), Is.True);
                    foreach (var pair in names)
                    {
                        var module = catalog.GetRequired(pair.Key);
                        var text = BastionTexts.ModuleName(module.NameLocalizationKey);
                        Assert.That(text, Is.EqualTo(code == "ru" ? pair.Value.Ru : pair.Value.En), module.Id);
                    }
                }
            }
            finally
            {
                PresentationTestWait.RestoreLanguage(original);
            }
        }

        [UnityTest]
        public IEnumerator BothLocalesTranslateModuleNamesAndFullUiSentences()
        {
            yield return PresentationTestWait.Localization();

            string original = PresentationTestWait.CaptureLanguage();
            try
            {
                Assert.That(BastionTexts.TrySetLanguage("ru"), Is.True);
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleAimWorld), Is.EqualTo("Мир"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleAimContact), Is.EqualTo("Контакт"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleAimClear), Is.EqualTo("Сброс"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleAimArea), Is.EqualTo("Область"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleReadinessBlocked), Is.EqualTo("Блокировки в снимке"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleReadinessClear), Is.EqualTo("Локальных блокировок нет"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleReadinessPending), Is.EqualTo("Проверка исполнения впереди"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleReadinessGridBudget), Is.EqualTo("Нужен бюджет энергии"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleReadinessReaim), Is.EqualTo("Нужно наведение на цель"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleReadinessCycleComplete), Is.EqualTo("Цикл завершён"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleSpatialAimUnavailable), Is.EqualTo("Нет данных о цели"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleSpatialLaunchUnavailable), Is.EqualTo("Нет данных о точке запуска"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleSpatialWithin), Is.EqualTo("в пределах"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleSpatialOutside), Is.EqualTo("вне пределов"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleSpatialUnknown), Is.EqualTo("неизвестно"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleSpatialRange), Is.EqualTo("Номинальная дальность"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleSpatialSector), Is.EqualTo("Сектор"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleSpatialModuleCenter), Is.EqualTo("от центра модуля"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleAimAreaDraft), Is.EqualTo("Черновик области"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleAimDragArea), Is.EqualTo("Выделить область ЛКМ справа"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleShowWeapons), Is.EqualTo("Орудия"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleWeaponEmptyMagazine), Is.EqualTo("Нет заряженного боеприпаса"));
                Assert.That(BastionTexts.ModuleName("module.technical.weapon_platform.name"), Is.EqualTo("Техническая оружейная платформа"));
                Assert.That(BastionTexts.ModuleName(ModuleLocalizationKeys.TrackedDriveMotorName), Is.EqualTo("Двигатель гусеничной ходовой"));
                Assert.That(BastionTexts.EnumLabel(ModuleType.CargoShaft), Is.EqualTo("Грузовая шахта"));
                Assert.That(BastionTexts.ModuleName(ModuleLocalizationKeys.CargoShaftName), Is.EqualTo("Грузовая шахта"));
                Assert.That(BastionTexts.ModuleName(
                    ModuleLocalizationKeys.StandardRepairBayName),
                    Is.EqualTo("Ремонтный отсек"));
                Assert.That(BastionTexts.Ui(UiTextKeys.TurnHeader, 3),
                    Is.EqualTo("BastionMarch | Ход 3"));
                Assert.That(BastionTexts.Ui(UiTextKeys.TargetModule,
                    "Ремонтный отсек", 2, 1),
                    Is.EqualTo("Цель: Ремонтный отсек (X: 2, палуба: 1)"));

                Assert.That(BastionTexts.Ui(UiTextKeys.SelectExampleMove),
                    Is.EqualTo("Выбрать пример перемещения"));
                Assert.That(BastionTexts.Ui(UiTextKeys.FitCamera), Is.EqualTo("Весь бастион (F)"));
                Assert.That(BastionTexts.Ui(UiTextKeys.LadderRoutePreview, 3), Is.EqualTo("Маршрут по лестнице: фаз — 3"));
                Assert.That(BastionTexts.Ui(UiTextKeys.CancelLadderRoutes), Is.EqualTo("Отменить выбранные маршруты"));
                Assert.That(BastionTexts.Ui(UiTextKeys.LadderRoutesCancelled, 2), Is.EqualTo("Отменено маршрутов: 2"));
                Assert.That(BastionTexts.Ui(UiTextKeys.EmptyCompartment), Is.EqualTo("Пустой отсек"));
                Assert.That(BastionTexts.Ui(UiTextKeys.TraversalRoutePreview, 3), Is.EqualTo("Маршрут: фаз — 3"));
                Assert.That(BastionTexts.Ui(UiTextKeys.DebugSelectModule), Is.EqualTo("Выберите модуль"));
                Assert.That(BastionTexts.EnumLabel(BrigadeVisualActivity.WorkSuspended),
                    Is.EqualTo("Работа приостановлена"));
                Assert.That(BastionTexts.EnumLabel(BrigadeVisualActivity.NotInInterior), Is.EqualTo("Вне разреза"));
                Assert.That(BastionTexts.EnumLabel(BrigadeVisualActivity.NoWorkCapablePersonnel),
                    Is.EqualTo("Нет работоспособных"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BrigadeRosterPersonnel, 4, 6), Is.EqualTo("Состав: 4/6"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BrigadeHighlights), Is.EqualTo("Подсветка бригад"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleContact), Is.EqualTo("Контакт"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleArea), Is.EqualTo("Область поиска"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleLastKnown), Is.EqualTo("Последние сведения"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleNoObservations), Is.EqualTo("Нет наблюдений"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleShowTargets), Is.EqualTo("Показать цели"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleHideTargets), Is.EqualTo("Скрыть цели"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleShowBrigades), Is.EqualTo("Бригады"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleHideBrigades), Is.EqualTo("Скрыть бригады"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleShowRoute), Is.EqualTo("Показать маршрут"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleHideRoute), Is.EqualTo("Скрыть маршрут"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleNoBrigades), Is.EqualTo("Нет бригад"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleRemainingSteps), Is.EqualTo("Осталось шагов"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleNoRoute), Is.EqualTo("Нет зарегистрированного маршрута"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleScheduledActions), Is.EqualTo("Запланировано действий"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleDiagnosticNormal), Is.EqualTo("Обычный вид ›"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleDiagnosticModules), Is.EqualTo("Модули ›\nЗел. исправен · жёлт. поврежд. · оранж. критич. · красн. разрушен"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleDiagnosticPower), Is.EqualTo("Питание ›\nЗел. активен · жёлт. ожидание · сер. выключен"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleDiagnosticHull), Is.EqualTo("Броня ›\nЖёлт. поврежд. · красн. пробой · зел. герметизация"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleDiagnosticPartitions), Is.EqualTo("Переборки ›\nЖёлт. поврежд. · красн. пробой · зел. изоляция"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleDiagnosticControl), Is.EqualTo("Контроль ›\nЗел. свой · жёлт. оспаривается · красн. занят"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleDiagnosticNoData), Is.EqualTo("Нет данных"));

                Assert.That(BastionTexts.TrySetLanguage("en"), Is.True);
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleAimWorld), Is.EqualTo("World"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleAimContact), Is.EqualTo("Contact"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleAimClear), Is.EqualTo("Clear"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleAimArea), Is.EqualTo("Area"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleReadinessBlocked), Is.EqualTo("Snapshot blockers"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleReadinessClear), Is.EqualTo("No local blockers"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleReadinessPending), Is.EqualTo("Execution preflight pending"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleReadinessGridBudget), Is.EqualTo("Grid budget pending"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleReadinessReaim), Is.EqualTo("Aim work required for target"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleReadinessCycleComplete), Is.EqualTo("Cycle complete"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleSpatialAimUnavailable), Is.EqualTo("Nominal aim unavailable"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleSpatialLaunchUnavailable), Is.EqualTo("Nominal launch unavailable"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleSpatialWithin), Is.EqualTo("within"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleSpatialOutside), Is.EqualTo("outside"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleSpatialUnknown), Is.EqualTo("unknown"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleSpatialRange), Is.EqualTo("Nominal range"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleSpatialSector), Is.EqualTo("Sector"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleSpatialModuleCenter), Is.EqualTo("module center"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleAimAreaDraft), Is.EqualTo("Unconfirmed area"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleAimDragArea), Is.EqualTo("Drag LMB in the right pane"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleShowWeapons), Is.EqualTo("Weapons"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleWeaponEmptyMagazine), Is.EqualTo("No loaded ammunition"));
                Assert.That(BastionTexts.ModuleName("module.technical.weapon_platform.name"), Is.EqualTo("Technical weapon platform"));
                Assert.That(BastionTexts.ModuleName(ModuleLocalizationKeys.TrackedDriveMotorName), Is.EqualTo("Tracked drive motor"));
                Assert.That(BastionTexts.EnumLabel(ModuleType.CargoShaft), Is.EqualTo("Cargo shaft"));
                Assert.That(BastionTexts.ModuleName(ModuleLocalizationKeys.CargoShaftName), Is.EqualTo("Cargo shaft"));
                Assert.That(BastionTexts.Ui(UiTextKeys.SelectExampleMove), Is.EqualTo("Select example move"));
                Assert.That(BastionTexts.Ui(UiTextKeys.FitCamera), Is.EqualTo("Fit bastion (F)"));
                Assert.That(BastionTexts.Ui(UiTextKeys.LadderRoutePreview, 3), Is.EqualTo("Ladder route: 3 phases"));
                Assert.That(BastionTexts.Ui(UiTextKeys.CancelLadderRoutes), Is.EqualTo("Cancel selected routes"));
                Assert.That(BastionTexts.Ui(UiTextKeys.LadderRoutesCancelled, 2), Is.EqualTo("Routes cancelled: 2"));
                Assert.That(BastionTexts.Ui(UiTextKeys.EmptyCompartment), Is.EqualTo("Empty compartment"));
                Assert.That(BastionTexts.Ui(UiTextKeys.TraversalRoutePreview, 3), Is.EqualTo("Route: 3 phases"));
                Assert.That(BastionTexts.EnumLabel(BrigadeVisualActivity.WorkSuspended),
                    Is.EqualTo("Work paused"));
                Assert.That(BastionTexts.EnumLabel(BrigadeVisualActivity.NotInInterior), Is.EqualTo("Outside interior"));
                Assert.That(BastionTexts.EnumLabel(BrigadeVisualActivity.NoWorkCapablePersonnel),
                    Is.EqualTo("No work-capable crew"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BrigadeRosterPersonnel, 4, 6), Is.EqualTo("Crew: 4/6"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BrigadeHighlights), Is.EqualTo("Brigade highlights"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleContact), Is.EqualTo("Contact"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleArea), Is.EqualTo("Search area"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleLastKnown), Is.EqualTo("Last known"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleNoObservations), Is.EqualTo("No observations"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleShowTargets), Is.EqualTo("Show targets"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleHideTargets), Is.EqualTo("Hide targets"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleShowBrigades), Is.EqualTo("Brigades"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleHideBrigades), Is.EqualTo("Hide brigades"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleShowRoute), Is.EqualTo("Show route"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleHideRoute), Is.EqualTo("Hide route"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleNoBrigades), Is.EqualTo("No brigades"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleRemainingSteps), Is.EqualTo("Remaining steps"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleNoRoute), Is.EqualTo("No registered route"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleScheduledActions), Is.EqualTo("Scheduled actions"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleDiagnosticNormal), Is.EqualTo("Normal view ›"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleDiagnosticModules), Is.EqualTo("Modules ›\nGreen OK · amber damaged · orange critical · red destroyed"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleDiagnosticPower), Is.EqualTo("Power ›\nGreen active · amber standby · gray offline"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleDiagnosticHull), Is.EqualTo("Armor ›\nAmber damaged · red breach · green seal"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleDiagnosticPartitions), Is.EqualTo("Partitions ›\nAmber damaged · red breach · green isolated"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleDiagnosticControl), Is.EqualTo("Control ›\nGreen friendly · amber contested · red occupied"));
                Assert.That(BastionTexts.Ui(UiTextKeys.BattleDiagnosticNoData), Is.EqualTo("No data"));
                Assert.That(BastionTexts.ModuleName(
                    ModuleLocalizationKeys.StandardRepairBayName),
                    Is.EqualTo("Repair bay"));
                Assert.That(BastionTexts.Ui(UiTextKeys.TurnHeader, 3),
                    Is.EqualTo("BastionMarch | Turn 3"));
                Assert.That(BastionTexts.Ui(UiTextKeys.TargetModule,
                    "Repair bay", 2, 1),
                    Is.EqualTo("Target: Repair bay (X: 2, deck: 1)"));
            }
            finally
            {
                PresentationTestWait.RestoreLanguage(original);
            }
        }

        [UnityTest]
        public IEnumerator LocaleIsRestoredWhenLocalizedCheckThrows()
        {
            yield return PresentationTestWait.Localization();
            string original = PresentationTestWait.CaptureLanguage();
            Assert.Throws<InvalidOperationException>(() =>
            {
                try
                {
                    Assert.That(BastionTexts.TrySetLanguage(original == "ru" ? "en" : "ru"), Is.True);
                    throw new InvalidOperationException("Synthetic localized check failure");
                }
                finally
                {
                    PresentationTestWait.RestoreLanguage(original);
                }
            });
            Assert.That(BastionTexts.CurrentLanguageCode, Is.EqualTo(original));
        }

        private static void CheckEnum<TEnum>() where TEnum : struct, Enum
        {
            foreach (TEnum value in Enum.GetValues(typeof(TEnum)))
            {
                string translated = BastionTexts.EnumLabel(value);
                string key = $"enum.{typeof(TEnum).Name}.{value}";

                Assert.That(translated, Is.Not.Null.And.Not.Empty, key);
                Assert.That(translated, Is.Not.EqualTo(key), key);
                Assert.That(translated, Does.Not.Contain("No translation found"), key);
            }
        }
    }
}
