# Backlog

## Night review, 2026-12-16

- Material Legend, to check in Revit: a legend view may refuse `ViewDuplicateOption.Duplicate` (`MaterialLegend.Draw`); if it does, use `WithDetailing` and wipe what comes along.
- Material Legend: every `4-TE_1… – …` legend is wiped by name prefix, so a hand-made one with such a name is cleared too.
