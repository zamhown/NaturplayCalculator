using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using NaturplayCalculator.History;
using NaturplayCalculator.Model;
using NaturplayCalculator.Presentation;
using Xunit;

namespace NaturplayCalculator.Tests;

public sealed class LegacySessionSourceTests
{
    private static string NewDirectory()
    {
        string path = Path.Combine(Path.GetTempPath(), "naturplay-session-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    [Fact]
    public async Task OlderSessionFilesAreReadOnlyWhenNoCurrentFileExists()
    {
        string directory = NewDirectory();
        try
        {
            File.WriteAllText(Path.Combine(directory, "calculator-session-v2.backup.json"), SessionCodec.Write(new CalculatorSession { Draft = "2+2" }));
            File.WriteAllText(Path.Combine(directory, "calculator-session-v2.json"), SessionCodec.Write(new CalculatorSession { Draft = "1+1" }));
            bool legacyRead = false;
            var store = new FileSessionStore(directory, () => { legacyRead = true; return new CalculatorSession { Draft = "legacy" }; });
            Assert.Equal("1+1", (await store.LoadAsync()).Draft);
            Assert.False(legacyRead);
            // Saving writes the current name and never replaces the older file.
            await store.SaveAsync(SessionCodec.Write(new CalculatorSession { Draft = "3+3" }));
            Assert.Equal("3+3", (await new FileSessionStore(directory).LoadAsync()).Draft);
            Assert.Equal("1+1", SessionCodec.Read(File.ReadAllText(Path.Combine(directory, "calculator-session-v2.json"))).Draft);

            File.Delete(Path.Combine(directory, "calculator-session-v2.json"));
            File.Delete(Path.Combine(directory, FileSessionStore.FileName));
            Assert.Equal("2+2", (await new FileSessionStore(directory).LoadAsync()).Draft);
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public async Task TheHostsPreFileSessionIsTheLastSource()
    {
        string directory = NewDirectory();
        try
        {
            var store = new FileSessionStore(directory, () => new CalculatorSession { Draft = "legacy" });
            Assert.Equal("legacy", (await store.LoadAsync()).Draft);
            Assert.False(store.HadReadError);
            Assert.Equal("", (await new FileSessionStore(directory, () => null).LoadAsync()).Draft);
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public void FirstReleaseSettingsBecomeADraftAndUncalculatedHistory()
    {
        var values = new Dictionary<string, object>
        {
            ["laststr"] = "sin(30)", ["hudu"] = false, ["calculationMode"] = 1,
            ["htyn"] = 4, ["hty0"] = "1+1", ["hty1"] = 7, ["hty2"] = "2*3", ["hty3"] = "Ans+1"
        };
        var session = LegacySettingsSession.Read(values);
        Assert.NotNull(session);
        Assert.Equal("sin(30)", session.Draft);
        Assert.False(session.DraftUseRadians);
        Assert.Equal((CalculationMode.Symbolic, CalculationMode.Symbolic), (session.Mode, session.DraftMode));
        Assert.Equal(new[] { "1+1", "2*3", "Ans+1" }, session.History.Select(r => r.Input));
        Assert.All(session.History, record =>
        {
            Assert.Equal("legacy", record.Kind);
            Assert.False(record.UseRadians);
            Assert.Null(record.Answer);
            Assert.False(record.HasCalculationContext);
        });
    }

    [Fact]
    public void FirstReleaseHistoryKeepsTheNewestEntriesAndEmptySettingsAreIgnored()
    {
        var values = new Dictionary<string, object> { ["htyn"] = 150 };
        for (int i = 0; i < 150; i++) values["hty" + i] = i.ToString();
        var session = LegacySettingsSession.Read(values);
        Assert.Equal(CalculatorSession.MaxHistory, session.History.Count);
        Assert.Equal("50", session.History[0].Input);
        Assert.True(session.DraftUseRadians);
        Assert.Null(LegacySettingsSession.Read(new Dictionary<string, object> { ["hudu"] = true, ["calculationMode"] = 9 }));
        Assert.Null(LegacySettingsSession.Read(new Dictionary<string, object> { ["laststr"] = new string('1', JsonParser.JSON.MaxInputLength + 1) }));
    }
}
