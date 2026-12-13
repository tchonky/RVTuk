# Roof Heights

Ribbon "Roof Heights", on the RVTuk panel, gated by `RegisterRoofHeights` (hidden in the installer).
Asked for by Daniel on 2026-12-13: spot elevations measure only from a level, the project base point
or the survey point, never from the roof's own bottom, and a helper level adds model complexity.

- **Place:** select one or more roofs in a plan view and press the button. A text goes at every corner
  and shape-edit point of each roof's top that has none in this view yet, reading the roof's height
  above its bottom in the project's length units.
- **Update:** every press rewrites every Roof Heights text in the project, so pressing it with nothing
  selected refreshes them after the roof changes. One undo step.
- Each text stores its roof's UniqueId and the point it measures (Extensible Storage,
  `RVTukRoofHeightText`), so it can be dragged anywhere and still reads that point.
- A point no longer on the roof shows **?**. Selecting the roof again deletes its "?" texts in that
  view and adds texts at the new corners.
- The bottom is taken as flat (Daniel: it always is): its lowest corner.

Code: `src/RVTuk.Revit/RoofHeights/RoofHeightsCommand.cs`, one plain external command.
Compiled for 2025 and 2027, **not yet checked in Revit**. Known gap: a text Revit refuses to change
(another user's workset) fails the whole run.
