// Licensed under the MIT license. See LICENSE.TXT in the repository root.

using System;
using System.Runtime.ExceptionServices;
using System.Runtime.CompilerServices;
using System.Threading;

namespace Xsl3.Streaming;

/// <summary>
/// Shares immutable source events among independently advancing prongs. The ring owns at most
/// the configured capacity of events; each reader may additionally retain its current event.
/// Requesting prongs take turns producing, or signal the invoking thread when caller-owned
/// production is configured. Neither mode requires an additional producer thread.
/// </summary>
internal sealed class StreamTee<T> : IDisposable where T : class
{
    private readonly object _gate = new();
    private readonly Func<Memory<T?>, Batch> _readSource;
    private readonly ForkCaller? _productionCaller;
    private readonly T?[] _staging;
    private readonly CancellationToken _cancellation;
    private readonly CancellationTokenRegistration _registration;
    private readonly T?[] _events;
    // A projected pair shares each immutable payload, but each worker releases
    // its own reference. Other reader counts retain one ring and per-slot counts.
    private readonly T?[]? _second;
    private readonly int[] _remaining;
    private readonly int _slotMask;
    // Each prong claims its own epochs. Space the independently updated counters
    // apart so a reader need not invalidate a peer's cache line on every event.
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, Size = 128)]
    private struct ReaderPosition
    {
        internal long Value;
    }

    private readonly ReaderPosition[] _positions;
    private readonly Reader[] _readers;
    private readonly int[]? _sourceWaiters;
    // Projected pairs use a separate publication rendezvous. Consumers that
    // exhaust their window register demand under the ring gate, then wait for
    // a new generation without reacquiring that gate just to observe a wake.
    private readonly object? _pairWaitGate;
    private int _pairWaiting, _pairParked;
    private int _active, _highWaterMark, _waiting, _waitingForSpace, _producerThread;
    private long _first, _next, _publicationVersion;
    private bool _producing, _productionRequested, _continuingEmptyBatch;
    private volatile bool _complete;
    private volatile bool _disposed;
    private ExceptionDispatchInfo? _fault;

    internal readonly record struct Batch(int Count, bool Complete, ExceptionDispatchInfo? Fault = null, bool Progress = false);

    internal StreamTee(Func<T?> readSource, int readers, int capacity, CancellationToken cancellation = default)
        : this(OneAtATime(readSource), readers, capacity, cancellation) { }

    private static Func<Memory<T?>, Batch> OneAtATime(Func<T?> readSource)
    {
        ArgumentNullException.ThrowIfNull(readSource);
        return destination => {
            T? item = readSource();
            destination.Span[0] = item;
            return new(item == null ? 0 : 1, item == null);
        };
    }

    // A batch can fill only space reserved from this same ring. Staged payloads plus
    // published payloads never exceed capacity; staging adds only a reference array.
    internal StreamTee(Func<Memory<T?>, Batch> readSource, int readers, int capacity, CancellationToken cancellation = default,
        ForkCaller? productionCaller = null, bool separateReaders = false)
    {
        ArgumentNullException.ThrowIfNull(readSource);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(readers);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);
        _readSource = readSource;
        _productionCaller = productionCaller;
        _sourceWaiters = productionCaller == null ? null : new int[readers];
        _cancellation = cancellation;
        _slotMask = (capacity & (capacity - 1)) == 0 ? capacity - 1 : -1;
        _events = new T?[capacity];
        _staging = new T?[capacity];
        if (separateReaders && readers == 2 && productionCaller != null)
        {
            _second = new T?[capacity];
            _pairWaitGate = new();
        }
        _remaining = _second == null ? new int[capacity] : Array.Empty<int>();
        _positions = new ReaderPosition[readers];
        _readers = new Reader[readers];
        _active = readers;
        for (int i = 0; i < readers; i++) _readers[i] = new(this, i);
        _registration = cancellation.UnsafeRegister(static state => ((StreamTee<T>)state!).Wake(), this);
    }

    // Avoid division in the event path when the configured ring size is a power of two.
    // Arbitrary capacities keep the original remainder operation.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int Slot(long position) => _slotMask >= 0 ? (int)position & _slotMask : (int)(position % _events.Length);

    internal Reader GetReader(int index) => _readers[index];
    internal int BufferedCount
    {
        get
        {
            lock (_gate)
            {
                long first = _first;
                if (_second != null)
                    while (first < _next && PairReleased(Slot(first))) first++;
                return (int)(_next - first);
            }
        }
    }
    internal int HighWaterMark { get { lock (_gate) return _highWaterMark; } }
    internal int WaitingReaders { get { lock (_gate) return _waiting + Volatile.Read(ref _pairWaiting); } }
    internal int ActiveReaders => Volatile.Read(ref _active);

    internal sealed class Reader(StreamTee<T> owner, int index) : IDisposable
    {
        internal T? Read() => owner.Read(index);

        // The fork adapter owns this cursor for the lifetime of one worker.
        internal Window OpenWindow() => new(owner, index);
        // The predicate inspects immutable headers while the ring is locked. It must
        // not perform I/O, request another event or call back into a prong.
        internal T? ReadUntil(Predicate<T> stop) => owner.Read(index, stop);
        // Inspection must be pure and nonthrowing: a failed range claim may retry it.
        internal T? ReadUntilImmutable(Predicate<T> stop) => owner.ReadImmutable(index, stop);
        public void Dispose() => owner.Detach(index);
    }

    internal sealed class Window(StreamTee<T> owner, int index) : IDisposable
    {
        private readonly T?[] _events = owner.Events(index);
        private long _position, _end;

        internal T? Read()
        {
            if (owner._second == null) return owner.Read(index);
            owner._cancellation.ThrowIfCancellationRequested();
            if (_position == _end)
            {
                ref long cursor = ref owner._positions[index].Value;
                long start = Volatile.Read(ref cursor);
                ObjectDisposedException.ThrowIf(owner._disposed || start < 0, owner);
                long end = Volatile.Read(ref owner._next);
                // Claim this publication as a group. Keep unread references in
                // the ring so each still counts against the source reservation.
                if (start >= end || Interlocked.CompareExchange(ref cursor, end, start) != start)
                    return owner.Read(index);
                _position = start;
                _end = end;
            }
            long position = _position++;
            T? item = Interlocked.Exchange(ref _events[owner.Slot(position)], null);
            // Detach can retire even a claimed range before its worker unwinds.
            ObjectDisposedException.ThrowIf(item == null, owner);
            if (Volatile.Read(ref owner._next) - position == _events.Length)
                lock (owner._gate) owner.ReleaseHead();
            return item;
        }

        internal T? ReadUntilImmutable(Predicate<T> stop)
        {
            while (_position < _end)
            {
                T? item = Read();
                if (item == null || stop(item)) return item;
            }
            return owner.ReadImmutable(index, stop);
        }

        public void Dispose() => owner.Detach(index);
    }

    private void Wake()
    {
        lock (_gate) SignalPublication();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private T?[] Events(int reader) => reader == 0 || _second == null ? _events : _second;

    // Keep a claimed slot occupied until the worker has its payload. In the
    // two-lane ring only a full queue needs an immediate producer wakeup.
    // Exchange orders the clear before the publication check, paired with
    // the publisher's exchange and rescan when it fills the final slot.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool Release(int reader, long position)
    {
        int slot = Slot(position);
        if (_second == null) return Interlocked.Decrement(ref _remaining[slot]) == 0;
        Interlocked.Exchange(ref Events(reader)[slot], null);
        return Volatile.Read(ref _next) - position == _events.Length;
    }

    // Claim a published position before releasing its reference. The same
    // atomic claim under the gate prevents aliases or detachment from duplicating a read.
    private bool TryReadBuffered(int reader, out T? item)
    {
        _cancellation.ThrowIfCancellationRequested();
        long position = Volatile.Read(ref _positions[reader].Value);
        ObjectDisposedException.ThrowIf(_disposed || position < 0, this);
        if (position < Volatile.Read(ref _next))
        {
            int slot = Slot(position);
            T? result = Volatile.Read(ref Events(reader)[slot]);
            if (result != null && Interlocked.CompareExchange(ref _positions[reader].Value, position + 1, position) == position)
            {
                if (Release(reader, position))
                    lock (_gate) ReleaseHead();
                item = result;
                return true;
            }
        }
        item = null;
        return false;
    }

    private T? ReadImmutable(int reader, Predicate<T> stop)
    {
        ArgumentNullException.ThrowIfNull(stop);
        if (!ForkCaller.HasSpareProcessor(_readers.Length)) return Read(reader, stop);
        while (true)
        {
            if (TryClaimImmutableRun(reader, stop, out T? match))
            {
                if (match != null) return match;
                continue;
            }
            T? item = Read(reader);
            if (item == null || stop(item)) return item;
        }
    }

    private bool TryClaimImmutableRun(int reader, Predicate<T> stop, out T? match)
    {
        match = null;
        _cancellation.ThrowIfCancellationRequested();
        long start = Volatile.Read(ref _positions[reader].Value);
        ObjectDisposedException.ThrowIf(_disposed || start < 0, this);
        long published = Volatile.Read(ref _next), end = start;
        while (end < published)
        {
            _cancellation.ThrowIfCancellationRequested();
            T? item = Volatile.Read(ref Events(reader)[Slot(end)]);
            // An alias may already have claimed/released this epoch. Retry through
            // the ordinary path rather than inspecting a reused or empty slot.
            if (item == null) return false;
            end++;
            if (stop(item)) { match = item; break; }
        }
        if (end == start || Interlocked.CompareExchange(ref _positions[reader].Value, end, start) != start)
        {
            match = null;
            return false;
        }
        // Holding the first slot pins the entire range against reuse. A pair
        // therefore needs only one release handshake per contiguous claim.
        if (_second != null)
        {
            T?[] lane = Events(reader);
            for (long position = start + 1; position < end; position++)
                Volatile.Write(ref lane[Slot(position)], null);
            if (Release(reader, start)) lock (_gate) ReleaseHead();
            return true;
        }
        bool released = false;
        for (long position = start; position < end; position++)
            if (Release(reader, position)) released = true;
        if (released) lock (_gate) ReleaseHead();
        return true;
    }

    private T? Read(int reader, Predicate<T>? stop = null)
    {
        if (stop == null && _pairWaitGate != null && !_productionCaller!.IsCurrentThread)
            return ReadProjectedPair(reader);
        while (true)
        {
            if (stop == null && TryReadBuffered(reader, out T? buffered)) return buffered;
            int available = 0;
            bool waitPair = false;
            long publication = 0;
            lock (_gate)
            {
                _cancellation.ThrowIfCancellationRequested();
                ObjectDisposedException.ThrowIf(_disposed || _positions[reader].Value < 0, this);
                long position = _positions[reader].Value;
                if (position < _next)
                {
                    try
                    {
                        do
                        {
                            int slot = Slot(position);
                            T result = Events(reader)[slot]!;
                            if (Interlocked.CompareExchange(ref _positions[reader].Value, position + 1, position) != position)
                            {
                                position = Volatile.Read(ref _positions[reader].Value);
                                ObjectDisposedException.ThrowIf(position < 0, this);
                                continue;
                            }
                            Release(reader, position++);
                            if (stop == null || stop(result)) return result;
                            _cancellation.ThrowIfCancellationRequested();
                        } while (position < _next);
                    }
                    finally
                    {
                        // Skipped events release backpressure before requesting more
                        // source data, including when a predicate or cancellation fails.
                        ReleaseHead();
                    }
                }
                _fault?.Throw();
                if (_complete) return null;
                if (_producing && _producerThread == Environment.CurrentManagedThreadId)
                    throw new InvalidOperationException("A stream tee source cannot recursively request its own input");
                if (_productionCaller != null && !_productionCaller.IsCurrentThread)
                {
                    if (_pairWaitGate == null)
                    {
                        if (!_productionRequested)
                        {
                            _productionRequested = true;
                            NotifyProduction();
                        }
                        _sourceWaiters![reader]++;
                        try { WaitForPublication(reader); }
                        finally { _sourceWaiters[reader]--; }
                        continue;
                    }
                    // A generation captured while registering demand closes the
                    // race between releasing the ring and entering the wait gate.
                    Interlocked.Increment(ref _sourceWaiters![reader]);
                    Interlocked.Increment(ref _pairWaiting);
                    publication = _publicationVersion;
                    NotifyProduction();
                    waitPair = true;
                }
                else
                {
                    if (_second != null) ReleaseHead();
                    if (_producing || _next - _first == _events.Length)
                    {
                        WaitForPublication(reader, waitingForSpace: !_producing);
                        continue;
                    }
                    available = _events.Length - (int)(_next - _first);
                    _producing = true;
                    _producerThread = Environment.CurrentManagedThreadId;
                }
            }

            if (waitPair)
            {
                try { WaitForPairPublication(publication); }
                finally
                {
                    Interlocked.Decrement(ref _sourceWaiters![reader]);
                    Interlocked.Decrement(ref _pairWaiting);
                }
                continue;
            }
            Produce(available);
        }
    }

    // Only a projected pair has independent immutable lanes and caller-owned
    // source production. Register demand before inspecting availability again;
    // the caller checks actual live waiters rather than a sticky refill flag.
    private T? ReadProjectedPair(int reader)
    {
        while (true)
        {
            if (TryReadBuffered(reader, out T? item)) return item;
            if (_complete)
            {
                lock (_gate)
                {
                    // Completion may have published a final prefix since our
                    // first read. Deliver that prefix before EOF or its fault.
                    if (TryReadBuffered(reader, out item)) return item;
                    if (Volatile.Read(ref _positions[reader].Value) < _next) continue;
                    _fault?.Throw();
                    return null;
                }
            }
            long publication = Volatile.Read(ref _publicationVersion);
            Interlocked.Increment(ref _sourceWaiters![reader]);
            Interlocked.Increment(ref _pairWaiting);
            try
            {
                _cancellation.ThrowIfCancellationRequested();
                long position = Volatile.Read(ref _positions[reader].Value);
                ObjectDisposedException.ThrowIf(_disposed || position < 0, this);
                if (position < Volatile.Read(ref _next) || _complete
                    || Volatile.Read(ref _publicationVersion) != publication) continue;
                _productionCaller!.NotifyProduction();
                WaitForPairPublication(publication);
            }
            finally
            {
                Interlocked.Decrement(ref _sourceWaiters![reader]);
                Interlocked.Decrement(ref _pairWaiting);
            }
        }
    }

    private void WaitForPairPublication(long publication)
    {
        if (ForkCaller.HasSpareProcessor(_readers.Length))
        {
            var spin = new ForkCaller.SpinBudget(Environment.TickCount64);
            while (Volatile.Read(ref _publicationVersion) == publication && spin.Continue()) { }
        }
        if (Volatile.Read(ref _publicationVersion) != publication) return;
        // The count and generation use full-fence atomics: a publisher either
        // observes a parked waiter or the waiter observes the new generation.
        // This gate never nests the ring gate in the opposite order.
        lock (_pairWaitGate!)
        {
            Interlocked.Increment(ref _pairParked);
            try
            {
                while (Volatile.Read(ref _publicationVersion) == publication)
                    Monitor.Wait(_pairWaitGate!);
            }
            finally { Interlocked.Decrement(ref _pairParked); }
        }
    }

    // Called with the ring gate held, after publication or a terminal transition.
    private void SignalPublication()
    {
        Interlocked.Increment(ref _publicationVersion);
        if (_pairWaitGate != null && Volatile.Read(ref _pairParked) != 0)
            lock (_pairWaitGate) Monitor.PulseAll(_pairWaitGate);
        if (_waiting != 0) Monitor.PulseAll(_gate);
    }

    private void WaitForPublication(int reader, bool waitingForSpace = false)
    {
        _waiting++;
        if (waitingForSpace) _waitingForSpace++;
        try
        {
            // Only spend a bounded optimistic wait when caller plus prongs fit the
            // effective processor allowance. Oversubscribed forks retain parking.
            if (_productionCaller != null && ForkCaller.HasSpareProcessor(_readers.Length))
            {
                long publication = _publicationVersion;
                Monitor.Exit(_gate);
                try
                {
                    var spin = new ForkCaller.SpinBudget(Environment.TickCount64);
                    while (Volatile.Read(ref _publicationVersion) == publication && !_disposed
                        && !_cancellation.IsCancellationRequested && Volatile.Read(ref _positions[reader].Value) >= 0
                        && spin.Continue()) { }
                }
                finally { Monitor.Enter(_gate); }
                // A publication, terminal state or reclaimed slot can arrive while
                // the monitor is released. Recheck before parking to retain its pulse.
                if (_publicationVersion != publication || _complete || _fault != null || _disposed || _cancellation.IsCancellationRequested
                    || _positions[reader].Value < 0 || _positions[reader].Value < _next
                    || waitingForSpace && !_producing && _next - _first < _events.Length) return;
            }
            Monitor.Wait(_gate);
        }
        finally
        {
            _waiting--;
            if (waitingForSpace) _waitingForSpace--;
        }
    }

    // Called by the invoking thread's pump, without its queue lock. Consumers only
    // signal demand; a refill needs no queued closure or blocked callback request.
    internal bool ProduceRequested()
    {
        if (_productionCaller == null || !_productionCaller.IsCurrentThread)
            throw new InvalidOperationException("A caller-owned tee must produce on its invoking thread");
        int available;
        lock (_gate)
        {
            if (_second != null)
            {
                if (!HasLiveSourceWaiter()) return false;
                ReleaseHead();
            }
            else if (!_productionRequested) return false;
            if (_producing || _complete || _disposed || _active == 0
                || _cancellation.IsCancellationRequested || _next - _first == _events.Length) return false;
            // An empty scan has not satisfied a waiting read. A detached
            // reader, however, cannot keep caller-owned source demand alive.
            if (_continuingEmptyBatch && !HasLiveSourceWaiter())
            {
                _productionRequested = _continuingEmptyBatch = false;
                return false;
            }
            available = _events.Length - (int)(_next - _first);
            _producing = true;
            _producerThread = Environment.CurrentManagedThreadId;
        }
        Produce(available);
        return true;
    }

    // Called under the gate. A waiter may not have resumed after publication;
    // buffered input satisfies its request without another source scan.
    private bool HasLiveSourceWaiter()
    {
        for (int reader = 0; reader < _positions.Length; reader++)
            if (Volatile.Read(ref _sourceWaiters![reader]) != 0 && Volatile.Read(ref _positions[reader].Value) == _next) return true;
        return false;
    }

    // Only the pump's own synchronization signal runs here, never I/O or a prong callback.
    private void NotifyProduction()
    {
        if (!_producing && _next - _first < _events.Length
            && (_second != null ? HasLiveSourceWaiter() : _productionRequested))
            _productionCaller?.NotifyProduction();
    }

    // A caller-owned filtered scan has already reserved its entire bounded input
    // batch. Let workers consume prefixes of that reservation while parsing the rest.
    internal void PublishPrefix(int count)
    {
        lock (_gate)
        {
            if (_disposed || _active == 0) return;
            Publish(count);
            if (_second == null) Array.Clear(_staging, 0, count);
            SignalPublication();
        }
    }

    private void Publish(int count)
    {
        if (_second != null)
        {
            if (count == 0) return;
            ReleaseHead();
            int slot = Slot(_next);
            int firstPart = Math.Min(count, _events.Length - slot);
            for (int reader = 0; reader < 2; reader++)
            {
                if (Volatile.Read(ref _positions[reader].Value) < 0) continue;
                T?[] lane = Events(reader);
                Array.Copy(_staging, 0, lane, slot, firstPart);
                if (firstPart < count) Array.Copy(_staging, firstPart, lane, 0, count - firstPart);
            }
            Array.Clear(_staging, 0, count);
            Interlocked.Exchange(ref _next, _next + count);
            _highWaterMark = Math.Max(_highWaterMark, (int)(_next - _first));
            if (_next - _first == _events.Length) ReleaseHead();
            return;
        }
        long next = _next;
        for (int i = 0; i < count; i++)
        {
            int slot = Slot(next);
            _events[slot] = _staging[i];
            _remaining[slot] = _active;
            next++;
        }
        // Release publication follows initialization of every payload/count.
        Volatile.Write(ref _next, next);
        _highWaterMark = Math.Max(_highWaterMark, (int)(_next - _first));
    }

    private void Produce(int available)
    {
        // Source I/O cannot hold the ring lock: slower readers must be able to consume
        // buffered events or detach while another prong is waiting for source data.
        Batch batch = default;
        ExceptionDispatchInfo? fault = null;
        try
        {
            batch = _readSource(_staging.AsMemory(0, available));
            if (batch.Count < 0 || batch.Count > available || batch.Count == 0 && !batch.Complete && batch.Fault == null && !batch.Progress)
                throw new InvalidOperationException("A stream tee source batch must fit its reserved space and make progress");
            for (int i = 0; i < batch.Count; i++)
                if (_staging[i] == null) throw new InvalidOperationException("A stream tee source batch cannot contain null events");
        }
        catch (Exception error)
        { fault = ExceptionDispatchInfo.Capture(error); }
        finally
        {
            lock (_gate)
            {
                _producing = false;
                _producerThread = 0;
                _continuingEmptyBatch = _productionCaller != null
                    && (_second != null ? HasLiveSourceWaiter() : _productionRequested)
                    && batch.Count == 0 && batch.Progress && !batch.Complete && batch.Fault == null
                    && fault == null && !_disposed && _active != 0;
                _productionRequested = _continuingEmptyBatch;
                if (!_disposed)
                {
                    if (fault != null) { _fault = fault; _complete = true; }
                    else if (_active == 0) _complete = true;
                    else
                    {
                        Publish(batch.Count);
                        _fault = batch.Fault;
                        _complete = batch.Complete || batch.Fault != null;
                    }
                }
                Array.Clear(_staging);
                // The caller pump rechecks its callback queue and cancellation
                // between these bounded scans. There is nothing for a parked
                // reader to consume until a nonempty or terminal batch arrives.
                if (!_continuingEmptyBatch)
                {
                    SignalPublication();
                }
            }
        }
    }

    private bool PairReleased(int slot) =>
        Volatile.Read(ref _events[slot]) == null && Volatile.Read(ref _second![slot]) == null;

    private void ReleaseHead()
    {
        bool wasFull = _next - _first == _events.Length;
        long first = _first;
        while (_first < _next)
        {
            int slot = Slot(_first);
            if (_second != null)
            {
                if (!PairReleased(slot)) break;
            }
            else
            {
                if (Volatile.Read(ref _remaining[slot]) != 0) break;
                _events[slot] = null;
            }
            _first++;
        }
        if (first != _first)
        {
            // Only freeing the first slot of a full ring makes a parked producer
            // newly eligible. Readers awaiting publication need no consumption pulses.
            if (wasFull) NotifyProduction();
            if (_waitingForSpace != 0) Monitor.PulseAll(_gate);
        }
    }

    private void Detach(int reader)
    {
        lock (_gate)
        {
            long position = Interlocked.Exchange(ref _positions[reader].Value, -1);
            if (position < 0) return;
            Volatile.Write(ref _active, _active - 1);
            // A detached lane is never published to again. Retire even the
            // unread part of its window without waiting for worker cleanup.
            if (_second != null) Array.Clear(Events(reader));
            else for (; position < _next; position++) Release(reader, position);
            ReleaseHead();
            SignalPublication();
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            foreach (ref var reader in _positions.AsSpan()) Interlocked.Exchange(ref reader.Value, -1);
            Array.Clear(_events);
            if (_second != null) Array.Clear(_second);
            Array.Clear(_remaining);
            _first = _next;
            Volatile.Write(ref _active, 0);
            SignalPublication();
        }
        // Disposing a registration can wait for its callback, which also acquires the ring lock.
        _registration.Dispose();
    }
}
