using UnityEngine;

namespace ProjectB.Enemies
{
    /// <summary>
    /// 21.9: per-enemy copies of the enemy's VoxelLit materials. Hit flash, elite rim, heal glow and status tint are
    /// written into these copies instead of a <see cref="MaterialPropertyBlock"/>: a renderer with a property block
    /// leaves the SRP Batcher for the slow per-draw path, which cost ~3.7 ms of main thread per frame with ~200
    /// enemies on a weak phone. Renderers of one enemy that share a source material share one copy.
    /// Bosses keep the property block (<see cref="ProjectB.Visuals.BossDeathSequence"/> copies it to its proxies).
    /// Bound once when the pool creates the enemy; afterwards writes allocate nothing and are skipped when the look
    /// has not changed.
    /// </summary>
    [DisallowMultipleComponent, AddComponentMenu("")]
    public sealed class EnemyLookMaterials : MonoBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int RimColorId = Shader.PropertyToID("_RimColor");
        private static readonly int RimPowerId = Shader.PropertyToID("_RimPower");
        private static readonly int HitFlashId = Shader.PropertyToID("_HitFlash");
        private static readonly int StatusTintId = Shader.PropertyToID("_StatusTint");
        private static readonly int StatusIceId = Shader.PropertyToID("_StatusIce");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        /// <summary>A material copy and the source values that <see cref="Clear"/> restores.</summary>
        private struct Slot
        {
            public Material Copy;
            public Color BaseColor;
            public Color RimColor;
            public float RimPower;
            public float HitFlash;
            public Color StatusTint;
            public float StatusIce;
            public Color Emission;
        }

        private Slot[] slots;

        // Look last written to every copy; valid only while lookCached (a base-colour-only write invalidates it).
        private bool isClear = true;
        private bool lookCached;
        private Color lastBase;
        private Color lastRim;
        private float lastRimPower;
        private float lastFlash;
        private Color lastStatus;
        private float lastIce;
        private bool lastHasEmission;
        private Color lastEmission;

        public bool IsBound => slots != null;
        public int CopyCount => slots?.Length ?? 0;
        public Material GetCopy(int index) => slots[index].Copy;

        /// <summary>
        /// Replaces the renderers' materials with per-enemy copies. Allocates (material copies, the temporary
        /// material arrays): call once, when the pool creates the enemy.
        /// </summary>
        public void Bind(Renderer[] renderers)
        {
            if (slots != null || renderers == null) return;

            int capacity = 0;
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] != null) capacity += renderers[i].sharedMaterials.Length;
            }

            var sources = new Material[capacity];
            var copies = new Material[capacity];
            int count = 0;
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer renderer = renderers[i];
                if (renderer == null) continue;
                Material[] materials = renderer.sharedMaterials;
                for (int m = 0; m < materials.Length; m++)
                {
                    Material source = materials[m];
                    if (source == null) continue;
                    int found = System.Array.IndexOf(sources, source, 0, count);
                    if (found < 0)
                    {
                        found = count++;
                        sources[found] = source;
                        copies[found] = new Material(source) { name = source.name + " (Enemy)" };
                    }
                    materials[m] = copies[found];
                }
                renderer.sharedMaterials = materials;
            }

            slots = new Slot[count];
            for (int i = 0; i < count; i++)
            {
                Material source = sources[i];
                slots[i] = new Slot
                {
                    Copy = copies[i],
                    BaseColor = ReadColor(source, BaseColorId, Color.white),
                    RimColor = ReadColor(source, RimColorId, Color.clear),
                    RimPower = ReadFloat(source, RimPowerId, 2.6f),
                    HitFlash = ReadFloat(source, HitFlashId, 0f),
                    StatusTint = ReadColor(source, StatusTintId, Color.clear),
                    StatusIce = ReadFloat(source, StatusIceId, 0f),
                    Emission = ReadColor(source, EmissionColorId, Color.black)
                };
            }
        }

        /// <summary>Full look, same values on every copy (the property block it replaces covered whole renderers).</summary>
        public void Apply(Color baseColor, Color rimColor, float rimPower, float hitFlash, Color statusTint,
            bool hasEmission, Color emission, float statusIce = 0f)
        {
            if (slots == null) return;
            // Only what changed is written: a hit flash fading out changes _HitFlash alone, and every property write
            // costs a native call and dirties the copy's SRP Batcher buffer (21.9, profile of a dense scene on S10).
            bool full = isClear || !lookCached;
            bool setBase = full || baseColor != lastBase;
            bool setRim = full || rimColor != lastRim;
            bool setRimPower = full || rimPower != lastRimPower;
            bool setFlash = full || hitFlash != lastFlash;
            bool setStatus = full || statusTint != lastStatus;
            bool setIce = full || statusIce != lastIce;
            bool setEmission = hasEmission && (full || !lastHasEmission || emission != lastEmission);
            bool restoreEmission = !hasEmission && (full || lastHasEmission);
            if (!setBase && !setRim && !setRimPower && !setFlash && !setStatus && !setIce && !setEmission && !restoreEmission)
            {
                return;
            }

            for (int i = 0; i < slots.Length; i++)
            {
                Material copy = slots[i].Copy;
                if (copy == null) continue;
                if (setBase) copy.SetColor(BaseColorId, baseColor);
                if (setRim) copy.SetColor(RimColorId, rimColor);
                if (setRimPower) copy.SetFloat(RimPowerId, rimPower);
                if (setFlash) copy.SetFloat(HitFlashId, hitFlash);
                if (setStatus) copy.SetColor(StatusTintId, statusTint);
                if (setIce) copy.SetFloat(StatusIceId, statusIce);
                if (setEmission) copy.SetColor(EmissionColorId, emission);
                else if (restoreEmission) copy.SetColor(EmissionColorId, slots[i].Emission);
            }

            isClear = false;
            lookCached = true;
            // The last written values: a skipped near-equal value keeps the old one, so small steps still add up.
            if (setBase) lastBase = baseColor;
            if (setRim) lastRim = rimColor;
            if (setRimPower) lastRimPower = rimPower;
            if (setFlash) lastFlash = hitFlash;
            if (setStatus) lastStatus = statusTint;
            if (setIce) lastIce = statusIce;
            lastHasEmission = hasEmission;
            if (setEmission) lastEmission = emission;
        }

        /// <summary>Base colour only; the rest of the look stays as it is (Bomb Slime fuse).</summary>
        public void ApplyBaseColor(Color baseColor)
        {
            if (slots == null) return;
            if (!isClear && lookCached && baseColor == lastBase) return;

            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i].Copy != null) slots[i].Copy.SetColor(BaseColorId, baseColor);
            }

            if (isClear) lookCached = false;
            isClear = false;
            lastBase = baseColor;
        }

        /// <summary>Back to the source materials' look (what removing the property block did).</summary>
        public void Clear()
        {
            if (slots == null || isClear) return;
            for (int i = 0; i < slots.Length; i++)
            {
                Material copy = slots[i].Copy;
                if (copy == null) continue;
                copy.SetColor(BaseColorId, slots[i].BaseColor);
                copy.SetColor(RimColorId, slots[i].RimColor);
                copy.SetFloat(RimPowerId, slots[i].RimPower);
                copy.SetFloat(HitFlashId, slots[i].HitFlash);
                copy.SetColor(StatusTintId, slots[i].StatusTint);
                copy.SetFloat(StatusIceId, slots[i].StatusIce);
                copy.SetColor(EmissionColorId, slots[i].Emission);
            }

            isClear = true;
            lookCached = false;
        }

        private void OnDestroy()
        {
            if (slots == null) return;
            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i].Copy == null) continue;
                if (Application.isPlaying) Destroy(slots[i].Copy);
                else DestroyImmediate(slots[i].Copy);
            }
            slots = null;
        }

        private static Color ReadColor(Material material, int id, Color fallback) =>
            material.HasProperty(id) ? material.GetColor(id) : fallback;

        private static float ReadFloat(Material material, int id, float fallback) =>
            material.HasProperty(id) ? material.GetFloat(id) : fallback;
    }
}
