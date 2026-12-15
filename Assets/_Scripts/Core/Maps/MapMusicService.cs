using System;
using VContainer.Unity;

namespace ProjectB.Core
{
    /// <summary>
    /// Plays the map's own run music (22.5a7): a map with <see cref="Data.MapData.gameplayMusic"/> replaces the
    /// catalog's gameplay track for the lifetime of the run's scope. The boss and menu tracks stay shared.
    /// Registered for real runs only: the menu's live background plays the menu music.
    /// </summary>
    public sealed class MapMusicService : IInitializable, IDisposable
    {
        private readonly AudioManager audio;
        private readonly RunScheduleProvider schedule;
        private UnityEngine.AudioClip applied;

        public MapMusicService(AudioManager audio = null, RunScheduleProvider schedule = null)
        {
            this.audio = audio;
            this.schedule = schedule;
        }

        public void Initialize()
        {
            if (audio == null) return;
            var map = schedule?.Map;
            applied = map != null && map.gameplayMusic != null ? map.gameplayMusic : null;
            audio.SetGameplayMusic(applied, map != null ? map.gameplayMusicVolume : 1f);
        }

        public void Dispose()
        {
            // A later run's scope may already have set its own map's track.
            if (audio != null && applied != null && audio.GameplayMusicOverride == applied) audio.SetGameplayMusic(null, switchNow: false);
        }
    }
}
