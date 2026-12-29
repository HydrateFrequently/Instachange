# Traffic rules of each type

At a junction the game lets traffic go from every road into every other one, and turn round. Instachange builds an interchange with only the ways that are meant. `src/Tool/Rules.cs` works them out from the plan, so they hold for every size and angle, and for traffic on the left. **Not seen in the game yet.**

## How it decides

1. Nobody turns round, and nobody crosses from one ramp straight to another.
2. A turn between road and ramp is left out when another ramp leads to the same place: a ramp for right turns is then only for right turns. The sharpest turns go first.
3. Nothing is left out that somebody needs to get from one road to another. The tests check that for every type.
4. At junctions each lane keeps to itself straight on. A ramp joins only the lane beside it, and only that lane leads onto a ramp. Traffic leaves a ring from its outer lane.

Merges and splits of one-way roads stay as the game makes them.

## The law behind it

The owner asked for rules from real traffic law, the part that is more or less the same everywhere. The base is the two Vienna Conventions of 1968, on [road traffic](https://jus.uio.no/english/services/library/treaties/07/7-02/road-traffic-consolidated.html) (RT) and on [road signs and signals](https://likumi.lv/ta/en/starptautiskie-ligumi/id/718-convention-on-road-signs-and-signals) (RS). The British [Highway Code](https://www.gov.uk/guidance/the-highway-code/index) (HC) and the American [MUTCD](https://mutcd-dr.fhwa.dot.gov/pdfs/11th_Edition/Chapter2b.pdf), 11th edition, are the cross-check.

| Rule | Source |
|---|---|
| Ramps give way to the highway; where a ramp brings its own lane nobody waits | RT 25(2); HC 259 |
| Ramps give way where they meet a road | RS 10(2), sign B,1; MUTCD 2B.10: consider yield signs first |
| No stop signs. They are for places with a poor view (MUTCD 2B.11), and a plan can't tell. American off-ramps often have one | RS 10(3) leaves it to the authorities |
| Traffic on a roundabout goes first | HC 185; MUTCD 2B.10. RT has no rule of its own for it, so it takes the give-way signs of RS 10(2) at every entry |
| No traffic lights where no ways cross, as at a roundabout | MUTCD 2B.06: the least control that is safe. **A choice, not law** |
| Who turns across the oncoming traffic has a green light alone | RS 23. **Stricter than the law**, which also lets him wait for a gap |
| People cross with the traffic that turns, which lets them go first | RT 16(2), 21 |
| Right turns from the right lane, left turns from the left lane | RT 16(1); for a ring also HC 186 |
| No turning round on highways | RT 25(1)(b) |
| No turning round on the crossing road either | **Not law**: allowed there unless a sign forbids it (RS, sign C,12). The owner's pictures |
| A ramp only leads where it is meant to, so not straight across from an off-ramp onto the on-ramp | **Not law**: none of these sources forbids it. The owner's pictures |
| Lower speeds in bends | **Not law**: how ramps are usually signed |

## One round of lights, and lanes that lead there

`src/Tool/Flow.cs` adds this to junctions with phases. The owner asked for it on 26 December 2026.

**Green times.** Traffic Manager ends a green light once it has lasted longer than the cars of the last four seconds ask for: their number for each second, times a multiplier. With its usual multiplier of 1 that is nearly always after about 6 seconds, however many wait. Here the multiplier comes from the lanes, so that one full road keeps its green for up to 30 or 40 seconds, and a green ends early when few come. The least time covers the walk across the road. When the next phase is chosen, a ramp with one lane counts as much as a road with eight.

**Linked junctions.** At a diamond both junctions share one round:

1. The road, both directions, at both junctions.
2. Always right after it: whoever stands between the junctions, with the turns onto the ramps.
3. Both off-ramps. After them the road always comes next, which takes along who came from the ramps.

Other types keep one round for each junction. No ramp with lights leads onto the road between theirs, it is 180 to 300 m long, and in the model below traffic waited less that way. Junctions more than 400 m of road apart are never linked.

**Lanes.** Needs the Traffic mod.

- A turn with a green light of its own gets its own lane when the road has at least two in each direction. It gets two when the road has four and the ramp two. Otherwise the first car that waits to turn stops everybody behind it.
- That lane already begins at the junction before. Who comes from a ramp there gets the lane beside it, because nobody drives back onto the highway.

**The model.** `tests/api.sh flow` drives an hour of cars through the lights as Traffic Manager runs them, half a car a second for each lane. It is a rough model, not the game: it is there to compare. Cars from each side of a diamond with two lanes each way: 720 an hour, and 360 on each ramp.

| | cars through | mean wait |
|---|---|---|
| the usual phases of Traffic Manager | 1739 | 349 s |
| green times that fit the lanes | 2149 | 39 s |
| linked as well, as built | 2167 | 36 s |

With half as many cars the wait is a little longer than with the usual phases (23 s, not 18 s), because each green lasts longer.

Read from Traffic Manager 1.0.3 and compared with the source of 1.0.4 on GitHub: the lights run the same way in both.

## What sets it

| | With | Without |
|---|---|---|
| Who may go where | the Traffic mod: lane by lane | the game's forbidden turns. They can't forbid everything: turning round only goes together with all turns across the other direction |
| Who gives way | the Traffic mod: right of way, give way | traffic lights where a ramp ends across a road |
| No needless lights | the game's own setting, at roundabouts and where ramps only join | the same |
| Light phases, their times, linked junctions, slower bends | Traffic Manager | the game's own phases and speeds |

Both mods are found by the names of their types (`src/Mod/OtherMods.cs`). When an update changes one, it is left alone and the log says so. Limits:

- Traffic doesn't take its own lane connections together with the game's forbidden turns, so those are removed where it has connections.
- A road that the player later joins to a junction with phases from Instachange has no green light until the player gives it one in Traffic Manager.
- Turning round at a road's end further out, and round a roundabout, stays possible.

## Interchanges that are there already

The tile "Clean up traffic rules" gives the same rules to interchanges that are in the city, whoever built them. **Not seen in the game yet.** The owner asked for it, with a warning and a save before anything changes.

- **The order** (`src/Mod/CleanSystem.cs`): a warning with the number of junctions, then a normal save under a new name with the date, then the changes. When the save fails nothing changes. It is no autosave of the game, because the game deletes the oldest of those.
- **One interchange** by a click on one of its roads, **or the whole city** by the button in the panel.
- **How it finds them** (`src/Tool/Existing.cs`): from the road that was clicked it follows ramps without limit, a highway for 1,300 m and a road for 500 m to the next ramp, and so on from junction to junction, up to 1,200 pieces of road at a time. A ramp is a road with one direction that leaves or joins a highway. A highway without a ramp that is shorter than 1,500 m between two others counts as a ramp too, which changes little. A ring is a round of one-way roads in gentle bends.
- **What stays as it is**: junctions of ordinary streets, the game's own roundabouts, level crossings, and every junction where somebody has set turn bans, traffic lights, lane connections, a right of way or a group of lights. Interchanges that Instachange built with its rules are among those.
- A way from ramp to ramp across a road stays when it is the only one from a highway to another.
- The tests put every type into a city without its plan, and compare the rules at each junction with those of the plan.

## The junctions

Traffic on the right, at a right angle, with the first highway from south to north. Places are metres to the east and north of the middle. This is what `tests/api.sh movements` prints for junctions with a road and for roundabouts. Phases are numbered in the order of the `green` lines.

### Diamond

```
at 70, 0 (junction)
  from road east: road west (straight), on A+ (90 right); first; bans Left
  from road west: road east (straight), on A+ (90 left); first
  from off A+: road east (90 right), road west (90 left); yield; bans Straight
  green: road east Right, Straight, road west Right, Straight; walk: off A+, on A+
  green: road west; walk: off A+, on A+
  green: off A+; walk: road east, road west, on A+
at -70, 0 (junction)
  from road east: road west (straight), on A- (90 left); first
  from road west: road east (straight), on A- (90 right); first; bans Left
  from off A-: road east (90 left), road west (90 right); yield; bans Straight
  green: road east Right, Straight, road west Right, Straight; walk: off A-, on A-
  green: road east; walk: off A-, on A-
  green: off A-; walk: road east, road west, on A-
round of lights at 70, 0 and at -70, 0
  phases 1 and 1: 3 to 40 s, 40 s for each car a second; the next one follows
  phases 2 and 2: 8 to 40 s, 40 s for each car a second
  phases 3 and 3: 5 to 40 s, 80 s for each car a second
lanes only for the turn at 70, 0 from road west
beside the turning lanes at 70, 0 from off A+ to road west
lanes only for the turn at -70, 0 from road east
beside the turning lanes at -70, 0 from off A- to road east
```

### Double roundabout

```
at 99, -0 (junction) without lights
  from road in: ring A+ (90 right); yield; bans Left
  from ring A+: road in (90 right), ring A+ (straight); first
at 41, -0 (junction) without lights
  from road: ring A+ (90 right); yield; bans Left
  from ring A+: road (90 right), ring A+ (straight); first
at -41, -0 (junction) without lights
  from road: ring A- (90 right); yield; bans Left
  from ring A-: road (90 right), ring A- (straight); first
at -99, -0 (junction) without lights
  from road out: ring A- (90 right); yield; bans Left
  from ring A-: road out (90 right), ring A- (straight); first
at 70, 29 without lights
  from ring A+: ring A+ (straight), on A+ (90 right)
at 70, -29 without lights
  from ring A+: ring A+ (straight); first
  from off A+: ring A+ (90 right); yield
at -70, 29 without lights
  from ring A-: ring A- (straight); first
  from off A-: ring A- (90 right); yield
at -70, -29 without lights
  from ring A-: ring A- (straight), on A- (90 right)
```

### Dogbone

```
at 175, -1 (junction) without lights
  from dogbone: dogbone (straight), road in (89 right); first
  from road in: dogbone (91 right); yield; bans Left
at 122, 52 without lights
  from dogbone: dogbone (straight), on A+ (56 right)
at -119, 52 without lights
  from dogbone: dogbone (straight); first
  from off A-: dogbone (70 right); yield
at -175, 1 (junction) without lights
  from dogbone: dogbone (straight), road out (89 right); first
  from road out: dogbone (91 right); yield; bans Left
at -124, -52 without lights
  from dogbone: dogbone (straight), on A- (56 right)
at 122, -52 without lights
  from dogbone: dogbone (straight); first
  from off A+: dogbone (70 right); yield
```

### Half diamond

```
at 70, 0 (junction)
  from road east: road west (straight); first; bans Left
  from road west: road east (straight); first; bans Left
  from off A+: road east (90 right), road west (90 left); yield
at -70, 0 (junction)
  from road east: road west (straight), on A- (90 left)
  from road west: road east (straight), on A- (90 right); bans Left
  green: road east Right, Straight, road west Right, Straight; walk: on A-
  green: road east; walk: on A-
  green: ; walk: road east, road west, on A-
round of lights at -70, 0
  phases 1: 3 to 40 s, 40 s for each car a second
  phases 2: 3 to 40 s, 40 s for each car a second
  phases 3: 5 to 9 s, 1 s for each car a second
beside the turning lanes at 70, 0 from off A+ to road west
lanes only for the turn at -70, 0 from road east
```

### Partial cloverleaf A

```
at 150, 0 (junction)
  from road east: road west (straight), on A+ (90 right); first; bans Left
  from road west: road east (straight); first; bans Left
  from off A+: road east (90 right), road west (90 left); yield; bans Straight
at 67, 0 (junction) without lights
  from road east: road west (straight); bans Left
  from road west: road east (straight), loop A+ (40 right); bans Left
at -67, 0 (junction) without lights
  from road east: road west (straight), loop A- (40 right); bans Left
  from road west: road east (straight); bans Left
at -150, 0 (junction)
  from road east: road west (straight); first; bans Left
  from road west: road east (straight), on A- (90 right); first; bans Left
  from off A-: road east (90 left), road west (90 right); yield; bans Straight
```

### Partial cloverleaf B

```
at 150, 0 (junction)
  from road east: road west (straight), on A+ (90 right); first; bans Left
  from road west: road east (straight), on A+ (90 left); first
  from off A+: road east (90 right); yield; bans Left, Straight
  green: road east Right, Straight, road west Right, Straight; walk: off A+, on A+
  green: road west; walk: off A+, on A+
  green: off A+; walk: road east, road west, on A+
at 67, 0 (junction) without lights
  from road east: road west (straight); first; bans Left
  from road west: road east (straight); first; bans Left
  from loop A+: road west (40 right); yield; bans Left
at -67, 0 (junction) without lights
  from road east: road west (straight); first; bans Left
  from road west: road east (straight); first; bans Left
  from loop A-: road east (40 right); yield; bans Left
at -150, 0 (junction)
  from road east: road west (straight), on A- (90 left); first
  from road west: road east (straight), on A- (90 right); first; bans Left
  from off A-: road west (90 right); yield; bans Left, Straight
  green: road east Right, Straight, road west Right, Straight; walk: off A-, on A-
  green: road east; walk: off A-, on A-
  green: off A-; walk: road east, road west, on A-
round of lights at 150, 0
  phases 1: 3 to 40 s, 40 s for each car a second
  phases 2: 3 to 40 s, 40 s for each car a second
  phases 3: 5 to 40 s, 80 s for each car a second
round of lights at -150, 0
  phases 1: 3 to 40 s, 40 s for each car a second
  phases 2: 3 to 40 s, 40 s for each car a second
  phases 3: 5 to 40 s, 80 s for each car a second
lanes only for the turn at 150, 0 from road west
lanes only for the turn at -150, 0 from road east
```

### Partial cloverleaf A, two ramps a side

```
at 190, 0 (junction)
  from road east: road west (straight); first; bans Left
  from road west: road east (straight); first; bans Left
  from off A+: road east (90 right), road west (90 left); yield
at 90, 0 (junction)
  from road east: road west (straight), loop A+ (140 left)
  from road west: road east (straight), loop A+ (40 right); bans Left
  green: road east Right, Straight, road west Right, Straight; walk: loop A+
  green: road east; walk: loop A+
  green: ; walk: road east, road west, loop A+
at -90, 0 (junction)
  from road east: road west (straight), loop A- (40 right); bans Left
  from road west: road east (straight), loop A- (140 left)
  green: road east Right, Straight, road west Right, Straight; walk: loop A-
  green: road west; walk: loop A-
  green: ; walk: road east, road west, loop A-
at -190, 0 (junction)
  from road east: road west (straight); first; bans Left
  from road west: road east (straight); first; bans Left
  from off A-: road east (90 left), road west (90 right); yield
round of lights at 90, 0
  phases 1: 3 to 40 s, 40 s for each car a second
  phases 2: 3 to 40 s, 40 s for each car a second
  phases 3: 5 to 9 s, 1 s for each car a second
round of lights at -90, 0
  phases 1: 3 to 40 s, 40 s for each car a second
  phases 2: 3 to 40 s, 40 s for each car a second
  phases 3: 5 to 9 s, 1 s for each car a second
beside the turning lanes at 190, 0 from off A+ to road west
lanes only for the turn at 90, 0 from road east
lanes only for the turn at -90, 0 from road west
beside the turning lanes at -190, 0 from off A- to road east
```

### Folded diamond

```
at 212, 0 (junction)
  from road east: road west (straight), on A+ (90 right); bans Left
  from road west: road east (straight), on A+ (90 left)
  green: road east Right, Straight, road west Right, Straight; walk: on A+
  green: road west; walk: on A+
  green: ; walk: road east, road west, on A+
at 90, 0 (junction)
  from road east: road west (straight); first; bans Left
  from road west: road east (straight); first; bans Left
  from loop A+: road east (140 left), road west (40 right); yield
at -90, 0 (junction)
  from road east: road west (straight), loop A- (40 right); bans Left
  from road west: road east (straight), loop A- (140 left)
  green: road east Right, Straight, road west Right, Straight; walk: loop A-
  green: road west; walk: loop A-
  green: ; walk: road east, road west, loop A-
at -212, 0 (junction)
  from road east: road west (straight); first; bans Left
  from road west: road east (straight); first; bans Left
  from off A-: road east (90 left), road west (90 right); yield
round of lights at 212, 0
  phases 1: 3 to 40 s, 40 s for each car a second
  phases 2: 3 to 40 s, 40 s for each car a second
  phases 3: 5 to 9 s, 1 s for each car a second
round of lights at -90, 0
  phases 1: 3 to 40 s, 40 s for each car a second
  phases 2: 3 to 40 s, 40 s for each car a second
  phases 3: 5 to 9 s, 1 s for each car a second
lanes only for the turn at 212, 0 from road west
beside the turning lanes at 90, 0 from loop A+ to road east
lanes only for the turn at -90, 0 from road west
beside the turning lanes at -212, 0 from off A- to road east
```

### Folded diamond, other side

```
at 212, 0 (junction)
  from road east: road west (straight); first; bans Left
  from road west: road east (straight); first; bans Left
  from off A+: road east (90 right), road west (90 left); yield
at 90, 0 (junction)
  from road east: road west (straight), loop A+ (140 left)
  from road west: road east (straight), loop A+ (40 right); bans Left
  green: road east Right, Straight, road west Right, Straight; walk: loop A+
  green: road east; walk: loop A+
  green: ; walk: road east, road west, loop A+
at -90, 0 (junction)
  from road east: road west (straight); first; bans Left
  from road west: road east (straight); first; bans Left
  from loop A-: road east (40 right), road west (140 left); yield
at -212, 0 (junction)
  from road east: road west (straight), on A- (90 left)
  from road west: road east (straight), on A- (90 right); bans Left
  green: road east Right, Straight, road west Right, Straight; walk: on A-
  green: road east; walk: on A-
  green: ; walk: road east, road west, on A-
round of lights at 90, 0
  phases 1: 3 to 40 s, 40 s for each car a second
  phases 2: 3 to 40 s, 40 s for each car a second
  phases 3: 5 to 9 s, 1 s for each car a second
round of lights at -212, 0
  phases 1: 3 to 40 s, 40 s for each car a second
  phases 2: 3 to 40 s, 40 s for each car a second
  phases 3: 5 to 9 s, 1 s for each car a second
beside the turning lanes at 212, 0 from off A+ to road west
lanes only for the turn at 90, 0 from road east
beside the turning lanes at -90, 0 from loop A- to road west
lanes only for the turn at -212, 0 from road east
```

### Single point (SPUI)

```
at 76, 0 (junction) without lights
  from road east: road west (straight), on right A+ (40 right); first; bans Left
  from road west: road east (straight); first; bans Left
  from off right A+: road east (40 right); yield; bans Left
at -0, 0 (junction) with lights
  from road east: road west (straight), on left A- (straight); bans Right
  from road west: road east (straight), on left A+ (straight); bans Right
  from off left A+: road west (straight); bans Left
  from off left A-: road east (straight); bans Left
  green: road east; walk: off left A+, on left A+, off left A-
  green: road west; walk: off left A+, off left A-, on left A-
  green: off left A+, off left A-; walk: road east, road west, on left A+, on left A-
at -76, 0 (junction) without lights
  from road east: road west (straight); first; bans Left
  from road west: road east (straight), on right A- (40 right); first; bans Left
  from off right A-: road west (40 right); yield; bans Left
at 50, -60
  from off A+: off left A+ (straight), off right A+ (straight)
at -50, 60
  from off A-: off left A- (straight), off right A- (straight)
round of lights at -0, 0
  phases 1: 3 to 40 s, 40 s for each car a second
  phases 2: 3 to 40 s, 40 s for each car a second
  phases 3: 5 to 40 s, 80 s for each car a second
```

### Road cloverleaf

```
at 203, 0 (junction)
  from road east: road west (straight), on A+ (90 right); first; bans Left
  from road west: road east (straight); first; bans Left
  from off A+: road east (90 right); yield; bans Left, Straight
at 90, 0 (junction) without lights
  from road east: road west (straight); first; bans Left
  from road west: road east (straight), loop on A+ (40 right); first; bans Left
  from loop off A+: road west (40 right); yield; bans Left
at -90, 0 (junction) without lights
  from road east: road west (straight), loop on A- (40 right); first; bans Left
  from road west: road east (straight); first; bans Left
  from loop off A-: road east (40 right); yield; bans Left
at -203, 0 (junction)
  from road east: road west (straight); first; bans Left
  from road west: road east (straight), on A- (90 right); first; bans Left
  from off A-: road west (90 right); yield; bans Left, Straight
```

### Diverging diamond

```
at 252, -0 (junction) without lights
  from road in: road 1 in (straight)
  from road 2 out: road in (straight)
at -252, 0 (junction) without lights
  from road out: road 2 in (straight)
  from road 1 out: road out (straight)
at 99, 0 (junction) with lights
  from road 1 in: road 1 (straight); bans Left
  from road 2: road 2 out (straight); bans Right
  green: road 1 in; walk: road 2, road 2 out
  green: road 2; walk: road 1 in, road 1
at 37, -9 without lights
  from road east: road west (straight); first
  from off A+: road west (55 left); yield
at -99, -0 (junction) with lights
  from road 1: road 1 out (straight); bans Right
  from road 2 in: road 2 (straight); bans Left
  green: road 1; walk: road 2 in, road 2
  green: road 2 in; walk: road 1, road 1 out
at -188, 11 without lights
  from road east: road west (straight); first
  from off right A-: road west (55 right); yield
at -37, 9 without lights
  from road west: road east (straight); first
  from off A-: road east (55 left); yield
at 188, -11 without lights
  from road west: road east (straight); first
  from off right A+: road east (55 right); yield
round of lights at 99, 0
  phases 1: 3 to 40 s, 40 s for each car a second
  phases 2: 3 to 40 s, 40 s for each car a second
round of lights at -99, -0
  phases 1: 3 to 40 s, 40 s for each car a second
  phases 2: 3 to 40 s, 40 s for each car a second
```

### Roundabout, two levels

```
at 73, -0 (junction) without lights
  from road in: ring (90 right); yield; bans Left
  from ring: road in (90 right), ring (straight); first
at -73, 0 (junction) without lights
  from road out: ring (90 right); yield; bans Left
  from ring: road out (90 right), ring (straight); first
at 36, 63 without lights
  from ring: ring (straight), on A+ (60 right)
at -36, 63 without lights
  from ring: ring (straight); first
  from off A-: ring (60 right); yield
at -36, -63 without lights
  from ring: ring (straight), on A- (60 right)
at 36, -63 without lights
  from ring: ring (straight); first
  from off A+: ring (60 right); yield
```

### Roundabout, three levels

```
at 67, 38
  from ring: ring (straight); first
  from off B-: ring (60 right); yield
at 38, 67
  from ring: ring (straight), on A+ (60 right)
at -38, 67
  from ring: ring (straight); first
  from off A-: ring (60 right); yield
at -67, 38
  from ring: ring (straight), on B- (60 right)
at -67, -38
  from ring: ring (straight); first
  from off B+: ring (60 right); yield
at -38, -67
  from ring: ring (straight), on A- (60 right)
at 38, -67
  from ring: ring (straight); first
  from off A+: ring (60 right); yield
at 67, -38
  from ring: ring (straight), on B+ (60 right)
```

### Pinavia

```
at -211, 162
  from ring 1: core 1 (straight), out 1 (straight)
at -162, -211
  from ring 2: core 2 (straight), out 2 (straight)
at 211, -162
  from ring 3: core 3 (straight), out 3 (straight)
at 162, 211
  from ring 4: core 4 (straight), out 4 (straight)
```
