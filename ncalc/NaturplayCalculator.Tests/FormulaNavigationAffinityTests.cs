using System.Collections.Generic;
using System.Linq;
using Naturplay.Tex;
using NaturplayCalculator.Expressions;
using NaturplayCalculator.Input;
using Xunit;

namespace NaturplayCalculator.Tests
{
    public class FormulaNavigationAffinityTests
    {
        private static FormulaCaretMap Map(string source)
        {
            var formula = ExpressionPreview.Create(source, true, true).Formula;
            return new FormulaCaretMap(source, formula, new TexLayoutEngine().Render(formula.Latex));
        }

        [Fact]
        public void LeftAtNumeratorStartSkipsTheInvisibleGroupAndKeepsTheOuterScopeSelected()
        {
            const string source = "8+6÷(6/(3))";
            var map = Map(source);
            var numerator = map.Slots.First(slot => slot.TextIndex == 5
                && new FormulaEditSession(source, slot.Region, slot.TextIndex).Buffer == "6");
            var parent = map.Move(numerator, -1);
            var edit = new FormulaEditSession(source, parent.Region, parent.TextIndex);

            Assert.False(edit.IsScoped);
            Assert.Equal(source, edit.Buffer);
            Assert.Equal(4, edit.Caret);
            var refreshed = map.FromSession(edit, parent);
            Assert.Same(parent, refreshed);
            Assert.NotSame(numerator, refreshed);
            Assert.Same(parent, map.FromSession(edit, numerator));
            Assert.True(map.Move(refreshed, -1).TextIndex < edit.Caret);
            Assert.Equal(source, edit.Source);
        }

        public static IEnumerable<object[]> NavigationCases()
        {
            foreach (string source in new[] { "8+6÷(6/(3))", "1/2", "12/(3/4+5)", "(1/2)/(3/4)",
                "2^(3+4)", "2^((3)^(sqrt(9)))", "sqrt(12)", "sqrt(1/2)", "sin(2^3)",
                "8yroot3", "(1,2,,3,4)", "()/()", "7+()/()", "(,,,)",
                "2+(3+4)+5", "(1/2)(3/4)", "2+(sqrt(9))+5", "2+((3/4))^(5/(6+7))", "8+6÷((6)/(3))" })
                foreach (int direction in new[] { -1, 1 })
                    foreach (bool rerender in new[] { false, true })
                        yield return new object[] { source, direction, rerender };
        }

        [Theory]
        [MemberData(nameof(NavigationCases))]
        public void NavigationAndBufferRefreshReachBothEndsWithoutRepeatingStops(string source, int direction, bool rerender)
        {
            var map = Map(source);
            var current = direction < 0 ? map.Slots.Last() : map.Slots.First();
            int count = map.Slots.Count;
            var visited = new HashSet<(int Offset, int RowStart, int RowLength)>();
            for (int step = 1; step < count; step++)
            {
                Assert.True(visited.Add((current.Geometry.Offset, current.Geometry.Row.Start, current.Geometry.Row.Length)));
                var selected = map.Move(current, direction);
                var edit = new FormulaEditSession(source, selected.Region, selected.TextIndex,
                    selected.FollowsFraction, selected.FollowsStructure);
                if (rerender) map = Map(source);
                // Exercise the same native-buffer rebind used after navigation,
                // focus/selection events, and unchanged-source rendering in the host.
                current = map.FromSession(edit, selected);
                Assert.Contains(current, map.Slots);
                Assert.True(selected.Geometry.Row.Equals(current.Geometry.Row)
                    && selected.Geometry.Offset == current.Geometry.Offset,
                    $"Step {step}: buffer '{edit.Buffer}' at {edit.Caret} changed row "
                    + $"{selected.Geometry.Row.Start}:{selected.Geometry.Row.Length} to "
                    + $"{current.Geometry.Row.Start}:{current.Geometry.Row.Length} after selection refresh.");
                Assert.Equal(source, edit.Source);
                if (direction < 0 ? current.IsRootStart : current.IsRootEnd) break;
            }
            Assert.True(direction < 0 ? current.IsRootStart : current.IsRootEnd);
            Assert.Same(current, map.Move(current, direction));
        }
    }
}
