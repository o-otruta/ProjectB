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
        private readonly Action<GameOverEvent> onGameOver;

        public RunMapProgressRecorder(GameEventBus events, RunClock clock, RunScheduleProvider schedule,
            MapSelectionService maps)
        {
            this.events = events;
            this.clock = clock;
            this.schedule = schedule;
            this.maps = maps;
            onGameOver = Record;
        }

        public void Start() => events.Subscribe(onGameOver);
        public void Dispose() => events.Unsubscribe(onGameOver);

        private void Record(GameOverEvent result) => maps.RecordRun(schedule.Map, clock.Seconds, result.Outcome);
    }
}
