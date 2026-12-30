// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Diagnostics.Metrics;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SharpVault.Application.Common.Interfaces;
using SharpVault.Application.Features.Transfers.Job;
using SharpVault.Infrastructure.Transfers;
using SharpVault.IntegrationTests.ApiTests.Transfers.Crash;
using SharpVault.IntegrationTests.Authentication;
using SharpVault.IntegrationTests.Factories;
using SharpVault.IntegrationTests.Support.Diagnostics;

namespace SharpVault.IntegrationTests.ApiTests.Transfers;

[Collection(nameof(StorageTestGroup))]
public sealed class TransferStepFailureMetricTests(ApiTestFactory factory) : TransferTestBase(factory)
{
    private const string TransferInstrument = "sharpvault.transfer.step_failures";
    private const string StateKey = "state";

    private static TestUser[] AllParticipants => [TestUsers.Admin, TestUsers.SecondAdmin, TestUsers.User, TestUsers.OtherUser];

    [Fact]
    [Trait("Category", "Security")]
    public async Task TransferRunner_StepFails_CountsByStateOnly()
    {
        var token = TestContext.Current.CancellationToken;
        var failing = false;
        using var meters = new CapturingMeterFactory();
        using var capture = new MetricCapture(meters);
        UseHost(Factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IMeterFactory>(meters);
            services.Replace(ServiceDescriptor.Singleton<ITransferStagingStore>(sp =>
                HookProxy.Wrap<ITransferStagingStore>(
                    ActivatorUtilities.CreateInstance<TableTransferStagingStore>(sp),
                    (_, _) => failing
                        ? throw new InvalidOperationException("Simulated staging failure for the metric test.")
                        : Task.CompletedTask)));
        })));
        await WarmUpAllAsync(AllParticipants);
        await SeedVaultAsync(TestUsers.User, secretCount: 1, folderCount: 0);
        var transfer = await RequestAsync(TestUsers.Admin, TestUsers.User, TestUsers.OtherUser);
        await ApproveAsync(TestUsers.SecondAdmin, transfer);
        failing = true;

        await Runner.RunOnceAsync(token);

        var stored = await Host.Services.GetRequiredService<ITransferJobStore>().GetAsync(transfer.Id, token);
        Assert.NotNull(stored);
        var failure = Assert.Single(capture.Measurements, measurement => measurement.Instrument == TransferInstrument);
        Assert.Equal(1, failure.Value);
        Assert.Equal(StateKey, Assert.Single(failure.Tags.Keys));
        Assert.Equal(stored.Value.State.ToString(), (string?)failure.Tags[StateKey]);
    }
}
