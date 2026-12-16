using System.Collections.Generic;
using System.Linq;
using RVTuk.Core.AssemblyCodeEditor;
using RVTuk.UI.AssemblyCodeEditor.ViewModels;
using Xunit;

namespace RVTuk.UI.Tests.AssemblyCodeEditor
{
    public class AssemblyCodeEditorViewModelTests
    {
        // One code "A" in the file; two types carry "X", which the file lacks, chosen to become "A".
        private static AssemblyCodeEditorViewModel WithFix()
        {
            var vm = new AssemblyCodeEditorViewModel(new[] { new AssemblyCode { Key = "A", Text = "a" } },
                new Dictionary<string, int> { ["X"] = 2 }, true, null);
            vm.SetFix(vm.Missing.Single(), "A");
            return vm;
        }

        [Fact]
        public void AFixSurvivesASearchThatHidesIt()
        {
            var vm = WithFix();
            vm.Search = "zzz";
            Assert.Equal("A", vm.Repoint["X"]);
            Assert.Single(vm.Changes);
        }

        [Fact]
        public void AFixFollowsItsTargetsNewKey()
        {
            var vm = WithFix();
            vm.Roots.Single().Key = "B";
            Assert.Equal("B", vm.Repoint["X"]);
        }

        [Fact]
        public void AFixToADeletedCodeIsDropped()
        {
            var vm = WithFix();
            vm.Selected = vm.Roots.Single();
            vm.DeleteCommand.Execute(null);
            Assert.Empty(vm.Repoint);
        }
    }
}
