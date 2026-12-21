using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Grimbel.Map;
using Xunit;

namespace Grimbel.Tests;

// Serialize language changes with the other client tests.
public sealed partial class LanRoomTests
{
    [Theory]
    [InlineData(0,"Noch 0 Sekunden","0 seconds left")]
    [InlineData(1,"Noch 1 Sekunde","1 second left")]
    [InlineData(2,"Noch 2 Sekunden","2 seconds left")]
    public void CatalogPlural(int count,string de,string en)
    {
        var words=Words.Current;
        try
        {
            Assert.Equal(de,words.Text("display.remaining",("count",count)));
            words.Select("en","de-DE");
            Assert.Equal(en,words.Text("display.remaining",("count",count)));
            Assert.Equal("1 minute",new LanOptions(60).Protection);
        }
        finally { words.Select(null,null); }
    }

    [Fact]
    public void CatalogSelectionAndFallbackReportEachMissingKeyOnce()
    {
        var warnings=new List<string>();
        var words=new LanguageCatalog("title\theading\tTitel","",warnings.Add);
        words.Select("fr","en-GB");
        Assert.Equal("en-GB",words.Culture.Name);
        Assert.Equal("Titel",words.Text("title"));
        Assert.Equal("Titel",words.Text("title"));
        Assert.Equal("[missing]",words.Text("missing"));
        Assert.Equal(2,warnings.Count);
        words.Select("de","en-GB");
        Assert.Equal("de",words.Language);
        words.Select(null,"ja-JP");
        Assert.Equal("de",words.Language);
    }

    [Theory]
    [InlineData("a.b\tc\tTest\na.b\tc\tTest")]
    [InlineData("a.b\tc\t{other}")]
    [InlineData("a.b\tc\t{amount")]
    [InlineData("a.b\tc\t{amount:N2}")]
    [InlineData("a.b\tc\t{amount}\t{other}")]
    [InlineData("a.b\tc\t")]
    [InlineData("")]
    public void CatalogRejectsBadTranslation(string en) =>
        Assert.Throws<InvalidDataException>(()=>new LanguageCatalog("a.b\tc\t{amount}",en,strict:true));

    [Fact]
    public void CatalogFormatsRegionallyAndKeepsUserDataOpaque()
    {
        const string data="test\tc\t{name} {amount:N2}";
        var words=new LanguageCatalog(data,"test\tc\t{amount:N2} {name}",strict:true);
        string Format() => words.Text("test",("name","{amount}"),("amount",1234.5));
        Assert.Equal("{amount} 1.234,50",Format());
        words.Select("en","en-US");
        Assert.Equal("1,234.50 {amount}",Format());
        Assert.Throws<ArgumentException>(()=>words.Text("test"));
        Assert.Equal(14,LanguageCatalog.Expand("abcdefghij").Length);
        words.Expanded=true;
        Assert.Contains("1,234.50",Format());
        Assert.Contains("{amount}",Format());
    }

    [Fact]
    public void CatalogEnglishHostDefaultsAreValidOnTheWire()
    {
        try
        {
            Words.Current.Select("en-US",null);
            using var room=new LanRoom("catalog");
            room.SetAlias("Alexander");
            room.Open();
            Assert.Equal(LanPage.Lobby,room.Page);
            Assert.Equal("Alexander's Miefburg",room.Title);
            Assert.True(LanRoom.Valid(room.Title));
            Assert.True(LanRoom.Valid(Words.T("lanRoom.default.guest")));
            Words.Current.Select("de",null);
            Assert.Equal("Alexander's Miefburg",room.Title);
            Assert.Equal("Die letzte Lücke",room.Options.Map);
        }
        finally { Words.Current.Select(null,null); }
    }

    [Fact]
    public void CatalogSwitchKeepsSaveIdentityProtocolAndManualNames()
    {
        using var s=new Storage();
        var archive=s.Archive();
        archive.Save(s.Game.Capture(),0,-1,SaveReason.Manual,"Automatisch");
        archive.Save(s.Game.Capture(),0,-1,SaveReason.Wave);
        var entries=archive.Choices(out _);
        var files=entries.ToDictionary(e=>e.Path,e=>File.ReadAllBytes(e.Path));
        string options=s.Room.Options.Encode();
        try
        {
            Assert.All(entries,e=>Assert.Contains("Welle",e.Label));
            Words.Current.Select("en","en-US");
            Assert.Equal(options,s.Room.Options.Encode());
            Assert.Equal("The last gap",s.Room.Options.Map);
            Assert.StartsWith("Automatisch ·",entries.Single(e=>e.Reason==SaveReason.Manual).Label);
            Assert.StartsWith("Autosave ·",entries.Single(e=>e.Reason==SaveReason.Wave).Label);
            Assert.All(entries,e=>Assert.Contains("Wave",e.Label));
            Assert.Equal("declined · tile occupied",Words.Feedback("abgelehnt · Feld belegt"));
            Assert.Equal("declined · tile occupied",Words.Feedback("coop.occupied"));
            Assert.Equal("Unknown event",Words.Feedback("coop.future"));
            Assert.Equal("Host",Words.Role(Grimbel.Simulation.CoopOrders.Host));
            Assert.All(files,f=>Assert.Equal(f.Value,File.ReadAllBytes(f.Key)));
        }
        finally { Words.Current.Select(null,null); }
    }
}
