using AwesomeAssertions;
using Xunit;

namespace ServiceLib.Tests.Services;

public class FireflySubscriptionOrderTests
{
    [Theory]
    [InlineData("c,a,b", "a,x,b,c", "c,a,x,b")]
    [InlineData("c,a,b", "a,x,y,b,c", "c,a,x,y,b")]
    [InlineData("c,a,b", "x,a,b,c", "c,x,a,b")]
    [InlineData("c,a,b", "x,y,a,b,c", "c,x,y,a,b")]
    [InlineData("c,a,b", "a,b,c,x", "c,x,a,b")]
    [InlineData("c,a,b", "x,a,y,b,z,c", "c,x,a,y,b,z")]
    [InlineData("user-one,c,a,user-two,b", "a,x,b,c", "user-one,c,a,x,user-two,b")]
    [InlineData("user-one,c,a,user-two,b", "x,a,b,c", "user-one,c,x,a,user-two,b")]
    [InlineData("", "a,x,b,c", "a,x,b,c")]
    [InlineData("user-one,user-two", "a,x,b,c", "user-one,user-two,a,x,b,c")]
    [InlineData("c,a,b", "b,c,a", "c,a,b")]
    [InlineData("c,a,b", "", "c,a,b")]
    public void NewGroups_ShouldFollowApiNeighborsWithoutReorderingExistingGroups(
        string localOrder, string apiOrder, string expectedOrder)
    {
        var existingItems = CreateExistingItems(localOrder);
        var syncedItems = CreateSyncedItems(apiOrder, existingItems);

        FireflyWorkerService.ReconcileSubscriptionOrder(existingItems, syncedItems);

        var refreshedItems = existingItems.Concat(syncedItems)
            .DistinctBy(item => item.Id)
            .OrderBy(item => item.Sort)
            .ToList();
        refreshedItems.Select(item => item.Remarks).Should().Equal(Split(expectedOrder));
        refreshedItems.Select(item => item.Sort).Should().OnlyHaveUniqueItems();
        FireflyWorkerService.ReconcileSubscriptionOrder(refreshedItems, syncedItems)
            .Should().BeEmpty();
    }

    [Fact]
    public void ExistingGroups_ShouldKeepTheirSavedSortValuesWhenTheApiOnlyReordersOrRenamesThem()
    {
        var existingItems = CreateExistingItems("c,a,b");
        var originalSorts = existingItems.Select(item => item.Sort).ToList();
        var syncedItems = CreateSyncedItems("b,c,a", existingItems);
        syncedItems[0].Remarks = "Renamed B";

        var updates = FireflyWorkerService.ReconcileSubscriptionOrder(existingItems, syncedItems);

        updates.Should().BeEmpty();
        existingItems.Select(item => item.Sort).Should().Equal(originalSorts);
    }

    [Fact]
    public void InsertedGroupOrder_ShouldSurviveDatabaseReloadAndLaterRefreshes()
    {
        using var database = new SQLiteConnection(":memory:");
        database.CreateTable<SubItem>();
        database.InsertAll(CreateExistingItems("c,a,b"));
        var existingItems = database.Table<SubItem>().OrderBy(item => item.Sort).ToList();
        var syncedItems = CreateSyncedItems("a,x,b,c", existingItems);
        var addedItem = syncedItems.Single(item => item.Remarks == "x");
        // New subscriptions are initially appended by ConfigHandler.AddSubItem.
        addedItem.Sort = existingItems.Max(item => item.Sort) + 1;
        database.Insert(addedItem);

        var updates = FireflyWorkerService.ReconcileSubscriptionOrder(existingItems, syncedItems);
        database.UpdateAll(updates, runInTransaction: true).Should().Be(updates.Count);

        var reloadedItems = database.Table<SubItem>().OrderBy(item => item.Sort).ToList();
        reloadedItems.Select(item => item.Remarks).Should().Equal("c", "a", "x", "b");
        var nextRefresh = CreateSyncedItems("a,x,b,c", reloadedItems);
        FireflyWorkerService.ReconcileSubscriptionOrder(reloadedItems, nextRefresh).Should().BeEmpty();

        // A later user move also remains authoritative on subsequent refreshes.
        reloadedItems.Single(item => item.Remarks == "x").Sort = -10;
        database.UpdateAll(reloadedItems, runInTransaction: true);
        reloadedItems = database.Table<SubItem>().OrderBy(item => item.Sort).ToList();
        nextRefresh = CreateSyncedItems("a,x,b,c", reloadedItems);
        FireflyWorkerService.ReconcileSubscriptionOrder(reloadedItems, nextRefresh).Should().BeEmpty();
        reloadedItems.Select(item => item.Remarks).Should().Equal("x", "c", "a", "b");
    }

    private static List<SubItem> CreateExistingItems(string order)
    {
        return Split(order).Select((id, index) => new SubItem
        {
            Id = "local-" + id,
            Remarks = id,
            Memo = id.StartsWith("user-", StringComparison.Ordinal)
                ? "Personal subscription"
                : FireflyManagedSubscriptionPolicy.ManagedSubscriptionMemoPrefix + id,
            Sort = (index + 1) * 10,
        }).ToList();
    }

    private static List<SubItem> CreateSyncedItems(string order, IReadOnlyList<SubItem> existingItems)
    {
        return Split(order).Select(id => existingItems.FirstOrDefault(item =>
            FireflyManagedSubscriptionPolicy.GetSourceId(item) == id) ?? new SubItem
        {
            Id = "local-" + id,
            Remarks = id,
            Memo = FireflyManagedSubscriptionPolicy.ManagedSubscriptionMemoPrefix + id,
        }).ToList();
    }

    private static string[] Split(string order) => order.Split(',', StringSplitOptions.RemoveEmptyEntries);
}
