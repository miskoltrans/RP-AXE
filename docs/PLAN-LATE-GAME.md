# Plan: late lines that lead somewhere

**You are here (2026-12-27): steps 1 and 2 are released in 0.9.13. Steps 3 to 6 are built on the branch `electric` and come together as
0.9.14. They have run in KSP. Now the user tries them, and then they are released. Not tried: this version on the Sol install,
Principia itself, and other electric engines than Dawn's in flight. Open: whether to build the mission "six people for a year".**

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
| 3 | Test electric engines that burn in time warp | flown on 2026-12-27, Background Thrust works |
| 4 | Release them, with 100 times the thrust as a difficulty switch, off by default, and engines that live with the power they get. A hot radiator at tier 16 for the late nuclear engines | built, flown in KSP on 2026-12-27 |
| 5 | Moon base: greenhouses that feed people at tier 15, fuel from Moon ice at tier 16 | built, ran in KSP on 2026-12-27 |
| 6 | Burn helper: exact burns at tier 14, small burns without you at tier 16 | built, flown in KSP on 2026-12-27 |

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

## Step 3, as tested

Sol install, Background Thrust 0.6.12, `-axe-autotest-electric` (`Source/AXE/AutoTest/AxeElectricTest.cs`), third flight, 2026-12-27.
A probe on the Dawn bus with an NSTAR: 91.7 mN, Isp 3,096 s, 2.31 kW in normal time.

**The same test with the mods of the RSS install** (Kerbalism 3.41, RealFuels 15.15.0, TestFlight 2.12.0, in a separate test folder,
2026-12-27): 44 passed, 0 failed. 99.8 to 100.0% of the speed and the xenon at every rate up to 6,000,000, the planned burn ends with
0.00 m/s left, and the switch for Principia players pushes exactly 100.0 times as hard.

**A copy of a real career** (63 craft, 1987, `-axe-autotest-career`, 2026-12-27): 63 passed, 0 failed. Nodes, science, funds, reputation,
contracts and programs are as saved. A base with three people and a SNAP-2 has one power system, runs as before and uses 5.1 of the
10 kW, up to 100,000 times speed. **Ordinary engines burn in time warp too:** an AJ23 Transtar (26.8 kN) on a probe that has been flying
for years gets 100% of the speed for 100% of the fuel at 10 and 100 times speed and 98% at 1,000, on the same ignition, and its tanks
keep their size. MechJeb's "execute next node" flies an ordinary burn as always, 0.03 m/s left. The mod follows MechJeb's Smart A.S.S.
before the game's own autopilot, also when it was left on an old direction.

| Question | Answer |
|---|---|
| Does it burn at 100 to 100,000 times speed? | Yes. 99.8 to 99.9% of the speed and of the xenon at every rate, up to 6,000,000 |
| Does a planned burn stop by itself? | Yes. 60 m/s, 13.8 days in 86 s, 0.00 m/s left. Time slows down step by step |
| Does MechJeb hold a direction in time warp? | Yes, Smart A.S.S. holds prograde within 0.01 degrees. "Execute next node" doesn't work in time warp (their issue 9) |
| Far from the Sun? | At full throttle the engine drains the battery, goes out below 0.8% and stays out until it is shut down and started by hand. It wastes no xenon. Throttled down to the power there is, it burns on at every rate |
| At night? | With the Dawn bus's own battery (22,050 kJ) it burns through every night 800 km up. With 4,000 kJ it goes out in the first night |
| With a reactor? | Yes. Before step 4, SystemHeat's half dropped time warp to 100 times. Now it runs at 1,000,000 |
| Leave the probe and come back? | Nothing is lost. The engine works, also without a radio link |

- **Only the ship being flown burns:** the mod switches its background part off for RealFuels engines (`AllowBackgroundProcessing`).
- **From 100,000 times speed on, electricity is free.** That is BetterTimeWarp, which we recommend: its preset sets the cheat
  `InfiniteElectricity` above warp index 4. An ion engine needs no arrays there. Kerbalism's own consumers still pay.
- SAS modes and MechJeb need Basic Avionics on a probe with fixed avionics, like everything else in the game.

## Step 4, as built

| What | Where |
|---|---|
| Background Thrust is recommended, in every preset and in the README | `tools/gen_netkan.py` |
| Reactors have one power system, Kerbalism's. SystemHeat's is gone, RealismOverhaul's radiator masses are back in (24 kg to 2.5 t) | `design/Parts/AxeReactors.cfg` |
| Dawn's and Deep Space 1's built-in engine takes 2.3 kW, like the same engine as a part | `design/Parts/AxeElectricEngines.cfg` |
| Switch "Electric engines push 100 times harder", difficulty settings, page RP-AXE, off by default. In flight: 99.6 times the push, same power, same Isp, ages 100 times faster | `Source/AXE/AxeElectricThrust.cs` |
| The pulsed inductive thruster (NuPIT) runs on batteries. Upstream calls it pressure-fed, and RealFuels then wants its electricity in a pressurized tank | `design/Parts/AxeElectricEngines.cfg` |
| The radiator node says that only late nuclear engines need its panels | `tree/nodes.yaml` |
| 15 engine nodes and 3 reactor nodes say what each one is good for, every number checked against the merged config | `tree/nodes.yaml` |

Offline: suite `electric` in `tools/offline_test.py`, 32 checks. `tools/check_saved_modules.py` knows the two modules that are gone on
purpose.

### Engines that live with the power they get

The user said "build it" on 2026-12-27. `Source/AXE/AxeElectricPower.cs`; no config, nothing in the save.

RealFuels treats electricity as a propellant in a tank: below 0.8% of the battery the engine goes out and stays out, and in time warp
one tick burns more than a battery holds. So these engines (electricity among the propellants, vacuum Isp above 800 s) no longer draw
from the battery:

- **They pay in Kerbalism's books,** where a tick's production and use are added up before the battery is touched. They pay last of all,
  out of what everything else leaves over, so they can't take what the crew needs, not even when the Sun goes down during a tick that is
  an hour long.
- **The push is the share of the power they can have:** what was left over in the last tick, what reactors and fuel cells hold back behind
  a full battery, and what the battery holds above its reserve. The share goes into RealFuels' `flowMult`; gauge and plume follow.
- **The reserve** is a quarter of the battery, or more if the rest of the ship needs more to get through the longest night of this orbit.
- **They never quite stop** (0.01% glows on): to TestFlight every start is a new ignition that can fail. The price: it counts the wait as
  running time, so an engine that sits out every night ages by the clock and not by its push.
- **Free electricity changes nothing for them.** Kerbalism doesn't know that cheat.
- **Background Thrust's hidden tank for electricity is off for these engines.** In fast time warp it is many times bigger than the ship's
  battery and empty.
- If Kerbalism's books ever look different, the engines go back to RealFuels' way and the log says so once.

Offline: suite `power` in `tools/offline_test.py`, 80 checks with the real code of RealFuels and Kerbalism: panels for a third of the power,
reactors, nights, a flight away from the Sun, warp changes, every warp speed up to 6,000,000. In flight: `FarOut`, `StepUp`, `ReactorFeeds`
and `Shadow` in `-axe-autotest-electric`.

**Seen in KSP** (2026-12-27, the mods of the RSS install). `-axe-autotest-electric`, 78 of 81 checks. What failed there passed in a live
test afterwards: twice the test itself was wrong, once it was the exhaust of the late engines (below). Two and a half times as far from
the Sun as Earth the arrays had power for 32 to 36% of the push. Push, xenon and the electricity paid were that share at every speed from
100 to 6,000,000 times, and the battery never fell below 25.0%. With two of four arrays folded in, 1.6 times as far out, the push went
from 100 to 62% and came back with them (live test `probe`). The menu says so while time warp is on. Right after it the last long tick
leaves a surplus, so the engine runs at full power for some minutes. 800 km above Earth it burns through every night on the bus's own
battery (100.0% of the push); with a small one it fades and is back every morning (69.5%). The switch for Principia players pushes 100.3
times as hard.

## Found on the way: late nuclear engines overheat

Flown on 2026-12-27 in the RSS mod list, each engine alone in space with endless propellant (`LateEngines` in
`Source/AXE/AutoTest/AxeElectricTest.cs`). SystemHeat switches an engine off above its limit.

| Engine | Heat | Limit | Off after, as delivered | With a loop each | Our biggest panel, 1.3 MW and 3.8 t |
|---|---|---|---|---|---|
| Dusty plasma fission fragment, T15 | 705 MW | 1,500 K | 0.7 s | 8.5 s | 544 panels, 2,060 t |
| Afterburning fission fragment, T15 | 450 MW | 1,400 K | 65 s | 73 s, the magnets | 337 panels, 1,280 t |
| Nuclear salt water, T16 | 536 MW | 2,500 K | 0.1 s | 1.0 s | 413 panels, 1,560 t |
| Mini-Mag Orion, T16, both sizes | 2.6 MW | 473 K | 8 s (by the numbers, not flown) | has one loop | 3 panels, 11 t |

- **Engine and magnets share loop 0 as delivered.** The magnets of the first three stop working at 130 to 150 K, so the engine's heat
  stops them at once. Whatever we decide, the magnets need a loop number of their own in the config.
- **Straight from the pad they don't start at all:** a loop begins at the temperature of the air, about 290 K.
- The magnets make only 40 to 50 kW, but a panel gets rid of 6 to 10 kW at that temperature. 9, 5 and 6 of our biggest panels keep them
  below their limit.
- The times with a loop each match a calculation from SystemHeat's formulas to a tenth of a second.

Our six panels radiate no more above 500 K. The engines are meant for radiators at 1,200 K and more, which only the mod Heat Control
has. NASA's study of the dusty plasma engine (Werka, NIAC 2011, `niac_2011_phasei_werka_ffre_tagged.pdf`, pages 11 and 12) gives 113.4 t for
the engine, the mass ours has, and 64.1 t for its cooling. For the afterburning one it is 179 t of radiators plus 15% for pumps
(figure 6-4). RealismOverhaul calls the salt-water engine science fiction and cites a paper that says it doesn't work.

**Decided by the user on 2026-12-27:** "you have an engine - you can run it but it's expensive - you need future to make it usable it's
good story". So the engines stay at tier 15, where a few hundred of today's panels cool them, and a hot radiator comes at tier 16.

### The hot radiator, as built

`design/Parts/AxeHotRadiator.cfg`, node `th_highTemperatureRadiator` (T16, parents: the pumped-loop radiators and the fission-fragment
engine).

| Engine | Hot panels | Of the old ones | Heavier by, for the magnets' cooling |
|---|---|---|---|
| Dusty plasma fission fragment | 11 | 544 | 35 t |
| Afterburning fission fragment | 11 | 347 | 10 t |
| Nuclear salt water | 7 | 413 | 12.4 t |

- **The panel** is our biggest one (398 m2, 3.8 t) with a curve that goes on to 1,400 K. At 1,350 K it gets rid of 69 MW. Cold it is no
  better than the old one. It glows orange.
- **The magnets** no longer have a heat loop of their own. Their cooling is built in and its mass is in the engine, by NASA's study.
- **The numbers are exact.** With one panel fewer the first two engines run in normal time and go out in fast time warp, because
  SystemHeat splits a tick into 25 steps at most. Suite `heat` in `tools/offline_test.py` runs SystemHeat's own simulation at every warp
  speed. If an engine or the panel changes, that suite says which number in a description is wrong.

- **A panel takes 1.5 kW as long as it is unfolded,** also while the engine is off. That is 17 kW for eleven, so its text says to fold it in.
- **The generators of the two fission-fragment engines** (300 and 500 kW at full thrust) go through Kerbalism's books now
  (`Source/AXE/PartModules/ModuleAxeEngineGenerator.cs`). KSP's own `ModuleAlternator` fills the battery past them. Kerbalism calls that
  incoherent above 1,000x and ends time warp, and these engines have to burn for months. The afterburning one had two of them, 150 and
  500 kW, now it has RealismOverhaul's. Suite `power` has KSP's and ours on Kerbalism's own code.

**Seen in KSP** (same run). With 11 / 7 / 11 panels the three engines (fission fragment, salt water, afterburning) run from normal time to
1,000,000 times speed, at up to 1,350 / 1,600 / 1,200 K. With one panel fewer each of them goes out. A ship of 202 t (the first engine,
its 11 panels, 538 l of fission fragments, a Deep-Space Bus and a dish) gains 18.5 m/s a day on its own fuel and its own power, at every
speed up to 1,000,000 (live test `nuclear`). With the engine off its unfolded panels take 17.6 kW and would empty its battery in 36
minutes.

**The ship pushed itself back.** On its first flight only 39% of the push arrived at 1,000,000 times speed, while the fuel was used up as
always. KSP looks for what stands in the exhaust of an engine and pushes that away. Above 100,000 times it finds the ship itself there, in
about six of ten steps, and the two forces cancel. Upstream has that off for ion and Hall thrusters (`exhaustDamage = False`). Now it is
off as well for the nine others that burn for months: pulsed inductive, MPD, VASIMR and the two fission-fragment engines
(`design/Parts/AxeElectricEngines.cfg`). Measured afterwards: the full push in every step, up to 6,000,000 times.

**A launcher's guidance can't hold prograde in deep space.** That is our own rule. The first test ship only had Saturn's instrument ring
and drifted off its direction. A Deep-Space Bus on top solved it.

## Step 5, as built

`design/Parts/AxeMoonBase.cfg`. New parts, copies of parts we have, so nothing changes on a base that is already flying.

| Node | Part | What it does |
|---|---|---|
| `life_spaceFarming`, T15 (parent: permanent habitation) | farms for 2, 4 and 8 people: 14, 18.7 and 40 t | all food and oxygen for that crew, and all but 0.12 l of the water each of them needs a day. 36 kW for each person |
| `res_lunarIceFuel`, T16 (parents: large regolith extraction, ISRU; not the farm, the user wants the two apart) | ice plant, 7 t, 100 kW | 172 kg of fuel a day at 5% ice, 69 kg at 2%. It fills the water tanks on the side |

- **The farm closes the loop** with exactly what its crew leaves: breath through a scrubber, waste, waste water. Mass in is mass out. A
  smaller crew leaves less, so the farm makes less and takes less power.
- **It needs a scrubber that keeps the carbon dioxide.** A LiOH scrubber destroys it, and then nothing grows. The farms start with the
  advanced one.
- **It stands before the recyclers in Kerbalism's list,** because the first process takes what it wants. Next to a water recycler and
  an incinerator it still grows everything.
- **The ice is a resource of its own** and lies only at the two poles of the Moon. The planets stay as they are, the user's words.
- **An engineer digs faster.** With one aboard the plant makes its full amount at poorer places too.
- Today's greenhouses grow 2.7% of the food for the crew the new farm of the same size feeds. They stay as they are.

- **The fuel needs insulated tanks.** By RealFuels' formulas a tank of 31,000 l loses 1.0 to 1.3 kg of hydrogen a day with 50 layers of MLI,
  4 to 5% of what the plant makes, half of that with 100 layers, and some 790 kg a day with none. RealFuels takes the loss for the whole
  absence when the base loads again. The node and the plant say so.
- **The drill goes 4 m down and isn't solid** (`Source/AXE/PartModules/ModuleAxeSoftDrill.cs`). Its box would lift a base on which the plant
  hangs low, and KSP moves a landed base up until its lowest solid part is above the ground, each time it loads.

Offline: suite `moonbase`, 56 checks in Kerbalism's own books at 1,000 to 6,000,000 times speed. In KSP: `-axe-autotest-moon`, a base for two
of seven parts: core, farm, plant, two RAPID-L reactors and two tanks with 50 layers.

**Seen in KSP** (2026-12-27, 47 of 48). The base stands at -80.6, -150.0, upright, with 3.2% ice in the ground, and unfolding the drill
doesn't move it. 88 kg of fuel a day at 1,000 times speed, 87 at 10,000, 99 at 100,000 and 104 after coming back. The check that failed:
while the player was at the Space Center for 20 days it was 89 kg a day, a tenth less. The plant works just as well alone: Kerbalism's
own steps, calculated outside the game, give the same amount either way. The fuel is lost when the base loads again.

**Why, and why it matters more than it looks:** RealFuels works out the boil-off of the whole absence in ONE step, with the empty tank's heat
capacity (it removes the liquid's own on purpose, `ResourceHsps.cfg`). In that step all the heat of the absence first goes into the empty
tank, with nothing boiling, and in the warm tank the liquid then boils for the whole time. The extra loss grows with the third power of the
absence. It hits every ship with hydrogen, methane or oxygen that nobody flies for months, in RO without RP-AXE too.

**Corrected in RP-AXE** (`Source/AXE/AxeBoiloffWhileAway.cs`, the maintainer's decision, 2026-12-27). It hands RealFuels the absence in small
steps, an hour under good insulation and minutes for a bare tank, and RealFuels does the rest. In KSP a tank takes 1 to 6 ms for 90 days, and about 50 ms for
ten years, once, when the ship loads. On the launch pad the pump keeps the tanks full, so there the fix leaves everything to RealFuels (its first
version did not, and would have emptied every tank on the pad).

**RealFuels knows about it.** A comment in `SetAnalyticTemperature` (2021) says that boiling should slow the warming down, and
[pull request 359](https://github.com/KSP-RO/RealFuels/pull/359), a draft since April 2026, replaces all of this with a boil-off that Kerbalism
also runs while nobody is on board. An absence would then count twice, so the fix switches itself off as soon as `ModuleFuelTanks` has a
`BackgroundUpdate`. The maintainer reported the numbers below as [issue 388](https://github.com/KSP-RO/RealFuels/issues/388) and sent RealFuels the same
fix as [pull request 389](https://github.com/KSP-RO/RealFuels/pull/389). With both at work a ship loses the same as with one of them.

Offline: suite `boiloff`, 34 checks with RealFuels' own code. In KSP on 2026-12-28, with the final version (`Source/AXE.Live/BoilRealFuels.cs`): 1.7% of the
hydrogen and 0.3% of the oxygen after 90 days, the same with pull request 389 and with both; ten days on the launch pad with bare tanks cost nothing
while the pump is on; the Moon base keeps 103 kg of fuel a day. The table is from the first version: live test `boil`, the base's two tanks
(31,000 l of hydrogen, 15,100 l of oxygen, 50 layers) on a probe around the Sun, each time from the same save:

| 90 days, the last two a year | skin | hydrogen gone | the heat is enough for | oxygen gone | the heat is enough for |
|---|---|---|---|---|---|
| RealFuels alone, on board | 193 K | 1.1% (25 kg) | 24 kg | 0.2% (28 kg) | 27 kg |
| RealFuels alone, away once | 221 K | 20% (438 kg) | 38 kg | 14% (2458 kg) | 46 kg |
| RealFuels alone, away three times | 221 K | 1.0% (23 kg) | 38 kg | 0.6% (98 kg) | 46 kg |
| corrected, away once | 221 K | 1.7% (38 kg) | 38 kg | 0.3% (46 kg) | 46 kg |
| corrected, away for a year | 222 K | 7.2% (158 kg) | 158 kg | 1.1% (189 kg) | 189 kg |
| a year on board | 193 K | 4.6% (100 kg) | 97 kg | 0.7% (114 kg) | 110 kg |

RealFuels alone leaves the tanks at 4 K, far colder than what is in them, so the next absence costs nothing: that is why three short ones look
harmless. The skin is KSP's own: it takes the temperature at the return for the whole absence, here 221 K instead of the 193 K on board. A
base at a pole of the Moon can come back by night, or in the half year when the Sun doesn't rise there, and lose next to nothing.

The base's plant now makes 103 kg of fuel a day while the player is at the Space Center (live test `moonaway`), it was 89.

The farm grows all the food for its two people, and their oxygen stays where it
is.

**A base still needs nitrogen.** Air always leaks out of it. This one lost 222 units (0.28 kg) a day, so its 15,000 units last 68 days,
and a year takes about 100 kg. Kerbalism's rule, nothing of ours. The three farms and their node say so now.

## Step 6, as built

`Source/AXE/Avionics/AxeBurnHelper.cs`, `AxeBurnMath.cs`, `ModuleAxeBurnHelper.cs`; `design/Tree/AxeBurnHelper.cfg` puts the two switches on
every part that can command a ship.

| Switch | Node | What it does |
|---|---|---|
| Exact burns, on by default | Deep-Space Bus — Software-Defined, T14 | the engine stops when the marker is used up, and the small thrusters fly the rest, up to 2 m/s. After MechJeb's burns only the rest |
| Fly small burns by itself, off by default | Deep-Space Bus — Commercial, T16 | the ship flies every marker of up to 100 m/s with its small thrusters: on screen, in time warp, and far away |

- **It only uses the small thrusters.** Main engines would have to turn the ship and could use up an ignition.
- **It has to be able to:** propellant, electricity, avionics that can steer the ship, and a burn that isn't too long for the orbit. A
  radio link isn't needed.
- **If it can't, it says why** and ends time warp 15 minutes before, once for each marker. On screen that is a minute before the main
  engines have to start: 60 s plus half their burn time, 15 minutes at most. So it is also an alarm for bigger burns.
- **Now or never:** far away a burn is only flown at the marker's time. If the reason goes away before that, the ship flies it. If a burn
  was not flown, the next marker isn't either, because it was planned for another path.
- **It keeps its hands off** while the main engines or solid motors burn and while MechJeb flies a marker.
- **It never burns next to somebody:** not while a kerbal is outside, and not on a ship that is loaded but not on screen.
- **Two ships out of one:** KSP leaves all markers with the half that has the first part, whoever they were meant for. After undocking, and
  after a decoupler if the player goes with the other half, those markers wait until the player turns the switch off and on (`held` in the
  save). A spent stage that drops off changes nothing. Docking doesn't touch the switches of either ship.
- **What is flown stays flown.** KSP saves a marker at its full size even in the middle of its burn, and when another marker is placed it
  works all paths out from the full size again. A ship that flies its markers by itself would then fly the first part twice. So the save gets
  what is left, and near its time a marker keeps the path it leads to. An electric engine works for days on one burn, so there the main
  engines count, however far away the marker is.
- **A marker in the tick in which the ship changes to another body** is flown on the path before, and the helper brings the ship over itself:
  KSP doesn't look for the crossing for the next 50 ticks, which are days in fast warp.
- **Principia:** Principia rules out mods that change orbits in time warp, so there the helper works for the ship on screen. Time warp ends ten
  seconds before, the burn is flown in normal time, and Principia's own plan stays as it is. Never tried with Principia itself.

Offline: suite `burns`, 81 checks. In KSP: the live tests `menu`, `hand`, `mechjeb`, `switch`, `small`, `warp`, `warp6`, `toobig`, `principia` and `away`
(`-axe-live`), or the last ship of `-axe-autotest-career`, alone with `-axe-autotest-burns`.

**Seen in KSP** (2026-12-27, a copy of the user's career, the probe Veles 3 with 7.4 t; the live tests `menu` to `away`, all passed). A
burn of 40 m/s by hand, one by MechJeb and small ones by the ship itself in normal time, at 10,000 and at 1,000,000 times speed: never
more than 0.009 m/s off the plan. A burn stopped in the middle was finished from the Space Center with what was left, the next marker was
flown there, the one after that in the Tracking Station. A marker that is too big ends time warp 98 s before on screen and 15 minutes
before far away. Principia's way, without Principia: time warp ends 11 s before, and the burn is flown in normal time.

**What the first run showed.** After a burn by hand MechJeb's Smart A.S.S. lets go when the marker is gone, in the middle of a turn, and
the ship went on turning (4.4 degrees a second). The helper takes that away now, within a second.

**Not the helper:** Kerbalism ends time warp when any ship runs out of something. In this career "Mirmir Ferry" does at 1,000,000 times
speed.

The changelog of 0.9.14 is in `CHANGELOG.md` and, shorter, in `RP-AXE-Changelog.cfg`.
