#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Collections.Generic;
using ProjectB.Core;
using ProjectB.Elements;
using ProjectB.Enemies;
using UnityEngine;

namespace ProjectB.UI.DevMenu
{
    /// <summary>
    /// Elements and reactions (21.7): statuses on the nearest enemies, hero surfaces and steam ahead of the hero, a
    /// scripted chain of reactions, clearing all surfaces, the element power table with its hero level (22.4a),
    /// enemy surfaces under the hero with what they do to him (22.4c), and whom puddles hurt: the switches of 22.4e
    /// (own puddles on the hero, enemy puddles on enemies; for this run only) and own surfaces under the hero, and how
    /// loud status damage on the hero is (22.4d: Full / Quiet / Badge only, for this run only).
    /// </summary>
    public sealed class DevElementsTab : IDevMenuTab
    {
        private const int StatusTargets = 10;
        private const float SurfaceRadius = 2.5f;
        private const float SurfaceDuration = 10f;
        private const string Source = "debug_cheat";
        /// <summary>Hero levels the element power table can be pinned to; 0 follows the hero.</summary>
        private static readonly int[] PinLevels = { 0, 1, 20, 40 };
        private static readonly int ElementSourceId = ElementSource.FromId(Source);

        private readonly DevMenuContext c;
        private readonly List<EnemyBase> targets = new List<EnemyBase>(64);

        public DevElementsTab(DevMenuContext context) => c = context;

        public string Title => "Elements";

        public void OnShown() { }

        public void Build(DevMenuBuilder b)
        {
            b.Section("Status on the 10 nearest enemies");
            b.Button("Freeze", () =>
            {
                ApplyStatus(Element.Water);
                ApplyStatus(Element.Frost);
            }, DevMenuStyle.Frost);
            b.Button("Ignite", () => ApplyStatus(Element.Fire), DevMenuStyle.Fire);
            b.Button("Wet", () => ApplyStatus(Element.Water), DevMenuStyle.Water);
            b.Button("Shock", () => ApplyStatus(Element.Lightning), DevMenuStyle.Lightning);
            b.Button("Poison", () => ApplyStatus(Element.Poison), DevMenuStyle.Poison);
            b.Button("Tar", () => ApplyStatus(Element.Tar), DevMenuStyle.Tar);

            b.Section("Hero surface 3 m ahead");
            b.Button("Fire", () => Surface(SurfaceType.Fire), DevMenuStyle.Fire);
            b.Button("Water", () => Surface(SurfaceType.Water), DevMenuStyle.Water);
            b.Button("Ice", () => Surface(SurfaceType.Ice), DevMenuStyle.Frost);
            b.Button("Electrified", () => Surface(SurfaceType.ElectrifiedWater), DevMenuStyle.Lightning);
            b.Button("Poison", () => Surface(SurfaceType.Poison), DevMenuStyle.Poison);
            b.Button("Tar", () => Surface(SurfaceType.Tar), DevMenuStyle.Tar);
            b.Button("Steam", Steam, DevMenuStyle.Steam);

            b.Section("Element power");
            b.Text(PowerLine, DevMenuStyle.Status);
            for (int i = 0; i < PinLevels.Length; i++)
            {
                int level = PinLevels[i];
                string label = level > 0 ? $"Lv {level}" : "Auto";
                b.Button(() => label, () => Power?.PinHeroLevel(level),
                    () => Power != null && Power.PinnedHeroLevel == level ? DevMenuStyle.On : DevMenuStyle.Neutral);
            }

            b.Section("Enemy surface under the hero");
            b.Button("Fire", () => SurfaceUnderHero(SurfaceType.Fire, ElementOwner.Enemy), DevMenuStyle.Fire);
            b.Button("Water", () => SurfaceUnderHero(SurfaceType.Water, ElementOwner.Enemy), DevMenuStyle.Water);
            b.Button("Ice", () => SurfaceUnderHero(SurfaceType.Ice, ElementOwner.Enemy), DevMenuStyle.Frost);
            b.Button("Electrified", () => SurfaceUnderHero(SurfaceType.ElectrifiedWater, ElementOwner.Enemy),
                DevMenuStyle.Lightning);
            b.Button("Poison", () => SurfaceUnderHero(SurfaceType.Poison, ElementOwner.Enemy), DevMenuStyle.Poison);
            b.Button("Tar", () => SurfaceUnderHero(SurfaceType.Tar, ElementOwner.Enemy), DevMenuStyle.Tar);
            b.Text(HeroLine, DevMenuStyle.Status);
            b.Text(HeroStatusLine, DevMenuStyle.Status);
            b.Note("Water, then Ice: a Wet hero on ice is Frozen.");

            b.Section("Status damage feedback (this run)");
            FeedbackButton(b, "Full", HeroStatusFeedback.Full);
            FeedbackButton(b, "Quiet", HeroStatusFeedback.Quiet);
            FeedbackButton(b, "Badge only", HeroStatusFeedback.BadgeOnly);
            b.Note("Full: a burn tick plays like a hit. Quiet: no sound, shake or vignette, a soft glow at the screen edges. " +
                   "Badge only: the badge and the health bar.");

            b.Section("Whom puddles hurt (this run)");
            b.Toggle("Own puddles hurt the hero", () => Elemental != null && Elemental.OwnSurfacesHurtHero,
                on => { if (Elemental != null) Elemental.OwnSurfacesHurtHero = on; });
            b.Toggle("Enemy puddles hurt enemies", () => Elemental != null && Elemental.EnemySurfacesHurtEnemies,
                on => { if (Elemental != null) Elemental.EnemySurfacesHurtEnemies = on; });
            b.Button("Own fire", () => SurfaceUnderHero(SurfaceType.Fire, ElementOwner.Hero), DevMenuStyle.Fire);
            b.Button("Own poison", () => SurfaceUnderHero(SurfaceType.Poison, ElementOwner.Hero), DevMenuStyle.Poison);
            b.Button("Own electrified", () => SurfaceUnderHero(SurfaceType.ElectrifiedWater, ElementOwner.Hero),
                DevMenuStyle.Lightning);
            b.Button("Own ice", () => SurfaceUnderHero(SurfaceType.Ice, ElementOwner.Hero), DevMenuStyle.Frost);
            b.Note("Own surfaces under the hero hurt him by the same numbers as enemy ones while the first switch is on.");

            b.Section("Scenes");
            b.Button("Chain scene", () =>
            {
                if (Elemental == null || c.Health == null || c.Host == null) return;
                c.Host.StartCoroutine(ChainScene());
                c.CloseMenu();
            }, DevMenuStyle.Warn);
            b.Button("Clear surfaces", () =>
            {
                Elemental?.Surfaces.Clear();
                Elemental?.Clouds.Clear();
            }, DevMenuStyle.Neutral);
            b.Text(() => Elemental == null ? "No elemental system"
                : $"Puddles {Elemental.Surfaces.ActiveArea:0} m2  |  fronts {Elemental.Surfaces.ActiveFronts}  |  clouds {Elemental.Clouds.ActiveCount}", DevMenuStyle.Status);
            b.Note("Chain scene: poison explodes, the fire spreads through tar, then lightning runs along the water.");
        }

        private ElementalSystem Elemental => c.Waves != null ? c.Waves.Elemental : null;

        private void FeedbackButton(DevMenuBuilder b, string label, HeroStatusFeedback mode)
        {
            b.Button(() => label, () => { if (c.Health != null) c.Health.StatusFeedback = mode; },
                () => c.Health != null && c.Health.StatusFeedback == mode ? DevMenuStyle.On : DevMenuStyle.Neutral);
        }

        private ElementPower Power => Elemental?.Power;

        /// <summary>The hero side of the element power table now: level, factor and the numbers it gives.</summary>
        private string PowerLine()
        {
            ElementPower p = Power;
            if (p == null) return "No elemental system";
            const ElementOwner hero = ElementOwner.Hero;
            string pin = p.PinnedHeroLevel > 0 ? " (pinned)" : "";
            return $"Lv {p.HeroLevel}{pin}, x{p.Factor(hero):0.00}  |  fire {p.BurningPerSecond(hero):0.#}/s  |  " +
                   $"poison {p.PoisonedPerSecond(hero):0.#}/s  |  current {p.CurrentPerTick(hero)}/tick  |  " +
                   $"explosion {p.ExplosionDamage(hero)}";
        }

        /// <summary>What element statuses do to the hero now (22.4c): enemy power factor and the numbers it gives.</summary>
        private string HeroLine()
        {
            HeroElementStatus h = Elemental?.HeroStatus;
            if (h == null) return "No hero statuses";
            string fire = h.SignedBurningPerSecond < 0f ? $"+{-h.SignedBurningPerSecond:0.#}HP" : $"{h.SignedBurningPerSecond:0.#}";
            string poison = h.SignedPoisonedPerSecond < 0f ? $"+{-h.SignedPoisonedPerSecond:0.#}HP" : $"{h.SignedPoisonedPerSecond:0.#}";
            string current = h.SignedCurrentPerTick < 0 ? $"+{-h.SignedCurrentPerTick}HP" : $"{h.SignedCurrentPerTick}";
            string explosion = h.SignedExplosionDamage < 0 ? $"+{-h.SignedExplosionDamage}HP" : $"{h.SignedExplosionDamage}";
            return $"On the hero now: x{h.EnemyFactor:0.00}  |  fire {fire}/s  |  " +
                   $"poison {poison}/s  |  current {current}/tick  |  explosion {explosion}";
        }

        /// <summary>The hero's element statuses and the speed they leave him.</summary>
        private string HeroStatusLine()
        {
            HeroElementStatus h = Elemental?.HeroStatus;
            if (h == null) return "";
            return $"Hero statuses: {h.Flags}  |  speed x{h.SpeedFactor:0.00}";
        }

        /// <summary>A surface of <paramref name="owner"/> right under the hero, to feel the hero side of the rules.</summary>
        private void SurfaceUnderHero(SurfaceType type, ElementOwner owner)
        {
            if (Elemental == null || c.Health == null) return;
            Vector3 point = c.Health.transform.position;
            point.y = 0f;
            Elemental.Surfaces.Create(type, point, SurfaceRadius, SurfaceDuration, owner, Source);
        }

        /// <summary>One elemental hit (1 damage) on the ten enemies nearest to the hero.</summary>
        private void ApplyStatus(Element element)
        {
            if (c.Waves == null || c.Health == null) return;
            Vector3 heroPos = c.Health.transform.position;
            targets.Clear();
            foreach (EnemyBase enemy in c.Waves.Registry.Enemies)
            {
                if (enemy != null && !enemy.IsDead) targets.Add(enemy);
            }
            targets.Sort((x, y) =>
                (x.transform.position - heroPos).sqrMagnitude.CompareTo((y.transform.position - heroPos).sqrMagnitude));

            int count = Mathf.Min(StatusTargets, targets.Count);
            for (int i = 0; i < count; i++)
            {
                EnemyBase enemy = targets[i];
                if (enemy == null || enemy.IsDead) continue;
                enemy.TakeDamageFrom(1, false, heroPos, isAoE: true, knockbackScale: 0f, element: element, elementSource: ElementSourceId);
            }
            targets.Clear();
            DevLog.Log($"[DevMenu] {element} on {count} enemies");
        }

        /// <summary>A point on the floor <paramref name="ahead"/> metres in front of the hero and <paramref name="right"/> to its right.</summary>
        private Vector3 PointNearHero(float ahead, float right = 0f)
        {
            Transform hero = c.Health.transform;
            Vector3 forward = hero.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.01f) forward = Vector3.forward;
            forward.Normalize();
            Vector3 side = new Vector3(forward.z, 0f, -forward.x);
            Vector3 point = hero.position + forward * ahead + side * right;
            point.y = 0f;
            return point;
        }

        private void Surface(SurfaceType type)
        {
            if (Elemental == null || c.Health == null) return;
            Elemental.Surfaces.Create(type, PointNearHero(3f), SurfaceRadius, SurfaceDuration, ElementOwner.Hero, Source);
        }

        private void Steam()
        {
            if (Elemental == null || c.Health == null) return;
            Elemental.Clouds.Create(CloudType.Steam, PointNearHero(3f), SurfaceRadius, SurfaceDuration, ElementOwner.Hero);
        }

        /// <summary>
        /// Two poison and two tar puddles in a line ahead of the hero, three water puddles to the right. Fire on the
        /// first poison after 1 s (Explosion, then Wildfire through the tar), lightning on the first water after 2.5 s
        /// (Electrify jumps along the water).
        /// </summary>
        private IEnumerator ChainScene()
        {
            ElementalSystem elemental = Elemental;
            SurfaceSystem surfaces = elemental.Surfaces;
            const ElementOwner hero = ElementOwner.Hero;

            Vector3 poisonA = PointNearHero(4f);
            Vector3 waterA = PointNearHero(4f, 4.5f);
            surfaces.Create(SurfaceType.Poison, poisonA, 1.6f, SurfaceDuration, hero, Source);
            surfaces.Create(SurfaceType.Poison, PointNearHero(6.6f), 1.6f, SurfaceDuration, hero, Source);
            surfaces.Create(SurfaceType.Tar, PointNearHero(9.2f), 1.5f, SurfaceDuration, hero, Source);
            surfaces.Create(SurfaceType.Tar, PointNearHero(11.6f), 1.5f, SurfaceDuration, hero, Source);
            surfaces.Create(SurfaceType.Water, waterA, 1.4f, SurfaceDuration, hero, Source);
            surfaces.Create(SurfaceType.Water, PointNearHero(6.2f, 4.5f), 1.4f, SurfaceDuration, hero, Source);
            surfaces.Create(SurfaceType.Water, PointNearHero(8.4f, 4.5f), 1.4f, SurfaceDuration, hero, Source);

            yield return new WaitForSeconds(1f);
            if (Elemental != elemental) yield break;
            surfaces.Touch(Element.Fire, poisonA, 0.6f, hero);

            yield return new WaitForSeconds(1.5f);
            if (Elemental != elemental) yield break;
            surfaces.Touch(Element.Lightning, waterA, 0.6f, hero);
            DevLog.Log($"[DevMenu] chain scene: {surfaces.ExplosionsTotal} explosions so far");
        }
    }
}
#endif
