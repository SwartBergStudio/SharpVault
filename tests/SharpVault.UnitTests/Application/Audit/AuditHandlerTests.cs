// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using SharpVault.Application.Common.Exceptions;
using SharpVault.Application.Common.Interfaces;
using SharpVault.Application.Common.Models;
using SharpVault.Application.Features.Audit.Commands;
using SharpVault.Application.Features.Audit.Common;
using SharpVault.Application.Features.Audit.Queries;
using SharpVault.Application.Features.Users.Common;
using SharpVault.Domain.Audit;
using SharpVault.Domain.Vaults;
using SharpVault.UnitTests.Support.Vault;

namespace SharpVault.UnitTests.Application.Audit;

public sealed class AuditHandlerTests
{
    private const string FromDate = "2026-03-01";
    private const string ToDate = "2026-03-07";

    [Fact]
    public async Task SearchHandler_InvalidStorageToken_ReturnsInvalid()
    {
        var reader = Substitute.For<IAuditLogReader>();
        reader.SearchAsync(Arg.Any<AuditSearchCriteria>(), Arg.Any<AuditCursor?>(), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidContinuationTokenException());
        var handler = new SearchAuditLogQueryHandler(reader, new AuditNameResolver(Substitute.For<IUserStore>()), new StubCurrentUser(isAdmin: true));
        var token = ContinuationTokens.ForAuditCursor(new AuditCursor("202603", "forged-storage-token"));

        var result = await handler.Handle(new SearchAuditLogQuery(FromDate, ToDate, null, null, 50, token), TestContext.Current.CancellationToken);

        Assert.False(result.IsSuccess);
        Assert.Equal(ResultFailureKind.Rejected, result.FailureKind);
        Assert.Equal([AuditMessages.InvalidContinuationToken], result.Errors);
    }

    [Fact]
    public async Task ExportHandler_AuditFails_DoesNotSearch()
    {
        var reader = Substitute.For<IAuditLogReader>();
        var failingLog = new RecordingAuditLog { Failure = new InvalidOperationException("audit store down") };
        var writer = new AdminAuditWriter(failingLog, TimeProvider.System, NullLogger<AdminAuditWriter>.Instance);
        var handler = new ExportAuditLogCommandHandler(
            reader,
            new AuditNameResolver(Substitute.For<IUserStore>()),
            writer,
            new StubCurrentUser(isAdmin: true),
            new StubRequestMetadata("198.51.100.9"));

        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await handler.Handle(new ExportAuditLogCommand(FromDate, ToDate, null, null), TestContext.Current.CancellationToken));

        await reader.DidNotReceiveWithAnyArgs().SearchAsync(default!, default, default, default, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task ListSecretActivity_NotOwner_ReturnsNotFound()
    {
        var store = Substitute.For<IVaultStore>();
        store.GetSecretAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<Versioned<Secret>?>(null));
        var reader = Substitute.For<IAuditLogReader>();
        var handler = new ListSecretActivityQueryHandler(store, reader, new AuditNameResolver(Substitute.For<IUserStore>()), new StubCurrentUser());

        var result = await handler.Handle(new ListSecretActivityQuery(Guid.NewGuid(), 50, null), TestContext.Current.CancellationToken);

        Assert.False(result.IsSuccess);
        Assert.Equal(ResultFailureKind.NotFound, result.FailureKind);
        await reader.DidNotReceiveWithAnyArgs().ListForSecretAsync(default, default, default, default, TestContext.Current.CancellationToken);
    }
}
