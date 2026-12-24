# Plan: meaningful choices in the tree

**You are here (2026-12-24): C1, C3, C4 and D1-D11 are built, committed locally, not released. C2 (AJ10 to T3) was not
picked. All offline checks pass, KSP has not been started with it. Next: a look in the game, then the 31 dead ends the tool
cannot judge (solids, jets, electric, nuclear, thrusters).**

## Story check (2026-12-24)

- **Decided by the user:** C4 keeps all three roads, because the F-1 must not feel like you have to follow history to get it;
  its text says so. On the `fd_engineMaturation` road 10 of the 11 upgrades there are for engines it does not include, which
  is accepted. D7 stays, although 3 of the 5 upgrades need the RD-191; the text tells players.
- **Changed from the approved list:** D9, NK-21 goes to `pc_rg1` (it burns RG-1) instead of `pc_zenitKerolox`. Same tier and price.
- **New titles:** `pc_stentor` *Multi-Chamber Peroxide Combustion*, `pc_fluorineOxidizerChemistry` *Pump-Fed Fluorine
  Combustion*, `pc_restartableClosedCycle` *Closed-Cycle Engine Revival*, `pc_modularORSCII` *Drop-In Kerolox Engines*.
- **Found and fixed:** F-1A sat on `fd_keroloxClusterCeiling`, the mid-size road, where the F-1 is not. It is now on
  `fd_advancedGasGenKerolox` T11, behind the F-1B.
- **Old careers:** `AxeMovedParts.cfg` keeps the Gamma-2, Gamma-8, AR-1 and RS-84. Science spent on a removed node is lost.

## The rule (user, 2026-12-24)

**Meaningful choices are the most important thing in the tree.** A dead end is only fine when it is a big trade-off: clearly
the best at something, right now, in return for leading nowhere. Most dead ends are not, so they go.

## Suggested choices, C1 to C4 (2026-12-24, built except C2)

Finding 7 was wrong: `choice_walk.py` only counted money. It now also asks what a first stage carries when the launch pad is
full (500, 1,200 and 3,000 t, `AxeFacilities.cfg`), and every first-stage stop from T7 up is a CHOICE. 44 of 66 stops are.

| | Change | Result |
|---|---|---|
| C1 | Text only, six nodes: say what staged combustion and hydrogen are for. On a full 1,200 t pad at T10: F-1 283 t for 13,300 funds, RD-270 322 t for 15,600, NK-33 329 t for 14,800, M-1 395 t for 67,900 | the trade exists, the game never says so |
| C2 | `fd_blowdownRestart` T4 -> T3 with only the AJ10-104 and AJ10-138; Astris and both Juno engines to `pc_ntoHypergolics` T4 | T3 leaving orbit becomes CHOICE (RZ.20 or AJ10). Catch: the AJ10-138 burns NTO, one node early |
| C3 | E-1-500k from `fd_gasGeneratorApex` to `fd_matureKeroloxClusterUprating`, both T9 | the toll node becomes the mid-size answer, the apex node keeps the F-1B |
| C4 | `fd_gasGeneratorCeiling` T8 opens with ANY of `fd_saturnKerolox`, `fd_engineMaturation`, `fd_titanStorableConversion` | Titan II and the production uprates lead on (483 / 602 / 674 science) |

Tried and dropped: folding `fd_matureKeroloxClusterUprating` into the apex node (two H-1 versions on one node, the build refuses),
and moving only the AJ10-104 to T3 (17% behind the RZ.20). C1-C4 and D1-D11 build together in a scratch copy: all gates clean,
524 nodes, 45 of 66 stops a CHOICE. Draft texts for C1-C3 are on the review page.

## Engine dead ends, D1 to D11 (2026-12-24, built)

`python tools/dead_ends.py` lists every engine node that leads nowhere: 79, of which 38 below T14 can be judged. With
launch pads counted, 8 are pointless, 29 thin, 1 earns its place (`pc_hydyne`). The fixes below were built together in a scratch copy: build and all
gates clean, 524 nodes, 2 pointless left (`cryo_tripropellant`, `comp_digitalEngineControl`), no stop loses its choice. The RD-270M is
better than first thought: from a full pad it lifts 17-19% more than the RD-270, at three to four times the price.

**Give it a road** (`ANY` = `anyToUnlock`):

| Node | New parents | Science to reach it |
|---|---|---|
| `fd_longMarchStorable` T5 | `fd_storableSustainer` (Viking, YF-3) instead of `fd_orbitalMultiChamber`, + `pc_ntoHypergolics` | 134, as before |
| `fd_gasGeneratorCeiling` T8 | ANY: `fd_saturnKerolox`, `fd_engineMaturation`, `fd_titanStorableConversion` | 483 / 602 / 674 |
| `cryo_deepThrottleHydrolox` T9 | ANY: `cryo_gasGeneratorHydrolox`, `cryo_extendedBurnExpander` | 1,028 / 1,089 |
| `pc_fluorineOxidizerChemistry` T10 | `pc_juno_ClF3` instead of `pc_refinedStorableORSC` | 1,084, was 1,942 |
| `cryo_matureGasGeneratorHydrolox` T10 | ANY: `cryo_largeHydrolox`, `cryo_toroidalAerospikeNozzle` | 1,748 either way |
| `pc_operationalStorableORSC` T11 | ANY: `pc_refinedStorableORSCII`, `pc_stagedCombustionCeiling` | 2,986 either way |
| `fd_reusableGasGenKerolox` T12 | ANY: `fd_terminalGasGenKerolox`, `fd_advancedGasGenKerolox` | 3,471 either way |
| `pc_modularORSCII` T13 | ANY: `pc_modularORSC`, `pc_restartableClosedCycle` | 5,984 / 4,940 |

**Fold it** (7 nodes, 6,437 science):

| Node that goes | Its engines go to |
|---|---|
| `pc_htpSustainer` T4 | Gamma-2, -8 to `pc_stentor` T3, where the Gamma-8 is the best booster under 8 t by 5% |
| `cryo_toroidalAerospikeNozzleII` T10 | J-2T-250K to `cryo_matureGasGeneratorHydrolox` T10 |
| `pc_rd270Variants` T11 | RD-270M to `pc_operationalStorableORSC` T11 |
| `pc_throttledClosedCycle` T10, `pc_refinedMixtureClosedCycle` T11 | NK-21 to `pc_zenitKerolox` T10, NK-39 to `pc_rg1Uprating` T11 |
| `pc_americanORSCKerolox` T12 | AR-1, RS-84 to `pc_modularORSC` T12; AJ26-58, -60, NK-9-2009 to `pc_restartableClosedCycle` T12 (now from `pc_zenitKerolox`) |
| `pc_extendedNozzleUpper` T12 | RD-58M-CCN to `cmp_compositeNozzleExtension` T14 |

Owners of moved parts (Gamma, AR-1, RS-84) need a line in `AxeMovedParts.cfg`; every folded node needs its text reviewed.
Also builds clean: the early AJ10 versions (AJ10-42, -101A, -118) on `fd_blowdownRestart` instead of the Agena's node.

**Tried and dropped:** folding `cryo_extendedBurnExpander` (RL10A-3-3A) away. It removed the only real choice at T8.
**Left alone:** 23 thin nodes, mostly upgrades worth having if you fly that engine; `cryo_tripropellant`,
`cryo_expanderBoosterScale`, `cryo_boosterHydroloxCeiling`, `comp_digitalEngineControl` (T12-13, reuse and fuel switching are
not modelled); 31 solid, jet, electric, nuclear and thruster nodes that need another test.

## The question

At every point of the tree, can a player sensibly pick more than one thing? The case that started this: KTDU-5A and AJ10
cost the same 29 science, the KTDU is better at the job, and the AJ10's node leads nowhere. So nobody has a reason to pick
the AJ10.

## How the walk works

`python tools/choice_walk.py --sure` (20 seconds, no KSP). It stops at every tier, once per role: first stage, upper
stage, leaving orbit, probe, crew ship. At each stop it builds the best stage every engine can make for 22 set missions
and compares funds per successful flight. A node counts as useful if it is within 10% of the best the player can have.
`--sure` repeats it with launches at half and double price, plain tanks only, and 15% instead of 10%; SURE means the
finding held every time. `--node ID` and `--job KEY` explain one node or mission. All results: `manifest/choice-walk.tsv`.

What it cannot see: solid motors, jets, electric engines, cabins, structure and science parts; how an engine feels to fly;
history; and flying an engine again after recovery, so tiers 12 and up (reusable engines) are only a hint.

## Findings, tiers 2 to 11

Of 29 nodes (29 science or more) whose engines are never useful, 15 are in tiers 4 to 11, and 7 of those are dead ends.

| # | Where | What happens | Suggested fix | Sure |
|---|---|---|---|---|
| 1 | T4 Moon probe | KTDU-5A was the only answer; AJ10 cost the same, was 24-41% worse and led nowhere | DONE: KTDU-5A moved to T5, the AJ10 leads on, see below | yes |
| 2 | T4 -> T6 peroxide engines (`pc_htpSustainer`, `pc_larchPeroxide`) | 29 + 115 science, about 50% worse than the best at everything | DONE: T6 node gone, the Larch versions move to `pc_hydrazineMonoprop` T5 (catalysts), which players take anyway | yes |
| 3 | T4 -> T7 Viking (`fd_storableSustainer`, `fd_blendedStorableFuel`) | 29 + 216 science, 27-34% worse | DONE: T7 node gone, the later versions move to `pc_hdaOxidiser` T7, retitled High-Density Storable Propellants | yes |
| 4 | T5 -> T7 Titan (`fd_titanTandem`, `fd_titanStorableConversion`) | 58 + 216 science, only 12-19% worse, then a dead end | give it a future; it is close enough that this alone makes it a choice | no |
| 5 | T6 `fd_longMarchBoattail`, `pc_udmhBoosterFuel` | 115 science each, 30-33% worse, dead ends | DONE: both gone. The boattail comes with the YF-21 (`fd_longMarchStorable`), S-3FH moves to `fd_titanStorableConversion` T7 | yes |
| 6 | T3 RZ.20 (`cryo_hydroloxPrototype`) | the only answer for leaving orbit (next is +32%), and it leads to 33 nodes. Its text says kerolox still wins | DONE: text corrected. The shortcut itself was kept on purpose (ECONOMY.md 10) | yes |
| 7 | T7 to T12 first stages | looked like one answer at every tier, because only money was counted. On a full launch pad staged combustion carries 15% more and hydrogen 30-40% more | text only, see C1 | corrected |
| 8 | T9 `fd_matureKeroloxClusterUprating`, T11 `fd_advancedGasGenKerolox`, `pc_rd270Variants` | 504 and 1,044 science each for engines that are never the answer | fold into neighbours | yes |

T4 `fd_orbitalMultiChamber` and `pc_ntoHypergolics` are also never the answer, but they lead to 13 and 33 nodes, so buying
them still makes sense.

## Four ways to fix a stop

1. Give the loser a future: hang something people want behind it.
2. Make the winner cost something: its own dead-end node, so taking it delays the rest.
3. Fold it in: move the upgrade into a node players want anyway, where the technology fits. Never onto its own engine's
   node (the first version would never be used; the build refuses it, R5) and never before its engine.
4. Say it: if the engine does have a job, the node text should name it.

Engine stats stay real, so they are not a fix.

## KTDU-5A against AJ10

**Correction.** The numbers given in the first discussion were wrong in two ways. AXE always gives engines full flight data
(`AxeAlwaysMaxData.cs`), so there is no unreliable first flight; and the light high-pressure tank from `met_isogrid`
(4 science in all) was left out, which made the AJ10 look too heavy. Correct, calculated:

| Stage plus 350 kg probe | Science in all | To the Moon | Works | To the Moon and into orbit | Works |
|---|---|---|---|---|---|
| RZ.20 | 16 | 1,154 kg | 99% | cannot (one start) | |
| AJ10-37 (early) | 4 | 1,867 kg | 89% | cannot (one start) | |
| Agena BA-5 | 33 | 1,603 kg | 98% | cannot (one start) | |
| AJ10-138 | 33 | 1,660 kg | 100% | 2,609 kg | 99% |
| KTDU-5A | 33 | 1,248 kg | 97% | 1,742 kg | 94% |

What that changes: "the AJ10 is the dependable one" is almost no advantage in AXE, so the AJ10 needs a future more than we
thought. The early AJ10 can send up to about 420 kg to the Moon, not 225. And the RZ.20 is already a good first lunar engine.

**Decided 2026-12-24: the KTDU-5A comes one tier later**, on `fd_spacecraftPropulsion` T5. At T4 the S5.23, Agena BA-7 and
AJ10-138 are then within 12% of each other for a lunar orbiter, each with its own strength, and the KTDU is a step up.

- The AJ10's node opens the same next steps as the Agena's (`fd_spacecraftPropulsion` T5, `fd_propellantUllage` T7,
  `anyToUnlock`). A payoff at T7 alone is too late: by then 29 science is small change.
- Ranger's midcourse motor (hydrazine) moved from that T5 node to `pc_hydrazineMonoprop` T5, to stay within six engines.
- Careers that bought a moved part keep it: `design/Tree/AxeMovedParts.cfg`, read by `AxeMovedParts.cs`.
- Open: the early AJ10 versions (AJ10-42, -101A, -118) still sit on the Agena's node; the AJ10's fits better.

The options it was picked from, each built and walked in a scratch copy (the AJ10 leads on in all of them):

| Option | What the walk says | Weak spot |
|---|---|---|
| Later: KTDU moves to `fd_spacecraftPropulsion` T5 | T4 probe becomes CHOICE: S5.23, Agena BA-7 and AJ10-138 within 12% | the KTDU costs 91 science in all instead of 33 |
| Own dead end at T4 | T4 probe becomes TRADE | some will still always take it |
| Acid: KTDU moves to `pc_akOxidiser` T4 (it burns AK27), against NTO | TRADE | that node is then the best answer for four roles |
| Early: the AJ10's node moves to T3, KTDU stays | T3 leaving orbit becomes CHOICE (AJ10 or RZ.20); first engine that can brake into lunar orbit | the KTDU is still the one answer at T4 |

Not built: earn the KTDU's node by finishing Early Lunar Probes (needs a small change to `AxeProgramPads`), or a high unlock
price in funds (all these engines cost 1,080 to unlock today; one flight with the KTDU saves about 1,300).

Also considered: swapping the KTDU with the S5.19 (KTDU at T5). It becomes a plain upgrade on a path you want anyway.
Side cost of the design: Agena and KTDU together cost 58 instead of 29.

## The other engine dead ends: solids, jets, electric engines, thruster fuels (BUILT 2026-12-24, except 4)

`tools/dead_ends.py` cannot judge 31 dead ends, because it only compares liquid engines. `python tools/other_engines.py`
(a few seconds, no KSP; `--all` for every node) judges each kind against its own kind. The user's answers: 4 no, 11
option A, the rest as suggested. Not released, not booted in KSP.

| # | Suggestion | Why |
|---|---|---|
| 1 | Castor 120 moves T10 -> T11 to `pc_gemStrapOnCatalog`, which opens from `pc_scoutMarkIII`, `pc_allSolidStaging` or `pc_filamentWoundSolid` | the GEMs never win, not even at half price; the Castor 120 leads by 50% as a strap-on under 250 to 600 t |
| 2 | `pc_fiveSegmentSolidScaleUp` folds: RSRMV to `pc_filamentWoundSolid` T10 | loses every job, by 38% or more |
| 3 | `pc_apogeeKickCatalogIII` also opens from `pc_solidUpperStage` | the IUS leads to the Castor 30 |
| 4 | `pc_pioneerVernierTrim` folds into `pc_scoutSolids` T4 | NO (user): the node stays |
| 5 | XLR99-RM-3 to `aero_hotStructure` T6; RM-5 from the F-1 node T8 to `fd_ammoniaCombustionRefinement` T7, which follows aero_hotStructure | one road for the X-15 |
| 6 | `fd_regenCooling` also opens from `pc_rp1` | the RP-1 text already explains it |
| 7 | `av_refinedTurboprop` folds into `av_highTempTurbojet` T5, which also opens `av_mach2Turbojet`; `av_turboprop` also opens `av_highBypassTurbofan` | R-11 to R-13; a propeller to a big fan |
| 8 | `av_advancedFighterTurbojets` folds into `av_advancedHighSpeedTurbojets` T8, which also opens `av_secondGenAfterburner`, which also opens `av_fourthGenFighterTurbofan` | a turbojet road to the AL-31 |
| 9 | F135 moves T10 -> `av_fifthGenFighterTurbofan` T12, which also opens from `av_vtolVectoredTurbofan` | performance: the F135 pulls 17% harder for its weight than the next fighter engine; 1,440 science instead of 720 |
| 10 | `av_combinedCycleSSTO` follows `av_ramjetAdvanced` instead of the fourth-generation fighter node | RAPIER road about 1,600 science cheaper |
| 11 | Big electric engines open the power supplies that hold their upgrades | option A, see below |
| 12 | Cavea-B folds into `pc_storableRcsPropellants` T8, ASCENT into `gnc_longLifeRCS` T11, which also opens from `pc_cryogenicRcsFeed` | Cavea-B ties the best storables; ASCENT is 7% better than hydrazine |

Five nodes go (3,838 science), no engine or upgrade is lost, the choice walk keeps its 44 choices.

**11, option A built.** The PIT, the X3/HERMeS and the ion engines were dead ends, while their upgrades sat on the power supply road,
which starts at the kilowatt supply and also asked for ten nodes of solar cells.
- **A (built):** `ep_fiftyKilowattPPU` T13 opens from `ep_multiKilowattPPU`, `ep_pulsedInductive` or `ep_nextGenGriddedIon`
  (`same_tier: true`); `ep_hundredKilowattPPU` T14 opens from `ep_fiftyKilowattPPU` or `ep_nasaHighPowerHall`, no gallium-arsenide
  cells. X3 plus its 200 kW version 15,788 -> 8,159 science; PIT plus its 200 kW version 12,836 -> 7,115; ion plus upgrades
  9,419 -> 6,215; cheapest road to 100 kW 11,396 -> 7,115. Skipping cells punishes itself: 200 kW of panels weigh 40 t on the
  first cells, 3.4 t on thin silicon, 1.6 t on gallium arsenide.
- **B:** only the 50 kW half. The Hall node stays a dead end, 100 kW costs 10,352.
- **C:** leave it. The PIT (heavy cargo) and HERMeS (small fast probes) are worth buying as dead ends, the ion node is not.
- Story: the engine and its supply are still two breakthroughs, and the 1, 10, 50, 100 kW chain is unchanged. The engine now leads
  to the supply built for it, as the X3 did in real life. A quirk that was there before: the NuPIT already draws 205 kW at T12,
  before any supply, so no text may say that a supply is what makes these engines run.
- **Solar back into the story (built):** option A dropped the link from solar cells to the 100 kW supply, and the user missed solar
  leading to ion engines. So `ep_griddedIon` T12 opens from `ep_hallEffectThruster` or `elec_galliumArsenideCell` T11: Deep Space 1
  ran NSTAR on cells made with gallium arsenide. Nothing gets more expensive.
- The first draft let the ion engines open the 100 kW supply. That was wrong: it holds nothing for them.

Stay dead ends, each with something of its own: `av_hydrogenJet`, `fd_ammoniaCombustionRefinement` (5), `nuc_nuclearRamjet`,
`pc_apogeeKickCatalogIII`, `pc_gemStrapOnCatalog` (1), `gnc_longLifeRCS`, `av_fifthGenFighterTurbofan` (9), `av_combinedCycleSSTO`.
`ep_kryptonFeed` is left alone: the working fluid is its own axis (earlier decision).

Not engine questions, for a later pass: `edl_crewedRecovery`, `int_crewedRetroPack`, `int_heavyLaunchEscape`, `int_tksFerry`,
`jpl_modernRobotic`.

Found on the way:
- **Castor 4AXL, ROEngines bug:** `Castor4AXL_BDB.cfg` gives the fuel mass (13,126 kg) as litres, so it holds 23,233 kg, 77% too
  much. Not ours to patch; worth reporting upstream. The tool uses the right mass.
- The `RFTech-AddOxygenGas` card on `pc_cryogenicRcsFeed` does nothing: no config reads it.
