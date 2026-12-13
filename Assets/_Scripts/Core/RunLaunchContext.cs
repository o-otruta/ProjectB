using System;
using ProjectB.Data;
using ProjectB.Meta;

namespace ProjectB.Core
{
    public enum RunLaunchMode
    {
        Normal = 0,
        Attract = 1
    }

    /// <summary>
    /// Root-scope launch mode read by <see cref="GameLifetimeScope"/> and <see cref="GameManager"/>
    /// to run <c>Gameplay</c> either as a real run or as an isolated background attract fight in the main menu.
    /// </summary>
    public sealed class RunLaunchContext
    {
        private Action<HeroData> attractHeroSwitchHandler;
        private Action<Action> attractFadeHandler;

        public RunLaunchMode Mode { get; private set; } = RunLaunchMode.Normal;
        public bool IsAttract => Mode == RunLaunchMode.Attract;
        public HeroData AttractHeroOverride { get; private set; }
        public int AttractSeed { get; private set; }
        public MapData MapOverride { get; private set; }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal bool IsDevelopmentMapOverride { get; private set; }

        public bool TrySetDevelopmentMap(MapData map)
        {
            if (map == null || map.runSchedule == null) return false;

            SetNormal(map);
            IsDevelopmentMapOverride = true;
            return true;
        }
#endif

        public void SetNormal(MapData map = null)
        {
            Mode = RunLaunchMode.Normal;
            AttractHeroOverride = null;
            AttractSeed = 0;
            MapOverride = map;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            IsDevelopmentMapOverride = false;
#endif
        }

        /// <summary>
        /// The menu's live background: <paramref name="map"/> is the hub's map card (22.10); null, the campaign's first.
        /// </summary>
        public void SetAttract(HeroData heroOverride = null, int seed = 0, MapData map = null)
        {
            Mode = RunLaunchMode.Attract;
            AttractHeroOverride = heroOverride;
            AttractSeed = seed;
            MapOverride = map;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            IsDevelopmentMapOverride = false;
#endif
        }

        public HeroData ResolveHero(SelectedHeroService selectedHeroService)
        {
            return AttractHeroOverride != null ? AttractHeroOverride : selectedHeroService?.GetSelectedHero();
        }

        public void BindAttractSession(Action<HeroData> onSwitchHero)
        {
            attractHeroSwitchHandler = onSwitchHero;
        }

        public void UnbindAttractSession(Action<HeroData> onSwitchHero)
        {
            if (attractHeroSwitchHandler == onSwitchHero)
            {
                attractHeroSwitchHandler = null;
            }
        }

        public void NotifyAttractHeroChanged(HeroData hero)
        {
            AttractHeroOverride = hero;
            attractHeroSwitchHandler?.Invoke(hero);
        }

        public void BindAttractFadeHost(Action<Action> onRequestFade)
        {
            attractFadeHandler = onRequestFade;
        }

        public void UnbindAttractFadeHost(Action<Action> onRequestFade)
        {
            if (attractFadeHandler == onRequestFade)
            {
                attractFadeHandler = null;
            }
        }

        public void RequestAttractFade(Action onPeak)
        {
            if (attractFadeHandler != null)
            {
                attractFadeHandler.Invoke(onPeak);
            }
            else
            {
                onPeak?.Invoke();
            }
        }
    }
}
