// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace SharpVault.Web.DataProtection;

public static class WebDataProtectionGuard
{
    private const string HttpsScheme = "https";
    private const string RootPath = "/";
    private const string KeysPathPrefix = "/keys/";

    public static WebDataProtectionTarget EnsureAllowed(IConfiguration configuration, IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(environment);

        var tableText = configuration[WebDataProtectionSettings.TableServiceUriKey];
        var keyText = configuration[WebDataProtectionSettings.KeyVaultKeyIdKey];
        var isDevelopment = environment.IsDevelopment();
        var hasTable = !string.IsNullOrWhiteSpace(tableText);
        var hasKey = !string.IsNullOrWhiteSpace(keyText);

        if (!isDevelopment && !hasTable)
        {
            throw new InvalidOperationException(WebDataProtectionMessages.TableServiceUriRequired);
        }

        if (!isDevelopment && !hasKey)
        {
            throw new InvalidOperationException(WebDataProtectionMessages.KeyVaultKeyIdRequired);
        }

        if (hasKey && !hasTable)
        {
            throw new InvalidOperationException(WebDataProtectionMessages.KeyVaultKeyIdWithoutTable);
        }

        return new WebDataProtectionTarget(
            hasTable ? ParseTableServiceUri(tableText) : null,
            hasKey ? ParseKeyVaultKeyId(keyText) : null);
    }

    private static Uri ParseTableServiceUri(string? text)
    {
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri))
        {
            throw new InvalidOperationException(WebDataProtectionMessages.TableServiceUriInvalid);
        }

        var isPlainRoot = uri.Scheme == HttpsScheme && uri.AbsolutePath == RootPath && HasNoQueryUserInfoOrFragment(uri);
        return isPlainRoot
            ? uri
            : throw new InvalidOperationException(WebDataProtectionMessages.TableServiceUriInvalid);
    }

    private static Uri ParseKeyVaultKeyId(string? text)
    {
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri))
        {
            throw new InvalidOperationException(WebDataProtectionMessages.KeyVaultKeyIdInvalid);
        }

        var isKeyPath = uri.Scheme == HttpsScheme
            && uri.AbsolutePath.StartsWith(KeysPathPrefix, StringComparison.Ordinal)
            && HasNoQueryUserInfoOrFragment(uri);
        return isKeyPath
            ? uri
            : throw new InvalidOperationException(WebDataProtectionMessages.KeyVaultKeyIdInvalid);
    }

    private static bool HasNoQueryUserInfoOrFragment(Uri uri) =>
        uri.Query.Length == 0 && uri.UserInfo.Length == 0 && uri.Fragment.Length == 0;
}
