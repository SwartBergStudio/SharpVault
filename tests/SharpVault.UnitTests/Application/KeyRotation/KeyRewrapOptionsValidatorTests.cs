// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using SharpVault.Application.Features.KeyRotation;

namespace SharpVault.UnitTests.Application.KeyRotation;

public sealed class KeyRewrapOptionsValidatorTests
{
    private static readonly KeyRewrapOptionsValidator Validator = new();

    [Fact]
    public void KeyRewrapOptionsValidator_DefaultOptions_Pass()
    {
        var result = Validator.Validate(null, new KeyRewrapOptions());

        Assert.True(result.Succeeded);
    }

    [Theory]
    [InlineData("InitialDelay", 0, true)]
    [InlineData("InitialDelay", 3600, true)]
    [InlineData("InitialDelay", -1, false)]
    [InlineData("InitialDelay", 3601, false)]
    [InlineData("Interval", 59, false)]
    [InlineData("Interval", 60, true)]
    [InlineData("Interval", 86400, true)]
    [InlineData("Interval", 86401, false)]
    [InlineData("LeaseDuration", 59, false)]
    [InlineData("LeaseDuration", 60, true)]
    [InlineData("LeaseDuration", 1800, true)]
    [InlineData("LeaseDuration", 1801, false)]
    [InlineData("MaxKeysPerRun", 99, false)]
    [InlineData("MaxKeysPerRun", 100, true)]
    [InlineData("MaxKeysPerRun", 10000, true)]
    [InlineData("MaxKeysPerRun", 10001, false)]
    [InlineData("RecheckInterval", 3599, false)]
    [InlineData("RecheckInterval", 3600, true)]
    [InlineData("RecheckInterval", 604800, true)]
    [InlineData("RecheckInterval", 604801, false)]
    public void KeyRewrapOptionsValidator_Rules(string property, int value, bool valid)
    {
        var options = Apply(property, value);

        var result = Validator.Validate(null, options);

        Assert.Equal(valid, result.Succeeded);
        if (!valid)
        {
            var failure = Assert.Single(result.Failures?.ToList() ?? []);
            Assert.StartsWith("KeyRewrap:" + property, failure, StringComparison.Ordinal);
        }
    }

    private static KeyRewrapOptions Apply(string property, int value)
    {
        var options = new KeyRewrapOptions();
        switch (property)
        {
            case "InitialDelay":
                options.InitialDelay = TimeSpan.FromSeconds(value);
                break;
            case "Interval":
                options.Interval = TimeSpan.FromSeconds(value);
                break;
            case "LeaseDuration":
                options.LeaseDuration = TimeSpan.FromSeconds(value);
                break;
            case "MaxKeysPerRun":
                options.MaxKeysPerRun = value;
                break;
            case "RecheckInterval":
                options.RecheckInterval = TimeSpan.FromSeconds(value);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(property), property, null);
        }

        return options;
    }
}
