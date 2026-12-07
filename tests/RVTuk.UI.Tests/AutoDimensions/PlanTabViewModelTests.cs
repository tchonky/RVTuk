using System;
using System.Windows;
using RVTuk.Core.AutoDimensions;
using RVTuk.UI.AutoDimensions.ViewModels;
using RVTuk.UI.AutoDimensions.Views;
using Xunit;

namespace RVTuk.UI.Tests.AutoDimensions;

public class PlanTabViewModelTests
{
    private static readonly DimensionTypeInfo[] Types = { new(1, "A"), new(2, "B") };
    private static readonly PlanTabScope Empty = new(Array.Empty<LevelScope>(), null);

    private static LevelScope Level(long id, long? reference, string? borrowed = null) =>
        new(id, "L" + id, reference, borrowed,
            new[] { new ScopeViewInfo(id * 10, "a"), new ScopeViewInfo(id * 10 + 1, "b") });

    private static PlanTabScope Scope(ScopeSelection? saved, params LevelScope[] levels) => new(levels, saved);

    private static AutoDimensionsPaneViewModel Pane() =>
        new(() => new AutoDimensionsScope("p", Empty, Empty, Types), (_, _, _, _) => "");

    [Fact]
    public void FirstUseTicksOwnReferenceViewsButNotBorrowingOnes()
    {
        var tab = new PlanTabViewModel(PlanKind.Ceiling, "Ceiling plans");
        tab.Populate(Scope(null, Level(1, 10), Level(2, 99, "floor")), Types, false);

        Assert.Equal(new long[] { 10 }, tab.CheckedViewIds);
        Assert.Equal(
            CategoryMask.ToMask(DimensionCategories.Walls | DimensionCategories.Ceilings),
            tab.SelectedCategoryMask);
        Assert.False(tab.NeedsLines);
    }

    [Fact]
    public void RefreshKeepsUnsavedChoicesAndTicksALevelThatJustGotLines()
    {
        var saved = new ScopeSelection(1, new long[] { 10 }, 1);
        var tab = new PlanTabViewModel(PlanKind.Floor, "Floor plans");
        tab.Populate(Scope(saved, Level(1, 10), Level(2, null)), Types, false);
        tab.Levels[0].Views[0].IsChecked = false;
        tab.Levels[0].Views[1].IsChecked = true;
        tab.SelectedDimensionType = Types[1];

        tab.Populate(Scope(saved, Level(1, 10), Level(2, 20)), Types, true);

        Assert.Equal(new long[] { 11, 20 }, tab.CheckedViewIds);
        Assert.Equal(2, tab.SelectedDimensionType!.Id);

        // Another project: back to what was saved there.
        tab.Populate(Scope(saved, Level(1, 10), Level(2, 20)), Types, false);

        Assert.Equal(new long[] { 10 }, tab.CheckedViewIds);
        Assert.Equal(1, tab.SelectedDimensionType!.Id);
    }

    [Fact]
    public void TheButtonIsUpdateUntilTheOpenTabHasLines()
    {
        var pane = Pane();

        Assert.Equal("Update", pane.RunLabel);
        Assert.True(pane.RunCommand.CanExecute(null)); // with nothing ticked

        pane.Tabs[1].Populate(Scope(null, Level(1, 99, "floor")), Types, false);
        pane.SelectedTab = pane.Tabs[1];

        Assert.Equal("Create Dimensions", pane.RunLabel);
        Assert.False(pane.RunCommand.CanExecute(null)); // lines, but no view ticked
    }

    [Fact]
    public void ThePaneLoadsAndSwitchingTabsKeepsEachTabsType() => Sta.Run(() =>
    {
        var pane = Pane();
        pane.Tabs[0].Populate(Scope(null, Level(1, 10)), Types, false);
        pane.Tabs[1].Populate(Scope(null, Level(1, 99, "קומה 01 - Plan")), Types, false);
        pane.Tabs[1].SelectedDimensionType = Types[1];

        var view = new AutoDimensionsPaneView { DataContext = pane };
        foreach (var tab in new[] { pane.Tabs[0], pane.Tabs[1], pane.Tabs[0] })
        {
            pane.SelectedTab = tab;
            view.Measure(new Size(320, 640));
            view.Arrange(new Rect(0, 0, 320, 640));
            view.UpdateLayout();
        }

        Assert.Equal(1, pane.Tabs[0].SelectedDimensionType?.Id);
        Assert.Equal(2, pane.Tabs[1].SelectedDimensionType?.Id);
    });
}
