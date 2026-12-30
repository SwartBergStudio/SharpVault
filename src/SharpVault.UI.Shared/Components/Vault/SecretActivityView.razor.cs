// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using SharpVault.Dtos.Audit;
using SharpVault.UI.Shared.Components.Base;
using SharpVault.UI.Shared.Services;
using SharpVault.UI.Shared.Services.Clients;

namespace SharpVault.UI.Shared.Components.Vault;

public sealed partial class SecretActivityView
{
    public const string LoadMoreFailedText = "More activity could not be loaded. Try again.";

    private readonly List<SecretActivityDto> _rows = [];
    private string? _continuation;
    private bool _notFound;

    [Parameter, EditorRequired]
    public Guid SecretId { get; set; }

    [Inject]
    private ISecretActivityApiClient Activity { get; set; } = default!;

    protected override async Task<ApiResponse<SecretActivityPageDto>> LoadAsync(CancellationToken cancellationToken)
    {
        _notFound = false;
        var response = await Activity.ListAsync(SecretId, null, cancellationToken);
        if (response.Status == ApiCallStatus.NotFound)
        {
            _notFound = true;
        }

        if (response.Status == ApiCallStatus.Success && response.Value is not null)
        {
            _rows.Clear();
            _rows.AddRange(response.Value.Items);
            _continuation = response.Value.ContinuationToken;
            LoadMoreFailed = false;
        }

        return response;
    }

    protected override bool IsEmpty(SecretActivityPageDto value) =>
        value.Items.Count == 0 && value.ContinuationToken is null;

    private static string ActorText(SecretActivityDto entry) => entry.ActorName ?? entry.ActorId.ToString("D");

    private static string? RecipientText(SecretActivityDto entry) => entry.RecipientName ?? entry.RecipientId?.ToString("D");

    private Task HandleRetry(MouseEventArgs args) => ReloadAsync();

    private Task HandleLoadMore(MouseEventArgs args)
    {
        var token = _continuation;
        if (token is null)
        {
            return Task.CompletedTask;
        }

        return RunLoadMoreAsync(
            cancellationToken => Activity.ListAsync(SecretId, token, cancellationToken),
            AppendPage,
            LoadMoreFailedText);
    }

    private void AppendPage(SecretActivityPageDto page)
    {
        _rows.AddRange(page.Items);
        _continuation = page.ContinuationToken;
    }
}
