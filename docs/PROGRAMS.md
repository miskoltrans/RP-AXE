# Programs & economy backbone (RP-1 program reference for the P3 economy)

This is reference data for the P3 economy rework (reward distribution) and the shipped program
switcher. It is *derived analysis*, not shipped config: program funding comes from RP-1's
`Programs.cfg` (reference only — we do **not** run RP-1's program system), and the "gated contracts"
counts come from `program = X` references in our vendored `seed/Contracts/`.

Regenerate with the two extraction commands in this file's git history (awk over `Programs.cfg` +
`grep -roE "program = …"` over the seed).

## Program funding × membership

Sorted by `baseFunding` (≈ progression order, early/cheap → late/expensive).
`~funds/contract = baseFunding ÷ nGated` — the flat starting point for Pass C before capstone weighting.

| Program | baseFunding | curve | nGated | ~funds/contract |
|---|--:|---|--:|--:|
| SuborbRocketDev | 210,000 | SlowRampup | 9 | 23,333 |
| SuborbRocketResearch | 210,000 | SlowRampup | 10 | 21,000 |
| CommNetwork | 280,000 | Flat | 5 | 56,000 |
| TargetedSats | 420,000 | Flat | 7 | 60,000 |
| EarlySatellites | 532,000 | MildBackloaded | 10 | 53,200 |
| CommercialApplications1 | 560,000 | MildRampup | 10 | 56,000 |
| EarthObservationScience1 | 560,000 | MildRampup | 10 | 56,000 |
| SkoposCommercialApplications0 | 610,000 | MildRampup | 16 | 38,125 |
| GEOCommNetwork | 700,000 | MildBackloaded | 4 | 175,000 |
| EarthObservationScience2 | 720,000 | Flat | 11 | 65,454 |
| CommercialApplications2 | 800,000 | MildBackloaded | 12 | 66,666 |
| EarlyLunarProbes | 800,000 | Flat | 5 | 160,000 |
| EarlyXPlanes | 800,000 | BimodalBackloaded | 14 | 57,142 |
| EarthObservationScience3 | 800,000 | Flat | 9 | 88,888 |
| SkoposCommercialApplications1 | 800,000 | MildBackloaded | 15 | 53,333 |
| EarlySatellites-Heavy | 875,000 | Flat | 8 | 109,375 |
| SkoposCommercialApplications2 | 900,000 | MildBackloaded | 24 | 37,500 |
| CrewedOrbitEarly | 1,200,000 | MildBackloaded | 9 | 133,333 |
| UncrewedLunarSurface | 1,375,000 | MildBackloaded | 8 | 171,875 |
| SkoposCommercialApplications3 | 1,500,000 | MildBackloaded | 41 | 36,585 |
| EarlyInnerPlanetProbes | 2,100,000 | Frontloaded | 6 | 350,000 |
| CrewedOrbitAdv | 2,200,000 | MildBackloaded | 5 | 440,000 |
| EarlySpacePlanes | 2,400,000 | MildBackloaded | 8 | 300,000 |
| JupiterObservation | 4,000,000 | Flat | 7 | 571,428 |
| SmallBodiesFlyby | 4,000,000 | Flat | 3 | 1,333,333 |
| AsteroidExploration | 4,500,000 | MildRampdown | 8 | 562,500 |
| MarsSurfaceExp | 4,800,000 | Flat | 11 | 436,363 |
| MercuryExploration | 4,800,000 | Flat | 5 | 960,000 |
| VenusSurfaceExp | 4,800,000 | Flat | 4 | 1,200,000 |
| CrewedOrbit | 5,200,000 | Backloaded | 14 | 371,428 |
| OuterPlanetFlyby | 5,400,000 | Flat | 6 | 900,000 |
| SaturnObservation | 5,500,000 | Flat | 11 | 500,000 |
| EarlyLunarHabitation | 9,600,000 | Flat | 10 | 960,000 |
| OuterGasGiantSurvey | 10,800,000 | Flat | 14 | 771,428 |
| EarlyEarthSpaceStation | 14,300,000 | Mid | 7 | 2,042,857 |
| CrewedLunar | 15,720,000 | StrongFrontloaded | 7 | 2,245,714 |
| PlutoLandings | 25,200,000 | Flat | 7 | 3,600,000 |
| CrewedMarsExp | 40,000,000 | Mid | 10 | 4,000,000 |

### Referenced by contracts but NOT funded in Programs.cfg (assign funding during P3)
These appear as `program = X` gates but have no `RP0_PROGRAM` baseFunding — pick values from
sibling tiers:
- `SaturnMoonLandings` (9), `JupiterMoonLandings` (5), `UranusMoonLandings` (5),
  `NeptuneMoonLandings` (1) — outer-moon landings, late; **chartered in M4** (so they can be offered)
  but still unfunded; scale ~5–15M with OuterGasGiantSurvey / PlutoLandings. Tune later.

(Table read from RP-1 v4.9.0.0. RP-1 also has several
`RP0_PROGRAM_MODIFIER` variant-funding blocks we ignore.)

## Economy model — the ground rules the P3 economy sits inside

**Time is not gated (by design):** no KCT / build time, no program deadlines, no upkeep. Timewarp is
free and unlimited. Consequence: **money can never be a time-driven scarcity engine** — any per-time
income is farmable by warping. So the economy rests on two invariants:

1. **The launch is the gate.** A fund reward is legitimate iff earning it — and earning it *again* —
   requires flying hardware. Effort = building and launching a vehicle is the real cost; money tracks
   missions actually flown, and timewarp buys you nothing.
2. **Repeatable is fine; idle income is not.** A contract may repeat freely ("spinning content") —
   each completion consumes a new launch. A one-shot "operate / maintain X for N days" reward is also
   fine: a durability achievement, still gated by a launch. The *only* forbidden shape is **income you
   can re-collect from already-deployed assets without launching anything** — because under free
   timewarp "wait" is free, so any no-launch repeat is infinite money. (This, not repetition, is why
   Skopos's perpetual `maintenance_*` contracts had to go: monthly reputation from a network already in
   orbit, collected by warping.)

Income is therefore **effort-gated, not finite** — you can always earn more by flying more, never by
waiting. Money is a solvency/efficiency layer (it punishes overbuilding and failed missions), not the
point — the tech tree + contract objectives are the progression spine.

**Currencies are fungible via the stock Administration building.** RP-AXE keeps the stock strategies
(Fundraising Campaign rep→funds, Patents Licensing science→funds, Outsourced R&D / Unpaid Research
funds→science) — we simply don't re-suppress them (`RP0.dll`, which repurposed Admin for Programs /
Leaders, is gone). Reputation and science both cash out to funds at the player's discretion, so M3
need not agonise over *which* currency a contract pays — total value per era is what matters.

**Already actioned — Skopos recurring disabled.** Because rep→funds conversion is live, Skopos's
perpetual `maintenance_*` contracts (auto-accept, monthly reputation) were the one time-farmable
currency source = a warp-for-money exploit. Deleted in
`design/Contracts/DisableSkoposMaintenance.cfg`; the one-shot "establish the network" masters stay.

### ✅ DONE — rescale stock strategies to RP-AXE magnitudes
*(Was a balance TODO; shipped with the funds-economy pass, 2026-07-28. Full reasoning in
[`ECONOMY.md`](ECONOMY.md) §3 "Channel 2".)*

The stock strategies are tuned for **stock-KSP** currency magnitudes (thousands of funds, single-digit
science); at RP-AXE / RSS scale the defaults were going to be absurd. Rebalanced in
`design/Settings/AxeStrategies.cfg` — **not** the `StrategiesCustom._cfg` template originally
earmarked here:
- `FundraisingCampaign` rescaled from stock's 1,002–1,253 funds/rep to **125–157**, sized so a career's
  reputation converts to roughly **16M funds** — Administration is where AXE's otherwise-unspendable
  reputation cashes out. *(The ~114k reputation this was sized against was re-derived 2026-07-28 by
  `tools/rep_budget.py`: **146,163** as actually paid on the Normal preset, so the channel tops out at
  22.9M — comfortably above its target rather than short. ECONOMY.md §3.)*
- `strategyCommitRange` (0.25 / 0.6 / 1.0 by Administration level) is the pacing knob — early careers can
  convert at most a quarter of incoming reputation.
- `requiredReputation` windows widened from stock's [-500, 750], which at AXE magnitudes would put the
  whole channel out of reach within the first era.
- **Deleted:** `PatentsLicensing` (science→funds) and `OpenSourceTechProgram` (science→rep→funds). Science
  is the primary gate and is deliberately ~10× more abundant than the tree costs, so either path is
  unbounded income.

## Reward distribution — ✅ SHIPPED (superseded this plan)

> **What shipped is not what this section planned.** Kept for the record; the built design is
> [`ECONOMY.md`](ECONOMY.md) §3. The plan below was to spread each program's `baseFunding` across *all*
> its gated contracts. The build instead pays only **two** things, because 20 of 34 programs have no
> capstone at all (including `CrewedLunar` and `CrewedMarsExp`) and a spread-across-all scheme would
> have left whole eras earning nothing:
> - **Capstones (50%)** — `design/Contracts/AxeCapstoneFunds.cfg`. Capstones turned out to be *player-facing
>   markup* (`Type: <color=red>CAPSTONE</color>`) in the description text, **not a config field**, so they
>   are scraped from `seed/Contracts` rather than read from `OBJECTIVES`.
> - **Program completion (50%, or 100% where there is no capstone)** — `design/Programs/AxeProgramCompletion.cfg`.
>
> Per-program budget = `RP-1 baseFunding × 0.10106`, targeting ~40M lifetime. `OPTIONAL` contracts and plain
> `REQUIRED` objectives pay reputation only, which cashes out through Administration (Channel 2 above).

*Original plan, for each program spread `baseFunding` across its gated contracts as per-contract `rewardFunds`:*
- Start flat at `~funds/contract`.
- **Weight the capstone heavier** than stepping-stones — the capstone(s) are the program's
  `OBJECTIVES { complete_contract = … }` in `Programs.cfg`. Suggested split: capstone ×2–3, the
  rest share the remainder.
- `rewardScience` = a modest supplement only (Kerbalism experiments remain the main science source).
- Global Funds/Science multipliers (difficulty settings) are the final trim knob.
- Sanity rule (invariant): each era's total income must comfortably cover that era's **per-launch
  vehicle costs** (the dominant RSS drain), not just part entry costs. *(Still unverified — vehicle cost
  above 3.75 t is a deliberate guesstimate; ECONOMY.md §5.)*

## Program conclusion ✅ DONE (config + code) — 2026-07-30

Programs have an ending, and it is earned. **Inactive → Active → Concluded**, mirroring RP-1
(`Program.IsActive => !IsComplete && acceptedUT != 0`; `CompleteProgram` does
`ActivePrograms.Remove(p)`). **Only `Active` satisfies `ProgramActive`** — that one rule is the whole
feature, and every one of the 250 program-gated seed contracts stops being offered as a consequence of
it. Only `Concluded` satisfies `ProgramConcluded`, which is how the *next* programs are chartered.

The only route is the generated `Conclude Program: X` contract
(`design/Programs/AxeProgramCompletion.cfg`), which is not offered until every objective of the
program is complete. It pays the program's retained budget slice and carries a `ConcludeProgram`
behaviour that closes the program out. Full reasoning and the two silent defects the work uncovered:
[`ECONOMY.md` §13](ECONOMY.md#13-programs-end--2026-07-30-conclusion-is-earned-not-chosen).

**There is deliberately no way to abandon a program you have started.** The ask was closure for
*obsolete* programs, so the question was whether every chartered program can be finished: **34 of 35
can**. The one exception was a single upstream config artefact (`TargetedSats`' objective
`FirstGEOSat`, gated only by programs AXE leaves un-chartered because RP-1 ships them `isDisabled`).
That earns a build gate, not a player-facing door. Also **cut**: revoking a charter, re-chartering
after conclusion, any guard against over-chartering, and a programs UI.

Two things are load-bearing and easy to get wrong if this is ever reworked:

- `ProgramActiveRequirement` defaults `checkOnActiveContract = **false**`, diverging from RP-1. CC
  responds to a requirement going unmet on an already-**Active** contract by calling
  `Contract.Fail()`, and stock's `Fail()` runs `PenalizeFailure()`. With RP-1's default, collecting a
  program's completion bonus would fine the player for every member contract still in flight.
  Conclusion stops *offering* (offered → `Withdrawn`, no penalty); accepted contracts stay flyable.
- `ConcludeProgram` fires on **`OnCompleted`**, not `OnAccepted` like its mirror `ActivateProgram`.
  The contract is Active for one frame while `AxeInstantComplete` waits, and pulling its own
  `ProgramActive` requirement inside that window is what CC answers by failing it.
- **Successor charters gate on `ProgramConcluded`, never `ProgramActive`** — see below.

### Conclusion is the progression gate — 2026-08-05

The 32 gated `AXE_Begin_*` charters used to require their predecessor **active**. That combination —
one-way conclusion, `maxCompletions = 1` charters, and a requirement that can go *unmet* — was a
trap: collecting a program's completion bonus permanently withdrew every charter below it, with no
warning and no recovery short of a save edit. **16 of the 35 programs** could brick a branch that
way; concluding `EarlySatellites` took seven successors, and `SuborbRocketResearch` took the whole
career at minute one.

The charters now use `ProgramConcluded` (`Source/AXE/Contracts/ProgramConcluded.cs`), met once the
predecessor's `Conclude Program: X` contract has completed. The requirement is **monotonic** — unmet
→ met exactly once, never back — so no successor can be stranded, and the failure class is gone by
construction rather than by a warning. Member contracts are unchanged and keep `ProgramActive`, so
concluding still closes a program's own missions.

That makes conclusion a **hand-off** rather than a payout with a downside: it ends one program's
missions and charters the next tier in the same click. Both generated texts say so — the conclude
contract's `description`/`completedMessage` and the charter's `notes` name the programs it opens,
parsed from `ActivatePrograms.cfg` by `scan_successors()` so they cannot drift from the DAG.

Two invariants this relies on, both verified across the current 38 programs and worth re-checking if
an objective is ever re-homed:

- **A program's objectives must be gated on that same program.** An objective sitting behind an
  *ancestor* would be unreachable — the ancestor is always concluded by the time the successor
  charters — leaving the successor permanently unconcludable.
- **No contract may require two programs active at once.** A predecessor is now always concluded
  before its successor starts, so such a gate is unsatisfiable. (Currently zero of the 292
  program-gated seed contracts do this.)

Pacing consequence, accepted deliberately: the early game is more serial. `SuborbRocketResearch`'s 4
objectives must be flown and concluded before `EarlySatellites` is offered, and its 5 before the
seven branches below it open.

### The handler reconciles against the contract log

`AxeProgramHandler` does not trust its own scenario node. On every load it re-arms a check that
scans finished contracts for a **completed `AXE_Complete_X`** and concludes `X` if the node did not
already say so.

This is not defensive coding for its own sake — it repairs a real corruption class. A conclude
contract only updates the handler if the `ConcludeProgram` **behaviour** was attached when it
completed, and early generated conclude contracts had no `BEHAVIOUR` block at all. Saves exist with
`AXE_Complete_SuborbRocketDev`, `AXE_Complete_SuborbRocketResearch` and
`AXE_Complete_EarlySatellites` all `state = Completed` while the same save still lists those three
as `activeProgram`: the bonus paid, the contract closed, the program never did. `maxCompletions = 1`
means replaying the contract cannot fix it.

Under `ProgramActive` charters that was cosmetic. Under `ProgramConcluded` it is a softlock — a
program stuck Active is one whose successors can never be chartered — so the repair is what makes
the gate change safe on an existing career.

Readiness is **tested, not latched** (`ksp-lazily-loaded-empty-not-absent`): `ContractSystem.loaded`
goes false in its `OnAwake` and true at the end of its `OnLoad`, so a scenario loading first would
read a live-but-empty contract list and "helpfully" conclude nothing. The check stays pending across
frames until the list is really there.

### A program's Mission Control folder lives only while it is active

Contract Configurator decides whether to draw a group at all with
`ContractType.AllValidContractTypes.Any(ct => g.BelongsToGroup(ct))` — at the root
(`MissionControlUI.GetGroups`) and at the child level (`MissionControlUI.CreateGroupItem`).
`AllValidContractTypes` filters on `ContractType.enabled`, which is a **load-time** flag set when the
CONTRACT_TYPE parses and never re-consulted against requirements. So stock behaviour draws a folder
for every program from the first minute of a career to the last; concluding one only greys its
counter to `Offered 0`. By the late game that is ~29 dead folders — the clutter conclusion was meant
to clear.

`AxeProgramGroupVisibility.Sync()` flips `enabled` (private setter, via Harmony `Traverse`) to match
program state, so no UI patching is needed — it drives the predicate CC already asks about. Called
from `Activate()`, `Conclude()`, and unconditionally after the load-time reconcile, because `enabled`
is static per KSP session and would otherwise carry one career's hidden folders into the next save
loaded.

Rules:

- **Exhausted one-offs retire.** `maxCompletions != 0 && ActualCompletions() >= maxCompletions`, CC's
  own test from the "Completed" status image. `maxCompletions == 0` means unlimited, so repeatables
  are never exhausted. This half is not optional: the program test alone left
  **Suborbital Rocket Development's folder on screen after it was concluded**, because
  `first_FirstFlight` sits in that group but is gated on *any starting program* and X-Plane Research
  was still active — so the gate passed for a contract already `Completed` at `maxCompletions = 1`,
  which could never be offered to anyone again. A folder showing only dead entries is the clutter
  this feature exists to remove.
- **Not program-gated → judged on exhaustion alone.** `AXEPrograms` (the charters), `Records`,
  `HumanRecords`. The charters gate on `ProgramConcluded`, which `Collect()` deliberately ignores: a
  charter must be visible precisely when its program is *not* active. Taken charters retire
  individually, so the folder shrinks to the ones still on offer and disappears once all 38 are
  chartered.
- **Flattened ANY, not ALL.** A contract naming several programs does so inside a `type = Any` OR
  group; verified across all 292 program-gated seed contracts that none ANDs two programs. So
  "is any referenced program active" is exactly the OR the config expresses. It is why the
  `CrewedOrbit` folder correctly outlives its own (never-chartered) program: it still holds
  `first_OrbitRecover`, accepted and unflown, whose `Any` group names `EarthObservationScience1`.
- **Load-time value is a ceiling.** A type that failed to parse also has `enabled == false`;
  re-enabling one would resurrect a broken contract. The set CC accepted is snapshotted before the
  first flip, so this can only narrow, never widen.

Three things that could plausibly have broken, and why they don't: accepted contracts stay listed and
flyable (the grouped tree is only built for the Available view — `displayModeAll && displayMode == 0`
— while the Active and Archive tabs return early into stock's flat list); save loading is unaffected
(`ContractType.GetContractType` reads the dictionary directly and does not filter on `enabled`); and
the only other readers of `AllValidContractTypes` are contract generation (skipping an inactive
program's types is correct — their `ProgramActive` requirement would reject them anyway) and one
display-title lookup that falls back to the raw name.

`tools/build_economy.py` fails the build if any program has an objective that can never be offered —
an unreachable objective strands a program active for the whole career, and does it silently
(`CompleteContractRequirement` matches by name against finished contracts and logs nothing on a miss).

## Program switcher ✅ DONE (config + code)

**Status:** implemented and (charters-side) complete. `AxeProgramHandler` ScenarioModule + the
`ActivateProgram` behaviour + a real `ProgramActive` requirement all live in `AXE.dll`
(`Source/AXE/`). Charters are authored in `design/Programs/ActivatePrograms.cfg` — **all 38 live
programs** referenced by seed contracts now have a "Begin Program: …" charter, wired into an
onboarding DAG (theme + funding order). The 4 programs RP-1 marks `isDisabled = true`
(CommercialApplications1/2, GEOCommNetwork, CrewedOrbit) are **deliberately
left un-chartered** so their contracts stay dormant, matching RP-1. The 4 outer-moon-landing
programs are chartered but still need M3 funding.

Design (as built):

Replaces RP-1's `ProgramHandler`. Pure-config + the `ProgramActive` requirement implemented in
`AXE.dll`:

1. For each program `P`, author an **"Activate [P] Program"** contract (`design/Programs/`),
   always offered once basic prerequisites (tech/era) are met, trivial to accept.
2. Member contracts keep their existing `REQUIREMENT { type = ProgramActive; program = P }`.
3. Make `ProgramActive` real (the M2 stub returns true): a small `AxeProgramHandler` ScenarioModule
   holds the set of started programs; accepting/completing "Activate [P]" adds `P`;
   `ProgramActive.RequirementMet` returns whether all listed programs are in that set.
   *(Pure-CC alternative: `ProgramActive` checks whether the `Activate_P` contract is accepted/
   completed via CC's own contract state — avoids a ScenarioModule but is clumsier for many programs
   and gives no UI. Prefer the ScenarioModule; it's the hook for a future "set your own goals" UI.)*
4. Result: opt-in themed bundles, **any order** (ahistorical), no funding/clock/confidence economy.
   Early programs gate on this for onboarding; late/exotic ones can be left fully open.

Depends on M2 validating (contracts must actually load before gating them is meaningful).

### A program brings its launch pads

`design/Programs/AxeProgramPads.cfg` lists which program unlocks which `gs_*` node. `AxeProgramPads.Grant` runs when a
program starts and once per load for every program started or concluded. It sets the node available at its real science
cost and marks its parts bought, posts one message, and does nothing if there is nothing new. `tools/contracts.py check`
fails if the list, the tree, the program's briefing or the node's text disagree. Decided 2026-12-23 after player feedback.
