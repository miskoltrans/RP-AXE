# Plan: late lines that lead somewhere

**You are here (2026-12-27): step 1 is built on the branch `late-lines` and passes every offline check. Its first part was seen
in KSP on 2026-12-26; the two solar nodes and the new texts came after that. It is not merged and not released. Next: one more
look in KSP when the user says so, then the release, each with the user's go. Then the design of step 2.**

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
| 1 | Three late lines: Mini-Mag Orion, late solar arrays, laser network. Plus what each comms level is good for | built, second look in KSP open |
| 2 | Space stations, built around their science | design first |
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

**Seen in KSP** (2026-12-26, RSS install, new career; `-axe-autotest-late` checks the first two by itself, 55 of 55, and
`-axe-rndfocus=tel_deepSpaceLaserNetwork,nuc_magneticFusionPulsePropulsion,elec_deployableBlanketArray` takes the pictures of the third):

- The four arrays are rated at the power their config says, in the editor and in flight. The rigid array folds back in, the
  blankets have no button for it.
- An antenna at tech level 11 offers the laser band. From ten times Earth's distance from the Sun a 3 m dish with 10 W sends
  1,562.5 kbit/s by laser and 156.3 kbit/s on Ka.
- The new node and the two lines into Mini-Mag Orion look right in R&D.

Not seen in KSP:

- The concentrator in full sun. On the test craft it stood in the shade of the rigid array and made nothing. The craft rebuilt
  from the part models says the same: shaded for every likely direction of the Sun, free once that array is folded. The test now
  asks it again with that array folded, and fails if an array never gets half its power. That version has not run yet.
- The two solar nodes, the comms texts and the station cards. The test checks them, but this version has not run yet.
- The texts in the side panel of R&D, and the whole step on the Sol install.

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
