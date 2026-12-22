using System;
using System.Collections.Generic;
using System.Linq;

namespace RVTuk.Core.OfficeStandards
{
    /// <summary>What a field's text holds, which decides how it is checked, compared and edited.</summary>
    public enum FieldKind
    {
        /// <summary>A pen number, 1 to 16.</summary>
        Pen,
        /// <summary>#RRGGBB.</summary>
        Colour,
        /// <summary>Yes or No.</summary>
        YesNo,
        /// <summary>One of the field's <see cref="FieldSpec.Choices"/>.</summary>
        Choice,
        /// <summary>A line pattern's name, or Solid.</summary>
        LinePattern,
        /// <summary>A fill pattern's name, " [model]" after a model one; Solid fill; or empty for none.</summary>
        FillPattern,
        /// <summary>A drafting fill pattern's name, Solid fill, or empty: Revit takes no model pattern as a filled region's background.</summary>
        DraftingPattern,
        /// <summary>A line pattern's dashes, dots and spaces (<see cref="PatternText.FormatSegments"/>).</summary>
        Segments,
        /// <summary>A fill pattern's grids, as .pat lines (<see cref="PatternText.FormatGrids"/>).</summary>
        Grids,
        /// <summary>Free text: a parameter's group, by the label Revit gives it.</summary>
        Text,
        /// <summary>Fixed when the type is made, never edited or synced: a shared parameter's GUID, its data type.</summary>
        Fixed,
        /// <summary>Category names, one a line, in any order.</summary>
        Categories,
    }

    /// <summary>One field of a kind of type. Its value is always text, checked by <see cref="FieldRules"/>.</summary>
    public sealed class FieldSpec
    {
        public FieldSpec(string name, FieldKind kind, params string[] choices)
        {
            Name = name;
            Kind = kind;
            Choices = choices;
        }

        public string Name { get; }
        public FieldKind Kind { get; }
        public IReadOnlyList<string> Choices { get; }
    }

    /// <summary>
    /// A kind of office standard: its fields, listed once, which one comparer, one library and one
    /// window serve. A new kind made of parameters is a new entry here plus its reader and writer
    /// on the Revit side.
    /// </summary>
    public sealed class StandardKind
    {
        public const string LinePatternKey = "linepattern";
        public const string DraftingPatternKey = "draftingpattern";
        public const string ModelPatternKey = "modelpattern";
        public const string LineStyleKey = "linestyle";
        public const string FilledRegionKey = "filledregion";
        public const string ProjectParameterKey = "projectparameter";

        /// <summary>Revit's own orientations of a drafting pattern in a host's layers, as its Fill Patterns dialog names them.</summary>
        public static readonly string[] Orientations = { "Orient to view", "Keep readable", "Align with element" };

        private readonly string _useOne, _useMany;

        private StandardKind(string key, string label, string group, string useOne, string useMany, bool canRename, params FieldSpec[] fields)
        {
            Key = key;
            Label = label;
            Group = group;
            _useOne = useOne;
            _useMany = useMany;
            CanRename = canRename;
            Fields = fields;
        }

        public string Key { get; }
        public string Label { get; }
        /// <summary>One of it, in a sentence: "line style".</summary>
        public string Noun => Label.ToLowerInvariant().TrimEnd('s');
        /// <summary>The heading it is listed under.</summary>
        public string Group { get; }
        /// <summary>False where Revit cannot rename the element: a line style is a subcategory, whose name the API cannot change.</summary>
        public bool CanRename { get; }
        public IReadOnlyList<FieldSpec> Fields { get; }

        /// <summary>What a row says about what uses the type.</summary>
        public string Uses(int count) => count == 0 ? "Not used in this project"
            : string.Format(count == 1 ? _useOne : _useMany, count);

        public static readonly StandardKind FilledRegions = new StandardKind(FilledRegionKey, "Filled regions", "Annotation",
            "1 placed", "{0} placed", true,
            new FieldSpec("Foreground pattern", FieldKind.FillPattern),
            new FieldSpec("Foreground colour", FieldKind.Colour),
            new FieldSpec("Background pattern", FieldKind.DraftingPattern),
            new FieldSpec("Background colour", FieldKind.Colour),
            new FieldSpec("Line weight", FieldKind.Pen),
            new FieldSpec("Masking", FieldKind.YesNo));

        public static readonly StandardKind LineStyles = new StandardKind(LineStyleKey, "Line styles", "Graphics",
            "1 line", "{0} lines", false,
            new FieldSpec("Pen", FieldKind.Pen),
            new FieldSpec("Colour", FieldKind.Colour),
            new FieldSpec("Pattern", FieldKind.LinePattern));

        public static readonly StandardKind LinePatterns = new StandardKind(LinePatternKey, "Line patterns", "Graphics",
            "Used by 1 style", "Used by {0} styles", true,
            new FieldSpec("Segments", FieldKind.Segments));

        // Two kinds, as Revit's Fill Patterns dialog has two lists: one name can be both a drafting and a model pattern.
        public static readonly StandardKind DraftingPatterns = new StandardKind(DraftingPatternKey, "Drafting patterns", "Graphics",
            "Used by 1 material or type", "Used by {0} materials or types", true,
            new FieldSpec("Grids", FieldKind.Grids),
            new FieldSpec("Orientation", FieldKind.Choice, Orientations));

        public static readonly StandardKind ModelPatterns = new StandardKind(ModelPatternKey, "Model patterns", "Graphics",
            "Used by 1 material or type", "Used by {0} materials or types", true,
            new FieldSpec("Grids", FieldKind.Grids));

        /// <summary>A project parameter: shared ones by the GUID in the office's shared parameter file; a plain one has none.</summary>
        public static readonly StandardKind ProjectParameters = new StandardKind(ProjectParameterKey, "Project parameters", "Project",
            "Holds values", "Holds values", false,
            new FieldSpec("GUID", FieldKind.Fixed),
            new FieldSpec("Data type", FieldKind.Fixed),
            new FieldSpec("Group", FieldKind.Text),
            new FieldSpec("Binding", FieldKind.Choice, "Instance", "Type"),
            new FieldSpec("Categories", FieldKind.Categories));

        /// <summary>Every kind, as the window lists them.</summary>
        public static readonly IReadOnlyList<StandardKind> All = new[] { FilledRegions, LineStyles, LinePatterns, DraftingPatterns, ModelPatterns, ProjectParameters };

        /// <summary>The order OK applies them in: a pattern before what draws with it.</summary>
        public static readonly IReadOnlyList<StandardKind> ApplyOrder = new[] { LinePatterns, DraftingPatterns, ModelPatterns, LineStyles, FilledRegions, ProjectParameters };

        public static StandardKind? Find(string key) => All.FirstOrDefault(k => k.Key == key);

        /// <summary>The types a type draws with, as (kind, name): a line style's pattern, a filled region's two. Revit's own Solid patterns are not types.</summary>
        public IEnumerable<(string Kind, string Name)> References(StandardType type)
        {
            foreach (var f in Fields)
            {
                var r = FieldRules.Reference(f, type.Get(f.Name));
                if (r != null) yield return r.Value;
            }
        }

        public override string ToString() => Label;
    }
}
