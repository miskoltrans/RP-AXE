# Plan: 0.9.10

**You are here: plan written 2026-12-23. No step has started.**

Source: one player's feedback on 0.9.8, plus our decision to refresh from RP-1. 0.9.9 is tagged locally and stays
as it is; everything below comes after it.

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

## Step 1: RP-1 refresh (4.4.0.0 to 4.9.0.0)

What changed upstream: 32 contract files added, 7 removed, 147 with changed settings (106 of those touch the same
internal `define` key), 14 with changed text only. No changes to the RP-1 parts or engine files we copy.

- [ ] New branch. Check out v4.9.0.0 in the local RP-1 clone, run `tools/sync-seed.ps1`.
- [ ] The script's three text corrections still match; fix the ones RP-1 reworded.
- [ ] Merge RP-1's changes by hand into the science files we keep our own copies of: `Configure.cfg`,
      `HardDriveConfigs.cfg`, four CrewScience files.
- [ ] Two new contract checks in the plugin: `HoldAttitude` and `DeltaVExpended` (about 150 lines each in RP-1).
- [ ] Early Rocket Development: the two new required contracts (hold attitudes in space; 2,500 m/s burn in space).
      The 3,000 km and 5,000 km contracts become optional.
- [ ] Start contracts for the three new programs, in RP-1's own order: Earth Observation 2 after 1, 3 after 2,
      Early Spaceplanes after X-Plane Research or Advanced Crewed Orbit (RP-1 also wants Early Crewed Orbit).
- [ ] Regenerate program money (`tools/build_economy.py`) and compare before and after.
- [ ] Our patches that name removed contracts. Known: `AxeDockingNewVesselLatch.cfg` names `first_SpaceplaneDocking`.
- [ ] Every experiment, part and tech node the new contracts ask for exists in RP-AXE.
- [ ] Read, do not copy: RP-1's changes to `Avionics.cfg`, `CustomBarnKit.cfg` and the plugin code we ported.
      Useful fixes go to the Inbox.
- [ ] Update the version in `LICENSE.md`, `docs/CHANGES-VS-RP1.md` and `docs/RELEASE.md`.

**Done when:** all checks pass and you have one short list of what players will notice.

## Step 2: workflow for mixing RP-1's contracts with ours

- `seed/Contracts/`: RP-1's files, never edited.
- `design/Contracts/`: our changes to RP-1's contracts (money, science, tech names, text).
- `design/Contracts/Axe/` (new): contracts we wrote. One file each, names start with `AXE_`.

- [ ] A report that lists only new, changed and removed RP-1 contracts since the last refresh.
- [ ] One table with a verdict for each: keep, adjust, replace or skip. The next refresh starts from it.
- [ ] A check that fails when a contract uses something we don't have: a missing contract check, tech node or program.
- [ ] A contract card template (see step 5).

## Step 3: launch pads unlock with programs

| Program started | Pads |
|---|---|
| Suborbital Rocket Development or Suborbital Rocket Research | Sounding-Rocket Stands |
| Early Satellites | Fixed Launch Bases, Umbilical Service Towers, Radial Hold-Down Clamps |
| Early Satellites (Heavy) or Early Lunar Probes | Dedicated Launch Complexes |
| Early Crewed Orbit | Crew-Access Gantries |
| Crewed Lunar Exploration | Saturn Mobile Launcher, Swing-Arm Hold-Downs |
| Early Spaceplanes (from step 1) | Shuttle Launch Platform |
| Third Generation Commercial Applications | Modern Launch Complexes |

- Science prices stay (1 to 1,044) for players who want a pad early. Funds per launch stay too.
- When a program brings a pad, its parts are included, so there is no second bill for unlocking each part.
- Launch Hold-Down Clamps stay a normal 3-science node.

- [ ] Plugin: unlock the node and its parts when the program starts. Contract Configurator's own `UnlockTech` is not
      enough, because it leaves every part unbought.
- [ ] The same check when a save loads, so existing careers get pads for programs already started or finished.
- [ ] Text: the program's briefing names the pad, a message confirms it, the node says which program brings it.

## Step 4: early Deep-Space Bus

| | By hand | Early bus | Real bus |
|---|---|---|---|
| Science, with Moon comms | 45 | 88 | 146 |
| Avionics on a 500 kg craft | 100 to 118 kg | about 169 kg | 119 kg |
| Holds | current attitude | + prograde/retrograde | everything + MechJeb nodes |
| Sleep mode | no | yes | yes |

- Tier 4, 29 science, needs Analog Inertial Guidance and Transistor Amplification.
- A side branch: the real bus never requires it and never gets cheaper. Pilots who skip it keep their 29 science.

- [ ] Node, name and text. Avionics numbers (start at mass factor 80, tune later).
- [ ] Plugin: prograde/retrograde hold only for this version, MechJeb node execution stays off.
- [ ] Update `docs/AVIONICS_SPEC.md`: it says not to add this tier (2026-08-05). The extra mass answers that reason.
- [ ] Upgrade text says "Deep-Space Bus", not "Shielded", and says which holds you get.

## Step 5: Spin-Stabilized Upper Stage

| Card | |
|---|---|
| Teaches | aim, spin, separate, ignite |
| When | optional, after Karman Line |
| Mission | guided first stage, then an unguided upper stage that burns 1,000 m/s above 100 km while spinning |
| How the game checks it | no working guidance on the stage, spin rate, speed gained, altitude |
| Reward | 3 science, one tier 2 node |

- [ ] Plugin: a spin check. Pick the minimum spin rate; confirm it in flight.
- [ ] Contract text that walks through the four steps. Spin motors are already in the starting parts.
- [ ] Fix old text: "Near-Earth avionics" (we call it Guided), and First Launch pointing to a wiki we don't have.

## Step 6: KSP test session, when you're ready

- [ ] 0.9.9 needs its own boot before it can be released.
- [ ] 0.9.10: start KSP twice (new contracts only load fully on the second start), then the repo's boot checks.
- [ ] Fly: the attitude contract, the 2,500 m/s burn, the spin contract, an early-bus lunar probe.
- [ ] Load an existing career: pads arrive, nothing else is lost.
- [ ] Changelog, including: careers partway through Early Rocket Development must fly the two new contracts.

## Open decisions

| # | Question | Recommendation |
|---|---|---|
| A | Three new programs need money. Share today's total, or raise it? | Compare first (step 1), then decide |
| B | Name of the early bus | "Deep-Space Bus: Prototype" |
| C | Early bus weight after a test flight | Start at about 40% heavier than the real one |

## Inbox

Things found along the way. Not part of any step until we say so.

- Ask the player whether "stability control" meant prograde and maneuver hold.
- Some launch bases cost a lot on every launch: 30,000 funds for the largest base, 24,000 for the Saturn launcher,
  1 for a clamp. Decided to leave it (2026-12-23).
