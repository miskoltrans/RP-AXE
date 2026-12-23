# AXE contract types — triage & status (M2)

RP-1's contracts reference custom ContractConfigurator types from `CC_RP0.dll` (which we don't
ship). We register the same names in `AXE.dll` (CC discovers factories by class name minus the
`Factory`/`Requirement` suffix). Per project direction: real logic where it's cheap and meaningful
for the early game; stock-simple where RP-1's version was fancy; always-pass no-ops for checks tied
to removed systems or low value; `ProgramActive` always-true until the M4 program switcher.

Counts are actual failures from the M1 `KSP.log`.

| Type | Kind | Uses | Status | Notes |
|---|---|---|---|---|
| `ProgramActive` | requirement | 368 | **real** (M4) | Met while every named program is in `AxeProgramHandler._active`. Used by **member** contracts, so concluding a program stops its own missions being offered. Defaults `checkOnActiveContract = false` (diverges from RP-1) so conclusion cannot fail in-flight contracts. |
| `ProgramConcluded` | requirement | 32 | **real** (AXE-only) | Met once every named program has been *closed out*. Used by the **charter** contracts (`AXE_Begin_*`) as the successor gate. Not an RP-1 type — it exists because gating a successor on the predecessor being *active* let the one-way `Conclude()` permanently withdraw `maxCompletions = 1` charters (16 of 35 programs could brick a branch). Monotonic, so nothing can be stranded. |
| `RP1CollectScience` | param | 63 | **real** | Polls `ScienceSubject.science / scienceCap` like RP-1; honours `experiment`/`subject`, `situation`/`location`, `biome`, `fractionComplete`, `fractionCompleteBiome`, `minSubjectsToComplete`. **Must poll:** Kerbalism writes `RnDSubject.science` directly and fires `OnScienceRecieved` only at 100%, so the old event-driven version ignored `fractionComplete` and stalled forever below a full subject. |
| `RP1ReturnHome` | param | 74 | **real (simplified)** | Landed/splashed on home body. Dropped RP-1's maxSpeed/facility nuance. |
| `DownrangeDistance` | param | 10 | **real** | Great-circle distance flown from lift-off point. |
| `ReachMach` | param | 1 | **real** | `vessel.mach > mach`. |
| `AcceptContractBehaviour` | behaviour | 2 | **real** | Auto-accepts named contract on a lifecycle event. |
| `HorizontalLanding` | param | 19 | **real** | RP-1 4.9's version: descent angle over the last 5 s before touchdown, a bounce keeps the result, a go-around drops it. |
| `HoldAttitude` | param | 7 | **real** | Heading / pitch / roll within 5°, same maths as MechJeb's Surface Info. Ported from RP-1 4.9. |
| `DeltaVExpended` | param | 2 | **real** | Thrust / mass integrated in flight; the running total survives a quickload and starts again with each launch (AXE). Ported from RP-1 4.9. |
| `SpinBurn` | param | 1 | **real** (AXE-only) | Speed gained above an altitude while spinning about the thrust line with nothing aboard that can steer. For `AXE_SpinStabilizedUpperStage`. Says why it is not counting. |
| `AvionicsCheck` | param | 12 | **real** | Met while AXE's avionics control lock is off; the continuous variant fails for good once control was lost. |
| `VesselBuiltAt` | param | 27 | no-op | KCT removed; RP-1's also auto-passed without it. |
| `RP1Rendezvous` | param | 3 | no-op | Revisit: real proximity check (drop KCT "different-launch"). |
| `RP1NoDocking` | param | 1 | no-op | Revisit. |
| `ImpactCB` | param | 2 | no-op | Iconic (lunar impact); revisit to make real. |
| `RP1HasSamples` | param | 2 | no-op | Kerbalism sample check; revisit. |
| `RP1HasExperiment` | param | 2 | no-op | Kerbalism experiment check; revisit. |

Implementation: `Source/AXE/Contracts/` — `AxeAlwaysComplete.cs` (shared no-op), `NoOpFactories.cs`,
`ReachMach.cs`, `ReturnHome.cs`, `DownrangeDistance.cs`, `CollectScience.cs`, `ProgramActive.cs`,
`ProgramConcluded.cs`, `AcceptContract.cs`.

## Known M2 leftovers
- **Duplicate contract names:** ✅ resolved — `design/Contracts/DedupeContracts.cfg` deletes the
  redundant copy of `FirstTundraSat` (keeps `TargetedSats`) and `landingTriton` (keeps
  `NeptuneMoonLandings`), matched by `group`. (Confirm with the M2 in-game validation.)
- **Expression functions** (still deferred) `RP1CommsPayload()` / `RP1WeatherPayload()` (RP0 `ContractGUI`): used by
  3 advanced "Commercial Applications 2" contracts; those will fail to parse until we stub the
  functions. Out of MVP scope.
- No-op upgrades: promote `ImpactCB`, `RP1Rendezvous`, `HorizontalLanding`, Kerbalism sample/experiment
  to real checks in a later polish pass.
