# Words

One word for one thing, in the panel, on the map, in the pictures and on the mod's page. All of them stand in `src/Tool/Catalog.cs`. The ids of settings and types stay as they are: other mods use them.

## Rules

- A ramp is named after its **shape**, not after the turn it is for. So it has the same name on every type, and the names also hold where traffic drives on the left. No "left turns" or "right turns".
- A setting is called **part + measure**: "Loop curve", "Flyover straight", "C-D road gap". At most 21 letters, and 118 units wide at letter size 12, or the panel cuts it off.
- Simple words. The manuals' word is only taken where it is simple too.

## Parts

| Word | What it is | In the manuals |
|---|---|---|
| Flyover | a ramp that crosses the other roads on bridges to turn, instead of using a loop | semi-direct connection; "flyover" is the everyday word |
| Wide flyover | a flyover that curves around the middle, as on a Turbine (`sweep_...` in the code) | no name of its own |
| Loop | a ramp that turns about 270 degrees | loop ramp |
| Outer ramp | the ramp around the outside | outer connection, outer connector, outer ramp |
| Inner ramp | the ramps to the one junction in the middle of a Single point | left-turn ramps |
| Exit ramp, entry ramp | off the highway, onto the highway | exit ramp, entrance ramp |
| Diamond ramp | a plain ramp that ends at a junction on the road | diagonal ramp |
| Exit lane, entry lane | the extra lane for slowing down or speeding up | deceleration lane, acceleration lane |
| C-D road | the road beside the highway for weaving traffic | collector-distributor road |
| Arm | one of the two branches of a Y | leg |
| Road end | the end of a road, as we draw it | - |
| Junction | roads meet on one level | intersection |
| Ring | only the Pinavia's; the others have roundabouts | - |
| Lookout | the light blue line round an interchange: how far out its new roads follow the land | - |
| Middle gap | between the two directions of a highway | median |

## Measures

| Word | What it is |
|---|---|
| curve | its radius in metres; larger is gentler. Not "bend": the manuals say curve and curve radius (the owner asked, 27 December 2026) |
| straight | length of a straight piece |
| distance | from the middle, the bridge or the crossing to the part |
| gap | between two roads side by side |
| shape | from one form to another, in percent |
| grade | how steep, in percent |

## Partial cloverleafs

A: loops lead onto the highway. B: loops lead off it. 4 or 2: in how many corners there are ramps. Our type `Partial cloverleaf A` has six ramps, so it is an A4; `Partial cloverleaf A, two ramps a side` has four, so it is an A2. A folded diamond is an AB2.

## Sources

Design manuals of Massachusetts (chapter 7), South Carolina (chapter 10), Texas (chapter 15), Washington (chapter 1360) and California (chapter 500). The numbers of the partial cloverleafs: Wikipedia, "Partial cloverleaf interchange".
