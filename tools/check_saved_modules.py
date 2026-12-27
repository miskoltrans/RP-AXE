#!/usr/bin/env python3
"""check_saved_modules.py --old <ConfigCache of the last release> --new <ConfigCache of this version>

Would a craft that is flying already still get its own states back after the update?

A save doesn't name the experiments, menus or converters of a part. KSP hands their states back by ORDER among the modules of
the same type, and Kerbalism's Experiment has no id of its own that would help. So if an update puts a new experiment in FRONT of
the old ones, every saved state moves one place along: what was running stops, and a crew's scrubber may be switched off.

The rule: for every part and every type of module, the old list has to be the start of the new one. New things go last, old
things are never deleted, only parked (see GameData/RP-AXE/design/Science/KerbalismLab/_README.md, "Order").

Also checked: a part that gets its first HardDrive needs effective*Capacity in the config. A flying part never runs the editor
code that fills them in, and the default of -1 means it stores without limit.

Exit 1 if anything is found. Both caches come from the game (GameData/ModuleManager.ConfigCache). A start with a new version
overwrites that file, so copy the one of the last release first.
"""
import argparse
import sys

# what tells two modules of the same type apart, first match wins; only used to compare and to print
KEYS = ("experiment_id", "resource", "title", "bonus", "moduleID", "engineID", "animationName", "deployAnimationName", "type")

# Taken off a part completely and on purpose. No other module of the type is left, so nobody gets a wrong state; what it did is
# gone from flying craft too. Say so in the changelog.
ON_PURPOSE = {
    "ModuleSystemHeat": "reactors have one power system (design/Parts/AxeReactors.cfg)",
    "ModuleSystemHeatFissionReactor": "reactors have one power system (design/Parts/AxeReactors.cfg)",
    "ModuleAlternator": "two late engines have a generator of ours, and KSP's saves nothing (design/Parts/AxeHotRadiator.cfg)",
}

# Taken off the END of a list on purpose, by what tells them apart. The ones before them keep their place and their states, and KSP
# skips a saved state that has no module any more.
LAST_ON_PURPOSE = {
    "magnozzle": "the cooling for the engine's magnets is built in (design/Parts/AxeHotRadiator.cfg)",
    "magnozzle2": "the cooling for the engine's magnets is built in (design/Parts/AxeHotRadiator.cfg)",
}


def parts(path):
    """-> {part name: [(module name, key, {field: value})]} in the order of the cache."""
    out, stack, part, module, pending = {}, [], None, None, None
    with open(path, encoding="utf-8", errors="replace") as f:
        for line in f:
            s = line.strip()
            if s == "{":
                stack.append(pending)
                if pending == "PART" and len(stack) == 2:
                    part = {"name": None, "modules": []}
                elif pending == "MODULE" and part is not None and len(stack) == 3:
                    module = {}
                    part["modules"].append(module)
            elif s == "}":
                closed = stack.pop() if stack else None
                if closed == "PART" and len(stack) == 1 and part is not None:
                    if part["name"]:
                        out[part["name"]] = [(m.get("name", "?"), next((m[k] for k in KEYS if m.get(k)), "-"), m) for m in part["modules"]]
                    part = None
                elif closed == "MODULE" and len(stack) == 2:
                    module = None
            elif "=" in s:
                k, v = (x.strip() for x in s.split("=", 1))
                if module is not None and len(stack) == 3:
                    module.setdefault(k, v)
                elif part is not None and len(stack) == 2 and k == "name":
                    part["name"] = part["name"] or v
            else:
                pending = s
    return out


def by_type(modules):
    d = {}
    for name, key, _ in modules:
        d.setdefault(name, []).append(key)
    return d


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--old", required=True)
    ap.add_argument("--new", required=True)
    a = ap.parse_args()
    old, new = parts(a.old), parts(a.new)
    if len(old) < 100 or len(new) < 100:
        sys.exit(f"these are not merged caches of a full install: {len(old)} and {len(new)} parts")
    bad, gone, last = [], {}, {}
    for name, was in old.items():
        if name not in new:
            bad.append(f"{name}: the part is gone, a craft that has it can't be loaded")
            continue
        o, n = by_type(was), by_type(new[name])
        for kind, keys in o.items():
            now = n.get(kind, [])
            if not now and kind in ON_PURPOSE:
                gone.setdefault(kind, []).append(name)
                continue
            rest = keys[len(now):]
            if rest and now == keys[:len(now)] and all(k in LAST_ON_PURPOSE for k in rest):
                last.setdefault(rest[0], set()).add(name)
                continue
            if now[:len(keys)] != keys:
                i = next((i for i, (x, y) in enumerate(zip(keys, now)) if x != y), len(now))
                bad.append(f"{name}: {kind} {len(keys)} -> {len(now)}, number {i + 1} was {keys[i]}" + (f", is {now[i]}" if i < len(now) else ", is gone"))
        if "HardDrive" in n and "HardDrive" not in o:
            for _, _, m in (m for m in new[name] if m[0] == "HardDrive"):
                if not (m.get("effectiveDataCapacity") and m.get("effectiveSampleCapacity")):
                    bad.append(f"{name}: its first HardDrive has no effective*Capacity, a flying one would store without limit")
    print(f"{len(old)} parts before, {len(new)} now, {len(bad)} that would mix up or lose what a flying craft has saved")
    for b in bad:
        print("  !!", b)
    for kind, names in gone.items():
        print(f"  on purpose: {len(names)} parts lose {kind}, {ON_PURPOSE[kind]}")
    for key, names in last.items():
        print(f"  on purpose: {', '.join(sorted(names))} lose their last modules ({key}), {LAST_ON_PURPOSE[key]}")
    return 1 if bad else 0


if __name__ == "__main__":
    sys.exit(main())
