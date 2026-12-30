// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Text;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using SharpVault.Dtos.Audit;
using SharpVault.UI.Shared.Components.Base;
using SharpVault.UI.Shared.Components.Common;
using SharpVault.UI.Shared.Components.Vault;
using SharpVault.UI.Shared.Services;
using SharpVault.UI.Shared.Services.Clients;
using SharpVault.UI.Shared.Services.Downloads;
using SharpVault.UI.Shared.Services.Users;

namespace SharpVault.UI.Shared.Components.Audit;

public sealed partial class AuditLogView
{
    public const int PageSize = 50;
    public const string CsvContentType = "text/csv";
    public const string LoadMoreFailedText = "More entries could not be loaded. Try again.";

    private static readonly byte[] Utf8Bom = Encoding.UTF8.GetPreamble();

    private readonly List<AuditEntryDto> _rows = [];
    private readonly StatusMessage _status = new();
    private string _fromText = string.Empty;
    private string _toText = string.Empty;
    private string _eventType = string.Empty;
    private string? _continuation;
    private Guid? _userId;
    private AuditSearchFilter? _applied;
    private AuditDateCheck? _check;
    private AuditExportDto? _truncation;
    private bool _forbidden;

    [Parameter]
    public Guid? UserId { get; set; }

    [Inject]
    private ICurrentUserAccessor CurrentUserAccessor { get; set; } = default!;

    [Inject]
    private IAuditApiClient Audit { get; set; } = default!;

    [Inject]
    private IFileDownloader Downloader { get; set; } = default!;

    [Inject]
    private TimeProvider Time { get; set; } = default!;

    private string? EventTypeOrNull => string.IsNullOrEmpty(_eventType) ? null : _eventType;

    private string? FromHelp => _check?.FromError ?? AuditDateInput.HelpText;

    private string? ToHelp => _check?.ToError ?? AuditDateInput.HelpText;

    protected override void OnInitialized()
    {
        var today = DateOnly.FromDateTime(Time.GetUtcNow().UtcDateTime);
        _toText = AuditDateInput.Text(today);
        _fromText = AuditDateInput.Text(today.AddDays(-AuditDateInput.DefaultLookbackDays));
        _userId = UserId;
    }

    protected override async Task<ApiResponse<AuditPageDto>> LoadAsync(CancellationToken cancellationToken)
    {
        var current = await CurrentUserAccessor.GetAsync(cancellationToken);
        if (current.Status != ApiCallStatus.Success || current.Value is null)
        {
            return new ApiResponse<AuditPageDto>(current.Status, null);
        }

        _forbidden = !current.Value.IsAdmin;
        if (_forbidden)
        {
            return ApiResponse<AuditPageDto>.Success(new AuditPageDto());
        }

        var check = AuditDateInput.Check(_fromText, _toText);
        if (!check.IsValid)
        {
            return ApiResponse<AuditPageDto>.Invalid(null);
        }

        var filter = new AuditSearchFilter(check.From, check.To, _userId, EventTypeOrNull);
        var response = await Audit.SearchAsync(filter.From, filter.To, filter.UserId, filter.EventType, null, cancellationToken);
        if (response.Status == ApiCallStatus.Success && response.Value is not null)
        {
            _applied = filter;
            _rows.Clear();
            _rows.AddRange(response.Value.Items);
            _continuation = response.Value.ContinuationToken;
            LoadMoreFailed = false;
        }

        return response;
    }

    protected override bool IsEmpty(AuditPageDto value) =>
        !_forbidden && value.Items.Count == 0 && value.ContinuationToken is null;

    protected override void OnAccessDenied()
    {
        _rows.Clear();
        _continuation = null;
        _applied = null;
        base.OnAccessDenied();
    }

    private void HandleFromChanged(string value)
    {
        _fromText = value;
        DropResults();
    }

    private void HandleToChanged(string value)
    {
        _toText = value;
        DropResults();
    }

    private void HandleEventTypeChanged(string value)
    {
        _eventType = value;
        DropResults();
    }

    private Task HandleClearUser(MouseEventArgs args)
    {
        _userId = null;
        DropResults();
        return Task.CompletedTask;
    }

    private void DropResults()
    {
        _continuation = null;
        _applied = null;
        _check = null;
        LoadMoreFailed = false;
    }

    private Task HandleSearch(MouseEventArgs args)
    {
        _check = AuditDateInput.Check(_fromText, _toText);
        return _check.IsValid ? ReloadAsync() : Task.CompletedTask;
    }

    private Task HandleLoadMore(MouseEventArgs args)
    {
        var token = _continuation;
        var filter = _applied;
        if (token is null || filter is null)
        {
            return Task.CompletedTask;
        }

        return RunLoadMoreAsync(
            cancellationToken => Audit.SearchAsync(filter.From, filter.To, filter.UserId, filter.EventType, token, cancellationToken),
            page => AppendPage(filter, page),
            LoadMoreFailedText);
    }

    private void AppendPage(AuditSearchFilter filter, AuditPageDto page)
    {
        if (!ReferenceEquals(_applied, filter))
        {
            return;
        }

        _rows.AddRange(page.Items);
        _continuation = page.ContinuationToken;
    }

    private Task HandleExport(MouseEventArgs args)
    {
        _check = AuditDateInput.Check(_fromText, _toText);
        if (!_check.IsValid)
        {
            return Task.CompletedTask;
        }

        var filter = new AuditSearchFilter(_check.From, _check.To, _userId, EventTypeOrNull);
        _truncation = null;
        _status.Clear();
        return RunApiCommandAsync(
            cancellationToken => Audit.ExportAsync(filter.From, filter.To, filter.UserId, filter.EventType, cancellationToken),
            ApplyExportAsync,
            () => _status.Show(VaultStatusText.FailedText, AlertKind.Danger));
    }

    private async Task ApplyExportAsync(ApiResponse<AuditExportDto> response)
    {
        if (response.Status != ApiCallStatus.Success || response.Value is not { } export)
        {
            _status.Show(VaultStatusText.For(response), AlertKind.Danger);
            return;
        }

        await using var content = CsvStream(export.Csv);
        await Downloader.DownloadAsync(export.FileName, CsvContentType, content, Cts.Token);
        _truncation = export.IsTruncated ? export : null;
    }

    private static MemoryStream CsvStream(string csv)
    {
        var body = Encoding.UTF8.GetBytes(csv);
        var stream = new MemoryStream(Utf8Bom.Length + body.Length);
        stream.Write(Utf8Bom);
        stream.Write(body);
        stream.Position = 0;
        return stream;
    }

    private static string TruncationText(AuditExportDto export) =>
        export.CompleteFrom is { } completeFrom
            ? $"The export holds the newest {export.RowCount} entries. Entries from {StampText.For(completeFrom)} onward are complete."
            : $"The export holds the newest {export.RowCount} entries. Older entries are not in the file.";

    private static string ActorText(AuditEntryDto entry) => entry.ActorName ?? entry.ActorId.ToString("D");

    private static string? TargetText(AuditEntryDto entry) => entry.TargetName ?? entry.TargetId;

    private static string? OwnerText(AuditEntryDto entry) => entry.OwnerName ?? entry.OwnerId?.ToString("D");

    private static string? RecipientText(AuditEntryDto entry) => entry.RecipientName ?? entry.RecipientId?.ToString("D");
}
