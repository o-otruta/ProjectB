using UnityEngine;

namespace ProjectB.Visuals
{
    /// <summary>
    /// Lightweight flipbook animator for voxel models that swaps meshes on a MeshFilter.
    /// Zero GC allocations in Update, optimized for high-density enemy swarms on mobile.
    /// </summary>
    [DisallowMultipleComponent]
    public class VoxelMeshAnimator : MonoBehaviour
    {
        [Header("Mesh Settings")]
        [SerializeField] private MeshFilter targetMeshFilter;
        [Tooltip("Default mesh displayed when idle / stopped")]
        [SerializeField] private Mesh idleMesh;
        [SerializeField] private Mesh[] frames;
        [Tooltip("Attack frames (22.3f): wind-up, then strike. Shown on top of the loop by EnemyAttackMotion; the loop " +
                 "keeps its time meanwhile and comes back where it would have been")]
        [SerializeField] private Mesh[] actionFrames;
        [Tooltip("Optional second set of action frames, such as the Bloated Corpse's spit.")]
        [SerializeField] private Mesh[] secondaryActionFrames;

        [Header("Playback Settings")]
        [SerializeField] private bool playOnEnable = true;
        [Tooltip("Animation speed in frames per second (8-12 is typical for voxel stop-motion)")]
        [SerializeField] private float framesPerSecond = 10f;
        [SerializeField] private bool loop = true;
        [Tooltip("Adds a random time offset on enable to desynchronize swarms of enemies")]
        [SerializeField] private bool randomizeStartOffset = true;

        [Header("Bobbing / Floating Effect")]
        [SerializeField] private bool enableBobbing = false;
        [Tooltip("Transform to apply vertical floating to. Defaults to this transform if unassigned.")]
        [SerializeField] private Transform bobbingTransform;
        [SerializeField] private float bobbingSpeed = 4f;
        [SerializeField] private float bobbingHeight = 0.1f;

        private float timer;
        private int currentFrameIndex = -1;
        private Vector3 baseLocalPosition;
        private bool hasCachedBasePosition;
        private bool isPlaying = true;
        private int heldActionFrame = -1;
        private Vector3 bobOffset;
        private Vector3 additionalOffset;

        public MeshFilter TargetMeshFilter
        {
            get => targetMeshFilter;
            set => targetMeshFilter = value;
        }

        public Mesh IdleMesh
        {
            get => idleMesh;
            set
            {
                idleMesh = value;
                if (!isPlaying && targetMeshFilter != null && idleMesh != null)
                {
                    targetMeshFilter.sharedMesh = idleMesh;
                }
            }
        }

        public Mesh[] Frames
        {
            get => frames;
            set
            {
                frames = value;
                currentFrameIndex = -1;
                UpdateFrame();
            }
        }

        public Mesh[] ActionFrames
        {
            get => actionFrames;
            set => actionFrames = value;
        }

        public bool HasActionFrames => actionFrames != null && actionFrames.Length > 0;

        /// <summary>An attack frame is on screen instead of the loop (<see cref="ShowActionFrame"/>).</summary>
        public bool IsShowingAction => heldActionFrame >= 0;

        /// <summary>
        /// Offset added on top of the bobbing (22.3f: the lunge of a flying enemy). The animator owns the bobbing
        /// transform's local position, so other motion goes through here instead of a second write.
        /// </summary>
        public Vector3 AdditionalOffset
        {
            get => additionalOffset;
            set
            {
                additionalOffset = value;
                if (!enableBobbing) return;
                CacheBasePosition();
                if (bobbingTransform != null && hasCachedBasePosition)
                {
                    bobbingTransform.localPosition = baseLocalPosition + bobOffset + additionalOffset;
                }
            }
        }

        public bool PlayOnEnable
        {
            get => playOnEnable;
            set => playOnEnable = value;
        }

        public bool IsPlaying => isPlaying;

        public float FramesPerSecond
        {
            get => framesPerSecond;
            set => framesPerSecond = value;
        }

        public bool EnableBobbing
        {
            get => enableBobbing;
            set => enableBobbing = value;
        }

        public Transform BobbingTransform
        {
            get => bobbingTransform;
            set
            {
                bobbingTransform = value;
                if (bobbingTransform != null)
                {
                    baseLocalPosition = bobbingTransform.localPosition;
                }
            }
        }

        private void Awake()
        {
            if (targetMeshFilter == null)
            {
                targetMeshFilter = GetComponent<MeshFilter>();
                if (targetMeshFilter == null)
                {
                    targetMeshFilter = GetComponentInChildren<MeshFilter>();
                }
            }

            if (bobbingTransform == null)
            {
                bobbingTransform = transform;
            }

            CacheBasePosition();
        }

        private void CacheBasePosition()
        {
            if (bobbingTransform != null && !hasCachedBasePosition)
            {
                baseLocalPosition = bobbingTransform.localPosition;
                hasCachedBasePosition = true;
            }
        }

        private void RestoreBasePosition()
        {
            bobOffset = Vector3.zero;
            if (bobbingTransform != null && hasCachedBasePosition)
            {
                bobbingTransform.localPosition = baseLocalPosition + additionalOffset;
            }
        }

        private void OnEnable()
        {
            CacheBasePosition();
            RestoreBasePosition();

            if (!playOnEnable)
            {
                Stop();
                return;
            }

            isPlaying = true;
            heldActionFrame = -1;

            if (randomizeStartOffset)
            {
                timer = Random.Range(0f, 10f);
            }
            else
            {
                timer = 0f;
            }

            currentFrameIndex = -1;
            UpdateFrame();
        }

        private void OnDisable()
        {
            RestoreBasePosition();
        }

        private void Update() => Advance(Time.deltaTime);

        /// <summary>One playback step; <see cref="Update"/> calls it with the frame time.</summary>
        public void Advance(float deltaTime)
        {
            if (!isPlaying || deltaTime <= 0f) return;

            bool hasFrames = frames != null && frames.Length > 1;
            if (hasFrames || enableBobbing)
            {
                timer += deltaTime;
            }

            if (hasFrames)
            {
                UpdateFrame();
            }

            if (enableBobbing && bobbingTransform != null)
            {
                // Awake caches the rest position; a component that never woke (EditMode tests) caches it here.
                CacheBasePosition();
                bobOffset = new Vector3(0f, Mathf.Sin(timer * bobbingSpeed) * bobbingHeight, 0f);
                bobbingTransform.localPosition = baseLocalPosition + bobOffset + additionalOffset;
            }
        }

        private void UpdateFrame()
        {
            // An attack frame holds the mesh; the loop time runs on underneath.
            if (heldActionFrame >= 0) return;
            if (frames == null || frames.Length == 0 || targetMeshFilter == null) return;

            int totalFrames = frames.Length;
            int frameIndex = Mathf.FloorToInt(timer * framesPerSecond);

            if (loop)
            {
                frameIndex = (frameIndex % totalFrames + totalFrames) % totalFrames;
            }
            else
            {
                if (frameIndex >= totalFrames)
                {
                    frameIndex = totalFrames - 1;
                    isPlaying = false;
                }
            }

            if (frameIndex != currentFrameIndex)
            {
                currentFrameIndex = frameIndex;
                var mesh = frames[currentFrameIndex];
                if (mesh != null)
                {
                    targetMeshFilter.sharedMesh = mesh;
                }
            }
        }

        /// <summary>
        /// Shows attack frame <paramref name="index"/> (clamped) instead of the loop until <see cref="EndAction"/>. Works
        /// while paused too; without attack frames nothing changes.
        /// </summary>
        public void ShowActionFrame(int index, bool secondary = false)
        {
            Mesh[] selectedFrames = secondary ? secondaryActionFrames : actionFrames;
            if (selectedFrames == null || selectedFrames.Length == 0 || targetMeshFilter == null) return;
            index = Mathf.Clamp(index, 0, selectedFrames.Length - 1);
            Mesh mesh = selectedFrames[index];
            if (mesh == null) return;
            heldActionFrame = index;
            targetMeshFilter.sharedMesh = mesh;
        }

        /// <summary>
        /// Back from an attack frame: the loop frame of the current time, also while paused (a frozen enemy keeps its
        /// pose), or the idle mesh when stopped.
        /// </summary>
        public void EndAction()
        {
            if (heldActionFrame < 0) return;
            heldActionFrame = -1;
            if (targetMeshFilter == null) return;
            // Stop() clears the frame index, Pause() keeps it.
            bool stopped = !isPlaying && currentFrameIndex < 0;
            if (!stopped && frames != null && frames.Length > 0)
            {
                currentFrameIndex = -1;
                UpdateFrame();
            }
            else if (idleMesh != null)
            {
                targetMeshFilter.sharedMesh = idleMesh;
            }
        }

        public void Play()
        {
            heldActionFrame = -1;
            if (!isPlaying)
            {
                isPlaying = true;
                timer = 0f;
                currentFrameIndex = -1;
                UpdateFrame();
            }
        }

        public void Pause() => isPlaying = false;

        /// <summary>Continues from the paused frame (unlike <see cref="Play"/>, which restarts). Sprint 21.7: frozen / stunned enemies.</summary>
        public void Resume() => isPlaying = true;

        public void Stop()
        {
            isPlaying = false;
            heldActionFrame = -1;
            currentFrameIndex = -1;
            timer = 0f;
            RestoreBasePosition();
            if (idleMesh != null && targetMeshFilter != null)
            {
                targetMeshFilter.sharedMesh = idleMesh;
            }
        }
    }
}

