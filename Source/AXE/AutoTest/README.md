# AXE AutoTest — launch-time smoke test

A hands-free smoke test baked into `AXE.dll`, driven by a config file. On launch (if enabled) it:

1. starts a fresh game — **CAREER** by default (save folder `AXE_AutoTest`, overwritten each run),
2. once the Space Center is up, walks the **configured facility screens** in order, doing
   **enter → dwell → exit** on each (default: **R&D → Mission Control**),
3. then **quits KSP automatically** (on success *or* failure) so the run is fully hands-free.

This exercises — without clicking — the paths that have historically thrown in RP-AXE: new-game
scenario setup and ContractConfigurator's R&D / Mission Control UI. It's the "load-to-main-menu +
new-game smoke test" from [`docs/WORKFLOW.md`](../../docs/WORKFLOW.md), automated.

## Configuration

Everything is in **`GameData/RP-AXE/Plugins/PluginData/AutoTest.cfg`** — edit and relaunch KSP, no
rebuild needed. (If the file is missing, the plugin writes a default copy on first launch.)

```cfg
AXE_AUTOTEST
{
    enabled  = true              // run on launch? (also force-on via -axe-autotest / AXE_AUTOTEST=1)
    gameMode = CAREER            // CAREER | SCIENCE_SANDBOX | SANDBOX
    saveName = AXE_AutoTest

    screens  = RND, MISSIONCONTROL   // ordered; tokens below

    dwellSeconds       = 5       // how long to linger in each screen
    settleSeconds      = 2
    stepTimeoutSeconds = 60      // give up on a step after this long (logs a FAILED)

    quitWhenDone     = true      // close KSP when finished?
    quitDelaySeconds = 3

    kscSwitchTest    = false     // opt-in: also verify free KSCSwitcher switching (see below)
}
```

**Free-KSC-switch check (`kscSwitchTest = true`).** After the screen walk, the harness loads the
**Tracking Station** (the only scene where KSCSwitcher's UI and its `LastKSC` persistence module
live) and drives a real site switch — default **Cape Canaveral → Kourou**. It logs, under the
`[AXE][AutoTest][KSC]` prefix, three downstream checks: the live site changed
(`regexKSP.KSCSiteManager.lastSite`), a CommNet ground station is co-located at the new site (RA's
~56-station real-world network is fixed and needs no "home follow"), and `LastKSC.OnSave` serializes
`LastLaunchSite` — then a real `SaveGame`, so `saves/AXE_AutoTest/persistent.sfs` should contain
`LastLaunchSite = fr_kourou`. A clean run ends `RESULT … => PASS`. Switching from any *other* scene
sets the live site but does **not** persist (OnSave only fires where `LastKSC` is active), which is
why the check runs in the Tracking Station — the same place the player switches.

**Gameplay test (`gameplayTest = true` or `-axe-autotest-gameplay`).** Plays the 0.9.10 features from the Space Center
through the VAB into orbit: a program brings its pads, the Prototype Deep-Space Bus and its holds, RP-1's attitude and
2,500 m/s contracts, and our spin contract with real spin motors. Prints PASS/FAIL lines under `[AXE][AutoTest][PLAY]`
and ends with `RESULT`. It builds its own small craft and *places* it in orbit, so ascent and stage separation are not
covered. New or changed contracts need KSP started twice before the result counts.

**Late lines test (`-axe-autotest-late`).** The tier 13 solar arrays and the laser band of tier 15, from the Space Center
through the VAB into orbits around the Sun: every array is rated at the power its config says and makes at least
half of it in the sun, only the large rigid one folds back in, and a dish on the laser band sends ten times what the same dish sends on Ka. Same lines and same `RESULT` as the
gameplay test. Run one of the two at a time. Pictures of the open arrays land in `<KSP>/axe_autotest/`.

**Career load test (`-axe-autotest-career=<folder>`).** Loads an existing save instead of a new game and compares it with
its file: researched nodes, bought parts, money, craft, accepted contracts, programs, and the pads that started programs
bring. Lines under `[AXE][AutoTest][CAREER]`. **Give it a copy of a save, never the save itself:** the game writes to it.

After that it goes aboard the station with the most laboratories, and then to every ship that was saved with SystemHeat's half of its
reactor switched on: does the crew still have power, also at 100,000x?
With Background Thrust installed it then goes to the ship around the Sun with the most fuel and burns its ordinary rocket
engine at 10, 100 and 1,000 times speed: the mod changes every engine, not only the electric ones.
Then MechJeb flies a planned burn with "execute next node", as it does in every normal flight.

**Electric engine test (`-axe-autotest-electric`).** Needs the mod Background Thrust in GameData; the harness is written for the
Sol install but nothing in it depends on the planets. It builds a probe with an NSTAR ion engine, puts it around the Sun and
compares speed, propellant and power with the numbers of the engine, at 1x, 100x, 1,000x, 10,000x and 100,000x: with solar arrays, with a reactor,
2.5 AU from the Sun, through the nights of a low orbit, on a planned burn, with MechJeb holding the direction, without a radio
link, and after a visit to the Space Center. Then it switches "Electric engines push 100 times harder" on and off again. At the very
end it hangs three late nuclear engines in space without a radiator and logs when SystemHeat switches them off (`late engine:`, nothing
there passes or fails). About 15 minutes after the main menu. Same lines and same `RESULT` as the gameplay test.

**Live tests (`-axe-live`): start with these.** KSP starts once and stays open, and the tests are loaded into it while it runs. Each one is
short and starts straight from a save, so a test that was wrong is changed and run again within seconds, without a new start of KSP
and without the tests before it. Only a change to the mod itself needs a new start.

```powershell
dotnet build Source/AXE/AXE.csproj -c Release -p:AxeLive=true          # once: the mod with the host (AxeLiveHost.cs), never for a release
KSP_x64.exe -axe-live                                                  # waits in the main menu
dotnet build Source/AXE.Live/AXE.Live.csproj -c Release -p:Live=2      # the tests, with a new number each time
```

Then write the path of that `AXE.Live2.dll` and below it the names of the tests, one per line, into `<KSP>/axe_autotest/live/run.txt`.
`stop` in that file ends the running test, `quit` closes KSP. The tests are in `Source/AXE.Live/Live.cs` and share all helpers with the
long ones here. Each ends with `LIVE <name> PASS` or `LIVE <name> FAIL`, the whole order with `[LIVE] DONE`.
A new test should start from a save with the ship already where it is needed, use time warp wherever the time itself is not what is being
tested, and take no more than a minute or two.

**Screen tokens** (for `screens`, comma-separated, any order, repeats allowed):
`RND`, `MISSIONCONTROL`, `ADMINISTRATION`, `ASTRONAUTCOMPLEX`. Unknown tokens are skipped with a
warning. Examples: `screens = MISSIONCONTROL` (just contracts), `screens = RND, ASTRONAUTCOMPLEX, ADMINISTRATION`.

To turn it **off**, set `enabled = false` (the instance is then usable for normal play). `-axe-autotest`
on the command line, or `AXE_AUTOTEST=1` in the environment, force-enables regardless of the file.

## How to run

Deploy + build so the DLL is fresh, then launch KSP — it runs by itself:

```powershell
pwsh C:\git\ksp\RP-AXE\tools\deploy.ps1
$env:KSPRoot = "C:\git\ksp\Instance"; dotnet build C:\git\ksp\RP-AXE\Source\AXE\AXE.csproj -c Release
C:\git\ksp\Instance\KSP_x64.exe
```

## Reading the result

Everything logs to `Instance/KSP.log` under the `[AXE][AutoTest]` prefix. A clean run ends with:

```
[AXE][AutoTest] SUCCESS: visited N screen(s) [...]. Test sequence complete.
```

Any failure logs `[AXE][AutoTest] FAILED: <why>` and aborts (then still quits if `quitWhenDone`);
NREs / ContractConfigurator parse errors surface inline in the log right where they happen.

```powershell
Select-String -Path C:\git\ksp\Instance\KSP.log -Pattern '\[AXE\]\[AutoTest\]'
```

## How it works (KSP internals it relies on)

- New game: `MainMenu.CreateAndStartGame(saveName, gameMode)` — the same call the new-game dialog
  makes — after seeding the static `MainMenu.newGameParameters`. Bypasses the dialog (and thus
  Realism Overhaul's career gate), but flips RO's `_overrideCareer` too, defensively.
- Enter a facility: the **public** `SpaceCenterBuilding.EnterBuilding()` on the found building
  (`RnDBuilding` / `MissionControlBuilding` / `AdministrationFacility` / `AstronautComplexFacility`),
  with the building's private `OnClicked()` as a fallback.
- Open/closed detection + exit: each facility complex is an additive scene with a `*SceneDespawner`
  (`RDSceneDespawner`, `MCDespawner`, `ACSceneDespawner`, `AdministrationSceneDespawner`). Its
  presence means the screen is open; its `BtnExit()` leaves (same as the on-screen Exit button).
- Dwells use **unscaled** time, because facility screens / modal popups pause the game (timeScale 0)
  and `WaitForSeconds` would never advance. New-game popups are dismissed before each entry.
