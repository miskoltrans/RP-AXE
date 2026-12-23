#!/usr/bin/env python3
"""Mix RP-1's contracts with ours, and know at any time where each one stands. Guide: docs/contracts/README.md

    python tools/contracts.py report             what RP-1 changed since each contract was last reviewed
    python tools/contracts.py report --full      the same, with every changed setting
    python tools/contracts.py accept NAME... --verdict keep --note "why"
    python tools/contracts.py accept --rest      everything still open: keep the verdict it has (new ones: keep)
    python tools/contracts.py check              gate, exit 1 on a problem (this is the one to run before a commit)
    python tools/contracts.py check --cache F    the same on a merged ModuleManager.ConfigCache (exact, needs a boot)

THE TABLE, manifest/contract-verdicts.tsv, has one row per RP-1 contract:
    keep     RP-1's contract as it is (money and other generated patches do not count)
    adjust   RP-1's contract plus at least one hand-written patch of ours in design/
    replace  RP-1's is switched off and the AXE_ contract named first in the note takes its place
    skip     never offered in RP-AXE, on purpose; the note says why
`reviewed` is the RP-1 version the verdict was given for. After a refresh every contract RP-1 touched is "open"
until it is accepted again, and `check` fails while one is open.

The verdict is not just a label: `check` compares it with what the configs really do, so a contract marked
`keep` that can never be offered, or `skip` that can, is an error.
"""
import argparse
import csv
import io
import re
import subprocess
import sys
import tarfile
from collections import Counter, defaultdict
from fnmatch import fnmatchcase
from pathlib import Path

REPO = Path(__file__).resolve().parent.parent
AXE = REPO / "GameData/RP-AXE"
SEED = AXE / "seed/Contracts"
OWN = AXE / "design/Contracts/Axe"
CARDS = REPO / "docs/contracts"
TABLE = REPO / "manifest/contract-verdicts.tsv"
RP1 = REPO.parent / "RP-1"
INSTANCE = REPO.parent / "Instance/GameData"
COLUMNS = ["contract", "program", "kind", "title", "verdict", "note", "reviewed"]
VERDICTS = ("keep", "adjust", "replace", "skip")
TEXT_KEYS = {"title", "description", "genericDescription", "synopsis", "completedMessage", "notes",
             "genericTitle", "failureMessage"}
SWITCHED_OFF = {"CommercialApplications1", "CommercialApplications2", "GEOCommNetwork", "CrewedOrbit"}   # off in RP-1 too
QUIET_KEYS = {"sortKey", "define", "vessel"}          # list order and internal labels: no effect on play


# ---------------------------------------------------------------- config parsing

class Node:
    def __init__(self, name):
        self.name, self.values, self.nodes, self.src = name, [], [], ""

    def get(self, key):
        return next((v for k, v in self.values if k == key), None)

    def all(self, key):
        return [v for k, v in self.values if k == key]

    def children(self, name):
        return [n for n in self.nodes if n.name == name]

    def walk(self):
        for n in self.nodes:
            yield n
            yield from n.walk()


def parse(text, src=""):
    root = Node("root")
    stack, pending = [root], None
    for raw in text.lstrip("\ufeff").splitlines():
        line = re.sub(r"(?<!:)//.*", "", raw).strip()
        # a value may hold braces (expressions, rich text); node headers with [..=..] do not occur here
        toks = [line] if re.match(r"^[^{}\[\]]*=", line) and not re.match(r"^\w+\s*\{", line) \
            else [t.strip() for t in re.split(r"([{}])", line)]
        for tok in toks:
            if not tok:
                continue
            if tok == "{":
                n = Node(pending or "")
                n.src = src
                stack[-1].nodes.append(n)
                stack.append(n)
                pending = None
            elif tok == "}":
                pending = None
                if len(stack) > 1:
                    stack.pop()
            elif "=" in tok:
                k, v = tok.split("=", 1)
                stack[-1].values.append((k.strip(), v.strip()))
                pending = None
            else:
                pending = tok
    return root


def read_dir(folder):
    for p in sorted(folder.rglob("*.cfg")):
        yield p.relative_to(REPO).as_posix(), p.read_text(encoding="utf-8", errors="replace")


def contracts_in(files):
    """[(path, text)] -> {name: Node}. A name defined twice gets `name@group` for every copy."""
    found = [n for path, text in files for n in parse(text, path).nodes
             if n.name.split(":")[0] == "CONTRACT_TYPE" and n.get("name")]
    dup = {k for k, c in Counter(n.get("name") for n in found).items() if c > 1}
    return {(f"{n.get('name')}@{n.get('group')}" if n.get("name") in dup else n.get("name")): n for n in found}


# ---------------------------------------------------------------- ModuleManager selectors (what a patch touches)

def split_top(s):
    out, depth, cur = [], 0, ""
    for ch in s:
        depth += (ch == "[") - (ch == "]")
        if ch == "," and depth == 0:
            out.append(cur)
            cur = ""
        else:
            cur += ch
    return [x.strip() for x in out + [cur] if x.strip()]


def bracket(s, i):
    """s[i] is '['; -> (inside, index after the matching ']')."""
    depth = 0
    for j in range(i, len(s)):
        depth += (s[j] == "[") - (s[j] == "]")
        if depth == 0:
            return s[i + 1:j], j + 1
    return s[i + 1:], len(s)


def selector(s):
    """'NAME[a|b]:HAS[..]:FOR[..]' -> (node name, name patterns or None, HAS text)."""
    m = re.match(r"\w+", s)
    head, i, names = m.group(0), m.end(), None
    if i < len(s) and s[i] == "[":
        inside, i = bracket(s, i)
        names = re.split(r"[|,]", inside)
    j = s.find(":HAS[", i)
    return head, names, bracket(s, j + 4)[0] if j >= 0 else ""


def wild(pattern, value):
    return value is not None and fnmatchcase(value.lower(), pattern.lower().replace("[", "[[]"))


def has(node, text):
    for c in split_top(text):
        op, body = c[0], c[1:]
        if op in "#~":
            m = re.match(r"([\w ]+)(?:\[(.*)\])?$", body)
            hit = any(k == m.group(1) and (m.group(2) is None or wild(m.group(2), v)) for k, v in node.values)
            if hit == (op == "~"):
                return False
        elif op in "@!-":
            name, names, inner = selector(body)
            hit = any(n.name == name and (names is None or any(wild(p, n.get("name") or "") for p in names))
                      and has(n, inner) for n in node.nodes)
            if hit != (op == "@"):
                return False
    return True


def selected(node, head):
    """Does a patch selector (without its operator) pick this node?"""
    kind_, names, cond = selector(head)
    return node.name.split(":")[0] == kind_ and has(node, cond) and \
        (names is None or any(wild(p.strip(), node.get("name") or "") for p in names))


def misses(patch, targets, trail=""):
    """Edit/delete nodes inside a patch that find nothing in any contract the patch picks."""
    for child in patch.nodes:
        if child.name[:1] not in "@!-" or not child.name[1:2].isalpha():
            continue
        head = re.sub(r",\s*(\*|-?\d+)$", "", child.name[1:])
        found = [n for t in targets for n in t.nodes if selected(n, head)]
        if not found:
            yield f"{trail}{child.name}"
        else:
            yield from misses(child, found, f"{trail}{child.name} > ")


def design_patches():
    """[(operator, header, file, generated?, patch node)] for every CONTRACT_TYPE patch in design/."""
    out = []
    for path, text in read_dir(AXE / "design"):
        if "CONTRACT_TYPE" not in text:
            continue
        gen = "GENERATED by" in text[:1500]
        out += [(n.name[0], n.name[1:], path, gen, n) for n in parse(text, path).nodes
                if re.match(r"[@!+%-]CONTRACT_TYPE", n.name)]
    return out


def touched(node, patches):
    """Hand-written design files that change this contract, and whether one deletes it."""
    files, deleted = [], False
    for op, head, path, gen, _ in patches:
        if not selected(node, head):
            continue
        if op in "!-":
            deleted = True
        if not gen and path.split("/")[-1] not in files:
            files.append(path.split("/")[-1])
    return files, deleted


# ---------------------------------------------------------------- the world the contracts live in

def tech_remap():
    text = (AXE / "design/Contracts/AxeContractTechRemap.cfg").read_text(encoding="utf-8")
    return dict(re.findall(r"@REQUIREMENT:HAS\[#tech\[(\w+)\]\]\s*\{\s*@tech = (\w+)", text))


def seed_version():
    text = (AXE / "seed/_README.md").read_text(encoding="utf-8", errors="replace")
    m = re.search(r'"VERSION"\s*:\s*\{\s*"MAJOR"\s*:\s*(\d+)\W+"MINOR"\s*:\s*(\d+)\W+"PATCH"\s*:\s*(\d+)\W+"BUILD"\s*:\s*(\d+)',
                  text) or re.search(r"\bv?(4)\.(\d+)\.(\d+)\.(\d+)\b", text)
    if not m:
        sys.exit("contracts: no RP-1 version stamp in seed/_README.md; run tools/sync-seed.ps1")
    return ".".join(m.groups())


def upstream(version):
    """RP-1's own contracts at a tag, from the local clone."""
    r = subprocess.run(["git", "-C", str(RP1), "archive", f"v{version}", "GameData/RP-1/Contracts"], capture_output=True)
    if r.returncode:
        sys.exit(f"contracts: cannot read RP-1 v{version} from {RP1}: {r.stderr.decode(errors='replace').strip()}")
    with tarfile.open(fileobj=io.BytesIO(r.stdout)) as tar:
        return contracts_in((m.name, tar.extractfile(m).read().decode("utf-8", "replace"))
                            for m in tar if m.name.endswith(".cfg"))


def kind(node):
    m = re.search(r"Type:\s*<color=[^>]*>\s*([^<]+?)\s*</color>", node.get("description") or "", re.I)
    return m.group(1).lower() if m else ""


def programs_of(node):
    return sorted({p for r in node.walk() if r.name == "REQUIREMENT" and r.get("type") == "ProgramActive"
                   for p in r.all("program")})


class World:
    """All contract types that exist at runtime, and which of them can ever be offered."""

    def __init__(self, cache=None):
        self.exact = cache is not None
        self.patches = design_patches()
        self.seed = contracts_in(read_dir(SEED))
        self.remap = {} if self.exact else tech_remap()
        if self.exact:
            text = Path(cache).read_text(encoding="utf-8", errors="replace")
            self.live = {n.get("name"): n for uc in parse(text).nodes if uc.name == "UrlConfig"
                         for n in uc.nodes if n.name == "CONTRACT_TYPE" and n.get("name")}
        else:
            self.live = {n.get("name"): n for n in self.seed.values() if not touched(n, self.patches)[1]}
            self.live.update(contracts_in(read_dir(AXE / "design")))
        self.techs = set(re.findall(r"\bid = (\S+)", (AXE / "design/Tree/AxeTechTree.cfg").read_text(encoding="utf-8")))
        self.charter = {b.get("program"): n for n, c in self.live.items()
                        for b in c.children("BEHAVIOUR") if b.get("type") == "ActivateProgram"}
        self.closer = {b.get("program"): n for n, c in self.live.items()
                       for b in c.children("BEHAVIOUR") if b.get("type") == "ConcludeProgram"}
        self.offered = set()
        while True:                                   # grow until nothing new can be offered
            more = {n for n, c in self.live.items() if n not in self.offered and all(self.met(r) for r in c.children("REQUIREMENT"))}
            if not more:
                break
            self.offered |= more

    def met(self, r):
        """Can this requirement ever be met? Optimistic about everything a player can do."""
        kids = [self.met(c) for c in r.children("REQUIREMENT")]
        t = r.get("type")
        if (r.get("invertRequirement") or "").lower() == "true":
            return True
        if t == "Any":
            return any(kids) if kids else True
        if t == "AtLeast":
            return sum(kids) >= int(r.get("count") or 1)
        if t == "ProgramActive":
            return all(self.charter.get(p) in self.offered for p in r.all("program"))
        if t == "ProgramConcluded":
            return all(self.closer.get(p) in self.offered for p in r.all("program"))
        if t in ("CompleteContract", "AcceptContract") and r.get("contractType"):
            return r.get("contractType") in self.offered
        if t == "TechResearched":
            return all(self.remap.get(x, x) in self.techs for x in r.all("tech"))
        return all(kids)

    def why_not(self, node):
        """Plain reasons a contract can never be offered."""
        out = []

        def leafs(r):
            if self.met(r):
                return
            sub = [c for c in r.children("REQUIREMENT") if not self.met(c)]
            if sub:
                for c in sub:
                    leafs(c)
            elif r.get("program"):
                out.append("program " + "/".join(r.all("program")) + (" is switched off, in RP-1 too" if set(r.all("program"))
                                                                     <= SWITCHED_OFF else " does not exist"))
            elif r.get("contractType"):
                out.append("needs " + r.get("contractType"))
            else:
                out.append(f"{r.get('type')} {r.get('tech') or ''}".strip())
        for r in node.children("REQUIREMENT"):
            leafs(r)
        return "; ".join(dict.fromkeys(out))


# ---------------------------------------------------------------- the table

def load_table():
    if not TABLE.exists():
        return {}
    with TABLE.open(encoding="utf-8", newline="") as f:
        return {r["contract"]: r for r in csv.DictReader(f, delimiter="\t")}


def save_table(rows):
    with TABLE.open("w", encoding="utf-8", newline="") as f:
        w = csv.DictWriter(f, COLUMNS, delimiter="\t", lineterminator="\n")
        w.writeheader()
        w.writerows(sorted(rows.values(), key=lambda r: (r["program"], r["contract"].lower())))


def truth(world, name):
    """(verdicts the configs allow, reason) for an RP-1 contract."""
    node = world.seed[name]
    files, deleted = touched(node, world.patches)
    if deleted:
        return ("skip", "replace"), "deleted by " + ", ".join(files)
    if node.get("name") not in world.offered:
        return ("skip", "replace"), world.why_not(node)
    files = [f for f in files if f not in ("AxeContractTechRemap.cfg",)] + \
            [f for f in files if f == "AxeContractTechRemap.cfg"]
    return (("adjust",), ", ".join(files)) if files else (("keep",), "")


# ---------------------------------------------------------------- report

def flat(node, path=""):
    seen = Counter()
    for k, v in node.values:
        yield f"{path}{k}", re.sub(r"\s+", " ", v)
    for c in node.nodes:
        label = c.name + (f" {c.get('name')}" if c.get("name") else "")
        seen[label] += 1
        yield from flat(c, f"{path}{label}{'' if seen[label] == 1 else ' #' + str(seen[label])} > ")


def compare(old, new):
    """-> (changed settings, text changed?) between two versions of one contract."""
    a, b = Counter(flat(old)), Counter(flat(new))
    last = lambda p: p.rsplit("> ", 1)[-1].strip()
    lines, text = [], False
    for sign, diff in (("-", a - b), ("+", b - a)):
        for (path, value), _ in diff.items():
            if last(path) in TEXT_KEYS:
                text = True
            elif last(path) not in QUIET_KEYS:
                lines.append((path, sign, value))
    return sorted(lines, key=lambda x: (x[0], x[1] == "+")), text


def changes(table, version):
    """{contract: ('new'|'changed'|'text'|'removed', lines)} since the version each one was reviewed for."""
    now, out, old = upstream(version), {}, {}
    for name in now:
        row = table.get(name)
        if row is None:
            out[name] = ("new", [])
        elif row["reviewed"] != version:
            then = old.setdefault(row["reviewed"], None) or upstream(row["reviewed"])
            old[row["reviewed"]] = then
            if name not in then:
                out[name] = ("new", [])
                continue
            lines, text = compare(then[name], now[name])
            if lines or text:
                out[name] = ("changed" if lines else "text", lines)
    for name in table:
        if name not in now:
            out[name] = ("removed", [])
    return out


def report(args):
    version, table = seed_version(), load_table()
    world, diff = World(), changes(table, version)
    if not diff:
        print(f"Nothing open: every contract is reviewed for RP-1 {version}.")
        return 0
    def group(n):
        node = world.seed.get(n)
        return ("/".join(programs_of(node)) or "no program") if node else table[n]["program"]
    ours = {n for n in diff if table.get(n, {}).get("verdict") in ("adjust", "replace", "skip")}
    print(f"RP-1 {version}: {len(diff)} contract(s) open for review\n")
    for state, head in (("new", "NEW"), ("changed", "CHANGED SETTINGS"), ("text", "TEXT ONLY"), ("removed", "REMOVED")):
        names = sorted((n for n in diff if diff[n][0] == state), key=lambda n: (group(n), n))
        if not names:
            continue
        print(f"== {head} ({len(names)})")
        for n in names:
            node = world.seed.get(n)
            fits = "/".join(truth(world, n)[0]) if node else "delete the row"
            flag = f"   <-- LOOK: ours is '{table[n]['verdict']}' ({table[n]['note']})" if n in ours else ""
            print(f"  {n}  [{group(n)}]  {(node.get('title') if node else table[n]['title']) or ''}  -> {fits}{flag}")
            if args.full or n in ours:
                for path, sign, value in diff[n][1][: None if args.full else 8]:
                    print(f"       {sign} {path} = {value[:140]}")
        print()
    print("Next: accept the ones you decided (accept NAME --verdict ...), then `accept --rest` for all others.")
    return 0


# ---------------------------------------------------------------- accept

def accept(args):
    version, table, world = seed_version(), load_table(), World()
    if args.rest == bool(args.names):
        sys.exit("contracts: name the contracts, or use --rest")
    unknown = [n for n in args.names if n not in world.seed]
    if unknown:
        sys.exit("contracts: not an RP-1 contract in seed/: " + ", ".join(unknown))
    diff = changes(table, version) if args.rest else {}
    gone = [n for n in table if n not in world.seed]
    for n in gone if args.rest else []:
        print(f"removed by RP-1, row deleted: {n}")
        del table[n]
    for n in args.names or world.seed:
        node, row = world.seed[n], table.get(n)
        fits, why = truth(world, n)
        verdict = args.verdict or (row["verdict"] if row else fits[0])
        if verdict not in fits:
            if args.names:
                sys.exit(f"contracts: {n} cannot be '{verdict}': the configs make it {' or '.join(fits)} ({why or 'untouched'})")
            verdict = fits[0]
        note = args.note if args.note is not None else (row["note"] if row and row["verdict"] == verdict else why)
        if n in diff and args.rest and not row:
            print(f"new: {n} -> {verdict}")
        elif row and row["verdict"] != verdict:
            print(f"{n}: {row['verdict']} -> {verdict} ({why})")
        table[n] = dict(contract=n, program="/".join(programs_of(node)), kind=kind(node), title=node.get("title") or "",
                        verdict=verdict, note=note, reviewed=version)
    save_table(table)
    print(f"{TABLE.relative_to(REPO).as_posix()}: {len(table)} contracts, "
          + ", ".join(f"{c} {v}" for v, c in Counter(r["verdict"] for r in table.values()).most_common()))
    return 0


# ---------------------------------------------------------------- check

def known_types():
    """Type names that exist: AXE's own from source, the rest looked up in the instance's DLLs."""
    src = "".join(p.read_text(encoding="utf-8-sig") for p in (REPO / "Source/AXE").rglob("*.cs"))
    own = set(re.findall(r"class (\w+(?:Factory|Requirement))\b", src))
    blob = b"".join(p.read_bytes() for d in ("ContractConfigurator", "Skopos") for p in (INSTANCE / d).rglob("*.dll"))
    return own, blob


def check(args):
    problems, notes = defaultdict(list), []
    world, table, version = World(args.cache), load_table(), seed_version()

    # --- the table
    for n in world.seed:
        row = table.get(n)
        if row is None:
            problems["no verdict yet"].append(n)
            continue
        if row["reviewed"] != version:
            problems[f"not reviewed for RP-1 {version}"].append(f"{n} (last: {row['reviewed']})")
        fits, why = truth(world, n)
        if row["verdict"] not in fits:
            problems["verdict does not match the configs"].append(
                f"{n}: table says {row['verdict']}, configs say {' or '.join(fits)} ({why or 'untouched'})")
        if row["verdict"] in ("skip", "replace") and not row["note"].strip():
            problems["skip/replace without a reason"].append(n)
        if row["verdict"] == "replace" and (row["note"].split() or [""])[0].rstrip(":,") not in world.live:
            problems["replace must name our contract first in the note"].append(n)
    problems["row for a contract RP-1 no longer has"] += [n for n in table if n not in world.seed]

    # --- our patches still find what they patch (RP-1 may have renamed or rearranged it)
    def remapped(node):
        """The contract as later patches see it: with our tech names."""
        out = Node(node.name)
        out.values = [(k, world.remap.get(v, v) if k == "tech" else v) for k, v in node.values]
        out.nodes = [remapped(n) for n in node.nodes]
        return out
    if not world.exact:                               # the merged cache already has them applied
        pool = list(world.seed.values()) + [c for n, c in world.live.items() if c.src.startswith("GameData/RP-AXE/design")]
        later = [remapped(c) for c in pool]
        for op, head, path, _, patch in world.patches:
            if "maintenance_" in head:                # Skopos copies made by a patch, not in any file
                continue
            hits = [c for c in pool if selected(c, head)] or [c for c in later if selected(c, head)]
            where = path.split("/")[-1]
            if not hits:
                problems["our patch matches no contract"].append(f"{where}: {op}{head}")
                continue
            names = {c.get("name") for c in hits}
            dead = list(misses(patch, hits))
            if dead:
                dead = [d for d in dead if d in set(misses(patch, [c for c in later if c.get("name") in names]))]
            problems["our patch edits something the contract no longer has"] += [f"{where}: {op}{head} > {d}" for d in dead]

    # --- what the contracts refer to
    groups = {g.get("name") for d in (SEED, AXE / "design") for path, text in read_dir(d) if "CONTRACT_GROUP" in text
              for g in parse(text).walk() if g.name == "CONTRACT_GROUP"}
    exps = {e.get("id") for path, text in read_dir(AXE) if "EXPERIMENT_DEFINITION" in text
            for e in parse(text).walk() if e.name.split(":")[0] == "EXPERIMENT_DEFINITION"}
    own, blob = known_types() if INSTANCE.exists() else (set(), b"")
    agents, merged = None, INSTANCE / "ModuleManager.ConfigCache"
    if merged.exists():
        text = merged.read_text(encoding="utf-8", errors="replace")
        agents = set(re.findall(r"\n\s*AGENT\s*\n\s*\{\s*\n\s*name = ([^\n]+)", text))
        agents |= {a.get("name") for path, cfg in read_dir(AXE) if re.search(r"^AGENT\b", cfg, re.M)
                   for a in parse(cfg).nodes if a.name == "AGENT"}
        exps |= set(re.findall(r"EXPERIMENT_DEFINITION\s*\{\s*id = (\S+)", text))
    else:
        notes.append("no dev instance: contract types, agents and stock experiments were NOT checked")
    # `define` names are shared by the whole contract set: one contract may track another's vessel
    defined = {v for c in world.live.values() for p in c.walk() for v in p.all("define")}
    for n, c in world.live.items():
        if n not in world.offered:
            continue
        if c.get("group") and c.get("group") not in groups:
            problems["unknown group"].append(f"{n}: {c.get('group')}")
        if agents is not None and c.get("agent") and c.get("agent") not in agents:
            problems["unknown agent"].append(f"{n}: {c.get('agent')}")
        for p in c.walk():
            t = p.get("type")
            suffix = {"PARAMETER": "Factory", "BEHAVIOUR": "Factory", "REQUIREMENT": "Requirement"}.get(p.name)
            if suffix and t and blob and t + suffix not in own and (t + suffix).encode() not in blob:
                problems["contract check we do not have"].append(f"{n}: {p.name} {t}")
            if p.name == "REQUIREMENT" and t == "TechResearched":
                problems["tech node we do not have"] += [f"{n}: {x}" for x in p.all("tech")
                                                         if world.remap.get(x, x) not in world.techs]
            if p.name == "REQUIREMENT" and p.get("program"):
                problems["program we do not have"] += [f"{n}: {x}" for x in p.all("program")
                                                       if x not in world.charter and x not in SWITCHED_OFF]
            if p.name == "REQUIREMENT" and p.get("contractType") and p.get("contractType") not in world.live \
                    and (p.get("invertRequirement") or "").lower() != "true":
                problems["refers to a contract that does not exist"].append(f"{n}: {p.get('contractType')}")
            if p.name in ("PARAMETER",) and t in ("RP1HasExperiment", "RP1CollectScience", "CollectScience"):
                problems["experiment we do not have"] += [f"{n}: {x}" for x in p.all("experiment")
                                                          if agents is not None and "@" not in x and "[" not in x and x not in exps]
            if p.name == "PARAMETER" and p.get("vessel") and "@" not in p.get("vessel") and p.get("vessel") not in defined:
                problems["vessel name nothing defines"].append(f"{n}: {p.get('vessel')}")
        need = {q for r in c.children("REQUIREMENT") if r.get("type") == "ProgramActive"
                and (r.get("invertRequirement") or "").lower() != "true" for q in r.all("program")}
        if len(need) > 1:
            problems["needs two programs active at once"].append(f"{n}: {', '.join(sorted(need))}")

    # --- launch pads that come free with a program: list, tree and briefing must agree
    texts = {}
    for path, text in read_dir(AXE / "design" / "Tree"):
        for n in parse(text).walk() if "RDNode" in text else ():
            if n.name == "RDNode" and n.get("id"):
                texts[n.get("id")] = (n.get("title") or "", n.get("description") or "")
    pads = [p for path, text in read_dir(AXE / "design" / "Programs") if "AXE_PROGRAM_PADS" in text
            for r in parse(text).nodes if r.name == "AXE_PROGRAM_PADS" for p in r.children("PAD")]
    bad = problems["launch pads and programs disagree"]
    for p in pads:
        tech, progs = p.get("tech"), p.all("program")
        title, text = texts.get(tech, (None, ""))
        if title is None:
            bad.append(f"{tech}: no such tech node")
            continue
        for q in progs:
            charter = world.live.get(world.charter.get(q))
            if charter is None:
                bad.append(f"{tech}: nothing begins program {q}")
                continue
            name = charter.get("title").split(": ", 1)[-1]
            brief = charter.get("description") if world.exact else " ".join(
                v for _, head, _, _, patch in world.patches if selected(charter, head)
                for k, v in patch.values if k.strip("@ ^").startswith("description"))
            if title not in brief:
                bad.append(f"{tech}: the briefing of {name} does not mention {title}")
            if name not in text:
                bad.append(f"{tech}: its R&D text does not mention {name}")
    bad += [f"{t}: a launch pad no program brings" for t in texts
            if t.startswith("gs_") and t != "gs_launchClamps" and t not in {p.get("tech") for p in pads}]

    # --- contracts we wrote ourselves
    mine = contracts_in(read_dir(OWN)) if OWN.exists() else {}
    for n, c in mine.items():
        bad = problems["our own contract breaks a house rule"]
        if not n.startswith("AXE_"):
            bad.append(f"{n}: the name must start with AXE_")
        if Path(c.src).stem != n:
            bad.append(f"{n}: one contract per file, named {n}.cfg")
        if not (CARDS / f"{n}.md").exists():
            bad.append(f"{n}: no card at docs/contracts/{n}.md")
        bad += [f"{n}: no {k}" for k in ("title", "description", "synopsis", "completedMessage", "agent", "group",
                                         "prestige", "sortKey") if not c.get(k)]
        bad += [f"{n}: {k} must be 0, offers never expire" for k in ("minExpiry", "maxExpiry", "deadline") if c.get(k) != "0"]
        if not programs_of(c):
            bad.append(f"{n}: belongs to no program (ProgramActive)")
        if (c.get("rewardFunds") or "0") != "0" and c.get("maxCompletions") != "1":
            bad.append(f"{n}: pays funds more than once")
        if n not in world.offered:
            bad.append(f"{n}: can never be offered ({world.why_not(c)})")

    problems = {k: v for k, v in problems.items() if v}
    for title, items in problems.items():
        print(f"FAIL {title} ({len(items)})")
        for i in items[:40]:
            print(f"       {i}")
        if len(items) > 40:
            print(f"       ... {len(items) - 40} more")
    for n in notes:
        print("NOTE " + n)
    count = Counter(r["verdict"] for r in table.values())
    print(f"{'FAIL' if problems else 'OK'}: {len(world.seed)} RP-1 contracts ({', '.join(f'{count[v]} {v}' for v in VERDICTS)}), "
          f"{len(mine)} of our own; {len(world.offered)} can be offered in a career"
          + ("" if world.exact else " (from source; use --cache after a KSP start for the exact merge)"))
    return 1 if problems else 0


def main():
    sys.stdout.reconfigure(encoding="utf-8")
    ap = argparse.ArgumentParser(description=__doc__.split("\n\n")[0])
    sub = ap.add_subparsers(dest="cmd", required=True)
    p = sub.add_parser("report")
    p.add_argument("--full", action="store_true", help="every changed setting")
    p = sub.add_parser("accept")
    p.add_argument("names", nargs="*")
    p.add_argument("--rest", action="store_true", help="everything still open")
    p.add_argument("--verdict", choices=VERDICTS)
    p.add_argument("--note")
    p = sub.add_parser("check")
    p.add_argument("--cache", help="merged ModuleManager.ConfigCache")
    args = ap.parse_args()
    sys.exit({"report": report, "accept": accept, "check": check}[args.cmd](args))


if __name__ == "__main__":
    main()
