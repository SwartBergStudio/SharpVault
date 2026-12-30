// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

namespace SharpVault.Application.Features.Audit.Common;

public static class AuditMessages
{
    public const string InvalidDate = "Dates must use the yyyy-MM-dd format.";

    public const string InvalidRangeOrder = "From must be on or before To.";

    public static readonly string RangeTooLong = $"The date range can be at most {AuditLimits.MaxRangeDays} days.";

    public static readonly string DateOutsideSupportedRange =
        $"Dates must be between {AuditLimits.EarliestDate:yyyy-MM-dd} and {AuditLimits.LatestDate:yyyy-MM-dd}.";

    public const string InvalidUserId = "UserId must be a GUID.";

    public static readonly string InvalidEventTypes =
        $"EventTypes must be 1 to {AuditLimits.MaxEventTypes} distinct event type names separated by commas.";

    public static readonly string InvalidPageSize = $"PageSize must be between 1 and {AuditLimits.MaxPageSize}.";

    public const string InvalidContinuationToken = "ContinuationToken is not valid.";
}
