// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

namespace SharpVault.Application.Features.KeyRotation;

public interface IDataKeyRewrapper
{
    Task<DataKeyRewrapResult> RunOnceAsync(CancellationToken cancellationToken);
}
