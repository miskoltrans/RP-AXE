#!/usr/bin/env python3
"""tier_defects — balance detectors over the capability model in tools/tier_balance.py.

Everything here is VERIFIED AGAINST NUMBERS, never against names. A group of parts or
upgrades is only treated as a LADDER (rungs that supersede each other) once the data says
one rung actually beats another; sibling variants that merely share a name prefix
(RD-855 vs RD-856 are different engines, PT6A-21 vs PT6A-42 are power ratings) are
side-grades and are left alone.

Ladder sources, all ground-truthed:
  A. engine CONFIGs      -- manifest/engine-stats.tsv (thrust + Isp per config) joined to
                            the `RFUpgrade_<config>` node placement.
  B. levelled upgrades   -- PARTUPGRADEs whose own description says "Level N" / TL-numbered
                            ladders (tank/battery/fairing/MLI/solar/comms/RCS/solids).
  C. science instruments -- Kerbalism `Configure` SETUPs (`tech = <AXE node>`), payoff read
                            from the experiment's scienceCap.
  D. parts in a family   -- intensive metrics, compared only within a scale class.
  E. engines across parts-- every engine of one propellant class + role, by Isp (AHEAD).

Detectors:
  SUPERSEDED  a strictly better rung unlocks EARLIER or on the SAME node -- the worse rung is
              dead on arrival (nobody will ever build it)
  COLLAPSE    2+ rungs of a monotone ladder unlock on one node -- a generation is skipped
  FLAT        2+ rungs land on the same TIER via different nodes
  COMPRESSED  the whole ladder spans fewer tiers than it has rungs to spend
  GAP         a ladder rung sits >=4 tiers above the previous one
  DOMINATED   part B beats part A on every intensive axis, same scale class, same node
  DEADONARR   as DOMINATED but B unlocks at a strictly earlier tier
  AHEAD       an engine beats every other engine of its kind at its tier by >=5% and nothing
              else of that kind catches up for >=2 tiers -- it makes the next tiers' engines dead

Usage: python tools/tier_defects.py [--section NAME] [--json]
"""
import io, os, re, sys, json, collections
if hasattr(sys.stdout, "reconfigure"):
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import tier_balance as tb

MAN = tb.MAN
ROOT_GD = os.path.join(tb.ROOT, "GameData")
F = collections.namedtuple("F", "kind group detail source severity")


# --------------------------------------------------------------- ladder source A
def engine_config_ladders(nodes, upg_node):
    """Per engine PART, its RealFuels CONFIGs ordered by measured capability."""
    rows = collections.defaultdict(list)
    path = os.path.join(MAN, "engine-stats.tsv")
    with open(path, encoding="utf-8") as f:
        hdr = f.readline().rstrip("\n").split("\t")
        ix = {k: i for i, k in enumerate(hdr)}
        for ln in f:
            c = ln.rstrip("\n").split("\t")
            if len(c) < len(hdr):
                continue
            part = c[ix["part"]]
            cfg = c[ix["config"]]
            def num(k):
                try:
                    return float(c[ix[k]])
                except (ValueError, KeyError):
                    return None
            rows[part].append({
                "part": part, "config": cfg, "title": c[ix["title"]],
                "is_base": c[ix["is_base"]] == "base",
                "thrust": num("maxThrust_kN"), "isp": num("ispVac"), "ispSL": num("ispSL"),
                "minThrust": num("minThrust_kN"), "massMult": num("massMult"),
                "prop": c[ix["propellants"]], "ignitions": num("ignitions"),
                "burn": num("ratedBurnTime"),
            })
    # join to placement
    out = {}
    for part, cfgs in rows.items():
        for r in cfgs:
            up = "RFUpgrade_" + r["config"]
            node = upg_node.get(up)
            if node is None and r["is_base"]:
                node = None          # base config rides the part itself
            r["upgrade"] = up
            r["node"] = node
            r["tier"] = nodes[node]["tier"] if node in nodes else None
        out[part] = cfgs
    return out


def engine_defects(ladders, part_node, nodes):
    """A config is DOMINATED when another config of the SAME engine on the SAME propellant
    has >= thrust and >= Isp (one of them >=3% better)."""
    out = []
    for part, cfgs in sorted(ladders.items()):
        placed = [c for c in cfgs if c["tier"] is not None]
        if len(placed) < 2:
            continue
        # the base config unlocks with the part
        base_tier = None
        pn = part_node.get(part)
        if pn in nodes:
            base_tier = nodes[pn]["tier"]
        for c in cfgs:
            if c["is_base"] and c["tier"] is None:
                c["tier"], c["node"] = base_tier, pn
        pool = [c for c in cfgs if c["tier"] is not None and c["thrust"] and c["isp"]]
        for a in pool:
            for b in pool:
                if a is b or a["prop"] != b["prop"]:
                    continue
                # An engine config is only DEAD if it loses on every axis a builder actually picks
                # between. Thrust and vacuum Isp alone flag 26 pairs; 21 of those are side-grades
                # trading performance for burn time, restarts, throttle depth or engine mass.
                # Requiring all of them drops it to 5.
                #   ispSL   -- RL10A-5 is a sea-level engine: 368 s vac but far better at 1 atm.
                #   burn    -- a shorter-burning uprate is not a free upgrade for an upper stage.
                #   massMult-- a heavier config at equal thrust is worse, not better.
                #   ignitions/throttle -- restart count and how deep it throttles are capabilities.
                # `ignitions` is only compared when BOTH are positive: RealFuels writes 0 on
                # ground-start boosters and the meaning is ambiguous, so 0 is treated as unknown.
                asl, bsl = a["ispSL"] or 0.0, b["ispSL"] or 0.0
                if not (b["thrust"] >= a["thrust"] * 0.999 and b["isp"] >= a["isp"] * 0.999
                        and bsl >= asl * 0.999):
                    continue
                if a["burn"] and b["burn"] and b["burn"] < a["burn"] * 0.999:
                    continue
                # A BLANK massMult means 1.0, not "unknown" -- skipping the test when one side is
                # blank let SPT-100M (28% heavier than SPT-100B) and DS4G-50-hi (2.25x heavier than
                # DS4G-25-mid) read as free upgrades.
                if (b["massMult"] or 1.0) > (a["massMult"] or 1.0) * 1.001:
                    continue
                ai, bi = a["ignitions"], b["ignitions"]
                if ai and bi and ai > 0 and bi > 0 and bi < ai:
                    continue
                if a["minThrust"] and b["minThrust"] and a["thrust"] and b["thrust"]:
                    if (b["minThrust"] / b["thrust"]) > (a["minThrust"] / a["thrust"]) * 1.001:
                        continue
                better = (b["thrust"] >= a["thrust"] * 1.03 or b["isp"] >= a["isp"] * 1.03)
                if not better:
                    continue
                if b["tier"] < a["tier"]:
                    out.append(F("SUPERSEDED", part,
                                 f"config `{a['config']}` (T{a['tier']} {a['node']}) is beaten by "
                                 f"`{b['config']}` (T{b['tier']} {b['node']}) which unlocks EARLIER — "
                                 f"{a['thrust']:.0f}kN/{a['isp']:.0f}s vs {b['thrust']:.0f}kN/{b['isp']:.0f}s",
                                 "engine-config", 1))
                elif b["tier"] == a["tier"] and b["node"] == a["node"]:
                    out.append(F("COLLAPSE", part,
                                 f"configs `{a['config']}` and `{b['config']}` both unlock on `{a['node']}` "
                                 f"(T{a['tier']}) — {a['thrust']:.0f}kN/{a['isp']:.0f}s vs "
                                 f"{b['thrust']:.0f}kN/{b['isp']:.0f}s, the weaker is instantly obsolete",
                                 "engine-config", 2))
    # de-dup symmetric noise: keep worst-offender per (group, kind, pair)
    seen = set(); ded = []
    for f in out:
        k = (f.kind, f.group, tuple(sorted(re.findall(r"`([^`]+)`", f.detail))))
        if k in seen:
            continue
        seen.add(k)
        ded.append(f)
    return ded



def referenced_upgrades(cache):
    """Every PARTUPGRADE name a module actually consumes, from its UPGRADES block.

    A PARTUPGRADE can be defined and never referenced -- `solarTL0` is declared by ROSolar but
    ModuleROSolar only consumes solarTL1-solarTL10, so TL0 is an inert baseline marker that buys
    nothing. Counting it as a rung made the solar ladder look doubled at its first node.
    """
    out = set()
    for p in cache["PART"]:
        for n in p.walk():
            if n.kind == "UPGRADE":
                nm = n.get("name__") or n.get("name")
                if nm:
                    out.add(nm)
    return out


# --------------------------------------------------------------- ladder source B
LEVEL_RE = re.compile(r"level\s+(I{1,3}V?|VI{0,3}|IX|X|\d+)\b", re.I)
ROMAN = {"I": 1, "II": 2, "III": 3, "IV": 4, "V": 5, "VI": 6, "VII": 7, "VIII": 8, "IX": 9, "X": 10}
TL_RE = re.compile(r"^(.*?(?:TL|tltech|Upgrade))[-_]?(\d+)$")


def level_ladders(cache, nodes, upg_node):
    """Only groups the DATA calls a level ladder: an explicit 'Level N' in the upgrade's own
    text, or a TL-numbered family."""
    recs = []
    for u in cache["PARTUPGRADE"]:
        nm = u.get("name")
        if not nm:
            continue
        node = upg_node.get(nm) or u.get("techRequired")
        tier = nodes[node]["tier"] if node in nodes else None
        blob = " ".join([u.get("basicInfo", ""), u.get("description", ""), u.get("title", "")])
        lvl = None
        m = LEVEL_RE.search(blob)
        if m:
            g = m.group(1)
            lvl = ROMAN.get(g.upper(), None) or (int(g) if g.isdigit() else None)
        # family = the name with its rung stripped. TL-style names (`solarTL7`, `commsTL10`)
        # have no separator before the number, so try that shape FIRST -- stripping only
        # separator-prefixed rungs would leave every TL upgrade in a family of its own.
        fam = None
        m2 = TL_RE.match(nm)
        if m2:
            fam = m2.group(1)
            if lvl is None:
                lvl = int(m2.group(2))
        elif re.search(r"[-_ ](I{1,3}V?|VI{0,3}|IX|X)$", nm):
            # A trailing ROMAN numeral is a ladder marker essentially always (unlike a bare digit,
            # which collides with model numbers: RD-855 is an engine, not rung 855). PFTech-Fairing-I
            # ..VI names its rungs by material generation and never writes "Level N".
            mr = re.search(r"^(.*)[-_ ](I{1,3}V?|VI{0,3}|IX|X)$", nm)
            fam, lvl = mr.group(1), ROMAN[mr.group(2)]
        elif lvl is not None:
            fam = re.sub(r"[-_ ](I{1,3}V?|VI{0,3}|IX|X|\d+)$", "", nm)
            if fam == nm:
                fam = re.sub(r"\d+$", "", nm) or None
        if fam and lvl is not None:
            recs.append({"name": nm, "fam": fam, "lvl": lvl, "node": node, "tier": tier,
                         "title": u.get("title", ""), "info": u.get("basicInfo", "")})
    # Drop rungs no module consumes -- but only when SIBLINGS in the same family are consumed, so a
    # ladder whose mechanism is something other than a module UPGRADES block is never silently lost.
    ref = referenced_upgrades(cache)
    g = collections.defaultdict(list)
    for r in recs:
        g[r["fam"]].append(r)
    for fam, v in g.items():
        if any(r["name"] in ref for r in v):
            live = [r for r in v if r["name"] in ref]
            if live:
                g[fam] = live
    return {k: sorted(v, key=lambda r: r["lvl"]) for k, v in g.items() if len(v) >= 2}


def level_defects(ladders):
    out = []
    for fam, rungs in sorted(ladders.items()):
        placed = [r for r in rungs if r["tier"] is not None]
        if len(placed) < 2:
            continue
        bynode = collections.defaultdict(list)
        bytier = collections.defaultdict(list)
        for r in placed:
            bynode[r["node"]].append(r["lvl"])
            bytier[r["tier"]].append(r["lvl"])
        for node, lv in sorted(bynode.items()):
            if len(lv) > 1:
                t = next(r["tier"] for r in placed if r["node"] == node)
                out.append(F("COLLAPSE", fam,
                             f"levels {sorted(lv)} all unlock on `{node}` (T{t}) — "
                             f"{len(lv)-1} generation(s) skipped", "level-ladder", 2))
        for t, lv in sorted(bytier.items()):
            nodeset = {r["node"] for r in placed if r["tier"] == t}
            if len(lv) > 1 and len(nodeset) > 1:
                out.append(F("FLAT", fam, f"levels {sorted(lv)} all land on tier T{t} "
                             f"({', '.join(sorted(nodeset))})", "level-ladder", 3))
        seq = [(r["lvl"], r["tier"], r["node"]) for r in placed]
        for (l1, t1, n1), (l2, t2, n2) in zip(seq, seq[1:]):
            if t2 < t1:
                out.append(F("SUPERSEDED", fam,
                             f"level {l1} is gated at T{t1} (`{n1}`) but level {l2} is already "
                             f"available at T{t2} (`{n2}`) — level {l1} is dead on arrival",
                             "level-ladder", 1))
            elif t2 - t1 >= 4:
                out.append(F("GAP", fam, f"level {l1} (T{t1}) -> level {l2} (T{t2}): {t2-t1} tiers "
                             f"with no progress in this family", "level-ladder", 4))
        tiers = [r["tier"] for r in placed]
        span = max(tiers) - min(tiers)
        if len(placed) >= 3 and span < (len(placed) - 1) / 2.0:
            out.append(F("COMPRESSED", fam, f"{len(placed)} levels span only {span} tier(s) "
                         f"(T{min(tiers)}-T{max(tiers)})", "level-ladder", 3))
    return out


# --------------------------------------------------------------- ladder source C
def science_ladder(cache, nodes):
    auth = authored_setup_techs()
    sci = {}
    for e in cache["EXPERIMENT_DEFINITION"]:
        eid = e.get("id")
        if eid:
            sci[eid] = (e.get("scienceCap", 0.0, float) or 0.0,
                        e.get("baseValue", 0.0, float) or 0.0,
                        e.get("dataScale", 0.0, float) or 0.0)
    out = {}
    for p in cache["PART"]:
        for m in p.find("MODULE"):
            if m.get("name") != "Configure":
                continue
            for s in m.find("SETUP"):
                nm = s.get("name")
                tech = auth.get(nm or "", s.get("tech"))
                if not nm or not tech or nm.startswith("None"):
                    continue
                exp = None
                for k in s.kids:
                    if k.get("type") == "Experiment":
                        exp = k.get("id_value")
                cap, base, ds = sci.get(exp, (0.0, 0.0, 0.0))
                if nm not in out:
                    out[nm] = {"setup": nm, "tech": tech,
                               "tier": nodes[tech]["tier"] if tech in nodes else None,
                               "exp": exp, "cap": cap, "base": base, "data": ds,
                               "cost": s.get("cost", 0.0, float) or 0.0,
                               "mass": s.get("mass", 0.0, float) or 0.0}
    return out


def science_defects(sci):
    """Group by instrument family = setup name minus trailing generation number."""
    g = collections.defaultdict(list)
    for r in sci.values():
        m = re.match(r"^(.*?)\s*(\d+)$", r["setup"])
        if m:
            g[m.group(1).strip()].append((int(m.group(2)), r))
        else:
            g[r["setup"]].append((1, r))
    out = []
    for fam, rungs in sorted(g.items()):
        rungs = sorted(r for r in rungs if r[1]["tier"] is not None)
        if len(rungs) < 2:
            continue
        bynode = collections.defaultdict(list)
        for lvl, r in rungs:
            bynode[r["tech"]].append((lvl, r["cap"]))
        for node, lv in sorted(bynode.items()):
            if len(lv) > 1:
                t = next(r["tier"] for _, r in rungs if r["tech"] == node)
                caps = ", ".join(f"gen{l} cap={c:.0f}" for l, c in sorted(lv))
                out.append(F("COLLAPSE", fam,
                             f"generations {sorted(l for l, _ in lv)} all unlock on `{node}` (T{t}) "
                             f"— {caps}; the weaker one is obsolete the moment you buy the node",
                             "science-instrument", 2))
        for (l1, a), (l2, b) in zip(rungs, rungs[1:]):
            if b["tier"] < a["tier"] and b["cap"] >= a["cap"]:
                out.append(F("SUPERSEDED", fam,
                             f"gen{l1} gated at T{a['tier']} (`{a['tech']}`, cap={a['cap']:.0f}) but "
                             f"gen{l2} already available at T{b['tier']} (`{b['tech']}`, cap={b['cap']:.0f})",
                             "science-instrument", 1))
            elif b["tier"] - a["tier"] >= 4:
                out.append(F("GAP", fam, f"gen{l1} (T{a['tier']}) -> gen{l2} (T{b['tier']}): "
                             f"{b['tier']-a['tier']} tiers with no new instrument in this family",
                             "science-instrument", 4))
        tiers = [r["tier"] for _, r in rungs]
        if len(rungs) >= 3 and max(tiers) - min(tiers) < (len(rungs) - 1) / 2.0:
            out.append(F("COMPRESSED", fam, f"{len(rungs)} generations span only "
                         f"{max(tiers)-min(tiers)} tier(s) (T{min(tiers)}-T{max(tiers)})",
                         "science-instrument", 3))
    return out




CONFLICTS = []


def authored_setup_techs():
    """{setup name -> tech} straight from the AUTHORED Configure cfgs.

    The live cache is only as fresh as the last KSP run, so a slot gate edited in
    design/Science/*.cfg does not show up there until the game is launched again. Same rule
    the placement join already follows: when source and cache disagree, SOURCE WINS.
    """
    import glob
    out = {}
    for f in glob.glob(os.path.join(ROOT_GD, "**", "*.cfg"), recursive=True):
        try:
            txt = io.open(f, encoding="utf-8", errors="replace").read()
        except OSError:
            continue
        if "SETUP" not in txt:
            continue
        for blk in re.findall(r"SETUP\s*\{(.*?)\n\s*\}", txt, re.S):
            nm = re.search(r"^\s*name\s*=\s*(.+?)\s*$", blk, re.M)
            tc = re.search(r"^\s*tech\s*=\s*(\S+)", blk, re.M)
            if nm and tc:
                key = nm.group(1)
                prev = out.get(key)
                if prev and prev[0] != tc.group(1):
                    # The slot list is DUPLICATED across Configure.cfg and US2.cfg. Editing one and
                    # not the other silently leaves the old gate live on every Universal Storage
                    # wedge -- exactly the silent-string-divergence family in docs/BUG-CLASSES.md.
                    rec = (key, prev[1], prev[0], os.path.basename(f), tc.group(1))
                    if rec not in CONFLICTS:
                        CONFLICTS.append(rec)
                out[key] = (tc.group(1), os.path.basename(f))
    return {k: v[0] for k, v in out.items()}


# --------------------------------------------------------------- ladder source C2
def instrument_reachability(cache, nodes, part_node, authored=None):
    """EARLIEST tier at which each experiment can actually be run, by ANY route.

    There are two gates, and checking only one is how a leak hides:
      1. a Kerbalism `Configure` SETUP with `tech = <node>`  -- the multi-slot instrument hosts;
      2. a BARE `Experiment` module on a dedicated instrument part, with no Configure wrapping it
         -- then the PART's own node is the gate, and the tech ladder has no say at all.
    `USFluidSpectroWedge` sits at T4 carrying all four mass-spectrometer experiments and is
    perfectly correct, because route 1 gates each slot; `RO-AdvancedImager` carries one bare
    experiment and so leaks its generation onto whatever node the part happens to live on.
    """
    authored = authored if authored is not None else authored_setup_techs()
    out = collections.defaultdict(list)
    for p in cache["PART"]:
        nm = p.get("name")
        node = part_node.get(nm)
        tier = nodes[node]["tier"] if node in nodes else None
        configured = set()
        for m in p.find("MODULE"):
            if m.get("name") != "Configure":
                continue
            for st in m.find("SETUP"):
                e = next((k.get("id_value") for k in st.kids if k.get("type") == "Experiment"), None)
                tech = authored.get(st.get("name") or "", st.get("tech"))
                if e and tech not in tb.SCAFFOLD:
                    configured.add(e)
                    if tech:
                        t2 = nodes[tech]["tier"] if tech in nodes else None
                        if t2 is not None:
                            out[e].append((t2, tech, "slot:" + (st.get("name") or ""), nm))
        for m in p.find("MODULE"):
            if m.get("name") == "Experiment":
                e = m.get("experiment_id")
                if e and e not in configured and tier is not None and node not in tb.SCAFFOLD:
                    # A bare module on a part that ALSO has a Configure block is RP-1's WELDED
                    # convention: boom magnetometers and plasma-wave antennas physically integral
                    # to a spacecraft are attached directly instead of being swappable slots.
                    # 18 of 29 historic buses do this. Not a gate leak -- the instrument is usable
                    # only by flying that bus, so the dedicated part keeps its job.
                    kind = "welded" if configured else "part"
                    out[e].append((tier, node, kind, nm))
    return {e: sorted(v) for e, v in out.items()}


def instrument_defects(cache, nodes, part_node):
    sci = {}
    for e in cache["EXPERIMENT_DEFINITION"]:
        eid = e.get("id")
        if eid:
            sci[eid] = e.get("scienceCap", 0.0, float) or 0.0
    reach = instrument_reachability(cache, nodes, part_node)
    fams = collections.defaultdict(list)
    for e, routes in reach.items():
        m = re.match(r"^(.*?)(\d+)$", e)
        if not m or not routes:
            continue
        fams[m.group(1)].append((int(m.group(2)), e, routes[0], sci.get(e, 0.0)))
    out = []
    for fam, gens in sorted(fams.items()):
        gens.sort()
        if len(gens) < 2:
            continue
        # ALL pairs, not just consecutive ones: gen1 (cap 3) vs gen3 (cap 4) is exactly the kind of
        # inversion a consecutive-only walk misses when gen1 and gen2 happen to share a cap.
        for i, (g1, e1, r1, c1) in enumerate(gens):
            for (g2, e2, r2, c2) in gens[i + 1:]:
                if c2 <= c1:
                    continue                   # not actually an upgrade
                if r2[0] < r1[0]:
                    if r2[2] == "welded":
                        out.append(F("WELDED", fam,
                                     f"gen{g2} (cap {c2:.0f}) rides the historic bus `{r2[3]}` at T{r2[0]} "
                                     f"(`{r2[1]}`), ahead of gen{g1} at T{r1[0]} -- RP-1's welded-instrument "
                                     f"convention; usable only by flying that bus, so the dedicated part "
                                     f"keeps its job",
                                     "instrument-reach", 5))
                        continue
                    out.append(F("SUPERSEDED", fam,
                                 f"gen{g1} (cap {c1:.0f}) first reachable at T{r1[0]} via {r1[2]} `{r1[1]}`, but "
                                 f"gen{g2} (cap {c2:.0f}) is ALREADY reachable at T{r2[0]} via {r2[2]} `{r2[1]}` "
                                 f"[{r2[3]}] -- gen{g1} can never be worth building",
                                 "instrument-reach", 1))
                elif r2[0] == r1[0]:
                    where = "the same node" if r1[1] == r2[1] else f"tier T{r1[0]}"
                    out.append(F("COLLAPSE", fam,
                                 f"gen{g1} (cap {c1:.0f}, `{r1[1]}`) and gen{g2} (cap {c2:.0f}, `{r2[1]}`) both "
                                 f"arrive on {where} -- via {r1[2]} [{r1[3]}] and {r2[2]} [{r2[3]}]",
                                 "instrument-reach", 2))
    return out


# --------------------------------------------------------------- engines ahead of their tier
# Added 2026-12-16 after a playtester found the Alcyone 1 (270 s vac solid) unlocking at T2 for
# 4 science, better than every solid until T4. It was homed by propellant CHEMISTRY alone; nothing
# compared it with the engines around it. The ladder checks above only compare configs of ONE engine,
# and part_defects() leaves engines out entirely, so a single engine far ahead of its tier was
# invisible to every detector.
AHEAD_MIN_LEAD = 2        # tiers before any other engine of the same kind catches up
AHEAD_MIN_MARGIN = 0.05   # better than the best other engine of the same kind at its own tier
AHEAD_ROLE_SPLIT = 0.85   # ispSL/ispVac below this = vacuum engine, judged on vac Isp; else on SL Isp
# Reviewed and kept. Each needs a reason a player could accept, not just "it's historical".
AHEAD_ACCEPTED = {
    "ROE-LR129": "two-position nozzle: higher SL Isp than the RS-25 but 15 s lower vac Isp -- a "
                 "side-grade, and the real 1970 demonstrator that preceded the SSME (reviewed 2026-12-16)",
    "ionXenon-0625-3": "DS4G: the top of the gridded-ion line at T13, a 2005 lab concept; thrust is "
                       "tiny, so it is the end of the ladder, not a skipped rung (reviewed 2026-12-16)",
    "ROE-18KS7800": "a 2-second JATO bottle; the T1-T3 solids are flat at 225-239 s and the GCRC (T3, "
                    "237 s) is within 1% -- no rung is skipped (reviewed 2026-12-16)",
    "ROE-X405H": "vacuum X-405, 319 s at T3: +6% over the kerolox line, but T3's real upper-stage ceiling "
                 "is the RZ.20 (410 s) and the T5 vacuum kerolox (RD-0107, 326 s) beats it (reviewed 2026-12-16)",
}


def engine_ahead(cache, nodes, part_node):
    """AHEAD: an engine whose Isp is >= AHEAD_MIN_MARGIN better than every OTHER engine of the same
    propellant class and role available by its tier, and that nothing else of that kind matches for
    >= AHEAD_MIN_LEAD tiers. Uses the live cache's CONFIG techRequired (the real RealFuels gate, after
    AxeEngineConfigGates.cfg), so an upgrade config counts at the tier where it can actually be used:
    max(its gate, its part's node)."""
    import csv
    import tier_report as tr
    cfg_tech, has_cfgs = {}, set()
    for P in cache["PART"]:
        pn = P.get("name")
        for M in P.kids:
            if M.kind == "MODULE" and (M.get("name") or "").endswith("EngineConfigs"):
                has_cfgs.add(pn)
                for C in M.kids:
                    if C.kind == "CONFIG":
                        cfg_tech[(pn, C.get("name"))] = C.get("techRequired")
    ents = []
    with open(os.path.join(MAN, "engine-stats.tsv"), encoding="utf-8") as f:
        for r in csv.DictReader(f, delimiter="\t"):
            cls = tr.prop_class(r["propellants"])
            pn = part_node.get(r["part"])
            if not cls or pn not in nodes or pn in tb.SCAFFOLD:
                continue
            tier = nodes[pn]["tier"]
            if r["part"] in has_cfgs:
                key = (r["part"], r["config"])
                if key not in cfg_tech:
                    continue                  # stats row for a config the live part no longer has
                tech = cfg_tech[key]
                if tech in nodes:
                    tier = max(tier, nodes[tech]["tier"])
            elif r["is_base"] != "base":
                continue
            try:
                iv, isl = float(r["ispVac"]), float(r["ispSL"] or 0)
            except ValueError:
                continue
            role = "vac" if isl < AHEAD_ROLE_SPLIT * iv else "sl"
            ents.append(dict(part=r["part"], config=r["config"], title=r["title"], cls=cls, role=role,
                             tier=tier, node=pn if tier == nodes[pn]["tier"] else cfg_tech.get((r["part"], r["config"])),
                             iv=iv, isl=isl, v=iv if role == "vac" else isl))
    maxt = max(n["tier"] for n in nodes.values())
    hits = {}
    for e in ents:
        others = [o for o in ents if o["cls"] == e["cls"] and o["role"] == e["role"] and o["part"] != e["part"]]

        def best(t):
            vs = [o["v"] for o in others if o["tier"] <= t]
            return max(vs) if vs else None
        base = best(e["tier"])
        # first of its kind (nothing comparable yet) is a frontier, not an outlier
        if base is None or base < 0.5 * e["v"]:
            continue
        margin = e["v"] / base - 1
        if margin < AHEAD_MIN_MARGIN:
            continue
        # role guard: a vacuum engine must also beat every same-class engine's VACUUM Isp at its tier
        # (and a sea-level one every SL Isp), so a near-threshold nozzle can't fake a lead
        ax = "iv" if e["role"] == "vac" else "isl"
        cross = [o[ax] for o in ents if o["cls"] == e["cls"] and o["part"] != e["part"] and o["tier"] <= e["tier"]]
        if cross and e[ax] <= max(cross):
            continue
        caught = next((t for t in range(e["tier"], maxt + 1) if (best(t) or 0) >= e["v"] * 0.995), None)
        lead = (caught - e["tier"]) if caught is not None else (maxt + 1 - e["tier"])
        if lead < AHEAD_MIN_LEAD:
            continue
        prev = hits.get(e["part"])
        if prev is None or e["tier"] < prev[0]["tier"]:
            hits[e["part"]] = (e, base, margin, lead, caught)
    out = []
    for part, (e, base, margin, lead, caught) in sorted(hits.items(), key=lambda x: x[1][0]["tier"]):
        axis = "vac Isp" if e["role"] == "vac" else "SL Isp"
        until = f"until T{caught}" if caught is not None else "ever"
        if part in AHEAD_ACCEPTED:
            continue
        out.append(F("AHEAD", part,
                     f"`{part}` config `{e['config']}` ({e['title'][:30]}) T{e['tier']} `{e['node']}`: "
                     f"{axis} {e['v']:.0f} s vs {base:.0f} s, the best other {e['cls']} {e['role']} engine by "
                     f"T{e['tier']} (+{margin:.0%}); nothing else of that kind matches it {until}",
                     "engine-ahead", 1))
    return out


# --------------------------------------------------------------- ladder source D
SCALE_TOL = 2.0     # only compare parts within this factor on the extensive axis

# Opt-in dead-ends whose whole purpose is to park era-frozen catalog hardware off the main lane.
CATALOG_DEADENDS = {"elec_busArrayCatalog"}


def part_defects(rows):
    out = []
    # Families where every axis is genuinely comparable, so "worse on all of them at the same
    # scale" really does mean "nobody will ever pick this". Engines / RCS / pods are excluded:
    # they are differentiated by role, propellant and geometry that no scalar captures, and the
    # engine-config ladder above is the right instrument for them.
    # DELIBERATELY NARROW. These six have one honest scalar each (W/kg, Wh/kg, kN.m/kg, kW/kg,
    # dBi) that really does order the family. Excluded on purpose, because the obvious proxy is
    # WRONG rather than merely noisy:
    #   parachute  -- deployedDiameter/kg conflates drogues with mains and RealChute does not
    #                 store the number that matters (canopy area at deployment pressure);
    #   heatshield -- PART maxTemp is the structure's limit, not the ablator's capability;
    #   crewpod    -- crew count is a mission-class axis, not a tech axis;
    #   engines    -- role/propellant/geometry dominate; the engine-CONFIG ladder above is the
    #                 right instrument for them.
    #   rtg        -- REMOVED 2026-07-29. W/kg is the wrong proxy: MMRTG (2.52 W/kg) really is less
    #                 efficient than GPHS-RTG (5.37) because it trades efficiency for the ability to
    #                 run in an ATMOSPHERE, which is why Curiosity carries one; and the wedge, quad-rack
    #                 and [Shielded] variants are heavier by construction. Output class, atmosphere
    #                 capability and form factor are the real axes and none is a scalar.
    COMPARABLE = {"solar", "battery", "reaction_wheel", "radiator", "antenna"}
    byfam = collections.defaultdict(list)
    for r in rows:
        if r["tier"] is None or r["node"] in tb.SCAFFOLD:
            continue
        # Fixed-catalog DEAD-ENDS exist precisely to hold era-frozen hardware off the main lane
        # (design rule 7). Flagging their contents for being behind the curve reports the feature.
        if r["node"] in CATALOG_DEADENDS:
            continue
        if r["family"] not in COMPARABLE:
            continue
        # An integrated spacecraft bus (Vanguard 1, Sphinx, a comsat core) carries solar/battery
        # as INCIDENTAL kit -- you do not pick it for its W/kg, so judging it against a dedicated
        # panel is a category error. Only compare parts whose family IS their job.
        mods = set(r["modules"])
        if mods & {"ModuleCommand", "ModuleEnginesRF", "ModuleEnginesFX"} or r["crew"]:
            continue
        byfam[r["family"]].append(r)
    for fam, members in sorted(byfam.items()):
        intens, extens = tb.FAMILY_AXES.get(fam, (None, None))
        if not intens:
            continue
        usable = [m for m in members if all(m["derived"].get(a) for a in intens)]
        for a in usable:
            for b in usable:
                if a is b:
                    continue
                # same scale class?
                if extens:
                    ok = True
                    for x in extens:
                        av, bv = a["derived"].get(x), b["derived"].get(x)
                        if av and bv and not (1 / SCALE_TOL <= bv / av <= SCALE_TOL):
                            ok = False
                    if not ok:
                        continue
                # Deployment class is an orthogonal CHOICE, not a rung. A tracking panel pays
                # 1.2-2.0x the mass of a static one built from the same cells, and buys continuous
                # sun-pointing; a folded one pays 1.05-1.75x and buys stowed volume. Comparing a
                # folded TL4 against a static TL5 compares two different products, not a dead part.
                if a["derived"].get("solar_deploy") != b["derived"].get("solar_deploy"):
                    continue
                if not all(b["derived"][x] >= a["derived"][x] * 0.999 for x in intens):
                    continue
                if not any(b["derived"][x] >= a["derived"][x] * 1.15 for x in intens):
                    continue
                ev = ", ".join(f"{x} {a['derived'][x]:.3g}->{b['derived'][x]:.3g}" for x in intens)
                if a["node"] == b["node"]:
                    out.append(F("DOMINATED", fam,
                                 f"`{a['name']}` ({a['ctitle'][:38]}) is dominated by `{b['name']}` "
                                 f"({b['ctitle'][:38]}) on the SAME node `{a['node']}` T{a['tier']}: {ev}",
                                 "part", 2))
                elif b["tier"] < a["tier"]:
                    out.append(F("DEADONARR", fam,
                                 f"`{a['name']}` ({a['ctitle'][:38]}) T{a['tier']} `{a['node']}` is beaten by "
                                 f"`{b['name']}` ({b['ctitle'][:38]}) already at T{b['tier']} `{b['node']}`: {ev}",
                                 "part", 1))
    seen = set(); ded = []
    for f in out:
        k = (f.kind, f.group, tuple(sorted(re.findall(r"`([^`]+)`", f.detail))))
        if k in seen:
            continue
        seen.add(k)
        ded.append(f)
    return ded


# --------------------------------------------------------------------- reporting
def tier_profile(rows, sci, nodes):
    """Best capability reachable at each tier, per family -- the 'what does this tier give me' table."""
    fams = ["engine_rocket", "engine_small", "solar", "battery", "rtg", "antenna",
            "reaction_wheel", "heatshield", "crewpod", "avionics", "radiator", "engine_electric"]
    axis = {"engine_rocket": "ispVac", "engine_small": "ispVac", "engine_electric": "ispVac",
            "solar": "solar_per_kg", "battery": "ec_per_kg", "rtg": "gen_per_kg",
            "antenna": "antGain", "reaction_wheel": "torque_per_kg", "heatshield": "maxTemp",
            "crewpod": "crew", "avionics": "mass", "radiator": "rad_per_kg"}
    tiers = sorted({r["tier"] for r in rows if r["tier"] is not None})
    tbl = {}
    for fam in fams:
        best = None
        for t in tiers:
            for r in rows:
                if r["family"] == fam and r["tier"] == t:
                    v = r["derived"].get(axis[fam])
                    if v and (best is None or v > best):
                        best = v
            tbl[(fam, t)] = best
    return fams, tiers, tbl, axis


def main():
    rows, cache, nodes, part_node, upg_node = tb.build()
    sci = science_ladder(cache, nodes)
    eng = engine_config_ladders(nodes, upg_node)

    findings = []
    findings += science_defects(sci)
    findings += instrument_defects(cache, nodes, part_node)
    for key, f1, t1, f2, t2 in CONFLICTS:
        findings.append(F("SPLITGATE", key,
                          f"slot is defined in BOTH {f1} (tech = {t1}) and {f2} (tech = {t2}) -- "
                          f"the two copies disagree, so the gate depends on which host part you use",
                          "authored-config", 1))
    findings += level_defects(level_ladders(cache, nodes, upg_node))
    findings += engine_defects(eng, part_node, nodes)
    findings += engine_ahead(cache, nodes, part_node)
    findings += part_defects(rows)
    findings.sort(key=lambda f: (f.severity, f.kind, f.group))

    if "--json" in sys.argv:
        print(json.dumps([f._asdict() for f in findings], indent=1))
        return

    sec = None
    if "--section" in sys.argv:
        sec = sys.argv[sys.argv.index("--section") + 1]

    cnt = collections.Counter(f.kind for f in findings)
    src = collections.Counter(f.source for f in findings)
    print("=" * 104)
    print(f"DEFECT CENSUS  total={len(findings)}   by kind={dict(cnt)}")
    print(f"                                by source={dict(src)}")
    print("=" * 104)
    cur = None
    for f in findings:
        if sec and f.source != sec:
            continue
        if f.kind != cur:
            print(f"\n===== {f.kind} " + "=" * (96 - len(f.kind)))
            cur = f.kind
        print(f"  [{f.source:<18}] {f.group:<28} {f.detail}")

    if sec:
        return
    print("\n" + "=" * 104)
    print("SCIENCE-INSTRUMENT LADDER  (Kerbalism `Configure` tech gate -> AXE node)")
    print("=" * 104)
    for r in sorted(sci.values(), key=lambda r: (r["tier"] if r["tier"] is not None else 99, r["setup"])):
        print(f"  T{str(r['tier']):<3} {r['tech']:<34} {r['setup']:<32} scienceCap={r['cap']:<7.0f} "
              f"data={r['data']:<9.4g} cost={r['cost']:.0f}")

    fams, tiers, tbl, axis = tier_profile(rows, sci, nodes)
    print("\n" + "=" * 104)
    print("TIER PROFILE — best value reachable BY that tier (cumulative max of the intensive axis)")
    print("=" * 104)
    print(f"  {'family / axis':<34}" + "".join(f"T{t:<6}" for t in tiers))
    for fam in fams:
        line = f"  {fam+' / '+axis[fam]:<34}"
        for t in tiers:
            v = tbl.get((fam, t))
            line += f"{('%.4g' % v) if v else '-':<7}"
        print(line)


if __name__ == "__main__":
    main()
