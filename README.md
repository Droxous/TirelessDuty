# Tireless Duty

A Dalamud plugin for FFXIV that queues for duties and plays them: with Duty Support, with an unrestricted party, or with real players through the Duty Finder.

> **New, and not tested in the running game yet.** The decisions behind it (paths, queue, list, party) have automatic tests. Everything that touches the game only compiles against the current Dalamud so far. Start with one dungeon in Duty Support and watch it.

## What it does

- **Queues** for dungeons, trials, raids, alliance raids, guildhests and roulettes. It checks what came up before it accepts: a duty or party setting you didn't ask for is declined. If you leave the queue yourself, it stops.
- **Works through a list**, with a number of runs for each entry, or over and over until a level, a time or a number of runs. *Add today's roulettes* puts every roulette on it that still has its bonus.
- **Plays** depending on the duty and your role:

| | How |
|---|---|
| Duty Support or unrestricted, with a path | leads along the path |
| Trial or raid without a path | walks to the boss and fights |
| Real party, any role but tank | follows the tank, also through doors, and opens coffers |
| Real party, tank in a dungeon with a path | leads, and waits for whoever falls behind |
| Real party, tank in a dungeon without a path | you walk, it fights |

- **Learns paths.** While it follows a party through a dungeon it has no path for, it writes the way down. You can also record one yourself.
- **Tidies up between runs**: repairs your gear with Dark Matter and sends commands to your other plugins, such as `/junkaway desynth`.

## What it works with

| Plugin | For |
|---|---|
| **Tireless Navigation** | walking. Required |
| **Tireless** | runs its dungeons here without a change, as long as AutoDuty isn't installed |
| **JunkAway** | tidying up between runs |
| BossMod or BossModReborn | dodging |
| Wrath Combo or Rotation Solver | fighting |

## Paths

Tireless Duty comes without paths. It gets them from three places:

1. what it learned while following a party (switch them on under *Paths* after a look),
2. what you recorded,
3. the folder of an AutoDuty that you have or had installed. The files are only read. Of the 315 in its current version, 281 consist only of steps that Tireless Duty knows. The rest need something that isn't supported here and are shown with the reason.

A path can only send commands for your own actions, a few gestures, and the plugins that move and fight. It can't write in the chat.

## Commands

`/tirelessduty` or `/td` opens the window. With `start`, `here`, `stop`, `daily`, `paths` or `settings` behind it, it does that right away. `here` plays the duty you are in.

## Not there yet

Trust, squadrons, variant and criterion dungeons, the Masked Carnivale and the Hall of the Novice. Repairs at a mender, materia, and switching gear sets between runs. Rolling on loot is up to you.

## Before you use it with real players

Automation is against the terms of FFXIV, and accounts have been banned for it. With NPCs nobody else is affected. In a real party other people notice, and can report you. Stay at the keyboard, take over when it does something odd, and don't use it for high-end duties with strangers: it refuses to queue for those without a full party of your own.

## For other plugins

| Call | Meaning |
|---|---|
| `TirelessDuty.ApiVersion` → `int` | 1 |
| `TirelessDuty.IsRunning` → `bool` | something is running |
| `TirelessDuty.GetStatus` → `string` | what it does now |
| `TirelessDuty.HasPath(uint territory)` → `bool` | there is a path that is switched on |
| `TirelessDuty.GetProblem(uint duty, int mode)` → `string` | why it can't be started, or empty |
| `TirelessDuty.Run(uint duty, int mode, int runs)` → `string` | starts it. Why it can't, or empty |
| `TirelessDuty.Stop()` | stops |

`duty` is a row of `ContentFinderCondition`. `mode` is 0 for Duty Support, 1 for real players (only if you allow that in the settings) and 2 for an unrestricted party.

## Building

.NET 10 and a Dalamud in `DALAMUD_HOME` (or the usual place on Windows):

```
dotnet build -c Release
dotnet test TirelessDuty.Core.Tests
```

`TirelessDuty.Core` knows nothing about the game, so it can be tested. `TirelessDuty` is the plugin. A tag such as `v0.1.0` builds a release with `latest.zip` and `repo.json`.
