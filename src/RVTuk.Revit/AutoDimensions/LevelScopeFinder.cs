using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using RVTuk.Core.AutoDimensions;

namespace RVTuk.Revit.AutoDimensions
{
    /// <summary>
    /// Discovers, per level, which of its plan views can act as the reference view (owns at least
    /// one _DP-Dim Outer or _DP-Dim Inner detail line) and which views can receive the fanned-out
    /// dimensions. A view holding only ref lines is not a reference view: ref lines with no
    /// string to join produce nothing. Views with no level — 3D, sections, drafting views,
    /// schedules, sheets — are never candidates for either role.
    /// </summary>
    public static class LevelScopeFinder
    {
        public static IReadOnlyList<LevelScope> Find(Document doc, PlanKind kind)
        {
            var planViews = new FilteredElementCollector(doc)
                .OfClass(typeof(ViewPlan))
                .Cast<ViewPlan>()
                .Where(v => !v.IsTemplate && v.GenLevel != null)
                .ToList();

            // Document-wide, filtered by OwnerViewId — see DimensionRunner.CollectReferenceLines
            // for why a view-scoped collector would miss template-hidden lines.
            var viewsOwningReferenceLines = new HashSet<ElementId>(
                new FilteredElementCollector(doc)
                    .OfClass(typeof(CurveElement))
                    .Cast<CurveElement>()
                    .OfType<DetailLine>()
                    .Where(l => DimensionLineStyle.TryGetRing(l, out _))
                    .Select(l => l.OwnerViewId));

            var scopes = new List<(double Elevation, LevelScope Scope)>();
            foreach (var group in planViews.GroupBy(v => v.GenLevel.Id))
            {
                if (doc.GetElement(group.Key) is not Level level) continue;

                var views = group.Select(v => new PlanViewInfo(
                    v.Id.Value,
                    v.Name,
                    v.ViewType == ViewType.CeilingPlan ? PlanKind.Ceiling : PlanKind.Floor,
                    viewsOwningReferenceLines.Contains(v.Id))).ToList();

                var scope = LevelScopeBuilder.Build(level.Id.Value, level.Name, views, kind);
                if (scope != null) scopes.Add((level.Elevation, scope));
            }

            return scopes
                .OrderBy(s => s.Elevation)
                .Select(s => s.Scope)
                .ToList();
        }
    }
}
