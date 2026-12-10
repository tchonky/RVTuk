using System;
using System.Collections.Generic;
using System.Linq;
using RVTuk.Core.MaterialBrowser;
using RVTuk.UI.Shared.ViewModels;

namespace RVTuk.UI.MaterialBrowser.ViewModels
{
    /// <summary>The browser: one tab per material class, edits held until OK.</summary>
    public sealed class MaterialBrowserViewModel
    {
        private readonly List<MaterialRowViewModel> _rows;

        public MaterialBrowserViewModel(IEnumerable<MaterialRecord> materials,
            IReadOnlyList<FillPatternInfo> fillPatterns, IReadOnlyList<LinePatternInfo> linePatterns,
            IReadOnlyList<LineStyleInfo> lineStyles, bool canChooseLineStyles, string? note)
        {
            CanChooseLineStyles = canChooseLineStyles;
            FillPatterns = fillPatterns;
            LineStyles = lineStyles;
            Note = note;
            var fills = fillPatterns.ToDictionary(p => p.Id);
            var lines = linePatterns.ToDictionary(p => p.Id);
            var styles = lineStyles.GroupBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
            _rows = materials
                .OrderBy(m => m.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(m => new MaterialRowViewModel(m, fills, lines, styles))
                .ToList();
            var classes = new HashSet<string>(MaterialTabs.All.Select(t => t.Class), StringComparer.OrdinalIgnoreCase);
            Tabs = MaterialTabs.All
                .Select(t => new MaterialTabViewModel(t.Title,
                    _rows.Where(r => string.Equals(r.Original.Class, t.Class, StringComparison.OrdinalIgnoreCase)).ToList()))
                .Append(new MaterialTabViewModel(MaterialTabs.OtherTitle,
                    _rows.Where(r => !classes.Contains(r.Original.Class)).ToList()))
                .ToList();
        }

        public IReadOnlyList<MaterialTabViewModel> Tabs { get; }
        public IReadOnlyList<FillPatternInfo> FillPatterns { get; }
        /// <summary>The project's line styles, by name, for the line's list.</summary>
        public IReadOnlyList<LineStyleInfo> LineStyles { get; }
        /// <summary>False when the library database cannot be written here, which is where the choice is kept.</summary>
        public bool CanChooseLineStyles { get; }
        /// <summary>Shown under the list when set, e.g. that the line styles cannot reach the database.</summary>
        public string? Note { get; }

        public IEnumerable<MaterialRowViewModel> Changed => _rows.Where(r => r.IsChanged);
    }

    public sealed class MaterialTabViewModel
    {
        public MaterialTabViewModel(string title, IReadOnlyList<MaterialRowViewModel> rows)
        {
            Header = $"{title} ({rows.Count})";
            Rows = rows;
        }

        public string Header { get; }
        public IReadOnlyList<MaterialRowViewModel> Rows { get; }
    }

    /// <summary>One material. <see cref="Current"/> is edited; <see cref="Original"/> is what the document holds.</summary>
    public sealed class MaterialRowViewModel : ViewModelBase
    {
        private readonly IReadOnlyDictionary<long, FillPatternInfo> _fills;
        private readonly IReadOnlyDictionary<long, LinePatternInfo> _lines;
        private readonly IReadOnlyDictionary<string, LineStyleInfo> _styles;

        public MaterialRowViewModel(MaterialRecord original,
            IReadOnlyDictionary<long, FillPatternInfo> fills, IReadOnlyDictionary<long, LinePatternInfo> lines,
            IReadOnlyDictionary<string, LineStyleInfo> styles)
        {
            Original = original;
            Current = original.Copy();
            _fills = fills;
            _lines = lines;
            _styles = styles;
        }

        public MaterialRecord Original { get; }
        public MaterialRecord Current { get; }

        public string Name => Current.Name;
        public List<MaterialField> Fields => Current.Fields;

        public FillPatternInfo? CutPattern => _fills.TryGetValue(Current.Cut.PatternId, out var p) ? p : null;
        public Rgb? CutColour => Current.Cut.Colour;
        public FillPatternInfo? SurfacePattern => _fills.TryGetValue(Current.Surface.PatternId, out var p) ? p : null;
        public Rgb? SurfaceColour => Current.Surface.Colour;
        public bool LineStyleExists => _styles.ContainsKey(Current.LineStyleName);
        /// <summary>The chosen style's look; the look it will be made with when the project lacks it.</summary>
        private PatternSlot LineLook => _styles.TryGetValue(Current.LineStyleName, out var s) ? s.Look : Current.NewLineLook;
        public LinePatternInfo? LinePattern => _lines.TryGetValue(LineLook.PatternId, out var p) ? p : null;
        public Rgb? LineColour => LineLook.Colour;

        public string LineStyleLabel => Current.LineStyleName + (LineStyleExists ? "" : "  (not in this project yet)");

        public void SetCut(long patternId, Rgb? colour)
        {
            Current.Cut = new PatternSlot { PatternId = patternId, Colour = colour };
            OnPropertyChanged(nameof(CutPattern));
            OnPropertyChanged(nameof(CutColour));
        }

        public void SetSurface(long patternId, Rgb? colour)
        {
            Current.Surface = new PatternSlot { PatternId = patternId, Colour = colour };
            OnPropertyChanged(nameof(SurfacePattern));
            OnPropertyChanged(nameof(SurfaceColour));
        }

        public void SetLineStyle(string name)
        {
            Current.LineStyleName = name;
            OnPropertyChanged(nameof(LinePattern));
            OnPropertyChanged(nameof(LineColour));
            OnPropertyChanged(nameof(LineStyleLabel));
        }

        public bool CutChanged => !Current.Cut.SameAs(Original.Cut);
        public bool SurfaceChanged => !Current.Surface.SameAs(Original.Surface);
        public bool LineChanged => Current.LineStyleName != Original.LineStyleName;

        public IEnumerable<MaterialField> ChangedFields =>
            Current.Fields.Where((f, i) => f.Value != Original.Fields[i].Value);

        public bool IsChanged => CutChanged || SurfaceChanged || LineChanged || ChangedFields.Any();
    }
}
