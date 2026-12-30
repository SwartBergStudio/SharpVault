// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Azure.Core;
using Azure.Core.Pipeline;

namespace SharpVault.Infrastructure.Storage;

internal sealed class WriteAttemptPolicy : HttpPipelineSynchronousPolicy
{
    public override void OnSendingRequest(HttpMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);

        if (message.ProcessingContext.RetryNumber > 0
            && message.TryGetProperty(WriteAttempt.PropertyName, out var value)
            && value is WriteAttempt attempt)
        {
            attempt.MarkResent();
        }
    }
}
