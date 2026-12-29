# Painted roads

Lanes, stripes, arrows and words as on real roads, worked out by the mod and kept up to date by itself. Written from the game's code, 1.7. It ran in the game for the first time on 2026-12-26; the group `paint` of the [test in the game](testing.md) shows what the game makes of it. Seen there that evening: lines, arrows and words lie where they should, stretched lines are drawn right, and paint and moved lanes come back after saving. Where a guess below speaks of these, it has held.

`LaneReader` reads the lanes, `Easing` moves some a little, `PaintWork` works out the paint (`Painter` lines and stripes, `StreetPaint` junctions, `Signs` arrows and words), `LineTypes` finds the line of the game for each stroke, and `RoadPaintSystem` puts it into the game.

## In the game (`src/Mod/RoadPaint.cs`)

- **When:** a road that gets another look is marked `Updated` early in the next frame, 24 roads a frame. The game makes its lanes and lines anew, and right after that (Modification5) ours are added, its lines get length 0 and its arrows are hidden. It is the same when the game remakes a road for another reason.
- **Saving:** before the city is written, our pieces count as `Deleted`, which the game does not save, moved lanes go back to the game's places, and the mark on hidden arrows comes off. Right after, all comes back. So a city that is opened without the mod has the game's own look.
- **Off:** as it comes. Nothing of ours is on any road then; only the line types and the city's region are there. Switching it off gives all roads back to the game.
- **Junctions beside moved lanes:** where only a junction is made anew, the game bends its ways to the lanes of the roads as they lie (`LaneSystem.GetNodeConnectPositions`). `RoadPaintBeforeSystem` puts those lanes at the game's places before, and `RoadPaintSystem` moves them again after. Else each junction would come out a little different every time, and be worked out again and again.
- **What counts as a change:** other places of lanes, by more than 5 cm (`ReadRoad.Like`). Other lane entities or other numbers of their ends do not: where two roads go on in one line the game joins their lanes at a point that it numbers in the order in which it reads the roads, and that order depends on which of them are made anew. Seen in the game on 2026-12-26 at ramps with two lanes: each new look led to the next. So a look names a moved lane by the place that the game gives it, and `RoadPaintSystem` finds it there.
- **Taking pieces off:** `Deleted` may be added only up to `RoadPaintSystem` in Modification5. Later in the frame the game would destroy the pieces but keep them in its search tree, and could crash when it draws from that. So `Fail` only marks the roads, and the pieces go in the next frames. For the same reason `AfterSave` always takes the mark off, whatever went wrong.
- **When something goes wrong:** `Fail` gives all roads back, stays off until the next start and says why in the log. That happens on any error in one of the systems, when the first painted road loses pieces, or more than five roads do. A road for which there is no line type keeps the game's lines. So does one that would change more than 12 times in 900 frames, and every road beyond 250,000 pieces in a city.

## From the city to the paint

`LaneReader` reads the lanes, `Repaint` (no game types, tested) decides what is worked out again, `RoadPainter` runs it all. Read from the game's code 1.7.

**What is read.** Of each road and junction the lanes for cars: single ones and the members of a group, not the master of a group, and no lanes for trams alone, bicycles, people, parking, runways, ways into buildings, forbidden ways and U-turns. Bus lanes and lanes shared with trams are car lanes. The curve of a lane already runs with its traffic. Two lanes follow each other when the one ends at the same point of the game's network (`PathNode`) as the other begins; places are not compared. A way that the game marks as unsafe counts only where a lane has no better one. "Stops" are traffic lights, stop signs and level crossings; "gives way" counts only where another lane is really crossed. Both come from the ways through the junction, because the marks on the road's own lanes can be old when only the junction was made anew.

**Which roads** (`Which`, the only place): highways and ramps, all junctions where one of them ends, and the other roads that end at such a junction, up to their next junction. That next junction is read but not painted. Bridges and tunnels are the same to it.

**A trap.** The game copies the marks of the ways through a junction to the lanes that lead there. At the end of a two-way road that is "turns round", so only ways through a junction may be left out for it: until 2026-12-26 the lane was left out too, and the road there was painted as if it had one lane less.

**When.** The game marks what it makes anew with `Updated` and takes that off at the end of the frame. `LaneSystem` makes the lanes of all marked roads and junctions anew, whoever marked them, so other mods that remake a junction are seen too. The ends of the neighbours' lanes can change with it, so those are read again as well. Nothing more happens when the lanes are the same as before, which is so for most marks in a growing city. Otherwise the roads around are worked out again: those that hang together with the change, from one that touches to the next, up to 460 m in a straight line (300 m for the short dashes of `Painter`, the rest for softly moved lanes; the rest is a guess).

**How.** Reading takes at most about 2 ms of a frame, handing over 1.5 ms. Everything else runs on another thread, one portion of up to 40 roads at a time with all the roads around them, the newest change first. A result for a road that has changed again since is dropped, and one that looks the same as before is not handed over. After loading, all highways are found first; painting begins when all are read.

## How lines are worked out

`Painter.Paint` looks at each piece of a lane alone: what lies beside its left and its right border, every 2 m, and where that changes to 2 cm.

| Beside the lane | Paint |
|---|---|
| nothing | a solid line |
| another lane the same way | dashes, halfway between the two |
| the same, up to 300 m before a lane leaves or ends, or after one has joined | short, wide dashes |
| a lane that begins, ends or leaves, and lies half over this one | the dashes go on along the lane that goes straight, until less than half of the other is left. There is no edge line over the mouth of a ramp |
| a gap of up to 4 m that starts where the lanes touch | a solid line on both sides, and V stripes |
| a lane the other way | a solid line on each side |
| the inside of a lane | nothing: the outermost of two borders has the line, so it is there once |

A lane that only begins (the road gets wider) has normal dashes, unless it leaves again within 300 m.

**Junctions.** Where ways cross at more than about 25 degrees, nothing is painted inside (`Painter.Crossings` says which those are). At all others, such as where a ramp leaves, where a road gains a lane, or on a roundabout, the lines run on through. Ways that turn back are left out.

**Each road alone.** A road painted again with only what lies within 350 m of it comes out the same to the centimetre. For that, dashes are not counted from the beginning of the highway: some pieces begin a new count (those longer than 60 m, and the longest within 30 m), and between two of those lies a whole number of dashes. On made-up roads of pieces from 6 to 70 m the gaps come out 3 % off on average, and 6 of 22,000 dashes or gaps more than 20 %.

**Time.** On one core: an interchange of 610 lane pieces 25 to 45 ms, a city of 20,000 pieces 0.9 s.

**Guesses.** The ways through junctions of a plan follow how the game cuts its roads back at a junction (read in its code, 1.7), but simpler. Reaching 300 m, the change at half a lane, and stripes only up to 4 m (2 m of asphalt beside each lane) are our own choice, not from a manual.

## Arrows and words

`src/Tool/Signs.cs`. It finds the places where lanes part, end or turn, goes back along each lane that this concerns, and sets signs on it. The numbers are in a table in that file, by the name of the region.

| Place | Signs |
|---|---|
| a lane that only leads out (a new lane beside the highway, or a highway lane that leaves) | arrows to that side, repeated along the lane. USA: also EXIT and ONLY |
| one lane with two ways | arrows with two heads, no words |
| a lane that ends | slanted arrows to the side where the traffic goes on |
| lanes before a junction that don't all lead the same ways | an arrow for the ways of each lane. USA: ONLY where there is just one way and it turns; no arrows in lanes that only go straight on |

The side that leaves is the slower road, or the one with fewer lanes, or the one that bends more, or the one on the outside, in this order. A sign that has no room is left out. Signs keep 0.3 m from the lines and don't lie over each other.

| | Arrow ahead, m | Exit: before the parting, then every | Lane that ends |
|---|---|---|---|
| USA | 2.9; highway 5.8 (one that turns 4.9) | 20, 150 | 2 arrows, 30 and 90 m before it |
| England | 4; from 65 km/h 6; highway 9 | 30, 90; only in lanes of 200 m or more | 2 arrows, 37.5 and 91.5 m |
| Germany | 5; highway 7.5 | 30, 75 | 3 arrows, only in lanes of 250 m or more |
| Japan | 5; highway 7 | 30, 50 | 2 arrows |
| China | 3, 4.5, 6 or 9, by speed | 5, 40 | 2 arrows, 5 and 45 m |

**From manuals and official pages**

- USA: lengths of street arrows (2.9, 2.44 and 3.9 m), the slanted arrow of 5.5 by 1.7 m, and arrow, ONLY, arrow in a turning lane: MUTCD 2009, figures [3B-24](https://mutcd.fhwa.dot.gov/htm/2009/part3/fig3b_24_longdesc.htm) and [3B-27](https://mutcd.fhwa.dot.gov/htm/2009/part3/fig3b_27_longdesc.htm). ONLY never where a lane has two ways, four letter heights between words, two arrows in a turning lane: [MUTCD, 11th edition](https://mutcd.fhwa.dot.gov/pdfs/11th_Edition/part3.pdf), 3B.20 to 3B.23. The 4.9 m of a turning arrow on highways: [Texas](https://www.txdot.gov/content/dam/docs/division/trf/shsd/section12.pdf). Letters of 8 ft: [New Jersey](https://rae-products.com/wp-content/resources/state-dot-pavement-marking-specifications/New-Jersey-dept-of-transportation/New-Jersey-specs-NJDOT.pdf).
- England: 4, 6 and 9 m, at least two arrows, and the distances of the arrows in a lane that is lost: [Traffic Signs Manual, chapter 5](https://assets.publishing.service.gov.uk/media/5c4ace6ded915d38a0611abc/traffic-signs-manual-chapter-05.pdf), 5.3.9 and table 2-6.
- Germany: 7.5 m on motorways and 5 m elsewhere, three arrows in a lane that ends: [RMS-1](https://de.slideshare.net/slideshow/rms-1/2824771). Arrows in the lane that leaves, and in the one beside it where two leave: [FGSV](https://www.fgsv-verlag.de/pub/media/pdf/202_Irzik.pdf); it recommends 150 m from one to the next, we take 75 because lanes here are shorter.
- China: lengths by speed, 30 to 50 m from one to the next, 1 to 5 m before the stop line, arrows with two heads where the lane that leaves begins, two arrows where a ramp joins: [GB 51038-2015](https://zc.chd.edu.cn/_mediafile/zhangchi/2018/06/29/1wjmdrxkd6.pdf), 12.11 and 12.14. Top speeds in yellow: [12.15](https://gf.cabr-fire.com/article-48725.htm).

**Guesses**

- No manual that we read has the word EXIT on the road; the owner wants it. We put EXIT and ONLY before the arrow.
- Shapes: how wide arrows and letters are, how large heads are. We could not see the drawings, only their texts.
- All of Japan: no source found for its arrows; the lengths and distances are guesses.
- All distances not named above, that England has no arrows in short lanes that leave, and the height of the speeds in China (6 m). They stand once behind each exit, on highways whose speed is known.

## Streets and junctions

`StreetPaint.Paint` paints what streets, and ramps that end at one, have where roads cross. It needs from each lane whether it stops or gives way at its end, and the ways through the junction.

| | Paint |
|---|---|
| lanes that stop, side by side | one stop line across all of them, square to the road, a little before the road ends. The game's zebra crossing begins behind that end |
| lanes that give way | the give way line of the country, at the very end. Not where a ramp only joins a highway |
| between lanes, before a stop line | a solid line instead of dashes (England: longer dashes, closer together, also before a give way line). `Painter` asks `StreetPaint.Nears` for this |
| two lanes that turn side by side | dashes between them through the junction, if the way is longer than 15 m |
| a turn across the other traffic with a radius above 25 m (SPUI) | dashes along its outer edge too |
| two lanes that change sides with the traffic that comes (diverging diamond) | dashes between them |

Lines through a junction begin 5 m behind its edge, to leave room for zebra crossings, and a dash that would lie across another is left out. The limits of 15, 25 and 5 m are guesses.

### Numbers

Metres. **(g)** is a guess, or known only from memory and not found in a text that could be read.

| | USA | England | Germany | Japan | China |
|---|---|---|---|---|---|
| stop line, wide | 0.6 | 0.3 (g) | 0.5 | 0.45 (g) | 0.4 |
| before the end of the road | 1.2 | 1 (g) | 1 (g) | 1 | 1 |
| lane line before it | solid, 30 (g) | dashes 4, gaps 2, for 30 | solid, 30 (g) | solid, 30 (g) | solid, 40 |
| give way line | triangles 0.6 by 0.9, 0.3 apart | two rows, 0.6 and 0.3, 0.2 wide (g), 0.3 between (g) | blocks 0.5 by 0.5, 0.25 apart | dashes 2 and 2, 0.15 wide (g) | two rows, 0.6 and 0.2, 0.2 wide, 0.2 between |
| triangle in the lane | none | 1.25 by 3.75 (g), 2.1 before the line | none | 1.5 by 3 (g) | 1.2 by 3, 2 before the line |
| dashes through a junction | 0.6 and 1.2 | 1 and 1 (g) | 1 and 1 | 2 and 2 (g) | 2 and 2 |

### Sources

- **USA**: [MUTCD, 11th edition, part 3](https://mutcd.fhwa.dot.gov/pdfs/11th_Edition/part3.pdf): 3B.19 (stop line 12 to 24 inches, at least 4 feet before a crosswalk; triangles 12 to 24 inches, 1.5 times as high, 3 to 12 inches apart), 3B.11 (2 foot dashes, 2 to 6 foot gaps), 3B.06 (solid lines between turning lanes; no length given). [Florida's standard plan 17346](https://www.fdot.gov/docs/default-source/content-docs/roadway/ds/16/idx/17346.pdf): 24 inch stop lines, guide lines of 2 and 4 feet.
- **England**: [Traffic Signs Manual, chapter 5](https://assets.publishing.service.gov.uk/media/5c4ace6ded915d38a0611abc/traffic-signs-manual-chapter-05.pdf): 2.2 to 2.4 and table 2-3. Before signals the lane line becomes the warning line, at least 5 marks at 30 mph. [Chapter 3](https://assets.publishing.service.gov.uk/government/uploads/system/uploads/attachment_data/file/782724/traffic-signs-manual-chapter-03.pdf): 600 and 300 mm at the give way line, and the triangle 2.1 to 2.75 m before it. The drawings with the other sizes could not be read.
- **Germany**: [an encyclopedia article about road markings](https://de-academic.com/dic.nsf/dewiki/426349) (stop line, give way line, dashes in junctions of 1 or 1.5 m, thin lines 0.12 m off motorways) and [a sheet of standard plans](https://rentalcenter-prod.zeppelin-rental.de/sites/default/files/2023-10/BVS-REGELPLAENE_fahrbahnmarkierung-03-2021_web.pdf) (1 and 1 in junctions). RMS itself is not free to read.
- **Japan**: [police rules of Saitama](https://www.police.pref.saitama.lg.jp/documents/32955/kijun4_1.pdf) (stop line 1 to 5 m before a zebra crossing; no changing of lanes for about 30 m before a junction, then in yellow, which is not painted). Japan has no give way line of its own: the dashes stand for the edge of the main road, and the triangle for "main road ahead".
- **China**: [a text on GB 5768.3](https://zc.chd.edu.cn/_mediafile/zhangchi/2018/06/29/1wjmdrxkd6.pdf), read by machine from a scan: stop line 0.2, 0.3 or 0.4, 1 to 3 m before a crossing; lane line solid for 30 to 70 m; lines through junctions 2 and 2, 0.15 wide. The 0.2 m gap of the give way line may be a reading error.

### The line between both directions

`Painter` follows this table, except for England's single line, which stays the same with more lanes, and for lines that say where one may overtake: the game doesn't tell.

| | one lane each way | two or more each way |
|---|---|---|
| USA | two solid yellow lines near junctions; one of dashes (3.05 and 9.14) far from them, where one may overtake | two solid yellow lines |
| England | one white line, dashes 2 and 4; for the last 30 m before a junction dashes 4 and 2 | the same; at least 42 m before a junction |
| Germany | one white line, 0.12 wide, dashes 3 and 6; solid before a junction | two solid white lines, 0.12 wide |
| Japan | one white line, 0.15 wide, dashes 5 and 5; solid before a junction. Solid yellow where nobody may overtake: not known from the game | one solid white line, 0.2 wide, or two of 0.15 |
| China | one yellow line, 0.15 wide, dashes 4 and 6; solid before a junction | two solid yellow lines |

From the texts above, and for Japan also [the Chubu design manual](https://www.cbr.mlit.go.jp/road/sekkeiyouryou/pdf/cb008_anzen_v201403.pdf) and [an article about centre lines](https://motor-fan.jp/article/1587261/). That Germany and China are solid before a junction, and for how long, is a guess (30 m).

## Softer curves where a ramp leaves

`src/Tool/Easing.cs` moves lanes a little to the side, so that a ramp leaves and joins in a softer curve. It gets the same lanes as the painter, with the ways through the junctions, and says for each place of a lane how far to the right it goes. Picture: `easing.png`.

**What it does.** Where a lane bends at a junction, the way through the junction and the ramp behind it get the evenest curve that keeps these rules:

- Only the lane that leaves or joins moves, by 1 m at most. The lanes of the highway stay where they are.
- Lanes come no closer to each other.
- Two lanes stay side by side for as long as before. That is counted in metres where the gap between them is 0.45 m or less, which is where the painter ends the dashes. Measured every 25 cm.
- A road piece that the game lets cars change lanes on stays flat enough for that (see below).
- Before and behind the curve, a lane bends the other way by no more than a radius of about 500 m.
- Each piece is still one curve, as the game holds it: less than 5 cm beside it, and no new kink where the next piece begins.
- Changes of less than 10 cm are left out, and so is a joint that gets less than 5 % softer.

**How much it helps.** Tightest radius of a 15 degree ramp, on ways as the game lays them (worked out from its code, not measured in the game):

| | Radius | Moves |
|---|---|---|
| as the game lays it | 74 m | |
| ends of lanes stay (`kAtEnds` = 0, as it is now) | 88 m | up to 0.26 m |
| ends may move up to 1 m (`kAtEnds` = 1) | 118 m | up to 0.8 m |

The whole turn stays 15 degrees. More is not possible without moving the highway lanes, or letting the ramp part sooner, which would shorten the lane beside the highway. If the lane could move away from the highway sooner, about 250 m would be (a rough sum).

**What the game allows** (read from its code, 1.7; not tried):

- Old and new lanes of a road are matched by their numbers, not their places (`LaneSystem`, `LaneKey`). A moved lane is not lost.
- When a road is made anew, its lanes are where the game puts them. They have to be moved again.
- When only a junction is made anew, the game reads the lanes of the roads as they lie, and gives each the nearest lane of the road type at the road's end. So an end may move by less than half the distance to the next lane: 2 m on a highway. The new ways through the junction then begin at the moved ends.
- On a highway, lanes that bend more than a radius of 115 m get "no lane changing" (`LaneOverlapSystem`, `LaneSystem`).
- With `kAtEnds` above 0, the roads and the junction have to be moved together.

## The lines we paint with, and the game's own marks

Read in the game's code, 1.7. *Guess* means that the code does not say it: it lies in the game's shaders or files, and the trials in the group `paint` have to show it.

### Which line for which width (`src/Mod/LineTypes.cs`)

- The game's lines are lane kinds with `SecondaryLaneData`, and the mesh is a decal. The code holds no list of them, so the mod looks once at the picture of each and measures: how wide the paint is, one line or two, gaps, white or yellow. *Guess:* that the picture can be read while the game runs, that it lies with its height along the road, and that paint is where it is opaque. If it can't be read, the mesh gives the width, and the names decide the colour; the log says how many were read.
- `Find` gives the nearest line without gaps and how far off it is; `For` only the line. If there is no yellow one it gives a white one. `Entity.Null` only when there is no line at all.
- **Drawn width:** the size of the mesh, times the stretch of the lane. A stretch exists only for lanes with `NodeLane`: 1 + `m_WidthOffset` / width of the kind. The width of the game's line kinds is 0, and then nothing is stretched. `NetLaneGeometryData.m_Size` only decides from how far it is seen. *Guess:* that the shader of lines stretches with it; the box around it does for certain.
- **Our own kinds:** 12 widths from 0.10 to 0.60 m, white and yellow: the same mesh and picture as a line of the game, counted as 1 m wide, so that each piece can be stretched. Strokes of 0.35 m and more take these first: the game's own line of 0.5 m looked grey and worn. No new mesh, picture or material. Whoever makes a piece has to call `Fit` for it right after.
- **Colour:** a piece can only have its own colour when its mesh has `ColorProperties`. We don't add that: *guess*, the shader of lines would not know it. So yellow comes from a yellow line of the game.
- **Saved cities:** a prefab goes into a save when something in the city is made of it, or when it can be unlocked and is. Ours can't be locked, and pieces marked as deleted are left out of both lists. So nothing of ours is saved, if the pieces are marked before saving.

### Short pieces and ends

| | |
|---|---|
| 0.1 m or shorter | never drawn |
| a picture in N parts (`m_TilingCount`, such as dashes) | only whole parts, squeezed or pulled to fit; a piece shorter than half a part is not drawn |
| a picture without parts | drawn at any length above 0.1 m. It is laid along the piece in its true size, at least 1 m long, and begins again; it is not pulled to the length of the piece |
| ends | the box around a straight piece ends square at its ends (1 mm more, or `m_SmoothingDistance`). For our pieces the game passes 1 for both ends, not the 0 of a lane that ends freely. *Guess:* 1 means no fading |

So letters need a line without parts. `Find` only takes such a one for arrows, words and give way marks.

### The game's arrows (`src/Mod/GameArrows.cs`)

They are not lanes. A road has places for objects; `SecondaryObjectSystem` puts one there and chooses, by where the nearest lane leads, the prefab whose `LaneDirectionData` fits best. It belongs to the road (`Owner`, and the road's list `SubObject`) and carries `Secondary`. *Guess:* that all painted ones are decals; only those are hidden, since signs over a road may be chosen the same way.

| Way to hide | |
|---|---|
| length 0 | no: an object has none |
| `Hidden` | is not saved, but the game takes it off again in each frame when the road itself is not hidden |
| deleting them | then a saved city has none until the road is made anew |
| `Overridden` | the game's own mark for objects that are there and not drawn. **Used.** It would be saved, so it is taken off before saving and put back after |

The game's `OverrideSystem` looks at that mark anew when something near changes (Modification5), and would take it off. So `GameArrowsSystem` puts it back in ModificationEnd, and does the same to the game's search tree as the game does. Showing them again has to come before the game's `Game.Objects.SearchSystem`, so a second small system does that.

A street where the paint has no arrow of its own keeps the game's: in the first test, the streets before a junction had lost theirs and got none of ours. The reason isn't found yet; the test now writes the lanes it read into `lanes-read.json`. Painted speed numbers within 2.5 m of a stroke of our arrows or words are hidden the same way.

Use: `Hide(road)`, `Show(road)`, `ShowAll()` at any time, for roads and for junctions; `BeforeSave()` and `AfterSave()` around saving. While a player holds a road tool over a road, the game draws a copy of it with its arrows. 

### Other marks at junctions

| Mark | What it is | Hidden with the lines now? |
|---|---|---|
| stripes of a zebra crossing | the picture of the way for people itself, a lane of the junction without `SecondaryLane` | no, they stay |
| lines along such a way, if there are any | line kind whose lanes beside it are only for people | yes |
| stop line | line kind made for "crossing" lanes with `m_RequireStop`; belongs to the **road** that ends there | yes |
| give way line | the same with `m_RequireYield` | yes |
| parking bays, tram tracks, wires | line kinds too | yes, also the wires |

`GameLines.Of` tells them apart by the lanes they are made for, not by name, and `GameLines.Replaced` says which ones go when we paint ourselves: lines, stop and give way. *Guess:* which kinds the game's files really use; the trial "the game's arrows hidden" lists them.

## What the player sets

The mod's page in the game's options has two lines: a switch **Road paint (experimental)**, off at first since 0.2.0 by the owner's wish, and a list **Road paint region**. `PaintChoice.kReady` set to false takes both off the page and leaves cities untouched.

- The rest of the mod asks only `PaintChoice`: `On`, `Region`, and `Changes`, a number that goes up when one of the two becomes another. A painter compares `Changes` with the last one it saw. Opening a city does not always raise it: a city that was just opened has to be painted anyway.
- `src/Tool/PaintPick.cs` decides which region counts. With a city open, the list changes that city. Without one, it sets what new cities start with. A city that has no region yet gets that start when it is opened, and is saved with it.
- The start for new cities is USA until the player picks another (a guess; the owner didn't say).

### In saved cities

`PaintRegionSystem` writes a version and the region's number (USA 1, England 2, Germany 3, Japan 4, China 5; only ever add at the end). Read in the game's code, 1.7 (`EntitySerializer`, `EntityDeserializer`, `SystemSerializerLibrary`, `ObsoleteSystemSerializer`), not yet tried in the game:

| Case | What happens |
|---|---|
| Saved with the mod, opened without | Each system has its own part with name and length. The game doesn't know the name, logs a warning and skips the part. Saving again drops it. |
| Saved without the mod, opened with it | The game calls `SetDefaults`: the city gets the start for new cities. |
| Saved by a newer version | Version and number stay in front, in a block of their own, so whatever follows is skipped. An unknown region looks like the start, and its number is saved again unless the player picks another. |
| The part can't be read | The game logs it and goes on; the city gets the start. |
| The mod has a new version number | The saved name holds the mod's version. A second name without it (`FormerlySerializedAs`) finds the system anyway. |
| Maps from the editor | Saved with 0, no region. |

### In the settings file

The game saves only what differs from a newly made page. A default that isn't false or 0 has to stand at the property too, or switching it off is forgotten at the next start.

### To try in the game

1. Switch off, restart: still off.
2. City A Germany, city B Japan, open them in turn: the list shows the right one each time.
3. Open city A without the mod, and a city from before the mod with it.

## Regions

`Region.All` has the numbers. They come from the road manuals of each country as far as those could be read, and from aerial pictures:

- **USA**: MUTCD, 11th edition, part 3. The distance between the stripes is a guess.
- **England**: Traffic Signs Manual, chapter 5. The stripes are a guess.
- **Germany**: guide of DVR and DSGS; the stripes were measured on two motorways in Berlin (pictures of 2017): one every 4 m, arms 1 to 2.
- **Japan**: Chubu design manual; one stripe every 2.07 m was measured near Kyoto and fits it.
- **China**: GB 5768.3 and GB 51038-2015, in parts.

### Colours

Lane lines, stripes and the edge away from the median are white everywhere. The edge on the median side:

- **USA**: yellow (MUTCD 3B.09; also seen in a photo).
- **China**: yellow since May 2026 (GB 5768.3-2025). It was white before, and many roads still have that.
- **England**: white (Traffic Signs Manual, chapter 5; Highway Code, rule 130 for the stripes). No photo checked.
- **Germany**: white (StVO § 39; aerial pictures). Yellow is only for road works.
- **Japan**: white (photo and aerial pictures). Yellow lines where changing lanes is forbidden are not painted.

Streets have numbers of their own (`Region.street`). England's and China's dashes on streets and all widths there are from memory of the manuals, and count as guesses.
