# Painted roads

Lanes, stripes and lines as on real roads, worked out by the mod. **Not in the mod yet.** `src/Tool/Painter.cs` works the paint out and is tested outside the game. Whether the game takes it is what the group `paint` of the [test in the game](testing.md) finds out; it has not run yet.

## How it works

`Painter.Paint` gets nothing but lanes: places along the middle, and a width. So it will work the same for a plan, for a road that stands, and after a player has changed what connects to what. For each side of each lane it asks what lies beside it:

| Beside the lane | Paint |
|---|---|
| nothing | a solid line |
| another lane the same way | dashes |
| the same, up to 300 m from where one of the two joins or leaves | short, wide dashes |
| a gap of up to 4.5 m to a lane that parts or meets | a solid line, and the gap is filled with V stripes. Their tips point to where the traffic comes from |
| a lane the other way | a solid line on each side |
| the inside of a lane, or a road that crosses | nothing |

Roads more than 2.5 m apart in height have nothing to do with each other. Dashes run on where one piece of road ends and the next begins.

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

Still to come: arrows, words such as EXIT, the soft curve of a lane where a ramp leaves, and the settings: one switch, and the region as a drop-down list.
