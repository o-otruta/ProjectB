using ProjectB.Core.Events;
using ProjectB.Elements;

namespace ProjectB.Player
{
    /// <summary>
    /// Plan 22.4d: what the player sees and hears when the hero takes damage, by its <see cref="HeroDamageKind"/> and
    /// <see cref="HeroStatusConfig.statusFeedback"/>. Hits (enemies, projectiles, bosses, traps, an Explosion) always get
    /// the full feedback. Damage over time of element statuses:
    /// <list type="bullet">
    /// <item><see cref="HeroStatusFeedback.Full"/> — like a hit: sound, camera shake, red vignette, white flash, number;</item>
    /// <item><see cref="HeroStatusFeedback.Quiet"/> — the number only, and a soft glow of the status colour at the screen
    /// edges while it lasts;</item>
    /// <item><see cref="HeroStatusFeedback.BadgeOnly"/> — nothing but the HUD badge and the health bar.</item>
    /// </list>
    /// The health bar and the "no damage" achievements count every kind.
    /// </summary>
    public static class HeroDamageFeedback
    {
        /// <summary>Hit sound, camera shake, red vignette and the white flash of the model.</summary>
        public static bool HitFeel(HeroDamageKind kind, HeroStatusFeedback mode) =>
            kind == HeroDamageKind.Hit || mode == HeroStatusFeedback.Full;

        /// <summary>The red damage number over the hero.</summary>
        public static bool ShowsNumber(HeroDamageKind kind, HeroStatusFeedback mode) =>
            kind == HeroDamageKind.Hit || mode != HeroStatusFeedback.BadgeOnly;

        /// <summary>The soft glow of a damaging status at the screen edges.</summary>
        public static bool StatusGlow(HeroStatusFeedback mode) => mode == HeroStatusFeedback.Quiet;
    }
}
