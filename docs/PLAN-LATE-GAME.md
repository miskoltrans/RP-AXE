# Plan: late lines that lead somewhere

**You are here (2026-12-26): step 1 is built on the branch `late-lines` and passes every offline check and its test in KSP.
It is not merged and not released. Next: the user's go for that, then the design of step 2.**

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
| 1 | Three late lines: Mini-Mag Orion, four solar arrays, laser network | built and tested in KSP |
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
| Large Rigid Photovoltaic Array, T13 | folds back in | same file |
| Concentrating Photovoltaic Array, T13 | keeps 95% of its power for ten years | same file |
| Curved Expanding Solar Array, T13 | new text only: needs no pointing | `tree/nodes.yaml` |
| Deep-Space Laser Network, T15, 2,304 science, **new** | a laser band with ten times the data of Ka for the same dish and power | `design/Tree/AxeLaserComms.cfg` |
| Late solar panels | make the power their config says, not 3 to 21 times as much | `design/Parts/AxeUpstreamPartFixes.cfg` stanza 10, `BUG-CLASSES.md` |

Checked offline: the tree build and all its gates, the offline tests, and a full merge of the touched configs with the real
ModuleManager on both installs (RSS and Sol). The laser link and the panels also ran through the real code of
RealAntennas and B9PartSwitch.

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
- The texts in the side panel of R&D, and the whole step on the Sol install.

## Draft for the changelog

- **Late solar panels no longer make too much power.** The big Near Future arrays of tier 13 made 3 to 21 times what they
  should. **A ship or station that runs on them has less power after this update, so check it before you update.**
- **Four late solar arrays, four jobs.** Roll-out blankets give the most power for their weight, but stay out once
  unrolled. The large rigid array now folds back in. The concentrator keeps 95% of its power for ten years. The curved
  array needs no pointing.
- **New at tier 15: Deep-Space Laser Network.** The same dish sends ten times as much data as with Ka band, once your
  tracking station has its last upgrade. Near Earth, aim a big dish at the ground station itself.
- **Mini-Mag Orion** has its real name now and needs both Orion and the fission-fragment engine. If you own it, you keep it.
