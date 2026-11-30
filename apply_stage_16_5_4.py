#!/usr/bin/env python3
"""Apply Stage 16.5.4 to the exact master layout inspected on 2026-11-30.

New C# files are distributed in Assets/. This script updates two EXISTING
C# files and two TDDs. It validates every anchor before writing anything.
"""
from pathlib import Path
import argparse
import sys

ROOT = Path(__file__).resolve().parent


def replace_once(content: str, old: str, new: str, path: str) -> str:
    count = content.count(old)
    if count != 1:
        raise ValueError(f"{path}: expected exactly one matching anchor, found {count}: {old[:90]!r}")
    return content.replace(old, new, 1)


def prepare_updates(base: Path):
    updates = {}
    feature_path = "Assets/BastionMarch/Scripts/Simulation/Modules/Features/WeaponMountFeatureDefinition.cs"
    mount_path = "Assets/BastionMarch/Scripts/Simulation/Combat/WeaponMountState.cs"
    tdd_path = "Docs/19_CombatResourcesAndDeployment.md"
    weapon_doc_path = "Docs/18_WeaponSystem.md"

    content = (base / feature_path).read_text(encoding="utf-8-sig")
    if "WeaponMagazineDefinition Magazine" in content:
        raise ValueError(f"{feature_path}: looks already updated; stop to avoid duplicate code")
    content = replace_once(content,
        "using BastionMarch.Simulation.Combat;\n",
        "using BastionMarch.Simulation.Combat;\nusing BastionMarch.Simulation.Combat.Resources;\n",
        feature_path)
    content = replace_once(content,
        "        public int EnergyPerShot { get; }\n",
        "        public int EnergyPerShot { get; }\n\n" +
        "        // Optional configured ammunition feed; energy-only mounts use null.\n" +
        "        public WeaponMagazineDefinition Magazine { get; }\n",
        feature_path)
    content = replace_once(content,
        "            int energyPerShot)\n",
        "            int energyPerShot,\n" +
        "            WeaponMagazineDefinition magazine = null)\n",
        feature_path)
    content = replace_once(content,
        "            EnergyPerShot = energyPerShot;\n",
        "            EnergyPerShot = energyPerShot;\n" +
        "            Magazine = magazine;\n",
        feature_path)
    updates[feature_path] = content

    content = (base / mount_path).read_text(encoding="utf-8-sig")
    if "WeaponMagazineState Magazine" in content:
        raise ValueError(f"{mount_path}: looks already updated; stop to avoid duplicate code")
    content = replace_once(content,
        "using BastionMarch.Simulation.Modules.Features;\n",
        "using BastionMarch.Simulation.Modules.Features;\n" +
        "using BastionMarch.Simulation.Combat.Resources;\n",
        mount_path)
    content = replace_once(content,
        "        public WeaponMountFeatureDefinition Definition { get; }\n",
        "        public WeaponMountFeatureDefinition Definition { get; }\n\n" +
        "        // Null for mounts with no ammunition feed profile.\n" +
        "        public WeaponMagazineState Magazine { get; }\n",
        mount_path)
    content = replace_once(content,
        "            Definition = definition ??\n" +
        "                throw new ArgumentNullException(nameof(definition));\n\n" +
        "            Stage = WeaponMountStage.Idle;\n",
        "            Definition = definition ??\n" +
        "                throw new ArgumentNullException(nameof(definition));\n\n" +
        "            Magazine = definition.Magazine == null\n" +
        "                ? null\n" +
        "                : new WeaponMagazineState(definition.Magazine);\n\n" +
        "            Stage = WeaponMountStage.Idle;\n",
        mount_path)
    updates[mount_path] = content

    content = (base / tdd_path).read_text(encoding="utf-8-sig")
    old = """### 16.5.4 — Локальные магазины и энергетическая готовность

- локальный запас и оставшиеся патроны в установленной упаковке;
- различие между сменой/пополнением магазина и расходом при очереди;
- импульсная энергия; независимый от энергии cooldown;
- пока без выстрела и без физического перегрева.
"""
    new = """### 16.5.4 — Локальные магазины и энергетическая готовность (реализовано на уровне доменной модели)

- [x] `WeaponMagazineDefinition`: совместимость, формат подачи, вместимость, базовый расход за действие.
- [x] `WeaponMagazineState`: один установленный полный пакет и фактический остаток патронов; расход по одному или очередями.
- [x] Неполный пакет нельзя снять или выдать обратно как полный. Пустая тара удаляется перед установкой следующего полного пакета.
- [x] Каждый `WeaponMountState` создаёт собственное состояние магазина при наличии профиля в `WeaponMountFeatureDefinition`.
- [x] `WeaponResourceReadinessAssessor`: read-only локальная проверка стадии оружия, боезапаса, накопленного заряда и предела импульсной отдачи.
- [x] Чистая проверка не тратит ресурсы, не создаёт выстрел и не изменяет `CooldownPhases`.
- [ ] Выдача коробов со склада в магазин, атомарное распределение ресурсов и фактический выстрел — отдельные этапы 16.5.5 и далее.

**Граница:** `TryInstallFullPackage()` пока принимает переданный ему пакет без проверки складской операции. Только будущая логистика должна одновременно списывать его со склада и передавать в магазин. `TryConsumeRounds()` пока является отдельной доменной операцией и не подключён к `TryRecordShot()`; техническая задержка перезарядки после выстрела ещё не учитывает вместимость магазина. `WeaponResourceReadinessAssessor` предполагает, что переданный накопитель уже связан с орудием допустимым путём; реальная энергосеть и конкуренция нескольких потребителей пока не проверяются.
"""
    content = replace_once(content, old, new, tdd_path)
    content = replace_once(content,
        "- магазин/казённик с содержимым, списание патронов или снарядов;\n",
        "- подключение локального магазина к складской подаче и фактическому выстрелу (доменный локальный магазин реализован);\n",
        tdd_path)
    updates[tdd_path] = content

    content = (base / weapon_doc_path).read_text(encoding="utf-8-sig")
    content = replace_once(content,
        "Статус: **этапы 16.1–16.4.4 реализованы; выстрел и расход ресурсов ещё отсутствуют**.",
        "Статус: **этапы 16.1–16.4.4 и доменные ресурсы 16.5.2–16.5.4 реализованы; выстрел и связанный расход ресурсов ещё отсутствуют**.",
        weapon_doc_path)
    content = replace_once(content,
        "- 16.5.4: локальные магазины/казённики, запас заряда.\n",
        "- 16.5.4: локальный магазин, остаток патронов и read-only проверка накопленной энергии (доменная модель готова; без боевого commit).\n",
        weapon_doc_path)
    content = content.rstrip("\n") + """

## 9. Дополнение Stage 16.5.4: локальные ресурсы

- `WeaponMountFeatureDefinition.Magazine` — необязательный профиль подачи (`WeaponMagazineDefinition`), который не меняет старые конструкторы оружия.
- Каждый `WeaponMountState.Magazine` хранит собственный `WeaponMagazineState`, не разделяемый с другими установками или экземплярами модулей.
- Короб на 2000 патронов устанавливается как одна упаковка; каждая очередь расходует указанное количество патронов из остатка.
- Частично использованный короб нельзя снять и переучесть как новый полный. Разрешено только извлечение пустой тары.
- `WeaponResourceReadinessAssessor` проверяет наличие локальных патронов, энергию и предел отдачи накопителя без списания.
- Это ещё **не разрешение на огонь**: нет проверки снабжения/сети, расчёта, цели, конфликтов заявок и реального расхода.
- `TryRecordShot()` не расходует патроны или энергию и пока сохраняет старое правило временной перезарядки после каждого зарегистрированного выстрела. Согласование с магазином будет сделано при подключении fire commit.
"""
    updates[weapon_doc_path] = content
    return updates


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--dry-run", action="store_true", help="Validate but do not modify any files")
    args = parser.parse_args()

    required = [
        "Assets/BastionMarch/Scripts/Simulation/Combat/Resources/WeaponMagazineDefinition.cs",
        "Assets/BastionMarch/Scripts/Simulation/Combat/Resources/WeaponMagazineState.cs",
        "Assets/BastionMarch/Scripts/Simulation/Combat/Resources/WeaponResourceReadinessFailureReason.cs",
        "Assets/BastionMarch/Scripts/Simulation/Combat/Resources/WeaponResourceReadinessAssessor.cs",
        "Assets/BastionMarch/Tests/EditMode/Tests/Combat/Resources/WeaponMagazineStateTests.cs",
        "Assets/BastionMarch/Tests/EditMode/Tests/Combat/Resources/WeaponResourceReadinessTests.cs",
    ]
    missing = [p for p in required if not (ROOT / p).is_file()]
    if missing:
        print("ERROR: new C# files missing; extract the ZIP at the correct root:", *missing, sep="\n  ")
        return 2

    try:
        updates = prepare_updates(ROOT)
    except (OSError, ValueError) as err:
        print(f"ERROR: {err}")
        return 2

    for p in updates:
        print(f"OK: {p}")

    if args.dry_run:
        print("DRY RUN: no files changed")
        return 0

    for p, content in updates.items():
        with (ROOT / p).open("w", encoding="utf-8", newline="\n") as stream:
            stream.write(content)
    print("Stage 16.5.4 patches applied. Open Unity to generate .meta files and run tests.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
