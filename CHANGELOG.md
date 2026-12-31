# Changelog

The in-game copy (shown once per new version by KerbalChangelog) is
`GameData/RP-AXE/RP-AXE-Changelog.cfg`; keep the two in step.

## 0.9.16 — clean simulations, the laser network and faster time warp

- **Your career is back the moment you leave a simulation.** When you left one for the Space Center or the Tracking Station, or
  after a crash in one, the game went on with the simulated career: the rocket was paid for, and a ship on your launch pad was
  gone. It also stopped saving, so everything you did after that was lost at the next load. Your save file itself was fine, and
  "Revert to Editor" always worked.
- **You can't save or load in a simulation any more.** F5 used to overwrite your quicksave with the simulated ship. Loading a save from
  the pause menu brought your career back, but everything you flew after that was thrown away later.
- **The Deep-Space Laser Network works with new versions of RealAntennas.** Since version 2.13 (30 November) the laser could not
  be picked, and laser dishes in flight fell back to radio. Those dishes stay on radio, new ones work.
- **Time warp goes up to 6,000,000x again.** With Real Solar System 20.2 and BetterTimeWarp it ended at 100,000x, and on Sol it
  always did. Speeds you picked yourself in BetterTimeWarp stay as they are.

## 0.9.15 — reputation for bringing a crew home

- **Bringing a crew home pays reputation again:** 30 for every crew member you recover, on Normal. A new version of CustomBarnKit
  had set that to 0. It is on CKAN since 9 November, so everyone who installed or updated their mods after that got nothing.
  RP-AXE sets the value itself now.

## 0.9.14 — electric engines, a Moon base and ships that fly their small burns

- **Ships fly their small burns by themselves.** From tier 16 on (Deep-Space Bus, Commercial) every part that can command a ship has
  a switch for it. Turn it on, set a maneuver marker of up to 100 m/s and forget about it. The small thrusters fly it on time, also
  in time warp and while you fly another ship. If a ship can't do it, time warp ends in time for you to fly it, 15 minutes before for
  a ship far away, and you are told why.
- **Burns come out exact.** From tier 14 on (Deep-Space Bus, Software-Defined) the engine stops by itself when you burn along a
  maneuver marker, and the small thrusters correct what is left, up to 2 m/s. That works after MechJeb's burns too. Both switches
  also show up on ships that are flying already.
- **Space Farming, new at tier 15.** Three farms, for 2, 4 or 8 people, make all the food and oxygen of their crew and nearly all its
  water. They take 36 kW for each person, so bring a reactor. The old greenhouses stay as they are, and their texts no longer promise
  to feed a crew.
- **Fuel from Lunar Ice, new at tier 16.** One plant at a pole of the Moon makes up to 5 tonnes of liquid hydrogen and oxygen a month.
  Bring insulated tanks for them. Only the Moon has ice.
- **Liquid hydrogen lasts while you're away.** RealFuels counts the boil-off of a long absence far too high: in three months in which
  nobody looked, a test probe lost 20% of its hydrogen, and an insulated tank on a warmer ship was almost empty. RP-AXE corrects that
  now. The probe loses less than 2% in that time, as little as with you on board. The same goes for liquid oxygen and methane.
- **High-Temperature Radiators, new at tier 16.** The fission-fragment and salt water rockets make hundreds of megawatts of heat and
  went out after seconds. Eleven of the new radiators keep one of them running, or seven for the salt water rocket. The three engines
  weigh 10 to 35 t more, because the cooling of their magnets is built in now. A radiator takes 1.5 kW as long as it is unfolded, so
  fold it in when the engine is off.
- **Ion, Hall and plasma engines can burn in time warp.** RP-AXE recommends the mod Background Thrust for that now. Point the
  ship, start the engine, speed up time: a month of thrust takes half a minute at 100,000 times speed. A planned burn stops by
  itself. Only the ship you are flying burns. Ordinary engines can do it too. The README has a short guide.
- **They live with the power they get.** With too little power an electric engine used to drain the battery and go out, and you
  had to start it again by hand. Now it pushes with what the rest of the ship leaves over, waits through the night if the battery
  is too small, and goes on by itself. Its menu says how much power it has.
- **Fast time warp gives them nothing for free any more.** BetterTimeWarp hands out free electricity from 100,000 times speed on,
  and an ion engine far from the Sun ran at full power on it. Now a big ship out there needs a reactor.
- **Reactors made twice the power they should.** Each one had two power systems, and with both switched on a 10 kW reactor made
  20 kW. Now it has one. **A base or ship that runs on both has half the power after this update, so check it before you
  update.**
- **Reactors have their radiators built in.** They weigh 24 kg to 2.5 t more and need no panels. A running reactor no longer
  holds time warp down at 100 times speed.
- **The pulsed inductive thruster (NuPIT) works now.** With batteries it never started, whatever you did.
- **Dawn and Deep Space 1 need power for their engine.** The ion engine built into them ran on xenon alone. Now it takes 2.3 kW,
  like the same engine as a part. That holds for probes that are already flying.
- **Every electric engine and reactor node says what it is good for,** like the comms nodes: a small probe, two asteroids in one
  trip, a Moon base at night or a ship of a hundred tons, and how much power it wants or makes. Two old texts promised things
  that this game doesn't have: cheaper krypton, and a plasma rocket that trades thrust for fuel economy in flight.
- **A switch for Principia players.** In the difficulty settings, page RP-AXE, you can make electric engines push 100 times
  harder for the same power and the same propellant, so a burn takes days instead of years. It is off by default.
- **The first start after an update is shorter.** For RP-AXE's rules about engine versions, ModuleManager went through every engine
  233 times. Now it does that once.

## 0.9.13 — stations worth building, and a better late game

- **Three ways to build a station.** Mir, or the 4.5 m station with inflatables and greenhouses: either one opens all five
  science modules. Or the big one, from Skylab to 9 m modules with the biggest labs and spin rings.
- **Existing careers continue.** 16 nodes are gone, 13 for stations and three for solar arrays, and everything on them moved to
  a neighbour. If you own one, you keep what you bought and get the neighbour for free. **Science spent on a removed node is not
  refunded.**
- **The big solar arrays of tier 13 made up to 11 times the power they should.** A ship or station that runs on them has less power
  after this update, so check it before you update.
- **Mir and the TKS keep a crew alive.** Their rooms clean the air and hold pressure, Mir's core recycles water and has a
  treadmill, and the TKS launches with full supplies.
- **Bigger labs run more at once:** 2, 4, 6 or 10 experiments, where every lab used to run 2. Labs that are flying already keep
  what they have.
- **Two new experiments, worth 3,000 science each.** Semiconductor Crystals grow for half a year and only count once you bring
  them home. Quail Life Cycle takes three months, and the birds eat like one more crew member.
- **Every science module has its field:** Kvant-1 the stars, Spektr cosmic rays, Kristall materials, Priroda the Earth and
  Kvant-2 life. CALET and AMS-02 open with Spektr and need a particle detector now. NICER and ASTERIA open with the outside
  platforms, which only take experiments that belong outside.
- **Every crewed lab stores at least ten samples.** Most of them stored none.
- **More station parts can steer:** Mir's core, the 3.38 m and 9 m cores, Skylab's workshop and the TKS control block.
- **Two solar nodes at tier 13 instead of five.** Roll-out blankets give the most power for their weight, but stay out once
  unrolled. The large rigid array, the concentrator and the curved array come with the best solar cells. The rigid one folds
  back in, and the concentrator keeps 95% of its power for ten years.
- **New at tier 15: Deep-Space Laser Network.** The same dish sends ten times as much data as with Ka band, once your tracking
  station has its last upgrade. Near Earth, aim a big dish at the ground station itself.
- **Mini-Mag Orion** has its real name now and needs both Orion and the fission-fragment engine. If you own it, you keep it.
- **Every comms node says what it is good for:** which camera you can send home from where, how fast, and which level of the
  tracking station you need. Its upgrade has the details.
- **Smaller fixes:** the roll-out array OKEB-25R 'Starship' has the size and weight of its model. Solar cell and insulation
  upgrades no longer say that you have to buy them. The Deep Space Network cards say that you buy a level in the Space Center.

## 0.9.12 — more real choices in the tech tree, fewer dead ends

- **16 nodes that were rarely worth buying are gone** (10,836 science in all). Everything on them moved to a node you
  would want anyway. No engine and no upgrade is lost.
- **Existing careers continue.** You keep every engine you bought, and if it moved, its new node is yours for free. An
  engine version you bought stays yours too; one you researched but never bought needs its new node. **Science spent on
  a removed node is not refunded.**
- **Early lunar engines are a choice again.** The KTDU-5A moved from tier 4 to tier 5 (58 science), so it no longer beats
  the AJ10 at the same price. The AJ10 now leads on to the later spacecraft engines, as the Agena does.
- **First stages:** three roads lead to the F-1 (American kerosene, Titan or Soviet boosters), and the node texts say what
  each type of engine is good for. The F-1A moved to tier 11, behind the F-1B. The Gamma 2 and 8 come at tier 3.
- **Solids:** the Castor 120 joins the GEM boosters, the five-segment Shuttle booster comes one tier earlier, and the
  IUS motors lead to the Castor 30.
- **Jets and rocket planes:** one road for the X-15, with its best engine at the end. Turbojets lead to the AL-31.
  Turboprop upgrades come with hotter turbines. The F135 moved from tier 10 to tier 12, because it was too strong.
- **Electric engines:** the ion engines, the PIT and the X3 each open the power supply that holds their upgrades.
  Gallium-arsenide solar cells open the first ion engine.
- **Thruster fuels:** Cavea-B and ASCENT come with nodes you would buy anyway.

## 0.9.11 — RCS thrusters no longer get stuck at tech level 1

- **Researching an RCS tech level now also gives you every level below it.** RealFuels raises a thruster one level at a
  time, and levels 2 and 6 sit on optional nodes (Interchangeable-Part Manufacture and Cryogenic Reaction-Control Feed).
  If you skipped the first one, your thrusters stayed at level 1 even with levels 3, 4 and 5 researched. The tree has not
  changed: the optional nodes still give their level earlier. Careers that were stuck are fixed when they load; set the
  new level on your thrusters in the VAB.

## 0.9.10 — RP-1 4.9, free launch pads, an early bus, our first contract

- **Everything in RP-1 4.9.0.0**, up from 4.4.0.0:
  - **Early Rocket Development has two new required missions:** hold three attitudes in space, then make a
    2,500 m/s burn in space. The 3,000 and 5,000 km missions are now optional and pay only reputation.
    **If your career is partway through this program, you have to fly the two new missions to finish it.**
    One rule in the first of them (no more than 10 m/s above 100 km) no longer fails your next rocket when this one
    breaks it, as it does in RP-1.
  - **Three new programs, 28 missions:** Operational Earth Observation, Advanced Earth Observation and Early Space
    Planes. Spaceplanes are a second route to the Moon and to space stations. The new programs share the money that was
    already there: other programs pay about 2% less.
  - Asteroid Exploration also asks for landings on Ceres and Vesta, and pays about a third less.
  - Basic crew science works in every capsule, and Apollo-class capsules get two new experiments.
- **Launch pads come free with a program.** Start Early Satellites and its bases, towers and clamps are yours, every part
  included. A pad looks better but does no more than a clamp, so it should not cost early science. Careers
  that already started a program get its pads the next time they load. You can still buy a pad early, at the old price.
- **New: Deep-Space Bus — Prototype** (tier 4, 29 science), for players who want to steer an early lunar probe without
  waiting for the 58-science bus. It holds prograde and retrograde and can shut down for the coast, but it is about 40%
  heavier. Every other hold, and MechJeb's node execution, still needs the Basic bus. Skip it and you keep the science.
- **New contract: Spin-Stabilized Upper Stage** (optional, after Karman Line, 3 science). It teaches the cheapest way to
  aim an upper stage: point it, spin it, let go and light it, with no guidance aboard.
- **Clearer text:** contracts name our tech nodes, not RP-1's. "Near-Earth avionics" is now "Guided". The avionics part
  says which holds each bus gives, and that overloading it costs you control, not power. The two starting programs have
  the same name everywhere.
- **Fixed:** contracts from the FAI and Skopos showed a random Kerbal company as their agency.

## 0.9.9 — playtest balance: an engine's versions no longer come before the engine

- **You are never forced to unlock an engine's version before the engine itself.** A player noticed
  the RL10B-2 unlocking at tier 7, four tiers before the extendable-nozzle RL-10 it belongs to. A
  check of every engine found 18 versions like it:
  - **Ten now come with their engine, free:** RL10B-2, RL10A-4N, R-40A on NTO, XLR81-BA-5 (Agena),
    AJ10-118K, AJ10-153, LEROS-1c, Castor 1 sea-level, WP-7 and F135-PW-600.
  - **Three are real upgrades, so they now come later:** RL10A-4-1N (Higher-Thrust Closed Expander,
    tier 12), Atar 09K-50 (Sustained-Cruise Afterburning Turbojet, tier 7) and WS-10B
    (Fifth-Generation Fighter Turbofan, tier 12).
  - **Five stay on Dinitrogen-Tetroxide Oxidiser (NTO), and their engines no longer need that node:**
    RD-250, RD-250PM, RD-252, RD-855 and RD-856. The RD-215 family starts on nitric acid, so Storable
    Tandem Staging now needs Amine-Nitrate Hypergolics instead: 105 science from the start instead
    of 134. Researching NTO upgrades those engines.
- **Versions sit with the technology that makes them possible.**
  - **Merlin** improves one tier at a time: 1D (tier 13), 1D+ (tier 14, on chilled propellant), then
    Block 5 (tier 15, new node Rapid-Reuse Kerolox Booster Engine).
  - **LE-5A** has its own node, Expander-Bleed Restartable Upper (tier 12), which now leads to the
    LE-9. The LE-9 costs 4,875 science from the start instead of 3,212.
  - **RD-214, RD-214U and S5.2** burn nitric acid, so they moved from the NTO node to Inhibited
    Nitric-Acid Oxidiser. The RD-213 comes free with the RD-211.
  - **RL10A-5**, the sea-level RL-10, moved to Sea-Level Hydrolox Nozzle (tier 12).
  - Vinci 180, RL10C-2, RL10C-2-1, Vulcain 2 and RB162-4D come free with their engines.
- **New text on 11 nodes and two new titles:** High-Thrust Reusable Kerolox and Densified-Propellant
  Kerolox.
- **Old saves:** versions you already bought stay yours, and craft already flying are not affected.
  If you have not bought one of these yet, you now need its new node first: Merlin 1D+, Block 5,
  LE-5A, RL10A-4-1N, RL10A-5, RD-214, RD-214U, S5.2, Atar 09K-50, WS-10B. Prices follow the tier, so
  most of them cost more funds than before. The R&D screen layout shifts.

## 0.9.8 — playtest balance: solids by role

- **Solid motors are organised by what you build with them, not by propellant chemistry.** A
  playtester who wanted one style of solid (Delta-style strap-ons around a liquid core) had to
  cross three branches: Castor on one, Algol on another and the GEMs past the Titan and Shuttle
  boosters. Chemistry is now the shared trunk (tiers 1 to 3); from tier 4 each line is a role.
  - **Medium boosters:** Castor 1 and Algol I in Strap-On Thrust Augmentation (tier 4), Castor 2/4
    and Algol II in Composite-Binder Booster Solid (tier 7), then Algol III and Castor 4AXL, or
    the Graphite-Epoxy Strap-On Catalog, which opens from this line or from Filament-Wound. The
    GEMs drop from 2,823 to 1,304 science from the start.
  - **Vacuum motors:** the Scout upper stages (Vacuum Solid Stages, tier 4) lead into the kick
    motors, and the IUS (Solid Transfer Stage) needs only the kick line: 1,088 science instead of
    1,628. The Castor 30s joined Extended-Range Solid Kick Motors III.
  - **Large boosters:** Titan, then the Shuttle booster, which now opens both Filament-Wound and
    the five-segment booster directly (2,103 science instead of 2,823).
- **Seven solid tech-level icons removed.** They only ever affected the procedural solid motor,
  which RP-AXE hides.
- **Config variants come with their motors.** The GEM-46 fixed nozzle and the Castor 120 saddle
  thrust curve now unlock with the motor itself.
- **New flavor text for every solid node**, and four new titles: Vacuum Solid Stages,
  Composite-Binder Booster Solid, Extended-Range Solid Kick Motors and Solid Transfer Stage.
- **Old saves:** researched nodes stay researched. A career that owns a motor's old node but not
  its new one loses that motor in the VAB until it researches the new node: Algol I (Strap-On
  Thrust Augmentation), Algol II (Composite-Binder Booster Solid), Castor 4AXL (Third-Generation
  Booster Solid), Castor 30 and 30XL (Extended-Range Solid Kick Motors III). Craft already flying
  are not affected. The R&D screen layout shifts.

## 0.9.7 — playtest balance: engines ahead of their tier

- **Three engines that arrived far ahead of their tier now unlock later.** A playtester found the
  **Alcyone 1 (BE-3)** giving 270 s vacuum Isp at tier 2 for 4 science, better than every solid
  motor until tier 4. It now sits in **Staged Solid Boost** (tier 4) beside the Altair and Antares,
  44 science from the start. A new check over every engine then found two more: the **S-155**
  (248 s at sea level at tier 2, against 219 s for anything else there) is now in **Throttle-Valve
  Aircraft Rocket** (tier 3), and the **Princeton liquid-core nuclear engine** (1350 s beside
  NERVA's 900 s at tier 11) is now in **Advanced-Core NTR Concepts** (tier 13), with its 1414 s
  upgrade one tier later in Bimodal Nuclear Thermal + Power. A career that already researched an
  engine's old node but not its new one loses that engine in the VAB until it researches the new
  node; craft already flying are not affected.

## 0.9.6 — playtest balance: comm and navigation satellites

- **Comm and navigation satellites are cheaper to start.** The Comm/Navsat contracts need the two
  contract satellite buses, which sat at Radio-Relay Payloads (tier 4, 29 science, 44 from the start)
  and walled off half the contracts the first orbital ones unlock. Radio-Relay Payloads is now
  **tier 3, 11 science** (26 from the start). It still needs the Hermetic Thermal-Control Bus, the
  sealed, temperature-controlled bus those satellites were built on, and sits directly under it in
  the R&D screen, joined by a short downward arrow. The **1964 tape upgrade** (700 kB probe storage)
  moved to Stable-Platform Guidance (tier 4, same price), where it now follows the 125 kB step. A
  career that has Radio-Relay Payloads but not Stable-Platform Guidance drops to 125 kB of probe
  storage until it researches that node. A playtester spotted it.

## 0.9.5 — playtest balance: tanks and fairings

- **Every tank node is a real upgrade again.** The isogrid tank from Machined Isogrid Stiffening
  (tier 2, 16 kg per m³) was lighter than the stringer tanks from Stringer-Stiffened Tankage (tier 3,
  27) and Aluminium-Copper Alloy Tankage (tier 7, 20), so both of those nodes were dead weight, and
  you had to buy both to reach the next real tank at tier 9. Aluminium-Copper Alloy Tankage now also
  gives the **Al-Cu isogrid tank** (12.1, moved down from tier 9), and it now follows Machined Isogrid
  Stiffening, so **Stringer-Stiffened Tankage is optional**: buy it only if you want cheaper tanks.
  The lightest tank you can build now improves at every tank node. A playtester spotted it.
- **Payload fairings come from one node.** Four "FB" payload adapters at Modular Diameter Adapters
  (tier 2, 3 science) were the same part as the fairing base at Jettisonable Payload Fairings (tier 3,
  11 science), so fairings were sold twice. All six payload fairing bases now sit at Jettisonable
  Payload Fairings; all interstage fairing adapters sit at Modular Diameter Adapters. At tier 2 you can
  still shroud an engine between stages. A career that has Modular Diameter Adapters but not
  Jettisonable Payload Fairings loses the four FB payload adapters until it researches that node;
  ships already flying are not affected.

## 0.9.4 — playtest balance: hydrolox, data storage, solar

- **Hydrolox takes more research to reach.** Hydrogen-Oxygen Combustion (the RZ.20) moves from tier 2
  to tier 3 and now also needs Turbopump Feed, since the RZ.20 is a pump-fed engine. It costs 17
  science to reach instead of 4, about the same as the first kerosene engine (16). A playtester found
  a 410 s engine for 4 science was the cheapest way to orbit. Cryogenic Hydrogen Handling stays at 1
  science, so fuel cells, nuclear rockets and the hydrogen jet are unchanged.
- **Endless-Loop Tape Recording now raises probe data storage.** It was worthless next to its sibling
  Semiconductor Diodes, which held the 25 kB step. Now each storage step has its own node: Pulse-Interval
  Telemetry 6.3 kB (tier 1), Endless-Loop Tape Recording 25 kB (tier 2), Transistor Amplification
  125 kB (tier 3). Semiconductor Diodes no longer adds storage; a career that has it but not tape
  recording drops to 6.3 kB until it researches tape recording (3 science).
- **Anti-Reflective Cell Coatings lists one solar upgrade, not two.** The level-0 entry is the panel
  baseline and does nothing; it now sits on Diffused-Junction Photovoltaics, where panels unlock.
  Panel performance is unchanged.

## 0.9.3 — tree cleanup, Sol textures, dev bridge removed

- **No more localhost bridge in AXE.dll.** Up to 0.9.2 the plugin carried a dev-only query bridge (a
  listener on 127.0.0.1, off unless switched on by config, flag or environment variable). It is a
  developer tool, so it now lives outside the mod entirely, and the release script refuses an
  `AXE.dll` that contains it. Nothing changes for players.
- **Presets: texture size is your choice.** The Sol preset offers Sol's recommended sizes ticked per
  system (16K Earth and Mars, 8K Mercury, Venus, Jupiter and Saturn, 4K the rest; about 6 GB) and asks
  for any system you untick. The RSS presets offer their one texture pack ticked (4K on RSS-Low, 16K
  on RSS-High) and ask for another size if you untick it. The preset assets were re-uploaded to the
  0.9.3 release with this on 2026-10-24; the first 0.9.3 upload fixed the sizes.
- **README: the RSS command-line install names `KSPBurst`.** Headless CKAN skipped it (2026-10-24,
  on the published 0.9.3 files too), leaving FAR and RealAntennas unable to load.
- **Sol docs:** volumetric clouds (Blackrack's V5), the lunar impactor contract that may not complete
  on Sol 0.9.5, and the much tighter Mimas flyby.
- **The Mission Control "RP-1" folder is now called "Contracts".**
- **Parking and Experimental are gone from the tech tree.** Both were developer holding pens. Parts the
  tree does not place can no longer be researched at all, and the Travers SAR is removed: a first-tier
  scanner that outclassed the whole tier-9 radar node.
- **Upper-Atmosphere Sounding's description no longer suggests it unlocks the thermometer and
  barometer.** You start with both; the node unlocks no hardware and leads to the mass spectrometer and
  magnetometer.
- **README warns that this is a hard career** and a bad run of tree picks can leave you
  without a way to earn the science to recover.

## 0.9.2 — avionics strength restored

- **Avionics overload is back to 0.9.0 strength.** 0.9.1's Harmony fix halved the overload penalty,
  but every value had been tuned, and the career played, with the corruption running twice per tick.
  The second pass is now restored on purpose (`CorruptionPasses = 2`): misdirection up to 180°
  off-axis (the controls reverse from about 6% over), twice the noise, overgain squared. The PAW's
  off-axis figure shows the real bound. RCS translation is doubled the same way, without 0.9.0's leak
  from one thruster to the next.
- **Over-capacity avionics rows are red in the PAW.** Every row that means "this vessel lacks
  capacity" uses one alarm colour, and Capacity quotes the vessel mass next to the rating. The rows ask
  the same test that corrupts the controls: a seated crewed pod reads "crewed pod has control", a unit
  over its own rating while a larger unit steers says so, and launch clamps no longer count toward VAB
  mass.
- **Express presets renamed** so the planet pack is in the name: `RP-AXE-Express-High` / `-Low` are
  now `RP-AXE-Express-RSS-High` / `RP-AXE-Express-RSS-Low`, next to `RP-AXE-Express-Sol`. Same
  contents.

## 0.9.1 — Sol support, Harmony fixes

- **Fixed: AXE's Harmony patches on current CKAN installs.** RealFuels 15.16 changed the engine-config
  window, the engine-config purchase gate failed to patch, and Harmony skipped every AXE patch after
  it. Patches now apply one by one, and the gate supports both RealFuels versions.
- **Fixed: every AXE Harmony patch was applied twice.** The avionics overload corruption ran twice per
  physics tick, so 0.9.0's penalty was roughly double the design: misdirection up to twice the angle,
  twice the noise, overgain squared. RCS translation corruption also leaked past the thrusters. Over
  capacity, a craft now flies at the designed strength, which is noticeably gentler. Also fixed:
  engine-upgrade tooltip stats shown twice, and the bimodal-toggle message posted twice.
- **Sol support:** `GameData/RP-AXE/design/Sol/` (generated by `tools/gen_sol_compat.py`) keeps a Sol
  career on the RSS balance: per-body science, Earth sub-40 km removal, gas-giant heat, SCANsat
  altitudes, ground-station antennas, outer-planet resources. New `RP-AXE-Express-Sol.ckan` preset;
  the RSS texture choice in `RP-AXE.netkan` accepts Sol-Core. Guide: `docs/SOL.md`.

## 0.9.0 — public beta (first release)

- **Tech tree:** a from-scratch, discipline-based tree of ~530 breakthrough nodes compiled from
  `tree/nodes.yaml`, science-gated, with an in-game R&D render (discipline colours, hover lineage,
  OR-gates drawn dashed).
- **Ported from RP-1:** the science instrument suite and crewed science, 35 programs and their
  contracts (running on AXE's own ContractConfigurator types), the engine-config upgrade ladders,
  the DSN tracking-station levels, airlaunch, range safety, non-reentry-rated parts, dev parts.
- **AXE's own:** avionics with steerable-mass capacity and control corruption on overload instead
  of a lock; an in-editor flight simulator; a funds economy with no build times, tooling,
  maintenance, crew training or reliability grind; free launch-site switching; a capstone +
  program-completion payout model.
- **KerbalismLab:** 65 crewed-station experiments integrated and rebalanced.
- **Packaging:** CKAN metadata (`RP-AXE.netkan`), KSP-AVC version file, `tools/package_release.py`.
