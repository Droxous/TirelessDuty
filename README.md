# Tireless Duty

A Dalamud plugin for FFXIV that queues for duties and plays them: with the game's NPCs, with an unrestricted party, with several of your own characters, or with real players through the Duty Finder. In between it looks after your gear and your bags.

> **New, and not tested in the running game yet.** The decisions behind it (paths, queue, list, party) have automatic tests. Everything that touches the game only compiles against the current Dalamud so far. Start with one dungeon in Duty Support and watch it.

## Install

Tireless Duty is part of [Aethervault](https://github.com/Droxous/Aethervault), together with Tireless, Tireless Navigation and JunkAway:

1. Type `/xlsettings` in the game chat and open the **Experimental** tab.
2. Under **Custom Plugin Repositories**, add this link, click **+**, then save:
   `https://raw.githubusercontent.com/Droxous/Aethervault/main/repo.json`
3. Type `/xlplugins`, search for **Tireless Duty** and install it.

## What it does

- **Queues** for dungeons, trials, raids, alliance raids, guildhests and roulettes. It checks what came up before it accepts: a duty or party setting you didn't ask for is declined. If you leave the queue yourself, it stops. Up to five duties on the list with real players are asked for at once, and whichever is ready first is played.
- **Uses the wait**: chores and a crafting list of Artisan in the queue. From your own runs it shows at what time of the day and with which role the queue is shortest.
- **Enters everything else too**: Duty Support, Trust, squadron missions, variant dungeons, the Hall of the Novice (every lesson, also the tactical ones), the Crucible of the Unbroken and the deep dungeons.
- **Watches the Party Finder** for a duty, and tells you when a party fits: by free slot, players, loot rule, item level or words in the comment. You join one with a click, never by itself. Names and comments of others are only shown.
- **Works through a list**, with a number of runs, a gearset and a route for each entry. *Leveling* always takes the dungeon that gave you the most experience for your time, or the best one for your level while you have no runs yet, if you like with all your jobs: together or one by one. *Add today's roulettes* puts every roulette on it that still has its bonus. A roulette can change to your best gearset with the role in need.
- **Has goals**: a level for a job, a number of tomestones or an item from a duty. It picks the duties, says about how long that takes, and stops when it is done. The *This week* page shows what is left of weekly tomestones, Wondrous Tails and the challenge log.
- **Dresses you for the next dungeon** while leveling: with better gear from your bags, and from vendors if you allow it, up to a limit of gil.
- **Tells how long it takes**, from your own runs before, and can start by itself at a time of the day. Duties with real players are left out then.
- **Stops when you want**: at a level or item level, after a time or a number of runs, with certain items or blue magic spells, when the rested bonus is used up, when this week's tomestones are earned, or when your bags are full. Then it can play a sound, log out, close the game, shut the computer down or start AutoRetainer.
- **Plays** depending on the duty and your role:

| | How |
|---|---|
| NPCs or unrestricted, with a path | leads along the path |
| Trial or raid without a path | walks to the boss and fights |
| Deep dungeon, alone or with your own party | fights until the passage opens, opens chests, uses pomanders, and goes down to the floor you want |
| Real party, any role but tank | follows the tank, also through doors, and opens coffers |
| Real party, tank in a dungeon with a path | leads, and waits for whoever falls behind, for the healer's mana and until everyone is alive. If you like, it pulls more while the healer copes |
| Real party, tank in a dungeon without a path | you walk, it fights |

- **Goes through deep dungeons**: the Palace of the Dead, Heaven-on-High, Eureka Orthos and Pilgrim's Traverse, ten floors after the other, with the save you choose. It stops when a save leads to other floors than you asked for, and when the game asks something it doesn't know. A save is only reset if you allow it, and only one it just took to the last floor itself, without a stop or a pause since. It never enters with a matched party.
- **Learns paths.** While it follows a party through a dungeon it has no path for, it writes the way down. You can also record one yourself.
- **Does chores** before, between and after runs: repairs (yourself or at a mender), better gear, coffers, materia, desynthesis, selling at a vendor by your JunkAway rules, Grand Company deliveries, Triple Triad cards, armoire and glamour dresser, retainers, food and potions, going home, and commands of other plugins such as `/junkaway desynth`.
- **Gets out of trouble**: it notices when it doesn't get anywhere, goes back a few steps, has the map rebuilt, and gives up with a reason instead of running against a wall. Where a path has no way on, it goes around or leaves out the step, and remembers what worked.
- **Learns from defeats**: it notes what defeated you and where, and the next time it rests before that place and is more careful there.
- **Checks itself**: the *Check* page tells what is missing, and a test run plays one dungeon and reports what worked.
- **Speaks** English, German, French, Spanish and Japanese. The translations haven't been checked by native speakers.
- **Opens what is locked**: it shows the quest that opens a duty, and lets Tireless do it.
- **Calls you** when somebody writes to you, and through your own Discord server when the list is done or you are needed. Names and messages aren't sent.
- **Keeps a history** of your runs, with times and experience for each duty, a log, and **profiles** of all settings, also one for each character.

## Several of your own characters

Each character runs in its own game with Tireless Duty. Under *Settings, Team* one of them leads, and the others come along: into the party, into the queue, and step by step along the leader's path. Everyone waits until all have done a step.

All of them need the same password. It isn't sent, but what follows isn't encrypted, so only use this on your own computer or in a network you trust. Other computers are let in only if you allow it.

## What it works with

| Plugin | For |
|---|---|
| **Tireless Navigation** | walking. Required |
| **Tireless** | runs its dungeons here without a change, as long as AutoDuty isn't switched on, and does the quests that open a duty |
| **Tireless Boss** | dodging, telling when it is safe to walk on, and what defeated you |
| **JunkAway** | tidying up between runs |
| **Tireless Shopper** | buying one of your shopping lists. With Knightshopper installed, that does it |
| BossMod or BossModReborn | dodging |
| Artisan | crafting in the queue |
| **Tireless Combat** | fighting |
| Wrath Combo or Rotation Solver | fighting, when Tireless Combat isn't installed |
| Avarice | knowing where the next attack wants you to stand |
| LazyLoot | rolling on the loot of a party |
| AutoRetainer | retainers, deliveries, multi mode |
| Lifestream | changing the character |
| Gearsetter | knowing better gear |
| GlamourLog | skipping duties whose glamour you have |
| Palantir | knowing where traps can be in deep dungeons |

## Paths

Tireless Duty comes without paths. It gets them from three places:

1. what it learned while following a party (switch them on under *Paths* after a look),
2. what you recorded,
3. the folder of an AutoDuty that you have or had installed. Leave AutoDuty on for a few minutes once, until it has downloaded them. They stay when you switch it off or remove it, and for Tireless it has to be off. The files are only read. Of the 315 in its current version, 314 consist only of steps that Tireless Duty knows. The other one is shown with the reason.

You can choose the path for each duty and job, and change it step by step in the editor. The next steps can be drawn into the world.

A path can only send commands for your own actions, a few gestures, and the plugins that move and fight. It can't write in the chat.

## Commands

`/tirelessduty` or `/td` opens the window. With one of these behind it, it does that right away:

| | |
|---|---|
| `start`, `stop`, `pause` | the list |
| `run sastasha unrestricted 5` | one duty. `support`, `trust`, `squadron`, `unrestricted` or `players`, and the number of runs |
| `run leveling trust 90` | the best dungeon each time, until that level |
| `run leveling all 90` | the same with all jobs |
| `run palace 51 100` | floors of a deep dungeon: `palace`, `heaven`, `orthos` or `pilgrim`, with the first and the last floor |
| `queue sastasha players` | only queues and accepts |
| `daily` | today's roulettes |
| `here` | plays the duty you are in |
| `skip` | leaves out the current step |
| `do repair` | a single chore. `do` alone lists them |
| `cards` | opens card packs, learns the cards and sells the others |
| `profile Default` | switches to a profile |
| `set LeaveDelay 10` | changes a setting, also in a macro. `set` alone lists them |
| `flag` | walks to the flag on the map |
| `target` | copies the number of your target, for a path |
| `overlay`, `board` | the small window (also `overlay lock` and `overlay plain`), the map of the Crucible |
| `check`, `check run` | the check, and a test run |
| `goals`, `week`, `duties`, `party`, `chores`, `paths`, `history`, `log`, `settings` | opens that page |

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

`duty` is a row of `ContentFinderCondition`. `mode` is 0 for Duty Support, 1 for real players (only if you allow that in the settings), 2 for an unrestricted party, 3 for Trust, 4 for a squadron, 5 for a variant dungeon, 6 for the Hall of the Novice, 7 for the Crucible and 8 for ten floors of a deep dungeon.

## Building

.NET 10 and a Dalamud in `DALAMUD_HOME` (or the usual place on Windows):

```
dotnet build -c Release
dotnet test TirelessDuty.Core.Tests
dotnet run --project tools/Texts
```

The last one says which texts have no translation in `TirelessDuty/Languages` yet. Those are shown in English.

`TirelessDuty.Core` knows nothing about the game, so it can be tested. `TirelessDuty` is the plugin. Whatever is merged into `main` becomes a release with the next version, and Aethervault offers it in the game within about an hour. For a bigger step, raise the version in `TirelessDuty.csproj`.
