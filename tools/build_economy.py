#!/usr/bin/env python3
"""Generate AXE's funds income: capstone rewards + program-completion bonuses.

WHY THIS EXISTS
---------------
AXE has no funds income at all. RP-1 had two taps and AXE removed both on purpose: the program
funding drip (a calendar Hermite curve in RP0.dll's ProgramHandler -- unportable, because free
unlimited timewarp turns any per-time payment into infinite money) and the Skopos maintenance
contracts (deleted by design/Contracts/DisableSkoposMaintenance.cfg for the same reason). What
remained pays reputation only, so the player hits the launchpad's first paid upgrade before first
orbit with no way to earn it.

This tool re-provides the income LAUNCH-GATED instead of time-gated, which is the invariant
docs/PROGRAMS.md commits to: you earn by flying missions, never by waiting.

THE MODEL (docs/ECONOMY.md)
---------------------------
Each program gets a budget = its RP-1 `baseFunding` x a global scalar, so RP-1's own sense of which
programmes are big survives while the magnitudes are re-derived for AXE's much smaller sinks
(~22M of lumps, not RP-1's ~229M of program funding). That budget is split two ways:

  * CAPSTONE  -- RP-1 hand-marks 17 contracts `Type: <color=red>CAPSTONE</color>` in their
                 description text. That label is the ONLY place the distinction exists; it is not a
                 config field, which is why it has to be scraped. These are the crowning missions,
                 and they take half of their programme's budget.
  * COMPLETION -- a generated "Programme Complete" contract per programme, gated on every one of its
                 `complete_contract` objectives, paying the other half. Programmes with no capstone
                 (20 of 34 -- including CrewedLunar and CrewedMarsExp) put their whole budget here,
                 so no era pays nothing.

Emits (both regenerated wholesale; never hand-edit):
  design/Contracts/AxeCapstoneFunds.cfg     -- %rewardFunds on the capstone contracts
  design/Programs/AxeProgramCompletion.cfg  -- the completion contracts

Usage: python tools/build_economy.py [path-to-RP-1-Programs.cfg]
"""
import collections
import os
import re
import sys

REPO = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
DEFAULT_SRC = os.path.join(os.path.dirname(REPO), "RP-1", "GameData", "RP-1", "Programs", "Programs.cfg")
SEED = os.path.join(REPO, "GameData", "RP-AXE", "seed", "Contracts")
OUT_CAPS = os.path.join(REPO, "GameData", "RP-AXE", "design", "Contracts", "AxeCapstoneFunds.cfg")
OUT_DONE = os.path.join(REPO, "GameData", "RP-AXE", "design", "Programs", "AxeProgramCompletion.cfg")
OUT_VALUE = os.path.join(REPO, "GameData", "RP-AXE", "design", "Programs", "AxeProgramValue.cfg")
OUT_OBJ = os.path.join(REPO, "GameData", "RP-AXE", "design", "Programs", "AxeProgramObjectiveFunds.cfg")
CHARTERS = os.path.join(REPO, "GameData", "RP-AXE", "design", "Programs", "ActivatePrograms.cfg")
DEDUPE = os.path.join(REPO, "GameData", "RP-AXE", "design", "Contracts", "DedupeContracts.cfg")

# --- The dials (docs/ECONOMY.md §3). Lifetime funds a player who does everything can earn. -------
TARGET_LIFETIME = 40_000_000   # sinks: ~22M lumps (facilities + part unlocks) + ~20M vehicles
CHANNEL1_SHARE = 0.60          # direct contract funds; the rest is Administration rep->funds
CAPSTONE_SHARE = 0.50          # of a programme's budget, when it has a capstone

# Programme budget is proportional to RP-1's `baseFunding` RAISED TO THIS POWER, then normalised so
# the channel still totals CHANNEL1_SHARE x TARGET_LIFETIME. At 1.0 the split is RP-1's own spread
# verbatim, which is savagely back-loaded: CrewedMarsExp outpaid a sounding-rocket programme 190:1
# and the first 15 programmes carried 6.4% of the channel between them. That is not a difficulty
# curve, it is a cash-flow inversion -- the launchpad step an era needs has to be bought BEFORE the
# missions that pay for it can be flown, so a career arrived at first orbit with 185k against a
# 590k pad and at the Moon 1.7M short (tools/gate_feasibility.py).
#
# 0.65 compresses the spread without inverting it: Mars still pays ~30x a sounding rocket, RP-1's
# judgement about which programmes are big survives, and the first 15 move to ~14% of the channel.
# The lifetime total does not move -- this is purely a redistribution in TIME.
FUNDING_EXPONENT = 0.65

# The completion half is STAGED across the programme's own objective contracts instead of landing
# whole at the end (docs/ECONOMY.md §11). A programme's completion pot splits into
# `len(non-capstone objectives) + 1` equal slices: one paid on each objective as it is flown, one
# retained as the Program Bonus so the collectable payout §9 made visible still exists.
#
# WHY: 20 of 35 programmes have no capstone, so before this they paid NOTHING until every objective
# landed -- and three of them (EarlySatellites, EarthObservationScience1, CommNetwork) sit
# consecutively at the applications-satellite era, right after two sounding-rocket programmes that
# both paid at their midpoint. The cadence went from "money halfway through" to "five launches on
# your own dime" exactly where vehicle costs step up. That is a SHAPE defect, not a magnitude one:
# the lifetime total does not move at all, this only decides when within a programme it arrives.
#
# Capstone-labelled objectives are excluded -- they are already paid from `capstone_pot`, and
# excluding them keeps this file's key set disjoint from AxeCapstoneFunds.cfg's (asserted below), so
# no contract is patched twice with a `%rewardFunds` that would silently take the last value rather
# than the sum.
STAGE_OBJECTIVES = True


def blocks(txt, node):
    """Yield the body of each `node { ... }`, brace-matched."""
    for m in re.finditer(node + r'\s*\{', txt):
        start, depth, j = m.end(), 1, m.end()
        while depth and j < len(txt):
            if txt[j] == '{':
                depth += 1
            elif txt[j] == '}':
                depth -= 1
            j += 1
        yield txt[start:j - 1]


def val(block, key):
    m = re.search(r'^\s*(?:%|@)?' + key + r'\s*=\s*(.+?)\s*$', block, re.M)
    return m.group(1).strip() if m else ""


TYPE_RE = re.compile(r'Type:\s*<color=[^>]*>\s*([^<]+?)\s*</color>', re.I)


def load_dedupe_deletions():
    """(name, group) pairs that design/Contracts/DedupeContracts.cfg deletes before CC ever sees them.

    Two contract names exist twice in seed/ (`FirstTundraSat`, `landingTriton`) because RP-1 relied on
    its own ContractClobberer to dedupe at runtime. AXE deletes the redundant copy with MM instead, so
    scanning seed/ naively sees BOTH and whichever the walk happens to hit last wins -- which silently
    decided this tool's answers about a contract's title, CAPSTONE label, and gating programme from a
    file that does not survive to runtime. `landingTriton`'s two copies are gated by two DIFFERENT
    programmes (NeptuneMoonLandings keeps it, the OuterGasGiantSurvey copy is deleted), so reading the
    wrong one invents a cross-programme dependency that does not exist."""
    if not os.path.exists(DEDUPE):
        return set()
    txt = open(DEDUPE, encoding="utf-8", errors="replace").read()
    return set(re.findall(r'^\s*!CONTRACT_TYPE\[([^\]]+)\]:HAS\[#group\[([^\]]+)\]\]', txt, re.M))


def scan_seed(deleted):
    """(labels, by_program, gates).

    labels: name -> (declared type, title). The CAPSTONE/REQUIRED/OPTIONAL label lives in the
    description markup RP-1 renders in Mission Control -- there is no config field for it.

    by_program: program -> [contract name, ...], read from the `program = X` lines of each
    contract's ProgramActive requirement. This is the fallback source of objectives for a
    programme whose RP0_PROGRAM block has an empty OBJECTIVES (see derive_objectives).

    gates: name -> set of programmes whose ProgramActive requirement gates the contract. Used to
    prove every objective can actually be offered (see prune_unreachable). Multiple programmes on one
    contract are RP-1's `Any` shape -- any one of them being active is enough."""
    labels, by_program, gates, excludes = {}, {}, {}, {}
    for root, _, files in os.walk(SEED):
        for fn in sorted(files):
            if not fn.endswith(".cfg"):
                continue
            txt = open(os.path.join(root, fn), encoding="utf-8", errors="replace").read()
            for b in blocks(txt, "CONTRACT_TYPE"):
                name = val(b, "name")
                if not name or (name, val(b, "group")) in deleted:
                    continue
                m = TYPE_RE.search(val(b, "description"))
                labels[name] = ((m.group(1).strip().upper() if m else ""), val(b, "title"))
                progs = set(re.findall(r'^\s*program\s*=\s*(\S+)', b, re.M))
                gates[name] = progs
                excludes[name] = hard_exclusions(b)
                for prog in progs:
                    by_program.setdefault(prog, []).append(name)
    return labels, by_program, gates, excludes


def hard_exclusions(contract_body):
    """Contracts this one can never be completed alongside.

    RP-1 offers some objectives as either/or -- fly the 3-satellite navigation network OR the
    4-satellite one, land on the Moon by lunar-orbit rendezvous OR direct ascent. The either/or is
    enforced on the CONTRACT, by a requirement pointing at its twin with `invertRequirement = true`,
    and it comes in two strengths that look identical in a grep and are not:

      * AcceptContract + invert  -- you may not hold both AT ONCE. Sequential completion is fine;
        EarlySatellites-Heavy concludes in the live save with both FirstBioSat-Heavy and
        FirstPolarSat-Heavy completed, which is the proof.
      * CompleteContract + invert -- finishing either one locks the other out of Mission Control
        FOREVER. Only this strength is a real exclusion.

    Only the second is returned. Treating the first as exclusive would wrap objectives in `Any` that
    the player is expected to fly both of, quietly halving that programme's content."""
    out = set()
    for r in blocks(contract_body, "REQUIREMENT"):
        if val(r, "type") != "CompleteContract":
            continue
        if not re.search(r'^\s*invertRequirement\s*=\s*true\s*$', r, re.M | re.I):
            continue
        target = val(r, "contractType")
        if target:
            out.add(target)
    return out


def max_coflyable(members, excludes):
    """How many of these objectives one career can actually finish.

    The exclusion graph is not always a clean pair. CrewedMarsExp's four objectives form one
    connected component with only three edges: FirstCrewedMarsLanding rules out both
    CrewedPhobosLandingSurfaceScience and MarsRoboticSampleReturn, and MarsRoboticSampleReturn also
    rules out CollectCrewedMarsSurfaceScience. So the component is impossible to complete whole, yet
    two of its four are co-flyable -- exactly the `ATLEAST 2 of 4` RP-1 wrote by hand.

    Returning the largest independent set means the gate asks for everything the player can actually
    deliver and never one more. Collapsing the component to `Any` instead would settle for one and
    quietly delete a mission's worth of content from the programme."""
    idx = {m: i for i, m in enumerate(members)}
    bad = [[False] * len(members) for _ in members]
    for m in members:
        for other in excludes.get(m, ()):
            if other in idx:
                bad[idx[m]][idx[other]] = bad[idx[other]][idx[m]] = True
    if len(members) > 20:                      # brute force is 2^n; nothing real comes close
        return 1
    best = 0
    for mask in range(1 << len(members)):
        picked = [i for i in range(len(members)) if mask >> i & 1]
        if len(picked) <= best:
            continue
        if all(not bad[a][b] for a in picked for b in picked if a < b):
            best = len(picked)
    return max(best, 1)


def group_exclusive(progs, excludes):
    """Fold each programme's mutually-exclusive objectives into one countable group.

    The completion contract ANDs every objective together, so a programme holding an either/or pair
    is demanding the impossible -- and it fails the way prune_unreachable's docstring describes,
    silently, because CC's CompleteContractRequirement just never matches a contract that was never
    offered. Four programmes shipped in that state (SkoposCommercialApplications0, CrewedLunar,
    CommNetwork, CrewedMarsExp); because SCA1 gates on SCA0 being concluded, the whole Skopos ladder
    sat behind one of them.

    Sets p["objective_groups"]: a list of (members, count). A singleton emits the plain
    CompleteContract it always did; a group emits AtLeast(count) over its members, where count is
    what max_coflyable says a career can really reach.

    p["objectives"] is deliberately LEFT ALONE. It is what AxeProgramValue and AxeProgramObjectiveFunds
    count and divide the budget across, and an either/or pair is still two missions' worth of staged
    funds however the gate is spelled. Only the gate was ever wrong."""
    merged = []
    for p in progs:
        objs = list(p["objectives"])
        pos = {o: i for i, o in enumerate(objs)}
        parent = list(range(len(objs)))

        def find(i):
            while parent[i] != i:
                parent[i] = parent[parent[i]]
                i = parent[i]
            return i

        for o in objs:
            for other in excludes.get(o, ()):
                if other in pos:                  # exclusion is symmetric; union either way
                    a, b = find(pos[o]), find(pos[other])
                    if a != b:
                        parent[a] = b
        clusters = {}
        for i, o in enumerate(objs):
            clusters.setdefault(find(i), []).append(o)
        groups = []
        for key in sorted(clusters, key=lambda k: pos[clusters[k][0]]):
            members = clusters[key]
            count = 1 if len(members) == 1 else max_coflyable(members, excludes)
            groups.append((members, count))
            if len(members) > 1:
                merged.append((p["name"], members, count))
        p["objective_groups"] = groups
    return merged


def prune_unreachable(progs, gates, chartered):
    """Drop objectives that can never be offered, so that every programme can be concluded.

    A programme ends exactly one way: its generated "Conclude Program" contract, gated on every one of
    its objectives. So an objective that can never be COMPLETED is an objective that strands the whole
    programme active for the rest of the career -- and it strands it silently, because
    CC's CompleteContractRequirement resolves its target by name against a dictionary of finished
    contracts (verified by decompile): an unreachable or misspelled name simply never matches and logs
    nothing. That is the bug class docs/BUG-CLASSES.md calls silent string binding, so it is a build
    gate rather than a comment.

    Unreachable = the contract is absent from seed/, or every programme in its own ProgramActive gate
    is un-chartered. The live instance of the latter is `FirstGEOSat`, an objective of TargetedSats
    gated `Any{CommercialApplications2, GEOCommNetwork}` -- both of which are deliberately left
    un-chartered because RP-1 ships them `isDisabled` (design/Programs/ActivatePrograms.cfg). Pruned
    rather than hand-corrected: which programmes AXE charters is a live design decision, so charter
    GEOCommNetwork later and this recovers by itself."""
    pruned = []
    for p in progs:
        keep = []
        for o in p["objectives"]:
            g = gates.get(o)
            if g is None:
                pruned.append((p["name"], o, None))
            elif g and p["name"] not in g and not (g & chartered):
                pruned.append((p["name"], o, sorted(g)))
            else:
                keep.append(o)
        p["objectives"] = keep
    return pruned


def derive_objectives(prog, labels, by_program):
    """Objectives for a programme RP-1 funds but gives no OBJECTIVES.

    RP-1's Programs.cfg is upstream data we don't control, and a funded programme with an empty
    OBJECTIVES block silently earns NOTHING: load_programs used to drop it, so it got no completion
    contract, no capstone, and its whole baseFunding share was redistributed to everyone else.
    AsteroidExploration (baseFunding 8,400,000, the 4th richest of 35) sat in exactly that state.

    Fall back to the same source the capstone scrape already trusts -- the label in the description
    markup -- and gate on the programme's CAPSTONE contracts, else its REQUIRED ones. OPTIONAL is
    never used: those are side content, and the repeatable ones (maxCompletions = 0) would make the
    completion contract unreachable-by-design. Always announced on stdout, never silent."""
    members = by_program.get(prog, [])
    for want in ("CAPSTONE", "REQUIRED"):
        picked = [c for c in members if labels.get(c, ("", ""))[0] == want]
        if picked:
            return sorted(picked), want
    return [], ""


def load_programs(src):
    progs = []
    # Comments off first: RP-1 writes `baseFunding = 2400000 // Slightly above ACO`, and a value that
    # does not parse used to read as "unfunded" and drop the whole programme without a word.
    txt = re.sub(r"//[^\n]*", "", open(src, encoding="utf-8", errors="replace").read())
    for b in blocks(txt, "RP0_PROGRAM"):
        if val(b, "isDisabled") == "true":
            continue  # AXE leaves RP-1's deprecated programmes un-chartered
        obj = next(blocks(b, "OBJECTIVES"), "")
        caps = [c for c in re.findall(r'^\s*complete_contract\s*=\s*(\S+)', obj, re.M) if c != "TODO"]
        try:
            funding = float(val(b, "baseFunding") or 0)
        except ValueError:
            funding = 0.0
        # An empty OBJECTIVES is NOT a reason to drop a funded programme -- main() recovers it via
        # derive_objectives(). Only unfunded programmes have nothing to pay out.
        if funding <= 0:
            continue
        progs.append(dict(name=val(b, "name"), title=val(b, "title"),
                          funding=funding, objectives=list(dict.fromkeys(caps))))
    return progs


def esc(s):
    """KSP config is line-based; keep any authored text on one line."""
    return re.sub(r'\s+', ' ', (s or "")).strip()


def ptitle(s):
    """A programme's title for PLAYER-FACING text.

    RP-1 marks five of its own programmes "(WIP)" in the title (Asteroid Exploration, the four
    outer-moon landing programmes). That is an upstream dev note, and the hand-authored
    "Begin Program: X" charters already drop it — so without this the two halves of the same
    programme disagree in the contract list."""
    return re.sub(r'\s*\((?:WIP|TODO)\)\s*$', '', esc(s), flags=re.I)


def scan_charters():
    """`AXE_Begin_X` contract name -> the programme its ActivateProgram behaviour switches on.

    Parsed, not derived: the charter names are hand-authored and do not transform cleanly into
    programme ids (`AXE_Begin_EarlySatellitesHeavy` charters `EarlySatellites-Heavy`). The
    behaviour's `program =` is the only authoritative link, and it is the same string the
    completion contract's ProgramActive requirement uses.
    """
    if not os.path.exists(CHARTERS):
        return {}
    txt = open(CHARTERS, encoding="utf-8").read()
    out = {}
    for body in blocks(txt, "CONTRACT_TYPE"):
        name, program = val(body, "name"), val(body, "program")
        if name and program:
            out[name] = program
    return out


def scan_successors():
    """programme -> [(programme whose charter it unlocks by being CONCLUDED, what else that needs)].

    Charters gate on `REQUIREMENT { type = ProgramConcluded }` (see the header of
    design/Programs/ActivatePrograms.cfg for why it is conclusion and not activity). That makes
    concluding a programme the thing that opens the next tier, which the completion contract has to
    SAY: without it the text reads as pure loss ("its missions stop being offered") and a player
    optimising for missions available would rationally never conclude anything, stalling the career.

    "What else" is the `title` of the charter's other requirements, so a charter with two conditions
    (Early Space Planes) is not advertised as if one of them were enough. A requirement that ALSO
    accepts the programme merely being active is skipped: concluding it is not what opens the charter.

    Parsed off the same file the game reads rather than kept as a second list here, so re-homing a
    programme in the DAG cannot leave the advertised unlock lying.
    """
    if not os.path.exists(CHARTERS):
        return {}
    txt = open(CHARTERS, encoding="utf-8").read()
    out = collections.defaultdict(list)
    for body in blocks(txt, "CONTRACT_TYPE"):
        program = val(body, "program")   # first `program =` is the ActivateProgram behaviour's
        if not program:
            continue
        reqs = re.findall(r"^\tREQUIREMENT\s*\n\s*\{(.*?)\n\t\}", body, re.S | re.M)
        for i, req in enumerate(reqs):
            if "type = ProgramConcluded" not in req or "type = ProgramActive" in req:
                continue
            also = [val(r, "title") for j, r in enumerate(reqs) if j != i]
            if not all(also):
                sys.exit(f"charter for {program} has several requirements, and one has no title to tell the player")
            for m in re.finditer(r"program = (\S+)", req):
                out[m.group(1)].append((program, also))
    return out


def openers(succ, by_name, program):
    """Titles of the programmes that concluding `program` charters, each with its other condition."""
    return [ptitle(by_name[s]["title"])
            + (f" (also needs: {'; '.join(a[:1].lower() + a[1:] for a in also)})" if also else "")
            for s, also in succ.get(program, []) if s in by_name]


def main():
    sys.stdout.reconfigure(encoding="utf-8")   # a Windows console is cp1252 and cannot print the summary
    src = sys.argv[1] if len(sys.argv) > 1 else DEFAULT_SRC
    if not os.path.exists(src):
        sys.exit(f"Programs.cfg not found at {src}")
    seed, by_program, gates, excludes = scan_seed(load_dedupe_deletions())
    progs = load_programs(src)
    if not progs:
        sys.exit("no chartered programmes parsed")
    # Read the charters up front: which programmes are chartered decides which objectives can ever be
    # offered, and therefore which programmes can be concluded (see prune_unreachable).
    charters = scan_charters()
    chartered = set(charters.values())

    unfunded = chartered - {p["name"] for p in progs}
    if unfunded:
        sys.exit("chartered in ActivatePrograms.cfg but not a live, funded RP0_PROGRAM (wrong name, or "
                 "its baseFunding did not parse) -- it could never pay or be concluded: "
                 + ", ".join(sorted(unfunded)))
    uncharted = {p["name"] for p in progs if by_program.get(p["name"])} - chartered
    if uncharted:
        print("WARNING: funded and has contracts, but no AXE_Begin_ charter starts it: "
              + ", ".join(sorted(uncharted)))

    # Recover funded programmes whose OBJECTIVES block is empty upstream (see derive_objectives).
    derived, dropped = [], []
    for p in list(progs):
        if p["objectives"]:
            continue
        objs, kind = derive_objectives(p["name"], seed, by_program)
        if objs:
            p["objectives"] = objs
            derived.append((p["name"], kind, objs))
        else:
            # No members at all = an RP-1 programme with nothing vendored into seed/ and no charter,
            # so it does not exist in AXE and skipping it is correct. Members but none usable is a
            # real gap worth shouting about.
            dropped.append((p["name"], len(by_program.get(p["name"], []))))
            progs.remove(p)

    # A programme whose objectives cannot all be completed can never be concluded. Prune first, then
    # fail the build if pruning left one with nothing to gate on at all.
    pruned = prune_unreachable(progs, gates, chartered)
    stranded = [p["name"] for p in progs if not p["objectives"]]
    if stranded:
        sys.exit("cannot be concluded — every objective is unreachable, so the programme would stay "
                 "active for the whole career: " + ", ".join(stranded))

    # Either/or objectives must be ORed, not ANDed -- see group_exclusive. Runs after pruning, so a
    # pair whose surviving half is already unreachable has been dropped before we get here.
    for prog_name, group, count in group_exclusive(progs, excludes):
        print("note: " + prog_name + " has " + str(len(group)) + " mutually exclusive objectives ("
              + ", ".join(group) + ") - gating on AtLeast " + str(count)
              + ", the most one career can complete")

    for p in progs:
        p["weight"] = p["funding"] ** FUNDING_EXPONENT
    total = sum(p["weight"] for p in progs)
    channel1 = TARGET_LIFETIME * CHANNEL1_SHARE
    k = channel1 / total

    for p in progs:
        p["budget"] = p["weight"] * k
        p["caps"] = [c for c in p["objectives"] if seed.get(c, ("", ""))[0] == "CAPSTONE"]
        if p["caps"]:
            p["capstone_pot"] = p["budget"] * CAPSTONE_SHARE
            p["completion"] = p["budget"] - p["capstone_pot"]
        else:
            p["capstone_pot"] = 0.0
            p["completion"] = p["budget"]

    # A capstone can serve more than one programme; pay it from the richest claim, once.
    cap_pay = {}
    for p in sorted(progs, key=lambda q: -q["budget"]):
        for c in p["caps"]:
            share = p["capstone_pot"] / len(p["caps"])
            if share > cap_pay.get(c, (0, ""))[0]:
                cap_pay[c] = (share, p["name"])

    # ---- stage the completion half across the programme's own objectives (see STAGE_OBJECTIVES) --
    # Slice count is `non-capstone objectives + 1`: the +1 is the Program Bonus, which therefore
    # always survives even for a programme whose every objective is a capstone (VenusSurfaceExp).
    for p in progs:
        p["staged"] = [o for o in p["objectives"] if o not in cap_pay] if STAGE_OBJECTIVES else []
        p["stage"] = p["completion"] / (len(p["staged"]) + 1)

    # Same "richest claim, once" rule as capstones — 3 objectives are shared between two programmes
    # each (KarmanLine, first_OrbitRecover, FirstComSat) and a second `%rewardFunds` patch on the
    # same contract would overwrite rather than add.
    obj_pay = {}
    for p in sorted(progs, key=lambda q: -q["budget"]):
        for o in p["staged"]:
            if p["stage"] > obj_pay.get(o, (0, ""))[0]:
                obj_pay[o] = (p["stage"], p["name"])

    # The loser of a shared objective KEEPS its slice on its own bonus rather than leaking it, so
    # Channel 1 still totals exactly `channel1`. Asserted below.
    for p in progs:
        p["retained"] = p["completion"] - sum(
            amt for o, (amt, owner) in obj_pay.items() if owner == p["name"])

    overlap = set(cap_pay) & set(obj_pay)
    assert not overlap, f"a contract is paid from both pots, `%rewardFunds` would clobber: {overlap}"
    _t = sum(a for a, _ in cap_pay.values()) + sum(a for a, _ in obj_pay.values()) \
        + sum(p["retained"] for p in progs)
    assert abs(_t - channel1) < 1.0, f"Channel 1 leaked: {_t:,.2f} vs {channel1:,.2f}"

    os.makedirs(os.path.dirname(OUT_CAPS), exist_ok=True)
    os.makedirs(os.path.dirname(OUT_DONE), exist_ok=True)

    # Both halves of the "what does concluding buy me" text below need these, so they are built once
    # here rather than at each use site.
    by_name = {p["name"]: p for p in progs}
    succ = scan_successors()

    with open(OUT_CAPS, "w", encoding="utf-8", newline="\n") as f:
        f.write(f"""// ============================================================================
// RP-AXE — capstone contract funds. GENERATED by tools/build_economy.py; do not hand-edit.
//
// RP-1 hand-marks {len(cap_pay)} contracts as `Type: <color=red>CAPSTONE</color>` in their description —
// the crowning mission of a programme. That label is player-facing markup, not a config field, so
// it is scraped from seed/Contracts rather than derived. Each capstone pays
// {CAPSTONE_SHARE:.0%} of its programme's funds budget; the rest lands on the programme-completion
// contract (design/Programs/AxeProgramCompletion.cfg).
//
// Budget: programme funds = RP-1 baseFunding^{FUNDING_EXPONENT} × {k:.5f}, sized so a player who does everything
// earns ~{TARGET_LIFETIME:,.0f} lifetime against ~22M of facility + part-unlock sinks. The exponent compresses
// RP-1's spread — which was back-loaded hard enough that an era could not afford the launchpad its
// own missions needed — without inverting RP-1's judgement about which programmes are big.
// See docs/ECONOMY.md §6.
//
// Design overlay, not an edit to seed/ — that folder is re-vendored verbatim by tools/sync-seed.ps1
// and any in-place change would be clobbered. `%` = set-or-create.
// ============================================================================

""")
        for c, (amount, owner) in sorted(cap_pay.items()):
            title = seed.get(c, ("", ""))[1] or c
            f.write(f"// {esc(title)} — capstone of {owner}\n")
            f.write(f"@CONTRACT_TYPE[{c}]:NEEDS[ContractConfigurator]:FOR[RP-AXE]\n{{\n")
            f.write(f"\t%rewardFunds = {round(amount):d}\n}}\n\n")

    with open(OUT_DONE, "w", encoding="utf-8", newline="\n") as f:
        f.write(f"""// ============================================================================
// RP-AXE — programme completion bonuses. GENERATED by tools/build_economy.py; do not hand-edit.
//
// One contract per chartered programme, gated on ALL of that programme's `complete_contract`
// objectives plus the programme being active. Accepting it completes it on the spot (AXEInstant),
// so it reads as a payout for finishing the programme rather than a mission to fly.
//
// It is DELIBERATELY not `autoAccept`. It used to be, and the money worked — but the contract was
// offered, accepted and completed inside one frame, so it never appeared in Mission Control's
// Available or Active list and the player only ever saw an unexplained funds bump (both instances in
// the 2026-07 playtest save finished `viewed = Unseen`). Sitting in Mission Control as an offer costs
// one click and buys two things: the payout is legible when it lands, and a programme you have
// finished but not yet collected advertises what it is worth. AxeInstantComplete self-completes only
// once the contract is Active, so an un-accepted offer just waits — which is the point.
//
// It IS the ending, and the only one. The ConcludeProgram behaviour calls
// AxeProgramHandler.Conclude(), which drops the programme out of the active set, so it stops
// satisfying `ProgramActive` and its member contracts stop being offered — including the repeatable
// ones. Closure is earned, never chosen: this contract is not offered until every objective is
// complete, and there is no path to abandon a programme mid-flight. Every chartered programme can be
// finished by flying its objectives; the reachability gate in the generator prunes any that could not.
//
// Contracts of the programme the player has ALREADY ACCEPTED survive and stay flyable; only the
// offering stops. That is ProgramActiveRequirement's `checkOnActiveContract = false` (AXE diverges
// from RP-1 here, deliberately) — without it, CC responds to a mid-flight requirement going unmet by
// calling Contract.Fail(), and stock's Fail() charges failure penalties. Collecting your reward for
// finishing a programme must not fine you for the repeatable mission still in the air.
//
// This is the half of the budget that reaches every programme. {sum(1 for p in progs if not p["caps"])} of {len(progs)} chartered
// programmes have no capstone at all — including CrewedLunar and CrewedMarsExp — so without this
// whole eras would earn nothing. Programmes WITH a capstone split their budget with it
// ({CAPSTONE_SHARE:.0%} / {1 - CAPSTONE_SHARE:.0%}); programmes without put all of it here.
//
// `rewardFunds` here is the RETAINED SLICE, not the whole completion half. Since 2026-07-29 the
// completion pot is staged across the programme's own objectives (design/Programs/
// AxeProgramObjectiveFunds.cfg, docs/ECONOMY.md §11) and this contract keeps one slice of
// `objectives + 1`, so a programme pays as you fly it instead of only at the end. The bonus is kept
// as a real payout rather than dropped to zero because it is the only in-game readout of a
// programme's value — see the autoAccept note above.
//
// Never expires (minExpiry = maxExpiry = 0): Contract Configurator defaults to withdrawing an offer
// after 5–100 days, and AXE does not gate time. Same rule as the Begin Programme charters.
// ============================================================================

CONTRACT_GROUP
{{
\tname = AXEProgramCompletion
\tdisplayName = AXE Programme Completion
\tminVersion = 1.12.2
}}

""")
        for p in sorted(progs, key=lambda q: q["funding"]):
            f.write(f"// {p['name']} — RP-1 baseFunding {p['funding']:,.0f}"
                    f" -> AXE budget {p['budget']:,.0f}"
                    + (f" (capstone takes {p['capstone_pot']:,.0f})" if p["caps"] else " (no capstone)")
                    + f"; {len(p['objectives'])} objective(s)\n")
            f.write("CONTRACT_TYPE\n{\n")
            f.write(f"\tname = AXE_Complete_{p['name']}\n")
            f.write("\tgroup = AXEProgramCompletion\n")
            # "Program", not "Programme": matches the 35 hand-authored "Begin Program: X" charters
            # in design/Programs/ActivatePrograms.cfg, so the pair reads as one series in the
            # contract list. Docs and comments keep the British spelling.
            f.write(f"\ttitle = Conclude Program: {ptitle(p['title'])}\n")
            # Four things this text has to do or the feature reads as a bug: name the consequence
            # BEFORE the click (missions vanishing from Available with no warning reads as the mod
            # breaking), name the REWARD beyond the funds — concluding is what charters the next tier
            # of programs, and a player reading only the downside would rationally never conclude and
            # stall the career — promise there is no deadline (AXE gates nothing by time, so nothing
            # can expire — unsaid, players feel rushed into concluding before they have farmed the
            # repeatables), and stay on one line (KSP config is line-based).
            opens = openers(succ, by_name, p["name"])
            unlock = (f" Concluding it charters the next programs: {', '.join(sorted(opens))}."
                      if opens else "")
            f.write(f"\tdescription = Every objective of the {ptitle(p['title'])} program has been met. "
                    "Collect the program's remaining budget and close the books. Its missions — "
                    "including the repeatable ones — will no longer be offered." + unlock +
                    " There is no deadline: "
                    "fly them as long as you like and conclude whenever you are ready.\n")
            f.write(f"\tsynopsis = Close out the {ptitle(p['title'])} program and collect its remaining budget.\n")
            f.write(f"\tcompletedMessage = {ptitle(p['title'])} is closed. Its missions are no longer offered."
                    + (f" New programs are available: {', '.join(sorted(opens))}." if opens else "") + "\n")
            f.write("\tprestige = Significant\n\tmaxCompletions = 1\n\tmaxSimultaneous = 1\n")
            f.write("\tminExpiry = 0\n\tmaxExpiry = 0\n\tdeadline = 0\n")
            # No autoAccept: this has to be visible in Mission Control (see the file header).
            # Not declinable/cancellable either — there is no reason to throw a bonus away, and a
            # declined offer would be gone for good (maxCompletions = 1).
            f.write("\tdeclinable = false\n\tcancellable = false\n")
            f.write(f"\trewardFunds = {round(p['retained']):d}\n")
            f.write("\trewardScience = 0\n\trewardReputation = 0\n\tadvanceFunds = 0\n\tfailureFunds = 0\n")
            f.write("\n\tPARAMETER\n\t{\n\t\tname = done\n\t\ttype = AXEInstant\n"
                    "\t\ttitle = Close out the program\n\t}\n")
            # Fires on completed, not accepted — see Source/AXE/Contracts/ConcludeProgram.cs.
            f.write("\n\tBEHAVIOUR\n\t{\n\t\tname = conclude\n\t\ttype = ConcludeProgram\n"
                    f"\t\tprogram = {p['name']}\n\t}}\n")
            f.write("\n\tREQUIREMENT\n\t{\n\t\tname = ProgramActive\n\t\ttype = ProgramActive\n"
                    f"\t\tprogram = {p['name']}\n\t}}\n")
            groups = p.get("objective_groups") or [([o], 1) for o in p["objectives"]]
            for members, count in groups:
                if len(members) == 1:
                    o = members[0]
                    f.write(f"\n\tREQUIREMENT\n\t{{\n\t\tname = Complete_{o}\n\t\ttype = CompleteContract\n"
                            f"\t\tcontractType = {o}\n\t}}\n")
                    continue
                # Mutually exclusive objectives: completing one locks the others out for good,
                # so ANDing them demands the impossible and strands the programme forever.
                # AtLeast passes once `count` children are met (CC AtLeastRequirement).
                f.write(f"\n\tREQUIREMENT\n\t{{\n\t\tname = Complete_AtLeast{count}_{'_'.join(members)}\n"
                        f"\t\ttype = AtLeast\n\t\tcount = {count}\n")
                for o in members:
                    f.write(f"\n\t\tREQUIREMENT\n\t\t{{\n\t\t\tname = Complete_{o}\n"
                            f"\t\t\ttype = CompleteContract\n\t\t\tcontractType = {o}\n\t\t}}\n")
                f.write("\t}\n")
            f.write("}\n\n")

    with open(OUT_OBJ, "w", encoding="utf-8", newline="\n") as f:
        f.write(f"""// ============================================================================
// RP-AXE — staged programme funds. GENERATED by tools/build_economy.py; do not hand-edit.
//
// A programme's completion budget, paid out ACROSS its objectives instead of only at the end. Each
// of the {len(obj_pay)} contracts below carries one slice of its programme's completion pot; the Program
// Bonus in AxeProgramCompletion.cfg keeps one more slice, so the split is `objectives + 1`.
//
// WHY (docs/ECONOMY.md §11): {sum(1 for p in progs if not p["caps"])} of {len(progs)} programmes have no capstone, so they used to pay
// nothing at all until every objective was flown — and EarlySatellites, EarthObservationScience1 and
// CommNetwork are three such programmes in a row at the applications-satellite era, straight after
// two sounding-rocket programmes that both paid at their midpoint. A player who had just been paid
// halfway through two programmes then hit fourteen launches with no income. §10 fixed how MUCH the
// early game earns; this fixes WHEN inside a programme it arrives. The lifetime total is unchanged.
//
// Capstones are NOT here — they are paid from their own pot in AxeCapstoneFunds.cfg, and the
// generator asserts the two key sets are disjoint. Both files use `%rewardFunds` (set-or-create),
// which OVERWRITES; two patches on one contract would silently keep the last, not the sum.
//
// Every contract below is `maxCompletions = 1` in the merged cache — verified, and the check that
// matters, because a repeatable contract carrying funds would be farmable. That is the invariant
// docs/ECONOMY.md §3 states as "nothing repeatable-without-a-launch pays anything, ever".
//
// Where one contract is an objective of two programmes ({len([o for o in obj_pay if sum(1 for q in progs if o in q['staged']) > 1])} of them), it is paid once from the
// richer programme's claim; the other programme keeps that slice on its own Program Bonus, so no
// funds are created or lost.
//
// Design overlay, not an edit to seed/ — that folder is re-vendored verbatim by tools/sync-seed.ps1
// and any in-place change would be clobbered.
// ============================================================================

""")
        for o, (amount, owner) in sorted(obj_pay.items(), key=lambda kv: (kv[1][1], kv[0])):
            title = seed.get(o, ("", ""))[1] or o
            f.write(f"// {esc(title)} — objective of {owner}\n")
            f.write(f"@CONTRACT_TYPE[{o}]:NEEDS[ContractConfigurator]:FOR[RP-AXE]\n{{\n")
            f.write(f"\t%rewardFunds = {round(amount):d}\n}}\n\n")

    # ---- what a programme is worth, stated on its charter -------------------------------------
    # The completion bonus and the capstone are both invisible until you have already done the work:
    # the bonus is not offered until every objective is met, and a capstone looks like any other
    # mission. So the one moment a player chooses between programmes -- accepting a "Begin Program"
    # charter -- was also the one moment nothing said what the choice was worth.
    cap_of = {}
    for c, (amount, owner) in cap_pay.items():
        cap_of.setdefault(owner, []).append((c, amount))
    unpriced = sorted(n for n, pg in charters.items() if pg not in by_name)
    uncharted = sorted(set(by_name) - set(charters.values()))

    with open(OUT_VALUE, "w", encoding="utf-8", newline="\n") as f:
        f.write(f"""// ============================================================================
// RP-AXE — programme value, shown on the charter. GENERATED by tools/build_economy.py; do not hand-edit.
//
// Adds a `notes` line to each hand-authored "Begin Program: X" contract in ActivatePrograms.cfg
// stating what that programme pays. Both of AXE's funds contracts are invisible until the work is
// already done — the completion bonus is not offered until every objective is met, and a capstone
// is not marked as anything special in the mission list — so accepting a charter, the one moment
// the player is actually choosing between programmes, told them nothing about the stakes.
//
// `notes` and not `description`: the flavour text is hand-authored and this file is regenerated, so
// appending to `description` would either need fragile MM regex surgery or would silently revert an
// edited line back to whatever the generator last saw. `notes` is a separate field that Contract
// Configurator copies to the contract at generation (`ConfiguredContract.notes = contractType.notes`)
// and stock renders under the briefing (`Contract.MissionNotes`), both verified by decompile.
//
// The figures are BASE `rewardFunds`. What is actually paid is scaled by contract prestige and the
// preset's FundsGainMultiplier (docs/ECONOMY.md §3) — 1.5x on Normal for the Significant-prestige
// completion bonus — so the note says "at least", which is true on every preset except Hard (0.8x
// gain, and 1.25 x 0.8 = 1.0x, still not less).
//
// Charter -> programme comes from each charter's own ActivateProgram behaviour, not from its name:
// AXE_Begin_EarlySatellitesHeavy charters EarlySatellites-Heavy.
// ============================================================================

""")
        for cname in sorted(charters, key=lambda n: -by_name[charters[n]]["budget"]
                            if charters[n] in by_name else 0):
            program = charters[cname]
            p = by_name.get(program)
            if p is None:
                f.write(f"// {cname} -> {program}: no funded programme upstream, nothing to state.\n\n")
                continue
            caps = cap_of.get(program, [])
            paid = sum(a for _, a in caps)
            mine = [o for o in p["staged"] if obj_pay.get(o, (0, ""))[1] == program]
            bits = []
            if caps:
                names = " and ".join(esc(seed.get(c, ("", ""))[1] or c) for c, _ in caps)
                bits.append(f"{round(paid):,d} on its capstone mission, {names}")
            if mine:
                bits.append(f"{round(p['stage'] * len(mine)):,d} spread across its "
                            f"{len(mine)} objective{'s' if len(mine) > 1 else ''} as you fly them "
                            f"({round(p['stage']):,d} each)")
            bits.append(f"{round(p['retained']):,d} as a bonus once every objective is met")
            worth = (f"Worth at least {round(p['budget']):,d} funds: "
                     + ", and ".join([", ".join(bits[:-1]), bits[-1]] if len(bits) > 1 else bits)
                     + ".")
            f.write(f"// {program} — budget {p['budget']:,.0f}; {len(p['objectives'])} objective(s)\n")
            f.write(f"@CONTRACT_TYPE[{cname}]:NEEDS[ContractConfigurator]:FOR[RP-AXE]\n{{\n")
            # The tail states how the programme ENDS. It has to be here rather than left unsaid,
            # because chartering is the one moment the player chooses, and the previous wording
            # ("Chartering is permanent: the program stays active for the rest of the career") became
            # false the moment conclusion shipped. Three halves of the promise now matter: nothing
            # forces you to conclude and nothing expires, concluding is one-way, and concluding is
            # how the programs below this one get chartered at all.
            opens = openers(succ, by_name, program)
            unlock = (f" Concluding it is also what charters {', '.join(sorted(opens))}."
                      if opens else "")
            f.write(f"\t%notes = {worth} Your difficulty settings scale rewards on top of that, so "
                    f"the funds that land run higher. Once every objective is met you can conclude "
                    f"the program to collect that bonus, which closes it out — its missions stop "
                    f"being offered, including the repeatable ones.{unlock} Nothing expires, so the "
                    f"program stays active for as long as you want to keep flying it."
                    f"\n}}\n\n")

    paid_caps = sum(a for a, _ in cap_pay.values())
    paid_objs = sum(a for a, _ in obj_pay.values())
    paid_done = sum(p["retained"] for p in progs)
    # Gate, same shape as the dangling-reference checks elsewhere: a charter whose programme is not
    # funded states nothing, and a funded programme with no charter can never be started at all.
    for n in unpriced:
        print(f"WARNING: charter {n} activates {charters[n]}, which is not a funded programme — "
              f"its value note is empty.")
    for n in uncharted:
        print(f"WARNING: programme {n} is funded but no charter activates it — unreachable.")
    for prog, obj, gate in pruned:
        why = ("is not in seed/ at all" if gate is None else
               f"is gated by {' or '.join(gate)}, none of which is chartered")
        print(f"WARNING: dropped objective {obj} from {prog} — it {why}, so it can never be "
              f"completed and would leave {prog} impossible to conclude.")
    for name, kind, objs in derived:
        print(f"note: {name} has no OBJECTIVES upstream — derived {len(objs)} objective(s) "
              f"from {kind} labels: {', '.join(objs)}")
    for name, n_members in dropped:
        if n_members == 0:
            print(f"note: {name} is funded upstream but has no contracts in seed/ — not an AXE "
                  f"programme, skipped")
        else:
            print(f"WARNING: {name} is funded and has {n_members} member contract(s) but no "
                  f"OBJECTIVES and none labelled CAPSTONE/REQUIRED — it pays NOTHING.")
    print(f"scalar = {channel1:,.0f} / {total:,.0f} = {k:.5f}"
          f"   (budget ∝ baseFunding^{FUNDING_EXPONENT}; denominator is the sum of those weights)")
    print(f"  {len(cap_pay)} capstone rewards   {paid_caps:>12,.0f}")
    print(f"  {len(obj_pay)} staged objectives {paid_objs:>12,.0f}")
    print(f"  {len(progs)} completion bonuses {paid_done:>12,.0f}")
    print(f"  Channel 1 total               {paid_caps + paid_objs + paid_done:>12,.0f}"
          f"  (target {channel1:,.0f})")
    print(f"  Channel 2 (Administration)    {TARGET_LIFETIME - channel1:>12,.0f}")
    nocap = [p for p in progs if not p["caps"]]
    print(f"  {len(nocap)} programmes have no capstone; they now pay over "
          f"{min(len(p['staged']) + 1 for p in nocap)}–{max(len(p['staged']) + 1 for p in nocap)} "
          f"instalments instead of 1")
    print(f"\nwrote {os.path.relpath(OUT_CAPS, REPO)}\n      {os.path.relpath(OUT_DONE, REPO)}"
          f"\n      {os.path.relpath(OUT_OBJ, REPO)}"
          f"\n      {os.path.relpath(OUT_VALUE, REPO)}  ({len(charters) - len(unpriced)}"
          f"/{len(charters)} charters priced)")
    early = sorted(progs, key=lambda q: q["funding"])[:2]
    print("\nearly-game check (the launchpad problem):")
    for p in early:
        cap = f", capstone {p['capstone_pot']:,.0f}" if p["caps"] else ""
        print(f"  {p['name']:<24} budget {p['budget']:>8,.0f}  (completion {p['completion']:,.0f}{cap})")
    # The pad's first purchase is upgrades[1], NOT upgrades[0]: KSP charges
    # upgradeLevels[level+1].levelCost, so the leading array entry is the starting level's own cost
    # and is never paid. This check used to read 19,000 off that dead slot; the 25 t -> 75 t step
    # really costs 40,000 (it was 75,000 before the 2026-07-28 re-shape). Keep it in sync with
    # design/Settings/AxeFacilities.cfg by hand — CBK config is not importable from here.
    PAD_FIRST_STEP = 40_000
    combined = sum(p["budget"] for p in early)
    print(f"  combined {combined:,.0f} vs 15,000 start + {PAD_FIRST_STEP:,} pad 25t->75t"
          f"   -> {'OK' if 15_000 + combined >= PAD_FIRST_STEP else 'SHORT'}")


if __name__ == "__main__":
    main()
