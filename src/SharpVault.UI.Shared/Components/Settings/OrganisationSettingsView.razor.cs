// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using SharpVault.Dtos.Settings;
using SharpVault.UI.Shared.Components.Base;
using SharpVault.UI.Shared.Components.Common;
using SharpVault.UI.Shared.Components.Vault;
using SharpVault.UI.Shared.Services;
using SharpVault.UI.Shared.Services.Clients;
using SharpVault.UI.Shared.Services.Users;

namespace SharpVault.UI.Shared.Components.Settings;

public sealed partial class OrganisationSettingsView
{
    public const string ConflictText = "These settings were changed by someone else. Your edits are kept. Reload the saved settings, then apply your change again.";
    public const string SavedText = "Settings saved.";
    public const string FieldsInvalidText = "Check the highlighted fields.";

    private readonly OrganisationSettingsForm _form = new();
    private readonly StatusMessage _status = new();
    private string _concurrencyToken = string.Empty;
    private bool _forbidden;
    private bool _linksAvailable;
    private bool _conflict;
    private bool _saved;

    [Inject]
    private ICurrentUserAccessor CurrentUserAccessor { get; set; } = default!;

    [Inject]
    private IAdminSettingsApiClient SettingsClient { get; set; } = default!;

    protected override async Task<ApiResponse<OrganisationSettingsDto>> LoadAsync(CancellationToken cancellationToken)
    {
        var current = await CurrentUserAccessor.GetAsync(cancellationToken);
        if (current.Status != ApiCallStatus.Success || current.Value is null)
        {
            return new ApiResponse<OrganisationSettingsDto>(current.Status, null);
        }

        _forbidden = !current.Value.IsAdmin;
        if (_forbidden)
        {
            return ApiResponse<OrganisationSettingsDto>.Success(new OrganisationSettingsDto());
        }

        var response = await SettingsClient.GetAsync(cancellationToken);
        if (response.Status == ApiCallStatus.Success && response.Value is { } settings)
        {
            ApplySettings(settings);
        }

        return response;
    }

    private static string HelpFor(SettingsNumber rule, string text) => rule.TryParse(text, out _) ? rule.HelpText : rule.ErrorText;

    private void ApplySettings(OrganisationSettingsDto settings)
    {
        _form.Load(settings);
        _linksAvailable = settings.OneTimeLinksAvailable;
        _concurrencyToken = settings.ConcurrencyToken;
    }

    private void SetAllowGuests(bool value) => _form.AllowGuests = value;

    private void SetLinksEnabled(bool value) => _form.OneTimeLinksEnabled = value;

    private void SetLinkMaxLifetime(string value) => _form.LinkMaxLifetimeText = value;

    private void SetTransferRequestLifetime(string value) => _form.TransferRequestLifetimeText = value;

    private void SetIdleLockTimeout(string value) => _form.IdleLockTimeoutText = value;

    private void SetClipboardClearDelay(string value) => _form.ClipboardClearDelayText = value;

    private Task HandleSaveAsync(MouseEventArgs args)
    {
        _conflict = false;
        _saved = false;
        _status.Clear();
        if (!_form.TryBuild(out var request))
        {
            _status.Show(FieldsInvalidText, AlertKind.Danger);
            return Task.CompletedTask;
        }

        var token = _concurrencyToken;
        return RunApiCommandAsync(
            cancellationToken => SettingsClient.UpdateAsync(request, token, cancellationToken),
            ApplySaveAsync,
            () => _status.Show(VaultStatusText.FailedText, AlertKind.Danger));
    }

    private Task ApplySaveAsync(ApiResponse<OrganisationSettingsDto> response)
    {
        if (response.Status == ApiCallStatus.Conflict)
        {
            _conflict = true;
            return Task.CompletedTask;
        }

        if (response.Status != ApiCallStatus.Success || response.Value is not { } saved)
        {
            _status.Show(VaultStatusText.For(response), AlertKind.Danger);
            return Task.CompletedTask;
        }

        CurrentUserAccessor.Invalidate();
        ApplySettings(saved);
        _saved = true;
        return Task.CompletedTask;
    }

    private Task HandleReloadAsync(MouseEventArgs args)
    {
        _conflict = false;
        _saved = false;
        _status.Clear();
        return ReloadAsync();
    }
}
