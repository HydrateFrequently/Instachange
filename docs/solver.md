# Using the solver

Everything is in the namespace `RampSolver`, in `src/Solver/`. It needs only .NET Framework 4.8 or mono: no game files, no packages. `tests/Example.cs` is a complete, running example of what follows.

## In short

```csharp
var site = new Site {
    a = Highway.Bent("A", new V(0, 0), heading),      // the highway through the crossing
    b = Highway.Bent("B", new V(0, 0), otherHeading), // the second one
    land = v => HeightOfTheGround(v.x, v.z)
};
string wrong = Settings.Set(site, "loop_radius", new[] { 55.0, 70 }); // null when taken

var found = Solver.Choose(site, "cross", null, seen: p => Show(p), stop: () => cancelled);
var plan = found[0].Value.Best;    // null when nothing fits; then found[0].Value.Why says why. found is empty when no type has the word that was asked for

plan.Trim();                       // cut the highways off, `leg_length` metres past the last thing that needs them
var roads = new Pieces(plan);      // roads.bits: one game road each; roads.nodes: where they meet
```

## Coordinates

- Metres. `x` is east, `z` is north, `y` is up. The crossing is at 0,0; heights are those of the city.
- A heading is in radians, counted from east towards north. From a compass direction in degrees: `(90 - degrees) * Math.PI / 180`.
- The solver only knows traffic on the right. For traffic on the left, solve `site.Mirrored()` and call `Mirror()` on the `Pieces`.
- `site.flipped` gives the mirror image of any interchange. The recipe works in the mirrored place with the first highway driven the other way (`Site.Turned`), and `Plan.Flipped` turns the plan back, so traffic keeps to its side. Heights, lanes and the score are worked out on the real place. The player's "Flip" button and `flip` in the interface use it, so no type needs a tile for its other side.

- `limits.raise` (setting `elevation`) lifts or lowers everything. `site.Raise()` then moves the **land** that the solver works with (`site.land`, `Plan.Ground`) and keeps the land as it is in `site.real` (`Plan.Real`), which is null at 0. Shapes, limits and road ends count from the first. Whatever the game decides by height counts from the second: which piece is a bridge, pillars, joints, ditches. Use `Real` for every new rule of that sort. Highways that are there are lifted where ramps need it (`Layers.Lift`) and come back to their own height.

## The question: `Site`

| Field | Meaning |
|---|---|
| `a` | the highway that runs through |
| `b` | the second highway. For a highway that ends here, its heading points **towards** the crossing |
| `ends` | true when `b` ends here |
| `road`, `roadWidth` | in place of `b`, a normal road: a `Track` of `Kind.Road` with the name `road`. With `floor` set it is there already and keeps its heights, and `begin` and `end` say between which distances it can be replaced |
| `land` | height of the ground at a place; leave it out for flat land at 0 |
| `through` | railways and roads that pass through and stay: tracks of `Kind.Fixed` with their heights |
| `inside`, `mustStayInside` | an outline for the ramps, and whether it is a rule or a wish |
| `limits` | slopes, clearance, pillars and so on. `Settings.Set` changes them by name |
| `given` | sizes that are fixed or limited to a range, or to a range with a value in the middle to stay near to (`Wishes` in `Solve.cs`: the distance counts for more than all else, and at the end `Back` takes each size back as far as it goes). `Settings.Set` fills it |
| `spokes` | in place of `a` and `b` or `road`: three legs or more, see [below](#more-than-four-legs) |
| `tries`, `seed` | how long to look, and where to begin. The same question with the same seed gives the same answer |

A `Highway` has a middle line (straight or bent), a number of lanes for each direction, and `gap`, the distance between the middles of its two directions. `Site.Leg` gives one leg another gap. `Stumps.Join` bends legs into the open ends of highways that exist, and the new road of a service interchange into those of normal roads (`Site.roadEnds`, at most one on each side; `roadend` in a case). `Stumps.Bends` says beforehand whether a bend leads there. `Plan.snapped` lists the ends that join something, as `Plan.tips` lists the open ones. `stays` marks a highway that exists and keeps its heights, and `loose` one of those that ends loosely, so that what is new may go on past it and its two directions end side by side. A `Stump` with `rightLanes` and `leftLanes` is a highway with both directions on one road: there both carriageways end at one node. `one` and `oneAt` are for a new highway that is one two-way road outside the interchange: the lanes in each direction, and how far their middle lies from the middle of that road. Its two directions then close again at each end (`Plan.Closes`); on uneven land they get 60 m more to come to the same height.

`whole` marks a highway that is and stays one two-way road (`Whole.cs`). The recipes know only a one-way road for each direction, so while a plan is worked out each direction is a track half as wide as the road (`beside` above 0), and one long joint keeps the two level. Ramps end on the outer lane without extra lanes. Those of the two directions that lie almost across from each other move onto one node (`Meet`), and any others need 48 m between them (`Near`). In the end `Fold` makes one two-way track of the two, `A+-`. When no type fits like that, `Choose` looks once more with `Site.Parted()`: a one-way road for each direction, with the lanes that are there. `type=whole` runs only these tests.

Make a new `Site` for every question. The solver keeps the smoothed land in it (`graded`), which would be wrong after a change of the land or the slopes.

## The types

`Solver.Recipes` lists all of them. `joins` says what meets.

| `joins` | Types | Angles |
|---|---|---|
| `cross`: two highways | Cloverstack, Stack, Turbine, Three flyovers and a loop, Cloverleaf (weaves), Cloverleaf with C-D roads | 60 to 120 |
| | Roundabout with three levels | 65 to 115 |
| | Pinavia | 70 to 110 |
| `end`: a highway ends at another | Trumpet, and the other way round | 50 to 130 |
| | Semi-directional T | 60 to 120 |
| | Evenly split Y | 70 to 110 |
| | Narrow Y | 80 to 100 |
| | Full Y | 70 to 105 |
| `road`: a normal road | Diamond, Half diamond, five kinds of partial cloverleaf and folded diamond | 60 to 120 |
| | Double roundabout, Dogbone | 50 to 130 |
| | Roundabout with two levels | 65 to 115 |
| | Single point (SPUI) | 70 to 110 |
| | Road cloverleaf (weaves) | 60 to 120 |
| | Diverging diamond, from one-way streets | 65 to 115 |
| `climb`: one highway from a high bridge | Spiral | none |

- `Solver.Choose` tries every type for a kind of junction, or the ones with a word in their name, and sorts them, best first. It leaves out types that weave or miss directions unless they are named, the two Ys, which lay the first highway in a way of their own, and the cloverleaf with C-D roads, which takes far more land than others (`Recipe.named`). When nothing fits, it tries once more with steeper roads (ramps 9 %, highways 6 %, other roads 8 %) and sets `steeper`. It doesn't when `ramp_slope` or `highway_slope` was changed, so asking for 7 % can fail where the usual 6 % succeeds.
- `Solver.Run` works on one type and doesn't try steeper roads.
- **Where the search begins:** with the usual sizes, then with sizes that are known to be good for that type and angle (`Starts.cs`, found on flat land with straight highways), then anywhere, then around the best few. Without these starts a turbine came out between 600 and 1,770 m wide.

## Roads beside the highways of a cloverleaf

A collector-distributor (C-D) road runs beside each side of a highway. It leaves the highway once, before the first ramp, and joins it once, behind the last one, so traffic between the loops weaves there and not on the highway (`Collector.cs`). The two types are one interchange with two starts, like the dogbone and the double roundabout: "Cloverleaf" begins without such roads and "Cloverleaf with C-D roads" with them at both highways.

| Setting | Usual | Range | |
|---|---|---|---|
| `cd_roads` | 0 or 3 | 0 to 3 | 0: none, 1: beside the first highway, 2: the second, 3: both. The search never changes it |
| `cd_lanes` | 2 | 1 to 2 | the search never takes 1 by itself: the [manual of Texas](https://www.txdot.gov/manuals/des/rdw/chapter-8--freeways--4r-/8-1-design-considerations/8-1-19-collector-distributor-roads.html) asks for 2 |
| `cd_gap` | 10 m | 6 to 30 | from border to border |
| `cd_lead` | 245 m | 120 to 400 | from the exit on the highway to the first ramp, and from the last ramp to the entry. 800 ft in table 7-1 of the [guide of Massachusetts](https://www.mass.gov/info-details/pddg-chapter-7-interchanges) |

- In a plan it is a `Track` of the kind `Ramp` with `collector` set, named `side A+` and so on. Outer ramps and loops begin and end on it as they do on a highway (`Track.Carries`).
- It has the height of its highway all along, and counts as that highway for bridges, tunnels, ditches and arrows (`Meeting.aside`).
- `cd_gap@side_A+` and `cd_lead@side_A+` set one of the four roads alone.
- A plan `weaves` unless both highways have such roads. A highway without them has the same weave as in the plain cloverleaf.
- Ctrl + click doesn't change its ramps into other kinds. That is only for a cloverleaf without these roads.

## Options from the design guide

They follow chapter 7 of the [guide of Massachusetts](https://www.mass.gov/info-details/pddg-chapter-7-interchanges).

| Setting | Types | |
|---|---|---|
| `roundabouts` | diamond, folded diamonds and partial cloverleafs | 0: none, 1: where the ramps of the first side meet the road, 2: the other side, 3: both. `ring_radius` is their size |
| `open_corner` | road cloverleaf | 0: loops in all four corners, 1 to 4: this corner has none, and its left turn crosses the road |
| `cross_angle` | diverging diamond | the angle at which the two directions of the road cross each other: 45, never below 40 by itself unless tight bends are allowed. The [manual of Texas](https://www.txdot.gov/manuals/des/rdw/chapter-14--alternative-intersections-and-intercha/14-10-diverging-diamond-interchange--ddi-/14-10-2-design-considerations.html) asks for 40 to 50 or more, and for bends of 46 to 91 m beside it; ours have 70 |
| `ramp_lanes`, `lane_drop`, `lane_back` | nearly all | see [the settings](#the-settings) |

**Two interchanges close together:** when the next interchange on an existing highway has its nearest ramp within 457 m (1,500 ft) of ours, one extra lane runs from its entry to our exit, or from our entry to its exit (`Plan.Tie`). Traffic then doesn't merge twice. No setting is needed. It takes a highway type with one lane more, and the highway has to be on its old height at that ramp. C-D roads don't run through two interchanges.

## More than four legs

`Recipe.spokes` says how many legs a type can have: 8 for the two roundabouts, 6 for the Pinavia, 0 for the others. `Site.spokes` holds the legs, each a `Spoke`: a highway or a normal road that ends at the middle (`half` 0), or one half of a highway that runs through (`half` 1 for `a`, 2 for `b`). `Site.Star` is true then, `joins` is `star`, and `Site.Angle` means nothing.

- **Roundabout with two levels:** one highway runs through on another level, all other legs end at the ring. **With three levels:** two run through. A through highway may turn by up to 30 degrees.
- **Pinavia:** every leg is a highway. With three or four legs nobody changes lanes; from five on two lanes stay on the ring, and some ways need one change.
- Legs too close together need a wider ring, and the refusal says how wide. At the same width, more legs have shorter ramps.
- The usual widths on flat land, evenly spread: roundabout with two levels 480 to 570 m, Pinavia 870 m with three legs and 1,450 to 1,630 m with six.
- Without `spokes` nothing changes: a crossing of two roads goes the old way with the same results.

## A highway that winds down

`Spiral` (`src/Solver/Spiral.cs`), `joins` is "climb". The layout is that of the Nanpu bridge in Shanghai.

- **Legs.** Each leg has a phase, its angle on the way round from where the bridge comes in, counted over all turns. Its ramp up joins there. Its ramp down leaves at the same angle, one or more turns lower: only after the last leg has joined, so that every leg passes under what lies above it. The leg that goes down last takes the highway itself.
- **Two-way highways** (`Highway.whole`). Both directions are one road, so the highway goes to the last leg as it is. Just before that a ramp of one lane leaves on the inside and goes on round for the other legs.
- **How tight** (`Tight`). The edge of a lower turn lies 3 m from the middle of the posts above, which is the least that the game takes. Where a pillar finds no place, the turns move apart metre by metre, and the last leg may go on round for a bit and bend back (`Swing`). When that doesn't help either, all circles get wider in steps of 10 m.
- **What is held.** `Plan.begins` puts a node where the circles begin and where each leg could end. With that a longer end moves no other pillar, and the search always uses the usual lengths.
- **`Plan.winds`** marks such a plan. Its roads cross themselves, so `Levels` leaves the heights alone, and what is a turn apart is no crossing.
- **Limit.** With three or more lanes in each direction there is no place for the pillars when the last leg goes out 15 to 45 degrees before it would pass under the bridge again. It says so.
- **Roads that are there.** Its ends don't join them yet: `legs` is refused.

## The settings

`Settings.List(recipe)` names the sizes of a type with their usual range and meaning, and `Settings.List(null)` the general ones. A player UI can build its sliders from `recipe.knobs`. `Settings.Set` takes one number, two for a range, or three for a range with the value to stay near to in the middle, and returns a sentence when a value is not allowed.

General settings, in metres, degrees and percent:

| Setting | Usual | | Setting | Usual |
|---|---|---|---|---|
| `joint_angle` | 15 | | `clearance` | 11 |
| `joint_length` | 30 | | `clearance_existing` | 11 |
| `extra_lane`, `entry_lane` | 140 each | | `max_height` | 40 |
| `leg_length` | 30 | | `leg_to_ground` | 0 |
| `leg_radius` | 700 | | `max_cutting` | 9 |
| `elevation` | 0 | | | |
| `ramp_slope` | 6 | | `longest_span` | 80 |
| `highway_slope` | 4 | | `pillar_gap` | 3.5 |
| `road_slope` | 6 | | `weave_distance` | 600 |
| `least_loop_radius` | 50 | | `compact`, `flow`, `low` | 1 each, 0 to 10 |
| `least_ramp_radius` | 65 | | `tries`, `variant` | 160 in a new `Site`, 1 |
| `ramp_lanes` | 1 | | `lane_drop`, `lane_back` | 0, 1 |
| `tight` | 0, see "Tight bends" | | | |

`ramp_lanes` 2 gives all ramps two lanes, but not the loops, whose bends are too tight for traffic side by side. Where such a ramp forks into two, it has three lanes before: the one in the middle leads both ways, which design manuals call lane balance. A highway gets two lanes more at such an exit or entry, also where three lead off. The ring of a Pinavia has its own lanes and ignores the setting.

`lane_drop` 1 ends the right lane of the first highway as its first exit, 2 that of the second, 3 both. The highway is a lane narrower from there, and with `lane_back` 1 gets the lane back as its last entry. With 0 it stays narrower beyond the interchange, but only a new highway: one that is there always gets its lane back. It takes three lanes at least, and does nothing at a Y, where all highways end. `Mouth.runs` marks such an exit or entry: its extra lane has no end.

`entry_lane` is the lane after an entry, `extra_lane` the one before an exit. Manuals of US states ask for longer entry lanes than exit lanes: at 60 mph about 170 m after a ramp and 310 m after a loop.

`compact`, `flow` and `low` say what matters more: a small interchange, gentle bends or low bridges.

`leg_length` (30 to 700) is what each highway and road goes on after the last thing that needs it. The way down from a bridge is much longer: at 4 % a highway that is 20 m up needs 500 m. With `leg_to_ground` 0, the default of the solver and of the tool since 0.2.0, new highways and roads may end on the bridge, right after the last ramp. That is 30 m after the last thing that needs the road, its merge lane included, on level land and on hills, after every change of a size, a level or the direction, and whatever `road_ends` says (owner, 29 December 2026: "it's far better if the interchange always ends where the enter and exit ramps connect to the highway"). So one direction of a highway may end on a bridge and the other on the ground: on a Stack 12 m apart. In 0.2.0 both went on until they were level, on hills up to 750 m further. An end that is pulled out comes down as steeply as the road may, 300 m for that Stack. Only on a hillside a leg can be cut before that. A longer `leg_length` goes on down the same slope, and with `leg_to_ground` 1 they end on the ground. A question from another mod that leaves it out gets 1, as in 0.1.0 (`Place.Given`). Highways that exist, legs that run into one, cuttings and tunnels, and the normal road still go all the way.

`leg_length@A_ahead` and the like set one end alone (`Plan.Stub` has the names, `Plan.tips` the open ends of a trimmed plan). Both directions of a highway end together.

**One leg led away alone** (`leg_from@` and the like, Shift + drag at a road end): `Stumps.Lead` lays the middle line of that road anew before the recipes run, and `Site.goals` says where the leg ends, without a name, because flips and types turn the names around. `Plan.Ends` cuts the road off there. Such a line has `Track.keeps`: lines beside it keep steps of exactly 5 m from the crossing, otherwise the bend at one end would move everything else by up to 5 m. `Plan.Fit` tries other places to begin on such roads, because its search can stray onto the bend.

**One leg bent with its ramps** (`leg_bent_ahead@` and the like, a drag at a road end: one curve, and with Shift an S, see `leg_bent_shape@`; owner, 29 December 2026; `src/Solver/Warp.cs`): the recipes lay the interchange beside the road as if that leg was not bent. Then `Solver.Judge` bends the ground under it, and every road, ramp and joint there goes along (`Site.bends`, `Warp.To`). So each ramp stays on its side and passes the same others, and hardly anything has to be searched anew. Between two legs it fades out, so the other legs stay. Heights are worked out afterwards.

- **The leg** (`Warp.Pulled`): an S up to 0.28 of its length to the side, one curve from about 0.63 on, and a mix between. It takes less of the S where a highway would bend tighter than 300 m (a road: 120 m), and never goes below 250 m (80 m).
- **The ramps** (`Warp.Fair`): what the ground adds to their bends is spread along them. How far is tried in three ways when a plan just misses a rule (`Warp.kWays`). For a road there is one way more: it is bent first and the interchange laid beside it. Diamonds, Single point and the other types in `Solver.s_Squarely` begin with that.
- **Too tight** (`Warp.Longer`): a ramp takes the least bend where it is too tight, and the rest of it makes up for that. When that isn't enough its joint moves out along the highway, up to 240 m. Otherwise the plan is refused.
- **The arms of a Y** lie closer together than their road, so `Site.arms` gives the angle and `Ends.OneSide` the line of each. For traffic on the left the place is mirrored and those lines go the other way round (`Warp.Same`).
- **The other ends** stay where they are shown with `stay` in `Trim` (`ends_stay` in a question), also on level land. When the ramps come nearer to one, its last piece gets shorter instead, down to 25 m.

`layers` says which of the two through roads lies on top. The first is highway A.

| `layers` | First road | Second road |
|---|---|---|
| 0 | as the type has it | |
| 1 | on the ground | on a bridge |
| 2 | on a bridge | on the ground |
| 3 | in a tunnel | on the ground |
| 4 | on the ground | in a tunnel |
| 5 | in an open ditch | on the ground |
| 6 | on the ground | in an open ditch |
| 7 | on raised land | on the ground |
| 8 | on the ground | on raised land |

`Recipe.layers` lists what a type takes: the Pinavia none, the two-level roundabout and the dogbone neither 4 nor 6, all others every one. `Layers.Of(plan)` tells what a plan has. A tunnel is at least 12 m deep where the other road passes, because the game digs an open cutting above that and can't lead a road on the ground over one. The same holds over any open cutting, also where sloping land makes one: the upper road has to count as a bridge for the game there, so it lies at least 9 m above the land. `max_cutting` doesn't count for a tunnel, and nothing goes deeper than 28 m. For 4 the Full Y needs steeper roads and more land than usual, and a semi-directional T other sizes. At the ends of its angles a trumpet has no tunnels, and a Full Y or T not number 4. On land that slopes by about 3 % the lower road follows the ground; on steeper land its joints can still lift it by some metres. An existing highway may be lifted or lowered too, between the nodes where it is replaced.

`level@left_out` puts one ramp on a level (`Stack.cs`): over so many of the roads that it crosses, the lowest first, and under the others. Both directions of a highway count as one road. The names are those of the ramp, as in `outer_radius@right_in`. Its ends stay at the height of the roads that they join, and between them it goes up to halfway along its length and evenly down again. Where it crosses a road away from its middle it still has the full clearance there. A ramp that is too short for its level would lift the highway at its end, so it is refused, with the name of the ramp. A level that contradicts `layers` is refused too. `Stack.Of(plan)` tells for each ramp that crosses something the level it has, and from which to which the order of the highways lets it get. Whether a level fits only trying shows. With the sizes of the plan held about half of the steps by one level fit, and with other sizes nearly all. In a turbine with a tunnel or a ditch the sweeps can't change place, because each is held by the next one.

A ditch is as deep as the clearance and a little more, about 11 m, and has no least depth of its own. The road over it stays on the ground on both sides and is a bridge only where it crosses. The game would refuse that by its own measure, so whoever builds the plan has to tell it which roads lie on the ground and which are bridges (docs/game.md, "Open ditches"). `Layers.Rise` tells how high a road stands above the ditch, for its pillars and pieces. A ditch can't pass under a road that is there already and stays.

Raised land (7 and 8) has the lines and heights of 2 and 1. Only what carries the roads differs: all roads that are up lie on banks, the ramps too, and are bridges only where they pass over another road. There `Layers.Rise` counts from the lower road and its banks, across the whole width of the upper one, because on a slant the border is over the other road long before the middle is. A highway that is there on a bridge can't get raised land, because it isn't built anew. Whoever builds the plan has to raise the land and tell the game what is a bridge (docs/game.md, "Raised land").

Where a highway ends at another one, its lanes end and begin on one side only, so that nobody weaves into a lane from both sides. The left lane of the highway goes on as the ramp and the right ones end, so that traffic merges to the left: the design manuals of Texas (8.1.6.2) and California (504.3 and 504.6) ask for that side. The ramp from the other highway becomes its right lane, and the others open to the left of it; for that no manual was found that names a side. With traffic on the left it is the other way round. So the line of such a ramp begins or ends beside the middle of the highway: 4 m with three lanes, 8 m with five (`Plan.Over`). A Y goes on with two lanes instead of one. The node lies halfway between the two.

`Plan.swapped` names the crossings where a search found it better to swap the usual upper and lower road. Only some tries of a search look for that, so a question with all sizes of a plan needs `Site.swapped` as well to get the same bridges again. Where that order does not fit, one bridge is changed, and only where that is not enough all are chosen anew. An entry that ends in ` up` is a joint on a bridge. The game wants a joint on the ground or at least 5 m up, so there is a jump of the legs there: up at 1.2 m, and down again only at 0.5 m, so that a drag does not go to and fro. The sizes are rounded to three digits before a plan is built: with those that it tells, the same plan comes out.

Heights follow a size without steps, although they are worked out every 5 m: a meeting knows where between two points it begins and ends (`Meeting.alongIa`), and the point just outside is lifted by as much as the slope needs. The test `dragged:` moves the sizes of every type in steps of 0.5 m and tells how far a road end goes at most. What still jumps are outer ramps that are laid elsewhere (`Crossings.s_Near`) and joints that go up or down.

The SPUI has sizes of its own: `turn_radius` (left turns in the middle, usually 36, at least 25), `slip_radius` (right turns), `road_distance` (where the right turns meet the road) and `road_over` (1: the road passes over the highway, 0: under it). `least_ramp_radius` doesn't count for its turns at the lights.

The double roundabout and the dogbone are one interchange with two presets. They have the same settings, and `dogbone` shapes one into the other: 0 is two roundabouts with a two-way road between them, and from 1 on they are one closed one-way road, at one height all along, whose round ends narrow with a bend of 30 m; at 100 that bend is 80 m. So there is one jump, from 0 to 1, where the inner side of each ring goes. The search keeps the preset (0 or 100) unless `dogbone` is given (`Knob.preset`). `ring_radius` is the bend of the roundabouts or round ends (usually 32 or 40, at least 24), and `neck_width` how far the middles of the two directions of a dogbone are apart over the highway (24, at least 18). `road_distance` goes to the middle of each end, and with wide bends it has to be longer: a refusal says how long. Opened, neither takes `layers` 4.

The semi-directional T, the evenly split Y and the narrow Y are one interchange with three presets. `arms` is the angle between the two arms of the first highway: 180 is the T, 120 an even split, and 25 the narrowest. The arms bend away from the highway that ends, so each lies as far to the side as the other. All ramps leave and join on the right, in every shape.

- **From 135 on** the first highway runs through, in a bend of at least 510 m, and the interchange is a T.
- **From 90 to 135** all three highways are alike (`Split`). Each ends in the middle: one ramp goes straight on from its end, and the other one leaves it before that on the right.
- **Below 90** traffic between the arms would have to turn sharply. It leaves on the right instead, goes a long way around on the outside, past the highway that ends, and comes in from the right again. `around_radius` is the bend of that way. With `outside` 1 the ramps of both directions do so, with 0 one of them turns between the arms.

At 135 and at 90 the ramps change over from one shape to the other. Between those places each ramp follows the angle, and all the sizes can often be kept. The highway that ends has to lie at least 6 degrees beside each arm. Where a right turn has no room before the other ramp begins, it gets a wider bend or runs beside its highway for a while; `ramp_settings` tells the bend that came out. A Y below 135 has no through roads, so it takes no `layers`. Highways that are there, or run into some that are, lie as they lie: then `arms` is what was measured there, and the T is built. A first highway that bends towards the space between the arms can bring them too close together, and then nothing fits. `arms` and `outside` keep their preset in the search unless they are given.

A plan can also have a kind of its own for each ramp (`src/Solver/Mixed.cs`). The name of such a type says what it is: `Mixed crossing LFSF` has a letter for each left turn (L loop, F flyover, S sweep around the middle), and `Mixed diamond Da` one for each side of the highway (D plain ramps, a loop onto the highway, b loop off it, A and B the same with both plain ramps too). They are not in `Solver.Recipes`, so nothing tries or lists them unasked; `Solver.Find` makes one from its name. `Mixed.Next` tells what a ramp can become. Two loops side by side weave, so it only leads there where they weave already. Not every order of flyovers, sweeps and loops fits everywhere, mostly because of slopes or because an outer ramp would have to go too far out; `type=mixed` prints those without a plan at a right angle. In a mix the swing of the sweeps is called `sweep_swing`, so that flyovers keep theirs.

The Turbine's `sweep_roundness` goes from 0 (each left turn a long oval loop) to 100 percent (nearly one circle around the middle), and `sweep_size` is the distance from the crossing to where the left turns cross the highways in every shape. `Crossings.Sweep` turns the two into a bend and the straights beside it. On exactly one circle each ramp would run along above the next one, with no room for pillars, so 100 stops a little before that. Unless a roundness is given, the search looks from 10 to 50 percent, where a Turbine is smallest: about 610 m wide at a right angle, 670 m on a slant. A rounder one needs more room, up to about 870 m. So the player's tool holds the other sizes when the slider moves, and lets them give way where they have no room, as with every setting. With a wish for the size of the whole, for the order of the two roads (`layers`) or for the level of one ramp, the settings marked `gives` are free over their whole range.

The right turns of a Turbine split off beside the left turns and rejoin after one bend (`Crossings.Beside`). Between straight highways a plan without room for that is refused, because other sizes have it. Where a highway bends, or one ramp has a level of its own, they may go around the outside instead, which gets much wider. In the wide corners of a slant (more than 110 degrees) they may also run between the crossing and the left turns, as before.

The Pinavia's `ring_roundness` goes from 0 (a square ring with rounded corners) to 100 percent (a circle), and `ring_size` is the distance to its sides in every shape. `Loop.cs` works the line out. The search takes rings from 260 m, because there every shape fits near a right angle on level land, so the roundness can be changed with the other sizes kept. From 200 m may be asked for: that small, only squarer ones fit. A type's setting marked `hard` takes nothing beyond its range.

## Pulling and moving one ramp

`Pull.cs` changes the line of one ramp after the plan is laid out. The settings belong to a ramp, as in `pull_aside@left2`:

| Setting | What it does |
|---|---|
| `pull_at@…`, `pull_aside@…` | the place at that part of its way (0.05 to 0.95, along the traffic) goes that many metres to the right, and the whole ramp bends along |
| `move_aside@…`, `move_ahead@…` | the whole ramp goes that many metres to the right and ahead, seen from its middle, and keeps its shape as far as its ends let it |

With traffic on the left, aside counts to the left. Metres are real ones, not from the mirrored plan the solver works with; `Pull.Turned` converts between the two.

The ramp is a line of 60 to 240 pieces with a bend at each. A pull looks for the line with the least change of bend along the way that goes through the place, leaves both roads as before and is nowhere tighter than the type allows. The ends slide along their roads only when it would get too tight. A move is the other way round: the ends slide freely, and seven places along the ramp hold it to its shape. An end that has no more room stays, and the ramp stretches there. An entry and the exit after it never come closer to each other, because traffic changes lanes between them: about 140 m between two loops of a cloverleaf. A move ends when the middle of the ramp stays behind by more than 5 m and 15 % of the way. When something can't be done in full, it goes as far as it can, and the answer says how far that was.

The rest of the interchange is laid out as if nothing was pulled. Then a right turn gives way where a loop needs its room (`Pull.Beside`), so pulling doesn't make the others jump. Known: a Stack with a flyover pulled by about 50 m has no such room and lays one right turn anew, about 100 m away.

## Tight bends

By default no ramp bends tighter than on real roads: 65 m, loops 50 m. With `tight` 1 sizes may go below that. The player's tool sets it when "Allow tight bends" is on in the game's options (`Sheet.Tight`), which also gives the sliders and points lower ends (`Knob.Tightest`, `Sheet.Across`).

- **Realistic first.** `Solver.Choose` searches as ever. Only when nothing fits, or the wished `size` isn't reached within 5 %, it searches again in `Site.Tighter`: bends from 25 m, extra and entry lanes of 80 m, joints of 20 m, distances down to half their least, slopes as in `Steeper`. So a new interchange starts as large as without the switch, and without `tight` all plans are the same as before.
- What was set by name (`least_ramp_radius`, a slope, `extra_lane`) stays. All other checks hold: clearance, pillars, slopes, exits before entries.
- **`tight` 2** goes there at once. A plan with `tighter` needs it to come out the same again, because its joints and lanes are shorter. The tool sends it while it holds the sizes of such a plan.
- Plans whose joints take up a whole piece, or with a piece more than 1.4 m beside its line, score worse there.
- Ramps can be pulled down to 25 m as well.

The game's own check for tight curves only counts for rail tracks (`Game.Net.ValidationHelpers.ValidateLane`). How the game takes the smallest ones **has not been seen yet**.

## The answer

`Answer.plans` has up to five plans, best first. `Why` is the most frequent reason when there is none, such as "too steep to fit: left1 has to pass over A+ at 9.6,126.2". Where metres are missing, it tells the try that came closest.

`Solver.Closest` is for a place where nothing fits. It goes the same way with `Site.lenient`, and where a rule is broken it notes that in `Plan.faults` and goes on; the plan with the least weight of faults is best. What keeps a plan from being drawn at all is let go step by step (`Nearest.cs`): bends tighter than allowed, a road made longer than there is room for, slopes up to three times as steep, and at last a crossing where one road runs through the other. A plan of the usual search has `faults` null.

`Reach.Of` says how far one setting can go while all others keep their values: the panel's marks. It goes from the value to each end in six strides and then halves the last one, so it can miss a gap between two strides. One look takes 5 to 100 ms in the cloud, all marks of a type 0.5 to 12 s on two threads there.

`Answer.fault` is set when the solver itself broke on a try. That try is left out and the other types go on. Log it: it is a bug.

Of a `Plan`, useful for a UI: `type`, `Size`, `Top` (highest road above the ground), `used` (the sizes it took, rounded to 0.1), `tracks` (every road as points 5 m apart, with heights, good for drawing), `onRoads` (pillars that would stand on a road; the game refuses such a plan).

Of `Pieces`:

- `bits`: roads between two nodes, each a Bézier curve `a b c d` with heights. Traffic runs from `a` to `d`. `lanes` includes extra lanes. `track` names the road it belongs to: `A+` and `A-` are the two directions of the first highway.
- `nodes`: the places where they meet. `from` and `to` are numbers in this list. A curve can end a few metres beside its node, where lanes run straight on.
- `lights`: the nodes that need traffic lights (the middle of a SPUI). The solver only names them; the mod has to set them.
- `Bit.banTo` and `Bit.banFrom`: turns that must be banned at the end and at the start of that road. Also for the mod to set.
- `Drives(from, to)`: whether traffic gets from one road to another.
- `PostList.Of(pieces)`: where the game is expected to put pillars. `room` below 0 means on a road.
- `Looks.Of(plan, pieces)`: angle, height and slope at each joint.

`Trim` and `new Pieces` change the plan. Do each once, `Trim` first.

A new road ends at the first place past all ramps where it lies on the ground. On hills there are several, and the first of them comes and goes with every small change of a size, by hundreds of metres. So `Trim` takes `shown`, which is `Plan.rests` of the plan on the map: the end stays as far from the last thing that needs the road as it is there (`Plan.Rest`), so it moves only along with that. With `moving` it stays also where the road is a bridge there, and without it goes to the nearest place on the ground. With `stay` it never comes nearer to the crossing and stays on its bridge.

New highways are drawn 1,500 m each way and cut by `Trim`. Roads that pass through are in the way only where the highway is really built (`Plan.Keep`), so several interchanges fit on one new highway when each gets the others' roads as `planned`. How close they can be depends on the types and on `highway_ends`.

## How long it takes

**About five times as fast since 26 December 2026, with the same plans.** All types together, 120 tries each on flat land, took 71 s and now take 14 s with two processors, a Turbine 13 s and now 1.2 s. The table below is older.

What to keep when you change the solver:

- **Several processors:** `Solver.Run` works out the next tries of one type at the same time (`Ahead.cs`), as if none of them changed where the search looks next, and does those again where one did. So the result is the one that one processor gives, and the solver test compares the two. A recipe and all that judges a plan therefore run on several threads at once: they may change their own plan, but nothing in the site and nothing static. The one exception is the smoothed land of the last few places (`Grade`), behind a lock and compared by content. All searches together take half of the processors (`Processors.most`).
- **Inner loops:** heights, meetings, bends and pieces are worked out thousands of times for one plan. There, no texts, lists, `Linq` or lambdas, and `x` and `z` by hand instead of `V`: the game's runtime does not make those cheap. Texts for a refusal are made only once it is known that they are needed.
- **Hopeless heights:** with `Site.hurry`, `Rough` first looks only at crossings and joints, all together. It throws out nothing that fits and finds about 95 % of what doesn't (131 of 137 thousand, on made-up hills), which takes about 30 % off a question while something is dragged. Roads fail because they ask heights of each other in a circle, so a check of one crossing alone finds next to nothing.
- **Right turns inside the loops:** a right turn that is given back with `outer_inside` folds in under the loops and sweeps of its corner when `outer_distance` asks for a place at least 10 m inside their edge (`Crossings.Insides`, `Corner.Inside`; owner, 27 December 2026: "Fold instead of jumping"). It gets ends of its own on both highways, about where the ordinary shape around the outside has them. A bend of 200 m beside each highway leads to a tighter one in the middle, which lies where it was asked to. It never lies closer than 22 m to the edge, because there it has no length to get under. Its rank is the lowest of all (`kUnder`): a sweep rises on its way, and a right turn over its lower half and under its upper half would have to change over within a few metres. Asked further in than it can go it stays at the last place with room, and it never goes further in than 55 % of the way to the edge (`kDeepest`), because there a highway between two of them has no room for its pillars. In a Turbine with pulled sweeps it folds from 238 m to 204 m and gets as far as 144 m, on slopes of up to 9.7 %. `outer_inside` says how it lay when the pull began, so the same place gives the same shape however the mouse got there, except 4 m of slack where it folds. With 2 it lay beside a sweep from the start: then it stays an ordinary one as long as there is room for that. Those that lie alike fold together or not at all. A level above the ground works inside too (`level@right1`), with its ends 100 m further out for the climb. While it is pulled outside again the level waits, and it is gone when the pull ends there. One that shares its exit or entry with a flyover or sweep doesn't fold (Stack, Three flyovers and a loop, two corners of a Cloverstack, a Turbine until its right turns are pulled around the outside): it would need its own exit beyond the flyover's, 50 to 250 m further out, and the interchange would take up to twice the land (the owner chose "Only where it saves land", 27 December 2026). Pulled inward it stays an ordinary one and stops at its limit: `outer_most` says how far out it may lie at most, and no other size gives way for it (`Choice.Inward`). Folding saves 38 % of the land inside the right turns of a Cloverleaf, and 32 % with C-D roads and in the Turbine with pulled sweeps. It saves nothing along the highways. Types without loops or sweeps in the corner (Trumpet, T, Y, diamonds, partial cloverleafs, roundabouts) have nothing to fold under.
- **Right turns of a shape that is shown:** with `Site.turns` each right turn of a crossing keeps its six numbers (`Corner`) and follows the ramps and highways that it joins. `RightTurns` moves one that lies in another's way to the nearest place that is free. Then all roads get their heights together, as in a new plan. Only where that fails do the others get theirs without right turns, and each right turn then climbs between them on its own: over or under each road it meets, on the slopes that are allowed, with its joints all on the ground or all on a bridge. New plans don't use any of this. Tried with 33 pulls on the four largest types: a right turn that turned out too steep was so because it shares its end with a flyover high up, not because land was missing.

Measured before that with mono on 4 cloud processors, flat land, right angle. **Not measured inside the game**, where Unity's own runtime and the running city change the numbers.

| | First plan | 120 tries | One try with fixed sizes |
|---|---|---|---|
| Diamond, partial cloverleafs, double roundabout, dogbone, two-level roundabout | 0.02 to 0.05 s | 0.8 to 1.9 s | 20 to 60 ms |
| Single point (SPUI) | 0.1 s | 2 s | 80 ms |
| Trumpet | 0.1 s | 2 s | 110 ms |
| Cloverleaf | 0.3 s | 2.4 s | 310 ms |
| Full Y, semi-directional T | 0.05 to 0.1 s | 5 to 11 s | 50 to 480 ms |
| Turbine, Cloverstack, Stack, three flyovers | 0.6 to 1 s | 11 to 21 s | 500 to 700 ms |
| All types for two highways (`Choose`) | 0.7 s | over 40 s, where the example stops | |

The version that was last seen in the game (Subcontractor 2d8be0f) needed about half as long for the big types. The new search looks harder and finds smaller ones. Lower `tries` where speed matters.

**Measured on that older version:** turning an interchange in steps of 1 degree over 10 degrees with **all sizes kept** still fitted at every step for the diamonds, the trumpet, the stack and the cloverstack. It fitted at only 4 of 11 steps for the turbine, 2 of 11 for the Pinavia and 1 of 11 for the other trumpet. So a live preview needs small ranges around the last sizes, not fixed ones.

## Tests

`tests/run.sh` builds the solver with `mcs` and runs `tests/SolverTest.cs`. It checks every type over its angles, on curves, hills and slopes, at the ends of every setting, with railways, and joined to existing highways. Each plan is checked again by simpler means: gaps, slopes, clearance, joints, pillars, and that every direction can be driven.

| Command | What |
|---|---|
| `tests/run.sh` | everything, 13 to 17 minutes on 4 processors |
| `tests/run.sh 0/18` to `17/18` | one part of it, for spreading it out |
| `tests/run.sh place`, `slopes`, `stumps` | only cases of that kind |
| `tests/run.sh hills` | hills and everything after them in the list: slopes, railways, traffic on the left and more |
| `tests/run.sh stars` | three to eight legs. Takes `type=Roundabout` or `type=Pinavia` as well |
| `tests/run.sh roads` | normal roads of 16 to 40 m that cross a highway, about two minutes |
| `tests/run.sh type=SPUI` | the cases that are the same for each type, for one type. Takes a part as well: `type=SPUI 0/4` |
| `tests/run.sh type=mixed` | the types of `Mixed`: every pair of sides of a diamond, and every set of left turns without two loops side by side, at five angles |
| `tests/run.sh <file>` | answers one saved question, with all types for that junction. See the bug below |

Last full run, on this copy: 1,647 cases, 1,122,535 checks passed, none failed. 1 of 105,265 predicted pillars stood on a road. The lines "nothing fits" are not failures: at the end of a range that can happen, and the solver says why.

`Case.Write(site, type)` turns a question into text and `Case.Read` reads it back. When something fails in the game, save the question there and replay it here. **Bug:** the text doesn't say whether the second highway ends (`Site.ends`), so a question for `highway_ends` comes back as two highways that cross. Set `ends` yourself after `Read`, or fix `Case.cs`. The type in the file has to be empty or a full name; with only a word, the test answers nothing.

Such files hold the terrain of the player's city, so don't publish them.

`tests/BenchCases.cs` holds the questions of Subcontractor's test batch in the real game: 403 now. `BenchSolver.cs` adds 6 more that join existing highways. The last run in the game had 389 in all, before the SPUI came. It still has Subcontractor's namespace `CityMcp`.
