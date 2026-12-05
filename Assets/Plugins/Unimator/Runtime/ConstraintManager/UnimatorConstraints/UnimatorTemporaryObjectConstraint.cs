using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace Unimator.ConstraintManaher
{
    [AddComponentMenu("Unimator/Constraints/Dummy")]
    [DisallowMultipleComponent]
    public sealed class UnimatorTemporaryObjectConstraint : UnimatorConstraint, IUnimatorConstraintSnap, ITemporaryObjectSessionConstraint
    {
        [Header("References")]
        [SerializeField] private Transform _targetBone;
        [SerializeField] private Transform _dummy;
        [SerializeField] private Transform _animatorRoot;

        [Header("Channels")]
        [SerializeField] private bool _position = true;
        [SerializeField] private bool _rotation = true;
        [SerializeField] private bool _scale;

        [SerializeField, HideInInspector] private bool _sessionActive;
        [SerializeField, HideInInspector] private bool _trackUnity2DLimbSolver;
        [SerializeField, HideInInspector] private Vector3 _dummyToTargetPositionOffsetLocal;
        [SerializeField, HideInInspector] private Quaternion _dummyToTargetRotationOffset = Quaternion.identity;
        [SerializeField, HideInInspector] private bool _hasSetupPose;
        [SerializeField, HideInInspector] private Vector3 _targetSetupLocalPosition;
        [SerializeField, HideInInspector] private Quaternion _targetSetupLocalRotation = Quaternion.identity;
        [SerializeField, HideInInspector] private Vector3 _targetSetupLocalScale = Vector3.one;
        [SerializeField, HideInInspector] private Vector3 _dummySetupLocalPosition;
        [SerializeField, HideInInspector] private Quaternion _dummySetupLocalRotation = Quaternion.identity;
        [SerializeField, HideInInspector] private Vector3 _dummySetupLocalScale = Vector3.one;
        [System.NonSerialized] private bool _pipelineCanEvaluate;
        [System.NonSerialized] private Vector3 _pipelineBasePosition;
        [System.NonSerialized] private Quaternion _pipelineBaseRotation;
        [System.NonSerialized] private Vector3 _pipelineBaseLocalScale;

        public Transform TargetBone
        {
            get => _targetBone;
            set => _targetBone = value;
        }

        public Transform Dummy
        {
            get => _dummy;
            set => _dummy = value;
        }

        public Transform AnimatorRoot
        {
            get => _animatorRoot;
            set => _animatorRoot = value;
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

        public bool SessionActive => _sessionActive && _targetBone != null && _dummy != null;

        public bool TrackUnity2DLimbSolver
        {
            get => _trackUnity2DLimbSolver;
            set => _trackUnity2DLimbSolver = value;
        }

        public Quaternion DummyToTargetRotationOffset
        {
            get => _dummyToTargetRotationOffset;
            set => _dummyToTargetRotationOffset = value;
        }

        public Vector3 DummyToTargetPositionOffsetLocal
        {
            get => _dummyToTargetPositionOffsetLocal;
            set => _dummyToTargetPositionOffsetLocal = value;
        }

        void Reset()
        {
            _targetBone = transform;
            _position = true;
            _rotation = true;
            _scale = false;
            _sessionActive = false;
            _trackUnity2DLimbSolver = false;
            _dummyToTargetPositionOffsetLocal = Vector3.zero;
            _dummyToTargetRotationOffset = Quaternion.identity;
            _hasSetupPose = false;
        }

        public void Snap()
        {
            if (_targetBone == null || _dummy == null)
                return;

            _dummy.SetPositionAndRotation(_targetBone.position, _targetBone.rotation * Quaternion.Inverse(_dummyToTargetRotationOffset));

            Transform dummyParent = _dummy.parent;
            if (dummyParent == null && _animatorRoot != null)
                dummyParent = _animatorRoot;

            _dummy.localScale = WorldToLocalScale(dummyParent, _targetBone.lossyScale);
            CaptureSetupPoseFromCurrent();
        }

        public void ResetToSetupPose()
        {
            if (!_hasSetupPose)
                return;

            if (_targetBone != null)
            {
                _targetBone.localPosition = _targetSetupLocalPosition;
                _targetBone.localRotation = _targetSetupLocalRotation;
                _targetBone.localScale = _targetSetupLocalScale;
            }

            if (_dummy != null)
            {
                _dummy.localPosition = _dummySetupLocalPosition;
                _dummy.localRotation = _dummySetupLocalRotation;
                _dummy.localScale = _dummySetupLocalScale;
            }

            _pipelineCanEvaluate = false;
        }

        public void BeginSession(Transform animatorRoot, Transform targetBone, Transform dummy, Quaternion dummyToTargetRotationOffset)
        {
            _animatorRoot = animatorRoot;
            _targetBone = targetBone;
            _dummy = dummy;
            _dummyToTargetRotationOffset = dummyToTargetRotationOffset;
            _sessionActive = _targetBone != null && _dummy != null;
            UpdateInEditMode = true;
            UpdateInPlayMode = true;
            Active = _sessionActive;
            Weight = 1f;
            CaptureSetupPoseFromCurrent();
        }

        public void EndSession(bool clearDummyReference = true)
        {
            _sessionActive = false;
            Active = false;
            _dummyToTargetPositionOffsetLocal = Vector3.zero;
            _dummyToTargetRotationOffset = Quaternion.identity;
            _hasSetupPose = false;
            if (clearDummyReference)
                _dummy = null;
        }

        protected override void OnEvaluate(float weight)
        {
            EvaluateWithCurrentContext(weight, usePipelineBasePose: false);
        }

        protected override void OnPipelineReadPoseInternal(float weight)
        {
            _pipelineCanEvaluate = _sessionActive && _targetBone != null && _dummy != null;
            if (!_pipelineCanEvaluate)
                return;

            _pipelineBasePosition = _targetBone.position;
            _pipelineBaseRotation = _targetBone.rotation;
            _pipelineBaseLocalScale = _targetBone.localScale;
        }

        protected override void OnPipelineSolveInternal(float weight, int iteration, int iterationCount)
        {
            if (iteration != iterationCount - 1)
                return;
            if (!_pipelineCanEvaluate)
                return;

            EvaluateWithCurrentContext(weight, usePipelineBasePose: true);
        }

        protected override void OnPipelineWritePoseInternal(float weight)
        {
            _pipelineCanEvaluate = false;
        }

#if UNITY_EDITOR
        protected override void Update()
        {
            if (Application.isPlaying)
            {
                base.Update();
                return;
            }

            if (EditModeAnimationOnly && AnimationMode.InAnimationMode())
                return;

            base.Update();
        }
#endif

        private void EvaluateWithCurrentContext(float weight, bool usePipelineBasePose)
        {
            if (!_sessionActive || _targetBone == null || _dummy == null)
                return;

            float t = Mathf.Clamp01(weight);
            if (t <= 0f)
                return;

            if (_position)
            {
                Vector3 desiredPosition = _dummy.TransformPoint(_dummyToTargetPositionOffsetLocal);
                if (t >= 0.9999f)
                    _targetBone.position = desiredPosition;
                else
                    _targetBone.position = Vector3.Lerp(usePipelineBasePose ? _pipelineBasePosition : _targetBone.position, desiredPosition, t);
            }

            if (_rotation)
            {
                Quaternion desiredRotation = _dummy.rotation * _dummyToTargetRotationOffset;
                if (t >= 0.9999f)
                    _targetBone.rotation = desiredRotation;
                else
                    _targetBone.rotation = Quaternion.Slerp(usePipelineBasePose ? _pipelineBaseRotation : _targetBone.rotation, desiredRotation, t);
            }

            if (_scale)
            {
                Vector3 targetLocalScale = WorldToLocalScale(_targetBone.parent, _dummy.lossyScale);
                if (t >= 0.9999f)
                    _targetBone.localScale = targetLocalScale;
                else
                    _targetBone.localScale = Vector3.Lerp(usePipelineBasePose ? _pipelineBaseLocalScale : _targetBone.localScale, targetLocalScale, t);
            }
        }

        static Vector3 WorldToLocalScale(Transform parent, Vector3 worldScale)
        {
            if (parent == null)
                return worldScale;

            Vector3 parentScale = parent.lossyScale;
            return new Vector3(
                SafeDivide(worldScale.x, parentScale.x),
                SafeDivide(worldScale.y, parentScale.y),
                SafeDivide(worldScale.z, parentScale.z)
            );
        }

        static float SafeDivide(float value, float divisor)
        {
            return Mathf.Abs(divisor) > 1e-6f ? value / divisor : value;
        }

        void CaptureSetupPoseFromCurrent()
        {
            if (_targetBone == null || _dummy == null)
            {
                _hasSetupPose = false;
                return;
            }

            _targetSetupLocalPosition = _targetBone.localPosition;
            _targetSetupLocalRotation = _targetBone.localRotation;
            _targetSetupLocalScale = _targetBone.localScale;
            _dummySetupLocalPosition = _dummy.localPosition;
            _dummySetupLocalRotation = _dummy.localRotation;
            _dummySetupLocalScale = _dummy.localScale;
            _hasSetupPose = true;
        }
    }
}
