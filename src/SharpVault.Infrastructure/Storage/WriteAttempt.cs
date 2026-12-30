// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Azure.Core.Pipeline;

namespace SharpVault.Infrastructure.Storage;

internal sealed class WriteAttempt
{
    public const string PropertyName = "SharpVault.WriteAttempt";

    public bool WasResent { get; private set; }

    public IDisposable Track() =>
        HttpPipeline.CreateHttpMessagePropertiesScope(new Dictionary<string, object?> { [PropertyName] = this });

    public void MarkResent() => WasResent = true;
}
