#!/usr/bin/env python3
"""Apply narrowly scoped Stage 16.5.5b.1 changes from the project root.

Does not overwrite unrelated sections or edit any code in the TurnPhaseResolver.
Run first with --dry-run. The code and tests in Assets/ should already
be extracted from the accompanying archive before running.
"""
from pathlib import Path
import argparse
import sys

ROOT = Path(__file__).resolve().parent
WEAPON_PATH = Path('Assets/BastionMarch/Scripts/Simulation/Modules/Features/WeaponMountFeatureDefinition.cs')
TDD_PATH = Path('Docs/19_CombatResourcesAndDeployment.md')
WEAPON_TDD_PATH = Path('Docs/18_WeaponSystem.md')


def replace_once(source, old, new, path):
    n = source.count(old)
    if n != 1:
        raise ValueError(f'{path}: expected exactly one matching anchor, found {n}: {old[:85]!r}')
    return source.replace(old, new, 1)


def patch_weapon(src, path):
    src = replace_once(src,
        '        public WeaponMagazineDefinition Magazine { get; }\n',
        '''        public WeaponMagazineDefinition Magazine { get; }

        // Manual ammunition fallback when mechanized delivery is unavailable.
        // Does not permit manual charging of an energy accumulator.
        public bool CanReloadManually { get; }
        public int ManualReloadPhases { get; }
''', path)
    src = replace_once(src,
        '            WeaponMagazineDefinition magazine = null)\n',
        '''            WeaponMagazineDefinition magazine = null,
            bool canReloadManually = false,
            int manualReloadPhases = 0)
''', path)
    src = replace_once(src,
        '            MountKey = mountKey;\n',
        '''            if (manualReloadPhases < 0)
                throw new ArgumentOutOfRangeException(nameof(manualReloadPhases));

            if (canReloadManually && magazine == null)
                throw new ArgumentException(
                    "Manual ammunition reload requires a magazine profile.",
                    nameof(canReloadManually));

            if (canReloadManually && manualReloadPhases == 0)
                throw new ArgumentOutOfRangeException(nameof(manualReloadPhases));

            if (!canReloadManually && manualReloadPhases != 0)
                throw new ArgumentException(
                    "A manual reload duration requires manual reload capability.",
                    nameof(manualReloadPhases));

            MountKey = mountKey;
''', path)
    src = replace_once(src,
        '            Magazine = magazine;\n',
        '''            Magazine = magazine;
            CanReloadManually = canReloadManually;
            ManualReloadPhases = manualReloadPhases;
''', path)
    return src


def patch_tdd(src, path):
    addition = '''**16.5.5b.1 (упрощённая ручная альтернатива, доменная модель):**

- В `WeaponMountFeatureDefinition` вводятся `CanReloadManually` и `ManualReloadPhases`; ранее созданные definitions сохраняют прежнее поведение (по умолчанию ручная альтернатива выключена).
- `WeaponReloadSupplyAssessor` выбирает обычную подачу с длительностью `ReloadPhases`, либо более медленную ручную с `ManualReloadPhases` при недоступности механизированного пути.
- Вызвавшая система **сама подтверждает** доступность механизированного или ручного пути; булев параметр пути пока не проверяет габариты, наличие бригады, состояние подъёмника или грузоподъёмность.
- Ручная альтернатива разрешена только для оружия с физическим магазином/подачей боеприпасов. Лазер без боеприпасов не получает возможности ручной зарядки конденсатора. Для комбинированного оружия ручная доставка вещества не отменяет потребности в электрической энергии.
- Это **read-only policy**, а не исполнение длительной работы. `ReloadWeaponMountOrder`, `WeaponMountState.TryApplyReloadPhase()`, реальное перемещение упаковки и энергетические операции этим подэтапом не меняются. Исполнение выбранной длительности через Action Phase — следующий шаг.

'''
    anchor = '### 16.5.6 — Минимальная resource-readiness проверка перед огнём\n'
    return replace_once(src, anchor, addition + anchor, path)


def patch_weapon_tdd(src, path):
    if '## 9. Stage 16.5.5b.1' in src:
        raise ValueError(f'{path}: Stage 16.5.5b.1 was already documented')
    return src.rstrip('\n') + '''

## 9. Stage 16.5.5b.1: альтернативная ручная зарядка

В definition оружейной установки предусмотрены опциональные `CanReloadManually` и `ManualReloadPhases`. При недоступной механизированной подаче и отдельно подтверждённой ручной доставке read-only `WeaponReloadSupplyAssessor` может выбрать ручной режим. Длительность и допустимость хранятся в данных оружия и позднее смогут загружаться из каталога, JSON или другого источника.

Это не автоматическая «телепортация» снаряда со склада и не разрешение зарядить лазер без питания. `TryApplyReloadPhase()` и фазовые приказы пока исполняются по старым правилам. Фактический переход к выбранному режиму и списание ресурсов подключаются отдельно (TDD-19).
'''


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('--dry-run', action='store_true')
    args = parser.parse_args()

    changes = []
    try:
        for path, patch in ((WEAPON_PATH, patch_weapon),
                            (TDD_PATH, patch_tdd),
                            (WEAPON_TDD_PATH, patch_weapon_tdd)):
            full = ROOT / path
            if not full.is_file():
                raise FileNotFoundError(f'Missing file: {path}')
            original = full.read_text(encoding='utf-8-sig')
            updated = patch(original, str(path))
            changes.append((full, original, updated))
            print(f'OK: {path}')
    except (ValueError, FileNotFoundError) as error:
        print(f'ERROR: {error}', file=sys.stderr)
        return 1

    if args.dry_run:
        print('DRY-RUN: no files changed')
        return 0

    for path, original, updated in changes:
        if updated == original:
            continue
        path.write_text(updated, encoding='utf-8')
    print('Applied Stage 16.5.5b.1 patches to 3 existing files.')
    return 0


if __name__ == '__main__':
    sys.exit(main())
