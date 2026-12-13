#nullable enable
using System;
using System.Collections.Generic;
using JsonParser;
using NaturplayCalculator.History;
using NaturplayCalculator.Model;

namespace NaturplayCalculator.Presentation;

/// <summary>
/// The first Windows releases kept the draft and history in application settings:
/// <c>laststr</c>, <c>htyn</c> and <c>hty0</c>…, with the angle unit in <c>hudu</c>
/// and the mode in <c>calculationMode</c>. They stored no results or Ans, so the
/// records are marked <c>legacy</c> and are never recalculated on their own.
/// </summary>
public static class LegacySettingsSession
{
    public static CalculatorSession? Read(IReadOnlyDictionary<string, object?> values)
    {
        bool radians = !values.TryGetValue("hudu", out var hudu) || hudu is not bool stored || stored;
        var mode = values.TryGetValue("calculationMode", out var storedMode) && storedMode is int number
            && Enum.IsDefined(typeof(CalculationMode), number) ? (CalculationMode)number : CalculationMode.Numeric;
        var session = new CalculatorSession { DraftUseRadians = radians, Mode = mode, DraftMode = mode };
        bool found = false;
        if (values.TryGetValue("laststr", out var draft) && draft is string text && text.Length <= JSON.MaxInputLength)
        { session.Draft = text; found = true; }
        if (values.TryGetValue("htyn", out var total) && total is int count && count > 0)
            for (int i = Math.Max(0, count - CalculatorSession.MaxHistory); i < count; i++)
                if (values.TryGetValue("hty" + i, out var entry) && entry is string input && input.Length <= JSON.MaxInputLength)
                {
                    session.History.Add(new HistoryRecord { Input = input, Kind = "legacy", UseRadians = radians });
                    found = true;
                }
        session.Trim();
        return found ? session : null;
    }
}
