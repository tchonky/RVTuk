# Assembly Code Editor

**What it is:** the office assembly code file, edited from Revit. Press **Assembly Code Editor** on
the Setup panel in a project. It was the Keynote Editor until 2026-12-15: a multi-category tag
cannot show the keynote, so the office uses the Assembly Code instead (Daniel). The window is the
same one, from the mock https://claude.ai/artifact/9bHZFvd9VYSDFmfo1iLJ6Z. `KK_Keynotes.txt` is no
longer read or written. Materials have no assembly code; Daniel is looking for another way there.

**The file** is always `KK_AssemblyCodes.txt` in the `.Template` folder of the office library on ACC
(Desktop Connector): `%USERPROFILE%\DC\ACCDocs\KKarc\_KKarc Cloud\Project Files\.Template`. The
path is fixed in code (`AssemblyCodeFile.Folder`; Daniel, 2026-12-15): no file picker, and the Family
Browser's library setting does not move it.

- No `.Template` folder: an error asking to install Desktop Connector; the editor does not open.
- No file: an empty one is made (UTF-16 with a byte order mark), when the folder can be written.
- **Who may edit is who may write to `.Template`**, set on ACC (Daniel). Everybody else gets the
  tree read-only, but can still fix the project's types (that changes the project, not the file).

**The format** is Autodesk's (`UniformatClassifications.txt`): code, description, level (1 to 5) and
an optional Revit category id, with tabs between. The file names no parents: a code sits under the
nearest line above it with a lower level. So the file is written heading first, then what it holds,
sorted as the tree shows it, and a sixth level is refused. Category ids are kept, not edited.

**Assembly codes tab:** the tree, with how many types in the project use each code. Select one to
change its code, description or the heading it sits **Under**; **New inside**, **New beside**,
**Delete** (a heading must be emptied first). Renaming a used code re-points this project's types;
other projects list the old code on their own Not in the file tab.

**Not in the file tab:** every code carried by a type of the project that the file lacks, such as
Autodesk's own codes in loaded families. Change each to a code of the file, or **Clear** it.

**OK** writes the file when it changed, then in one undo step points the project's assembly code
table at it, reloads it, and re-points or clears the types. It reloads even when nothing changed:
that is how a project gets codes somebody else wrote. When Revit refuses the file, the project is
left as it was and the reason is shown; lines that Revit leaves out are listed.

**Not yet checked in Revit** (it compiles for 2024–2027 and its Core tests pass):

- whether Revit takes free codes such as "Metal" (its API has a `HasInvalidKey` check "against the
  level and parent key", but 289 of the 795 codes in Autodesk's own file do not start with their
  heading's code), Hebrew, and an empty file;
- which path Revit shows for the file afterwards. The project stores a path with the Windows user's
  name in it, so a colleague may have to press OK once to get later changes.

**Entry point:** `src/RVTuk.Revit/AssemblyCodeEditor/Commands/AssemblyCodeEditorCommand.cs`; the file
format is `src/RVTuk.Core/AssemblyCodeEditor/AssemblyCodeFile.cs`, the window
`src/RVTuk.UI/AssemblyCodeEditor/`. Behind `RegisterAssemblyCodeEditor` in `Application.cs`, in the Setup
panel's slide-out.
