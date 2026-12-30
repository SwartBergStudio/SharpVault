// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Globalization;
using System.Text;
using FluentValidation;
using Mediator;
using Microsoft.Extensions.Logging;
using SharpVault.Application.Common.Interfaces;
using SharpVault.Application.Common.Models;
using SharpVault.Application.Features.Settings.Common;
using SharpVault.Application.Features.Users.Common;
using SharpVault.Application.Features.Vault.Common;
using SharpVault.Domain.Audit;
using SharpVault.Domain.Settings;
using SharpVault.Dtos.Settings;

namespace SharpVault.Application.Features.Settings.Commands;

public sealed record UpdateOrganisationSettingsCommand(
    string ConcurrencyToken,
    bool AllowGuests,
    bool OneTimeLinksEnabled,
    int OneTimeLinkMaxLifetimeMinutes,
    int TransferRequestLifetimeMinutes,
    int IdleLockTimeoutSeconds,
    int ClipboardClearSeconds) : IRequest<Result<OrganisationSettingsDto>>
{
    public override string ToString() => nameof(UpdateOrganisationSettingsCommand);
}

public sealed class UpdateOrganisationSettingsCommandValidator : AbstractValidator<UpdateOrganisationSettingsCommand>
{
    private static readonly CompositeFormat RangeFormat = CompositeFormat.Parse(SettingsMessages.FieldRangeFormat);

    public UpdateOrganisationSettingsCommandValidator()
    {
        RuleFor(x => x.ConcurrencyToken)
            .Must(IsValidToken)
            .WithMessage(SettingsMessages.InvalidConcurrencyToken);

        RuleFor(x => x.OneTimeLinkMaxLifetimeMinutes)
            .InclusiveBetween(SettingsLimits.LinkMaxLifetimeMinutesMin, SettingsLimits.LinkMaxLifetimeMinutesMax)
            .WithMessage(RangeMessage(nameof(UpdateOrganisationSettingsCommand.OneTimeLinkMaxLifetimeMinutes), SettingsLimits.LinkMaxLifetimeMinutesMin, SettingsLimits.LinkMaxLifetimeMinutesMax));

        RuleFor(x => x.TransferRequestLifetimeMinutes)
            .InclusiveBetween(SettingsLimits.TransferRequestLifetimeMinutesMin, SettingsLimits.TransferRequestLifetimeMinutesMax)
            .WithMessage(RangeMessage(nameof(UpdateOrganisationSettingsCommand.TransferRequestLifetimeMinutes), SettingsLimits.TransferRequestLifetimeMinutesMin, SettingsLimits.TransferRequestLifetimeMinutesMax));

        RuleFor(x => x.IdleLockTimeoutSeconds)
            .InclusiveBetween(SettingsLimits.IdleLockTimeoutSecondsMin, SettingsLimits.IdleLockTimeoutSecondsMax)
            .WithMessage(RangeMessage(nameof(UpdateOrganisationSettingsCommand.IdleLockTimeoutSeconds), SettingsLimits.IdleLockTimeoutSecondsMin, SettingsLimits.IdleLockTimeoutSecondsMax));

        RuleFor(x => x.ClipboardClearSeconds)
            .InclusiveBetween(SettingsLimits.ClipboardClearSecondsMin, SettingsLimits.ClipboardClearSecondsMax)
            .WithMessage(RangeMessage(nameof(UpdateOrganisationSettingsCommand.ClipboardClearSeconds), SettingsLimits.ClipboardClearSecondsMin, SettingsLimits.ClipboardClearSecondsMax));
    }

    private static bool IsValidToken(string token) => token == SettingsLimits.UnsavedToken || ETagRules.IsValid(token);

    private static string RangeMessage(string field, int min, int max) =>
        string.Format(CultureInfo.InvariantCulture, RangeFormat, field, min, max);
}

public sealed class UpdateOrganisationSettingsCommandHandler(
    AdminActorGuard guard,
    ICurrentUser currentUser,
    ISettingsStore store,
    ISettingsProvider provider,
    ConfiguredSettingsDefaults defaults,
    IOneTimeLinkAvailability availability,
    AdminAuditWriter audit,
    IRequestMetadata requestMetadata,
    TimeProvider timeProvider,
    ILogger<UpdateOrganisationSettingsCommandHandler> logger) : IRequestHandler<UpdateOrganisationSettingsCommand, Result<OrganisationSettingsDto>>
{
    public async Task<Result<OrganisationSettingsDto>> Handle(UpdateOrganisationSettingsCommand request, CancellationToken cancellationToken)
    {
        var actor = await guard.RequireAsync(cancellationToken);
        if (actor is null)
        {
            return Result<OrganisationSettingsDto>.Forbidden();
        }

        if (!currentUser.IsMember && !request.AllowGuests)
        {
            return Result<OrganisationSettingsDto>.Rejected(SettingsMessages.CannotBlockOwnGuestAccess);
        }

        var linksAvailable = availability.IsAvailable;
        if (request.OneTimeLinksEnabled && !linksAvailable)
        {
            return Result<OrganisationSettingsDto>.Rejected(SettingsMessages.LinksNeedGatewayKey);
        }

        var stored = await store.GetAsync(cancellationToken);
        if (!TokenMatches(request.ConcurrencyToken, stored))
        {
            return Result<OrganisationSettingsDto>.Conflict();
        }

        var current = SettingsResolver.Resolve(stored?.Value, defaults.Current(), logger);
        var requested = ToEffective(request);
        var change = SettingsChangeText.Describe(current, requested);
        if (change.Length == 0)
        {
            return Result<OrganisationSettingsDto>.Success(SettingsDtoFactory.Create(current, stored, linksAvailable));
        }

        var row = ToRow(request, actor.UserId, timeProvider.GetUtcNow());
        cancellationToken.ThrowIfCancellationRequested();
        using var committed = new CancellationTokenSource(VaultLimits.CommittedAuditTimeout, timeProvider);
        var etag = await WriteAsync(stored, row, committed.Token);
        if (etag is null)
        {
            return Result<OrganisationSettingsDto>.Conflict();
        }

        provider.Publish(requested);
        await audit.WriteCommittedAsync(new AdminAuditItem(
            EventType: AuditEventType.SettingsChanged,
            ActorId: actor.UserId,
            OwnerId: null,
            TargetId: null,
            TransferId: null,
            ReasonCategory: null,
            Reason: change,
            IpAddress: requestMetadata.IpAddress));

        return Result<OrganisationSettingsDto>.Success(SettingsDtoFactory.Create(requested, new Versioned<OrganisationSettings>(row, etag), linksAvailable));
    }

    private static bool TokenMatches(string token, Versioned<OrganisationSettings>? stored) =>
        stored is null ? token == SettingsLimits.UnsavedToken : string.Equals(stored.ETag, token, StringComparison.Ordinal);

    private async Task<string?> WriteAsync(Versioned<OrganisationSettings>? stored, OrganisationSettings row, CancellationToken cancellationToken)
    {
        var (result, etag) = stored is null
            ? await store.AddAsync(row, cancellationToken)
            : await store.ReplaceAsync(row, stored.ETag, cancellationToken);

        if (result != StoreWriteResult.Written)
        {
            return await CommittedETagAsync(row, cancellationToken);
        }

        return etag ?? throw new InvalidOperationException(SettingsMessages.MissingWrittenETag);
    }

    private async Task<string?> CommittedETagAsync(OrganisationSettings row, CancellationToken cancellationToken)
    {
        var stored = await store.GetAsync(cancellationToken);
        return stored is not null && IsSameWrite(stored.Value, row) ? stored.ETag : null;
    }

    private static bool IsSameWrite(OrganisationSettings stored, OrganisationSettings written) =>
        stored.UpdatedBy == written.UpdatedBy
        && stored.AllowGuests == written.AllowGuests
        && stored.OneTimeLinksEnabled == written.OneTimeLinksEnabled
        && stored.OneTimeLinkMaxLifetimeMinutes == written.OneTimeLinkMaxLifetimeMinutes
        && stored.TransferRequestLifetimeMinutes == written.TransferRequestLifetimeMinutes
        && stored.IdleLockTimeoutSeconds == written.IdleLockTimeoutSeconds
        && stored.ClipboardClearSeconds == written.ClipboardClearSeconds;

    private static EffectiveSettings ToEffective(UpdateOrganisationSettingsCommand request)
    {
        var idle = TimeSpan.FromSeconds(request.IdleLockTimeoutSeconds);
        var clipboard = TimeSpan.FromSeconds(request.ClipboardClearSeconds);
        return new EffectiveSettings(
            request.AllowGuests,
            request.OneTimeLinksEnabled,
            TimeSpan.FromMinutes(request.OneTimeLinkMaxLifetimeMinutes),
            TimeSpan.FromMinutes(request.TransferRequestLifetimeMinutes),
            idle,
            clipboard,
            idle,
            clipboard);
    }

    private static OrganisationSettings ToRow(UpdateOrganisationSettingsCommand request, Guid actorId, DateTimeOffset now) => new()
    {
        AllowGuests = request.AllowGuests,
        OneTimeLinksEnabled = request.OneTimeLinksEnabled,
        OneTimeLinkMaxLifetimeMinutes = request.OneTimeLinkMaxLifetimeMinutes,
        TransferRequestLifetimeMinutes = request.TransferRequestLifetimeMinutes,
        IdleLockTimeoutSeconds = request.IdleLockTimeoutSeconds,
        ClipboardClearSeconds = request.ClipboardClearSeconds,
        UpdatedBy = actorId,
        UpdatedAt = now,
    };
}
