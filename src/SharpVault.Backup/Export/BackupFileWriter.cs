// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Security.Cryptography;
using System.Text;
using Azure.Data.Tables;
using SharpVault.Backup.Crypto;
using SharpVault.Backup.Errors;
using SharpVault.Backup.Files;
using SharpVault.Backup.Format;

namespace SharpVault.Backup.Export;

public sealed class BackupFileWriter(string directory, Guid backupId, BackupKeySet keys) : IDisposable
{
    private const string KeyIdColumn = "DataKeyId";
    private const char RowSeparator = '\n';

    private readonly MemoryStream _buffer = new();
    private readonly HashSet<string> _keyIds = new(StringComparer.Ordinal);
    private BackupTableEntry? _table;
    private long _rowsInFile;
    private int _fileNumber;

    public List<BackupTableEntry> Tables { get; } = [];

    public List<string> KeyIds => [.. _keyIds.Order(StringComparer.Ordinal)];

    public void BeginTable(string tableName)
    {
        _table = new BackupTableEntry { Name = tableName };
        _fileNumber = 0;
        Tables.Add(_table);
    }

    public void AddRow(TableEntity row)
    {
        ArgumentNullException.ThrowIfNull(row);

        var line = EncodeLine(row);
        if (_rowsInFile == BackupFormat.MaxRowsPerFile || _buffer.Length + line.Length > BackupFormat.MaxBytesPerFile)
        {
            Flush();
        }

        _buffer.Write(line);
        CryptographicOperations.ZeroMemory(line);
        _rowsInFile++;
        RecordKeyId(row);
    }

    public void EndTable() => Flush();

    public void Dispose() => _buffer.Dispose();

    private void Flush()
    {
        if (_rowsInFile == 0)
        {
            return;
        }

        var table = _table ?? throw new InvalidOperationException();
        _fileNumber++;
        var fileName = BackupPaths.DataFileName(table.Name, _fileNumber);
        var plaintext = _buffer.GetBuffer().AsSpan(0, checked((int)_buffer.Length));
        var sealedFile = BackupCrypto.EncryptFile(keys, backupId, fileName, plaintext);
        CryptographicOperations.ZeroMemory(plaintext);
        _buffer.SetLength(0);

        BackupFileStore.WriteNew(BackupPaths.ResolveDataFile(directory, fileName), sealedFile);
        table.Files.Add(new BackupFileEntry
        {
            Name = fileName,
            Rows = _rowsInFile,
            Bytes = sealedFile.Length,
            Sha256 = Convert.ToHexStringLower(SHA256.HashData(sealedFile)),
        });
        table.Rows += _rowsInFile;
        _rowsInFile = 0;
    }

    private static byte[] EncodeLine(TableEntity row)
    {
        var json = string.Concat(RowCodec.Encode(row).ToJsonString(), RowSeparator);
        return Encoding.UTF8.GetBytes(json);
    }

    private void RecordKeyId(TableEntity row)
    {
        if (!row.TryGetValue(KeyIdColumn, out var value) || value is not string keyId || keyId.Length == 0)
        {
            return;
        }

        _keyIds.Add(keyId);
        if (_keyIds.Count > BackupFormat.MaxKeyIds)
        {
            throw new BackupFailedException(BackupMessages.TooManyKeyIds);
        }
    }
}
