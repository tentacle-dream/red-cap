using System.Collections.Generic;
using UnityEngine;

namespace Unimator.ConstraintManaher
{
    [AddComponentMenu("Unimator/Constraints/Parent Child")]
    public sealed class ParentChildConstraint : UnimatorConstraint, IUnimatorConstraintSnap, IUnimatorAnimationRecordingPolicy
    {
        [System.Serializable]
        public sealed class DrivenObject
        {
            [SerializeField] private Transform _transform;
            [SerializeField, HideInInspector] private Vector3 _posOffsetLocal;
            [SerializeField, HideInInspector] private Vector3 _posOffsetWorld;
            [SerializeField, HideInInspector] private Quaternion _rotOffsetLocal = Quaternion.identity;
            [SerializeField, HideInInspector] private Vector3 _scaleOffset = Vector3.one;
            [SerializeField, HideInInspector] private bool _hasSetupPose;
            [SerializeField, HideInInspector] private Vector3 _localPos;
            [SerializeField, HideInInspector] private Quaternion _localRot = Quaternion.identity;
            [SerializeField, HideInInspector] private Vector3 _localScale = Vector3.one;

            public Transform Transform
            {
                get => _transform;
                set => _transform = value;
            }

            internal Vector3 PosOffsetLocal { get => _posOffsetLocal; set => _posOffsetLocal = value; }
            internal Vector3 PosOffsetWorld { get => _posOffsetWorld; set => _posOffsetWorld = value; }
            internal Quaternion RotOffsetLocal { get => _rotOffsetLocal; set => _rotOffsetLocal = value; }
            internal Vector3 ScaleOffset { get => _scaleOffset; set => _scaleOffset = value; }
            internal bool HasSetupPose { get => _hasSetupPose; set => _hasSetupPose = value; }
            internal Vector3 LocalPos { get => _localPos; set => _localPos = value; }
            internal Quaternion LocalRot { get => _localRot; set => _localRot = value; }
            internal Vector3 LocalScale { get => _localScale; set => _localScale = value; }
        }

        public enum PositionOffsetSpace
        {
            SourceLocal = 0,
            World = 1
        }

        [Header("References")]
        [SerializeField] private Transform _source;
        [SerializeField] private Transform _driven;
        [SerializeField] private List<DrivenObject> _drivenObjects = new List<DrivenObject>();

        [Header("Channels")]
        [SerializeField] private bool _position = true;
        [SerializeField] private bool _rotation = true;
        [SerializeField] private bool _scale;

        [Header("Options")]
        [SerializeField] private bool _maintainPositionOffset = true;
        [SerializeField] private bool _maintainRotationOffset = true;
        [SerializeField] private bool _maintainScaleOffset = true;
        [SerializeField] private PositionOffsetSpace _positionOffsetSpace = PositionOffsetSpace.SourceLocal;
        [SerializeField] private float _influencePercent = 100f;

        [Header("Gizmo")]
        [SerializeField] private bool _drawGizmo = true;
        [SerializeField, Min(0.0001f)] private float _gizmoSize = 0.03f;
        [SerializeField] private Color _gizmoColor = new Color(0.2f, 0.8f, 1f, 1f);

        [SerializeField, HideInInspector] private Vector3 _posOffsetLocal;
        [SerializeField, HideInInspector] private Vector3 _posOffsetWorld;
        [SerializeField, HideInInspector] private Quaternion _rotOffsetLocal = Quaternion.identity;
        [SerializeField, HideInInspector] private Vector3 _scaleOffset = Vector3.one;
        [SerializeField, HideInInspector] private bool _hasSetupPose;
        [SerializeField, HideInInspector] private Vector3 _sourceLocalPos;
        [SerializeField, HideInInspector] private Quaternion _sourceLocalRot = Quaternion.identity;
        [SerializeField, HideInInspector] private Vector3 _sourceLocalScale = Vector3.one;
        [SerializeField, HideInInspector] private Vector3 _drivenLocalPos;
        [SerializeField, HideInInspector] private Quaternion _drivenLocalRot = Quaternion.identity;
        [SerializeField, HideInInspector] private Vector3 _drivenLocalScale = Vector3.one;
        [System.NonSerialized] private bool _pipelineCanEvaluate;
        [System.NonSerialized] private Transform _cachedSourceRef;
        [System.NonSerialized] private Transform _cachedDrivenRef;
        [System.NonSerialized] private bool _snapInitializedForCurrentRefs;

        private bool _warnedAboutInvalidSetup;

        public Transform Source
        {
            get => _source;
            set
            {
                if (_source == value)
                    return;
                _source = value;
                _snapInitializedForCurrentRefs = false;
            }
        }

        public Transform Driven
        {
            get
            {
                EnsureDrivenObjectsInitialized();
                return _driven;
            }
            set
            {
                if (_driven == value)
                    return;

                _driven = value;
                EnsureDrivenObjectsInitialized();
                if (_drivenObjects.Count == 0)
                    _drivenObjects.Add(new DrivenObject());
                _drivenObjects[0].Transform = value;
                SyncPrimaryDrivenReference();
                _snapInitializedForCurrentRefs = false;
            }
        }

        public int DrivenCount
        {
            get
            {
                EnsureDrivenObjectsInitialized();
                return _drivenObjects.Count;
            }
        }

        public bool Position
        {
            get => _position;
            set => _position = value;
        }

        public bool Rotation
        {
            get => _rotation;
            set => _rotation = value;
        }

        public bool Scale
        {
            get => _scale;
            set => _scale = value;
        }

        public bool MaintainPositionOffset
        {
            get => _maintainPositionOffset;
            set => _maintainPositionOffset = value;
        }

        public bool MaintainRotationOffset
        {
            get => _maintainRotationOffset;
            set => _maintainRotationOffset = value;
        }

        public bool MaintainScaleOffset
        {
            get => _maintainScaleOffset;
            set => _maintainScaleOffset = value;
        }

        public PositionOffsetSpace PositionOffset
        {
            get => _positionOffsetSpace;
            set => _positionOffsetSpace = value;
        }

        public float InfluencePercent
        {
            get => _influencePercent;
            set => _influencePercent = value;
        }

        public Color GizmoColor
        {
            get => _gizmoColor;
            set => _gizmoColor = value;
        }

        public bool DrawGizmo
        {
            get => _drawGizmo;
            set => _drawGizmo = value;
        }

        public float GizmoSize
        {
            get => _gizmoSize;
            set => _gizmoSize = Mathf.Max(0.0001f, value);
        }

        public DrivenObject GetDrivenObject(int index)
        {
            EnsureDrivenObjectsInitialized();
            return index >= 0 && index < _drivenObjects.Count ? _drivenObjects[index] : null;
        }

        public Transform GetDrivenTransform(int index)
        {
            DrivenObject drivenObject = GetDrivenObject(index);
            return drivenObject != null ? drivenObject.Transform : null;
        }

        public void SetDrivenTransform(int index, Transform driven)
        {
            EnsureDrivenObjectsInitialized();
            if (index < 0)
                return;

            while (_drivenObjects.Count <= index)
                _drivenObjects.Add(new DrivenObject());

            if (_drivenObjects[index].Transform == driven)
                return;

            _drivenObjects[index].Transform = driven;
            SyncPrimaryDrivenReference();
            _snapInitializedForCurrentRefs = false;
        }

        public void AddDrivenTransform(Transform driven)
        {
            EnsureDrivenObjectsInitialized();
            _drivenObjects.Add(new DrivenObject { Transform = driven });
            SyncPrimaryDrivenReference();
            _snapInitializedForCurrentRefs = false;
        }

        public void RemoveDrivenAt(int index)
        {
            EnsureDrivenObjectsInitialized();
            if (index < 0 || index >= _drivenObjects.Count)
                return;

            _drivenObjects.RemoveAt(index);
            SyncPrimaryDrivenReference();
            _snapInitializedForCurrentRefs = false;
        }

        public UnimatorAnimationRecordingPolicyDecision ResolveAnimationRecordingPolicy(Object target, string propertyPath)
        {
            if (target != this || string.IsNullOrEmpty(propertyPath))
                return UnimatorAnimationRecordingPolicyDecision.Default();

            return IsSetupOrOffsetProperty(propertyPath)
                ? UnimatorAnimationRecordingPolicyDecision.Discard()
                : UnimatorAnimationRecordingPolicyDecision.Default();
        }

        static bool IsSetupOrOffsetProperty(string propertyPath)
        {
            return IsSetupOrOffsetPropertyRoot(propertyPath) ||
                   propertyPath.Contains("._posOffsetLocal") ||
                   propertyPath.Contains("._posOffsetWorld") ||
                   propertyPath.Contains("._rotOffsetLocal") ||
                   propertyPath.Contains("._scaleOffset") ||
                   propertyPath.Contains("._hasSetupPose") ||
                   propertyPath.Contains("._localPos") ||
                   propertyPath.Contains("._localRot") ||
                   propertyPath.Contains("._localScale");
        }

        static bool IsSetupOrOffsetPropertyRoot(string propertyPath)
        {
            return propertyPath.StartsWith("_posOffsetLocal", System.StringComparison.Ordinal) ||
                   propertyPath.StartsWith("_posOffsetWorld", System.StringComparison.Ordinal) ||
                   propertyPath.StartsWith("_rotOffsetLocal", System.StringComparison.Ordinal) ||
                   propertyPath.StartsWith("_scaleOffset", System.StringComparison.Ordinal) ||
                   propertyPath.StartsWith("_hasSetupPose", System.StringComparison.Ordinal) ||
                   propertyPath.StartsWith("_sourceLocalPos", System.StringComparison.Ordinal) ||
                   propertyPath.StartsWith("_sourceLocalRot", System.StringComparison.Ordinal) ||
                   propertyPath.StartsWith("_sourceLocalScale", System.StringComparison.Ordinal) ||
                   propertyPath.StartsWith("_drivenLocalPos", System.StringComparison.Ordinal) ||
                   propertyPath.StartsWith("_drivenLocalRot", System.StringComparison.Ordinal) ||
                   propertyPath.StartsWith("_drivenLocalScale", System.StringComparison.Ordinal);
        }

        void Reset()
        {
            _driven = transform;
            EnsureDrivenObjectsInitialized();
            Snap();
        }

        public void Snap()
        {
            EnsureDrivenObjectsInitialized();
            _cachedSourceRef = _source;
            _cachedDrivenRef = _driven;
            _snapInitializedForCurrentRefs = true;

            _hasSetupPose = false;

            if (_source == null || !HasAnyDrivenObject())
            {
                ResetLegacyPrimarySetupFields();
                return;
            }

            bool hasValidSetup = false;
            for (int i = 0; i < _drivenObjects.Count; i++)
            {
                DrivenObject drivenObject = _drivenObjects[i];
                Transform driven = drivenObject != null ? drivenObject.Transform : null;
                if (driven == null || IsInvalidDrivenSetup(driven, out _))
                {
                    ResetDrivenObjectSetup(drivenObject);
                    continue;
                }

                CaptureDrivenObjectSetup(drivenObject, driven);
                hasValidSetup = true;
            }

            _hasSetupPose = hasValidSetup;
            SyncLegacyPrimarySetupFields();
        }

        public void ResetToSetupPose()
        {
            if (!_hasSetupPose)
                return;

            EnsureDrivenObjectsInitialized();
            for (int i = 0; i < _drivenObjects.Count; i++)
            {
                DrivenObject drivenObject = _drivenObjects[i];
                Transform driven = drivenObject != null ? drivenObject.Transform : null;
                if (driven == null || !drivenObject.HasSetupPose)
                    continue;

                driven.localPosition = drivenObject.LocalPos;
                driven.localRotation = drivenObject.LocalRot;
                driven.localScale = drivenObject.LocalScale;
            }
        }

        protected override void OnEvaluate(float weight)
        {
            EvaluateWithCurrentContext(weight);
        }

        protected override void OnPipelineReadPoseInternal(float weight)
        {
            EnsureSnapInitializedForCurrentReferences();
            _pipelineCanEvaluate = _source != null && HasAnyDrivenObject();
        }

        protected override void OnPipelineSolveInternal(float weight, int iteration, int iterationCount)
        {
            if (iteration != iterationCount - 1)
                return;
            if (!_pipelineCanEvaluate)
                return;

            EvaluateWithCurrentContext(weight);
        }

        protected override void OnPipelineWritePoseInternal(float weight)
        {
            _pipelineCanEvaluate = false;
        }

        private void EvaluateWithCurrentContext(float weight)
        {
            EnsureSnapInitializedForCurrentReferences();

            if (_source == null || !HasAnyDrivenObject())
                return;

            bool hasInvalidSetup = false;
            for (int i = 0; i < _drivenObjects.Count; i++)
            {
                DrivenObject drivenObject = _drivenObjects[i];
                Transform driven = drivenObject != null ? drivenObject.Transform : null;
                if (driven == null)
                    continue;

                if (IsInvalidDrivenSetup(driven, out string reason))
                {
                    hasInvalidSetup = true;
                    if (!_warnedAboutInvalidSetup && !string.IsNullOrEmpty(reason))
                    {
                        Debug.LogWarning(
                            $"[{nameof(ParentChildConstraint)}] Invalid setup on '{name}': {reason} Constraint evaluation is skipped",
                            this);
                    }
                    continue;
                }

                EvaluateDrivenObject(drivenObject, driven, weight);
            }

            _warnedAboutInvalidSetup = hasInvalidSetup;
        }

        private void EvaluateDrivenObject(DrivenObject drivenObject, Transform driven, float weight)
        {
            float influence = _influencePercent * 0.01f;
            float t = weight * influence;

            Vector3 posTarget = _source.position;
            Quaternion rotTarget = _source.rotation;
            Vector3 scaleTarget = _source.lossyScale;

            if (_maintainPositionOffset)
            {
                posTarget = _positionOffsetSpace == PositionOffsetSpace.World
                    ? _source.position + drivenObject.PosOffsetWorld
                    : _source.TransformPoint(drivenObject.PosOffsetLocal);
            }

            if (_maintainRotationOffset)
                rotTarget = _source.rotation * drivenObject.RotOffsetLocal;

            if (_maintainScaleOffset)
                scaleTarget = Vector3.Scale(_source.lossyScale, drivenObject.ScaleOffset);

            Vector3 basePos = driven.position;
            Quaternion baseRot = driven.rotation;
            Vector3 baseScale = driven.localScale;
            if (drivenObject.HasSetupPose)
            {
                Transform parent = driven.parent;
                if (parent != null)
                {
                    basePos = parent.TransformPoint(drivenObject.LocalPos);
                    baseRot = parent.rotation * drivenObject.LocalRot;
                }
                else
                {
                    basePos = drivenObject.LocalPos;
                    baseRot = drivenObject.LocalRot;
                }
                baseScale = drivenObject.LocalScale;
            }

            if (_position)
                driven.position = Vector3.LerpUnclamped(basePos, posTarget, t);

            if (_rotation)
                driven.rotation = Quaternion.SlerpUnclamped(baseRot, rotTarget, t);

            if (_scale)
            {
                Vector3 parentLossy = driven.parent != null ? driven.parent.lossyScale : Vector3.one;
                Vector3 desiredLocal = new Vector3(
                    Mathf.Abs(parentLossy.x) > Mathf.Epsilon ? scaleTarget.x / parentLossy.x : driven.localScale.x,
                    Mathf.Abs(parentLossy.y) > Mathf.Epsilon ? scaleTarget.y / parentLossy.y : driven.localScale.y,
                    Mathf.Abs(parentLossy.z) > Mathf.Epsilon ? scaleTarget.z / parentLossy.z : driven.localScale.z);

                Vector3 baseLocalScale = drivenObject.HasSetupPose ? baseScale : driven.localScale;
                driven.localScale = Vector3.LerpUnclamped(baseLocalScale, desiredLocal, t);
            }
        }

        private void CaptureDrivenObjectSetup(DrivenObject drivenObject, Transform driven)
        {
            drivenObject.PosOffsetLocal = _source.InverseTransformPoint(driven.position);
            drivenObject.PosOffsetWorld = driven.position - _source.position;
            drivenObject.RotOffsetLocal = Quaternion.Inverse(_source.rotation) * driven.rotation;

            Vector3 src = _source.lossyScale;
            Vector3 drv = driven.lossyScale;
            drivenObject.ScaleOffset = new Vector3(
                Mathf.Abs(src.x) > Mathf.Epsilon ? drv.x / src.x : 1f,
                Mathf.Abs(src.y) > Mathf.Epsilon ? drv.y / src.y : 1f,
                Mathf.Abs(src.z) > Mathf.Epsilon ? drv.z / src.z : 1f);

            _sourceLocalPos = _source.localPosition;
            _sourceLocalRot = _source.localRotation;
            _sourceLocalScale = _source.localScale;

            drivenObject.LocalPos = driven.localPosition;
            drivenObject.LocalRot = driven.localRotation;
            drivenObject.LocalScale = driven.localScale;
            drivenObject.HasSetupPose = true;
        }

        private void EnsureSnapInitializedForCurrentReferences()
        {
            EnsureDrivenObjectsInitialized();
            if (_source != _cachedSourceRef || _driven != _cachedDrivenRef)
            {
                _cachedSourceRef = _source;
                _cachedDrivenRef = _driven;
                _snapInitializedForCurrentRefs = false;
            }

            if (_snapInitializedForCurrentRefs)
                return;

            Snap();
        }

        void OnValidate()
        {
            EnsureDrivenObjectsInitialized();
            _influencePercent = Mathf.Clamp(_influencePercent, 0f, 100f);
            _gizmoSize = Mathf.Max(0.0001f, _gizmoSize);
        }

        private bool IsInvalidDrivenSetup(Transform driven, out string reason)
        {
            reason = null;
            if (_source == null || driven == null)
                return true;

            if (_source == driven)
            {
                reason = "Source and Driven are the same Transform";
                return true;
            }

            if (_source.IsChildOf(driven))
            {
                reason = "Source is a child of Driven (feedback loop)";
                return true;
            }

            return false;
        }

        private void EnsureDrivenObjectsInitialized()
        {
            if (_drivenObjects == null)
                _drivenObjects = new List<DrivenObject>();

            for (int i = 0; i < _drivenObjects.Count; i++)
            {
                if (_drivenObjects[i] == null)
                    _drivenObjects[i] = new DrivenObject();
            }

            if (_drivenObjects.Count == 0 && _driven != null)
                _drivenObjects.Add(new DrivenObject { Transform = _driven });

            SyncPrimaryDrivenReference();
        }

        private void SyncPrimaryDrivenReference()
        {
            _driven = null;
            for (int i = 0; i < _drivenObjects.Count; i++)
            {
                DrivenObject drivenObject = _drivenObjects[i];
                if (drivenObject == null || drivenObject.Transform == null)
                    continue;

                _driven = drivenObject.Transform;
                return;
            }
        }

        private bool HasAnyDrivenObject()
        {
            EnsureDrivenObjectsInitialized();
            for (int i = 0; i < _drivenObjects.Count; i++)
            {
                DrivenObject drivenObject = _drivenObjects[i];
                if (drivenObject != null && drivenObject.Transform != null)
                    return true;
            }

            return false;
        }

        private void ResetDrivenObjectSetup(DrivenObject drivenObject)
        {
            if (drivenObject == null)
                return;

            drivenObject.PosOffsetLocal = Vector3.zero;
            drivenObject.PosOffsetWorld = Vector3.zero;
            drivenObject.RotOffsetLocal = Quaternion.identity;
            drivenObject.ScaleOffset = Vector3.one;
            drivenObject.HasSetupPose = false;
        }

        private void ResetLegacyPrimarySetupFields()
        {
            _posOffsetLocal = Vector3.zero;
            _posOffsetWorld = Vector3.zero;
            _rotOffsetLocal = Quaternion.identity;
            _scaleOffset = Vector3.one;
            _drivenLocalPos = Vector3.zero;
            _drivenLocalRot = Quaternion.identity;
            _drivenLocalScale = Vector3.one;
        }

        private void SyncLegacyPrimarySetupFields()
        {
            DrivenObject primary = null;
            for (int i = 0; i < _drivenObjects.Count; i++)
            {
                DrivenObject candidate = _drivenObjects[i];
                if (candidate != null && candidate.Transform == _driven)
                {
                    primary = candidate;
                    break;
                }
            }

            if (primary == null)
            {
                ResetLegacyPrimarySetupFields();
                return;
            }

            _posOffsetLocal = primary.PosOffsetLocal;
            _posOffsetWorld = primary.PosOffsetWorld;
            _rotOffsetLocal = primary.RotOffsetLocal;
            _scaleOffset = primary.ScaleOffset;
            _drivenLocalPos = primary.LocalPos;
            _drivenLocalRot = primary.LocalRot;
            _drivenLocalScale = primary.LocalScale;
        }
    }
}
