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

public sealed record ScheduleLockCommand(Guid UserId, ReasonCategory Category, string Reason, DateTimeOffset LockAt) : IRequest<Result<UserSummaryDto>>
{
    public override string ToString() => nameof(ScheduleLockCommand);
}

public sealed class ScheduleLockCommandValidator : AbstractValidator<ScheduleLockCommand>
{
    public ScheduleLockCommandValidator()
    {
        RuleFor(x => x.UserId).NotEqual(Guid.Empty);

        RuleFor(x => x.Category)
            .IsInEnum()
            .WithMessage(UserAdminMessages.CategoryInvalid);

        RuleFor(x => x.Reason).AdminReason();
    }
}

public sealed partial class ScheduleLockCommandHandler(
    AdminActorGuard guard,
    AdminAuditWriter audit,
    ILockScheduleStore schedules,
    IUserStore users,
    IUserAccessCache cache,
    IRequestMetadata requestMetadata,
    TimeProvider timeProvider,
    ILogger<ScheduleLockCommandHandler> logger) : IRequestHandler<ScheduleLockCommand, Result<UserSummaryDto>>
{
    private const int MaxAttempts = 3;

    public async Task<Result<UserSummaryDto>> Handle(ScheduleLockCommand request, CancellationToken cancellationToken)
    {
        var actor = await guard.RequireAsync(cancellationToken);
        if (actor is null)
        {
            return Result<UserSummaryDto>.Forbidden();
        }

        if (request.UserId == actor.UserId)
        {
            return Result<UserSummaryDto>.Rejected(UserAdminMessages.CannotLockSelf);
        }

        var now = timeProvider.GetUtcNow();
        if (!TryFloorToMinute(request.LockAt, now, out var lockAt))
        {
            return Result<UserSummaryDto>.Rejected(UserAdminMessages.LockTimeOutOfRange);
        }

        var stored = await users.GetAsync(request.UserId, cancellationToken);
        if (stored is null)
        {
            return Result<UserSummaryDto>.NotFound();
        }

        var refusal = RefusalFor(stored.Value);
        if (refusal is not null)
        {
            return refusal;
        }

        var schedule = new LockSchedule
        {
            Id = Guid.NewGuid(),
            UserId = request.UserId,
            LockAt = lockAt,
            ScheduledBy = actor.UserId,
            ScheduledAt = now,
            Category = request.Category,
            Reason = request.Reason.Trim(),
        };

        cancellationToken.ThrowIfCancellationRequested();
        using var committed = new CancellationTokenSource(VaultLimits.CommittedAuditTimeout, timeProvider);
        if (await schedules.AddAsync(schedule, committed.Token) != StoreWriteResult.Written)
        {
            return Result<UserSummaryDto>.Conflict();
        }

        var written = await WriteAfterIndexAsync(schedule, stored, committed.Token);
        if (!written.IsSuccess)
        {
            return written;
        }

        cache.Invalidate(request.UserId);
        await audit.WriteCommittedAsync(new AdminAuditItem(
            AuditEventType.UserLockScheduled,
            actor.UserId,
            OwnerId: null,
            TargetId: request.UserId,
            TransferId: null,
            ReasonCategory: request.Category.ToString(),
            Reason: LockScheduleText.Scheduled(lockAt, schedule.Reason),
            IpAddress: requestMetadata.IpAddress));

        return written;
    }

    private async Task<Result<UserSummaryDto>> WriteAfterIndexAsync(LockSchedule schedule, Versioned<User> stored, CancellationToken cancellationToken)
    {
        var written = await ReplaceWithScheduleAsync(schedule, stored, cancellationToken);
        if (!written.IsSuccess)
        {
            await RemoveIndexBestEffortAsync(schedule, cancellationToken);
        }

        return written;
    }

    private async Task<Result<UserSummaryDto>> ReplaceWithScheduleAsync(LockSchedule schedule, Versioned<User> initial, CancellationToken cancellationToken)
    {
        var current = initial;
        for (var attempt = 0; attempt < MaxAttempts; attempt++)
        {
            var refusal = RefusalFor(current.Value);
            if (refusal is not null)
            {
                return refusal;
            }

            var changed = current.Value;
            changed.ScheduledLockId = schedule.Id;
            changed.ScheduledLockAt = schedule.LockAt;
            var write = await users.ReplaceAsync(changed, current.ETag, cancellationToken);
            if (write == StoreWriteResult.Written)
            {
                return Result<UserSummaryDto>.Success(changed.Adapt<UserSummaryDto>());
            }

            var reread = await users.GetAsync(schedule.UserId, cancellationToken);
            if (reread is null)
            {
                return Result<UserSummaryDto>.NotFound();
            }

            if (reread.Value.ScheduledLockId == schedule.Id)
            {
                return Result<UserSummaryDto>.Success(reread.Value.Adapt<UserSummaryDto>());
            }

            current = reread;
        }

        return Result<UserSummaryDto>.Conflict();
    }

    private static Result<UserSummaryDto>? RefusalFor(User user)
    {
        if (user.Status == UserStatus.Locked)
        {
            return Result<UserSummaryDto>.Rejected(UserAdminMessages.AlreadyLocked);
        }

        return user.ScheduledLockAt is null
            ? null
            : Result<UserSummaryDto>.Rejected(UserAdminMessages.LockAlreadyScheduled);
    }

    private static bool TryFloorToMinute(DateTimeOffset requested, DateTimeOffset now, out DateTimeOffset lockAt)
    {
        var requestedTicks = requested.UtcTicks;
        var flooredTicks = requestedTicks - requestedTicks % TimeSpan.TicksPerMinute;
        var delayTicks = flooredTicks - now.UtcTicks;
        if (delayTicks < LockScheduleLimits.MinDelay.Ticks
            || delayTicks > LockScheduleLimits.MaxDelay.Ticks
            || flooredTicks > DateTime.MaxValue.Ticks)
        {
            lockAt = default;
            return false;
        }

        lockAt = new DateTimeOffset(flooredTicks, TimeSpan.Zero);
        return true;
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

    [LoggerMessage(Level = LogLevel.Error, Message = "Lock schedule {ScheduleId} could not be removed after a failed schedule ({ExceptionType})")]
    private static partial void LogIndexRemovalFailed(ILogger logger, Guid scheduleId, string exceptionType);
}
