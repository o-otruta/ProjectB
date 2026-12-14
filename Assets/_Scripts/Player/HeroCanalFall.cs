using ProjectB.Arena;
using ProjectB.Core;
using ProjectB.Data;
using UnityEngine;
using VContainer.Unity;

namespace ProjectB.Player
{
    /// <summary>
    /// Sprint 22.5a4: the hero who walks into a poison canal falls in and dies (author's decision 14.12.2026), whatever
    /// shields him; only Second Wind saves, and then, like a revive, he stands back on the firm ground he last left. In
    /// the invulnerable seconds after a revive or Second Wind a canal only puts him back there. Bridges cover their
    /// liquid; their rails keep him on the deck. Idle on maps without canals.
    /// </summary>
    public sealed class HeroCanalFall : ITickable, System.IDisposable
    {
        /// <summary>Death source id: name and tip on the Game Over screen (DeathTipCatalog).</summary>
        public const string SourceId = "poison_canal";

        private readonly HeroHealth hero;
        private readonly GameManager game;
        private readonly ArenaGenerator arena;
        private Vector3 firmGround;
        private bool hasFirmGround;
        private bool diedInCanal;

        public HeroCanalFall(HeroHealth hero, GameManager game, ArenaGenerator arena)
        {
            this.hero = hero;
            this.game = game;
            this.arena = arena;
            if (game != null) game.OnHeroRevived += OnRevived;
        }

        /// <summary>Where Second Wind and a revive put the hero back: the last point away from every canal.</summary>
        public Vector3 FirmGround => firmGround;

        public void Tick()
        {
            if (hero == null || arena == null || hero.IsDead) return;
            if (game != null && game.CurrentState != GameState.Playing) return;
            CanalLayout canals = arena.Canals;
            if (canals == null || canals.IsEmpty) return;
            Check(canals, arena.Config != null ? arena.Config.Canals : null);
        }

        /// <summary>One look at where the hero stands (tests call it with their own layout).</summary>
        public void Check(CanalLayout canals, CanalSettings settings)
        {
            Vector3 position = hero.transform.position;
            float margin = settings != null ? settings.HeroFallMargin : 0.3f;
            if (!canals.IsLiquidAround(position.x, position.z, margin))
            {
                float firm = settings != null ? settings.FirmGroundDistance : 1f;
                if (!canals.NearCanal(position.x, position.z, firm))
                {
                    firmGround = position;
                    hasFirmGround = true;
                }
                return;
            }

            // Just saved (revive, Second Wind) and still running the same way: back to the bank, not a second death.
            if (hero.IsReviveInvulnerable)
            {
                PutOnFirmGround();
                return;
            }

            diedInCanal = !hero.TakeLethalDamage(SourceId);
            if (!diedInCanal) PutOnFirmGround();
        }

        private void OnRevived()
        {
            if (!diedInCanal) return;
            diedInCanal = false;
            PutOnFirmGround();
        }

        private void PutOnFirmGround()
        {
            Transform heroTransform = hero.transform;
            // The arena centre is always dry (CanalSettings.SafeRadius); the hero keeps his height above the floor.
            Vector3 target = hasFirmGround ? firmGround : Vector3.zero;
            target.y = heroTransform.position.y;
            if (heroTransform.TryGetComponent(out Rigidbody body))
            {
                body.position = target;
                body.linearVelocity = Vector3.zero;
            }

            heroTransform.position = target;
            Physics.SyncTransforms();
        }

        public void Dispose()
        {
            if (game != null) game.OnHeroRevived -= OnRevived;
        }
    }
}
