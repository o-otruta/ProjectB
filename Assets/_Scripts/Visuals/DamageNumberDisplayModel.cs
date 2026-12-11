using UnityEngine;
using ProjectB.Elements;

namespace ProjectB.Visuals
{
    /// <summary>One floating number on screen.</summary>
    public struct DamageNumberEntry
    {
        public Vector3 Position;
        public Vector3 Velocity;
        public int Value;
        public Color Color;
        /// <summary>Sprint 21.11: per-number outline; alpha 0 keeps the material's dark outline.</summary>
        public Color32 OutlineColor;
        public float BaseScale;
        public float PopPeak;
        public float Age;
        public float Lifetime;
        public float Importance;
        public float AlphaMultiplier;
        public bool IsCrit;
        public bool IsHeroDamage;
        /// <summary>Sprint 21.11: what the number stands for, so a style change can recolour it (<see cref="DamageNumberDisplayModel.Restyle"/>).</summary>
        public Element Element;
        public bool IsBlocked;
        public bool IsBoss;
        public bool IsKillingBlow;
        /// <summary>Scale before the crit style's own boost.</summary>
        public float StyleFreeScale;
    }

    /// <summary>
    /// Sprint 19.3: decides which aggregated sums become numbers and how they look — mode filter
    /// (Full / Compact / Off), importance sizing by share of max HP, the hero exclusion zone, side placement
    /// for boss crits and a hard on-screen limit that replaces the least important number. Pure C#, no allocations.
    /// </summary>
    public sealed class DamageNumberDisplayModel : IAggregatedDamageSink
    {
        private readonly DamageNumberEntry[] entries = new DamageNumberEntry[DamageNumberConfig.HARD_MAX_ACTIVE];
        private int count;
        private uint rngState = 0x9E3779B9u;
        private float bossSideSign = 1f;

        private DamageNumberConfig config;
        private DamageNumberConfig fallbackConfig;

        private DamageNumberMode mode = DamageNumberMode.Compact;

        public DamageNumberMode Mode
        {
            get => mode;
            set
            {
                mode = value;
                MaxActive = value == DamageNumberMode.Compact ? Config.CompactMaxActiveClamped : Config.MaxActiveClamped;
                if (count > MaxActive) count = MaxActive;
            }
        }

        public int MaxActive { get; private set; } = 30;
        public int Count => count;

        public bool HasHero { get; set; }
        public Vector3 HeroPosition { get; set; }
        /// <summary>Camera view direction: the hero zone is tested where the view ray through a number meets the ground.</summary>
        public Vector3 CameraForward { get; set; } = new Vector3(0f, -0.7071f, 0.7071f);
        /// <summary>Camera projection × view for the screen-space keep-out box around the hero (set with <see cref="SetScreen"/>).</summary>
        public bool HasScreen { get; private set; }
        private Matrix4x4 viewProjection;
        private float projectionScaleY = 1f;
        private float screenWidth;
        private float screenHeight;
        private float screenShortSide;

        /// <summary>Screen-right direction in world space (boss side crits, sideways drift).</summary>
        public Vector3 CameraRight { get; set; } = Vector3.right;

        public DamageNumberConfig Config => config != null ? config : (fallbackConfig ??= ScriptableObject.CreateInstance<DamageNumberConfig>());

        public DamageNumberDisplayModel(DamageNumberConfig config = null)
        {
            Configure(config);
        }

        public void Configure(DamageNumberConfig newConfig)
        {
            config = newConfig;
            Mode = Config.defaultMode;
        }

        public ref readonly DamageNumberEntry Get(int index) => ref entries[index];

        /// <summary>Enables the screen-space hero keep-out box (perspective camera).</summary>
        public void SetScreen(Matrix4x4 projection, Matrix4x4 worldToCamera, float width, float height)
        {
            viewProjection = projection * worldToCamera;
            projectionScaleY = Mathf.Abs(projection.m11) > 1e-5f ? Mathf.Abs(projection.m11) : 1f;
            screenWidth = width;
            screenHeight = height;
            screenShortSide = Mathf.Min(width, height);
            HasScreen = width > 0f && height > 0f;
        }

        public void ClearScreen() => HasScreen = false;

        private bool TryProject(Vector3 world, out Vector2 screen, out float depth)
        {
            Vector4 clip = viewProjection * new Vector4(world.x, world.y, world.z, 1f);
            depth = clip.w;
            if (clip.w <= 1e-4f)
            {
                screen = default;
                return false;
            }
            screen = new Vector2((clip.x / clip.w * 0.5f + 0.5f) * screenWidth, (clip.y / clip.w * 0.5f + 0.5f) * screenHeight);
            return true;
        }

        /// <summary>
        /// Pushes a number sideways (along screen-right) out of a pixel box around the hero and its HP bar.
        /// The HP bar is a fixed-size UI element, so a world-space radius alone cannot keep numbers off it.
        /// </summary>
        public Vector3 PushOutOfHeroScreenBox(Vector3 position)
        {
            if (!HasScreen || !HasHero) return position;
            if (!TryProject(HeroPosition, out Vector2 hero, out _)) return position;
            if (!TryProject(position, out Vector2 p, out float depth)) return position;

            DamageNumberConfig c = Config;
            float scale = screenShortSide / Mathf.Max(1f, c.referenceShortSide);
            float halfWidth = c.heroScreenHalfWidth * scale;
            float below = c.heroScreenBelow * scale;
            float above = c.heroScreenAboveMargin * scale;
            if (TryProject(HeroPosition + Vector3.up * c.heroHeadHeight, out Vector2 head, out _))
            {
                above += Mathf.Max(0f, head.y - hero.y);
            }

            float dx = p.x - hero.x;
            float dy = p.y - hero.y;
            if (dx <= -halfWidth || dx >= halfWidth || dy <= -below || dy >= above) return position;

            float sign = Mathf.Abs(dx) > 0.5f ? Mathf.Sign(dx) : 1f;
            float shiftPixels = sign * halfWidth - dx;
            float worldPerPixel = 2f * depth / (projectionScaleY * screenHeight);
            Vector3 right = CameraRight;
            if (right.sqrMagnitude < 1e-6f) right = Vector3.right;
            return position + right.normalized * (shiftPixels * worldPerPixel);
        }

        public void Clear() => count = 0;

        public void SetSeed(uint seed) => rngState = seed == 0 ? 1u : seed;

        // ---------------------------------------------------------------- input

        public void OnAggregated(in AggregatedDamage damage)
        {
            if (damage.Total <= 0 || Mode == DamageNumberMode.Off) return;
            DamageNumberConfig c = Config;

            float share = damage.TargetMaxHp > 0 ? (float)damage.Total / damage.TargetMaxHp : 0.1f;
            float sizeShare = damage.IsKillingBlow && !damage.IsBoss ? Mathf.Min(share, c.killShareCap) : share;
            float sizeT = ShareToImportance(sizeShare, c);

            Vector3 basePosition = damage.Position;
            if (damage.IsBoss)
            {
                // No numbers over a boss body: only large crits, beside the silhouette. The running sum lives at the HP bar.
                if (!damage.IsCrit || share < c.bossSideCritMinFraction) return;
                Vector3 side = CameraRight;
                side.y = 0f;
                if (side.sqrMagnitude < 1e-6f) side = Vector3.right;
                side.Normalize();
                // Put the number on the side away from the hero so it never covers the hero or its HP bar.
                float sign = bossSideSign;
                if (HasHero)
                {
                    float away = (damage.Position.x - HeroPosition.x) * side.x + (damage.Position.z - HeroPosition.z) * side.z;
                    if (Mathf.Abs(away) > 0.05f) sign = Mathf.Sign(away);
                }
                basePosition += side * (sign * (Mathf.Max(0f, damage.TargetRadius) + c.bossSideOffset));
                bossSideSign = -bossSideSign;
            }
            else if (Mode == DamageNumberMode.Compact)
            {
                bool keep = damage.IsCrit || (damage.IsKillingBlow && c.compactShowKillingBlows);
                if (!keep) return;
            }

            float importance = Mathf.Clamp01(
                sizeT
                + (damage.IsCrit ? c.critImportanceBonus : 0f)
                + (damage.IsKillingBlow ? c.killImportanceBonus : 0f));

            ResolveColors(in damage, c, out Color color, out Color32 outline);

            float scale = Mathf.Lerp(c.minScale, c.maxScale, sizeT) * (damage.IsCrit ? c.critScaleMultiplier : 1f);

            int index = Spawn(basePosition, damage.Total, color, scale * CritStyleScale(damage.IsCrit, c), importance,
                damage.IsCrit, isHero: false, applyHeroZone: true, outline);
            if (index < 0) return;
            ref DamageNumberEntry e = ref entries[index];
            e.Element = damage.Element;
            e.IsBlocked = damage.IsBlocked;
            e.IsBoss = damage.IsBoss;
            e.IsKillingBlow = damage.IsKillingBlow;
            e.StyleFreeScale = scale;
        }

        private static float CritStyleScale(bool isCrit, DamageNumberConfig c) =>
            isCrit && c.critStyle == DamageNumberCritStyle.Size ? c.critSizeStyleScale : 1f;

        /// <summary>
        /// Re-applies the colour and crit style to the numbers already on screen (a style change in the config or the
        /// DEV menu shows at once; the Visual Benchmark shoots one moment in every style).
        /// </summary>
        public void Restyle()
        {
            DamageNumberConfig c = Config;
            for (int i = 0; i < count; i++)
            {
                ref DamageNumberEntry e = ref entries[i];
                if (e.IsHeroDamage) continue;
                var damage = new AggregatedDamage
                {
                    Element = e.Element,
                    IsBlocked = e.IsBlocked,
                    IsBoss = e.IsBoss,
                    IsCrit = e.IsCrit,
                    IsKillingBlow = e.IsKillingBlow
                };
                ResolveColors(in damage, c, out e.Color, out e.OutlineColor);
                e.BaseScale = e.StyleFreeScale * CritStyleScale(e.IsCrit, c);
            }
        }

        /// <summary>Element palette for <see cref="DamageNumberColorStyle.Element"/>; defaults to the shared config.</summary>
        public ElementConfig ElementPalette { get; set; }

        /// <summary>Element colour tuned for small digits: more saturated, never too dark for the night floor.</summary>
        public static Color NumberColor(Color element, DamageNumberConfig c)
        {
            Color.RGBToHSV(element, out float h, out float s, out float v);
            Color tuned = Color.HSVToRGB(h, Mathf.Lerp(s, 1f, c.elementSaturation), Mathf.Max(v, c.elementMinBrightness));
            tuned.a = 1f;
            return tuned;
        }

        /// <summary>Face and outline of a number (21.11): element colour, then the crit style on top.</summary>
        public void ResolveColors(in AggregatedDamage damage, DamageNumberConfig c, out Color face, out Color32 outline)
        {
            outline = default;
            if (damage.IsBlocked)
            {
                face = c.blockedColor;
                return;
            }

            bool elemental = c.colorStyle == DamageNumberColorStyle.Element && damage.Element != Element.None;
            Color elementColor = default;
            if (elemental)
            {
                elementColor = (ElementPalette != null ? ElementPalette : ElementConfig.Default).GetElementColor(damage.Element);
                elementColor.a = 1f;
            }

            // With element colours a cream killing blow would read as fire: physical stays plain white.
            bool neutral = c.colorStyle == DamageNumberColorStyle.Neutral;
            Color plain = elemental
                ? NumberColor(elementColor, c)
                : damage.IsBoss ? c.bossColor : damage.IsKillingBlow && neutral ? c.killColor : c.normalColor;
            if (!damage.IsCrit)
            {
                face = plain;
                return;
            }

            switch (c.critStyle)
            {
                case DamageNumberCritStyle.Size:
                    face = plain;
                    break;
                case DamageNumberCritStyle.LightOutline:
                    face = plain;
                    outline = c.critOutlineColor;
                    break;
                case DamageNumberCritStyle.WhiteFace:
                    face = Color.white;
                    outline = elemental ? elementColor : c.critOutlineColor;
                    break;
                default:
                    face = c.critColor;
                    break;
            }
        }

        /// <summary>Damage taken by the hero (visible in Full and Compact).</summary>
        public void AddHeroDamage(Vector3 heroPosition, int amount)
        {
            if (amount <= 0 || Mode == DamageNumberMode.Off) return;
            DamageNumberConfig c = Config;
            int index = Spawn(heroPosition, amount, c.heroColor, c.heroDamageScale, 1f, isCrit: false, isHero: true, applyHeroZone: false);
            if (index >= 0) entries[index].StyleFreeScale = c.heroDamageScale;
        }

        public static float ShareToImportance(float share, DamageNumberConfig c)
        {
            float minF = Mathf.Max(1e-5f, c.importanceMinFraction);
            float maxF = Mathf.Max(minF * 1.0001f, c.importanceMaxFraction);
            if (share <= minF) return 0f;
            if (share >= maxF) return 1f;
            return Mathf.Clamp01((Mathf.Log10(share) - Mathf.Log10(minF)) / (Mathf.Log10(maxF) - Mathf.Log10(minF)));
        }

        /// <summary>Places a number; returns its slot, or -1 when the screen is full of more important ones.</summary>
        private int Spawn(Vector3 basePosition, int value, Color color, float scale, float importance, bool isCrit, bool isHero,
            bool applyHeroZone, Color32 outline = default)
        {
            DamageNumberConfig c = Config;

            int index;
            if (count < MaxActive)
            {
                index = count++;
            }
            else
            {
                index = FindLeastImportant(out float weakest);
                if (importance <= weakest) return -1;
            }

            Vector3 right = CameraRight;
            right.y = 0f;
            if (right.sqrMagnitude < 1e-6f) right = Vector3.right;
            right.Normalize();

            Vector3 start = basePosition;
            start += right * RandomRange(-c.horizontalJitter, c.horizontalJitter);
            start.y += RandomRange(Mathf.Min(c.spawnHeight.x, c.spawnHeight.y), Mathf.Max(c.spawnHeight.x, c.spawnHeight.y));
            start.y += CountFreshNeighbours(start, index) * c.stackStep;
            if (applyHeroZone)
            {
                start = PushOutOfHeroZone(start, right);
                start = PushOutOfHeroScreenBox(start);
            }

            ref DamageNumberEntry e = ref entries[index];
            e.Position = start;
            e.Velocity = right * RandomRange(-c.sideDrift, c.sideDrift) + Vector3.up * (isCrit ? c.critRiseSpeed : c.riseSpeed);
            e.Value = value;
            e.Color = color;
            e.OutlineColor = outline;
            e.BaseScale = scale;
            e.PopPeak = isCrit ? c.critPopPeakScale : c.popPeakScale;
            e.Age = 0f;
            e.Lifetime = Mathf.Lerp(c.minLifetime, c.maxLifetime, importance);
            e.Importance = importance;
            e.AlphaMultiplier = isHero ? 1f : Mathf.Lerp(c.minAlpha, 1f, importance);
            e.IsCrit = isCrit;
            e.IsHeroDamage = isHero;
            e.Element = Element.None;
            e.IsBlocked = false;
            e.IsBoss = false;
            e.IsKillingBlow = false;
            e.StyleFreeScale = scale;
            return index;
        }

        /// <summary>Fresh numbers near <paramref name="position"/> on XZ (excluding the slot being reused).</summary>
        private int CountFreshNeighbours(Vector3 position, int skipIndex)
        {
            DamageNumberConfig c = Config;
            if (c.stackStep <= 0f || c.stackRadius <= 0f) return 0;
            float r2 = c.stackRadius * c.stackRadius;
            int n = 0;
            for (int i = 0; i < count; i++)
            {
                if (i == skipIndex) continue;
                ref readonly DamageNumberEntry e = ref entries[i];
                if (e.Age > c.stackWindow) continue;
                float dx = e.Position.x - position.x;
                float dz = e.Position.z - position.z;
                if (dx * dx + dz * dz <= r2) n++;
            }
            return Mathf.Min(n, 4);
        }

        /// <summary>Index with the lowest effective importance (older numbers count as less important).</summary>
        private int FindLeastImportant(out float weakest)
        {
            int best = 0;
            weakest = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                ref readonly DamageNumberEntry e = ref entries[i];
                float ageFraction = e.Lifetime > 0f ? e.Age / e.Lifetime : 1f;
                float effective = e.Importance - 0.25f * ageFraction;
                if (effective < weakest)
                {
                    weakest = effective;
                    best = i;
                }
            }
            return best;
        }

        /// <summary>
        /// Keeps a number off the hero on screen. The test runs on the ground plane: the point where the camera ray
        /// through the number hits the ground versus the projected hero centre, so a number floating in front of
        /// the hero under a 45° camera (which would cover the hero and its HP bar) is pushed out as well.
        /// </summary>
        public Vector3 PushOutOfHeroZone(Vector3 position, Vector3 fallbackDirection)
        {
            DamageNumberConfig c = Config;
            float radius = c.heroExclusionRadius;
            if (!HasHero || radius <= 0f) return position;

            Vector3 f = CameraForward;
            float kx = 0f, kz = 0f;
            if (f.y < -0.05f)
            {
                kx = f.x / -f.y;
                kz = f.z / -f.y;
            }

            float height = position.y - HeroPosition.y;
            float groundX = position.x + kx * height;
            float groundZ = position.z + kz * height;
            float centreX = HeroPosition.x + kx * c.heroZoneCenterHeight;
            float centreZ = HeroPosition.z + kz * c.heroZoneCenterHeight;

            float dx = groundX - centreX;
            float dz = groundZ - centreZ;
            float sq = dx * dx + dz * dz;
            if (sq >= radius * radius) return position;

            float len = Mathf.Sqrt(sq);
            if (len < 1e-4f)
            {
                dx = fallbackDirection.x;
                dz = fallbackDirection.z;
                len = Mathf.Sqrt(dx * dx + dz * dz);
                if (len < 1e-4f) { dx = 1f; dz = 0f; len = 1f; }
            }

            float targetX = centreX + dx / len * radius;
            float targetZ = centreZ + dz / len * radius;
            position.x += targetX - groundX;
            position.z += targetZ - groundZ;
            return position;
        }

        // ---------------------------------------------------------------- update

        public void Tick(float deltaTime)
        {
            if (deltaTime <= 0f) return;
            DamageNumberConfig c = Config;
            for (int i = count - 1; i >= 0; i--)
            {
                ref DamageNumberEntry e = ref entries[i];
                e.Age += deltaTime;
                if (e.Age >= e.Lifetime)
                {
                    entries[i] = entries[--count];
                    continue;
                }

                e.Position += e.Velocity * deltaTime;
                e.Velocity.y = Mathf.Max(c.minRiseSpeed, e.Velocity.y - c.gravity * deltaTime);
                // Rising moves a number up the screen; under a tilted camera that can carry it onto the hero.
                if (!e.IsHeroDamage)
                {
                    e.Position = PushOutOfHeroZone(e.Position, CameraRight);
                    e.Position = PushOutOfHeroScreenBox(e.Position);
                }
            }
        }

        /// <summary>Current pop scale (pop-in then settle) and alpha (fade near the end) of an entry.</summary>
        public void Evaluate(in DamageNumberEntry e, out float scale, out float alpha)
        {
            DamageNumberConfig c = Config;
            float t = e.Lifetime > 0f ? Mathf.Clamp01(e.Age / e.Lifetime) : 1f;
            float popIn = Mathf.Clamp(c.popInFraction, 0.01f, 0.99f);
            float pop = t < popIn
                ? Mathf.Lerp(c.popStartScale, e.PopPeak, t / popIn)
                : Mathf.Lerp(e.PopPeak, c.popEndScale, (t - popIn) / (1f - popIn));
            scale = e.BaseScale * pop;

            float fadeStart = Mathf.Clamp(c.fadeStartFraction, 0f, 0.99f);
            float fade = t > fadeStart ? 1f - (t - fadeStart) / (1f - fadeStart) : 1f;
            alpha = Mathf.Clamp01(fade) * e.AlphaMultiplier * e.Color.a;
        }

        private float RandomRange(float min, float max)
        {
            // xorshift32: deterministic per model, no UnityEngine.Random state shared with gameplay.
            uint x = rngState;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            rngState = x;
            return min + (max - min) * ((x & 0xFFFFFF) / 16777215f);
        }
    }
}
