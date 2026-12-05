using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
#if UNITY_EDITOR
using System.Reflection;
using UnityEditor;
#endif

namespace Unimator.ConstraintManaher
{
    [AddComponentMenu("Unimator/Constraints/Multi Referential Parent")]
#if UNITY_6000_5_OR_NEWER
    // Reflection metadata remains valid until assembly reload, not just until Play mode
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    public sealed class UnimatorMultiReferentialParentConstraint : UnimatorConstraint, IUnimatorConstraintSnap, IUnimatorAnimationRecordingPolicy
    {
        const float FullyWeightedThreshold = 0.9999f;
        const float QuaternionMagnitudeEpsilon = 1e-12f;

        [Serializable]
        struct ReferenceOffset
        {
            public Transform reference;
            public Vector3 localPositionOffset;
            public Quaternion localRotationOffset;
            public Vector3 scaleOffset;
        }

#if UNITY_EDITOR
        struct EditorAnimationContext
        {
            public AnimationClip clip;
            public GameObject root;
            public float time;
            public bool playing;
            public bool recording;
            public bool previewing;
        }

        struct DrivenCurveFlags
        {
            public bool position;
            public bool rotation;
            public bool scale;

            public bool Any => position || rotation || scale;
        }

        struct SampledDrivenOffset
        {
            public bool valid;
            public int driverIndex;
            public int clipInstanceId;
            public int rootInstanceId;
            public float time;
            public DrivenCurveFlags flags;
            public ReferenceOffset offset;
        }
#endif

        [SerializeField, Min(0)] int _driver;
        [SerializeField] List<Transform> _referenceObjects = new List<Transform>();

        [Header("Channels")]
        [SerializeField] bool _position = true;
        [SerializeField] bool _rotation = true;
        [SerializeField] bool _scale;

        [Header("Gizmo")]
        [SerializeField] bool _drawGizmo = true;
        [SerializeField, Min(0.0001f)] float _gizmoSize = 0.03f;
        [SerializeField] Color _gizmoColor = new Color(0.2f, 0.8f, 1f, 1f);

        [SerializeField, HideInInspector] ReferenceOffset[] _referenceOffsets;
        [SerializeField, HideInInspector] Transform _gizmoDrivenOverride;
        [SerializeField, HideInInspector] bool _hasSetupPose;
        [SerializeField, HideInInspector] int _setupDriver;
        [SerializeField, HideInInspector] Vector3 _setupLocalPosition;
        [SerializeField, HideInInspector] Quaternion _setupLocalRotation = Quaternion.identity;
        [SerializeField, HideInInspector] Vector3 _setupLocalScale = Vector3.one;
        [SerializeField, HideInInspector] Transform _setupDrivenTransform;
        [SerializeField, HideInInspector] Vector3 _setupDrivenLocalPosition;
        [SerializeField, HideInInspector] Quaternion _setupDrivenLocalRotation = Quaternion.identity;
        [SerializeField, HideInInspector] Vector3 _setupDrivenLocalScale = Vector3.one;
        [SerializeField, HideInInspector] bool _hasSetupReferenceOffset;
        [SerializeField, HideInInspector] ReferenceOffset _setupReferenceOffset;

        [NonSerialized] bool _pipelineCanEvaluate;
        [NonSerialized] bool _snapInitializedForCurrentRefs;
        [NonSerialized] int _lastEvaluatedDriver = -1;
        [NonSerialized] bool _hasWeightBasePose;
        [NonSerialized] Vector3 _weightBaseWorldPosition;
        [NonSerialized] Quaternion _weightBaseWorldRotation = Quaternion.identity;
        [NonSerialized] Vector3 _weightBaseLocalScale = Vector3.one;
#if UNITY_EDITOR
        [NonSerialized] bool _hasLastDrivenWorldPose;
        [NonSerialized] Vector3 _lastDrivenWorldPosition;
        [NonSerialized] Quaternion _lastDrivenWorldRotation = Quaternion.identity;
        [NonSerialized] Vector3 _lastDrivenWorldScale = Vector3.one;
        [NonSerialized] bool _timeWentBackwards;
#endif

#if UNITY_EDITOR
        [NonSerialized] bool _wasInEditorAnimationContext;
        [NonSerialized] int _lastEditorAnimationContextClipInstanceId;
        [NonSerialized] int _lastEditorAnimationContextRootInstanceId;
        [NonSerialized] bool _hasLastEditorAnimationSampleTime;
        [NonSerialized] float _lastEditorAnimationSampleTime;
        [NonSerialized] SampledDrivenOffset _sampledDrivenOffset;
        [NonSerialized] bool _hasAnimationModeBasePose;
        [NonSerialized] int _animationModeDriver;
        [NonSerialized] Vector3 _animationModeLocalPosition;
        [NonSerialized] Quaternion _animationModeLocalRotation = Quaternion.identity;
        [NonSerialized] Vector3 _animationModeLocalScale = Vector3.one;
        [NonSerialized] bool _hasAnimationModeSetupSnapshot;
        [NonSerialized] bool _animationModeHasSetupPose;
        [NonSerialized] int _animationModeSetupDriver;
        [NonSerialized] Vector3 _animationModeSetupLocalPosition;
        [NonSerialized] Quaternion _animationModeSetupLocalRotation = Quaternion.identity;
        [NonSerialized] Vector3 _animationModeSetupLocalScale = Vector3.one;
        [NonSerialized] Transform _animationModeSetupDrivenTransform;
        [NonSerialized] Vector3 _animationModeSetupDrivenLocalPosition;
        [NonSerialized] Quaternion _animationModeSetupDrivenLocalRotation = Quaternion.identity;
        [NonSerialized] Vector3 _animationModeSetupDrivenLocalScale = Vector3.one;
        [NonSerialized] bool _animationModeHasSetupReferenceOffset;
        [NonSerialized] ReferenceOffset _animationModeSetupReferenceOffset;
        [NonSerialized] int _cachedCurveClipInstanceId;
        [NonSerialized] int _cachedCurveRootInstanceId;
        [NonSerialized] string _cachedCurvePath;
        [NonSerialized] DrivenCurveFlags _cachedCurveFlags;
        [NonSerialized] bool _hasCachedCurveFlags;
        static Type s_AnimationWindowStateType;
        static PropertyInfo s_AnimationWindowStateActiveClipProperty;
        static PropertyInfo s_AnimationWindowStateActiveRootProperty;
        static PropertyInfo s_AnimationWindowStateCurrentTimeProperty;
        static PropertyInfo s_AnimationWindowStateControlInterfaceProperty;
        static PropertyInfo s_AnimationWindowControlPreviewingProperty;
        static PropertyInfo s_AnimationWindowControlRecordingProperty;
        static PropertyInfo s_AnimationWindowControlPlayingProperty;
#endif

        public Transform Driven => transform;

        public Transform GizmoDriven
        {
            get
            {
                if (_gizmoDrivenOverride != null)
                    return _gizmoDrivenOverride;

                Transform fallback = TryResolveGizmoDrivenFromChildren();
                return fallback != null ? fallback : transform;
            }
        }

        public int Driver
        {
            get => _driver;
            set => _driver = ClampDriverIndex(value);
        }

        public int ReferenceCount => _referenceObjects != null ? _referenceObjects.Count : 0;

        public IReadOnlyList<Transform> ReferenceObjects => _referenceObjects;

        public Transform ActiveReference => GetReferenceObject(_driver);

        public bool HasSetupPose => _hasSetupPose;

        public UnimatorAnimationRecordingPolicyDecision ResolveAnimationRecordingPolicy(
            UnityEngine.Object target,
            string propertyPath)
        {
            if (target != this || string.IsNullOrEmpty(propertyPath))
                return UnimatorAnimationRecordingPolicyDecision.Default();

            // References, matching offsets, setup data, channel switches and gizmo settings are
            // persistent constraint configuration. Only the actual animation parameters may be
            // written to a clip.
            if (propertyPath == "_driver" ||
                propertyPath == "_active" ||
                propertyPath == "_weight")
            {
                return UnimatorAnimationRecordingPolicyDecision.Default();
            }

            return UnimatorAnimationRecordingPolicyDecision.Discard();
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

        public bool DrawGizmo
        {
            get => _drawGizmo;
            set => _drawGizmo = value;
        }

        public float GizmoSize
        {
            get => Mathf.Max(0.0001f, _gizmoSize);
            set => _gizmoSize = Mathf.Max(0.0001f, value);
        }

        public Color GizmoColor
        {
            get => _gizmoColor;
            set => _gizmoColor = value;
        }

        public Transform GetReferenceObject(int index)
        {
            if (_referenceObjects == null || index < 0 || index >= _referenceObjects.Count)
                return null;

            return _referenceObjects[index];
        }

        public void SetReferenceObjects(IEnumerable<Transform> referenceObjects)
        {
            _referenceObjects ??= new List<Transform>();
            _referenceObjects.Clear();

            if (referenceObjects != null)
            {
                var seen = new HashSet<Transform>();
                foreach (Transform reference in referenceObjects)
                {
                    if (!CanUseReferenceObject(reference) || !seen.Add(reference))
                        continue;

                    _referenceObjects.Add(reference);
                }
            }

            _driver = ClampDriverIndex(_driver);
            InvalidateSetup();
        }

        public bool AddReferenceObject(Transform referenceObject)
        {
            if (!CanUseReferenceObject(referenceObject))
                return false;

            _referenceObjects ??= new List<Transform>();
            if (_referenceObjects.Contains(referenceObject))
                return false;

            _referenceObjects.Add(referenceObject);
            _driver = ClampDriverIndex(_driver);
            InvalidateSetup();
            return true;
        }

        public bool SetReferenceObject(int index, Transform referenceObject)
        {
            if (_referenceObjects == null || index < 0 || index >= _referenceObjects.Count)
                return false;

            Transform current = _referenceObjects[index];
            if (current == referenceObject)
                return false;

            if (referenceObject == null)
            {
                RemoveReferenceObjectAt(index);
                return true;
            }

            if (!CanUseReferenceObject(referenceObject))
                return false;

            for (int i = 0; i < _referenceObjects.Count; i++)
            {
                if (i == index)
                    continue;
                if (_referenceObjects[i] == referenceObject)
                    return false;
            }

            _referenceObjects[index] = referenceObject;
            _driver = ClampDriverIndex(_driver);
            InvalidateSetup();
            return true;
        }

        public bool RemoveReferenceObjectAt(int index)
        {
            if (_referenceObjects == null || index < 0 || index >= _referenceObjects.Count)
                return false;

            _referenceObjects.RemoveAt(index);
            _driver = ClampDriverIndex(_driver);
            InvalidateSetup();
            return true;
        }

        public void Snap()
        {
            RebuildReferenceOffsets(captureSetupPose: true);
        }

        void RebuildReferenceOffsets(bool captureSetupPose)
        {
            _referenceObjects ??= new List<Transform>();
            _driver = ClampDriverIndex(_driver);
            if (captureSetupPose || !_hasSetupPose)
                CaptureSetupPoseFromCurrent();

            int count = _referenceObjects.Count;
            if (count == 0)
            {
                _referenceOffsets = null;
                if (captureSetupPose)
                    ClearSetupReferenceOffset();
                _snapInitializedForCurrentRefs = true;
                return;
            }

            if (_referenceOffsets == null || _referenceOffsets.Length != count)
                _referenceOffsets = new ReferenceOffset[count];

            for (int i = 0; i < count; i++)
            {
                Transform reference = _referenceObjects[i];
                var offset = new ReferenceOffset
                {
                    reference = reference,
                    localPositionOffset = Vector3.zero,
                    localRotationOffset = Quaternion.identity,
                    scaleOffset = Vector3.one
                };

                if (CanUseReferenceObject(reference))
                    CaptureReferenceOffset(reference, ref offset);

                _referenceOffsets[i] = offset;
            }

            if (captureSetupPose)
                CaptureSetupReferenceOffsetFromCurrentOffsets();

            _snapInitializedForCurrentRefs = true;
        }

        public void ResetToSetupPose()
        {
#if UNITY_EDITOR
            // Legacy clips may still contain curves for the hidden setup fields. Unity samples
            // those fields directly, bypassing the recording policy, so restore the immutable
            // session copy before Reset consumes them.
            RestoreAnimationModeSetupSnapshot();
#endif
            if (!_hasSetupPose)
                return;

            Transform driven = transform;
            if (driven == null)
                return;

            _driver = ClampDriverIndex(_setupDriver);
            driven.localPosition = _setupLocalPosition;
            driven.localRotation = NormalizeQuaternion(_setupLocalRotation);
            driven.localScale = _setupLocalScale;

            if (_setupDrivenTransform != null &&
                _setupDrivenTransform != driven &&
                _setupDrivenTransform.parent == driven)
            {
                _setupDrivenTransform.localPosition = _setupDrivenLocalPosition;
                _setupDrivenTransform.localRotation = NormalizeQuaternion(_setupDrivenLocalRotation);
                _setupDrivenTransform.localScale = _setupDrivenLocalScale;
            }

#if UNITY_EDITOR
            ResetEditorAnimationTransientState();
#endif
            InvalidateWeightBasePose();
        }

        public void MatchCurrentDriver()
        {
            EnsureSnapInitializedForCurrentReferences();

            int driverIndex = ClampDriverIndex(_driver);
            Transform reference = GetReferenceObject(driverIndex);
            if (!CanUseReferenceObject(reference))
            {
#if UNITY_EDITOR
                UnimatorMultiReferentialParentDebugLog.Write(
                    this,
                    "MatchCurrentDriver.Skip",
                    "reason=invalid-reference " +
                    UnimatorMultiReferentialParentDebugLog.DescribeDriver(this, driverIndex) + " " +
                    UnimatorMultiReferentialParentDebugLog.DescribeDrivenPose(transform));
#endif
                return;
            }


            if (_referenceOffsets == null || _referenceOffsets.Length != _referenceObjects.Count)
                _referenceOffsets = new ReferenceOffset[_referenceObjects.Count];

#if UNITY_EDITOR
            UnimatorMultiReferentialParentDebugLog.Write(
                this,
                "MatchCurrentDriver.BeforeCapture",
                UnimatorMultiReferentialParentDebugLog.DescribeDriver(this, driverIndex) + " " +
                DescribeReferenceOffset("storedOffset", _referenceOffsets[driverIndex]) + " " +
                UnimatorMultiReferentialParentDebugLog.DescribeDrivenPose(transform));
#endif

            var offset = _referenceOffsets[driverIndex];
            CaptureReferenceOffset(reference, ref offset);
            _referenceOffsets[driverIndex] = offset;

            _snapInitializedForCurrentRefs = true;
#if UNITY_EDITOR
            _sampledDrivenOffset.valid = false;
            UnimatorMultiReferentialParentDebugLog.Write(
                this,
                "MatchCurrentDriver.AfterCapture",
                UnimatorMultiReferentialParentDebugLog.DescribeDriver(this, driverIndex) + " " +
                DescribeReferenceOffset("capturedOffset", offset) + " " +
                UnimatorMultiReferentialParentDebugLog.DescribeDrivenPose(transform));
#endif
        }

#if UNITY_EDITOR
        public void MatchCurrentDriverToWorldPose(
            Vector3 drivenWorldPosition,
            Quaternion drivenWorldRotation,
            Vector3 drivenWorldScale)
        {
            EnsureSnapInitializedForCurrentReferences();

            int driverIndex = ClampDriverIndex(_driver);
            Transform reference = GetReferenceObject(driverIndex);
            if (!CanUseReferenceObject(reference))
                return;

            if (_referenceOffsets == null || _referenceOffsets.Length != _referenceObjects.Count)
                _referenceOffsets = new ReferenceOffset[_referenceObjects.Count];

            var offset = _referenceOffsets[driverIndex];
            CaptureReferenceOffsetFromPose(
                reference,
                drivenWorldPosition,
                drivenWorldRotation,
                drivenWorldScale,
                ref offset);
            _referenceOffsets[driverIndex] = offset;
            _snapInitializedForCurrentRefs = true;
            _sampledDrivenOffset.valid = false;
        }

        public void BeginAnimationModeSession()
        {
            if (Application.isPlaying)
                return;

            CaptureAnimationModeSetupSnapshot();
            CaptureAnimationModeBasePoseFromCurrent();
        }

        public void RefreshAnimationModeBasePoseFromCurrent()
        {
            if (Application.isPlaying)
                return;
            if (!AnimationMode.InAnimationMode())
                return;

            CaptureAnimationModeSetupSnapshot();
            CaptureAnimationModeBasePoseFromCurrent();
        }

        public void ResetTransformToAnimationModeBasePoseForSampling()
        {
            if (Application.isPlaying)
                return;
            if (!AnimationMode.InAnimationMode())
                return;

            if (!_hasAnimationModeBasePose)
                CaptureAnimationModeBasePoseFromCurrent();

            RestoreAnimationModeSetupSnapshot();
            RestoreAnimationModeTransformPose();
            ResetEditorAnimationTransientState();
            InvalidateWeightBasePose();
        }

        public void EndAnimationModeSession()
        {
            if (!_hasAnimationModeBasePose)
            {
                RestoreAnimationModeSetupSnapshot();
                ClearAnimationModeBasePose();
                ClearAnimationModeSetupSnapshot();
                ResetEditorAnimationTransientState();
                return;
            }

            RestoreAnimationModeSetupSnapshot();
            RestoreAnimationModeTransformPose();
            _driver = ClampDriverIndex(_animationModeDriver);

            ClearAnimationModeBasePose();
            ClearAnimationModeSetupSnapshot();
            ResetEditorAnimationTransientState();
            InvalidateWeightBasePose();
        }
#endif

        void Reset()
        {
            _driver = 0;
            _referenceObjects ??= new List<Transform>();
            _referenceObjects.Clear();
            _position = true;
            _rotation = true;
            _scale = false;
            _drawGizmo = true;
            _gizmoSize = 0.03f;
            _gizmoColor = new Color(0.2f, 0.8f, 1f, 1f);
            _referenceOffsets = null;
            _hasSetupPose = false;
            _setupDriver = 0;
            _setupLocalPosition = Vector3.zero;
            _setupLocalRotation = Quaternion.identity;
            _setupLocalScale = Vector3.one;
            _setupDrivenTransform = null;
            _setupDrivenLocalPosition = Vector3.zero;
            _setupDrivenLocalRotation = Quaternion.identity;
            _setupDrivenLocalScale = Vector3.one;
            ClearSetupReferenceOffset();
            _snapInitializedForCurrentRefs = false;
            _lastEvaluatedDriver = -1;
            InvalidateWeightBasePose();
            _gizmoDrivenOverride = null;
#if UNITY_EDITOR
            EditModeAnimationOnly = true;
            ResetEditorAnimationTransientState();
#endif
        }

        void OnValidate()
        {
            _referenceObjects ??= new List<Transform>();
            _driver = ClampDriverIndex(_driver);
            _gizmoSize = Mathf.Max(0.0001f, _gizmoSize);
            _snapInitializedForCurrentRefs = false;
#if UNITY_EDITOR
            // MRef setup pose is the scene-authoring pose. Outside Animation Mode the constraint
            // must stay idle; otherwise the regular edit-mode batch immediately overwrites Reset
            // and the pose restored when Animation Mode exits.
            if (!Application.isPlaying)
                EditModeAnimationOnly = true;
#endif
        }

        protected override void OnEvaluate(float weight)
        {
            EvaluateWithCurrentContext(weight);
        }

        protected override void OnPipelineReadPoseInternal(float weight)
        {
            EnsureSnapInitializedForCurrentReferences();
            _pipelineCanEvaluate = HasValidActiveReference();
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
            EnsureSnapInitializedForCurrentReferences();

            int driverIndex = ClampDriverIndex(_driver);
            Transform reference = GetReferenceObject(driverIndex);
            if (!CanUseReferenceObject(reference))
            {
                UnimatorMultiReferentialParentDebugLog.Write(
                    this,
                    "Eval.Skip",
                    "reason=invalid-reference weight=" + FormatDebugFloat(weight) + " " +
                    UnimatorMultiReferentialParentDebugLog.DescribeDriver(this, driverIndex) + " " +
                    UnimatorMultiReferentialParentDebugLog.DescribeDrivenPose(transform));
                return;
            }

            if (_referenceOffsets == null || driverIndex >= _referenceOffsets.Length)
            {
                UnimatorMultiReferentialParentDebugLog.Write(
                    this,
                    "Eval.Skip",
                    "reason=missing-offset weight=" + FormatDebugFloat(weight) + " driver=" +
                    driverIndex.ToString(CultureInfo.InvariantCulture) + " offsetCount=" +
                    (_referenceOffsets != null ? _referenceOffsets.Length.ToString(CultureInfo.InvariantCulture) : "null") + " " +
                    UnimatorMultiReferentialParentDebugLog.DescribeDrivenPose(transform));
                return;
            }

            ReferenceOffset storedOffset = _referenceOffsets[driverIndex];
            if (storedOffset.reference != reference)
            {
                UnimatorMultiReferentialParentDebugLog.Write(
                    this,
                    "Eval.OffsetReferenceMismatch",
                    UnimatorMultiReferentialParentDebugLog.DescribeDriver(this, driverIndex) + " " +
                    "storedReference=" + UnimatorMultiReferentialParentDebugLog.DescribeTransform(storedOffset.reference) + " " +
                    "expectedReference=" + UnimatorMultiReferentialParentDebugLog.DescribeTransform(reference));
                CaptureReferenceOffset(reference, ref storedOffset);
                _referenceOffsets[driverIndex] = storedOffset;
#if UNITY_EDITOR
                _sampledDrivenOffset.valid = false;
#endif
            }

            bool driverChanged = _lastEvaluatedDriver >= 0 && driverIndex != _lastEvaluatedDriver;
#if UNITY_EDITOR
            bool hasContext = TryGetEditorAnimationContext(out EditorAnimationContext context);
            bool timeChanged = RegisterEditorAnimationSample(hasContext, hasContext ? context : default);
            DrivenCurveFlags curveFlags = default;
            bool shouldSampleDriven = hasContext && TryGetDrivenCurveFlags(context, out curveFlags) && curveFlags.Any;

            if (driverChanged || timeChanged || _timeWentBackwards || shouldSampleDriven)
            {
                UnimatorMultiReferentialParentDebugLog.Write(
                    this,
                    "Eval.Context",
                    "weight=" + FormatDebugFloat(weight) + " " +
                    "lastDriver=" + _lastEvaluatedDriver.ToString(CultureInfo.InvariantCulture) + " " +
                    UnimatorMultiReferentialParentDebugLog.DescribeDriver(this, driverIndex) + " " +
                    DescribeEditorAnimationContext(hasContext, context) + " " +
                    "driverChanged=" + FormatDebugBool(driverChanged) + " " +
                    "timeChanged=" + FormatDebugBool(timeChanged) + " " +
                    "timeWentBackwards=" + FormatDebugBool(_timeWentBackwards) + " " +
                    "hasLastDrivenWorldPose=" + FormatDebugBool(_hasLastDrivenWorldPose) + " " +
                    "shouldSampleDriven=" + FormatDebugBool(shouldSampleDriven) + " " +
                    DescribeDrivenCurveFlags(curveFlags));
            }

            if (driverChanged)
            {
                _sampledDrivenOffset.valid = false;
                UnimatorMultiReferentialParentDebugLog.Write(
                    this,
                    "Eval.DriverChanged.KeepStoredOffset",
                    DescribeReferenceOffset("storedOffset", storedOffset));
            }

            ReferenceOffset evalOffset = storedOffset;
            if (shouldSampleDriven)
            {
                bool needResample =
                    !_sampledDrivenOffset.valid ||
                    _sampledDrivenOffset.driverIndex != driverIndex ||
                    _sampledDrivenOffset.clipInstanceId != UnimatorObjectId.Get(context.clip) ||
                    _sampledDrivenOffset.rootInstanceId != UnimatorObjectId.Get(context.root) ||
                    Mathf.Abs(_sampledDrivenOffset.time - context.time) > 0.0001f ||
                    timeChanged;

                if (needResample)
                {
                    var sampled = storedOffset;
                    CaptureReferenceOffset(reference, ref sampled, curveFlags);
                    _sampledDrivenOffset = new SampledDrivenOffset
                    {
                        valid = true,
                        driverIndex = driverIndex,
                        clipInstanceId = UnimatorObjectId.Get(context.clip),
                        rootInstanceId = UnimatorObjectId.Get(context.root),
                        time = context.time,
                        flags = curveFlags,
                        offset = sampled
                    };

                    UnimatorMultiReferentialParentDebugLog.Write(
                        this,
                        "Eval.SampleDrivenOffset",
                        "needResample=1 " +
                        DescribeDrivenCurveFlags(curveFlags) + " " +
                        DescribeReferenceOffset("sampledOffset", sampled) + " " +
                        UnimatorMultiReferentialParentDebugLog.DescribeDrivenPose(transform));
                }

                evalOffset = ApplySampledOffset(storedOffset, _sampledDrivenOffset);
            }

            // A reference can be selected more than once in one clip. UCM matches the later
            // switch to preserve continuity, which changes that reference's persistent offset.
            // Keep the offset captured by the explicit Match for the whole initial driver
            // segment, not only frame zero. The persistent offset remains available for a later
            // return to the same reference after the first actual driver switch.
            if (ShouldUseSetupOffsetForInitialDriverSegment(hasContext, context, driverIndex) &&
                TryGetSetupReferenceOffset(reference, out ReferenceOffset setupReferenceOffset))
            {
                evalOffset = setupReferenceOffset;
                UnimatorMultiReferentialParentDebugLog.Write(
                    this,
                    "Eval.InitialSetupSegment",
                    DescribeReferenceOffset("setupOffset", setupReferenceOffset));
            }
#else
            ReferenceOffset evalOffset = storedOffset;
#endif

            _lastEvaluatedDriver = driverIndex;

            Vector3 targetPosition = reference.TransformPoint(evalOffset.localPositionOffset);
            Quaternion targetRotation = NormalizeQuaternion(reference.rotation * evalOffset.localRotationOffset);
            Vector3 targetScale = Vector3.Scale(reference.lossyScale, evalOffset.scaleOffset);

            Vector3 currentPosition = transform.position;
            Quaternion currentRotation = NormalizeQuaternion(transform.rotation);
            Vector3 currentLocalScale = transform.localScale;
            bool useStableWeightBasePose = ShouldUseStableWeightBasePose(weight);
            if (useStableWeightBasePose && !_hasWeightBasePose)
                CaptureWeightBasePose();
            else if (!useStableWeightBasePose)
                InvalidateWeightBasePose();

            Vector3 basePosition = _hasWeightBasePose ? _weightBaseWorldPosition : currentPosition;
            Quaternion baseRotation = _hasWeightBasePose ? _weightBaseWorldRotation : currentRotation;
            Vector3 baseLocalScale = _hasWeightBasePose ? _weightBaseLocalScale : currentLocalScale;

            if (_position)
            {
                transform.position = weight >= FullyWeightedThreshold
                    ? targetPosition
                    : Vector3.Lerp(basePosition, targetPosition, weight);
            }

            if (_rotation)
            {
                transform.rotation = weight >= FullyWeightedThreshold
                    ? targetRotation
                    : Quaternion.Lerp(baseRotation, targetRotation, weight);
            }

            if (_scale)
            {
                Vector3 parentLossyScale = transform.parent != null ? transform.parent.lossyScale : Vector3.one;
                Vector3 desiredLocalScale = DivideScale(targetScale, parentLossyScale, currentLocalScale);
                transform.localScale = weight >= FullyWeightedThreshold
                    ? desiredLocalScale
                    : Vector3.Lerp(baseLocalScale, desiredLocalScale, weight);
            }

#if UNITY_EDITOR
            if (driverChanged || timeChanged || _timeWentBackwards || shouldSampleDriven)
            {
                UnimatorMultiReferentialParentDebugLog.Write(
                    this,
                    "Eval.Result",
                    "weight=" + FormatDebugFloat(weight) + " " +
                    "useStableWeightBasePose=" + FormatDebugBool(useStableWeightBasePose) + " " +
                    DescribeReferenceOffset("evalOffset", evalOffset) + " " +
                    "targetPos=" + UnimatorMultiReferentialParentDebugLog.FormatVector(targetPosition) + " " +
                    "targetRot=" + UnimatorMultiReferentialParentDebugLog.FormatQuaternion(targetRotation) + " " +
                    "targetScale=" + UnimatorMultiReferentialParentDebugLog.FormatVector(targetScale) + " " +
                    UnimatorMultiReferentialParentDebugLog.DescribeDrivenPose(transform));
            }

            _hasLastDrivenWorldPose = true;
            _lastDrivenWorldPosition = transform.position;
            _lastDrivenWorldRotation = NormalizeQuaternion(transform.rotation);
            _lastDrivenWorldScale = transform.lossyScale;
#endif
        }

        bool HasValidActiveReference()
        {
            if (_referenceObjects == null || _referenceObjects.Count == 0)
                return false;

            int driverIndex = ClampDriverIndex(_driver);
            if (_referenceOffsets == null || driverIndex < 0 || driverIndex >= _referenceOffsets.Length)
                return false;

            return CanUseReferenceObject(_referenceObjects[driverIndex]);
        }

        void CaptureReferenceOffset(Transform reference, ref ReferenceOffset offset)
        {
            offset.reference = reference;
            offset.localPositionOffset = reference.InverseTransformPoint(transform.position);
            offset.localRotationOffset = NormalizeQuaternion(Quaternion.Inverse(reference.rotation) * transform.rotation);
            offset.scaleOffset = ComputeScaleOffset(reference.lossyScale, transform.lossyScale);
        }

#if UNITY_EDITOR
        void CaptureReferenceOffset(Transform reference, ref ReferenceOffset offset, DrivenCurveFlags flags)
        {
            offset.reference = reference;
            if (flags.position)
                offset.localPositionOffset = reference.InverseTransformPoint(transform.position);
            if (flags.rotation)
                offset.localRotationOffset = NormalizeQuaternion(Quaternion.Inverse(reference.rotation) * transform.rotation);
            if (flags.scale)
                offset.scaleOffset = ComputeScaleOffset(reference.lossyScale, transform.lossyScale);
        }

        void CaptureReferenceOffsetFromPose(
            Transform reference,
            Vector3 drivenWorldPosition,
            Quaternion drivenWorldRotation,
            Vector3 drivenWorldScale,
            ref ReferenceOffset offset)
        {
            offset.reference = reference;
            offset.localPositionOffset = reference.InverseTransformPoint(drivenWorldPosition);
            offset.localRotationOffset = NormalizeQuaternion(Quaternion.Inverse(reference.rotation) * drivenWorldRotation);
            offset.scaleOffset = ComputeScaleOffset(reference.lossyScale, drivenWorldScale);
        }

        static ReferenceOffset ApplySampledOffset(ReferenceOffset baseOffset, SampledDrivenOffset sampled)
        {
            if (!sampled.valid)
                return baseOffset;

            if (sampled.flags.position)
                baseOffset.localPositionOffset = sampled.offset.localPositionOffset;
            if (sampled.flags.rotation)
                baseOffset.localRotationOffset = sampled.offset.localRotationOffset;
            if (sampled.flags.scale)
                baseOffset.scaleOffset = sampled.offset.scaleOffset;

            return baseOffset;
        }

        bool ShouldUseSetupOffsetForInitialDriverSegment(
            bool hasContext,
            EditorAnimationContext context,
            int driverIndex)
        {
            if (!hasContext || !_hasSetupPose || context.clip == null || context.root == null)
                return false;
            if (driverIndex != ClampDriverIndex(_setupDriver))
                return false;
            if (context.time < -0.0001f)
                return false;

            string path = AnimationUtility.CalculateTransformPath(transform, context.root.transform);
            var binding = EditorCurveBinding.FloatCurve(
                path,
                typeof(UnimatorMultiReferentialParentConstraint),
                "_driver");
            AnimationCurve driverCurve = AnimationUtility.GetEditorCurve(context.clip, binding);
            if (driverCurve == null || driverCurve.length == 0)
                return true;

            int setupDriver = ClampDriverIndex(_setupDriver);
            Keyframe[] keys = driverCurve.keys;
            for (int i = 0; i < keys.Length; i++)
            {
                int keyedDriver = ClampDriverIndex(Mathf.RoundToInt(keys[i].value));
                if (keyedDriver == setupDriver)
                    continue;

                return context.time + 0.0001f < keys[i].time;
            }

            return true;
        }

        bool TryGetSetupReferenceOffset(Transform reference, out ReferenceOffset offset)
        {
            if (_hasSetupReferenceOffset && _setupReferenceOffset.reference == reference)
            {
                offset = _setupReferenceOffset;
                return true;
            }

            // Backward compatibility for scenes matched before the dedicated setup offset was
            // introduced. Frame zero can reconstruct the missing value from the immutable setup
            // pose and the sampled setup reference. Store it in the animation-session snapshot so
            // the normal pre-sample restore cannot discard it on frame one.
            if (!TryGetEditorAnimationContext(out EditorAnimationContext context) ||
                !IsDisplayedFrameZero(context) ||
                !TryBuildSetupPoseOffset(reference, out offset))
            {
                offset = default;
                return false;
            }

            _setupReferenceOffset = offset;
            _hasSetupReferenceOffset = true;
            if (_hasAnimationModeSetupSnapshot)
            {
                _animationModeSetupReferenceOffset = offset;
                _animationModeHasSetupReferenceOffset = true;
            }

            return true;
        }

        static bool IsDisplayedFrameZero(EditorAnimationContext context)
        {
            float frameRate = context.clip.frameRate > 0f ? context.clip.frameRate : 60f;
            float displayedFrameZeroEnd = 0.5f / Mathf.Max(1f, frameRate);
            return context.time >= -0.0001f && context.time <= displayedFrameZeroEnd + 0.0001f;
        }

        bool TryBuildSetupPoseOffset(Transform reference, out ReferenceOffset offset)
        {
            offset = new ReferenceOffset
            {
                reference = reference,
                localPositionOffset = Vector3.zero,
                localRotationOffset = Quaternion.identity,
                scaleOffset = Vector3.one
            };

            if (!_hasSetupPose || !CanUseReferenceObject(reference))
                return false;

            Transform parent = transform.parent;
            Vector3 worldPosition = parent != null
                ? parent.TransformPoint(_setupLocalPosition)
                : _setupLocalPosition;
            Quaternion worldRotation = parent != null
                ? NormalizeQuaternion(parent.rotation * _setupLocalRotation)
                : NormalizeQuaternion(_setupLocalRotation);
            Vector3 worldScale = parent != null
                ? Vector3.Scale(parent.lossyScale, _setupLocalScale)
                : _setupLocalScale;

            CaptureReferenceOffsetFromPose(
                reference,
                worldPosition,
                worldRotation,
                worldScale,
                ref offset);
            return true;
        }
#endif

        static Vector3 ComputeScaleOffset(Vector3 referenceScale, Vector3 drivenScale)
        {
            return new Vector3(
                Mathf.Abs(referenceScale.x) > Mathf.Epsilon ? drivenScale.x / referenceScale.x : 1f,
                Mathf.Abs(referenceScale.y) > Mathf.Epsilon ? drivenScale.y / referenceScale.y : 1f,
                Mathf.Abs(referenceScale.z) > Mathf.Epsilon ? drivenScale.z / referenceScale.z : 1f
            );
        }

        static Vector3 DivideScale(Vector3 numerator, Vector3 denominator, Vector3 fallback)
        {
            return new Vector3(
                Mathf.Abs(denominator.x) > Mathf.Epsilon ? numerator.x / denominator.x : fallback.x,
                Mathf.Abs(denominator.y) > Mathf.Epsilon ? numerator.y / denominator.y : fallback.y,
                Mathf.Abs(denominator.z) > Mathf.Epsilon ? numerator.z / denominator.z : fallback.z
            );
        }

        static Quaternion NormalizeQuaternion(Quaternion value)
        {
            float magnitude = Mathf.Sqrt(
                value.x * value.x +
                value.y * value.y +
                value.z * value.z +
                value.w * value.w);

            if (magnitude < QuaternionMagnitudeEpsilon)
                return Quaternion.identity;

            float inv = 1f / magnitude;
            return new Quaternion(
                value.x * inv,
                value.y * inv,
                value.z * inv,
                value.w * inv);
        }

        bool CanUseReferenceObject(Transform reference)
        {
            if (reference == null)
                return false;
            if (reference == transform)
                return false;
            if (reference.IsChildOf(transform))
                return false;

            return true;
        }

        int ClampDriverIndex(int index)
        {
            int count = _referenceObjects != null ? _referenceObjects.Count : 0;
            if (count <= 0)
                return 0;

            return Mathf.Clamp(index, 0, count - 1);
        }

        bool OffsetsMatchReferences()
        {
            if (_referenceObjects == null)
                return false;
            if (_referenceOffsets == null || _referenceOffsets.Length != _referenceObjects.Count)
                return false;

            for (int i = 0; i < _referenceObjects.Count; i++)
            {
                if (_referenceOffsets[i].reference != _referenceObjects[i])
                    return false;
            }

            return true;
        }

        void EnsureSnapInitializedForCurrentReferences()
        {
            _referenceObjects ??= new List<Transform>();

            if (_snapInitializedForCurrentRefs && OffsetsMatchReferences())
                return;

            if (OffsetsMatchReferences())
            {
                _snapInitializedForCurrentRefs = true;
                return;
            }

            // Changing the reference list must not silently redefine Setup Pose. New/replaced
            // references are matched from the current pose, while the explicit Snap command is
            // the only operation that captures a new setup snapshot.
            RebuildReferenceOffsets(captureSetupPose: false);
        }

        void InvalidateSetup()
        {
            _referenceOffsets = null;
            _snapInitializedForCurrentRefs = false;
            InvalidateWeightBasePose();
#if UNITY_EDITOR
            _sampledDrivenOffset.valid = false;
            _hasCachedCurveFlags = false;
#endif
        }

        public void SetGizmoDrivenOverride(Transform driven)
        {
            _gizmoDrivenOverride = driven;
        }

        Transform TryResolveGizmoDrivenFromChildren()
        {
            Transform self = transform;
            if (self == null)
                return null;

            if (self.childCount == 1)
                return self.GetChild(0);

            string name = self.name;
            if (string.IsNullOrEmpty(name))
                return null;

            const string suffix = "_MRef";
            if (!name.EndsWith(suffix, StringComparison.Ordinal))
                return null;

            string baseName = name.Substring(0, name.Length - suffix.Length);
            for (int i = 0; i < self.childCount; i++)
            {
                Transform child = self.GetChild(i);
                if (child != null && string.Equals(child.name, baseName, StringComparison.Ordinal))
                    return child;
            }

            return null;
        }

        static bool ShouldUseStableWeightBasePose(float weight)
        {
            if (Application.isPlaying)
                return false;
#if UNITY_EDITOR
            if (AnimationMode.InAnimationMode())
                return false;
#endif

            return Mathf.Clamp01(weight) < FullyWeightedThreshold;
        }

        void CaptureWeightBasePose()
        {
            _weightBaseWorldPosition = transform.position;
            _weightBaseWorldRotation = NormalizeQuaternion(transform.rotation);
            _weightBaseLocalScale = transform.localScale;
            _hasWeightBasePose = true;
        }

        void CaptureSetupPoseFromCurrent()
        {
            Transform driven = transform;
            if (driven == null)
            {
                _hasSetupPose = false;
                return;
            }

            _setupDriver = ClampDriverIndex(_driver);
            _setupLocalPosition = driven.localPosition;
            _setupLocalRotation = NormalizeQuaternion(driven.localRotation);
            _setupLocalScale = driven.localScale;

            Transform setupDriven = GizmoDriven;
            if (setupDriven != null && setupDriven != driven && setupDriven.parent == driven)
            {
                _setupDrivenTransform = setupDriven;
                _setupDrivenLocalPosition = setupDriven.localPosition;
                _setupDrivenLocalRotation = NormalizeQuaternion(setupDriven.localRotation);
                _setupDrivenLocalScale = setupDriven.localScale;
            }
            else
            {
                _setupDrivenTransform = null;
                _setupDrivenLocalPosition = Vector3.zero;
                _setupDrivenLocalRotation = Quaternion.identity;
                _setupDrivenLocalScale = Vector3.one;
            }

            _hasSetupPose = true;
        }

        void CaptureSetupReferenceOffsetFromCurrentOffsets()
        {
            ClearSetupReferenceOffset();
            if (!_hasSetupPose || _referenceOffsets == null)
                return;

            int setupDriver = ClampDriverIndex(_setupDriver);
            if (setupDriver < 0 || setupDriver >= _referenceOffsets.Length)
                return;

            Transform reference = GetReferenceObject(setupDriver);
            ReferenceOffset offset = _referenceOffsets[setupDriver];
            if (!CanUseReferenceObject(reference) || offset.reference != reference)
                return;

            _setupReferenceOffset = offset;
            _hasSetupReferenceOffset = true;
        }

        void ClearSetupReferenceOffset()
        {
            _hasSetupReferenceOffset = false;
            _setupReferenceOffset = new ReferenceOffset
            {
                reference = null,
                localPositionOffset = Vector3.zero,
                localRotationOffset = Quaternion.identity,
                scaleOffset = Vector3.one
            };
        }

        void InvalidateWeightBasePose()
        {
            _hasWeightBasePose = false;
            _weightBaseWorldPosition = Vector3.zero;
            _weightBaseWorldRotation = Quaternion.identity;
            _weightBaseLocalScale = Vector3.one;
        }

#if UNITY_EDITOR
        void CaptureAnimationModeSetupSnapshot()
        {
            _animationModeHasSetupPose = _hasSetupPose;
            _animationModeSetupDriver = _setupDriver;
            _animationModeSetupLocalPosition = _setupLocalPosition;
            _animationModeSetupLocalRotation = NormalizeQuaternion(_setupLocalRotation);
            _animationModeSetupLocalScale = _setupLocalScale;
            _animationModeSetupDrivenTransform = _setupDrivenTransform;
            _animationModeSetupDrivenLocalPosition = _setupDrivenLocalPosition;
            _animationModeSetupDrivenLocalRotation = NormalizeQuaternion(_setupDrivenLocalRotation);
            _animationModeSetupDrivenLocalScale = _setupDrivenLocalScale;
            _animationModeHasSetupReferenceOffset = _hasSetupReferenceOffset;
            _animationModeSetupReferenceOffset = _setupReferenceOffset;
            _hasAnimationModeSetupSnapshot = true;
        }

        void RestoreAnimationModeSetupSnapshot()
        {
            if (!_hasAnimationModeSetupSnapshot)
                return;

            _hasSetupPose = _animationModeHasSetupPose;
            _setupDriver = _animationModeSetupDriver;
            _setupLocalPosition = _animationModeSetupLocalPosition;
            _setupLocalRotation = _animationModeSetupLocalRotation;
            _setupLocalScale = _animationModeSetupLocalScale;
            _setupDrivenTransform = _animationModeSetupDrivenTransform;
            _setupDrivenLocalPosition = _animationModeSetupDrivenLocalPosition;
            _setupDrivenLocalRotation = _animationModeSetupDrivenLocalRotation;
            _setupDrivenLocalScale = _animationModeSetupDrivenLocalScale;
            _hasSetupReferenceOffset = _animationModeHasSetupReferenceOffset;
            _setupReferenceOffset = _animationModeSetupReferenceOffset;
        }

        void ClearAnimationModeSetupSnapshot()
        {
            _hasAnimationModeSetupSnapshot = false;
            _animationModeHasSetupPose = false;
            _animationModeSetupDriver = 0;
            _animationModeSetupLocalPosition = Vector3.zero;
            _animationModeSetupLocalRotation = Quaternion.identity;
            _animationModeSetupLocalScale = Vector3.one;
            _animationModeSetupDrivenTransform = null;
            _animationModeSetupDrivenLocalPosition = Vector3.zero;
            _animationModeSetupDrivenLocalRotation = Quaternion.identity;
            _animationModeSetupDrivenLocalScale = Vector3.one;
            _animationModeHasSetupReferenceOffset = false;
            _animationModeSetupReferenceOffset = default;
        }

        void CaptureAnimationModeBasePoseFromCurrent()
        {
            _animationModeDriver = _driver;
            _animationModeLocalPosition = transform.localPosition;
            _animationModeLocalRotation = NormalizeQuaternion(transform.localRotation);
            _animationModeLocalScale = transform.localScale;
            _hasAnimationModeBasePose = true;
        }

        void RestoreAnimationModeTransformPose()
        {
            if (!_hasAnimationModeBasePose)
                return;

            transform.localPosition = _animationModeLocalPosition;
            transform.localRotation = _animationModeLocalRotation;
            transform.localScale = _animationModeLocalScale;
        }

        void ClearAnimationModeBasePose()
        {
            _hasAnimationModeBasePose = false;
            _animationModeDriver = 0;
            _animationModeLocalPosition = Vector3.zero;
            _animationModeLocalRotation = Quaternion.identity;
            _animationModeLocalScale = Vector3.one;
        }

        bool RegisterEditorAnimationSample(bool hasContext, EditorAnimationContext context)
        {
            if (!hasContext)
            {
                if (_wasInEditorAnimationContext)
                    ResetEditorAnimationTransientState();

                _wasInEditorAnimationContext = false;
                _timeWentBackwards = false;
                return false;
            }

            int clipInstanceId = UnimatorObjectId.Get(context.clip);
            int rootInstanceId = UnimatorObjectId.Get(context.root);

            bool contextChanged =
                !_wasInEditorAnimationContext ||
                clipInstanceId != _lastEditorAnimationContextClipInstanceId ||
                rootInstanceId != _lastEditorAnimationContextRootInstanceId;

            if (contextChanged)
                ResetEditorAnimationTransientState();

            _wasInEditorAnimationContext = true;
            _lastEditorAnimationContextClipInstanceId = clipInstanceId;
            _lastEditorAnimationContextRootInstanceId = rootInstanceId;

            bool hadPreviousTime = _hasLastEditorAnimationSampleTime;
            float previousTime = _lastEditorAnimationSampleTime;
            bool changed = !hadPreviousTime || Mathf.Abs(context.time - previousTime) > 0.0001f;
            _timeWentBackwards = hadPreviousTime && context.time + 0.0001f < previousTime;
            _hasLastEditorAnimationSampleTime = true;
            _lastEditorAnimationSampleTime = context.time;

            if (changed)
                _sampledDrivenOffset.valid = false;
            if (_timeWentBackwards)
                _hasLastDrivenWorldPose = false;

            if (contextChanged || changed || _timeWentBackwards)
            {
                UnimatorMultiReferentialParentDebugLog.Write(
                    this,
                    "EditorSample.State",
                    DescribeEditorAnimationContext(true, context) + " " +
                    "contextChanged=" + FormatDebugBool(contextChanged) + " " +
                    "timeChanged=" + FormatDebugBool(changed) + " " +
                    "timeWentBackwards=" + FormatDebugBool(_timeWentBackwards) + " " +
                    "previousTime=" + (hadPreviousTime ? FormatDebugFloat(previousTime) : "none"));
            }

            return changed || contextChanged;
        }

        void ResetEditorAnimationTransientState()
        {
            _hasLastEditorAnimationSampleTime = false;
            _lastEditorAnimationSampleTime = 0f;
            _sampledDrivenOffset.valid = false;
            _hasCachedCurveFlags = false;
            _hasLastDrivenWorldPose = false;
            _timeWentBackwards = false;
        }

        bool TryGetEditorAnimationContext(out EditorAnimationContext context)
        {
            context = default;

            if (Application.isPlaying || !AnimationMode.InAnimationMode())
                return false;

            if (!TryGetAnimationWindowStateType(out Type animationWindowStateType))
                return false;

            UnityEngine.Object[] states = Resources.FindObjectsOfTypeAll(animationWindowStateType);
            if (states == null || states.Length == 0)
                return false;

            Transform driven = Driven;
            for (int i = 0; i < states.Length; i++)
            {
                object state = states[i];
                if (!TryBuildEditorAnimationContext(state, driven, out context))
                    continue;

                return true;
            }

            return false;
        }

        static bool TryBuildEditorAnimationContext(object state, Transform driven, out EditorAnimationContext context)
        {
            context = default;
            if (state == null || driven == null)
                return false;

            AnimationClip clip = GetReflectedObjectProperty<AnimationClip>(state, ref s_AnimationWindowStateActiveClipProperty, "activeAnimationClip");
            GameObject root = GetReflectedObjectProperty<GameObject>(state, ref s_AnimationWindowStateActiveRootProperty, "activeRootGameObject");
            if (!clip || root == null)
                return false;

            Transform rootTransform = root.transform;
            if (rootTransform == null || (driven != rootTransform && !driven.IsChildOf(rootTransform)))
                return false;

            object controlInterface = GetReflectedObjectProperty<object>(state, ref s_AnimationWindowStateControlInterfaceProperty, "controlInterface");
            bool previewing = GetReflectedBoolProperty(controlInterface, ref s_AnimationWindowControlPreviewingProperty, "previewing");
            bool recording = GetReflectedBoolProperty(controlInterface, ref s_AnimationWindowControlRecordingProperty, "recording");
            bool playing = GetReflectedBoolProperty(controlInterface, ref s_AnimationWindowControlPlayingProperty, "playing");
            if (!previewing && !recording)
                return false;

            if (!TryGetReflectedFloatProperty(state, ref s_AnimationWindowStateCurrentTimeProperty, "currentTime", out float time))
                return false;

            context = new EditorAnimationContext
            {
                clip = clip,
                root = root,
                time = time,
                previewing = previewing,
                recording = recording,
                playing = playing
            };
            return true;
        }

        static bool TryGetAnimationWindowStateType(out Type type)
        {
            if (s_AnimationWindowStateType != null)
            {
                type = s_AnimationWindowStateType;
                return true;
            }

#if UNITY_6000_5_OR_NEWER
            IReadOnlyList<Assembly> assemblies = UnityEngine.Assemblies.CurrentAssemblies.GetLoadedAssemblies();
#else
            IReadOnlyList<Assembly> assemblies = AppDomain.CurrentDomain.GetAssemblies();
#endif
            for (int i = 0; i < assemblies.Count; i++)
            {
                type = assemblies[i].GetType("Unimator.Editor.Internal.AnimationWindowState", false);
                if (type == null)
                    continue;

                s_AnimationWindowStateType = type;
                return true;
            }

            type = null;
            return false;
        }

        static T GetReflectedObjectProperty<T>(object source, ref PropertyInfo cachedProperty, string propertyName) where T : class
        {
            if (source == null || string.IsNullOrEmpty(propertyName))
                return null;

            cachedProperty ??= source.GetType().GetProperty(propertyName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (cachedProperty == null)
                return null;

            return cachedProperty.GetValue(source, null) as T;
        }

        static bool GetReflectedBoolProperty(object source, ref PropertyInfo cachedProperty, string propertyName)
        {
            if (source == null || string.IsNullOrEmpty(propertyName))
                return false;

            cachedProperty ??= source.GetType().GetProperty(propertyName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (cachedProperty == null)
                return false;

            object value = cachedProperty.GetValue(source, null);
            return value is bool boolValue && boolValue;
        }

        static bool TryGetReflectedFloatProperty(object source, ref PropertyInfo cachedProperty, string propertyName, out float value)
        {
            value = 0f;
            if (source == null || string.IsNullOrEmpty(propertyName))
                return false;

            cachedProperty ??= source.GetType().GetProperty(propertyName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (cachedProperty == null)
                return false;

            object rawValue = cachedProperty.GetValue(source, null);
            switch (rawValue)
            {
                case float floatValue:
                    value = floatValue;
                    return true;
                case double doubleValue:
                    value = (float)doubleValue;
                    return true;
                default:
                    return false;
            }
        }

        bool TryGetDrivenCurveFlags(EditorAnimationContext context, out DrivenCurveFlags flags)
        {
            flags = default;
            if (context.clip == null || context.root == null)
                return false;

            string path = AnimationUtility.CalculateTransformPath(transform, context.root.transform);
            int clipId = UnimatorObjectId.Get(context.clip);
            int rootId = UnimatorObjectId.Get(context.root);
            if (_hasCachedCurveFlags &&
                _cachedCurveClipInstanceId == clipId &&
                _cachedCurveRootInstanceId == rootId &&
                string.Equals(_cachedCurvePath, path, StringComparison.Ordinal))
            {
                flags = _cachedCurveFlags;
                return flags.Any;
            }

            var bindings = AnimationUtility.GetCurveBindings(context.clip);
            for (int i = 0; i < bindings.Length; i++)
            {
                var binding = bindings[i];
                if (!string.Equals(binding.path, path, StringComparison.Ordinal))
                    continue;
                if (binding.type != typeof(Transform))
                    continue;

                string prop = binding.propertyName;
                if (string.IsNullOrEmpty(prop))
                    continue;

                if (prop.StartsWith("m_LocalPosition", StringComparison.Ordinal))
                    flags.position = true;
                else if (prop.StartsWith("m_LocalRotation", StringComparison.Ordinal) ||
                         prop.IndexOf("LocalEulerAngles", StringComparison.OrdinalIgnoreCase) >= 0)
                    flags.rotation = true;
                else if (prop.StartsWith("m_LocalScale", StringComparison.Ordinal))
                    flags.scale = true;
            }

            _cachedCurveClipInstanceId = clipId;
            _cachedCurveRootInstanceId = rootId;
            _cachedCurvePath = path;
            _cachedCurveFlags = flags;
            _hasCachedCurveFlags = true;
            return flags.Any;
        }

        string DescribeReferenceOffset(string label, ReferenceOffset offset)
        {
            return string.Concat(
                label,
                "Ref=",
                UnimatorMultiReferentialParentDebugLog.DescribeTransform(offset.reference),
                " ",
                label,
                "LocalPos=",
                UnimatorMultiReferentialParentDebugLog.FormatVector(offset.localPositionOffset),
                " ",
                label,
                "LocalRot=",
                UnimatorMultiReferentialParentDebugLog.FormatQuaternion(offset.localRotationOffset),
                " ",
                label,
                "Scale=",
                UnimatorMultiReferentialParentDebugLog.FormatVector(offset.scaleOffset));
        }

        static string DescribeEditorAnimationContext(bool hasContext, EditorAnimationContext context)
        {
            if (!hasContext)
                return "ctx=none";

            return string.Concat(
                "ctxClip=",
                context.clip != null ? context.clip.name : "null",
                "#",
                UnimatorObjectId.Get(context.clip).ToString(CultureInfo.InvariantCulture),
                " ctxRoot=",
                context.root != null ? context.root.name : "null",
                "#",
                UnimatorObjectId.Get(context.root).ToString(CultureInfo.InvariantCulture),
                " ctxTime=",
                FormatDebugFloat(context.time),
                " playing=",
                FormatDebugBool(context.playing),
                " recording=",
                FormatDebugBool(context.recording),
                " previewing=",
                FormatDebugBool(context.previewing));
        }

        static string DescribeDrivenCurveFlags(DrivenCurveFlags flags)
        {
            return string.Concat(
                "curves=",
                FormatDebugBool(flags.Any),
                " pos=",
                FormatDebugBool(flags.position),
                " rot=",
                FormatDebugBool(flags.rotation),
                " scale=",
                FormatDebugBool(flags.scale));
        }
#else
        void ResetEditorAnimationTransientState()
        {
            // for editor test
        }
#endif

        static string FormatDebugFloat(float value)
        {
            return value.ToString("F5", CultureInfo.InvariantCulture);
        }

        static string FormatDebugBool(bool value)
        {
            return value ? "1" : "0";
        }
    }

#if UNITY_6000_5_OR_NEWER
    // The channel belongs to the editor-wide debug log registry
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    public static class UnimatorMultiReferentialParentDebugLog
    {
#if UNITY_EDITOR
        static readonly UnimatorDebugLogChannel s_Channel =
            UnimatorDebugLogService.RegisterChannel(
                "constraint-mref-parent",
                "Constraint MRef Parent",
                "constraint-mref-parent.udbg");

        public static void Write(UnimatorMultiReferentialParentConstraint constraint, string eventName, string details = null)
        {
            if (s_Channel == null || !s_Channel.CanWrite)
                return;

            s_Channel.WriteInstant(eventName, DescribeConstraint(constraint) + " " + (details ?? string.Empty));
        }

        public static string DescribeDriver(UnimatorMultiReferentialParentConstraint constraint, int driverIndex)
        {
            if (constraint == null)
                return "constraint=null";

            Transform reference = constraint.GetReferenceObject(driverIndex);
            return string.Concat(
                "driver=",
                driverIndex.ToString(CultureInfo.InvariantCulture),
                " storedDriver=",
                constraint.Driver.ToString(CultureInfo.InvariantCulture),
                " activeReference=",
                DescribeTransform(reference));
        }

        public static string DescribeDrivenPose(Transform driven)
        {
            if (driven == null)
                return "driven=null";

            return string.Concat(
                "driven=",
                DescribeTransform(driven),
                " parent=",
                DescribeTransform(driven.parent),
                " worldPos=",
                FormatVector(driven.position),
                " worldRot=",
                FormatQuaternion(driven.rotation),
                " lossyScale=",
                FormatVector(driven.lossyScale),
                " localPos=",
                FormatVector(driven.localPosition),
                " localRot=",
                FormatQuaternion(driven.localRotation),
                " localScale=",
                FormatVector(driven.localScale));
        }

        public static string DescribeTransform(Transform transform)
        {
            if (transform == null)
                return "null";

            return string.Concat(
                "'",
                transform.name,
                "'#",
                UnimatorObjectId.Get(transform).ToString(CultureInfo.InvariantCulture),
                " path=",
                GetHierarchyPath(transform));
        }

        public static string FormatVector(Vector3 value)
        {
            return string.Concat(
                "(",
                value.x.ToString("F5", CultureInfo.InvariantCulture),
                ",",
                value.y.ToString("F5", CultureInfo.InvariantCulture),
                ",",
                value.z.ToString("F5", CultureInfo.InvariantCulture),
                ")");
        }

        public static string FormatQuaternion(Quaternion value)
        {
            return string.Concat(
                "(",
                value.x.ToString("F5", CultureInfo.InvariantCulture),
                ",",
                value.y.ToString("F5", CultureInfo.InvariantCulture),
                ",",
                value.z.ToString("F5", CultureInfo.InvariantCulture),
                ",",
                value.w.ToString("F5", CultureInfo.InvariantCulture),
                ")");
        }

        static string DescribeConstraint(UnimatorMultiReferentialParentConstraint constraint)
        {
            if (constraint == null)
                return "constraint=null";

            return string.Concat(
                "constraint=",
                DescribeTransform(constraint.transform),
                " active=",
                constraint.Active ? "1" : "0",
                " hasSetup=",
                constraint.HasSetupPose ? "1" : "0",
                " refs=",
                constraint.ReferenceCount.ToString(CultureInfo.InvariantCulture));
        }

        static string GetHierarchyPath(Transform transform)
        {
            if (transform == null)
                return "null";

            var stack = new Stack<string>();
            Transform current = transform;
            while (current != null)
            {
                stack.Push(current.name);
                current = current.parent;
            }

            return string.Join("/", stack.ToArray());
        }
#else
        public static void Write(UnimatorMultiReferentialParentConstraint constraint, string eventName, string details = null)
        {
        }

        public static string DescribeDriver(UnimatorMultiReferentialParentConstraint constraint, int driverIndex)
        {
            return string.Empty;
        }

        public static string DescribeDrivenPose(Transform driven)
        {
            return string.Empty;
        }

        public static string DescribeTransform(Transform transform)
        {
            return string.Empty;
        }

        public static string FormatVector(Vector3 value)
        {
            return value.ToString();
        }

        public static string FormatQuaternion(Quaternion value)
        {
            return value.ToString();
        }
#endif
    }
}
