#!/usr/bin/env python3
"""other_engines -- the engines dead_ends.py cannot judge, each kind against its own kind.

A solid, a jet, an ion engine and an attitude thruster do jobs no liquid engine does, so one shared number would be unfair.
Each kind gets the question a player asks about it; the verdict words are the ones in dead_ends.py.
  solid     what does the finished stage cost (or weigh on the way up), against every other solid of its time? Kick motors,
            strap-ons, first and upper stages, 20 kg to 1,500 t. Liquids are cheaper almost everywhere, so they are left out:
            a player takes a solid because it is simple, not because it wins.
  jet       top speed, pull per kg, thirst, thirst at Mach 2+, hover pull; in three sizes. Ramjets by design speed.
  electric  the whole transfer stage -- engine, solar panels, propellant, tank -- for 0.5 to 40 t, 3 to 12 km/s, one or
            three years, at Earth and at Mars.
  thruster  fuel plus tank per tonne of ship and 100 m/s.
A node is judged from its own tier to two tiers later, against everything a player can have without it.

`python tools/other_engines.py` (a few seconds, no KSP) prints the dead ends; `--all` every node with such engines.
"""
import collections, math, os, re, sys, types
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import choice_walk as cw
from choice_walk import G0, LEO_KG, UPPER_KG, curve

SOLID = re.compile(r"HTPB|PBAN|PSPC|CTPB|HNIW|NGNC|Solid|PUPE|PVC|PBAA|HTPE", re.I)
# ROEngines gives the Castor 4AXL its fuel mass (13,126 kg) as litres, so in the game it holds 23,233 kg: 77% too much.
WRONG_FUEL = {"Castor-4AXL": 13126.0}
YEAR = 365.25 * 86400
# What a number cannot show. Checked by hand 2026-12-24.
BY_HAND = {"nuc_nuclearRamjet": "the only aircraft engine that burns no fuel", "av_combinedCycleSSTO": "the RAPIER is the only engine that breathes air and is a rocket",
           "gnc_longLifeRCS": "thruster level 7, the best one", "pc_cryogenicRcsFeed": "thruster level 6, one tier before level 7"}
num = lambda x: float(str(x or 0).replace(",", "") or 0)


def configs(cache, tree):
    """(part, module, config, node it needs last, dry kg, cost) for every engine config on our tree."""
    for p in cache["PART"]:
        home = tree.part_node.get(p.get("name"))
        for m in p.find("MODULE") if home else []:
            if "EngineConfigs" not in (m.get("name") or ""):
                continue
            mass = m.get("origMass", None, float) or p.get("mass", 0.0, float)
            for c in m.find("CONFIG"):
                tech = tree.upg_node.get(f"RFUpgrade_{c.get('name')}") or c.get("techRequired") or home
                if tech == p.get("TechRequired"):
                    tech = home
                if tech != "start" and tech not in tree.nodes:
                    continue
                late = max((home, tech), key=lambda i: (tree.tier(i), i == tech))
                yield p, m, c, late, mass * 1000 * c.get("massMult", 1.0, float), num(p.get("cost")) + num(c.get("cost"))


# ---- solids ----
SOLID_JOBS = ([("kick", f"{p:,} kg, {dv:,} m/s in space", p, dv, 0, 1, 3) for p in (20, 60, 200, 600, 2000, 6000, 20000) for dv in (1500, 2400)] +
              [("strap", f"strap-ons, +{dv:,} m/s under {p // 1000:,} t", p, dv, .75, 2, 8) for p in (15000, 40000, 100000, 250000, 600000, 1500000) for dv in (500, 1000)] +
              [("first", f"first stage under {p / 1000:g} t", p, 2800, 1.25, 1, 4) for p in (500, 2000, 8000, 40000, 200000)] +
              [("upper", f"upper stage under {p / 1000:g} t", p, 3200, .6, 1, 3) for p in (150, 500, 2000, 8000, 25000)])


def solids(cache, tree):
    rho = {r.get("name"): r.get("density", 0.0, float) * 1000 for r in cache["RESOURCE_DEFINITION"]}
    out = []
    for p, m, c, node, dry, cost in configs(cache, tree):
        if not any(SOLID.search(x.get("name") or "") for x in c.find("PROPELLANT")):
            continue
        fuel = max([num(t.get("amount")) * rho.get(t.get("name"), 0) for mm in p.find("MODULE") if mm.get("name") == "ModuleFuelTanks"
                    for t in mm.find("TANK") if SOLID.search(t.get("name") or "") and "%" not in str(t.get("amount")) and t.get("amount") != "full"] +
                   [num(r.get("amount")) * rho.get(r.get("name"), 0) for r in p.find("RESOURCE") if SOLID.search(r.get("name") or "")] + [0])
        isp, thrust = curve(c, "atmosphereCurve", 0), c.get("maxThrust", None, float)
        if fuel and isp and thrust:
            out.append(types.SimpleNamespace(name=c.get("name"), node=node, tier=tree.tier(node), dry=dry, cost=cost, isp=isp, thrust=thrust,
                                             fuel=WRONG_FUEL.get(c.get("name"), fuel), sl=curve(c, "atmosphereCurve", 1) or isp * .88))
    return out


def solid_score(s, job, tier=None):
    kind, _, load, dv, twr, low_n, top_n = job
    low = kind in ("strap", "first")
    r = math.exp(dv / ((.4 * s.sl + .6 * s.isp if low else s.isp) * G0)) - 1
    thrust, best = s.thrust * (s.sl / s.isp if low else 1) * 1000, None
    for n in range(low_n, top_n + 1):
        dry = load + n * s.dry; fuel = dry * r
        if fuel > n * s.fuel or n * thrust < twr * (dry + fuel) * G0 or (kind == "kick" and n * thrust > 25 * load * G0):
            continue
        cost = n * s.cost + (dry + fuel) * (0 if low else UPPER_KG if kind == "upper" else LEO_KG)
        best = min(best or cost, cost)
    return best


# ---- jets ----
def jets(cache, tree):
    out = []
    for p, m, c, node, dry, cost in configs(cache, tree):
        if "AJE" not in (m.get("type") or "") or "Propeller" in (m.get("type") or ""):
            continue
        text = c.get("description") or ""
        mach = re.search(r"Mach limit[^:]*: (\d+(?:\.\d+)?)", text) or re.search(r"Design speed M(\d+(?:\.\d+)?)", text)
        wet = num(c.get("wetThrust")) or num(c.get("maxThrust")); name = p.get("name")
        out.append(types.SimpleNamespace(name=c.get("name"), node=node, tier=tree.tier(node), kg=dry, wet=wet, dry=num(c.get("dryThrust")), sfc=num(c.get("drySFC")),
                                         mach=float(mach[1]) if mach else None, ram="Ramjet" in m.get("type"), lift="vtol" in name or "RD41" in name,
                                         size="small" if wet < 45 else "medium" if wet < 110 else "big"))
    return out


JET_JOBS = ([(f"top speed, {z}", z, lambda e: not e.lift and not e.ram and e.mach and 1 / e.mach) for z in ("small", "medium", "big", "any")] +
            [(f"pull per kg, {z}", z, lambda e: not e.lift and not e.ram and e.wet and e.kg / e.wet) for z in ("small", "medium", "big", "any")] +
            [(f"thirst, {z}", z, lambda e: not e.lift and not e.ram and e.sfc) for z in ("small", "medium", "big", "any")] +
            [(f"thirst at Mach 2+, {z}", z, lambda e: not e.lift and not e.ram and e.mach and e.mach >= 2 and e.sfc) for z in ("medium", "big", "any")] +
            [("hover", "any", lambda e: e.lift and e.dry and e.kg / e.dry), ("ramjet speed", "any", lambda e: e.ram and e.mach and 1 / e.mach)])


def jet_score(e, job, tier=None):
    _, size, f = job
    return (size in ("any", e.size) and f(e)) or None


# ---- electric ----
ELECTRIC_JOBS = [(f"{p / 1000:g} t, {dv / 1000:g} km/s in {yr} year{'s' * (yr > 1)}{', at Mars' * (sun > 1)}", p, dv, yr, sun)
                 for sun in (1, 2.3) for p in (500, 2000, 10000, 40000) for dv in (3000, 6000, 12000) for yr in (1, 3)]


def electrics(cache, tree):
    rd = {r.get("name"): (r.get("density", 0.0, float) * 1000, num(r.get("unitCost"))) for r in cache["RESOURCE_DEFINITION"]}
    out = []
    for p, m, c, node, dry, cost in configs(cache, tree):
        mix = {x.get("name"): x.get("ratio", 0.0, float) for x in c.find("PROPELLANT")}
        isp, thrust = curve(c, "atmosphereCurve", 0), c.get("maxThrust", 0.0, float) * 1000
        if "ElectricCharge" not in mix or not isp or isp < 800 or not thrust:
            continue
        gas = {k: v for k, v in mix.items() if k != "ElectricCharge"}; per_l = sum(v * rd[k][0] for k, v in gas.items())
        out.append(types.SimpleNamespace(name=c.get("name"), node=node, tier=tree.tier(node), kg=dry, cost=cost, thrust=thrust, isp=isp,
                                         kw=thrust / (isp * G0) / per_l * mix["ElectricCharge"], fuel=sum(v * rd[k][1] for k, v in gas.items()) / per_l,
                                         rated=c.get("ratedBurnTime", 0.0, float) or 1e9))
    return out


def panels(cache, tree):
    """[(tier, kg per kW, funds per kW)] of every solar panel on the tree."""
    rows = [l.rstrip("\n").split("\t") for l in open(os.path.join(cw.tb.MAN, "part-capability-full.tsv"), encoding="utf-8")]
    ix = {k: i for i, k in enumerate(rows[0])}; cost = {p.get("name"): num(p.get("cost")) for p in cache["PART"]}
    out = []
    for r in rows[1:]:
        kw, rate = cw.tb.fnum(r[ix["solar_per_kg"]]), cw.tb.fnum(r[ix["solarRate"]])
        if r[ix["family"]] == "solar" and tree.part_node.get(r[0]) and kw and rate:
            out.append((tree.tier(tree.part_node[r[0]]), 1 / kw, cost.get(r[0], 0) / rate))
    return out


def electric_scorer(cache, tree):
    sun = panels(cache, tree); pick = {}
    for t in range(1, 17):
        have = [s for s in sun if s[0] <= t]
        pick[t] = sorted(have, key=lambda s: s[1])[:4] + sorted(have, key=lambda s: s[2])[:2]

    def score(e, job, tier):
        _, load, dv, yr, far = job
        ve = e.isp * G0; r = math.exp(dv / ve) - 1; best = None
        for n in (1, 2, 3, 4, 6, 8, 12):
            for _, kg_kw, f_kw in pick[tier]:
                fuel = r * (load + n * e.kg + n * e.kw * kg_kw * far) / (1 - r * .08)
                if fuel < 0 or fuel * ve / (n * e.thrust) > min(yr * YEAR, e.rated):
                    continue
                stack = load + n * e.kg + n * e.kw * kg_kw * far + fuel * 1.08
                cost = n * e.cost + n * e.kw * far * f_kw + fuel * e.fuel + stack * LEO_KG
                best = min(best or cost, cost)
        return best
    return score


# ---- attitude-thruster fuels ----
def thrusters(cache, tree):
    seen = {}
    for p, m, c, node, dry, cost in configs(cache, tree):
        if "RCS" in (m.get("type") or "") and c.get("IspV"):
            tech = tree.upg_node.get(f"RFUpgrade_{c.get('name')}")
            if tech:
                seen[c.get("name")] = types.SimpleNamespace(name=c.get("name"), node=tech, tier=tree.tier(tech), isp=c.get("IspV", 0.0, float) * 320, hp=True,
                                                            props=[(x.get("name"), x.get("ratio", 0.0, float)) for x in c.find("PROPELLANT")])
    return list(seen.values())


def thruster_scorer(cache, tree):
    shop = cw.Shop(cache, tree)

    def score(e, job, tier):
        tank = shop.per_kg(e, tier)
        return (math.exp(100 / (e.isp * G0)) - 1) * (1 + tank[0][0]) * 1000 if tank else None
    return score


def judge(tree, engines, jobs, score):
    """{node: (lead over everything else, job text, tier, engine, rival, jobs won by 15%)}"""
    memo, out = {}, {}

    def s(e, j, t):
        k = (id(e), j[:5] if isinstance(j[-1], (int, float)) else j[0], t)
        if k not in memo:
            memo[k] = score(e, j, t)
        return memo[k]
    for n in {e.node for e in engines}:
        best, won = None, 0
        for t in range(max(1, tree.tier(n)), tree.tier(n) + cw.LATER + 1):
            for j in jobs:
                rank = sorted(((v, e.name, e.node) for e in engines if e.tier <= t for v in [s(e, j, min(t, 16))] if v), key=lambda x: x[0])
                a = next((x for x in rank if x[2] == n), None); b = next((x for x in rank if x[2] != n), None)
                if a:
                    lead = b[0] / a[0] - 1 if b else 9.99; won += lead >= .15
                    if best is None or lead > best[0]:
                        best = (lead, j[0] if j[0] not in ("kick", "strap", "first", "upper") else j[1], t, a[1], b and b[1])
        if best:
            out[n] = best + (won,)
    return out


def walk():
    cache = cw.tb.parse_cache(cw.tb.CACHE); tree = cw.Tree()
    return tree, {"solid": judge(tree, solids(cache, tree), SOLID_JOBS, solid_score),
                  "jet": judge(tree, jets(cache, tree), JET_JOBS, jet_score),
                  "electric": judge(tree, electrics(cache, tree), ELECTRIC_JOBS, electric_scorer(cache, tree)),
                  "thruster": judge(tree, thrusters(cache, tree), [("fuel and tank", 0)], thruster_scorer(cache, tree))}


def main():
    tree, kinds = walk()
    for kind, rows in kinds.items():
        print(f"\n{kind}")
        for n, (lead, text, t, e, rival, won) in sorted(rows.items(), key=lambda x: (tree.tier(x[0]), x[0])):
            if n == "start" or (tree.kids[n] and "--all" not in sys.argv):
                continue
            v = "BY HAND" if n in BY_HAND else "EARNS IT" if lead >= .15 else "THIN" if lead >= -.10 / 1.10 else "POINTLESS"
            print(f"T{tree.tier(n):<2} {v:9} {tree.title(n)} [{n}] {tree.cost.get(n, 0):.0f} | {e}, {text} (T{t}): "
                  + (f"{lead:+.0%} vs {rival}" if rival else "the only one that can") + f" | {won} jobs won by 15%" + (f" | {BY_HAND[n]}" if n in BY_HAND else ""))


if __name__ == "__main__":
    main()
