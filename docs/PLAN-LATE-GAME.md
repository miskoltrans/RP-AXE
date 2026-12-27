# Plan: late lines that lead somewhere

**You are here (2026-12-27): steps 1 and 2 are released together in 0.9.13, tested in KSP. Next is step 3, the test of electric
engines, once the user says go. Open on the plan page: whether to build the mission "six people for a year".**

One step at a time: agree, build on a branch, test offline, look in KSP, release, next step. No step starts without a go.

## Decided by the user

- Early on science is tight, so a node should pay soon. Later players plan ahead, so a line may start weak if it leads
  somewhere. This is a guideline to talk about, not a rule.
- Engineering is what holds the late game back: mass, power, heat, life support, comms. Not science, not money.
- Future technology is welcome if it has a real basis.
- Four end goals: a base that feeds itself, crew beyond Mars, a big space station, cheap heavy launch. In the end it's a sandbox.

## The order

| Step | What | State |
|---|---|---|
| 1 | Three late lines: Mini-Mag Orion, late solar arrays, laser network. Plus what each comms level is good for | released in 0.9.13 |
| 2 | Space stations: three ways to build one, a science field for each module, bigger labs | released in 0.9.13 |
| 3 | Test electric engines that burn in time warp | needs a test plugin and KSP |
| 4 | Release them, with 100 times the thrust as a difficulty switch, off by default | after step 3 |
| 5 | Moon base: fuel from ice, greenhouses that feed people | open: which tiers |
| 6 | Exact burns at tier 14, burns without you at tier 16 | open: how a burn starts |

## Step 1, as built

| Node | Change | Where |
|---|---|---|
| Mini-Mag Orion, T16 (was "Magnetically-Confined Fusion Pulse Drive") | needs Orion **and** the fission-fragment engine, new name and text: the engine splits atoms, it doesn't fuse them | `tree/nodes.yaml` |
| Roll-Out Blanket Solar Array, T13 | 26% more power (527 W/kg), no longer folds back in | `design/Parts/AxeLateSolarArrays.cfg` |
| Large Rigid, Concentrating and Curved Array, T13 | their nodes are **gone**, the panels come with the best cells, Inverted Metamorphic Multijunction Cells, T13. The rigid one folds back in, the concentrator keeps 95% of its power for ten years. Owners keep what they bought | `tree/nodes.yaml`, `design/Tree/AxeMovedParts.cfg` |
| Deep-Space Laser Network, T15, 2,304 science, **new** | a laser band with ten times the data of Ka for the same dish and power | `design/Tree/AxeLaserComms.cfg` |
| Late solar panels | make the power their config says, not 3 to 21 times as much | `design/Parts/AxeUpstreamPartFixes.cfg` stanza 10, `BUG-CLASSES.md` |
| Comms Tech Level 1 to 11 | each says which camera it sends home from where, then the numbers, then what else you need (a player's wish) | `design/Tree/AxeCommsTexts.cfg`, level 11 in `AxeLaserComms.cfg` |
| The eleven comms nodes, T4 to T15 | say the same in short, because players read the node first: what you can send, two rates, the tracking station level, how it works | `tree/nodes.yaml` |
| High-Resolution Orbital Imager, T10, and Optical Deep-Space Downlink, T14 | text only: the camera's images are too big until comms level 8; two to four times the data, not twice | `tree/nodes.yaml` |
| Ten Deep Space Network cards | say that research opens the level and you buy it; no more promise about tracked craft, which KSP never enforces | `tools/build_tree.py` |
| Round blanket panel, sandbox only | 0.4 kW, not 114 | `design/Parts/AxeUpstreamPartFixes.cfg` stanza 11 |
| Smallest roll-out blanket, OKEB-25R 'Starship' | has the size of its model now: 5.8 kW and 11 kg, not 1.5 and 2.8 | same file, stanza 12 |
| 17 upgrades (solar cells, tank insulation) | no longer say that you have to purchase them, AXE grants them with their node | `design/Tree/AxeUpgradeTexts.cfg` |

**Why two solar nodes and not five:** at tier 13 a panel you size yourself gives 358 W/kg, in any shape, and tracking and folding
cost it nothing. The rigid, concentrating and curved arrays give 376, so their nodes sold almost nothing new for 1,908 science
each. The roll-out blankets give 527. The tree has 516 nodes now, it had 518.

Checked offline: the tree build and all its gates, the offline tests, and a full merge of the touched configs with the real
ModuleManager on both installs (RSS and Sol). The laser link and the panels also ran through the real code of
RealAntennas and B9PartSwitch. The numbers in the comms texts come from RealAntennas' own code and the data size of every
experiment in the merged config, and RSS and Sol give the same.

**Seen in KSP** (2026-12-26 and 2026-12-27, RSS install, new career; `-axe-autotest-late` checks the first two by itself, 55 of 55, and
`-axe-rndfocus=tel_deepSpaceLaserNetwork,nuc_magneticFusionPulsePropulsion,elec_deployableBlanketArray` takes the pictures of the third):

- The four arrays are rated at the power their config says, in the editor and in flight. The rigid array folds back in, the
  blankets have no button for it.
- An antenna at tech level 11 offers the laser band. From ten times Earth's distance from the Sun a 3 m dish with 10 W sends
  1,562.5 kbit/s by laser and 156.3 kbit/s on Ka.
- The new node and the two lines into Mini-Mag Orion look right in R&D.
- The concentrator makes 0.627 of its 0.656 kW in full sun. Next to the rigid array it stands in the shade and makes nothing until
  that array is folded.
- The two solar nodes hold what they should, and the comms nodes and the station cards show their texts.

Not seen in KSP: the texts in the side panel of R&D, and the whole step on the Sol install.

## Step 2, as built

The user flies 4.5 m stations, not Mir, and asked for a design that covers **every** station node. Before, Mir's core was the only
way to the five science modules, none of Mir's rooms could keep a crew alive, and 27 of the 44 station nodes led nowhere.

| What | Change | Where |
|---|---|---|
| The tree | 44 station nodes are 31 now: 13 fold into a neighbour. Mir's core **or** the 4.5 m habitat opens the five science modules. Skylab and the first lab lead to the big station, that leads to the big spin rings. The whole tree has 503 nodes | `tree/nodes.yaml` |
| Owners keep everything | a node that is gone gives its neighbour, a moved experiment gives the node it moved to, once per career | `design/Tree/AxeMovedParts.cfg`, `AxeMovedParts.cs` |
| Science fields | Kvant-1 the stars, Spektr cosmic rays, Kristall materials, Priroda the Earth, Kvant-2 life, the outside platforms telescopes | `tools/build_kerbalismlab.py` |
| Two new experiments | Semiconductor Crystals (Kristall, half a year, only counts once it is home) and Quail Life Cycle (Kvant-2, three months, eats like one more crew member), 3,000 science each | `KerbalismLab/StationExperiments.cfg`, `AxeSampleComesHome.cs` |
| Racks | 2, 4, 6 and 10 instead of 2 in every lab. Skylab's workshop, the 3.38 m Science Module, Kvant-1's laboratory and Kristall's largest room run lab experiments now. The outside platforms only take what flew on the outside | `KerbalismLab/Framework-4`, `Framework-7` |
| Samples | every crewed lab stores at least ten. The rule for that ran too early and only reached the Apollo mission module | `HardDriveConfigs.cfg` |
| Life support | scrubbers, pressure control and nitrogen in the 17 Mir and TKS parts with seats. Mir's core recycles water and has a treadmill. The TKS launches full. The outer compartments are rooms | `design/Parts/AxeStations.cfg` |
| Steering | the 3.38 m core 45 t, the 9 m core 300 t, Mir's core 130 t, Skylab's workshop 90 t, the TKS control block 40 t | `tools/build_fixed_avionics.py` |
| Crew science | Mir's core has the menus of the 4.5 m core | `Science/CrewScience/` |

**Order matters on flying parts.** A save knows the menus and experiments of a part only by their order among their own kind, so
everything new sits behind what a part had before (`KerbalismLab/_README.md`, "Order"). `tools/check_saved_modules.py` compares the
merged configs of two versions for that; run it before every release.

What an update does to stations in orbit: their labs keep the racks they were launched with, and whatever runs keeps running. Two
exceptions, both on purpose: an outside platform loses an experiment that belongs inside a lab, and CALET and AMS-02 wait for a
particle detector.

**Seen in KSP** (2026-12-27, RSS install). A new career (`-axe-autotest-stations`, together with `-axe-autotest-late`) and a copy of the
user's (`-axe-autotest-career=<folder>`), one start each:

- Every lab has the racks of the table above, and each stores at least ten samples. The outside platforms offer only what works outside.
- All 17 Mir and TKS parts with seats keep a crew alive. Mir's core recycles water and has a treadmill, and the TKS launches full.
- A station of eleven parts, 102 t: Mir's core steers it, and six scientists run all 14 experiments at once. After two days at 1,000x
  they still breathe clean air at full pressure, the greenhouse has made their oxygen, the crystals have grown as planned, and the
  quail have eaten as much as one person. The test flies at 45,000 km: AMS-02 and MAXI want high space, BTN-Neutron the magnetic field.
- The laboratory leaves the crystals alone: the patch is in place in KSP, and `offline_test.py home` shows what it does. The station
  test can't show it, because nobody sits in the laboratory itself.
- In the user's career this release takes nothing: money, science, contracts, programs, bought parts, 63 craft and debris stay. (Two bought
  parts count as not bought. They moved to other nodes in 0.9.5.) Mirmir Ferry keeps its 117 parts, all menus of its six labs and the
  state of every experiment. Four nodes come for free.

The merge that KSP wrote passes `check_saved_modules.py`, `check_tech_refs.py`, `contracts.py check` and `check_solar_wear.py`.

Not seen in KSP: the Sol install (its merge passes the same checks offline), and a flight from the ground with the new parts.

## Draft for the changelog

- **Late solar panels no longer make too much power.** The big Near Future arrays of tier 13 made up to 11 times what they
  should. **A ship or station that runs on them has less power after this update, so check it before you update.**
- **Two solar nodes at tier 13 instead of five.** Roll-out blankets give the most power for their weight, but stay out once
  unrolled. The large rigid array, the concentrator and the curved array now come with the best solar cells, because a panel
  you size yourself is nearly as good. The rigid one folds back in, and the concentrator keeps 95% of its power for ten
  years. If you bought one of the three, you keep it and get the cells for free.
- **Every comms node says what it is good for:** which camera you can send home from where, how fast, and which level of the
  tracking station you need. Its upgrade has the details.
- **The smallest roll-out array fits its size now:** the OKEB-25R 'Starship' weighs 11 kg, not 2.8.
- **Solar cell and insulation upgrades** no longer say that you have to buy them. They were free with their node all along.
- **Corrected the Deep Space Network cards.** Research opens a level of the tracking station, and you buy it in the Space
  Center. The old cards said it comes by itself.
- **New at tier 15: Deep-Space Laser Network.** The same dish sends ten times as much data as with Ka band, once your
  tracking station has its last upgrade. Near Earth, aim a big dish at the ground station itself.
- **Mini-Mag Orion** has its real name now and needs both Orion and the fission-fragment engine. If you own it, you keep it.
- **Three ways to build a station.** Mir, or the 4.5 m station with inflatables and greenhouses: either one opens all five science
  modules. Or the big one, from Skylab to 9 m modules with the biggest labs and spin rings. 13 station nodes are now part of their
  neighbours. You keep everything you bought.
- **Mir and the TKS keep a crew alive.** Their rooms clean the air and hold pressure, Mir's core recycles water and has a
  treadmill, and the TKS launches with full supplies.
- **Bigger labs run more at once:** 2, 4, 6 or 10 experiments, where every lab used to run 2. This counts for labs you build from
  now on.
- **Two new experiments for stations.** Grow semiconductor crystals for half a year and bring them home, or raise quail for three
  months. They're worth 3,000 science each.
- **Every crewed lab stores at least ten samples.** Most of them stored none.
- **More station parts can steer:** Mir's core, the 3.38 m and 9 m cores, Skylab's workshop and the TKS control block.
- **CALET and AMS-02 now need a particle detector** and open with Spektr. NICER and ASTERIA open with the outside platforms, which
  only take experiments that belong outside.
