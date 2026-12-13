using System;
using System.Collections.Generic;
using NUnit.Framework;
using Unity.Profiling;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using ProjectB.Abilities;
using ProjectB.Core;
using ProjectB.Core.Events;
using ProjectB.Data;
using ProjectB.Data.Enemies;
using ProjectB.Elements;
using ProjectB.Enemies;
using ProjectB.LevelUp;
using ProjectB.Player;
using ProjectB.Visuals;
using Object = UnityEngine.Object;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// Systemic coverage for 21.20g (Earth Spikes): data/catalog/material/palette compliance, multi-target
    /// selection around the hero, Frozen Shatter via ElementalSystem.OnHit, upgrades/Overdrive without pick caps,
    /// Earth-palette GroundFX lifecycle, and zero-GC / zero-pool-growth in combat after LevelUp prewarm.
    /// </summary>
    public class EarthSpikesAbilityTests
    {
        private const string AbilitiesDir = "Assets/_ScriptableObjects/Abilities/";
        private const string CardsDir = "Assets/_ScriptableObjects/Cards/";
        private const string SpikePrefabPath = "Assets/_Prefabs/Abilities/EarthSpikeVisual.prefab";
        private const string SpikeMaterialPath = "Assets/_Materials/Voxels/EarthSpikes_Mat.mat";

        private readonly List<Object> created = new List<Object>();
        private readonly List<IDisposable> disposables = new List<IDisposable>();
        private readonly HashSet<GameObject> preExistingRoots = new HashSet<GameObject>();

        [SetUp]
        public void SetUp()
        {
            preExistingRoots.Clear();
            Scene active = SceneManager.GetActiveScene();
            if (active.IsValid() && active.isLoaded)
            {
                foreach (GameObject root in active.GetRootGameObjects()) preExistingRoots.Add(root);
            }
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = disposables.Count - 1; i >= 0; i--) disposables[i]?.Dispose();
            disposables.Clear();
            for (int i = created.Count - 1; i >= 0; i--)
            {
                if (created[i] != null) Object.DestroyImmediate(created[i]);
            }
            created.Clear();

            Scene active = SceneManager.GetActiveScene();
            if (active.IsValid() && active.isLoaded)
            {
                foreach (GameObject root in active.GetRootGameObjects())
                {
                    if (root != null && !preExistingRoots.Contains(root)) Object.DestroyImmediate(root);
                }
            }
            Physics.SyncTransforms();
        }

        private T Track<T>(T obj) where T : Object
        {
            if (obj != null) created.Add(obj);
            return obj;
        }

        private static T Load<T>(string path) where T : Object
        {
            T asset = AssetDatabase.LoadAssetAtPath<T>(path);
            Assert.IsNotNull(asset, $"Missing asset: {path}");
            return asset;
        }

        private (HeroAbilities hero, EarthSpikesAbility spikes, RunStatistics stats, GameEventBus bus, ElementalSystem elemental) CreateHeroWithSpikes(
            GroundFxSystem groundFx = null,
            ElementalSystem elemental = null)
        {
            var data = Load<EarthSpikesAbilityData>(AbilitiesDir + "EarthSpikesData.asset");
            var bus = new GameEventBus();
            disposables.Add(bus);
            var runtimeStats = new HeroRuntimeStats();
            var runStats = new RunStatistics();

            if (elemental == null)
            {
                var cfg = Track(ScriptableObject.CreateInstance<ElementConfig>());
                var rc = Track(ScriptableObject.CreateInstance<ReactionConfig>());
                rc.enemyPollFrames = 1;
                elemental = new ElementalSystem(cfg, rc, bus, runStats, runtimeStats, groundFx);
                disposables.Add(elemental);
            }

            var go = Track(new GameObject("EarthSpikesHero"));
            var ha = go.AddComponent<HeroAbilities>();
            ha.Construct(runtimeStats, bus, runStatistics: runStats, groundFx: groundFx, elemental: elemental);
            ha.SetAbilityLevelCapOverride(20);
            Assert.IsTrue(ha.AddAbility(data));
            var spikes = ha.GetActiveAbility<EarthSpikesAbility>();
            Assert.IsNotNull(spikes);
            return (ha, spikes, runStats, bus, elemental);
        }

        private EnemyBase SpawnEnemy(int hp, Vector3 position, ElementalSystem elemental, GameEventBus bus)
        {
            var enemyData = Track(ScriptableObject.CreateInstance<EnemyData>());
            enemyData.hp = hp;
            enemyData.speed = 3f;
            enemyData.contactDamage = 5;
            var go = Track(new GameObject("SpikesTestEnemy"));
            go.layer = 8;
            go.transform.position = position;
            go.AddComponent<BoxCollider>().size = Vector3.one * 0.8f;
            var enemy = go.AddComponent<EnemyBase>();
            enemy.Initialize(enemyData, null, null, bus, 1f);
            enemy.SetElementalSystem(elemental);
            return enemy;
        }

        [Test]
        public void EarthSpikes_AssetsCatalogsMaterialAndPalette_MatchSpec()
        {
            var data = Load<EarthSpikesAbilityData>(AbilitiesDir + "EarthSpikesData.asset");
            Assert.AreEqual("EarthSpikes", data.id);
            Assert.AreEqual(AbilityType.Active, data.type);
            Assert.AreEqual(CardRarity.Rare, data.rarity);
            Assert.AreEqual(Element.None, data.element);
            Assert.IsTrue(data.unlockedByDefault, "Earth Spikes must be unlocked without an achievement");
            Assert.AreEqual(1 << 8, data.targetLayer.value);
            Assert.IsNotNull(data.icon);
            Assert.IsNotNull(data.spikePrefab);

            var abilityCatalog = Load<AbilityCatalog>(AbilitiesDir + "AbilityCatalog.asset");
            Assert.Contains(data, abilityCatalog.abilities);

            var abilityCard = Load<AbilityCardData>(CardsDir + "EarthSpikesCard.asset");
            var modDmg = Load<AbilityModifierCardData>(CardsDir + "EarthSpikesMod_Damage.asset");
            var modCount = Load<AbilityModifierCardData>(CardsDir + "EarthSpikesMod_Count.asset");
            var modCd = Load<AbilityModifierCardData>(CardsDir + "EarthSpikesMod_Cooldown.asset");
            var modRadius = Load<AbilityModifierCardData>(CardsDir + "EarthSpikesMod_Radius.asset");

            Assert.AreSame(data, abilityCard.abilityData);
            Assert.AreEqual(CardRarity.Rare, abilityCard.rarity);
            Assert.AreEqual(4, abilityCard.unlockedModifiers.Count);

            var cardCatalog = Resources.Load<CardCatalog>(CardCatalog.DEFAULT_RESOURCE_PATH);
            foreach (CardData c in new CardData[] { abilityCard, modDmg, modCount, modCd, modRadius })
            {
                Assert.Contains(c, cardCatalog.cards);
                if (c is AbilityModifierCardData m)
                {
                    Assert.AreEqual(0, m.maxPicks, $"{m.name}: must have no pick limit");
                    Assert.AreEqual("EarthSpikes", m.targetAbilityId);
                }
            }

            var prefab = Load<GameObject>(SpikePrefabPath);
            var mat = Load<Material>(SpikeMaterialPath);
            Assert.AreEqual("ProjectB/VoxelLit", mat.shader.name);
            Assert.IsTrue(mat.enableInstancing, "VoxelLit material must support GPU instancing");
            var mr = prefab.GetComponentInChildren<MeshRenderer>(true);
            Assert.IsNotNull(mr);
            Assert.AreSame(mat, mr.sharedMaterial);

            var palette = mat.GetTexture("_BaseMap") as Texture2D;
            Assert.IsNotNull(palette);
            foreach (Color32 px in palette.GetPixels32())
            {
                Color.RGBToHSV(px, out float hue, out float sat, out _);
                bool dangerRed = sat > 0.6f && (hue < 12f / 360f || hue > 348f / 360f);
                Assert.IsFalse(dangerRed, $"Earth Spikes palette must avoid danger red, got {(Color)px}");
            }
        }

        [Test]
        public void EarthSpikes_RaisesSpikesUnderDistinctNearbyEnemies_AndSkipsOutOfRangeAndDead()
        {
            var (_, spikes, _, bus, elemental) = CreateHeroWithSpikes();
            var e1 = SpawnEnemy(100, new Vector3(3f, 0f, 0f), elemental, bus);
            var e2 = SpawnEnemy(100, new Vector3(-4f, 0f, 2f), elemental, bus);
            var e3 = SpawnEnemy(100, new Vector3(0f, 0f, 5f), elemental, bus);
            var dead = SpawnEnemy(10, new Vector3(1.5f, 0f, 0f), elemental, bus);
            dead.TakeDamage(100);
            var outOfRange = SpawnEnemy(100, new Vector3(18f, 0f, 0f), elemental, bus);
            Physics.SyncTransforms();

            int spawned = spikes.Fire();
            Assert.AreEqual(3, spawned, "Spawns 3 spikes under the 3 living enemies in range");
            Assert.AreEqual(3, spikes.ActiveSpikeCount);
            Assert.Less(e1.CurrentHp, 100);
            Assert.Less(e2.CurrentHp, 100);
            Assert.Less(e3.CurrentHp, 100);
            Assert.AreEqual(0, dead.CurrentHp);
            Assert.AreEqual(100, outOfRange.CurrentHp);
        }

        [Test]
        public void EarthSpikes_ShattersFrozenEnemy_ThroughElementalSystemOnHit()
        {
            var (_, spikes, runStats, bus, elemental) = CreateHeroWithSpikes();
            var frozen = SpawnEnemy(500, new Vector3(2.5f, 0f, 0f), elemental, bus);
            Physics.SyncTransforms();

            // Apply Wet + Frost to guarantee Frozen status cleanly.
            frozen.TakeDamageFrom(1, false, Vector3.zero, element: Element.Water, elementSource: 901);
            frozen.TakeDamageFrom(1, false, Vector3.zero, element: Element.Frost, elementSource: 902);
            Assert.IsTrue(frozen.HasStatus(StatusFlags.Frozen), "Precondition: enemy must be Frozen");

            int hpBefore = frozen.CurrentHp;
            Assert.AreEqual(1, spikes.Fire());

            Assert.AreEqual(1, elemental.GetReactionCount(ReactionId.Shatter), "Physical Earth Spikes must trigger Shatter");
            Assert.IsFalse(frozen.HasStatus(StatusFlags.Frozen), "Shatter consumes Frozen");
            Assert.Greater(hpBefore - frozen.CurrentHp, Mathf.RoundToInt(spikes.CurrentDamage * 2f),
                "Shatter multiplies physical damage by 2.5x");
            Assert.Greater(runStats.DamageTracker.GetDamage("EarthSpikes"), 0);
        }

        [Test]
        public void EarthSpikes_UpgradesOverdriveAndReadout_WorkAsConfigured()
        {
            var (ha, spikes, _, _, _) = CreateHeroWithSpikes();

            float baseDmg = spikes.CurrentDamage;
            float baseCd = spikes.CurrentCooldown;
            int baseCount = spikes.CurrentSpikeCount;
            float baseRadius = spikes.EffectiveRadius;

            Assert.IsTrue(ha.UpgradeAbility("EarthSpikes", ModifierType.Damage, 8f));
            Assert.IsTrue(ha.UpgradeAbility("EarthSpikes", ModifierType.Count, 1f));
            Assert.IsTrue(ha.UpgradeAbility("EarthSpikes", ModifierType.Cooldown, 0.3f));
            Assert.IsTrue(ha.UpgradeAbility("EarthSpikes", ModifierType.Radius, 0.4f));

            Assert.AreEqual(baseDmg + 8f, spikes.CurrentDamage, 0.001f);
            Assert.AreEqual(baseCount + 1, spikes.CurrentSpikeCount);
            Assert.AreEqual(baseCd - 0.3f, spikes.CurrentCooldown, 0.001f);
            Assert.AreEqual(baseRadius + 0.4f, spikes.EffectiveRadius, 0.001f);

            // Cooldown floor holds at 0.6s even after many cooldown picks.
            for (int i = 0; i < 8; i++) spikes.ApplyModifier(ModifierType.Cooldown, 0.3f);
            Assert.AreEqual(EarthSpikesAbility.MIN_COOLDOWN, spikes.CurrentCooldown, 0.001f);

            // Overdrive I (Lv 10): +20% radius; Overdrive II (Lv 20): +1 spike and enlarged pool.
            float radiusBeforeOd = spikes.EffectiveRadius;
            int countBeforeOd2 = spikes.CurrentSpikeCount;
            for (int lv = 6; lv <= 10; lv++) Assert.IsTrue(ha.UpgradeAbility("EarthSpikes", ModifierType.Damage, 0f));
            Assert.AreEqual(10, spikes.Level);
            Assert.AreEqual(radiusBeforeOd * 1.2f, spikes.EffectiveRadius, 0.001f);
            for (int lv = 11; lv <= 20; lv++) Assert.IsTrue(ha.UpgradeAbility("EarthSpikes", ModifierType.Damage, 0f));
            Assert.AreEqual(20, spikes.Level);
            Assert.AreEqual(countBeforeOd2 + 1, spikes.CurrentSpikeCount);

            AbilityReadout ro = spikes.Readout;
            Assert.AreEqual(spikes.CurrentSpikeCount, ro.Count);
            Assert.AreEqual(spikes.EffectiveRadius, ro.Radius.Value, 0.001f);
        }

        [Test]
        public void EarthSpikes_SpawnsEarthPaletteGroundRing_AndRetractsCleanly()
        {
            var fxConfig = Resources.Load<GroundFxConfig>(GroundFxConfig.DEFAULT_RESOURCE_PATH);
            var groundFx = new GroundFxSystem(fxConfig);
            disposables.Add(groundFx);

            var (_, spikes, _, bus, elemental) = CreateHeroWithSpikes(groundFx: groundFx);
            SpawnEnemy(200, new Vector3(3f, 0f, 0f), elemental, bus);
            SpawnEnemy(200, new Vector3(-3f, 0f, 0f), elemental, bus);
            Physics.SyncTransforms();

            Assert.AreEqual(2, spikes.Fire());
            Assert.AreEqual(2, spikes.ActiveSpikeCount);
            Assert.AreEqual(2, groundFx.ActiveCount, "Each spike spawns an Earth-palette ring");

            // At t = 0.25s (hold phase after 0.08s erupt), spikes remain active above ground.
            spikes.StepSpikes(0.25f);
            Assert.AreEqual(2, spikes.ActiveSpikeCount);

            // After erupt (0.08) + hold (0.40) + retract (0.14) = 0.62s, spikes deactivate and release rings.
            spikes.StepSpikes(0.45f);
            Assert.AreEqual(0, spikes.ActiveSpikeCount);
            Assert.AreEqual(0, groundFx.ActiveCount);
        }

        [Test]
        public void EarthSpikes_PrewarmsPoolsDuringLevelUp_AndSpawnsZeroGcInCombat()
        {
            var (_, spikes, _, bus, elemental) = CreateHeroWithSpikes();
            // Apply Count & Cooldown upgrades as during LevelUp pause; pool grows upfront.
            spikes.ApplyModifier(ModifierType.Count, 3f);
            spikes.ApplyModifier(ModifierType.Cooldown, 0.9f);
            int capacityAfterLevelUp = spikes.SpikeCapacity;
            Assert.GreaterOrEqual(capacityAfterLevelUp, spikes.CurrentSpikeCount);

            SpawnEnemy(100000, new Vector3(3f, 0f, 0f), elemental, bus);
            SpawnEnemy(100000, new Vector3(-3f, 0f, 1f), elemental, bus);
            SpawnEnemy(100000, new Vector3(1f, 0f, 3.5f), elemental, bus);
            SpawnEnemy(100000, new Vector3(-2f, 0f, -3f), elemental, bus);
            SpawnEnemy(100000, new Vector3(4f, 0f, -2f), elemental, bus);
            SpawnEnemy(100000, new Vector3(0f, 0f, -4f), elemental, bus);
            Physics.SyncTransforms();

            // Warmup JIT & VFX caches before measuring combat allocations.
            Assert.Greater(spikes.Fire(), 0);
            spikes.StepSpikes(1f);
            Assert.AreEqual(0, spikes.ActiveSpikeCount);

            Assert.IsTrue(GcAllocs.CanCount(), "GcAllocs must be available");
            using var poolCreateRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Scripts, "AbilityPool.CreateInstance", 16);

            GcAllocs.Begin();
            int fired = spikes.Fire();
            for (int f = 0; f < 40; f++)
            {
                spikes.StepSpikes(0.02f);
            }
            int allocations = GcAllocs.End();

            Assert.AreEqual(6, fired);
            Assert.AreEqual(0, spikes.ActiveSpikeCount);
            Assert.AreEqual(capacityAfterLevelUp, spikes.SpikeCapacity, "Combat must never grow prewarmed spike pool");
            Assert.AreEqual(0, poolCreateRecorder.Count, "Zero AbilityPool.CreateInstance calls during combat");
            Assert.AreEqual(0, allocations, "EarthSpikes combat cycle must allocate 0 GC bytes");
        }
    }
}
