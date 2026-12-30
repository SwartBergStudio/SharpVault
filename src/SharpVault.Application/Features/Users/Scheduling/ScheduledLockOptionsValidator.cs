// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Microsoft.Extensions.Options;

namespace SharpVault.Application.Features.Users.Scheduling;

public sealed class ScheduledLockOptionsValidator : IValidateOptions<ScheduledLockOptions>
{
    internal const string InitialDelayInvalid = "ScheduledLocks:InitialDelay must be between 0 and 10 minutes.";
    internal const string IntervalInvalid = "ScheduledLocks:Interval must be between 10 seconds and 15 minutes.";
    internal const string LeaseDurationInvalid = "ScheduledLocks:LeaseDuration must be between 30 seconds and 30 minutes.";
    internal const string LeaseDurationNotLongerThanInterval = "ScheduledLocks:LeaseDuration must be longer than ScheduledLocks:Interval.";

    private static readonly TimeSpan MaxInitialDelay = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan MinInterval = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan MaxInterval = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan MinLeaseDuration = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan MaxLeaseDuration = TimeSpan.FromMinutes(30);

    public ValidateOptionsResult Validate(string? name, ScheduledLockOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var failures = new List<string>();
        if (options.InitialDelay < TimeSpan.Zero || options.InitialDelay > MaxInitialDelay)
        {
            failures.Add(InitialDelayInvalid);
        }

        if (options.Interval < MinInterval || options.Interval > MaxInterval)
        {
            failures.Add(IntervalInvalid);
        }

        if (options.LeaseDuration < MinLeaseDuration || options.LeaseDuration > MaxLeaseDuration)
        {
            failures.Add(LeaseDurationInvalid);
        }
        else if (options.LeaseDuration <= options.Interval)
        {
            failures.Add(LeaseDurationNotLongerThanInterval);
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
