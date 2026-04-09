using TemporalBag.Core;
using Xunit;

namespace TemporalBag.Tests;

public class TemporalBagTests
{
    // Use a long cleanup interval so the background timer never interferes with tests.
    private static readonly TimeSpan NoCleanup = TimeSpan.FromHours(1);
    private static readonly TimeSpan DefaultTtl = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan ShortTtl = TimeSpan.FromMilliseconds(1);

    [Fact]
    public void Add_ItemIsVisibleBeforeExpiry()
    {
        using var bag = new TemporalBag<string>(DefaultTtl, NoCleanup);

        bag.Add("hello");

        Assert.Contains("hello", bag);
    }

    [Fact]
    public void Add_ItemWithCustomTtl_IsVisibleBeforeExpiry()
    {
        using var bag = new TemporalBag<string>(DefaultTtl, NoCleanup);

        bag.Add("hello", TimeSpan.FromSeconds(10));

        Assert.Contains("hello", bag);
    }

    [Fact]
    public void Add_ExpiredItem_IsNotEnumerated()
    {
        using var bag = new TemporalBag<string>(ShortTtl, NoCleanup);

        bag.Add("hello");
        Thread.Sleep(10);

        Assert.DoesNotContain("hello", bag);
    }

    [Fact]
    public void Add_ItemWithCustomTtl_IsNotEnumeratedAfterExpiry()
    {
        using var bag = new TemporalBag<string>(DefaultTtl, NoCleanup);

        bag.Add("hello", ShortTtl);
        Thread.Sleep(10);

        Assert.DoesNotContain("hello", bag);
    }

    [Fact]
    public void Count_ReturnsOnlyLiveItems()
    {
        using var bag = new TemporalBag<string>(DefaultTtl, NoCleanup);

        bag.Add("live1");
        bag.Add("live2");

        Assert.Equal(2, bag.Count);
    }

    [Fact]
    public void Count_ExcludesExpiredItems()
    {
        using var bag = new TemporalBag<string>(DefaultTtl, NoCleanup);

        bag.Add("live", TimeSpan.FromSeconds(10));
        bag.Add("expired", ShortTtl);
        Thread.Sleep(10);

        Assert.Equal(1, bag.Count);
    }

    [Fact]
    public void CleanUp_RemovesExpiredItemsFromInternalList()
    {
        using var bag = new TemporalBag<string>(ShortTtl, NoCleanup);

        bag.Add("hello");
        Thread.Sleep(10);
        bag.CleanUp();

        Assert.Equal(0, bag.Count);
    }

    [Fact]
    public void CleanUp_PreservesLiveItemsAfterCleanup()
    {
        using var bag = new TemporalBag<string>(DefaultTtl, NoCleanup);

        bag.Add("keep");
        bag.CleanUp();

        Assert.Contains("keep", bag);
    }

    [Fact]
    public void CleanUp_ReturnsTrueWhenCleanupRan()
    {
        using var bag = new TemporalBag<string>(DefaultTtl, NoCleanup);

        var ran = bag.CleanUp();

        Assert.True(ran);
    }

    [Fact]
    public void Contains_ReturnsTrueForLiveItem()
    {
        using var bag = new TemporalBag<string>(DefaultTtl, NoCleanup);

        bag.Add("hello");

        Assert.True(bag.Contains("hello"));
    }

    [Fact]
    public void Contains_ReturnsFalseForExpiredItem()
    {
        using var bag = new TemporalBag<string>(DefaultTtl, NoCleanup);

        bag.Add("hello", ShortTtl);
        Thread.Sleep(10);

        Assert.False(bag.Contains("hello"));
    }

    [Fact]
    public void Contains_ReturnsFalseForAbsentItem()
    {
        using var bag = new TemporalBag<string>(DefaultTtl, NoCleanup);

        bag.Add("hello");

        Assert.False(bag.Contains("world"));
    }

    [Fact]
    public void Add_StructValueType_IsVisibleBeforeExpiry()
    {
        using var bag = new TemporalBag<int>(DefaultTtl, NoCleanup);

        bag.Add(42);

        Assert.Contains(42, bag);
    }

    [Fact]
    public void Add_StructValueType_ExpiresCorrectly()
    {
        using var bag = new TemporalBag<int>(ShortTtl, NoCleanup);

        bag.Add(42);
        Thread.Sleep(10);

        Assert.DoesNotContain(42, bag);
    }

    [Fact]
    public void Constructor_ZeroMaxAge_ThrowsArgumentOutOfRangeException()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new TemporalBag<string>(TimeSpan.Zero));
    }

    [Fact]
    public void Constructor_NegativeMaxAge_ThrowsArgumentOutOfRangeException()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new TemporalBag<string>(TimeSpan.FromSeconds(-1)));
    }

    [Fact]
    public void Constructor_ZeroCleanupInterval_ThrowsArgumentOutOfRangeException()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new TemporalBag<string>(DefaultTtl, TimeSpan.Zero));
    }

    [Fact]
    public void Constructor_NegativeCleanupInterval_ThrowsArgumentOutOfRangeException()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new TemporalBag<string>(DefaultTtl, TimeSpan.FromSeconds(-1)));
    }

    [Fact]
    public void Clear_RemovesAllItems()
    {
        using var bag = new TemporalBag<string>(DefaultTtl, NoCleanup);

        bag.Add("a");
        bag.Add("b");
        bag.Clear();

        Assert.Equal(0, bag.Count);
    }

    [Fact]
    public void Clear_AfterDispose_ThrowsObjectDisposedException()
    {
        var bag = new TemporalBag<string>(DefaultTtl, NoCleanup);
        bag.Dispose();

        Assert.Throws<ObjectDisposedException>(() => bag.Clear());
    }

    [Fact]
    public void AsLive_ReturnsLiveItemsWithPositiveRemaining()
    {
        using var bag = new TemporalBag<string>(DefaultTtl, NoCleanup);

        bag.Add("hello");
        var results = bag.AsLive().ToList();

        Assert.Single(results);
        Assert.Equal("hello", results[0].Value);
        Assert.True(results[0].Remaining > TimeSpan.Zero);
        Assert.True(results[0].Remaining <= DefaultTtl);
    }

    [Fact]
    public void AsLive_ExcludesExpiredItems()
    {
        using var bag = new TemporalBag<string>(DefaultTtl, NoCleanup);

        bag.Add("expired", ShortTtl);
        Thread.Sleep(10);

        Assert.Empty(bag.AsLive());
    }

    [Fact]
    public void AsLive_AfterDispose_ThrowsObjectDisposedException()
    {
        var bag = new TemporalBag<string>(DefaultTtl, NoCleanup);
        bag.Dispose();

        Assert.Throws<ObjectDisposedException>(() => bag.AsLive().ToList());
    }

    [Fact]
    public void Add_ConcurrentAdds_AllItemsVisible()
    {
        using var bag = new TemporalBag<string>(DefaultTtl, NoCleanup);
        const int count = 1000;

        Parallel.For(0, count, i => bag.Add($"item{i}"));

        Assert.Equal(count, bag.Count);
    }

    [Fact]
    public async Task Add_DuringCleanUp_NoItemsLost()
    {
        // Verifies the Interlocked.Exchange invariant: items added while DoCleanUp
        // is mid-swap must survive and appear in the resulting bag.
        using var bag = new TemporalBag<string>(DefaultTtl, NoCleanup);
        const int addCount = 500;

        var addTask   = Task.Run(() => { for (int i = 0; i < addCount; i++) bag.Add($"item{i}"); });
        var cleanTask = Task.Run(() => { for (int i = 0; i < 50; i++) bag.CleanUp(); });

        await Task.WhenAll(addTask, cleanTask);

        // All items have a long TTL — none should have been discarded by cleanup.
        Assert.Equal(addCount, bag.Count);
    }

    [Fact]
    public async Task ConcurrentCleanUp_Calls_NoDeadlock()
    {
        using var bag = new TemporalBag<string>(DefaultTtl, NoCleanup);
        bag.Add("hello");

        var tasks = Enumerable.Range(0, 20)
            .Select(_ => Task.Run(() => bag.CleanUp()))
            .ToArray();

        var allDone = Task.WhenAll(tasks);
        var winner  = await Task.WhenAny(allDone, Task.Delay(TimeSpan.FromSeconds(5)));
        Assert.True(winner == allDone, "CleanUp deadlocked under concurrent calls.");
    }

    [Fact]
    public async Task ConcurrentAdd_AndEnumerate_NoExceptions()
    {
        using var bag = new TemporalBag<string>(DefaultTtl, NoCleanup);
        int errorCount = 0;

        var writeTask = Task.Run(() => { for (int i = 0; i < 1000; i++) bag.Add($"item{i}"); });
        var readTask  = Task.Run(() =>
        {
            for (int i = 0; i < 200; i++)
                try { _ = bag.ToList(); }
                catch { Interlocked.Increment(ref errorCount); }
        });

        await Task.WhenAll(writeTask, readTask);
        Assert.Equal(0, errorCount);
    }

    [Fact]
    public async Task ConcurrentAdd_AndClear_NoExceptions()
    {
        using var bag = new TemporalBag<string>(DefaultTtl, NoCleanup);
        int errorCount = 0;

        var addTask   = Task.Run(() =>
        {
            for (int i = 0; i < 1000; i++)
                try { bag.Add($"item{i}"); }
                catch { Interlocked.Increment(ref errorCount); }
        });
        var clearTask = Task.Run(() =>
        {
            for (int i = 0; i < 20; i++)
                try { bag.Clear(); }
                catch { Interlocked.Increment(ref errorCount); }
        });

        await Task.WhenAll(addTask, clearTask);
        Assert.Equal(0, errorCount);
    }

    [Fact]
    public void ConcurrentAdd_ThenContains_AllItemsFound()
    {
        using var bag = new TemporalBag<string>(DefaultTtl, NoCleanup);
        const int count = 500;
        var items = Enumerable.Range(0, count).Select(i => $"item{i}").ToList();

        Parallel.ForEach(items, item => bag.Add(item));

        Assert.All(items, item => Assert.True(bag.Contains(item), $"Missing: {item}"));
    }

    [Fact]
    public void Dispose_CanBeCalledSafely()
    {
        var bag = new TemporalBag<string>(DefaultTtl, NoCleanup);
        bag.Add("hello");

        var ex = Record.Exception(() => bag.Dispose());

        Assert.Null(ex);
    }

    [Fact]
    public void Add_AfterDispose_ThrowsObjectDisposedException()
    {
        var bag = new TemporalBag<string>(DefaultTtl, NoCleanup);
        bag.Dispose();

        Assert.Throws<ObjectDisposedException>(() => bag.Add("hello"));
    }

    [Fact]
    public void CleanUp_AfterDispose_ThrowsObjectDisposedException()
    {
        var bag = new TemporalBag<string>(DefaultTtl, NoCleanup);
        bag.Dispose();

        Assert.Throws<ObjectDisposedException>(() => bag.CleanUp());
    }

    [Fact]
    public void GetEnumerator_AfterDispose_ThrowsObjectDisposedException()
    {
        var bag = new TemporalBag<string>(DefaultTtl, NoCleanup);
        bag.Dispose();

        Assert.Throws<ObjectDisposedException>(() => bag.ToList());
    }

    [Fact]
    public void Count_AfterDispose_ThrowsObjectDisposedException()
    {
        var bag = new TemporalBag<string>(DefaultTtl, NoCleanup);
        bag.Dispose();

        Assert.Throws<ObjectDisposedException>(() => bag.Count);
    }

    [Fact]
    public void GetEnumerator_MixedItems_OnlyYieldsLive()
    {
        using var bag = new TemporalBag<string>(DefaultTtl, NoCleanup);

        bag.Add("live", TimeSpan.FromSeconds(10));
        bag.Add("expired", ShortTtl);
        Thread.Sleep(10);

        var items = bag.ToList();
        Assert.Single(items);
        Assert.Equal("live", items[0]);
    }
}
