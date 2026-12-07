using System;

namespace RVTuk.Core.AutoDimensions
{
    /// <summary>Which Revit categories participate as dimension references in a run.</summary>
    [Flags]
    public enum DimensionCategories
    {
        None = 0,
        Walls = 1,
        Doors = 2,
        Windows = 4,
        Ceilings = 8,
    }

    /// <summary>Round-trips the category set through the single int persisted per tab.</summary>
    public static class CategoryMask
    {
        /// <summary>The categories a tab offers, which are also the ones it starts with.</summary>
        public static DimensionCategories Supported(PlanKind kind) => kind == PlanKind.Ceiling
            ? DimensionCategories.Walls | DimensionCategories.Ceilings
            : DimensionCategories.Walls | DimensionCategories.Doors | DimensionCategories.Windows;

        public static int ToMask(DimensionCategories categories) => (int)categories;

        /// <summary>
        /// Clamped to what the tab supports: a mask carrying other bits (a newer build, a
        /// hand-edited model) must never switch on a category the tab does not show.
        /// </summary>
        public static DimensionCategories FromMask(int mask, PlanKind kind) =>
            (DimensionCategories)mask & Supported(kind);
    }
}
