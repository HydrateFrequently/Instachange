# The interface for Subcontractor

**Status: agreed and built on 25 December 2026, in `src/Api/` and `src/Mod/`. Tested outside the game with a made-up city, not in the game yet.** [Subcontractor](https://github.com/HydrateFrequently/Subcontractor) 0.5.0 waits for it: its solver is out and its side of this interface is written (`src/Instachange.cs`), on the branch `claude/project-thread-eryvu8`.

Subcontractor is a mod with an AI agent that builds in a player's city. Until now it had this solver inside. The owner has decided:

- The solver leaves Subcontractor and lives only here.
- **Subcontractor doesn't work without Instachange.** It is a required dependency.
- Instachange is the preferred way to build interchanges, between two highways and between a highway and a road, for every AI model. Three of Subcontractor's tools use it: `solve_interchange` for one interchange, `place_interchange` for one on an existing highway, and `build_network` for each junction of a network.

## Who does what

**Instachange works out the interchange and returns finished roads as data. Subcontractor shows, builds and undoes them itself.**

| Instachange | Subcontractor |
|---|---|
| reads the place from the city | asks the question for its agent |
| solves | shows the game's preview, while searching and after |
| turns the plan into roads with road types, joined to the highways that are there | asks the player before old highway is replaced |
| says why nothing fits | checks price, permissions and the selected area; builds; sets the lights; undoes |

Subcontractor keeps the second column because its other road tools need the same code, and because the player has *one* undo list there. It also avoids two mods competing for the game's single tool slot.

So **Subcontractor doesn't wait for Instachange's own preview, build and undo.** The tool for players needs those later.

## The calls

One public static class, `Instachange.Api`, in an assembly named `Instachange`. It uses only .NET's own types, because Subcontractor finds it while the game runs and isn't compiled against it.

```csharp
namespace Instachange
{
    public static class Api
    {
        public static int Version => 1;
        public static string Describe(string type);   // JSON. type: a word in a type's name, or null
        public static Task<string> Solve(string question, Action<string> better, CancellationToken stop);   // JSON in and out
    }
}
```

### Rules

1. **Any thread may call `Solve`.** Reading the city happens on the game's main thread, in a system of Instachange's own. So nobody may *block* the main thread while waiting for the task: that would hang the game. Await it.
2. **`better`** is called from another thread, each time the search finds a better plan. It gets an answer with that one plan, already joined to the roads in the city.
3. **`stop` and the time limit are not errors.** The answer then holds the best plans so far. The limit is `seconds` in the question, 40 by default. Answer within 3 seconds of `stop`: Subcontractor doesn't wait longer. It also calls `stop` itself 60 seconds after the limit.
4. **The task never fails.** A wrong question, a refusal and a fault of the solver all come back as an answer.
5. **Up to five plans:** the best of each type first, then the second choices. Subcontractor tries them in the game in that order until one is accepted. Each plan stands alone, so building after a preview needs no second search.
6. **All problems of a question come in one answer.** Names it doesn't know are refused by name, not ignored. That includes a size that belongs to another type. Only what depends on something else that is wrong comes later: whether two highways cross, for example, once both were found.
7. **`Version` goes up only when something changes its meaning or goes away.** New names in questions and answers don't raise it. Subcontractor treats a version it doesn't know like a missing mod, so raising it stops every player's Subcontractor until both are updated.
8. **One search at a time.** A second call waits, because one search already uses half of the processors. The wait doesn't count towards `seconds`. `stop` also ends a call that is still waiting; it then answers `stopped` with no plans.

### The question

JSON. `junction`, a place and the directions of new roads are needed. The names are those of today's tool `solve_interchange`.

| Name | Meaning | Default |
|---|---|---|
| `junction` | `highway_crosses`, `highway_ends`, `road_crosses`, [`roads_meet`](#three-to-eight-roads-that-meet) or [`highway_climbs`](#a-highway-that-winds-down) | needed |
| `highway`, `t` | an existing highway: segment id, and the position 0 to 1 on it where the middle should be. For `road_crosses` also an [avenue](#avenues-and-new-two-way-roads) | `t` 0.5 |
| `second_highway` | id of an existing highway that crosses it; only for `highway_crosses` | |
| `at`, `heading_deg` | instead of `highway`: `[x, z]`, and the compass direction of a new one (0 north, 90 east) | needed without `highway`; a leg can give the direction |
| `second_heading_deg` | direction of the second road seen from the crossing. For `highway_ends`: the side it comes from | needed without `second_highway`, unless a leg gives it |
| `bend_radius`, `second_bend_radius` | metres, for new highways. Above 0 bends left, below 0 right, at least 150. Seen from the crossing outwards for a highway that ends there. Ignored for an existing highway | straight |
| `bend_behind_radius`, `second_bend_behind_radius` | the same for the part behind the crossing alone, seen along the road like the other. With another sign than the rest the road is an S; 0 keeps that part straight. Ignored for a highway that ends there | as the rest |
| `ramps_follow` | for new highways and roads with one of the bends above. True: the interchange is laid as beside a straight road and then bends with it, so ramps of one kind stay alike. A ramp inside the curve can get tighter than its size says, down to the tightest bend that is allowed. Left out, each ramp is laid beside the bent road, as in 0.1.0. What a player builds by hand has it. **New** | `false` |
| `type` | a word in the type's name. With `=` in front, the whole name and only that type: `"=Trumpet"` leaves out `Trumpet, other way round`. Also a mix of ramps, only by its whole name: `"=Mixed crossing LFSF"` or `"=Mixed diamond Da"`, see [solver.md](solver.md) | the best of all |
| `settings` | name to number, or to `[from, to]`, or to `[from, near, to]`: then the search stays as near to the middle number as it can, which matters more than the size and shape of the plan. `leg_length` (metres) and `leg_to_ground` (0 or 1) say how far new highways and roads stand out, see docs/solver.md. `leg_to_ground` is 1 when it is left out: new highways and roads end on the ground, as in 0.1.0. With 0 (since 0.2.0) they may end on a bridge, which is shorter, both directions of a highway at the same height. What a player builds by hand has 0 unless the player changes it | |
| `prefab`, `second_prefab` | the road type of the highway. **For one that is there: leave it out, and the highway keeps its road and its lanes; give it only to change them.** A two-way highway takes a two-way type, or a one-way type that parts it. A pair of one-way roads takes a one-way type. A new one may also be a two-way highway, for `road_crosses` [an avenue too](#avenues-and-new-two-way-roads) | what is there; for a new one that of the legs, otherwise `Highway Oneway - 3 lanes`; the second then takes the type of the first |
| `prefab_turned`, `second_prefab_turned` | for a two-way highway with more lanes one way: `false` gives them to the direction that runs along the highway, `true` to the other one. Along means the heading of a new highway, and for one that is there the way in which the piece given as `highway` was drawn, from its start to its end. Only read beside a new road type: without `prefab` a highway that is there keeps its lanes and sides. See [two-way highways](#two-way-highways) | `false` |
| `crossing_road` | two-way road type, for `road_crosses`. The game's own, by lanes in each direction: `Small Road` 1, `Medium Road` 2, `Large Road` 3, `XL Road Divided` 4 | `Medium Road` |
| `existing_road` | id of a normal road that [crosses `highway` already](#a-road-that-crosses-already), for `road_crosses`. The interchange takes the place of that crossing | |
| `star` | for `roads_meet`: `[x, z]`, a place at a junction that is there. [Its roads are read and the junction is replaced](#three-to-eight-roads-that-meet) | |
| `spokes` | for `roads_meet`, instead of `star`: a list of `{"heading_deg", "road"}`, one for each leg | |
| `ring_road` | one-way road type of roundabouts | a street at a road, a highway between highways |
| `carriageway_gap` | metres between the middles of the two directions, 8 to 80 | that of `highway`; otherwise the average of the legs' gaps, at most 40; otherwise 24. Never less than 2 m more than the road is wide |
| `legs` | a list of `{"highway": id}`, the open end of a highway that a leg of a new one runs into, or `{"heading_deg", "gap"}`, with a gap from the width of the road to 100 m. For `road_crosses` also `{"road": id}`, the open end of a normal two-way road that the crossing road runs into, also beside a `highway` that is there; at most one on each side. A leg may have other lanes than the highway that it joins: the inner lanes run on, and the outer ones begin or end one by one before the node where there is room for that, otherwise at the node. A road that ends more than 1,300 m away is not joined; the leg only has to stop before it. A highway belongs to the leg that points at it within 45 degrees, or to the one whose `leg_bent_ahead@` and `leg_bent_aside@` name its place, however far to the side | |
| `keep_roads`, `look_around` | pass over roads and railways that are there, and how far around to look, 100 to 1,200 m | true, 600 |
| `planned` | roads that are decided but not in the city yet: a list of `{"curve": [four points [x, y, z]], "width": metres}`, heights exact. The interchange passes over or under them and never joins them, also when `keep_roads` is false and beyond `look_around`. **New:** `build_network` chooses all junctions before it builds. They go into `site.through` like existing roads, and are mirrored with the site where traffic keeps left | none |
| `inside` | list of `[x, z]`: the ramps stay inside this outline. **New name:** today it is `inside_selection`, and the tool reads the outline itself | |
| `seconds` | time limit. **New** | 40 |
| `diagnostics` | true: the answer also has `joints`, `posts` and `case`. **New** | false |
| `nearest` | true: when nothing fits, the answer also has the plan that [comes nearest](#the-plan-that-comes-nearest). Looks for up to half of `seconds` more | false |
| `swapped` | the entry of the same name of a plan that came before: its roads then pass over each other in the same order. Without it, a question with all sizes of that plan can get other bridges. Where nothing fits that way, one crossing changes, and only where that is not enough the order is chosen anew: compare `swapped` of the new plan | |
| `road_ends` | the entry of the same name of a plan that is shown and is now being changed: new roads then end as far past what needs them as they did, or at the nearest place on the ground, instead of jumping to the first place where they reach it | |
| `moving` | with `road_ends`: the change is not over yet, so an end stays also where it hangs in the air for now. Ask once without it before you build | `false` |
| `ends_stay` | with `road_ends`: for a change that only moves one road end. Every other new road ends where it did, as long as a piece of 25 m is left after what needs it, also where that is in the air. **New** | `false` |
| `right_turns` | the entry of the same name of a plan that is shown and is now being changed: its right turns keep their shapes, go along with the roads that they join, and move nothing else. One that gets in the way, or has no room to climb, goes to the nearest place that has room itself. With `moving` nothing fits where it would have to go further than 50 m. Without `moving` right turns are laid anew where they can't be kept. A right turn with an `outer_distance` in `settings` goes there instead. **New** | |
| `right_turns_aside` | with `right_turns`: so many metres one of them may go to the nearest place that has room, 0 to 300. **New** | `50` |
| `right_turns_stay` | with `right_turns`: a list of names from there. These keep exactly their shape and place, and where one of them has no room nothing fits. **New** | |
| `hurry` | for a question with all sizes held, while something is dragged. The plans are the same, but where nothing fits the answer comes sooner, and `problems` may only say `too steep to fit` in place of the road and the metres. **New** | `false` |
| `steep_street` | `true` lets the street climb up to 10 % at once, for a shape that had it already: a plan says so with `steep_street`. **New** | `false` |
| `on_land` | `true` lets the new roads of a type with a street begin on the land also beside a highway that is there, for a shape that had it already: a plan says so with `on_land`. Without a highway it is always so. **New** | `false` |
| `steep` | `true` tries the steeper slopes at once, those that are otherwise only taken where nothing fits: ramps up to 9 %, highways up to 6 %, and with `holds_line` ramps up to 10 % steeper than the highway, at most 12 %. For a shape that stands in the air as a whole with the usual ones, or that had them already. **New** | `false` |
| `cutting` | with `layers` 6: `true` keeps the highway that is there at its height and lets the new road pass under it in an open cutting, at most 11.9 m deep and 3 m away from cables and pipes in the ground. A plan made that way has `cutting` too. **New** | `false` |
| `first_fit` | for sizes that should stay near a value: `true` tries only shapes in which at most one of them leaves its value, near ones first, and takes the first that fits. An answer comes much sooner, but often there is none where the whole search finds one. **New** | `false` |
| `any_turns` | with `road_ends` or `right_turns`: the four right turns of a turbine, stack or cloverleaf run alike. `true` lets each take a kind of shape of its own where nothing alike fits. For a plan that is shown and doesn't fit itself, or whose right turns differ already. A question without a plan that is shown does so by itself. `false`: all four stay of one kind in any case, also where they lie at different distances. **New** | |
| `as_found` | for sizes that should stay near a value: `true` leaves a size that had to give way where the first shape that fits has it, instead of bringing it as near to its value as it goes. The answer comes sooner. **New** | `false` |
| `begin_at` | the sizes of a shape that is shown, by their names as in `settings_used`, where all of them may change. The search begins there, and once something fits it ends after 30 tries instead of 120. The answer comes in half of the time and lies nearer to that shape, but the interchange can be a little larger. Without effect together with held sizes or a wanted size. **New** | none |
| `flip` | `true`: the [mirror image](#the-mirror-image) of the interchange on the same roads | `false` |

`dry_run`, `replace_highway` and `list_settings` stay behind in Subcontractor. They are not part of the question.

**Which side traffic drives on isn't in the question.** Instachange reads it from the city itself (`CityConfigurationSystem.leftHandTraffic`). The mirrored site and the turn bans depend on it.

Ids are the game's entities as text, `index:version`, such as `"51122:15"`. They are only valid in the running city.

### The answer

```json
{
  "ok": true,
  "stopped": false,
  "plans": [{
    "type": "Trumpet",
    "about": "a loop into the highway, and a ramp around it out of the highway",
    "size_m": [417, 605], "across_m": 605, "highest_road_m": 11, "tightest_ramp_m": 62,
    "steeper": false, "weaves": false,
    "settings_used": { "loop_radius": 62.5 }, "ramp_settings": {},
    "nodes": [ { "at": [102.25, 511.5, -340.125], "joins": "4711:3" }, { "at": [130.5, 512.75, -260.0] } ],
    "roads": [ {
      "prefab": "Highway Oneway - 3 lanes",
      "from": 0, "to": 1,
      "curve": [[102.25, 511.5, -340.125], [111, 511.9, -313], [120, 512.3, -287], [130.5, 512.75, -260.0]],
      "flags": { "general": 0, "left": 0, "right": 0 },
      "name": "A+\t1/5"
    } ],
    "remove": ["4708:1", "4709:1"],
    "lights": []
  }],
  "refused": [ { "type": "Full Y", "code": "too_short", "text": "A- is 26 m too short for ...", "missing_m": 26 } ],
  "faults": []
}
```

The numbers are made up. What each part means:

| Name | Meaning |
|---|---|
| `nodes` | places where roads meet, in the city's coordinates. `joins`: an existing node to join |
| `roads` | `from` and `to` are numbers in `nodes`. `curve` is a cubic Bézier curve; traffic of a one-way road runs from its first to its last point. A curve may end beside its node, where lanes run straight on |
| heights | exact, not above the ground. Bridges and cuttings follow from them |
| `flags` | the game's `CompositionFlags` for this road, as three numbers. They hold the turn bans, already swapped where traffic keeps left |
| `remove` | existing segments that this plan replaces, in the same step |
| `lights` | numbers in `nodes` that get traffic lights |
| `no_lights` | numbers in `nodes` that should get none, although the game would put them there. Mostly empty |
| `refused` | per type, why it doesn't fit. `text` names the nearest miss |
| `faults` | names of the types on which the solver itself broke. That is a bug, not a bad place. The details are in `Logs/Instachange.log` |

- **`stopped`:** the search was cut short, by `stop` or by the time limit. With no plan yet, `ok` is false.
- **`steep_street`:** the street climbs more than 6 %, at most 10 %, away from the ramps. **`air_most_m`:** from so many metres of `air_m` on the mod shows a Single point in red: 1.5, and 3 on uneven land.
- **`old_raised_m`:** only for types with a street: by how many metres the interchange raises the highway that is there, from 0.8 on. **`old_on_walls_m`:** how many metres of it by more than 3.
- **`raised_m`, `air_m`:** only for the Single point, and only where the lower of its two roads stands above the land: by how many metres, rounded up, and by how many above the lowest that it could lie at without the interchange, for instance over a valley or another road.
- **`extremes`:** the steepest grade of each kind of road in percent, and the tightest bend of loops and of other ramps in metres, by the names of the settings that limit them. The solver rounds, so a plan within its limits can show up to 0.7 % more. A name with `_added` is the steepest grade that the plan adds: parts where the road that was there ran as steeply the same way, within 50 m, are left out. Only that one can be a fault, unless the player locked the limit.
- **`about`, `size_m`, `across_m`, `highest_road_m`, `tightest_ramp_m`:** for showing. The size is that of the ramps alone, along x and z. `across_m` is one number: along the first highway or beside it, whichever is more.
- **`steeper`:** nothing fitted with the usual slopes, or with `steep`, so ramps go up to 9 % and highways to 6 %. **`tighter`:** bends, joints and extra lanes are smaller than on real roads, only with the setting `tight`. **`weaves`:** traffic has to change lanes between an entry and the next exit.
- **`settings_used`:** the sizes of this plan. Given back as `settings`, they fix them.
- **`swapped`:** the crossings where the usual upper road is the lower one, such as `"left1/B+"`. Given back as `swapped` in the question, together with `settings_used`, it gives the same bridges again. Entries that end in ` up`, such as `"left3/A+ up"`, are joints that lie on a bridge: given back, one comes down to the ground only when it would lie well below the limit.
- **`right_turns`:** the shape of each right turn between two highways that cross, as six numbers. Twelve for one that had to go elsewhere: the last six are the shape that it had before, and it goes back there at rest once there is room again. Only for giving back as `right_turns` in the question. **New**
- **`road_ends`:** for each new highway and road from where to where it is built, before `leg_length` is added, and from where to where something needs it. Only for giving back as `road_ends` in the question.
- **`flipped`:** it is the mirror image, as `flip` asked for.
- **`elevation_m`:** how far the whole interchange is raised or lowered, see [below](#raised-and-lowered-as-a-whole). **New**
- **`ramp_settings`:** sizes of single ramps as they came out: how far out an outer ramp runs, and a `reach` that had to be longer than asked. Only to show, they are not needed to get the same plan again.
- **`layers`:** which road lies on top, 0 when no through roads cross: 1 the second road on a bridge over the first, 2 the first over the second, 3 the first in a tunnel under the second, 4 the second in a tunnel under the first. The same numbers as the general setting `layers`; left out or 0, the type decides, as before. `Describe` lists for each type which it takes. 5 is the first in an open ditch under the second, 6 the second in one under the first, 7 the first on raised land over the second, and 8 the second on it over the first. **Only the player's tool can build these four:** the game refuses them unless it is told which roads are bridges (docs/game.md, "Open ditches" and "Raised land"), and nothing in the answer says that yet. So leave `layers` at 0 to 4.
- **`ramp_levels`:** for each ramp that crosses other roads `[now, least, most]`: over how many of them it passes, the lowest first, and what the order of the highways allows it. Whether it fits there only trying shows: often the ramp needs other sizes for it. The setting `"level@left_out": 1` puts that ramp on such a level; without it the type decides. The ramp keeps the height of the roads at its ends and is highest halfway along. Two such settings can contradict each other, for example two ramps that cross and are both to pass under everything. That is refused, unless the question has `"level_order": ["left_in", "left_out"]`: the ramp that comes first has its level, and the other one gives way where they cross. `levels_gave` in the plan lists those that did, so their `now` can differ from what was asked.
- **The whole size:** `"size": 900` looks for an interchange whose `across_m` is as near to 900 as the type can be, 100 to 5000, or 0 for what suits best. It is a wish: when the place or the type does not allow it, the nearest comes back, not a refusal. Sizes that are given stay as given. Version 0.1.0 does not know it yet.
- **`can_pull`:** the ramps that can be pulled or moved. `"pull_at@left2": 0.4, "pull_aside@left2": -30` bends the whole ramp smoothly so that the place at 40 % of its way lies 30 m further left. `"move_aside@left2": 20, "move_ahead@left2": 10` moves all of it, and its ends slide along their roads. Metres, to the right and along the traffic; with traffic on the left, aside counts to the left. More in [solver.md](solver.md#pulling-and-moving-one-ramp).
- **`ramp_pulls`:** for each ramp with such settings what came of them: `came` and `moved` say how far it went, which is less than asked where there is no room; `tightest_m` is its tightest bend, `at` the place that was pulled, `without` its line before.
- **`lanes`:** the extra lanes where ramps leave and join: the ramp, a place `at`, the direction `away`, `length_m`, and `entry`: whether it follows an entry. Those have the setting `entry_lane`, the others `extra_lane`, which was for both until 2026-12-26.
- **One ramp alone:** a size with `@` and the name of a ramp, blanks as `_`, holds for that ramp only: `"loop_radius@left2": 80`, `"reach@off_A+": 300`. Such names stand in `settings_used` too when they were given. `swings_out@around` says how many metres further out than its bend needs the ramp around a trumpet's loop swings, at least. `outer_distance` and `outer_run`, with or without a ramp, say where the outer ramps of a crossing run: metres from the middle, and metres along the highways to where they begin and end. They are wishes: where there is no room, the ramp runs as near to it as it can. `outer_inside` stands beside them in `ramp_settings` where the ramp has ends of its own on both highways and a loop or sweep lies in its corner: 0 where it runs around the outside of those, 1 where it runs inside them and crosses them twice, 2 where it lies beside a sweep without crossing it. Given back with an `outer_distance` further in, the ramp may go inside, or outside again. With `outer_most`, a place in metres, a ramp that doesn't fold is refused rather than laid further out than that. Without it, it stays outside.
- **`name`** of a road: which road of the plan it is, a tab, and its number among the pieces of that road. Only for logs.
- **One road end alone:** `leg_length` takes an `@` as well, with the name of an end: `"leg_length@A_ahead": 80`. The names are `A_ahead`, `A_behind`, `B_ahead`, `B_behind` for highways, one for both directions, and `road_ahead`, `road_behind` and the like for a normal road. Each plan lists its open ends in `ends`: `setting` is that name in full, `at` the place, `length_m` the length now, and `level_m` by how many metres the road goes on only because it did so in the plan of `road_ends`. With `leg_to_ground` 0 the two directions of a highway may end at different heights: `nodes` has the height of each. `bend` is the entry of the question that bends this side of the road, and `heading_deg` the direction in which the road leaves the crossing towards it. Ends that join a road that is there are not among them but in `joined_ends`: the same entries with `joins`, the id of that road, and `two_way`, its type where it is a two-way highway or an avenue. There `at` is where they meet. `leg` says which leg of its road it ends, by the road's own direction: that is the name for the settings below.
- **The height of one road end:** `"end_height@A_ahead": -13` puts that end so many metres above the ground, or below it, -30 to 100. The names are those of `leg_length@`. Only the road behind the last ramp changes, nothing else moves, and no plan is refused for it: where the steepest slope leaves too little room, the end comes as near to that height as it can. From about -12 m the game makes a tunnel, between that and the ground a cutting. In `ends`, those that the question gives a length, a place or a height have `height_m` (above the ground now) and `up` and `down`: `{"to_m": 11}` for the next height that fits (up, where the slope allows none of the usual heights, the one it can reach), or `{"no": "steep", "lacks_m": 120}` when the end has to go out about 120 m further for it, with `"full": true` when it can't go out that far, `"road"` when another road of the plan is in the way, `"high"` or `"deep"` when there is nothing further.
- **How far out new roads follow the land:** `"lookout@A_ahead": 900` lets that end of a road follow the land up to 900 m from the middle, 100 to 1400, and `"lookout": 900` all of them. 0 or left out: a little past the last ramp, as each road needs it. A road always follows the land as far as it is built and a little further, so a smaller number may do nothing. Each plan has the distances in `lookout`, for every side: `heading_deg`, `far_m`, the place `at` on the road, `beside` with the two places on the same line 20 m from the road's edge (right and left, seen from the middle; the tool draws its point at one of them), and `setting` for an end where it can be set. Joined ends and sides without a road have none. For a highway or road that is there, marked `"there": true`, it is a limit: a plan that would build it anew further out brings it back on its old line as soon as it can. When that is still further out, the plan counts all the same, and its `lookout` says how far it really went. Without one it is as far as the plan needs. A distance never makes any road longer. This is only about the land; `look_around` is how far other roads are looked for. **New**
- **One leg bent alone:** four settings that belong together lead one leg of a new road somewhere while everything else stays: `leg_from@A_ahead` (metres from the crossing, up to where the road stays as it is), `leg_ahead@` and `leg_aside@` (where the leg ends, seen from the crossing along that leg, aside to the right) and `leg_was@` (the `leg_length` that all legs have then: when that changes later, this leg goes along). The leg goes there in one bend and then straight on. Where the bend would be tighter than 250 m on a highway or 80 m on a road, it ends as near to that place as it can. A leg that runs into a road that is there, or is there itself, doesn't bend; `leg_from@` alone keeps a leg straight that far when it runs into one. With `flip` the names mean the legs as they lie, so give them for the mirror image.
- **One leg bent with its ramps:** three settings that belong together, `leg_bent_ahead@A_ahead` and `leg_bent_aside@A_ahead` (where the leg ends, as for `leg_ahead@` and `leg_aside@`) and `leg_bent_was@A_ahead` (the `leg_length` that all legs have then). The leg bends from the crossing on, and everything beside it goes along; the other legs stay. A fourth, `leg_bent_shape@A_ahead`, says how it bends: 1 in one curve, 2 in an S that ends in the direction in which it began. Without it, it is an S up to 0.28 of its length to the side, and from about 0.63 on one curve. An S that would be too tight is as much of one curve as it needs. It bends no tighter than 250 m on a highway or 80 m on a road, and then ends as near to that place as it can. A ramp that gets too tight gets longer; when that doesn't help, the plan is refused with `gets a bend of … m where the road bends`. For a leg that runs into a road that is there the place doesn't count: it bends all along to get there, or, where that is too tight, as without these settings. A leg that is there itself doesn't bend. The arms of a Y can be bent as well. An arm that runs into a road that is there stays an arm only with these settings for its leg; without them the Y becomes a T, and where the arm would bend too tightly the place is refused. With the four settings above for the same leg, only the road beyond the ramps goes on from there to the new place. **New.**
- **Ends that lie on no leg of the crossing:** streets that a type adds by itself (Split diamond, frontage roads), and the open ends of a highway or a road that is there. Their entries in `ends` also have `leg` (the name for the `leg_bent_…@` settings), `track`, `from` (the place from which `leg_bent_ahead@` and `leg_bent_aside@` count there, instead of the crossing), `needs_m` (how far from there the interchange needs the road) and `traffic` (1: it only leaves there, -1: it only comes in, 0: both). At the open end of a road that is there, `open_end` is where the old road stops and `from_m` how far `from` lies from the crossing: send that as `leg_from@` with the three `leg_bent_…@` settings, so the place stays the same. What is there never bends, only the new part behind it. Such an end is listed when the interchange reaches it or stops at most 300 m before it.
- **Joining them:** `legs` takes such ends too. For a street that the type adds: `{"road": id, "end": name}`, with the name from `leg`. For the open end of a road that is there: `{"highway": id}`, or `{"road": id}` with `existing_road`; it is refused where the road that is there goes on by itself.
- **`flags`** are `m_General`, `m_Left` and `m_Right` of the game's structure.
- **`missing_m`:** left out when no metres are missing.
- **With `diagnostics`,** `joints` and `posts` stand in each plan and `case` once in the answer. [Their form](#joints-and-posts) is below.
- **Places** are `[x, z]` in the question, except in `planned`, and `[x, y, z]` in the answer. `y` is the height.
- **Don't round coordinates.** Roads only join when their nodes are at the same place.
- When the question can't be answered at all: `"ok": false`, no plans, and `problems`, a list of `{code, text}`. When no type fits: `"ok": false`, with `refused`.
- Suggested codes: `question` (wrong or missing input), `place` (what is there doesn't suit), `locked` (a road type isn't unlocked), `no_city` (no city is loaded), `too_short`, `too_steep`, `outside`, `in_the_way`, `no_fit`, `fault`. The solver gives only a sentence, and `Solving.Code` reads the code from it. So a new sentence in the solver needs a look there.

### The plan that comes nearest

With `"nearest": true` and no plan that fits, `ok` stays false, `plans` stays empty and `refused` says why as always. Beside them stands `nearest`: one plan in the same form, which breaks as few rules as can be. It is there to be looked at and changed, not to be built without a look.

- **`breaks`:** what is wrong with it, the worst first, as a list of `{code, text, missing_m}` like in `refused`.
- **`joined`:** false when one of its roads ends in the open where it should meet a road that is there. The player's tool never builds such a plan.
- Better ones on the way come through `better`, also as `nearest` with empty `plans`.
- The usual search is not touched: this one begins only after it has found nothing.

### Two-way highways

`highway`, `second_highway` and the `highway` of a leg may also be a highway with both directions on one road, such as `Highway Twoway - 2 lanes`. **New since 0.1.0.**

- **It stays one two-way road, with the lanes that it has.** Ramps leave and join its outer lanes, without extra lanes of their own. Its pieces in the plan have the name `A+-` or `B+-` and the two-way type, and they run from node to node. Ramps of the two directions either share a node or are at least 48 m apart.
- Some shapes need the two directions apart: always the Pinavia and the Full Y, mostly the other Ys, and single points at a slant. Only when a type doesn't fit on one road does the highway part into a one-way road for each direction, with the lanes that it has, and close again. A one-way `prefab` asks for that.
- A new highway between the ends of two-way highways is one too, and so is one that crosses a two-way highway without a type of its own.
- **Where it parts, both carriageways join the same node.** So `joins` may stand at a node with two roads of the plan. Their curves end beside it, on their own lanes: `at` of the node and the end of the curve are 2 to 4 m apart.
- On the way there the lanes end one by one on the outer side, 60 m each, and the inner ones run straight on. The two come in at up to 7.5 degrees each.
- `carriageway_gap` counts for the parted form, 24 m when it isn't given.
- **More lanes one way** (new since 0.2.1), such as `Highway Twoway - 3 lanes` with 1 and 2: each direction keeps its own number, and `prefab_turned` swaps the sides. The game always gives the extra lanes to the way that a road is drawn, so some `roads` of the plan have `"against": true`: draw those from the last to the first point of their curve, from `to` to `from`, or they get the lanes on the wrong side.
- Both directions of the highway need at least one lane. Where the number of its lanes changes, the stretch that can be replaced ends.

### Avenues and new two-way roads

Only for `road_crosses`: the through road need not be a highway. **New since 0.1.0.**

- **An avenue that is there:** `highway`, and the `highway` of a leg, may be a normal two-way road with at least two lanes in each direction and no tramway. It works like a two-way highway: it stays the avenue that it is, with its sidewalks, and parts only where a type can't be built on it.
- **Into a highway:** a leg of a new avenue, and `{"road": id}`, may also name the open end of a highway. The normal road stays one road up to there. Just before it, its lanes end or begin one by one, on 40 m of road for each number of lanes. Before a highway of two one-way roads it then splits, about 100 m earlier (80 m for a two-way highway that has too little room to bend before that), further where the two directions lie far apart, and two one-way roads of the highway's type go to its two nodes. All these pieces have the name `stub`, and their nodes are in `no_lights`. A two-way highway that is there and that is joined to one of two one-way roads also stays one road and splits only there. Where a road that is there lies in their way, the plan is refused (`in_the_way`).
- **A new one:** `prefab` may be a two-way road, an avenue as above or a two-way highway. It is that road all along. Where the type doesn't fit on one road, it has two carriageways of one-way highway with the lanes of their direction, which close again at each open end and go on as a 48 m piece of that road, always on the ground. These pieces are ordinary `roads` of the plan, named `stub`.
- **`no_lights`** in a plan: numbers in `nodes` where both directions meet one road, or where ramps meet an avenue. There the game would put traffic lights there by itself, though nothing crosses. The mod's own tool stops them with `RemoveTrafficLights` in the node's `Upgraded`. A caller that doesn't know the list still gets a road that works, with needless lights.
- The through road needs a free stretch of about 1.2 km with the usual settings. A crossing of two avenues that is there can't be replaced.
- Anything else is refused with the code `place` or `question`: streets with one lane each way, and avenues with a tramway.

### A road that crosses already

Only for `road_crosses`, with `highway`. **New since 0.1.0.**

- `existing_road` is the id of a piece of a normal two-way road, as near to the crossing as you know it. It crosses the highway on the same level, with a node at each carriageway, or on a bridge.
- The crossing decides the place, the direction and the type of the road. `t` and `second_heading_deg` aren't needed and don't count, and `crossing_road` can't be given with it.
- The old road and highway are in `remove` from node to node, with everything at the old junction, and the new road `joins` the nodes of the old one on both sides. Without this name the highway counts as ending at that junction, and mostly nothing fits.
- The road has to be back on its height before it meets its next street: mostly 200 to 350 m from the crossing, about 100 m for a single point that lies under the highway. Otherwise the type is refused with the code `too_short` and `missing_m`.
- Where the road ends loosely, all of it goes, and the new one may be longer.
- It is refused with the code `place` when it has a tramway or other lanes in one direction than in the other, when it only ends at the highway, or when it crosses at less than 45 degrees.

### Highways that cross on one level already

For `highway_crosses` with `highway` and `second_highway`. **New since 0.1.0**, and without a new name in the question: before, both highways counted as ending at their junction.

- Two highways that share the nodes of one junction run straight on through it, and the interchange takes its place. The old pieces of both are in `remove`, with everything at the junction.
- Any other junction on the way still ends the free stretch.
- Where both directions of a highway end loosely, all of the old one on that side goes, and the new one may be longer. Its two directions then end side by side and `join` nothing there. So a short cross is enough to show where the interchange goes. This isn't done for a highway with both directions on one road: it needs its full length.

### Three to eight roads that meet

`junction` is `roads_meet`. **New since 0.1.0.** Only the types with `spokes` above 0 in `Describe` can do it: both roundabouts and the Pinavia (six legs at most, and only highways). With `type` left out, the best of them is taken.

**A junction that is there:** `"star": [x, z]`, a place on it or near it.

- Its roads are followed outwards. Each leg keeps its direction, its road type and its lanes. The legs have to be at least 25 degrees apart, and at least one has to be a highway.
- One-way highways count in pairs: a carriageway in and one out make one leg. Stubs shorter than 30 m are left out.
- The two highway legs that lie straightest across from each other, within 30 degrees, become the highway that runs through. The two-level roundabout needs one such pair, the one with three levels two.
- All that stood at the junction is in `remove`, and the plan `joins` the nodes further out. A leg that ends loosely goes as a whole, and the new one may be longer. So a short star is enough to show where the interchange goes.
- `highway`, `at` and `spokes` can't be given with it.

**Empty land, or a highway that is there:** `"spokes": [{"heading_deg": 0}, {"heading_deg": 180}, {"heading_deg": 70, "road": true}]` with `at`, or with `highway` and `t`. `heading_deg` is the compass direction of the leg seen from the middle; `road` makes it a normal road, otherwise it is a highway. A `highway` that is there counts as two legs, so one more is enough. The road types are `prefab` and `crossing_road`.

For both:

- `second_highway`, `existing_road`, `legs`, `heading_deg`, `second_heading_deg` and the bends are not for `roads_meet` and are refused by name.
- Don't read directions from the names of the roads in a plan: each entry of `ends` has its `heading_deg`. It has no `bend`.
- A Pinavia with five or six legs keeps two lanes on its ring, and some ways need one change of lanes on it.
- Codes: `place` when the junction doesn't suit (too few roads, too close together, no highway), and those of the solver for each type.

### A highway that winds down

`junction` is `highway_climbs`. **New in 0.2.2.** One type, "Spiral": a highway comes in on a high bridge and winds down in circles, and up to 12 legs leave the circles. Give `at` (the middle of the circles) and `heading_deg` (the way in which the bridge comes in). It is new on free land, so `highway`, `second_heading_deg` and the bends are refused by name. `prefab` can be a one-way highway or a two-way one. With a two-way one the last leg is that whole highway, and the others are ramps.

- **`start_phase` and `leg_phase_1` to `leg_phase_12`** say where the bridge comes in and where each leg goes out, in degrees on the way round. They count over all turns: 90 and 450 are the same spot, one turn apart. A leg leaves 45 or more after the start and at 1080 at most, and two legs are 20 or more apart as seen from above.
- **A leg without a phase in `settings`** makes way for the others. `settings_used` says where it came to lie.
- **`spiral_legs`** is how many legs there are, **`climb_height`** how far it comes down and **`spiral_radius`** the bend of the lowest circle. The last two grow where the shape needs it, unless they are given.
- **In `ends`** each end has `phase`, the name of the setting that moves it round, and `goes_deg`, the compass direction in which its road goes on. `heading_deg` is the direction of the end as seen from the middle.
- **`legs`** joins ends to highways that are there: `{"highway": "<id>", "end": "A_leg_2"}`, or `"A_bridge"`. Without `end` the end that points there best takes it. A leg without a phase then goes round to where it leads to that highway. The ramps of a leg can run into any highway. The bridge and the last leg need one like their own, with one road for each direction or both on one, and without `prefab` they take its type. The bridge is high and comes down at the highway slope, so on level land it needs 1,000 m or more. When there is too little room, the refusal says how many metres are missing.
- **Nobody can go from one leg to another leg.** All traffic goes over the bridge.

### Details that the code decides

- **`better`** hears of the first plan after a tenth of a second, and then at most about three times a second, with the best plan at that moment.
- **`at` and `heading_deg`** beside a `highway` are ignored: the highway decides.
- **`prefab` beside a `highway`** is not ignored: it changes the highway that is there. Between the ends of the interchange it gets the lanes of that type, and beyond them it stays as it is. So leave it out to keep the lanes. `second_prefab` does the same beside a `second_highway`. Only for `roads_meet` is `prefab` beside a `highway` ignored.
- **`second_prefab`** is ignored for `road_crosses`, where `crossing_road` counts.
- **`at` with `second_highway`** but without `highway`: the new highway crosses the middle of the one that is there, so the crossing may move from `at` by up to 60 m. Farther away it is a problem.
- **Planned roads** shorter than 8 m, or more than 1,700 m away, are left out.
- **When the city changes meanwhile:** a plan whose highway changed is refused with the code `place`. After another city was loaded, the answer is `no_city`.
- **`least` and `most` angle** in `Describe` are counted as the solver does. With traffic on the right that is `second_heading_deg` minus `heading_deg` where roads cross, and 180 minus that for `highway_ends`. With traffic on the left it is the other way round. It only matters for the Full Y, 70 to 105, the only type whose range is not even around 90. The refusal names the compass directions that would fit.
- **`whole`** in `Describe` marks sizes that take only whole numbers.

### The mirror image

**New since 0.1.0.** With `flip` every type changes sides: loops, ramps, their levels, bends and road ends. Traffic keeps to its side of the road.

- The mirror stands along the first highway, so what lay before the crossing comes to lie behind it.
- Give the same `settings`, `swapped` and `settings_used` as without it. **Every name stays with its ramp**, so a ramp called `off A+` leads onto the highway in the image. Without `flip` the same question gives the first interchange again.
- On empty land the question itself has to be turned too: 180 degrees less the angle between the roads, `bend_radius` and `bend_behind_radius` of the first highway swapped, those of the second with the other sign. Roads that are there stay as they are, so where they cross at a slant other sizes may be needed.
- Where a highway ends, the image can differ by a few metres, up to about 35 m at the Y types: lanes always end and begin on the side that the traffic rules want.
- The image of a partial cloverleaf A is a partial cloverleaf B; `type` stays the one that was asked for.

### Raised and lowered as a whole

**New since 0.1.0.** The setting `elevation`, from -20 to 50 m, usual 0, raises or lowers everything, so that one interchange can stand above another one.

- All heights and limits count from the raised level: `max_height`, `max_cutting`, `leg_to_ground`. Only `highest_road_m` is measured from the land as it is. A plan says its `elevation_m`.
- New road ends stop at the raised level, in the air. Ends that join a road, and highways that are there, go back to the height of the road that is there, as steeply as they may. Without room for that the answer is `too_short` or `too_steep`.
- `clearance_existing` counts between the raised roads and those that are there.
- A lowered interchange lies in an open ditch that Instachange digs when the player builds. **For a plan that you build yourself use 0 or more.** With another value than 0 there are no tunnels: `layers` 3 and 4 become the ditches 5 and 6.
- At some values an upper bridge comes out up to 4 m higher or lower than the rest, because the game refuses a joint that lies half on the ground and half on a bridge.
- Over water nothing is lowered.

### `joints` and `posts`

Only with `diagnostics`. `at` is `[x, y, z]` in the city's coordinates, like everything in the answer, so mirrored back where traffic keeps left.

```json
"joints": [ { "ramp": "A+ to B+", "road": "A+", "leaves": true, "at": [102.25, 511.5, -340.125],
  "angle_deg": 15, "angle_after_30_m_deg": 17.5, "ramp_slope_pct": 1.2, "road_slope_pct": 1.0,
  "slopes_apart_pct": 0.2, "heights_apart_m": 0, "ramp_piece_m": 42 } ],
"posts": [ { "road": "A+ to B+", "at": [130.5, 512.75, -260.0], "between_nodes": true, "room_m": 4.5 } ]
```

| Name | In the solver |
|---|---|
| `ramp`, `road` | `Looks.ramp`, `Looks.host` |
| `leaves` | `leaves`: true where the ramp leaves the road, false where it joins |
| `angle_deg`, `angle_after_30_m_deg` | `angle`, `later` |
| `ramp_slope_pct`, `road_slope_pct`, `slopes_apart_pct` | `rampSlope`, `hostSlope`, `slopeOff` |
| `heights_apart_m`, `ramp_piece_m` | `step`, `length` |
| `road` of a post | `Post.track`, the road that it carries |
| `between_nodes` | `between`: the game cuts a long bridge piece there itself |
| `room_m` | `room`: metres to the nearest road below; under 0 the post stands on it. 99 when there is none |

### What Subcontractor sends

- **`place_interchange`:** `junction`, `highway`, `t` and `second_heading_deg`, and when they are given `type`, `crossing_road` and `inside`. The agent only names a side, so `second_heading_deg` is 60 to 90 degrees to the highway.
- **`build_network`:** the same at an existing highway; elsewhere `at`, `heading_deg`, `second_heading_deg`, `prefab` and `carriageway_gap`. Always `planned`, unless it is empty, and `seconds`: 120 for all junctions together, at least 10 and at most 40 for each.
- **`solve_interchange`:** what the agent wrote, without `dry_run`, `replace_highway` and `list_settings`; `inside_selection` becomes `inside`.
- **The test batch:** like `solve_interchange`, with `diagnostics`, and `tries` in `settings`.

### `Describe`

Lists `types` with `name`, `junction`, `about`, `least` and `most` angle, `weaves`, `layers`, `spokes` (how many legs it can have in `roads_meet`, 0 when it can't) and `settings`; and the general `settings`. Each setting has `name`, `about`, `least`, `usual` and `most`. Subcontractor's test batch makes its cases from this list, so it has to hold numbers, not only text. For the types they come from `Recipe.knobs`, the general ones from `Settings.Generals`.

The Pinavia has `ring_roundness` (0 a square ring, 100 a circle, percent) in place of `ring_radius`, which only the roundabouts have now. A question with `ring_radius` for a Pinavia is refused by name.

The Turbine has `sweep_size` (from the crossing to where its left turns cross the highways, metres) and `sweep_roundness` (0 long oval loops, 100 nearly one circle, percent; between 10 and 50 unless it is given) in place of `sweep_radius` and `sweep_lead`, which no type has now: a question with those is refused by name. The same holds for the ramps around the middle in mixed types.

Leave out types that are only drawn. A `Knob` has two lower limits: `least` may be asked for, `from` is where the search begins. They differ for `turn_radius`, `shared_exits` and the `ring_size` of the Pinavia. The batch uses `from`, so give both: `least` and `from`.

## Where the code for this is

| What | Where |
|---|---|
| The calls, `Describe` | `src/Api/Api.cs` |
| A junction of many roads, its legs and what of it goes | `src/Api/Star.cs` |
| Reading and checking the question | `src/Api/Question.cs` |
| The place from the city to a `Site`, with highways and legs that are there | `src/Api/Place.cs`, `Mainline.cs` |
| A plan to roads, joined to what is there | `src/Api/Finished.cs` |
| Waiting, searching, better plans, codes | `src/Api/Solving.cs` |
| What is needed of the game | `ICity` in `src/Api/Town.cs`; the real one is `src/Mod/City.cs` |

It comes from `SolveInterchange.cs` and its helpers in [`reference/`](../reference/README.md). What is different on purpose:

- The city is read once, on the main thread. Turning plans into roads needs it no more, so it happens beside the game and doesn't make it stutter. At the end one short look asks whether the roads that the plans need are still there.
- Each plan becomes roads only once, because that changes it. Its answer is kept with its own lights, joints and posts.
- A carriageway is followed only over one-way highways that carry on in the same direction.

Take care with these:

- **`tries` is 120 here.** A new `Site` has 160, which gives other plans: a SPUI of 138 × 499 m instead of 153 × 501 m.
- `Case.Write` needs cell 40 and reach 1400, as the land is read. Its own defaults would keep other land.
- `Finished` can refuse a plan that the solver liked, for example when no node of the highway is free. Then the next plan counts.

## How Subcontractor depends on Instachange

Checked in the game's own code (version 1.7) and in Paradox's documentation. **Not tried with two real mods.**

- **On Paradox Mods,** Subcontractor names Instachange in `PublishConfiguration.xml`: `<Dependency Id="..." DisplayName="Instachange" />`. The number is that of Instachange's page, so **Instachange has to be published first.** A player who adds Subcontractor to a playset is [asked whether to add the mods it needs](https://www.paradoxinteractive.com/games/cities-skylines-ii/modding/dev-diary-1-paradox-mods).
- **In the game,** Subcontractor looks for the class `Instachange.Api` while running, and isn't compiled against it. Otherwise the game would not load Subcontractor at all without Instachange, and Subcontractor could not tell the player what is missing.
- **Order:** the game may run the `OnLoad` of either mod first. Subcontractor asks only once a city is loaded.
- **Versions:** the game doesn't check them, and nothing in its code lets a mod ask for a least version. Only `Version` protects against a mismatch.
- **Not confirmed:** what Paradox Mods does when the player later removes or switches off a mod that another one needs.

An example of another mod with such an interface is [BuildingIconGenerator](https://github.com/dvovo/BuildingIconGenerator).

## How to know that it works

- **Outside the game:** the same question gives the same plans as before, because `seed` is fixed, as long as the time limit doesn't cut the search short. Keep that so.
- **In the game:** Subcontractor's test batch of 409 interchanges stays on its branch `wip-0.5.0` until both mods have passed a test together. It then runs through this interface, with `diagnostics`. After that it is taken out of Subcontractor. So Instachange can be tested before it can build by itself, and needs its own batch later; the files are in `reference/`.
- `diagnostics` gives that batch: `joints` (place, angle, height and slope of each joint, from `Looks.Of`), `posts` (where pillars are expected, from `PostList.Of`), and `case` (from `Case.Write`).

## What the first agent run showed

On 25 December an AI agent built a highway network with the solver for the first time, with commit `2d8be0f`. It took 2 min 20 s. This held it back:

| What happened | Now |
|---|---|
| Preview, then build, searched twice for the same question. That cost 30 s | Solved by the interface: each plan stands alone |
| To get a smaller interchange, the agent demolished the old one (116 segments) before it knew that a smaller one fits | Open. A question that replaces an interchange in one step would solve it |
| One type crashed and took all others with it | Fixed in the solver (`Answer.fault`) |
| The reason named the first try ("274 m too short"), not the nearest miss (26 m) | Fixed in the solver |
| With four bad legs, it learned of them one call at a time | Fixed in the method `Ends` of `SolveInterchange.cs` |
| "Smaller" did not lead to the smallest one. Steeper roads are only tried when nothing else fits | Open. Setting `ramp_slope` to 9 and `highway_slope` to 6 does it; the answer could say so |

The fixes are newer than the last game test.
