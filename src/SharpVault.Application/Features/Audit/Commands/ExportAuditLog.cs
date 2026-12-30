// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Globalization;
using FluentValidation;
using Mediator;
using SharpVault.Application.Common.Interfaces;
using SharpVault.Application.Common.Models;
using SharpVault.Application.Features.Audit.Common;
using SharpVault.Application.Features.Users.Common;
using SharpVault.Domain.Audit;
using SharpVault.Dtos.Audit;

namespace SharpVault.Application.Features.Audit.Commands;

public sealed record ExportAuditLogCommand(
    string? FromDate,
    string? ToDate,
    string? UserId,
    string? EventTypes) : IRequest<Result<AuditExportDto>>, IAuditFilter;

public sealed class ExportAuditLogCommandValidator : AbstractValidator<ExportAuditLogCommand>
{
    public ExportAuditLogCommandValidator()
    {
        Include(new AuditFilterValidator<ExportAuditLogCommand>());
    }
}

public sealed class ExportAuditLogCommandHandler(
    IAuditLogReader reader,
    AuditNameResolver names,
    AdminAuditWriter auditWriter,
    ICurrentUser currentUser,
    IRequestMetadata requestMetadata)
    : IRequestHandler<ExportAuditLogCommand, Result<AuditExportDto>>
{
    private const string FileNamePrefix = "sharpvault-audit-";
    private const string FileNameDateFormat = "yyyyMMdd";
    private const string FileNameSuffix = ".csv";

    public async Task<Result<AuditExportDto>> Handle(ExportAuditLogCommand request, CancellationToken cancellationToken)
    {
        if (!currentUser.IsAdmin)
        {
            return Result<AuditExportDto>.Forbidden();
        }

        var criteria = AuditFilterText.ToCriteria(request);
        await auditWriter.WriteAsync(BuildExportAudit(request), cancellationToken);

        var (entries, isTruncated) = await ReadRowsAsync(criteria, cancellationToken);
        var nameMap = await names.ResolveDirectoryAsync(cancellationToken);

        return Result<AuditExportDto>.Success(new AuditExportDto
        {
            FileName = FileNameFor(request),
            Csv = AuditCsvWriter.Write(entries, nameMap),
            RowCount = entries.Count,
            IsTruncated = isTruncated,
            CompleteFrom = isTruncated && entries.Count > 0 ? entries.Min(entry => entry.OccurredAt) : null,
        });
    }

    private AdminAuditItem BuildExportAudit(ExportAuditLogCommand request) => new(
        EventType: AuditEventType.AuditLogExported,
        ActorId: currentUser.UserId,
        OwnerId: null,
        TargetId: AuditFilterText.ParseUserId(request.UserId),
        TransferId: null,
        ReasonCategory: null,
        Reason: AuditFilterText.Describe(request),
        IpAddress: requestMetadata.IpAddress);

    private async Task<(List<AuditEntry> Entries, bool IsTruncated)> ReadRowsAsync(
        AuditSearchCriteria criteria,
        CancellationToken cancellationToken)
    {
        var entries = new List<AuditEntry>();
        AuditCursor? cursor = null;
        var storageCalls = 0;
        var hasMore = true;

        while (hasMore && entries.Count < AuditLimits.ExportMaxRows && storageCalls < AuditLimits.ExportStorageCallBudget)
        {
            var pageSize = Math.Min(AuditLimits.ExportPageSize, AuditLimits.ExportMaxRows - entries.Count);
            var page = await reader.SearchAsync(
                criteria,
                cursor,
                pageSize,
                AuditLimits.ExportStorageCallBudget - storageCalls,
                cancellationToken);

            entries.AddRange(page.Entries);
            storageCalls += page.StorageCalls;
            cursor = page.Next;
            hasMore = cursor is not null;
        }

        return (entries, hasMore);
    }

    private static string FileNameFor(ExportAuditLogCommand request) =>
        string.Concat(
            FileNamePrefix,
            AuditFilterText.ParseDate(request.FromDate).ToString(FileNameDateFormat, CultureInfo.InvariantCulture),
            "-",
            AuditFilterText.ParseDate(request.ToDate).ToString(FileNameDateFormat, CultureInfo.InvariantCulture),
            FileNameSuffix);
}
