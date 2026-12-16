using System.Diagnostics.Metrics;
using FluentAssertions;
using Player.Infrastructure.Observability;

namespace Player.Test.Infrastructure.Observability;

public sealed class StuckSessionMetricsTests
{
    [Fact]
    public void Observe_BeforeTheFirstRefresh_ReportsNothing()
    {
        using TestMeterFactory factory = new();
        _ = new StuckSessionMetrics(factory);

        List<(string Name, long Value)> measurements = Measure(factory, () => { });

        measurements
            .Should()
            .NotContain(measurement =>
                measurement.Name == StuckSessionMetrics.StuckSessionsInstrumentName
            );
    }

    [Fact]
    public void SetStuckSessionCount_ThenObserve_ReportsTheLatestCount()
    {
        using TestMeterFactory factory = new();
        var metrics = new StuckSessionMetrics(factory);

        List<(string Name, long Value)> measurements = Measure(
            factory,
            () =>
            {
                metrics.SetStuckSessionCount(4);
                metrics.SetStuckSessionCount(7);
            }
        );

        measurements
            .Should()
            .ContainSingle(measurement =>
                measurement.Name == StuckSessionMetrics.StuckSessionsInstrumentName
            )
            .Which.Value.Should()
            .Be(7);
    }

    [Fact]
    public void RecordRepair_AddsOneToTheRepairedCounter()
    {
        using TestMeterFactory factory = new();
        var metrics = new StuckSessionMetrics(factory);

        List<(string Name, long Value)> measurements = Measure(factory, metrics.RecordRepair);

        measurements
            .Should()
            .ContainSingle(measurement =>
                measurement.Name == StuckSessionMetrics.RepairedSessionsInstrumentName
            )
            .Which.Value.Should()
            .Be(1);
    }

    // Counters report when they are recorded, gauges when they are observed:
    // the listener starts before the action and observes the gauges afterwards.
    private static List<(string Name, long Value)> Measure(TestMeterFactory factory, Action act)
    {
        List<(string Name, long Value)> measurements = [];
        using var listener = new MeterListener
        {
            InstrumentPublished = (instrument, source) =>
            {
                if (factory.Meters.Contains(instrument.Meter))
                {
                    source.EnableMeasurementEvents(instrument);
                }
            },
        };
        listener.SetMeasurementEventCallback<long>(
            (instrument, value, tags, state) => measurements.Add((instrument.Name, value))
        );
        listener.Start();

        act();
        listener.RecordObservableInstruments();

        return measurements;
    }

    private sealed class TestMeterFactory : IMeterFactory
    {
        public List<Meter> Meters { get; } = [];

        public Meter Create(MeterOptions options)
        {
            var meter = new Meter(options);
            Meters.Add(meter);
            return meter;
        }

        public void Dispose()
        {
            foreach (Meter meter in Meters)
            {
                meter.Dispose();
            }
        }
    }
}
