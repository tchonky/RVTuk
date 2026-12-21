using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.Revit.DB;
using RVTuk.Core.OfficeStandards;
using RVTuk.Core.Shared.Graphics;

namespace RVTuk.Revit.OfficeStandards
{
    /// <summary>
    /// The open project's side of Office Standards: its types of each kind read as the text the
    /// office library keeps, with how many things use each, and the office's types written into
    /// it on OK. A pattern a type draws with comes along only when the project lacks it: one the
    /// project has is never changed behind its own row's back.
    /// </summary>
    internal sealed class ProjectStandards
    {
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        private readonly Document _doc;
        private readonly Category _lines;
        private Dictionary<long, int>? _fillUses;
        private Dictionary<string, List<ProjectType>>? _read;

        public ProjectStandards(Document doc)
        {
            _doc = doc;
            _lines = doc.Settings.Categories.get_Item(BuiltInCategory.OST_Lines);
        }

        // ── Reading ─────────────────────────────────────────────────────────

        public Dictionary<string, List<ProjectType>> ReadAll() => _read = StandardKind.All.ToDictionary(k => k.Key, Read);

        public List<ProjectType> Read(StandardKind kind)
        {
            switch (kind.Key)
            {
                case StandardKind.LinePatternKey: return LinePatterns();
                case StandardKind.DraftingPatternKey: return FillPatterns(FillPatternTarget.Drafting);
                case StandardKind.ModelPatternKey: return FillPatterns(FillPatternTarget.Model);
                case StandardKind.LineStyleKey: return LineStyles();
                case StandardKind.FilledRegionKey: return FilledRegions();
                default: return new List<ProjectType>();
            }
        }

        private List<ProjectType> LinePatterns()
        {
            // What draws with a line pattern: every style, object styles and line styles alike, in projection or cut.
            var uses = new Dictionary<long, int>();
            foreach (var c in AllCategories())
            {
                var seen = new HashSet<long>();
                foreach (var gst in new[] { GraphicsStyleType.Projection, GraphicsStyleType.Cut })
                {
                    ElementId id;
                    try { id = c.GetLinePatternId(gst); }
                    catch { continue; }
                    if (id != ElementId.InvalidElementId && seen.Add(id.Value)) Count(uses, id.Value);
                }
            }
            return new FilteredElementCollector(_doc).OfClass(typeof(LinePatternElement)).Cast<LinePatternElement>()
                .Select(e => new ProjectType
                {
                    Id = e.Id.Value,
                    Uses = Uses(uses, e.Id.Value),
                    Type = Make(StandardKind.LinePatternKey, e.Name,
                        ("Segments", PatternText.FormatSegments(e.GetLinePattern().GetSegments().Select(s => (Mark(s.Type), s.Length))))),
                })
                .ToList();
        }

        private List<ProjectType> FillPatterns(FillPatternTarget target)
        {
            // What draws with a fill pattern: materials and filled region types.
            if (_fillUses == null)
            {
                _fillUses = new Dictionary<long, int>();
                foreach (var m in new FilteredElementCollector(_doc).OfClass(typeof(Material)).Cast<Material>())
                    foreach (var id in new[] { m.CutForegroundPatternId, m.CutBackgroundPatternId, m.SurfaceForegroundPatternId, m.SurfaceBackgroundPatternId }.Distinct())
                        if (id != ElementId.InvalidElementId) Count(_fillUses, id.Value);
                foreach (var t in new FilteredElementCollector(_doc).OfClass(typeof(FilledRegionType)).Cast<FilledRegionType>())
                    foreach (var id in new[] { t.ForegroundPatternId, t.BackgroundPatternId }.Distinct())
                        if (id != ElementId.InvalidElementId) Count(_fillUses, id.Value);
            }
            var kind = target == FillPatternTarget.Model ? StandardKind.ModelPatternKey : StandardKind.DraftingPatternKey;
            var result = new List<ProjectType>();
            foreach (var e in new FilteredElementCollector(_doc).OfClass(typeof(FillPatternElement)).Cast<FillPatternElement>())
            {
                var p = e.GetFillPattern();
                if (p.IsSolidFill || p.Target != target) continue;
                var t = Make(kind, e.Name, ("Grids", PatternText.FormatGrids(p.GetFillGrids().Select(ToGrid))));
                if (target == FillPatternTarget.Drafting) t.Set("Orientation", OrientationName(p.HostOrientation));
                result.Add(new ProjectType { Id = e.Id.Value, Uses = Uses(_fillUses, e.Id.Value), Type = t });
            }
            return result;
        }

        private List<ProjectType> LineStyles()
        {
            var uses = new Dictionary<long, int>();
            foreach (var c in new FilteredElementCollector(_doc).OfClass(typeof(CurveElement)).Cast<CurveElement>())
            {
                Category? style;
                // A sketch line of another category may answer with no style, or refuse to.
                try { style = (c.LineStyle as GraphicsStyle)?.GraphicsStyleCategory; }
                catch { continue; }
                if (style != null) Count(uses, style.Id.Value);
            }
            var result = new List<ProjectType>();
            foreach (Category s in _lines.SubCategories)
            {
                result.Add(new ProjectType
                {
                    Id = s.Id.Value,
                    Uses = Uses(uses, s.Id.Value),
                    Type = Make(StandardKind.LineStyleKey, s.Name,
                        ("Pen", (s.GetLineWeight(GraphicsStyleType.Projection) ?? 1).ToString(Inv)),
                        ("Colour", ColourText(s.LineColor)),
                        ("Pattern", LinePatternName(s.GetLinePatternId(GraphicsStyleType.Projection)))),
                });
            }
            return result;
        }

        private List<ProjectType> FilledRegions()
        {
            var uses = new Dictionary<long, int>();
            foreach (var r in new FilteredElementCollector(_doc).OfClass(typeof(FilledRegion)))
                Count(uses, r.GetTypeId().Value);
            return new FilteredElementCollector(_doc).OfClass(typeof(FilledRegionType)).Cast<FilledRegionType>()
                .Select(t => new ProjectType
                {
                    Id = t.Id.Value,
                    Uses = Uses(uses, t.Id.Value),
                    Type = Make(StandardKind.FilledRegionKey, t.Name,
                        ("Foreground pattern", FillPatternField(t.ForegroundPatternId)),
                        ("Foreground colour", ColourText(t.ForegroundPatternColor)),
                        ("Background pattern", FillPatternField(t.BackgroundPatternId)),
                        ("Background colour", ColourText(t.BackgroundPatternColor)),
                        ("Line weight", t.LineWeight.ToString(Inv)),
                        ("Masking", t.IsMasking ? "Yes" : "No")),
                })
                .ToList();
        }

        // ── Writing ─────────────────────────────────────────────────────────

        /// <summary>
        /// OK: every Sync and Get, patterns first, each in its own sub-transaction so one that
        /// Revit refuses is left out and the rest still go in. Returns what was left out, and why.
        /// </summary>
        public List<string> Apply(IReadOnlyList<PendingChange> changes, StandardsLibrary library)
        {
            var skipped = new List<string>();
            foreach (var kind in StandardKind.ApplyOrder)
            {
                foreach (var change in changes.Where(c => c.Kind == kind))
                {
                    string? error;
                    using (var sub = new SubTransaction(_doc))
                    {
                        sub.Start();
                        try { error = Write(change, library); }
                        catch (Exception e) { error = e.Message; }
                        if (error == null) sub.Commit();
                        else sub.RollBack();
                    }
                    if (error != null) skipped.Add(change.Office.Name + " (" + kind.Label.ToLowerInvariant() + "): " + error);
                }
            }
            return skipped;
        }

        /// <summary>
        /// The maintainer's Save: the edited type made in this project, then rolled back, so one
        /// Revit refuses never reaches the library. Under its own name, so a name Revit refuses is
        /// caught too, unless the project has that name already. Why, or null.
        /// </summary>
        public string? Try(StandardType type, StandardsLibrary library)
        {
            var probe = type.Copy();
            if (_read != null && _read.TryGetValue(type.Kind, out var mine)
                && mine.Any(p => StandardsComparer.Key(p.Type.Name) == StandardsComparer.Key(type.Name)))
                probe.Name = "RVTuk check " + Guid.NewGuid().ToString("N").Substring(0, 8);
            try
            {
                using var t = new Transaction(_doc, "RVTuk — check an office type");
                t.Start();
                try { return Write(new PendingChange(StandardKind.Find(type.Kind)!, probe, null), library); }
                finally { t.RollBack(); }
            }
            catch (Exception e)
            {
                return "Revit refuses it: " + e.Message;
            }
        }

        private string? Write(PendingChange change, StandardsLibrary library)
        {
            var o = change.Office;
            var id = change.Project == null ? ElementId.InvalidElementId : new ElementId(change.Project.Id);
            if (change.Project != null && _doc.IsWorkshared && OwnedByOther(id)) return "another user is editing it; sync with central and try again.";

            switch (change.Kind.Key)
            {
                case StandardKind.LinePatternKey:
                {
                    if (change.Project == null) LinePatternElement.Create(_doc, ToLinePattern(o, o.Name));
                    else
                    {
                        // Set under its own name, then renamed: Revit refuses a pattern named as one it has.
                        var e = (LinePatternElement)_doc.GetElement(id);
                        e.SetLinePattern(ToLinePattern(o, e.Name));
                        if (e.Name != o.Name) e.Name = o.Name;
                    }
                    return null;
                }
                case StandardKind.DraftingPatternKey:
                case StandardKind.ModelPatternKey:
                {
                    bool model = change.Kind.Key == StandardKind.ModelPatternKey;
                    if (change.Project == null) FillPatternElement.Create(_doc, ToFillPattern(o, model, o.Name));
                    else
                    {
                        // Set under its own name: Revit refuses a pattern named as one it has.
                        var e = (FillPatternElement)_doc.GetElement(id);
                        e.SetFillPattern(ToFillPattern(o, model, e.Name));
                        if (e.Name != o.Name) e.Name = o.Name;
                    }
                    return null;
                }
                case StandardKind.LineStyleKey:
                {
                    // Revit cannot rename a line style, so a renamed office style keeps the project's name.
                    var c = change.Project == null
                        ? _doc.Settings.Categories.NewSubcategory(_lines, o.Name)
                        : _lines.SubCategories.Cast<Category>().First(x => x.Id.Value == change.Project.Id);
                    c.SetLineWeight(Pen(o.Get("Pen")), GraphicsStyleType.Projection);
                    c.LineColor = ToColor(o.Get("Colour"));
                    c.SetLinePatternId(LinePatternId(o.Get("Pattern"), library), GraphicsStyleType.Projection);
                    return null;
                }
                case StandardKind.FilledRegionKey:
                {
                    FilledRegionType t;
                    if (change.Project == null)
                    {
                        // Revit makes a type only by copying one: any will do, every field is set below.
                        var seed = new FilteredElementCollector(_doc).OfClass(typeof(FilledRegionType)).Cast<FilledRegionType>().FirstOrDefault();
                        if (seed == null) return "the project has no filled region type to copy from.";
                        t = (FilledRegionType)seed.Duplicate(o.Name);
                    }
                    else
                    {
                        t = (FilledRegionType)_doc.GetElement(id);
                        if (t.Name != o.Name) t.Name = o.Name;
                    }
                    t.ForegroundPatternId = FillPatternId(o.Get("Foreground pattern"), library);
                    t.ForegroundPatternColor = ToColor(o.Get("Foreground colour"));
                    t.BackgroundPatternId = FillPatternId(o.Get("Background pattern"), library);
                    t.BackgroundPatternColor = ToColor(o.Get("Background colour"));
                    t.LineWeight = Pen(o.Get("Line weight"));
                    t.IsMasking = o.Get("Masking") == "Yes";
                    return null;
                }
                default:
                    return "this version cannot write a " + change.Kind.Label.ToLowerInvariant() + " type.";
            }
        }

        // ponytail: Revit's cached ownership, as of the last sync. A type somebody borrowed since makes Revit
        // undo the whole OK, which the command reports; WorksharingUtils.CheckoutElements first if that bites.
        private bool OwnedByOther(ElementId id)
        {
            try { return WorksharingUtils.GetCheckoutStatus(_doc, id) == CheckoutStatus.OwnedByOtherUser; }
            catch { return false; } // a subcategory's id is not an element the check knows
        }

        /// <summary>A line pattern by name: the project's own, else made from the office's.</summary>
        private ElementId LinePatternId(string name, StandardsLibrary library)
        {
            if (string.IsNullOrWhiteSpace(name) || string.Equals(name.Trim(), FieldRules.SolidLine, StringComparison.OrdinalIgnoreCase))
                return LinePatternElement.GetSolidPatternId();
            var found = new FilteredElementCollector(_doc).OfClass(typeof(LinePatternElement)).Cast<LinePatternElement>()
                .FirstOrDefault(e => StandardsComparer.Key(e.Name) == StandardsComparer.Key(name));
            if (found != null) return found.Id;
            var office = library.Find(StandardKind.LinePatternKey, name)
                         ?? throw new InvalidOperationException("neither the project nor the office library has line pattern " + name + ".");
            return LinePatternElement.Create(_doc, ToLinePattern(office, office.Name)).Id;
        }

        /// <summary>A fill pattern as a field names it: none, Revit's solid fill, the project's own, else made from the office's.</summary>
        private ElementId FillPatternId(string field, StandardsLibrary library)
        {
            if (string.IsNullOrWhiteSpace(field)) return ElementId.InvalidElementId;
            var all = new FilteredElementCollector(_doc).OfClass(typeof(FillPatternElement)).Cast<FillPatternElement>().ToList();
            if (string.Equals(field.Trim(), FieldRules.SolidFill, StringComparison.OrdinalIgnoreCase))
                return all.First(e => e.GetFillPattern().IsSolidFill).Id;
            var r = FieldRules.Reference(StandardKind.FilledRegions.Fields[0], field)!.Value;
            var target = r.Kind == StandardKind.ModelPatternKey ? FillPatternTarget.Model : FillPatternTarget.Drafting;
            var found = all.FirstOrDefault(e => e.GetFillPattern().Target == target && StandardsComparer.Key(e.Name) == StandardsComparer.Key(r.Name));
            if (found != null) return found.Id;
            var office = library.Find(r.Kind, r.Name)
                         ?? throw new InvalidOperationException("neither the project nor the office library has fill pattern " + r.Name + ".");
            return FillPatternElement.Create(_doc, ToFillPattern(office, target == FillPatternTarget.Model, office.Name)).Id;
        }

        private static LinePattern ToLinePattern(StandardType o, string name)
        {
            if (!PatternText.TryParseSegments(o.Get("Segments"), out var segments, out var error))
                throw new InvalidOperationException("its segments: " + error);
            var pattern = new LinePattern(name);
            pattern.SetSegments(segments.Select(s => new LinePatternSegment(
                s.Mark == SegmentMark.Dash ? LinePatternSegmentType.Dash
                : s.Mark == SegmentMark.Dot ? LinePatternSegmentType.Dot
                : LinePatternSegmentType.Space, s.Feet)).ToList());
            return pattern;
        }

        private static FillPattern ToFillPattern(StandardType o, bool model, string name)
        {
            if (!PatternText.TryParseGrids(o.Get("Grids"), out var grids, out var error))
                throw new InvalidOperationException("its grids: " + error);
            var pattern = new FillPattern(name, model ? FillPatternTarget.Model : FillPatternTarget.Drafting,
                model ? FillPatternHostOrientation.ToHost : Orientation(o.Get("Orientation")));
            pattern.SetFillGrids(grids.Select(g =>
            {
                var grid = new FillGrid { Angle = g.Angle, Origin = new UV(g.OriginU, g.OriginV), Offset = g.Offset, Shift = g.Shift };
                grid.SetSegments(g.Segments);
                return grid;
            }).ToList());
            return pattern;
        }

        // ── Conversions ─────────────────────────────────────────────────────

        private IEnumerable<Category> AllCategories()
        {
            foreach (Category c in _doc.Settings.Categories)
            {
                yield return c;
                foreach (Category s in c.SubCategories) yield return s;
            }
        }

        private string LinePatternName(ElementId id) =>
            id == ElementId.InvalidElementId || id == LinePatternElement.GetSolidPatternId()
                ? FieldRules.SolidLine
                : (_doc.GetElement(id) as LinePatternElement)?.Name ?? FieldRules.SolidLine;

        private string FillPatternField(ElementId id)
        {
            if (!(_doc.GetElement(id) is FillPatternElement e)) return "";
            var p = e.GetFillPattern();
            return p.IsSolidFill ? FieldRules.SolidFill : FieldRules.FillPatternField(e.Name, p.Target == FillPatternTarget.Model);
        }

        private static PatternGrid ToGrid(FillGrid g) => new PatternGrid
        {
            Angle = g.Angle,
            OriginU = g.Origin.U,
            OriginV = g.Origin.V,
            Offset = g.Offset,
            Shift = g.Shift,
            Segments = g.GetSegments().ToArray(),
        };

        private static SegmentMark Mark(LinePatternSegmentType t) =>
            t == LinePatternSegmentType.Dash ? SegmentMark.Dash : t == LinePatternSegmentType.Dot ? SegmentMark.Dot : SegmentMark.Space;

        // Revit's three orientations, by the names its Fill Patterns dialog gives them.
        private static string OrientationName(FillPatternHostOrientation o) =>
            StandardKind.Orientations[o == FillPatternHostOrientation.AsText ? 1 : o == FillPatternHostOrientation.ToHost ? 2 : 0];

        private static FillPatternHostOrientation Orientation(string name)
        {
            int i = Array.IndexOf(StandardKind.Orientations, name);
            return i == 1 ? FillPatternHostOrientation.AsText : i == 2 ? FillPatternHostOrientation.ToHost : FillPatternHostOrientation.ToView;
        }

        private static string ColourText(Color c) => c.IsValid ? FieldRules.FormatColour(c.Red, c.Green, c.Blue) : "#000000";

        private static Color ToColor(string text)
        {
            var c = FieldRules.ParseColour(text) ?? throw new InvalidOperationException("\"" + text + "\" is not a colour.");
            return new Color(c.R, c.G, c.B);
        }

        private static int Pen(string text) => int.Parse(text.Trim(), Inv);

        private static StandardType Make(string kind, string name, params (string Field, string Value)[] fields)
        {
            var t = new StandardType { Kind = kind, Name = name };
            foreach (var (f, v) in fields) t.Set(f, v);
            return t;
        }

        private static void Count(Dictionary<long, int> counts, long id) => counts[id] = Uses(counts, id) + 1;

        private static int Uses(Dictionary<long, int> counts, long id) => counts.TryGetValue(id, out var n) ? n : 0;
    }
}
