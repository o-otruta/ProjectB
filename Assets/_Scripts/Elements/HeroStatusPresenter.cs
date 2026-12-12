using ProjectB.Core;
using ProjectB.Data;
using ProjectB.Player;
using UnityEngine;
using VContainer;
using VContainer.Unity;

namespace ProjectB.Elements
{
    /// <summary>
    /// Plan 22.4d: the hero's element statuses on the hero himself, as enemies show theirs. The model takes the tint of
    /// the status with the highest priority (<see cref="ElementRules.DominantTint"/>, colours of
    /// <see cref="ElementConfig"/>) and turns to ice while Frozen, through <see cref="HeroLook"/>; embers, sparks, stars
    /// and drips come from the shared <see cref="ElementalSystem.EmitStatusParticles"/> within its frame budget; a short
    /// sound marks the moment the hero catches fire and the moment he is frozen or stunned, each at most once per
    /// <see cref="HeroStatusConfig.statusSoundInterval"/>. Idle in the attract fight. No allocations in the frame.
    /// </summary>
    public sealed class HeroStatusPresenter : ITickable
    {
        private readonly HeroElementStatus status;
        private readonly ElementalSystem elemental;
        private readonly HeroStatusConfig config;
        private readonly AudioManager audio;
        private StatusFlags previous;
        private float clock;
        private float nextParticleTime;
        private float nextBurningSound = float.NegativeInfinity;
        private float nextControlSound = float.NegativeInfinity;

        [Inject]
        public HeroStatusPresenter(HeroElementStatus status, ElementalSystem elemental, HeroStatusConfig config,
            AudioManager audio)
        {
            this.status = status;
            this.elemental = elemental;
            this.config = config;
            this.audio = audio;
        }

        /// <summary>Sounds the presenter asked for (tests): catching fire, and Frozen or Stunned.</summary>
        public int BurningSounds { get; private set; }

        public int ControlSounds { get; private set; }

        private HeroStatusConfig Config => config != null ? config : HeroStatusConfig.Default;

        void ITickable.Tick() => Tick(Time.deltaTime);

        public void Tick(float deltaTime)
        {
            if (status == null || !status.Enabled || status.Hero == null) return;
            HeroHealth hero = status.Hero;
            Present(hero.IsDead ? StatusFlags.None : status.Flags, deltaTime);
        }

        /// <summary>Shows <paramref name="flags"/> on the hero: tint, sounds, particles (the frame; tests call it too).</summary>
        public void Present(StatusFlags flags, float deltaTime)
        {
            HeroHealth hero = status != null ? status.Hero : null;
            if (hero == null) return;
            ShowOnModel(hero.Look, flags);

            if (deltaTime <= 0f) return;
            clock += deltaTime;
            PlaySounds(flags);
            EmitParticles(hero, flags);
        }

        private void ShowOnModel(HeroLook look, StatusFlags flags)
        {
            StatusFlags tint = ElementRules.DominantTint(flags);
            if (tint == look.Status) return;
            ElementConfig elements = elemental != null ? elemental.ElementConfig : ElementConfig.Default;
            Color colour = tint == StatusFlags.None ? Color.clear : elements.GetStatusTint(tint);
            look.SetStatus(tint, colour, tint == StatusFlags.Frozen ? 1f : 0f);
        }

        private void PlaySounds(StatusFlags flags)
        {
            StatusFlags added = flags & ~previous;
            previous = flags;
            if (added == StatusFlags.None) return;

            HeroStatusConfig c = Config;
            if ((added & StatusFlags.Burning) != 0 && clock >= nextBurningSound)
            {
                nextBurningSound = clock + c.statusSoundInterval;
                BurningSounds++;
                audio?.PlaySfx(SfxType.ReactionWildfire, c.statusSoundVolume);
            }

            if ((added & (StatusFlags.Frozen | StatusFlags.Stunned)) != 0 && clock >= nextControlSound)
            {
                nextControlSound = clock + c.statusSoundInterval;
                ControlSounds++;
                SfxType sound = (added & StatusFlags.Frozen) != 0 ? SfxType.ReactionFreeze : SfxType.ReactionShock;
                audio?.PlaySfx(sound, c.statusSoundVolume);
            }
        }

        private void EmitParticles(HeroHealth hero, StatusFlags flags)
        {
            if (elemental == null || (flags & StatusParticles.EmittingStatuses) == 0 || clock < nextParticleTime) return;
            float interval = elemental.ElementConfig.particleInterval;
            nextParticleTime = clock + interval * Random.Range(0.8f, 1.25f);
            HeroStatusConfig c = Config;
            elemental.EmitStatusParticles(flags, hero.transform.position, c.particleHeight, c.particleRadius);
        }
    }
}
