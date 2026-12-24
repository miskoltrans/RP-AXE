# Plan: meaningful choices in the tree

**You are here: the walk is built and has run once (2026-12-24). Nothing in the tree has changed. Next: you pick which
findings to work on. The lunar engine topic (KTDU-5A against AJ10) is parked, see the end.**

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
| 1 | T4 Moon probe | KTDU-5A is the only answer; AJ10 costs the same, is 24-41% worse and leads nowhere | parked, below | yes |
| 2 | T4 -> T6 peroxide engines (`pc_htpSustainer`, `pc_larchPeroxide`) | 29 + 115 science, about 50% worse than the best at everything | put the uprates in the first node: one 29-science pick for fans of the British engines | yes |
| 3 | T4 -> T7 Viking (`fd_storableSustainer`, `fd_blendedStorableFuel`) | 29 + 216 science, 27-34% worse | same: move the uprates to the first node | yes |
| 4 | T5 -> T7 Titan (`fd_titanTandem`, `fd_titanStorableConversion`) | 58 + 216 science, only 12-19% worse, then a dead end | give it a future; it is close enough that this alone makes it a choice | no |
| 5 | T6 `fd_longMarchBoattail`, `pc_udmhBoosterFuel` | 115 science each, 30-33% worse, dead ends | fold each into the node before it | yes |
| 6 | T3 RZ.20 (`cryo_hydroloxPrototype`) | the only answer for leaving orbit (next is +32%), and it leads to 33 nodes. Its text says kerolox still wins | correct the text. The shortcut itself was kept on purpose (ECONOMY.md 10) | yes |
| 7 | T7 to T12 first stages | one answer at every tier; the big gas-generator kerolox engines win T8 to T11 in a row, so staged combustion never pays off in a first stage | discuss: what should staged combustion be for? | T8, T9 |
| 8 | T9 `fd_matureKeroloxClusterUprating`, T11 `fd_advancedGasGenKerolox`, `pc_rd270Variants` | 504 and 1,044 science each for engines that are never the answer | fold into neighbours | yes |

T4 `fd_orbitalMultiChamber` and `pc_ntoHypergolics` are also never the answer, but they lead to 13 and 33 nodes, so buying
them still makes sense.

## Four ways to fix a stop

1. Give the loser a future: hang something people want behind it.
2. Make the winner cost something: its own dead-end node, so taking it delays the rest.
3. Fold it in: move the engine into a neighbouring node, so it is a bonus instead of a purchase.
4. Say it: if the engine does have a job, the node text should name it.

Engine stats stay real, so they are not a fix.

## Parked: KTDU-5A against AJ10 (2026-12-24)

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

Design so far, not decided:

1. First Moon probes on the early AJ10; say so in its node text and in the Early Lunar Probes briefing. First check that a
   rocket of that time lifts the 1.0 to 1.9 t.
2. Three upgrades at 29 science: KTDU-5A on its own dead-end node (theme: restarting in weightlessness without settling the
   fuel first); AJ10-138, with `fd_propellantUllage` moved behind it so it leads to Apollo's engines; Agena, which leads to
   the probe and Soyuz engines.
3. S5.19 stays where it is: a cluster of them cannot reach the Moon in one stage.
4. Careers that already have the KTDU get the new node free, once.
5. If the KTDU still wins every time, raise its node to 58 science.

Also considered: swapping the KTDU with the S5.19 (KTDU at T5). It becomes a plain upgrade on a path you want anyway.
Side costs of the design: Agena and KTDU together cost 58 instead of 29; Apollo without the AJ10 node costs 29 more.
