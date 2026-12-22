using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RVTuk.Core.DetailSheets;
using RVTuk.Core.Shared.Config;
using RVTuk.UI.DetailSheets.ViewModels;
using Xunit;

namespace RVTuk.UI.Tests.DetailSheets
{
    /// <summary>The window's Compare and Library tabs, without the window: a real library file in a temp folder.</summary>
    public class DetailSheetsViewModelTests : IDisposable
    {
        // The library folder; its standards file and requests go to DB beside it, inside the temp folder.
        private readonly string _root = Path.Combine(Path.GetTempPath(), "rvtuk_dsvm_" + Guid.NewGuid().ToString("N"), "Families");
        private string Db => Path.Combine(AppConfig.DbFolderFor(_root), "RVTukStandards.db");

        public void Dispose()
        {
            try { Directory.Delete(Path.GetDirectoryName(_root)!, true); } catch { }
        }

        private static DetailProject Project() => new DetailProject
        {
            Types =
            {
                new DetailType { Id = 1, Category = "OST_Windows", Name = "Window : 120", AssemblyCode = "A-WN", Model = "205", Placed = 2, Description = "Old" },
                new DetailType { Id = 2, Category = "OST_Windows", Name = "Window : 90", AssemblyCode = "A-WN", Placed = 1 },
            },
            Keys =
            {
                new DetailKey { Id = 10, Category = "OST_Windows", AssemblyCode = "A-WN", Code = "205", Values = { ["desc"] = "Old", ["glazing"] = "4+4" } },
            },
        };

        private static DetailText Sliding() => new DetailText
        {
            AssemblyCode = "A-WN", Name = "Sliding",
            Values = { new DetailTextValue { Field = "desc", Value = "Sliding window" }, new DetailTextValue { Field = "hardware", Value = "Handle" } },
        };

        private DetailSheetsViewModel Vm(bool maintainer) => new DetailSheetsViewModel(Project(), new Dictionary<string, (string, string)>(), null,
            new DetailLibrary(Db, _root, maintainer, maintainer ? "daniel" : "dana"));

        [Fact]
        public void Compare_copies_a_field_or_all_of_them_and_counts_what_still_differs() => Sta.Run(() =>
        {
            Assert.Null(new DetailLibrary(Db, _root, true, "daniel").Save(Sliding()));
            var vm = Vm(false);
            vm.RefreshCompare();
            vm.CompareOn(vm.CompareRows.Single(r => r.Key != null));
            Assert.Equal("Sliding", vm.CompareText!.Name);
            Assert.Equal("3 fields differ", vm.CompareTexts.Single().Sub);

            vm.CopyField(DetailField.All.Single(f => f.Id == "hardware"));
            Assert.Equal("Handle", vm.CompareKey!.Value("hardware"));
            Assert.Equal("2 fields differ", vm.CompareTexts.Single().Sub);

            vm.CopyField(null);
            Assert.Equal("same text", vm.CompareTexts.Single().Sub);
            Assert.Equal("", vm.CompareKey.Value("glazing"));
            // Waits for OK like every other edit. The row's Description is planned too; OK writes it on the types.
            Assert.Equal(new[] { "desc", "glazing", "hardware" }, vm.Plan.Write.Where(w => w.Id == 10).Select(w => w.Field).OrderBy(f => f));
            Assert.Contains((1L, "Sliding window"), vm.Plan.Descriptions);
        });

        [Fact]
        public void The_chosen_item_stays_through_a_search_and_a_type_given_a_Model_becomes_its_item() => Sta.Run(() =>
        {
            var vm = Vm(false);
            vm.RefreshCompare();
            vm.CompareOn(vm.CompareRows.Single(r => r.Type != null));
            vm.CompareSearch = "nothing matches this";
            Assert.Contains(vm.CompareRows, r => r.Type?.Id == 2);
            Assert.DoesNotContain(vm.CompareRows, r => r.Key?.Id == 10);

            vm.SetModel(vm.CompareType!, "206");
            vm.RefreshCompare();
            Assert.Null(vm.CompareType);
            Assert.Equal("A-WN 206", vm.CompareKey!.Name);
        });

        [Fact]
        public void A_suggestion_reaches_the_maintainer_who_adds_it_and_applies_it_to_an_item() => Sta.Run(() =>
        {
            new DetailLibrary(Db, _root, true, "daniel"); // the maintainer's first open makes the requests folder
            var dana = Vm(false);
            dana.Project.Keys[0].Values["remarks"] = "Fire rated";
            Assert.Null(dana.SendText(dana.Project.Keys[0], "Fire window"));

            var daniel = Vm(true);
            daniel.RefreshLibrary();
            Assert.Equal(new[] { LibraryRowKind.Requests, LibraryRowKind.Request }, daniel.LibraryRows.Select(r => r.Kind));
            var request = daniel.LibraryRows[1].Suggestion!;
            Assert.Equal("A-WN 205", request.From);

            var text = request.Text.Copy();
            text.Name = "Fire-rated window";
            Assert.Null(daniel.Accept(request, text));
            Assert.Equal(new[] { LibraryRowKind.Code, LibraryRowKind.Text }, daniel.LibraryRows.Select(r => r.Kind));
            Assert.Equal("Fire rated", daniel.LibraryRows[1]["remarks"]);

            var key = daniel.KeysOf("a-wn").Single();
            key.Values["remarks"] = "";
            daniel.ApplyText(daniel.LibraryRows[1].Text!, key);
            Assert.Equal("Fire rated", key.Value("remarks"));
            Assert.Empty(DetailRules.Differences(key, daniel.LibraryRows[1].Text!));
        });

        private static DetailSheetsViewModel NoLibrary(DetailProject p) => new DetailSheetsViewModel(p, new Dictionary<string, (string, string)>(), null);

        [Fact]
        public void A_sheet_linked_here_takes_its_items_number_on_OK_unless_another_sheet_holds_it() => Sta.Run(() =>
        {
            var p = Project();
            p.Sheets.Add(new DetailSheet { Id = 300, Number = "DT-12", Name = "Old details" });
            p.Sheets.Add(new DetailSheet { Id = 301, Number = "A-WN 205", Name = "Hand made" });
            var vm = NoLibrary(p);
            var key = vm.Project.Keys[0];
            vm.Filter = "No sheet";
            Assert.Equal(1, vm.NoSheetCount);
            Assert.Contains(vm.Rows, r => r.Key == key);
            Assert.Contains("Hand made", vm.NumberProblem(key.Name, p.Sheets[0]));
            Assert.Null(vm.NumberProblem(key.Name, p.Sheets[1]));

            vm.LinkSheet(key, p.Sheets[1]);
            Assert.Equal(0, vm.NoSheetCount);
            Assert.Empty(vm.Rows);
            vm.Filter = "All";
            Assert.Equal("A-WN 205", vm.Reveal(new long[] { 1 }).Single().Sheet);
            vm.RefreshSheets();
            Assert.Equal("linked on OK", vm.SheetRows.Single().Status);
            Assert.Equal("1 change to apply", vm.ChangesLabel);
            Assert.Equal(new[] { "DT-12" }, vm.FreeSheets().Select(s => s.Number));
        });

        [Fact]
        public void Create_sheet_starts_on_the_newest_detail_sheets_title_block_then_on_the_last_chosen() => Sta.Run(() =>
        {
            var p = Project();
            p.DefaultTitleBlock = 5;
            var vm = NoLibrary(p);
            Assert.Equal(5, vm.TitleBlockToStart);
            Assert.Equal("Old", DetailSheetsViewModel.NameFor(vm.Project.Keys[0]));

            vm.CreateSheet(vm.Project.Keys[0], "Old", 7);
            Assert.Equal(7, vm.TitleBlockToStart);
            var x = vm.Plan.Sheets.Single();
            Assert.Equal((0L, "A-WN 205", 7L), (x.Sheet.Id, x.Key, x.Sheet.TitleBlock));
            Assert.Equal("A-WN 205 (new)", vm.Reveal(new long[] { 1 }).Single().Sheet);
            vm.RefreshSheets();
            Assert.Equal(("A-WN 205", "made on OK"), (vm.SheetRows.Single().Number, vm.SheetRows.Single().Status));
        });

        [Fact]
        public void A_series_keeps_one_sheet_names_the_other_and_holds_one_category() => Sta.Run(() =>
        {
            var p = Project();
            p.Types.Add(new DetailType { Id = 3, Category = "OST_Windows", Name = "Window : 60", AssemblyCode = "A-WN", Model = "206", Placed = 1 });
            p.Keys.Add(new DetailKey { Id = 11, Category = "OST_Windows", AssemblyCode = "A-WN", Code = "206" });
            p.Sheets.Add(new DetailSheet { Id = 300, Number = "A-WN 205", Name = "a", Tagged = true, Row = 10 });
            p.Sheets.Add(new DetailSheet { Id = 301, Number = "A-WN 206", Name = "b", Tagged = true, Row = 11 });
            DetailRules.LinkSheets(p);
            var vm = NoLibrary(p);
            var (all, problem) = vm.SeriesOf(vm.Project.Keys);
            Assert.Null(problem);
            Assert.Equal("Sheet A-WN 206 is no item's now: delete it in Revit, or link it to another item. The Sheets tab lists it.",
                vm.SheetsLost(() => vm.MakeSeries(all[0], all)));
            vm.RefreshSheets();
            Assert.Equal(new[] { "A-WN 206", "A-WN 2XX" }, vm.SheetRows.Select(r => r.Number));
            Assert.Equal("not linked: its item is gone", vm.SheetRows[0].Status);
            Assert.Equal("renumbered on OK, was A-WN 205", vm.SheetRows[1].Status);

            // Another category's item in the hundred: no series of one category could hold it.
            var q = Project();
            q.Types.Add(new DetailType { Id = 4, Category = "OST_Doors", Name = "Door : 90", AssemblyCode = "A-WN", Model = "250", Placed = 1 });
            DetailRules.AddMissingKeys(q);
            var other = NoLibrary(q);
            Assert.Contains("another category", other.SeriesOf(new[] { other.Project.Keys[0] }).Problem);

            // One code in two categories is one item too many.
            q.Types.Add(new DetailType { Id = 5, Category = "OST_Doors", Name = "Door : 80", AssemblyCode = "A-WN", Model = "205", Placed = 1 });
            DetailRules.AddMissingKeys(q);
            var both = NoLibrary(q);
            Assert.Equal("code in another category too", both.Problems(both.Project.Keys[0]));
        });
    }
}
