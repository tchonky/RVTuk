# Keynote Editor

**What it is:** the office keynote file, edited from Revit. Press **Keynote Editor** on the Setup
panel in a project. Design mock: https://claude.ai/artifact/9bHZFvd9VYSDFmfo1iLJ6Z (Daniel approved
it on 2026-12-10).

**The file** is `KK_Keynotes.txt` in the library's `.Template` folder on ACC (Desktop Connector),
beside `.DB`: `<library>\.Template\KK_Keynotes.txt`, the library being the Family Browser's
(`AppConfig.DefaultLibraryFolderPath` when none is set). There is no file picker (Daniel).

- No `.Template` folder: an error asking to install Desktop Connector; the editor does not open.
- No file: an empty one is made (UTF-16 with a byte order mark), when the folder can be written.
- **Who may edit is who may write to `.Template`**, set on ACC (Daniel). Everybody else gets the
  tree read-only, but can still fix the project's elements (that changes the project, not the file).
  The check is `LibraryCache.CanWrite`.

**Keynotes tab:** the file as a tree, like Revit's Keynotes dialog, with how many elements in the
project use each key. Select one to change its key, text or the heading it sits **Under** (that is
how it moves); **New inside**, **New beside**, **Delete** (a heading must be emptied first).
Renaming a used key re-points this project's elements to the new key; other projects are not
touched and will list the old key on their own Not in the file tab.

**Not in the file tab:** every key carried by an element, type or material of the project that the
file lacks (old files, typed by hand, copied from elsewhere, or deleted here). Change each to a
keynote of the file, or **Clear** it.

**Search** (beside OK/Cancel) matches word by word on key and text, keeping each match's headings.

**OK** writes the file (in the encoding it was read in; blank lines are dropped, comment lines kept
first), then in one undo step points the project's keynote table at the office file (reloading it)
and re-points or clears the elements. Elements that cannot be changed (in a group, owned by somebody
else) are counted and keep their keynote.

**Status:** built, Revit 2024–2027, compiled and its Core tests pass, but **not yet checked in Revit**. Behind
`RegisterKeynoteEditor` in `src/RVTuk.Revit/Application.cs`, in the Setup panel's slide-out.

**Entry point:** `src/RVTuk.Revit/KeynoteEditor/Commands/KeynoteEditorCommand.cs`; the file format
is `src/RVTuk.Core/KeynoteEditor/KeynoteFile.cs`, the window `src/RVTuk.UI/KeynoteEditor/`.
