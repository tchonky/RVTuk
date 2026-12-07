using System.Collections.Generic;
using System.Linq;

namespace RVTuk.Core.AutoDimensions
{
    /// <summary>One plan view of a level, before the tabs are told apart.</summary>
    public record PlanViewInfo(long ViewId, string ViewName, PlanKind Kind, bool OwnsStrings);

    /// <summary>
    /// What one tab shows for one level, and whose lines it runs. The pane and the run both go
    /// through here, because the run reads the project again rather than trusting the pane.
    /// </summary>
    public static class LevelScopeBuilder
    {
        /// <summary>
        /// Null when the level has no views of this kind. The reference view is the lowest view id
        /// that owns strings: arbitrary but stable, so renaming a view never changes it. A ceiling
        /// plan without lines of its own borrows the floor plan's; floor plans never borrow.
        /// </summary>
        public static LevelScope? Build(
            long levelId, string levelName, IReadOnlyList<PlanViewInfo> views, PlanKind kind)
        {
            var own = views.Where(v => v.Kind == kind).ToList();
            if (own.Count == 0) return null;

            var reference = FirstWithStrings(views, kind);
            string? borrowedFrom = null;
            if (reference == null && kind == PlanKind.Ceiling)
            {
                reference = FirstWithStrings(views, PlanKind.Floor);
                borrowedFrom = reference?.ViewName;
            }

            return new LevelScope(
                levelId,
                levelName,
                reference?.ViewId,
                borrowedFrom,
                ScopeViewOrder.Sort(own.Select(v => new ScopeViewInfo(v.ViewId, v.ViewName))));
        }

        private static PlanViewInfo? FirstWithStrings(IEnumerable<PlanViewInfo> views, PlanKind kind) =>
            views.Where(v => v.Kind == kind && v.OwnsStrings).OrderBy(v => v.ViewId).FirstOrDefault();
    }
}
