// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace SharpVault.Web.DataProtection;

public sealed class DataProtectionStartupCheck(
    IDataProtectionProvider protectionProvider,
    IOptions<KeyManagementOptions> keyManagementOptions,
    IHostEnvironment environment) : IHostedService
{
    private const int ProbeByteLength = 32;

    public Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            Probe();
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            throw new InvalidOperationException(WebDataProtectionMessages.KeyRingUnavailable, exception);
        }

        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    private void Probe()
    {
        var protector = protectionProvider.CreateProtector(WebDataProtectionSettings.StartupCheckPurpose);
        var probe = Convert.ToBase64String(RandomNumberGenerator.GetBytes(ProbeByteLength));
        var payload = protector.Protect(probe);
        if (!string.Equals(protector.Unprotect(payload), probe, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(WebDataProtectionMessages.KeyRingRoundTripFailed);
        }

        if (!environment.IsDevelopment())
        {
            VerifyTableBackedAndEncrypted();
        }
    }

    private void VerifyTableBackedAndEncrypted()
    {
        var options = keyManagementOptions.Value;
        if (options.XmlRepository is not TableXmlRepository)
        {
            throw new InvalidOperationException(WebDataProtectionMessages.KeyRingNotTableBacked);
        }

        if (options.XmlEncryptor is null)
        {
            throw new InvalidOperationException(WebDataProtectionMessages.KeyRingNotEncrypted);
        }
    }
}
