using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Unimator.ConstraintManaher
{
    /// <summary>Blends a driven transform toward poses and magnet positions attached to nearby points.</summary>
    [AddComponentMenu("Unimator/Constraints/Distance Pose")]
    public sealed class UnimatorDistancePoseConstraint : UnimatorConstraint, IUnimatorConstraintSnap,
        IUnimatorAnimationRecordingPolicy
    {
        [Serializable]
        public sealed class PointPose
        {
            [SerializeField] private Transform _point;
            [SerializeField, Min(0.0001f)] private float _radius = 0.25f;
            [SerializeField] private AnimationCurve _falloffCurve = AnimationCurve.Linear(0f, 0f, 1f, 1f);
            [SerializeField, Min(0f)] private float _magnetRadius;
            [SerializeField, Range(0f, 1f)] private float _magnetStrength = 1f;
            [SerializeField] private Color _radiusColor = new Color(1f, 0.78f, 0.18f, 0.85f);
            [SerializeField] private Color _magnetColor = new Color(1f, 0.43f, 0.08f, 0.9f);
            [SerializeField] private bool _visualSettingsInitialized = true;
            [SerializeField] private bool _hasSnap;
            [SerializeField] private Quaternion _rotationOffset = Quaternion.identity;
            [SerializeField] private Quaternion _capturedWorldRotation = Quaternion.identity;
            [SerializeField] private bool _hasCapturedWorldRotation;
            [SerializeField] private Vector3 _drivenLocalScale = Vector3.one;
            [SerializeField] private Vector3 _pointWorldScale = Vector3.one;
            [SerializeField] private Vector3 _matchedLocalPosition;
            [SerializeField] private Quaternion _matchedLocalRotation = Quaternion.identity;
            [SerializeField] private Vector3 _matchedLocalScale = Vector3.one;

            public Transform Point => _point;
            public float Radius { get => _radius; set => _radius = Mathf.Max(0.0001f, value); }
            public AnimationCurve FalloffCurve
            {
                get
                {
                    EnsureVisualSettings();
                    if (_falloffCurve == null || _falloffCurve.length == 0)
                        _falloffCurve = AnimationCurve.Linear(0f, 0f, 1f, 1f);
                    return _falloffCurve;
                }
                set { EnsureVisualSettings(); _falloffCurve = value ?? AnimationCurve.Linear(0f, 0f, 1f, 1f); }
            }
            public float MagnetRadius { get => _magnetRadius; set => _magnetRadius = Mathf.Max(0f, value); }
            public float MagnetStrength { get { EnsureVisualSettings(); return _magnetStrength; } set { EnsureVisualSettings(); _magnetStrength = Mathf.Clamp01(value); } }
            public Color RadiusColor { get { EnsureVisualSettings(); return _radiusColor; } set { EnsureVisualSettings(); _radiusColor = value; } }
            public Color MagnetColor { get { EnsureVisualSettings(); return _magnetColor; } set { EnsureVisualSettings(); _magnetColor = value; } }
            public bool HasSnap => _hasSnap;
            public Vector3 SnapScale => _drivenLocalScale;
            public Vector3 SnapRotationEuler =>
                (_hasCapturedWorldRotation ? _capturedWorldRotation :
                    _point != null ? Rotation() : Quaternion.identity).eulerAngles;

            internal PointPose(Transform point) { _point = point; }

            private void EnsureVisualSettings()
            {
                if (_visualSettingsInitialized) return;
                _falloffCurve = AnimationCurve.Linear(0f, 0f, 1f, 1f);
                _magnetStrength = 1f;
                _radiusColor = new Color(1f, 0.78f, 0.18f, 0.85f);
                _magnetColor = new Color(1f, 0.43f, 0.08f, 0.9f);
                _visualSettingsInitialized = true;
            }

            internal void Match()
            {
                if (_point == null) return;
                _matchedLocalPosition = _point.localPosition;
                _matchedLocalRotation = _point.localRotation;
                _matchedLocalScale = _point.localScale;
            }

            internal void Restore()
            {
                if (_point == null) return;
                _point.localPosition = _matchedLocalPosition;
                _point.localRotation = _matchedLocalRotation;
                _point.localScale = _matchedLocalScale;
            }

            internal bool Capture(Transform driven)
            {
                if (driven == null || _point == null || !Finite(driven.rotation) ||
                    !Finite(driven.localScale) || !Finite(_point.rotation) || !Finite(_point.lossyScale))
                    return false;
                _rotationOffset = Quaternion.Inverse(_point.rotation) * driven.rotation;
                _capturedWorldRotation = driven.rotation;
                _hasCapturedWorldRotation = true;
                _drivenLocalScale = driven.localScale;
                _pointWorldScale = _point.lossyScale;
                _hasSnap = true;
                return true;
            }

            internal void Clear() => _hasSnap = false;

            internal Quaternion Rotation() => _point.rotation * _rotationOffset;

            internal Vector3 Scale()
            {
                Vector3 current = _point.lossyScale;
                Vector3 result = _drivenLocalScale;
                for (int axis = 0; axis < 3; axis++)
                    if (Mathf.Abs(_pointWorldScale[axis]) > 0.000001f)
                        result[axis] *= current[axis] / _pointWorldScale[axis];
                return result;
            }
        }

        [SerializeField] private Transform _target;
        [SerializeField] private List<PointPose> _points = new List<PointPose>();
        [SerializeField, HideInInspector] private bool _hasSetupPose;
        [SerializeField, HideInInspector] private Vector3 _matchedTargetLocalPosition;
        [SerializeField, HideInInspector] private Quaternion _matchedTargetLocalRotation = Quaternion.identity;
        [SerializeField, HideInInspector] private Vector3 _matchedTargetLocalScale = Vector3.one;
        [SerializeField, HideInInspector] private int _activePointIndex = -1;
        [SerializeField, HideInInspector] private int _activeSnapIndex = -1;
        [SerializeField] private bool _drawGizmo = true;
        [SerializeField] private bool _drawPoseGizmo = true;
        [SerializeField] private bool _drawMagnetGizmo = true;
        [SerializeField] private bool _gizmoVisibilityInitialized = true;

        [NonSerialized] private int _editingPointIndex = -1;
        [NonSerialized] private Transform _lastTarget;
        [NonSerialized] private Transform _lastParent;
        [NonSerialized] private Quaternion _baseLocalRotation;
        [NonSerialized] private Vector3 _baseLocalPosition;
        [NonSerialized] private Vector3 _baseLocalScale;
        [NonSerialized] private Quaternion _outputLocalRotation;
        [NonSerialized] private Vector3 _outputLocalPosition;
        [NonSerialized] private Vector3 _outputLocalScale;
        [NonSerialized] private bool _hasOutput;

        public Transform Target
        {
            get => _target;
            set
            {
                if (_target == value) return;
                RestoreBasePoseBeforeAnimationSample();
                _target = value;
                _hasOutput = false;
                _hasSetupPose = false;
                ClearSnaps();
            }
        }

        public IReadOnlyList<PointPose> Points => _points;
        public bool DrawGizmo { get { EnsureGizmoVisibility(); return _drawGizmo; } set { EnsureGizmoVisibility(); _drawGizmo = value; } }
        public bool DrawPoseGizmo { get { EnsureGizmoVisibility(); return _drawPoseGizmo; } set { EnsureGizmoVisibility(); _drawPoseGizmo = value; } }
        public bool DrawMagnetGizmo { get { EnsureGizmoVisibility(); return _drawMagnetGizmo; } set { EnsureGizmoVisibility(); _drawMagnetGizmo = value; } }
        public int PointCount => _points.Count;
        public PointPose GetPoint(int index) => index >= 0 && index < _points.Count ? _points[index] : null;
        public bool HasSetupPose => _hasSetupPose;
        public bool IsEditingSnap => _editingPointIndex >= 0;
        public int SnapCount
        {
            get
            {
                int count = 0;
                foreach (PointPose point in _points)
                    if (point != null && point.HasSnap) count++;
                return count;
            }
        }

        public int ActivePointIndex
        {
            get => _activePointIndex;
            set => _activePointIndex = _points.Count == 0 ? -1 : Mathf.Clamp(value, 0, _points.Count - 1);
        }

        public int ActiveSnapIndex
        {
            get => SnapCount == 0 ? -1 : Mathf.Clamp(_activeSnapIndex, 0, SnapCount - 1);
            set => _activeSnapIndex = SnapCount == 0 ? -1 : Mathf.Clamp(value, 0, SnapCount - 1);
        }

        public int GetSnapPointIndex(int snapIndex)
        {
            if (snapIndex < 0) return -1;
            for (int pointIndex = 0; pointIndex < _points.Count; pointIndex++)
                if (_points[pointIndex] != null && _points[pointIndex].HasSnap && snapIndex-- == 0)
                    return pointIndex;
            return -1;
        }

        public PointPose GetSnap(int snapIndex) => GetPoint(GetSnapPointIndex(snapIndex));

        private int GetSnapIndexForPoint(int pointIndex)
        {
            int snapIndex = 0;
            for (int index = 0; index < _points.Count; index++)
            {
                if (_points[index] == null || !_points[index].HasSnap) continue;
                if (index == pointIndex) return snapIndex;
                snapIndex++;
            }
            return -1;
        }

        public void SetPoints(IEnumerable<Transform> points)
        {
            RestoreBasePoseBeforeAnimationSample();
            var next = new List<PointPose>();
            if (points != null)
                foreach (Transform point in points)
                {
                    if (point == null || point == _target || Contains(next, point)) continue;
                    PointPose existing = Find(point);
                    if (existing == null)
                    {
                        existing = new PointPose(point);
                        if (_hasSetupPose) existing.Match();
                    }
                    next.Add(existing);
                }
            Transform selected = GetPoint(_activePointIndex)?.Point;
            Transform selectedSnapPoint = GetSnap(ActiveSnapIndex)?.Point;
            _points = next;
            _editingPointIndex = -1;
            _activePointIndex = selected != null ? next.FindIndex(p => p.Point == selected) : -1;
            if (_activePointIndex < 0) ActivePointIndex = 0;
            _activeSnapIndex = selectedSnapPoint != null
                ? GetSnapIndexForPoint(next.FindIndex(p => p.Point == selectedSnapPoint)) : -1;
            if (_activeSnapIndex < 0) ActiveSnapIndex = 0;
            _hasOutput = false;
        }

        public bool AddPoint(Transform point)
        {
            if (point == null || point == _target || Find(point) != null) return false;
            var entry = new PointPose(point);
            if (_hasSetupPose) entry.Match();
            _points.Add(entry);
            if (_activePointIndex < 0) _activePointIndex = 0;
            return true;
        }

        public bool ReplacePoint(int index, Transform point)
        {
            if (index < 0 || index >= _points.Count || point == null || point == _target) return false;
            PointPose existing = Find(point);
            if (existing != null && existing != _points[index]) return false;
            if (_points[index].Point == point) return true;
            Transform selectedSnapPoint = GetSnap(ActiveSnapIndex)?.Point;
            RestoreBasePoseBeforeAnimationSample();
            var previous = _points[index];
            var entry = new PointPose(point)
            {
                Radius = previous.Radius,
                FalloffCurve = CloneCurve(previous.FalloffCurve),
                MagnetRadius = previous.MagnetRadius,
                MagnetStrength = previous.MagnetStrength,
                RadiusColor = previous.RadiusColor,
                MagnetColor = previous.MagnetColor
            };
            if (_hasSetupPose) entry.Match();
            _points[index] = entry;
            _editingPointIndex = -1;
            int selectedPointIndex = _points.FindIndex(candidate => candidate.Point == selectedSnapPoint);
            _activeSnapIndex = GetSnapIndexForPoint(selectedPointIndex);
            if (_activeSnapIndex < 0) ActiveSnapIndex = 0;
            _hasOutput = false;
            return true;
        }

        public void RemovePoint(int index)
        {
            if (index < 0 || index >= _points.Count) return;
            Transform selectedSnapPoint = GetSnap(ActiveSnapIndex)?.Point;
            RestoreBasePoseBeforeAnimationSample();
            _points.RemoveAt(index);
            _editingPointIndex = -1;
            ActivePointIndex = index;
            int selectedPointIndex = _points.FindIndex(candidate => candidate.Point == selectedSnapPoint);
            _activeSnapIndex = GetSnapIndexForPoint(selectedPointIndex);
            if (_activeSnapIndex < 0) ActiveSnapIndex = 0;
            _hasOutput = false;
        }

        public void Snap()
        {
            if (_target == null || _points.Count == 0) return;
            _matchedTargetLocalPosition = _target.localPosition;
            _matchedTargetLocalRotation = _target.localRotation;
            _matchedTargetLocalScale = _target.localScale;
            foreach (PointPose point in _points)
            {
                point?.Match();
                point?.Clear();
            }
            _hasSetupPose = true;
            _editingPointIndex = -1;
            _activeSnapIndex = -1;
            _hasOutput = false;
        }

        public void ResetToSetupPose()
        {
            if (!_hasSetupPose || _target == null) return;
            _target.localPosition = _matchedTargetLocalPosition;
            _target.localRotation = _matchedTargetLocalRotation;
            _target.localScale = _matchedTargetLocalScale;
            foreach (PointPose point in _points) point?.Restore();
            _editingPointIndex = -1;
            _hasOutput = false;
        }

        public bool AddOrReplaceSnap()
        {
            PointPose point = GetPoint(_activePointIndex);
            if (!_hasSetupPose || point == null || _target == null || IsEditingSnap) return false;
            _hasOutput = false;
            if (!point.Capture(_target)) return false;
            _activeSnapIndex = GetSnapIndexForPoint(_activePointIndex);
            return true;
        }

        public bool BeginSnapEdit()
        {
            int pointIndex = GetSnapPointIndex(ActiveSnapIndex);
            PointPose point = GetPoint(pointIndex);
            if (!_hasSetupPose || point == null || !point.HasSnap || _target == null || IsEditingSnap) return false;
            _editingPointIndex = pointIndex;
            _target.rotation = point.Rotation();
            _target.localScale = point.Scale();
            _hasOutput = false;
            return true;
        }

        public bool EndSnapEdit()
        {
            PointPose point = GetPoint(_editingPointIndex);
            if (point == null || _target == null) return false;
            bool captured = point.Capture(_target);
            _editingPointIndex = -1;
            _hasOutput = false;
            return captured;
        }

        public void CancelSnapEdit() => _editingPointIndex = -1;

        public void RemoveActiveSnap()
        {
            RestoreBasePoseBeforeAnimationSample();
            GetSnap(ActiveSnapIndex)?.Clear();
            ActiveSnapIndex = _activeSnapIndex;
            _hasOutput = false;
        }

        public void ClearSnaps()
        {
            RestoreBasePoseBeforeAnimationSample();
            foreach (PointPose point in _points) point?.Clear();
            _editingPointIndex = -1;
            _activeSnapIndex = -1;
            _hasOutput = false;
        }

        public void RestoreBasePoseBeforeAnimationSample()
        {
            if (!_hasOutput || _target == null || _target != _lastTarget || _target.parent != _lastParent) return;
            if (Same(_target.localPosition, _outputLocalPosition)) _target.localPosition = _baseLocalPosition;
            if (Same(_target.localRotation, _outputLocalRotation)) _target.localRotation = _baseLocalRotation;
            if (Same(_target.localScale, _outputLocalScale)) _target.localScale = _baseLocalScale;
            _hasOutput = false;
        }

        protected override void OnEvaluate(float weight)
        {
#if UNITY_EDITOR
            if (_editingPointIndex >= 0 && (Application.isPlaying || UnityEditor.AnimationMode.InAnimationMode()))
                CancelSnapEdit();
#endif
            if (_target == null || IsEditingSnap) return;
            Vector3 currentPosition = _target.localPosition;
            Quaternion currentRotation = _target.localRotation;
            Vector3 currentScale = _target.localScale;
            if (!Finite(currentPosition) || !Finite(currentRotation) || !Finite(currentScale)) return;

            bool sameTarget = _hasOutput && _lastTarget == _target && _lastParent == _target.parent;
            Vector3 baseLocalPosition = sameTarget && Same(currentPosition, _outputLocalPosition)
                ? _baseLocalPosition : currentPosition;
            Quaternion baseLocalRotation = sameTarget && Same(currentRotation, _outputLocalRotation)
                ? _baseLocalRotation : currentRotation;
            Vector3 baseLocalScale = sameTarget && Same(currentScale, _outputLocalScale)
                ? _baseLocalScale : currentScale;
            Transform parent = _target.parent;
            Vector3 baseWorldPosition = parent != null ? parent.TransformPoint(baseLocalPosition) : baseLocalPosition;
            if (!Finite(baseWorldPosition)) return;

            float total = 0f;
            float strongest = 0f;
            float magnetTotal = 0f;
            float magnetStrongest = 0f;
            Vector3 magnetPositionSum = Vector3.zero;
            Quaternion first = Quaternion.identity;
            Vector4 rotationSum = Vector4.zero;
            Vector3 scaleSum = Vector3.zero;
            bool hasFirst = false;
            foreach (PointPose entry in _points)
            {
                if (entry == null || entry.Point == null || entry.Point == _target) continue;
                float distance = Vector3.Distance(baseWorldPosition, entry.Point.position);
                if (entry.MagnetRadius > 0f && entry.MagnetStrength > 0f)
                {
                    float magnetInfluence = Mathf.Clamp01(1f - distance / entry.MagnetRadius) * entry.MagnetStrength;
                    if (magnetInfluence > 0f)
                    {
                        magnetPositionSum += entry.Point.position * magnetInfluence;
                        magnetTotal += magnetInfluence;
                        magnetStrongest = Mathf.Max(magnetStrongest, magnetInfluence);
                    }
                }
                if (!entry.HasSnap) continue;
                float influence = PoseInfluence(distance, entry.Radius, entry.FalloffCurve);
                if (influence <= 0f) continue;
                Quaternion rotation = entry.Rotation();
                Vector3 scale = entry.Scale();
                if (!Finite(rotation) || !Finite(scale)) continue;
                if (!hasFirst) { first = rotation; hasFirst = true; }
                if (Quaternion.Dot(first, rotation) < 0f)
                    rotation = new Quaternion(-rotation.x, -rotation.y, -rotation.z, -rotation.w);
                rotationSum += new Vector4(rotation.x, rotation.y, rotation.z, rotation.w) * influence;
                scaleSum += scale * influence;
                total += influence;
                strongest = Mathf.Max(strongest, influence);
            }

            _baseLocalPosition = baseLocalPosition;
            _baseLocalRotation = baseLocalRotation;
            _baseLocalScale = baseLocalScale;
            _lastTarget = _target;
            _lastParent = _target.parent;
            Vector3 magnetWorldPosition = magnetTotal > 0f
                ? Vector3.Lerp(baseWorldPosition, magnetPositionSum / magnetTotal,
                    Mathf.Clamp01(weight) * magnetStrongest)
                : baseWorldPosition;
            _target.localPosition = parent != null ? parent.InverseTransformPoint(magnetWorldPosition) : magnetWorldPosition;
            if (total > 0f && rotationSum.sqrMagnitude > 0.000001f)
            {
                Quaternion blendedWorld = new Quaternion(rotationSum.x, rotationSum.y, rotationSum.z, rotationSum.w);
                blendedWorld.Normalize();
                Quaternion parentRotation = _target.parent != null ? _target.parent.rotation : Quaternion.identity;
                Quaternion blendedLocal = Quaternion.Inverse(parentRotation) * blendedWorld;
                float blend = Mathf.Clamp01(weight) * strongest;
                _target.localRotation = Quaternion.Slerp(baseLocalRotation, blendedLocal, blend);
                _target.localScale = Vector3.Lerp(baseLocalScale, scaleSum / total, blend);
            }
            else
            {
                _target.localRotation = baseLocalRotation;
                _target.localScale = baseLocalScale;
            }
            _outputLocalPosition = _target.localPosition;
            _outputLocalRotation = _target.localRotation;
            _outputLocalScale = _target.localScale;
            _hasOutput = true;
        }

        public UnimatorAnimationRecordingPolicyDecision ResolveAnimationRecordingPolicy(Object target, string propertyPath)
        {
            if (target == this && !string.IsNullOrEmpty(propertyPath) &&
                (propertyPath.StartsWith("_target", StringComparison.Ordinal) ||
                 propertyPath.StartsWith("_points", StringComparison.Ordinal) ||
                 propertyPath.StartsWith("_matched", StringComparison.Ordinal) ||
                 propertyPath.StartsWith("_hasSetupPose", StringComparison.Ordinal) ||
                 propertyPath.StartsWith("_activePointIndex", StringComparison.Ordinal) ||
                 propertyPath.StartsWith("_activeSnapIndex", StringComparison.Ordinal) ||
                 propertyPath.StartsWith("_draw", StringComparison.Ordinal) ||
                 propertyPath.StartsWith("_gizmoVisibilityInitialized", StringComparison.Ordinal)))
                return UnimatorAnimationRecordingPolicyDecision.Discard();
            return UnimatorAnimationRecordingPolicyDecision.Default();
        }

        private PointPose Find(Transform point) => _points.Find(p => p != null && p.Point == point);
        private void EnsureGizmoVisibility()
        {
            if (_gizmoVisibilityInitialized) return;
            _drawGizmo = true;
            _drawPoseGizmo = true;
            _drawMagnetGizmo = true;
            _gizmoVisibilityInitialized = true;
        }
        private static AnimationCurve CloneCurve(AnimationCurve source)
        {
            return new AnimationCurve(source.keys)
            {
                preWrapMode = source.preWrapMode,
                postWrapMode = source.postWrapMode
            };
        }
        public static float PoseInfluence(float distance, float radius, AnimationCurve falloffCurve)
        {
            if (radius <= 0f || distance >= radius) return 0f;
            float proximity = Mathf.Clamp01(1f - distance / radius);
            return Mathf.Clamp01(falloffCurve != null ? falloffCurve.Evaluate(proximity) : proximity);
        }
        private static bool Contains(List<PointPose> entries, Transform point) => entries.Exists(p => p.Point == point);
        private static bool Same(Vector3 a, Vector3 b) => (a - b).sqrMagnitude < 0.00000001f;
        private static bool Same(Quaternion a, Quaternion b) => Quaternion.Angle(a, b) < 0.001f;
        private static bool Finite(Vector3 v) => float.IsFinite(v.x) && float.IsFinite(v.y) && float.IsFinite(v.z);
        private static bool Finite(Quaternion q) => float.IsFinite(q.x) && float.IsFinite(q.y) && float.IsFinite(q.z) && float.IsFinite(q.w);
    }
}
