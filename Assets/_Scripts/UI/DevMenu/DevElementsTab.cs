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
    /// scripted chain of reactions, clearing all surfaces.
    /// </summary>
    public sealed class DevElementsTab : IDevMenuTab
    {
        private const int StatusTargets = 10;
        private const float SurfaceRadius = 2.5f;
        private const float SurfaceDuration = 10f;
        private const float SurfacePotency = 20f;
        private const string Source = "debug_cheat";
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

        /// <summary>One elemental hit (1 damage) on the ten enemies nearest to the hero.</summary>
        private void ApplyStatus(Element element)
        {
            if (c.Waves == null || c.Health == null) return;
            Vector3 heroPos = c.Health.transform.position;
            targets.Clear();
            foreach (EnemyBase enemy in c.Waves.ActiveEnemies)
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
            Elemental.Surfaces.Create(type, PointNearHero(3f), SurfaceRadius, SurfaceDuration, ElementOwner.Hero, SurfacePotency, Source);
        }

        private void Steam()
        {
            if (Elemental == null || c.Health == null) return;
            Elemental.Clouds.Create(CloudType.Steam, PointNearHero(3f), SurfaceRadius, SurfaceDuration, ElementOwner.Hero, 0f);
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
            surfaces.Create(SurfaceType.Poison, poisonA, 1.6f, SurfaceDuration, hero, SurfacePotency, Source);
            surfaces.Create(SurfaceType.Poison, PointNearHero(6.6f), 1.6f, SurfaceDuration, hero, SurfacePotency, Source);
            surfaces.Create(SurfaceType.Tar, PointNearHero(9.2f), 1.5f, SurfaceDuration, hero, SurfacePotency, Source);
            surfaces.Create(SurfaceType.Tar, PointNearHero(11.6f), 1.5f, SurfaceDuration, hero, SurfacePotency, Source);
            surfaces.Create(SurfaceType.Water, waterA, 1.4f, SurfaceDuration, hero, SurfacePotency, Source);
            surfaces.Create(SurfaceType.Water, PointNearHero(6.2f, 4.5f), 1.4f, SurfaceDuration, hero, SurfacePotency, Source);
            surfaces.Create(SurfaceType.Water, PointNearHero(8.4f, 4.5f), 1.4f, SurfaceDuration, hero, SurfacePotency, Source);

            yield return new WaitForSeconds(1f);
            if (Elemental != elemental) yield break;
            surfaces.Touch(Element.Fire, poisonA, 0.6f, hero, SurfacePotency, SurfacePotency);

            yield return new WaitForSeconds(1.5f);
            if (Elemental != elemental) yield break;
            surfaces.Touch(Element.Lightning, waterA, 0.6f, hero, SurfacePotency, SurfacePotency);
            DevLog.Log($"[DevMenu] chain scene: {surfaces.ExplosionsTotal} explosions so far");
        }
    }
}
#endif
