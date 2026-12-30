// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using SharpVault.Dtos.Audit;
using SharpVault.UI.Shared.Services;
using SharpVault.UI.Shared.Services.Clients;
using SharpVault.UI.Shared.Services.Downloads;
using SharpVault.UnitTests.Support.Theme;

namespace SharpVault.UnitTests.UiShared.Audit;

public class AuditUiTestContext : ShellTestContext
{
    public const string ToText = "2026-03-07";

    public AuditUiTestContext()
    {
        Audit = Substitute.For<IAuditApiClient>();
        Downloader = Substitute.For<IFileDownloader>();
        Activity = Substitute.For<ISecretActivityApiClient>();
        Services.AddSingleton(Audit);
        Services.AddSingleton(Downloader);
        Services.AddSingleton(Activity);
        Services.AddSingleton<TimeProvider>(new FakeTimeProvider(new DateTimeOffset(2026, 3, 7, 12, 0, 0, TimeSpan.Zero)));
    }

    public IAuditApiClient Audit { get; }

    public IFileDownloader Downloader { get; }

    public ISecretActivityApiClient Activity { get; }

    public void SearchReturnsFirstPage(AuditPageDto page) =>
        Audit.SearchAsync(Arg.Any<DateOnly>(), Arg.Any<DateOnly>(), Arg.Any<Guid?>(), Arg.Any<string?>(), Arg.Is<string?>(token => token == null), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(ApiResponse<AuditPageDto>.Success(page)));

    public void SearchReturnsPageForToken(string token, AuditPageDto page) =>
        Audit.SearchAsync(Arg.Any<DateOnly>(), Arg.Any<DateOnly>(), Arg.Any<Guid?>(), Arg.Any<string?>(), Arg.Is<string?>(value => value == token), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(ApiResponse<AuditPageDto>.Success(page)));

    public static AuditEntryDto Row(string actor = "Ada") =>
        new()
        {
            OccurredAt = new DateTimeOffset(2026, 3, 2, 9, 0, 0, TimeSpan.Zero),
            EventType = AuditEventTypeDto.SecretCreated,
            ActorId = Guid.NewGuid(),
            ActorName = actor,
        };
}
