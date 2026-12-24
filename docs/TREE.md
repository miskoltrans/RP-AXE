# RP-AXE Tech Tree — Architecture & Handoff (tree built; P2/P3 realization ongoing)

SSOT for the tree work. Read with [`RESTART.md`](RESTART.md) (roadmap) + [`SCIENCE.md`](SCIENCE.md) (budget).
**TL;DR:** the tree architecture (nodes + flavour + disciplines) is DONE and good — **do not rebuild it.**
It was built out band-by-band to ~500 nodes with all 8 milestone partlists placed (see RESTART.md);
what remains is part-placement realization + economy calibration (P2/P3). §2/§7 (architecture + settled
decisions) are the durable reference; §3 is the record of how the placement approach was resolved.

---

## 1. STATUS

- **P1 — tree architecture: DONE.** `tree/nodes.yaml` (**499 nodes**) + `tree/disciplines.yaml` (**21 lanes**),
  research-paper node names, scatter-by-difficulty homing, convergence web. Compiles clean via
  `tools/build_tree.py`. **This is the keeper.**
  - **✅ Cost total re-blessed 2026-07-28 (`a8a3f49`).** The per-tier table is the locked input
    (SCIENCE.md §4) and the total is an *emergent* output of how many nodes sit at each tier — so the tree
    growing to 499 nodes had moved the emitted total from ~298k to **442,966**, with the T13–16 tail at 36%
    of the tree. Fixed on both levers: **T14–16 rates flattened** to 2900/3200/3500 (shape) and
    **`meta.scalar` = 0.72** (magnitude) → **300,376**, tail 31.8%. Adding nodes at T13+ moves this again —
    `build_tree.py` prints the total and now gates the R&D cost-cap boundaries (`science cap gate`).
- **P2 — part placement: RESOLVED (auto-place-everything abandoned, §3A).** The tree was built out
  band-by-band — band 1 (to orbit) → band 2 (appsats / humans / lunar probes) → band 3 (crewed lunar) —
  hand-homing the iconic parts per milestone while procedural + config-upgrades carry the bulk. **All 8
  milestone partlists are placed** (only RP-1's post-2051 colonization scaffold is deliberately deferred;
  RESTART.md P6). Remaining: realization config + economy calibration (P3).
- **Settled since:** (B) single-root rocketry-default (§3B); (C) convergence relaxed to irreducible
  physics only (§8).

---

## 2. THE ARCHITECTURE (P1 — keep, don't redo)

**Core inversion:** a **discipline** is a field of applied science you fund; **nodes** are real *breakthroughs*
within it; **parts/upgrades are scattered outcomes**, homed at the breakthrough that enabled them. NOT
vehicle-function/era lanes (that's RP-1/ETT).

- **21 lanes** = 20 science disciplines + a **Systems Integration** convergence lane (vehicles-as-convergence
  nodes: capsule, probe bus, lunar lander, station, reusable booster, observatory, nuclear cruiser…; also the
  home for integrated composite parts). Disciplines: Metallurgy · Composite Materials · Propellant Chemistry ·
  Resource Engineering · Cryogenics · Thermodynamics · Fluid Dynamics · **Air-Breathing Propulsion** ·
  Electrical Power · Nuclear Engineering · Aerodynamics · Structures & Mechanisms · **Ground Support** ·
  Robotics · Microelectronics · Computing · Guidance & Control · Telecommunications · Optics & Photonics ·
  Life Support. (Air-Breathing was split out for the aviation lane; Ground Support for the ModularLaunchPads
  subtree — both added after the original 18.)
- **Homing rule = SCATTER BY DIFFICULTY:** a part lives at its *signature breakthrough* (the bottleneck), NOT
  its fuel/function. F-1→Fluid Dynamics (combustion instability), RD-170→Metallurgy (ox-rich superalloys),
  J-2→Cryogenics, hypergolic→Prop Chem. Convergence PARENTS carry the other enabling breakthroughs.
- **Naming rule:** node names the ENABLING BREAKTHROUGH, not the artifact ("Stellar Attitude Determination",
  not "Star Trackers"). Bare device names are artifacts — allowed only when *qualified by the innovation*
  (Inducer-Stabilized Turbopumps, Alkaline Fuel Cells) or a canonical field (GN&C). Research-paper grade,
  nerdy + accurate (education pillar). See memory [[clean-group-names-no-x-and-y]].
- **PARENT rule:** convergence parents = *limiting* breakthroughs only, not routine consumed inputs (drop
  kerosene→F-1; keep cryogen-liquefaction→hydrolox). `anyToUnlock=False` = convergence (ALL parents);
  `True` = multi-entry (ANY). Node payload = `unlocks:{parts, upgrades}`.
- **Tiers 0–10, cost front-loaded** (`meta.tier_cost * scalar`; peak T5–7). Scalar is the P3 balance dial.
- **Parked:** fuel-as-usability-gate (Prop-Chem ladder = fuel timeline; engine usable only when its fuel tier
  is reached; same plugin family as the VISION probe checklist; post-MVP). See RESTART parked ideas.

### Pipeline (compile-from-source)
`tree/nodes.yaml` + `tree/disciplines.yaml` → **`tools/build_tree.py`** →
1. `GameData/RP-AXE/design/Tree/AxeTechTree.cfg` — game form (`@TechTree:FOR[ZZZZZ-AXE-Tree]{ !RDNode,*{} … }`).
2. `AxeTreeMeta.cfg` — `id→{discipline,tier,cost}` + the discipline table, read by the in-game render plugin.
3. `AxePartPlacement.cfg` — `@PART{%TechRequired}` / `@PARTUPGRADE{%techRequired}` (how parts attach in-game).
4. `tree/render/axe-tree.{svg,png}` (graphviz; generated locally, gitignored) + `axe-tree.html` (interactive: click node → its parts).

`build_tree.py` also: validates (unique ids / known disc / parents exist / no cycles); `validate_design()`
non-fatal checks (unreachable, non-forward edge, no-op anyToUnlock, stray roots — **caught several flat-tier
bugs**); `delta_layout()` = barycenter/Sugiyama layered layout (tier=column); merges the placement TSVs into
node unlocks (inline `parts:` seeds win as hand overrides).

### Editor — the HTML render (`tree/render/`)
The tree editor/viewer is the **HTML render** emitted by `build_tree.py`, not an external tool:
- `tree/render/prototype/` — the Canvas-2D renderer (`index.html` + `renderer.js` + generated `tree-data.js`):
  discipline bands, lane-routed arrows, fan endpoints, research-state toggles. This is the **canonical editor**
  and the layout/routing design bench (bands vs sugiyama, lane vs stock elbow).
- `tree/render/axe-tree.html` — lightweight click-a-node → its-parts viewer; `axe-tree.{svg,png}` = graphviz
  review render.

Both are **generated snapshots**: edit `tree/nodes.yaml` → `python tools/build_tree.py` → refresh the browser
(no auto-rebuild / no watcher). The same build emits `AxeTreeMeta.cfg`, so the **in-game R&D render** (the AXE
plugin ports this exact layout into KSP — see [`RENDER-PORT.md`](RENDER-PORT.md)) never drifts from the HTML.

> **Sacked:** the old `linuxgurugamer/ksp-techtree-edit` + `AxeTechTree.editor.cfg` path. A standalone editor
> `TechTree{}` shipped in GameData was aggregated by KSP's `GetConfigNodes("TechTree")` and **doubled every
> node in-game** (54 → 108). The HTML render is the editor now; `build_tree.py` no longer emits `.editor.cfg`.

---

## 3. HOW THE OPEN PROBLEMS WERE RESOLVED (record)

### A. PLACEMENT PIVOT — auto-placing all 1820 parts does not work
**Why it fails:** RP-1 dumps ~460 parts at `start` (no era signal to tier on); the set is variant-heavy (241
ROEngines w/ configs, 233 ModularLaunchPads, 172 ROCapsules — near-duplicates, not distinct breakthroughs);
scatter-by-difficulty needs a *per-part judgment* ("what made THIS engine hard") that no heuristic derives
(~73% of parts are the judgment kind). Result: lumps (139 hypergolics / 132 structures on one node) + 181/238
empty nodes + endless overrides. **The mismatch is 1:1 placement of the whole variant-mass, not the tree.**

**Proposed new direction (aligns with VISION: "procedural is the workhorse; cut filler variants; iconic parts
earn their place"):**
1. **Home only the ICONIC/representative parts** (the few hundred that teach a design or carry an aha), placed
   thoughtfully — mostly by hand via the cluster review.
2. **Procedural + upgrades carry the bulk** — procedural tanks/structures unlock at capability nodes; engine
   variants ride their config-upgrades (already wired: upgrade→its engine's node).
3. **Off-tree / cut the non-tech mass** — launchpads (233 MLP), ground support, uncurated → `experimental`
   node (already done) or cut.
4. **Likely implies re-curating the manifest** (is 1820 too many? cut variants) — a T1 revisit, OR keep the
   manifest but only PLACE the iconic subset on-tree.

**RESOLVED — this is the path taken.** The manifest was kept at 1820, but only the representative/iconic
subset is PLACED on-tree; procedural + config-upgrades carry the bulk and the rest fall to the
`experimental` catch-all. §3A stands as the record of why auto-place-everything was abandoned.
- Keep the *useful* placement tooling (`cluster_parts.py` review families; `extract_capability.py` thrust/Isp;
  the capability-ladder idea for engines — that part worked). Discard the "auto-route everything" ambition.

### B. TWO TREE ENTRIES (rocketry + x-plane) — ✅ SETTLED: single-root rocketry-default (won't build two roots)
VISION mused about a symmetric "choose x-plane or rocket start"; the DECISION (2026-07-01, early-tree review) is
**rocketry is the default and aviation is an opt-in branch off `start`** — this supersedes the symmetric-choice
idea. Aviation is deliberately roleplay/side-content: it is NOT expected to pay for itself in science (its regime
is the SCIENCE.md-zeroed sub-40 km band), and its reward loop is **special x-plane-program contracts** (money, not
science — see RESTART parked ideas), not a tree change. So `start`'s flavor promise of "whether to fly aeroplanes at
all, is yours to choose" stands as-is. No two-root fork.

### C. LINE CLUTTER — convergence web too dense
The convergence pass raised cross-discipline edges 11→35 (great for the VISION web) but the render/editor read
as cluttered. Transitive-reduction check found **0 redundant edges** (every line is real gating), so decluttering
= relaxing genuine convergences (done a little: dropped 3 weak servo/comms edges) OR better layout. Options for
the fresh session: relax more low-value convergences; tune the delta layout spacing/edge-routing; or accept
density. SystemsIntegration lane was re-ordered to mid-lane (order 12) to shorten its cross-links (~28% less edge
length) — a layout lever that helped.

---

## 4. TOOLING INVENTORY (`tools/`)
- **`build_tree.py`** — the compiler (§2). The one that matters.
- `build_part_origin.py` → `GameData/RP-AXE/design/Tree/AxePartOrigin.cfg` — tags every installed part's
  description with its source mod (`From <mod>[/<sub-pack>] mod`, green), RP-1 parity. Reads the **live
  Instance ConfigCache** (`Instance/GameData/ModuleManager.ConfigCache`) — not the frozen 1820-part manifest,
  which misses ~500 installed parts (e.g. RN_US_Probes/KH9) — deriving origin from each part's `parentUrl`
  path (root folder + meaningful sub-pack; generic `Parts/` collapses to the mod). Skips parts under
  `RP-AXE/seed` and any part a seed cfg already tags, so RP-1's own tags aren't doubled. Needs a built
  instance (deploy + launch KSP once so the cache exists).
- `tree_inventory.py` → `manifest/part-capabilities.tsv` — per-part modules/propellants/category/RP-1-tech +
  coarse discipline classification (the inverse rubric: derive nodes from real parts).
- `extract_capability.py` → `manifest/part-capability.tsv` — peak maxThrust + vac Isp (+ solar rate) from the
  cache (450 engines). Drives capability spread. **Keep.**
- `place_parts.py` → `part-placement.tsv` + `upgrade-placement.tsv` — the auto-router being pivoted. Engine
  capability-ladder logic (`engine_node()`) worked; the "route everything" is the part to reconsider.
- `cluster_parts.py` → `manifest/clusters/*.tsv` — groups placed parts into review families. **Keep** (the
  review surface for hand-placing the iconic set).
- `node_density.py` — dense-pile vs empty-node report by discipline.
- `tree_layouts.py` — the geometry bake-off that picked delta/bands (concluded; `tree/render/layouts/` pruned).
- `manifest/part-overrides.tsv` — hand placement overrides (28 engine notables). Extend for iconic placement.

## 5. KEY FILES
- `tree/nodes.yaml`, `tree/disciplines.yaml` — the tree source (KEEP).
- `GameData/RP-AXE/design/Tree/AxeTechTree.cfg` / `AxeTreeMeta.cfg` / `AxePartPlacement.cfg` / `AxePartOrigin.cfg` — generated.
- `manifest/curated-parts.tsv` (1820), `upgrades-curated.tsv` (553 KEEP), `part-capabilities.tsv`,
  `part-capability.tsv`, `part-placement.tsv`, `upgrade-placement.tsv`, `part-overrides.tsv`, `clusters/`.

## 6. COMMIT TRAIL (mainline — the branch was renamed `restart` → `main`)
Tree stages: `920984f`→`f97646b`→`1154f78`→`9768884` (full 219-node tree) → `3324965` (convergence + Systems
Integration lane) → naming passes (`72cbd2a`, `e0a73d4`, `67eee0f`) → `62a4071` (declutter) → wiring
(`c6551b4` delta+validator, `3906041` placement→viewer). P2: `58fbfc8` (complete first-pass placement),
`e462e17` (engine capability spread), `ad13be5` (solar spread). **All committed — nothing lost on a context reset.**

## 7. SETTLED DECISIONS (do not re-litigate)
- **Meaningful choices come first (user, 2026-12-24).** A dead-end node is only fine as a big trade-off: clearly the best at
  something now, in return for leading nowhere. Otherwise lead on from it or fold it into a node players want. Checks:
  `tools/choice_walk.py` and `tools/dead_ends.py`; plan and findings in [`PLAN-CHOICES.md`](PLAN-CHOICES.md).
20 disciplines (+Integration) · scatter-by-difficulty · research-paper names (breakthrough not artifact) ·
convergence parents = limiting only · compile-from-YAML pipeline · delta/bands layout · HTML-render editor + in-game render port · cost = a locked
per-tier table, total emergent from node count, scalar-tuned at P3 · experimental off-tree catch-all · fuel-as-usability-gate parked · engines spread by
capability (thrust/Isp) where data exists · **rocketry-default single-root** (aviation opt-in, rewarded by
x-plane contracts not science; §3B) · **relaxed convergence** (milestone/integration `int_*` nodes gate ONLY
on irreducible physics — this is a what-if sim, so don't hard-gate on route-around-able enablers; §8).

## 8. EARLY-TREE REVIEW PASS (2026-07-01) — applied + open
3-lens review of the to-orbit spine (game-design / vision-fidelity / plausibility; all Opus). Verdict: bones
strong, issues few + concentrated. **Applied to `tree/nodes.yaml`:**
- **Orbital mass-fraction is now multi-entry** (unanimous top finding): new `str_orbitalMassFraction` gate
  (`met_isogrid` ‖ `str_balloonTank`, anyToUnlock) feeds `int_orbitalInsertion`, mirroring `fd_orbitalThrust`.
  Fixes the Atlas-balloon railroad (R-7/Sputnik flew conventional-light, not a balloon) and gives `met_isogrid`
  a critical-path role instead of being an orphan side-grade.
- **`th_regenCooling` → `fd_turbopumpFeed`** (plausibility): the V-2's real breakthrough vs a sounding motor was
  the turbopump breaking the tank-pressure ceiling, not regen cooling (V-2 was film-cooled; ORM-65 in `start` is
  already regen-cooled). Re-homed Thermodynamics→FluidDynamics, matching the early-tree review + library `fd_turbopumps`;
  also resolves the spine/library `th_regenCooling` id collision.
- **Polish:** `met_isogrid` "Chemical Milling"→"Machined Isogrid Stiffening" (isogrid is machined, not etched);
  `aero_afterburner` reparented off `aero_areaRule` @T4 (reheat predates Mach-2 shock inlets); `opt_vidicon`
  →T1 (equal-cost sidegrade to film, was dominated); header multi-entry claim tightened.
- **Relaxed the orbit convergence (what-if principle, user call):** `int_orbitalInsertion` now gates on ONLY the
  irreducible axes — `fd_orbitalThrust` (an engine) + `str_orbitalMassFraction` (a light tank). Dropped `str_staging`
  and `gnc_pitchProgram` as hard parents: "no chemical SSTO exists" is a fact about *our* timeline, not a law, and
  this is a what-if sim — if your engine+tank can single-stage it, the tree must not block you "for no reason."
  Staging/guidance stay expected-but-optional (the probe-style soft checklist is the home for "you'll want X"
  nudges, not tree edges). **General rule for the SystemsIntegration lane:** convergence/milestone nodes gate on
  irreducible physics only; keep their inputs relaxed.
- **Settled (no edit):** aviation-as-roleplay + x-plane contracts (§3B); rocketry-default (§3B).
### 9. ENGINE PASS — ✅ COMPLETE (2026-07-27)
*(Original workflow: get current placements happy → library-sort → re-review → other parts → whole tree.
All of it ran, and the engine-config placement doctrine it fed into is finished — see
[`UPGRADE-LADDERS.md`](UPGRADE-LADDERS.md): 160 collapsed ladders → 0, now a build-failing invariant.
The record below is what the pass applied.)*
Step-1 "are we happy with current engine placements" done. **Applied:**
- `fd_verniers` → FluidDynamics @T2 off `fd_turbopumpFeed` (was GuidanceControl @T1 — homed by function, id/tag
  mismatch, tier below the engines it trims), retitled "Vernier Trim Chambers" (commit 2aaa73d).
- `fd_baffledInjector` → "Single Large-Chamber Combustion" — it hosted the tier-2 Western single-chamber boosters
  (LR89/LR79/LR105/X-405/Gamma/Stentor) that didn't use baffles; baffles are the later F-1 node (out of phase).
- **Corrected framing:** the "9 solids / 6 multi-chamber on one node" is NOT a lump — it's correct king+ride-along
  (one breakthrough, many variant outcomes; cost abstracts the rest) per the node philosophy. Engines don't feel
  weak from too-few-nodes; they feel weak from a **flat choice**.
- **~~DEFERRED — engine DIVERGENCE~~ → ✅ CLOSED 2026-07-28, see §10.** *The bullet below was written
  **2026-07-01** (`0900bc7`) against the **v2 spine**, which was parked the next day (`ae4c514`, "park v2 spine,
  restart v3 from band-1 engine spine"). All three nodes it names — `fd_orbitalThrust`, `int_orbitalInsertion`,
  `fd_baffledInjector` — exist today only in `tree/parked/nodes-v2-spine.yaml`. v3 rebuilt the region band-by-band
  and arrived at roughly option (a) without ever taking the decision; the one live residue (kerolox had no fork at
  all) is resolved in §10. Kept verbatim for the reasoning trail:* The three paths (multi-chamber ‖ single-chamber ‖
  hydrolox) are all T2, same cost, converge identically at `fd_orbitalThrust` → no opportunity cost, pick is
  arbitrary. Decision options worked out (pick later): (a) **cost-differentiated now + divergent successor lines
  later** [recommended] — price paths apart this phase; each roots a distinct mid-game line already in `library.yaml`
  (Soviet→RD-170/Metallurgy, Western→F-1/FluidDyn, hydrolox→J-2/Cryo), built when we extend past orbit; (b) cost dial
  only; (c) inherent-physics only; (d) full divergence now (breaks phase order). This also decides `fd_orbitalThrust`'s
  payload (thin marker if successors carry the uprated configs; else it carries them). Other review leftovers folded
  here: reward-desert part-less `fd_orbitalThrust`/`int_orbitalInsertion`; `mic_massSpec` discipline home.
  - **Leftovers, dispositioned 2026-07-28:** the part-less reward-desert concern is **moot** (both nodes gone; the
    deliberate part-less commitment node is now `cryo_hydrogen` T1). `mic_massSpec` **stays in Microelectronics** —
    it has since grown siblings at T7 (`mic_ionMassSpec`) and T9 (`mic_gasChromatographMassSpec`) in the same lane,
    so the discipline choice is settled by consistency.
- **What v3 actually shipped** (the divergence, as built): hydrolox is the explicit gamble — `cryo_hydrogen` T1
  (parent `start`, **zero parts**, pure commitment) → `cryo_hydroloxPrototype` T3 (RZ-20, deliberately worse; T2 until 2026-12-15, now also behind
  `fd_turbopumpFeed` — see ECONOMY.md §10) →
  `cryo_expanderCycle` T4 (RL-10, overtakes kerolox). Western and Soviet fork one tier later off `fd_turbopumpFeed`
  (T2): `fd_singleChamber` T3 → `fd_largeChamber` T4 ‖ `fd_verniers` T3 → `fd_orbitalSoviet` T4 → `fd_matureOrbital`
  T5. Divergent successor dynasties exist and two are deliberate traps — `fd_gasGeneratorCeiling` T8 (F-1) →
  `fd_gasGeneratorApex` T9 (F-1B, *"a rounding error while staged combustion and hydrolox walk past you"*);
  `cryo_gasGeneratorHydrolox` T8 (J-2) → `cryo_largeHydrolox` T9; Soviet ORSC → `pc_multiChamberORSC` T11 (RD-170,
  homed in **PropellantChemistry**, not Metallurgy as the 2026-07-01 plan guessed).

---

## 10. FALSE-FORK AUDIT (2026-07-28) — convergence nodes that forced both branches of a choice

Follow-on from §9. The v3 kerolox region narrated Western and Soviet as *alternatives* in its own flavour text
and then made `fd_saturnKerolox` require **both**. That is a **false fork**: a node the tree presents as a
school-of-thought choice, but whose successor is an `anyToUnlock=False` convergence over the schools, so the
player buys every branch and the "choice" collapses to a purchase order.

### The schema constraint (read this before fixing one)

`anyToUnlock` is a **per-node** flag, not per-parent (`build_tree.py` emits one `anyToUnlock = True/False` per
`RDNode`; KSP has no per-edge form). So **`A AND (B OR C)` is not expressible.** Every fix is therefore one of:
(i) drop the AND-parent and take the fork, (ii) insert a part-less OR-junction node (costs a reward-desert node),
or (iii) re-parent the AND-term *upstream* of both schools so it is implied transitively — (iii) is the cleanest
but needs a spare tier below the fork, which the kerolox case did not have (`fd_regenCooling` T4 hangs off
`met_nimonic` T3, so it cannot drop to T3).

### Detection — `tools/check_forks.py`

`anyToUnlock=False` + ≥2 parents that share **the same discipline and the same tier** (the signature of parallel
schools). **15 hits → 4 fixed, 11 dismissed on reading.** The 11 are baked into the tool's `REVIEWED_OK` set, so
the default run prints only *new* candidates (`--all` shows everything); it is a **review aid, never a build gate**
— a same-discipline same-tier pair is often a legitimate convergence, so every hit needs reading, not obeying.
Run it after any node batch that adds parents. Extend `REVIEWED_OK` when you review-and-keep a new hit — never to
silence one you have not actually read.

### Fixed

| node | was | now | why |
|---|---|---|---|
| `fd_saturnKerolox` T6 | `[fd_largeChamber, fd_orbitalSoviet, fd_regenCooling]`, all required | `anyToUnlock: true` over `[fd_largeChamber, fd_orbitalSoviet]` | The parents' own flavour calls them alternatives — *"the hard way the West reached orbit … where the Soviets clustered many small ones"* vs *"brute multiplicity where the West built single chambers."* |
| `av_advancedJetEngines` T8 | `[av_highBypassTurbofan, av_lowBypassTurbofan, av_mach2Turbojet]` | `anyToUnlock: true` over `[av_highBypassTurbofan, av_lowBypassTurbofan]` | High-bypass (airliner) ‖ low-bypass (fighter) are parallel schools. `av_mach2Turbojet` was a **leftover parent**: the 2026-07 lineage split moved the Mach-2 marks out to `av_advancedHighSpeedTurbojets` but, per the node's own comment, *"Parent list left as-is (pre-existing, not touched)."* |
| `av_advancedHighSpeedTurbojets` T8 | `[av_mach2Turbojet, av_dedicatedLiftJet]`, both required | `anyToUnlock: true` | Self-declared in its flavour: *"two unrelated missions."* A doctrine-4 upgrade collector holding two lineages' marks; either base lineage should open it. |
| `pc_udmhBoosterFuel` T6 | `[pc_hydyne, pc_rp1]`, both required | `anyToUnlock: true`, **both parents kept** | `pc_hydyne` (blend an amine to beat alcohol — Juno I) and `pc_rp1` (refine the kerosene properly — Atlas) are the two competing mid-1950s answers to *"what do we pour in the booster."* See the correction below — this one was initially flagged as a spurious edge and that read was wrong. |

**`fd_regenCooling` is the one real loss** and was taken deliberately (option (i)). H-1/RD-111 *are*
regeneratively cooled, so it is a true physical prerequisite — but by T6 it is settled ~1955 technology every
path has met, which is exactly the *lineage ≠ gating* rule (§7). It is not orphaned: it keeps 12 uprate configs
spanning **both** schools (LR-89/LR-79/RZ/LR-105 Western, RD-108-8D77 Soviet) plus two T8 staged-combustion
children, so every player still has a strong pull to buy it — it is now *wanted* rather than *tolled*.

**The fork has teeth** (checked, not assumed): skipping Western forfeits `fd_titanTandem` T5; skipping Soviet
forfeits `fd_matureOrbital` T5 (vacuum nozzles) and `fd_engineMaturation` T6. Both schools still reconverge into
the same mature-booster line (`fd_gasGeneratorCeiling`, `cryo_gasGeneratorHydrolox`), which is the intended shape.

### Correction — `pc_udmhBoosterFuel`, and why "spurious edge" was the wrong read

Initially flagged as a suspected **spurious edge** rather than a fork, on the argument that the flavour uses
kerosene as a *comparison* (*"twenty seconds over kerosene"*) and the real chemistry lineage is hydyne → drop the
diluent → neat UDMH. **That was wrong, and `manifest/engine-stats.tsv` settles it:** `RFUpgrade_S-3FH`'s host part
is `ROE-LR79`, and its predecessor config **`S-3D` burns RP-1+LqdOxygen** (766 kN, ispVac 288) against S-3FH's
UDMH+LqdOxygen (850 kN, ispVac 305.5). *"In the same chamber"* is literal — this genuinely is the kerosene booster
getting a fuel swap, so the kerosene lane is a real road in.

The node was still wrong, just for the other reason: two parallel booster-fuel schools, both mandatory. Forking it
(rather than cutting an edge) fixes that **and** dissolves the objection that had stalled it — `pc_udmhBoosterFuel`
is `pc_rp1`'s only dependent, so cutting the edge would have left `pc_rp1` a childless leaf; keeping both parents
under `anyToUnlock` does not. Teeth are modest but real: skip a school and you forfeit its uprates (`A-6H` on the
hydyne side, `LR43-NA-3`/`LR89-NA-3` on the kerosene side).

**Method note:** the first read came from the node's prose alone. Reading prose is what *found* all four of these —
but it is also what mis-diagnosed this one, and only the part data corrected it ([[rp-axe-tree-lessons]] #2).

### Dismissed on reading (verified legitimate — do not re-flag)

- **`pc_hydrazineMonoprop`** ← hypergolics + HTP: the node comment already defends both — *"the catalyst bed is the
  mechanism, so this gates on peroxide's silver catalyst as much as on the amine lane that supplies the fuel."*
- ~~**`pc_solidUpperStage`** ← apogee-kick + large-segment casting: a documented deliberate crossover (kick-motor
  precision × segmented-casting scale).~~ **Reversed 2026-12-16** (§12): playtest showed it forcing an upper-stage
  player through the Titan booster line. Now kick line only.
- **`av_mach2Turbojet`** ← afterburner + variable stator: real physics; the Olympus 593 and R-13 have both.
- **`rob_grappleEndEffector`** ← linear + hinge actuation: a grapple genuinely needs both.
- **7× `shd_*` radiation-shielded avionics**: heuristic false positives. These are ladder rungs, not schools —
  shielded rung *N* = previous shielded rung **+** the unshielded rung it shields. Correct convergence.

## 11. SAME-TIER PARENTS (`same_tier: true`, 2026-12-15)

A tier is three things at once: the **era**, the **science price**, and the R&D **column**. "Needs X first" is a
fourth fact, and the old rule (every edge goes forward a whole tier) welded it to the first three. Any tech that
depends on a same-era tech got pushed a tier later and roughly doubled in price. The case that surfaced it in
playtest: the comm/nav contract buses sat at T4 (29 science, 44 from `start`) only because their prerequisite,
the hermetic thermal-control bus, is T3. They are contemporaries (1957–60), not successors.

**The opt-in.** Put `same_tier: true` on the **child**, keep it on its parent's tier. `build_tree.py` then:
- **validates** (fatal): exactly **one** parent on the child's own tier, and at most **one** marked child per
  parent (a second stacked child would need its arrow to run through the first one's tile). Chains A→B→C are fine.
- **lays it out** directly **below** its parent in the same column, `STACK_GAP` = 1.5 rows apart (a plain row leaves
  ~11 px between in-game tiles, too little for an arrow), nothing seated between them.
- **draws** a short **vertical arrow**, parent bottom-centre → child top-centre: `lineFrom = BOTTOM` /
  `lineTo = TOP` in `AxeTechTree.cfg` (stock picks the arrow sprite from `lineTo`), `edge.stack` in `tree-data.js`
  (renderer.js `routeStack`), and in-game `AxeTreeLayout.RouteStack` (keyed off the TOP/BOTTOM anchor). Stacked edges
  stay out of the side fan slots, the junction buses, the lanes and the node-avoid detour.

**Unmarked same-tier edges still warn** (`non-forward edge` in `validate_design`) and draw as before (a long hook
through the column). As of 2026-12-15 the five old ones are accidents nobody chose: `fd_longLifeStorableUpper`,
`rob_sequencedControl`, `rob_trackDrive` + `rob_screwDrive` (two under one parent, so they can't both stack), and
`nuc_ammoniaWorkingFluid`. Mark one only after deciding it is a same-era dependency; otherwise move it a tier.

## 12. SOLIDS BY ROLE (2026-12-16)

**Playtest:** following one *style* of solid meant crossing three branches. The Castor strap-ons, Scout's Algol
(on the Scout upper-stage line) and the GEMs (past the Titan and Shuttle boosters on the large line) filled one role
on three paths, with forced dead-end nodes between them. The lines had been split by propellant chemistry and casing.
That works for liquids, where another engine is always nearby, but not for solids: the procedural SRB is hidden,
so named motors are the only solids and a role's line is all a player gets. **Rule now: solid lines split by
role; chemistry lives in node names and flavor.**

| line | nodes |
|---|---|
| **medium boosters** (strap-ons, solid first stages) | `pc_strapOnSolids` T4 (Castor 1, Algol I) → `pc_strapOnMarkII` T7 (Castor 2/4/4A, Algol II) → optional `pc_scoutMarkIII` T8 *Third-Generation Booster Solid* (Algol III, Castor 4AXL). `pc_gemStrapOnCatalog` T11 takes **either** `pc_strapOnMarkII` or `pc_filamentWoundSolid` |
| **vacuum motors** | `pc_scoutSolids` T4 (Altair, Antares I, Alcyone) → `pc_scoutMarkII` T6 (Antares II, Altair II/III). `pc_retroKick` T4. `pc_apogeeKickStage` T7 takes **either** `pc_retroKick` or `pc_scoutMarkII` → kick catalogs T8 → T9 → T10 (T10 gains Castor 30/30XL). `pc_solidUpperStage` (IUS) T9 off the T8 catalog only |
| **large boosters** | segmented T7 → large-segment T8 → Shuttle SRB T9, which opens **both** filament-wound T10 and five-segment T11 (five-segment was under filament-wound until later the same day; it is a stretched steel-case RSRM, so a big-booster player no longer buys the wound case to reach it) |

Abort motors stay on the capsule nodes, sep motors at T1, and Vernier Trim and All-Solid Stage Stacking stay
optional side nodes. Science from `start`: GEMs 2,823 → 1,304, IUS 1,628 → 1,088, Castor 1 sea-level config
73 → 44; Algol II 159 → 260, Algol III 483 → 584, Castor 4AXL 260 → 584, Castor 30 1,779 → 1,808. Nothing moved
to an earlier tier, so `tier_defects.py --section engine-ahead` stays empty.

**Config homes.** Upgrade or variant decides it. A config RP-1 dates to its motor's own year is a **variant** and
rides with the motor (the ladder gate's same-year exemption, docs/UPGRADE-LADDERS.md §8a); a later config is a
**rung**, and R5 keeps its token off the motor's node.
- `RFUpgrade_GEM-46/Fixed-Ground` (1998, like the GEM 46; drops the gimbal for ~12% less weight) → the GEM
  catalog with its motor, whichever parent the player came through. Was on `pc_largeSegmentedBooster`.
- `RFUpgrade_Castor-120/Saddle` (1986, a thrust-curve shape) → `pc_filamentWoundSolid` with Castor 120.
- `RFUpgrade_Castor-1-SL` is a real rung (1959 vs the XM-20's 1956; +15% Isp, +7% thrust) but inside one tier,
  so it should not cost a node: it comes free with the motor (no card since 2026-12-23; its card on
  `pc_compositeSolid` T3, Castor 1's only parent, was a forced unlock). The XM-20 base is then never worth picking; the vacuum nozzle of the same year stays on
  `pc_retroKick`, the vacuum line.

**Removed:** the seven `RFTech-solids-tltech` icons. They leveled only the procedural SRB, the one TechLevel-driven
solid, which AXE hides (docs/UPGRADES.md §A). `check_tech_refs.py` no longer counts a part parked on `parking`
as making its engine class live, so the S rungs' fallback to RP-1 ids is inert, not a break.

**Flavor and titles (same day).** Chemistry is the shared trunk (T1–T3: double-base, then composite); from T4
each line is a role. Every solid node's flavor opens with what it does for the player, then the mechanism as the
reason it is better, then a real motor as colour. Four titles follow the roles: `pc_scoutSolids` *Vacuum Solid
Stages*, `pc_strapOnMarkII` *Composite-Binder Booster Solid*, `pc_apogeeKickCatalog` *Extended-Range Solid Kick
Motors*, `pc_solidUpperStage` *Solid Transfer Stage*. IDs unchanged (saves key research by ID).

**Old saves:** researched nodes stay researched. A career that owns a part's old node but not its new one loses
that part in the VAB until it researches the new node: Algol I (needs Strap-On Thrust Augmentation), Algol II
(Composite-Binder Booster Solid), Castor 4AXL (Third-Generation Booster Solid), Castor 30/30XL (Extended-Range
Kick Motors III). Ships already flying are not affected.
