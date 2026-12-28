// Licensed under the MIT license. See LICENSE.TXT in the repository root.

using System;
using System.Collections.Generic;
using System.Runtime.ExceptionServices;
using System.Threading;

namespace Xsl3.Streaming;

/// <summary>
/// Runs isolated prong bodies over a shared event source. A failure cancels following prongs;
/// preceding prongs finish so that error selection follows declaration order rather than scheduling.
/// Bodies own their output sinks; the caller arranges concatenation and runtime-state isolation.
/// </summary>
internal static class ForkProngs
{
    internal static void Run<T>(Func<T?> readSource, IReadOnlyList<Action<StreamTee<T>.Reader, CancellationToken>> bodies,
        int capacity, CancellationToken cancellation = default, ForkCaller? caller = null) where T : class
    {
        ArgumentNullException.ThrowIfNull(readSource);
        ArgumentNullException.ThrowIfNull(bodies);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);
        cancellation.ThrowIfCancellationRequested();
        if (bodies.Count == 0) return;
        using var ownedCaller = caller == null ? new ForkCaller(cancellation) : null;
        caller ??= ownedCaller!;
        caller.Start(bodies.Count);
        StreamTee<T>? sourceTee = null;
        using var tee = sourceTee = new StreamTee<T>(destination => {
            int count = 0;
            try
            {
                while (count < destination.Length)
                {
                    cancellation.ThrowIfCancellationRequested();
                    if (sourceTee!.ActiveReaders == 0) return new StreamTee<T>.Batch(count, true);
                    T? item = readSource();
                    if (item == null) return new StreamTee<T>.Batch(count, true);
                    destination.Span[count++] = item;
                }
                return new StreamTee<T>.Batch(count, false);
            }
            catch (Exception error)
            {
                // Every prong receives the accepted prefix before seeing the same source
                // failure. An early-ending prong need not observe unread future errors.
                return new StreamTee<T>.Batch(count, true, ExceptionDispatchInfo.Capture(error));
            }
        }, bodies.Count, capacity, cancellation, productionCaller: caller);
        RunProngs(tee, bodies, cancellation, caller);
    }

    // A projected source may discard many input events for one output. Charge every
    // scan to the reservation, including discarded events. A prefix never enlarges it.
    internal ref struct SourceBatch<T>(StreamTee<T> tee, Span<T?> destination, CancellationToken cancellation) where T : class
    {
        private readonly Span<T?> _destination = destination;
        private readonly int _prefix = Math.Max(16, destination.Length / 16);
        private int _scanned;
        internal int Count { get; private set; }

        internal bool TryScan()
        {
            if (_scanned == _destination.Length) return false;
            cancellation.ThrowIfCancellationRequested();
            if (tee.ActiveReaders == 0) return false;
            _scanned++;
            return true;
        }

        internal void Append(T item)
        {
            _destination[Count++] = item;
            if (Count == _prefix && _scanned < _destination.Length)
            {
                tee.PublishPrefix(Count);
                Count = 0;
            }
        }
    }

    internal delegate bool FillSource<T>(ref SourceBatch<T> batch) where T : class;

    internal static void RunSource<T>(FillSource<T> readSource,
        IReadOnlyList<Action<StreamTee<T>.Reader, CancellationToken>> bodies, int capacity,
        CancellationToken cancellation = default, ForkCaller? caller = null) where T : class
    {
        ArgumentNullException.ThrowIfNull(readSource);
        ArgumentNullException.ThrowIfNull(bodies);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);
        cancellation.ThrowIfCancellationRequested();
        if (bodies.Count == 0) return;
        using var ownedCaller = caller == null ? new ForkCaller(cancellation) : null;
        caller ??= ownedCaller!;
        caller.Start(bodies.Count);
        StreamTee<T>? sourceTee = null;
        using var tee = sourceTee = new StreamTee<T>(destination => {
            var batch = new SourceBatch<T>(sourceTee!, destination.Span, cancellation);
            try
            {
                bool complete = readSource(ref batch);
                return new StreamTee<T>.Batch(batch.Count, complete || sourceTee!.ActiveReaders == 0, Progress: !complete);
            }
            catch (Exception error)
            {
                return new StreamTee<T>.Batch(batch.Count, true, ExceptionDispatchInfo.Capture(error));
            }
        }, bodies.Count, capacity, cancellation, productionCaller: caller, separateReaders: true);
        RunProngs(tee, bodies, cancellation, caller);
    }

    private static void RunProngs<T>(StreamTee<T> tee,
        IReadOnlyList<Action<StreamTee<T>.Reader, CancellationToken>> bodies,
        CancellationToken cancellation, ForkCaller caller) where T : class
    {
        var workers = new Thread[bodies.Count];
        var cancellations = new CancellationTokenSource[bodies.Count];
        var faults = new ExceptionDispatchInfo?[bodies.Count];
        int started = 0;
        bool joined = false;
        try
        {
            // Every cancellation source must exist before the first worker can fail.
            for (int i = 0; i < cancellations.Length; i++)
                cancellations[i] = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            for (int i = 0; i < workers.Length; i++)
            {
                int index = i;
                workers[i] = new Thread(() =>
                {
                    using StreamTee<T>.Reader reader = tee.GetReader(index);
                    try
                    {
                        CancellationToken token = cancellations[index].Token;
                        token.ThrowIfCancellationRequested();
                        bodies[index](reader, token);
                    }
                    catch (Exception error)
                    {
                        faults[index] = ExceptionDispatchInfo.Capture(error);
                        CancelFollowing(index + 1);
                    }
                    finally { reader.Dispose(); caller.WorkerDone(); }
                }) { IsBackground = true };
                workers[i].Start();
                started++;
            }
            caller.Pump(tee.ProduceRequested);
            for (int i = 0; i < started; i++) workers[i].Join();
            joined = true;
            // Cancellation by an earlier failed prong only creates faults at greater indices.
            // An external cancellation is independent of prong error selection.
            cancellation.ThrowIfCancellationRequested();
            foreach (ExceptionDispatchInfo? fault in faults) fault?.Throw();
        }
        finally
        {
            // Thread creation or startup can fail after some workers have begun. Detaching every
            // input releases backpressure before waiting for those workers to leave their bodies.
            if (!joined)
            {
                caller.Dispose();
                CancelFollowing(0);
                for (int i = 0; i < started; i++) workers[i].Join();
            }
            foreach (CancellationTokenSource? prongCancellation in cancellations) prongCancellation?.Dispose();
        }

        void CancelFollowing(int first)
        {
            for (int i = first; i < cancellations.Length; i++)
            {
                // Callback failures must not replace the prong's original failure or leave its
                // following inputs attached. Cancellation callbacks run outside the tee lock.
                try { cancellations[i]?.Cancel(); }
                catch (Exception) { }
                finally { tee.GetReader(i).Dispose(); }
            }
        }
    }
}
