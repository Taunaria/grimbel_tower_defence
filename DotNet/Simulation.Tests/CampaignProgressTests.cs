using System;
using System.IO;
using System.Text.Json;
using Grimbel.Map;
using Grimbel.Simulation;
using Xunit;

namespace Grimbel.Tests;

public sealed class CampaignProgressTests : IDisposable
{
    readonly string root = Directory.CreateTempSubdirectory("gtd-m5-").FullName;
    readonly JsonSerializerOptions json = new() { IncludeFields = true };

    SoloArchive Open() => new(root, s => JsonSerializer.Serialize(s, json),
        s => JsonSerializer.Deserialize<SimulationSnapshot>(s, json));

    public void Dispose() => Directory.Delete(root, true);

    [Fact]
    public void RoutesAndRewardsDependOnCampaignOutcomes()
    {
        var p = new CampaignProgress();
        Assert.True(p.IsUnlocked(CampaignProgress.Blubbern));
        Assert.False(p.IsUnlocked(CampaignProgress.Mill));
        Assert.Throws<InvalidOperationException>(() => p.ApplyResult(CampaignProgress.Mill, MissionPhase.Victory));
        Assert.Same(p, p.ApplyResult(CampaignProgress.Blubbern, MissionPhase.Defeat));
        Assert.Same(p, p.ApplyResult(CampaignProgress.Blubbern, MissionPhase.Planning));
        p = p.ApplyResult(CampaignProgress.Blubbern, MissionPhase.Victory);
        Assert.True(p.IsUnlocked(CampaignProgress.Mill));
        Assert.False(p.IsUnlocked(CampaignProgress.Finale));
        Assert.Throws<InvalidOperationException>(() => p.VisitMarket());
        p = p.ApplyResult(CampaignProgress.Mill, MissionPhase.Victory);
        Assert.True(p.IsUnlocked(CampaignProgress.Finale));
        Assert.True(p.HasReward(CampaignProgress.Sluice));
        Assert.True(p.MarketHint);
        // Taking the finale route first must leave the optional visit available.
        p = p.ApplyResult(CampaignProgress.Finale, MissionPhase.Victory);
        Assert.True(p.MarketHint);
        Assert.Equal(3, p.Completed);
    }

    [Fact]
    public void ReloadAndRepeatedVictoryAndVisitPreserveOneRewardAndTheExistingVillage()
    {
        var a = Open();
        a.Apply(0, "Fips", 0);
        string owner = a.Active.Id;
        string folder = Path.Combine(root, owner);
        string home = Path.Combine(folder, "campaign.home");
        _ = new SoloArchive.Campaign(a, h => JsonSerializer.Serialize(h, json),
            s => JsonSerializer.Deserialize<HomeVillage>(s, json));
        byte[] before = File.ReadAllBytes(home);
        Assert.Equal(0, a.ReadCampaignProgress().Completed);
        Assert.False(File.Exists(Path.Combine(folder, "campaign.progress")));
        a.RecordCampaignResult(CampaignProgress.Blubbern, MissionPhase.Victory);
        a.RecordCampaignResult(CampaignProgress.Mill, MissionPhase.Victory);

        a = Open();
        var p = a.ReadCampaignProgress();
        Assert.True(p.IsUnlocked(CampaignProgress.Finale));
        Assert.True(p.MarketHint);
        a.VisitCampaignMarket();
        a = Open();
        a.VisitCampaignMarket();
        a.RecordCampaignResult(CampaignProgress.Mill, MissionPhase.Victory);
        p = Open().ReadCampaignProgress();
        Assert.True(p.MillerPresent);
        Assert.False(p.MarketHint);
        Assert.True(p.HasReward(CampaignProgress.Sluice));
        Assert.Equal(2, p.Completed);
        Assert.Equal(new[]{ CampaignProgress.Chapter, CampaignProgress.Blubbern, CampaignProgress.Mill,
            "miller-market-visited" }, p.Save());
        Assert.Equal(before, File.ReadAllBytes(home));
        a.Apply(1, "Knolle", 1);
        Assert.Equal(0, Open().ReadCampaignProgress().Completed);
        a.Apply(0, "Fips", 0);
        Assert.True(Open().ReadCampaignProgress().MarketVisited);
    }

    [Fact]
    public void InvalidOrUnavailableProgressIsNeverOverwritten()
    {
        var a = Open();
        a.Apply(0, "Fips", 0);
        string path = Path.Combine(root, a.Active.Id, "campaign.progress");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllLines(path, new[]{ CampaignProgress.Chapter, CampaignProgress.Mill });
        Assert.Throws<InvalidDataException>(() => a.RecordCampaignResult(CampaignProgress.Blubbern, MissionPhase.Victory));
        Assert.Equal(new[]{ CampaignProgress.Chapter, CampaignProgress.Mill }, File.ReadAllLines(path));
        File.Delete(path);
        File.Delete(path + ".lock");
        Directory.CreateDirectory(path + ".lock");
        var error = Record.Exception(() => a.RecordCampaignResult(CampaignProgress.Blubbern, MissionPhase.Victory));
        Assert.True(error is IOException or UnauthorizedAccessException);
        Assert.Equal(0, a.ReadCampaignProgress().Completed);
    }
}
