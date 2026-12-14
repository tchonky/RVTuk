# Roof Heights

Ribbon "Roof Heights", on the RVTuk panel, gated by `RegisterRoofHeights` (hidden in the installer).
Asked for by Daniel on 2026-12-13: spot elevations measure only from a level, the project base point
or the survey point, never from the roof's own bottom, and a helper level adds model complexity.

- **Place:** select one or more roofs in a plan view and press the button. A roof with no texts in this
  view gets one at every corner and shape-edit point of its top: its height above its bottom in metres
  with a sign, `+0.05` (Daniel, 2026-12-14). Delete the ones not needed; they never come back. A roof
  that already has texts in the view gets none added: delete them all to start it over.
- **Update:** every press rewrites every Roof Heights text in the project, so pressing it with nothing
  selected refreshes them after the roof changes. One undo step.
- Each text stores its roof's UniqueId and the point it measures (Extensible Storage,
  `RVTukRoofHeightText`), so it can be dragged anywhere and still reads that point.
- A point no longer on the roof shows **?**. When every text of a roof in a view shows "?",
  selecting it again replaces them with texts at the new corners.
- **Slopes** (Daniel, 2026-12-14): the same press puts a `2.0% →` text in the middle of every sloped
  face of the top, the arrow pointing downhill (`← 2.0%` when downhill is to the left, so it never
  reads upside down). Update rewrites the number and turns the text. They are texts, not Revit Spot
  Slopes: the API can create spot elevations and coordinates, but no spot slope. Their own schema,
  `RVTukRoofSlopeText`; deleted ones stay deleted, as for heights.
- The bottom is taken as flat (Daniel: it always is): its lowest corner.

Code: `src/RVTuk.Revit/RoofHeights/RoofHeightsCommand.cs`, one plain external command.
Compiled for 2025 and 2027, **not yet checked in Revit**. Known gap: a text Revit refuses to change
(another user's workset) fails the whole run.
