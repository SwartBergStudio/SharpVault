// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

extern alias WebApp;

using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Security.Claims;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using SharpVault.UI.Shared.Services.Auth;
using SharpVault.UnitTests.Support;
using WebApp::SharpVault.Web.Security;

namespace SharpVault.UnitTests.Web;

[Trait("Category", "Security")]
public sealed class SharedRevocationRetryServiceTests
{
    private static readonly DateTimeOffset Start = new(2026, 11, 5, 8, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(10);
    private static readonly TimeSpan StopLimit = TimeSpan.FromSeconds(5);
    private static readonly string[] HeldTwice = ["held-token", "held-token"];
    private static readonly string[] HeldThenFresh = ["held-token", "fresh-token"];

    [Fact]
    public async Task RetryQueue_StopsAfterTenAttemptsOrAtExpiry()
    {
        var clock = new ObservedClock(Start);
        var attempts = 0;
        var shared = Substitute.For<ISharedSessionClient>();
        shared.RevokeAsync(Arg.Any<ClaimsPrincipal>(), Arg.Any<HeldAccessToken>(), Arg.Any<CancellationToken>())
            .Returns<Task<SharedRevokeOutcome>>(_ =>
            {
                Interlocked.Increment(ref attempts);
                return Task.FromResult(SharedRevokeOutcome.Failed);
            });
        await using var harness = Create(clock, shared);
        harness.Pending.TryEnqueue(Principal(Start.AddHours(8)), new HeldAccessToken { Value = "token" });
        await harness.Service.StartAsync(Xunit.TestContext.Current.CancellationToken);

        for (var attempt = 1; attempt <= PendingSharedRevocations.MaxAttempts; attempt++)
        {
            var expected = attempt;
            await TickAsync(harness, () => Volatile.Read(ref attempts) == expected);
        }

        await harness.Service.StopAsync(Xunit.TestContext.Current.CancellationToken);
        Assert.Equal(PendingSharedRevocations.MaxAttempts, Volatile.Read(ref attempts));
        Assert.Empty(harness.Pending.TakeDue(clock.GetUtcNow().AddMinutes(10)));
    }

    [Fact]
    public async Task Retry_TokenProviderNowSignInRequired_SendsTheHeldTokenAndSucceeds()
    {
        var clock = new ObservedClock(Start);
        var tokens = Substitute.For<IApiAccessTokenProvider>();
        tokens.GetAccessTokenAsync(Arg.Any<ClaimsPrincipal>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(ApiAccessToken.Bearer("held-token")), Task.FromResult(ApiAccessToken.SignInRequired));
        var handler = new SequenceHandler(HttpStatusCode.ServiceUnavailable, HttpStatusCode.OK);
        var client = Client(handler, tokens);
        await using var harness = Create(clock, client);
        var principal = Principal(Start.AddHours(8));

        var outcome = await harness.Pending.RevokeOrQueueAsync(client, principal, Xunit.TestContext.Current.CancellationToken);

        Assert.Equal(SharedRevokeOutcome.Failed, outcome);
        Assert.Single(harness.Pending.TakeDue(clock.GetUtcNow()));
        await harness.Service.StartAsync(Xunit.TestContext.Current.CancellationToken);
        await TickAsync(harness, () => handler.Authorizations.Count == 2);
        await harness.Service.StopAsync(Xunit.TestContext.Current.CancellationToken);
        Assert.Equal(HeldTwice, handler.Authorizations);
        Assert.Empty(harness.Pending.TakeDue(clock.GetUtcNow().AddMinutes(10)));
    }

    [Fact]
    public async Task Retry_FreshTokenAvailable_SendsTheFreshTokenNotTheHeldOne()
    {
        var clock = new ObservedClock(Start);
        var tokens = Substitute.For<IApiAccessTokenProvider>();
        tokens.GetAccessTokenAsync(Arg.Any<ClaimsPrincipal>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(ApiAccessToken.Bearer("held-token")), Task.FromResult(ApiAccessToken.Bearer("fresh-token")));
        var handler = new SequenceHandler(HttpStatusCode.ServiceUnavailable, HttpStatusCode.OK);
        var client = Client(handler, tokens);
        await using var harness = Create(clock, client);

        await harness.Pending.RevokeOrQueueAsync(client, Principal(Start.AddHours(8)), Xunit.TestContext.Current.CancellationToken);
        await harness.Service.StartAsync(Xunit.TestContext.Current.CancellationToken);
        await TickAsync(harness, () => handler.Authorizations.Count == 2);
        await harness.Service.StopAsync(Xunit.TestContext.Current.CancellationToken);

        Assert.Equal(HeldThenFresh, handler.Authorizations);
    }

    [Fact]
    public async Task RevokeOrQueue_NoTokenEverAvailable_IsFailedSendsNothingAndQueues()
    {
        var clock = new ObservedClock(Start);
        var tokens = Substitute.For<IApiAccessTokenProvider>();
        tokens.GetAccessTokenAsync(Arg.Any<ClaimsPrincipal>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new ApiAccessToken(ApiAccessTokenKind.None, null)));
        var handler = new SequenceHandler(HttpStatusCode.OK);
        var client = Client(handler, tokens);
        await using var harness = Create(clock, client);

        var outcome = await harness.Pending.RevokeOrQueueAsync(client, Principal(Start.AddHours(8)), Xunit.TestContext.Current.CancellationToken);

        Assert.Equal(SharedRevokeOutcome.Failed, outcome);
        Assert.Empty(handler.Authorizations);
        Assert.Single(harness.Pending.TakeDue(clock.GetUtcNow()));
    }

    [Fact]
    public async Task RetryQueue_OneHangingEntry_DoesNotDelayAnother()
    {
        var clock = new ObservedClock(Start);
        var hangingSessionId = Guid.NewGuid().ToString("N");
        var quickSessionId = Guid.NewGuid().ToString("N");
        var hangingCalls = 0;
        var quickCalls = 0;
        var shared = Substitute.For<ISharedSessionClient>();
        shared.RevokeAsync(Arg.Is<ClaimsPrincipal>(principal => SessionIdOf(principal) == hangingSessionId), Arg.Any<HeldAccessToken>(), Arg.Any<CancellationToken>())
            .Returns<Task<SharedRevokeOutcome>>(call =>
            {
                Interlocked.Increment(ref hangingCalls);
                return HangUntilCancelled(call.Arg<CancellationToken>());
            });
        shared.RevokeAsync(Arg.Is<ClaimsPrincipal>(principal => SessionIdOf(principal) == quickSessionId), Arg.Any<HeldAccessToken>(), Arg.Any<CancellationToken>())
            .Returns<Task<SharedRevokeOutcome>>(_ =>
            {
                Interlocked.Increment(ref quickCalls);
                return Task.FromResult(SharedRevokeOutcome.Revoked);
            });
        await using var harness = Create(clock, shared);
        harness.Pending.TryEnqueue(Principal(Start.AddHours(8), hangingSessionId), new HeldAccessToken());
        harness.Pending.TryEnqueue(Principal(Start.AddHours(8), quickSessionId), new HeldAccessToken());
        await harness.Service.StartAsync(Xunit.TestContext.Current.CancellationToken);

        await TickAsync(harness, () => Volatile.Read(ref quickCalls) == 1 && Volatile.Read(ref hangingCalls) == 1);

        await harness.Service.StopAsync(Xunit.TestContext.Current.CancellationToken);
        Assert.Equal(1, Volatile.Read(ref quickCalls));
    }

    [Fact]
    public async Task RetryQueue_StopsPromptly_WhileACallHangs()
    {
        var clock = new ObservedClock(Start);
        var hangingCalls = 0;
        var shared = Substitute.For<ISharedSessionClient>();
        shared.RevokeAsync(Arg.Any<ClaimsPrincipal>(), Arg.Any<HeldAccessToken>(), Arg.Any<CancellationToken>())
            .Returns<Task<SharedRevokeOutcome>>(call =>
            {
                Interlocked.Increment(ref hangingCalls);
                return HangUntilCancelled(call.Arg<CancellationToken>());
            });
        await using var harness = Create(clock, shared);
        harness.Pending.TryEnqueue(Principal(Start.AddHours(8)), new HeldAccessToken());
        await harness.Service.StartAsync(Xunit.TestContext.Current.CancellationToken);
        await TickAsync(harness, () => Volatile.Read(ref hangingCalls) == 1);

        var stopwatch = Stopwatch.StartNew();
        await harness.Service.StopAsync(Xunit.TestContext.Current.CancellationToken);
        stopwatch.Stop();

        Assert.True(stopwatch.Elapsed < StopLimit, $"Stopping took {stopwatch.Elapsed.TotalSeconds:F1} s while a call hung.");
    }

    [Fact]
    public async Task RetryQueue_Logs_HoldNoSessionIdOrToken()
    {
        var clock = new ObservedClock(Start);
        var sessionId = Guid.NewGuid().ToString("N");
        var token = "bearer-" + Guid.NewGuid().ToString("N");
        var calls = 0;
        var shared = Substitute.For<ISharedSessionClient>();
        shared.RevokeAsync(Arg.Any<ClaimsPrincipal>(), Arg.Any<HeldAccessToken>(), Arg.Any<CancellationToken>())
            .Returns<Task<SharedRevokeOutcome>>(_ =>
            {
                Interlocked.Increment(ref calls);
                throw new InvalidOperationException($"Failed for {sessionId} with {token}.");
            });
        await using var harness = Create(clock, shared);
        harness.Pending.TryEnqueue(Principal(Start.AddHours(8), sessionId), new HeldAccessToken { Value = token });
        await harness.Service.StartAsync(Xunit.TestContext.Current.CancellationToken);

        await TickAsync(harness, () => harness.Logs.AllText.Contains("InvalidOperationException", StringComparison.Ordinal));
        await TickAsync(harness, () => Volatile.Read(ref calls) == 2);

        await harness.Service.StopAsync(Xunit.TestContext.Current.CancellationToken);
        Assert.DoesNotContain(sessionId, harness.Logs.AllText, StringComparison.Ordinal);
        Assert.DoesNotContain(token, harness.Logs.AllText, StringComparison.Ordinal);
    }

    private static Harness Create(ObservedClock clock, ISharedSessionClient shared)
    {
        var logs = new CapturingLoggerProvider();
        var loggers = LoggerFactory.Create(builder => builder.SetMinimumLevel(LogLevel.Debug).AddProvider(logs));
        var services = new ServiceCollection();
        services.AddScoped(_ => shared);
        var provider = services.BuildServiceProvider();
        var pending = new PendingSharedRevocations(clock, loggers.CreateLogger<PendingSharedRevocations>());
        var service = new SharedRevocationRetryService(
            pending,
            provider.GetRequiredService<IServiceScopeFactory>(),
            clock,
            loggers.CreateLogger<SharedRevocationRetryService>());
        return new Harness(clock, pending, service, provider, loggers, logs);
    }

    private static ApiSharedSessionClient Client(HttpMessageHandler handler, IApiAccessTokenProvider tokens) =>
        new(new HttpClient(handler) { BaseAddress = new Uri("https://api.example.test/") }, tokens, NullLogger<ApiSharedSessionClient>.Instance);

    private static async Task TickAsync(Harness harness, Func<bool> done)
    {
        var deadline = DateTimeOffset.UtcNow + Patience;
        while (!harness.Clock.TimerCreated)
        {
            if (DateTimeOffset.UtcNow >= deadline)
            {
                Assert.Fail($"The retry timer was never created. Logs: {harness.Logs.AllText}");
            }

            await Task.Delay(PollInterval, Xunit.TestContext.Current.CancellationToken);
        }

        harness.Clock.Advance(PendingSharedRevocations.RetryPeriod);
        while (!done())
        {
            if (DateTimeOffset.UtcNow >= deadline)
            {
                Assert.Fail($"The retry service did not reach the expected state in time. Logs: {harness.Logs.AllText}");
            }

            await Task.Delay(PollInterval, Xunit.TestContext.Current.CancellationToken);
        }
    }

    private static async Task<SharedRevokeOutcome> HangUntilCancelled(CancellationToken cancellationToken)
    {
        await Task.Delay(Timeout.Infinite, cancellationToken);
        return SharedRevokeOutcome.Failed;
    }

    private static string SessionIdOf(ClaimsPrincipal principal) => principal.FindFirst(SessionClaims.SessionId)!.Value;

    private static ClaimsPrincipal Principal(DateTimeOffset expiresAt, string? sessionId = null) => new(new ClaimsIdentity(
        [
            new Claim(SessionClaims.SessionId, sessionId ?? Guid.NewGuid().ToString("N")),
            new Claim(SessionClaims.ExpiresAt, expiresAt.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture)),
        ],
        "Test"));

    private sealed record Harness(
        ObservedClock Clock,
        PendingSharedRevocations Pending,
        SharedRevocationRetryService Service,
        ServiceProvider Provider,
        ILoggerFactory Loggers,
        CapturingLoggerProvider Logs) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            await Service.StopAsync(CancellationToken.None);
            await Provider.DisposeAsync();
            Loggers.Dispose();
        }
    }

    private sealed class SequenceHandler(params HttpStatusCode[] statuses) : HttpMessageHandler
    {
        private readonly Queue<HttpStatusCode> _statuses = new(statuses);
        private readonly List<string?> _authorizations = [];
        private readonly Lock _gate = new();

        public IReadOnlyList<string?> Authorizations
        {
            get
            {
                lock (_gate)
                {
                    return [.. _authorizations];
                }
            }
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            lock (_gate)
            {
                _authorizations.Add(request.Headers.Authorization?.Parameter);
                var status = _statuses.Count > 1 ? _statuses.Dequeue() : _statuses.Peek();
                return Task.FromResult(new HttpResponseMessage(status));
            }
        }
    }
}
