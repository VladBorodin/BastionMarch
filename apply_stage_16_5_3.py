#!/usr/bin/env python3
"""Apply Stage 16.5.3 integration to BastionMarch master at 81f9508.

Usage (from Unity project's directory):
    py apply_stage_16_5_3.py --dry-run
    py apply_stage_16_5_3.py

Refuses to apply when expected source markers have changed. Does not edit
anything in dry-run mode. Existing C# files are modified only by anchors.
"""
import argparse
from pathlib import Path


MODULE = Path("Assets/BastionMarch/Scripts/Simulation/Modules/ModuleInstance.cs")
TDD = Path("Docs/19_CombatResourcesAndDeployment.md")
POWER_TDD = Path("Docs/04_PowerSystem.md")


def replace_once(text: str, original: str, replacement: str, path: Path) -> str:
    count = text.count(original)
    if count != 1:
        raise ValueError(f"{path}: expected exactly one matching anchor, found {count}. No files changed.")
    return text.replace(original, replacement, 1)


def patch_module(content: str) -> str:
    if "TryGetEnergyAccumulator(" in content or "_energyAccumulatorsByKey" in content:
        raise ValueError(f"{MODULE}: accumulator integration already exists; refusing to duplicate it.")

    content = replace_once(
        content,
        "        public AmmoStorageState AmmoStorage { get; }\n\n        public bool TryGetWeaponMount(",
        """        public AmmoStorageState AmmoStorage { get; }

        private readonly Dictionary<string, EnergyAccumulatorState>
            _energyAccumulatorsByKey = new Dictionary<string, EnergyAccumulatorState>(
                StringComparer.Ordinal);

        public IReadOnlyCollection<EnergyAccumulatorState> EnergyAccumulators =>
            _energyAccumulatorsByKey.Values.ToArray();

        public bool TryGetEnergyAccumulator(
            string accumulatorKey,
            out EnergyAccumulatorState state)
        {
            if (string.IsNullOrWhiteSpace(accumulatorKey))
            {
                state = null;
                return false;
            }

            return _energyAccumulatorsByKey.TryGetValue(accumulatorKey, out state);
        }

        public bool TryGetWeaponMount(""",
        MODULE)

    content = replace_once(
        content,
        """            if (storageFeatures.Length == 1)
                AmmoStorage = new AmmoStorageState(storageFeatures[0]);

            foreach (WeaponMountFeatureDefinition mount""",
        """            if (storageFeatures.Length == 1)
                AmmoStorage = new AmmoStorageState(storageFeatures[0]);

            foreach (EnergyAccumulatorFeatureDefinition accumulator
                in definition.GetFeatures<EnergyAccumulatorFeatureDefinition>())
            {
                if (_energyAccumulatorsByKey.ContainsKey(accumulator.AccumulatorKey))
                {
                    throw new ArgumentException(
                        "Duplicate energy accumulator key.", nameof(definition));
                }

                _energyAccumulatorsByKey.Add(
                    accumulator.AccumulatorKey,
                    new EnergyAccumulatorState(accumulator));
            }

            foreach (WeaponMountFeatureDefinition mount""",
        MODULE)
    return content


def patch_tdd(content: str) -> str:
    content = replace_once(
        content,
        "Статус: **согласованная проектная модель, реализация Stage 16.5 ещё не начата**.",
        "Статус: **Stage 16.5.2 и 16.5.3 реализованы (складские упаковки и доменные накопители); подключение снабжения и энергосети впереди**.",
        TDD)
    content = replace_once(
        content,
        "- фактический инвентарь склада, упаковки и их перемещение;",
        "- передача упаковок между складом и орудием (складской inventory уже реализован);",
        TDD)
    content = replace_once(
        content,
        "- запасённая энергия, зарядка и импульсный расход;",
        "- подключение накопленной энергии к генераторам и выстрелам (доменное хранение, заряд и импульсный расход уже реализованы);",
        TDD)
    content = replace_once(
        content,
        """### 16.5.3 — Энергетический накопитель

- definition ёмкости, скорости зарядки, лимита отдачи;
- runtime заряд и безопасные операции;
- тесты: ограничение ёмкости/отдачи, сохранение заряда между ходами и отсутствие отрицательного заряда;
- подключение к существующей энергетической системе только после согласования единиц «за фазу» и «за ход».""",
        """### 16.5.3 — Энергетический накопитель

- [x] `EnergyAccumulatorFeatureDefinition`: ёмкость, лимит зарядки за Action Phase и предел отдачи на одно действие.
- [x] `EnergyAccumulatorState`: независимый runtime-заряд, безопасная зарядка/разрядка и сохранение состояния между ходами.
- [x] Несколько накопителей с разными ключами в одном `ModuleInstance`, без общего mutable state между экземплярами.
- [x] Ограничение совокупной зарядки за конкретную `(TurnNumber, ActionPhase)`; повторные вызовы не обходят лимит.
- [x] EditMode-тесты вместимости, лимитов, отказов, отсутствия отрицательного запаса и независимости экземпляров.
- [ ] Подключение к существующей энергосети и выделение общего ресурса нескольким потребителям — отдельный этап.

На этом этапе `TryChargeForPhase` получает *уже выделенную* энергию в условных EnergyUnits. Он не подключён к генерации, не создаёт заряд автоматически, не резервирует энергоресурсы и не списывает `EnergyPerShot`. `MaxDischargeUnitsPerAction` применяется к одному вызову действия, а распределение между конкурентами будет реализовано отдельно.""",
        TDD)
    content = replace_once(
        content,
        """### 16.5.2 — Definition и состав склада (первый программный шаг)

- `AmmunitionDefinition`, `AmmoPackageDefinition` и минимальные проверяемые каталоги;""",
        """### 16.5.2 — Definition и состав склада (завершён)

- [x] `AmmunitionDefinition`, `AmmoPackageDefinition` и минимальные проверяемые каталоги;""",
        TDD)
    return content


def patch_power_tdd(content: str) -> str:
    content = replace_once(
        content,
        "2. **Накопленная энергия** в конкретном аккумуляторе/конденсаторе — ещё не реализовано.",
        "2. **Накопленная энергия** в конкретном аккумуляторе/конденсаторе — реализована на уровне `EnergyAccumulatorState`, но не подключена к энергосети.",
        POWER_TDD)
    content = replace_once(
        content,
        "3. **Скорость зарядки/подачи** и максимальная импульсная отдача — ещё не реализовано.",
        "3. **Скорость зарядки/подачи** и максимальная импульсная отдача — лимиты доменного накопителя реализованы, выдача из реальной энергосети ещё не реализована.",
        POWER_TDD)
    content += """

## Stage 16.5.3: доменные накопители

`EnergyAccumulatorFeatureDefinition` описывает отдельный блок по ключу, ёмкости, максимальному заряду за Action Phase и максимальной отдаче за одно действие. Несколько накопителей одного модуля имеют независимые `EnergyAccumulatorState`; аккумуляторы и конденсаторы различаются параметрами, а не наследованием.

`TryChargeForPhase(turnNumber, actionPhase, energyUnits)` ограничивает **суммарный** заряд в одной фазе и запрещает возврат к более ранним фазам. `TryDischarge(energyUnits)` проверяет сохранённый заряд и лимит одного действия. Операции не подключены к `TurnPhaseResolver`, `PowerGenerationFeatureDefinition` или `WeaponMountState`: источник разрешённого заряда, выделение мощности, линии передачи и последствия выстрела будут введены в следующих этапах.
"""
    return content


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--dry-run", action="store_true", help="Check anchors without changing files")
    args = parser.parse_args()

    tasks = [(MODULE, patch_module), (TDD, patch_tdd), (POWER_TDD, patch_power_tdd)]
    changes = []
    # Validate ALL anchors before writing ANY file.
    for path, patch in tasks:
        if not path.is_file():
            raise SystemExit(f"Missing {path}. Run this script from the Unity project root.")
        raw = path.read_bytes()
        had_bom = raw.startswith(b"\xef\xbb\xbf")
        newline = "\r\n" if b"\r\n" in raw else "\n"
        decoded = raw.decode("utf-8-sig").replace("\r\n", "\n")
        changed = patch(decoded)
        if changed == decoded:
            raise SystemExit(f"No changes proposed for {path}; refusing to continue.")
        encoded = (("\ufeff" if had_bom else "") + changed.replace("\n", newline)).encode("utf-8")
        changes.append((path, encoded))

    if args.dry_run:
        for path, _ in changes:
            print("OK (dry run):", path)
        return

    for path, data in changes:
        path.write_bytes(data)
        print("Updated:", path)
    print("Stage 16.5.3 integration applied. Run Unity EditMode tests before committing.")


if __name__ == "__main__":
    main()
