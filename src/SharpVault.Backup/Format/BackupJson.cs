// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Text.Json;
using System.Text.Json.Nodes;
using SharpVault.Backup.Errors;

namespace SharpVault.Backup.Format;

public static class BackupJson
{
    public static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    private static readonly JsonDocumentOptions StrictDocument = new() { AllowDuplicateProperties = false };

    public static JsonNode ParseStrict(ReadOnlySpan<byte> utf8Json)
    {
        try
        {
            return JsonNode.Parse(utf8Json, null, StrictDocument) ?? throw new BackupIntegrityException();
        }
        catch (JsonException)
        {
            throw new BackupIntegrityException();
        }
    }
}
