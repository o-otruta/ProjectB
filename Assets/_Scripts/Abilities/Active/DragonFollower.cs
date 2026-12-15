using UnityEngine;

namespace ProjectB.Abilities
{
    public class DragonFollower : MonoBehaviour
    {
        private Transform heroTransform;
        private const float GoldenAngle = 2.399963f;

        private MiniDragonAbilityData data;
        private float lane;
        private float phase;
        private Vector3 smoothVelocity;

        private Transform leftWing;
        private Transform rightWing;
        private Transform muzzlePoint;
        private Vector3 muzzleBasePosition;
        private Transform visualRoot;
        private AbilityVisualScale visualSize;

        // Touches the transforms while the pool is built (see AbilityVisualScale.Bind).
        private void Awake() => visualSize.Bind(transform);

        public Vector3 DropOrigin => muzzlePoint != null ? muzzlePoint.position : transform.position;

        public void Initialize(Transform hero, MiniDragonAbilityData flightData, int index)
        {
            heroTransform = hero;
            data = flightData;
            lane = (index + 1) % 3 - 1;
            phase = index * GoldenAngle;
            smoothVelocity = Vector3.zero;
            EnsureVisual(data.dragonMaterial);
            transform.position = PatrolPosition(Time.time);
        }

        public void SetVisualSize(float visualScale, float muzzleScale)
        {
            visualSize.Apply(transform, visualScale);
            if (muzzlePoint != null && muzzlePoint != transform)
                muzzlePoint.localPosition = muzzleBasePosition * muzzleScale;
        }

        private void EnsureVisual(Material dragonMat)
        {
            if (muzzlePoint != null) return;

            if (transform.childCount > 0)
            {
                // The voxel model (21.20f): body and two wings with pivots at the shoulders, flapped here.
                muzzlePoint = transform.Find("Muzzle");
                if (muzzlePoint == null) muzzlePoint = transform;
                muzzleBasePosition = muzzlePoint.localPosition;
                leftWing = transform.Find("Visuals/LeftWing");
                rightWing = transform.Find("Visuals/RightWing");
                return;
            }

            visualRoot = new GameObject("Visuals").transform;
            visualRoot.SetParent(transform, false);
            CreatePart("Body", Vector3.zero, new Vector3(0.45f, 0.34f, 0.65f), dragonMat);
            CreatePart("Head", new Vector3(0f, 0.14f, 0.42f), new Vector3(0.32f, 0.28f, 0.32f), dragonMat);
            CreatePart("Tail", new Vector3(0f, 0.04f, -0.45f), new Vector3(0.18f, 0.16f, 0.36f), dragonMat);

            leftWing = CreatePart("LeftWing", new Vector3(-0.34f, 0.12f, -0.04f), new Vector3(0.45f, 0.06f, 0.32f), dragonMat).transform;
            rightWing = CreatePart("RightWing", new Vector3(0.34f, 0.12f, -0.04f), new Vector3(0.45f, 0.06f, 0.32f), dragonMat).transform;

            var muzzleGo = new GameObject("Muzzle");
            muzzleGo.transform.SetParent(transform, false);
            muzzleGo.transform.localPosition = new Vector3(0f, 0.12f, 0.62f);
            muzzlePoint = muzzleGo.transform;
            muzzleBasePosition = muzzlePoint.localPosition;
        }

        private GameObject CreatePart(string partName, Vector3 localPos, Vector3 scale, Material mat)
        {
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name = partName;
            cube.transform.SetParent(visualRoot, false);
            cube.transform.localPosition = localPos;
            cube.transform.localScale = scale;
            var col = cube.GetComponent<Collider>();
            if (col != null)
            {
                if (Application.isPlaying) Destroy(col);
                else DestroyImmediate(col);
            }

            var mr = cube.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                if (mat != null) mr.sharedMaterial = mat;
            }
            return cube;
        }

        private Vector3 PatrolPosition(float time)
        {
            float angle = time * data.patrolAngularSpeed + phase;
            float radius = data.patrolRadius + lane * data.laneSpacing;
            Vector3 offset = new Vector3(Mathf.Cos(angle) * radius * data.patrolWidthScale,
                data.flightHeight + lane * data.laneAltitude + Mathf.Sin(angle * 2f) * data.flightBob,
                Mathf.Sin(angle) * radius);
            return heroTransform.position + offset;
        }

        private void Update()
        {
            if (heroTransform == null || Time.deltaTime <= 0f) return;

            Vector3 desired = PatrolPosition(Time.time);
            transform.position = Vector3.SmoothDamp(transform.position, desired, ref smoothVelocity, data.followSmoothTime);

            Vector3 heading = smoothVelocity;
            heading.y = 0f;
            if (heading.sqrMagnitude > 0.08f)
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(heading), Time.deltaTime * 10f);

            float flapAngle = Mathf.Sin(Time.time * 9.9f + phase) * 28f;
            if (leftWing != null) leftWing.localRotation = Quaternion.Euler(0f, 0f, flapAngle);
            if (rightWing != null) rightWing.localRotation = Quaternion.Euler(0f, 0f, -flapAngle);
        }
    }
}
