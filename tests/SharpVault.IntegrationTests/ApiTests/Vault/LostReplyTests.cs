// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Net;
using System.Text;
using Azure.Core;
using Azure.Core.Pipeline;
using Azure.Data.Tables;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using SharpVault.Application.Common.Interfaces;
using SharpVault.Application.Common.Models;
using SharpVault.Application.Features.Users.Access;
using SharpVault.Domain.Audit;
using SharpVault.Domain.Transfers;
using SharpVault.Domain.Users;
using SharpVault.Dtos;
using SharpVault.Dtos.Sharing;
using SharpVault.Dtos.Users;
using SharpVault.Dtos.Vault;
using SharpVault.Infrastructure.Vaults;
using SharpVault.IntegrationTests.ApiTests.Sharing;
using SharpVault.IntegrationTests.Authentication;
using SharpVault.IntegrationTests.Factories;
using SharpVault.IntegrationTests.Storage;
using SharpVault.IntegrationTests.Support;
using SharpVault.IntegrationTests.Vault;

namespace SharpVault.IntegrationTests.ApiTests.Vault;

[Collection(nameof(StorageTestGroup))]
[Trait("Category", "Security")]
public sealed class LostReplyTests : SharingFunctionalTestBase
{
    private const string NewName = "Renamed";
    private const string OtherWriterColumn = "Touched";
    private const string LockReason = "Left the company, the account ends today";

    private static readonly string LeftCompanyLockJson = $"{{\"category\":\"{nameof(ReasonCategoryDto.LeftCompany)}\",\"reason\":\"{LockReason}\"}}";

    private readonly LostReplyTransport _transport = new();
    private readonly WebApplicationFactory<Program> _host;

    public LostReplyTests(ApiTestFactory factory)
        : base(factory)
    {
        _host = Factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddSingleton<HttpPipelineTransport>(_transport)));
    }

    public override async ValueTask DisposeAsync()
    {
        await _host.DisposeAsync();
        await base.DisposeAsync();
    }

    private async Task<HttpClient> WarmClientAsync()
    {
        await WarmUpAsync(Owner);
        await WarmUpAsync(TestUsers.OtherUser);
        var client = CreateClientFor(_host, TestTokens.Create(Owner));
        using var response = await client.GetAsync("/api/me", Token);
        response.EnsureSuccessStatusCode();
        return client;
    }

    [Fact]
    public async Task UpdateSecret_ReplyLostAfterCommit_SucceedsWithOneAuditRowAndAUsableETag()
    {
        var api = new VaultTestApi(await WarmClientAsync());
        var secret = await NewSecretAsync();
        _transport.LoseNextReply(RequestMethod.Post);

        var updated = await api.UpdateSecretAsync(secret.Id, secret.ConcurrencyToken, EditBody(NewName, "next value"));

        Assert.True(_transport.Fired);
        Assert.Equal(HttpStatusCode.OK, updated.Response.StatusCode);
        Assert.Single(await VaultAuditRowsAsync(AuditEventType.SecretUpdated));
        var again = await api.UpdateSecretAsync(secret.Id, updated.Body!.ConcurrencyToken, EditBody(NewName));
        Assert.Equal(HttpStatusCode.OK, again.Response.StatusCode);
    }

    [Fact]
    public async Task UpdateSecret_ReplyLostBeforeCommitAndAnotherWriterWins_ReturnsConflictWithoutAudit()
    {
        var api = new VaultTestApi(await WarmClientAsync());
        var secret = await NewSecretAsync();
        _transport.LoseNextReply(RequestMethod.Post, commit: false, () =>
            VaultRows.SetPropertyAsync(VaultsTable, OwnerId, VaultKeys.SecretRowKey(secret.Id, recycled: false), OtherWriterColumn, 1, Token));

        var updated = await api.UpdateSecretAsync(secret.Id, secret.ConcurrencyToken, EditBody(NewName));

        Assert.True(_transport.Fired);
        Assert.Equal(HttpStatusCode.Conflict, updated.Response.StatusCode);
        Assert.Empty(await VaultAuditRowsAsync(AuditEventType.SecretUpdated));
    }

    [Fact]
    public async Task PurgeSecret_ReplyLostAfterCommit_SucceedsWithOneAuditRow()
    {
        var api = new VaultTestApi(await WarmClientAsync());
        var secret = await NewSecretAsync();
        Assert.Equal(HttpStatusCode.NoContent, (await OwnerVault.DeleteSecretAsync(secret.Id, secret.ConcurrencyToken)).StatusCode);
        _transport.LoseNextReply(RequestMethod.Post);

        using var purged = await api.PurgeRecycledSecretAsync(secret.Id);

        Assert.True(_transport.Fired);
        Assert.Equal(HttpStatusCode.NoContent, purged.StatusCode);
        Assert.Single(await VaultAuditRowsAsync(AuditEventType.SecretPurged));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Purge_FirstAttemptNotSavedAndItemRestoredMeanwhile_IsNotReportedOrAuditedAsPurged(bool isSecret)
    {
        var api = new VaultTestApi(await WarmClientAsync());
        var itemId = isSecret ? await RecycledSecretAsync() : await RecycledFolderAsync();
        _transport.LoseNextReply(RequestMethod.Post, commit: false, async () =>
        {
            var restored = isSecret
                ? (await OwnerVault.RestoreRecycledSecretAsync(itemId)).Response
                : (await OwnerVault.RestoreRecycledFolderAsync(itemId)).Response;
            Assert.Equal(HttpStatusCode.OK, restored.StatusCode);
        });

        using var purged = isSecret ? await api.PurgeRecycledSecretAsync(itemId) : await api.PurgeRecycledFolderAsync(itemId);

        Assert.True(_transport.Fired);
        Assert.Contains(purged.StatusCode, new[] { HttpStatusCode.NotFound, HttpStatusCode.Conflict });
        Assert.Empty(await VaultAuditRowsAsync(AuditEventType.SecretPurged, AuditEventType.FolderPurged));
    }

    private async Task<Guid> RecycledSecretAsync()
    {
        var secret = await NewSecretAsync();
        Assert.Equal(HttpStatusCode.NoContent, (await OwnerVault.DeleteSecretAsync(secret.Id, secret.ConcurrencyToken)).StatusCode);
        return secret.Id;
    }

    private async Task<Guid> RecycledFolderAsync()
    {
        var folder = await NewFolderAsync("Folder");
        Assert.Equal(HttpStatusCode.NoContent, (await OwnerVault.DeleteFolderAsync(folder.Id, FolderDeleteModeDto.DeleteContents)).StatusCode);
        return folder.Id;
    }

    [Fact]
    public async Task Submit_SecondChunkReplyLost_FinishesAndReturnsAUsableKeyRingETag()
    {
        using var client = await WarmClientAsync();
        await VaultSeeder.SeedAsync(Factory, OwnerId, 0, 150, new SeedPlacement(null, null), Token);
        var store = _host.Services.GetRequiredService<IVaultStore>();
        var folders = await store.ListFoldersAsync(OwnerId, Token);
        var keyRing = (await store.GetKeyRingAsync(OwnerId, Token))!;
        var batches = 0;
        _transport.LoseNextReply(RequestMethod.Post, when: () => ++batches == 2);

        var write = await store.SubmitAsync(
            OwnerId,
            [VaultChange.TouchKeyRing(keyRing.ETag), .. folders.Select(folder => VaultChange.ReplaceFolder(folder.Value, folder.ETag))],
            Token);
        var next = await store.SubmitAsync(OwnerId, [VaultChange.TouchKeyRing(write.ETags[0]!)], Token);

        Assert.True(_transport.Fired);
        Assert.Equal(StoreWriteResult.Written, write.Result);
        Assert.Equal(folders.Count + 1, write.CompletedChanges);
        Assert.Equal(StoreWriteResult.Written, next.Result);
    }

    [Fact]
    public async Task ShareSecret_ReplyLostAfterCommit_SucceedsWithOneAuditRow()
    {
        var sharing = new SharingTestApi(await WarmClientAsync());
        var secret = await NewSecretAsync();
        _transport.LoseNextReply(RequestMethod.Post);

        var shared = await sharing.CreateSecretGrantAsync(OwnerId, secret.Id, GrantBody(TestUsers.OtherUser, SharePermissionDto.View));

        Assert.True(_transport.Fired);
        Assert.True(shared.Response.IsSuccessStatusCode, $"The share returned {shared.Response.StatusCode}.");
        Assert.Single(await VaultAuditRowsAsync(AuditEventType.SecretShared));
    }

    [Fact]
    public async Task Submit_ReplyLostAndOneRowChangedByAnotherWriter_IsWrittenAndThatRowsETagIsStale()
    {
        using var client = await WarmClientAsync();
        var first = await NewSecretAsync();
        var second = await NewSecretAsync();
        var store = _host.Services.GetRequiredService<IVaultStore>();
        var one = (await store.GetSecretAsync(OwnerId, first.Id, Token))!;
        var two = (await store.GetSecretAsync(OwnerId, second.Id, Token))!;
        _transport.LoseNextReply(RequestMethod.Post, commit: true, async () =>
        {
            var plain = Factory.Services.GetRequiredService<IVaultStore>();
            var current = (await plain.GetSecretAsync(OwnerId, first.Id, Token))!;
            Assert.Equal(StoreWriteResult.Written, (await plain.SubmitAsync(OwnerId, [VaultChange.ReplaceSecret(current.Value, current.ETag)], Token)).Result);
        });

        var write = await store.SubmitAsync(OwnerId, [VaultChange.ReplaceSecret(one.Value, one.ETag), VaultChange.ReplaceSecret(two.Value, two.ETag)], Token);
        var staleWrite = await store.SubmitAsync(OwnerId, [VaultChange.ReplaceSecret(one.Value, write.ETags[0]!)], Token);
        var freshWrite = await store.SubmitAsync(OwnerId, [VaultChange.ReplaceSecret(two.Value, write.ETags[1]!)], Token);

        Assert.Equal(StoreWriteResult.Written, write.Result);
        Assert.Equal(StoreWriteResult.Conflict, staleWrite.Result);
        Assert.Equal(StoreWriteResult.Written, freshWrite.Result);
    }

    [Fact]
    public async Task Submit_ReplyLostAndKeyRewrappedMeanwhile_ReturnsAStaleETagForThatRow()
    {
        using var client = await WarmClientAsync();
        var first = await NewSecretAsync();
        var second = await NewSecretAsync();
        var store = _host.Services.GetRequiredService<IVaultStore>();
        var one = (await store.GetSecretAsync(OwnerId, first.Id, Token))!;
        var two = (await store.GetSecretAsync(OwnerId, second.Id, Token))!;
        _transport.LoseNextReply(RequestMethod.Post, commit: true, async () =>
        {
            var current = (await Factory.Services.GetRequiredService<IVaultStore>().GetSecretAsync(OwnerId, first.Id, Token))!;
            var row = new WrappedKeyRow(WrappedKeyRowKind.Secret, first.Id, current.Value.DataKey, current.ETag);
            var keys = Factory.Services.GetRequiredService<IWrappedKeyStore>();
            Assert.Equal(StoreWriteResult.Written, await keys.ReplaceWrappedKeyAsync(OwnerId, row, current.Value.DataKey, Token));
        });

        var write = await store.SubmitAsync(OwnerId, [VaultChange.ReplaceSecret(one.Value, one.ETag), VaultChange.ReplaceSecret(two.Value, two.ETag)], Token);
        var next = await store.SubmitAsync(OwnerId, [VaultChange.ReplaceSecret(one.Value, write.ETags[0]!)], Token);

        Assert.Equal(StoreWriteResult.Written, write.Result);
        Assert.Equal(StoreWriteResult.Conflict, next.Result);
    }

    [Fact]
    public async Task Submit_OrdinaryConflict_MakesNoExtraRequest()
    {
        using var client = await WarmClientAsync();
        var secret = await NewSecretAsync();
        var store = _host.Services.GetRequiredService<IVaultStore>();
        var stored = (await store.GetSecretAsync(OwnerId, secret.Id, Token))!;
        Assert.Equal(StoreWriteResult.Written, (await store.SubmitAsync(OwnerId, [VaultChange.ReplaceSecret(stored.Value, stored.ETag)], Token)).Result);
        _transport.ClearRequests();

        var write = await store.SubmitAsync(OwnerId, [VaultChange.ReplaceSecret(stored.Value, stored.ETag)], Token);

        Assert.Equal(StoreWriteResult.Conflict, write.Result);
        Assert.Equal(1, _transport.Requests);
    }

    [Fact]
    public async Task TransferJob_EveryReplyLostAfterCommit_EachWriteIsReportedAsWritten()
    {
        using var client = await WarmClientAsync();
        var jobs = _host.Services.GetRequiredService<ITransferJobStore>();
        var job = NewJob();

        _transport.LoseNextReply(RequestMethod.Post);
        var added = await jobs.AddWithMarkerAsync(job, Token);
        Assert.True(_transport.Fired);
        var stored = await jobs.GetAsync(job.Id, Token);
        _transport.LoseNextReply(RequestMethod.Put);
        var replaced = await jobs.ReplaceAsync(job, stored!.ETag, Token);
        Assert.True(_transport.Fired);
        _transport.LoseNextReply(RequestMethod.Post);
        var closed = await jobs.CloseAsync(job, replaced!.ETag, Token);

        Assert.True(_transport.Fired);
        Assert.Equal(StoreWriteResult.Written, added);
        Assert.Equal(StoreWriteResult.Written, closed);
        Assert.Null(await jobs.GetMarkerAsync(job.SourceUserId, Token));
    }

    [Fact]
    public async Task Submit_RequestDroppedWhileTheWriteIsInFlight_ReportsTheSavedWrite()
    {
        using var client = await WarmClientAsync();
        var secret = await NewSecretAsync();
        var store = _host.Services.GetRequiredService<IVaultStore>();
        var stored = (await store.GetSecretAsync(OwnerId, secret.Id, Token))!;
        using var request = new CancellationTokenSource();
        _transport.LoseNextReply(RequestMethod.Post, commit: true, request.CancelAsync);

        var write = await store.SubmitAsync(OwnerId, [VaultChange.ReplaceSecret(stored.Value, stored.ETag)], request.Token);

        Assert.True(request.IsCancellationRequested);
        Assert.Equal(StoreWriteResult.Written, write.Result);
    }

    [Fact]
    public async Task AppendAudit_ReplyLostAfterCommit_DoesNotThrowAndWritesBothRowsOnce()
    {
        using var client = await WarmClientAsync();
        var secretId = Guid.NewGuid();
        var entry = new AuditEntry
        {
            Id = Guid.NewGuid(),
            EventType = AuditEventType.SecretMoved,
            ActorId = OwnerId,
            OwnerId = OwnerId,
            SecretId = secretId,
            OccurredAt = DateTimeOffset.UtcNow,
        };
        _transport.LoseNextReply(RequestMethod.Post);

        await _host.Services.GetRequiredService<IAuditLog>().AppendAsync(entry, Token);

        Assert.True(_transport.Fired);
        Assert.Single(await VaultAuditRowsAsync(AuditEventType.SecretMoved));
        Assert.Single(await SecretAuditRowsAsync(OwnerId, secretId));
    }

    [Fact]
    public async Task SignIn_FirstSignInInsertReplyLost_ProvisionsUserAndAuditsOnce()
    {
        var fresh = TestUsers.User with { ObjectId = Guid.NewGuid() };
        using var client = CreateClientFor(_host, TestTokens.Create(fresh));
        _transport.LoseNextReply(RequestMethod.Post);

        using var response = await client.GetAsync("/api/me", Token);

        Assert.True(_transport.Fired);
        response.EnsureSuccessStatusCode();
        Assert.Single(await SignInRowsAsync(fresh.ObjectId));
    }

    [Fact]
    public async Task SignIn_LaterSignInReplaceReplyLost_AuditsOnce()
    {
        var fresh = TestUsers.User with { ObjectId = Guid.NewGuid() };
        await Factory.SeedUserAsync(fresh, UserRows.ActiveStatus, DateTimeOffset.UtcNow.AddDays(-2), Token);
        using var client = CreateClientFor(_host, TestTokens.Create(fresh));
        _transport.LoseNextReply(RequestMethod.Put);

        using var response = await client.GetAsync("/api/me", Token);

        Assert.True(_transport.Fired);
        response.EnsureSuccessStatusCode();
        Assert.Single(await SignInRowsAsync(fresh.ObjectId));
    }

    [Fact]
    public async Task LockUser_ReplaceReplyLostAfterCommit_SucceedsWithOneLockAuditRow()
    {
        using var client = await WarmClientAsync();
        await WarmUpAsync(TestUsers.Admin);
        using var admin = CreateClientFor(_host, TestTokens.Create(TestUsers.Admin));
        var lockBody = new StringContent(LeftCompanyLockJson, Encoding.UTF8, "application/json");
        _transport.LoseNextReply(RequestMethod.Put);

        using var locked = await admin.PostAsync(
            VaultTestApi.Bind(ApiRoutes.AdminUserLock, ("userId", TestUsers.OtherUser.ObjectId)),
            lockBody,
            Token);

        Assert.True(_transport.Fired);
        Assert.True(locked.IsSuccessStatusCode, $"Lock failed with {locked.StatusCode}.");
        var lockRows = (await ListAuditRowsAsync()).Where(row => row.GetString("EventType") == nameof(AuditEventType.UserLocked)).ToList();
        Assert.Single(lockRows);
        Assert.Equal(TestUsers.Admin.ObjectId.ToString(), lockRows[0].GetString("ActorId"));
    }

    private async Task<List<TableEntity>> SignInRowsAsync(Guid userId)
    {
        var rows = await ListAuditRowsAsync();
        return rows
            .Where(row => row.GetString("EventType") == nameof(AuditEventType.SignIn) && row.GetString("ActorId") == userId.ToString())
            .ToList();
    }

    private static TransferJob NewJob() => new()
    {
        Id = Guid.NewGuid(),
        State = TransferState.Approved,
        ScopeKind = TransferScopeKind.AllItems,
        Category = ReasonCategory.RoleChange,
        SourceUserId = Guid.NewGuid(),
        TargetUserId = Guid.NewGuid(),
        Reason = "Role change, the vault moves to the new owner",
        RequestedBy = Guid.NewGuid(),
        RequestedAt = DateTimeOffset.UtcNow,
        ExpiresAt = DateTimeOffset.UtcNow.AddDays(1),
    };
}
