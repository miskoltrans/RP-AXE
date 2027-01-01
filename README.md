# RP-AXE — Ahistorical Xploration & Engineering

> A career for RO that keeps the real solar system, the real rockets and the real physics,
> and takes an *axe* to everything in RP-1 that is not engineering or exploration.

<p align="center">
  <a href="https://miskoltrans.github.io/RP-AXE/">
    <img src="docs/screenshots/entire-tree.png" width="400" alt="The whole RP-AXE tech tree, zoomed out: ~500 nodes in 21 discipline lanes">
  </a>
  <br><sub>The whole tree. Click through for the standalone viewer.</sub>
</p>

**Status: 0.9 public beta.** Every system below is built and has been played through, but by one
person, once. Bug reports and balance notes are the point of this release.

RP-AXE is a Kerbal Space Program 1.12 mod built on the same realism stack as
[RP-1](https://github.com/KSP-RO/RP-1) (Realism Overhaul, Real Solar System, Real Fuels, Kerbalism,
…) but it **replaces RP-1's career plugin** with a thin, purpose-built layer of its own and a tech
tree built from scratch. It **conflicts with RP-1** — install one or the other, never both.

It runs on KSP 1.12.5 and on [KSP Retooled](https://github.com/KSP1Retooled/retooled) 1.13.0, with
Real Solar System or Sol.

## Why this exists

I wanted more challenge out of KSP, and specifically I wanted to learn what makes real spaceflight
hard. RP-1 teaches that, but it was overwhelming for me. What I actually wanted was the KSP 
experience — pick a target, build something, go find out — at real-world scale.
[LRTR](https://github.com/pehvbot/LRTR) goes the other way and but it feels too stockish.

So I sat down and designed the game I wanted to play. The idea is LRTR's, aimed differently: take
RP-1, come in with the axe, cut off everything that is not the point, and replace the tech tree. The
career layer that survives is small and does three things: gate parts with science, charge money for
launches, and hand you missions worth flying.

## The vision

- **Ahistorical.** I wanted to allow for balancing to what would be fun gameplay, not what would be
  historical. So just imagine that in late 40s whole kerbalkind decided to be united with appreciation
  for space exploration and colonization.
- **Exploration.** The core of the fun in KSP is exploring the solar system. Science comes from going
  places, and the tree is paid for by going places.
- **Engineering.** The focus is on engineering challenges, not management challenges. No build times,
  no facility maintenance, no tooling, no crew training, no reliability grind.

The biggest change is the tech tree. I designed it from scratch, by engineering discipline rather
than by era, and it got complicated enough that I had to design a new way of rendering it: in the R&D
screen, and as a standalone browser viewer (`tree/render/prototype/axe-tree-standalone.html`).

**Who this is for.** If you like deep tech trees, want to play RO/RSS or any career in the real Sol
system, and do not need RP-1's career management to make it interesting, this mod is for you. Fair
warning: it has had one full playthrough, mine, and getting through the tree once took about five
months. I think it is in a good enough state to be played, especially if you already have some RP-1
experience. Every RO tutorial applies here unchanged, with one exception: avionics, which is AXE's own
design ([below](#coming-from-rp-1-what-changed-in-avionics)).

![The R&D screen in-game: discipline lanes down the left, a node's flavour text and its parts on the right](docs/screenshots/ingame-tree.png)

## What you get

- **A tech tree built from scratch.** ~500 nodes by engineering discipline: metallurgy, propellant
  chemistry, cryogenics, microelectronics, guidance, telecommunications, nuclear, life support and so
  on. Every node is a real breakthrough with its own flavour text, not "Advanced Engines III". Parts
  sit on the breakthrough that made them hard, so a lander comes together from nodes across the tree.
  Browse it in the [standalone viewer](https://miskoltrans.github.io/RP-AXE/).
- **Science is the gate.** Science on Earth below 40 km is removed. The solar system holds far more
  science than the tree costs, so you progress by going wider, not by farming. KerbalismLab station
  science is in and balanced.
- **No management.** Stockalike career with RP1 missions.
- **Launch pads come free with a program.** Start a program in Mission Control and its pads unlock with every part
  included; the briefing says which ones. You can also research a pad earlier.
- **Engineering challenges.** RO curated parts, in real solar system.

The full inventory of what differs from RP-1 (removed, replaced, ported, changed) is
[`docs/CHANGES-VS-RP1.md`](docs/CHANGES-VS-RP1.md).

## Coming from RP-1: what changed in avionics

Everything RP-1's avionics do mechanically is still here — the same formulas, the same 13 tech tiers,
the same Near-Earth / Deep-Space / Science-Core models — but the interface is AXE's own, and a few
consequences differ. I wanted something simpler to reason about than a typed controllable-mass
rating. Frankly, I could have done better, but it is usable. What you will notice:

![A procedural probe bus in the editor. The Avionics section of its PAW shows the Split slider, the steerable Capacity, Vessel vs rating, and the guidance and bus toggles](docs/screenshots/paw.png)

- **You size the box, not the rating.** There is no `controllableMass` to type. The procedural
  avionics core has a *Split* slider dividing its volume between hardware, battery and empty space;
  hardware volume gives mass, and the inverse of RP-1's Near-Earth formula gives the **Steerable
  Mass** it can control. The PAW shows *Vessel vs rating*, and the editor gives a pre-flight verdict
  (`1.00x` is the limit; anything above reads `degraded`).
- **Two toggles instead of a three-way dropdown.** *Guided / Unguided* is RP-1's Near-Earth /
  Science-Core. *Standard / Deep-Space Bus* is RP-1's Deep-Space premium: heavier, dearer, on its own
  tech ladder, and it hibernates from its first tier where a Standard bus cannot until late. Range is
  not an avionics concern at all; comms handle it.
- **The Deep-Space Bus is your attitude reference.** Without it a probe gets stock SAS level 0 (gyro
  hold only) and MechJeb's SmartASS and node executor are off; ascent guidance, docking and landing
  are never gated. An astronaut aboard gives full SAS whatever their trait or level. There is no
  distance check: it is purely which bus you built.
- **Over capacity never locks you out.** RP-1 hard-locks attitude and throttle when the vessel
  outgrows its avionics. AXE corrupts your control inputs instead, scaled by how far over you are:
  hands off and the craft sits still, touch the stick and it fights you. Throttle and staging always
  work. Crewed pods and bare probe cores bypass this, as in RP-1.
- **Power follows the vessel.** EC draw is computed from the live dry mass, drops on staging and to
  the hibernate rate on rails, and feeds stock `ModuleCommand` (or Kerbalism), so an empty battery
  loses control exactly as before. Heaters appear as their own Kerbalism line. Mass and cost freeze at
  launch.

## Requirements

- KSP **1.12.x** (tested on 1.12.5) or **[KSP Retooled](https://github.com/KSP1Retooled/retooled)
  1.13.0** (tested with RP-AXE 0.9.16, on RSS and on Sol). Stay off Retooled's 1.13.1 alphas for now:
  Realism Overhaul breaks on them. **Breaking Ground** is strongly recommended: the Robotics
  discipline places its 28 robotics parts. Making History is optional.
- The RO/RSS realism stack plus the part mods the tree is built on — CKAN installs all of it as
  hard dependencies (below): the RP-1 Express part set minus RP-1, plus a curated expansion
  (Nertea's Near Future and Far Future suites, CryoEngines, KerbalAtomics, SSPXr, Tantares, Coatl,
  the RN probe packs, Universal Storage 2, Rocket Motor Menagerie, SCANsat, …). Every one of them
  has parts placed in the tree, which is why none is optional.
- **A planet pack: RSS or Sol.** RP-AXE is built and balanced on Real Solar System. It also runs on
  [Sol](https://github.com/RSS-Reborn/Sol-Configs/wiki) (RSS-Reborn), through a compatibility layer
  that keeps a Sol career on the RSS numbers. [Install](#install) has a section for each.
- Graphics are **your choice**, texture size included. RSS has one texture pack for every planet
  (2K to 16K); I play on the **RSS-High** preset, RP-1 Express High's set (Parallax, Scatterer,
  RSSVE-HR, 16K textures — about 8 GB more than RSS-Low). Budget **40+ GB** of disk for the full
  RSS-High install. The Sol preset lets you pick a size per system, with Sol's recommended sizes
  pre-ticked (16K Earth and Mars, 8K Mercury, Venus, Jupiter and Saturn, 4K the rest; about 6 GB).

## Install

Pick RSS or Sol and use a **fresh KSP 1.12.5 folder**. The two cannot be installed side by side, and
a career started on one cannot be moved to the other (the bodies are numbered differently, so every
orbit in the save would point at the wrong body). Want to play on KSP Retooled? Patch the fresh folder
with Retooled first, then install the mods as below. The steps are the same.

**CKAN (recommended).** RP-AXE is in CKAN's own mod list. Search for `RP-AXE`, tick **one** of the two
Express entries, and apply:

- **RP-AXE Express (RSS, Low graphics)**: planet textures and nothing else.
- **RP-AXE Express (RSS, High graphics)**: what I play on, about 8 GB more.

That one tick installs RP-AXE, everything it needs, the recommended tools (MechJeb, TestFlight, alarm
clock, transfer planners, burns in time warp, editor helpers) and the graphics. Playing on Sol starts
from a file instead, [below](#sol).

CKAN then shows a list of recommendations. Keep the **planet textures** (or untick them and CKAN asks
which size you want) and untick the rest: those come from the dependencies themselves
(ModularLaunchPads recommends Bluedog Design Bureau, RSS recommends Parallax, and so on) and the tree
places nothing from them. Do not press Cancel, which aborts the whole install. CKAN refuses the install
if `RP-1` is present (the `conflicts` rule). Expect a long download the first time.

New versions arrive as normal CKAN updates. **Already installed RP-AXE from the `.ckan` files?** Nothing
to redo: refresh CKAN, and updates come the same way.

> Installing into a KSP folder that already holds mods installed by hand? CKAN refuses to overwrite
> any file it did not install itself, and part mods ship example craft into `Ships/`. If it stops with
> "tried to overwrite a file", delete that file and retry.

### RSS

Presets: RSS-Low is planet textures and nothing else (RP-1's own Low); RSS-High is my RP-1-Express-High
set (Parallax, Scatterer, RSSVE-HR, about 8 GB more).

**Texture size is your choice.** RSS has one texture pack covering every planet. The preset offers it
ticked, 4K on RSS-Low and 16K on RSS-High; keep it, or untick it and CKAN asks which pack you want:

| `RSSTextures2048` | `RSSTextures4096` | `RSSTextures8192` | `RSSTextures16K` |
|---|---|---|---|
| 0.1 GB | 0.4 GB (RSS-Low) | 1.0 GB | 1.9 GB (RSS-High) |

To change the size later, tick the other pack in CKAN's mod list and untick the installed one, then
apply both together.

Command line. The second line also names what a headless install skips without saying so: the texture
pack (it cannot ask which, and without one RSS has no planet textures) and `KSPBurst` (without it FAR
and RealAntennas cannot load). Change the names to pick RSS-High or another texture size
(`RSSTextures16K` is RSS-High's):

```
ckan update --gamedir <your KSP folder>
ckan install RP-AXE-Express-RSS-Low RSSTextures4096 KSPBurst --no-recommends --gamedir <your KSP folder> --headless
```

Ticking plain **RP-AXE** instead of an Express entry also works in the CKAN window: it asks for the
texture pack and offers the recommendations one by one.

**From files.** The [release page](https://github.com/miskoltrans/RP-AXE/releases) carries the same
presets as `.ckan` files, for a version CKAN does not list yet. Install the preset first, then
`RP-AXE-<version>.ckan`, with *CKAN → File → Install from .ckan file*.

**Manual.** Install the dependency set first — the metapackage `RP-AXE-deps.ckan` (*CKAN → File →
Install from .ckan file*) is my complete environment, RSS-High graphics included — then unzip the release
so that `GameData/RP-AXE/` sits in your KSP folder. Make sure **`GameData/RP-1/` does not exist**.

### Sol

Needs **RP-AXE 0.9.1 or later** (the first release with the Sol layer); tested on Sol 0.9.5, on KSP
1.12.5 and on KSP Retooled 1.13.0. A career starts and plays on the RSS numbers, but no one has
flown a Sol career end to end yet, so reports are especially welcome. RP-1's own wiki says Sol "may
cause issues" and the KSP-RO Discord does not support it: report Sol problems
[here](https://github.com/miskoltrans/RP-AXE/issues), not to KSP-RO.

1. **Add Sol's CKAN repository.** Sol is not on CKAN's default repository: *Settings → CKAN
   settings → Metadata repositories → New*, choose **Sol**, then *Refresh*.
2. **Install one file:** download `RP-AXE-Express-Sol.ckan` from the
   [release page](https://github.com/miskoltrans/RP-AXE/releases) and open it with *CKAN → File →
   Install from .ckan file*. It brings RP-AXE, the RSS-Low tool set and Sol; RP-AXE then updates
   through CKAN like any mod. **Texture size is your choice per system:** CKAN's first screen lists
   twelve Sol texture packs ticked at Sol's recommended sizes (16K Earth and Mars, 8K Mercury, Venus,
   Jupiter and Saturn, 4K the rest; about 6 GB). Keep them, or untick one and CKAN asks which size you
   want for that system ([sizes and downloads](docs/SOL.md#2-install-one-file)). Untick
   the other recommendations. If CKAN asks which mod should provide
   `ParallaxContinued-Planet-Textures`, pick **Parallax Continued Planet Textures**, the first one.
   The two `RP-AXE-Express-RSS-*` presets are for RSS only: they carry RSS textures and conflict with
   Sol-Core.
3. **Check** that `GameData/000_KSPBurst/` and `GameData/Parallax_StockPlanetTextures/` exist. CKAN
   skipped both in testing, silently. Without KSPBurst, FAR and RealAntennas cannot load. Fix:
   `ckan install KSPBurst ParallaxContinued-Planet-Textures`.

Command line. The next-to-last line is the step-3 fix, which headless CKAN needed in
testing. The last line is the texture packs at the recommended sizes; headless CKAN cannot ask, so
without it Sol has no planet textures. Change a size in it to choose another:

```
ckan repo add --gamedir <your KSP folder> Sol https://github.com/RSS-Reborn/CKAN-meta/archive/main.tar.gz
ckan update --gamedir <your KSP folder>
ckan install -c RP-AXE-Express-Sol.ckan --no-recommends --gamedir <your KSP folder> --headless
ckan install KSPBurst ParallaxContinued-Planet-Textures --no-recommends --gamedir <your KSP folder> --headless
ckan install Sol-Launchsites-256x Sol-Sun-4k Sol-Mercury-8k Sol-Venus-8k Sol-EarthSystem-16k Sol-MarsSystem-16k Sol-JupiterSystem-8k Sol-SaturnSystem-8k Sol-UranusSystem-4k Sol-NeptuneSystem-4k Sol-AsteroidBelt-4k Sol-KuiperBelt-4k --no-recommends --gamedir <your KSP folder> --headless
```

**Magenta triangles on the ground** around the space center mean Parallax texture packs are missing.
Install `ParallaxContinued-Terrain-Textures`, `ParallaxContinued-Scatter-Textures` and
`ParallaxContinued-Planet-Textures`.

**Volumetric clouds.** Sol's cloud configs are made for Blackrack's volumetric clouds **V5** (a
Patreon download); CKAN's EVE gives flat clouds. Adding V5 is a manual folder copy after the steps
above: [docs/SOL.md, step 6](docs/SOL.md#6-optional-blackracks-volumetric-clouds-v5).

Before the first career, read [docs/SOL.md](docs/SOL.md): it covers the Sol settings to keep (Real
scale, ICRF frame), switching TransferWindowPlanner and Kerbal Alarm Clock to Earth dates, what the compatibility layer
restores, and what still differs from RSS: Earth biomes, 18 extra bodies, launch-window dates, a
much tighter Mimas flyby, and the **lunar impactor contract, which may not complete on Sol 0.9.5**
(a known Sol bug; Sol's next release fixes it). Sol's own guide is its
[wiki Installation page](https://github.com/RSS-Reborn/Sol-Configs/wiki/Installation); its RP-1 path
installs RP-1, which conflicts with RP-AXE, so use the steps here. The preset already installs its
recommended texture sizes.

### After installing

Start a **new Career** game. The difficulty presets are AXE's own; Normal is the balanced one.

**This is a hard career, and you can dead-end yourself in the tree.** Science pays for every node,
research is never refunded, and the cheap science near home runs out fast. A string of picks that
doesn't get you to orbit, or doesn't give your next mission the hardware it needs, can leave you
with no way to earn the science to dig back out. Before you spend, look a few nodes ahead in the
[standalone viewer](https://miskoltrans.github.io/RP-AXE/) and check that the path reaches what you
want to fly next. Keep a save from before big research decisions.

### Flying an electric engine

The ion engine of the Dawn probe pushes as hard as two sheets of paper weigh, so its burns last weeks
or months. With [Background Thrust](https://github.com/Phantomical/BackgroundThrust) it burns in time
warp: at 100,000 times speed a month passes in half a minute. CKAN recommends the mod together with
RP-AXE, and the presets bring it.

- **Point, start, speed up.** Hold prograde or any other direction with SAS or MechJeb's Smart
  A.S.S., start the engine, then raise the time warp. The ship keeps following that direction.
- **A planned burn stops by itself.** Hold the maneuver marker and start half the burn time before
  it. Time slows down near the end, and the engine stops when the marker is used up. MechJeb's
  "execute next node" [doesn't work in time warp yet](https://github.com/Phantomical/BackgroundThrust/issues/9).
- **Only the ship you are flying burns.**
- **Ordinary engines burn in time warp too,** which shortens the long burn of a weak upper stage. If
  you don't want that, close the throttle before you speed up time. MechJeb's "execute next node"
  flies such burns in normal time, as always.
- **It lives with the power it gets.** With half the power it pushes half as hard, and its menu says
  "power for 50%". At night it runs on the battery, but leaves the rest of the ship enough to reach the
  morning. Then it waits, and goes on by itself when the Sun is back. That holds at every warp speed,
  so far from the Sun a big ship needs a reactor.
- **Burn times are for full power.** MechJeb and the game don't know how much power there will be. With
  half of it a burn takes twice as long, so start earlier.
- **With Principia** no engine can run in fast time warp. The difficulty settings have a page
  *RP-AXE* with a switch for that: electric engines push 100 times harder, for the same power and
  the same propellant. It is off by default.

### Letting a ship fly its small burns

A probe to Neptune needs a handful of small burns, each a year or two apart. Late avionics take them off
your hands. The two switches are in the right-click menu of every part that can command a ship, and what
you set on one counts for the whole ship.

- **Exact burns** (tier 14, on by default). Burn along a maneuver marker, and the engine stops by itself
  at the right moment. The small thrusters (RCS) correct what is left, up to 2 m/s. After MechJeb's burns
  they do that too.
- **Fly small burns by itself** (tier 16, off by default). Set a marker of up to 100 m/s, by hand or with
  MechJeb, and go on with something else. The small thrusters fly it on time: on screen, in time warp and
  while you fly another ship. The menu says whether the ship can do it.
- **It needs** small thrusters with enough propellant, electricity, and avionics that can steer the ship.
  A radio link isn't needed. Close to a planet a burn must be short, 4 minutes in low Earth orbit.
- **If it can't,** time warp ends 15 minutes before the burn, and you are told why. That leaves time to go
  there and turn the ship. On the ship you are flying it ends a minute before the engine has to start. So it
  also wakes you up for the big burns, which stay yours.
- **It is careful around others.** It doesn't burn while somebody is outside, and a ship next to yours waits
  until you are aboard. If you plan a burn and then a lander undocks, the marker may have been meant for the
  other one. So the ship that keeps it waits until you turn the switch off and on.
- **With Principia** it works for the ship on screen. Time warp ends ten seconds before the burn, and the
  thrusters fly it in normal time.

## Known issues

- DynamicBatteryStorage (a dependency of the Near Future mods) logs one `NullReferenceException`
  pair on every editor and flight scene load when Kerbalism is present. It is cosmetic, it is DBS's
  bug, and RP-1 installs show the same lines.
- RSS-High preset: RSSVE-HR 3.1.0 declares a `NeptuneClouds` cubemap it does not ship, which silently disables the
  Saturn, Titan, Uranus and Venus cloud layers. Copy the six `NeptuneClouds*.dds` from the RSSVE-LR
  archive into `GameData/RSSVE/Textures/` to restore them.
- The first launch after install compiles every part and takes several minutes.

## For developers

| path | what it is |
|------|------------|
| `GameData/RP-AXE/seed/` | **Pristine, vendored** RP-1 config and part assets. Never edited; refreshed from upstream via `tools/sync-seed.ps1` / `sync-rp1-parts.ps1`. |
| `GameData/RP-AXE/design/` | Everything RP-AXE changes or adds — ModuleManager patches applied *after* the seed. |
| `Source/AXE/` | **`AXE.dll`**, the load-bearing plugin: the ContractConfigurator types the contracts need, the program switcher, avionics, facility gates, airlaunch, the simulator, the R&D render. Not RP-1's plugin; never ships `RP0.dll`. |
| `tree/` | The tree source — `nodes.yaml` + `disciplines.yaml`, compiled by `tools/build_tree.py` into the game cfgs and a browser viewer (`tree/render/prototype/axe-tree-standalone.html`). |
| `manifest/` | The curated part list (`curated-parts.tsv`), upgrade curation and capability data. |
| `docs/` | Architecture, workflow, decisions. **Start with [`docs/RESTART.md`](docs/RESTART.md)**, the single source of truth; then [`docs/WORKFLOW.md`](docs/WORKFLOW.md) (build, deploy, test) and [`docs/TREE.md`](docs/TREE.md). |
| `tools/` | Build, audit and packaging scripts. `package_release.py` builds the release zip; `gen_netkan.py` writes the CKAN relationships from one classification; `rebuild-instance.ps1` recreates the test install from CKAN metadata and boots it through the automated checks. |

Releases: see [`docs/RELEASE.md`](docs/RELEASE.md). Changes: [`CHANGELOG.md`](CHANGELOG.md).

## License

CC-BY-NC-SA-4.0. RP-AXE is a derivative of RP-1 and vendors work from several other projects —
see [`LICENSE.md`](LICENSE.md) for the full attribution.
