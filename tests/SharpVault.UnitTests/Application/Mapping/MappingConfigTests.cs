// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Mapster;
using Microsoft.Extensions.DependencyInjection;
using SharpVault.Application.Mapping;
using SharpVault.Domain.Users;
using SharpVault.Dtos.Users;

namespace SharpVault.UnitTests.Application.Mapping;

public sealed class MappingConfigTests
{
    private const int HostStarts = 20_000;
    private const int Mappers = 8;

    [Fact]
    public async Task AddApplicationMappings_HostsStartWhileAnotherHostMaps_NothingFails()
    {
        new ServiceCollection().AddApplicationMappings();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var mapping = Enumerable.Range(0, Mappers).Select(_ => Task.Run(() => MapUntilStopped(stop.Token))).ToArray();

        var starting = Record.Exception(() =>
        {
            for (var i = 0; i < HostStarts; i++)
            {
                new ServiceCollection().AddApplicationMappings();
            }
        });
        await stop.CancelAsync();
        var failures = await Task.WhenAll(mapping);

        Assert.Null(starting);
        Assert.All(failures, Assert.Null);
    }

    private static Exception? MapUntilStopped(CancellationToken stop) => Record.Exception(() =>
    {
        var user = new User { Id = Guid.NewGuid(), DisplayName = "Mapped", Status = UserStatus.Active };
        while (!stop.IsCancellationRequested)
        {
            Assert.Equal(user.DisplayName, user.Adapt<UserSummaryDto>().DisplayName);
        }
    });
}
