# Wall Finishes — backlog

## To check in Revit

- The whole tool: the checklists in Tasks 2–4 of the [plan](plans/2026-11-26-wall-finishes.md).
- Paint survives the rolled-back deletion of a wall's inserts.
- Whether that deletion needs ownership in a workshared or cloud model (else the fallback runs).
- Speed on a full floor of a large project.
- A straight run of two finishes (two wall types in line, or a split, painted face): each part
  keeps its own line style. Edges are split where a face ends; if `CreateViaOffset` merges the
  collinear pieces again, the whole run takes one finish.

- From the 2026-11-29 fixes, each read from the API docs and not seen in Revit:
  - A wall embedded in another no longer stops the run, and the lines stop at a storefront
    (`GetGeneratingElementIds` names the embedded curtain wall for the faces it cuts).
  - A free-standing wall 10 cm thick or less, and two walls less than 10 cm apart, get their
    lines on the right side.
  - A niche narrower than 20 cm: the rest of that outline is still drawn, and the report says so.
  - Split Face regions painted apart each keep their own style (`Face.GetRegions`, and
    `IsPainted` answering for a region).
  - A vertically compound wall type takes the layer at the cut height (`Face.MaterialElementId`).
  - A second run leaves a hand-drawn `_DP-Mat` line alone and removes its own hidden lines.
  - A run in a dependent view draws in the primary, and a second dependent does not double them.

## Open questions

- A wall hidden in the view (by category, filter or temporary hide) is left out of the merge,
  so the face it covered on its neighbour gets a line. Wanted, or should hidden walls still count?
- A zero-thickness membrane layer on the outside of a wall type is taken as the finish. If the
  office uses those for something else (vapour barrier), the next layer should be taken.
- Walls of one build-up that do not touch are not merged. Only Revit 2027 can tell a finish wall
  attached to another (`Wall.GetHostWallId`); a "nearer than N cm counts as touching" rule is
  the alternative.

## Deferred (from the reviews, 2026-11-29)

- At the mouth of a niche narrower than 20 cm, the face lines either side overlap by
  (20 cm − the niche's width). Clip collinear overlapping runs at the middle of the overlap.
- A wall the merge refuses that is thicker than 20 cm and butts another: the other wall's line
  leaves a stub inside it. Test the samples against the other loops' faces too.
- Lines drawn by a build before 2026-11-29 carry no mark and are never removed by a re-run
  (no such build was run in a kept model, as far as is known). Delete them by hand.
- A marked line inside a detail group: what deleting it through the API does is not known.

## Deferred (from the review, 2026-11-26)

- An edge whose midpoint misses every face is filled from its neighbour, not counted.
- Ceiling and area plans pass the view check (spec: floor plans).
- Each run wipes anything added to the legend view by hand.
- Two material names that differ only in refused characters share one style.
