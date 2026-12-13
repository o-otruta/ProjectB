using System;
using ProjectB.Core.Events;
using VContainer.Unity;

namespace ProjectB.Core
{
    public sealed class RunMapProgressRecorder : IStartable, IDisposable
    {
        private readonly GameEventBus events;
        private readonly RunClock clock;
        private readonly RunScheduleProvider schedule;
        private readonly MapSelectionService maps;
        private readonly Action<RunEndedEvent> onRunEnded;

        public RunMapProgressRecorder(GameEventBus events, RunClock clock, RunScheduleProvider schedule,
            MapSelectionService maps)
        {
            this.events = events;
            this.clock = clock;
            this.schedule = schedule;
            this.maps = maps;
            onRunEnded = Record;
        }

        public void Start() => events.Subscribe(onRunEnded);
        public void Dispose() => events.Unsubscribe(onRunEnded);

        private void Record(RunEndedEvent result) => maps.RecordRun(schedule.Map, clock.Seconds, result.Outcome);
    }
}
