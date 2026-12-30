// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Microsoft.Extensions.Options;
using SharpVault.Backup.Crypto;

namespace SharpVault.Backup.Options;

public sealed class BackupKeyOptionsValidator : IValidateOptions<BackupKeyOptions>
{
    public ValidateOptionsResult Validate(string? name, BackupKeyOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        return BackupKeyText.IsValid(options.Key)
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(BackupMessages.KeyInvalid);
    }
}
