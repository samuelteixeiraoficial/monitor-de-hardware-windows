using System.Threading.Channels;

namespace MonitorCore;

public sealed class TelemetryHub : IDisposable
{
    private readonly ITelemetryProvider _provider;
    private readonly Func<double> _clock;
    private readonly TimeSpan _interval;
    private readonly object _stateLock = new();
    private readonly object _pollLock = new();
    private readonly Queue<HistoryPoint> _history = new();
    private readonly List<Channel<SamplePayload>> _subscribers = [];
    private readonly CancellationTokenSource _cts = new();

    private SamplePayload? _latest;
    private Task? _loopTask;
    private long _sampleCount;
    private long _consecutiveErrors;
    private bool _disposed;

    public TelemetryHub(
        ITelemetryProvider provider,
        TimeSpan? sampleInterval = null,
        Func<double>? clock = null)
    {
        _provider = provider ?? throw new ArgumentNullException(nameof(provider));
        _interval = sampleInterval ?? TimeSpan.FromSeconds(1);
        _clock = clock ?? (() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0);
    }

    public int ActiveClients
    {
        get
        {
            lock (_stateLock)
                return _subscribers.Count;
        }
    }

    public long SampleCount => Interlocked.Read(ref _sampleCount);

    public long ConsecutiveErrors => Interlocked.Read(ref _consecutiveErrors);

    public bool PollingActive => _loopTask is not null && !_loopTask.IsCompleted && !_cts.IsCancellationRequested;

    public void Start()
    {
        lock (_stateLock)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_loopTask is not null)
                return;
            _loopTask = Task.Run(() => RunLoopAsync(_cts.Token));
        }
    }

    public SamplePayload CollectOnce()
    {
        RawSystemSnapshot raw;
        lock (_pollLock)
            raw = _provider.Read();

        (SamplePayload sample, HistoryPoint point) = TelemetryMapper.Map(raw, _clock());
        Channel<SamplePayload>[] targets;
        lock (_stateLock)
        {
            _history.Enqueue(point);
            while (_history.Count > TelemetryMapper.MaxHistoryPoints)
                _history.Dequeue();
            _latest = sample;
            targets = [.. _subscribers];
        }

        Interlocked.Exchange(ref _consecutiveErrors, 0);
        Interlocked.Increment(ref _sampleCount);
        foreach (Channel<SamplePayload> ch in targets)
            ch.Writer.TryWrite(sample);

        return sample;
    }

    public SnapshotPayload GetSnapshot()
    {
        lock (_stateLock)
        {
            return new SnapshotPayload(
                Type: "snapshot",
                MaxHistorySec: TelemetryMapper.MaxHistorySec,
                Latest: _latest,
                History: [.. _history]);
        }
    }

    public (ChannelReader<SamplePayload> Reader, SnapshotPayload Snapshot, IDisposable Subscription) Subscribe()
    {
        var channel = Channel.CreateBounded<SamplePayload>(new BoundedChannelOptions(16)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true,
            SingleWriter = false,
        });

        SnapshotPayload snap;
        lock (_stateLock)
        {
            if (_disposed)
            {
                channel.Writer.TryComplete();
            }
            else
            {
                _subscribers.Add(channel);
            }

            snap = new SnapshotPayload(
                Type: "snapshot",
                MaxHistorySec: TelemetryMapper.MaxHistorySec,
                Latest: _latest,
                History: [.. _history]);
        }

        return (channel.Reader, snap, new Unsubscriber(this, channel));
    }

    private void Unsubscribe(Channel<SamplePayload> channel)
    {
        lock (_stateLock)
            _subscribers.Remove(channel);
        channel.Writer.TryComplete();
    }

    private async Task RunLoopAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(_interval);
        try
        {
            do
            {
                try
                {
                    CollectOnce();
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception)
                {
                    if (ct.IsCancellationRequested)
                        break;
                    Interlocked.Increment(ref _consecutiveErrors);
                }
            }
            while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Clean shutdown.
        }
    }

    public void Dispose()
    {
        Task? loop;
        Channel<SamplePayload>[] remaining;
        lock (_stateLock)
        {
            if (_disposed)
                return;
            _disposed = true;
            loop = _loopTask;
            remaining = [.. _subscribers];
            _subscribers.Clear();
        }

        _cts.Cancel();
        foreach (Channel<SamplePayload> ch in remaining)
            ch.Writer.TryComplete();

        if (loop is not null)
        {
            try
            {
                loop.Wait(TimeSpan.FromSeconds(3));
            }
            catch
            {
                // Ensure teardown completes cleanly.
            }
        }

        lock (_pollLock)
            _provider.Dispose();
        _cts.Dispose();
    }

    private sealed class Unsubscriber(TelemetryHub owner, Channel<SamplePayload> channel) : IDisposable
    {
        private int _done;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _done, 1) == 0)
                owner.Unsubscribe(channel);
        }
    }
}
