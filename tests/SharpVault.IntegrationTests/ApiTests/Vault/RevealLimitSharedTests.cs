// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using Azure;
using Azure.Data.Tables;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using SharpVault.Api.RateLimiting;
using SharpVault.Application.Common.Interfaces;
using SharpVault.Domain.Audit;
using SharpVault.Dtos;
using SharpVault.Dtos.Sharing;
using SharpVault.Dtos.Vault;
using SharpVault.Infrastructure.Storage;
using SharpVault.IntegrationTests.Authentication;
using SharpVault.IntegrationTests.Encryption;
using SharpVault.IntegrationTests.Factories;
using SharpVault.IntegrationTests.Storage;
using SharpVault.IntegrationTests.Support;
using SharpVault.IntegrationTests.Support.Diagnostics;
using SharpVault.IntegrationTests.Vault;

namespace SharpVault.IntegrationTests.ApiTests.Vault;

[Collection(nameof(StorageTestGroup))]
[Trait("Category", "Security")]
public sealed class RevealLimitSharedTests(ApiTestFactory factory) : VaultSecurityTestBase(factory)
{
    private const string CounterStoreFailureLog = "Shared reveal limit check failed";
    private const int ClockSecondsIntoMinute = 20;
    private const int SecondsPerMinute = 60;
    private const int ParallelReveals = 20;
    private const int ParallelRevealLimit = 30;
    private const int MinimumRetryAfterSeconds = 1;

    private static readonly TimeSpan OneMinute = TimeSpan.FromMinutes(1);

    private static readonly CallerKind[] RefusedCallers =
    [
        CallerKind.Anonymous,
        CallerKind.AlgNoneToken,
        CallerKind.UnknownKeyToken,
        CallerKind.OtherTenantUser,
        CallerKind.Guest,
        CallerKind.AuthenticatedWithoutRole,
        CallerKind.LockedUser,
        CallerKind.LockedAdmin,
    ];

    public static TheoryData<CallerKind, string> RefusedCallerRows()
    {
        var rows = new TheoryData<CallerKind, string>();
        foreach (var caller in RefusedCallers)
        {
            rows.Add(caller, "RevealSecret");
            rows.Add(caller, "RevealVersion");
        }

        return rows;
    }

    [Fact]
    public async Task Reveal_TwoHosts_SharedLimitHoldsAcrossHosts()
    {
        var time = NewClock();
        await using var first = SharedHost(3, time);
        await using var second = SharedHost(3, time);
        var secret = await CreateSecretAsync(ApiOn(first, TestUsers.User), new PlaintextMarkers());
        var onFirst = ApiOn(first, TestUsers.User);
        var onSecond = ApiOn(second, TestUsers.User);

        Assert.Equal(HttpStatusCode.OK, (await onFirst.RevealSecretAsync(secret.Id, ViewValue)).Response.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await onFirst.RevealSecretAsync(secret.Id, ViewValue)).Response.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await onSecond.RevealSecretAsync(secret.Id, ViewValue)).Response.StatusCode);

        var fourthOnSecond = (await onSecond.RevealSecretAsync(secret.Id, ViewValue)).Response;
        var fourthOnFirst = (await onFirst.RevealSecretAsync(secret.Id, ViewValue)).Response;

        AssertLimited(fourthOnSecond, "40");
        AssertLimited(fourthOnFirst, "40");
        Assert.Equal(3, await CounterCountAsync(TestUsers.User.ObjectId, time));
    }

    [Fact]
    public async Task RevealSharedSecret_TwoHosts_SharedLimitHoldsAcrossHosts()
    {
        var time = NewClock();
        await using var first = SharedHost(1, time);
        await using var second = SharedHost(1, time);
        var secret = await CreateSecretAsync(ApiOn(first, TestUsers.User), new PlaintextMarkers());
        var grant = new CreateShareGrantRequestDto { RecipientId = TestUsers.ShareViewer.ObjectId, Permission = SharePermissionDto.View };
        using var owner = CreateClientFor(first, TestTokens.Create(TestUsers.User));
        using var recipientOnFirst = CreateClientFor(first, TestTokens.Create(TestUsers.ShareViewer));
        using var recipientOnSecond = CreateClientFor(second, TestTokens.Create(TestUsers.ShareViewer));
        Assert.Equal(HttpStatusCode.Created, (await new SharingTestApi(owner).CreateSecretGrantAsync(TestUsers.User.ObjectId, secret.Id, grant)).Response.StatusCode);

        var allowed = (await new SharingTestApi(recipientOnFirst).RevealSharedSecretAsync(TestUsers.User.ObjectId, secret.Id, ViewValue)).Response;
        var limited = (await new SharingTestApi(recipientOnSecond).RevealSharedSecretAsync(TestUsers.User.ObjectId, secret.Id, ViewValue)).Response;

        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        AssertLimited(limited, "40");
    }

    [Fact]
    public async Task Reveal_TwoHostsSharedRevealsOff_EachHostAllowsItsOwnLimit()
    {
        var time = NewClock();
        await using var first = SharedHost(3, time, shared: false);
        await using var second = SharedHost(3, time, shared: false);
        var secret = await CreateSecretAsync(ApiOn(first, TestUsers.User), new PlaintextMarkers());
        var onFirst = ApiOn(first, TestUsers.User);
        var onSecond = ApiOn(second, TestUsers.User);
        ResetCounters();

        for (var reveal = 0; reveal < 3; reveal++)
        {
            Assert.Equal(HttpStatusCode.OK, (await onFirst.RevealSecretAsync(secret.Id, ViewValue)).Response.StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await onSecond.RevealSecretAsync(secret.Id, ViewValue)).Response.StatusCode);
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, (await onFirst.RevealSecretAsync(secret.Id, ViewValue)).Response.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await onSecond.RevealSecretAsync(secret.Id, ViewValue)).Response.StatusCode);
        Assert.Empty(CounterRequests());
    }

    [Fact]
    public async Task Reveal_OtherUserExhaustedTheirQuota_CallerStillReveals()
    {
        var time = NewClock();
        await using var host = SharedHost(2, time);
        var owner = ApiOn(host, TestUsers.User);
        var other = ApiOn(host, TestUsers.OtherUser);
        var ownerSecret = await CreateSecretAsync(owner, new PlaintextMarkers());
        var otherSecret = await CreateSecretAsync(other, new PlaintextMarkers());
        await other.RevealSecretAsync(otherSecret.Id, ViewValue);
        await other.RevealSecretAsync(otherSecret.Id, ViewValue);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await other.RevealSecretAsync(otherSecret.Id, ViewValue)).Response.StatusCode);

        var ownerReveal = await owner.RevealSecretAsync(ownerSecret.Id, ViewValue);

        Assert.Equal(HttpStatusCode.OK, ownerReveal.Response.StatusCode);
        Assert.Equal(1, await CounterCountAsync(TestUsers.User.ObjectId, time));
    }

    [Theory]
    [MemberData(nameof(RefusedCallerRows))]
    public async Task Reveal_RefusedCaller_WritesNoCounterRow(CallerKind caller, string route)
    {
        var scenario = await VaultScenario.ArrangeAsync(ApiFor(TestUsers.User));
        using var client = await ArrangeCallerAsync(caller);
        var api = new VaultTestApi(client);
        ResetCounters();

        var response = route == "RevealSecret"
            ? (await api.RevealSecretAsync(scenario.SecretS, ViewValue)).Response
            : (await api.RevealVersionAsync(scenario.SecretS, scenario.VersionV, new RevealVersionRequestDto { Intent = RevealIntentDto.View })).Response;

        Assert.True(response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden, $"Unexpected status {response.StatusCode}.");
        Assert.Empty(CounterRequests());
    }

    [Fact]
    public async Task Reveal_CounterStoreThrows_Returns503WithNoValueAndNoRevealAudit()
    {
        var markers = new PlaintextMarkers();
        var healthy = ApiOn(Factory, TestUsers.User);
        var secret = await CreateSecretAsync(healthy, markers);
        await using var broken = Factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IRevealQuotaStore>();
            services.AddSingleton<IRevealQuotaStore>(new ThrowingRevealQuotaStore());
        }));
        using var metrics = new RevealLimitMetrics();
        ResetCounters();
        Logs.Clear();
        var failuresBefore = metrics.StoreFailures;
        var rejectionsBefore = metrics.Rejections;

        var response = (await ApiOn(broken, TestUsers.User).RevealSecretAsync(secret.Id, ViewValue)).Response;

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        var text = await BodyOfAsync(response);
        markers.AssertAbsentFrom(text);
        Assert.DoesNotContain("storage secret detail", text, StringComparison.Ordinal);
        Assert.DoesNotContain(secret.Id.ToString("D"), text, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(0, broken.Services.GetRequiredService<CountingKeyWrapProvider>().Unwraps);
        Assert.Empty(await VaultAuditRowsAsync(AuditEventType.SecretValueRevealed));
        Assert.Equal(1, metrics.StoreFailures - failuresBefore);
        Assert.Equal(0, metrics.Rejections - rejectionsBefore);
        var entry = Assert.Single(Logs.Entries, candidate => candidate.Message.Contains(CounterStoreFailureLog, StringComparison.Ordinal));
        Assert.Equal(LogLevel.Warning, entry.Level);
        Assert.Contains(nameof(RequestFailedException), entry.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("storage secret detail", entry.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Reveal_LimitPlusOneInOneMinute_Returns429WithRetryAfter()
    {
        await using var host = SharedHost(3, NewClock());
        var api = ApiOn(host, TestUsers.User);
        var secret = await CreateSecretAsync(api, new PlaintextMarkers());
        for (var reveal = 0; reveal < 3; reveal++)
        {
            Assert.Equal(HttpStatusCode.OK, (await api.RevealSecretAsync(secret.Id, ViewValue)).Response.StatusCode);
        }

        var limited = (await api.RevealSecretAsync(secret.Id, ViewValue)).Response;

        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        var retryAfter = Assert.Single(limited.Headers.GetValues("Retry-After"));
        Assert.InRange(int.Parse(retryAfter, CultureInfo.InvariantCulture), MinimumRetryAfterSeconds, SecondsPerMinute);
    }

    [Fact]
    public async Task Reveal_NextMinute_AllowedAgain()
    {
        var time = NewClock();
        await using var first = SharedHost(2, time);
        await using var second = SharedHost(2, time);
        var secret = await CreateSecretAsync(ApiOn(first, TestUsers.User), new PlaintextMarkers());
        await ApiOn(first, TestUsers.User).RevealSecretAsync(secret.Id, ViewValue);
        await ApiOn(second, TestUsers.User).RevealSecretAsync(secret.Id, ViewValue);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await ApiOn(first, TestUsers.User).RevealSecretAsync(secret.Id, ViewValue)).Response.StatusCode);

        time.Advance(OneMinute);
        await using var fresh = SharedHost(2, time);
        var freshApi = ApiOn(fresh, TestUsers.User);

        Assert.Equal(HttpStatusCode.OK, (await freshApi.RevealSecretAsync(secret.Id, ViewValue)).Response.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await freshApi.RevealSecretAsync(secret.Id, ViewValue)).Response.StatusCode);
        Assert.Equal(2, await CounterCountAsync(TestUsers.User.ObjectId, time));
    }

    [Fact]
    public async Task Reveal_SharedRejection_CountsRejectionOnce()
    {
        var time = NewClock();
        await using var first = SharedHost(1, time);
        await using var second = SharedHost(1, time);
        var secret = await CreateSecretAsync(ApiOn(first, TestUsers.User), new PlaintextMarkers());
        await ApiOn(first, TestUsers.User).RevealSecretAsync(secret.Id, ViewValue);
        using var metrics = new RevealLimitMetrics();
        var rejectionsBefore = metrics.Rejections;
        var failuresBefore = metrics.StoreFailures;

        var sharedRejection = (await ApiOn(second, TestUsers.User).RevealSecretAsync(secret.Id, ViewValue)).Response;
        var perHostRejection = (await ApiOn(second, TestUsers.User).RevealSecretAsync(secret.Id, ViewValue)).Response;

        AssertLimited(sharedRejection, "40");
        AssertLimited(perHostRejection, null);
        Assert.Equal(1, metrics.Rejections - rejectionsBefore);
        Assert.Equal(0, metrics.StoreFailures - failuresBefore);
    }

    [Fact]
    public async Task Reveal_ManyParallelBelowLimit_AllSucceedOnOneHost()
    {
        var time = NewClock();
        await using var host = SharedHost(ParallelRevealLimit, time);
        var api = ApiOn(host, TestUsers.User);
        var secret = await CreateSecretAsync(api, new PlaintextMarkers());

        var responses = await Task.WhenAll(Enumerable.Range(0, ParallelReveals).Select(_ => api.RevealSecretAsync(secret.Id, ViewValue)));

        Assert.All(responses, result => Assert.Equal(HttpStatusCode.OK, result.Response.StatusCode));
        Assert.Equal(ParallelReveals, await CounterCountAsync(TestUsers.User.ObjectId, time));
    }

    [Fact]
    public async Task Reveal_ManyParallelBelowLimit_AllSucceedAcrossTwoHosts()
    {
        var time = NewClock();
        await using var first = SharedHost(ParallelRevealLimit, time);
        await using var second = SharedHost(ParallelRevealLimit, time);
        var onFirst = ApiOn(first, TestUsers.User);
        var onSecond = ApiOn(second, TestUsers.User);
        var secret = await CreateSecretAsync(onFirst, new PlaintextMarkers());

        var calls = Enumerable.Range(0, ParallelReveals).Select(index => (index % 2 == 0 ? onFirst : onSecond).RevealSecretAsync(secret.Id, ViewValue));
        var responses = await Task.WhenAll(calls);

        Assert.All(responses, result => Assert.Equal(HttpStatusCode.OK, result.Response.StatusCode));
        Assert.Equal(ParallelReveals, await CounterCountAsync(TestUsers.User.ObjectId, time));
    }

    [Fact]
    public async Task Reveal_UserCounterHangs_OtherUserStillReveals()
    {
        var gate = new GatedRevealQuotaStore(new TableServiceClient(Factory.AzuriteConnectionString), TestUsers.User.ObjectId);
        await using var host = Factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IRevealQuotaStore>();
            services.AddSingleton<IRevealQuotaStore>(gate);
        }));
        var owner = ApiOn(host, TestUsers.User);
        var other = ApiOn(host, TestUsers.OtherUser);
        var ownerSecret = await CreateSecretAsync(owner, new PlaintextMarkers());
        var otherSecret = await CreateSecretAsync(other, new PlaintextMarkers());

        var hung = owner.RevealSecretAsync(ownerSecret.Id, ViewValue);
        await gate.Entered.WaitAsync(TimeSpan.FromSeconds(10), Token);
        var otherReveal = await other.RevealSecretAsync(otherSecret.Id, ViewValue);
        var stillHung = !hung.IsCompleted;
        gate.Release();
        var ownerReveal = await hung;

        Assert.Equal(HttpStatusCode.OK, otherReveal.Response.StatusCode);
        Assert.True(stillHung);
        Assert.Equal(HttpStatusCode.OK, ownerReveal.Response.StatusCode);
    }

    [Fact]
    public async Task Reveal_CallerCancelsWhileWaitingForTurn_NoServerErrorAndNextRequestGetsItsTurn()
    {
        var gate = new GatedRevealQuotaStore(new TableServiceClient(Factory.AzuriteConnectionString), TestUsers.User.ObjectId);
        await using var host = Factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IRevealQuotaStore>();
            services.AddSingleton<IRevealQuotaStore>(gate);
        }));
        var api = ApiOn(host, TestUsers.User);
        var secret = await CreateSecretAsync(api, new PlaintextMarkers());
        using var metrics = new RevealLimitMetrics();
        Logs.Clear();
        var failuresBefore = metrics.StoreFailures;
        var rejectionsBefore = metrics.Rejections;

        var held = api.RevealSecretAsync(secret.Id, ViewValue);
        await gate.Entered.WaitAsync(TimeSpan.FromSeconds(10), Token);
        using var cancellation = new CancellationTokenSource();
        var waiting = api.Client.SendAsync(
            new HttpRequestMessage(HttpMethod.Post, VaultTestApi.Bind(ApiRoutes.VaultSecretReveal, ("secretId", secret.Id)))
            {
                Content = JsonContent.Create(ViewValue, options: VaultTestApi.Json),
            },
            cancellation.Token);
        await Task.Delay(TimeSpan.FromMilliseconds(300), Token);
        await cancellation.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);
        gate.Release();

        var heldReveal = await held;
        var next = await api.RevealSecretAsync(secret.Id, ViewValue);

        Assert.Equal(HttpStatusCode.OK, heldReveal.Response.StatusCode);
        Assert.Equal(HttpStatusCode.OK, next.Response.StatusCode);
        Assert.Equal(2, gate.GatedCalls);
        Assert.Equal(0, metrics.StoreFailures - failuresBefore);
        Assert.Equal(0, metrics.Rejections - rejectionsBefore);
        Assert.DoesNotContain(Logs.Entries, entry => entry.Message.Contains(CounterStoreFailureLog, StringComparison.Ordinal));
    }

    private static FakeTimeProvider NewClock()
    {
        var now = DateTimeOffset.UtcNow;
        return new FakeTimeProvider(new DateTimeOffset(now.Year, now.Month, now.Day, now.Hour, now.Minute, 0, TimeSpan.Zero).AddSeconds(ClockSecondsIntoMinute));
    }

    private static void AssertLimited(HttpResponseMessage response, string? retryAfter)
    {
        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
        if (retryAfter is null)
        {
            return;
        }

        Assert.Equal(retryAfter, response.Headers.GetValues("Retry-After").Single());
    }

    private WebApplicationFactory<Program> SharedHost(int revealsPerMinute, FakeTimeProvider time, bool shared = true) =>
        Factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("VaultRateLimits:RevealsPerMinute", revealsPerMinute.ToString(CultureInfo.InvariantCulture));
            builder.UseSetting("VaultRateLimits:SharedReveals", shared ? "true" : "false");
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(time);
            });
        });

    private IReadOnlyList<RecordedStorageRequest> CounterRequests() =>
        [.. StorageRequests.Requests.Where(request => request.Path.Contains(TableNames.RevealCounters, StringComparison.Ordinal))];

    private async Task<int> CounterCountAsync(Guid userId, FakeTimeProvider time)
    {
        var now = time.GetUtcNow().ToUniversalTime();
        var partition = now.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        var rowKey = $"{userId.ToString("N", CultureInfo.InvariantCulture)}_{now.ToString("HHmm", CultureInfo.InvariantCulture)}";
        var row = await GetTableClient(TableNames.RevealCounters).GetEntityIfExistsAsync<TableEntity>(partition, rowKey, cancellationToken: Token);
        return row.HasValue ? row.Value!.GetInt32("Count") ?? 0 : 0;
    }
}
