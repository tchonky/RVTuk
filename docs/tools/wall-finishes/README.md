# Wall Finishes

**What it is:** finish lines for the contractor. In a floor plan, press **Wall Finishes** on the
RVTuk panel. Every exposed wall face the view cuts gets a detail line 10 cm off the face, in the
open space in front of it. The line's style names the face's finish: the paint on that face, or
else the wall type's outermost layer on that side. Lines meet cleanly at the corners.

- **Only the outside of a build-up.** Where walls stand against each other, joined or not, the
  faces where they touch get no line.
- **Columns are wrapped.** Architectural and structural columns are read with the walls: a column
  inside a wall gets nothing, one standing free or out of a wall gets lines round its exposed faces,
  in the face's paint, else the column's own material (2026-12-20).
- **Shafts get no lines.** A space enclosed by walls whose narrow side is 60 cm or less (measured
  between the finish faces, a 50 × 200 cm shaft included) gets no line on any of its walls. Only a
  closed space counts: a shaft whose walls do not touch is read as part of the room outside it
  (2026-12-20).
- **Openings are ignored.** Lines run straight across doors, windows and wall openings. When
  those cannot be set aside for the read (another user has them borrowed in a workshared
  model), the lines break at each opening instead, and the tool says so.
- **Free ends are wrapped**, in the end's paint, or else the finish of the side the line turns from.
- **Re-runnable.** A second run in the same view replaces the lines and codes the tool drew
  there, hidden ones too. A line drawn by hand on a `_DP-Mat …` style is kept (a copy of one of the tool's
  lines counts as the tool's and is replaced). In a dependent view the run is
  its primary view's, which owns the lines.
- **Storefronts.** A curtain wall embedded in a wall is not crossed: the lines stop at it.
- **Narrow gaps.** In a gap or niche narrower than 20 cm, and between walls less than 20 cm
  apart, no line is drawn where it would come nearer than 10 cm to a wall, and some corners
  there may not meet. The tool says so.
- **Legend.** Each run rebuilds the drafting view **RVTuk Wall Finishes** (1:50): one sample line
  per finish style that has a line anywhere in the project, with the material's name. Place it
  on a sheet like any view.

**Line styles.** The one the [Material Browser](../material-browser/README.md) chose for the
material, kept in the library database, made when missing with the pattern and colour stored there.
Otherwise one per material, `_DP-Mat <material name>`, made the first time that material
appears, in the material's own colour with a solid pattern. Set a pattern (or a darker colour for
white finishes) once in Object Styles; the tool never changes a style that exists.

**Material codes.** Each line carries its material's **Mark** (Material Browser → Identity) as a
text beside its middle, on the side away from the wall, turned along it and never upside down. A material without a Mark gets
no text, and neither does a line too short for its code at the view's scale (with half a text
height clear at each end — an estimate from the code's length, the text size and width factor,
since Revit gives no width before a text exists; after changing the view's scale, run again).
The texts use the text type `_DP-Mat Mark`, made the first time from the default text type with
a transparent background; set its size or background once in the project, the tool never changes
it again. (A project where a build before 2026-12-07 ran has it opaque.) The tool does not check
what else is there: in a narrow space at a small scale, codes can run into the opposite wall's.

**Not handled:** linked models, curtain walls, walls the cut plane does not cut, walls of one build-up that do not
touch (even a 1 mm gap leaves each wall with its own lines).

**Status:** built, Revit 2024–2027, **not yet checked in Revit** — see the plan's checklists.
Behind `RegisterWallFinishes` (on) in `src/RVTuk.Revit/Application.cs`. Not in KKarea (2023).

**Entry point:** `src/RVTuk.Revit/WallFinishes/Commands/WallFinishesCommand.cs`.
[Design](specs/2026-11-26-wall-finishes-design.md) · [Plan](plans/2026-11-26-wall-finishes.md)
