// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Globalization;
using System.Net.Http.Json;
using System.Net;
using SharpVault.Domain.Audit;
using SharpVault.Dtos.Audit;
using SharpVault.Dtos.Sharing;
using SharpVault.IntegrationTests.ApiTests.Sharing;
using SharpVault.IntegrationTests.Authentication;
using SharpVault.IntegrationTests.Factories;
using SharpVault.Infrastructure.Storage;

using SharpVault.IntegrationTests.Vault;

namespace SharpVault.IntegrationTests.ApiTests.Audit;

[Collection(nameof(StorageTestGroup))]
public sealed class AuditSearchTests(ApiTestFactory factory) : SharingFunctionalTestBase(factory)
{
    private const int SearchesPerMinute = 2;
    private const int SearchStorageCallBudget = 4;
    private const int PageSize = 5;
    private const int MaxPages = 50;
    private const int NameChunkSize = 14;

    [Fact]
    [Trait("Category", "Security")]
    public async Task AuditSearch_UserFilter_MatchesActorTargetOwnerRecipient()
    {
        var subject = Guid.NewGuid();
        var stranger = Guid.NewGuid();
        var at = AuditApi.WindowStartInstant.AddDays(40);
        var asActor = AuditApi.Entry(AuditEventType.SecretValueRevealed, at, subject);
        var asTarget = AuditApi.Entry(AuditEventType.UserLocked, at, stranger);
        asTarget.TargetId = subject.ToString("D", CultureInfo.InvariantCulture);
        var asOwner = AuditApi.Entry(AuditEventType.SecretShared, at, stranger);
        asOwner.OwnerId = subject;
        var asRecipient = AuditApi.Entry(AuditEventType.SecretShared, at, stranger);
        asRecipient.RecipientId = subject;
        var unrelated = AuditApi.Entry(AuditEventType.SecretCreated, at, stranger);
        await AuditApi.AppendAsync(Factory, [asActor, asTarget, asOwner, asRecipient, unrelated], Token);

        using var client = ClientFor(TestUsers.Admin);
        var page = await AuditApi.SearchPageAsync(client, AuditApi.Query(AuditApi.WindowStart, AuditApi.WindowEnd, subject.ToString("D")), Token);

        Assert.Equal(4, page.Items.Count);
        Assert.DoesNotContain(page.Items, item => item.EventType == AuditEventTypeDto.SecretCreated);
    }

    [Fact]
    [Trait("Category", "Security")]
    public async Task AuditSearch_EventTypeAndDateFilters_ReturnOnlyMatches()
    {
        var lastDayEvening = new DateTimeOffset(AuditApi.WindowEnd.ToDateTime(new TimeOnly(23, 59)), TimeSpan.Zero);
        var included = AuditApi.Entry(AuditEventType.SecretValueRevealed, AuditApi.WindowStartInstant);
        var includedLate = AuditApi.Entry(AuditEventType.SecretValueRevealed, lastDayEvening);
        var excludedAtEnd = AuditApi.Entry(AuditEventType.SecretValueRevealed, AuditApi.WindowStartInstant.AddDays(91));
        var excludedBefore = AuditApi.Entry(AuditEventType.SecretValueRevealed, AuditApi.WindowStartInstant.AddTicks(-1));
        var otherType = AuditApi.Entry(AuditEventType.SecretCreated, AuditApi.WindowStartInstant.AddDays(10));
        await AuditApi.AppendAsync(Factory, [included, includedLate, excludedAtEnd, excludedBefore, otherType], Token);

        using var client = ClientFor(TestUsers.Admin);
        var items = new List<AuditEntryDto>();
        var token = (string?)null;
        for (var page = 0; page < MaxPages; page++)
        {
            var result = await AuditApi.SearchPageAsync(
                client,
                AuditApi.Query(AuditApi.WindowStart, AuditApi.WindowEnd, eventTypes: nameof(AuditEventType.SecretValueRevealed), token: token),
                Token);
            items.AddRange(result.Items);
            token = result.ContinuationToken;
            if (token is null)
            {
                break;
            }
        }

        Assert.Null(token);
        Assert.Equal(2, items.Count);
        Assert.All(items, item => Assert.Equal(AuditEventTypeDto.SecretValueRevealed, item.EventType));
        Assert.Contains(items, item => item.OccurredAt == AuditApi.WindowStartInstant);
        Assert.Contains(items, item => item.OccurredAt == lastDayEvening);
    }

    [Fact]
    [Trait("Category", "Security")]
    public async Task AuditSearch_PagesAcrossMonths_NoGapsNoDuplicates()
    {
        var seeded = new List<AuditEntry>();
        for (var month = 2; month <= 4; month++)
        {
            for (var index = 0; index < 7; index++)
            {
                seeded.Add(AuditApi.Entry(AuditEventType.SecretCreated, new DateTimeOffset(2023, month, 5, 0, index, 0, TimeSpan.Zero)));
            }
        }

        await AuditApi.AppendAsync(Factory, seeded, Token);
        using var client = ClientFor(TestUsers.Admin);
        var collected = new List<DateTimeOffset>();
        var token = (string?)null;
        for (var page = 0; page < MaxPages; page++)
        {
            var result = await AuditApi.SearchPageAsync(client, AuditApi.Query(AuditApi.WindowStart, AuditApi.WindowEnd, pageSize: PageSize, token: token), Token);
            collected.AddRange(result.Items.Select(item => item.OccurredAt));
            token = result.ContinuationToken;
            if (token is null)
            {
                break;
            }
        }

        Assert.Null(token);
        Assert.Equal(seeded.Count, collected.Count);
        Assert.Equal(seeded.Count, collected.Distinct().Count());
        Assert.Equal(seeded.Select(entry => entry.OccurredAt).OrderBy(instant => instant), collected.OrderBy(instant => instant));
    }

    [Fact]
    [Trait("Category", "Security")]
    public async Task AuditSearch_RangeOver92Days_Returns400()
    {
        using var client = ClientFor(TestUsers.Admin);

        using var response = await AuditApi.SearchAsync(client, AuditApi.Query(AuditApi.WindowStart, AuditApi.WindowStart.AddDays(200)), Token);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData("2023-05-01", "2023-01-31")]
    [InlineData("2023-1-31", "2023-05-01")]
    [InlineData("", "2023-05-01")]
    [Trait("Category", "Security")]
    public async Task AuditSearch_InvalidDates_Returns400(string from, string to)
    {
        using var client = ClientFor(TestUsers.Admin);

        using var response = await AuditApi.SearchAsync(client, AuditApi.Query(from, to), Token);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    [Trait("Category", "Security")]
    public async Task AuditSearch_CursorMonthOutsideRange_Returns400()
    {
        using var client = ClientFor(TestUsers.Admin);

        using var response = await AuditApi.SearchAsync(client, AuditApi.Query(AuditApi.WindowStart, AuditApi.WindowEnd, token: "m202412"), Token);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    [Trait("Category", "Security")]
    public async Task AuditSearch_GarbageStorageToken_Returns400()
    {
        using var client = ClientFor(TestUsers.Admin);

        using var response = await AuditApi.SearchAsync(client, AuditApi.Query(AuditApi.WindowStart, AuditApi.WindowEnd, token: "m202302tNOT-A-REAL-TOKEN"), Token);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    [Trait("Category", "Security")]
    public async Task AuditSearch_TokenFromOtherMonth_ReturnsOnlyInRangeRows()
    {
        await AuditApi.AppendAsync(Factory, [AuditApi.Entry(AuditEventType.SecretCreated, AuditApi.WindowStartInstant.AddDays(40))], Token);
        using var client = ClientFor(TestUsers.Admin);
        var first = await AuditApi.SearchPageAsync(client, AuditApi.Query(AuditApi.WindowStart, AuditApi.WindowEnd, eventTypes: nameof(AuditEventType.UserLocked)), Token);
        Assert.NotNull(first.ContinuationToken);
        var tampered = "m202304" + first.ContinuationToken[7..];

        using var response = await AuditApi.SearchAsync(client, AuditApi.Query(AuditApi.WindowStart, AuditApi.WindowEnd, eventTypes: nameof(AuditEventType.UserLocked), token: tampered), Token);

        Assert.Contains(response.StatusCode, new[] { HttpStatusCode.OK, HttpStatusCode.BadRequest });
        if (response.StatusCode == HttpStatusCode.OK)
        {
            var page = await response.Content.ReadFromJsonAsync<AuditPageDto>(Token);
            Assert.NotNull(page);
            Assert.All(page.Items, item => Assert.InRange(item.OccurredAt, AuditApi.WindowStartInstant, new DateTimeOffset(AuditApi.WindowEnd.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero)));
        }
    }

    [Fact]
    [Trait("Category", "Security")]
    public async Task AuditSearch_SparseMatches_StopsAfterBudgetWithToken()
    {
        await AuditApi.AppendAsync(Factory, [AuditApi.Entry(AuditEventType.SecretCreated, new DateTimeOffset(2023, 2, 5, 0, 0, 0, TimeSpan.Zero))], Token);
        using var client = ClientFor(TestUsers.Admin);
        var query = AuditApi.Query(AuditApi.WindowStart, AuditApi.WindowEnd, eventTypes: nameof(AuditEventType.UserLocked));
        StorageRequests.Clear();

        var page = await AuditApi.SearchPageAsync(client, query, Token);

        Assert.Empty(page.Items);
        Assert.NotNull(page.ContinuationToken);
        Assert.Equal(SearchStorageCallBudget, AuditApi.QueryCount(StorageRequests.Requests, TableNames.AuditLog));
        AssertNoQueryWithoutPartitionKey();
    }

    [Fact]
    [Trait("Category", "Security")]
    public async Task AuditSearch_OverRateLimit_Returns429()
    {
        await WarmUpAsync(TestUsers.Admin);
        await using var host = Factory.WithWebHostBuilder(builder =>
            builder.UseSetting("VaultRateLimits:AuditSearchesPerMinute", SearchesPerMinute.ToString(CultureInfo.InvariantCulture)));
        using var client = CreateClientFor(host, TestTokens.Create(TestUsers.Admin));
        var query = AuditApi.Query(AuditApi.WindowStart, AuditApi.WindowEnd);

        for (var call = 0; call < SearchesPerMinute; call++)
        {
            using var allowed = await AuditApi.SearchAsync(client, query, Token);
            Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        }

        using var limited = await AuditApi.SearchAsync(client, query, Token);

        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
    }

    [Fact]
    [Trait("Category", "Security")]
    public async Task AuditSearch_AfterCreateRevealShare_ContainsNoNameOrValue()
    {
        await WarmUpAsync(Owner);
        await WarmUpAsync(TestUsers.OtherUser);
        var markers = new PlaintextMarkers();
        var secret = await NewSecretAsync(markers);
        await OwnerRevealValueAsync(secret.Id);
        await ShareSecretAsync(secret.Id, TestUsers.OtherUser, SharePermissionDto.View);
        using var client = ClientFor(TestUsers.Admin);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        using var response = await AuditApi.SearchAsync(client, AuditApi.Query(today.AddDays(-6), today), Token);
        var body = await response.Content.ReadAsStringAsync(Token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        foreach (var marker in new[] { markers.Name, markers.Username, markers.Url, markers.Tag, markers.Value, markers.Notes })
        {
            Assert.DoesNotContain(marker, body, StringComparison.Ordinal);
        }
    }

    [Fact]
    [Trait("Category", "Performance")]
    public async Task AuditSearch_Page_UsesAtMostFourScansPlusNameChunks()
    {
        var seeded = new List<AuditEntry>();
        for (var index = 0; index < 60; index++)
        {
            seeded.Add(AuditApi.Entry(AuditEventType.SecretCreated, new DateTimeOffset(2023, 2 + (index % 3), 5, 0, index, 0, TimeSpan.Zero), Guid.NewGuid()));
        }

        await AuditApi.AppendAsync(Factory, seeded, Token);
        using var client = ClientFor(TestUsers.Admin);
        StorageRequests.Clear();

        var page = await AuditApi.SearchPageAsync(client, AuditApi.Query(AuditApi.WindowStart, AuditApi.WindowEnd, pageSize: 50), Token);

        var distinctActors = page.Items.Select(item => item.ActorId).Distinct().Count();
        Assert.Equal(50, page.Items.Count);
        Assert.True(AuditApi.QueryCount(StorageRequests.Requests, TableNames.AuditLog) <= SearchStorageCallBudget);
        Assert.True(AuditApi.QueryCount(StorageRequests.Requests, TableNames.Users) <= (distinctActors + NameChunkSize - 1) / NameChunkSize);
        AssertNoQueryWithoutPartitionKey();
    }
}
