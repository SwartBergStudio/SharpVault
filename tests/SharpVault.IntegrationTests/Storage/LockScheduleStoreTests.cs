// SharpVault - Copyright (c) SwartBergStudio.
// Licensed under the GNU Affero General Public License v3.0. See LICENSE in the project root.

using SharpVault.Application.Common.Models;
using SharpVault.Domain.Users;
using SharpVault.Infrastructure.Users;
using SharpVault.IntegrationTests.ApiTests;
using SharpVault.IntegrationTests.Factories;

namespace SharpVault.IntegrationTests.Storage;

[Collection(nameof(StorageTestGroup))]
[Trait("Category", "Security")]
public sealed class LockScheduleStoreTests(ApiTestFactory factory) : BaseIntegrationTest(factory)
{
    private static readonly DateTimeOffset Base = new(2027, 1, 4, 8, 0, 0, TimeSpan.Zero);

    private TableLockScheduleStore Store => new(Factory.StorageAdminClient);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task LockSchedule_StorageRoundTrip_KeepsEveryField()
    {
        var schedule = Schedule(Guid.NewGuid(), Base.AddDays(2), "Ontslag: laaste dag ü");

        Assert.Equal(StoreWriteResult.Written, await Store.AddAsync(schedule, Token));

        var stored = Assert.Single(await Store.ListDueAsync(Base.AddDays(3), 100, Token));
        Assert.Equal(schedule.Id, stored.Id);
        Assert.Equal(schedule.UserId, stored.UserId);
        Assert.Equal(schedule.LockAt, stored.LockAt);
        Assert.Equal(schedule.ScheduledBy, stored.ScheduledBy);
        Assert.Equal(schedule.ScheduledAt, stored.ScheduledAt);
        Assert.Equal(schedule.Category, stored.Category);
        Assert.Equal(schedule.Reason, stored.Reason);
    }

    [Fact]
    public async Task ListDue_ReturnsDueRowsInTimeOrderAndSkipsFutureRows()
    {
        var late = Schedule(Guid.NewGuid(), Base.AddMinutes(-1));
        var early = Schedule(Guid.NewGuid(), Base.AddMinutes(-10));
        var middle = Schedule(Guid.NewGuid(), Base.AddMinutes(-5));
        var future = Schedule(Guid.NewGuid(), Base.AddMinutes(5));
        foreach (var schedule in new[] { late, future, early, middle })
        {
            await Store.AddAsync(schedule, Token);
        }

        var due = await Store.ListDueAsync(Base, 100, Token);

        Assert.Equal(new[] { early.Id, middle.Id, late.Id }, due.Select(schedule => schedule.Id).ToArray());
    }

    [Fact]
    public async Task ListDue_LimitReturnsTheEarliestRows()
    {
        var first = Schedule(Guid.NewGuid(), Base.AddMinutes(-10));
        var second = Schedule(Guid.NewGuid(), Base.AddMinutes(-9));
        var third = Schedule(Guid.NewGuid(), Base.AddMinutes(-8));
        foreach (var schedule in new[] { third, first, second })
        {
            await Store.AddAsync(schedule, Token);
        }

        var due = await Store.ListDueAsync(Base, 2, Token);

        Assert.Equal(new[] { first.Id, second.Id }, due.Select(schedule => schedule.Id).ToArray());
    }

    [Fact]
    public async Task Add_SameScheduleTwice_ReturnsAlreadyExists()
    {
        var schedule = Schedule(Guid.NewGuid(), Base.AddDays(1));
        await Store.AddAsync(schedule, Token);

        var second = await Store.AddAsync(schedule, Token);

        Assert.Equal(StoreWriteResult.AlreadyExists, second);
    }

    [Fact]
    public async Task Delete_RemovesTheRow_AndASecondDeleteIsHarmless()
    {
        var schedule = Schedule(Guid.NewGuid(), Base.AddMinutes(-1));
        await Store.AddAsync(schedule, Token);

        await Store.DeleteAsync(schedule, Token);
        await Store.DeleteAsync(schedule, Token);

        Assert.Empty(await Store.ListDueAsync(Base, 100, Token));
    }

    private static LockSchedule Schedule(Guid userId, DateTimeOffset lockAt, string reason = "Left the company") => new()
    {
        Id = Guid.NewGuid(),
        UserId = userId,
        LockAt = lockAt,
        ScheduledBy = Guid.NewGuid(),
        ScheduledAt = lockAt.AddDays(-1),
        Category = ReasonCategory.LeftCompany,
        Reason = reason,
    };
}
