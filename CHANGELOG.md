# What is new in 0.2.2

- Before you build, the map shows only the finished result. The roads, trees and buildings that the interchange replaces are hidden, even while you drag with performance rendering switched on. They reappear if you cancel. The preview also shows the traffic lights and, with the Traffic mod installed, its turn arrows.
- No trees are drawn within the light blue survey ellipse while you place and shape an interchange. They reappear when you build or cancel.
- A single slider selects the highway, from one road with one lane in each direction to two roads with five lanes each. A small picture shows the result.
- Highways with more lanes in one direction than in the other are supported: 1+2, 1+3 and 2+3. A button exchanges the two sides. An existing highway of this kind keeps its lanes.
- Four new tiles for the countryside begin with a small highway: **Rural diamond**, **Rural half diamond**, **Rural folded diamond** and **Rural roundabouts**.
- There are five new types: **Fork**, **Diamond with frontage roads**, **Split diamond**, **Three loops and a flyover** and the **Spiral**.
- The Spiral is for a highway that descends from a high bridge, as at the Nanpu Bridge in Shanghai. The highway follows circles around a common centre, and 1 to 12 legs leave them. Each leg can be dragged around the circle to set where it leaves; one full turn further places it one turn lower. **Middle gap** sets the space between the two directions. With **Fewer turns**, the legs leave sooner, and some of them pass over others. It requires vacant land, and its bridge and legs can be connected to open highway ends.
- The exits and the entries of a Stack can be shared or separate, independently of each other.
- Exit ramps can widen to two or three lanes before the street.
- The up and down arrows of a ramp always take effect, even after the arrow of another ramp that crosses it has been used. The other ramp gives way.
- The bulldozer can be used while the builder is open. The interchange that you are shaping remains in place.
- Where a road end joins a highway with a different number of lanes or at a different height, the transition is gradual: lanes begin or end one after another, and the road arrives level.
- A street end that has been dragged onto another street remains connected when an avenue or a two-way highway passes through.
- The end of an avenue or a street can be dragged onto a highway. Before a two-lane highway it narrows step by step. Before a highway that consists of two one-way roads, it divides into the two directions over approximately the last 100 m. A two-lane highway that ends near the interchange behaves in the same way.
- Every open road end has a point with which it can be dragged, curved and connected. This now includes the second street of a **Split diamond**, the frontage roads, and an existing highway or street that ends near the interchange.
- The third leg of a T can turn into a highway that lies far to one side.
- The new leg of a T or a Y on a two-lane highway has its point at the very end of the road, rather than 48 m before it.
- A new avenue or two-way highway now ends directly after its last ramp, even on a bridge. Previously it continued until it had reached the ground.
- On a Single point and a Diamond, a road end that has been dragged out no longer returns briefly to the ramps when it is dragged again.
- A type that is selected while road ends are connected is always displayed. Where it cannot connect, it is red, and the reason is stated.
- Ramps keep clear of the point at which a highway rises onto a bridge, which the game often rejected.
- A **Single point** on an existing road leaves that road on the ground where possible, and the new street passes over it. The existing road may nevertheless rise, chiefly where it slopes by about 8% or more, or where another junction is less than about 250 m away.
- Where a **Single point** has to raise the existing road, the shape that raises it least is chosen.
- Short and long right turns are shaped separately on a **Cloverstack**, on **Three flyovers and a loop**, on **Three loops and a flyover**, and on combinations made with Ctrl + click. Dragging a short one leaves the long ones unchanged, and vice versa.
- On a slope, dragging a **Diamond** or another interchange with a street no longer lifts the entire interchange into the air.
- Where a road lies up to 10 m above the land or up to approximately 12 m below it, the land beside it becomes a slope wherever there is room, in place of walls and low bridges. The slopes have an angle of 18°. Drag the outer edge of a slope on the map to make all of them gentler or steeper.
- The crossing road may have a grade of up to 10% where 6% does not fit.
- An existing road is altered as little as possible. An interchange that would raise it far on walls is red, and the panel states the reason.
- A highway that was already too steep no longer turns an interchange red. Only the grades that the interchange itself creates are considered.
- Where a highway rises onto a bridge directly at a ramp and the game cannot build it, the panel says so.
- Where a street with eight lanes crosses the highway at nearly a right angle, loops also meet it at nearly a right angle, so that the game accepts them.
- A new interchange beside another preserves the additional lanes at the ramps of its neighbour.
- Two two-way highways that run side by side count as a single highway, and an interchange replaces both.
- The up arrow at a road end that has been dragged leads as high as the slope permits. A grey arrow always states the reason.
- The light blue ellipse is now called the **Survey ellipse**, in the panel as well. Enlarging it no longer lengthens any road. It only determines how far out the mod surveys the land.
- The survey ellipse can be drawn in where an existing highway runs downhill. The highway returns to its original height as soon as it can, so that less of it is rebuilt.
- **Clean up traffic rules** saves the city at most once every 10 minutes. On the options page, change **Minutes between saves**, or set **Save before clean-up** to **Do not save**.
- A ramp that does not move when it is dragged states the reason: either there is no more room, or it has reached its limit.
- Ramps, roundabouts and the streets that an interchange adds are built from the standard roads of the game, and no longer from harbour roads or bridges.
- An interchange now fits where a road changes to another type directly beside it, such as an avenue that becomes a street.
- Leaving the tool, or selecting another type, while you turn or drag an interchange no longer disturbs the next preview.
- The crosshair remains visible while you turn an interchange with the right mouse button, and its arms turn with it.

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
