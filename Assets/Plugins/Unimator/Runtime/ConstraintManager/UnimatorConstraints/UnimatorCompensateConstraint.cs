using System.Collections.Generic;
#if UNITY_EDITOR
using System.Globalization;
using UnityEditor;
#endif
using UnityEngine;

namespace Unimator.ConstraintManaher
{
    [AddComponentMenu("Unimator/Constraints/Compensate")]
    [DisallowMultipleComponent]
    public sealed class UnimatorCompensateConstraint : UnimatorConstraint, IUnimatorConstraintSnap, ITemporaryObjectSessionConstraint
    {
        const float TargetLocalPosePositionEpsilon = 1e-4f;
        const float TargetLocalPoseScaleEpsilon = 1e-4f;
        const float TargetLocalPoseRotationEpsilon = 0.01f;

        [Header("References")]
        [SerializeField] private Transform _targetBone;
        [SerializeField] private Transform _dummy;
        [SerializeField] private Transform _animatorRoot;

        [Header("Channels")]
        [SerializeField] private bool _position = true;
        [SerializeField] private bool _rotation = true;
        [SerializeField] private bool _scale;

        [SerializeField, HideInInspector] private bool _sessionActive;
        [SerializeField, HideInInspector] private Quaternion _dummyToTargetRotationOffset = Quaternion.identity;
        [SerializeField, HideInInspector] private Vector3 _dummySetupLocalPosition;
        [SerializeField, HideInInspector] private Quaternion _dummySetupLocalRotation = Quaternion.identity;
        [SerializeField, HideInInspector] private Vector3 _dummySetupLocalScale = Vector3.one;
        [SerializeField, HideInInspector] private bool _hasDummySetupPose;
        [SerializeField, HideInInspector] private Vector3 _targetSetupLocalPosition;
        [SerializeField, HideInInspector] private Quaternion _targetSetupLocalRotation = Quaternion.identity;
        [SerializeField, HideInInspector] private Vector3 _targetSetupLocalScale = Vector3.one;
        [SerializeField, HideInInspector] private bool _hasTargetSetupPose;
        [System.NonSerialized] private bool _pipelineCanEvaluate;
        [System.NonSerialized] private Vector3 _lastPositionContributionWorld;
        [System.NonSerialized] private Quaternion _lastRotationContributionWorld = Quaternion.identity;
        [System.NonSerialized] private Vector3 _lastScaleContributionWorld = Vector3.one;
        [System.NonSerialized] private bool _hasLastPositionContribution;
        [System.NonSerialized] private bool _hasLastRotationContribution;
        [System.NonSerialized] private bool _hasLastScaleContribution;
        [System.NonSerialized] private Vector3 _lastEvaluatedTargetLocalPosition;
        [System.NonSerialized] private Quaternion _lastEvaluatedTargetLocalRotation = Quaternion.identity;
        [System.NonSerialized] private Vector3 _lastEvaluatedTargetLocalScale = Vector3.one;
        [System.NonSerialized] private bool _hasLastEvaluatedTargetLocalPose;
        [System.NonSerialized] private readonly List<PreservedDescendantWorldPose> _descendantPoseBuffer = new List<PreservedDescendantWorldPose>(16);

        struct PreservedDescendantWorldPose
        {
            public Transform transform;
            public Vector3 worldPosition;
            public Quaternion worldRotation;
            public Vector3 worldScale;
        }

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

        public Quaternion DummyToTargetRotationOffset
        {
            get => _dummyToTargetRotationOffset;
            set => _dummyToTargetRotationOffset = value;
        }

        void Reset()
        {
            _targetBone = transform;
            _position = true;
            _rotation = true;
            _scale = false;
            _sessionActive = false;
            _dummyToTargetRotationOffset = Quaternion.identity;
            _hasDummySetupPose = false;
            _hasTargetSetupPose = false;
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
            CacheDummySetupPose();
            ClearLastContributions(restoreTarget: CurrentTargetStillContainsLastContribution());
            CacheTargetSetupPose();
        }

        public void ResetToSetupPose()
        {
            ClearLastContributions(restoreTarget: CurrentTargetStillContainsLastContribution());

            if (_hasTargetSetupPose && _targetBone != null)
            {
                _targetBone.localPosition = _targetSetupLocalPosition;
                _targetBone.localRotation = _targetSetupLocalRotation;
                _targetBone.localScale = _targetSetupLocalScale;
            }

            if (_hasDummySetupPose && _dummy != null)
            {
                _dummy.localPosition = _dummySetupLocalPosition;
                _dummy.localRotation = _dummySetupLocalRotation;
                _dummy.localScale = _dummySetupLocalScale;
            }

            ResetLastContributionState();
            _descendantPoseBuffer.Clear();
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
            CacheDummySetupPose();
            ClearLastContributions(restoreTarget: CurrentTargetStillContainsLastContribution());
            CacheTargetSetupPose();
        }

        public void EndSession(bool clearDummyReference = true)
        {
            _sessionActive = false;
            Active = false;
            _dummyToTargetRotationOffset = Quaternion.identity;
            _hasDummySetupPose = false;
            _hasTargetSetupPose = false;
            ClearLastContributions(restoreTarget: CurrentTargetStillContainsLastContribution());
            _descendantPoseBuffer.Clear();
            if (clearDummyReference)
                _dummy = null;
        }

        protected override void OnEvaluate(float weight)
        {
            EvaluateWithCurrentContext(weight);
        }

        protected override void OnPipelineReadPoseInternal(float weight)
        {
            _pipelineCanEvaluate = _sessionActive && _targetBone != null && _dummy != null;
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

        void EvaluateWithCurrentContext(float weight)
        {
            if (!_sessionActive || _targetBone == null || _dummy == null)
                return;
            if (!_hasDummySetupPose)
                CacheDummySetupPose();

            float t = Mathf.Clamp01(weight);
            if (!_position && !_rotation && !_scale)
            {
                ClearLastContributions(restoreTarget: CurrentTargetStillContainsLastContribution());
                return;
            }

            if (t <= 0f)
            {
                ClearLastContributions(restoreTarget: CurrentTargetStillContainsLastContribution());
                return;
            }

            CacheDescendantsWorldPose(_targetBone, _descendantPoseBuffer);
            RemoveLastContributionsFromTarget();

            ApplyTargetFromDummy(t);
            CacheCurrentTargetLocalPose();
            RestoreDescendantsWorldPose(_targetBone, _descendantPoseBuffer);
        }

        void ApplyTargetFromDummy(float weight)
        {
            if (_position)
            {
                Vector3 setupWorldPos = TransformPointFromLocal(_dummy.parent, _dummySetupLocalPosition);
                Vector3 deltaWorldPos = _dummy.position - setupWorldPos;
                Vector3 contribution = deltaWorldPos * weight;
                _targetBone.position += contribution;
                _lastPositionContributionWorld = contribution;
                _hasLastPositionContribution = true;
            }
            else
            {
                _lastPositionContributionWorld = Vector3.zero;
                _hasLastPositionContribution = false;
            }

            if (_rotation)
            {
                Quaternion setupWorldRot = TransformRotationFromLocal(_dummy.parent, _dummySetupLocalRotation);
                Quaternion deltaWorldRot = _dummy.rotation * Quaternion.Inverse(setupWorldRot);
                Quaternion weightedDelta = weight >= 0.9999f
                    ? deltaWorldRot
                    : Quaternion.Slerp(Quaternion.identity, deltaWorldRot, weight);
                _targetBone.rotation = weightedDelta * _targetBone.rotation;
                _lastRotationContributionWorld = weightedDelta;
                _hasLastRotationContribution = true;
            }
            else
            {
                _lastRotationContributionWorld = Quaternion.identity;
                _hasLastRotationContribution = false;
            }

            if (_scale)
            {
                Vector3 setupWorldScale = LocalToWorldScale(_dummy.parent, _dummySetupLocalScale);
                Vector3 currentWorldScale = _dummy.lossyScale;
                Vector3 deltaWorldScale = DivideScale(currentWorldScale, setupWorldScale);
                Vector3 weightedDeltaScale = Vector3.Lerp(Vector3.one, deltaWorldScale, weight);
                Vector3 targetWorldScale = Vector3.Scale(_targetBone.lossyScale, weightedDeltaScale);
                _targetBone.localScale = WorldToLocalScale(_targetBone.parent, targetWorldScale);
                _lastScaleContributionWorld = weightedDeltaScale;
                _hasLastScaleContribution = true;
            }
            else
            {
                _lastScaleContributionWorld = Vector3.one;
                _hasLastScaleContribution = false;
            }
        }

        void CacheDummySetupPose()
        {
            if (_dummy == null)
            {
                _hasDummySetupPose = false;
                return;
            }

            _dummySetupLocalPosition = _dummy.localPosition;
            _dummySetupLocalRotation = _dummy.localRotation;
            _dummySetupLocalScale = _dummy.localScale;
            _hasDummySetupPose = true;
        }

        void CacheTargetSetupPose()
        {
            if (_targetBone == null)
            {
                _hasTargetSetupPose = false;
                return;
            }

            _targetSetupLocalPosition = _targetBone.localPosition;
            _targetSetupLocalRotation = _targetBone.localRotation;
            _targetSetupLocalScale = _targetBone.localScale;
            _hasTargetSetupPose = true;
        }

        void RemoveLastContributionsFromTarget()
        {
            if (_targetBone == null)
            {
                ResetLastContributionState();
                return;
            }

            bool removeScale = CurrentTargetStillContainsLastScaleContribution();
            bool removeRotation = CurrentTargetStillContainsLastRotationContribution();
            bool removePosition = CurrentTargetStillContainsLastPositionContribution();

            if (removeScale)
            {
                Vector3 baseWorldScale = DivideScale(_targetBone.lossyScale, _lastScaleContributionWorld);
                _targetBone.localScale = WorldToLocalScale(_targetBone.parent, baseWorldScale);
            }

            if (removeRotation)
                _targetBone.rotation = Quaternion.Inverse(_lastRotationContributionWorld) * _targetBone.rotation;

            if (removePosition)
                _targetBone.position -= _lastPositionContributionWorld;

            ResetLastContributionState();
        }

        void ResetLastContributionState()
        {
            _lastPositionContributionWorld = Vector3.zero;
            _lastRotationContributionWorld = Quaternion.identity;
            _lastScaleContributionWorld = Vector3.one;
            _hasLastPositionContribution = false;
            _hasLastRotationContribution = false;
            _hasLastScaleContribution = false;
            _lastEvaluatedTargetLocalPosition = Vector3.zero;
            _lastEvaluatedTargetLocalRotation = Quaternion.identity;
            _lastEvaluatedTargetLocalScale = Vector3.one;
            _hasLastEvaluatedTargetLocalPose = false;
        }

        void ClearLastContributions(bool restoreTarget)
        {
            if (restoreTarget)
                RemoveLastContributionsFromTarget();
            else
                ResetLastContributionState();
        }

        bool CurrentTargetStillContainsLastContribution()
        {
            return CurrentTargetStillContainsLastPositionContribution() ||
                   CurrentTargetStillContainsLastRotationContribution() ||
                   CurrentTargetStillContainsLastScaleContribution();
        }

        bool CurrentTargetStillContainsLastPositionContribution()
        {
            if (_targetBone == null || !_hasLastEvaluatedTargetLocalPose)
                return false;

            if (!_hasLastPositionContribution)
                return false;

            return (_targetBone.localPosition - _lastEvaluatedTargetLocalPosition).sqrMagnitude <=
                   TargetLocalPosePositionEpsilon * TargetLocalPosePositionEpsilon;
        }

        bool CurrentTargetStillContainsLastRotationContribution()
        {
            if (_targetBone == null || !_hasLastEvaluatedTargetLocalPose)
                return false;

            if (!_hasLastRotationContribution)
                return false;

            return Quaternion.Angle(_targetBone.localRotation, _lastEvaluatedTargetLocalRotation) <= TargetLocalPoseRotationEpsilon;
        }

        bool CurrentTargetStillContainsLastScaleContribution()
        {
            if (_targetBone == null || !_hasLastEvaluatedTargetLocalPose)
                return false;

            if (!_hasLastScaleContribution)
                return false;

            return (_targetBone.localScale - _lastEvaluatedTargetLocalScale).sqrMagnitude <=
                   TargetLocalPoseScaleEpsilon * TargetLocalPoseScaleEpsilon;
        }

        void CacheCurrentTargetLocalPose()
        {
            if (_targetBone == null)
            {
                _lastEvaluatedTargetLocalPosition = Vector3.zero;
                _lastEvaluatedTargetLocalRotation = Quaternion.identity;
                _lastEvaluatedTargetLocalScale = Vector3.one;
                _hasLastEvaluatedTargetLocalPose = false;
                return;
            }

            _lastEvaluatedTargetLocalPosition = _targetBone.localPosition;
            _lastEvaluatedTargetLocalRotation = _targetBone.localRotation;
            _lastEvaluatedTargetLocalScale = _targetBone.localScale;
            _hasLastEvaluatedTargetLocalPose = true;
        }

        static void CacheDescendantsWorldPose(Transform targetBone, List<PreservedDescendantWorldPose> buffer)
        {
            buffer.Clear();
            if (targetBone == null)
                return;

            CacheDescendantsWorldPoseRecursive(targetBone, buffer);
        }

        static void CacheDescendantsWorldPoseRecursive(Transform parent, List<PreservedDescendantWorldPose> buffer)
        {
            if (parent == null)
                return;

            int childCount = parent.childCount;
            for (int i = 0; i < childCount; i++)
            {
                Transform child = parent.GetChild(i);
                if (child == null)
                    continue;

                buffer.Add(new PreservedDescendantWorldPose
                {
                    transform = child,
                    worldPosition = child.position,
                    worldRotation = child.rotation,
                    worldScale = child.lossyScale
                });

                CacheDescendantsWorldPoseRecursive(child, buffer);
            }
        }

        void RestoreDescendantsWorldPose(Transform targetBone, List<PreservedDescendantWorldPose> buffer)
        {
            for (int i = 0; i < buffer.Count; i++)
            {
                PreservedDescendantWorldPose cached = buffer[i];
                Transform restored = cached.transform;
                if (restored == null)
                    continue;
                if (targetBone != null && !restored.IsChildOf(targetBone))
                    continue;

                restored.localScale = WorldToLocalScale(restored.parent, cached.worldScale);
                restored.SetPositionAndRotation(cached.worldPosition, cached.worldRotation);
#if UNITY_EDITOR
                RegisterPreviewTransformPropertiesIfNeeded(restored);
#endif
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

        static Vector3 LocalToWorldScale(Transform parent, Vector3 localScale)
        {
            if (parent == null)
                return localScale;

            return Vector3.Scale(parent.lossyScale, localScale);
        }

        static Vector3 DivideScale(Vector3 value, Vector3 divisor)
        {
            return new Vector3(
                SafeDivide(value.x, divisor.x),
                SafeDivide(value.y, divisor.y),
                SafeDivide(value.z, divisor.z)
            );
        }

        static Vector3 TransformPointFromLocal(Transform parent, Vector3 localPoint)
        {
            return parent != null ? parent.TransformPoint(localPoint) : localPoint;
        }

        static Quaternion TransformRotationFromLocal(Transform parent, Quaternion localRotation)
        {
            return parent != null ? parent.rotation * localRotation : localRotation;
        }

        static float SafeDivide(float value, float divisor)
        {
            return Mathf.Abs(divisor) > 1e-6f ? value / divisor : value;
        }

#if UNITY_EDITOR
        void RegisterPreviewTransformPropertiesIfNeeded(Transform target)
        {
            if (target == null)
                return;
            if (Application.isPlaying || !AnimationMode.InAnimationMode())
                return;

            Transform root = ResolveAnimatedRootForPreview(target);
            if (root == null)
                return;

            string path = AnimationUtility.CalculateTransformPath(target, root);
            if (string.IsNullOrEmpty(path))
                return;

            Vector3 lp = target.localPosition;
            RegisterPreviewFloat(path, target, "m_LocalPosition.x", lp.x);
            RegisterPreviewFloat(path, target, "m_LocalPosition.y", lp.y);
            RegisterPreviewFloat(path, target, "m_LocalPosition.z", lp.z);

            Quaternion lr = target.localRotation;
            RegisterPreviewFloat(path, target, "m_LocalRotation.x", lr.x);
            RegisterPreviewFloat(path, target, "m_LocalRotation.y", lr.y);
            RegisterPreviewFloat(path, target, "m_LocalRotation.z", lr.z);
            RegisterPreviewFloat(path, target, "m_LocalRotation.w", lr.w);

            Vector3 ls = target.localScale;
            RegisterPreviewFloat(path, target, "m_LocalScale.x", ls.x);
            RegisterPreviewFloat(path, target, "m_LocalScale.y", ls.y);
            RegisterPreviewFloat(path, target, "m_LocalScale.z", ls.z);
        }

        Transform ResolveAnimatedRootForPreview(Transform subject)
        {
            if (_animatorRoot != null && subject != null && subject.IsChildOf(_animatorRoot))
                return _animatorRoot;

            var animator = subject != null ? subject.GetComponentInParent<Animator>() : null;
            if (animator != null)
                return animator.transform;

            var animation = subject != null ? subject.GetComponentInParent<Animation>() : null;
            if (animation != null)
                return animation.transform;

            return subject != null ? subject.root : null;
        }

        static void RegisterPreviewFloat(string path, Transform target, string propertyName, float value)
        {
            var modification = new PropertyModification
            {
                target = target,
                propertyPath = propertyName,
                value = value.ToString(CultureInfo.InvariantCulture),
                objectReference = null
            };

            EditorCurveBinding binding = EditorCurveBinding.FloatCurve(path, typeof(Transform), propertyName);
            AnimationMode.AddPropertyModification(binding, modification, false);
        }
#endif
    }
}
