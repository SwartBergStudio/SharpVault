// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using SharpVault.Application.Common.Interfaces;
using SharpVault.Application.Common.Models;
using SharpVault.Application.Features.OneTimeLinks.Common;
using SharpVault.Application.Features.Settings.Commands;
using SharpVault.Application.Features.Settings.Common;
using SharpVault.Application.Features.Tenancy;
using SharpVault.Application.Features.Transfers.Common;
using SharpVault.Application.Features.Users.Common;
using SharpVault.Domain.Audit;
using SharpVault.Domain.Settings;
using SharpVault.Domain.Users;
using SharpVault.UnitTests.Support;
using SharpVault.UnitTests.Support.Vault;

namespace SharpVault.UnitTests.Application.Settings;

[Trait("Category", "Security")]
public sealed class UpdateSettingsWriteFailureTests
{
    private const string FirstETag = "W/\"first\"";
    private const string SecondETag = "W/\"second\"";
    private static readonly DateTimeOffset Now = new(2027, 1, 4, 8, 0, 0, TimeSpan.Zero);

    private readonly ISettingsStore _store = Substitute.For<ISettingsStore>();
    private readonly ISettingsProvider _provider = Substitute.For<ISettingsProvider>();
    private readonly IUserStore _users = Substitute.For<IUserStore>();
    private readonly RecordingAuditLog _auditLog = new();
    private readonly FakeTimeProvider _time = new(Now);
    private readonly StubCurrentUser _admin = new(Guid.NewGuid(), isAdmin: true);
    private Versioned<OrganisationSettings>? _row;

    public UpdateSettingsWriteFailureTests()
    {
        _users.GetAsync(_admin.UserId, Arg.Any<CancellationToken>()).Returns(_ => new Versioned<User>(
            new User { Id = _admin.UserId, DisplayName = "Admin", Status = UserStatus.Active, IsAdmin = true, CreatedAt = Now, LastSignInAt = Now },
            "user-etag"));
        _store.GetAsync(Arg.Any<CancellationToken>()).Returns(_ => _row);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UpdateSettings_RetriedWriteReportsConflictAfterCommit_PublishesAndAudits(bool firstSave)
    {
        _row = firstSave ? null : new Versioned<OrganisationSettings>(Row(allowGuests: false, Guid.NewGuid()), FirstETag);
        WritesLeaveBehind(written => written);

        var result = await Handler().Handle(Command(firstSave), TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess);
        Assert.Equal(SecondETag, result.Value!.ConcurrencyToken);
        Assert.Single(_auditLog.Entries, entry => entry.EventType == AuditEventType.SettingsChanged);
        _provider.Received(1).Publish(Arg.Is<EffectiveSettings>(settings => settings.AllowGuests));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UpdateSettings_OtherWriterWon_IsConflictAndNotAudited(bool sameValuesFromAnotherAdmin)
    {
        _row = new Versioned<OrganisationSettings>(Row(allowGuests: false, Guid.NewGuid()), FirstETag);
        WritesLeaveBehind(written => sameValuesFromAnotherAdmin
            ? Row(written.AllowGuests, Guid.NewGuid())
            : Row(allowGuests: false, written.UpdatedBy));

        var result = await Handler().Handle(Command(firstSave: false), TestContext.Current.CancellationToken);

        Assert.Equal(ResultFailureKind.Conflict, result.FailureKind);
        Assert.Empty(_auditLog.Entries);
        _provider.DidNotReceive().Publish(Arg.Any<EffectiveSettings>());
    }

    [Fact]
    public async Task UpdateSettings_RequestDroppedWhileTheWriteIsInFlight_IsStillAudited()
    {
        _row = new Versioned<OrganisationSettings>(Row(allowGuests: false, Guid.NewGuid()), FirstETag);
        using var request = new CancellationTokenSource();
        _store.ReplaceAsync(Arg.Any<OrganisationSettings>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            request.Cancel();
            call.Arg<CancellationToken>().ThrowIfCancellationRequested();
            return (StoreWriteResult.Written, SecondETag);
        });

        var result = await Handler().Handle(Command(firstSave: false), request.Token);

        Assert.True(result.IsSuccess);
        Assert.Single(_auditLog.Entries, entry => entry.EventType == AuditEventType.SettingsChanged);
    }

    private static OrganisationSettings Row(bool? allowGuests, Guid? updatedBy) => new()
    {
        AllowGuests = allowGuests,
        OneTimeLinksEnabled = true,
        OneTimeLinkMaxLifetimeMinutes = 1440,
        TransferRequestLifetimeMinutes = 10080,
        IdleLockTimeoutSeconds = 600,
        ClipboardClearSeconds = 30,
        UpdatedBy = updatedBy,
        UpdatedAt = Now,
    };

    private static UpdateOrganisationSettingsCommand Command(bool firstSave) =>
        new(firstSave ? SettingsLimits.UnsavedToken : FirstETag, true, true, 1440, 10080, 600, 30);

    private static IOptionsMonitor<T> Monitor<T>()
        where T : class, new()
    {
        var monitor = Substitute.For<IOptionsMonitor<T>>();
        monitor.CurrentValue.Returns(new T());
        return monitor;
    }

    private void WritesLeaveBehind(Func<OrganisationSettings, OrganisationSettings> stored)
    {
        _store.AddAsync(Arg.Any<OrganisationSettings>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            _row = new Versioned<OrganisationSettings>(stored(call.Arg<OrganisationSettings>()), SecondETag);
            return (StoreWriteResult.AlreadyExists, (string?)null);
        });
        _store.ReplaceAsync(Arg.Any<OrganisationSettings>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            _row = new Versioned<OrganisationSettings>(stored(call.Arg<OrganisationSettings>()), SecondETag);
            return (StoreWriteResult.Conflict, (string?)null);
        });
    }

    private UpdateOrganisationSettingsCommandHandler Handler()
    {
        var availability = Substitute.For<IOneTimeLinkAvailability>();
        availability.IsAvailable.Returns(true);
        return new UpdateOrganisationSettingsCommandHandler(
            new AdminActorGuard(_admin, _users, _time),
            _admin,
            _store,
            _provider,
            new ConfiguredSettingsDefaults(Monitor<TenancyOptions>(), Monitor<OneTimeLinkOptions>(), Monitor<TransferOptions>(), Monitor<SessionTimeoutOptions>()),
            availability,
            new AdminAuditWriter(_auditLog, _time, NullLogger<AdminAuditWriter>.Instance),
            new StubRequestMetadata(),
            _time,
            NullLogger<UpdateOrganisationSettingsCommandHandler>.Instance);
    }
}
