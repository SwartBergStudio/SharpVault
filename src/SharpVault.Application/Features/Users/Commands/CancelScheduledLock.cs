// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using FluentValidation;
using Mapster;
using Mediator;
using Microsoft.Extensions.Logging;
using SharpVault.Application.Common.Interfaces;
using SharpVault.Application.Common.Models;
using SharpVault.Application.Features.Users.Common;
using SharpVault.Application.Features.Vault.Common;
using SharpVault.Application.Features.Users.Scheduling;
using SharpVault.Domain.Audit;
using SharpVault.Domain.Users;
using SharpVault.Dtos.Users;

namespace SharpVault.Application.Features.Users.Commands;

public sealed record CancelScheduledLockCommand(Guid UserId, Guid ScheduleId, ReasonCategory Category, string Reason) : IRequest<Result<UserSummaryDto>>
{
    public override string ToString() => nameof(CancelScheduledLockCommand);
}

public sealed class CancelScheduledLockCommandValidator : AbstractValidator<CancelScheduledLockCommand>
{
    public CancelScheduledLockCommandValidator()
    {
        RuleFor(x => x.UserId).NotEqual(Guid.Empty);

        RuleFor(x => x.ScheduleId)
            .NotEqual(Guid.Empty)
            .WithMessage(UserAdminMessages.ScheduleIdInvalid);

        RuleFor(x => x.Category)
            .IsInEnum()
            .WithMessage(UserAdminMessages.CategoryInvalid);

        RuleFor(x => x.Reason).AdminReason();
    }
}

public sealed partial class CancelScheduledLockCommandHandler(
    AdminActorGuard guard,
    AdminAuditWriter audit,
    ILockScheduleStore schedules,
    IUserStore users,
    IUserAccessCache cache,
    IRequestMetadata requestMetadata,
    TimeProvider timeProvider,
    ILogger<CancelScheduledLockCommandHandler> logger) : IRequestHandler<CancelScheduledLockCommand, Result<UserSummaryDto>>
{
    private const int MaxAttempts = 3;

    public async Task<Result<UserSummaryDto>> Handle(CancelScheduledLockCommand request, CancellationToken cancellationToken)
    {
        var actor = await guard.RequireAsync(cancellationToken);
        if (actor is null)
        {
            return Result<UserSummaryDto>.Forbidden();
        }

        if (request.UserId == actor.UserId)
        {
            return Result<UserSummaryDto>.Rejected(UserAdminMessages.CannotCancelOwnScheduledLock);
        }

        return await ClearScheduleAsync(request, actor.UserId, timeProvider.GetUtcNow(), cancellationToken);
    }

    private async Task<Result<UserSummaryDto>> ClearScheduleAsync(
        CancelScheduledLockCommand request,
        Guid actorId,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var committed = new CancellationTokenSource(VaultLimits.CommittedAuditTimeout, timeProvider);
        for (var attempt = 0; ; attempt++)
        {
            var stored = await users.GetAsync(request.UserId, committed.Token);
            if (stored is null)
            {
                return Result<UserSummaryDto>.NotFound();
            }

            var refusal = CancelRefusal(stored.Value, request.ScheduleId, now);
            if (refusal is not null)
            {
                return refusal;
            }

            if (attempt == MaxAttempts)
            {
                return Result<UserSummaryDto>.Conflict();
            }

            var lockAt = stored.Value.ScheduledLockAt.GetValueOrDefault();
            var changed = stored.Value;
            changed.ScheduledLockId = null;
            changed.ScheduledLockAt = null;
            var write = await users.ReplaceAsync(changed, stored.ETag, committed.Token);
            if (write == StoreWriteResult.Written)
            {
                return await FinishAsync(request, actorId, lockAt, changed, committed.Token);
            }

            if (write == StoreWriteResult.NotFound)
            {
                return Result<UserSummaryDto>.NotFound();
            }
        }
    }

    private static Result<UserSummaryDto>? CancelRefusal(User user, Guid scheduleId, DateTimeOffset now)
    {
        if (user.ScheduledLockId != scheduleId)
        {
            return Result<UserSummaryDto>.NotFound();
        }

        if (user.Status == UserStatus.Locked)
        {
            return Result<UserSummaryDto>.Rejected(UserAdminMessages.AlreadyLocked);
        }

        if (user.ScheduledLockAt is not { } lockAt)
        {
            return Result<UserSummaryDto>.NotFound();
        }

        return lockAt <= now ? Result<UserSummaryDto>.Rejected(UserAdminMessages.LockTimePassed) : null;
    }

    private async Task<Result<UserSummaryDto>> FinishAsync(
        CancelScheduledLockCommand request,
        Guid actorId,
        DateTimeOffset lockAt,
        User changed,
        CancellationToken cancellationToken)
    {
        cache.Invalidate(request.UserId);
        await audit.WriteCommittedAsync(new AdminAuditItem(
            AuditEventType.UserLockScheduleCancelled,
            actorId,
            OwnerId: null,
            TargetId: request.UserId,
            TransferId: null,
            ReasonCategory: request.Category.ToString(),
            Reason: LockScheduleText.Cancelled(lockAt, request.Reason.Trim()),
            IpAddress: requestMetadata.IpAddress));
        await RemoveIndexBestEffortAsync(
            new LockSchedule { Id = request.ScheduleId, UserId = request.UserId, LockAt = lockAt },
            cancellationToken);

        return Result<UserSummaryDto>.Success(changed.Adapt<UserSummaryDto>());
    }

    private async Task RemoveIndexBestEffortAsync(LockSchedule schedule, CancellationToken cancellationToken)
    {
        try
        {
            await schedules.DeleteAsync(schedule, cancellationToken);
        }
        catch (Exception exception)
        {
            LogIndexRemovalFailed(logger, schedule.Id, exception.GetType().Name);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Lock schedule {ScheduleId} could not be removed after it was cancelled ({ExceptionType}). The scheduled lock job removes it when it falls due")]
    private static partial void LogIndexRemovalFailed(ILogger logger, Guid scheduleId, string exceptionType);
}
