// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using BenchmarkDotNet.Attributes;
using SharpVault.Application.Features.Audit.Common;
using SharpVault.Domain.Audit;

namespace SharpVault.Benchmarks.Audit;

[MemoryDiagnoser]
public class AuditCsvBenchmarks
{
    private const int RowCount = 5000;
    private const int ActorCount = 50;

    private IReadOnlyList<AuditEntry> _entries = [];
    private IReadOnlyDictionary<Guid, string> _names = new Dictionary<Guid, string>();

    [GlobalSetup]
    public void Setup()
    {
        var actors = Enumerable.Range(0, ActorCount).Select(_ => Guid.NewGuid()).ToList();
        _names = actors.ToDictionary(actor => actor, actor => $"User {actor:N}"[..12]);
        var start = new DateTimeOffset(2026, 3, 1, 0, 0, 0, TimeSpan.Zero);
        _entries = Enumerable.Range(0, RowCount)
            .Select(index => new AuditEntry
            {
                Id = Guid.NewGuid(),
                EventType = AuditEventType.SecretCreated,
                ActorId = actors[index % ActorCount],
                OccurredAt = start.AddSeconds(index),
                TargetId = Guid.NewGuid().ToString("D"),
                OwnerId = actors[(index + 1) % ActorCount],
                SecretId = Guid.NewGuid(),
                Reason = "Quarterly review, batch 3",
                IpAddress = "198.51.100.4",
                UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64)",
            })
            .ToList();
    }

    [Benchmark]
    public string Write5000Rows() => AuditCsvWriter.Write(_entries, _names);
}
