// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using FluentValidation;
using Mediator;
using SharpVault.Application.Common.Interfaces;
using SharpVault.Application.Common.Models;
using SharpVault.Application.Features.Audit.Common;
using SharpVault.Dtos.Audit;

namespace SharpVault.Application.Features.Audit.Queries;

public sealed record ListSecretActivityQuery(Guid SecretId, int PageSize, string? ContinuationToken)
    : IRequest<Result<SecretActivityPageDto>>;

public sealed class ListSecretActivityQueryValidator : AbstractValidator<ListSecretActivityQuery>
{
    public ListSecretActivityQueryValidator()
    {
        RuleFor(x => x.SecretId).NotEqual(Guid.Empty);

        RuleFor(x => x.PageSize)
            .InclusiveBetween(1, AuditLimits.MaxPageSize)
            .WithMessage(AuditMessages.InvalidPageSize);

        RuleFor(x => x.ContinuationToken)
            .Must((query, token) => token is not null && ContinuationTokens.TryGetSecretAuditKey(token, query.SecretId, out _))
            .When(x => x.ContinuationToken is not null)
            .WithMessage(AuditMessages.InvalidContinuationToken);
    }
}

public sealed class ListSecretActivityQueryHandler(
    IVaultStore store,
    IAuditLogReader reader,
    AuditNameResolver names,
    ICurrentUser currentUser)
    : IRequestHandler<ListSecretActivityQuery, Result<SecretActivityPageDto>>
{
    public async Task<Result<SecretActivityPageDto>> Handle(ListSecretActivityQuery request, CancellationToken cancellationToken)
    {
        var ownerId = currentUser.UserId;
        var secret = await store.GetSecretAsync(ownerId, request.SecretId, cancellationToken);
        if (secret is null)
        {
            return Result<SecretActivityPageDto>.NotFound();
        }

        if (!TryReadAfterKey(request, out var afterKey))
        {
            return Result<SecretActivityPageDto>.Rejected(AuditMessages.InvalidContinuationToken);
        }

        var page = await reader.ListForSecretAsync(ownerId, request.SecretId, request.PageSize, afterKey, cancellationToken);
        var nameMap = await names.ResolveAsync(page.Entries, cancellationToken);

        return Result<SecretActivityPageDto>.Success(new SecretActivityPageDto
        {
            Items = [.. page.Entries.Select(entry => AuditEntryDtoFactory.ToSecretActivityDto(entry, nameMap))],
            ContinuationToken = page.NextAfterRowKey is null ? null : ContinuationTokens.ForSecretAudit(page.NextAfterRowKey),
        });
    }

    private static bool TryReadAfterKey(ListSecretActivityQuery request, out string? afterKey)
    {
        afterKey = null;
        if (request.ContinuationToken is null)
        {
            return true;
        }

        if (!ContinuationTokens.TryGetSecretAuditKey(request.ContinuationToken, request.SecretId, out var key))
        {
            return false;
        }

        afterKey = key;
        return true;
    }
}
