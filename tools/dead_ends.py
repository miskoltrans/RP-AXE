#!/usr/bin/env python3
"""dead_ends -- every engine node that leads nowhere, and whether it earns that.

The rule (docs/PLAN-CHOICES.md): a dead end is only fine as a big trade-off. So for each leaf with engines this asks the same
question as choice_walk.py: at its own tier and up to two later, is one of its engines the best for some mission, and by how
much over the best a player can have WITHOUT this node?
  EARNS IT   at least 15% better at something, or the only engine that can do it
  THIN       the best, or within 10% of it, but by less than 15%
  POINTLESS  never within 10% of the best
  NOT JUDGED solids, jets, electric and nuclear engines, and engines without reliability data: no fair number for them here
             (tools/other_engines.py judges solids, jets, electric engines and thruster fuels against their own kind)
Tiers 14 and up are the end of the tree: something has to be last there, so those are listed but not counted.

`python tools/dead_ends.py` (15 s, no KSP). Needs a merged ModuleManager.ConfigCache.
"""
import collections, os, re, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import choice_walk as cw

BIG, NEAR, END = .15, .10, 14


def kind(w, cache_parts, n):
    """What the node's unjudged engines are, from their propellants."""
    out = collections.Counter()
    for p in w.tree.nodes[n].get("parts") or []:
        for props in cache_parts.get(p, []):
            out["solid" if any(re.search(r"HTPB|PBAN|PSPC|CTPB|HNIW|NGNC|Solid|PUPE|PVC", x) for x in props) else
                "electric" if "ElectricCharge" in props else "jet" if "IntakeAir" in props else
                "nuclear" if "EnrichedUranium" in props else "other"] += 1
    return ", ".join(k for k, _ in out.most_common())


def main():
    w = cw.Walk(); T = w.tree
    cache = cw.tb.parse_cache(cw.tb.CACHE)
    engines = {}
    for p in cache["PART"]:
        pr = [sorted({x.get("name") for x in m.find("PROPELLANT")}) for m in p.find("MODULE") if (m.get("name") or "").startswith("ModuleEngines")]
        if pr:
            engines[p.get("name")] = [[x for x in q if x] for q in pr]
    mine = collections.defaultdict(list)
    for e in w.eng:
        mine[e.node].append(e)
    rows = []
    for n, d in T.nodes.items():
        eng_parts = [p for p in d.get("parts") or [] if p in engines]
        cards = [u[10:] for u in d.get("upgrades") or [] if u.startswith("RFUpgrade_")]
        if n == "start" or T.kids[n] or not (eng_parts or cards):
            continue
        best = None
        for t in range(max(1, T.tier(n)), min(T.tier(n) + cw.LATER, w.top) + 1):
            for j in cw.JOBS:
                rank = w.leaders(j, t)
                a = next((x for x in rank if x[1].node == n), None); b = next((x for x in rank if x[1].node != n), None)
                if a:
                    lead = b[0].score / a[0].score - 1 if b else 9.99
                    if best is None or lead > best[0]:
                        best = (lead, j, t, a[1], b and b[1])
        v = ("NOT JUDGED" if best is None else "EARNS IT" if best[0] >= BIG else "THIN" if best[0] >= -NEAR / (1 + NEAR) else "POINTLESS")
        rows.append((T.tier(n), v, n, T.cost.get(n, 0), eng_parts, cards, best, len(d.get("parts") or []) - len(eng_parts)))
    rows.sort(key=lambda r: (r[0] >= END, r[0], r[1], r[2]))
    count = collections.Counter(r[1] for r in rows if r[0] < END)
    print(f"{len(rows)} engine nodes lead nowhere; below tier {END}: " + ", ".join(f"{v} {k}" for k, v in count.most_common()))
    for t, v, n, cost, parts, cards, best, other in rows:
        why = kind(w, engines, n) if best is None else (
            f"{cw.label(best[3])}, {best[1].role} {best[1].text}: " + (f"{best[0]:+.0%} vs {cw.label(best[4])}" if best[4] else "the only one that can"))
        print(f"T{t:<2} {v:10} {T.title(n)} [{n}] {cost:.0f} | {len(parts)} engines, {len(cards)} upgrades, {other} other | from {','.join(T.nodes[n].get('parents') or [])} | {why}")


if __name__ == "__main__":
    main()
