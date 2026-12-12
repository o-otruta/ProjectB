using UnityEngine;
using UnityEngine.Pool;
using ProjectB.Core.Events;
using ProjectB.Data.Enemies;
using ProjectB.Elements;

namespace ProjectB.Enemies
{
    /// <summary>What the goblin shaman is doing (22.3a4).</summary>
    public enum ShamanState
    {
        /// <summary>
        /// No puddle to stand in: keeps its distance and throws plain bolts at the hero — physical damage, no status, no
        /// touch of the ground (author, 12.12.2026) — looking for a puddle now and then.
        /// </summary>
        Ranged,
        /// <summary>Walks to the puddle it found (or waits a frame or two for the search to answer).</summary>
        Seek,
        /// <summary>Stands in a puddle and casts bolts of its element at the hero.</summary>
        Cast
    }

    /// <summary>
    /// Goblin Shaman (22.3a4). Walks to the nearest puddle (any kind, the hero's or the enemies'), stands in it and casts
    /// bolts of that puddle's element: fire, water, frost on ice, lightning on electrified water, poison, tar. A bolt is a
    /// real element hit (22.4i): statuses on the hero by the shared rules, a touch of the ground where it lands. Away from
    /// puddles it keeps its distance like any shooter and throws the same bolt without an element: plain physical damage
    /// (author, 12.12.2026; it used to walk at the hero and bite).
    /// <para>
    /// Searches go through <see cref="PuddleFinder"/> (a few per frame for all shamans). A found puddle counts only when
    /// the hero is within cast range of it, so a shaman does not walk back to a puddle the hero has left. While casting it
    /// checks the cell under its feet every <see cref="GoblinShamanEnemyData.footCheckInterval"/>: a dried puddle sends
    /// it looking again; a hero out of range for <see cref="GoblinShamanEnemyData.heroLostSeconds"/> sends it to look for
    /// a puddle near the hero. The orb on its staff glows in the element's colour while it casts (the glow sub-mesh's
    /// emission, written into its own material copies — no property block).
    /// </para>
    /// </summary>
    public class GoblinShamanEnemy : ShootingEnemy
    {
        /// <summary>How far past the edge cell the shaman aims, so it steps into the puddle rather than onto its rim.</summary>
        public const float SeekInset = 0.25f;
        /// <summary>Close enough to the seek point: if there is no puddle here, it has dried and the shaman looks again.</summary>
        public const float ArriveDistance = 0.3f;

        // Spreads the first searches of shamans spawned together over the search interval (golden-ratio steps).
        private static int spawnCount;

        private GoblinShamanEnemyData shamanData;
        private readonly PuddleQuery query = new PuddleQuery();
        private bool awaitingAnswer;
        private ShamanState state;
        private Element castElement;
        private Vector3 seekPoint;
        private SurfaceType seekKind;
        private bool hasSeekPoint;
        private float seekTimer;
        private float searchTimer;
        private float footTimer;
        private float heroLostTimer;

        public ShamanState State => state;

        /// <summary>Element of the puddle it casts from (None outside <see cref="ShamanState.Cast"/>).</summary>
        public Element CastElement => state == ShamanState.Cast ? castElement : Element.None;

        /// <summary>Where it walks in <see cref="ShamanState.Seek"/> (valid when <see cref="HasSeekPoint"/>).</summary>
        public Vector3 SeekPoint => seekPoint;
        public bool HasSeekPoint => state == ShamanState.Seek && hasSeekPoint;

        /// <summary>A search waits for its answer.</summary>
        public bool IsSearching => awaitingAnswer;

        private float CastRange => shamanData != null && shamanData.weaponData != null ? shamanData.weaponData.range : 12f;

        public override void Initialize(
            EnemyData data,
            Transform heroTarget,
            IObjectPool<EnemyBase> enemyPool,
            GameEventBus bus,
            float difficultyMultiplier = 1f,
            float damageDifficultyMultiplier = -1f)
        {
            // Reset before the base: it re-applies the look, which asks for the glow.
            state = ShamanState.Ranged;
            castElement = Element.None;
            hasSeekPoint = false;
            awaitingAnswer = false;
            seekTimer = 0f;
            heroLostTimer = 0f;
            footTimer = 0f;
            base.Initialize(data, heroTarget, enemyPool, bus, difficultyMultiplier, damageDifficultyMultiplier);
            shamanData = data as GoblinShamanEnemyData;
            // Shamans spawned together do not search on the same frame.
            float interval = shamanData != null ? shamanData.searchInterval : 0.75f;
            searchTimer = Mathf.Repeat(++spawnCount * 0.6180339f, 1f) * interval;
        }

        /// <summary>
        /// The shaman's decisions for one step of <paramref name="deltaTime"/> seconds (called from the movement step;
        /// tests call it directly). Changes the state; walking and casting are done by the movement and attack steps.
        /// </summary>
        public void TickBrain(float deltaTime)
        {
            if (!isAlive || target == null || shamanData == null) return;
            PollAnswer();

            Vector3 position = transform.position;
            switch (state)
            {
                case ShamanState.Ranged:
                    searchTimer -= deltaTime;
                    if (searchTimer <= 0f && !awaitingAnswer)
                    {
                        searchTimer = shamanData.searchInterval;
                        RequestSearch(position, shamanData.searchRadius);
                    }
                    footTimer -= deltaTime;
                    if (footTimer <= 0f)
                    {
                        footTimer = shamanData.footCheckInterval;
                        if (TryGetPuddleUnderFeet(out Element underFeet) && HeroWithin(position, CastRange))
                            EnterCast(underFeet);
                    }
                    break;

                case ShamanState.Seek:
                    seekTimer += deltaTime;
                    if (hasSeekPoint)
                    {
                        // Every frame while walking: a small puddle is crossed in less than a foot-check interval. A
                        // puddle the hero is out of range from (the one it is leaving) does not stop it.
                        if (TryGetPuddleUnderFeet(out Element reached) && HeroWithin(position, CastRange))
                        {
                            EnterCast(reached);
                            break;
                        }
                        if (FlatDistanceSqr(position, seekPoint) <= ArriveDistance * ArriveDistance)
                        {
                            // The puddle dried before the shaman got there: look again from here.
                            hasSeekPoint = false;
                            RequestSearch(position, shamanData.searchRadius);
                        }
                    }
                    if (seekTimer >= shamanData.maxSeekSeconds)
                    {
                        if (TryGetPuddleUnderFeet(out Element late) && HeroWithin(position, CastRange)) EnterCast(late);
                        else EnterRanged(true);
                    }
                    break;

                case ShamanState.Cast:
                    footTimer -= deltaTime;
                    if (footTimer <= 0f)
                    {
                        footTimer = shamanData.footCheckInterval;
                        if (!TryGetPuddleUnderFeet(out Element current))
                        {
                            // The puddle dried (or the crowd pushed the shaman out): find the nearest one.
                            EnterSeek();
                            RequestSearch(position, shamanData.searchRadius);
                            break;
                        }
                        if (current != castElement)
                        {
                            // Water got electrified, ice melted…: the next bolt and the orb follow the puddle.
                            castElement = current;
                            RefreshVisualState();
                        }
                    }
                    heroLostTimer = HeroWithin(position, CastRange) ? 0f : heroLostTimer + deltaTime;
                    if (heroLostTimer > shamanData.heroLostSeconds)
                    {
                        // The hero walked away: a puddle near the hero, or the hero itself.
                        EnterSeek();
                        RequestSearch(target.position, CastRange);
                    }
                    break;
            }
        }

        protected override void UpdateMovement()
        {
            if (shamanData == null) { base.UpdateMovement(); return; }
            TickBrain(Time.deltaTime);
            switch (state)
            {
                case ShamanState.Seek:
                    if (hasSeekPoint) StepToward(seekPoint);
                    else ChaseHero();
                    break;
                case ShamanState.Cast:
                    Vector3 toHero = target.position - transform.position;
                    toHero.y = 0f;
                    if (toHero.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(toHero.normalized);
                    break;
                default:
                    // Ranged: walks up to the shooter's stop distance and stands there, as Goblin Shooter does.
                    base.UpdateMovement();
                    break;
            }
        }

        protected override void UpdateAttack()
        {
            if (shamanData == null) { ContactAttack(); return; }
            // On its way to a puddle it neither bites nor throws; a throw begun before still flies.
            if (state == ShamanState.Seek && !IsWindingUp) return;
            base.UpdateAttack();
        }

        /// <summary>
        /// Casting: the element of the cell under its feet at the moment of the shot, the last known one otherwise.
        /// Away from a puddle: no element, a plain physical bolt.
        /// </summary>
        protected override Element ShotElement =>
            state != ShamanState.Cast ? Element.None
            : TryGetPuddleUnderFeet(out Element underFeet) ? underFeet : castElement;

        /// <summary>
        /// The current of live water does not stun a shaman that walks into it to cast or casts from it: otherwise water
        /// under current (Wet + Shocked = Stun, a shock every tick) would never give a lightning bolt. It still gets Wet,
        /// and every other puddle acts on it as on any enemy.
        /// </summary>
        public override bool IgnoresGroundElement(Element element)
        {
            if (element != Element.Lightning) return false;
            if (state == ShamanState.Cast) return castElement == Element.Lightning;
            return state == ShamanState.Seek && hasSeekPoint && seekKind == SurfaceType.ElectrifiedWater;
        }

        protected override bool TryGetGlowEmission(out Color emission)
        {
            if (state == ShamanState.Cast && castElement != Element.None && shamanData != null)
            {
                Color c = ElementCfg.GetElementColor(castElement) * shamanData.orbGlowIntensity;
                c.a = 1f;
                emission = c;
                return true;
            }
            emission = default;
            return false;
        }

        // ---------------------------------------------------------------- states

        private void EnterCast(Element element)
        {
            state = ShamanState.Cast;
            castElement = element;
            hasSeekPoint = false;
            awaitingAnswer = false;
            heroLostTimer = 0f;
            footTimer = shamanData.footCheckInterval;
            RefreshVisualState();
        }

        private void EnterSeek()
        {
            bool wasCasting = state == ShamanState.Cast;
            state = ShamanState.Seek;
            hasSeekPoint = false;
            seekTimer = 0f;
            heroLostTimer = 0f;
            if (wasCasting)
            {
                CancelShot();
                castElement = Element.None;
                RefreshVisualState();
            }
        }

        private void EnterRanged(bool gaveUp)
        {
            bool wasCasting = state == ShamanState.Cast;
            state = ShamanState.Ranged;
            hasSeekPoint = false;
            seekTimer = 0f;
            // A shaman that could not reach its puddle throws plain bolts for a while before it tries again.
            searchTimer = gaveUp ? shamanData.maxSeekSeconds * 0.5f : shamanData.searchInterval;
            footTimer = shamanData.footCheckInterval;
            if (wasCasting)
            {
                CancelShot();
                castElement = Element.None;
                RefreshVisualState();
            }
        }

        // ---------------------------------------------------------------- search

        private void RequestSearch(Vector3 from, float radius)
        {
            query.From = from;
            query.Radius = radius;
            query.PreferEnemy = shamanData.preferEnemyPuddles;
            awaitingAnswer = true;
            ElementalSystem system = Elemental;
            PuddleFinder finder = system != null ? system.PuddleFinder : null;
            if (finder != null)
            {
                // A full queue: the shaman keeps doing what it does and asks again later.
                if (!finder.Enqueue(query)) awaitingAnswer = false;
                return;
            }
            PuddleFinder.Answer(system != null ? system.Surfaces : null, query);
            PollAnswer();
        }

        private void PollAnswer()
        {
            if (!awaitingAnswer || query.Pending) return;
            awaitingAnswer = false;
            // Only a shaman that is still looking takes the answer.
            bool looking = state == ShamanState.Ranged || (state == ShamanState.Seek && !hasSeekPoint);
            if (!looking) return;

            if (query.Found && HeroWithin(query.Point, CastRange))
            {
                Vector3 position = transform.position;
                Vector3 point = query.Point;
                point.y = position.y;
                Vector3 inward = point - position;
                inward.y = 0f;
                if (inward.sqrMagnitude > 0.0001f) point += inward.normalized * SeekInset;
                bool wasRanged = state == ShamanState.Ranged;
                if (wasRanged && IsWindingUp) CancelShot(); // a plain bolt is not worth standing for: off to the puddle
                state = ShamanState.Seek;
                seekPoint = point;
                seekKind = query.Type;
                hasSeekPoint = true;
                if (wasRanged) seekTimer = 0f;
                return;
            }
            if (state == ShamanState.Seek) EnterRanged(false);
        }

        private bool TryGetPuddleUnderFeet(out Element element)
        {
            element = Element.None;
            ElementalSystem system = Elemental;
            if (system == null) return false;
            if (!system.Surfaces.TryGetNewestAt(transform.position, out SurfaceType type, out _)) return false;
            element = SurfaceRules.ElementOf(type);
            return element != Element.None;
        }

        private bool HeroWithin(Vector3 from, float distance) =>
            target != null && FlatDistanceSqr(from, target.position) <= distance * distance;

        private static float FlatDistanceSqr(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return dx * dx + dz * dz;
        }
    }
}
