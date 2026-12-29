# Testing

Four steps, decided by the owner on 26 December 2026:

1. **Outside the game.** Every change is tested with `tests/` before it goes into a build.
2. **The owner plays.** No test starts by itself then.
3. **Release candidate test**, in the game: only what is new or changed since the build that was installed before.
4. **Before publishing test**, in the game, before every upload: what came since the version that players have, and one of each kind of the rest (owner, 27 December 2026: "Focusing on additions and not basic solving"). The list is `s_Publish` in `src/Test/Order.cs`, with words that choose cases of a group, and changes with each version. The main parts run again with Traffic and Traffic Manager switched off.

To step 1 belongs `tests/short.sh`, which runs what is described below. `tests/stage.sh` is a part of it: it runs the player's real tool and panel on a stand-in for the game (`tests/Stage/`), with a made-up city, mouse and keys. Without arguments it repeats the faults that were found that way. With a seed, seconds and a roughness of the land somebody clicks, pulls and undoes by chance, and after each change it checks that the interchange comes to rest, keeps what is locked, and comes back with Undo. It knows nothing of what the game itself refuses, digs or draws.

Before a change of the tool or the solver is merged, `tests/replay.sh <commit before> <commit after> <pull-*.json ...>` repeats pulls that were recorded in the game (`src/Test/Reel.cs`) with both, side by side, and lists each pull that is red now and fitted before, that keeps the player waiting longer, stands still longer, jumps further or ends further from the mouse. What looks worse is repeated twice first, and the middle run counts, because one pull varies from run to run. Every other change is recorded as well (`change-*.json`: sliders, check boxes, squares, turning, level arrows, the kind of a ramp) and is repeated in the same way, at the same times as then. The recordings hold the land of somebody's city, so they stay out of this repository.

## What runs by default outside the game

The owner, 29 December 2026: "we cannot have a test taking 8 hours. find out what tests have found real errors and then omit the amount of the other tests", and outside the game at most a quarter of the time of that day, in the game at most half of it. The long run for 0.2.0 took about 8.5 hours on the owner's computer, the test in the game 53 minutes.

- **For each change:** `tests/short.sh <results>`. The interface tests, all stage checks, and road ends and big pulls of three types.
- **Before publishing:** `tests/short.sh <results> <commit before> <folder with recordings>`. All that, 62 sessions of fast pulls, the solver, and each recorded pull once in both builds.

On the owner's computer, 16 at once with the game closed, the first takes 11 minutes and the second 36 (29 December 2026).

It ends with a `summary.txt`: `WRONG` failed twice, the second time by itself. `BUSY` failed only beside others. That is not a pass: on 29 December 2026 such a check turned out to be a real fault on slow computers, where a ramp lost what Shift had changed.

What each group had found by then:

| Group | Time in the long run | Real errors | Now |
|---|---|---|---|
| Interface (`tests/api.sh`) | 11 to 15 min | 9 on five builds: road ends 140 m off, flips, bends, short legs, right turns that change | 1,331 of 1,704 tests. `tests/Api/Short.cs` leaves out the slowest, which never found anything, and in groups that never did all but nine types |
| Stage checks | 23 min one by one | 4 new ones, and each check stands for a fault that was found before | all, but at once; five that fail beside others come after the rest |
| Road ends and big pulls (`bows`) | 9 min of work | ends 342 and 70 m off after turning on hills, an interchange that vanished | Turbine, Cloverleaf and Stack, flat and on hills |
| Recorded pulls (`tests/replay.sh`) | about 45 min for 3 rounds | the most of all, in nearly every build | before publishing, one round; only what looks worse is repeated |
| Fast sessions (`stage.sh flicks`, `sideways`) | 57 to 66 min for 525, 3 hours of repeats | the memory that ran full, red shapes, arms that cross, other ends moving along | 62 of the 525: those that found something grave, and each type twice (`tests/Stage/sessions.txt`). Only grave marks are repeated, once. Another road end that comes along, and ramps left unequal by a plain change, are wrong since 29 December; the rest is shown with its worst case (`tests/marks.py`) |
| Solver (`tests/run.sh`) | 1 to 7 min | none in the mod | before publishing, because everything rests on it |
| The same steps in two builds | 70 min | 1, which a stage check covers since | not by default |
| Shift with a busy computer, 60 times | 23 min | 1 | the checks run once a few at once; `BUSY` shows it |
| Repeats on a quiet computer, hard cases | about 75 min | none that others had not found | no |
| `stage.sh hover`, `aside` | 67 min of work | they only give numbers | only for work on sizes |

What is left out stays in the repository. When a part of the mod is rebuilt, run all tests of that part, with words from their names: `tests/api.sh "tool: arrows"`. A group that finds something real comes back into the list, and a new fault gets a check that is as small as possible.

In the game, `s_Publish` keeps 85 of the 155 cases and takes in four new ones, takes pictures only of what is wrong, and goes through seven types in place of all where one case takes every tile. Added up from the measured seconds that is about 23 minutes; it has not run like that yet.

The rest of this page is about steps 3 and 4.

## What is new in a build

Whoever adds or changes something that shows in the game adds a line to `src/Test/new.json`. It lies beside the DLL as `selftest-new.json`, and the release candidate test runs only the cases that it names, after one plain diamond. After an install, `since` becomes that build and `new` is emptied.

```json
{
  "since": "aed92e7",
  "new": [
    { "what": "Cloverleaf with C-D roads", "types": ["Cloverleaf with C-D roads"] },
    { "what": "Arrows with a sign below", "run": ["shaping"], "only": ["arrows"] }
  ]
}
```

`what` is shown to the player. `types` takes a new or changed type through empty land, roads that are there, a hill, other angles, and its points and arrows. `run` names groups (see below) and `only` words in the names of their cases. `cases` takes single cases by their whole names, as `results.jsonl` gives them ("flip / Trumpet"), to run again only what failed before. `tests/api.sh "game test"` says when a group or a type does not exist.

## The test in the game

The tests in `tests/` run outside the game with a made-up city. Whether the game takes a plan, and whether the player's tool does what it should there, only the game can say. For that the mod can test itself: a script opens a new city, moves a pointer of its own through the player's tool, compares what comes of it with the plan, and takes pictures. Nobody has to touch the mouse.

**Written on 26 December 2026. A first version has run in the game on that day**: loading a city, pointing, clicking, building, the panels and the pictures work. Four things came of it, and those have not run there yet:

- The map has no field that is flat enough, so the test makes its own one flat (`TestSystem.Flatten`). On hilly land the game refuses roads for the land's sake, and that says nothing about the mod. The group `hill` has a place of its own, away from roads and power lines: on 2026-12-26 a pylon stood in the way of one leg, and the game refused 21 of 25 types for it.
- Where two roads go on in one line the game makes no lanes in the node, because they would have no length. The lanes of the two roads meet at one path node there, and `RulesSystem.Ways` in `Peek.cs` reads that too.
- A line at the top of the screen says which part of the test is running, how many cases are done, about how long it still takes, and that End stops it (`Banner.cs`, `Progress.cs`). It takes no clicks and is hidden while a picture is taken.
- The camera stands as far away as the size of each interchange needs, with all of it in the part of the screen that no panel covers (`Lens.cs`).

## The build

```bash
dotnet build -c Release -p:GameTest=true -p:ManagedPath="<the game's Managed folder>"
```

To compare solvers in the game, run `python3 tests/older.py` before that build. It takes the solvers of 0.1.0 (81da12c) and of the evening of 26 December 2026 (bc7f7134) from the history into `src/Test/Older/`, which git ignores, and the tuning window gets a row **Solver** with three buttons. Without the script the build is the same, only without that row. The older ones answer the player's own plans and pulls; the marks on the sliders and the automatic test use today's solver. `src/Test/Older.cs` translates between them and says in the window what an older one doesn't know. The game always starts with today's.

Without `GameTest` nothing of `src/Test/` is compiled, and **a build that others get never has it**. What stays in every build is `InterchangeTool.hand`, which is null there. With `GameTest` the mod still behaves as usual until there is an order.

## The two buttons

A build with `GameTest` has two more buttons on the mod's page in the game's options, below **Developer tools**, which is off by default. Each has the time it takes in its name: **Release candidate test**, which is off while nothing is listed as new, and **Before publishing test**. Both ask first, and the question begins with which test it is, the full or the short one, and how long it takes. When Traffic or Traffic Manager was switched on while the game was running, the test asks for a restart and does not start. When a city is open it is saved under a new name ("... before test ..."), and when that fails nothing starts. The test runs on a new city, and at the end the game goes back to the main menu and says what came of it. For the part without the traffic mods, switch off Traffic and Traffic Manager in the playset, start the game again and press **Before publishing test** once more: with both gone it runs only the main groups. The message at the end of the long part says so. Nothing is left behind that changes the next start of the game. A file `selftest-folder.txt` beside `Instachange.dll` can name the folder for the results. The times come from the first run on the owner's computer, about 72 minutes for everything.

An order, below, does the same without a hand and can run only a part.

With the box **Tuning window** (on at first) a small window stands beside the map while the tool is in the hand (`src/Mod/Tuning.cs`, `src/UI/tune.js`; owner, 27 December 2026). Players have it too, because the owner wants that "some people might wanna play around with settings". While **Developer tools** is off the usual values count, and what was set comes back with it. It sets the numbers and switches of `src/Tool/Calm.cs`, which decide how pulling feels, and a change counts from the next step of the mouse. On top stand the time of the last answer, how far the shape is behind the mouse, the largest jump of the last pull, and how long the last change took after it was let go, until it could be built. **Usual values** puts everything back, **Copy values** puts all of them on the clipboard in one line. The window moves by its title, and its cross takes the tick away. Each change is written to the log when a slider is let go, and is kept with the settings. An automatic test runs with the usual values. Not seen in the game yet: do the sliders follow the mouse, does the map stay still under the window, and are the values back after a restart?

Such a build also writes one line that begins with `Wait:` to the log for each pull, slider, level arrow and switch of a ramp's kind (`src/Test/Waits.cs`; owner, 27 December 2026: "we need more in game data"): what was changed, how far and how quickly the mouse went, the first change, the longest standstill, the time after letting go with the parts of the solver and of the game, how much is missing, the largest jump, the frames a second and the values of `Calm` that are not the usual ones. No line says where on the map it was. The owner's limit is one second after letting go, better half a second, measured with these lines and not only outside the game. Not seen in the game yet.

Each pull, and each other change of a placed interchange (`change-*.json`, with what was set at which time), is also kept in a file of about 40 KB, `ModsData/Instachange/pulls` in the game's user folder, the newest 200 of each (`src/Test/Reel.cs`). One that had not come to rest before the next change is kept too. In a pull's file: the way of the mouse, each question to the solver, each shape that was drawn, the player's settings and the heights of the land. It is written after the pull, a few rows of the land in each frame. `Sim.dll reel <files>` (`tests/trial`) asks the same questions again and moves the mouse in the same way, so two solvers can be compared on what was really played. Pulls of an interchange that joins roads of the city, of single ramps and of road ends are kept but can't be replayed yet. The files hold the player's land: **never put one into the repository**. Not seen in the game yet.

A shape that the game refuses is kept there too, as `refused-*.json`, whatever was changed before: a slider, the angle, a bend, the elevation, a level arrow or a pull. The file holds the last question, the settings, the roads as they were laid, each error that the game marked and each road or thing that it holds for wrong, of the plan or of the city, and the heights of the land. At most five wait at a time while their land is read, and nothing is kept while an automatic test runs. The same rule holds: never into the repository. Not seen in the game yet.

## An order

A file `selftest.json` beside `Instachange.dll`. The mod reads it in the main menu and deletes it at once, so the next start of the game is a normal one.

```json
{
  "name": "with the traffic mods",
  "run": ["first", "types"],
  "only": [],
  "results": "Z:\\home\\me\\instachange-tests",
  "mine": false,
  "quit": true
}
```

| | |
|---|---|
| `run` | the groups, in this order |
| `only` | only cases with one of these words in the name of the group or the case; empty for all |
| `results` | the folder for the results. Without it, or when it can't be written: `ModsData/Instachange/tests` in the game's user folder |
| `mine` | waits until the player loads a city, in place of a new one on the map Plains. Only for the group `my city` |
| `quit` | closes the game at the end |

Never start the game with `--disablePdxSdk`, also not through its `runOnce.txt`: the game itself then crashes while it starts, in its editor panels, before any mod is loaded (seen on 26 December 2026).

The End key stops a test. What was found up to then is kept. The button "Next test" beside the progress line leaves out the case that runs, goes on with the next one, and the results say so.

## The groups

| Group | What it does |
|---|---|
| `first` | places a diamond, builds it, compares, takes it away. The panels, and whether what they send arrives. Frames while the preview follows the pointer |
| `types` | every tile on empty land: preview, click, compare, picture |
| `roads there` | the same on highways, straight and bent, where two highways cross on two levels or on one, where a road crosses on the same level, on a two-way highway, on an avenue; single points on a bent highway on a slope, and with a six-lane road at 70 to 110 degrees |
| `spokes` | roundabouts and the Pinavia with three, five and six roads, and where three or five highways meet on one level |
| `flip` | places types of every sort, flips them with the button, builds and compares; flipped twice it is as it was |
| `options` | settings that give other roads: ramps with two lanes, roundabouts on one or both sides, a corner without a loop, a lane that ends at an exit, longer entry lanes, and two diamonds that share one extra lane |
| `other kinds` | Ctrl and a click on the points of ramps |
| `ramps` | pulls ramps and moves them as a whole, on some types, builds and compares; brought back, a ramp is as it was |
| `joined ends` | with the option on, ends 20 m apart join when it is placed, with it off they don't; pulls the end of a new road to the open end of another one: a road, a highway, one with other lanes and a two-way one. It has to join, stay through a small pull, come loose with a firm one and join again, and then it is built |
| `undo` | takes back seven changes to one that is placed, two of them squares of the panel, then builds nine on empty land, on roads that are there, also on two-way ones that stay one road, and in a ditch, takes each back, and compares roads, bridges, trees, land and money with before |
| `tight` | with "Allow tight bends" on, every type as small as its slider goes: the game takes it, builds it, compare |
| `ditches` | clicks the arrows until a road lies in a ditch, then on raised land, builds, and measures the land. After each case the land is put back (`Land.cs`) |
| `does not fit` | sizes that can't fit: the nearest plan is shown, the game marks it, and a click builds nothing |
| `shaping` | for some types: what lights up, every kind of point dragged both ways and whether the interchange comes along, one ramp alone, a road end pulled to the side, which bends that side and leaves the other ends where they are (also with performance rendering), the points of its bend, the arrows, the sliders at their marks, size and bends, and one built when it is shaped |
| `lanes`, `angles`, `hill` | only the preview: every number of lanes, the range of angles, a slope |
| `clean-up` | builds a diamond without rules, cleans up, and compares with the rules of a new one: the save before anything changes, one interchange and the whole city. The question is answered without its window, which no script could close |
| `saved` | saves two interchanges, loads them and compares again |
| `paint` | trials for painting roads by itself, only when it is asked for, not a part of the test before publishing: every painted line of the game with its name and width; stripes by day, at night, in rain and snow, and from far; on a bridge; one lane moved by a metre, saved without it, loaded, moved again; the game's lines hidden, ours in their place, and back; 5,000 pieces and the frames; the game's arrows hidden at a crossing of two avenues, whose zebra crossings have to stay; a word of short pieces, and what the pictures of the game's lines show. Whether cars and trailers follow a moved lane has to be looked at, the test city has no traffic. Then the paint switched off, as players get it: nothing of ours may be on a road. Last, the whole paint, with the switch turned on for the test: an interchange that is built and painted by itself in each region, saved, and given back to the game |
| `road ends` | what bends: big fast pulls of each kind of point to 900 and 1,500 m and back, without letting go and let go there, also of one that is red; the ends of both roads to the side with Curve, the middle point and its slider, Straight, one end alone with Shift, highways that end right after the last ramp and are built like that, one curve with a plain pull and an S with Shift, a bent end that joins a highway, turning with the right button before and after placing and with the slider, and three curved ones built, compared and taken back. The other ends have to stay, no road turns, ramps go along on that side, ramps of a kind stay alike, it is there within a second, and Undo brings all back. What to do and what has to come of it is in `src/Test/Bows.cs`, and `tests/stage.sh bows` does the very same outside the game |
| `editing` | chains of changes to one interchange, as a player makes them: pulls with and without Shift, arrows, sliders, squares, Undo and others, 14 one after the other and in a long session 50, on flat and on uneven land. Nothing is set back in between, and the chain goes on after a change that does not fit. After each change: it comes to rest in time, a pull has not turned it red, only Shift made one ramp different, locked sizes hold, and Undo knows the change. At the end it is built, or all is taken back and has to be as at the beginning. Then squares that are clicked before the interchange is placed and keep their shape over a hill. The changes come from a number (`src/Test/Edits.cs`), and `tests/stage.sh chains Turbine 1` makes the same chain outside the game |
| `symmetry` | for every type: a plain pull at one ramp moves all of its kind, with Shift only that one goes, and a plain pull after that moves all again |
| `waits` | on eight types: points and road ends pulled quickly, level arrows and sliders. The time from letting go until it can be built may be one second at most, measured as in the `Wait:` lines of the log. A road end of a red interchange is pulled too, and the first change has to come within half a second |
| `outer ramps` | the right turns pulled in as far as they go: they don't jump back out, the interchange doesn't grow, and it is built and compared |
| `presets` | every square of the grid: it fits, it alone is lit, the first shape that comes is the one that stays and is there within five seconds, a grey one does nothing, one Undo brings back what was set by hand, and the last one of each type is built |
| `elevation` | the whole interchange raised and lowered by a step: every road and point goes along, one Undo takes it back, a pull keeps the height. The keys Page Up and Page Down need a hand |
| `one undo` | each kind of change once, with the shape of before after one Undo |
| `cross` | whether the cross at the pointer has an arm for each leg, on free land and on a highway |
| `panel` | whether window, tabs and buttons stay in place for every type in Simple and Advanced, a click on both tabs as far as a script can click, and that nothing is painted with the switch as it is at first |
| `without the traffic mods` | Instachange is told that Traffic and Traffic Manager are not there, so it sets the game's own rules: built, compared, taken back. The two mods still run and get nothing, so a start of the game without them is still the last word |
| `my city` | the clean-up of a whole city that the player has loaded |

**Memory** is watched during each case. A line for each stands in `memory.txt` beside the results. When one case takes 3 GB more, the test stops and says which one it was, and at the end the game may not hold 1 GB more than after the first group.

**Compared after building:** each node stands where it was planned, each end can be reached by lanes from each other one as in the plan, lights are where they should be, and at each junction no wanted turn is missing and no other is open.

Every pull in any group also looks whether the lines at the mouse are there and lie on the road once both rest.

**The build with `GameTest` and the one that players get** come from the same code. Read back from both DLLs on 27 December 2026, the classes of the solver, the shapes and the rules are the same, and the tool only has more in it: a pointer moved by a script, `Wait:` lines, recorded pulls, the buttons of the tests and the solver switch. So what this test finds counts for both, and the package for players needs only a look by hand: it loads, one interchange is placed, built and taken back, and the page in the options has no developer tools.

## The results

A folder for each run: `summary.txt` with what failed first, `results.jsonl` with every check (written at once, so it can be read while the test runs), the pictures, and a copy of `Instachange.log`.

Before each picture the test looks for an open window of the game or another mod, and names it as a `look`. It does not close it.

`FAIL` is a fault. `look` needs a person or the picture: a slider at its mark where the game says no, a pointer that finds another point at the same place, a slope.

## What it leaves alone

It never loads a city of the player, except the one the player opens for `my city`, and never writes to that one's save: the clean-up saves under a new name first. While it runs there is no autosave. `clean-up`, `saved` and `my city` leave saves of their own behind, which can be deleted.

**Results can hold land and city names. They never go into this repository.**

## The tab beside other mods

A mod in the local folder loads before those from Paradox Mods, so there the tab is added before other mods add theirs. In 0.1.0 it was missing for players with ExtraLib, and no local build showed that. With an empty file `late-tab.txt` beside the DLL, a build with GameTest adds the tab only once a category of another mod is there, or after a minute. The log then says how long it waited, how many such categories there were, and whether the tab is listed. Outside the game the stage check "the tab stands in the road menu" does the same.

## What it can't see

- The real mouse: whether a point is easy to grab, Shift with the game's own keys, turning with the right button.
- The tab and the panel in the road menu, clicked by hand.
- Whether shapes look right, and whether it feels smooth.
- Whether cars and lights do well over time. The test stands still.

## Beside other mods' tool options

Switch on Extra Detailing Tools without ExtraLib, which it needs. Its rows in the game's tool options then fail. With our tool and with a normal road the interface has to stay: only the game's tool options go, our panel stands alone (`Guard` in `src/UI/Instachange.mjs`), and UI.log names the error.
