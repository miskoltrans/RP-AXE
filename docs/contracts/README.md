# Contracts: RP-1's and ours

| Where | What | Who edits it |
|---|---|---|
| `GameData/RP-AXE/seed/Contracts/` | RP-1's contracts | nobody, a refresh overwrites it |
| `GameData/RP-AXE/design/Contracts/` | our changes to RP-1's contracts, as patches | us |
| `GameData/RP-AXE/design/Contracts/Axe/` | contracts we wrote, one file each, named `AXE_Something.cfg` | us |
| `manifest/contract-verdicts.tsv` | one line per RP-1 contract: what we decided and why | `tools/contracts.py accept` |
| `docs/contracts/AXE_Something.md` | the card for each contract we wrote | us |

Programs' "Begin" and "Conclude" contracts are separate (`design/Programs/`, see `docs/PROGRAMS.md`).

## The four verdicts

- **keep**: RP-1's contract as it is. Program money from `build_economy.py` does not count as a change.
- **adjust**: RP-1's contract plus at least one patch of ours.
- **replace**: RP-1's is switched off and one of ours takes its place. The note starts with the name of ours.
- **skip**: never offered, on purpose. The note says why.

`check` compares the verdict with what the configs really do. Mark a contract `keep` that nobody can ever get, or
patch one without updating its line, and it fails.

## After an RP-1 refresh

1. `python tools/contracts.py report` lists only what is new, changed or removed since each contract was last
   reviewed. **LOOK** marks the ones we had adjusted, replaced or skipped: read those first. `--full` shows every
   changed setting.
2. Decide the ones that clash with ours:
   `python tools/contracts.py accept NAME --verdict adjust --note "why"`.
3. `python tools/contracts.py accept --rest` keeps the current verdict for everything else (new contracts: keep).
4. `python tools/contracts.py check`, then `python tools/offline_test.py` (no KSP needed; the mission part reads the
   config of the last KSP start).

## Writing a contract of our own

1. Copy `_CARD.md` to `AXE_Something.md` and fill it in together. No config before the card is agreed.
2. Write `design/Contracts/Axe/AXE_Something.cfg` from the skeleton at the bottom of the card.
3. `python tools/contracts.py check`. It fails on a contract check, tech node, program, experiment, agency or group
   we do not have, on a contract that can never be offered, and on a missing card.
4. In KSP: start it **twice** (Contract Configurator only loads new contracts fully on the second start), then
   `check --cache ..\Instance\GameData\ModuleManager.ConfigCache`, then fly it once.

House rules, checked where a tool can:

- Offers never expire, and there is no deadline.
- Funds only once per contract. A repeatable contract never pays funds.
- "Optional" is not optional for completionists. Never make a contract the reward for skipping something.
- The text says what to do in our words: our tech node names, our part names, no RP-1 systems we cut.
- A contract that belongs to a program disappears when that program is concluded.
