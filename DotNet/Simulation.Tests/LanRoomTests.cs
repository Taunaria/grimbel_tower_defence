using System;
using System.Net;
using System.Threading;
using Grimbel.Map;
using Xunit;

namespace Grimbel.Tests;

public sealed class LanRoomTests
{
    private const string Local = "127.0.0.1";
    private double now;

    private void Until(Func<bool> done, params LanRoom[] peers)
    {
        for (int i = 0; i < 2000 && !done(); i++)
        {
            now += .005;
            foreach (var peer in peers) peer.Tick(now);
            Thread.Sleep(1);
        }
        Assert.True(done(), string.Join(", ", Array.ConvertAll(peers, p => p.Page + " " + p.Error)));
    }

    private void Connect(LanRoom host, LanRoom guest)
    {
        host.Open();
        Assert.Equal(LanPage.Lobby, host.Page);
        guest.Search(now);
        guest.Join(Local, now);
        Until(() => guest.Page == LanPage.Lobby, host, guest);
    }

    [Fact]
    public void StartRequiresReadyAndOnlyAdmittedGuestCanResume()
    {
        using var host = new LanRoom("a");
        using var guest = new LanRoom("a");
        using var stranger = new LanRoom("a");
        host.SetAlias("Greta");
        guest.SetAlias("Leo");
        Connect(host, guest);
        Assert.Equal("Greta", guest.HostName);
        Assert.Equal("Leo", host.GuestName);
        host.Rename("Kupferkessel");
        Until(() => guest.Title == "Kupferkessel", host, guest);
        host.Start();
        Assert.False(host.Started);
        guest.Toggle();
        Until(() => guest.Ready && host.CanStart, host, guest);
        guest.Toggle();
        Until(() => !guest.Ready && !host.CanStart, host, guest);
        guest.Start();
        Assert.False(guest.Started);
        guest.Toggle();
        Until(() => guest.Ready && host.CanStart, host, guest);
        host.Start();
        Until(() => guest.Online, host, guest);
        guest.Disconnect();
        Until(() => host.Page == LanPage.Lost, host);
        stranger.Search(now);
        stranger.Join(Local, now);
        Until(() => stranger.Error == LanRoom.Full, host, stranger);
        host.Tick(now += 1);
        guest.Reconnect(now);
        Until(() => guest.Online && host.Online, host, guest);
    }

    [Fact]
    public void ExitClearsReadinessAndReleasesListener()
    {
        using var host = new LanRoom("a");
        using var guest = new LanRoom("a");
        Connect(host, guest);
        guest.Toggle();
        Until(() => host.CanStart, host, guest);
        guest.Menu();
        Until(() => host.GuestName == null, host);
        Assert.False(host.CanStart);
        host.Menu();
        Connect(guest, host);
        Assert.False(guest.Ready);
        Assert.True(guest.Host);
    }

    [Fact]
    public void RejectsWrongVersionFullAndUnreachableRoom()
    {
        using var host = new LanRoom("a");
        using var guest = new LanRoom("a");
        using var other = new LanRoom("b");
        Connect(host, guest);
        other.Search(now);
        other.Join(Local, now);
        Until(() => other.Error == LanRoom.Full, host, guest, other);
        guest.Menu();
        Until(() => host.GuestName == null, host);
        other.Reconnect(now);
        Until(() => other.Error == LanRoom.Incompatible, host, other);
        Assert.Null(host.GuestName);
        host.Menu();
        other.Reconnect(now);
        Until(() => other.Page == LanPage.Lost, other);
        Assert.Contains("nicht erreichbar", other.Error);
    }

    [Fact]
    public void InvalidAddressAndStaleOrMalformedOffersNeverOpenALobby()
    {
        using var guest = new LanRoom("a");
        guest.Search(now);
        guest.EnterAddress();
        foreach (var invalid in new[] { "https://example.com", "127.1", "0.0.0.0", "224.0.0.1", "::1" })
        {
            guest.Join(invalid, now);
            Assert.Equal(LanPage.Address, guest.Page);
            Assert.NotNull(guest.Error);
        }
        var browser = guest.Discovery;
        string first = $"GTD|2-a|{Guid.NewGuid():N}|Hütte|Ada";
        string second = $"GTD|2-a|{Guid.NewGuid():N}|Burg|Tom";
        browser.Observe(first + "|extra", IPAddress.Loopback, 0);
        browser.Observe(first.Replace("Ada","<b>Ada"), IPAddress.Loopback, 0);
        Assert.Empty(browser.Games);
        browser.Observe(first, IPAddress.Loopback, 0);
        var selected = Assert.Single(browser.Games);
        browser.Observe(second, IPAddress.Loopback, 1);
        browser.Observe(first, IPAddress.Loopback, 3);
        Assert.Same(selected, browser.Games[0]);
        Assert.Equal(2, browser.Discoveries);
        Assert.Equal(1, browser.FoundAt);
        browser.Tick(6);
        Assert.Same(selected, Assert.Single(browser.Games));
        browser.Tick(8);
        Assert.Empty(browser.Games);
    }
}
