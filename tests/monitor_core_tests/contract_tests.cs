using MonitorCore;
using Xunit;

namespace MonitorCoreTests;

public sealed class ContractTests
{
    [Theory]
    [InlineData(null, null)]
    [InlineData(0.0, null)]
    [InlineData(-5.0, null)]
    [InlineData(150.0, null)]
    [InlineData(255.0, null)]
    [InlineData(double.NaN, null)]
    [InlineData(double.PositiveInfinity, null)]
    [InlineData(62.46, 62.5)]
    public void SanitizeTemp_RejectsSentinelsAndNonFiniteValues(double? input, double? expected)
    {
        Assert.Equal(expected, TelemetryMapper.SanitizeTemp(input));
    }

    [Fact]
    public void Map_ConvertsUnitsEmitsBaselineSensorsAndFlatHistoryPoint()
    {
        var raw = new RawSystemSnapshot(
            CpuLoadPercent: 42.34,
            CpuTempC: 58.2,
            RamUsedBytes: 16.0 * 1024 * 1024 * 1024,
            RamTotalBytes: 32.0 * 1024 * 1024 * 1024,
            Gpus:
            [
                new RawGpuReading("Intel UHD Graphics 770", true, 5, 45, null, 8, 256, 1024),
                new RawGpuReading("NVIDIA GeForce RTX 3090", false, 61.5, 67.4, 78.2, 245.7, 8192, 24576),
            ],
            Dimms:
            [
                new RawDimmTemp("dimm_b", 41.0),
                new RawDimmTemp("dimm_a", 39.5),
            ],
            StorageTemps:
            [
                new RawStorageTemp("disk_0", "NVMe A", true, 44.0),
                new RawStorageTemp("disk_1", "SATA B", false, 0.0),
            ],
            Drives:
            [
                new RawDriveVolume(@"C:\", "OS", true, 200e9, 1000e9, "disk_0", true),
                new RawDriveVolume(@"D:\", "Dados", false, 500e9, 2000e9, null, false),
            ]);

        (SamplePayload sample, HistoryPoint point) = TelemetryMapper.Map(raw, 1735420000.1234);

        Assert.Equal("sample", sample.Type);
        Assert.Equal(42.3, sample.Live.Cpu);
        Assert.Equal(61.5, sample.Live.Gpu);
        Assert.Equal(245.7, sample.Live.GpuPower);
        Assert.Equal(8.0, sample.Live.VramUsedGb);
        Assert.Equal(24.0, sample.Live.VramTotalGb);
        Assert.Equal(16.0, sample.Live.RamUsedGb);
        Assert.Equal(32.0, sample.Live.RamTotalGb);
        Assert.Equal(58.2, sample.Live.Temps["cpu"]);
        Assert.Equal(67.4, sample.Live.Temps["gpu"]);
        Assert.Equal(78.2, sample.Live.Temps["gpu_mem"]);
        Assert.Null(sample.Live.Temps["ssd_secondary_1"]);

        Assert.Equal(1735420000.123, point.Ts);
        Assert.Equal(42.3, point.Cpu);
        Assert.Equal(58.2, point.CpuTemp);
        Assert.Equal(61.5, point.Gpu);
        Assert.Equal(67.4, point.GpuTemp);
        Assert.Equal(245.7, point.GpuPower);

        DriveReading sysDrive = Assert.Single(sample.Drives, d => d.Id == "drive_sys");
        Assert.Equal("ssd_main", sysDrive.SensorId);
        DriveReading dataDrive = Assert.Single(sample.Drives, d => d.Id != "drive_sys");
        Assert.Null(dataDrive.SensorId);
    }

    [Fact]
    public void Map_MissingGpuAndTempDegradesHonestlyToNull()
    {
        var raw = new RawSystemSnapshot(null, null, null, null, [], [], [], []);
        (SamplePayload sample, HistoryPoint point) = TelemetryMapper.Map(raw, 1.0);

        Assert.Null(sample.Live.Cpu);
        Assert.Null(sample.Live.Gpu);
        Assert.Null(sample.Live.VramUsedGb);
        Assert.Null(sample.Live.VramTotalGb);
        Assert.Null(sample.Live.RamUsedGb);
        Assert.Null(sample.Live.RamTotalGb);
        Assert.Contains(sample.Sensors, s => s.Id == "cpu" && !s.Available);
        Assert.Contains(sample.Sensors, s => s.Id == "gpu" && !s.Available);
        Assert.Contains(sample.Sensors, s => s.Id == "gpu_mem" && !s.Available);
        Assert.Null(point.Cpu);
        Assert.Null(point.GpuTemp);
    }

    [Fact]
    public async Task TelemetryHub_SurvivesTransientExceptionsAndReportsRecovery()
    {
        int calls = 0;
        var faultTwoRecorded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var allowRecovery = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var provider = new StubProvider(() =>
        {
            int n = Interlocked.Increment(ref calls);
            if (n == 1)
                throw new IOException("Transient drive enumeration failure");
            if (n == 2)
                throw new OperationCanceledException("Spurious provider timeout");
            if (n == 3)
            {
                faultTwoRecorded.TrySetResult();
                if (!allowRecovery.Task.Wait(TimeSpan.FromSeconds(5)))
                    throw new TimeoutException("Test did not release recovery gate");
            }
            return new RawSystemSnapshot(42.0, 55.0, 8e9, 16e9, [], [], [], []);
        });

        using var hub = new TelemetryHub(provider, sampleInterval: TimeSpan.FromMilliseconds(20), clock: () => calls);
        (var reader, _, IDisposable sub) = hub.Subscribe();
        using (sub)
        {
            hub.Start();
            using var timeoutCts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await faultTwoRecorded.Task.WaitAsync(timeoutCts.Token);

            Assert.True(hub.PollingActive);
            Assert.Equal(2, hub.ConsecutiveErrors);
            Assert.Equal(0, hub.SampleCount);

            allowRecovery.TrySetResult();
            SamplePayload received = await reader.ReadAsync(timeoutCts.Token);

            Assert.True(hub.PollingActive);
            Assert.True(hub.SampleCount >= 1);
            Assert.Equal(0, hub.ConsecutiveErrors);
            Assert.Equal(42.0, received.Live.Cpu);
        }

        Assert.True(hub.PollingActive);
        hub.Dispose();
        Assert.False(hub.PollingActive);
    }

    [Fact]
    public void TelemetryHub_CapsRingBufferAt901Points()
    {
        int tick = 0;
        var provider = new StubProvider(() => new RawSystemSnapshot(
            tick++, 50, 8e9, 16e9, [], [], [], []));

        using var hub = new TelemetryHub(provider, clock: () => tick);
        for (int i = 0; i < 950; i++)
            hub.CollectOnce();

        SnapshotPayload snap = hub.GetSnapshot();
        Assert.Equal(TelemetryMapper.MaxHistorySec, snap.MaxHistorySec);
        Assert.Equal(TelemetryMapper.MaxHistoryPoints, snap.History.Count);
        Assert.NotNull(snap.Latest);
    }

    private sealed class StubProvider(Func<RawSystemSnapshot> factory) : ITelemetryProvider
    {
        public RawSystemSnapshot Read() => factory();
        public void Dispose() { }
    }
}
