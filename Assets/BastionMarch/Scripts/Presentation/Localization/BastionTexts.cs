using System;
using System.Text;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using FireReason = BastionMarch.Presentation.Battle.TechnicalBattleFireFailureReason;

namespace BastionMarch.Presentation.Localization
{
    public static class BastionTexts
    {
        public const string UiTable = "UI";
        public const string ModulesTable = "Modules";

        public static bool IsReady =>
            LocalizationSettings.InitializationOperation.IsDone;

        public static string CurrentLanguageCode =>
            LocalizationSettings.SelectedLocale?.Identifier.Code ?? string.Empty;

        public static string Ui(string key, params object[] arguments)
        {
            return ExpandBindings(Get(UiTable, key, arguments));
        }

        // Resolve after localization so translators can move commands freely
        // without changing the existing numbered format arguments.
        private static string ExpandBindings(string value)
        {
            const string token = "[key:";
            int open = value.IndexOf(token, StringComparison.Ordinal);
            if (open < 0) return value;
            var result = new StringBuilder(value.Length);
            int next = 0;
            while (open >= 0)
            {
                int start = open + token.Length;
                int close = value.IndexOf(']', start);
                if (close < 0) break;
                result.Append(value, next, open - next);
                string name = value.Substring(start, close - start);
                if (Enum.TryParse<GameCommand>(name, out var command) && Enum.IsDefined(typeof(GameCommand), command))
                    result.Append(GameInput.Label(command));
                else
                    result.Append(value, open, close - open + 1);
                next = close + 1;
                open = value.IndexOf(token, next, StringComparison.Ordinal);
            }
            return result.Append(value, next, value.Length - next).ToString();
        }

        public static string ModuleName(string key)
        {
            return Get(ModulesTable, key, Array.Empty<object>());
        }

        // The enum values are machine-readable identifiers, not UI strings.
        // Changing one of these names requires updating the corresponding UI table.
        public static string EnumLabel<TEnum>(TEnum value)
            where TEnum : struct, Enum
        {
            return Ui($"enum.{typeof(TEnum).Name}.{value}");
        }

        // Format the recorded reason on each locale change, including after the weapon has moved on.
        public static string FireFailure(FireReason reason)
        {
            string Text(string key, string fallback) => IsReady ? Ui(key) : fallback;
            return reason switch
            {
                FireReason.None => string.Empty,
                FireReason.WeaponNotReady => Text(UiTextKeys.BattleFireNotReady, "Weapon not ready"),
                FireReason.WeaponUnavailable => Text(UiTextKeys.BattleFireWeaponUnavailable, "Weapon unavailable"),
                FireReason.CriticalDamage => Text(UiTextKeys.BattleReadinessCritical, "Critical damage"),
                FireReason.MagazineNotLoaded => Text(UiTextKeys.BattleWeaponEmptyMagazine, "No loaded ammunition"),
                FireReason.InsufficientRounds => Text(UiTextKeys.BattleReadinessRounds, "Insufficient rounds"),
                FireReason.IncompatibleAmmunition => Text(UiTextKeys.BattleReadinessAmmoMismatch, "Incompatible ammunition"),
                FireReason.GridInactive => Text(UiTextKeys.BattleFireGridInactive, "Grid was inactive"),
                FireReason.InsufficientGridEnergy => Text(UiTextKeys.BattleFireGridEnergy, "Insufficient grid energy"),
                FireReason.InsufficientCharge => Text(UiTextKeys.BattleReadinessCharge, "Insufficient charge"),
                FireReason.SharedGridShortage => Text(UiTextKeys.BattleFireSharedGrid, "Grid energy insufficient for all shots"),
                FireReason.SharedChargeShortage => Text(UiTextKeys.BattleFireSharedCharge, "Stored charge insufficient for all shots"),
                FireReason.EnergySourceUnavailable => Text(UiTextKeys.BattleFireSourceUnavailable, "Energy source unavailable"),
                FireReason.CrewUnavailable => Text(UiTextKeys.BattleFireCrewUnavailable, "Crew unavailable"),
                FireReason.CapacitorDisconnected => Text(UiTextKeys.BattleFireDisconnected, "Shared capacitor disconnected"),
                FireReason.CrewDisbanded => Text(UiTextKeys.BattleFireCrewDisbanded, "Crew disbanded"),
                FireReason.CrewNotDeployed => Text(UiTextKeys.BattleFireCrewNotDeployed, "Crew not deployed"),
                FireReason.CrewInOtherModule => Text(UiTextKeys.BattleFireCrewElsewhere, "Crew in another module"),
                FireReason.NoCapablePersonnel => Text(UiTextKeys.BattleFireNoPersonnel, "No crew fit for duty"),
                FireReason.AimTargetMismatch => Text(UiTextKeys.BattleReadinessReaim, "Aim work required for target"),
                FireReason.OutOfRange => Text(UiTextKeys.BattleFireOutOfRange, "Target out of range"),
                FireReason.OutsideSector => Text(UiTextKeys.BattleFireOutsideSector, "Target outside firing arc"),
                FireReason.LaunchUnavailable => Text(UiTextKeys.BattleFireLaunchUnavailable, "Launch path unavailable"),
                FireReason.NoFiringSolution => Text(UiTextKeys.BattleFireNoSolution, "No firing solution"),
                _ => Text(UiTextKeys.BattleFireUnspecified, "Reason unavailable")
            };
        }

        public static bool TrySetLanguage(string code)
        {
            if (string.IsNullOrWhiteSpace(code))
                return false;

            Locale locale = LocalizationSettings.AvailableLocales.GetLocale(code);
            if (locale == null)
                return false;

            LocalizationSettings.SelectedLocale = locale;
            GamePreferences.RememberLanguage(code);
            return true;
        }

        private static string Get(string table, string key, object[] arguments)
        {
            if (string.IsNullOrWhiteSpace(key))
                throw new ArgumentException(
                    "Localization key cannot be empty.", nameof(key));

            return LocalizationSettings.StringDatabase.GetLocalizedString(
                table,
                key,
                LocalizationSettings.SelectedLocale,
                FallbackBehavior.UseProjectSettings,
                arguments);
        }
    }
}
