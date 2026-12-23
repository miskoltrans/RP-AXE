# Plan: 0.9.10

**You are here: steps 1 to 5 are done and tested in KSP (2026-12-23), on branch `rp1-4.9-refresh`, not merged, not
released. Everything was tested again without KSP the same day (`python tools/offline_test.py`), after the last fix.
What is left: your OK for the release. A hand-flown launch (step 6) is still open.**

Source: one player's feedback on 0.9.8, plus our decision to refresh from RP-1. 0.9.9 is released
(2026-12-23); everything below comes after it.

## How we keep this under control

- One step at a time, in the order below. Each step ends with: checks run, committed locally, this file updated.
- A new idea or problem goes in the **Inbox** at the bottom. It does not join the current step unless it blocks it.
- Questions for you go in **Open decisions**, each with a recommendation. I bring them together at the end of a
  step, not one by one.
- Nothing is pushed or released from this plan without your OK.

## Decided

| # | Decision |
|---|---|
| 1 | Refresh from RP-1 4.4.0.0 to **4.9.0.0**, everything, on its own branch. RP-1's contracts are kept by default. |
| 2 | Launch pads come free when a matching program starts. They stay in the tree. **All current prices stay.** |
| 3 | A new optional, heavier Deep-Space Bus at 29 science. **No** hand-flying contract. |
| 4 | New optional contract: Spin-Stabilized Upper Stage, as drafted. |
| 5 | No KSP session now. One test session at the end. |
| 6 | The three new RP-1 programs **share** today's total money (2026-12-23). Table: `docs/ECONOMY.md` §16. |
| 7 | The Prototype bus stays 42% heavier: 169 kg against 119 kg to steer 0.5 t (2026-12-23). |
| 8 | The spin contract counts from 15 rpm: above the noise, but a gentle spin is enough (2026-12-23). |

## Step 1: RP-1 refresh (4.4.0.0 to 4.9.0.0)

What changed upstream: 32 contract files added, 7 removed, 147 with changed settings (106 of those touch the same
internal `define` key), 14 with changed text only. No changes to the RP-1 parts or engine files we copy.

- [x] New branch. Check out v4.9.0.0 in the local RP-1 clone, run `tools/sync-seed.ps1`.
- [x] The script's three text corrections still match; fix the ones RP-1 reworded.
- [x] Merge RP-1's changes by hand into the science files we keep our own copies of: `Configure.cfg`,
      `HardDriveConfigs.cfg`, four CrewScience files.
- [x] Two new contract checks in the plugin: `HoldAttitude` and `DeltaVExpended` (about 150 lines each in RP-1).
- [x] Early Rocket Development: the two new required contracts (hold attitudes in space; 2,500 m/s burn in space).
      The 3,000 km and 5,000 km contracts become optional.
- [x] Start contracts for the three new programs, in RP-1's own order: Earth Observation 2 after 1, 3 after 2,
      Early Spaceplanes after X-Plane Research or Advanced Crewed Orbit (RP-1 also wants Early Crewed Orbit).
- [x] Regenerate program money (`tools/build_economy.py`) and compare before and after.
- [x] Our patches that name removed contracts. Known: `AxeDockingNewVesselLatch.cfg` names `first_SpaceplaneDocking`.
- [x] Every experiment, part and tech node the new contracts ask for exists in RP-AXE.
- [x] Read, do not copy: RP-1's changes to `Avionics.cfg`, `CustomBarnKit.cfg` and the plugin code we ported.
      Useful fixes go to the Inbox.
- [x] Update the version in `LICENSE.md`, `docs/CHANGES-VS-RP1.md` and `docs/RELEASE.md`.

**Done.** What players will notice:

- **Early Rocket Development** has two new required missions: hold three attitudes in space, then a 2,500 m/s burn in
  space, which may be an unguided spinning stage. The 3,000 and 5,000 km missions are optional, reputation only.
- **Three new programs, 28 missions:** Operational Earth Observation, Advanced Earth Observation, Early Space Planes.
- **Spaceplanes are a second route** to the Moon and to space stations. RP-1 closes Advanced Crewed Orbit when you
  take it; we leave both open.
- **Asteroid Exploration** also asks for landings on Ceres and Vesta, and pays a third less (RP-1 halved it).
- **Crew science:** the basic experiments work in every capsule, plus two new ones for Apollo-class capsules.
- **Contract text** names the instrument to carry. Runway landings are judged over the last 5 seconds.

What the refresh would have broken, now fixed: our edits inside two copied files (moved to `design/`), Earth science
farmable again (RP-1 moved its patch later than ours), Early Space Planes never paying (a comment on RP-1's funding line).

## Step 2: workflow for mixing RP-1's contracts with ours

- `seed/Contracts/`: RP-1's files, never edited.
- `design/Contracts/`: our changes to RP-1's contracts (money, science, tech names, text).
- `design/Contracts/Axe/` (new): contracts we wrote. One file each, names start with `AXE_`.

- [x] A report that lists only new, changed and removed RP-1 contracts since the last refresh.
- [x] One table with a verdict for each: keep, adjust, replace or skip. The next refresh starts from it.
- [x] A check that fails when a contract uses something we don't have: a missing contract check, tech node or program.
- [x] A contract card template (see step 5).

**Done.** Guide: `docs/contracts/README.md`. Tool: `tools/contracts.py` (report, accept, check).

- 330 RP-1 contracts: 286 keep, 21 adjust, 23 skip (21 in programs RP-1 switched off itself, 2 defined twice), 0 replace.
- The 4.9 refresh through the report: 32 new, 50 changed settings, 24 text only, 7 removed.
- The check was tried on 19 copies, 17 of them broken on purpose. It judged every one correctly.
- It found a bug every release has had: we never copied RP-1's agencies, so contracts from the FAI and Skopos showed a
  random Kerbal company. Fixed. Looks only, rewards were never affected.

## Step 3: launch pads unlock with programs

| Program started | Pads |
|---|---|
| Early Rocket Development or Suborbital Research | Sounding-Rocket Stands |
| Early Satellites | Fixed Launch Bases, Umbilical Service Towers, Radial Hold-Down Clamps |
| Early Satellites (Heavy) or Early Lunar Probes | Dedicated Launch Complexes |
| Early Crewed Orbit | Crew-Access Gantries |
| Crewed Lunar Exploration | Saturn Mobile Launcher, Swing-Arm Hold-Downs |
| Early Space Planes (from step 1) | Shuttle Launch Platform |
| Third Generation Commercial Applications | Modern Launch Complexes |

- Science prices stay (1 to 1,044) for players who want a pad early. Funds per launch stay too.
- When a program brings a pad, its parts are included, so there is no second bill for unlocking each part.
- Launch Hold-Down Clamps stay a normal 3-science node.

- [x] Plugin: unlock the node and its parts when the program starts. Contract Configurator's own `UnlockTech` is not
      enough, because it leaves every part unbought.
- [x] The same check when a save loads, so existing careers get pads for programs already started or finished.
- [x] Text: the program's briefing names the pad, a message confirms it, the node says which program brings it.

**Done.** List: `design/Programs/AxeProgramPads.cfg`. `tools/contracts.py check` fails if the list, the tree, the briefing
or the node text disagree. Found on the way: both starting programs had a different name in their start contract than
everywhere else. Fixed.

## Step 4: early Deep-Space Bus

| | By hand | Early bus | Real bus |
|---|---|---|---|
| Science, with Moon comms | 45 | 88 | 146 |
| Avionics on a 500 kg craft | 100 to 118 kg | about 169 kg | 119 kg |
| Holds | current attitude | + prograde/retrograde | everything + MechJeb nodes |
| Sleep mode | no | yes | yes |

- Tier 4, 29 science, needs Analog Inertial Guidance and Transistor Amplification.
- A side branch: the real bus never requires it and never gets cheaper. Pilots who skip it keep their 29 science.

- [x] Node, name and text: **Deep-Space Bus — Prototype**. Avionics numbers (start at mass factor 80, tune later).
- [x] Plugin: prograde/retrograde hold only for this version, MechJeb node execution stays off.
- [x] Update `docs/AVIONICS_SPEC.md`: it says not to add this tier (2026-08-05). The extra mass answers that reason.
- [x] Upgrade text says "Deep-Space Bus", not "Shielded", and says which holds you get.

**Done.** Which holds a bus gives is fixed when you build it: a Prototype already flying stays one after you research the
Basic bus. The part's own text also claimed that overloading it costs power. It costs control. Fixed.

## Step 5: Spin-Stabilized Upper Stage

| Card | |
|---|---|
| Teaches | aim, spin, separate, ignite |
| When | optional, after Karman Line |
| Mission | guided first stage, then an unguided upper stage that burns 1,000 m/s above 100 km while spinning |
| How the game checks it | no working guidance on the stage, spin rate, speed gained, altitude |
| Reward | 3 science, one tier 2 node |

- [x] Plugin: a spin check, `SpinBurn`. Pass mark 15 rpm, clearly above an accidental roll (was 30,
      lowered 2026-12-23). The text asks for 60.
- [x] Contract text that walks through the four steps. Spin motors are already in the starting parts.
- [x] Fix old text: "Near-Earth avionics" (we call it Guided), First Launch pointing to a wiki we don't have, and 11
      requirement lines in 10 contracts that name RP-1 tech nodes ("Lunar Rated Heatshields", "Early Docking Procedures",
      "Second Generation Capsules", "Prototype Spaceplanes").

**Done.** Card: `docs/contracts/AXE_SpinStabilizedUpperStage.md`. The 3,000 km contract now says to spin the unguided stage
and points to this one.

## Step 6: KSP test session, when you're ready

- [x] 0.9.9 needs its own boot before it can be released. Done 2026-12-23: started, walked through R&D and Mission Control, release checks OK.
- [x] 0.9.10: start KSP twice, then the repo's boot checks. Second start: 59 of 59 checks passed, all repo checks OK.
- [x] In orbit, by the automatic test: the attitude contract, the 2,500 m/s burn, the spin contract (with real spin
  motors, 147 rpm), and which holds each bus gives.
- [ ] **By hand: one real launch.** The test puts its craft straight into orbit, so nobody has flown the ascent, the
  separation of a spinning stage, or a lunar probe on the Prototype bus.
- [x] Load an existing career (a copy of the October one): 5 pads arrived with every part, nothing was lost.
- [x] Changelog draft in `CHANGELOG.md`. The in-game copy and the version number wait for the release.

Found by the test and fixed: a pad you got before its neighbour was researched looked locked in R&D.

Found while preparing the release (2026-12-23): RP-1's *Demonstrate Attitude Control In Space* allows 10 m/s above 100 km.
Breaking that failed every later rocket too, until the player cancelled the contract, because the burn total belonged to
the contract. It now belongs to the launch, and the mission text says when to cut the engines.

**Tested without KSP** (2026-12-23): `python tools/offline_test.py` runs the real AXE.dll, Contract Configurator,
ModuleManager and KSP code in a small stand-in world, in about 20 seconds. All green: both new required missions, the
spin contract at 15 rpm, the horizontal landing check, pads for all ten programs, the bus, the changed texts, and all 405
contracts (each completes when every step is done, also across a save and load, and stays open when any one step is
missing). Put back, the old code fails in exactly the cases above. It cannot see physics, orbits or how hard a mission
is. The matching two-rocket flight in the KSP gameplay test is written but has not been run.

How to run both tests again: `Source/AXE/AutoTest/README.md`.

## Open decisions

| # | Question | Recommendation |
|---|---|---|
| B | Name of the early bus | Built as "Deep-Space Bus — Prototype". Keep it |

## Inbox

Things found along the way. Not part of any step until we say so.

- Ask the player whether "stability control" meant prograde and maneuver hold.
- Some launch bases cost a lot on every launch: 30,000 funds for the largest base, 24,000 for the Saturn launcher,
  1 for a clamp. Decided to leave it (2026-12-23).
- RP-1's new 2,500 m/s burn mission can be flown spinning, so it overlaps our spin contract. Ours still teaches it
  first, at 1,000 m/s, so it should come before that one in the list (step 5).
- RP-1 made newspaper front pages for 20 more milestones (first docking, Mars landing, ...). The reader is in RP-1's
  own plugin; porting it would be a feature of its own.
- RP-1 fixed two avionics annoyances worth checking in ours: battery charge resets when you change the core's type or
  tonnage, and the control lock drops when you switch vessels in flight.
- RP-1 now supports more part mods: Boring Crew Services, Dondi's Space Shuttle, RN's N1 rocket, more Kerbal Foundries
  wheels. Only useful if we want those mods in the tree.
- RP-1's `SustainedCruise` contract check exists but no contract uses it. Not ported.
- Our own "Begin" and "Conclude" program contracts name no agency either, so those still show a random Kerbal company.
  Could be the FAI, or an agency of our own.
