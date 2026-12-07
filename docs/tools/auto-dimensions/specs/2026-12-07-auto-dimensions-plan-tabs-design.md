# Auto Dimensions: floor plan and ceiling plan tabs — design

**Status:** approved by Daniel on 2026-12-07 with one change: ceilings are included now. How they are measured
(call 1 and "Ceilings") is Claude's design, which he has not reviewed. Built; not yet checked in Revit.

## Why

- With no reference view in the project, the pane must be closed and reopened after drawing the first line.
- Floor plans and ceiling plans need different categories, but today they share one list, one set of
  categories and one reference view per level.

## Agreed with Daniel (2026-12-07)

- Two tabs, **Floor plans** and **Ceiling plans**, each with its own categories and ticked views.
  Create Dimensions runs the open tab only.
- A ceiling plan uses its own level's ceiling lines when there are any, otherwise the floor plan's lines.
- While there is no reference view, the Create Dimensions button is an **Update** button.
- A refresh icon beside the levels list.

## Claude's calls, to check

1. **A ceiling is measured at its edges.** Every straight line of its drawn outline that a string crosses gets
   one mark, holes drawn in the outline included. What light fixtures (or anything else) cut into the ceiling is
   ignored, as Daniel asked on 2026-12-07. See "Ceilings" below.
2. **The dimension type is per tab,** so it moves below the tabs. Ceiling plans have no openings to show
   heights for, and each tab then saves everything it needs by itself.
3. **Floors leaves the pane.** It was a disabled box with nothing planned behind it.
4. **Area and structural plans stay with the floor plans,** as today.
5. **Borrowing goes one way.** Floor plans never use a ceiling plan's lines. A project whose only lines are
   in a ceiling plan will show "no reference view" on the floor tab.
6. **Refresh keeps unsaved ticks** while the same project is open.
7. **First use:** each level's own reference view starts ticked; views that borrow lines start unticked.

## Behaviour

- **Tabs:** `ViewType.CeilingPlan` goes to Ceiling plans, every other plan view with a level to Floor plans.
  A level is listed on a tab only if it has views there. Categories: Walls, Doors, Windows on the floor
  tab; Walls and Ceilings on the ceiling tab.
- **Reference view, per level and tab:** the first view of that tab by ascending id that owns an outer or
  inner string. On the ceiling tab, failing that, the level's floor reference view; the level then shows
  "uses the lines of <view name>". Ref lines come from the same view as the strings.
- **Update:** judged for the open tab, borrowed lines included. If none of its levels has lines, the button
  reads Update and re-reads the project, enabled even with nothing ticked. Otherwise it is Create Dimensions,
  enabled as today. The status line says which line styles to draw.
- **Leftover dimensions:** before a view is dimensioned, dimensions tracked to that view by any string *not*
  used for it in this run are deleted. Without this, a ceiling plan that borrowed lines and later got its
  own would keep both sets. Only dimensions the tool made are touched.

- **Ceilings:** a ceiling counts when it hangs between the view's cut height and the top of its range (the next
  level up when the top is Unlimited), in the model and in loaded links. Edges are used, not side faces, because
  a basic ceiling has no thickness. Each outline line is measured at an edge lying on it, so a light that breaks the
  border does not lose the mark. Shaft openings are not in the outline and get no marks either. If the outline
  cannot be matched to any edge, every edge is used. Only edges within 5° of square to the string are marked.
  An edge lying on a wall face merges with it. Ceilings that give nothing to measure are counted in the summary. If Revit refuses a string with
  ceiling edges, the string is made again without them and the run summary says so, so walls are never lost.

## Build

- **Core:** one pure rule takes a level's views (id, name, is ceiling, owns strings) and returns its scope for
  each tab, including the borrowed view. The pane and the run both use it, since the run reads the project
  again. Unit tests: own lines, borrowed lines, no lines, floor never borrows, lowest id wins.
- **Storage:** the existing saved selection (schema V3) stays as the floor tab's. The ceiling tab gets a
  second record with the same fields under a new schema GUID. A run writes only its own tab's record, so it
  cannot wipe the other's, and floor selections survive the update. Ceiling ticks start from the defaults once.
- **Run:** the handler is told which tab to run.
- **UI:** one view model per tab holding categories, type and levels; the pane view model holds the two tabs,
  the status line and the button.

## Approaches considered

- **Two tabs — picked.** Clear separation; doing both kinds takes two presses.
- **One list with two category rows.** One press for everything, but a crowded pane.
- **Named setups.** Most flexible, but someone has to maintain them.

## Not in this change

Light fixtures, curved ceiling edges, and the open items in `backlog.md`.

## Checks in Revit (nothing here is checked yet)

1. No lines in the project: Update shows; draw a string, press it, and it becomes Create Dimensions.
2. Walls are dimensioned correctly in a ceiling plan, with its own lines and with borrowed ones. The ceiling
   plan's cut height and drawing plane have never been verified with this tool.
3. A ceiling plan that borrowed lines gets its own: after a re-run only the new dimensions remain, and the
   floor plan's are untouched.
4. Run each tab, reopen the project: both tabs remember their categories, type and views.
5. Refresh after ticking views without running: the ticks stay.
6. Ceiling edges are marked: a basic and a compound ceiling, a bulkhead edge in mid-room, a ceiling in a link. The
   ceilings of the storey above are not. The summary does not say Revit refused ceiling edges.
7. A string crossing recessed lights that cut the ceiling gives no marks at them, in the model and in a link; one
   through a light on the ceiling's border still marks the border; a hole drawn in the outline is still marked.
8. A string crossing a slanted ceiling edge keeps its other ceiling marks.
9. Re-run the floor tab on a model dimensioned before this change: nothing lost, nothing doubled.
10. "uses the lines of …" reads correctly with a view name mixing Hebrew, Latin and numbers.
