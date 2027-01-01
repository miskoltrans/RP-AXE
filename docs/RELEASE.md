# RP-AXE — Packaging & Release

Artifacts: `RP-AXE.netkan` (CKAN metadata), `GameData/RP-AXE/RP-AXE.version` (KSP-AVC, the **single
place the version number lives**), `GameData/RP-AXE/RP-AXE-Changelog.cfg` + `CHANGELOG.md`,
`LICENSE.md` (CC-BY-NC-SA-4.0). Target: **KSP 1.12.0 to 1.12.5, and KSP Retooled 1.13.0**. Only `GameData/RP-AXE/` ships.

## Resume here (state as of 2026-12-31)

**CKAN lists RP-AXE and both RSS presets since 2026-12-27** (https://github.com/KSP-CKAN/NetKAN/pull/12042 merged).
What that means for every release:

- **Publish a normal GitHub release, never a pre-release.** The bot marks a pre-release `testing`, and CKAN's default
  setting hides that completely. "(beta)" in the title is fine. 0.9.0 to 0.9.12 were pre-releases; 0.9.13 was switched
  with `gh release edit v0.9.13 --prerelease=false --latest` (fires `released`, so Discord does not announce twice).
- The bot looks every 30 minutes and downloads the zip from the GitHub release. Never replace a published zip: CKAN
  keeps its hash. A broken release gets a new number.
- **`RP-AXE*.netkan` on `main` is live**, for the version that is out now. A new dependency goes to `main` together with
  the release that needs it.
- **The KSP limit is a label, and it is live from `main` too.** It stands in one place, `KSP_VERSION_MAX` in `RP-AXE.version`;
  `gen_netkan.py` copies it into the lists. CKAN reads the mod's own limit from that file on `main` and the presets' from their
  netkans, for the version that is out now, so raising it needs no release. It only says what we tested: CKAN lets KSP Retooled,
  which calls itself 1.13.0, install everything made for KSP 1.8 and later. It is 1.13.0 and not 1.13.99 because RealismOverhaul
  breaks on Retooled's 1.13.1 alphas. When a newer Retooled is stable, test first, then raise it.
- **Before every release, look at a fresh CKAN install, not only at the dev install**, whose mods are older than what a new
  player gets. Merge it (offline, or start it once), then `python tools/check_settings_parity.py --cache <its merged cache>
  --fresh`. That fails on every setting another mod has changed since somebody last looked. Decide each one: if AXE leans on it,
  the value goes into `design/Settings/`. Then the same command with `--accept`. Run the other cache checks on that merge too.
  **That only sees settings, not code.** RealAntennas 2.13 switched the laser of 0.9.13 off without touching a single one; only the
  KSP suites on current mods showed it (0.9.14 was tested on the dev install, which has 2.12). Run them on the fresh install too.
  A quick look first: `python tools/offline_test.py --mods <its GameData>` finds everything AXE.dll asks other mods for that is gone in
  their newest versions (20 seconds). A method that is still there but does something else, like RealAntennas', it cannot see.
- After a change to a list, press through it with dry runs on a throwaway instance (`ckan instance fake`, pipe `n` to the
  last question), **with and without `--no-recommends`**. Order matters: `NAME_FIRST` and the Sol list in
  `tools/gen_netkan.py`.
- Sol is not in CKAN's default repository, so `RP-AXE-Express-Sol.ckan` stays a release file. It depends on RP-AXE and
  installs the version CKAN lists. Next step if wanted: ask Sol's team to list it (https://github.com/RSS-Reborn/CKAN-meta).
- SpaceDock (https://spacedock.info/mod/4731/RP-AXE) needs no more uploads: CKAN does not read it. "Request addition to CKAN" stays unticked.

**0.9.16 is live** at https://github.com/miskoltrans/RP-AXE/releases/tag/v0.9.16 (normal release, tag `v0.9.16` =
`61d3913`, eight assets; zip sha256 `62ba400a…098e`, 55.6 MB, a copy in `dist/`). Three things a fresh CKAN install showed:
the simulation gave the career back one frame too late and let the player save and load inside it (`docs/SIMULATION.md`), the
laser of 0.9.13 did nothing with RealAntennas 2.13 and newer (`AxeLaserLevel`), and time warp ended at 100,000x with Real Solar
System 20.2 (`AxeWarpSpeeds`). No node, no setting. Tested in KSP before the tag, on KSP Retooled 1.13.0 with the mods CKAN had on
2026-12-30, with exactly this code: a copy of the user's career through four ways out of a simulation and a crash (62 checks), and the
late-lines suite (203 checks, laser, time warp and stations included). The electric suite ran as well (75 checks, burns up to
6,000,000x and the late nuclear engines); only its last part, a nuclear ship flown by hand, was cut off. After the release, on the
same install: the Moon base (48 checks) and a copy of the user's career with a burn at 1,000,000x (94 checks). No failure anywhere.
On KSP 1.12.5 only the offline suites ran. On 2027-01-01 the published Sol preset on KSP Retooled 1.13.0: new career, gameplay (83
checks) and Moon base (48 checks), no failure; details in `docs/SOL.md`, "Verification".

Before that: **0.9.15** at https://github.com/miskoltrans/RP-AXE/releases/tag/v0.9.15 (normal release, tag `v0.9.15` =
`7ba0398`, eight assets; zip sha256 `49983b12…9176`, 55.6 MB, a copy in `dist/`). One setting on top of 0.9.14: RP-AXE writes
the reputation for a crew brought home itself (`reputationKerbalRecovery = 25`), because CustomBarnKit 1.1.23 made its default
0. No code, no node. Checked offline: on a fresh CKAN install with the mods of 2026-12-30 exactly that value differs from 0.9.14,
both dev installs merge clean with it, and all offline suites pass on the released plugin. **KSP was not started for it.**

Before that: **0.9.14** at https://github.com/miskoltrans/RP-AXE/releases/tag/v0.9.14 (normal release, tag `v0.9.14` =
`3e2bb23`, eight assets; zip sha256 `86644965…c2ce`, 55.6 MB, a copy in `dist/`). Steps 3 to 6 of docs/PLAN-LATE-GAME.md:
electric engines that burn in time warp and live with the power they get, reactors with one power system, hot radiators,
farms, fuel from Moon ice, the burn helper, and RealFuels' boil-off after an absence. Three new nodes, none removed. New
dependency: `BackgroundThrust`, recommended by the mod and required by all three presets. Tested in KSP on RSS before the tag:
the live tests of all four steps, a copy of the user's career, and then the user by hand (two small burns that a career ship
flew by itself, an ion probe in time warp). After the last KSP run only the changelog text, the version number, the CKAN lists and
the copied Sol stations changed. The offline merge of the tagged files has 0 errors on RSS and on Sol. **Sol was not started in
KSP**, nobody has tried Principia, and of the electric engines only Dawn's has flown. The launch kit's section "Update to
0.9.14" has a forum reply that also works for readers who last saw 0.9.10.

Two things this release taught:

- A preset from the registry can be tried before anything is public: put the new `.ckan` files into a `tar.gz`, add it to
  the throwaway instance with `ckan repo add standin file:///…`, `ckan update`, then the dry runs. CKAN then resolves the version
  that isn't out yet.
- `gen_sol_compat.py` has to run again after every change to an antenna or a ground station, or the copied Sol stations are old.

Before that: **0.9.13** at https://github.com/miskoltrans/RP-AXE/releases/tag/v0.9.13 (tag `v0.9.13` =
`fc88274`, eight assets; zip sha256 `114337a3…3ff4`, 55.5 MB, a copy in `dist/` for SpaceDock). Steps 1 and 2 of
docs/PLAN-LATE-GAME.md in one release: three late lines with an end, and stations (44 nodes became 31, five science
modules with a field each, two station experiments of our own, life support for Mir and the TKS, bigger labs). 16
nodes folded into others, 13 of them for stations; `AxeMovedParts` gives their owners the node a part moved to. Tested
in KSP on RSS before the tag: a new career 201 of 201 (R&D, VAB, the solar arrays and the laser in flight, a station
of eleven parts with six scientists and 14 experiments for two days) and a copy of the user's career 24 of 24, with 44
of 44 aboard Mirmir Ferry. The Sol install was not started: its merge is clean offline, nothing more. The launch kit's
"Update to 0.9.13" section covers 0.9.9 to 0.9.13 for the forum (last forum post: 0.9.8).

**How the KSP test runs now:** a merge and the main menu don't fit into the memory of this PC in one start (the merge
leaves KSP at 18 to 20 GB). So the first start only merges and is closed when ModuleManager has saved, and the tests
start from that merge. The merge of the release then goes into the dev install, so that its next normal start doesn't
have to merge either: all four `ModuleManager.*` files belong together, and they are only accepted while every .cfg
file is the same to the byte.

Before that: **0.9.12** at https://github.com/miskoltrans/RP-AXE/releases/tag/v0.9.12 (pre-release, tag `v0.9.12` =
`6759afb`, eight assets; zip sha256 `3ad968dd…5c3f`, 55.5 MB, a copy in `dist/` for SpaceDock). Tree release: real choices
instead of dead ends (docs/PLAN-CHOICES.md). 16 nodes folded into others (10,836 science, not refunded), 13 parts moved.
`AxeMovedParts` gives a career the new node of a part it already bought. **Proven in KSP** on the dev instance before
tagging: a copy of an older career (267 nodes, the 13 moved parts bought before the move) loads 30/30, and a new career runs
the `-axe-autotest-gameplay` test 83/83. That test now launches three times: it was the first real KSP flight of the
attitude-contract fix (0.9.10) and of the 15 rpm spin mark. It does not cover an ascent: the craft is put at altitude.
`tools/offline_test.py` green on the release build; tech references, contracts, engine gates and liveness OK on the cache KSP
wrote. The launch kit's "Update to 0.9.12" section covers 0.9.9 to 0.9.12 for the forum (last forum post: 0.9.8).

Before that: **0.9.11** at https://github.com/miskoltrans/RP-AXE/releases/tag/v0.9.11 (pre-release, tag `v0.9.11` =
`df85728`, eight assets; zip sha256 `f4a72523…4d41`, 55.5 MB, a copy in `dist/` for SpaceDock). One fix on top of 0.9.10:
a researched RCS tech level also gives every level below it (`Source/AXE/PartModules/AxeTechLevelLadder.cs`, a Harmony
postfix on RealFuels' `TechLevel.CanTL`); levels 2 and 6 sit on nodes a player can skip. No tree change. Proven with
`tools/offline_test.py` on the release build (the `rcs` suite presses RealFuels' own + button on all 85 thrusters);
**KSP was not started**, so on its next start look for "Harmony patches applied: ... 0 failed". The launch kit's "Update to
0.9.11" section covers 0.9.9 to 0.9.11 for the forum.

Before that: **0.9.10** at https://github.com/miskoltrans/RP-AXE/releases/tag/v0.9.10 (pre-release, tag `v0.9.10` =
`903445f`, eight assets; zip sha256 `d9a86d06…9019`, 55.5 MB, a copy in `dist/` for SpaceDock). RP-1 4.9.0.0, launch pads
free with a program, the Prototype bus, our first own contract. Proven before publishing: `tools/offline_test.py` all
green at the tag, `contracts.py check`, `check_tech_refs --cache`, settings, experiment and engine gates OK. **KSP was not
started at the tag** (the user's call): the last KSP runs were earlier the same day, before the attitude-contract fix and the
15 rpm spin mark (gameplay 59/59, older career 17/17). If a report says a contract will not load, look at those two first.
Nobody has flown the new missions from the ground. All eight downloaded assets match the build; Discord green; Pages needed
`gh workflow run pages.yml --ref main`. SpaceDock + forum: the launch kit's "Update to 0.9.10" section (the forum reply also
covers 0.9.9: the last forum post was 0.9.8).

Before that: **0.9.9** at https://github.com/miskoltrans/RP-AXE/releases/tag/v0.9.9 (pre-release, tag `v0.9.9` =
`ceed08d`, eight assets; zip sha256 `83e98abf…286c`, 55.3 MB, a copy in `dist/` for SpaceDock). Playtest balance,
tree-only: no engine config unlocks before its engine (18 did), configs sit with their technology, a build gate that
keeps it so. No `Source/` change. Proven before publishing, on the dev instance at the tag: `-axe-autotest` SUCCESS,
"RP-AXE v0.9.9 online", Harmony 21/0; `check_tech_refs --cache`, `check_liveness` and `check_engine_config_gates` OK.
Built from a clean worktree at the tag; same file list as 0.9.8; all eight downloaded assets match the build. Discord
and tree-viewer workflows green. Only the tag's commit was pushed: 0.9.10 work stays on the local branch
`rp1-4.9-refresh`. SpaceDock 0.9.9 + forum update: the launch kit's "Update to 0.9.9" section. **Release notes order:**
the Discord post cuts the notes at 2,000 characters, so the warning for existing careers goes right after the main change.

**0.9.8 was live** at https://github.com/miskoltrans/RP-AXE/releases/tag/v0.9.8 (pre-release, tag `v0.9.8` =
`6e5fa96`, eight assets; zip sha256 `4b3127df…45bd`, 55.3 MB, a copy in `dist/` for SpaceDock). Playtest
balance, tree-only: solids by role (docs/TREE.md section 12), the `RFTech-solids-tltech` icons dropped, the
same-year config-variant exemption in the ladder gate, new solid flavor and four titles, and
`pc_fiveSegmentSolidScaleUp` under `pc_shuttleSRB`. No `Source/` change. Proven before tagging, on the dev
instance at the release commit: `-axe-autotest -axe-rndfocus=pc_strapOnMarkII` SUCCESS, "RP-AXE v0.9.8
online", Harmony 21/0; `check_tech_refs` and `check_liveness` OK; titles, parents, part and variant homes read
back from the ConfigCache. Built from a clean worktree at the tag; the downloaded asset's sha256 matches.
Discord workflow green. **Tree viewer:** the push-triggered Pages deploy failed and `gh run rerun --failed`
then failed with "Multiple artifacts named github-pages" (the re-run uploads a second artifact into the same
run); a fresh `gh workflow run pages.yml` deployed cleanly. Use that, not `rerun --failed`, next time.
SpaceDock 0.9.8 + forum update: the launch kit's "Update to 0.9.8" section.

**0.9.7 was live** at https://github.com/miskoltrans/RP-AXE/releases/tag/v0.9.7 (pre-release, tag `v0.9.7` =
`b05b7e9`, eight assets; zip sha256 `7dba5334…416d`, 55.3 MB, a copy in `dist/` for SpaceDock). Playtest
balance, tree-only: `ROE-Alcyone1` T2 -> `pc_scoutSolids` T4, `ROE-S155` T2 -> `fd_throttleableRocketplane` T3,
`RO-KA-PrincetonLNTR` T11 -> `nuc_advancedCoreNTR` T13 (its WCH mark to `nuc_bimodalNTR` T14), found by the new
`tier_defects.py --section engine-ahead` check. No `Source/` change. **Published untested at the user's call:**
the autotest boot was killed ~6 min into loading by Claude Code's low-memory reaper (it had logged "RP-AXE
v0.9.7 online" and Harmony 21/0) and was not re-run; `check_tech_refs`/`check_liveness` and the ConfigCache
read-back were skipped. Tree build + node-sizing gates were clean. Built from a clean worktree at the tag; the
downloaded asset's sha256 matches. Discord + tree-viewer workflows green.

**0.9.6 was live** at https://github.com/miskoltrans/RP-AXE/releases/tag/v0.9.6 (pre-release, tag `v0.9.6` =
`5042cd0`, eight assets; zip sha256 `3ec92bd8…2044`, 55.3 MB, a copy in `dist/` for SpaceDock). Playtest
balance: `tel_appSatellites` (the comm/nav contract buses) T4 -> T3 under `th_hermeticBus` with the new
`same_tier: true` opt-in (docs/TREE.md section 11), `HDD-Upgrade-1964` to `gnc_earlyAvionics`. **`Source/` changed**
(render port `RouteStack`; autotest `-axe-rndfocus=<techId>`). Proven before tagging, on the dev instance at the
release commit: `-axe-autotest -axe-rndfocus=tel_appSatellites` SUCCESS, "RP-AXE v0.9.6 online", Harmony 21/0,
"608 edges routed (1 same-tier stack(s))" and the R&D screenshot shows the vertical arrow; `check_tech_refs` and
`check_liveness` OK; the changes read back from the ConfigCache; zip = the 0.9.5 file list, AVC/changelog 0.9.6,
`.ckan` URL/size/sha256; the downloaded asset's sha256 matches. Discord + tree-viewer workflows green. (That boot
ran with `LogonUI` up and still completed: the lock is not always a stall.) SpaceDock 0.9.6 + forum update: the
launch kit's "Update to 0.9.6" section.

**0.9.5 was live** at https://github.com/miskoltrans/RP-AXE/releases/tag/v0.9.5 (pre-release, tag `v0.9.5` =
`965c90e`, eight assets; zip sha256 `1b84d70c…8fd9`, 55.3 MB, a copy in `dist/` for SpaceDock). Playtest
balance, tree-only: `met_aluminiumCopperTankage` (T7) also grants `RFTech-Tank-Iso-AlCu` (down from T9) and
hangs off `met_isogrid`, so `met_stringerTankage` is an optional leaf; every `mode = Payload` fairing base
sits at `aero_fairings`, every `mode = Adapter` one at `str_diameterAdapters`. No `Source/` change. Proven
before tagging, on the dev instance at the release commit: `-axe-autotest` SUCCESS, "RP-AXE v0.9.5 online",
Harmony 21/0, `check_tech_refs` and `check_liveness` OK, and both changes read back from the ConfigCache;
zip checked (AVC 0.9.5, changelog, no bridge markers, no other binaries, no dev files, `.ckan`
URL/size/sha256), the downloaded asset's sha256 matches. Built from a clean worktree at the tag. The Discord
announcement workflow ran green. SpaceDock 0.9.5 + forum update: the launch kit's "Update to 0.9.5" section.

**0.9.4 was live** at https://github.com/miskoltrans/RP-AXE/releases/tag/v0.9.4 (pre-release, tag `v0.9.4` =
`e272486`, eight assets; zip sha256 `5dd7435c…1352`, 55.3 MB, a copy in `dist/` for SpaceDock). Playtest
balance, tree-only: the RZ.20 node moves T2 → T3 behind Turbopump Feed (4 → 17 science), Endless-Loop Tape
Recording carries the 25 kB storage step (6.3 kB moves to Pulse-Interval Telemetry), solar TL0 moves to
Diffused-Junction Photovoltaics. No `Source/` change since 0.9.3. Proven before tagging, on the dev instance
at the release commit: `-axe-autotest` SUCCESS, "RP-AXE v0.9.4 online", Harmony 21/0, `check_tech_refs`
and `check_liveness` OK, and the three changes read back from the ConfigCache; zip checked (AVC 0.9.4,
changelog, no bridge markers, no other binaries, no dev files, `.ckan` URL/size/sha256), the downloaded
asset's sha256 matches. Built from a clean worktree at the tag. SpaceDock 0.9.4 + forum update: the launch
kit's "Update to 0.9.4" section. The NetKAN PR is still open (checked once, 2026-12-15).

**0.9.3 was live** at https://github.com/miskoltrans/RP-AXE/releases/tag/v0.9.3 (pre-release, tag `v0.9.3` =
`95608e9`, eight assets; zip sha256 `bd39feb0…80fb`, 55.3 MB, a copy in `dist/` for SpaceDock). Tree
cleanup (Parking and Experimental gone, Travers SAR dropped), "Contracts" folder, no dev bridge in
`AXE.dll` (the release script's new guard passed), Sol preset at Sol's recommended texture sizes, Sol
docs (V5 clouds, lunar impactor and Mimas caveats). Proven before tagging, on the dev instance at the
release commit: `-axe-autotest` SUCCESS, "RP-AXE v0.9.3 online", Harmony 21/0, CC 373/373,
`check_tech_refs` and `check_liveness` OK; zip checked (AVC 0.9.3, no bridge markers, no other binaries,
no dev files, `.ckan` URL/size/sha256). SpaceDock 0.9.3 + forum update: the launch kit's "Update to
0.9.3" section. Worktree gotcha: `dotnet build-server shutdown` before `git worktree remove`, or the
compiler server keeps the checkout locked ("Permission denied").

**Sol preset re-uploaded to v0.9.3 (later 2026-10-24):** the twelve per-system texture packs are
`recommends`, not `depends`, so CKAN's window offers them ticked and asks Sol's own per-system question
for any unticked (the user clicked through and kept it). Command-line installs need the packs named on a
fourth `ckan install` line (README, docs/SOL.md); proven on a stock copy: all twelve present,
`check_cleanroom.py` exit 0. **RSS presets, same pattern:** the one texture pack is a recommend (4K Low,
16K High); the README's RSS command line gains `ckan install RSSTextures4096 KSPBurst`. **KSPBurst
finding:** a headless install of the PUBLISHED 0.9.3 RSS-Low preset + mod ends without KSPBurst (A/B on a
stock copy, 2026-10-24; FAR, RealAntennas and RP-AXE report it unsatisfied). CKAN's KSPBurst now provides
`KSPBurst-Full` and depends on KSPBurst-Lite; naming `KSPBurst` on the command line installs both.
**Clean room (2026-10-24, stock copy, the README's RSS command line with `RSSTextures8192 KSPBurst`, so a
non-default size):** `check_cleanroom.py` OK; boot with `-axe-autotest` SUCCESS (career, R&D, Mission
Control), "RP-AXE v0.9.3 online", Harmony 21/0, CC 373/373, Unity.Burst loaded from `000_KSPBurst`,
`check_liveness.py --instance` OK, `[ECON]` line identical to the dev instance. Only clean-room-only log
signature: DBS's `SystemsMonitorUI` toolbar NRE on the editor load (known, README Known Issues; the dev
log had no editor visit). A popup needed one click during loading (KSPCF's was pre-seeded); 18 min cold.

**Sol preset re-uploaded again (2026-11-13):** it names `ParallaxContinued` in place of
`ParallaxContinued-KTL`. Sol's repository marked every version of that fork `development` on 2026-11-10
(RSS-Reborn/CKAN-meta#8), which hides it from a normal install, so the published preset failed for every
new install with `Unsatisfied dependency ParallaxContinued-KTL` (a player's report). Sol-Core depends on
the mainline mod, and the fork `provides` its name, so an install that already has the fork still
satisfies the preset. Proven on a fresh instance before the upload: docs/SOL.md, "Verification", item 6.
The popup in the paragraph above was most likely KSPCommunityFixes' own: its answer file is two plain
lines with no wrapper node, and a wrapped one is ignored.

**0.9.2 was released** the same day at https://github.com/miskoltrans/RP-AXE/releases/tag/v0.9.2 (pre-release, tag
`v0.9.2` = `6197a3a`, eight assets; zip sha256 `31dfe40c…6e95`, 55.3 MB). Avionics overload back to 0.9.0
strength (`CorruptionPasses = 2`), over-capacity PAW rows red, presets renamed `Express-RSS-{High,Low}`.
Built from a clean worktree at the tag. Proven: the avionics flight test on the dev instance (same source,
PASS 7/7, matches a faithful 0.9.0 rebuild); the release zip checked (AVC 0.9.2, DLL carries
`CorruptionPasses`, in-game changelog, no dev files, `.ckan` URL/size/sha256 = the uploaded asset). Not booted
from the zip itself. SpaceDock 0.9.2 = the user's manual upload. NetKAN needs nothing: once #12042 merges the
bot reads the latest release.

**0.9.1 was released** the same day at https://github.com/miskoltrans/RP-AXE/releases/tag/v0.9.1 (pre-release, eight
assets: + `RP-AXE-Express-Sol.ckan`; zip sha256 `8447d55d…dfc2`). It fixes AXE's Harmony patching on
RealFuels 15.16 (every fresh CKAN install of 0.9.0 lost its patches) and the doubled patches, and adds
Sol support (`docs/SOL.md`). Built from a clean worktree at the tag, because another session had
uncommitted avionics work in the shared tree. Proven: RSS dev instance boot (legacy RealFuels path, Sol
layer inert, cache byte-identical), Sol boots on `ksp_sol`, published-asset Sol clean-room install
(`ksp_sol_cleanroom`) — which needs the third `ckan install` in docs/SOL.md (headless drops KSPBurst +
Planet textures with Sol's repo added). The CKAN indexer dry run inflates the new netkan
(`Sol-Core` in the texture any_of) cleanly.

**Presets renamed 2026-10-24:** `RP-AXE-Express-{High,Low}` → `RP-AXE-Express-RSS-{High,Low}`, so neither
reads as the Sol one. The identifiers were never on the registry (the PR is still open), so the rename is
free now and would not be after the merge. All three outward halves are DONE (2026-10-24): `main` pushed;
fork branch `rp-axe` commit `e46fc68` renames the two preset stubs (PR description updated to match); on
v0.9.1 the renamed `.ckan` presets and marker `.zip`s are uploaded, `RP-AXE-Express-Sol.ckan` re-uploaded
(its conflicts name the new identifiers), the four old-name assets deleted, release notes updated. Not
re-inflated with netkan.exe (running the downloaded exe was blocked this session); checked by hand instead:
each `asset_match` selects exactly one v0.9.1 asset and its zip holds the `find` folder. The PR showed no
checks after the push (fork workflows likely await maintainer approval).

**0.9.0 public beta** went out 2026-10-11 (seven assets). The CKAN listing took from 2026-10-12 (#11689, never reviewed)
to 2026-12-27 (#12042, merged): three metanetkan stubs there, the real metadata here.

**Promotion did not wait for the merge (decided 2026-10-19).** SpaceDock and the announcements go out
now, with the two-`.ckan`-file install. The working copy of every text (SpaceDock form values + long
description, forum thread, r/KerbalSpaceProgram, r/RealSolarSystem, KSP-RO Discord) and the posting
order is the launch kit: https://claude.ai/artifact/Fpc8vSDwqW7PjJAPApioGS (private to the owner; a
fresh session reads it with the Artifact tool). Once the SpaceDock and forum URLs exist: add them to
`resources` in `tools/gen_netkan.py` (`spacedock`, and `homepage` → the forum thread), regenerate,
push `main`, re-upload the `.ckan` assets; link both from the README.

Independent of the PR: delete `..\ksp_instance_cleanroom_gui` once the GUI run is done; the seed is
in step with RP-1 v4.9.0.0 (2026-12-23, branch `rp1-4.9-refresh`).

## Release checklist

Repo-side, done for 0.9.0 (2026-10-11):

- [x] `AxeDbsToolbarNreFix.cs` reverted (`dead7bf`) — AXE ships no patches for other mods' bugs.
- [x] No Squad assets in the payload: the 16 `RDicon_*.png` node icons were extracted stock glyphs;
      nodes now use the current stock icon names and the atlas resolves them (`3ab97d1`).
- [x] `tools/check_liveness.py` green (the empty `nuc_fuelReprocessing` node is gone), the other three
      gates green, `build_tree.py`'s own gates green.
- [x] `RP-AXE.netkan` split into depends / recommends / suggests / conflicts by `tools/gen_netkan.py`
      (see "Dependency model" below), with the `-default` Scatterer aliases and `$vref` reading the
      AVC file for KSP compatibility. Graphics are no longer forced on the player.
- [x] Personal one-off mission scripts removed from `tools/mission/`; the general planner stays.
- [x] Shipped `_README.md`s describe the folders as they are; `design/` no longer cites deleted docs.
- [x] Version 0.9.0 (public beta) in `RP-AXE.version`; changelog in-game and in the repo.
- [x] `tools/package_release.py` builds the archive from git-tracked files + the fresh DLL and
      refuses LFS pointers, stale DLLs and dev artifacts (`craft-prices.csv`, `.gitkeep`).

Still needs you (each is outward-facing or needs credentials):

- [x] History rewritten and `main` swapped onto it; backups stay until the push has succeeded.
- [x] **Pushed** 2026-10-11: `origin = git@github.com:miskoltrans/RP-AXE.git`, `main` + tags `v0.9.0`, `pre-restart-mvp`, `tree-v2-spine`; old history and the LFS store dropped locally afterwards (`.git` = 55 MB).
- [x] **GitHub release** v0.9.0 (pre-release) with `RP-AXE-v0.9.0.zip` + `.sha256`, `RP-AXE-0.9.0.ckan`
      and the two Express presets attached; the `.ckan` files are re-uploaded (`gh release upload --clobber`)
      whenever `gen_netkan.py` changes a list. CKAN's `$kref` reads the zip.
- [x] Tagged `v0.9.0` (annotated) and pushed; `dist/RP-AXE-v0.9.0.zip` + `.sha256` built from it.
- [x] **Clean-room install test, install half** (below): the published 0.9.0 asset + Express-Low
      resolve headless into 125 modules, 54/54 depends, 25/25 recommends, GameData as shipped
      (`tools/check_cleanroom.py` OK on `../ksp_instance_cleanroom3`).
- [x] **Clean-room boot** (run 5, 2026-10-12, unlocked session): `-axe-autotest` on
      `../ksp_instance_cleanroom3` reached the menu in 18 min cold, started a career, walked R&D and
      Mission Control, `SUCCESS`, quit itself; `check_liveness.py --instance` green; the `[ECON]` and
      exception lines are identical to the dev instance's. Only two log signatures were clean-room-only:
      Scatterer's stock planet list (fixed, see "Scatterer without config" below) and a benign
      `ADDON BINDER: Cannot resolve assembly: SCANsat.Unity` from stock SCANsat (the assembly loads).
      `../ksp_instance_cleanroom_gui` is a fresh copy for the GUI run (*Manage instances → Add*, then the
      two `.ckan` installs).
- [x] **Indexer dry run** (2026-10-12): all three netkans inflate with `netkan.exe v1.36.5`; the Express
      presets became marker zips on the release because a metapackage cannot be indexed (see "Publishing").
- [x] **CKAN listing**: https://github.com/KSP-CKAN/NetKAN/pull/12042 merged 2026-12-27; all three entries indexed at 20:01 UTC,
      `stable`, zip hash = the release asset. README "Install" says to tick an Express preset.
- [x] R&D screen eyeballed via the AutoTest screenshot (`Instance/axe-shot-RD.png`, 2026-10-11): every node shows its stock discipline glyph.

## History rewrite (2026-10-11, before the first push)

Done with `git filter-repo` + `git lfs migrate export` in a scratch clone, then fetched back as
`main-rewritten` (backups: branch `main-prepurge`, `refs/backup/tags/*`, and a bundle in the
session scratchpad). 965 commits kept, every tree identical to the old one except the two
gitignored renders. The repository went from 700 MB to 55 MB.

| purged from every commit | why |
|---|---|
| `GameData/RP-AXE/design/Tree/icons/*.png`, `tree/render/prototype/icons/*.png` | Squad's own R&D glyphs (EULA) |
| `tree/render/prototype/axe-tree-standalone.html` (106 versions) | base64-embedded the same icons; regenerated and re-added |
| `tree/render/axe-tree.png` / `.svg` (162 versions each) | generated renders, 390 MB of a 430 MB repo; now gitignored |
| git-lfs pointers → plain blobs | RP-1 ships its assets in-repo too; GitHub's LFS bandwidth quota would throttle clones |

**Swap — DONE 2026-10-11 (`main` = `d698839`; `main-prepurge` = the old `1288c63` line). For the record:**

```
git log --oneline main-prepurge..main        # anything here was committed after the rewrite: cherry-pick it after the swap
git update-ref refs/heads/main refs/heads/main-rewritten
git reset -q
git checkout HEAD -- .gitattributes .gitignore docs/TREE.md docs/RELEASE.md
git lfs uninstall --local
git update-ref refs/tags/pre-restart-mvp refs/rewritten/tags/pre-restart-mvp
git update-ref refs/tags/tree-v2-spine refs/rewritten/tags/tree-v2-spine
git status --short                            # expect clean
```

**After the push has succeeded**, drop the old history locally:

```
git update-ref -d refs/heads/main-prepurge
git update-ref -d refs/heads/main-rewritten
git update-ref -d refs/backup/tags/pre-restart-mvp;  git update-ref -d refs/backup/tags/tree-v2-spine
git update-ref -d refs/rewritten/tags/pre-restart-mvp; git update-ref -d refs/rewritten/tags/tree-v2-spine
git reflog expire --expire=now --all && git gc --prune=now
git lfs prune                                 # the 512 MB .git/lfs store, incl. the 16 icon objects, is unreferenced
```

## Build the release payload

```powershell
python tools/package_release.py          # dotnet build -> dist/RP-AXE-v<ver>.zip, archive root GameData/RP-AXE/
python tools/package_release.py --no-build
```

The script zips **git-tracked** files under `GameData/RP-AXE` plus `Plugins/AXE.dll`, so runtime
droppings (`@thumbs/`, MM caches) can never leak in. Bump the version only in
`RP-AXE.version` (and add the matching `VERSION {}` block to `RP-AXE-Changelog.cfg`).

## Clean-room install test (the release "prove")

Goal: a stranger installs from metadata with **zero manual steps** and gets a working, RP-1-free,
RP-1-conflicting install.

The CKAN client cannot read a netkan; it installs `.ckan` files. `tools/package_release.py` writes
`dist/RP-AXE-<ver>.ckan` (the netkan inflated against the release asset) and that is what both the
player and this test feed to CKAN. Run as of 0.9.0 (2026-10-11), twice, headless:

```
robocopy ..\ksp_instance_clean ..\ksp_instance_cleanroom /E          # fresh stock 1.12.5 + DLCs, no CKAN registry
# the snapshot is not pristine: B9PWings and ModularLaunchPads left 29 example craft in Ships\, and
# CKAN refuses to overwrite a file it did not install -- delete every .craft without a .loadmeta twin
..\ckan.exe install -c RP-AXE-Express-RSS-Low.ckan --no-recommends --gamedir ..\ksp_instance_cleanroom --headless
..\ckan.exe install -c dist\RP-AXE-0.9.0.ckan       --no-recommends --gamedir ..\ksp_instance_cleanroom --headless
python tools\check_cleanroom.py --instance ..\ksp_instance_cleanroom   # depends / recommends / conflicts / GameData vs the netkan
..\ksp_instance_cleanroom\KSP_x64.exe -axe-autotest                   # career, R&D, Mission Control, quit
python tools\check_liveness.py --instance ..\ksp_instance_cleanroom
```

The GUI path is the same `.ckan` through *File → Install from .ckan file* on a fresh instance added
under *Manage instances* (`../ksp_instance_cleanroom_gui` is prepared for it); it shows what headless
decides silently: the texture-pack chooser and the recommendations dialog.

What the first two runs found, and fixed (`99ddd29`, `98e7fad`):
- **VenStockRevamp** — the resolver failed outright: VenStockRevamp-Core *recommends* the full
  VenStockRevamp, which conflicts with ReStock. Now in `conflicts`.
- **No planet textures, exit 0** — RSS's virtual `RSSTextures` was dropped by the headless resolver.
  An `any_of` in `depends` gives the GUI a proper chooser, but the third run showed headless drops
  the `any_of` just the same: a choice it cannot ask about is skipped, exit 0. So the CLI path is
  either an Express preset (which names the pack) or `ckan install RSSTextures4096` afterwards, and
  `check_cleanroom.py` fails the install until a pack is present.
- **Scatterer without config** — same mechanism, via RSS → Parallax → Scatterer. Runs 2–4 answered it by
  recommending Scatterer + its `-default` config aliases. Run 5 (2026-10-12, the first boot on an unlocked
  session) showed that is a no-op on RSS anyway: the default config is a list of *stock* bodies
  (`ScattererCelestialBody Kerbin not found` for each one) and only RSSVE's `@Scatterer_planetsList`
  patch retargets it. Scatterer now sits in `suggests` next to RSSVE-HR and in the RSS-High preset;
  RSS-Low mirrors RP-1 Express Graphics-Low, textures only.
- **164 modules installed, 86 not named by the netkan** — the recommends closure of the dependencies
  (BDB, KSCExtended, KerbinSide, the RN rocket packs, CLS, RPM/ASET IVAs, Trajectories, …). Not a bug,
  but the Express presets exist so a player can decline it in one go.
- **FAR dead, RealAntennas types unloadable, Skopos down with them** (third run, the boot) — both
  hard-depend on the virtual `KSPBurst`, which has two providers, so the headless resolver dropped it
  and nothing shipped `Unity.Burst`. The full `KSPBurst` (runtime + compiler, what the dev instance and
  RP-1 Express run) is now a named hard dependency; it co-installs with the real Harmony2.
- **A boot launched on a locked Windows session never leaves the first frames.** Unity stops
  presenting frames when the session is locked (`LogonUI.exe` running), and KSP's asset loader only
  advances per frame — so KSP.log and Player.log go silent right after the addon `Awake`s while
  ModuleManager's background thread still finishes and the process burns two cores. Three runs were
  spent on that before it was recognised. **Run the boot step from an unlocked session**, and check
  `Get-Process LogonUI` before believing a "hang".
- **One local file per `ckan install -c`** — passing two `-c` files installs only the last one, and a
  metapackage naming `RP-AXE` failed "Unsatisfied dependency RP-AXE" because a local file is an
  install target, not a registry entry. The presets now list only the recommends + graphics, and the
  documented path is two installs (preset first, then `RP-AXE-<ver>.ckan`), GUI and CLI alike.

> The dev `Instance/` is the reference working set: its installed modules are captured verbatim in
> `RP-AXE-deps.ckan`, and `tools/rebuild-instance.ps1` proves that list installs headless with
> `--no-recommends`. The clean-room run is the other half: the *player's* resolution of the netkan,
> recommends on, from the published asset.

## Dependency model

`RP-AXE.netkan` is **generated by `tools/gen_netkan.py`** from one classification; edit the lists
there, never the JSON. The script also proves coverage: every module in the dev environment
(`RP-AXE-deps.ckan`) must be listed or reachable through `depends` edges in the live CKAN registry,
so a player's install cannot silently differ from the one the tree was built against.

| list | rule | count |
|---|---|---|
| `depends` | the stack AXE's configs and plugin bind to directly (RO, RSS, Kerbalism + RO config, Contract Configurator, CustomBarnKit, RealAntennas, KSCSwitcher, Skopos; ROUtils, Harmony, MFI for `AXE.dll`) **plus every mod the tree places parts from** (`manifest/curated-parts.tsv`), plus an `any_of` over the four RSS texture packs, light one first. The tree is balanced against exactly that part set; a missing one leaves nodes you pay science for and get nothing from. | 52 + 1 |
| `recommends` | tools AXE integrates with when present and runs without: MechJeb, TestFlight, alarm clock, transfer planners, burns in time warp (Background Thrust), editor QoL, visual polish. CKAN installs them by default, untickable. | 23 |
| `suggests` | the author's graphics preset (RP-1 Express High, Scatterer included: it only works on RSS through RSSVE) and the two DLCs, which CKAN cannot install. Breaking Ground matters: 28 robotics parts are placed. | 12 |
| `conflicts` | what RP-AXE replaces: RP-1 / RP-0 / RONoCareer (career layer), KCT, CommunityTechTree and HideEmptyTechNodes (tree), KRASH (simulator), NFE-DecayingRTGs (RTG model), MechJebForAll, CrowdSourcedScience; and the full VenStockRevamp, which ReStock conflicts with and VenStockRevamp-Core recommends. | 11 |

- **Graphics are not forced.** The texture pack is an `any_of` (4K is the headless default; the GUI
  asks). `RP-AXE-Express-RSS-High.ckan` / `RP-AXE-Express-RSS-Low.ckan` (and `RP-AXE-Express-Sol.ckan`)
  are the one-click presets in the RP-1 Express mould: RP-AXE + its recommends + a graphics set as hard
  deps; they conflict with each other and ship on the release page.
- **A headless resolver silently drops any virtual dependency with several providers — of a
  dependency too, not just of a metapackage.** Clean-room run 2026-10-11: RSS installed with no
  texture pack (exit 0), and Scatterer (pulled in by RSS → Parallax → Scatterer) with no config.
  Hence the `any_of` and the `-default` Scatterer aliases above; never the bare virtual names.
- **The recommends closure is large.** CKAN also offers the recommendations of every dependency:
  ModularLaunchPads recommends Bluedog Design Bureau and KSCExtended, which recommends KerbinSide
  and Tundra, RN-SovietProbes recommends the RN rocket packs, US2 recommends CLS, and so on — ~50
  part mods the tree never placed, ~10 GB. A headless "yes" takes them all. The Express presets with
  `--no-recommends` give exactly the curated set; GUI users decline the second dialog.
- Transitive deps (Kopernicus, FAR, AJE, RealFuels, DynamicBatteryStorage, KerbalKonstructs,
  SystemHeat, …) are left to CKAN; listing them would only make the file harder to read.
- `RP-AXE-deps.ckan` stays the dev-instance "perfect environment" (everything as hard deps, High
  graphics). It is what `tools/rebuild-instance.ps1` consumes.
- The seed is vendored from RP-1 v4.9.0.0 (synced 2026-12-23). Next pass: check out the new tag in `../RP-1`,
  run `tools/sync-seed.ps1` then `tools/sync-rp1-parts.ps1`, commit that alone, then merge by hand into the
  files `$designOwned` lists. Checklist: `docs/PLAN-0.9.10.md` step 1.

## AutoTest harness

Ships **disabled** (`Plugins/PluginData/AutoTest.cfg` `enabled = false`); the `-axe-autotest` launch
flag force-enables it. RP-AXE has no localhost bridge: the dev-only query bridge the mission planner
uses was compiled into `AXE.dll` up to 0.9.2 (off unless enabled) and moved on 2026-10-24 to the
private ksp-mission-tools repo as its own plugin, `AxeDevBridge.dll`. `package_release.py` refuses an
`AXE.dll` that contains it.

## Publishing

**CKAN.** The listing is a pull request to https://github.com/KSP-CKAN/NetKAN, done the way RP-1 does
it (the *metanetkan* pattern): the NetKAN repo holds a three-line YAML stub per module whose `$kref`
is `#/ckan/netkan/<raw URL of our netkan on main>`, and the full metadata stays in this repo, so later
list changes are a push here, not another PR. Three stubs: `RP-AXE`, `RP-AXE-Express-RSS-High`,
`RP-AXE-Express-RSS-Low`. The bot inflates them on the PR and comments with any error; a CKAN team member
reviews a new mod's first submission. Once merged, every new GitHub release is picked up automatically.

What the indexer taught us (netkan.exe is at https://ksp-ckan.s3-us-west-2.amazonaws.com/netkan.exe,
run `netkan.exe --verbose --outputdir <dir> --github-token $(gh auth token) <file>.netkan` before any PR):
- **A metapackage cannot be indexed**: "has no $kref field, this is required when no download url is
  specified". So the registry presets are not the local `kind: metapackage` files but 700-byte marker
  zips (`package_release.py --express-only` writes `dist/RP-AXE-Express-RSS-{High,Low}.zip`: a folder with
  an AVC file and a README) that ride on the mod's release, exactly like `RP-1-ExpressInstall-Graphics`.
  `gen_netkan.py` writes their netkans with `$kref .../asset_match/Express-RSS-High.zip`, `$vref ksp-avc`
  and `x_netkan_force_v`, and with **`RP-AXE` as a hard dependency**, so one tick installs everything.
- With three zips on one release, every netkan names its asset: the mod's `$kref` ends in
  `asset_match/RP-AXE-v.*zip$` (the `zip$` keeps the `.sha256` out).
- The version the registry shows is the GitHub tag's `v0.9.0`, and CKAN orders `v0.9.0` above `0.9.0`,
  so the local `RP-AXE-<ver>.ckan` now says `v0.9.0` too.
- `x_netkan_github.prereleases` is a filter (true = skip regular releases); absent = use both, which
  is what a beta that becomes a release wants. The earlier `prerelease` key was a misspelling.
- Warnings left as they are: `No plugin matching the identifier` (CKAN detects manual installs by a DLL
  named after the identifier; ours is `AXE.dll`), harmless.
`RP-AXE-deps.ckan` is a dev tool and is not submitted.

**Release assets, eight of them (0.9.1+)**: `RP-AXE-v<ver>.zip` + `.sha256`, `RP-AXE-<ver>.ckan`,
`RP-AXE-Express-{RSS-High,RSS-Low,Sol}.ckan` (pre-registry presets, no RP-AXE dependency; Sol is a
release asset only, its packs live in Sol's own CKAN repo, docs/SOL.md) and
`RP-AXE-Express-RSS-{High,Low}.zip` (the registry markers). Re-upload with `gh release upload v<ver> ... --clobber`
after any `gen_netkan.py` change.

**SpaceDock** (https://spacedock.info): upload the same zip (byte-identical to the GitHub asset) as
version `0.9.0`, KSP 1.12.5, license `CC-BY-NC-SA`. **Leave "Request addition to CKAN" unticked**:
SpaceDock's bot would open a second NetKAN PR for the `RP-AXE` identifier with a SpaceDock `$kref`,
colliding with ours (GitHub kref). A new mod is private until *Publish*; SpaceDock refuses to create
one from a private profile. Later versions: *Update* on the mod page (version, KSP version,
changelog, zip, notify followers).

**Where to post.**
- The RP-AXE Discord's `#announcements` posts itself: publishing the GitHub release runs
  `.github/workflows/discord-release.yml` (`tools/announce_release.py`), which posts the notes up to
  their Install section, pings @Release-ping and links the release. Click **Publish** on the post in
  Discord to send it to servers that follow the channel. Preview with
  `python tools/announce_release.py v<ver> --print`; re-post with *Actions → Announce release on
  Discord → Run workflow*. Webhook address = repo secret `DISCORD_RELEASE_WEBHOOK`.
- KSP Forum, *Kerbal Space Program 1 → Add-on Releases*: the canonical announcement. Title in the
  house style, e.g. `[1.12.x] RP-AXE 0.9 beta — a science-first career on the RO stack`. Forum rules
  require the license and a source link in the post; include 3–4 screenshots (the R&D tree, a program
  charter, the simulator) and the one-paragraph pitch from the README.
- The KSP-RO Discord (the RO / RP-1 community) in its mod-releases channel: this is the audience that
  already runs the dependency stack. Expect the sharpest questions there (what exactly diverges from
  RP-1 — `docs/CHANGES-VS-RP1.md` answers that).
- r/KerbalSpaceProgram (Mod flair) and r/RealSolarSystem: screenshots first, link second.
- Link all of them to the GitHub Issues page; that is where the beta feedback should land.
