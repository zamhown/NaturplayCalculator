using System.Threading.Tasks;
using NaturplayCalculator.History;
using NaturplayCalculator.Model;
using NaturplayCalculator.Presentation;
using Xunit;

namespace NaturplayCalculator.Tests;

// While a formula is being written, its value is calculated ahead of the equals key and shown
// as a preview. A preview is never an answer: it changes nothing that is stored.
public sealed class WorkspacePreviewTests
{
    private static CalculatorWorkspace Editing(string draft, CalculationMode mode = CalculationMode.Numeric)
    {
        var workspace = new CalculatorWorkspace();
        workspace.SetMode(mode);
        workspace.Edit(draft, WorkspaceEditContext.NewCalculation);
        return workspace;
    }

    [Theory]
    [InlineData("2+3", "5")]
    [InlineData("((1)/(2))+((1)/(4))", "0.75")]
    [InlineData("2^(10)", "1024")]
    public async Task TheValueOfTheFormulaBeingWrittenIsCalculatedAhead(string draft, string expected)
    {
        using var workspace = Editing(draft);
        string before = workspace.Snapshot();
        Assert.True(await workspace.PreviewAsync());
        Assert.Equal(expected, workspace.Preview.Code);
        // Nothing stored changes: no answer, no history, no Ans, no undo step.
        Assert.Null(workspace.Result);
        Assert.False(workspace.Session.DraftIsSolved);
        Assert.Empty(workspace.Session.History);
        Assert.Equal(before, workspace.Snapshot());
        Assert.Null(workspace.Error);
        Assert.False(workspace.IsBusy);
    }

    [Theory]
    [InlineData("")]
    [InlineData("2+")]
    [InlineData("((1)/())")]
    [InlineData("{\"a\":1}")]
    // A value that only repeats what is written adds nothing.
    [InlineData("5")]
    [InlineData("3.25")]
    public async Task AFormulaWithoutAValueOfItsOwnHasNoPreviewAndNoError(string draft)
    {
        using var workspace = Editing(draft);
        Assert.False(await workspace.PreviewAsync());
        Assert.Null(workspace.Preview);
        Assert.Null(workspace.Error);
    }

    [Fact]
    public async Task ThePreviewFollowsTheFormulaAndGoesWhenItHasNoValue()
    {
        using var workspace = Editing("2+3");
        int changes = 0;
        workspace.PreviewChanged += () => changes++;
        await workspace.PreviewAsync();
        Assert.Equal("5", workspace.Preview.Code);
        workspace.Edit("2+34", WorkspaceEditContext.Preserve);
        await workspace.PreviewAsync();
        Assert.Equal("36", workspace.Preview.Code);
        workspace.Edit("2+34+", WorkspaceEditContext.Preserve);
        await workspace.PreviewAsync();
        Assert.Null(workspace.Preview);
        Assert.Equal(3, changes);
        // Asking again for the same formula calculates nothing and reports nothing.
        Assert.False(await workspace.PreviewAsync());
        Assert.Equal(3, changes);
    }

    [Fact]
    public async Task AValueThatArrivesAfterTheFormulaChangedIsDropped()
    {
        using var workspace = Editing("2+3");
        var early = workspace.PreviewAsync();
        workspace.Edit("2+30", WorkspaceEditContext.Preserve);
        var late = workspace.PreviewAsync();
        Assert.False(await early);
        Assert.True(await late);
        Assert.Equal("32", workspace.Preview.Code);
    }

    [Fact]
    public async Task ThePreviewUsesTheModeTheAngleUnitAndTheAnswerOfTheFormula()
    {
        using var workspace = Editing("((1)/(3))+((1)/(6))");
        await workspace.PreviewAsync();
        Assert.Equal("0.5", workspace.Preview.Code);
        workspace.SetMode(CalculationMode.Symbolic);
        await workspace.PreviewAsync();
        Assert.Equal("1/2", workspace.Preview.Code);

        workspace.Edit("sin(90)", WorkspaceEditContext.NewCalculation);
        workspace.SetMode(CalculationMode.Numeric);
        workspace.SetRadians(false);
        await workspace.PreviewAsync();
        Assert.Equal("1", workspace.Preview.Code);

        using var continued = new CalculatorWorkspace(new CalculatorSession { Answer = new MathValue(7) });
        continued.Edit("Ans*2", WorkspaceEditContext.NewCalculation);
        await continued.PreviewAsync();
        Assert.Equal("14", continued.Preview.Code);
    }

    [Fact]
    public async Task AnAnswerReplacesThePreviewAndASwitchedOffPreviewCalculatesNothing()
    {
        using var workspace = Editing("2+3");
        await workspace.PreviewAsync();
        Assert.True(await workspace.EvaluateAsync());
        Assert.False(await workspace.PreviewAsync());
        Assert.Null(workspace.Preview);
        Assert.Equal("5", workspace.Result.Code);

        workspace.Edit("2+4", WorkspaceEditContext.NewCalculation);
        workspace.PreviewEnabled = false;
        Assert.False(await workspace.PreviewAsync());
        Assert.Null(workspace.Preview);
        workspace.PreviewEnabled = true;
        Assert.True(await workspace.PreviewAsync());
        Assert.Equal("6", workspace.Preview.Code);
    }

    // Switching between numeric and symbolic calculation: an answer that was asked for with
    // the equals key is calculated again; a formula still being written only changes its preview.
    [Fact]
    public async Task ChangingTheModeRecalculatesAnAnswerAndOnlyPreviewsAFormulaBeingWritten()
    {
        using var solved = Editing("((1)/(3))+((1)/(6))");
        Assert.True(await solved.EvaluateAsync());
        Assert.Equal("0.5", solved.Result.Code);
        Assert.True(await solved.ChangeModeAsync(CalculationMode.Symbolic));
        Assert.True(solved.Session.DraftIsSolved);
        Assert.Equal("1/2", solved.Result.Code);
        Assert.Equal(CalculationMode.Symbolic, solved.Session.Mode);
        Assert.Equal(2, solved.Session.History.Count);

        using var writing = Editing("((1)/(3))+((1)/(6))");
        await writing.PreviewAsync();
        Assert.False(await writing.ChangeModeAsync(CalculationMode.Symbolic));
        Assert.False(writing.Session.DraftIsSolved);
        Assert.Null(writing.Result);
        Assert.Empty(writing.Session.History);
        await writing.PreviewAsync();
        Assert.Equal("1/2", writing.Preview.Code);
        // The same mode again is not a change.
        Assert.False(await writing.ChangeModeAsync(CalculationMode.Symbolic));
    }
}
