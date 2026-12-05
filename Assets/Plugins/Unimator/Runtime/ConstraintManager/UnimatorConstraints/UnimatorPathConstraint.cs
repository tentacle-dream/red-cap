using System.Collections.Generic;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace Unimator.ConstraintManaher
{
    [AddComponentMenu("Unimator/Constraints/Path")]
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public sealed class UnimatorPathConstraint : UnimatorConstraint, IUnimatorConstraintSnap
    {
        public enum PositionMode
        {
            Fixed,
            Percent
        }

        public enum SpacingMode
        {
            Length,
            Fixed,
            Percent,
            Proportional
        }

        public enum RotateMode
        {
            Tangent,
            Chain,
            ChainScale
        }

        const float Epsilon = 1e-6f;

        [Header("References")]
        [SerializeField] private UnimatorBezierPath _path;
        [SerializeField] private Transform _target;
        [SerializeField] private List<Transform> _targets = new List<Transform>();

        [Header("Path")]
        [SerializeField] private PositionMode _positionMode = PositionMode.Percent;
        [SerializeField] private SpacingMode _spacingMode = SpacingMode.Length;
        [SerializeField] private RotateMode _rotateMode = RotateMode.Chain;
        [SerializeField] private float _position = 0.5f;
        [SerializeField] private float _spacing;
        [SerializeField] private float _positionOffset;
        [SerializeField, HideInInspector] private bool _maintainPositionOffset;
        [SerializeField, HideInInspector] private Vector3 _offsetPathSpace;

        [Header("Rotation")]
        [SerializeField] private bool _followRotation = true;
        [SerializeField, HideInInspector] private bool _maintainRotationOffset;
        [SerializeField] private float _offsetRotation;
        [SerializeField, HideInInspector] private Vector3 _rotationOffsetEuler;
        [SerializeField, HideInInspector] private Quaternion _rotationOffset = Quaternion.identity;

        [Header("Mix")]
        [SerializeField, Range(0f, 1f)] private float _mixPosition = 1f;
        [SerializeField, Range(0f, 1f)] private float _mixRotation = 1f;

        readonly List<Transform> _effectiveTargets = new List<Transform>(8);
        readonly List<Vector3> _samplePositions = new List<Vector3>(8);
        readonly List<Vector3> _sampleTangents = new List<Vector3>(8);
        readonly List<Transform> _chainScaleCacheTargets = new List<Transform>(8);
        readonly List<Vector3> _chainScaleBaseLocalScales = new List<Vector3>(8);
        readonly List<float> _chainScaleBaseSegmentLengths = new List<float>(8);
        readonly List<int> _chainScalePrimaryAxes = new List<int>(8);
        readonly List<Vector3> _chainScaleAimLocalAxes = new List<Vector3>(8);
        readonly List<Quaternion> _baseWorldRotations = new List<Quaternion>(8);
        readonly List<Vector3> _baseAimWorldDirections = new List<Vector3>(8);
        readonly List<Vector3> _basePlaneNormals = new List<Vector3>(8);
        [System.NonSerialized] private bool _chainScaleWasApplied;
        [System.NonSerialized] private bool _chainScaleHasSharedParent;
        [System.NonSerialized] private Transform _chainScaleSharedParent;
        [System.NonSerialized] private bool _hasWeightBasePose;
        [System.NonSerialized] private Transform[] _weightBaseTargets;
        [System.NonSerialized] private Vector3[] _weightBaseLocalPos;
        [System.NonSerialized] private Quaternion[] _weightBaseLocalRot;
        [System.NonSerialized] private Vector3[] _weightBaseLocalScale;
        [SerializeField, HideInInspector] private bool _hasSetupPose;
        [SerializeField, HideInInspector] private Transform[] _setupTargets;
        [SerializeField, HideInInspector] private Vector3[] _setupLocalPos;
        [SerializeField, HideInInspector] private Quaternion[] _setupLocalRot;
        [SerializeField, HideInInspector] private Vector3[] _setupLocalScale;
        [SerializeField, HideInInspector] private bool _hasSetupSettings;
        [SerializeField, HideInInspector] private UnimatorBezierPath _setupPath;
        [SerializeField, HideInInspector] private PositionMode _setupPositionMode = PositionMode.Percent;
        [SerializeField, HideInInspector] private SpacingMode _setupSpacingMode = SpacingMode.Length;
        [SerializeField, HideInInspector] private RotateMode _setupRotateMode = RotateMode.Chain;
        [SerializeField, HideInInspector] private float _setupPosition = 0.5f;
        [SerializeField, HideInInspector] private float _setupSpacing;
        [SerializeField, HideInInspector] private float _setupPositionOffset;
        [SerializeField, HideInInspector] private bool _setupMaintainPositionOffset;
        [SerializeField, HideInInspector] private Vector3 _setupOffsetPathSpace;
        [SerializeField, HideInInspector] private bool _setupFollowRotation = true;
        [SerializeField, HideInInspector] private bool _setupMaintainRotationOffset;
        [SerializeField, HideInInspector] private float _setupOffsetRotation;
        [SerializeField, HideInInspector] private Vector3 _setupRotationOffsetEuler;
        [SerializeField, HideInInspector] private Quaternion _setupRotationOffset = Quaternion.identity;
        [SerializeField, HideInInspector] private float _setupMixPosition = 1f;
        [SerializeField, HideInInspector] private float _setupMixRotation = 1f;
        [SerializeField, HideInInspector] private UnimatorBezierPoint[] _setupPathPoints;
        [SerializeField, HideInInspector] private Vector3[] _setupPathPointLocalPos;
        [SerializeField, HideInInspector] private Quaternion[] _setupPathPointLocalRot;
        [SerializeField, HideInInspector] private Vector3[] _setupPathPointLocalScale;
        [SerializeField, HideInInspector] private Vector3[] _setupPathTangentInLocal;
        [SerializeField, HideInInspector] private Vector3[] _setupPathTangentOutLocal;
        [SerializeField, HideInInspector] private UnimatorBezierPath.TangentMode[] _setupPathTangentModes;
        [System.NonSerialized] private bool _pipelineCanEvaluate;
#if UNITY_EDITOR
        [System.NonSerialized] private int _lastAnimationModeEvaluateFrame = -1;
        [System.NonSerialized] private bool _hasAnimationModeBasePose;
        [System.NonSerialized] private Transform[] _animationModeBaseTargets;
        [System.NonSerialized] private Vector3[] _animationModeBaseLocalPos;
        [System.NonSerialized] private Quaternion[] _animationModeBaseLocalRot;
        [System.NonSerialized] private Vector3[] _animationModeBaseLocalScale;
#endif

        public UnimatorBezierPath Path
        {
            get => _path;
            set
            {
                if (_path == value)
                    return;

                _path = value;
                InvalidateChainScaleCache();
                InvalidateWeightBasePose();
            }
        }

        public Transform Target
        {
            get => _target;
            set
            {
                if (_target == value)
                {
                    NormalizeTargets();
                    return;
                }

                _target = value;
                if (_targets == null)
                    _targets = new List<Transform>();

                if (value == null)
                {
                    if (_targets.Count == 1)
                        _targets.Clear();
                    NormalizeTargets();
                    InvalidateChainScaleCache();
                    InvalidateWeightBasePose();
                    return;
                }

                if (_targets.Count == 0)
                    _targets.Add(value);
                else
                    _targets[0] = value;

                NormalizeTargets();
                InvalidateChainScaleCache();
                InvalidateWeightBasePose();
            }
        }

        public IReadOnlyList<Transform> Targets => _targets;

        public PositionMode PathPositionMode
        {
            get => _positionMode;
            set => _positionMode = value;
        }

        public SpacingMode PathSpacingMode
        {
            get => _spacingMode;
            set => _spacingMode = value;
        }

        public RotateMode PathRotateMode
        {
            get => _rotateMode;
            set
            {
                if (_rotateMode == value)
                    return;

                _rotateMode = value;
                InvalidateChainScaleCache();
            }
        }

        public float Position
        {
            get => _position;
            set => _position = value;
        }

        public float Position01
        {
            get
            {
                if (_positionMode == PositionMode.Percent)
                    return _position;

                float length = GetPathLengthSafe();
                if (length <= Epsilon)
                    return 0f;

                return _position / length;
            }
            set
            {
                _positionMode = PositionMode.Percent;
                _position = Mathf.Clamp01(value);
            }
        }

        public float Spacing
        {
            get => _spacing;
            set => _spacing = value;
        }

        public float PositionOffset
        {
            get => _positionOffset;
            set => _positionOffset = value;
        }

        public bool MaintainPositionOffset
        {
            get => _maintainPositionOffset;
            set => _maintainPositionOffset = value;
        }

        public float OffsetRotation
        {
            get => _offsetRotation;
            set => _offsetRotation = value;
        }

        public bool FollowRotation
        {
            get => _followRotation;
            set => _followRotation = value;
        }

        public bool MaintainRotationOffset
        {
            get => _maintainRotationOffset;
            set => _maintainRotationOffset = value;
        }

        public Vector3 OffsetPathSpace
        {
            get => _offsetPathSpace;
            set => _offsetPathSpace = value;
        }

        public float MixPosition
        {
            get => _mixPosition;
            set => _mixPosition = Mathf.Clamp01(value);
        }

        public float MixRotation
        {
            get => _mixRotation;
            set => _mixRotation = Mathf.Clamp01(value);
        }

        void Reset()
        {
            _target = transform;
            _targets.Clear();
            _targets.Add(transform);
            _positionMode = PositionMode.Percent;
            _spacingMode = SpacingMode.Length;
            _rotateMode = RotateMode.Chain;
            _position = 0.5f;
            _spacing = 0f;
            _positionOffset = 0f;
            _maintainPositionOffset = false;
            _maintainRotationOffset = false;
            _offsetRotation = 0f;
            _offsetPathSpace = Vector3.zero;
            _rotationOffsetEuler = Vector3.zero;
            _rotationOffset = Quaternion.identity;
            InvalidateChainScaleCache();
            InvalidateWeightBasePose();
        }

        private void OnEnable()
        {
            if (_target == null)
                _target = transform;

            RefreshEditorDerivedState();
        }

        private void OnValidate()
        {
            RefreshEditorDerivedState();
        }

        public void SetTargets(IList<Transform> targets)
        {
            if (_targets == null)
                _targets = new List<Transform>();

            _targets.Clear();
            if (targets != null)
            {
                for (int i = 0; i < targets.Count; i++)
                {
                    var t = targets[i];
                    if (t == null || _targets.Contains(t))
                        continue;
                    _targets.Add(t);
                }
            }

            _target = _targets.Count > 0 ? _targets[0] : null;
            NormalizeTargets();
            InvalidateChainScaleCache();
            InvalidateWeightBasePose();
        }

        public int GetEffectiveTargets(List<Transform> output)
        {
            if (output == null)
                return 0;

            output.Clear();
            CollectEffectiveTargets(output);
            return output.Count;
        }

        public int GetSetupTargets(List<Transform> output)
        {
            if (output == null)
                return 0;

            output.Clear();
            if (_setupTargets == null || _setupTargets.Length == 0)
                return 0;

            for (int i = 0; i < _setupTargets.Length; i++)
            {
                Transform target = _setupTargets[i];
                if (target == null || output.Contains(target))
                    continue;

                output.Add(target);
            }

            return output.Count;
        }

        public Transform GetPrimaryTarget()
        {
            _effectiveTargets.Clear();
            CollectEffectiveTargets(_effectiveTargets);
            return _effectiveTargets.Count > 0 ? _effectiveTargets[0] : null;
        }

        public UnimatorBezierPath SetupPath => _setupPath;

        public bool HasSharedTargetParent()
        {
            _effectiveTargets.Clear();
            CollectEffectiveTargets(_effectiveTargets);
            return TryGetSharedParent(_effectiveTargets, out _);
        }

        public void RebuildBaseLengthsFromCurrentPose()
        {
            _effectiveTargets.Clear();
            CollectEffectiveTargets(_effectiveTargets);
            InvalidateChainScaleCache();
            EnsureChainScaleCache(_effectiveTargets);
        }

#if UNITY_EDITOR
        public void HandleEditorUndoRedo()
        {
            RefreshEditorDerivedState();
        }
#endif

        public void Snap()
        {
            if (_path == null)
                return;

            _effectiveTargets.Clear();
            CollectEffectiveTargets(_effectiveTargets);
            if (_effectiveTargets.Count == 0)
                return;

            CaptureSetupPose(_effectiveTargets);

            // Match should use current pose as a fresh reference, otherwise cached
            // scale/aim values from older evaluations can make offsets non-reversible.
            InvalidateChainScaleCache();
            EnsureChainScaleCache(_effectiveTargets);

            int targetCount = _effectiveTargets.Count;
            int sampleCount = GetSampleCount(targetCount);
            float pathLength = GetPathLengthSafe();
            if (pathLength <= Epsilon)
                return;

            // Find best start position for the whole chain (not only the first bone).
            float bestStartDistance = 0f;
            float bestCost = float.PositiveInfinity;
            const int samples = 360;
            for (int i = 0; i <= samples; i++)
            {
                float u01 = i / (float)samples;
                float startDistance = u01 * pathLength;
                BuildSamples(pathLength, _effectiveTargets, sampleCount, startDistance);

                if (_samplePositions.Count < targetCount)
                    continue;

                float cost = 0f;
                for (int k = 0; k < targetCount; k++)
                {
                    Transform t = _effectiveTargets[k];
                    if (t == null)
                        continue;
                    cost += (t.position - _samplePositions[k]).sqrMagnitude;
                }

                if (cost < bestCost)
                {
                    bestCost = cost;
                    bestStartDistance = startDistance;
                }
            }

            _position = _positionMode == PositionMode.Percent
                ? bestStartDistance / Mathf.Max(Epsilon, pathLength)
                : bestStartDistance;
            _positionOffset = 0f;
            ResetDeprecatedOffsets();
            CaptureSetupSettings();
            CaptureSetupPathPose();
        }

        public void ResetToSetupPose()
        {
            if (!_hasSetupPose || _setupTargets == null || _setupLocalPos == null || _setupLocalRot == null || _setupLocalScale == null)
                return;

            bool wasActive = Active;
            RestoreSetupSettings();
            RestoreSetupPathPose();
            RestoreTargetsToSetupPose();

            if (wasActive && _path != null)
                EvaluateWithCurrentContext(1f, "ResetToSetupPose");
        }

        public void RestoreTargetsToSetupPose()
        {
            if (!_hasSetupPose || _setupTargets == null || _setupLocalPos == null || _setupLocalRot == null || _setupLocalScale == null)
                return;

            int count = Mathf.Min(_setupTargets.Length, Mathf.Min(_setupLocalPos.Length, Mathf.Min(_setupLocalRot.Length, _setupLocalScale.Length)));
            for (int i = 0; i < count; i++)
            {
                Transform t = _setupTargets[i];
                if (t == null)
                    continue;

                t.localPosition = _setupLocalPos[i];
                t.localRotation = _setupLocalRot[i];
                t.localScale = _setupLocalScale[i];
            }

            InvalidateChainScaleCache();
            InvalidateWeightBasePose();
#if UNITY_EDITOR
            _lastAnimationModeEvaluateFrame = -1;
#endif
        }

#if UNITY_EDITOR
        public void BeginAnimationModeSession()
        {
            if (Application.isPlaying)
                return;

            CaptureAnimationModeBasePoseFromCurrent();
        }

        public void EndAnimationModeSession()
        {
            ClearAnimationModeBasePose();
        }

        public void ResetTargetsToAnimationModeBasePose()
        {
            if (Application.isPlaying)
                return;
            if (!IsInEditorAnimationMode())
                return;

            _effectiveTargets.Clear();
            CollectEffectiveTargets(_effectiveTargets);
            if (_effectiveTargets.Count == 0)
                return;

            if (!HasCompatibleAnimationModeBasePose(_effectiveTargets))
                CaptureAnimationModeBasePoseFromCurrent();

            if (HasCompatibleAnimationModeBasePose(_effectiveTargets))
                ApplyAnimationModeBasePose();
            else if (HasCompatibleSetupPose(_effectiveTargets))
                ApplySetupPose(_effectiveTargets);

            InvalidateChainScaleCache();
            InvalidateWeightBasePose();
            _lastAnimationModeEvaluateFrame = -1;
        }
#endif

        protected override void OnEvaluate(float weight)
        {
            EvaluateWithCurrentContext(weight, "OnEvaluate");
        }

        protected override void OnPipelineReadPoseInternal(float weight)
        {
            _pipelineCanEvaluate = _path != null;
        }

        protected override void OnPipelineSolveInternal(float weight, int iteration, int iterationCount)
        {
            if (iteration != iterationCount - 1)
                return;
            if (!_pipelineCanEvaluate)
                return;

            EvaluateWithCurrentContext(weight, "PipelineSolve");
        }

        protected override void OnPipelineWritePoseInternal(float weight)
        {
            _pipelineCanEvaluate = false;
        }

        private void EvaluateWithCurrentContext(float weight, string source)
        {
            if (_path == null)
                return;

#if UNITY_EDITOR
            // AnimationWindow can trigger multiple resamples inside the same editor frame
            // (layout/repaint/mouse events). Path uses weighted interpolation, so re-solving
            // repeatedly in one frame can look like creeping to target.
            if (IsInEditorAnimationMode() && _lastAnimationModeEvaluateFrame == Time.frameCount)
                return;
#endif

            _effectiveTargets.Clear();
            CollectEffectiveTargets(_effectiveTargets);
            if (_effectiveTargets.Count == 0)
                return;

            // Auto-seed setup pose only when weight is effectively zero.
            // This avoids capturing an already solved pose (which makes low weights look like 1.0).
            if (!_hasSetupPose && Mathf.Clamp01(weight) <= 0.0001f)
                CaptureSetupPose(_effectiveTargets);

            bool useStableWeightBase = ShouldUseStableWeightBasePose(weight);
            if (useStableWeightBase)
            {
                if (!HasCompatibleWeightBasePose(_effectiveTargets))
                    CaptureWeightBasePose(_effectiveTargets);

                ApplyWeightBasePose();
            }
            else if (_hasWeightBasePose)
            {
                InvalidateWeightBasePose();
            }

            float pathLength = GetPathLengthSafe();
            PrepareEditorChainScaleBasePose(_effectiveTargets);
            EnsureChainScaleCache(_effectiveTargets);
            int sampleCount = GetSampleCount(_effectiveTargets.Count);
            BuildSamples(pathLength, _effectiveTargets, sampleCount);

            float wp = Mathf.Clamp01(weight) * Mathf.Clamp01(_mixPosition);
            float wr = Mathf.Clamp01(weight) * Mathf.Clamp01(_mixRotation);
            bool chainScaleTopologyValid = _rotateMode != RotateMode.ChainScale || _chainScaleHasSharedParent;
            bool applyChainScale = _rotateMode == RotateMode.ChainScale && wr > 0f && chainScaleTopologyValid;

            for (int i = 0; i < _effectiveTargets.Count; i++)
            {
                Transform t = _effectiveTargets[i];
                if (t == null)
                    continue;

                Vector3 samplePos = _samplePositions[i];
                Vector3 tangent = _sampleTangents[i];

                if (wp > 0f && ShouldApplyWorldPosition(i, _effectiveTargets, applyChainScale))
                {
                    Vector3 desiredPos = samplePos;
                    t.position = Vector3.Lerp(t.position, desiredPos, wp);
                }

                if (_followRotation && wr > 0f)
                {
                    Vector3 direction = GetRotationDirection(i, _samplePositions.Count);
                    if (direction.sqrMagnitude > 1e-8f)
                    {
                        direction.Normalize();
                        var desiredRot = GetDesiredRotation(i, direction);
                        t.rotation = Quaternion.Slerp(t.rotation, desiredRot, wr);
                    }
                    else if (tangent.sqrMagnitude > 1e-8f)
                    {
                        tangent.Normalize();
                        var desiredRot = GetDesiredRotation(i, tangent);
                        t.rotation = Quaternion.Slerp(t.rotation, desiredRot, wr);
                    }
                }

                if (applyChainScale && i < _effectiveTargets.Count)
                    ApplyChainScale(t, i, wr);
            }

            if (!applyChainScale && _chainScaleWasApplied)
            {
                RestoreChainScale(_effectiveTargets, Mathf.Clamp01(weight));
                _chainScaleWasApplied = false;
            }
            else if (applyChainScale)
            {
                _chainScaleWasApplied = true;
            }

#if UNITY_EDITOR
            if (IsInEditorAnimationMode())
                _lastAnimationModeEvaluateFrame = Time.frameCount;
#endif
        }

        private int GetSampleCount(int targetCount)
        {
            if (targetCount <= 0)
                return 0;
            return _rotateMode == RotateMode.Tangent ? targetCount : targetCount + 1;
        }

        private void BuildSamples(float pathLength, List<Transform> targets, int sampleCount)
        {
            BuildSamples(pathLength, targets, sampleCount, null);
        }

        private void BuildSamples(float pathLength, List<Transform> targets, int sampleCount, float? startDistanceOverride)
        {
            _samplePositions.Clear();
            _sampleTangents.Clear();

            int targetCount = targets != null ? targets.Count : 0;
            if (targetCount == 0 || sampleCount <= 0)
                return;

            float distance = startDistanceOverride ?? ToDistance(_position, pathLength);
            bool useChainScaleDistributedSpacing = _rotateMode == RotateMode.ChainScale &&
                                                  sampleCount > 1 &&
                                                  (_spacingMode == SpacingMode.Length || _spacingMode == SpacingMode.Proportional);

            // Proportional spacing distributes the total spacing distance based on current target lengths.
            float proportionalTotal = 0f;
            if (_spacingMode == SpacingMode.Proportional)
            {
                for (int i = 0; i < sampleCount - 1; i++)
                    proportionalTotal += Mathf.Max(Epsilon, GetReferenceLengthForSampling(i, targets));
            }

            float chainScaleReferenceTotal = 0f;
            float chainScaleAvailableDistance = 0f;
            if (useChainScaleDistributedSpacing)
            {
                for (int i = 0; i < sampleCount - 1; i++)
                    chainScaleReferenceTotal += Mathf.Max(Epsilon, GetChainScaleReferenceDistance(i, targets));

                chainScaleAvailableDistance = Mathf.Max(Epsilon, pathLength);
            }

            for (int i = 0; i < sampleCount; i++)
            {
                float u = pathLength > Epsilon ? distance / pathLength : 0f;
                if (!_path.EvaluateUnclamped(u, out var worldPos, out var worldTangent))
                {
                    Transform fallback = i < targetCount ? targets[i] : targets[targetCount - 1];
                    worldPos = fallback != null ? fallback.position : transform.position;
                    worldTangent = fallback != null ? fallback.forward : transform.forward;
                }

                _samplePositions.Add(worldPos);
                _sampleTangents.Add(worldTangent);

                if (i >= sampleCount - 1)
                    continue;

                float step;
                if (useChainScaleDistributedSpacing && chainScaleReferenceTotal > Epsilon)
                {
                    float referenceDistance = Mathf.Max(Epsilon, GetChainScaleReferenceDistance(i, targets));
                    step = chainScaleAvailableDistance * (referenceDistance / chainScaleReferenceTotal);
                    if (_spacingMode == SpacingMode.Length)
                        step = Mathf.Max(Epsilon, step + _spacing);
                }
                else
                {
                    step = GetSpacingDistance(i, targets, pathLength, proportionalTotal, sampleCount - 1);
                }

                distance += step;
            }
        }

        private float GetChainScaleReferenceDistance(int index, List<Transform> targets)
        {
            switch (_spacingMode)
            {
                case SpacingMode.Proportional:
                    return Mathf.Max(Epsilon, GetReferenceLengthForSampling(index, targets));
                case SpacingMode.Length:
                    return Mathf.Max(Epsilon, GetReferenceLengthForSampling(index, targets));
                default:
                    return Mathf.Max(Epsilon, GetReferenceLengthForSampling(index, targets));
            }
        }

        private float GetSpacingDistance(int index, List<Transform> targets, float pathLength, float proportionalTotal, int intervalsCount)
        {
            switch (_spacingMode)
            {
                case SpacingMode.Percent:
                    return _spacing * pathLength;
                case SpacingMode.Proportional:
                {
                    float baseLength = Mathf.Max(Epsilon, GetReferenceLengthForSampling(index, targets));
                    if (proportionalTotal <= Epsilon)
                        return _spacing * pathLength / Mathf.Max(1, intervalsCount);
                    return _spacing * pathLength * (baseLength / proportionalTotal);
                }
                case SpacingMode.Length:
                    return GetReferenceLengthForSampling(index, targets) + _spacing;
                default:
                    return _spacing;
            }
        }

        private float GetReferenceLengthForSampling(int index, List<Transform> targets)
        {
            if (index >= 0 &&
                index < _chainScaleBaseSegmentLengths.Count)
            {
                return _chainScaleBaseSegmentLengths[index];
            }

            return GetReferenceLength(index, targets);
        }

        private static float GetReferenceLength(int index, List<Transform> targets)
        {
            if (targets == null || index < 0 || index >= targets.Count)
                return 0f;

            var current = targets[index];
            if (current == null)
                return 0f;

            if (index + 1 < targets.Count && targets[index + 1] != null)
            {
                float nextDist = Vector3.Distance(current.position, targets[index + 1].position);
                if (nextDist > Epsilon)
                    return nextDist;
            }

            // Some rigs have coincident bone pivots. In that case use the closest child offset as setup length.
            float bestChildDist = float.PositiveInfinity;
            for (int i = 0; i < current.childCount; i++)
            {
                Transform child = current.GetChild(i);
                if (child == null)
                    continue;

                float d = Vector3.Distance(current.position, child.position);
                if (d > Epsilon && d < bestChildDist)
                    bestChildDist = d;
            }

            if (bestChildDist < float.PositiveInfinity)
                return bestChildDist;

            if (current.childCount > 0)
                return Vector3.Distance(current.position, current.GetChild(0).position);

            return 0f;
        }

        private void ApplyChainScale(Transform target, int index, float mix)
        {
            if (target == null || index < 0 || index >= _samplePositions.Count - 1)
                return;

            EnsureChainScaleCache(_effectiveTargets);

            if (index >= _chainScaleBaseSegmentLengths.Count || index >= _chainScaleBaseLocalScales.Count)
                return;

            float baseLength = _chainScaleBaseSegmentLengths[index];
            if (baseLength <= Epsilon)
                return;

            float desiredLength = Vector3.Distance(_samplePositions[index], _samplePositions[index + 1]);
            float ratio = desiredLength / baseLength;
            ratio = Mathf.Clamp(ratio, 0.05f, 20f);

            float t = Mathf.Clamp01(mix);
            Vector3 baseScale = _chainScaleBaseLocalScales[index];
            int scaleAxis = index < _chainScalePrimaryAxes.Count ? _chainScalePrimaryAxes[index] : 0;
            float baseAxisScale = GetScaleComponent(baseScale, scaleAxis);
            float desiredAxisScale = baseAxisScale * ratio;
            float minAbs = Mathf.Max(1e-4f, Mathf.Abs(baseAxisScale) * 0.05f);
            if (Mathf.Abs(desiredAxisScale) < minAbs)
                desiredAxisScale = (baseAxisScale < 0f ? -minAbs : minAbs);

            Vector3 localScale = target.localScale;
            float blendedAxisScale = Mathf.Lerp(baseAxisScale, desiredAxisScale, t);
            SetScaleComponent(ref localScale, scaleAxis, blendedAxisScale);
            target.localScale = localScale;
        }

        private void RestoreChainScale(List<Transform> targets, float mix)
        {
            if (targets == null || targets.Count == 0)
                return;

            EnsureChainScaleCache(targets);
            float t = Mathf.Clamp01(mix);
            if (t <= 0f)
                return;

            int count = Mathf.Min(targets.Count, _chainScaleBaseLocalScales.Count);
            for (int i = 0; i < count; i++)
            {
                Transform tTarget = targets[i];
                if (tTarget == null)
                    continue;

                int scaleAxis = i < _chainScalePrimaryAxes.Count ? _chainScalePrimaryAxes[i] : 0;
                float baseAxisScale = GetScaleComponent(_chainScaleBaseLocalScales[i], scaleAxis);
                Vector3 localScale = tTarget.localScale;
                float currentAxisScale = GetScaleComponent(localScale, scaleAxis);
                SetScaleComponent(ref localScale, scaleAxis, Mathf.Lerp(currentAxisScale, baseAxisScale, t));
                tTarget.localScale = localScale;
            }
        }

        private Vector3 GetRotationDirection(int index, int count)
        {
            if (_rotateMode != RotateMode.Tangent && index + 1 < count)
            {
                Vector3 delta = _samplePositions[index + 1] - _samplePositions[index];
                if (delta.sqrMagnitude > 1e-8f)
                    return delta;
            }

            if (index >= 0 && index < _sampleTangents.Count)
                return _sampleTangents[index];

            return Vector3.forward;
        }

        private static bool ShouldApplyWorldPosition(int index, List<Transform> targets, bool applyChainScale)
        {
            if (!applyChainScale || index <= 0 || targets == null || index >= targets.Count)
                return true;

            Transform current = targets[index];
            Transform previous = targets[index - 1];
            if (current == null || previous == null)
                return true;

            // In ChainScale mode child pivots should arrive through parent scale/rotation,
            // otherwise direct world-position writes fight the hierarchy and make the chain explode.
            return !current.IsChildOf(previous);
        }

        private static bool TryGetSharedParent(List<Transform> targets, out Transform sharedParent)
        {
            sharedParent = null;
            if (targets == null || targets.Count == 0)
                return false;

            bool hasParent = false;
            for (int i = 0; i < targets.Count; i++)
            {
                Transform target = targets[i];
                if (target == null)
                    continue;

                if (!hasParent)
                {
                    sharedParent = target.parent;
                    hasParent = true;
                    continue;
                }

                if (target.parent != sharedParent)
                    return false;
            }

            return hasParent;
        }

        private float ToDistance(float positionValue, float pathLength)
        {
            return _positionMode == PositionMode.Percent ? positionValue * pathLength : positionValue;
        }

        private Quaternion GetDesiredRotation(int index, Vector3 direction)
        {
            if (direction.sqrMagnitude <= Epsilon)
                return Quaternion.identity;

            direction.Normalize();

            if (_rotateMode == RotateMode.ChainScale &&
                _chainScaleHasSharedParent &&
                index >= 0 &&
                index < _chainScaleAimLocalAxes.Count &&
                index < _baseWorldRotations.Count &&
                index < _basePlaneNormals.Count)
            {
                Vector3 aimAxisLocal = _chainScaleAimLocalAxes[index];
                Vector3 baseAimAxisWorld = _baseWorldRotations[index] * aimAxisLocal;
                if (baseAimAxisWorld.sqrMagnitude > Epsilon)
                {
                    Quaternion desired = Quaternion.FromToRotation(baseAimAxisWorld, direction) * _baseWorldRotations[index];
                    Vector3 planeNormal = _basePlaneNormals[index];
                    if (planeNormal.sqrMagnitude <= Epsilon)
                        planeNormal = _path != null ? _path.transform.forward : Vector3.forward;
                    if (planeNormal.sqrMagnitude <= Epsilon)
                        planeNormal = Vector3.forward;
                    planeNormal.Normalize();
                    desired = desired * Quaternion.AngleAxis(_offsetRotation, planeNormal);
                    return desired;
                }
            }

            if (index >= 0 &&
                index < _baseAimWorldDirections.Count &&
                index < _baseWorldRotations.Count &&
                index < _basePlaneNormals.Count)
            {
                Vector3 baseAim = _baseAimWorldDirections[index];
                Vector3 planeNormal = _basePlaneNormals[index];
                if (baseAim.sqrMagnitude > Epsilon)
                {
                    Vector3 baseAimProjected = Vector3.ProjectOnPlane(baseAim, planeNormal);
                    Vector3 directionProjected = Vector3.ProjectOnPlane(direction, planeNormal);

                    if (baseAimProjected.sqrMagnitude > Epsilon && directionProjected.sqrMagnitude > Epsilon)
                    {
                        baseAimProjected.Normalize();
                        directionProjected.Normalize();

                        float angle = Vector3.SignedAngle(baseAimProjected, directionProjected, planeNormal);
                        Quaternion desired = Quaternion.AngleAxis(angle, planeNormal) * _baseWorldRotations[index];
                        desired = desired * Quaternion.AngleAxis(_offsetRotation, planeNormal);
                        return desired;
                    }

                    Quaternion align3d = Quaternion.FromToRotation(baseAim, direction);
                    Quaternion fallbackDesired = align3d * _baseWorldRotations[index];
                    fallbackDesired = fallbackDesired * Quaternion.AngleAxis(_offsetRotation, planeNormal);
                    return fallbackDesired;
                }
            }

            return Quaternion.LookRotation(direction, Vector3.up) *
                   Quaternion.AngleAxis(_offsetRotation, Vector3.forward);
        }

        private float GetPathLengthSafe()
        {
            if (_path == null)
                return 0f;

            return Mathf.Max(Epsilon, _path.Length);
        }

        private void ResetDeprecatedOffsets()
        {
            // Kept for backward compatibility with old scenes, but these offsets are no longer used.
            _maintainPositionOffset = false;
            _offsetPathSpace = Vector3.zero;
            _maintainRotationOffset = false;
            _rotationOffsetEuler = Vector3.zero;
            _rotationOffset = Quaternion.identity;

            _positionOffset = 0f;
            if (float.IsNaN(_offsetRotation) || float.IsInfinity(_offsetRotation))
                _offsetRotation = 0f;
        }

        private void RefreshEditorDerivedState()
        {
            NormalizeTargets();
            ResetDeprecatedOffsets();
            InvalidateChainScaleCache();
            InvalidateWeightBasePose();
            _pipelineCanEvaluate = false;
            _effectiveTargets.Clear();
            _samplePositions.Clear();
            _sampleTangents.Clear();
#if UNITY_EDITOR
            _lastAnimationModeEvaluateFrame = -1;
#endif
        }

        private void InvalidateChainScaleCache()
        {
            _chainScaleWasApplied = false;
            _chainScaleHasSharedParent = false;
            _chainScaleSharedParent = null;
            _chainScaleCacheTargets.Clear();
            _chainScaleBaseLocalScales.Clear();
            _chainScaleBaseSegmentLengths.Clear();
            _chainScalePrimaryAxes.Clear();
            _chainScaleAimLocalAxes.Clear();
            _baseWorldRotations.Clear();
            _baseAimWorldDirections.Clear();
            _basePlaneNormals.Clear();
        }

        private static bool IsInEditorAnimationMode()
        {
#if UNITY_EDITOR
            return UnityEditor.AnimationMode.InAnimationMode();
#else
            return false;
#endif
        }

        private bool ShouldUseStableWeightBasePose(float weight)
        {
            if (Application.isPlaying)
                return false;
            if (IsInEditorAnimationMode())
                return false;

            return Mathf.Clamp01(weight) < 0.9999f;
        }

        private bool HasCompatibleWeightBasePose(List<Transform> targets)
        {
            if (!_hasWeightBasePose || targets == null || targets.Count == 0)
                return false;
            if (_weightBaseTargets == null ||
                _weightBaseLocalPos == null ||
                _weightBaseLocalRot == null ||
                _weightBaseLocalScale == null)
            {
                return false;
            }

            int count = targets.Count;
            if (_weightBaseTargets.Length != count ||
                _weightBaseLocalPos.Length != count ||
                _weightBaseLocalRot.Length != count ||
                _weightBaseLocalScale.Length != count)
            {
                return false;
            }

            for (int i = 0; i < count; i++)
            {
                if (_weightBaseTargets[i] != targets[i] || targets[i] == null)
                    return false;
            }

            return true;
        }

        private bool HasCompatibleSetupPose(List<Transform> targets)
        {
            if (!_hasSetupPose || targets == null || targets.Count == 0)
                return false;
            if (_setupTargets == null ||
                _setupLocalPos == null ||
                _setupLocalRot == null ||
                _setupLocalScale == null)
            {
                return false;
            }

            int count = targets.Count;
            if (_setupTargets.Length != count ||
                _setupLocalPos.Length != count ||
                _setupLocalRot.Length != count ||
                _setupLocalScale.Length != count)
            {
                return false;
            }

            for (int i = 0; i < count; i++)
            {
                if (_setupTargets[i] != targets[i] || targets[i] == null)
                    return false;
            }

            return true;
        }

        private void CaptureWeightBasePose(List<Transform> targets)
        {
            if (targets == null || targets.Count == 0)
            {
                InvalidateWeightBasePose();
                return;
            }

            int count = targets.Count;
            bool useSetupBase = HasCompatibleSetupPose(targets);
            _weightBaseTargets = new Transform[count];
            _weightBaseLocalPos = new Vector3[count];
            _weightBaseLocalRot = new Quaternion[count];
            _weightBaseLocalScale = new Vector3[count];

            for (int i = 0; i < count; i++)
            {
                Transform t = targets[i];
                _weightBaseTargets[i] = t;
                if (t == null)
                    continue;

                if (useSetupBase)
                {
                    _weightBaseLocalPos[i] = _setupLocalPos[i];
                    _weightBaseLocalRot[i] = _setupLocalRot[i];
                    _weightBaseLocalScale[i] = _setupLocalScale[i];
                }
                else
                {
                    _weightBaseLocalPos[i] = t.localPosition;
                    _weightBaseLocalRot[i] = t.localRotation;
                    _weightBaseLocalScale[i] = t.localScale;
                }
            }

            _hasWeightBasePose = true;
        }

        private void ApplyWeightBasePose()
        {
            if (!_hasWeightBasePose || _weightBaseTargets == null)
                return;

            int count = _weightBaseTargets.Length;
            for (int i = 0; i < count; i++)
            {
                Transform t = _weightBaseTargets[i];
                if (t == null)
                    continue;

                t.localPosition = _weightBaseLocalPos[i];
                t.localRotation = _weightBaseLocalRot[i];
                t.localScale = _weightBaseLocalScale[i];
            }
        }

        private void ApplySetupPose(List<Transform> targets)
        {
            if (!HasCompatibleSetupPose(targets))
                return;

            for (int i = 0; i < targets.Count; i++)
            {
                Transform t = targets[i];
                if (t == null)
                    continue;

                t.localPosition = _setupLocalPos[i];
                t.localRotation = _setupLocalRot[i];
                t.localScale = _setupLocalScale[i];
            }
        }

        private void PrepareEditorChainScaleBasePose(List<Transform> targets)
        {
            if (Application.isPlaying)
                return;
            if (IsInEditorAnimationMode())
                return;
            if (_rotateMode != RotateMode.ChainScale)
                return;
            if (!HasCompatibleSetupPose(targets))
                return;

            ApplySetupPose(targets);
            InvalidateChainScaleCache();
        }

        private void RestoreSetupSettings()
        {
            if (!_hasSetupSettings)
            {
                NormalizeTargets();
                return;
            }

            _path = _setupPath;
            _positionMode = _setupPositionMode;
            _spacingMode = _setupSpacingMode;
            _rotateMode = _setupRotateMode;
            _position = _setupPosition;
            _spacing = _setupSpacing;
            _positionOffset = _setupPositionOffset;
            _maintainPositionOffset = _setupMaintainPositionOffset;
            _offsetPathSpace = _setupOffsetPathSpace;
            _followRotation = _setupFollowRotation;
            _maintainRotationOffset = _setupMaintainRotationOffset;
            _offsetRotation = _setupOffsetRotation;
            _rotationOffsetEuler = _setupRotationOffsetEuler;
            _rotationOffset = _setupRotationOffset;
            _mixPosition = _setupMixPosition;
            _mixRotation = _setupMixRotation;

            if (_targets == null)
                _targets = new List<Transform>();

            _targets.Clear();
            if (_setupTargets != null)
            {
                for (int i = 0; i < _setupTargets.Length; i++)
                {
                    Transform target = _setupTargets[i];
                    if (target == null || _targets.Contains(target))
                        continue;

                    _targets.Add(target);
                }
            }

            _target = _targets.Count > 0 ? _targets[0] : null;
            NormalizeTargets();
        }

        private void InvalidateWeightBasePose()
        {
            _hasWeightBasePose = false;
            _weightBaseTargets = null;
            _weightBaseLocalPos = null;
            _weightBaseLocalRot = null;
            _weightBaseLocalScale = null;
        }

        private void CaptureSetupPose(List<Transform> targets)
        {
            if (targets == null || targets.Count == 0)
            {
                _hasSetupPose = false;
                _setupTargets = null;
                _setupLocalPos = null;
                _setupLocalRot = null;
                _setupLocalScale = null;
                return;
            }

            int count = targets.Count;
            _setupTargets = new Transform[count];
            _setupLocalPos = new Vector3[count];
            _setupLocalRot = new Quaternion[count];
            _setupLocalScale = new Vector3[count];

            for (int i = 0; i < count; i++)
            {
                Transform t = targets[i];
                _setupTargets[i] = t;
                if (t == null)
                    continue;

                _setupLocalPos[i] = t.localPosition;
                _setupLocalRot[i] = t.localRotation;
                _setupLocalScale[i] = t.localScale;
            }

            _hasSetupPose = true;
        }

        private void CaptureSetupSettings()
        {
            _setupPath = _path;
            _setupPositionMode = _positionMode;
            _setupSpacingMode = _spacingMode;
            _setupRotateMode = _rotateMode;
            _setupPosition = _position;
            _setupSpacing = _spacing;
            _setupPositionOffset = _positionOffset;
            _setupMaintainPositionOffset = _maintainPositionOffset;
            _setupOffsetPathSpace = _offsetPathSpace;
            _setupFollowRotation = _followRotation;
            _setupMaintainRotationOffset = _maintainRotationOffset;
            _setupOffsetRotation = _offsetRotation;
            _setupRotationOffsetEuler = _rotationOffsetEuler;
            _setupRotationOffset = _rotationOffset;
            _setupMixPosition = _mixPosition;
            _setupMixRotation = _mixRotation;
            _hasSetupSettings = true;
        }

        private void CaptureSetupPathPose()
        {
            if (_path == null || !_path.UseControlObjects)
            {
                ClearSetupPathPose();
                return;
            }

            _path.SyncKnotsFromControls();
            int count = _path.PointCount;
            _setupPathPoints = new UnimatorBezierPoint[count];
            _setupPathPointLocalPos = new Vector3[count];
            _setupPathPointLocalRot = new Quaternion[count];
            _setupPathPointLocalScale = new Vector3[count];
            _setupPathTangentInLocal = new Vector3[count];
            _setupPathTangentOutLocal = new Vector3[count];
            _setupPathTangentModes = new UnimatorBezierPath.TangentMode[count];

            for (int i = 0; i < count; i++)
            {
                if (!_path.TryGetPoint(i, out UnimatorBezierPoint point) || point == null)
                    continue;

                _setupPathPoints[i] = point;
                _setupPathPointLocalPos[i] = point.transform.localPosition;
                _setupPathPointLocalRot[i] = point.transform.localRotation;
                _setupPathPointLocalScale[i] = point.transform.localScale;
                _setupPathTangentInLocal[i] = point.TangentInLocal;
                _setupPathTangentOutLocal[i] = point.TangentOutLocal;
                _setupPathTangentModes[i] = point.Mode;
            }
        }

        private void RestoreSetupPathPose()
        {
            if (_path == null || _path != _setupPath || _setupPathPoints == null)
                return;
            if (_setupPathPointLocalPos == null || _setupPathPointLocalRot == null || _setupPathPointLocalScale == null ||
                _setupPathTangentInLocal == null || _setupPathTangentOutLocal == null || _setupPathTangentModes == null)
                return;

            int count = Mathf.Min(_setupPathPoints.Length,
                Mathf.Min(_setupPathPointLocalPos.Length,
                Mathf.Min(_setupPathPointLocalRot.Length,
                Mathf.Min(_setupPathPointLocalScale.Length,
                Mathf.Min(_setupPathTangentInLocal.Length,
                Mathf.Min(_setupPathTangentOutLocal.Length, _setupPathTangentModes.Length))))));

            for (int i = 0; i < count; i++)
            {
                UnimatorBezierPoint point = _setupPathPoints[i];
                if (point == null || point.Path != _path)
                    continue;

                point.ApplySetupState(
                    _setupPathPointLocalPos[i],
                    _setupPathPointLocalRot[i],
                    _setupPathPointLocalScale[i],
                    _setupPathTangentInLocal[i],
                    _setupPathTangentOutLocal[i],
                    _setupPathTangentModes[i]);
            }

            _path.SyncKnotsFromControls();
            _path.MarkDirty();
        }

        private void ClearSetupPathPose()
        {
            _setupPathPoints = null;
            _setupPathPointLocalPos = null;
            _setupPathPointLocalRot = null;
            _setupPathPointLocalScale = null;
            _setupPathTangentInLocal = null;
            _setupPathTangentOutLocal = null;
            _setupPathTangentModes = null;
        }

#if UNITY_EDITOR
        private bool HasCompatibleAnimationModeBasePose(List<Transform> targets)
        {
            if (!_hasAnimationModeBasePose || targets == null || targets.Count == 0)
                return false;
            if (_animationModeBaseTargets == null ||
                _animationModeBaseLocalPos == null ||
                _animationModeBaseLocalRot == null ||
                _animationModeBaseLocalScale == null)
            {
                return false;
            }

            int count = targets.Count;
            if (_animationModeBaseTargets.Length != count ||
                _animationModeBaseLocalPos.Length != count ||
                _animationModeBaseLocalRot.Length != count ||
                _animationModeBaseLocalScale.Length != count)
            {
                return false;
            }

            for (int i = 0; i < count; i++)
            {
                if (_animationModeBaseTargets[i] != targets[i] || targets[i] == null)
                    return false;
            }

            return true;
        }

        private void CaptureAnimationModeBasePoseFromCurrent()
        {
            _effectiveTargets.Clear();
            CollectEffectiveTargets(_effectiveTargets);
            if (_effectiveTargets.Count == 0)
            {
                ClearAnimationModeBasePose();
                return;
            }

            int count = _effectiveTargets.Count;
            _animationModeBaseTargets = new Transform[count];
            _animationModeBaseLocalPos = new Vector3[count];
            _animationModeBaseLocalRot = new Quaternion[count];
            _animationModeBaseLocalScale = new Vector3[count];

            for (int i = 0; i < count; i++)
            {
                Transform t = _effectiveTargets[i];
                _animationModeBaseTargets[i] = t;
                if (t == null)
                    continue;

                _animationModeBaseLocalPos[i] = t.localPosition;
                _animationModeBaseLocalRot[i] = t.localRotation;
                _animationModeBaseLocalScale[i] = t.localScale;
            }

            _hasAnimationModeBasePose = true;
            InvalidateChainScaleCache();
            InvalidateWeightBasePose();
        }

        private void ApplyAnimationModeBasePose()
        {
            if (!_hasAnimationModeBasePose || _animationModeBaseTargets == null)
                return;

            int count = _animationModeBaseTargets.Length;
            for (int i = 0; i < count; i++)
            {
                Transform t = _animationModeBaseTargets[i];
                if (t == null)
                    continue;

                t.localPosition = _animationModeBaseLocalPos[i];
                t.localRotation = _animationModeBaseLocalRot[i];
                t.localScale = _animationModeBaseLocalScale[i];
            }
        }

        private void ClearAnimationModeBasePose()
        {
            _hasAnimationModeBasePose = false;
            _animationModeBaseTargets = null;
            _animationModeBaseLocalPos = null;
            _animationModeBaseLocalRot = null;
            _animationModeBaseLocalScale = null;
        }
#endif

        private void EnsureChainScaleCache(List<Transform> targets)
        {
            if (targets == null || targets.Count == 0)
            {
                InvalidateChainScaleCache();
                return;
            }

            bool rebuild = _chainScaleCacheTargets.Count != targets.Count ||
                           _chainScaleBaseLocalScales.Count != targets.Count ||
                           _chainScaleBaseSegmentLengths.Count != targets.Count ||
                           _chainScalePrimaryAxes.Count != targets.Count ||
                           _chainScaleAimLocalAxes.Count != targets.Count;

            if (!rebuild)
            {
                for (int i = 0; i < targets.Count; i++)
                {
                    if (_chainScaleCacheTargets[i] != targets[i])
                    {
                        rebuild = true;
                        break;
                    }
                }
            }

            if (!rebuild)
                return;

            InvalidateChainScaleCache();

            _chainScaleHasSharedParent = TryGetSharedParent(targets, out _chainScaleSharedParent);
            Vector3 sharedPlaneNormal = Vector3.zero;
            if (_chainScaleHasSharedParent)
            {
                sharedPlaneNormal = _chainScaleSharedParent != null
                    ? _chainScaleSharedParent.rotation * Vector3.forward
                    : (_path != null ? _path.transform.forward : Vector3.forward);
            }

            for (int i = 0; i < targets.Count; i++)
            {
                Transform t = targets[i];
                _chainScaleCacheTargets.Add(t);
                _chainScaleBaseLocalScales.Add(t != null ? t.localScale : Vector3.one);
                _chainScalePrimaryAxes.Add(DetermineChainScalePrimaryAxis(i, targets, t));
                _chainScaleAimLocalAxes.Add(DetermineChainScaleAimLocalAxis(i, targets, t));
                _baseWorldRotations.Add(t != null ? t.rotation : Quaternion.identity);

                Vector3 aim = Vector3.right;
                if (t != null)
                {
                    aim = ComputeAimDirectionFromHierarchy(i, targets, t);
                    if (aim.sqrMagnitude <= Epsilon)
                        aim = t.right.sqrMagnitude > Epsilon ? t.right : Vector3.right;
                }
                if (aim.sqrMagnitude > Epsilon)
                    aim.Normalize();
                _baseAimWorldDirections.Add(aim);

                Vector3 planeNormal = _rotateMode == RotateMode.ChainScale && _chainScaleHasSharedParent
                    ? sharedPlaneNormal
                    : (t != null ? t.rotation * Vector3.forward : Vector3.forward);
                if (planeNormal.sqrMagnitude <= Epsilon)
                    planeNormal = _path != null ? _path.transform.forward : Vector3.forward;
                if (planeNormal.sqrMagnitude <= Epsilon)
                    planeNormal = Vector3.forward;
                planeNormal.Normalize();
                _basePlaneNormals.Add(planeNormal);

                float length = GetReferenceLength(i, targets);
                _chainScaleBaseSegmentLengths.Add(Mathf.Max(Epsilon, length));
            }
        }

        private static int DetermineChainScalePrimaryAxis(int index, List<Transform> targets, Transform current)
        {
            if (current == null)
                return 0;

            Vector3 localAim = Vector3.zero;
            if (index + 1 < targets.Count && targets[index + 1] != null)
                localAim = current.InverseTransformPoint(targets[index + 1].position);

            if (localAim.sqrMagnitude <= Epsilon)
            {
                float best = float.PositiveInfinity;
                for (int childIndex = 0; childIndex < current.childCount; childIndex++)
                {
                    Transform child = current.GetChild(childIndex);
                    if (child == null)
                        continue;

                    Vector3 childLocal = child.localPosition;
                    float sq = childLocal.sqrMagnitude;
                    if (sq <= Epsilon || sq >= best)
                        continue;

                    best = sq;
                    localAim = childLocal;
                }
            }

            if (localAim.sqrMagnitude <= Epsilon)
                return 0;

            localAim = new Vector3(Mathf.Abs(localAim.x), Mathf.Abs(localAim.y), Mathf.Abs(localAim.z));
            if (localAim.y >= localAim.x && localAim.y >= localAim.z)
                return 1;
            if (localAim.z >= localAim.x && localAim.z >= localAim.y)
                return 2;

            return 0;
        }

        private static Vector3 DetermineChainScaleAimLocalAxis(int index, List<Transform> targets, Transform current)
        {
            if (current == null)
                return Vector3.right;

            Vector3 localAim = Vector3.zero;
            if (index + 1 < targets.Count && targets[index + 1] != null)
                localAim = current.InverseTransformPoint(targets[index + 1].position);

            if (localAim.sqrMagnitude <= Epsilon)
            {
                float best = float.PositiveInfinity;
                for (int childIndex = 0; childIndex < current.childCount; childIndex++)
                {
                    Transform child = current.GetChild(childIndex);
                    if (child == null)
                        continue;

                    Vector3 childLocal = child.localPosition;
                    float sq = childLocal.sqrMagnitude;
                    if (sq <= Epsilon || sq >= best)
                        continue;

                    best = sq;
                    localAim = childLocal;
                }
            }

            if (localAim.sqrMagnitude <= Epsilon)
                return Vector3.right;

            float ax = Mathf.Abs(localAim.x);
            float ay = Mathf.Abs(localAim.y);
            float az = Mathf.Abs(localAim.z);
            if (ay >= ax && ay >= az)
                return localAim.y >= 0f ? Vector3.up : Vector3.down;
            if (az >= ax && az >= ay)
                return localAim.z >= 0f ? Vector3.forward : Vector3.back;

            return localAim.x >= 0f ? Vector3.right : Vector3.left;
        }

        private static float GetScaleComponent(Vector3 scale, int axis)
        {
            switch (axis)
            {
                case 1:
                    return scale.y;
                case 2:
                    return scale.z;
                default:
                    return scale.x;
            }
        }

        private static void SetScaleComponent(ref Vector3 scale, int axis, float value)
        {
            switch (axis)
            {
                case 1:
                    scale.y = value;
                    break;
                case 2:
                    scale.z = value;
                    break;
                default:
                    scale.x = value;
                    break;
            }
        }

        private static Vector3 ComputeAimDirectionFromHierarchy(int index, List<Transform> targets, Transform current)
        {
            if (current == null)
                return Vector3.zero;

            if (index + 1 < targets.Count && targets[index + 1] != null)
            {
                Vector3 toNext = targets[index + 1].position - current.position;
                if (toNext.sqrMagnitude > Epsilon)
                    return toNext;
            }

            float best = float.PositiveInfinity;
            Vector3 bestDir = Vector3.zero;
            for (int c = 0; c < current.childCount; c++)
            {
                Transform child = current.GetChild(c);
                if (child == null)
                    continue;

                Vector3 dir = child.position - current.position;
                float sq = dir.sqrMagnitude;
                if (sq <= Epsilon)
                    continue;

                if (sq < best)
                {
                    best = sq;
                    bestDir = dir;
                }
            }

            return bestDir;
        }

        private void NormalizeTargets()
        {
            if (_targets == null)
                _targets = new List<Transform>();

            for (int i = _targets.Count - 1; i >= 0; i--)
            {
                if (_targets[i] == null)
                    _targets.RemoveAt(i);
            }

            for (int i = 0; i < _targets.Count; i++)
            {
                Transform t = _targets[i];
                if (t == null)
                    continue;

                for (int j = _targets.Count - 1; j > i; j--)
                {
                    if (_targets[j] == t)
                        _targets.RemoveAt(j);
                }
            }

            if (_target != null)
            {
                if (_targets.Count == 0)
                    _targets.Add(_target);
                else if (_targets[0] != _target)
                {
                    _targets.Remove(_target);
                    _targets.Insert(0, _target);
                }
            }
            else if (_targets.Count > 0)
            {
                _target = _targets[0];
            }
            else if (transform != null)
            {
                _target = transform;
            }
        }

        private void CollectEffectiveTargets(List<Transform> output)
        {
            if (output == null)
                return;

            if (_targets != null)
            {
                for (int i = 0; i < _targets.Count; i++)
                {
                    Transform t = _targets[i];
                    if (t == null || output.Contains(t))
                        continue;
                    output.Add(t);
                }
            }

            if (output.Count == 0)
            {
                Transform fallback = _target != null ? _target : transform;
                if (fallback != null)
                    output.Add(fallback);
            }

            if (output.Count > 0)
            {
                _target = output[0];
                if (_targets != null && (_targets.Count == 0 || _targets[0] != _target))
                {
                    _targets.Remove(_target);
                    _targets.Insert(0, _target);
                }
            }
        }
    }
}
