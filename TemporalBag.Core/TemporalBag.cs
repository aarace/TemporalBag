using System.Collections;
using System.Collections.Concurrent;
using System.Diagnostics;

namespace TemporalBag.Core
{
    /// <summary>
    /// A thread-safe, unordered collection that automatically filters out items older than a
    /// configured TTL. Items are never removed mid-enumeration; expiry is evaluated lazily on
    /// each traversal, and a background timer periodically compacts the internal list.
    /// </summary>
    /// <typeparam name="TValue">The type of elements in the bag.</typeparam>
    public class TemporalBag<TValue> : IEnumerable<TValue>, IDisposable
    {
        private readonly SemaphoreSlim _cleanupLock = new(1, 1);
        private readonly Timer _cleanUpTimer;
        private readonly TimeSpan _maxAge;
        private volatile ConcurrentBag<TtlValue> _list = [];

        /// <summary>
        /// Initializes a new <see cref="TemporalBag{TValue}"/>.
        /// </summary>
        /// <param name="maxAge">
        /// Default item lifetime. Items added via <see cref="Add(TValue)"/> expire after this duration.
        /// </param>
        /// <param name="cleanupInterval">
        /// How often the background cleanup timer runs to compact the internal list.
        /// Defaults to 10 seconds.
        /// </param>
        public TemporalBag(TimeSpan maxAge, TimeSpan? cleanupInterval = null)
        {
            if (maxAge <= TimeSpan.Zero)
                throw new ArgumentOutOfRangeException(nameof(maxAge), maxAge, "Must be a positive duration.");
            if (cleanupInterval.HasValue && cleanupInterval.Value <= TimeSpan.Zero)
                throw new ArgumentOutOfRangeException(nameof(cleanupInterval), cleanupInterval, "Must be a positive duration.");

            _maxAge = maxAge;
            var effectiveInterval = cleanupInterval ?? TimeSpan.FromSeconds(10);
            _cleanUpTimer = new Timer(s => { _ = CleanUpJob(); }, null, Timeout.Infinite, Timeout.Infinite);
            _cleanUpTimer.Change(effectiveInterval, effectiveInterval);
        }

        private async Task CleanUpJob()
        {
            try
            {
                await _cleanupLock.WaitAsync()
                    .ConfigureAwait(false);
                try
                {
                    DoCleanUp();
                }
                finally { _cleanupLock.Release(); }
            }
            catch (Exception ex)
            {
                Debug.Fail($"{nameof(TemporalBag<TValue>)} background cleanup failed: {ex}");
            }
        }

        /// <summary>
        /// Removes expired items from the internal list. If a cleanup is already in progress
        /// (either from the background timer or a concurrent call), this method returns immediately
        /// without blocking.
        /// </summary>
        /// <returns>
        /// <see langword="true"/> if cleanup ran; <see langword="false"/> if it was skipped
        /// because a cleanup was already in progress.
        /// </returns>
        /// <exception cref="ObjectDisposedException">The bag has been disposed.</exception>
        public bool CleanUp()
        {
            if (_disposedValue) throw new ObjectDisposedException(GetType().Name);
            if (_cleanupLock.Wait(0))
            {
                try
                {
                    DoCleanUp();
                    return true;
                }
                finally { _cleanupLock.Release(); }
            }
            return false;
        }

        // Atomically swaps _list so concurrent Add() calls after the exchange
        // go to the new bag and are never lost.
        private void DoCleanUp()
        {
            var currTime = Stopwatch.GetTimestamp();
            var oldList = Interlocked.Exchange(ref _list, new ConcurrentBag<TtlValue>());
            foreach (var item in oldList)
            {
                if (!item.IsExpired(currTime))
                    _list.Add(item);
            }
        }

        /// <summary>
        /// Adds an item using the default TTL specified at construction time.
        /// </summary>
        /// <param name="value">The item to add.</param>
        /// <exception cref="ObjectDisposedException">The bag has been disposed.</exception>
        public void Add(TValue value)
        {
            if (_disposedValue) throw new ObjectDisposedException(GetType().Name);
            _list.Add(new TtlValue(value, _maxAge));
        }

        /// <summary>
        /// Adds an item with a custom TTL that overrides the default.
        /// </summary>
        /// <param name="value">The item to add.</param>
        /// <param name="cacheTimeSpan">How long the item should remain visible before expiring.</param>
        /// <exception cref="ObjectDisposedException">The bag has been disposed.</exception>
        public void Add(TValue value, TimeSpan cacheTimeSpan)
        {
            if (_disposedValue) throw new ObjectDisposedException(GetType().Name);
            _list.Add(new TtlValue(value, cacheTimeSpan));
        }

        /// <summary>
        /// Removes all items from the bag, regardless of whether they have expired.
        /// </summary>
        /// <exception cref="ObjectDisposedException">The bag has been disposed.</exception>
        public void Clear()
        {
            if (_disposedValue) throw new ObjectDisposedException(GetType().Name);
            Interlocked.Exchange(ref _list, new ConcurrentBag<TtlValue>());
        }

        /// <summary>
        /// Returns <see langword="true"/> if the bag contains at least one non-expired item
        /// equal to <paramref name="value"/>.
        /// </summary>
        /// <param name="value">The value to search for.</param>
        /// <exception cref="ObjectDisposedException">The bag has been disposed.</exception>
        public bool Contains(TValue value)
        {
            if (_disposedValue) throw new ObjectDisposedException(GetType().Name);
            var comparer = EqualityComparer<TValue>.Default;
            var currTime = Stopwatch.GetTimestamp();
            foreach (var item in _list)
            {
                if (!item.IsExpired(currTime) && comparer.Equals(item.Value, value))
                    return true;
            }
            return false;
        }

        /// <summary>
        /// Returns the number of non-expired items currently in the bag.
        /// </summary>
        /// <exception cref="ObjectDisposedException">The bag has been disposed.</exception>
        public int Count
        {
            get
            {
                if (_disposedValue) throw new ObjectDisposedException(GetType().Name);
                var currTime = Stopwatch.GetTimestamp();
                var count = 0;
                foreach (var item in _list)
                {
                    if (!item.IsExpired(currTime))
                        count++;
                }
                return count;
            }
        }

        /// <summary>
        /// Enumerates non-expired items paired with their remaining lifetime at the moment
        /// enumeration begins.
        /// </summary>
        /// <exception cref="ObjectDisposedException">The bag has been disposed.</exception>
        public IEnumerable<(TValue Value, TimeSpan Remaining)> AsLive()
        {
            if (_disposedValue) throw new ObjectDisposedException(GetType().Name);
            return AsLiveCore();
        }

        private IEnumerable<(TValue Value, TimeSpan Remaining)> AsLiveCore()
        {
            var currTime = Stopwatch.GetTimestamp();
            foreach (var item in _list)
            {
                if (!item.IsExpired(currTime))
                    yield return (item.Value, item.Remaining(currTime));
            }
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        /// <summary>
        /// Returns an enumerator that yields only the non-expired items as of the moment
        /// enumeration begins. Items that expire during enumeration may still be returned.
        /// </summary>
        /// <exception cref="ObjectDisposedException">The bag has been disposed.</exception>
        public IEnumerator<TValue> GetEnumerator()
        {
            if (_disposedValue) throw new ObjectDisposedException(GetType().Name);
            return GetEnumeratorCore();
        }

        private IEnumerator<TValue> GetEnumeratorCore()
        {
            var currTime = Stopwatch.GetTimestamp();
            foreach (var item in _list)
            {
                if (!item.IsExpired(currTime))
                    yield return item.Value;
            }
        }

        private volatile bool _disposedValue;

        /// <inheritdoc/>
        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        /// <summary>
        /// Releases the background cleanup timer and the cleanup lock.
        /// </summary>
        /// <param name="disposing">
        /// <see langword="true"/> when called from <see cref="Dispose()"/>;
        /// <see langword="false"/> when called from a finalizer.
        /// </param>
        protected virtual void Dispose(bool disposing)
        {
            if (!_disposedValue)
            {
                if (disposing)
                {
                    _cleanUpTimer.Dispose();
                    _cleanupLock.Dispose();
                }

                _disposedValue = true;
            }
        }

        private class TtlValue(TValue value, TimeSpan ttl)
        {
            public TValue Value { get; } = value;
            private readonly long _tickCountWhenToKill = Stopwatch.GetTimestamp() + (long)(ttl.TotalSeconds * Stopwatch.Frequency);

            public bool IsExpired(long currTickCount) => currTickCount > _tickCountWhenToKill;

            public TimeSpan Remaining(long currTickCount) =>
                TimeSpan.FromSeconds(Math.Max(0, (_tickCountWhenToKill - currTickCount) / (double)Stopwatch.Frequency));
        }
    }
}
