#!/usr/bin/env python3
"""choice_walk -- walk the tree the way a player does and ask at every tier: is there a real choice here?

tier_defects.py compares one stat of one part family. It cannot see a case like KTDU-5A against AJ10 (2026-12-24):
the AJ10 has the better Isp, but it needs heavy tanks, its node leads nowhere, and so nobody ever picks it. This tool
judges engines by the JOB instead. For a set of missions it builds the best stage each engine can make with the tanks
of that tier (clusters allowed; enough starts, inside the rated burn, enough thrust), and compares the FUNDS PER
SUCCESSFUL FLIGHT: engines + tanks + the launch that lifts the stage, divided by the chance that it all works after
full flight data, as AXE always gives it. On long coasts, propellants that boil off are ruled out.

A first stage has a second question: how much does it carry when the launch pad is full? (jobs "pad-...", score 1 / tonnes)

The walk has one STOP for every tier and role (first stage, upper stage, leaving orbit, probe, crew ship) where new
engines arrive. A node is USEFUL there if it comes within 10% of the best a player can have at that tier.
  CHOICE       two or more new nodes are useful
  ONE ANSWER   several new nodes compete, only one is useful
  TRADE        the only useful node is a dead end, and a rival within 50% leads on: the best now, or the road ahead
  UPGRADE      only one new node, and it is useful
  NOTHING NEW  none is useful: something the player already has does it better
A node useful at no stop, from its own tier to two tiers later, has NO JOB. If other nodes hang behind it, it is a TOLL; if not, a TRAP.

Numbers come from the merged game data (ModuleManager.ConfigCache) and the tree. Calculated, not flown: no gravity
losses, no avionics. Engines that do another job are left out: solid motors, jets, electric drives, verniers, rocket-plane
and missile engines (NOT_JUDGED). Other part families get one simple check, SAME SHAPE: two nodes of the same price sell
the same kind of part, and the worse one is a dead end.

`--sure` repeats the walk under four other sets of assumptions (launch price halved and doubled,
no isogrid or balloon tanks, 15% instead of 10%) and marks what holds in all of them. `--node ID` explains one node, `--job KEY [--tier N]` ranks every engine for one job, `--tsv` writes
manifest/choice-walk.tsv. A job only counts from the tier at which the game starts asking for it (see JOBS). This is a REVIEW AID, never a build gate: a hit is a question for the tree's author.
"""
import argparse, collections, math, os, re, sys
if hasattr(sys.stdout, "reconfigure"):
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import tier_balance as tb

G0 = 9.80665
CLOSE = 1.10         # within 10% of the best counts as useful
PRACTICE = 10000.0   # TestFlight data: AXE always gives the maximum (AxeAlwaysMaxData.cs)
LEO_KG = 1.7         # funds to bring one kg to orbit: 661 funds per dry tonne (ECONOMY.md 14), 8% dry, 1/32 of liftoff
UPPER_KG = 0.19      # funds of first stage under each kg of upper stage, same source
# coast: 0 burns at once, 1 a few days in space, 2 months. Tier from which a propellant survives a few days.
KEEPS = {"LqdHydrogen": 10, "LqdFluorine": 10, "LqdOxygen": 7, "LqdMethane": 7}
LATER = 2            # a node may find its job this many tiers after it arrives
Job = collections.namedtuple("Job", "key role text payload dv starts twr maxn coast since deep")
JOBS = [
    Job("first-s",   "first stage", "under 8 t",                          8000, 3600, 1, 1.25, 12, 0, 1, 1),
    Job("first-m",   "first stage", "under 40 t",                        40000, 3600, 1, 1.25, 20, 0, 3, 1),
    Job("first-l",   "first stage", "under 200 t",                      200000, 3600, 1, 1.25, 30, 0, 5, 1),
    Job("first-xl",  "first stage", "under 700 t",                      700000, 3600, 1, 1.25, 33, 0, 7, 1),
    # A full launch pad (AxeFacilities.cfg). Here money is not the question: payload = the pad's limit in kg, and the
    # score is how much rocket the stage carries on top of it. The next pad costs 900,000 to 1,800,000 funds.
    Job("pad-500",   "first stage", "a full 500 t pad",                500000, 3600, 1, 1.25,  9, 0, 5, 1),
    Job("pad-1200",  "first stage", "a full 1,200 t pad",             1200000, 3600, 1, 1.25, 12, 0, 7, 1),
    Job("pad-3000",  "first stage", "a full 3,000 t pad",             3000000, 3600, 1, 1.25, 14, 0, 9, 1),
    Job("up-s",      "upper stage", "1 t to orbit",                       1000, 4500, 1, .60, 4, 0, 2, 1),
    Job("up-m",      "upper stage", "5 t to orbit",                       5000, 4500, 1, .60, 6, 0, 4, 1),
    Job("up-l",      "upper stage", "25 t to orbit",                     25000, 4500, 1, .60, 8, 0, 6, 1),
    Job("moon-s",    "leaving orbit", "150 kg to the Moon",                150, 3150, 1, .30, 6, 0, 3, 1),
    Job("moon-m",    "leaving orbit", "1.5 t to the Moon",                1500, 3150, 1, .30, 6, 0, 4, 1),
    Job("moon-l",    "leaving orbit", "20 t to the Moon, two burns",     20000, 3150, 2, .20, 6, 0, 7, 1),
    Job("moon-xl",   "leaving orbit", "45 t to the Moon, two burns",     45000, 3150, 2, .20, 6, 0, 8, 1),
    Job("moon-orb",  "probe", "350 kg to the Moon and into orbit",         350, 4050, 2, .15, 4, 1, 4, 1),
    Job("moon-land", "probe", "350 kg lunar landing stage",                350, 2700, 2, .35, 4, 1, 4, 1),
    Job("soft",      "probe", "350 kg soft touchdown, throttled",         350,  600, 2, .35, 4, 1, 4, .5),
    Job("many",      "probe", "350 kg, six burns",                         350, 2000, 6, .05, 4, 2, 5, 1),
    Job("planet-m",  "probe", "1.5 t into orbit at Mars or Venus",        1500, 2200, 3, .10, 4, 2, 5, 1),
    Job("land-crew", "crew ship", "12 t lunar lander",                   12000, 2300, 2, .35, 4, 1, 7, .5),
    Job("service",   "crew ship", "12 t, eight burns",                   12000, 1500, 8, .05, 4, 1, 7, 1),
    Job("oms",       "crew ship", "90 t, ten small burns",               90000,  300, 10, .05, 4, 1, 8, 1),
]
ROLES = ["first stage", "upper stage", "leaving orbit", "probe", "crew ship"]
Eng = collections.namedtuple("Eng", "part title config base node nodes tier science thrust isp sl mass hp ullage "
                             "ignitions pad low props rated ign lam cost")

# tank type -> what unlocks it (an upgrade or a node)
TANKS = {"Tank-Sep-Steel": "start", "Tank-Sep-Al": "met_weldedTank", "Tank-Sep-Al2": "met_stringerTankage",
         "Tank-Sep-AlCu": "met_aluminiumCopperTankage", "Tank-Sep-AlLi": "met_aluminiumLithiumTankage",
         "Tank-Sep-Stir": "met_stirWeldedTankage", "Tank-Iso-Al": "met_isogrid",
         "Tank-Iso-AlCu": "met_aluminiumCopperTankage", "Tank-Iso-AlLi": "met_aluminiumLithiumTankage",
         "Tank-Balloon-SteelAl": "str_balloonTank", "Tank-Balloon-SteelAlCu": "met_aluminiumCopperBalloonTank",
         "Tank-Balloon-SteelAlLi": "met_aluminiumLithiumTankage"}
NOT_JUDGED = re.compile(r"XLR11\b|XLR25|XLR99|XLR10|XLR35|S-?155|Stentor|LR101|Vernier|ORM-65|Aerobee|V.ronique|U-1250", re.I)
NOT_LIQUID = re.compile(r"Intake|Air$|HTPB|CTPB|PBAN|PUPE|PSPC|NGNC|PBAA|HNIW|SolidFuel|Xenon|Argon|Krypton|Lithium$", re.I)


class Tree:
    def __init__(self):
        _, self.nodes, self.part_node, self.upg_node = tb.load_tree()
        cfg = open(os.path.join(tb.ROOT, "GameData/RP-AXE/design/Tree/AxeTechTree.cfg"), encoding="utf-8").read()
        self.cost = {i: float(c) for i, c in re.findall(r"(?ms)id = (\S+).*?cost = (\S+)", cfg)}
        self.kids = collections.defaultdict(list)
        for n in self.nodes.values():
            for p in n.get("parents") or []:
                self.kids[p].append(n["id"])
        self._need, self._after = {}, {}

    def need(self, nid):
        """Every node a player must own to have this one, by the cheapest road."""
        if nid not in self._need:
            n = self.nodes.get(nid)
            self._need[nid] = frozenset([nid])
            if n:
                ps = [self.need(p) for p in n.get("parents") or []]
                if n.get("anyToUnlock") and ps:
                    ps = [min(ps, key=self.price)]
                self._need[nid] = frozenset([nid]).union(*ps)
        return self._need[nid]

    def price(self, ids):
        return sum(self.cost.get(i, 0) for i in ids)

    def after(self, nid):
        if nid not in self._after:
            s = set()
            for k in self.kids.get(nid, []):
                s |= {k} | self.after(k)
            self._after[nid] = s
        return self._after[nid]

    def tier(self, nid):
        return self.nodes[nid]["tier"] if nid in self.nodes else 0

    def title(self, nid):
        return self.nodes[nid]["title"] if nid in self.nodes else nid


def curve(node, name, at):
    """Value of a FloatCurve near `at`: the last key at or below it."""
    for c in node.walk():
        if c.kind == name:
            v = None
            for k in c.vals.get("key", []):
                b = k.split()
                if len(b) >= 2 and float(b[0]) <= at + 1e-6:
                    v = float(b[1])
            return v
    return None


def engines(cache, tree):
    out, skipped = [], collections.Counter()
    for p in cache["PART"]:
        name = p.get("name")
        home = tree.part_node.get(name)
        if not home:
            continue
        flight = collections.defaultdict(dict)
        for m in p.find("MODULE"):
            if not (m.get("name") or "").startswith("TestFlight"):
                continue
            for c in m.find("CONFIG"):
                k = c.get("configuration")
                if m.get("name") == "TestFlightFailure_IgnitionFail":
                    flight[k]["ign"] = curve(c, "baseIgnitionChance", PRACTICE)
                elif m.get("name") == "TestFlightReliability":
                    flight[k]["lam"] = curve(c, "reliabilityCurve", PRACTICE)
                elif m.get("name") == "TestFlightReliability_EngineCycle":
                    flight[k]["rated"] = c.get("ratedBurnTime", None, float)
        for m in p.find("MODULE"):
            if "EngineConfigs" not in (m.get("name") or ""):
                continue
            mass = m.get("origMass", None, float) or p.get("mass", 0.0, float)
            first = m.get("configuration")
            pad0 = (m.get("literalZeroIgnitions") or "").lower() == "true"   # 0 starts = launch clamps only
            for c in m.find("CONFIG"):
                props = [(x.get("name"), x.get("ratio", 0.0, float)) for x in c.find("PROPELLANT")]
                props = [(a, b) for a, b in props if a and a not in ("ElectricCharge", "EnrichedUranium") and b]
                isp, thrust = curve(c, "atmosphereCurve", 0), c.get("maxThrust", None, float)
                cname = c.get("name")
                if not props or any(NOT_LIQUID.search(a) for a, _ in props):
                    skipped["solid, jet or electric"] += 1; continue
                if NOT_JUDGED.search(f"{name} {p.get('title')} {cname}") or (thrust or 1) < .05:
                    skipped["does another job"] += 1; continue
                if not isp or not thrust or not mass:
                    skipped["no Isp, thrust or mass"] += 1; continue
                # nodes.yaml first, so a draft counts before KSP has merged it; a version that came with its part follows it
                tech = tree.upg_node.get(f"RFUpgrade_{cname}") or c.get("techRequired") or home
                if tech == p.get("TechRequired"):
                    tech = home
                if tech != "start" and tech not in tree.nodes:
                    skipped["version not in our tree"] += 1; continue
                f = flight.get(cname, {})
                if not f.get("rated") or not f.get("ign"):
                    skipped["no reliability data"] += 1; continue
                ids = tree.need(home) | tree.need(tech)
                late = max((home, tech), key=lambda i: (tree.tier(i), i == tech))
                yes = lambda k: (c.get(k) or "").lower() == "true"
                out.append(Eng(name, p.get("title") or name, cname, cname == first, late, (home, tech),
                               max(tree.tier(home), tree.tier(tech)), tree.price(ids), thrust, isp,
                               curve(c, "atmosphereCurve", 1) or 1.0, mass * 1000 * c.get("massMult", 1.0, float),
                               yes("pressureFed"), yes("ullage"), c.get("ignitions", 0, int), pad0 and c.get("ignitions") == "0",
                               (c.get("minThrust", None, float) or thrust) / thrust, props, f["rated"],
                               min(f["ign"], 1.0), f.get("lam") or 0.0,
                               (p.get("cost", 0.0, float) or 0.0) + (c.get("cost", 0.0, float) or 0.0)))
    return out, skipped


class Shop:
    """Tank weight per kg of propellant, for the best tank a player has at a tier."""
    def __init__(self, cache, tree):
        self.rho = {r.get("name"): r.get("density", 0.0, float) * 1000 for r in cache["RESOURCE_DEFINITION"]}
        self.defs = {}
        for d in cache["TANK_DEFINITION"]:
            n = d.get("name")
            base = n[:-3] if n and n.endswith("-HP") else n
            if base not in TANKS:
                continue
            pv = re.match(r"\s*([\d.eE+-]+)", d.get("basemass", "0"))
            use = (d.get("utilization", 0.0, float) or d.get("maxUtilization", 0.0, float) or 100.0) / 100.0
            bc = re.match(r"\s*([\d.eE+-]+)", d.get("baseCost", "0"))
            tanks = {t.get("name"): (t.get("mass", 0.0, float) * 1000, (t.get("utilization", 1.0, float) or 1.0),
                                     t.get("cost", 0.0, float)) for t in d.find("TANK")}
            self.defs[n] = (tree.tier(TANKS[base]), float(pv[1]) * 1000 / min(use, 1.0), tanks,
                            (d.get("highlyPressurized") or "").lower() == "true",
                            float(bc[1]) / min(use, 1.0) if bc else 0.0)
        self._memo = {}

    def per_kg(self, e, tier):
        """(kg, funds) of tank per kg of propellant, for every tank a player could use, lightest first."""
        key = (tuple(e.props), e.hp, tier)
        if key not in self._memo:
            kg = sum(r * self.rho.get(p, 0.0) for p, r in e.props)
            out = []
            for n, (t, wall, tanks, hp, cost) in self.defs.items():
                if t > tier or (e.hp and not hp) or not kg or any(p not in tanks for p, _ in e.props):
                    continue
                w = c = 0.0
                for p, r in e.props:
                    m, util, pc = tanks[p]
                    w += r / util * (wall + m)
                    c += r / util * (cost + pc) * 1.2
                out.append((w / kg, c / kg))
            self._memo[key] = sorted(out)
        return self._memo[key]


Build = collections.namedtuple("Build", "score kg n chance funds")


def build(e, job, tier, shop):
    """The best stage this engine can make for the job at this tier, or None."""
    if (e.ignitions and e.ignitions < job.starts) or (e.pad and job.role != "first stage"):
        return None
    if job.coast and any(p in KEEPS and (job.coast == 2 or tier < KEEPS[p]) for p, _ in e.props):
        return None
    if e.low > job.deep:
        return None
    first = job.role == "first stage"
    isp = .3 * e.sl + .7 * e.isp if first else e.isp
    thrust = e.thrust * e.sl / e.isp if first else e.thrust
    if isp < 50:
        return None
    r = math.exp(job.dv / (isp * G0)) - 1
    best = None
    for k, kc in shop.per_kg(e, tier):
        if 1 - r * k <= 0.02:
            continue
        for n in range(1, job.maxn + 1):
            settle = (10 + .004 * job.payload) * job.starts if e.ullage and not first else 0.0
            dry = job.payload + n * e.mass + settle
            prop = r * dry / (1 - r * k)
            stack = dry + prop * (1 + k)
            burn = prop / (n * e.thrust * 1000 / (e.isp * G0))
            if burn > e.rated + 3 or n * thrust * 1000 / (stack * G0) < job.twr:
                continue
            chance = (e.ign ** job.starts * math.exp(-e.lam * (burn + 4.7 * job.starts))) ** n
            lift = 0.0 if first else UPPER_KG if job.role == "upper stage" else LEO_KG
            funds = n * e.cost + prop * kc + stack * lift
            if best is None or funds / max(chance, .01) < best.score:
                best = Build(funds / max(chance, .01), stack, n, chance, funds)
    return best


def fill_pad(e, job, tier, shop):
    """The most this first stage carries when the whole rocket weighs what the pad allows. Score: 1 / tonnes carried."""
    lo, hi, best = 0.0, float(job.payload), None
    for _ in range(12):
        mid = (lo + hi) / 2
        b = build(e, job._replace(payload=mid), tier, shop)
        if b and b.kg <= job.payload:
            lo, best = mid, b
        else:
            hi = mid
    return best and best._replace(score=1000 / lo)


def label(e):
    """Short name a player recognises: the version, with the engine's name in front when the version alone is cryptic."""
    t = re.sub(r"\s*\(.*?\)|[ -]*(Series|Vacuum Engine|Engine|Atomic Rocket Motor)\b.*", "", e.title).split(" ")[0]
    flat = lambda x: re.sub(r"[^a-z0-9]", "", x.lower())
    if any(flat(e.config).startswith(flat(x)[:4]) for x in t.split("/") if x):
        return e.config
    return f"{t} {e.config}"


class Walk:
    def __init__(self):
        self.tree = Tree()
        cache = tb.parse_cache(tb.CACHE)
        self.eng, self.skipped = engines(cache, self.tree)
        self.shop = Shop(cache, self.tree)
        self.top = max(e.tier for e in self.eng)
        self.memo = {}

    def score(self, e, job, tier):
        key = (e.part, e.config, job.key, tier)
        if key not in self.memo:
            self.memo[key] = (fill_pad if job.key.startswith("pad") else build)(e, job, tier, self.shop)
        return self.memo[key]

    def leaders(self, job, tier):
        """Every engine that can do the job by this tier, best first: [(Build, Eng)]."""
        key = (job.key, tier)
        if tier < job.since:
            return []
        if key not in self.memo:
            self.memo[key] = sorted(((b, e) for e in self.eng if e.tier <= tier for b in [self.score(e, job, tier)] if b),
                                    key=lambda x: x[0].score)
        return self.memo[key]

    def stops(self):
        """[(tier, role, verdict, {node: {job key: (gap, Build, Eng)}}, useful nodes, {job key: best Eng})]"""
        out = []
        for t in range(1, self.top + 1):
            for role in ROLES:
                new, best = collections.defaultdict(dict), {}
                for j in (j for j in JOBS if j.role == role):
                    rank = self.leaders(j, t)
                    if not rank:
                        continue
                    best[j.key] = rank[0][1]
                    for b, e in rank:
                        if e.tier == t and j.key not in new[e.node]:
                            new[e.node][j.key] = (b.score / rank[0][0].score - 1, b, e)
                new = {k: v for k, v in new.items() if v}
                if not new:
                    continue
                useful = [n for n, v in new.items() if min(g for g, _, _ in v.values()) <= CLOSE - 1]
                verdict = ("CHOICE" if len(useful) > 1 else "NOTHING NEW" if not useful else
                           "ONE ANSWER" if len(new) > 1 else "UPGRADE")
                if verdict == "ONE ANSWER" and not self.tree.after(useful[0]) and any(
                        self.tree.after(n) and min(g for g, _, _ in v.values()) <= .5 for n, v in new.items() if n != useful[0]):
                    verdict = "TRADE"
                out.append((t, role, verdict, new, useful, best))
        return out

    def no_job(self):
        """{node: closest miss (gap, job key, tier, Build, Eng, the engine that beats it)} for nodes that never help."""
        by = collections.defaultdict(list)
        for e in self.eng:
            by[e.node].append(e)
        out = {}
        for n, es in by.items():
            near = None
            for t in range(max(es[0].tier, 1), min(es[0].tier + LATER, self.top) + 1):
                for j in JOBS:
                    rank = self.leaders(j, t)
                    for e in es if rank else []:
                        b = self.score(e, j, t)
                        g = b.score / rank[0][0].score - 1 if b else None
                        if b and (near is None or g < near[0]):
                            near = (g, j.key, t, b, e, rank[0][1])
            if near is None or near[0] > CLOSE - 1:
                out[n] = near
        return out

    def extras(self, n):
        """How many things on the node are not judged engines."""
        d = self.tree.nodes.get(n, {})
        here = {e.part for e in self.eng if n in e.nodes}; cfg = {e.config for e in self.eng}
        return len(set(d.get("parts") or []) - here) + len([u for u in d.get("upgrades") or [] if u[10:] not in cfg]) + len(d.get("grants") or [])

    def reign(self):
        """[(job, first tier, last tier, engine)] -- how long the best engine for a job stays the best."""
        out = []
        for j in JOBS:
            run = None
            for t in range(1, self.top + 1):
                rank = self.leaders(j, t)
                if not rank:
                    continue
                e = rank[0][1]
                other = next((b.score for b, o in rank if o.part != e.part), None)
                far = other is None or other / rank[0][0].score > CLOSE
                if run and run[3].part == e.part:
                    run = (j, run[1], t, run[3], run[4] + [far])
                else:
                    if run:
                        out.append(run)
                    run = (j, t, t, e, [far])
            if run:
                out.append(run)
        return [r for r in out if r[2] - r[1] >= 2 and all(r[4])]


AXES = {"solar": "solar_per_kg", "rtg": "gen_per_kg", "battery": "ec_per_kg", "reaction_wheel": "torque_per_kg",
        "radiator": "rad_per_kg", "parachute": "chute_per_kg", "antenna": "antGain", "heatshield": "maxTemp",
        "engine_airbreathing": "twr", "engine_electric": "ispVac", "rcs": "ispVac"}


def same_shape(tree):
    """The KTDU/AJ10 shape in part families one number can judge (tier_balance.py's metrics)."""
    rows = [l.rstrip("\n").split("\t") for l in open(os.path.join(tb.MAN, "part-capability-full.tsv"), encoding="utf-8")]
    ix = {k: i for i, k in enumerate(rows[0])}
    best = {}
    for r in rows[1:]:
        fam, n = r[ix["family"]], tree.part_node.get(r[0])
        ax = AXES.get(fam)
        v = tb.fnum(r[ix[ax]]) if ax and n and len(r) > ix[ax] else None
        if v:
            best[(fam, n)] = max(v, best.get((fam, n), 0))
    out = []
    for (fam, x), vx in best.items():
        for (f2, y), vy in best.items():
            if f2 == fam and x != y and tree.tier(x) == tree.tier(y) >= 4 and vx > 1.1 * vy and not tree.after(y):
                if len(tree.nodes[y].get("upgrades") or []) == 0:
                    out.append((tree.tier(x), fam, AXES[fam], x, vx, y, vy))
    return sorted(out)


OTHER = [("launches cost half", {"LEO_KG": .85, "UPPER_KG": .095}), ("launches cost double", {"LEO_KG": 3.4, "UPPER_KG": .38}),
         ("plain tanks only", {"TANKS": {k: v for k, v in TANKS.items() if "-Sep-" in k}}), ("useful means within 15%", {"CLOSE": 1.15})]


def one_other(change):
    globals().update(change)
    w = Walk()
    return set(w.no_job()), {(t, r, u[0]) for t, r, v, _, u, _ in w.stops() if v == "ONE ANSWER"}


def sure():
    """(no-job nodes, one-answer stops) that hold under every set of assumptions in OTHER. Three at a time."""
    from concurrent.futures import ProcessPoolExecutor
    with ProcessPoolExecutor(3) as pool:
        runs = list(pool.map(one_other, [c for _, c in OTHER]))
    return set.intersection(*(r[0] for r in runs)), set.intersection(*(r[1] for r in runs))


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--node"); ap.add_argument("--job"); ap.add_argument("--tier", type=int)
    ap.add_argument("--sure", action="store_true"); ap.add_argument("--tsv", action="store_true")
    a = ap.parse_args()
    w = Walk(); T = w.tree; J = {j.key: j for j in JOBS}
    if a.node:
        for e in sorted((e for e in w.eng if a.node in e.nodes), key=lambda e: (e.tier, e.config)):
            t = a.tier or e.tier
            print(f"\n{label(e)}  T{e.tier}  {e.science:.0f} science in all  {e.thrust:g} kN  Isp {e.isp:g}  {e.mass:.0f} kg  "
                  f"{e.cost:.0f} funds  starts {'pad only' if e.pad else e.ignitions or 'any'}  burn {e.rated:g} s"
                  f"{'  high-pressure tanks' if e.hp else ''}{'  settling' if e.ullage else ''}")
            for j in JOBS:
                b = w.score(e, j, t)
                if b and w.leaders(j, t):
                    lead = w.leaders(j, t)[0]; g = b.score / lead[0].score - 1
                    print(f"   {'useful' if g <= CLOSE - 1 else '':<7}{j.role + ', ' + j.text:<52}{b.kg:>9,.0f} kg x{b.n:<2} works "
                          f"{b.chance:.0%}  {b.score:>9,.0f} funds" + (f"  {g:+.0%} vs {label(lead[1])}" if g > 0 else "  best"))
        return
    if a.job:
        for b, e in w.leaders(J[a.job], a.tier or w.top)[:25]:
            print(f"{b.score:>10,.0f} funds  {b.kg:>9,.0f} kg x{b.n:<2} works {b.chance:.0%}  T{e.tier:<2} {e.science:>5.0f} sci  {label(e)}  [{e.node}]")
        return
    stops = w.stops(); nj = w.no_job()
    firm, firm_stops = sure() if a.sure else (set(), set())
    print(f"{len(w.eng)} engine versions judged on {len(JOBS)} jobs; left out: {dict(w.skipped)}")
    print("stops:", dict(collections.Counter(s[2] for s in stops)))
    for t, role, verdict, new, useful, best in stops:
        if verdict in ("UPGRADE",):
            continue
        print(f"\nT{t} {role}: {verdict}" + ("  SURE" if verdict == "ONE ANSWER" and (t, role, useful[0]) in firm_stops else ""))
        for n in sorted(new, key=lambda n: min(g for g, _, _ in new[n].values())):
            v = new[n]; jk, (g, b, e) = min(v.items(), key=lambda kv: kv[1][0])
            print(f"   {'+' if n in useful else '-'} {T.title(n)} [{n}] leads to {len(T.after(n))}: {label(e)}, {J[jk].text}: "
                  + ("best" if g <= 0 else f"{g:+.0%} vs {label(best[jk])} (T{best[jk].tier})"))
    print("\n=== NODES WITH NO JOB (29 science or more)")
    for n, m in sorted(nj.items(), key=lambda kv: (T.tier(kv[0]), kv[0])):
        if T.cost.get(n, 0) < 29:
            continue
        print(f" {'SURE' if n in firm else '    '} T{T.tier(n)} {'TOLL' if T.after(n) else 'TRAP'} {T.title(n)} [{n}] cost {T.cost.get(n, 0):.0f}, {w.extras(n)} other things, leads to {len(T.after(n))}: "
              + ("its engines fit no job" if not m else f"{label(m[4])}, {J[m[1]].role} {J[m[1]].text}: {m[0]:+.0%} vs {label(m[5])} (T{m[5].tier})"))
    print("\n=== SAME SHAPE IN OTHER PARTS: same price, same kind of part, the worse one is a dead end")
    for t, fam, axis, x, vx, y, vy in same_shape(T):
        print(f" T{t} {fam}: {T.title(x)} [{x}] {vx:.3g} beats {T.title(y)} [{y}] {vy:.3g} ({axis})")
    print("\n=== THE SAME ANSWER FOR 3 TIERS OR MORE")
    for j, t, u, e, _ in w.reign():
        print(f" T{t}-T{u} {j.role}, {j.text}: {label(e)} [{e.node}]")
    if a.tsv:
        out = os.path.join(tb.MAN, "choice-walk.tsv")
        with open(out, "w", encoding="utf-8", newline="\n") as f:
            f.write("tier\trole\tverdict\tnode\tuseful\tleads_to\tjob\tengine\tgap_pct\tbest_engine\n")
            for t, role, verdict, new, useful, best in stops:
                for n, v in sorted(new.items()):
                    for jk, (g, b, e) in v.items():
                        f.write(f"{t}\t{role}\t{verdict}\t{n}\t{int(n in useful)}\t{len(T.after(n))}\t{jk}\t{label(e)}\t{g * 100:.0f}\t{label(best[jk])}\n")
        print("wrote", out)


if __name__ == "__main__":
    main()
