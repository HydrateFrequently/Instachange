# Traffic rules of each type

At a junction the game lets traffic go from every road into every other one, and turn round. Instachange builds an interchange with only the ways that are meant. `src/Tool/Rules.cs` works them out from the plan, so they hold for every size and angle, and for traffic on the left. **Not seen in the game yet.**

## How it decides

1. Nobody turns round, and nobody crosses from one ramp straight to another.
2. A turn between road and ramp is left out when another ramp leads to the same place: a ramp for right turns is then only for right turns. The sharpest turns go first.
3. Nothing is left out that somebody needs to get from one road to another. The tests check that for every type.
4. At junctions each lane keeps to itself straight on. A ramp joins only the lane beside it, and only that lane leads onto a ramp.

Merges and splits of one-way roads stay as the game makes them.

## What sets it

| | With | Without |
|---|---|---|
| Who may go where | the Traffic mod: lane by lane | the game's forbidden turns. They can't forbid everything: turning round only goes together with all turns across the other direction |
| Who gives way | the Traffic mod: right of way, give way, stop | traffic lights where a ramp ends across a road |
| Light phases, slower bends | Traffic Manager | the game's own phases and speeds |

Both mods are found by the names of their types (`src/Mod/OtherMods.cs`). When an update changes one, it is left alone and the log says so. Limits:

- Traffic doesn't take its own lane connections together with the game's forbidden turns, so those are removed where it has connections.
- A road that the player later joins to a junction with phases from Instachange has no green light until the player gives it one in Traffic Manager.
- Turning round at a road's end further out, and round a roundabout, stays possible.

## The junctions

Traffic on the right, at a right angle, with the first highway from south to north. Places are metres to the east and north of the middle. This is what `tests/api.sh movements` prints for junctions with a road and for roundabouts.

### Diamond

```
at 70, 0 (junction)
  from road east: road west (straight), on A+ (90 right); first; bans Left
  from road west: road east (straight), on A+ (90 left); first
  from off A+: road east (90 right), road west (90 left); stop; bans Straight
  green: road east Right, Straight, road west Right, Straight; walk: off A+, on A+
  green: road west; walk: off A+, on A+
  green: off A+; walk: road east, road west, on A+
at -70, 0 (junction)
  from road east: road west (straight), on A- (90 left); first
  from road west: road east (straight), on A- (90 right); first; bans Left
  from off A-: road east (90 left), road west (90 right); stop; bans Straight
  green: road east Right, Straight, road west Right, Straight; walk: off A-, on A-
  green: road east; walk: off A-, on A-
  green: off A-; walk: road east, road west, on A-
```

### Double roundabout

```
at 99, -0 (junction)
  from road in: ring A+ (90 right); yield; bans Left
  from ring A+: road in (90 right), ring A+ (straight); first
at 41, -0 (junction)
  from road: ring A+ (90 right); yield; bans Left
  from ring A+: road (90 right), ring A+ (straight); first
at -41, -0 (junction)
  from road: ring A- (90 right); yield; bans Left
  from ring A-: road (90 right), ring A- (straight); first
at -99, -0 (junction)
  from road out: ring A- (90 right); yield; bans Left
  from ring A-: road out (90 right), ring A- (straight); first
at 70, 29
  from ring A+: ring A+ (straight), on A+ (90 right)
at 70, -29
  from ring A+: ring A+ (straight); first
  from off A+: ring A+ (90 right); yield
at -70, 29
  from ring A-: ring A- (straight); first
  from off A-: ring A- (90 right); yield
at -70, -29
  from ring A-: ring A- (straight), on A- (90 right)
```

### Dogbone

```
at 175, -1 (junction)
  from dogbone: dogbone (straight), road in (89 right); first
  from road in: dogbone (91 right); yield; bans Left
at 122, 52
  from dogbone: dogbone (straight), on A+ (56 right)
at -119, 52
  from dogbone: dogbone (straight); first
  from off A-: dogbone (70 right); yield
at -175, 1 (junction)
  from dogbone: dogbone (straight), road out (89 right); first
  from road out: dogbone (91 right); yield; bans Left
at -124, -52
  from dogbone: dogbone (straight), on A- (56 right)
at 122, -52
  from dogbone: dogbone (straight); first
  from off A+: dogbone (70 right); yield
```

### Half diamond

```
at 70, 0 (junction)
  from road east: road west (straight); first; bans Left
  from road west: road east (straight); first; bans Left
  from off A+: road east (90 right), road west (90 left); stop
at -70, 0 (junction)
  from road east: road west (straight), on A- (90 left)
  from road west: road east (straight), on A- (90 right); bans Left
  green: road east Right, Straight, road west Right, Straight; walk: on A-
  green: road east; walk: on A-
  green: ; walk: road east, road west, on A-
```

### Partial cloverleaf A

```
at 150, 0 (junction)
  from road east: road west (straight), on A+ (90 right); first; bans Left
  from road west: road east (straight); first; bans Left
  from off A+: road east (90 right), road west (90 left); stop; bans Straight
at 67, 0 (junction)
  from road east: road west (straight); bans Left
  from road west: road east (straight), loop A+ (40 right); bans Left
at -67, 0 (junction)
  from road east: road west (straight), loop A- (40 right); bans Left
  from road west: road east (straight); bans Left
at -150, 0 (junction)
  from road east: road west (straight); first; bans Left
  from road west: road east (straight), on A- (90 right); first; bans Left
  from off A-: road east (90 left), road west (90 right); stop; bans Straight
```

### Partial cloverleaf B

```
at 150, 0 (junction)
  from road east: road west (straight), on A+ (90 right); first; bans Left
  from road west: road east (straight), on A+ (90 left); first
  from off A+: road east (90 right); stop; bans Left, Straight
  green: road east Right, Straight, road west Right, Straight; walk: off A+, on A+
  green: road west; walk: off A+, on A+
  green: off A+; walk: road east, road west, on A+
at 67, 0 (junction)
  from road east: road west (straight); first; bans Left
  from road west: road east (straight); first; bans Left
  from loop A+: road west (40 right); yield; bans Left
at -67, 0 (junction)
  from road east: road west (straight); first; bans Left
  from road west: road east (straight); first; bans Left
  from loop A-: road east (40 right); yield; bans Left
at -150, 0 (junction)
  from road east: road west (straight), on A- (90 left); first
  from road west: road east (straight), on A- (90 right); first; bans Left
  from off A-: road west (90 right); stop; bans Left, Straight
  green: road east Right, Straight, road west Right, Straight; walk: off A-, on A-
  green: road east; walk: off A-, on A-
  green: off A-; walk: road east, road west, on A-
```

### Partial cloverleaf A, two ramps a side

```
at 190, 0 (junction)
  from road east: road west (straight); first; bans Left
  from road west: road east (straight); first; bans Left
  from off A+: road east (90 right), road west (90 left); stop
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
  from off A-: road east (90 left), road west (90 right); stop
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
  from off A-: road east (90 left), road west (90 right); stop
```

### Folded diamond, other side

```
at 212, 0 (junction)
  from road east: road west (straight); first; bans Left
  from road west: road east (straight); first; bans Left
  from off A+: road east (90 right), road west (90 left); stop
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
```

### Single point (SPUI)

```
at 76, 0 (junction)
  from road east: road west (straight), on right A+ (40 right); first; bans Left
  from road west: road east (straight); first; bans Left
  from off right A+: road east (40 right); yield; bans Left
at -0, 0 (junction) with lights
  from road east: road west (straight), on left A- (straight)
  from road west: road east (straight), on left A+ (straight)
  from off left A+: road west (straight)
  from off left A-: road east (straight)
  green: road east; walk: off left A+, on left A+, off left A-
  green: road west; walk: off left A+, off left A-, on left A-
  green: off left A+, off left A-; walk: road east, road west, on left A+, on left A-
at -76, 0 (junction)
  from road east: road west (straight); first; bans Left
  from road west: road east (straight), on right A- (40 right); first; bans Left
  from off right A-: road west (40 right); yield; bans Left
at 50, -60
  from off A+: off left A+ (straight), off right A+ (straight)
at -50, 60
  from off A-: off left A- (straight), off right A- (straight)
```

### Roundabout, two levels

```
at 73, -0 (junction)
  from road in: ring (90 right); yield; bans Left
  from ring: road in (90 right), ring (straight); first
at -73, 0 (junction)
  from road out: ring (90 right); yield; bans Left
  from ring: road out (90 right), ring (straight); first
at 36, 63
  from ring: ring (straight), on A+ (60 right)
at -36, 63
  from ring: ring (straight); first
  from off A-: ring (60 right); yield
at -36, -63
  from ring: ring (straight), on A- (60 right)
at 36, -63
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
