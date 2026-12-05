using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

namespace Unimator.ConstraintManaher
{
    [AddComponentMenu("Unimator/Constraints/Chain IK")]
    public sealed class UnimatorChainIKConstraint : UnimatorConstraint, IUnimatorConstraintSnap
    {
        public enum PoleAxis
        {
            Up,
            Right,
            Forward,
        }

        [Header("References")]
        [SerializeField] private Transform _firstBone;
        [FormerlySerializedAs("_tipBone")]
        [SerializeField] private Transform _lastBone;
        [SerializeField] private Transform _effector;

        [Header("Chain")]
        [Min(2)]
        [SerializeField] private int _chainLength = 3;
        [SerializeField, Min(1)] private int _solverIterations = 10;
        [SerializeField, Range(0f, 0.01f)] private float _tolerance = 0.0001f;
        [SerializeField, Range(0f, 1f)] private float _chainRotationWeight = 1f;
        [SerializeField, Range(0f, 1f)] private float _tipRotationWeight = 1f;
        [SerializeField] private bool _maintainTargetPositionOffset;
        [SerializeField] private bool _maintainTargetRotationOffset;

        [Header("Gizmo")]
        [SerializeField] private bool _drawGizmo = true;
        [SerializeField, Min(0.0001f)] private float _gizmoSize = 0.03f;
        [SerializeField] private Color _gizmoColor = new Color(0.2f, 0.8f, 1f, 1f);

        [Header("Pole Vector (via Effector rotation)")]
        [SerializeField] private bool _usePoleVector = true;
        [SerializeField] private PoleAxis _poleAxis = PoleAxis.Up;
        [SerializeField, Min(0f)] private float _poleVectorLength = 1f;
        [SerializeField] private bool _positiveBend = true;
        [SerializeField] private bool _useCustomPoleVector;
        [SerializeField] private Vector3 _customPoleVector = Vector3.up;

        [SerializeField, HideInInspector] private bool _hasCachedPole;
        [SerializeField, HideInInspector] private Vector3 _cachedPoleWorld;

        [SerializeField, HideInInspector] private bool _hasSetupPose;
        [SerializeField, HideInInspector] private Transform[] _setupBones;
        [SerializeField, HideInInspector] private Vector3[] _setupLocalPos;
        [SerializeField, HideInInspector] private Quaternion[] _setupLocalRot;
        [SerializeField, HideInInspector] private Vector3[] _setupLocalScale;
        [SerializeField, HideInInspector] private Vector3 _effectorLocalPos;
        [SerializeField, HideInInspector] private Quaternion _effectorLocalRot = Quaternion.identity;
        [SerializeField, HideInInspector] private Vector3 _targetPositionOffset;
        [SerializeField, HideInInspector] private Quaternion _targetRotationOffset = Quaternion.identity;

        readonly List<Transform> _chain = new List<Transform>(16);
        readonly List<float> _lengths = new List<float>(16);
        Vector3[] _positions;
        [System.NonSerialized] private bool _pipelinePrepared;
        [System.NonSerialized] private int _pipelineIterations = 1;
        [System.NonSerialized] private int _pipelineCount;
        [System.NonSerialized] private Vector3 _pipelineRootPos;
        [System.NonSerialized] private Vector3 _pipelineTargetPos;
        [System.NonSerialized] private float _pipelineTotalLength;
        [System.NonSerialized] private Vector3 _pipelineDesiredEffectorPos;
        [System.NonSerialized] private Quaternion _pipelineDesiredEffectorRot = Quaternion.identity;

        public Transform FirstBone
        {
            get => _firstBone;
            set => _firstBone = value;
        }

        public Transform LastBone
        {
            get => _lastBone;
            set => _lastBone = value;
        }

        [Obsolete("Use LastBone")]
        public Transform TipBone
        {
            get => _lastBone;
            set => _lastBone = value;
        }

        public Transform Effector
        {
            get => _effector;
            set => _effector = value;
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

        public Color GizmoColor
        {
            get => _gizmoColor;
            set => _gizmoColor = value;
        }

        public int ChainLength
        {
            get => _chainLength;
            set => _chainLength = Mathf.Max(2, value);
        }

        public int SolverIterations
        {
            get => _solverIterations;
            set => _solverIterations = Mathf.Max(1, value);
        }

        public float Tolerance
        {
            get => _tolerance;
            set => _tolerance = Mathf.Clamp(value, 0f, 0.01f);
        }

        public float ChainRotationWeight
        {
            get => _chainRotationWeight;
            set => _chainRotationWeight = Mathf.Clamp01(value);
        }

        public float TipRotationWeight
        {
            get => _tipRotationWeight;
            set => _tipRotationWeight = Mathf.Clamp01(value);
        }

        public bool MaintainTargetPositionOffset
        {
            get => _maintainTargetPositionOffset;
            set => _maintainTargetPositionOffset = value;
        }

        public bool MaintainTargetRotationOffset
        {
            get => _maintainTargetRotationOffset;
            set => _maintainTargetRotationOffset = value;
        }

        public Vector3 TargetPositionOffset => _targetPositionOffset;

        public Quaternion TargetRotationOffset => _targetRotationOffset;

        public bool UsePoleVector
        {
            get => _usePoleVector;
            set => _usePoleVector = value;
        }

        public PoleAxis PoleVectorAxis
        {
            get => _poleAxis;
            set => _poleAxis = value;
        }

        public float PoleVectorLength
        {
            get => _poleVectorLength;
            set => _poleVectorLength = Mathf.Max(0f, value);
        }

        public bool PositiveBend
        {
            get => _positiveBend;
            set => _positiveBend = value;
        }

        public bool UseCustomPoleVector
        {
            get => _useCustomPoleVector;
            set => _useCustomPoleVector = value;
        }

        public Vector3 CustomPoleVector
        {
            get => _customPoleVector;
            set => _customPoleVector = value;
        }

        void Reset()
        {
            _effector = transform;
            _poleAxis = PoleAxis.Up;
            _poleVectorLength = 1f;
        }

        public void Snap()
        {
            if (_firstBone == null || _effector == null)
            {
                _hasSetupPose = false;
                _setupBones = null;
                _setupLocalPos = null;
                _setupLocalRot = null;
                _setupLocalScale = null;
                return;
            }

            if (!BuildChain())
                return;

            Transform tip = _chain.Count > 0 ? _chain[_chain.Count - 1] : null;
            if (tip == null)
                return;

#if UNITY_EDITOR
            if (!Application.isPlaying)
            {
                var undoTargets = new List<UnityEngine.Object>(_chain.Count + 1) { _effector };
                for (int i = 0; i < _chain.Count; i++)
                {
                    if (_chain[i] != null)
                        undoTargets.Add(_chain[i]);
                }
                UnityEditor.Undo.RecordObjects(undoTargets.ToArray(), "Chain IK Match");
            }
#endif

            _effector.SetPositionAndRotation(tip.position, tip.rotation);
            CaptureTargetOffsets(tip);

            int count = _chain.Count;
            _setupBones = new Transform[count];
            _setupLocalPos = new Vector3[count];
            _setupLocalRot = new Quaternion[count];
            _setupLocalScale = new Vector3[count];

            for (int i = 0; i < count; i++)
            {
                Transform b = _chain[i];
                _setupBones[i] = b;
                if (b == null) continue;
                _setupLocalPos[i] = b.localPosition;
                _setupLocalRot[i] = b.localRotation;
                _setupLocalScale[i] = b.localScale;
            }

            _effectorLocalPos = _effector.localPosition;
            _effectorLocalRot = _effector.localRotation;
            _hasSetupPose = true;
        }

        public void CaptureTargetOffsets()
        {
            if (!BuildChain())
                return;

            Transform tip = _chain.Count > 0 ? _chain[_chain.Count - 1] : null;
            CaptureTargetOffsets(tip);
        }

        public void ResetToSetupPose()
        {
            if (!_hasSetupPose)
                return;

            if (_effector != null)
            {
                _effector.localPosition = _effectorLocalPos;
                _effector.localRotation = _effectorLocalRot;
            }

            if (_setupBones == null || _setupLocalPos == null || _setupLocalRot == null || _setupLocalScale == null)
                return;

            int count = Mathf.Min(_setupBones.Length, Mathf.Min(_setupLocalPos.Length, Mathf.Min(_setupLocalRot.Length, _setupLocalScale.Length)));
            for (int i = 0; i < count; i++)
            {
                Transform b = _setupBones[i];
                if (b == null) continue;
                b.localPosition = _setupLocalPos[i];
                b.localRotation = _setupLocalRot[i];
                b.localScale = _setupLocalScale[i];
            }
        }

        protected override void OnEvaluate(float weight)
        {
            EvaluateOnceThroughPipeline(weight);
        }

        protected override void OnPipelineReadPoseInternal(float weight)
        {
            _pipelinePrepared = false;
            _pipelineIterations = 1;
            _pipelineCount = 0;

            if (_firstBone == null || _effector == null)
                return;

            if (!BuildChain())
                return;

            int count = _chain.Count;
            if (count < 2)
                return;

            EnsureArrays(count);
            for (int i = 0; i < count; i++)
                _positions[i] = _chain[i].position;

            _pipelineCount = count;
            _pipelineRootPos = _positions[0];
            _pipelineDesiredEffectorPos = _effector.position;
            _pipelineDesiredEffectorRot = _effector.rotation;
            _pipelineTargetPos = _pipelineDesiredEffectorPos + (_maintainTargetPositionOffset ? _targetPositionOffset : Vector3.zero);

            float totalLen = 0f;
            for (int i = 0; i < _lengths.Count; i++)
                totalLen += _lengths[i];
            _pipelineTotalLength = totalLen;

            _pipelineIterations = 1;
            _pipelinePrepared = true;
        }

        protected override int GetPipelineIterationsInternal()
        {
            return Mathf.Max(1, _pipelineIterations);
        }

        protected override void OnPipelineSolveInternal(float weight, int iteration, int iterationCount)
        {
            if (!_pipelinePrepared || _pipelineCount < 2)
                return;

            if (iteration > 0)
                return;

            if (SolveAnimationRiggingFabrik(_pipelineCount, _pipelineRootPos, _pipelineTargetPos))
            {
                if (_usePoleVector && _effector != null && _pipelineCount > 2)
                    ApplyPoleVector(_positions, _pipelineCount, _pipelineRootPos, _pipelineTargetPos);
                ApplySolvedRotations(_pipelineCount, weight * _chainRotationWeight);
            }

            ApplyTipRotation(_pipelineCount, weight * _tipRotationWeight);

            // If the effector lives under the chain, bone rotations would move it and create a feedback loop/jitter.
            if (_effector != null && _firstBone != null && _effector.IsChildOf(_firstBone))
                _effector.SetPositionAndRotation(_pipelineDesiredEffectorPos, _pipelineDesiredEffectorRot);
        }

        protected override void OnPipelineWritePoseInternal(float weight)
        {
            _pipelinePrepared = false;
            _pipelineCount = 0;
        }

        private void EvaluateOnceThroughPipeline(float weight)
        {
            OnPipelineReadPoseInternal(weight);
            OnPipelinePreSolveInternal(weight);
            int iterations = GetPipelineIterationsInternal();
            for (int i = 0; i < iterations; i++)
                OnPipelineSolveInternal(weight, i, iterations);
            OnPipelinePostSolveInternal(weight);
            OnPipelineWritePoseInternal(weight);
        }

        private bool SolveAnimationRiggingFabrik(int count, Vector3 rootPos, Vector3 targetPos)
        {
            Vector3 rootToTargetDir = targetPos - _positions[0];
            if (rootToTargetDir.sqrMagnitude > _pipelineTotalLength * _pipelineTotalLength)
            {
                if (rootToTargetDir.sqrMagnitude <= 1e-8f)
                    return false;

                Vector3 dir = rootToTargetDir.normalized;
                for (int i = 1; i < count; i++)
                    _positions[i] = _positions[i - 1] + dir * _lengths[i - 1];

                return true;
            }

            int tipIndex = count - 1;
            float sqrTolerance = _tolerance * _tolerance;
            if ((_positions[tipIndex] - targetPos).sqrMagnitude <= sqrTolerance)
                return false;

            int iteration = 0;
            int maxIterations = Mathf.Max(1, _solverIterations);
            do
            {
                _positions[tipIndex] = targetPos;
                for (int i = tipIndex - 1; i > -1; i--)
                {
                    Vector3 dir = _positions[i] - _positions[i + 1];
                    if (dir.sqrMagnitude <= 1e-8f)
                        return false;
                    _positions[i] = _positions[i + 1] + dir.normalized * _lengths[i];
                }

                _positions[0] = rootPos;
                for (int i = 1; i < count; i++)
                {
                    Vector3 dir = _positions[i] - _positions[i - 1];
                    if (dir.sqrMagnitude <= 1e-8f)
                        return false;
                    _positions[i] = _positions[i - 1] + dir.normalized * _lengths[i - 1];
                }
            }
            while (((_positions[tipIndex] - targetPos).sqrMagnitude > sqrTolerance) && (++iteration < maxIterations));

            return true;
        }

        private void ApplySolvedRotations(int count, float weight)
        {
            weight = Mathf.Clamp01(weight);
            if (weight <= 0f)
                return;

            for (int i = 0; i < count - 1; i++)
            {
                Transform bone = _chain[i];
                Transform child = _chain[i + 1];
                if (bone == null || child == null)
                    continue;

                Vector3 currentDir = child.position - bone.position;
                Vector3 desiredDir = _positions[i + 1] - _positions[i];
                if (currentDir.sqrMagnitude <= 1e-8f || desiredDir.sqrMagnitude <= 1e-8f)
                    continue;

                Quaternion delta = Quaternion.FromToRotation(currentDir, desiredDir);
                Quaternion newRot = delta * bone.rotation;
                bone.rotation = Quaternion.Slerp(bone.rotation, newRot, weight);
            }
        }

        private void ApplyTipRotation(int count, float weight)
        {
            weight = Mathf.Clamp01(weight);
            if (weight <= 0f || count <= 0)
                return;

            Transform tip = _chain[count - 1];
            if (tip == null)
                return;

            Quaternion targetRotation = _pipelineDesiredEffectorRot;
            if (_maintainTargetRotationOffset)
                targetRotation *= _targetRotationOffset;

            tip.rotation = Quaternion.Slerp(tip.rotation, targetRotation, weight);
        }

        private void CaptureTargetOffsets(Transform tip)
        {
            if (tip == null || _effector == null)
            {
                _targetPositionOffset = Vector3.zero;
                _targetRotationOffset = Quaternion.identity;
                return;
            }

            _targetPositionOffset = tip.position - _effector.position;
            _targetRotationOffset = Quaternion.Inverse(_effector.rotation) * tip.rotation;
        }

        bool BuildChain()
        {
            _chain.Clear();
            _lengths.Clear();

            if (_firstBone == null)
                return false;

            Transform endBone = _lastBone;
            if (endBone == null)
            {
                endBone = _firstBone;
                int steps = Mathf.Max(2, _chainLength) - 1;
                for (int i = 0; i < steps; i++)
                {
                    if (endBone == null || endBone.childCount == 0)
                        break;
                    endBone = endBone.GetChild(0);
                }
            }

            if (endBone == null)
                return false;

            Transform end = endBone;

            if (end == null)
                return false;

            if (!end.IsChildOf(_firstBone) && end != _firstBone)
                return false;

            // Build the chain by walking parents from the end to the root. This is robust to multi-child hierarchies.
            var reversed = new List<Transform>(16);
            Transform t = end;
            int safety = 0;
            while (t != null && safety++ < 256)
            {
                reversed.Add(t);
                if (t == _firstBone)
                    break;
                t = t.parent;
            }

            if (reversed.Count < 2)
                return false;
            if (reversed[reversed.Count - 1] != _firstBone)
                return false;

            for (int i = reversed.Count - 1; i >= 0; i--)
                _chain.Add(reversed[i]);

            for (int i = 0; i < _chain.Count - 1; i++)
            {
                Transform a = _chain[i];
                Transform b = _chain[i + 1];
                if (a == null || b == null)
                    return false;

                float len = Vector3.Distance(a.position, b.position);
                if (len <= 1e-6f)
                    return false;
                _lengths.Add(len);
            }

            return true;
        }

        void EnsureArrays(int count)
        {
            if (_positions == null || _positions.Length != count)
                _positions = new Vector3[count];
        }

        void ApplyPoleVector(Vector3[] positions, int count, Vector3 rootPos, Vector3 targetPos)
        {
            Vector3 dir = targetPos - rootPos;
            if (dir.sqrMagnitude <= 1e-8f)
                dir = positions[count - 1] - rootPos;
            if (dir.sqrMagnitude <= 1e-8f)
                return;
            dir.Normalize();

            Vector3 effAxis;
            if (_useCustomPoleVector)
            {
                Vector3 v = _customPoleVector;
                if (v.sqrMagnitude <= 1e-8f) v = Vector3.up;
                effAxis = _effector.TransformDirection(v.normalized);
            }
            else
            {
                effAxis = _poleAxis == PoleAxis.Up ? _effector.up : _poleAxis == PoleAxis.Right ? _effector.right : _effector.forward;
            }

            Vector3 pole = Vector3.ProjectOnPlane(effAxis, dir);
            const float eps = 1e-8f;
            if (pole.sqrMagnitude > eps)
            {
                pole.Normalize();
                _cachedPoleWorld = pole;
                _hasCachedPole = true;
            }
            else if (_hasCachedPole && _cachedPoleWorld.sqrMagnitude > eps)
            {
                pole = _cachedPoleWorld;
            }
            else
            {
                pole = Vector3.ProjectOnPlane(positions[1] - positions[0], dir);
                if (pole.sqrMagnitude <= eps)
                    pole = Vector3.ProjectOnPlane(Vector3.up, dir);
                if (pole.sqrMagnitude <= eps) return;
                pole.Normalize();
                _cachedPoleWorld = pole;
                _hasCachedPole = true;
            }

            float sign = _positiveBend ? 1f : -1f;
            Vector3 hintPos = rootPos + pole * (_poleVectorLength * sign);

            for (int i = 1; i < count - 1; i++)
            {
                Vector3 prev = positions[i - 1];
                Vector3 next = positions[i + 1];
                Vector3 axis = next - prev;
                if (axis.sqrMagnitude <= 1e-8f)
                    continue;
                axis.Normalize();

                Vector3 projCur = positions[i] - prev;
                projCur -= axis * Vector3.Dot(projCur, axis);
                Vector3 projHint = hintPos - prev;
                projHint -= axis * Vector3.Dot(projHint, axis);

                if (projCur.sqrMagnitude <= 1e-8f || projHint.sqrMagnitude <= 1e-8f)
                    continue;

                float angle = Vector3.SignedAngle(projCur, projHint, axis);
                positions[i] = Quaternion.AngleAxis(angle, axis) * (positions[i] - prev) + prev;
            }
        }

        void OnValidate()
        {
            _chainLength = Mathf.Max(2, _chainLength);
            _solverIterations = Mathf.Max(1, _solverIterations);
            _tolerance = Mathf.Clamp(_tolerance, 0f, 0.01f);
            _chainRotationWeight = Mathf.Clamp01(_chainRotationWeight);
            _tipRotationWeight = Mathf.Clamp01(_tipRotationWeight);
            _poleVectorLength = Mathf.Max(0f, _poleVectorLength);
        }
    }
}
