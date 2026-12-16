# Backlog

## Night review, 2026-12-16

- Not checked in Revit: the command has no try/catch and rewrites every text in one transaction, so one text that cannot be edited (in a group, or owned by another user) may fail the whole update (`RoofHeightsCommand.Update`).
