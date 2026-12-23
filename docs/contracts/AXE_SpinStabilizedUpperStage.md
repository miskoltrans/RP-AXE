# AXE_SpinStabilizedUpperStage: Spin-Stabilized Upper Stage

| | |
|---|---|
| Teaches | aim, spin, separate, ignite: an upper stage needs no guidance if it spins |
| When | optional, after Karman Line, in either starting program |
| Mission | a guided first stage, then an unguided upper stage that gains 1,000 m/s above 100 km while spinning |
| How the game checks it | one check, `SpinBurn`: engine push along the flight path counts only while the active vessel is above 100 km, spins at 15 rpm or more about its line of thrust, and has nothing aboard that can steer it (`AxeAvionicsController.Level` is not Unlocked) |
| Can it go wrong unfairly? | The total belongs to one launch and is saved, so a quickload mid-burn keeps it and two half burns do not add up. Dipping under 15 rpm only pauses the count. The contracts window says why a burn is not counting. |
| Reward | 3 science, one tier 2 node. No money, no reputation. |
| Overlaps with | `DownrangeInSpaceIgnition` (RP-1 4.9, required, 2,500 m/s), which may be flown spinning. Ours comes first and is the easier practice. No exclusion tag, so one flight can complete both. |

**The spin rate.** 15 rpm (one turn in 4 seconds) is the pass mark, the text asks for 60. The check reads only the
rotation about the line of thrust, so a stage tumbling end over end does not count, and one that is not spinning reads
0 rpm. 15 is clearly above an accidental roll, and a gentle deliberate spin passes. It was 30 at first (lowered
2026-12-23).

**Text the player reads:** in the config. It walks through the four steps in order and names the parts as the VAB does.

**Why it exists:** a player asked why steering is locked so far up the tree, and suggested a contract that teaches the
trick instead of leaving players to find it (feedback on 0.9.8).

**Flown:** 2026-12-23, by the automatic test: in orbit, two small spin motors, 147 rpm, 1,000 m/s, paid 3 science.
Not yet from the ground: ascent and separation are still to fly by hand (`docs/PLAN-0.9.10.md`, step 6).
