// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using FluentValidation;
using Mediator;
using SharpVault.Application.Common.Exceptions;
using SharpVault.Application.Common.Interfaces;
using SharpVault.Application.Common.Models;
using SharpVault.Application.Features.Audit.Common;
using SharpVault.Dtos.Audit;

namespace SharpVault.Application.Features.Audit.Queries;

public sealed record SearchAuditLogQuery(
    string? FromDate,
    string? ToDate,
    string? UserId,
    string? EventTypes,
    int PageSize,
    string? ContinuationToken) : IRequest<Result<AuditPageDto>>, IAuditFilter;

public sealed class SearchAuditLogQueryValidator : AbstractValidator<SearchAuditLogQuery>
{
    public SearchAuditLogQueryValidator()
    {
        Include(new AuditFilterValidator<SearchAuditLogQuery>());

        RuleFor(x => x.PageSize)
            .InclusiveBetween(1, AuditLimits.MaxPageSize)
            .WithMessage(AuditMessages.InvalidPageSize);

        RuleFor(x => x.ContinuationToken)
            .Must(token => token is not null && ContinuationTokens.TryGetAuditCursor(token, out _))
            .When(x => x.ContinuationToken is not null)
            .WithMessage(AuditMessages.InvalidContinuationToken);
    }
}

public sealed class SearchAuditLogQueryHandler(
    IAuditLogReader reader,
    AuditNameResolver names,
    ICurrentUser currentUser)
    : IRequestHandler<SearchAuditLogQuery, Result<AuditPageDto>>
{
    public async Task<Result<AuditPageDto>> Handle(SearchAuditLogQuery request, CancellationToken cancellationToken)
    {
        if (!currentUser.IsAdmin)
        {
            return Result<AuditPageDto>.Forbidden();
        }

        var criteria = AuditFilterText.ToCriteria(request);
        if (!TryReadCursor(request.ContinuationToken, criteria, out var cursor))
        {
            return Result<AuditPageDto>.Rejected(AuditMessages.InvalidContinuationToken);
        }

        try
        {
            var page = await reader.SearchAsync(criteria, cursor, request.PageSize, AuditLimits.SearchStorageCallBudget, cancellationToken);
            var nameMap = await names.ResolveAsync(page.Entries, cancellationToken);

            return Result<AuditPageDto>.Success(new AuditPageDto
            {
                Items = [.. page.Entries.Select(entry => AuditEntryDtoFactory.ToAdminDto(entry, nameMap))],
                ContinuationToken = page.Next is null ? null : ContinuationTokens.ForAuditCursor(page.Next),
            });
        }
        catch (InvalidContinuationTokenException)
        {
            return Result<AuditPageDto>.Rejected(AuditMessages.InvalidContinuationToken);
        }
    }

    private static bool TryReadCursor(string? token, AuditSearchCriteria criteria, out AuditCursor? cursor)
    {
        cursor = null;
        if (token is null)
        {
            return true;
        }

        if (!ContinuationTokens.TryGetAuditCursor(token, out var parsed) || !AuditFilterText.IsMonthInRange(criteria, parsed.Month))
        {
            return false;
        }

        cursor = parsed;
        return true;
    }
}
