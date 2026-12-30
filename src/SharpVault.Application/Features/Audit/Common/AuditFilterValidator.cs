// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using FluentValidation;

namespace SharpVault.Application.Features.Audit.Common;

public sealed class AuditFilterValidator<T> : AbstractValidator<T>
    where T : IAuditFilter
{
    public AuditFilterValidator()
    {
        RuleFor(x => x.FromDate)
            .Must(value => AuditFilterText.TryParseDate(value, out _))
            .WithMessage(AuditMessages.InvalidDate);

        RuleFor(x => x.ToDate)
            .Must(value => AuditFilterText.TryParseDate(value, out _))
            .WithMessage(AuditMessages.InvalidDate);

        RuleFor(x => x)
            .Must(filter => ParsedRange(filter) is { } range && range.From <= range.To)
            .When(filter => ParsedRange(filter) is not null)
            .WithMessage(AuditMessages.InvalidRangeOrder);

        RuleFor(x => x)
            .Must(filter => ParsedRange(filter) is { } range && DayCount(range) <= AuditLimits.MaxRangeDays)
            .When(filter => ParsedRange(filter) is not null)
            .WithMessage(AuditMessages.RangeTooLong);

        RuleFor(x => x)
            .Must(filter => ParsedRange(filter) is { } range && IsSupported(range))
            .When(filter => ParsedRange(filter) is not null)
            .WithMessage(AuditMessages.DateOutsideSupportedRange);

        RuleFor(x => x.UserId)
            .Must(value => string.IsNullOrEmpty(value) || AuditFilterText.TryParseUserId(value, out _))
            .WithMessage(AuditMessages.InvalidUserId);

        RuleFor(x => x.EventTypes)
            .Must(value => string.IsNullOrEmpty(value) || AuditFilterText.TryParseEventTypes(value, out _))
            .WithMessage(AuditMessages.InvalidEventTypes);
    }

    private static (DateOnly From, DateOnly To)? ParsedRange(T filter)
    {
        if (AuditFilterText.TryParseDate(filter.FromDate, out var from) && AuditFilterText.TryParseDate(filter.ToDate, out var to))
        {
            return (from, to);
        }

        return null;
    }

    private static int DayCount((DateOnly From, DateOnly To) range) => range.To.DayNumber - range.From.DayNumber + 1;

    private static bool IsSupported((DateOnly From, DateOnly To) range) =>
        range.From >= AuditLimits.EarliestDate && range.To <= AuditLimits.LatestDate;
}
