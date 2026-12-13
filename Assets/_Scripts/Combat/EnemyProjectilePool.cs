using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Pool;
using VContainer;
using ProjectB.Data.Combat;
using ProjectB.Elements;

namespace ProjectB.Combat
{
    /// <summary>
    /// Centralized pool for enemy projectiles shared across all ShootingEnemy instances.
    /// Avoids creating a separate ObjectPool and hierarchy container per enemy.
    /// 22.4i: one pool per weapon and element. A shot of an element is created in that element's colours (shared
    /// material copies, <see cref="ElementMaterialSet"/>) and keeps them for life, so a shot writes no material
    /// property and stays on the SRP Batcher path; physical shots keep the prefab's materials.
    /// </summary>
    public class EnemyProjectilePool : IDisposable
    {
        // Element.None .. Element.Tar.
        private const int ElementSlots = 7;

        private readonly Dictionary<WeaponData, IObjectPool<EnemyProjectile>[]> _pools = new Dictionary<WeaponData, IObjectPool<EnemyProjectile>[]>();
        private readonly List<EnemyProjectile> _activeProjectiles = new List<EnemyProjectile>(64);
        private readonly ElementalSystem _elemental;
        private ElementMaterialSet _elementMaterials;
        private Transform _rootContainer;

        /// <summary>Without the run's element system (tests): shots with an element hit as plain shots and touch nothing.</summary>
        public EnemyProjectilePool() : this(null)
        {
        }

        /// <summary>Shots with an element reach the hero's statuses and the ground through the run's element system (22.4i).</summary>
        [Inject]
        public EnemyProjectilePool(ElementalSystem elemental)
        {
            _elemental = elemental;
        }

        public IReadOnlyList<EnemyProjectile> ActiveProjectiles => _activeProjectiles;

        /// <summary>Element-coloured material copies made so far (tests).</summary>
        public int ElementMaterialCount => _elementMaterials != null ? _elementMaterials.CopyCount : 0;

        /// <summary>A shot of the weapon's own element (<see cref="EnemyWeaponData.ElementOf"/>; physical for a plain weapon).</summary>
        public EnemyProjectile Spawn(
            WeaponData weaponData,
            Vector3 position,
            Vector3 direction,
            int damage,
            Transform heroTarget,
            IDamageable heroDamageable,
            string sourceId = "EnemyProjectile",
            bool fromBoss = false)
        {
            return Spawn(weaponData, position, direction, damage, heroTarget, heroDamageable, sourceId,
                EnemyWeaponData.ElementOf(weaponData), fromBoss);
        }

        /// <summary>A shot carrying <paramref name="element"/>, from the weapon's pool of that element (22.4i).</summary>
        public EnemyProjectile Spawn(
            WeaponData weaponData,
            Vector3 position,
            Vector3 direction,
            int damage,
            Transform heroTarget,
            IDamageable heroDamageable,
            string sourceId,
            Element element,
            bool fromBoss = false)
        {
            if (weaponData == null) return null;

            element = Slot(element);
            IObjectPool<EnemyProjectile> pool = GetOrCreatePool(weaponData, element);
            EnemyProjectile proj = pool.Get();
            if (proj == null) return null;

            proj.transform.position = position;
            proj.Initialize(damage, weaponData.projectileSpeed, direction, pool, heroTarget, heroDamageable, sourceId,
                element, _elemental, fromBoss);
            return proj;
        }

        private IObjectPool<EnemyProjectile> GetOrCreatePool(WeaponData weaponData, Element element)
        {
            if (!_pools.TryGetValue(weaponData, out IObjectPool<EnemyProjectile>[] row))
            {
                row = new IObjectPool<EnemyProjectile>[ElementSlots];
                _pools.Add(weaponData, row);
            }

            int slot = (int)element;
            IObjectPool<EnemyProjectile> pool = row[slot];
            if (pool == null)
            {
                pool = CreatePool(weaponData, element);
                row[slot] = pool;
            }
            return pool;
        }

        private static Element Slot(Element element) => (int)element < ElementSlots ? element : Element.None;

        // Separate from GetOrCreatePool on purpose: a lambda that captures a parameter makes the compiler allocate its
        // closure at method entry, so in the lookup method every enemy shot would allocate one.
        private IObjectPool<EnemyProjectile> CreatePool(WeaponData weaponData, Element element)
        {
            if (_rootContainer == null)
            {
                _rootContainer = new GameObject("EnemyProjectilesContainer").transform;
            }

            return new ObjectPool<EnemyProjectile>(
                createFunc: () => CreateProjectile(weaponData, element),
                actionOnGet: p =>
                {
                    if (p != null)
                    {
                        p.gameObject.SetActive(true);
                        _activeProjectiles.Add(p);
                    }
                },
                actionOnRelease: p =>
                {
                    if (p != null)
                    {
                        RemoveActiveProjectile(p);
                        p.gameObject.SetActive(false);
                    }
                },
                actionOnDestroy: p =>
                {
                    if (p != null)
                    {
                        RemoveActiveProjectile(p);
                        if (Application.isPlaying) UnityEngine.Object.Destroy(p.gameObject);
                        else UnityEngine.Object.DestroyImmediate(p.gameObject);
                    }
                },
                collectionCheck: false,
                defaultCapacity: 16,
                maxSize: 200
            );
        }

        private void RemoveActiveProjectile(EnemyProjectile p)
        {
            for (int i = _activeProjectiles.Count - 1; i >= 0; i--)
            {
                if (ReferenceEquals(_activeProjectiles[i], p))
                {
                    int last = _activeProjectiles.Count - 1;
                    _activeProjectiles[i] = _activeProjectiles[last];
                    _activeProjectiles.RemoveAt(last);
                    return;
                }
            }
        }

        /// <summary>Readies <paramref name="count"/> shots of the weapon's own element.</summary>
        public void Prewarm(WeaponData weaponData, int count = 24)
        {
            Prewarm(weaponData, EnemyWeaponData.ElementOf(weaponData), count);
        }

        /// <summary>Readies <paramref name="count"/> shots of <paramref name="element"/> (22.4i: a shooter that picks the element per shot).</summary>
        public void Prewarm(WeaponData weaponData, Element element, int count = 24)
        {
            if (weaponData == null || count <= 0) return;
            var pool = GetOrCreatePool(weaponData, Slot(element));
            var temp = new EnemyProjectile[count];
            for (int i = 0; i < count; i++)
            {
                temp[i] = pool.Get();
            }
            for (int i = 0; i < count; i++)
            {
                if (temp[i] != null) pool.Release(temp[i]);
            }
        }

        private EnemyProjectile CreateProjectile(WeaponData weaponData, Element element)
        {
            GameObject go;
            if (weaponData.projectilePrefab != null)
            {
                go = UnityEngine.Object.Instantiate(weaponData.projectilePrefab, _rootContainer);
            }
            else
            {
                go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                go.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                go.transform.SetParent(_rootContainer);
                go.transform.localScale = Vector3.one * 0.25f;

                Collider col = go.GetComponent<Collider>();
                if (col != null)
                {
                    col.enabled = false;
                    if (Application.isPlaying) UnityEngine.Object.Destroy(col);
                    else UnityEngine.Object.DestroyImmediate(col);
                }
            }

            if (element != Element.None)
            {
                _elementMaterials ??= new ElementMaterialSet(_elemental != null ? _elemental.ElementConfig : null);
                _elementMaterials.Apply(go, element);
            }

            EnemyProjectile proj = go.GetComponent<EnemyProjectile>();
            if (proj == null)
            {
                proj = go.AddComponent<EnemyProjectile>();
            }
            return proj;
        }

        public void Dispose()
        {
            _activeProjectiles.Clear();
            foreach (var kvp in _pools)
            {
                IObjectPool<EnemyProjectile>[] row = kvp.Value;
                for (int i = 0; i < row.Length; i++) row[i]?.Clear();
            }
            _pools.Clear();

            if (_rootContainer != null)
            {
                if (Application.isPlaying) UnityEngine.Object.Destroy(_rootContainer.gameObject);
                else UnityEngine.Object.DestroyImmediate(_rootContainer.gameObject);
                _rootContainer = null;
            }

            _elementMaterials?.Dispose();
            _elementMaterials = null;
        }
    }
}
