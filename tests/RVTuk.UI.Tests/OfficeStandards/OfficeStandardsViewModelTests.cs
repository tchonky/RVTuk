using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RVTuk.Core.OfficeStandards;
using RVTuk.UI.OfficeStandards.ViewModels;
using Xunit;

namespace RVTuk.UI.Tests.OfficeStandards
{
    public class OfficeStandardsViewModelTests : IDisposable
    {
        // The library folder; its standards file goes to .DB beside its families, inside the temp folder.
        private readonly string _root = Path.Combine(Path.GetTempPath(), "rvtuk_osvm_" + Guid.NewGuid().ToString("N"), "Families");
        private string Db => Path.Combine(_root, ".DB", "RVTukStandards.db");

        public void Dispose()
        {
            try { Directory.Delete(Path.GetDirectoryName(_root)!, true); } catch { }
        }

        private static StandardType Dashes(string name, string segments = "Dash 3, Space 1.5") =>
            Make(StandardKind.LinePatternKey, name, ("Segments", segments));

        private static StandardType Drafting(string name) =>
            Make(StandardKind.DraftingPatternKey, name, ("Grids", "45, 0, 0, 0, 1.5"), ("Orientation", "Orient to view"));

        private static StandardType Region(string name, string foreground) =>
            Make(StandardKind.FilledRegionKey, name, ("Foreground pattern", foreground), ("Foreground colour", "#808080"),
                ("Background pattern", ""), ("Background colour", "#FFFFFF"), ("Line weight", "1"), ("Masking", "Yes"));

        private static StandardType Make(string kind, string name, params (string Field, string Value)[] fields)
        {
            var t = new StandardType { Kind = kind, Name = name };
            foreach (var (f, v) in fields) t.Set(f, v);
            return t;
        }

        private static Dictionary<string, List<ProjectType>> Project(params (StandardType Type, int Uses)[] types) =>
            types.GroupBy(t => t.Type.Kind).ToDictionary(g => g.Key,
                g => g.Select((t, i) => new ProjectType { Id = i + 1, Uses = t.Uses, Type = t.Type }).ToList());

        private StandardsLibrary Library(bool admin, params StandardType[] office)
        {
            if (office.Length > 0)
                Assert.Null(new StandardsLibrary(Db, _root, true, "daniel").Save(office.Select(t => (t, (string?)null)).ToList()));
            return new StandardsLibrary(Db, _root, admin, admin ? "daniel" : "dana");
        }

        private static OfficeStandardsViewModel Vm(Dictionary<string, List<ProjectType>> project, StandardsLibrary library) =>
            new OfficeStandardsViewModel("Haifa Campus", project, library, null);

        private static void Show(OfficeStandardsViewModel vm, StandardKind kind) => vm.SelectedNav = vm.Nav.Single(n => n.Kind == kind);

        [Fact]
        public void Unused_and_imported_project_types_are_hidden_and_uncounted_until_asked_for()
        {
            var vm = Vm(Project((Dashes("A", "Dash 1, Space 1"), 3), (Dashes("B"), 2), (Dashes("C"), 0), (Dashes("IMPORT-HIDDEN"), 5)),
                Library(false, Dashes("A"), Dashes("D")));

            // Differs or missing: A differs, B is only here; C is unused and IMPORT-HIDDEN imported.
            Assert.Equal(new[] { "A", "B" }, vm.Rows.Select(r => r.Name));
            Assert.Equal("2", vm.Nav[0].Attention);
            Assert.StartsWith("2 types", vm.HiddenText);

            vm.ShowUnused = true;
            Assert.Equal(new[] { "A", "B", "C", "IMPORT-HIDDEN" }, vm.Rows.Select(r => r.Name));
            Assert.Equal("4", vm.Nav[0].Attention);
            Assert.False(vm.HasHidden);
        }

        [Fact]
        public void Sync_and_Get_wait_for_OK()
        {
            var vm = Vm(Project((Dashes("A", "Dash 1, Space 1"), 3)), Library(false, Dashes("A"), Dashes("D")));
            Show(vm, StandardKind.LinePatterns);

            foreach (var r in vm.Rows) r.Act.Execute(null);

            var pending = vm.Pending;
            Assert.Equal(2, pending.Count);
            Assert.NotNull(pending.Single(p => p.Office.Name == "A").Project);
            Assert.Null(pending.Single(p => p.Office.Name == "D").Project);
            Assert.Contains("sync 1 and get 1", vm.PlanText);

            // A second press takes it back.
            vm.Rows.Single(r => r.Name == "D").Act.Execute(null);
            Assert.Single(vm.Pending);
        }

        [Fact]
        public void Sync_all_toggles_every_differing_type_listed()
        {
            var vm = Vm(Project((Dashes("A", "Dash 1, Space 1"), 1), (Dashes("B", "Dash 2, Space 1"), 1)),
                Library(false, Dashes("A"), Dashes("B")));
            Assert.True(vm.ShowsSyncAll);

            vm.SyncAll.Execute(null);
            Assert.Equal(2, vm.Pending.Count);
            Assert.StartsWith("✓", vm.SyncAllText);

            vm.SyncAll.Execute(null);
            Assert.Empty(vm.Pending);
        }

        [Fact]
        public void Sync_all_leaves_a_parameter_that_is_another_one_of_the_same_name()
        {
            StandardType Param(string name, string guid, string group) => Make(StandardKind.ProjectParameterKey, name, ("GUID", guid),
                ("Data type", "Text"), ("Group", group), ("Binding", "Instance"), ("Categories", "Walls"));
            var vm = Vm(Project((Param("A", "6f1c2a3b-0000-4000-8000-0000000000ff", "Other"), 1),
                    (Param("B", "6f1c2a3b-0000-4000-8000-000000000002", "Other"), 1),
                    (Param("C", "6f1c2a3b-0000-4000-8000-000000000003", "Other"), 1)),
                Library(false, Param("A", "6f1c2a3b-0000-4000-8000-000000000001", "Identity Data"),
                    Param("B", "6f1c2a3b-0000-4000-8000-000000000002", "Identity Data"),
                    Param("C", "6f1c2a3b-0000-4000-8000-000000000003", "Identity Data")));
            Assert.False(vm.Rows.Single(r => r.Name == "A").HasButton);

            vm.SyncAll.Execute(null);

            Assert.Equal(new[] { "B", "C" }, vm.Pending.Select(p => p.Office.Name).OrderBy(n => n));
        }

        [Fact]
        public void A_type_the_office_renamed_syncs_under_its_new_name()
        {
            var vm = Vm(Project((Dashes("KK_Dash"), 1)), Library(false));
            Assert.Equal(RowState.OnlyInProject, Assert.Single(vm.Rows).State);

            var admin = Library(true, Dashes("KK_Dash"));
            var renamed = admin.Find(StandardKind.LinePatternKey, "KK_Dash")!.Copy();
            renamed.Name = "KK_Dash 3-1.5";
            Assert.Null(admin.Save(new[] { (renamed, (string?)"KK_Dash") }));

            vm = Vm(Project((Dashes("KK_Dash"), 1)), Library(false));
            var row = Assert.Single(vm.Rows);
            Assert.Equal(RowState.Differs, row.State);
            row.Act.Execute(null);
            Assert.Equal("KK_Dash 3-1.5", Assert.Single(vm.Pending).Office.Name);
        }

        [Fact]
        public void Add_all_takes_the_ticked_types_and_what_they_draw_with()
        {
            var vm = Vm(Project((Region("KK_Hatch", "Diagonal"), 4), (Drafting("Diagonal"), 1), (Dashes("KK_Dash"), 2)), Library(true));
            Assert.True(vm.ShowsAddAll);

            vm.AddAll.Execute(null);
            Assert.True(vm.IsPicking);
            // Leave the pattern unticked: it goes with the filled region all the same.
            vm.Rows.Single(r => r.Name == "Diagonal").IsTicked = false;
            vm.Rows.Single(r => r.Name == "KK_Dash").IsTicked = false;
            vm.AddTicked.Execute(null);

            var staff = new StandardsLibrary(Db, _root, false, "dana");
            Assert.NotNull(staff.Find(StandardKind.FilledRegionKey, "KK_Hatch"));
            Assert.NotNull(staff.Find(StandardKind.DraftingPatternKey, "Diagonal"));
            Assert.Null(staff.Find(StandardKind.LinePatternKey, "KK_Dash"));
            Assert.False(vm.IsPicking);
            Assert.Equal("KK_Dash", Assert.Single(vm.Rows).Name);
        }

        [Fact]
        public void A_type_added_on_its_own_leaves_the_others_ticked()
        {
            var vm = Vm(Project((Dashes("A"), 2), (Dashes("B"), 2)), Library(true));
            vm.AddAll.Execute(null);

            vm.Rows.Single(r => r.Name == "A").Act.Execute(null);

            Assert.True(vm.IsPicking);
            Assert.True(Assert.Single(vm.Rows).IsTicked);
        }

        [Fact]
        public void A_suggestion_shows_on_its_row_until_answered()
        {
            Library(true); // the maintainer's first opening makes the requests folder
            var vm = Vm(Project((Dashes("KK_Dash"), 2)), Library(false));
            var row = Assert.Single(vm.Rows);
            Assert.Equal("⇪ Suggest", row.ButtonText);

            row.Act.Execute(null);

            row = Assert.Single(vm.Rows);
            Assert.True(row.HasChip);
            Assert.False(row.HasButton);
            var admin = Vm(Project(), Library(true));
            Assert.Equal("KK_Dash", Assert.Single(admin.Requests).Name);
        }

        [Fact]
        public void The_maintainer_edits_the_office_type_with_a_note()
        {
            var vm = Vm(Project((Dashes("KK_Dash"), 1)), Library(true, Dashes("KK_Dash")));
            var messages = new List<string>();
            vm.ShowMessage = messages.Add;
            Show(vm, StandardKind.LinePatterns);
            var detail = vm.Detail!;

            detail.Edit.Execute(null);
            detail.Fields.Single(f => f.Name == "Segments").Office = "Dash 6, Space 3";
            detail.Save.Execute(null);
            Assert.Single(messages); // no note yet

            detail.EditNote = "Longer dashes for 1:100";
            detail.Save.Execute(null);
            Assert.Single(messages);
            Assert.Equal("Dash 6, Space 3", new StandardsLibrary(Db, _root, false, "dana")
                .Find(StandardKind.LinePatternKey, "KK_Dash")!.Get("Segments"));
            Assert.Equal(RowState.Differs, Assert.Single(vm.Rows).State);
        }
    }
}
