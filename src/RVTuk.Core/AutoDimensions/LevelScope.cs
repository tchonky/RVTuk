using System.Collections.Generic;

namespace RVTuk.Core.AutoDimensions
{
    /// <summary>
    /// One level on one tab: its views of that kind, plus the view that owns the _DP-Dim lines
    /// they are dimensioned from. <see cref="BorrowedFrom"/> is that view's name when it is a
    /// floor plan lending its lines to ceiling plans, and is then not among <see cref="Views"/>.
    /// A level with no reference view has nothing to fan out and is shown inert in the pane.
    /// </summary>
    public record LevelScope(
        long LevelId,
        string LevelName,
        long? ReferenceViewId,
        string? BorrowedFrom,
        IReadOnlyList<ScopeViewInfo> Views)
    {
        public bool HasReferenceView => ReferenceViewId.HasValue;
    }
}
