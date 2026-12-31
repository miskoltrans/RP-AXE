#!/usr/bin/env python3
"""Test contracts, launch pads, what moved in the tree, samples, the avionics bus, RCS levels, reactors, electric engines and their power, the
burn helper, the Moon base, hot engines, the laser's comms level, the way out of a
simulation and the speeds of time warp without starting KSP. Under a minute, little memory.

    python tools/offline_test.py [--ksp C:/git/ksp/Instance] [-v] [suite ...]

It runs the real AXE.dll, Contract Configurator, ModuleManager and KSP code in a small stand-in world
(tools/offline-test). What it cannot see: rendering, physics, other mods' effects, how hard a mission is.
Build AXE.dll first. The mission, pad, bus, rcs and electric suites read the install's ModuleManager.ConfigCache, so after a config
change they are as old as the last KSP start; the others read the repo's files.

--mods <GameData of another install> checks what AXE.dll needs from other mods (api, laser, warp) against that install, whose mods may be
newer: a fresh CKAN install shows what a new player gets.
"""
import argparse, os, re, subprocess, sys, time
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

HERE = Path(__file__).resolve().parent / "offline-test"
SHARDS = 4


def build(project, env):
    r = subprocess.run(["dotnet", "build", "-nologo", "-v", "q"], cwd=HERE / project, env=env, capture_output=True, text=True, encoding="utf-8", errors="replace")
    if r.returncode:
        sys.exit("\n".join(sorted({l for l in r.stdout.splitlines() if " error " in l})) or r.stdout)


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("suites", nargs="*")
    ap.add_argument("--ksp", default=os.environ.get("KSPRoot") or str(HERE.parents[2] / "Instance"))
    ap.add_argument("--mods", help="GameData of another install, for the api, laser and warp suites")
    ap.add_argument("-v", action="store_true", help="show every check, not only failures")
    a = ap.parse_args()
    ksp = Path(a.ksp).resolve()
    env = dict(os.environ, KSPRoot=str(ksp))
    if not (HERE / "unity" / "UnityEngine.CoreModule.dll").exists():
        build("stubs", env)
        subprocess.run([str(HERE / "stubs/bin/Debug/net48/stubs.exe"), str(ksp / "KSP_x64_Data/Managed"), str(HERE / "unity")], check=True)
    build("test", env)
    cache = ksp / "GameData" / "ModuleManager.ConfigCache"
    mods = Path(a.mods).resolve() if a.mods else ksp / "GameData"
    jobs = [["attitude"], ["ignition"], ["spin"], ["landing"], ["text"], ["power"], ["burns"], ["boiloff"], ["simulation"], ["laser", str(mods / "RealAntennas/Plugins/RealAntennas.dll")],
            ["warp", str(mods / "BetterTimeWarp/Plugins/BetterTimeWarpCont.dll")],
            ["api", str(HERE.parents[1] / "GameData/RP-AXE/Plugins/AXE.dll"), str(mods)] + ([str(ksp / "GameData")] if a.mods else []), ["pads", str(cache)], ["bus", str(cache)], ["rcs", str(cache)],
            ["moved", str(HERE.parents[1] / "GameData/RP-AXE/design/Tree")],
            ["home", str(HERE.parents[1] / "GameData/RP-AXE/design/Science/KerbalismLab/StationExperiments.cfg")],
            ["electric", str(cache), str(HERE.parents[1] / "GameData/RP-AXE/design/Parts")],
            ["moonbase", str(cache), str(HERE.parents[1] / "GameData/RP-AXE/design/Parts/AxeMoonBase.cfg")],
            ["heat", str(cache), str(HERE.parents[1] / "GameData/RP-AXE/design/Parts/AxeHotRadiator.cfg")]]
    jobs += [["missions", str(cache), str(i), str(SHARDS)] for i in range(SHARDS)]
    if a.mods and not a.suites:
        a.suites = ["api", "laser", "warp"]
    if a.suites:
        jobs = [j for j in jobs if j[0] in a.suites]
    print(f"config cache from {time.strftime('%Y-%m-%d %H:%M', time.localtime(cache.stat().st_mtime))}")

    def run(job):
        r = subprocess.run([str(HERE / "test/bin/Debug/net48/test.exe")] + job, env=env, capture_output=True, text=True, encoding="utf-8", errors="replace", timeout=300)
        return job[0], r.returncode, r.stdout + r.stderr

    bad = 0
    with ThreadPoolExecutor(6) as pool:
        for name, code, out in pool.map(run, jobs):
            m = re.search(r"^RESULT .*?(\d+) passed, (\d+) failed, (\d+) errors", out, re.M)
            ok = code == 0 and m and m[2] == "0" and m[3] == "0"
            bad += not ok
            print(("ok   " if ok else "FAIL ") + (m[0][7:] if m else name + " did not finish"))
            if a.v or not ok:
                print("\n".join("     " + l[:600] for l in out.splitlines() if a.v or not l.startswith("PASS")))
    sys.exit(1 if bad else 0)


if __name__ == "__main__":
    main()
