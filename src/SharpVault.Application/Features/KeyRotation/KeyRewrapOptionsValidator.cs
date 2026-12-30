// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Microsoft.Extensions.Options;

namespace SharpVault.Application.Features.KeyRotation;

public sealed class KeyRewrapOptionsValidator : IValidateOptions<KeyRewrapOptions>
{
    internal const string InitialDelayInvalid = "KeyRewrap:InitialDelay must be between 0 and 1 hour.";
    internal const string IntervalInvalid = "KeyRewrap:Interval must be between 1 minute and 24 hours.";
    internal const string LeaseDurationInvalid = "KeyRewrap:LeaseDuration must be between 1 and 30 minutes.";
    internal const string MaxKeysPerRunInvalid = "KeyRewrap:MaxKeysPerRun must be between 100 and 10,000.";
    internal const string RecheckIntervalInvalid = "KeyRewrap:RecheckInterval must be between 1 hour and 7 days.";

    private static readonly TimeSpan OneMinute = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan OneHour = TimeSpan.FromHours(1);
    private static readonly TimeSpan OneDay = TimeSpan.FromHours(24);
    private static readonly TimeSpan SevenDays = TimeSpan.FromDays(7);
    private static readonly TimeSpan ThirtyMinutes = TimeSpan.FromMinutes(30);

    private const int MinKeysPerRun = 100;
    private const int MaxKeysPerRunLimit = 10000;

    public ValidateOptionsResult Validate(string? name, KeyRewrapOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var failures = new List<string>();
        if (options.InitialDelay < TimeSpan.Zero || options.InitialDelay > OneHour)
        {
            failures.Add(InitialDelayInvalid);
        }

        if (options.Interval < OneMinute || options.Interval > OneDay)
        {
            failures.Add(IntervalInvalid);
        }

        if (options.LeaseDuration < OneMinute || options.LeaseDuration > ThirtyMinutes)
        {
            failures.Add(LeaseDurationInvalid);
        }

        if (options.MaxKeysPerRun < MinKeysPerRun || options.MaxKeysPerRun > MaxKeysPerRunLimit)
        {
            failures.Add(MaxKeysPerRunInvalid);
        }

        if (options.RecheckInterval < OneHour || options.RecheckInterval > SevenDays)
        {
            failures.Add(RecheckIntervalInvalid);
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
