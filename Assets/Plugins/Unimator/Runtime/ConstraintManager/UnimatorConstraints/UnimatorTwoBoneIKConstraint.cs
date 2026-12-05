using UnityEngine;
using UnityEngine.Serialization;

namespace Unimator.ConstraintManaher
{
    [AddComponentMenu("Unimator/Constraints/Two Bone IK")]
    public sealed class UnimatorTwoBoneIKConstraint : UnimatorConstraint, IUnimatorConstraintSnap
    {
        const float DistanceEpsilon = 1e-6f;
        const float VectorEpsilon = 1e-8f;
        const float RotationEpsilon = 1e-12f;
        const float FullyWeightedThreshold = 0.9999f;
        const float ChainLengthPadding = 1e-4f;
        const float StablePoleProjectionSqr = 1e-6f;
        const float PinnedEffectorPositionSqrEpsilon = 1e-10f;
        const float PinnedEffectorRotationAngleEpsilon = 0.01f;

        public enum PoleAxis
        {
            Up,
            Right,
            Forward
        }

        [Header("IK Chain")]
        [FormerlySerializedAs("_root")]
        [SerializeField] private Transform _firstBone;

        [FormerlySerializedAs("_mid")]
        [SerializeField] private Transform _secondBone;

        [FormerlySerializedAs("_tip")]
        [SerializeField] private Transform _tipBone;

        [Header("Effector")]
        [FormerlySerializedAs("_target")]
        [SerializeField] private Transform _effector;
        [Header("Solver")]
        [SerializeField, Range(0f, 1f)] private float _softIK;

        [Header("Gizmo")]
        [SerializeField] private bool _drawGizmo = true;
        [SerializeField, Min(0.0001f)] private float _gizmoSize = 0.03f;
        [SerializeField, Min(0.0001f)] private float _gizmoSizeX = 0.03f;
        [SerializeField, Min(0.0001f)] private float _gizmoSizeY = 0.03f;
        [SerializeField, Range(0.02f, 1f)] private float _gizmoRingWidth = 0.2f;
        [SerializeField, Range(4, 128)] private int _gizmoDetails = 8;
        [SerializeField] private Vector3 _gizmoRotationEuler = Vector3.zero;
        [SerializeField] private Color _gizmoEffectorColor = new Color(0.2f, 0.8f, 1f, 1f);
        [SerializeField] private bool _drawPoleVector = true;
        [SerializeField, Min(0.0001f)] private float _poleGizmoSize = 0.03f;
        [SerializeField] private PoleAxis _poleAxis = PoleAxis.Forward;
        [SerializeField, Min(0.01f)] private float _poleVectorLength = 1f;
        [SerializeField] private bool _positiveBend = true;
        [SerializeField] private bool _useCustomPoleVector;
        [SerializeField] private Vector3 _customPoleVector = Vector3.up;
        [SerializeField] private bool _usePoleLookAtBone;
        [SerializeField] private Transform _poleLookAtBone;
        [SerializeField] private bool _poleDrivesKneePosition;
        [SerializeField] private bool _alwaysSwitchToLocalWhenRotate;
        [SerializeField, InspectorName("2D Mode")] private bool _twoDMode;
        [SerializeField] private bool _effectorDrivesTipBoneRotation = true;
        [SerializeField] private bool _poleFollowsEffectorRotation = false;
        [SerializeField] private bool _poleFollowsEffectorHorizontalRotation = true;
        [SerializeField, HideInInspector] private bool _hasPoleAxisReference;
        [SerializeField, HideInInspector] private Vector3 _poleAxisReferenceWorld = Vector3.up;
        [SerializeField, HideInInspector] private Vector3 _poleAxisReferenceParentLocal = Vector3.up;
        [SerializeField, HideInInspector] private bool _poleAxisReferenceUsesParentSpace;
        [SerializeField, HideInInspector] private bool _hasCachedPole;
        [SerializeField, HideInInspector] private Vector3 _cachedPoleWorld;
        [SerializeField, HideInInspector] private Vector3 _effectorToTipPositionOffsetLocal = Vector3.zero;
        [SerializeField, HideInInspector] private Quaternion _effectorToTipRotOffset = Quaternion.identity;
        [SerializeField, HideInInspector] private bool _hasSetupPose;
        [SerializeField, HideInInspector] private Vector3 _effectorLocalPos;
        [SerializeField, HideInInspector] private Quaternion _effectorLocalRot = Quaternion.identity;
        [SerializeField, HideInInspector] private Vector3 _firstLocalPos;
        [SerializeField, HideInInspector] private Quaternion _firstLocalRot = Quaternion.identity;
        [SerializeField, HideInInspector] private Vector3 _secondLocalPos;
        [SerializeField, HideInInspector] private Quaternion _secondLocalRot = Quaternion.identity;
        [SerializeField, HideInInspector] private Vector3 _tipLocalPos;
        [SerializeField, HideInInspector] private Quaternion _tipLocalRot = Quaternion.identity;
        [SerializeField, HideInInspector] private bool _hasWeightBasePose;
        [SerializeField, HideInInspector] private Vector3 _weightBaseFirstLocalPos;
        [SerializeField, HideInInspector] private Quaternion _weightBaseFirstLocalRot = Quaternion.identity;
        [SerializeField, HideInInspector] private Vector3 _weightBaseSecondLocalPos;
        [SerializeField, HideInInspector] private Quaternion _weightBaseSecondLocalRot = Quaternion.identity;
        [SerializeField, HideInInspector] private Vector3 _weightBaseTipLocalPos;
        [SerializeField, HideInInspector] private Quaternion _weightBaseTipLocalRot = Quaternion.identity;
        [SerializeField, HideInInspector] private UnimatorMultiReferentialConstraint _multiReferentialConstraint;
        [System.NonSerialized] private bool _hasPinnedEffectorWorldPose;
        [System.NonSerialized] private Vector3 _pinnedEffectorWorldPos;
        [System.NonSerialized] private Quaternion _pinnedEffectorWorldRot = Quaternion.identity;
        [System.NonSerialized] private bool _pipelineContextValid;
        [System.NonSerialized] private Vector3 _pipelineDesiredEffectorPos;
        [System.NonSerialized] private Quaternion _pipelineDesiredEffectorRot = Quaternion.identity;
#if UNITY_EDITOR
        [System.NonSerialized] private bool _hasAnimationModeEditPose;
        [System.NonSerialized] private Vector3 _animationModeEffectorLocalPos;
        [System.NonSerialized] private Quaternion _animationModeEffectorLocalRot = Quaternion.identity;
        [System.NonSerialized] private Vector3 _animationModeFirstLocalPos;
        [System.NonSerialized] private Quaternion _animationModeFirstLocalRot = Quaternion.identity;
        [System.NonSerialized] private Vector3 _animationModeSecondLocalPos;
        [System.NonSerialized] private Quaternion _animationModeSecondLocalRot = Quaternion.identity;
        [System.NonSerialized] private Vector3 _animationModeTipLocalPos;
        [System.NonSerialized] private Quaternion _animationModeTipLocalRot = Quaternion.identity;
        [System.NonSerialized] private bool _animationModeHasPoleAxisReference;
        [System.NonSerialized] private Vector3 _animationModePoleAxisReferenceWorld = Vector3.up;
        [System.NonSerialized] private Vector3 _animationModePoleAxisReferenceParentLocal = Vector3.up;
        [System.NonSerialized] private bool _animationModePoleAxisReferenceUsesParentSpace;
        [System.NonSerialized] private bool _animationModeHasCachedPole;
        [System.NonSerialized] private Vector3 _animationModeCachedPoleWorld;
        [System.NonSerialized] private bool _wasInAnimationMode;
#else
        [System.NonSerialized] private Vector3 _animationModeEffectorLocalPos;
        [System.NonSerialized] private Quaternion _animationModeEffectorLocalRot = Quaternion.identity;
        [System.NonSerialized] private Vector3 _animationModeFirstLocalPos;
        [System.NonSerialized] private Quaternion _animationModeFirstLocalRot = Quaternion.identity;
        [System.NonSerialized] private Vector3 _animationModeSecondLocalPos;
        [System.NonSerialized] private Quaternion _animationModeSecondLocalRot = Quaternion.identity;
        [System.NonSerialized] private Vector3 _animationModeTipLocalPos;
        [System.NonSerialized] private Quaternion _animationModeTipLocalRot = Quaternion.identity;
#endif

        public Vector3 EffectorToTipPositionOffsetLocal => _effectorToTipPositionOffsetLocal;
        public Quaternion EffectorToTipRotOffset => _effectorToTipRotOffset;

        public void SetEffectorToTipOffset(Vector3 positionOffsetLocal, Quaternion rotationOffsetLocal)
        {
            _effectorToTipPositionOffsetLocal = positionOffsetLocal;
            _effectorToTipRotOffset = rotationOffsetLocal;
        }

        public Transform FirstBone
        {
            get => _firstBone;
            set
            {
                if (_firstBone == value)
                    return;
                _firstBone = value;
                ClearAnimationModeEditPose();
                InvalidatePoleState(resetReference: true, recaptureReference: true);
            }
        }

        public Transform SecondBone
        {
            get => _secondBone;
            set
            {
                if (_secondBone == value)
                    return;
                _secondBone = value;
                ClearAnimationModeEditPose();
            }
        }

        public Transform TipBone
        {
            get => _tipBone;
            set
            {
                if (_tipBone == value)
                    return;
                _tipBone = value;
                ClearAnimationModeEditPose();
            }
        }

        public Transform Effector
        {
            get => _effector;
            set
            {
                if (_effector == value)
                    return;
                _effector = value;
                ClearAnimationModeEditPose();
                InvalidatePoleState(resetReference: true, recaptureReference: true);
            }
        }

        public float SoftIK
        {
            get => _softIK;
            set => _softIK = Mathf.Clamp01(value);
        }

        public UnimatorMultiReferentialConstraint MultiReferentialConstraint
        {
            get => _multiReferentialConstraint;
            set => _multiReferentialConstraint = value;
        }

        public bool DrawGizmo
        {
            get => _drawGizmo;
            set => _drawGizmo = value;
        }

        public float GizmoSize
        {
            get => Mathf.Max(GetSanitizedGizmoSize(_gizmoSizeX), GetSanitizedGizmoSize(_gizmoSizeY));
            set
            {
                float safeValue = GetSanitizedGizmoSize(value);
                _gizmoSize = safeValue;
                _gizmoSizeX = safeValue;
                _gizmoSizeY = safeValue;
            }
        }

        public float GizmoSizeX
        {
            get => GetSanitizedGizmoSize(_gizmoSizeX);
            set
            {
                _gizmoSizeX = GetSanitizedGizmoSize(value);
                _gizmoSize = Mathf.Max(_gizmoSizeX, _gizmoSizeY);
            }
        }

        public float GizmoSizeY
        {
            get => GetSanitizedGizmoSize(_gizmoSizeY);
            set
            {
                _gizmoSizeY = GetSanitizedGizmoSize(value);
                _gizmoSize = Mathf.Max(_gizmoSizeX, _gizmoSizeY);
            }
        }

        public float GizmoRingWidth
        {
            get => _gizmoRingWidth;
            set => _gizmoRingWidth = Mathf.Clamp(value, 0.02f, 1f);
        }

        public int GizmoDetails
        {
            get => _gizmoDetails;
            set => _gizmoDetails = Mathf.Clamp(value, 4, 128);
        }

        public Vector3 GizmoRotationEuler
        {
            get => _gizmoRotationEuler;
            set => _gizmoRotationEuler = value;
        }

        public Color GizmoEffectorColor
        {
            get => _gizmoEffectorColor;
            set => _gizmoEffectorColor = value;
        }

        public Color GizmoChainColor => _gizmoEffectorColor;

        public Color GizmoLinkColor => _gizmoEffectorColor;

        public bool DrawPoleVector
        {
            get => _drawPoleVector;
            set => _drawPoleVector = value;
        }

        public float PoleGizmoSize
        {
            get => GetSanitizedGizmoSize(_poleGizmoSize);
            set => _poleGizmoSize = GetSanitizedGizmoSize(value);
        }

        public PoleAxis PoleVectorAxis
        {
            get => _poleAxis;
            set
            {
                if (_poleAxis == value)
                    return;
                _poleAxis = value;
                InvalidatePoleState(resetReference: false, recaptureReference: true);
            }
        }

        public float PoleVectorLength
        {
            get => _poleVectorLength;
            set => _poleVectorLength = Mathf.Max(0.01f, value);
        }

        public Color GizmoPoleColor => _gizmoEffectorColor;

        public bool PositiveBend
        {
            get => _positiveBend;
            set => _positiveBend = value;
        }

        public bool UseCustomPoleVector
        {
            get => _useCustomPoleVector;
            set
            {
                if (_useCustomPoleVector == value)
                    return;
                _useCustomPoleVector = value;
                InvalidatePoleState(resetReference: false, recaptureReference: true);
            }
        }

        public Vector3 CustomPoleVector
        {
            get => _customPoleVector;
            set
            {
                if (_customPoleVector == value)
                    return;
                _customPoleVector = value;
                InvalidatePoleState(resetReference: false, recaptureReference: true);
            }
        }

        public bool UsePoleLookAtBone
        {
            get => _usePoleLookAtBone;
            set
            {
                if (_usePoleLookAtBone == value)
                    return;
                _usePoleLookAtBone = value;
                InvalidatePoleState(resetReference: false, recaptureReference: false);
            }
        }

        public Transform PoleLookAtBone
        {
            get => _poleLookAtBone;
            set
            {
                if (_poleLookAtBone == value)
                    return;
                _poleLookAtBone = value;
                ClearAnimationModeEditPose();
                InvalidatePoleState(resetReference: false, recaptureReference: false);
            }
        }

        public bool PoleDrivesKneePosition
        {
            get => _poleDrivesKneePosition;
            set => _poleDrivesKneePosition = value;
        }

        public bool AlwaysSwitchToLocalWhenRotate
        {
            get => _alwaysSwitchToLocalWhenRotate;
            set => _alwaysSwitchToLocalWhenRotate = value;
        }

        public bool TwoDMode
        {
            get => _twoDMode;
            set => _twoDMode = value;
        }

        public bool EffectorDrivesTipBoneRotation
        {
            get => _effectorDrivesTipBoneRotation;
            set => _effectorDrivesTipBoneRotation = value;
        }

        public bool EffectiveTwoDMode => IsTwoDModeActive();
        public bool TwoDModeAutoByScene => !_twoDMode && IsSceneViewIn2DMode();

        public bool PoleFollowsEffectorRotation
        {
            get => _poleFollowsEffectorRotation;
            set
            {
                if (_poleFollowsEffectorRotation == value)
                    return;
                _poleFollowsEffectorRotation = value;
                InvalidatePoleState(resetReference: false, recaptureReference: true);
            }
        }

        public bool PoleFollowsEffectorHorizontalRotation
        {
            get => _poleFollowsEffectorHorizontalRotation;
            set
            {
                if (_poleFollowsEffectorHorizontalRotation == value)
                    return;
                _poleFollowsEffectorHorizontalRotation = value;
                InvalidatePoleState(resetReference: false, recaptureReference: false);
            }
        }

        public Vector3 GetPoleAxisWorldForGizmo()
        {
            if (_usePoleLookAtBone && _poleLookAtBone != null && _firstBone != null && _effector != null)
            {
                Vector3 dir = _effector.position - _firstBone.position;
                if (dir.sqrMagnitude > VectorEpsilon)
                {
                    dir.Normalize();
                    if (TryGetPoleDirectionFromLookAtBone(dir, _firstBone.position, out Vector3 pole))
                        return pole;

                    // Fallback to projected local axis of pole bone so gizmo matches solver plane.
                    Vector3 axis = GetPoleAxisFromTransform(_poleLookAtBone);
                    Vector3 projected = Vector3.ProjectOnPlane(axis, dir);
                    if (projected.sqrMagnitude > VectorEpsilon)
                        return projected.normalized;
                }
            }

            return ResolvePoleControlAxis(true);
        }

        public bool TryGetEffectorGizmo(out Vector3 center, out Quaternion rotation, out Vector2 halfSize, out float halfWidth, out int corners)
        {
            center = _effector != null ? _effector.position : transform.position;
            rotation = ResolveEffectorGizmoRotation();
            halfSize = new Vector2(GetSanitizedGizmoSize(_gizmoSizeX), GetSanitizedGizmoSize(_gizmoSizeY));
            float widthBase = Mathf.Max(0.0001f, Mathf.Min(halfSize.x, halfSize.y));
            halfWidth = Mathf.Min(widthBase * 0.98f, widthBase * _gizmoRingWidth * 0.5f);
            corners = Mathf.Clamp(_gizmoDetails, 4, 128);
            return _effector != null;
        }

        public bool TryGetEffectorRing(out Vector3 center, out Vector3 normal, out float radius, out float halfWidth)
        {
            if (!TryGetEffectorGizmo(out center, out Quaternion rotation, out Vector2 halfSize, out halfWidth, out _))
            {
                normal = Vector3.forward;
                radius = GetSanitizedGizmoSize(_gizmoSize);
                return false;
            }

            normal = rotation * Vector3.forward;
            radius = Mathf.Max(halfSize.x, halfSize.y);
            return true;
        }

        void Reset()
        {
            _tipBone = transform;
            _drawGizmo = true;
            _gizmoSize = 0.03f;
            _gizmoSizeX = 0.03f;
            _gizmoSizeY = 0.03f;
            _poleGizmoSize = 0.03f;
            _gizmoRingWidth = 0.2f;
            _gizmoDetails = 8;
            _gizmoRotationEuler = Vector3.zero;
            _gizmoEffectorColor = new Color(0.2f, 0.8f, 1f, 1f);
        }

        void OnEnable()
        {
#if UNITY_EDITOR
            _wasInAnimationMode = IsInEditorAnimationMode();
            if (!_wasInAnimationMode)
                ClearAnimationModeEditPose();
#endif
        }

        protected override void Update()
        {
            base.Update();

#if UNITY_EDITOR
            HandleAnimationModeLifecycle();
#endif
        }

        void OnDisable()
        {
#if UNITY_EDITOR
            if (Application.isPlaying || UnityEditor.Undo.isProcessing)
                return;

            if (!IsInEditorAnimationMode())
                EndAnimationModeSession();
#endif
        }

        public void Snap()
        {
            if (_effector == null) return;
            if (_tipBone == null && _secondBone != null && _secondBone.childCount > 0)
                _tipBone = _secondBone.GetChild(0);
            if (_tipBone == null) return;

            bool hasMatchedPole = TryGetCurrentBendPoleControlDirection(out Vector3 matchedPoleDirection);
            Vector3 matchedPolePosition = Vector3.zero;
            if (hasMatchedPole)
                matchedPolePosition = GetCurrentPoleLookAtPosition(matchedPoleDirection);

#if UNITY_EDITOR
            if (!Application.isPlaying)
            {
                var undoTargets = new System.Collections.Generic.List<Object>(5) { _effector };
                if (_firstBone != null) undoTargets.Add(_firstBone);
                if (_secondBone != null) undoTargets.Add(_secondBone);
                if (_tipBone != null) undoTargets.Add(_tipBone);
                if (_usePoleLookAtBone && _poleLookAtBone != null) undoTargets.Add(_poleLookAtBone);
                UnityEditor.Undo.RecordObjects(undoTargets.ToArray(), "Two Bone IK Match");
            }
#endif

            _effector.position = _tipBone.position;
            if (_usePoleLookAtBone && _poleLookAtBone != null && hasMatchedPole)
                _poleLookAtBone.position = matchedPolePosition;

            _effectorToTipPositionOffsetLocal = Vector3.zero;
            _effectorToTipRotOffset = Quaternion.Inverse(_effector.rotation) * _tipBone.rotation;

            CaptureSetupPoseFromCurrent();

            _hasWeightBasePose = false;
            CapturePoleAxisReferenceFromCurrentBend();
            if (_multiReferentialConstraint != null)
                _multiReferentialConstraint.Snap();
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
            if (_firstBone != null)
            {
                _firstBone.localPosition = _firstLocalPos;
                _firstBone.localRotation = _firstLocalRot;
            }
            if (_secondBone != null)
            {
                _secondBone.localPosition = _secondLocalPos;
                _secondBone.localRotation = _secondLocalRot;
            }
            if (_tipBone != null)
            {
                _tipBone.localPosition = _tipLocalPos;
                _tipBone.localRotation = _tipLocalRot;
            }

            ClearPreviewTransientState();
            InvalidatePoleState(resetReference: true, recaptureReference: true);
            if (_multiReferentialConstraint != null)
                _multiReferentialConstraint.ResetToSetupPose();
        }

        public void ResetChainToSetupPose()
        {
            if (!_hasSetupPose)
                return;

            ApplyChainLocalPose(
                _firstLocalPos,
                _firstLocalRot,
                _secondLocalPos,
                _secondLocalRot,
                _tipLocalPos,
                _tipLocalRot);

            ClearPreviewTransientState();
        }

        public void ResetChainToSetupPosePreservingDrivenWorldPose()
        {
            #if UNITY_EDITOR
            EnsureAnimationModeEditPoseCaptured();
            #endif

            if (!TryGetAnimationModeBaseChainPose(
                    out Vector3 firstLocalPos,
                    out Quaternion firstLocalRot,
                    out Vector3 secondLocalPos,
                    out Quaternion secondLocalRot,
                    out Vector3 tipLocalPos,
                    out Quaternion tipLocalRot))
            {
                return;
            }

            Vector3 desiredEffectorPos = Vector3.zero;
            Quaternion desiredEffectorRot = Quaternion.identity;
            bool keepEffectorWorldPose = _effector != null && IsEffectorChildOfChain();
            if (keepEffectorWorldPose)
            {
                desiredEffectorPos = _effector.position;
                desiredEffectorRot = _effector.rotation;
            }

            CapturePoleBoneWorldPoseIfNeeded(out bool keepPoleBoneWorldPose, out Vector3 desiredPoleBonePos, out Quaternion desiredPoleBoneRot);

            ApplyChainLocalPose(
                firstLocalPos,
                firstLocalRot,
                secondLocalPos,
                secondLocalRot,
                tipLocalPos,
                tipLocalRot);
            ClearPreviewTransientState();

            if (keepEffectorWorldPose && _effector != null)
                _effector.SetPositionAndRotation(desiredEffectorPos, desiredEffectorRot);

            if (keepPoleBoneWorldPose && _poleLookAtBone != null)
                _poleLookAtBone.SetPositionAndRotation(desiredPoleBonePos, desiredPoleBoneRot);
        }

#if UNITY_EDITOR
        public void ResetChainToAnimationModeBasePoseForSampling()
        {
            if (Application.isPlaying)
                return;
            if (!IsInEditorAnimationMode())
                return;

            EnsureAnimationModeEditPoseCaptured();

            if (!TryGetAnimationModeBaseChainPose(
                    out Vector3 firstLocalPos,
                    out Quaternion firstLocalRot,
                    out Vector3 secondLocalPos,
                    out Quaternion secondLocalRot,
                    out Vector3 tipLocalPos,
                    out Quaternion tipLocalRot))
            {
                return;
            }

            ApplyChainLocalPose(
                firstLocalPos,
                firstLocalRot,
                secondLocalPos,
                secondLocalRot,
                tipLocalPos,
                tipLocalRot);
            ClearPreviewTransientState();
        }
#endif

        public void ClearPreviewTransientState()
        {
            _hasWeightBasePose = false;
            _hasPinnedEffectorWorldPose = false;
            _pipelineContextValid = false;
        }

        private void ApplyChainLocalPose(
            Vector3 firstLocalPos,
            Quaternion firstLocalRot,
            Vector3 secondLocalPos,
            Quaternion secondLocalRot,
            Vector3 tipLocalPos,
            Quaternion tipLocalRot)
        {
            if (_firstBone != null)
            {
                _firstBone.localPosition = firstLocalPos;
                _firstBone.localRotation = firstLocalRot;
            }

            if (_secondBone != null)
            {
                _secondBone.localPosition = secondLocalPos;
                _secondBone.localRotation = secondLocalRot;
            }

            if (_tipBone != null)
            {
                _tipBone.localPosition = tipLocalPos;
                _tipBone.localRotation = tipLocalRot;
            }
        }

        private bool TryGetAnimationModeBaseChainPose(
            out Vector3 firstLocalPos,
            out Quaternion firstLocalRot,
            out Vector3 secondLocalPos,
            out Quaternion secondLocalRot,
            out Vector3 tipLocalPos,
            out Quaternion tipLocalRot)
        {
            if (UseAnimationModeEditPose())
            {
                firstLocalPos = _animationModeFirstLocalPos;
                firstLocalRot = _animationModeFirstLocalRot;
                secondLocalPos = _animationModeSecondLocalPos;
                secondLocalRot = _animationModeSecondLocalRot;
                tipLocalPos = _animationModeTipLocalPos;
                tipLocalRot = _animationModeTipLocalRot;
                return true;
            }

            if (_hasSetupPose)
            {
                firstLocalPos = _firstLocalPos;
                firstLocalRot = _firstLocalRot;
                secondLocalPos = _secondLocalPos;
                secondLocalRot = _secondLocalRot;
                tipLocalPos = _tipLocalPos;
                tipLocalRot = _tipLocalRot;
                return true;
            }

            firstLocalPos = Vector3.zero;
            firstLocalRot = Quaternion.identity;
            secondLocalPos = Vector3.zero;
            secondLocalRot = Quaternion.identity;
            tipLocalPos = Vector3.zero;
            tipLocalRot = Quaternion.identity;
            return false;
        }

        private bool EnsureValidChain()
        {
            if (_firstBone == null || _secondBone == null || _effector == null)
                return false;

            if (_tipBone == null && _secondBone.childCount > 0)
                _tipBone = _secondBone.GetChild(0);
            return _tipBone != null;
        }

        private bool HasEvaluationBasePose()
        {
            return UseAnimationModeEditPose() || _hasSetupPose;
        }

        private Quaternion GetEvaluationEffectorLocalRot()
        {
            return UseAnimationModeEditPose() ? _animationModeEffectorLocalRot : _effectorLocalRot;
        }

        private Vector3 GetEvaluationSecondLocalPos()
        {
            return UseAnimationModeEditPose() ? _animationModeSecondLocalPos : _secondLocalPos;
        }

        private Vector3 GetEvaluationTipLocalPos()
        {
            return UseAnimationModeEditPose() ? _animationModeTipLocalPos : _tipLocalPos;
        }

        private static bool IsInEditorAnimationMode()
        {
#if UNITY_EDITOR
            return UnityEditor.AnimationMode.InAnimationMode();
#else
            return false;
#endif
        }

#if UNITY_EDITOR
        public struct AnimationModePreviewStateSnapshot
        {
            bool _hasPoleAxisReference;
            Vector3 _poleAxisReferenceWorld;
            Vector3 _poleAxisReferenceParentLocal;
            bool _poleAxisReferenceUsesParentSpace;
            bool _hasCachedPole;
            Vector3 _cachedPoleWorld;
            bool _hasSetupPose;
            Vector3 _effectorLocalPos;
            Quaternion _effectorLocalRot;
            Vector3 _firstLocalPos;
            Quaternion _firstLocalRot;
            Vector3 _secondLocalPos;
            Quaternion _secondLocalRot;
            Vector3 _tipLocalPos;
            Quaternion _tipLocalRot;
            bool _hasWeightBasePose;
            Vector3 _weightBaseFirstLocalPos;
            Quaternion _weightBaseFirstLocalRot;
            Vector3 _weightBaseSecondLocalPos;
            Quaternion _weightBaseSecondLocalRot;
            Vector3 _weightBaseTipLocalPos;
            Quaternion _weightBaseTipLocalRot;
            bool _hasPinnedEffectorWorldPose;
            Vector3 _pinnedEffectorWorldPos;
            Quaternion _pinnedEffectorWorldRot;
            bool _pipelineContextValid;
            Vector3 _pipelineDesiredEffectorPos;
            Quaternion _pipelineDesiredEffectorRot;
            bool _hasAnimationModeEditPose;
            Vector3 _animationModeEffectorLocalPos;
            Quaternion _animationModeEffectorLocalRot;
            Vector3 _animationModeFirstLocalPos;
            Quaternion _animationModeFirstLocalRot;
            Vector3 _animationModeSecondLocalPos;
            Quaternion _animationModeSecondLocalRot;
            Vector3 _animationModeTipLocalPos;
            Quaternion _animationModeTipLocalRot;
            bool _animationModeHasPoleAxisReference;
            Vector3 _animationModePoleAxisReferenceWorld;
            Vector3 _animationModePoleAxisReferenceParentLocal;
            bool _animationModePoleAxisReferenceUsesParentSpace;
            bool _animationModeHasCachedPole;
            Vector3 _animationModeCachedPoleWorld;
            bool _wasInAnimationMode;

            internal AnimationModePreviewStateSnapshot(UnimatorTwoBoneIKConstraint source)
            {
                _hasPoleAxisReference = source._hasPoleAxisReference;
                _poleAxisReferenceWorld = source._poleAxisReferenceWorld;
                _poleAxisReferenceParentLocal = source._poleAxisReferenceParentLocal;
                _poleAxisReferenceUsesParentSpace = source._poleAxisReferenceUsesParentSpace;
                _hasCachedPole = source._hasCachedPole;
                _cachedPoleWorld = source._cachedPoleWorld;
                _hasSetupPose = source._hasSetupPose;
                _effectorLocalPos = source._effectorLocalPos;
                _effectorLocalRot = source._effectorLocalRot;
                _firstLocalPos = source._firstLocalPos;
                _firstLocalRot = source._firstLocalRot;
                _secondLocalPos = source._secondLocalPos;
                _secondLocalRot = source._secondLocalRot;
                _tipLocalPos = source._tipLocalPos;
                _tipLocalRot = source._tipLocalRot;
                _hasWeightBasePose = source._hasWeightBasePose;
                _weightBaseFirstLocalPos = source._weightBaseFirstLocalPos;
                _weightBaseFirstLocalRot = source._weightBaseFirstLocalRot;
                _weightBaseSecondLocalPos = source._weightBaseSecondLocalPos;
                _weightBaseSecondLocalRot = source._weightBaseSecondLocalRot;
                _weightBaseTipLocalPos = source._weightBaseTipLocalPos;
                _weightBaseTipLocalRot = source._weightBaseTipLocalRot;
                _hasPinnedEffectorWorldPose = source._hasPinnedEffectorWorldPose;
                _pinnedEffectorWorldPos = source._pinnedEffectorWorldPos;
                _pinnedEffectorWorldRot = source._pinnedEffectorWorldRot;
                _pipelineContextValid = source._pipelineContextValid;
                _pipelineDesiredEffectorPos = source._pipelineDesiredEffectorPos;
                _pipelineDesiredEffectorRot = source._pipelineDesiredEffectorRot;
                _hasAnimationModeEditPose = source._hasAnimationModeEditPose;
                _animationModeEffectorLocalPos = source._animationModeEffectorLocalPos;
                _animationModeEffectorLocalRot = source._animationModeEffectorLocalRot;
                _animationModeFirstLocalPos = source._animationModeFirstLocalPos;
                _animationModeFirstLocalRot = source._animationModeFirstLocalRot;
                _animationModeSecondLocalPos = source._animationModeSecondLocalPos;
                _animationModeSecondLocalRot = source._animationModeSecondLocalRot;
                _animationModeTipLocalPos = source._animationModeTipLocalPos;
                _animationModeTipLocalRot = source._animationModeTipLocalRot;
                _animationModeHasPoleAxisReference = source._animationModeHasPoleAxisReference;
                _animationModePoleAxisReferenceWorld = source._animationModePoleAxisReferenceWorld;
                _animationModePoleAxisReferenceParentLocal = source._animationModePoleAxisReferenceParentLocal;
                _animationModePoleAxisReferenceUsesParentSpace = source._animationModePoleAxisReferenceUsesParentSpace;
                _animationModeHasCachedPole = source._animationModeHasCachedPole;
                _animationModeCachedPoleWorld = source._animationModeCachedPoleWorld;
                _wasInAnimationMode = source._wasInAnimationMode;
            }

            internal void Restore(UnimatorTwoBoneIKConstraint target)
            {
                target._hasPoleAxisReference = _hasPoleAxisReference;
                target._poleAxisReferenceWorld = _poleAxisReferenceWorld;
                target._poleAxisReferenceParentLocal = _poleAxisReferenceParentLocal;
                target._poleAxisReferenceUsesParentSpace = _poleAxisReferenceUsesParentSpace;
                target._hasCachedPole = _hasCachedPole;
                target._cachedPoleWorld = _cachedPoleWorld;
                target._hasSetupPose = _hasSetupPose;
                target._effectorLocalPos = _effectorLocalPos;
                target._effectorLocalRot = _effectorLocalRot;
                target._firstLocalPos = _firstLocalPos;
                target._firstLocalRot = _firstLocalRot;
                target._secondLocalPos = _secondLocalPos;
                target._secondLocalRot = _secondLocalRot;
                target._tipLocalPos = _tipLocalPos;
                target._tipLocalRot = _tipLocalRot;
                target._hasWeightBasePose = _hasWeightBasePose;
                target._weightBaseFirstLocalPos = _weightBaseFirstLocalPos;
                target._weightBaseFirstLocalRot = _weightBaseFirstLocalRot;
                target._weightBaseSecondLocalPos = _weightBaseSecondLocalPos;
                target._weightBaseSecondLocalRot = _weightBaseSecondLocalRot;
                target._weightBaseTipLocalPos = _weightBaseTipLocalPos;
                target._weightBaseTipLocalRot = _weightBaseTipLocalRot;
                target._hasPinnedEffectorWorldPose = _hasPinnedEffectorWorldPose;
                target._pinnedEffectorWorldPos = _pinnedEffectorWorldPos;
                target._pinnedEffectorWorldRot = _pinnedEffectorWorldRot;
                target._pipelineContextValid = _pipelineContextValid;
                target._pipelineDesiredEffectorPos = _pipelineDesiredEffectorPos;
                target._pipelineDesiredEffectorRot = _pipelineDesiredEffectorRot;
                target._hasAnimationModeEditPose = _hasAnimationModeEditPose;
                target._animationModeEffectorLocalPos = _animationModeEffectorLocalPos;
                target._animationModeEffectorLocalRot = _animationModeEffectorLocalRot;
                target._animationModeFirstLocalPos = _animationModeFirstLocalPos;
                target._animationModeFirstLocalRot = _animationModeFirstLocalRot;
                target._animationModeSecondLocalPos = _animationModeSecondLocalPos;
                target._animationModeSecondLocalRot = _animationModeSecondLocalRot;
                target._animationModeTipLocalPos = _animationModeTipLocalPos;
                target._animationModeTipLocalRot = _animationModeTipLocalRot;
                target._animationModeHasPoleAxisReference = _animationModeHasPoleAxisReference;
                target._animationModePoleAxisReferenceWorld = _animationModePoleAxisReferenceWorld;
                target._animationModePoleAxisReferenceParentLocal = _animationModePoleAxisReferenceParentLocal;
                target._animationModePoleAxisReferenceUsesParentSpace = _animationModePoleAxisReferenceUsesParentSpace;
                target._animationModeHasCachedPole = _animationModeHasCachedPole;
                target._animationModeCachedPoleWorld = _animationModeCachedPoleWorld;
                target._wasInAnimationMode = _wasInAnimationMode;
            }
        }

        public AnimationModePreviewStateSnapshot CaptureAnimationModePreviewState()
        {
            return new AnimationModePreviewStateSnapshot(this);
        }

        public void RestoreAnimationModePreviewState(AnimationModePreviewStateSnapshot snapshot)
        {
            snapshot.Restore(this);
        }

        public void BeginAnimationModeSession()
        {
            if (Application.isPlaying)
                return;

            CaptureAnimationModeEditPoseFromCurrent();
        }

        public void RefreshAnimationModeEditPoseFromCurrent()
        {
            if (Application.isPlaying)
                return;
            if (!IsInEditorAnimationMode())
                return;

            CaptureAnimationModeEditPoseFromCurrent();
        }

        public void RefreshAnimationModeDrivenChainPoseFromCurrent()
        {
            if (Application.isPlaying)
                return;
            if (!IsInEditorAnimationMode())
                return;

            if (!_hasAnimationModeEditPose)
            {
                CaptureAnimationModeEditPoseFromCurrent();
                return;
            }

            if (_firstBone != null)
            {
                _animationModeFirstLocalPos = _firstBone.localPosition;
                _animationModeFirstLocalRot = _firstBone.localRotation;
            }

            if (_secondBone != null)
            {
                _animationModeSecondLocalPos = _secondBone.localPosition;
                _animationModeSecondLocalRot = _secondBone.localRotation;
            }

            if (_tipBone != null)
            {
                _animationModeTipLocalPos = _tipBone.localPosition;
                _animationModeTipLocalRot = _tipBone.localRotation;
            }
        }

        public void EndAnimationModeSession()
        {
            if (!_hasAnimationModeEditPose)
            {
                ClearPreviewTransientState();
                return;
            }

            RestoreAnimationModeEditPoseToTransforms();

            _hasPoleAxisReference = _animationModeHasPoleAxisReference;
            _poleAxisReferenceWorld = _animationModePoleAxisReferenceWorld;
            _poleAxisReferenceParentLocal = _animationModePoleAxisReferenceParentLocal;
            _poleAxisReferenceUsesParentSpace = _animationModePoleAxisReferenceUsesParentSpace;
            _hasCachedPole = _animationModeHasCachedPole;
            _cachedPoleWorld = _animationModeCachedPoleWorld;

            ClearPreviewTransientState();
            ClearAnimationModeEditPose();
        }

        private void RestoreAnimationModeEditPoseToTransforms()
        {
            if (!_hasAnimationModeEditPose)
                return;

            if (_effector != null)
            {
                _effector.localPosition = _animationModeEffectorLocalPos;
                _effector.localRotation = _animationModeEffectorLocalRot;
            }

            ApplyChainLocalPose(
                _animationModeFirstLocalPos,
                _animationModeFirstLocalRot,
                _animationModeSecondLocalPos,
                _animationModeSecondLocalRot,
                _animationModeTipLocalPos,
                _animationModeTipLocalRot);
        }

        private bool UseAnimationModeEditPose()
        {
            return !Application.isPlaying && IsInEditorAnimationMode() && _hasAnimationModeEditPose;
        }

        private void EnsureAnimationModeEditPoseCaptured()
        {
            if (Application.isPlaying)
                return;
            if (!IsInEditorAnimationMode())
                return;
            if (_hasAnimationModeEditPose)
                return;

            CaptureAnimationModeEditPoseFromCurrent();
        }

        private void CaptureAnimationModeEditPoseFromCurrent()
        {
            _hasAnimationModeEditPose =
                _effector != null ||
                _firstBone != null ||
                _secondBone != null ||
                _tipBone != null;

            if (!_hasAnimationModeEditPose)
            {
                ClearAnimationModeEditPose();
                return;
            }

            if (_effector != null)
            {
                _animationModeEffectorLocalPos = _effector.localPosition;
                _animationModeEffectorLocalRot = _effector.localRotation;
            }

            if (_firstBone != null)
            {
                _animationModeFirstLocalPos = _firstBone.localPosition;
                _animationModeFirstLocalRot = _firstBone.localRotation;
            }

            if (_secondBone != null)
            {
                _animationModeSecondLocalPos = _secondBone.localPosition;
                _animationModeSecondLocalRot = _secondBone.localRotation;
            }

            if (_tipBone != null)
            {
                _animationModeTipLocalPos = _tipBone.localPosition;
                _animationModeTipLocalRot = _tipBone.localRotation;
            }

            _animationModeHasPoleAxisReference = _hasPoleAxisReference;
            _animationModePoleAxisReferenceWorld = _poleAxisReferenceWorld;
            _animationModePoleAxisReferenceParentLocal = _poleAxisReferenceParentLocal;
            _animationModePoleAxisReferenceUsesParentSpace = _poleAxisReferenceUsesParentSpace;
            _animationModeHasCachedPole = _hasCachedPole;
            _animationModeCachedPoleWorld = _cachedPoleWorld;

            ClearPreviewTransientState();
            InvalidatePoleState(resetReference: true, recaptureReference: true);
        }

        private void HandleAnimationModeLifecycle()
        {
            if (Application.isPlaying || UnityEditor.Undo.isProcessing)
                return;

            bool inAnimationMode = IsInEditorAnimationMode();
            if (!_wasInAnimationMode && inAnimationMode)
            {
                ClearPreviewTransientState();
            }
            else if (_wasInAnimationMode && !inAnimationMode)
            {
                EndAnimationModeSession();
            }

            _wasInAnimationMode = inAnimationMode;
        }

        private void ClearAnimationModeEditPose()
        {
            _hasAnimationModeEditPose = false;
        }
#else
        private void ClearAnimationModeEditPose()
        {
        }

        private bool UseAnimationModeEditPose()
        {
            return false;
        }
#endif

        private void CapturePoleBoneWorldPoseIfNeeded(out bool keepPoleBoneWorldPose, out Vector3 desiredPoleBonePos, out Quaternion desiredPoleBoneRot)
        {
            keepPoleBoneWorldPose = ShouldKeepPoleLookAtBoneWorldPose();
            if (keepPoleBoneWorldPose)
            {
                desiredPoleBonePos = _poleLookAtBone.position;
                desiredPoleBoneRot = _poleLookAtBone.rotation;
                return;
            }

            desiredPoleBonePos = Vector3.zero;
            desiredPoleBoneRot = Quaternion.identity;
        }

        private void RestoreDrivenWorldPoses(Vector3 desiredEffectorPos, Quaternion desiredEffectorRot, bool keepPoleBoneWorldPose, Vector3 desiredPoleBonePos, Quaternion desiredPoleBoneRot)
        {
            // If the effector lives under the chain, bone rotations would move it and create a feedback loop/jitter.
            // Keep effector world pose stable during solve.
            if (IsEffectorChildOfChain())
            {
                _effector.SetPositionAndRotation(desiredEffectorPos, desiredEffectorRot);
                _pinnedEffectorWorldPos = desiredEffectorPos;
                _pinnedEffectorWorldRot = desiredEffectorRot;
                _hasPinnedEffectorWorldPose = true;
            }
            else
            {
                _hasPinnedEffectorWorldPose = false;
            }

            if (keepPoleBoneWorldPose)
                _poleLookAtBone.SetPositionAndRotation(desiredPoleBonePos, desiredPoleBoneRot);
        }

        private bool IsEffectorChildOfChain()
        {
            if (_effector == null || _firstBone == null || _secondBone == null || _tipBone == null)
                return false;

            return _effector.IsChildOf(_firstBone) ||
                _effector.IsChildOf(_secondBone) ||
                _effector.IsChildOf(_tipBone);
        }

        private void ResolveDesiredEffectorPose(out Vector3 desiredEffectorPos, out Quaternion desiredEffectorRot)
        {
            desiredEffectorPos = _effector.position;
            desiredEffectorRot = _effector.rotation;

            if (!IsEffectorChildOfChain())
            {
                _hasPinnedEffectorWorldPose = false;
                return;
            }

            if (_hasPinnedEffectorWorldPose &&
                !IsEffectorBeingManipulated() &&
                IsCurrentEffectorWorldPosePinned(desiredEffectorPos, desiredEffectorRot))
            {
                desiredEffectorPos = _pinnedEffectorWorldPos;
                desiredEffectorRot = _pinnedEffectorWorldRot;
                return;
            }

            _pinnedEffectorWorldPos = desiredEffectorPos;
            _pinnedEffectorWorldRot = desiredEffectorRot;
            _hasPinnedEffectorWorldPose = true;
        }

        private bool IsCurrentEffectorWorldPosePinned(Vector3 currentPos, Quaternion currentRot)
        {
            if (!_hasPinnedEffectorWorldPose)
                return false;

            if ((currentPos - _pinnedEffectorWorldPos).sqrMagnitude > PinnedEffectorPositionSqrEpsilon)
                return false;

            return Quaternion.Angle(currentRot, _pinnedEffectorWorldRot) <= PinnedEffectorRotationAngleEpsilon;
        }

        private bool IsEffectorBeingManipulated()
        {
#if UNITY_EDITOR
            if (Application.isPlaying)
                return false;
            if (_effector == null)
                return false;
            if (!UnityEditor.Selection.Contains(_effector.gameObject))
                return false;
            if (GUIUtility.hotControl == 0)
                return false;

            switch (UnityEditor.Tools.current)
            {
                case UnityEditor.Tool.Move:
                case UnityEditor.Tool.Rotate:
                case UnityEditor.Tool.Scale:
                case UnityEditor.Tool.Transform:
                    return true;
                default:
                    return false;
            }
#else
            return false;
#endif
        }

        protected override void OnEvaluate(float weight)
        {
            if (!TryPrepareEvaluationContext(out Vector3 desiredEffectorPos, out Quaternion desiredEffectorRot))
                return;

            EvaluateWithPreparedContext(weight, desiredEffectorPos, desiredEffectorRot);
        }

        protected override void OnPipelineReadPoseInternal(float weight)
        {
            _pipelineContextValid = TryPrepareEvaluationContext(out _pipelineDesiredEffectorPos, out _pipelineDesiredEffectorRot);
        }

        protected override void OnPipelineSolveInternal(float weight, int iteration, int iterationCount)
        {
            if (iteration != iterationCount - 1)
                return;
            if (!_pipelineContextValid)
                return;

            EvaluateWithPreparedContext(weight, _pipelineDesiredEffectorPos, _pipelineDesiredEffectorRot);
        }

        protected override void OnPipelineWritePoseInternal(float weight)
        {
            _pipelineContextValid = false;
        }

        private bool TryPrepareEvaluationContext(out Vector3 desiredEffectorPos, out Quaternion desiredEffectorRot)
        {
            desiredEffectorPos = Vector3.zero;
            desiredEffectorRot = Quaternion.identity;

            if (!EnsureValidChain())
                return false;

            #if UNITY_EDITOR
            EnsureAnimationModeEditPoseCaptured();
            #endif

            if (!_hasSetupPose && !UseAnimationModeEditPose())
                CaptureSetupPoseFromCurrent();

            ResolveDesiredEffectorPose(out desiredEffectorPos, out desiredEffectorRot);
            return true;
        }

        private void EvaluateWithPreparedContext(float weight, Vector3 desiredEffectorPos, Quaternion desiredEffectorRot)
        {
            if (_poleDrivesKneePosition && _usePoleLookAtBone && _poleLookAtBone != null)
            {
                EvaluatePoleKneeTargetMode(weight, desiredEffectorPos, desiredEffectorRot);
                return;
            }

            // In AnimationWindow preview/record we are resampled from clip each frame.
            // Use direct current-pose blend there to avoid freezing when recording keys.
            if (IsInEditorAnimationMode())
            {
                EvaluateFromCurrentPose(weight, desiredEffectorPos, desiredEffectorRot);
                return;
            }

            CapturePoleBoneWorldPoseIfNeeded(out bool keepPoleBoneWorldPose, out Vector3 desiredPoleBonePos, out Quaternion desiredPoleBoneRot);

            bool useStableBasePose = ShouldUseStableWeightBasePose();
            if (useStableBasePose && !_hasWeightBasePose)
                CaptureWeightBasePose();

            if (useStableBasePose && weight < FullyWeightedThreshold && _hasWeightBasePose)
                ApplyWeightBasePose();

            Vector3 rootPos = _firstBone.position;
            Vector3 midPos = _secondBone.position;
            Vector3 tipPos = _tipBone.position;
            Vector3 targetPos = desiredEffectorPos + desiredEffectorRot * _effectorToTipPositionOffsetLocal;

            float currentA = Vector3.Distance(rootPos, midPos);
            float currentB = Vector3.Distance(midPos, tipPos);
            if (currentA <= DistanceEpsilon || currentB <= DistanceEpsilon) return;

            Vector3 toTarget = targetPos - rootPos;
            float rawDistance = toTarget.magnitude;
            if (rawDistance <= DistanceEpsilon) return;

            float defaultA = GetDefaultSegmentLengthWorld(_firstBone, GetEvaluationSecondLocalPos(), currentA);
            float defaultB = GetDefaultSegmentLengthWorld(_secondBone, GetEvaluationTipLocalPos(), currentB);
            float solveSourceA = ShouldUseSetupLengthsForSolve() ? defaultA : currentA;
            float solveSourceB = ShouldUseSetupLengthsForSolve() ? defaultB : currentB;
            ComputeSoftIkSolveLengths(defaultA, defaultB, solveSourceA, solveSourceB, rawDistance, out float solveA, out float solveB);

            float max = solveA + solveB - ChainLengthPadding;
            float min = Mathf.Abs(solveA - solveB) + ChainLengthPadding;
            float c = Mathf.Clamp(rawDistance, min, max);

            Vector3 dir = toTarget.normalized;

            Vector3 pole;
            float sideSign = 1f;
            if (IsTwoDModeActive())
            {
                if (!TryResolveTwoDPoleDirection(dir, out pole))
                    return;
            }
            else
            {
                // By default pole axis is captured from setup pose and does not follow foot effector rotation.
                // This prevents knee flips when rotating foot controls over large angles.
                Vector3 effAxis = ResolvePoleControlAxis(true);

                // Pole direction continuity is handled inside TryResolvePoleDirection via cached pole fallback.
                if (!TryResolvePoleDirection(dir, rootPos, midPos, effAxis, out pole))
                    return;
                sideSign = _positiveBend ? 1f : -1f;
            }
            if (pole.sqrMagnitude <= VectorEpsilon)
                return;

            float cos0 = (solveA * solveA + c * c - solveB * solveB) / (2f * solveA * c);
            cos0 = Mathf.Clamp(cos0, -1f, 1f);
            float sin0 = Mathf.Sqrt(Mathf.Max(0f, 1f - cos0 * cos0));

            Vector3 desiredMid = rootPos + dir * (cos0 * solveA) + pole * (sin0 * solveA * sideSign);

            Quaternion baseRootRot = _firstBone.rotation;
            Quaternion baseMidRot = _secondBone.rotation;
            Quaternion baseTipRot = _tipBone.rotation;

            Quaternion rootDelta = Quaternion.FromToRotation(midPos - rootPos, desiredMid - rootPos);
            Quaternion solvedRootRot = rootDelta * baseRootRot;
            _firstBone.rotation = solvedRootRot;

            // Keep foot trajectory and realize Soft IK via segment stretch instead of pulling the target in.
            ApplySegmentLengths(rootPos, targetPos, solveA, solveB, weight, _effectorDrivesTipBoneRotation);

            Vector3 newMidPos = _secondBone.position;
            Vector3 secondAxisLocal = GetBonePrimaryAxisLocal(HasEvaluationBasePose() ? GetEvaluationTipLocalPos() : _tipBone.localPosition);
            Quaternion solvedMidRot = SolveAxisToDirection(_secondBone, secondAxisLocal, targetPos - newMidPos);
            _secondBone.rotation = solvedMidRot;

            ApplyEffectorDrivenTipRotation(baseTipRot, desiredEffectorRot, weight);

            if (weight < FullyWeightedThreshold)
            {
                _firstBone.rotation = Quaternion.Slerp(baseRootRot, solvedRootRot, weight);
                _secondBone.rotation = Quaternion.Slerp(baseMidRot, solvedMidRot, weight);
            }

            RestoreDrivenWorldPoses(desiredEffectorPos, desiredEffectorRot, keepPoleBoneWorldPose, desiredPoleBonePos, desiredPoleBoneRot);
            EnforceTwoDModeIfNeeded();
        }

        private void EvaluatePoleKneeTargetMode(float weight, Vector3 desiredEffectorPos, Quaternion desiredEffectorRot)
        {
            if (_firstBone == null || _secondBone == null || _tipBone == null || _poleLookAtBone == null)
                return;

            CapturePoleBoneWorldPoseIfNeeded(out bool keepPoleBoneWorldPose, out Vector3 desiredPoleBonePos, out Quaternion desiredPoleBoneRot);

            Quaternion baseFirstRot = _firstBone.rotation;
            Quaternion baseSecondRot = _secondBone.rotation;
            Quaternion baseTipRot = _tipBone.rotation;
            Vector3 baseSecondPos = _secondBone.position;
            Vector3 baseTipPos = _tipBone.position;

            Vector3 rootPos = _firstBone.position;
            Vector3 kneeTargetPos = _poleLookAtBone.position;
            Vector3 tipTargetPos = desiredEffectorPos + desiredEffectorRot * _effectorToTipPositionOffsetLocal;

            Vector3 firstAxisLocal = GetBonePrimaryAxisLocal(HasEvaluationBasePose() ? GetEvaluationSecondLocalPos() : _secondBone.localPosition);
            Quaternion solvedFirstRot = SolveAxisToDirection(_firstBone, firstAxisLocal, kneeTargetPos - rootPos);
            Quaternion finalFirstRot = weight < FullyWeightedThreshold
                ? Quaternion.Slerp(baseFirstRot, solvedFirstRot, weight)
                : solvedFirstRot;
            _firstBone.rotation = finalFirstRot;

            Vector3 solvedSecondPos = kneeTargetPos;
            if (weight < FullyWeightedThreshold)
                _secondBone.position = Vector3.Lerp(baseSecondPos, solvedSecondPos, weight);
            else
                _secondBone.position = solvedSecondPos;

            Vector3 secondAxisLocal = GetBonePrimaryAxisLocal(HasEvaluationBasePose() ? GetEvaluationTipLocalPos() : _tipBone.localPosition);
            Quaternion solvedSecondRot = SolveAxisToDirection(_secondBone, secondAxisLocal, tipTargetPos - _secondBone.position);
            Quaternion finalSecondRot = weight < FullyWeightedThreshold
                ? Quaternion.Slerp(baseSecondRot, solvedSecondRot, weight)
                : solvedSecondRot;
            _secondBone.rotation = finalSecondRot;

            if (_effectorDrivesTipBoneRotation)
            {
                if (weight < FullyWeightedThreshold)
                    _tipBone.position = Vector3.Lerp(baseTipPos, tipTargetPos, weight);
                else
                    _tipBone.position = tipTargetPos;
            }

            ApplyEffectorDrivenTipRotation(baseTipRot, desiredEffectorRot, weight);

            RestoreDrivenWorldPoses(desiredEffectorPos, desiredEffectorRot, keepPoleBoneWorldPose, desiredPoleBonePos, desiredPoleBoneRot);
            EnforceTwoDModeIfNeeded();
        }

        void OnValidate()
        {
            if (_firstBone != null && _secondBone == null && _firstBone.childCount > 0)
                _secondBone = _firstBone.GetChild(0);
            if (_secondBone != null && _tipBone == null && _secondBone.childCount > 0)
                _tipBone = _secondBone.GetChild(0);

            _gizmoSize = GetSanitizedGizmoSize(_gizmoSize);
            if (_gizmoSizeX <= 0f)
                _gizmoSizeX = _gizmoSize;
            if (_gizmoSizeY <= 0f)
                _gizmoSizeY = _gizmoSize;
            _gizmoSizeX = GetSanitizedGizmoSize(_gizmoSizeX);
            _gizmoSizeY = GetSanitizedGizmoSize(_gizmoSizeY);
            _gizmoSize = Mathf.Max(_gizmoSizeX, _gizmoSizeY);
            if (_poleGizmoSize <= 0f)
                _poleGizmoSize = _gizmoSize;
            _poleGizmoSize = GetSanitizedGizmoSize(_poleGizmoSize);
            _softIK = Mathf.Clamp01(_softIK);
            _gizmoRingWidth = Mathf.Clamp(_gizmoRingWidth, 0.02f, 1f);
            _gizmoDetails = Mathf.Clamp(_gizmoDetails, 4, 128);
            ClearPreviewTransientState();
            ClearAnimationModeEditPose();
            InvalidatePoleState(resetReference: true, recaptureReference: true);
        }

        static float GetSanitizedGizmoSize(float value)
        {
            return Mathf.Max(0.0001f, value);
        }

        Quaternion ResolveEffectorGizmoRotation()
        {
            Transform basis = _effector != null ? _effector : transform;
            Quaternion baseRotation = basis != null ? basis.rotation : Quaternion.identity;
            return baseRotation * Quaternion.Euler(_gizmoRotationEuler);
        }

        private bool ShouldUseStableWeightBasePose()
        {
            if (IsInEditorAnimationMode())
                return false;
            return !Application.isPlaying;
        }

        private void EvaluateFromCurrentPose(float weight, Vector3 desiredEffectorPos, Quaternion desiredEffectorRot)
        {
            CapturePoleBoneWorldPoseIfNeeded(out bool keepPoleBoneWorldPose, out Vector3 desiredPoleBonePos, out Quaternion desiredPoleBoneRot);

            Vector3 rootPos = _firstBone.position;
            Vector3 midPos = _secondBone.position;
            Vector3 tipPos = _tipBone.position;
            Vector3 targetPos = desiredEffectorPos + desiredEffectorRot * _effectorToTipPositionOffsetLocal;

            float currentA = Vector3.Distance(rootPos, midPos);
            float currentB = Vector3.Distance(midPos, tipPos);
            if (currentA <= DistanceEpsilon || currentB <= DistanceEpsilon) return;

            Vector3 toTarget = targetPos - rootPos;
            float rawDistance = toTarget.magnitude;
            if (rawDistance <= DistanceEpsilon) return;

            float defaultA = GetDefaultSegmentLengthWorld(_firstBone, GetEvaluationSecondLocalPos(), currentA);
            float defaultB = GetDefaultSegmentLengthWorld(_secondBone, GetEvaluationTipLocalPos(), currentB);
            float solveSourceA = ShouldUseSetupLengthsForSolve() ? defaultA : currentA;
            float solveSourceB = ShouldUseSetupLengthsForSolve() ? defaultB : currentB;
            ComputeSoftIkSolveLengths(defaultA, defaultB, solveSourceA, solveSourceB, rawDistance, out float solveA, out float solveB);

            float max = solveA + solveB - ChainLengthPadding;
            float min = Mathf.Abs(solveA - solveB) + ChainLengthPadding;
            float c = Mathf.Clamp(rawDistance, min, max);

            Vector3 dir = toTarget.normalized;

            Vector3 pole;
            float sideSign = 1f;
            if (IsTwoDModeActive())
            {
                if (!TryResolveTwoDPoleDirection(dir, out pole))
                    return;
            }
            else
            {
                Vector3 effAxis = ResolvePoleControlAxis(true);
                if (!TryResolvePoleDirection(dir, rootPos, midPos, effAxis, out pole))
                    return;
                sideSign = _positiveBend ? 1f : -1f;
            }
            if (pole.sqrMagnitude <= VectorEpsilon)
                return;

            float cos0 = (solveA * solveA + c * c - solveB * solveB) / (2f * solveA * c);
            cos0 = Mathf.Clamp(cos0, -1f, 1f);
            float sin0 = Mathf.Sqrt(Mathf.Max(0f, 1f - cos0 * cos0));

            Vector3 desiredMid = rootPos + dir * (cos0 * solveA) + pole * (sin0 * solveA * sideSign);

            Quaternion rootDelta = Quaternion.FromToRotation(midPos - rootPos, desiredMid - rootPos);
            Quaternion baseRootRot = _firstBone.rotation;
            Quaternion baseMidRot = _secondBone.rotation;
            Quaternion baseTipRot = _tipBone.rotation;

            Quaternion solvedRootRot = rootDelta * baseRootRot;
            _firstBone.rotation = solvedRootRot;

            ApplySegmentLengths(rootPos, targetPos, solveA, solveB, weight, _effectorDrivesTipBoneRotation);

            Vector3 newMidPos = _secondBone.position;
            Vector3 secondAxisLocal = GetBonePrimaryAxisLocal(HasEvaluationBasePose() ? GetEvaluationTipLocalPos() : _tipBone.localPosition);
            Quaternion solvedMidRot = SolveAxisToDirection(_secondBone, secondAxisLocal, targetPos - newMidPos);
            _secondBone.rotation = solvedMidRot;

            ApplyEffectorDrivenTipRotation(baseTipRot, desiredEffectorRot, weight);

            if (weight < FullyWeightedThreshold)
            {
                _firstBone.rotation = Quaternion.Slerp(baseRootRot, solvedRootRot, weight);
                _secondBone.rotation = Quaternion.Slerp(baseMidRot, solvedMidRot, weight);
            }

            RestoreDrivenWorldPoses(desiredEffectorPos, desiredEffectorRot, keepPoleBoneWorldPose, desiredPoleBonePos, desiredPoleBoneRot);
            EnforceTwoDModeIfNeeded();
        }

        private void EnforceTwoDModeIfNeeded()
        {
            if (!IsTwoDModeActive())
                return;

            ApplyLocalZOnlyRotation(_firstBone);
            ApplyLocalZOnlyRotation(_secondBone);
            ApplyLocalZOnlyRotation(_tipBone);
        }

        private void ApplyEffectorDrivenTipRotation(Quaternion baseTipRot, Quaternion desiredEffectorRot, float weight)
        {
            if (_tipBone == null)
                return;

            if (!_effectorDrivesTipBoneRotation)
                return;

            Quaternion solvedTipRot = desiredEffectorRot * _effectorToTipRotOffset;
            if (weight < FullyWeightedThreshold)
            {
                _tipBone.rotation = Quaternion.Slerp(baseTipRot, solvedTipRot, weight);
                return;
            }

            _tipBone.rotation = solvedTipRot;
        }

        private static void ApplyLocalZOnlyRotation(Transform bone)
        {
            if (bone == null)
                return;

            Vector3 localEuler = bone.localEulerAngles;
            bone.localRotation = Quaternion.Euler(0f, 0f, localEuler.z);
        }

        private bool TryResolveTwoDPoleDirection(Vector3 dir, out Vector3 pole)
        {
            pole = Vector3.zero;
            if (dir.sqrMagnitude <= VectorEpsilon)
                return false;

            Vector3 planeNormal = GetTwoDPlaneNormalWorld();
            if (planeNormal.sqrMagnitude <= VectorEpsilon)
                planeNormal = Vector3.forward;
            planeNormal.Normalize();

            Vector3 dirInPlane = Vector3.ProjectOnPlane(dir, planeNormal);
            if (dirInPlane.sqrMagnitude <= VectorEpsilon)
                return false;
            dirInPlane.Normalize();

            Vector3 tangent = Vector3.Cross(planeNormal, dirInPlane);
            if (tangent.sqrMagnitude <= VectorEpsilon)
                return false;
            tangent.Normalize();

            pole = _positiveBend ? tangent : -tangent;
            return true;
        }

        private Vector3 GetTwoDPlaneNormalWorld()
        {
            if (_firstBone != null && _firstBone.parent != null)
            {
                Vector3 parentForward = _firstBone.parent.forward;
                if (parentForward.sqrMagnitude > VectorEpsilon)
                    return parentForward.normalized;
            }

            return Vector3.forward;
        }

        private bool IsTwoDModeActive()
        {
            if (_twoDMode)
                return true;

            return IsSceneViewIn2DMode();
        }

        private static bool IsSceneViewIn2DMode()
        {
#if UNITY_EDITOR
            var drawingSceneView = UnityEditor.SceneView.currentDrawingSceneView;
            if (drawingSceneView != null && drawingSceneView.in2DMode)
                return true;

            var lastActiveSceneView = UnityEditor.SceneView.lastActiveSceneView;
            if (lastActiveSceneView != null && lastActiveSceneView.in2DMode)
                return true;

            var allSceneViews = UnityEditor.SceneView.sceneViews;
            if (allSceneViews != null)
            {
                for (int i = 0; i < allSceneViews.Count; i++)
                {
                    if (allSceneViews[i] is UnityEditor.SceneView sceneView && sceneView != null && sceneView.in2DMode)
                        return true;
                }
            }
#endif
            return false;
        }

        private Vector3 ResolvePoleControlAxis(bool allowCaptureReference)
        {
            Vector3 effectorAxis = GetPoleAxisFromEffectorRotation();

            if (_poleFollowsEffectorRotation)
                return effectorAxis;

            if (!_hasPoleAxisReference)
            {
                if (allowCaptureReference)
                    CapturePoleAxisReference();
                else
                    return effectorAxis;
            }

            Vector3 referenceAxis;
            if (_poleAxisReferenceUsesParentSpace && _firstBone != null && _firstBone.parent != null)
            {
                referenceAxis = _firstBone.parent.TransformDirection(_poleAxisReferenceParentLocal);
            }
            else
            {
                referenceAxis = _poleAxisReferenceWorld;
            }

            if (referenceAxis.sqrMagnitude <= VectorEpsilon)
                return effectorAxis;

            if (_poleFollowsEffectorHorizontalRotation)
                referenceAxis = ApplyEffectorHorizontalYaw(referenceAxis);

            if (referenceAxis.sqrMagnitude <= VectorEpsilon)
                return effectorAxis;

            return referenceAxis.normalized;
        }

        private float GetDefaultSegmentLengthWorld(Transform parent, Vector3 setupLocalOffset, float fallbackLength)
        {
            float length = Mathf.Max(fallbackLength, DistanceEpsilon);
            if (!HasEvaluationBasePose() || parent == null || setupLocalOffset.sqrMagnitude <= VectorEpsilon)
                return length;

            float setupLength = parent.TransformVector(setupLocalOffset).magnitude;
            if (setupLength > DistanceEpsilon)
                length = setupLength;
            return length;
        }

        private bool ShouldUseSetupLengthsForSolve()
        {
            // When tip is not driven by effector, manual tip edits should not alter IK solve lengths.
            // Use setup-pose segment lengths (Spine-like behavior for IK chain lengths).
            return !_effectorDrivesTipBoneRotation && HasEvaluationBasePose();
        }

        private void ComputeSoftIkSolveLengths(float defaultA, float defaultB, float currentA, float currentB, float targetDistance, out float solveA, out float solveB)
        {
            float soft = Mathf.Clamp01(_softIK);
            if (soft <= 0f)
            {
                solveA = Mathf.Max(currentA, DistanceEpsilon);
                solveB = Mathf.Max(currentB, DistanceEpsilon);
                return;
            }

            solveA = Mathf.Max(defaultA, DistanceEpsilon);
            solveB = Mathf.Max(defaultB, DistanceEpsilon);

            float maxDefault = solveA + solveB - ChainLengthPadding;
            float minDefault = Mathf.Abs(solveA - solveB) + ChainLengthPadding;
            if (targetDistance <= minDefault)
                return;

            // Engage softness before hard extension so 0..1 slider has visible effect near straight poses.
            float engageStart = Mathf.Lerp(minDefault, maxDefault, 0.85f);
            float nearStraightT = Mathf.InverseLerp(engageStart, maxDefault, targetDistance);
            nearStraightT = Mathf.Clamp01(nearStraightT);

            float overflow = Mathf.Max(0f, targetDistance - maxDefault);
            float nearStretch = nearStraightT * nearStraightT * soft * maxDefault * 0.08f;
            float overflowStretch = overflow * soft;
            float stretch = (nearStretch + overflowStretch) * 4f;
            if (stretch <= DistanceEpsilon)
                return;

            float total = solveA + solveB;
            if (total <= DistanceEpsilon)
                return;

            float firstWeight = solveA / total;
            float secondWeight = 1f - firstWeight;
            solveA += stretch * firstWeight;
            solveB += stretch * secondWeight;
        }

        private void ApplySegmentLengths(Vector3 rootPos, Vector3 targetPos, float desiredA, float desiredB, float weight, bool driveTipPosition)
        {
            if (_secondBone == null || _tipBone == null)
                return;

            float t = Mathf.Clamp01(weight);

            Vector3 midPos = _secondBone.position;
            Vector3 dirA = midPos - rootPos;
            if (dirA.sqrMagnitude <= VectorEpsilon)
                dirA = targetPos - rootPos;
            if (dirA.sqrMagnitude <= VectorEpsilon)
                return;
            dirA.Normalize();

            float currentA = Vector3.Distance(rootPos, midPos);
            float appliedA = Mathf.Lerp(currentA, Mathf.Max(desiredA, DistanceEpsilon), t);
            _secondBone.position = rootPos + dirA * appliedA;

            midPos = _secondBone.position;
            Vector3 tipPos = _tipBone.position;
            Vector3 dirB = tipPos - midPos;
            if (dirB.sqrMagnitude <= VectorEpsilon)
                dirB = targetPos - midPos;
            if (dirB.sqrMagnitude <= VectorEpsilon)
                return;
            dirB.Normalize();

            float currentB = Vector3.Distance(midPos, tipPos);
            float appliedB = Mathf.Lerp(currentB, Mathf.Max(desiredB, DistanceEpsilon), t);
            if (driveTipPosition)
                _tipBone.position = midPos + dirB * appliedB;
        }

        private Vector3 GetPoleAxisFromEffectorRotation()
        {
            if (_effector == null)
                return Vector3.up;

            return GetPoleAxisFromTransform(_effector);
        }

        private void CapturePoleAxisReference()
        {
            Vector3 axis = HasEvaluationBasePose() ? GetPoleAxisFromSetupPose() : GetPoleAxisFromEffectorRotation();
            _poleAxisReferenceWorld = axis;

            if (_firstBone != null && _firstBone.parent != null)
            {
                _poleAxisReferenceParentLocal = _firstBone.parent.InverseTransformDirection(axis);
                _poleAxisReferenceUsesParentSpace = true;
            }
            else
            {
                _poleAxisReferenceParentLocal = axis;
                _poleAxisReferenceUsesParentSpace = false;
            }

            _hasPoleAxisReference = true;
        }

        private void CapturePoleAxisReferenceFromCurrentBend()
        {
            _hasCachedPole = false;
            _hasPoleAxisReference = false;

            if (!TryGetCurrentBendPoleControlDirection(out Vector3 axis))
            {
                if (!_poleFollowsEffectorRotation)
                    CapturePoleAxisReference();
                return;
            }

            _poleAxisReferenceWorld = axis;
            if (_firstBone != null && _firstBone.parent != null)
            {
                _poleAxisReferenceParentLocal = _firstBone.parent.InverseTransformDirection(axis);
                _poleAxisReferenceUsesParentSpace = true;
            }
            else
            {
                _poleAxisReferenceParentLocal = axis;
                _poleAxisReferenceUsesParentSpace = false;
            }

            _cachedPoleWorld = axis;
            _hasCachedPole = true;
            _hasPoleAxisReference = true;
        }

        private bool TryGetCurrentBendPoleControlDirection(out Vector3 poleDirection)
        {
            poleDirection = Vector3.zero;
            if (_firstBone == null || _secondBone == null || _tipBone == null)
                return false;

            Vector3 rootPos = _firstBone.position;
            Vector3 midPos = _secondBone.position;
            Vector3 targetPos = _tipBone.position;

            Vector3 chainDirection = targetPos - rootPos;
            if (chainDirection.sqrMagnitude <= VectorEpsilon)
                chainDirection = midPos - rootPos;
            if (chainDirection.sqrMagnitude <= VectorEpsilon)
                return false;
            chainDirection.Normalize();

            Vector3 bendDirection = Vector3.ProjectOnPlane(midPos - rootPos, chainDirection);
            if (!IsStablePoleProjection(bendDirection))
                return false;

            bendDirection.Normalize();
            poleDirection = _positiveBend ? bendDirection : -bendDirection;
            return poleDirection.sqrMagnitude > VectorEpsilon;
        }

        private Vector3 GetCurrentPoleLookAtPosition(Vector3 poleDirection)
        {
            if (_firstBone == null || _secondBone == null || _tipBone == null)
                return _poleLookAtBone != null ? _poleLookAtBone.position : Vector3.zero;

            Vector3 rootPos = _firstBone.position;
            Vector3 midPos = _secondBone.position;
            Vector3 tipPos = _tipBone.position;
            Vector3 chainDirection = tipPos - rootPos;
            if (chainDirection.sqrMagnitude <= VectorEpsilon)
                chainDirection = midPos - rootPos;
            if (chainDirection.sqrMagnitude <= VectorEpsilon || poleDirection.sqrMagnitude <= VectorEpsilon)
                return _poleLookAtBone != null ? _poleLookAtBone.position : midPos;
            chainDirection.Normalize();

            Vector3 rootToMid = midPos - rootPos;
            Vector3 midAxisProjection = Vector3.Project(rootToMid, chainDirection);
            Vector3 bendProjection = Vector3.ProjectOnPlane(rootToMid, chainDirection);
            float upperLen = Vector3.Distance(rootPos, midPos);
            float lowerLen = Vector3.Distance(midPos, tipPos);
            float baseLen = Mathf.Max(Mathf.Max(upperLen, lowerLen), 0.05f);
            float offsetLen = baseLen * Mathf.Max(_poleVectorLength, 0.25f);
            float bendLen = bendProjection.magnitude;
            return rootPos + midAxisProjection + poleDirection.normalized * (bendLen + offsetLen);
        }

        private Vector3 GetPoleAxisFromSetupPose()
        {
            if (_effector == null)
                return GetPoleAxisFromEffectorRotation();

            Quaternion setupWorldRot = GetEffectorSetupWorldRotation();

            Vector3 axis;
            if (_useCustomPoleVector)
            {
                Vector3 v = _customPoleVector;
                if (v.sqrMagnitude <= VectorEpsilon)
                    v = Vector3.up;
                axis = setupWorldRot * v.normalized;
            }
            else
            {
                axis = _poleAxis == PoleAxis.Up ? (setupWorldRot * Vector3.up) :
                    _poleAxis == PoleAxis.Right ? (setupWorldRot * Vector3.right) :
                    (setupWorldRot * Vector3.forward);
            }

            if (axis.sqrMagnitude <= VectorEpsilon)
                axis = Vector3.up;

            return axis.normalized;
        }

        private bool TryResolvePoleDirection(Vector3 dir, Vector3 rootPos, Vector3 midPos, Vector3 fallbackAxis, out Vector3 pole)
        {
            pole = Vector3.zero;
            bool useLookAtPole = _usePoleLookAtBone && _poleLookAtBone != null;
            if (!useLookAtPole)
                SyncCachedPoleWithCurrentBend(dir, rootPos, midPos);

            bool resolvedFromLookAt = false;
            if (TryGetPoleDirectionFromLookAtBone(dir, rootPos, out Vector3 lookAtPole))
            {
                pole = lookAtPole;
                resolvedFromLookAt = true;
            }
            else
            {
                pole = Vector3.ProjectOnPlane(fallbackAxis, dir);
            }

            if (IsStablePoleProjection(pole))
            {
                pole.Normalize();
                if (resolvedFromLookAt)
                {
                    // Explicit pole bone should deterministically control bend plane.
                    _cachedPoleWorld = pole;
                    _hasCachedPole = true;
                }
                else
                {
                    ApplyPoleContinuityAndCache(ref pole);
                }
                return true;
            }

            if (_hasCachedPole && IsStablePoleProjection(_cachedPoleWorld))
            {
                pole = _cachedPoleWorld;
                return true;
            }

            pole = Vector3.ProjectOnPlane(midPos - rootPos, dir);
            if (!IsStablePoleProjection(pole))
                pole = Vector3.ProjectOnPlane(fallbackAxis, dir);
            if (!IsStablePoleProjection(pole))
                pole = Vector3.ProjectOnPlane(Vector3.up, dir);
            if (!IsStablePoleProjection(pole))
                pole = Vector3.ProjectOnPlane(Vector3.right, dir);
            if (!IsStablePoleProjection(pole))
                pole = GetStableOrthoDirection(dir);
            if (!IsStablePoleProjection(pole))
                return false;

            pole.Normalize();
            ApplyPoleContinuityAndCache(ref pole);
            return true;
        }

        private static Vector3 GetStableOrthoDirection(Vector3 dir)
        {
            Vector3 seed = Mathf.Abs(dir.y) < 0.99f ? Vector3.up : Vector3.right;
            Vector3 ortho = Vector3.Cross(dir, seed);
            if (ortho.sqrMagnitude <= VectorEpsilon)
            {
                seed = Mathf.Abs(dir.z) < 0.99f ? Vector3.forward : Vector3.right;
                ortho = Vector3.Cross(dir, seed);
            }
            return ortho;
        }

        private static Vector3 GetBonePrimaryAxisLocal(Vector3 axisCandidateLocal)
        {
            if (axisCandidateLocal.sqrMagnitude <= VectorEpsilon)
                return Vector3.forward;
            return axisCandidateLocal.normalized;
        }

        private static Quaternion SolveAxisToDirection(Transform bone, Vector3 axisLocal, Vector3 desiredDirectionWorld)
        {
            if (bone == null)
                return Quaternion.identity;

            if (desiredDirectionWorld.sqrMagnitude <= VectorEpsilon)
                return bone.rotation;

            Vector3 currentAxisWorld = bone.rotation * axisLocal;
            if (currentAxisWorld.sqrMagnitude <= VectorEpsilon)
                return bone.rotation;

            Quaternion delta = Quaternion.FromToRotation(currentAxisWorld, desiredDirectionWorld.normalized);
            return delta * bone.rotation;
        }

        private bool TryGetPoleDirectionFromLookAtBone(Vector3 dir, Vector3 rootPos, out Vector3 pole)
        {
            pole = Vector3.zero;

            if (!_usePoleLookAtBone || _poleLookAtBone == null || _firstBone == null)
                return false;

            Vector3 toBone = _poleLookAtBone.position - rootPos;
            Vector3 projected = Vector3.ProjectOnPlane(toBone, dir);
            if (IsStablePoleProjection(projected))
            {
                pole = projected.normalized;
                return true;
            }

            // If pole target lies almost on chain axis, fallback to target bone orientation.
            Vector3 axis = GetPoleAxisFromTransform(_poleLookAtBone);
            projected = Vector3.ProjectOnPlane(axis, dir);
            if (IsStablePoleProjection(projected))
            {
                pole = projected.normalized;
                return true;
            }

            return false;
        }

        private bool ShouldKeepPoleLookAtBoneWorldPose()
        {
            if (!_usePoleLookAtBone || _poleLookAtBone == null || _firstBone == null || _secondBone == null || _tipBone == null)
                return false;

            return _poleLookAtBone.IsChildOf(_firstBone) ||
                _poleLookAtBone.IsChildOf(_secondBone) ||
                _poleLookAtBone.IsChildOf(_tipBone);
        }

        private void ApplyPoleContinuityAndCache(ref Vector3 pole)
        {
            if (_hasCachedPole && IsStablePoleProjection(_cachedPoleWorld) && Vector3.Dot(pole, _cachedPoleWorld) < 0f)
                pole = -pole;

            _cachedPoleWorld = pole;
            _hasCachedPole = true;
        }

        private static bool IsStablePoleProjection(Vector3 vector)
        {
            return vector.sqrMagnitude > StablePoleProjectionSqr;
        }

        private void SyncCachedPoleWithCurrentBend(Vector3 dir, Vector3 rootPos, Vector3 midPos)
        {
            Vector3 bend = Vector3.ProjectOnPlane(midPos - rootPos, dir);
            if (!IsStablePoleProjection(bend))
                return;

            bend.Normalize();
            if (_hasCachedPole && IsStablePoleProjection(_cachedPoleWorld))
            {
                // Keep cached pole aligned with current knee side to prevent random editor flips.
                if (Vector3.Dot(_cachedPoleWorld, bend) < 0f)
                    _cachedPoleWorld = bend;
                return;
            }

            _cachedPoleWorld = bend;
            _hasCachedPole = true;
        }

        private Vector3 GetPoleAxisFromTransform(Transform source)
        {
            if (source == null)
                return Vector3.up;

            Vector3 axis;
            if (_useCustomPoleVector)
            {
                Vector3 v = _customPoleVector;
                if (v.sqrMagnitude <= VectorEpsilon)
                    v = Vector3.up;
                axis = source.TransformDirection(v.normalized);
            }
            else
            {
                axis = _poleAxis == PoleAxis.Up ? source.up : _poleAxis == PoleAxis.Right ? source.right : source.forward;
            }

            if (axis.sqrMagnitude <= VectorEpsilon)
                axis = Vector3.up;

            return axis.normalized;
        }

        private Vector3 ApplyEffectorHorizontalYaw(Vector3 axis)
        {
            if (_effector == null)
                return axis;

            Vector3 upAxis = GetHorizontalUpAxis();
            if (upAxis.sqrMagnitude <= VectorEpsilon)
                upAxis = Vector3.up;
            upAxis.Normalize();

            Quaternion setupRot = HasEvaluationBasePose() ? GetEffectorSetupWorldRotation() : _effector.rotation;
            Quaternion delta = _effector.rotation * Quaternion.Inverse(setupRot);
            Quaternion yawOnlyDelta = ExtractTwist(delta, upAxis);
            Vector3 rotated = yawOnlyDelta * axis;
            return rotated.sqrMagnitude <= VectorEpsilon ? axis : rotated.normalized;
        }

        private static Quaternion ExtractTwist(Quaternion rotation, Vector3 axis)
        {
            axis.Normalize();

            Vector3 rotAxis = new Vector3(rotation.x, rotation.y, rotation.z);
            Vector3 projected = Vector3.Project(rotAxis, axis);
            Quaternion twist = new Quaternion(projected.x, projected.y, projected.z, rotation.w);

            float magSq = twist.x * twist.x + twist.y * twist.y + twist.z * twist.z + twist.w * twist.w;
            if (magSq <= RotationEpsilon)
                return Quaternion.identity;

            float invMag = 1f / Mathf.Sqrt(magSq);
            twist.x *= invMag;
            twist.y *= invMag;
            twist.z *= invMag;
            twist.w *= invMag;
            return twist;
        }

        private Quaternion GetEffectorSetupWorldRotation()
        {
            if (_effector == null)
                return Quaternion.identity;

            Transform parent = _effector.parent;
            if (parent != null)
                return parent.rotation * GetEvaluationEffectorLocalRot();
            return GetEvaluationEffectorLocalRot();
        }

        private Vector3 GetHorizontalUpAxis()
        {
            if (_firstBone != null && _firstBone.parent != null)
            {
                Vector3 up = _firstBone.parent.up;
                if (up.sqrMagnitude > VectorEpsilon)
                    return up.normalized;
            }

            if (_effector != null && _effector.parent != null)
            {
                Vector3 up = _effector.parent.up;
                if (up.sqrMagnitude > VectorEpsilon)
                    return up.normalized;
            }

            return Vector3.up;
        }

        private void CaptureWeightBasePose()
        {
            if (_firstBone == null || _secondBone == null || _tipBone == null)
                return;

            _weightBaseFirstLocalPos = _firstBone.localPosition;
            _weightBaseFirstLocalRot = _firstBone.localRotation;
            _weightBaseSecondLocalPos = _secondBone.localPosition;
            _weightBaseSecondLocalRot = _secondBone.localRotation;
            _weightBaseTipLocalPos = _tipBone.localPosition;
            _weightBaseTipLocalRot = _tipBone.localRotation;
            _hasWeightBasePose = true;
        }

        private void ApplyWeightBasePose()
        {
            if (!_hasWeightBasePose)
                return;

            if (_firstBone != null)
            {
                _firstBone.localPosition = _weightBaseFirstLocalPos;
                _firstBone.localRotation = _weightBaseFirstLocalRot;
            }

            if (_secondBone != null)
            {
                _secondBone.localPosition = _weightBaseSecondLocalPos;
                _secondBone.localRotation = _weightBaseSecondLocalRot;
            }

            if (_tipBone != null)
            {
                _tipBone.localPosition = _weightBaseTipLocalPos;
                _tipBone.localRotation = _weightBaseTipLocalRot;
            }
        }

        private void CaptureSetupPoseFromCurrent()
        {
            _hasSetupPose = false;
            if (_effector != null)
            {
                _effectorLocalPos = _effector.localPosition;
                _effectorLocalRot = _effector.localRotation;
                _hasSetupPose = true;
            }
            if (_firstBone != null)
            {
                _firstLocalPos = _firstBone.localPosition;
                _firstLocalRot = _firstBone.localRotation;
                _hasSetupPose = true;
            }
            if (_secondBone != null)
            {
                _secondLocalPos = _secondBone.localPosition;
                _secondLocalRot = _secondBone.localRotation;
                _hasSetupPose = true;
            }
            if (_tipBone != null)
            {
                _tipLocalPos = _tipBone.localPosition;
                _tipLocalRot = _tipBone.localRotation;
                _hasSetupPose = true;
            }
        }

        private void InvalidatePoleState(bool resetReference, bool recaptureReference)
        {
            _hasCachedPole = false;
            if (resetReference)
                _hasPoleAxisReference = false;

            if (recaptureReference && !_poleFollowsEffectorRotation)
                CapturePoleAxisReference();
        }
    }
}
