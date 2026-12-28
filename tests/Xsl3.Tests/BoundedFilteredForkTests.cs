// Licensed under the MIT license. See LICENSE.TXT in the repository root.
using System;
using System.Threading;
using Xsl3.Streaming;
using Xunit;

namespace Xsl3.Tests;

public class BoundedFilteredForkTests
{
    private sealed record Event(int Number);

    private readonly record struct SourceRead(Event? Item, bool Complete);

    private static ForkProngs.FillSource<Event> Scan(Func<SourceRead> read) =>
        (ref ForkProngs.SourceBatch<Event> batch) =>
        {
            while (batch.TryScan())
            {
                var next = read();
                if (next.Item != null) batch.Append(next.Item);
                if (next.Complete) return true;
            }
            return false;
        };

    [Theory]
    [InlineData(64)]
    [InlineData(97)]
    [InlineData(256)]
    [InlineData(512)]
    public void FilteredPrefixIsVisibleDuringTheReservedScanAndDoesNotRequestAnother(int capacity)
    {
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var consumed = new CountdownEvent(2);
        int calls = 0;
        Action<StreamTee<Event>.Reader, CancellationToken> body = (reader, token) => {
            Assert.Equal(1, reader.Read()!.Number);
            consumed.Signal();
        };
        ForkProngs.RunSource<Event>(Scan(() => {
            if (++calls == capacity) consumed.Wait(cancellation.Token);
            Assert.True(calls <= capacity);
            return new(new Event(calls), false);
        }), new[] { body, body }, capacity, cancellation.Token);
        Assert.InRange(calls, 1, capacity);
        Assert.True(consumed.IsSet);
    }

    [Theory]
    [InlineData(17)]
    [InlineData(63)]
    [InlineData(256)]
    [InlineData(512)]
    public void FilteredPrefixesPreserveOrderAcrossEmptyScansDetachAndSourceFailure(int capacity)
    {
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        int calls = 0, remaining = 5 * capacity;
        var failure = new FormatException("read");
        Action<StreamTee<Event>.Reader, CancellationToken> body = (reader, token) => {
            for (int i = 1; i <= remaining; i++) Assert.Equal(i, reader.Read()!.Number);
            Assert.Same(failure, Assert.Throws<FormatException>(() => reader.Read()));
        };
        ForkProngs.RunSource<Event>(Scan(() => {
            int index = ++calls;
            if (index > 2 * capacity && index <= 4 * capacity) return default;
            if (index > 4 * capacity) index -= 2 * capacity;
            if (index > remaining) throw failure;
            return new(new Event(index), false);
        }), new[] { body, (reader, _) => Assert.Equal(1, reader.Read()!.Number), body }, capacity, cancellation.Token);
        Assert.Equal(remaining + 2 * capacity + 1, calls);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(64)]
    public void EmptyFilteredBatchesWakeEveryReader(int capacity)
    {
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        int calls = 0;
        Action<StreamTee<Event>.Reader, CancellationToken> body = (reader, token) => {
            Assert.Equal(1, reader.Read()!.Number);
            Assert.Null(reader.Read());
        };
        ForkProngs.RunSource<Event>(Scan(() => {
            int call = ++calls;
            return call <= 3 * capacity ? default
                : call == 3 * capacity + 1 ? new(new Event(1), false) : new(null, true);
        }), new[] { body, body }, capacity, cancellation.Token);
        Assert.Equal(3 * capacity + 2, calls);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(64)]
    public void EmptyScanYieldsToAlreadyQueuedCallerCallback(int capacity)
    {
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var caller = new ForkCaller(cancellation.Token);
        using var secondScan = new ManualResetEventSlim();
        using var queued = new ManualResetEventSlim();
        using var delivered = new ManualResetEventSlim();
        Thread? outputWorker = null;
        int calls = 0, callerThread = Environment.CurrentManagedThreadId;
        var bodies = new Action<StreamTee<Event>.Reader, CancellationToken>[] {
            (reader, token) => {
                Assert.Equal(1, reader.Read()!.Number);
                secondScan.Wait(token);
                outputWorker = Thread.CurrentThread;
                queued.Set();
                caller.Invoke(() => {
                    Assert.Equal(callerThread, Environment.CurrentManagedThreadId);
                    delivered.Set();
                }, token);
            },
            (reader, token) => {
                Assert.Equal(1, reader.Read()!.Number);
                Assert.Null(reader.Read());
            },
        };
        ForkProngs.RunSource<Event>(Scan(() => {
            int call = ++calls;
            if (call == 1) return new(new Event(1), false);
            if (call == capacity + 1)
            {
                secondScan.Set();
                queued.Wait(cancellation.Token);
                Assert.True(SpinWait.SpinUntil(() =>
                    (outputWorker!.ThreadState & ThreadState.WaitSleepJoin) != 0, TimeSpan.FromSeconds(5)));
            }
            if (delivered.IsSet) return new(null, true);
            Assert.True(call <= 2 * capacity, "Empty scan withheld caller callback");
            return default;
        }), bodies, capacity, cancellation.Token, caller);
        Assert.True(delivered.IsSet);
    }
}
