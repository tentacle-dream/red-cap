using System;
using System.Collections.Generic;
using UnityEngine;

namespace Unimator.ConstraintManaher
{
    [AddComponentMenu("Unimator/Constraints/Multi Referential")]
    public sealed class UnimatorMultiReferentialConstraint : UnimatorConstraint, IUnimatorConstraintSnap
    {
        const float FullyWeightedThreshold = 0.9999f;
        const float QuaternionMagnitudeEpsilon = 1e-12f;
        const float DefaultPivotGizmoSize = 0.01f;
        const float MinPivotGizmoSize = 0.0025f;

        [Serializable]
        struct SourceSetupPose
        {
            public Transform target;
            public Vector3 localPosition;
            public Quaternion localRotation;
            public Vector3 localScale;
            public Vector3 worldPosition;
            public Quaternion worldRotation;
        }

        [SerializeField, Min(0)] int _driver;
        [SerializeField, Min(0.001f)] float _pivotGizmoSize = DefaultPivotGizmoSize;
        [SerializeField] List<Transform> _sourceObjects = new List<Transform>();
        [SerializeField, HideInInspector] bool _hasSetupPose;
        [SerializeField, HideInInspector] SourceSetupPose[] _setupPoses;
        [SerializeField, HideInInspector] UnimatorTwoBoneIKConstraint _ownerTwoBoneIK;
#if UNITY_EDITOR
        [NonSerialized] bool _suspendEvaluationInEditor;
#endif

        public int Driver
        {
            get => _driver;
            set => _driver = ClampDriverIndex(value);
        }

        public float PivotGizmoSize
        {
            get => SanitizePivotGizmoSize(_pivotGizmoSize);
            set => _pivotGizmoSize = SanitizePivotGizmoSize(value);
        }

        public int SourceCount => _sourceObjects != null ? _sourceObjects.Count : 0;

        public IReadOnlyList<Transform> SourceObjects => _sourceObjects;

        public bool HasSetupPose => _hasSetupPose;

        public UnimatorTwoBoneIKConstraint OwnerTwoBoneIK
        {
            get => _ownerTwoBoneIK;
            set => _ownerTwoBoneIK = value;
        }

        public bool IsManagedByTwoBoneIK => _ownerTwoBoneIK != null;

#if UNITY_EDITOR
        public bool SuspendEvaluationInEditor
        {
            get => _suspendEvaluationInEditor;
            set => _suspendEvaluationInEditor = value;
        }
#endif

        public Transform GetSourceObject(int index)
        {
            if (_sourceObjects == null || index < 0 || index >= _sourceObjects.Count)
                return null;

            return _sourceObjects[index];
        }

        public bool TryGetDrivenWorldPose(
            Transform driver,
            Transform target,
            out Vector3 worldPosition,
            out Quaternion worldRotation)
        {
            worldPosition = target != null ? target.position : Vector3.zero;
            worldRotation = target != null ? target.rotation : Quaternion.identity;

            if (driver == null || target == null || !EnsureSetupPoseInitialized())
                return false;

            int driverIndex = FindSourceIndex(driver);
            int targetIndex = FindSourceIndex(target);
            int activeDriverIndex = ClampDriverIndex(_driver);
            if (driverIndex < 0 ||
                targetIndex < 0 ||
                driverIndex != activeDriverIndex ||
                targetIndex == activeDriverIndex)
                return false;

            SourceSetupPose driverSetup = _setupPoses[driverIndex];
            SourceSetupPose targetSetup = _setupPoses[targetIndex];
            Quaternion currentDriverRotation = NormalizeQuaternion(driver.rotation);
            Quaternion inverseDriverSetupRotation = Quaternion.Inverse(driverSetup.worldRotation);
            Vector3 localOffset =
                inverseDriverSetupRotation *
                (targetSetup.worldPosition - driverSetup.worldPosition);
            Quaternion rotationOffset = NormalizeQuaternion(
                inverseDriverSetupRotation * targetSetup.worldRotation);

            worldPosition = driver.position + currentDriverRotation * localOffset;
            worldRotation = NormalizeQuaternion(currentDriverRotation * rotationOffset);
            return true;
        }

        public void SetSourceObjects(IEnumerable<Transform> sourceObjects)
        {
            _sourceObjects ??= new List<Transform>();
            _sourceObjects.Clear();

            if (sourceObjects != null)
            {
                var seen = new HashSet<Transform>();
                foreach (Transform source in sourceObjects)
                {
                    if (source == null || !seen.Add(source))
                        continue;

                    _sourceObjects.Add(source);
                }
            }

            _driver = ClampDriverIndex(_driver);
            _hasSetupPose = false;
            _setupPoses = null;
        }

        public void Snap()
        {
            if (!HasValidSources())
            {
                _hasSetupPose = false;
                _setupPoses = null;
                return;
            }

            _setupPoses = new SourceSetupPose[_sourceObjects.Count];
            for (int i = 0; i < _sourceObjects.Count; i++)
            {
                Transform source = _sourceObjects[i];
                _setupPoses[i] = new SourceSetupPose
                {
                    target = source,
                    localPosition = source.localPosition,
                    localRotation = NormalizeQuaternion(source.localRotation),
                    localScale = source.localScale,
                    worldPosition = source.position,
                    worldRotation = NormalizeQuaternion(source.rotation)
                };
            }

            _driver = ClampDriverIndex(_driver);
            _hasSetupPose = true;
        }

        public void ResetToSetupPose()
        {
            if (!_hasSetupPose || _setupPoses == null)
                return;

            for (int i = 0; i < _setupPoses.Length; i++)
            {
                Transform target = _setupPoses[i].target;
                if (target == null)
                    continue;

                target.localPosition = _setupPoses[i].localPosition;
                target.localRotation = _setupPoses[i].localRotation;
                target.localScale = _setupPoses[i].localScale;
            }
        }

        void Reset()
        {
            _driver = 0;
            _pivotGizmoSize = DefaultPivotGizmoSize;
            _sourceObjects ??= new List<Transform>();
            _sourceObjects.Clear();
            _hasSetupPose = false;
            _setupPoses = null;
            _ownerTwoBoneIK = null;
        }

        void OnValidate()
        {
            _sourceObjects ??= new List<Transform>();
            _driver = ClampDriverIndex(_driver);
            _pivotGizmoSize = SanitizePivotGizmoSize(_pivotGizmoSize);
        }

        protected override void OnEvaluate(float weight)
        {
#if UNITY_EDITOR
            if (_suspendEvaluationInEditor && !Application.isPlaying)
                return;
#endif
            EvaluateWithCurrentContext(weight);
        }

        protected override void OnPipelinePreSolveInternal(float weight)
        {
#if UNITY_EDITOR
            if (_suspendEvaluationInEditor && !Application.isPlaying)
                return;
#endif
            EvaluateWithCurrentContext(weight);
        }

        void EvaluateWithCurrentContext(float weight)
        {
            if (!EnsureSetupPoseInitialized())
                return;

            int driverIndex = ClampDriverIndex(_driver);
            if (driverIndex < 0 || driverIndex >= _sourceObjects.Count)
                return;

            Transform driver = _sourceObjects[driverIndex];
            if (driver == null)
                return;

            SourceSetupPose driverSetup = _setupPoses[driverIndex];
            Quaternion invDriverSetupRotation = Quaternion.Inverse(driverSetup.worldRotation);
            Vector3 currentDriverPosition = driver.position;
            Quaternion currentDriverRotation = NormalizeQuaternion(driver.rotation);

            for (int i = 0; i < _sourceObjects.Count; i++)
            {
                if (i == driverIndex)
                    continue;

                Transform source = _sourceObjects[i];
                if (source == null)
                    continue;

                SourceSetupPose sourceSetup = _setupPoses[i];
                Vector3 localOffset = invDriverSetupRotation * (sourceSetup.worldPosition - driverSetup.worldPosition);
                Quaternion rotationOffset = NormalizeQuaternion(invDriverSetupRotation * sourceSetup.worldRotation);

                Vector3 targetPosition = currentDriverPosition + currentDriverRotation * localOffset;
                Quaternion targetRotation = NormalizeQuaternion(currentDriverRotation * rotationOffset);

                if (weight >= FullyWeightedThreshold)
                {
                    source.SetPositionAndRotation(targetPosition, targetRotation);
                    continue;
                }

                source.SetPositionAndRotation(
                    Vector3.Lerp(source.position, targetPosition, weight),
                    Quaternion.Slerp(source.rotation, targetRotation, weight));
            }
        }

        bool EnsureSetupPoseInitialized()
        {
            if (!HasValidSources())
                return false;

            if (!_hasSetupPose || !SetupPoseMatchesSources())
                Snap();

            return _hasSetupPose && _setupPoses != null && _setupPoses.Length == _sourceObjects.Count;
        }

        bool HasValidSources()
        {
            if (_sourceObjects == null || _sourceObjects.Count < 2)
                return false;

            for (int i = 0; i < _sourceObjects.Count; i++)
            {
                if (_sourceObjects[i] == null)
                    return false;
            }

            return true;
        }

        bool SetupPoseMatchesSources()
        {
            if (_setupPoses == null || _setupPoses.Length != _sourceObjects.Count)
                return false;

            for (int i = 0; i < _sourceObjects.Count; i++)
            {
                if (_setupPoses[i].target != _sourceObjects[i])
                    return false;
            }

            return true;
        }

        int FindSourceIndex(Transform source)
        {
            if (source == null || _sourceObjects == null)
                return -1;

            for (int i = 0; i < _sourceObjects.Count; i++)
            {
                if (_sourceObjects[i] == source)
                    return i;
            }

            return -1;
        }

        int ClampDriverIndex(int driver)
        {
            int count = _sourceObjects != null ? _sourceObjects.Count : 0;
            if (count <= 0)
                return 0;

            return Mathf.Clamp(driver, 0, count - 1);
        }

        static Quaternion NormalizeQuaternion(Quaternion rotation)
        {
            float magnitude =
                rotation.x * rotation.x +
                rotation.y * rotation.y +
                rotation.z * rotation.z +
                rotation.w * rotation.w;

            if (magnitude <= QuaternionMagnitudeEpsilon)
                return Quaternion.identity;

            return Quaternion.Normalize(rotation);
        }

        static float SanitizePivotGizmoSize(float value)
        {
            if (!float.IsFinite(value) || value <= 0f)
                return DefaultPivotGizmoSize;

            return Mathf.Max(MinPivotGizmoSize, value);
        }
    }
}
