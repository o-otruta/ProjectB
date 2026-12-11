using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.Data.Enemies;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// 22.1d2: the wave number as a function of run time — <see cref="LegacyWaveCounter"/> follows <see cref="RunClock"/>,
    /// publishes one <see cref="WaveCompletedEvent"/> per wave in order at any step, and a jump gives the right wave at once.
    /// </summary>
    public class LegacyWaveCounterTests
    {
        private static DensityCurveConfig LoadDensity()
        {
            var density = Resources.Load<DensityCurveConfig>(DensityCurveConfig.DEFAULT_RESOURCE_PATH);
            Assert.IsNotNull(density, "Resources/DensityCurveConfig must exist");
            return density;
        }

        private static List<WaveCompletedEvent> Record(GameEventBus bus)
        {
            var events = new List<WaveCompletedEvent>();
            bus.Subscribe<WaveCompletedEvent>(e => events.Add(e));
            return events;
        }

        [Test]
        public void WaveNumber_MatchesTheOldWaveStarts_OnTheWaveGrid()
        {
            DensityCurveConfig density = LoadDensity();
            var clock = new RunClock();
            var counter = new LegacyWaveCounter(clock, density);

            for (int w = 1; w <= 80; w++)
            {
                float start = density.EvaluateWaveStartSeconds(w);
                clock.JumpTo(start + 0.01f);
                counter.Advance();
                Assert.AreEqual(w, counter.CurrentWave, $"just after W{w}'s start ({start:F2}s)");
                Assert.AreEqual(w, counter.WaveAt(start + 0.01f));
                if (w > 1)
                {
                    Assert.AreEqual(w - 1, counter.WaveAt(start - 0.01f), $"just before W{w}'s start");
                    Assert.AreEqual(start, counter.CurrentWaveStartSeconds, 1e-3f);
                }
                Assert.AreEqual(density.EvaluateWaveStartSeconds(w + 1), counter.NextWaveStartSeconds, 1e-3f);
            }
        }

        [TestCase(0.016f)]
        [TestCase(1f)]
        [TestCase(45f)]
        [TestCase(300f)]
        public void PlayedSeconds_PublishOneEventPerWave_InOrder_AtAnyStep(float dt)
        {
            DensityCurveConfig density = LoadDensity();
            var bus = new GameEventBus();
            var clock = new RunClock();
            var counter = new LegacyWaveCounter(clock, density, bus);
            List<WaveCompletedEvent> events = Record(bus);
            counter.Advance();

            while (clock.Seconds < 1200f)
            {
                clock.Tick(dt, GameState.Playing);
                counter.Advance();
            }

            int expectedWave = counter.WaveAt(clock.Seconds);
            Assert.AreEqual(expectedWave, counter.CurrentWave);
            Assert.AreEqual(expectedWave - 1, events.Count, "one event per wave, none skipped, none doubled");
            for (int i = 0; i < events.Count; i++)
            {
                Assert.AreEqual(i + 1, events[i].CompletedWave, $"event {i} out of order");
                Assert.AreEqual(i + 2, events[i].NextWave);
            }
        }

        [Test]
        public void ClockJump_GivesTheRightWave_WithOneEvent_AndNoBurst()
        {
            DensityCurveConfig density = LoadDensity();
            var bus = new GameEventBus();
            var clock = new RunClock();
            var counter = new LegacyWaveCounter(clock, density, bus);
            List<WaveCompletedEvent> events = Record(bus);
            counter.Advance();

            clock.Tick(5f, GameState.Playing);
            counter.Advance();
            clock.JumpTo(density.EvaluateWaveStartSeconds(30) + 1f); // DEV +1 min / jump to wave / to boss
            counter.Advance();
            Assert.AreEqual(30, counter.CurrentWave);
            Assert.AreEqual(1, events.Count, "a jump is one step, not 29 events");
            Assert.AreEqual(1, events[0].CompletedWave);
            Assert.AreEqual(30, events[0].NextWave);

            // Played seconds after the jump count on from the new wave.
            clock.Tick(density.EvaluateWaveStartSeconds(31) - clock.Seconds + 0.01f, GameState.Playing);
            counter.Advance();
            Assert.AreEqual(31, counter.CurrentWave);
            Assert.AreEqual(2, events.Count);
            Assert.AreEqual(30, events[1].CompletedWave);

            // A new run (Reset) brings the number back to W1 at once.
            clock.Reset();
            counter.Advance();
            Assert.AreEqual(1, counter.CurrentWave);
        }

        [Test]
        public void Pin_HoldsTheAttractWave_AndPublishesNothing()
        {
            DensityCurveConfig density = LoadDensity();
            var bus = new GameEventBus();
            var clock = new RunClock();
            var counter = new LegacyWaveCounter(clock, density, bus);
            List<WaveCompletedEvent> events = Record(bus);

            counter.Pin(14);
            for (int i = 0; i < 100; i++)
            {
                clock.Tick(5f, GameState.Playing);
                counter.Advance();
            }
            Assert.AreEqual(14, counter.CurrentWave);
            Assert.AreEqual(0, events.Count);
        }

        [Test]
        public void WithoutDensity_WavesAreEighteenSecondsLong()
        {
            var clock = new RunClock();
            var counter = new LegacyWaveCounter(clock);
            clock.JumpTo(LegacyWaveCounter.FallbackWaveSeconds * 4f + 0.5f);
            counter.Advance();
            Assert.AreEqual(5, counter.CurrentWave);
            Assert.AreEqual(LegacyWaveCounter.FallbackWaveSeconds * 4f, counter.WaveStartSeconds(5), 1e-4f);
        }

        [Test]
        public void Tick_ZeroGcAllocations()
        {
            DensityCurveConfig density = LoadDensity();
            var bus = new GameEventBus();
            var clock = new RunClock();
            var counter = new LegacyWaveCounter(clock, density, bus);
            int received = 0;
            System.Action<WaveCompletedEvent> onWave = _ => received++;
            bus.Subscribe(onWave);

            counter.Advance();
            clock.Tick(0.1f, GameState.Playing);
            counter.Advance();

            Assert.IsTrue(GcAllocs.CanCount(), "The GC.Alloc recorder must see allocations");
            GcAllocs.Begin();
            for (int i = 0; i < 6000; i++)
            {
                clock.Tick(0.2f, GameState.Playing);
                counter.Advance();
            }
            clock.JumpTo(30f);
            counter.Advance();
            int allocations = GcAllocs.End(); // read before Assert: boxing its arguments would be counted

            Assert.Greater(received, 50, "waves were crossed inside the measured loop");
            Assert.AreEqual(0, allocations, $"LegacyWaveCounter tick allocated {allocations} times");
        }
    }
}
