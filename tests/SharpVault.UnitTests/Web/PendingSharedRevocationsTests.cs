// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

extern alias WebApp;

using System.Globalization;
using System.Security.Claims;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using SharpVault.UI.Shared.Services.Auth;
using SharpVault.UnitTests.Support;
using WebApp::SharpVault.Web.Security;

namespace SharpVault.UnitTests.Web;

[Trait("Category", "Security")]
public sealed class PendingSharedRevocationsTests
{
    private static readonly DateTimeOffset Start = new(2026, 11, 5, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public void TryEnqueue_SameSessionTwice_HoldsOneEntry()
    {
        var clock = new FakeTimeProvider(Start);
        var pending = Create(clock, NullLoggerFactory.Instance);
        var principal = Principal(Start.AddHours(8));

        Assert.True(pending.TryEnqueue(principal, new HeldAccessToken()));
        Assert.True(pending.TryEnqueue(principal, new HeldAccessToken()));

        Assert.Single(pending.TakeDue(clock.GetUtcNow()));
    }

    [Fact]
    public void RetryQueue_Full_DropsNewAndLogsCountOnly()
    {
        var clock = new FakeTimeProvider(Start);
        var logs = new CapturingLoggerProvider();
        using var loggers = LoggerFactory.Create(builder => builder.AddProvider(logs));
        var pending = Create(clock, loggers);
        var expiresAt = Start.AddHours(8);
        for (var index = 0; index < PendingSharedRevocations.Capacity; index++)
        {
            Assert.True(pending.TryEnqueue(Principal(expiresAt), new HeldAccessToken()));
        }

        var overflowSessionId = Guid.NewGuid().ToString("N");
        Assert.False(pending.TryEnqueue(Principal(expiresAt, overflowSessionId), new HeldAccessToken()));

        Assert.Equal(PendingSharedRevocations.Capacity, pending.TakeDue(clock.GetUtcNow()).Count);
        Assert.Contains(PendingSharedRevocations.Capacity.ToString(CultureInfo.InvariantCulture), logs.AllText, StringComparison.Ordinal);
        Assert.DoesNotContain(overflowSessionId, logs.AllText, StringComparison.Ordinal);
    }

    [Fact]
    public void TakeDue_EntryPastItsSessionExpiry_IsRemovedAndNotReturned()
    {
        var clock = new FakeTimeProvider(Start);
        var pending = Create(clock, NullLoggerFactory.Instance);
        pending.TryEnqueue(Principal(Start.AddMinutes(1)), new HeldAccessToken());
        clock.Advance(TimeSpan.FromMinutes(2));

        Assert.Empty(pending.TakeDue(clock.GetUtcNow()));
    }

    private static PendingSharedRevocations Create(TimeProvider clock, ILoggerFactory loggers) =>
        new(clock, loggers.CreateLogger<PendingSharedRevocations>());


    private static ClaimsPrincipal Principal(DateTimeOffset expiresAt, string? sessionId = null) => new(new ClaimsIdentity(
        [
            new Claim(SessionClaims.SessionId, sessionId ?? Guid.NewGuid().ToString("N")),
            new Claim(SessionClaims.ExpiresAt, expiresAt.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture)),
        ],
        "Test"));
}
