# AXE_Name: Title in Mission Control

| | |
|---|---|
| Teaches | the one thing the player can do afterwards |
| When | which program, after which contract, required or optional |
| Mission | what the player builds and flies, in one or two sentences |
| How the game checks it | each condition, and the contract check that measures it |
| Can it go wrong unfairly? | staging, reloading, switching vessels, time warp |
| Reward | science / reputation / funds, and what that buys |
| Overlaps with | RP-1 contracts that ask for something close |

**Text the player reads** (goal, how to do it step by step, what they get):

> ...

**Flown:** not yet

## Skeleton

```
CONTRACT_TYPE
{
	name = AXE_Name
	group = SuborbRocketDev
	agent = Federation Aeronautique Internationale
	title = 
	description = <b>Program: Early Rocket Development<br>Type: <color=blue>Optional</color></b><br><br>
	synopsis = 
	completedMessage = 
	sortKey = 105

	cancellable = true
	declinable = false
	autoAccept = false
	minExpiry = 0
	maxExpiry = 0
	deadline = 0
	maxCompletions = 1
	maxSimultaneous = 1
	targetBody = HomeWorld()

	prestige = Trivial
	advanceFunds = 0
	rewardFunds = 0
	rewardScience = 0
	rewardReputation = 0
	failureFunds = 0
	failureReputation = 0

	REQUIREMENT
	{
		name = ProgramActive
		type = ProgramActive
		program = SuborbRocketDev
	}
	REQUIREMENT
	{
		name = CompleteContract
		type = CompleteContract
		contractType = KarmanLine
	}

	PARAMETER
	{
		name = VesselGroup
		type = VesselParameterGroup
		title = 
		// conditions go here
	}
}
```
