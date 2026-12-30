// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using System.Reflection;
using SharpVault.Backup.Format;
using SharpVault.Infrastructure.Storage;

namespace SharpVault.UnitTests.DataBackup;

[Collection(nameof(BackupUnitGroup))]
public sealed class TablePlanTests
{
    [Fact]
    public void TablePlan_CoversEveryTableName()
    {
        var planned = TablePlan.IncludedTables.Concat(TablePlan.ExcludedTables).ToList();

        Assert.Empty(TableNames.All.Except(planned, StringComparer.Ordinal));
        Assert.Equal(planned.Count, planned.Distinct(StringComparer.Ordinal).Count());
        Assert.Null(Record.Exception(TablePlan.EnsureEveryTableIsPlanned));
    }
}

[Collection(nameof(BackupUnitGroup))]
public sealed class TableEntityTypesTests
{
    private static readonly Type[] FloatingPointTypes = [typeof(double), typeof(float), typeof(decimal), typeof(double?), typeof(float?), typeof(decimal?)];

    [Fact]
    public void TableEntities_HaveNoFloatingPointColumns()
    {
        var entities = typeof(TableNames).Assembly.GetTypes()
            .Where(type => type.Name.EndsWith("TableEntity", StringComparison.Ordinal))
            .ToList();

        Assert.NotEmpty(entities);
        var offenders = entities
            .SelectMany(type => type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(property => FloatingPointTypes.Contains(property.PropertyType))
                .Select(property => type.FullName + "." + property.Name))
            .ToList();

        Assert.Empty(offenders);
    }
}
