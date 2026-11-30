using System;
using BastionMarch.Simulation.Modules.Features;
using BastionMarch.Simulation.Combat.Resources;

namespace BastionMarch.Simulation.Combat
{
    /// <summary>
    /// Изменяемое состояние конкретной оружейной установки.
    ///
    /// Один вызов TryAdvanceActionPhase соответствует
    /// одной успешно выделенной фазе работы установки.
    ///
    /// Не создаёт выстрел и не расходует ресурсы.
    /// </summary>
    public sealed class WeaponMountState
    {
        public WeaponMountFeatureDefinition Definition { get; }

        // Null for mounts with no ammunition feed profile.
        public WeaponMagazineState Magazine { get; }

        public string MountKey => Definition.MountKey;

        public WeaponMountStage Stage { get; private set; }

        public int PreparationProgress { get; private set; }

        public int AimingProgress { get; private set; }

        public int RemainingReloadPhases { get; private set; }

        /// <summary>
        /// Optional supply method selected for the ongoing ammunition-reload cycle.
        /// Null preserves the existing legacy reload semantics.
        /// </summary>
        public WeaponReloadSupplyMode? SelectedReloadSupplyMode { get; private set; }

        public int CompletedReloadWorkPhases { get; private set; }

        public int RemainingCooldownPhases { get; private set; }

        public int RecordedShotCount { get; private set; }

        public bool IsReadyToFire =>
            Stage == WeaponMountStage.ReadyToFire;

        public bool IsReloading =>
            RemainingReloadPhases > 0;

        public bool IsCoolingDown =>
            RemainingCooldownPhases > 0;

        public WeaponMountState(
            WeaponMountFeatureDefinition definition)
        {
            Definition = definition ??
                throw new ArgumentNullException(nameof(definition));

            Magazine = definition.Magazine == null
                ? null
                : new WeaponMagazineState(definition.Magazine);

            Stage = WeaponMountStage.Idle;
        }

        public bool TryBeginPreparation()
        {
            if (Stage != WeaponMountStage.Idle)
                return false;

            PreparationProgress = 0;
            AimingProgress = 0;

            Stage = WeaponMountStage.Preparing;

            SkipZeroDurationPreparation();

            return true;
        }

        public bool TryAdvanceActionPhase()
        {
            switch (Stage)
            {
                case WeaponMountStage.Preparing:
                    PreparationProgress++;

                    if (PreparationProgress >= Definition.PreparationPhases)
                    {
                        Stage = WeaponMountStage.Aiming;
                        SkipZeroDurationPreparation();
                    }

                    return true;

                case WeaponMountStage.Aiming:
                    AimingProgress++;

                    if (AimingProgress >= Definition.AimingPhases)
                    {
                        Stage = WeaponMountStage.ReadyToFire;
                    }

                    return true;

                default:
                    return false;
            }
        }

        /// <summary>
        /// Пассивное уменьшение задержки охлаждения.
        ///
        /// Не изменяет прогресс перезарядки.
        /// Вызывается один раз при успешном исполнении
        /// игровой Action Phase.
        /// </summary>
        public bool TryAdvancePassiveCooldownPhase()
        {
            if (Stage != WeaponMountStage.Recovering ||
                RemainingCooldownPhases <= 0)
            {
                return false;
            }

            RemainingCooldownPhases--;

            if (!IsCoolingDown && !IsReloading)
            {
                Stage = WeaponMountStage.Idle;
            }

            return true;
        }

        /// <summary>
        /// Один шаг перезарядки, выполняемый расчётом.
        ///
        /// Не продвигает охлаждение.
        /// Проверка доступности расчёта выполняется
        /// внешней системой до вызова метода.
        /// </summary>
        /// <summary>
        /// Activate a previously assessed reload method BEFORE any crew reload work.
        /// Selection is a runtime decision, not a logistics transaction.
        /// It does not assert a real feed route or install an ammunition package.
        /// The phase resolver still performs each crew step via TryApplyReloadPhase.
        /// </summary>
        public bool TrySelectReloadSupply(WeaponReloadSupplyAssessment assessment)
        {
            if (assessment == null)
                throw new ArgumentNullException(nameof(assessment));

            if (Magazine == null || Stage != WeaponMountStage.Recovering ||
                !IsReloading || !assessment.IsAllowed ||
                !assessment.SelectedMode.HasValue)
            {
                return false;
            }

            WeaponReloadSupplyMode mode = assessment.SelectedMode.Value;
            int requiredPhases;

            switch (mode)
            {
                case WeaponReloadSupplyMode.Mechanized:
                    requiredPhases = Definition.ReloadPhases;
                    break;

                case WeaponReloadSupplyMode.Manual:
                    if (!Definition.CanReloadManually)
                        return false;
                    requiredPhases = Definition.ManualReloadPhases;
                    break;

                default:
                    return false;
            }

            if (requiredPhases <= 0 ||
                assessment.RequiredReloadPhases != requiredPhases)
            {
                return false;
            }

            // Work that has already started must never be rescaled for free.
            // A re-assessment of the same selected mode is safe and idempotent.
            if (CompletedReloadWorkPhases > 0)
                return SelectedReloadSupplyMode == mode;

            SelectedReloadSupplyMode = mode;
            RemainingReloadPhases = requiredPhases;
            return true;
        }

        public bool TryApplyReloadPhase()
        {
            if (Stage != WeaponMountStage.Recovering ||
                RemainingReloadPhases <= 0)
            {
                return false;
            }

            RemainingReloadPhases--;
            CompletedReloadWorkPhases++;

            if (!IsReloading)
                SelectedReloadSupplyMode = null;

            if (!IsReloading && !IsCoolingDown)
            {
                Stage = WeaponMountStage.Idle;
            }

            return true;
        }

        public bool TryApplyPreparationPhase()
        {
            if (Stage == WeaponMountStage.Idle)
            {
                if (!TryBeginPreparation())
                    return false;

                // Нулевая длительность подготовки
                // и наведения: приказ выполнен.
                if (IsReadyToFire)
                    return true;
            }
            else if (Stage != WeaponMountStage.Preparing &&
                    Stage != WeaponMountStage.Aiming)
            {
                return false;
            }

            // Не более одного шага подготовки
            // или наведения за Action Phase.
            return TryAdvanceActionPhase();
        }

        /// <summary>
        /// Регистрирует уже подтверждённый выстрел.
        /// Проверка цели, питания, экипажа и боеприпасов
        /// будет выполняться внешней боевой системой.
        /// </summary>
        public bool TryRecordShot()
        {
            if (!IsReadyToFire)
                return false;

            RecordedShotCount =
                checked(RecordedShotCount + 1);

            PreparationProgress = 0;
            AimingProgress = 0;

            RemainingReloadPhases =
                Definition.ReloadPhases;
            CompletedReloadWorkPhases = 0;
            SelectedReloadSupplyMode = null;

            RemainingCooldownPhases =
                Definition.CooldownPhases;

            Stage = IsReloading || IsCoolingDown
                ? WeaponMountStage.Recovering
                : WeaponMountStage.Idle;

            return true;
        }

        public bool TryCancelPreparation()
        {
            if (Stage != WeaponMountStage.Preparing &&
                Stage != WeaponMountStage.Aiming &&
                Stage != WeaponMountStage.ReadyToFire)
            {
                return false;
            }

            Stage = WeaponMountStage.Idle;

            PreparationProgress = 0;
            AimingProgress = 0;

            return true;
        }

        private void SkipZeroDurationPreparation()
        {
            if (Stage == WeaponMountStage.Preparing &&
                Definition.PreparationPhases == 0)
            {
                Stage = WeaponMountStage.Aiming;
            }

            if (Stage == WeaponMountStage.Aiming &&
                Definition.AimingPhases == 0)
            {
                Stage = WeaponMountStage.ReadyToFire;
            }
        }
    }
}
