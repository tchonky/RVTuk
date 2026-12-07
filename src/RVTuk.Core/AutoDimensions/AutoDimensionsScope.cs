using System.Collections.Generic;

namespace RVTuk.Core.AutoDimensions
{
    /// <summary>What one tab persisted on its last successful run; null when it never ran.</summary>
    public record ScopeSelection(
        int CategoryMask,
        IReadOnlyList<long> CheckedViewIds,
        long DimensionTypeId);

    /// <summary>
    /// One of the project's dimension types, as the pane's dropdown sees it. Which type a run
    /// uses is the user's choice because it carries their office's appearance — and because
    /// Revit's "Show Opening Height", which prints a door's height under its width, lives on the
    /// type rather than on the dimension.
    /// </summary>
    public record DimensionTypeInfo(long Id, string Name);

    /// <summary>One tab's levels and what it last ran.</summary>
    public record PlanTabScope(IReadOnlyList<LevelScope> Levels, ScopeSelection? Selection);

    /// <summary>
    /// Everything one discovery pass tells the pane about the open project.
    /// <see cref="ProjectKey"/> tells a refresh of the same project (keep the unsaved ticks) from
    /// a switch to another one (view ids mean nothing there).
    /// </summary>
    public record AutoDimensionsScope(
        string ProjectKey,
        PlanTabScope Floor,
        PlanTabScope Ceiling,
        IReadOnlyList<DimensionTypeInfo> DimensionTypes);
}
