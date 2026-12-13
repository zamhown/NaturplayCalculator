using System;
using System.Linq;
using Naturplay.Tex;
using NaturplayCalculator.Expressions;
using NaturplayCalculator.Input;
using NaturplayCalculator.Model;
using Xunit;

namespace NaturplayCalculator.Tests;

public sealed class OperatorEditorTests
{
    private static OperatorEdit Apply(string source, string operation, int? caret = null, int length = 0, bool followsFraction = false)
    {
        Assert.True(OperatorEditor.TryApply(source, caret ?? source.Length, length, operation, out var edit, followsFraction));
        return edit;
    }

    [Theory]
    [InlineData("2+3", "×", "2+3*", "4", "14")]
    [InlineData("8/2", "+", "8/2+", "3", "7")]
    [InlineData("8/2", "×", "8/2*", "3", "12")]
    [InlineData("2+6", "÷", "2+6÷", "3", "4")]
    [InlineData("2+5", "nCr", "2+5 nCr ", "2", "12")]
    [InlineData("2+5", "nPr", "2+5 nPr ", "2", "22")]
    public void InfixKeysPreserveWrittenPrecedence(string source, string operation, string expected, string right, string answer)
    {
        var edit = Apply(source, operation);
        Assert.Equal(expected, edit.Text);
        Assert.False(edit.FocusSlot);
        var filled = InputEditor.Insert(edit.Text, edit.SelectionStart, 0, right);
        Assert.Equal(answer, new CalculationEngine().Evaluate(filled.Text).Value.Code);
    }

    [Fact]
    public void AnInfixKeyUsesTheActualCursorInsteadOfTheScopeEnd()
    {
        var edit = Apply("12+3", "×", 1);
        Assert.Equal("1*2+3", edit.Text);
        Assert.Equal(2, edit.SelectionStart);
    }

    [Theory]
    [InlineData("√", "2+3 sqrt()")]
    [InlineData("sin", "2+3 sin()")]
    [InlineData("asin", "2+3 arcsin()")]
    [InlineData("log", "2+3 lg()")]
    [InlineData("ln", "2+3 ln()")]
    [InlineData("eˣ", "2+3 e^()")]
    [InlineData("10ˣ", "2+3 10^()")]
    [InlineData("(", "2+3 ()")]
    public void PrefixKeysOpenANewArgumentAtTheCursor(string operation, string expected)
    {
        var edit = Apply("2+3", operation);
        Assert.Equal(expected, edit.Text);
        Assert.True(edit.FocusSlot);
        Assert.Equal(expected.Length - 1, edit.SelectionStart);
        Assert.Equal(edit.SelectionStart, edit.SlotStart);
        Assert.Equal(0, edit.SlotLength);
        Assert.False(ExpressionPreview.Create(edit.Text, true).IsLimited);
    }

    [Theory]
    [InlineData("2+", "sin", "2+sin()")]
    [InlineData("2*", "√", "2*sqrt()")]
    [InlineData("2*-", "√", "2*-sqrt()")]
    [InlineData("", "sin", "sin()")]
    [InlineData("", "(", "()")]
    public void PrefixKeysFillAnEmptyRightSideWithoutWrappingTheLeft(string source, string operation, string expected)
    {
        Assert.Equal(expected, Apply(source, operation).Text);
    }

    [Fact]
    public void PrefixInsertionInTheMiddleKeepsBothNeighbours()
    {
        var edit = Apply("2+3", "sin", 2);
        Assert.Equal("2+sin() 3", edit.Text);
        Assert.Equal(6, edit.SelectionStart);
    }

    [Theory]
    [InlineData("9", "x²", "9^2", "81")]
    [InlineData("2+3", "x²", "2+3^2", "11")]
    [InlineData("(2+3)", "x²", "(2+3)^2", "25")]
    [InlineData("-2", "x²", "-2^2", "-4")]
    [InlineData("(-2)", "x²", "(-2)^2", "4")]
    [InlineData("2^3", "x²", "(2^3)^2", "64")]
    [InlineData("2+3", "n!", "2+3!", "8")]
    [InlineData("3!", "n!", "(3!)!", "720")]
    [InlineData("3!", "n!!", "(3!)!!", "48")]
    [InlineData("2+4", "1/x", "2+4^(-1)", "2.25")]
    [InlineData("2+5", "%", "2+(5/100)", "2.05")]
    public void PostfixKeysBindOnlyTheAdjacentCompleteValue(string source, string operation, string expected, string answer)
    {
        var edit = Apply(source, operation);
        Assert.Equal(expected, edit.Text);
        Assert.False(edit.FocusSlot);
        Assert.Equal(expected.Length, edit.SelectionStart);
        Assert.Equal(answer, new CalculationEngine().Evaluate(edit.Text).Value.Code);
    }

    [Theory]
    [InlineData("sin9", "(sin9)^2")]
    [InlineData("2+sin(9)", "2+sin(9)^2")]
    [InlineData("9+(2", "9+(2^2")]
    [InlineData("(1,2,,3,4", "(1,2,,3,4^2")]
    public void PostfixBindingHonoursFunctionsAndTheCurrentUnfinishedRow(string source, string expected)
    {
        Assert.Equal(expected, Apply(source, "x²").Text);
    }

    [Theory]
    [InlineData("1/2", "x²", "1/2^2", "((1/2))^2")]
    [InlineData("2+3/4", "x²", "2+3/4^2", "2+((3/4))^2")]
    public void VisualFractionExitHasAnExplicitOperandBoundary(string source, string operation, string linear, string outside)
    {
        Assert.Equal(linear, Apply(source, operation).Text);
        Assert.Equal(outside, Apply(source, operation, followsFraction: true).Text);
    }

    [Theory]
    [InlineData("7/9^2", 2, "7/(9^2)^2")]
    [InlineData("9/100", 0, "((9/100))^2")]
    public void CompletedValueSpanSurvivesRepeatedPostfixKeys(string source, int operandStart, string expected)
    {
        Assert.True(OperatorEditor.TryApply(source, source.Length, 0, "x²", out var edit,
            followsFraction: true, completedOperandStart: operandStart));
        Assert.Equal(expected, edit.Text);
        Assert.True(edit.CompletesOperand);
        Assert.Equal(operandStart, edit.SlotStart);
        Assert.Equal(edit.SelectionStart, edit.SlotStart + edit.SlotLength);
    }

    [Fact]
    public void PowerAndFractionCaptureTheCompletedValueSpan()
    {
        Assert.True(OperatorEditor.TryApply("2+9/100", 7, 0, "xʸ", out var power, completedOperandStart: 2));
        Assert.Equal("2+((9/100))^()", power.Text);
        Assert.True(power.FocusSlot);
        Assert.False(power.CompletesOperand);
        Assert.True(OperatorEditor.TryApply("2+9/100", 7, 0, "fraction", out var fraction, completedOperandStart: 2));
        Assert.Equal("2+(((9/100))/())", fraction.Text);
    }

    [Fact]
    public void PrefixAfterAFractionStartsANewFactorRatherThanChangingTheDenominator()
    {
        var edit = Apply("1/2", "√", followsFraction: true);
        Assert.Equal("1/2*sqrt()", edit.Text);
        Assert.True(edit.FocusSlot);
    }

    [Theory]
    [InlineData("2+3", "2+3^()")]
    [InlineData("(2+3)", "(2+3)^()")]
    [InlineData("-2", "-2^()")]
    [InlineData("2^3", "(2^3)^()")]
    public void PowerCreatesAnExponentForTheAdjacentValue(string source, string expected)
    {
        var edit = Apply(source, "xʸ");
        Assert.Equal(expected, edit.Text);
        Assert.True(edit.FocusSlot);
        Assert.Equal(expected.Length - 1, edit.SelectionStart);
    }

    [Fact]
    public void FractionTemplateIsSeparateFromTheDivisionOperator()
    {
        Assert.Equal("2+3÷", Apply("2+3", "÷").Text);
        Assert.False(Apply("2+3", "÷").FocusSlot);
        var fraction = Apply("2+3", "fraction");
        Assert.Equal("2+((3)/())", fraction.Text);
        Assert.True(fraction.FocusSlot);
        Assert.Equal(8, fraction.SelectionStart);
        var empty = Apply("", "a/b");
        Assert.Equal("(()/())", empty.Text);
        Assert.Equal(2, empty.SelectionStart);
    }

    [Theory]
    [InlineData("2*", "+", "2+")]
    [InlineData("2*-", "+", "2+")]
    [InlineData("2+", "÷", "2÷")]
    [InlineData("2/", "×", "2*")]
    [InlineData("2 nCr ", "×", "2 *")]
    public void AnUnfilledInfixOperatorCanBeCorrected(string source, string operation, string expected)
    {
        var edit = Apply(source, operation);
        Assert.Equal(expected, edit.Text);
        Assert.False(edit.FocusSlot);
    }

    [Theory]
    [InlineData("", "-")]
    [InlineData("(", "(-")]
    [InlineData("2*", "2*-")]
    [InlineData("2÷", "2÷-")]
    [InlineData("2+", "2+-")]
    [InlineData("2-", "2--")]
    [InlineData("2-3", "2-3-")]
    public void MinusAfterAnOperatorStartsANegativeOperandAndAfterAValueSubtracts(string source, string expected)
    {
        Assert.Equal(expected, Apply(source, "−").Text);
        Assert.Equal(expected, Apply(source, "-").Text);
    }

    [Fact]
    public void ANegativeRightOperandNeedsNoSeparateSignKey()
    {
        Assert.Equal("-6", new CalculationEngine().Evaluate(Apply("2*", "−").Text + "3").Value.Code);
        Assert.Equal("5", new CalculationEngine().Evaluate(Apply("2-", "−").Text + "3").Value.Code);
        Assert.Equal("-5", new CalculationEngine().Evaluate(Apply("2-3", "−").Text + "4").Value.Code);
        // The retired sign key is no longer an editor operation.
        Assert.False(OperatorEditor.TryApply("2*", 2, 0, "(-)", out _));
        Assert.False(OperatorEditor.TryApply("2*", 2, 0, "±", out _));
    }

    [Theory]
    [InlineData("×")][InlineData("÷")][InlineData("nCr")]
    public void AnInfixKeyWithoutALeftOperandIsIgnored(string operation)
    {
        var empty = Apply("", operation);
        Assert.Equal("", empty.Text);
        Assert.False(empty.FocusSlot);
    }

    // A postfix or power key without a left operand is written where its operand will be typed.
    [Theory]
    [InlineData("xʸ", "^()")]
    [InlineData("x²", "^2")]
    [InlineData("1/x", "^(-1)")]
    [InlineData("n!", "!")]
    [InlineData("n!!", "!!")]
    [InlineData("^T", "^T")]
    public void APostfixKeyWithoutALeftOperandIsWrittenAfterTheCursor(string operation, string expected)
    {
        var empty = Apply("", operation);
        Assert.Equal(expected, empty.Text);
        Assert.Equal((0, 0), (empty.SelectionStart, empty.SelectionLength));
        Assert.False(empty.FocusSlot);
        var pending = Apply("2+", operation);
        Assert.Equal("2+" + expected, pending.Text);
        Assert.Equal(2, pending.SelectionStart);
        // No parenthesis is written that the page would have to hide or show.
        Assert.DoesNotContain("()^", pending.Text);
    }

    [Fact]
    public void ARootKeyWithoutALeftOperandOffersBothSlotsAndPercentNeedsAValue()
    {
        var root = Apply("", "yroot");
        Assert.Equal("() yroot ()", root.Text);
        Assert.True(root.FocusSlot);
        Assert.Equal(1, root.SelectionStart);
        Assert.Equal("", Apply("", "%").Text);
        Assert.Equal("2+", Apply("2+", "%").Text);
    }

    // Every fraction the keypad writes carries its own pair and a delimiter around each slot.
    [Theory]
    [InlineData("1", "((1)/())")]
    [InlineData("2+3", "2+((3)/())")]
    [InlineData("2*3", "2*((3)/())")]
    [InlineData("6÷2", "6÷((2)/())")]
    [InlineData("2^3", "((2^3)/())")]
    [InlineData("sin(30)", "((sin(30))/())")]
    // A parenthesis written around the operand becomes the numerator's delimiter.
    [InlineData("(1+2)", "((1+2)/())")]
    [InlineData("((1+2))", "(((1+2))/())")]
    // A fraction as the numerator keeps the pair of its own.
    [InlineData("((1)/(2))", "((((1)/(2)))/())")]
    public void TheFractionKeyWritesAFractionWithItsOwnPair(string source, string expected)
    {
        var edit = Apply(source, "fraction");
        Assert.Equal(expected, edit.Text);
        Assert.True(edit.FocusSlot);
        Assert.Equal(expected.Length - 2, edit.SelectionStart);
        Assert.Empty(ExpressionPreview.Create(edit.Text, true).Formula.BareFractions);
    }

    // The pair written directly after ^ or / delimits that slot. A fraction or a parenthesis
    // opened there gets the delimiter first, so that its own pair stays its own.
    [Theory]
    [InlineData("3^", "fraction", "3^((()/()))", 5)]
    [InlineData("3^", "(", "3^(())", 4)]
    public void ATemplateOpenedWhereASlotIsStillAwaitedDelimitsTheSlotFirst(string source, string operation, string expected, int caret)
    {
        var edit = Apply(source, operation);
        Assert.Equal(expected, edit.Text);
        Assert.True(edit.FocusSlot);
        Assert.Equal(caret, edit.SelectionStart);
        Assert.Empty(ExpressionPreview.Create(edit.Text, true).Formula.BareFractions);
    }

    // The pair of a fraction is never drawn. Written directly before a power or a postfix
    // sign, a fraction therefore gets the parentheses the page needs there.
    [Theory]
    [InlineData("21^()", 2, "fraction", "(((21)/()))^()")]
    [InlineData("^()", 0, "fraction", "((()/()))^()")]
    [InlineData("5!", 1, "fraction", "(((5)/()))!")]
    [InlineData("50^2", 2, "%", "((50/100))^2")]
    public void AFractionWrittenBeforeAPowerOrPostfixSignGetsParentheses(string source, int caret, string operation, string expected)
    {
        Assert.Equal(expected, Apply(source, operation, caret).Text);
    }

    [Fact]
    public void AnEmptyFractionHasItsOwnPairAndStartsInTheNumerator()
    {
        var empty = Apply("", "fraction");
        Assert.Equal("(()/())", empty.Text);
        Assert.True(empty.FocusSlot);
        Assert.Equal(2, empty.SelectionStart);
        var factor = Apply("2", "fraction", 0, 0);
        Assert.Equal("(()/())*2", factor.Text);
    }

    [Theory]
    [InlineData("50", "(50/100)")]
    [InlineData("2+3", "2+(3/100)")]
    [InlineData("200*5", "200*(5/100)")]
    [InlineData("(1+2)", "((1+2)/100)")]
    public void APercentageIsAFractionWithItsOwnPair(string source, string expected)
    {
        Assert.Equal(expected, Apply(source, "%").Text);
        Assert.Empty(ExpressionPreview.Create(expected, true).Formula.BareFractions);
    }

    // The pair of a fraction is never drawn, so an operator that needs parentheses
    // around a fraction writes them.
    [Theory]
    [InlineData("x²", "(((1)/(2)))^2")]
    [InlineData("xʸ", "(((1)/(2)))^()")]
    [InlineData("n!", "(((1)/(2)))!")]
    [InlineData("1/x", "(((1)/(2)))^(-1)")]
    [InlineData("%", "((((1)/(2)))/100)")]
    [InlineData("group", "(((1)/(2)))")]
    public void AnOperatorOnAFractionWritesTheParenthesesThePageNeeds(string operation, string expected)
    {
        const string fraction = "((1)/(2))";
        Assert.True(OperatorEditor.TryApply(fraction, fraction.Length, 0, operation, out var edit, false, 0));
        Assert.Equal(expected, edit.Text);
        // Parentheses that are already written are not doubled.
        string written = "(" + fraction + ")";
        Assert.True(OperatorEditor.TryApply(written, written.Length, 0, operation, out var again, false, 0));
        Assert.Equal(expected, again.Text);
    }

    [Theory]
    [InlineData("×", "((1)/(2))*")]
    [InlineData("+", "((1)/(2))+")]
    public void ArithmeticOnAFractionNeedsNoParentheses(string operation, string expected)
    {
        const string fraction = "((1)/(2))";
        Assert.True(OperatorEditor.TryApply(fraction, fraction.Length, 0, operation, out var edit, false, 0));
        Assert.Equal(expected, edit.Text);
    }


    [Theory]
    [InlineData("1+2", "(1+2)")]
    [InlineData("2*(1+2", "(2*(1+2))")]
    [InlineData("sin(30", "(sin(30))")]
    public void GroupEnclosesTheWholeRowAsOneCompletedOperand(string source, string expected)
    {
        var edit = Apply(source, "group");
        Assert.Equal(expected, edit.Text);
        Assert.Equal((expected.Length, 0), (edit.SelectionStart, edit.SelectionLength));
        Assert.Equal((0, expected.Length), (edit.SlotStart, edit.SlotLength));
        Assert.True(edit.CompletesOperand);
        Assert.False(edit.FocusSlot);
    }

    [Fact]
    public void GroupDoesNotDoubleAnExistingGroupAndOpensAnEmptyOneWhenThereIsNothingToEnclose()
    {
        var again = Apply("(1+2)", "group");
        Assert.Equal("(1+2)", again.Text);
        Assert.Equal(5, again.SelectionStart);
        Assert.True(again.CompletesOperand);
        var empty = Apply("", "group");
        Assert.Equal("()", empty.Text);
        Assert.True(empty.FocusSlot);
        Assert.Equal(1, empty.SelectionStart);
        // A row that still awaits an operand has no whole value to enclose.
        Assert.Equal("1+", Apply("1+", "group").Text);
    }

    // The whole that the group key has just enclosed is the operand of the next operator:
    // a function takes it as its argument, and its parentheses become the function's.
    [Theory]
    [InlineData("sin", "sin(1+2)")]
    [InlineData("ln", "ln(1+2)")]
    [InlineData("√", "sqrt(1+2)")]
    [InlineData("abs", "Abs(1+2)")]
    [InlineData("eˣ", "e^(1+2)")]
    [InlineData("10ˣ", "10^(1+2)")]
    public void AFunctionKeyRightAfterTheGroupKeyTakesTheGroupAsItsArgument(string operation, string expected)
    {
        var grouped = Apply("1+2", "group");
        Assert.True(OperatorEditor.TryApply(grouped.Text, grouped.SelectionStart, 0, operation, out var edit, false, grouped.SlotStart));
        Assert.Equal(expected, edit.Text);
        Assert.Equal((expected.Length, 0), (edit.SelectionStart, edit.SelectionLength));
        // The result is a completed value in turn, so the next operator applies to it.
        Assert.True(edit.CompletesOperand);
        Assert.False(edit.FocusSlot);
        Assert.Equal(0, edit.SlotStart);
    }

    [Fact]
    public void AFunctionKeyAnywhereElseStartsANewFactor()
    {
        // A parenthesis closed by hand is an ordinary factor: (1+2)sin is a product.
        Assert.Equal("(1+2) sin()", Apply("(1+2)", "sin").Text);
        // A completed power or percentage is not a parenthesis the group key enclosed.
        Assert.True(OperatorEditor.TryApply("9^2", 3, 0, "sin", out var power, false, 0));
        Assert.Equal("9^2 sin()", power.Text);
        Assert.True(OperatorEditor.TryApply("(50/100)", 8, 0, "sin", out var percent, false, 0));
        Assert.Equal("(50/100) sin()", percent.Text);
        // The parenthesis key opens a parenthesis of its own.
        var grouped = Apply("1+2", "group");
        Assert.True(OperatorEditor.TryApply(grouped.Text, grouped.SelectionStart, 0, "(", out var paren, false, grouped.SlotStart));
        Assert.Equal("(1+2) ()", paren.Text);
    }

    // Inside an empty parenthesis there is no operand for a postfix key but the parenthesis
    // itself. The key applies to it, and the cursor stays inside to write its content.
    [Theory]
    [InlineData("x²", "()^2")]
    [InlineData("1/x", "()^(-1)")]
    [InlineData("n!", "()!")]
    [InlineData("n!!", "()!!")]
    [InlineData("^T", "()^T")]
    [InlineData("xʸ", "()^()")]
    public void APostfixKeyInsideAnEmptyParenthesisAppliesToTheParenthesis(string operation, string expected)
    {
        Assert.True(OperatorEditor.TryApplyToEmptyGroup("()", 1, operation, out var edit));
        Assert.Equal(expected, edit.Text);
        Assert.Equal((1, 0), (edit.SelectionStart, edit.SelectionLength));
        Assert.Equal((1, 0), (edit.SlotStart, edit.SlotLength));
        Assert.True(edit.FocusSlot);
        Assert.True(OperatorEditor.TryApplyToEmptyGroup("2*()", 3, operation, out var factor));
        Assert.Equal("2*" + expected, factor.Text);
        Assert.Equal(3, factor.SelectionStart);
    }

    // What already stands after the parenthesis keeps applying to the result.
    [Theory]
    [InlineData("()^2", "x²", "(()^2)^2", 2)]
    [InlineData("()!", "x²", "(()^2)!", 2)]
    // A factorial already binds before the power: no parenthesis is needed for that.
    [InlineData("()^2", "n!", "()!^2", 1)]
    public void APostfixSignAlreadyAfterTheParenthesisAppliesToTheResult(string source, string operation, string expected, int caret)
    {
        Assert.True(OperatorEditor.TryApplyToEmptyGroup(source, 1, operation, out var edit));
        Assert.Equal(expected, edit.Text);
        Assert.Equal(caret, edit.SelectionStart);
    }

    [Theory]
    // The parentheses of a function and the delimiters of a slot are not written parentheses.
    [InlineData("sin()", 4)]
    [InlineData("sqrt()", 5)]
    [InlineData("2^()", 3)]
    [InlineData("(()/())", 2)]
    [InlineData("(()/())", 5)]
    [InlineData("() yroot ()", 1)]
    [InlineData("5 nCr ()", 7)]
    // Nor is a parenthesis that holds something, or no parenthesis at all.
    [InlineData("(1+2)", 3)]
    [InlineData("(1+2)", 5)]
    [InlineData("", 0)]
    public void OnlyAnEmptyWrittenParenthesisTakesThePostfixKey(string source, int caret) =>
        Assert.False(OperatorEditor.TryApplyToEmptyGroup(source, caret, "x²", out _));

    [Theory]
    [InlineData("%")][InlineData("sin")][InlineData("√")][InlineData("+")][InlineData("fraction")][InlineData("yroot")][InlineData("(")]
    public void OtherKeysAreWrittenInsideAnEmptyParenthesis(string operation) =>
        Assert.False(OperatorEditor.TryApplyToEmptyGroup("()", 1, operation, out _));

    [Fact]
    public void GroupEnclosesASelectionInPlace()
    {
        var edit = Apply("1+2*3", "group", 0, 3);
        Assert.Equal("(1+2)*3", edit.Text);
        Assert.Equal((5, 0), (edit.SelectionStart, edit.SelectionLength));
        Assert.True(edit.CompletesOperand);
        Assert.Equal("9", new CalculationEngine().Evaluate(edit.Text).Value.Code);
    }

    [Theory]
    [InlineData("x²", "(1+2)^2")]
    [InlineData("xʸ", "(1+2)^()")]
    [InlineData("×", "(1+2)*")]
    [InlineData("fraction", "((1+2)/())")]
    [InlineData("n!", "(1+2)!")]
    public void TheNextOperationAppliesToTheGroupedRow(string operation, string expected)
    {
        var grouped = Apply("1+2", "group");
        Assert.True(OperatorEditor.TryApply(grouped.Text, grouped.SelectionStart, 0, operation, out var next, false, grouped.SlotStart));
        Assert.Equal(expected, next.Text);
    }

    [Fact]
    public void ExplicitSelectionStillAppliesAnOperationToTheWholeChosenExpression()
    {
        var root = Apply("1+2*3", "√", 2, 3);
        Assert.Equal("1+sqrt(2*3)", root.Text);
        Assert.Equal("sqrt(2*3)", root.Text.Substring(root.SelectionStart, root.SelectionLength));
        Assert.False(root.FocusSlot);
        var square = Apply(root.Text, "x²", root.SelectionStart, root.SelectionLength);
        Assert.Equal("1+sqrt(2*3)^2", square.Text);
    }

    [Fact]
    public void ASelectedTransformPreservesItsSurroundingPrecedence()
    {
        var percent = Apply("5/2", "%", 2, 1);
        Assert.Equal("5/(2/100)", percent.Text);
        Assert.Equal("250", new CalculationEngine().Evaluate(percent.Text).Value.Code);
        var add = Apply("2^3+1", "+", 2, 1);
        Assert.Equal("2^(3+)+1", add.Text);
        Assert.True(add.FocusSlot);
        var filled = InputEditor.Insert(add.Text, add.SelectionStart, 0, "2");
        Assert.Equal("33", new CalculationEngine().Evaluate(filled.Text).Value.Code);
    }

    [Fact]
    public void WrittenCommentsAndGroupingArePreserved()
    {
        const string source = "[note\\]text]9";
        var square = Apply(source, "x²");
        Assert.Equal(source + "^2", square.Text);
        Assert.Equal(new ExpressionParser().Parse(source).Comments, new ExpressionParser().Parse(square.Text).Comments);
        Assert.Equal("sqrt(2+3)", Apply("(2+3)", "√", 0, 5).Text);
        Assert.Equal("sqrt((2+3))", Apply("((2+3))", "√", 0, 7).Text);
    }

    [Fact]
    public void MatrixInsertionDoesNotConsumeExistingInput()
    {
        var empty = Apply("", "matrix");
        Assert.Equal("(0,0,,0,0)", empty.Text);
        Assert.Equal("0", empty.Text.Substring(empty.SelectionStart, empty.SelectionLength));
        var appended = Apply("2+3", "matrix");
        Assert.Equal("2+3 (0,0,,0,0)", appended.Text);
        Assert.Equal("0", appended.Text.Substring(appended.SelectionStart, appended.SelectionLength));
        var selected = Apply("2+3", "matrix", 0, 3);
        Assert.Equal("(2+3,0,,0,0)", selected.Text);
        Assert.Equal("0", selected.Text.Substring(selected.SelectionStart, selected.SelectionLength));
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(1, 5)]
    [InlineData(5, 1)]
    [InlineData(3, 4)]
    [InlineData(32, 32)]
    public void SizedMatrixTemplatesHaveTheRequestedShapeAndEditableFirstCell(int rows, int columns)
    {
        Assert.True(OperatorEditor.TryApply("", 0, 0, "matrix", out var edit, matrixRows: rows, matrixColumns: columns));
        Assert.Equal("0", edit.Text.Substring(edit.SelectionStart, edit.SelectionLength));
        var filled = InputEditor.Insert(edit.Text, edit.SelectionStart, edit.SelectionLength, "7");
        var result = new CalculationEngine().Evaluate(filled.Text).Answer;
        Assert.True(result.IsMatrix);
        Assert.Equal(rows, result.Mtr.n); Assert.Equal(columns, result.Mtr.m);
        for (int row = 0; row < rows; row++) for (int column = 0; column < columns; column++)
            Assert.Equal(row == 0 && column == 0 ? 7 : 0, result.Mtr[row][column].Value.Cmx.Re);
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(1, 3)]
    [InlineData(3, 1)]
    [InlineData(2, 3)]
    public void SizedMatrixPreservesSelectedOperandInTheFirstCell(int rows, int columns)
    {
        const string source = "2+3";
        Assert.True(OperatorEditor.TryApply(source, 0, source.Length, "matrix", out var edit, matrixRows: rows, matrixColumns: columns));
        var result = new CalculationEngine().Evaluate(edit.Text).Answer;
        Assert.True(result.IsMatrix);
        Assert.Equal(rows, result.Mtr.n); Assert.Equal(columns, result.Mtr.m);
        Assert.Equal(5, result.Mtr[0][0].Value.Cmx.Re);
        if (rows * columns > 1) Assert.Equal("0", edit.Text.Substring(edit.SelectionStart, edit.SelectionLength));
    }

    [Theory]
    [InlineData(0, 2)] [InlineData(2, 0)] [InlineData(-1, 3)] [InlineData(33, 2)] [InlineData(2, 33)]
    public void MatrixDimensionsRespectTheEngineContract(int rows, int columns)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => OperatorEditor.TryApply("", 0, 0, "matrix", out _, matrixRows: rows, matrixColumns: columns));
    }

    [Fact]
    public void SizedMatrixFillsALocalFunctionArgumentWithoutConsumingItsParent()
    {
        const string source = "7+rank()+9";
        var formula = ExpressionPreview.Create(source, true).Formula;
        var scope = formula.EditRegions.First(region =>
        {
            FormulaEditSession.GetContentRange(source, region, out int start, out int end);
            return start == 7 && end == 7;
        });
        var session = new FormulaEditSession(source, scope, 7);
        Assert.True(OperatorEditor.TryApply(session.Buffer, 0, 0, "matrix", out var edit, matrixRows: 3, matrixColumns: 4));
        var filled = InputEditor.Insert(edit.Text, edit.SelectionStart, edit.SelectionLength, "5");
        var result = session.ReplaceBuffer(filled.Text, filled.Caret);
        Assert.StartsWith("7+rank(", result.Text); Assert.EndsWith(")+9", result.Text);
        Assert.Equal(17, new CalculationEngine().Evaluate(result.Text).Answer.Cmx.Re);
    }

    [Theory]
    [InlineData("Abs", "Abs(1,2,,3,4)")]
    [InlineData("rank", "rank(1,2,,3,4)")]
    [InlineData("^T", "(1,2,,3,4)^T")]
    [InlineData("Cov(", "Cov(1,2,,3,4)")]
    public void ExplicitMatrixSelectionCanStillBeTransformed(string operation, string expected)
    {
        const string matrix = "(1,2,,3,4)";
        Assert.Equal(expected, Apply(matrix, operation, 0, matrix.Length).Text);
    }

    private static FormulaEditSession FocusInsertedSlot(FormulaEditSession scope, OperatorEdit edit)
    {
        var applied = scope.ReplaceBuffer(edit.Text, edit.SelectionStart);
        int selection = scope.ContentStart + edit.SelectionStart;
        int slotStart = scope.ContentStart + edit.SlotStart;
        var formula = ExpressionPreview.Create(applied.Text, true).Formula;
        var map = new FormulaCaretMap(applied.Text, formula, new TexLayoutEngine().Render(formula.Latex));
        var target = map.AfterEdit(selection, slotStart, slotStart + edit.SlotLength);
        Assert.NotNull(target.Region);
        return new FormulaEditSession(applied.Text, target.Region, target.TextIndex, target.FollowsFraction);
    }

    [Fact]
    public void ExponentInputStaysInTheExponentUntilExplicitNavigation()
    {
        var root = new FormulaEditSession("9", (TexEditRegion)null!, 1);
        var exponent = FocusInsertedSlot(root, Apply(root.Buffer, "xʸ"));
        Assert.Equal("", exponent.Buffer);
        exponent.Insert(exponent.Caret, 0, "6");
        var plus = Apply(exponent.Buffer, "+");
        exponent.ReplaceBuffer(plus.Text, plus.SelectionStart);
        Assert.Equal("9^(6+9)", exponent.Insert(exponent.Caret, 0, "9").Text);
    }

    [Fact]
    public void EditingADenominatorChangesOnlyThatLocalRow()
    {
        const string source = "7/9+2";
        var formula = ExpressionPreview.Create(source, true).Formula;
        var region = formula.EditRegions.First(r => r.InputStart == 2 && r.InputLength == 1);
        var denominator = new FormulaEditSession(source, region, 3);
        var divide = Apply(denominator.Buffer, "÷");
        Assert.False(divide.FocusSlot);
        denominator.ReplaceBuffer(divide.Text, divide.SelectionStart);
        Assert.Equal("7/(9÷3)+2", denominator.Insert(denominator.Caret, 0, "3").Text);
        var plus = Apply(denominator.Buffer, "+");
        denominator.ReplaceBuffer(plus.Text, plus.SelectionStart);
        Assert.Equal("7/(9÷3+1)+2", denominator.Insert(denominator.Caret, 0, "1").Text);
    }

    [Theory]
    [InlineData("+", true)][InlineData("−", true)][InlineData("÷", true)]
    [InlineData("x²", true)][InlineData("xʸ", true)][InlineData("n!", true)]
    [InlineData("fraction", true)][InlineData("sin", false)][InlineData("√", false)]
    [InlineData("(", false)][InlineData("group", false)][InlineData("matrix", false)]
    [InlineData("eˣ", false)][InlineData("10ˣ", false)]
    public void AnswerContinuationDependsOnKeyGrammar(string key, bool expected)
    {
        Assert.Equal(expected, OperatorEditor.ContinuesAnswer(key));
    }

    [Theory]
    [InlineData("0")][InlineData("9")][InlineData(".")][InlineData(",")]
    [InlineData("Ans")][InlineData("π")][InlineData(")")][InlineData("AC")]
    public void OrdinaryInputAndScopeExitRemainWithTheHostEditor(string key)
    {
        Assert.False(OperatorEditor.TryApply("1+2", 1, 0, key, out var edit));
        Assert.Null(edit);
    }

    [Fact]
    public void RangeBoundsAreClampedAndMissingArgumentsAreRejected()
    {
        Assert.Equal("sqrt(1+2)", Apply("1+2", "√", -1, int.MaxValue).Text);
        Assert.Equal("1+2 sqrt()", Apply("1+2", "√", int.MaxValue, -1).Text);
        Assert.Throws<ArgumentNullException>(() => OperatorEditor.TryApply(null!, 0, 0, "+", out _));
        Assert.Throws<ArgumentNullException>(() => OperatorEditor.TryApply("", 0, 0, null!, out _));
    }
}
