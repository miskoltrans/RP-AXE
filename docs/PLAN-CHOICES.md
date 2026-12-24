# Plan: meaningful choices in the tree

**You are here (2026-12-24): findings 1, 2, 3, 5 and 6 are done in the tree, committed locally, not released. Next: the
dead-end check for engines, then you pick which of its nodes to fix. Findings 4, 7 and 8 are open.**

## The rule (user, 2026-12-24)

**Meaningful choices are the most important thing in the tree.** A dead end is only fine when it is a big trade-off: clearly
the best at something, right now, in return for leading nowhere. Most dead ends are not, so they go.

## The question

At every point of the tree, can a player sensibly pick more than one thing? The case that started this: KTDU-5A and AJ10
cost the same 29 science, the KTDU is better at the job, and the AJ10's node leads nowhere. So nobody has a reason to pick
the AJ10.

## How the walk works

`python tools/choice_walk.py --sure` (20 seconds, no KSP). It stops at every tier, once per role: first stage, upper
stage, leaving orbit, probe, crew ship. At each stop it builds the best stage every engine can make for 19 set missions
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
| 7 | T7 to T12 first stages | one answer at every tier; the big gas-generator kerolox engines win T8 to T11 in a row, so staged combustion never pays off in a first stage | discuss: what should staged combustion be for? | T8, T9 |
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
