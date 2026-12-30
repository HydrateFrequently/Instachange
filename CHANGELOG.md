# What is new in 0.2.1

- Every type starts at the smallest size that real roads have.
- The size stays the same while you look for a place. It changes only where the land leaves no room.
- A road end that is pulled far makes the interchange grow only as much as the pull needs.
- On a highway an interchange no longer turns around as soon as the mouse touches the middle.
- **Size** can be locked. A locked size holds while you move, turn and connect. Only a change that needs another size moves it.
- Click a number beside a slider to type your own.
- **Rotation** can be typed too, and its arrows turn by 1°. Hold an arrow to keep turning.
- When a number has no room, its setting turns red with a short reason. What is in its way turns yellow, in the panel and on the map.
- A pulled road end moves alone. The other ends stay where they are.
- A road end that you shaped into an S with **Shift** stays an S when you pull it again. **Reset all** ends that.
- Arrows at a pulled road end take it up, down to the ground, or into a ditch or a tunnel.
- The two arms of an evenly split Y or a narrow Y can join highways too.
- A road end can join a highway in a tunnel.
- A road end can join a highway whose two directions lie up to 100 m apart, and it eases over to them.
- Roads pass low under power lines and keep clear of the pylons.
- Mountains far beyond the road ends no longer lift the whole interchange.
- A two-way highway or avenue that is already there is only rebuilt as far as the interchange needs.
- A street over a two-way highway no longer gets a pillar on the highway.
- On a highway that is there, a T or a Trumpet keeps its side while you move along a bend. A right click turns it round.
- Two two-way highways right beside each other are named as the reason when nothing fits there.
- Undo tries once more when the game refuses to take back an interchange on raised or lowered land.
- A light blue ellipse around the interchange limits how far out the mod looks, so a mountain far away no longer changes the whole interchange. Drag its four points to set it. Dragging it doesn't stretch the road, and an existing road is not rebuilt past it. **Reset all** makes it automatic again.
- The white points to drag are always in sight, not only near the mouse.
- The preset pictures are in the simple panel too.
- An interchange that is not built yet stays on the map when you hide the interface.

# What is new in 0.2.0

Instachange is now called **Parametric Interchanges**. It is the same mod: your subscription stays.

## New types
- Diverging diamond
- Dogbone
- Cloverleaf with C-D roads
- Road cloverleaf, for a road that crosses a highway
- Evenly split Y and narrow Y

There are 25 types now. The mirrored trumpet and the mirrored folded diamond are no longer separate types: use **Flip**.

## Shape it on the map
- Pull a road end sideways to curve the highway, and the ramps follow.
- With **Straight**, a pull changes only the length of the road ends.
- Pull a road end onto another open road end to join them.
- Pull ramps aside, or drag their points to change their size.
- A pull changes all ramps of the same kind. Hold Shift to change only one.
- Ctrl + click on a ramp's point changes it to another kind, for example from a loop to a flyover.
- The interchange follows the mouse while you pull.
- When something has no room, other sizes give way. Sizes you locked stay as they are.

## Panel
- One panel for everything. **Advanced** opens all settings.
- A click places the interchange. Then you shape it, and **Build** builds it.
- **Undo** takes back your last change. It also takes back interchanges you have built.
- Presets: pictures of the classic variations of each type, one click each.
- **Size** makes the whole interchange larger or smaller.
- **Flip** makes the mirror image.
- **H** freezes the interchange in place. You can choose another key in the options.
- Buttons beside each slider for small steps.
- Shorter, simpler texts.

## Levels
- Two new levels: raised land and ditch.
- Every ramp has its own arrows, not only the highways.
- **Elevation** raises or lowers the whole interchange.

## Lanes and roads
- **Ramp lanes** sets one or two lanes for ramps.
- The right lane of a highway can end as an exit.
- Choose the lanes of the road that crosses the highway.
- Works on two-way highways and avenues.
- Takes the place of a junction you already have.
- Roundabouts and Pinavias for more than four roads.
- Highways you already have keep their lanes, until you move the lanes slider.
- Shorter road ends, so there is room for several interchanges on one highway.
- Road ends join other roads only when you pull them there. The option **Connect to close road ends when placed** brings the old way back.

## Traffic
- Sets right of way, turns and traffic lights when it builds.
- Does the same in **Traffic** and **Traffic Manager** when they are installed.
- **Clean up traffic rules** does this for interchanges you already have. It saves the city first.
- Keeps the medians of **Median Controller**. This has been tried little.

## Search
- Finds a solution faster.
- If no solution is found, the interchange turns red but stays on the map, so you can keep shaping it.

## Options
- **Allow tight curves:** shrink interchanges below realistic sizes.
- **Performance rendering:** thick lines instead of the full preview while you drag.
- **Developer tools:** change how pulling feels.
- **Road paint (experimental):** lane lines and arrows like on real motorways. Off by default and not finished.

## Fixed
- Very big, fast pulls no longer fill the computer's memory.
