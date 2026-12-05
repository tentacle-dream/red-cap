using System;
using System.Collections.Generic;
using UnityEngine;
#if UNITY_EDITOR
using System.Globalization;
using System.Reflection;
using UnityEditor;
#endif

namespace Unimator.ConstraintManaher
{
    [AddComponentMenu("Unimator/Constraints/Spine")]
    [DisallowMultipleComponent]
#if UNITY_6000_5_OR_NEWER
    // The queued Undo flag must stay paired with its pending editor delay callback
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    public sealed class UnimatorSpineConstraint : UnimatorConstraint, IUnimatorConstraintSnap
    {
        const float Epsilon = 1e-8f;

        [Header("References")]
        [SerializeField] private List<Transform> _spineBones = new List<Transform>();
        [SerializeField] private Transform _target;
        [SerializeField] private Transform _worldUpObject;

        [Header("Axes (Local)")]
        [SerializeField] private Vector3 _localAimAxis = Vector3.forward;
        [SerializeField] private Vector3 _localUpAxis = Vector3.up;

        [Header("Options")]
        [SerializeField] private bool _maintainOffset = true;
        [SerializeField, Range(0f, 1f)] private float _clampWeight = 0.5f;
        [SerializeField, Range(0f, 360f)] private float _clampMaxAngle = 180f;
        [SerializeField, Range(0, 4)] private int _clampSmoothing = 2;
        [SerializeField] private AnimationCurve _spineWeightCurve = new AnimationCurve(
            new Keyframe(0f, 0.3f),
            new Keyframe(1f, 1f));

        [Header("Gizmo")]
        [SerializeField] private bool _drawGizmo = true;
        [SerializeField, Min(0.0001f)] private float _gizmoSize = 0.03f;
        [SerializeField, Range(0.02f, 1f)] private float _gizmoRingWidth = 0.2f;
        [SerializeField, Range(8, 128)] private int _gizmoDetails = 48;
        [SerializeField] private Color _gizmoColor = new Color(0.2f, 0.8f, 1f, 1f);

        [SerializeField, HideInInspector] private bool _hasSetupPose;
        [SerializeField, HideInInspector] private Transform[] _setupBones;
        [SerializeField, HideInInspector] private Vector3[] _setupLocalPositions;
        [SerializeField, HideInInspector] private Quaternion[] _setupLocalRotations;
        [SerializeField, HideInInspector] private Quaternion[] _setupWorldRotations;
        [SerializeField, HideInInspector] private Transform _setupTarget;
        [SerializeField, HideInInspector] private Vector3 _setupTargetLocalPosition;
        [SerializeField, HideInInspector] private Quaternion _setupTargetLocalRotation = Quaternion.identity;
        [SerializeField, HideInInspector] private Vector3 _setupTargetLocalEulerHint;
        [SerializeField, HideInInspector] private bool _hasSetupTargetPose;
        [System.NonSerialized] private Vector3 _accumulatedControlEuler;
        [System.NonSerialized] private Vector3 _effectiveControlEuler;
        [System.NonSerialized] private Vector3 _lastFrameControlDeltaEuler;
        [System.NonSerialized] private Vector3 _lastObservedTargetLocalEuler;
        [System.NonSerialized] private bool _hasObservedTargetRotation;

        // V2 placeholders. Keep serialized so the component can evolve without data migration.
        [SerializeField, HideInInspector] private Transform _pelvisGoal;
        [SerializeField, HideInInspector] private Transform _chestGoal;
        [SerializeField, HideInInspector] private Transform _headGoal;
        [SerializeField, HideInInspector] private float _pelvisGoalWeight;
        [SerializeField, HideInInspector] private float _chestGoalWeight;
        [SerializeField, HideInInspector] private float _headGoalWeight;

        [System.NonSerialized] private bool _pipelineCanEvaluate;
        [System.NonSerialized] private readonly List<Transform> _effectiveBones = new List<Transform>(8);
        [System.NonSerialized] private Quaternion[] _pipelineBaseWorldRotations;
        [System.NonSerialized] private float[] _pipelineDistributionWeights;
        [System.NonSerialized] private Transform[] _lastAppliedBones;
        [System.NonSerialized] private Transform[] _lastAppliedParents;
        [System.NonSerialized] private Quaternion[] _lastAppliedBaseLocalRotations;
        [System.NonSerialized] private Quaternion[] _lastAppliedSnapshotLocalRotations;
        [System.NonSerialized] private bool _hasLastAppliedContribution;
#if UNITY_EDITOR
        [System.NonSerialized] private bool _restoreSetupPosePending;
        [System.NonSerialized] private bool _restoreEditPosePending;
        [System.NonSerialized] private bool _wasInAnimationMode;
        static bool s_UndoRefreshQueued;
#endif

        public IList<Transform> SpineBones => _spineBones;

        public Transform Target
        {
            get => _target;
            set
            {
                if (_target == value)
                    return;

                _target = value;
                InvalidateCachedState();
            }
        }

        public Transform WorldUpObject
        {
            get => _worldUpObject;
            set
            {
                if (_worldUpObject == value)
                    return;

                _worldUpObject = value;
                InvalidateCachedState();
            }
        }

        public Vector3 LocalAimAxis
        {
            get => _localAimAxis;
            set
            {
                if (_localAimAxis == value)
                    return;

                _localAimAxis = value;
                InvalidateCachedState();
            }
        }

        public Vector3 LocalUpAxis
        {
            get => _localUpAxis;
            set
            {
                if (_localUpAxis == value)
                    return;

                _localUpAxis = value;
                InvalidateCachedState();
            }
        }

        public bool MaintainOffset
        {
            get => _maintainOffset;
            set
            {
                if (_maintainOffset == value)
                    return;

                _maintainOffset = value;
                InvalidateSetupPose();
            }
        }

        public float ClampWeight
        {
            get => _clampWeight;
            set => _clampWeight = Mathf.Clamp01(value);
        }

        public int ClampSmoothing
        {
            get => _clampSmoothing;
            set => _clampSmoothing = Mathf.Clamp(value, 0, 4);
        }

        public float ClampMaxAngle
        {
            get => _clampMaxAngle;
            set => _clampMaxAngle = Mathf.Clamp(value, 0f, 360f);
        }

        public AnimationCurve SpineWeightCurve
        {
            get => _spineWeightCurve;
            set
            {
                _spineWeightCurve = value ?? CreateDefaultWeightCurve();
                InvalidateCachedState();
            }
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

        public float GizmoRingWidth
        {
            get => _gizmoRingWidth;
            set => _gizmoRingWidth = Mathf.Clamp(value, 0.02f, 1f);
        }

        public int GizmoDetails
        {
            get => _gizmoDetails;
            set => _gizmoDetails = Mathf.Clamp(value, 8, 128);
        }

        public Color GizmoColor
        {
            get => _gizmoColor;
            set => _gizmoColor = value;
        }

        void Reset()
        {
            _localAimAxis = Vector3.forward;
            _localUpAxis = Vector3.up;
            _maintainOffset = true;
            _clampWeight = 0.5f;
            _clampMaxAngle = 180f;
            _clampSmoothing = 2;
            _spineWeightCurve = CreateDefaultWeightCurve();
            _drawGizmo = true;
            _gizmoSize = 0.03f;
            _gizmoRingWidth = 0.2f;
            _gizmoDetails = 48;
            _gizmoColor = new Color(0.2f, 0.8f, 1f, 1f);
            NormalizeSpineBones();
        }

        void OnEnable()
        {
            NormalizeSpineBones();
            if (_spineWeightCurve == null || _spineWeightCurve.length == 0)
                _spineWeightCurve = CreateDefaultWeightCurve();
            SyncTargetPositionToAnchorIfNeeded();
#if UNITY_EDITOR
            _wasInAnimationMode = AnimationMode.InAnimationMode();
#endif
        }

        void OnDisable()
        {
#if UNITY_EDITOR
            if (Undo.isProcessing)
                return;
            if (!Application.isPlaying && !AnimationMode.InAnimationMode())
            {
                RestoreSetupPoseIfNeeded();
                _restoreSetupPosePending = false;
            }
#endif
        }

        protected override void Update()
        {
            base.Update();
            SyncTargetPositionToAnchorIfNeeded();

#if UNITY_EDITOR
            if (Application.isPlaying)
                return;
            if (Undo.isProcessing)
                return;

            bool inAnimationMode = AnimationMode.InAnimationMode();
            if (_wasInAnimationMode && !inAnimationMode && _restoreSetupPosePending)
            {
                RestoreSetupPoseIfNeeded();
                _restoreSetupPosePending = false;
            }
            _wasInAnimationMode = inAnimationMode;

            if (inAnimationMode)
                return;

            if (_restoreSetupPosePending)
            {
                RestoreSetupPoseIfNeeded();
                _restoreSetupPosePending = false;
            }

            if (_restoreEditPosePending && (!Active || Mathf.Clamp01(Weight) <= 0f || !UpdateInEditMode))
            {
                RestoreSetupPoseIfNeeded();
                _restoreEditPosePending = false;
            }
#endif
        }

        void OnValidate()
        {
            NormalizeSpineBones();
            _clampWeight = Mathf.Clamp01(_clampWeight);
            _clampMaxAngle = Mathf.Clamp(_clampMaxAngle, 0f, 360f);
            _clampSmoothing = Mathf.Clamp(_clampSmoothing, 0, 4);
            _gizmoSize = Mathf.Max(0.0001f, _gizmoSize);
            _gizmoRingWidth = Mathf.Clamp(_gizmoRingWidth, 0.02f, 1f);
            _gizmoDetails = Mathf.Clamp(_gizmoDetails, 8, 128);
            if (_spineWeightCurve == null || _spineWeightCurve.length == 0)
                _spineWeightCurve = CreateDefaultWeightCurve();
            if (_hasSetupPose && !DoesSetupPoseMatchSerializedBones())
                InvalidateSetupPose();
            else if (_hasSetupTargetPose && _setupTarget != _target)
                _hasSetupTargetPose = false;

            ClearLastAppliedContributionState();
            ClearControlTrackingState();
            SyncTargetPositionToAnchorIfNeeded();
#if UNITY_EDITOR
#endif
        }

#if UNITY_EDITOR
        [InitializeOnLoadMethod]
        static void InitializeEditorUndoHook()
        {
            Undo.undoRedoPerformed -= QueueEditorUndoRefresh;
            Undo.undoRedoPerformed += QueueEditorUndoRefresh;
        }

        static void QueueEditorUndoRefresh()
        {
            if (Application.isPlaying)
                return;
            if (s_UndoRefreshQueued)
                return;

            s_UndoRefreshQueued = true;
            EditorApplication.delayCall -= ProcessQueuedEditorUndoRefresh;
            EditorApplication.delayCall += ProcessQueuedEditorUndoRefresh;
        }

        static void ProcessQueuedEditorUndoRefresh()
        {
            s_UndoRefreshQueued = false;
            RefreshSceneConstraintsAfterUndoRedo();
        }

        internal static void RefreshSceneConstraintsAfterUndoRedo()
        {
            if (Application.isPlaying)
            {
                return;
            }
            if (Undo.isProcessing)
            {
                return;
            }

#if UNITY_6000_5_OR_NEWER
            UnimatorConstraint[] constraints = UnityEngine.Object.FindObjectsByType<UnimatorConstraint>();
#elif UNITY_2023_1_OR_NEWER
            UnimatorConstraint[] constraints = UnityEngine.Object.FindObjectsByType<UnimatorConstraint>(FindObjectsSortMode.None);
#else
            UnimatorConstraint[] constraints = UnityEngine.Object.FindObjectsOfType<UnimatorConstraint>();
#endif
            if (constraints == null || constraints.Length == 0)
            {
                return;
            }

            var seenRoots = new HashSet<int>();
            for (int i = 0; i < constraints.Length; i++)
            {
                UnimatorConstraint constraint = constraints[i];
                if (constraint == null || constraint.transform == null)
                    continue;

                Transform root = ResolveEvaluationRootForEditor(constraint.transform);
                if (root == null)
                    continue;

                int rootId = UnimatorObjectId.Get(root);
                if (!seenRoots.Add(rootId))
                    continue;

                EvaluateRootForEditorUndoRefresh(root);
            }

            EditorApplication.QueuePlayerLoopUpdate();
            SceneView.RepaintAll();
        }

        static void EvaluateRootForEditorUndoRefresh(Transform root)
        {
            if (root == null)
                return;

            bool inAnimationMode = AnimationMode.InAnimationMode();
            UnimatorConstraint[] all = root.GetComponentsInChildren<UnimatorConstraint>(true);
            if (all == null || all.Length == 0)
                return;

            var evaluatable = new List<UnimatorConstraint>(all.Length);
            var weights = new List<float>(all.Length);

            for (int i = 0; i < all.Length; i++)
            {
                UnimatorConstraint constraint = all[i];
                if (constraint == null || !constraint.isActiveAndEnabled)
                    continue;

                bool shouldEvaluate = constraint.Active &&
                    constraint.Weight > 0f &&
                    constraint.UpdateInEditMode &&
                    (!constraint.EditModeAnimationOnly || inAnimationMode);

                if (constraint is UnimatorSpineConstraint spineForUndo)
                    spineForUndo.PrepareForEditorUndoRefresh();

                if (!shouldEvaluate)
                {
                    if (constraint is UnimatorSpineConstraint spine)
                    {
                        spine.ResetToSetupPose();
                    }
                    continue;
                }

                evaluatable.Add(constraint);
                weights.Add(Mathf.Clamp01(constraint.Weight));
            }

            if (evaluatable.Count == 0)
                return;

            UnimatorConstraint.SortForEvaluation(evaluatable);
            weights.Clear();
            for (int i = 0; i < evaluatable.Count; i++)
                weights.Add(Mathf.Clamp01(evaluatable[i].Weight));

            UnimatorSolverPipeline.Evaluate(root, evaluatable, weights);
        }

        static Transform ResolveEvaluationRootForEditor(Transform tr)
        {
            if (tr == null)
                return null;

            Animator animator = tr.GetComponentInParent<Animator>();
            if (animator != null)
                return animator.transform;

            return tr.root;
        }
#endif

        public void Snap()
        {
#if UNITY_EDITOR
            if (!Application.isPlaying)
            {
                UnityEngine.Object[] undoObjects = GetUndoObjectsForEditor(includeTarget: true);
                if (undoObjects.Length > 0)
                    Undo.RegisterCompleteObjectUndo(undoObjects, "Spine Match");
            }
#endif

            if (!TryBuildEffectiveChain(_effectiveBones))
            {
                _hasSetupPose = false;
                _hasSetupTargetPose = false;
                if (!_maintainOffset)
                {
                    if (_target != null)
                    {
                        _setupTargetLocalRotation = Quaternion.identity;
                        _setupTargetLocalEulerHint = Vector3.zero;
                    }
                }
                return;
            }

            CacheSetupPose(_effectiveBones);
            ClearLastAppliedContributionState();

            Transform endBone = _effectiveBones[_effectiveBones.Count - 1];
            if (endBone == null)
                return;

            if (_target != null)
            {
                SyncTargetPositionToAnchorIfNeeded();
                _setupTarget = _target;
                _setupTargetLocalPosition = _target.localPosition;
                _setupTargetLocalRotation = _target.localRotation;
                _setupTargetLocalEulerHint = GetTargetLocalEulerForTracking(out _);
                _hasSetupTargetPose = true;
                SyncControlTrackingToTarget(resetAccumulated: true);
            }
            else
            {
                _setupTarget = null;
                _hasSetupTargetPose = false;
                _setupTargetLocalEulerHint = Vector3.zero;
                ClearControlTrackingState();
            }

            if (!_maintainOffset)
            {
                if (_target != null)
                {
                    _setupTargetLocalRotation = Quaternion.identity;
                    _setupTargetLocalEulerHint = Vector3.zero;
                }
                return;
            }

#if UNITY_EDITOR
#endif
        }

        public void ResetToSetupPose()
        {
#if UNITY_EDITOR
#endif
            if (_hasSetupPose && _setupBones != null && _setupLocalRotations != null)
            {
                int count = Mathf.Min(_setupBones.Length, _setupLocalRotations.Length);
                for (int i = 0; i < count; i++)
                {
                    Transform bone = _setupBones[i];
                    if (bone == null)
                        continue;

                    if (_setupLocalPositions != null && i < _setupLocalPositions.Length)
                        bone.localPosition = _setupLocalPositions[i];
                    bone.localRotation = _setupLocalRotations[i];
                }
            }

            if (_hasSetupTargetPose && _setupTarget != null)
            {
                _setupTarget.localPosition = _setupTargetLocalPosition;
                ApplyLocalRotationWithHint(_setupTarget, _setupTargetLocalRotation, _setupTargetLocalEulerHint);
                SyncControlTrackingToTarget(resetAccumulated: true);
            }
            else
            {
                ClearControlTrackingState();
            }

            ClearLastAppliedContributionState();
            SyncTargetPositionToAnchorIfNeeded();

#if UNITY_EDITOR
            _restoreSetupPosePending = false;
#endif
        }

        public bool TrySolveTargetPoseForCurrentSpinePose(out Vector3 targetWorldPosition, out Quaternion targetWorldRotation)
        {
            targetWorldPosition = _target != null ? _target.position : transform.position;
            targetWorldRotation = _target != null ? _target.rotation : transform.rotation;

            if (_target == null)
                return false;

            if (!TryBuildEffectiveChain(_effectiveBones))
                return false;

            int count = _effectiveBones.Count;
            if (!_hasSetupPose ||
                _setupBones == null ||
                _setupWorldRotations == null ||
                _setupLocalRotations == null ||
                _setupBones.Length != count ||
                _setupLocalRotations.Length != count ||
                _setupWorldRotations.Length != count)
            {
                _effectiveBones.Clear();
                return false;
            }

            for (int i = 0; i < count; i++)
            {
                if (_effectiveBones[i] != _setupBones[i])
                {
                    _effectiveBones.Clear();
                    return false;
                }
            }

            EnsurePipelineBuffers(count);
            BuildDistributionWeights(_effectiveBones, _pipelineDistributionWeights, count);
            CaptureSetupBaseWorldRotations(_effectiveBones, _pipelineBaseWorldRotations);

            Quaternion referenceRotation = GetControlReferenceRotation();
            Quaternion inverseReferenceRotation = Quaternion.Inverse(referenceRotation);
            Quaternion solvedControlDeltaWorld = Quaternion.identity;
            float greatestDistributionWeight = 0f;
            bool solved = false;

            for (int i = 0; i < count; i++)
            {
                Transform bone = _effectiveBones[i];
                if (bone == null)
                    continue;

                float distributionWeight = _pipelineDistributionWeights != null && i < _pipelineDistributionWeights.Length
                    ? _pipelineDistributionWeights[i]
                    : 0f;
                float absoluteWeight = Mathf.Abs(distributionWeight);
                if (absoluteWeight <= 1e-4f)
                    continue;

                Quaternion baseWorldRotation = _pipelineBaseWorldRotations[i];
                Quaternion deltaWorldRotation = bone.rotation * Quaternion.Inverse(baseWorldRotation);
                Quaternion candidateControlDeltaWorld = ScaleRotationAngle(deltaWorldRotation, 1f / distributionWeight);
                if (absoluteWeight > greatestDistributionWeight)
                {
                    greatestDistributionWeight = absoluteWeight;
                    solvedControlDeltaWorld = candidateControlDeltaWorld;
                }

                solved = true;
            }

            _effectiveBones.Clear();

            if (!solved)
                return false;

            Quaternion solvedControlDeltaLocal = inverseReferenceRotation * solvedControlDeltaWorld * referenceRotation;
            Quaternion targetLocalRotation = solvedControlDeltaLocal * _setupTargetLocalRotation;

            targetWorldRotation = _target.parent != null
                ? _target.parent.rotation * targetLocalRotation
                : targetLocalRotation;

            if (TryGetControllerAnchorPosition(out Vector3 anchorPosition))
                targetWorldPosition = anchorPosition;

            return true;
        }

        protected override void OnEvaluate(float weight)
        {
            OnPipelineReadPoseInternal(weight);
            OnPipelineSolveInternal(weight, 0, 1);
            OnPipelineWritePoseInternal(weight);
            SyncTargetPositionToAnchorIfNeeded();

#if UNITY_EDITOR
#endif
        }

        protected override void OnPipelineReadPoseInternal(float weight)
        {
            _pipelineCanEvaluate = TryBuildEffectiveChain(_effectiveBones) && _target != null;
#if UNITY_EDITOR
#endif
            if (!_pipelineCanEvaluate)
                return;

            EnsurePipelineBuffers(_effectiveBones.Count);
            bool reverted = TryRevertLastAppliedContribution(_effectiveBones, _pipelineBaseWorldRotations);
#if UNITY_EDITOR
#endif
            if (!reverted)
            {
                if (HasMatchingSetupPose(_effectiveBones))
                {
                    CaptureSetupBaseWorldRotations(_effectiveBones, _pipelineBaseWorldRotations);
                }
                else
                {
                    for (int i = 0; i < _effectiveBones.Count; i++)
                    {
                        Transform bone = _effectiveBones[i];
                        _pipelineBaseWorldRotations[i] = bone.rotation;
                    }
                }
            }

            if (!_hasSetupPose)
                CacheSetupPose(_effectiveBones);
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
            _effectiveBones.Clear();
        }

        void EvaluateWithCurrentContext(float weight)
        {
            float t = Mathf.Clamp01(weight);
            if (t <= 0f)
                return;

            if (!TryBuildEffectiveChain(_effectiveBones))
                return;
            if (_target == null)
                return;

            int count = _effectiveBones.Count;
            EnsurePipelineBuffers(count);

            BuildDistributionWeights(_effectiveBones, _pipelineDistributionWeights, count);
            ComputeControlAnglesLocal();
            Quaternion controlDeltaWorld = GetEffectiveControlDeltaWorld();
#if UNITY_EDITOR
#endif
            bool hasControl = Quaternion.Angle(Quaternion.identity, controlDeltaWorld) > 0.0001f;
            EnsureLastAppliedBuffers(count);

            // Capture before writing any parent, while the complete chain is still in
            // its base pose. Local snapshots distinguish inherited motion from edits.
            for (int i = 0; i < count; i++)
            {
                Transform bone = _effectiveBones[i];
                _lastAppliedParents[i] = bone.parent;
                Quaternion parentWorld = bone.parent != null ? bone.parent.rotation : Quaternion.identity;
                if (i > 0)
                    parentWorld = _pipelineBaseWorldRotations[i - 1] * Quaternion.Inverse(_effectiveBones[i - 1].rotation) * parentWorld;
                _lastAppliedBaseLocalRotations[i] = Quaternion.Inverse(parentWorld) * _pipelineBaseWorldRotations[i];
            }

            for (int i = 0; i < count; i++)
            {
                Transform bone = _effectiveBones[i];
                if (bone == null)
                    continue;

                float distributionWeight = _pipelineDistributionWeights != null && i < _pipelineDistributionWeights.Length
                    ? _pipelineDistributionWeights[i]
                    : (count == 1 ? 1f : i / (float)(count - 1));
                Quaternion baseWorld = _pipelineBaseWorldRotations[i];
                float weightedT = distributionWeight * t;
                Quaternion deltaWorld = hasControl
                    ? Quaternion.Slerp(Quaternion.identity, controlDeltaWorld, weightedT)
                    : Quaternion.identity;
                Quaternion targetWorld = deltaWorld * baseWorld;

                if (bone.parent != null)
                    bone.localRotation = Quaternion.Inverse(bone.parent.rotation) * targetWorld;
                else
                    bone.rotation = targetWorld;

                _lastAppliedBones[i] = bone;
                _lastAppliedSnapshotLocalRotations[i] = bone.localRotation;
            }
            // An identity solve still has a valid base. Dropping it would restore the
            // original setup world rotations on every tick and erase direct bone edits.
            _hasLastAppliedContribution = true;

#if UNITY_EDITOR
            NormalizeTargetToEffectiveControlIfAnimationRecording();

            if (!Application.isPlaying && AnimationMode.InAnimationMode())
                _restoreSetupPosePending = true;
            else if (!Application.isPlaying)
                _restoreEditPosePending = true;
#endif
        }

        bool TryBuildEffectiveChain(List<Transform> output)
        {
            if (output == null)
                return false;

            output.Clear();
            NormalizeSpineBones();
            if (_spineBones == null || _spineBones.Count == 0)
                return false;

            Transform previous = null;
            for (int i = 0; i < _spineBones.Count; i++)
            {
                Transform bone = _spineBones[i];
                if (bone == null)
                    return false;
                if (output.Contains(bone))
                    return false;
                if (previous != null && (!bone.IsChildOf(previous) || bone == previous))
                    return false;

                output.Add(bone);
                previous = bone;
            }

            return output.Count > 0;
        }

        void NormalizeSpineBones()
        {
            if (_spineBones == null)
            {
                _spineBones = new List<Transform>();
                return;
            }

            for (int i = _spineBones.Count - 1; i >= 0; i--)
            {
                if (_spineBones[i] == null)
                    _spineBones.RemoveAt(i);
            }
        }

        void CacheSetupPose(List<Transform> bones)
        {
            if (bones == null || bones.Count == 0)
            {
                _hasSetupPose = false;
                _setupBones = null;
                _setupLocalPositions = null;
                _setupLocalRotations = null;
                _setupWorldRotations = null;
                return;
            }

            int count = bones.Count;
            _setupBones = new Transform[count];
            _setupLocalPositions = new Vector3[count];
            _setupLocalRotations = new Quaternion[count];
            _setupWorldRotations = new Quaternion[count];
            for (int i = 0; i < count; i++)
            {
                Transform bone = bones[i];
                _setupBones[i] = bone;
                if (bone == null)
                    continue;
                _setupLocalPositions[i] = bone.localPosition;
                _setupLocalRotations[i] = bone.localRotation;
                _setupWorldRotations[i] = bone.rotation;
            }

            _hasSetupPose = true;
        }

        void EnsurePipelineBuffers(int count)
        {
            if (_pipelineBaseWorldRotations == null || _pipelineBaseWorldRotations.Length != count)
                _pipelineBaseWorldRotations = new Quaternion[count];
            if (_pipelineDistributionWeights == null || _pipelineDistributionWeights.Length != count)
                _pipelineDistributionWeights = new float[count];
        }

        void CaptureSetupBaseWorldRotations(List<Transform> bones, Quaternion[] output)
        {
            for (int i = 0; i < bones.Count; i++)
            {
                Transform bone = bones[i];
                Quaternion parentWorld = bone.parent != null ? bone.parent.rotation : Quaternion.identity;
                if (i > 0)
                    parentWorld = output[i - 1] * Quaternion.Inverse(bones[i - 1].rotation) * parentWorld;
                output[i] = parentWorld * _setupLocalRotations[i];
            }
        }

        void EnsureLastAppliedBuffers(int count)
        {
            if (_lastAppliedBones == null || _lastAppliedBones.Length != count)
                _lastAppliedBones = new Transform[count];
            if (_lastAppliedParents == null || _lastAppliedParents.Length != count)
                _lastAppliedParents = new Transform[count];
            if (_lastAppliedBaseLocalRotations == null || _lastAppliedBaseLocalRotations.Length != count)
                _lastAppliedBaseLocalRotations = new Quaternion[count];
            if (_lastAppliedSnapshotLocalRotations == null || _lastAppliedSnapshotLocalRotations.Length != count)
                _lastAppliedSnapshotLocalRotations = new Quaternion[count];
        }

        float EvaluateWeightCurve(float normalizedTime)
        {
            if (_spineWeightCurve == null || _spineWeightCurve.length == 0)
                return normalizedTime;

            return Mathf.Clamp01(_spineWeightCurve.Evaluate(Mathf.Clamp01(normalizedTime)));
        }

        static Vector3 ApplyClampToControlAngles(Vector3 controlAnglesLocal, float clampWeight, float clampMaxAngle, int clampSmoothing)
        {
            if (clampWeight <= 0f)
                return controlAnglesLocal;

            float magnitude = controlAnglesLocal.magnitude;
            if (magnitude <= Epsilon)
                return controlAnglesLocal;

            float maxAngle = Mathf.Lerp(Mathf.Clamp(clampMaxAngle, 0f, 360f), 0f, Mathf.Clamp01(clampWeight));
            if (maxAngle <= Epsilon)
                return Vector3.zero;
            if (magnitude <= maxAngle)
                return controlAnglesLocal;

            float clampedMagnitude = maxAngle;
            if (clampSmoothing > 0)
            {
                float overshootRatio = Mathf.Clamp01((magnitude - maxAngle) / Mathf.Max(Epsilon, maxAngle));
                float smooth = 1f - overshootRatio;
                for (int i = 0; i < clampSmoothing; i++)
                    smooth = Mathf.Sin(smooth * Mathf.PI * 0.5f);
                clampedMagnitude = Mathf.Lerp(maxAngle, magnitude, smooth);
                clampedMagnitude = Mathf.Min(clampedMagnitude, maxAngle);
            }

            return controlAnglesLocal.normalized * clampedMagnitude;
        }

        void BuildDistributionWeights(List<Transform> bones, float[] output, int count)
        {
            if (output == null || count <= 0)
                return;

            if (count == 1)
            {
                output[0] = 1f;
                return;
            }

            float totalLength = 0f;
            for (int i = 1; i < count; i++)
            {
                Transform previous = bones[i - 1];
                Transform current = bones[i];
                if (previous == null || current == null)
                    continue;

                totalLength += Vector3.Distance(previous.position, current.position);
            }

            if (totalLength <= Epsilon)
            {
                for (int i = 0; i < count; i++)
                {
                    float normalizedByIndex = i / (float)(count - 1);
                    output[i] = EvaluateWeightCurve(normalizedByIndex);
                }

                return;
            }

            float accumulated = 0f;
            output[0] = EvaluateWeightCurve(0f);
            for (int i = 1; i < count; i++)
            {
                Transform previous = bones[i - 1];
                Transform current = bones[i];
                if (previous != null && current != null)
                    accumulated += Vector3.Distance(previous.position, current.position);

                output[i] = EvaluateWeightCurve(accumulated / totalLength);
            }
        }

        Vector3 ComputeControlAnglesLocal()
        {
            if (_target == null)
                return Vector3.zero;

            Vector3 currentEuler = GetTargetLocalEulerForTracking(out bool usesContinuousHint);
            Vector3 setupEuler = GetSetupTargetLocalEulerForTracking();

            if (!_hasObservedTargetRotation)
            {
                _accumulatedControlEuler = usesContinuousHint
                    ? currentEuler - setupEuler
                    : new Vector3(
                        Mathf.DeltaAngle(setupEuler.x, currentEuler.x),
                        Mathf.DeltaAngle(setupEuler.y, currentEuler.y),
                        Mathf.DeltaAngle(setupEuler.z, currentEuler.z));
                _effectiveControlEuler = ApplyClampToControlAngles(_accumulatedControlEuler, _clampWeight, _clampMaxAngle, _clampSmoothing);
                _lastFrameControlDeltaEuler = Vector3.zero;
                _lastObservedTargetLocalEuler = currentEuler;
                _hasObservedTargetRotation = true;
#if UNITY_EDITOR
#endif
                return _accumulatedControlEuler;
            }

            Vector3 previousEuler = _lastObservedTargetLocalEuler;
            Vector3 frameDeltaEuler = new Vector3(
                Mathf.DeltaAngle(previousEuler.x, currentEuler.x),
                Mathf.DeltaAngle(previousEuler.y, currentEuler.y),
                Mathf.DeltaAngle(previousEuler.z, currentEuler.z));
            _accumulatedControlEuler += frameDeltaEuler;
            _lastFrameControlDeltaEuler = frameDeltaEuler;
            _effectiveControlEuler = ApplyClampToControlAngles(_effectiveControlEuler + frameDeltaEuler, _clampWeight, _clampMaxAngle, _clampSmoothing);
            _lastObservedTargetLocalEuler = currentEuler;
#if UNITY_EDITOR
#endif
            return _accumulatedControlEuler;
        }

        static Quaternion BuildDeltaWorldFromAngles(Vector3 eulerDegrees, Vector3 axisRight, Vector3 axisUp, Vector3 axisForward)
        {
            Quaternion pitch = Quaternion.AngleAxis(eulerDegrees.x, axisRight);
            Quaternion yaw = Quaternion.AngleAxis(eulerDegrees.y, axisUp);
            Quaternion roll = Quaternion.AngleAxis(eulerDegrees.z, axisForward);
            return yaw * pitch * roll;
        }

        Quaternion GetEffectiveControlDeltaWorld()
        {
            return ClampControlDeltaRotation(GetRawControlDeltaWorld());
        }

        Quaternion GetRawControlDeltaWorld()
        {
            if (_target == null)
                return Quaternion.identity;

            Quaternion setupLocalRotation = _hasSetupTargetPose
                ? _setupTargetLocalRotation
                : Quaternion.identity;
            Quaternion controlDeltaLocal = _target.localRotation * Quaternion.Inverse(setupLocalRotation);
            Quaternion referenceRotation = GetControlReferenceRotation();
            return referenceRotation * controlDeltaLocal * Quaternion.Inverse(referenceRotation);
        }

        bool TryGetClampedTargetLocalRotation(out Quaternion clampedTargetLocalRotation)
        {
            clampedTargetLocalRotation = _target != null ? _target.localRotation : Quaternion.identity;
            if (_target == null)
                return false;

            Quaternion rawControlDeltaWorld = GetRawControlDeltaWorld();
            Quaternion clampedControlDeltaWorld = ClampControlDeltaRotation(rawControlDeltaWorld);
            if (Quaternion.Angle(rawControlDeltaWorld, clampedControlDeltaWorld) <= 0.01f)
                return false;

            Quaternion referenceRotation = GetControlReferenceRotation();
            Quaternion clampedControlDeltaLocal = Quaternion.Inverse(referenceRotation) *
                                                   clampedControlDeltaWorld *
                                                   referenceRotation;
            Quaternion setupLocalRotation = _hasSetupTargetPose
                ? _setupTargetLocalRotation
                : Quaternion.identity;
            clampedTargetLocalRotation = clampedControlDeltaLocal * setupLocalRotation;
            return true;
        }

        Quaternion ClampControlDeltaRotation(Quaternion controlDelta)
        {
            if (_clampWeight <= 0f)
                return controlDelta;

            float angle = Quaternion.Angle(Quaternion.identity, controlDelta);
            float maxAngle = Mathf.Lerp(Mathf.Clamp(_clampMaxAngle, 0f, 360f), 0f, Mathf.Clamp01(_clampWeight));
            if (angle <= maxAngle || angle <= Epsilon)
                return controlDelta;

            return ScaleRotationAngle(controlDelta, maxAngle / angle);
        }

        static Quaternion ScaleRotationAngle(Quaternion rotation, float multiplier)
        {
            rotation.ToAngleAxis(out float angle, out Vector3 axis);
            if (axis.sqrMagnitude <= Epsilon || angle <= Epsilon)
                return Quaternion.identity;
            if (angle > 180f)
                angle -= 360f;

            return Quaternion.AngleAxis(angle * multiplier, axis.normalized);
        }

        Quaternion GetControlReferenceRotation()
        {
            Quaternion targetParentRotation = _target != null && _target.parent != null
                ? _target.parent.rotation
                : Quaternion.identity;
            if (_worldUpObject == null)
                return targetParentRotation;

            Vector3 worldUp = GetNormalizedOrFallback(_worldUpObject.up, Vector3.up);
            Vector3 forward = Vector3.ProjectOnPlane(targetParentRotation * Vector3.forward, worldUp);
            if (forward.sqrMagnitude <= Epsilon)
                forward = Vector3.ProjectOnPlane(targetParentRotation * Vector3.right, worldUp);
            if (forward.sqrMagnitude <= Epsilon)
                forward = Vector3.ProjectOnPlane(Vector3.forward, worldUp);
            if (forward.sqrMagnitude <= Epsilon)
                forward = Vector3.Cross(worldUp, Vector3.right);

            return Quaternion.LookRotation(forward.normalized, worldUp);
        }

        static Vector3 ExtractYxzEulerDegrees(Quaternion rotation)
        {
            Matrix4x4 matrix = Matrix4x4.Rotate(rotation);
            float pitchRadians = Mathf.Asin(Mathf.Clamp(-matrix.m12, -1f, 1f));
            float cosinePitch = Mathf.Cos(pitchRadians);

            float yawRadians;
            float rollRadians;
            if (Mathf.Abs(cosinePitch) > 1e-5f)
            {
                yawRadians = Mathf.Atan2(matrix.m02, matrix.m22);
                rollRadians = Mathf.Atan2(matrix.m10, matrix.m11);
            }
            else
            {
                yawRadians = Mathf.Atan2(-matrix.m20, matrix.m00);
                rollRadians = 0f;
            }

            return NormalizeEuler180(new Vector3(
                pitchRadians * Mathf.Rad2Deg,
                yawRadians * Mathf.Rad2Deg,
                rollRadians * Mathf.Rad2Deg));
        }

        static Vector3 UnwrapEulerNearReference(Vector3 value, Vector3 reference)
        {
            return new Vector3(
                UnwrapAngleNearReference(value.x, reference.x),
                UnwrapAngleNearReference(value.y, reference.y),
                UnwrapAngleNearReference(value.z, reference.z));
        }

        static float UnwrapAngleNearReference(float angle, float reference)
        {
            while (angle - reference > 180f)
                angle -= 360f;
            while (reference - angle > 180f)
                angle += 360f;
            return angle;
        }

        static Vector3 GetNormalizedOrFallback(Vector3 vector, Vector3 fallback)
        {
            return vector.sqrMagnitude > Epsilon ? vector.normalized : fallback;
        }

        static AnimationCurve CreateDefaultWeightCurve()
        {
            return new AnimationCurve(
                new Keyframe(0f, 0.3f),
                new Keyframe(1f, 1f));
        }

        static Vector3 NormalizeEuler180(Vector3 euler)
        {
            return new Vector3(
                Normalize180(euler.x),
                Normalize180(euler.y),
                Normalize180(euler.z));
        }

        static float Normalize180(float angle)
        {
            while (angle > 180f)
                angle -= 360f;
            while (angle < -180f)
                angle += 360f;
            return angle;
        }

        bool HasMatchingSetupPose(List<Transform> bones)
        {
            if (!_hasSetupPose || bones == null || _setupBones == null || _setupWorldRotations == null || _setupLocalRotations == null)
                return false;
            if (_setupBones.Length != bones.Count || _setupWorldRotations.Length != bones.Count || _setupLocalRotations.Length != bones.Count)
                return false;

            for (int i = 0; i < bones.Count; i++)
            {
                if (_setupBones[i] != bones[i] || bones[i] == null)
                    return false;
            }

            return true;
        }

        bool DoesSetupPoseMatchSerializedBones()
        {
            if (!_hasSetupPose || _setupBones == null || _spineBones == null)
                return false;
            if (_setupBones.Length != _spineBones.Count)
                return false;

            for (int i = 0; i < _setupBones.Length; i++)
            {
                if (_setupBones[i] != _spineBones[i])
                    return false;
            }

            return true;
        }

        void InvalidateCachedState()
        {
            InvalidateSetupPose();
            ClearLastAppliedContributionState();
            ClearControlTrackingState();
        }

        void InvalidateSetupPose()
        {
            _hasSetupPose = false;
            _setupBones = null;
            _setupLocalPositions = null;
            _setupLocalRotations = null;
            _setupWorldRotations = null;
            _hasSetupTargetPose = false;
            _setupTarget = null;
            _setupTargetLocalEulerHint = Vector3.zero;
        }

        void SyncControlTrackingToTarget(bool resetAccumulated)
        {
            if (_target == null)
            {
                ClearControlTrackingState();
                return;
            }

            if (resetAccumulated)
                _accumulatedControlEuler = Vector3.zero;
            _effectiveControlEuler = ApplyClampToControlAngles(_accumulatedControlEuler, _clampWeight, _clampMaxAngle, _clampSmoothing);
            _lastFrameControlDeltaEuler = Vector3.zero;
            _lastObservedTargetLocalEuler = GetTargetLocalEulerForTracking(out _);
            _hasObservedTargetRotation = true;
        }

        void PrepareForEditorUndoRefresh()
        {
            if (_target == null)
            {
                ClearControlTrackingState();
#if UNITY_EDITOR
#endif
                return;
            }

            Vector3 currentEuler = GetTargetLocalEulerForTracking(out bool usesContinuousHint);
            Vector3 setupEuler = GetSetupTargetLocalEulerForTracking();
            _accumulatedControlEuler = usesContinuousHint
                ? currentEuler - setupEuler
                : new Vector3(
                    Mathf.DeltaAngle(setupEuler.x, currentEuler.x),
                    Mathf.DeltaAngle(setupEuler.y, currentEuler.y),
                    Mathf.DeltaAngle(setupEuler.z, currentEuler.z));
            _effectiveControlEuler = ApplyClampToControlAngles(_accumulatedControlEuler, _clampWeight, _clampMaxAngle, _clampSmoothing);
            _lastFrameControlDeltaEuler = Vector3.zero;
            _lastObservedTargetLocalEuler = currentEuler;
            _hasObservedTargetRotation = true;
#if UNITY_EDITOR
#endif
        }

        public bool ResetPreviewTransientPose(bool restoreTargetPose = true)
        {
#if UNITY_EDITOR
            if (Application.isPlaying)
                return false;

            bool changed = _hasLastAppliedContribution ||
                           _hasObservedTargetRotation ||
                           _restoreSetupPosePending ||
                           _restoreEditPosePending;

            if (restoreTargetPose && _hasSetupTargetPose && _setupTarget != null)
            {
                if ((_setupTarget.localPosition - _setupTargetLocalPosition).sqrMagnitude > 1e-10f)
                {
                    _setupTarget.localPosition = _setupTargetLocalPosition;
                    changed = true;
                }

                if (!QuaternionApproximately(_setupTarget.localRotation, _setupTargetLocalRotation))
                {
                    ApplyLocalRotationWithHint(_setupTarget, _setupTargetLocalRotation, _setupTargetLocalEulerHint);
                    changed = true;
                }
            }
            else if (restoreTargetPose && _target != null && !QuaternionApproximately(_target.localRotation, Quaternion.identity))
            {
                ApplyLocalRotationWithHint(_target, Quaternion.identity, Vector3.zero);
                changed = true;
            }

            ClearLastAppliedContributionState();
            ClearControlTrackingState();
            SyncTargetPositionToAnchorIfNeeded();
            _restoreSetupPosePending = false;
            _restoreEditPosePending = false;


            return changed;
#else
            return false;
#endif
        }

        public bool FinalizeReleasedManipulatorIfNeeded()
        {
#if UNITY_EDITOR
            if (Application.isPlaying)
                return false;
            if (_target == null)
                return false;
            if (!Selection.Contains(_target.gameObject))
                return false;
            if (!Active || Mathf.Clamp01(Weight) <= 0f || !UpdateInEditMode)
                return false;
            if (EditModeAnimationOnly && !AnimationMode.InAnimationMode())
                return false;

            return NormalizeManipulatorToClampBoundary(registerUndo: true);
#else
            return false;
#endif
        }

        bool NormalizeManipulatorToClampBoundary(bool registerUndo)
        {
#if UNITY_EDITOR
            if (_target == null)
                return false;

            if (!TryGetClampedTargetLocalRotation(out Quaternion clampedTargetLocalRotation))
                return false;

            if (registerUndo)
            {
                UnityEngine.Object[] undoObjects = GetUndoObjectsForEditor(includeTarget: true);
                if (undoObjects.Length > 0)
                    Undo.RegisterCompleteObjectUndo(undoObjects, "Spine Clamp Helper");
            }


            Vector3 targetEuler = UnwrapEulerNearReference(
                NormalizeEuler180(clampedTargetLocalRotation.eulerAngles),
                GetTargetLocalEulerForTracking(out _));
            ApplyLocalRotationWithHint(_target, clampedTargetLocalRotation, targetEuler);
            _accumulatedControlEuler = GetAbsoluteControlAnglesFromTarget();
            _effectiveControlEuler = _accumulatedControlEuler;
            _lastFrameControlDeltaEuler = Vector3.zero;
            _lastObservedTargetLocalEuler = GetTargetLocalEulerForTracking(out _);
            _hasObservedTargetRotation = true;

            Transform root = ResolveEvaluationRootForEditor(transform);
            if (root != null)
                EvaluateRootForEditorUndoRefresh(root);

            EditorApplication.QueuePlayerLoopUpdate();
            SceneView.RepaintAll();
            return true;
#else
            return false;
#endif
        }

        void ClearControlTrackingState()
        {
            _accumulatedControlEuler = Vector3.zero;
            _effectiveControlEuler = Vector3.zero;
            _lastFrameControlDeltaEuler = Vector3.zero;
            _lastObservedTargetLocalEuler = Vector3.zero;
            _hasObservedTargetRotation = false;
        }

        bool TryRevertLastAppliedContribution(List<Transform> bones, Quaternion[] outputBaseWorldRotations)
        {
            if (!_hasLastAppliedContribution || bones == null || outputBaseWorldRotations == null)
                return false;
            if (_lastAppliedBones == null || _lastAppliedParents == null || _lastAppliedBaseLocalRotations == null || _lastAppliedSnapshotLocalRotations == null)
                return false;
            if (_lastAppliedBones.Length != bones.Count || _lastAppliedParents.Length != bones.Count || _lastAppliedBaseLocalRotations.Length != bones.Count || _lastAppliedSnapshotLocalRotations.Length != bones.Count)
                return false;

            for (int i = 0; i < bones.Count; i++)
            {
                Transform bone = bones[i];
                if (bone == null || _lastAppliedBones[i] != bone || _lastAppliedParents[i] != bone.parent)
                    return false;
            }

            for (int i = 0; i < bones.Count; i++)
            {
                Transform bone = bones[i];
                Quaternion currentLocal = bone.localRotation;
                Quaternion baseLocal = QuaternionApproximately(currentLocal, _lastAppliedSnapshotLocalRotations[i])
                    ? _lastAppliedBaseLocalRotations[i]
                    : currentLocal;
                Quaternion parentWorld = bone.parent != null ? bone.parent.rotation : Quaternion.identity;
                if (i > 0)
                {
                    // The previous driven bone is an ancestor, not necessarily the
                    // immediate parent. Preserve any unlisted intermediate transforms.
                    Transform previous = bones[i - 1];
                    parentWorld = outputBaseWorldRotations[i - 1] * Quaternion.Inverse(previous.rotation) * parentWorld;
                }

                outputBaseWorldRotations[i] = parentWorld * baseLocal;
            }

            // Apply only after every base rotation has been captured. Mutating a parent
            // while inspecting the chain changes each child's world rotation and makes
            // an unchanged child look like an external edit, causing edit-mode drift.
            for (int i = 0; i < bones.Count; i++)
            {
                Transform bone = bones[i];
                Quaternion revertedWorld = outputBaseWorldRotations[i];
                if (bone.parent != null)
                    bone.localRotation = Quaternion.Inverse(bone.parent.rotation) * revertedWorld;
                else
                    bone.rotation = revertedWorld;
            }

            _hasLastAppliedContribution = false;
            return true;
        }

        void ClearLastAppliedContributionState()
        {
            _hasLastAppliedContribution = false;
        }

        static bool QuaternionApproximately(Quaternion a, Quaternion b)
        {
            return Quaternion.Angle(a, b) <= 0.01f;
        }

        Vector3 GetSetupTargetLocalEulerForTracking()
        {
            if (!_hasSetupTargetPose)
                return Vector3.zero;

            if (Quaternion.Angle(Quaternion.Euler(_setupTargetLocalEulerHint), _setupTargetLocalRotation) <= 0.01f)
                return _setupTargetLocalEulerHint;

            return NormalizeEuler180(_setupTargetLocalRotation.eulerAngles);
        }

        Vector3 GetTargetLocalEulerForTracking(out bool usesContinuousHint)
        {
            usesContinuousHint = false;
            if (_target == null)
                return Vector3.zero;

#if UNITY_EDITOR
            if (!Application.isPlaying)
            {
                var serialized = new SerializedObject(_target);
                SerializedProperty hint = serialized.FindProperty("m_LocalEulerAnglesHint");
                if (hint != null)
                {
                    Vector3 hintedEuler = hint.vector3Value;
                    if (Quaternion.Angle(Quaternion.Euler(hintedEuler), _target.localRotation) <= 0.01f)
                    {
                        usesContinuousHint = true;
                        return hintedEuler;
                    }
                }
            }
#endif

            return NormalizeEuler180(_target.localEulerAngles);
        }

        void ApplyLocalRotationWithHint(Transform target, Quaternion rotation, Vector3 eulerHint)
        {
            if (target == null)
                return;

            target.localRotation = rotation;

#if UNITY_EDITOR
            if (Application.isPlaying)
                return;

            var serialized = new SerializedObject(target);
            SerializedProperty hint = serialized.FindProperty("m_LocalEulerAnglesHint");
            if (hint == null)
                return;

            if ((hint.vector3Value - eulerHint).sqrMagnitude <= 1e-8f)
                return;

            hint.vector3Value = eulerHint;
            serialized.ApplyModifiedPropertiesWithoutUndo();
#endif
        }

        void RestoreSetupPoseIfNeeded()
        {
#if UNITY_EDITOR
            if (Undo.isProcessing)
                return;
#endif
            if (!_hasSetupPose && !_hasSetupTargetPose)
                return;

#if UNITY_EDITOR
#endif
            ResetToSetupPose();
#if UNITY_EDITOR
            _restoreEditPosePending = false;
#endif
        }

        public UnityEngine.Object[] GetUndoObjectsForEditor(bool includeTarget)
        {
            var objects = new List<UnityEngine.Object>(_spineBones != null ? _spineBones.Count + 2 : 2)
            {
                this
            };

            if (_spineBones != null)
            {
                for (int i = 0; i < _spineBones.Count; i++)
                {
                    Transform bone = _spineBones[i];
                    if (bone != null && !objects.Contains(bone))
                        objects.Add(bone);
                }
            }

            if (includeTarget && _target != null && !objects.Contains(_target))
                objects.Add(_target);

            return objects.ToArray();
        }

#if UNITY_EDITOR
        void NormalizeTargetToEffectiveControlIfAnimationRecording()
        {
            if (Application.isPlaying)
                return;
            if (_target == null)
                return;
            if (!AnimationMode.InAnimationMode())
                return;
            if (!IsAnimationRecordingForTransform(_target))
                return;
            if (!TryGetClampedTargetLocalRotation(out _))
                return;

            NormalizeTargetToEffectiveControl();
        }

        void NormalizeTargetToEffectiveControl()
        {
            if (_target == null)
                return;

            if (!TryGetClampedTargetLocalRotation(out Quaternion clampedTargetLocalRotation))
                return;

            Vector3 targetEuler = UnwrapEulerNearReference(
                NormalizeEuler180(clampedTargetLocalRotation.eulerAngles),
                GetTargetLocalEulerForTracking(out _));
            ApplyLocalRotationWithHint(_target, clampedTargetLocalRotation, targetEuler);
            RegisterAnimatedTargetRotationIfNeeded(_target);
            _accumulatedControlEuler = GetAbsoluteControlAnglesFromTarget();
            _effectiveControlEuler = _accumulatedControlEuler;
            _lastFrameControlDeltaEuler = Vector3.zero;
            _lastObservedTargetLocalEuler = targetEuler;
            _hasObservedTargetRotation = true;

        }

        bool IsAnimationRecordingForTransform(Transform subject)
        {
            if (subject == null || subject.gameObject == null)
                return false;
            if (!AnimationMode.InAnimationMode())
                return false;

            if (!TryGetAnimationWindowStateForScene(subject.gameObject.scene, out object state))
                return false;

            return GetReflectedBoolProperty(state, "recording");
        }

        static bool TryGetAnimationWindowStateForScene(UnityEngine.SceneManagement.Scene scene, out object state)
        {
            state = null;
            EditorWindow focusedWindow = EditorWindow.focusedWindow;
            if (focusedWindow != null &&
                TryGetAnimationWindowStateObject(focusedWindow, out object focusedState) &&
                IsAnimationWindowStateValidForScene(focusedState, scene))
            {
                state = focusedState;
                return true;
            }

            EditorWindow[] windows = Resources.FindObjectsOfTypeAll<EditorWindow>();
            if (windows == null)
                return false;

            for (int i = 0; i < windows.Length; i++)
            {
                var window = windows[i];
                if (window == null || !window.hasFocus)
                    continue;

                if (!TryGetAnimationWindowStateObject(window, out object candidate))
                    continue;
                if (!IsAnimationWindowStateValidForScene(candidate, scene))
                    continue;

                state = candidate;
                return true;
            }

            for (int i = 0; i < windows.Length; i++)
            {
                var window = windows[i];
                if (window == null)
                    continue;

                if (!TryGetAnimationWindowStateObject(window, out object candidate))
                    continue;
                if (!IsAnimationWindowStateValidForScene(candidate, scene))
                    continue;

                state = candidate;
                return true;
            }

            return false;
        }

        static bool TryGetAnimationWindowStateObject(EditorWindow window, out object state)
        {
            state = null;
            if (window == null)
                return false;

            // This runtime assembly cannot reference the editor assembly directly. Restrict the
            // bridge to the Unimator-owned window so it can never probe Unity's internal
            // AnimationWindow state or another publisher's EditorWindow implementation.
            if (!string.Equals(window.GetType().FullName, "Unimator.Editor.UnimatorWindow", StringComparison.Ordinal))
                return false;

            PropertyInfo stateProperty = window.GetType().GetProperty("state", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (stateProperty == null)
                return false;

            state = stateProperty.GetValue(window, null);
            return state != null;
        }

        static bool IsAnimationWindowStateValidForScene(object state, UnityEngine.SceneManagement.Scene scene)
        {
            if (state == null)
                return false;

            AnimationClip activeClip = GetReflectedObjectProperty<AnimationClip>(state, "activeAnimationClip");
            GameObject activeRoot = GetReflectedObjectProperty<GameObject>(state, "activeRootGameObject");
            if (activeClip == null || activeRoot == null)
                return false;

            return activeRoot.scene.IsValid() &&
                   activeRoot.scene == scene;
        }

        static T GetReflectedObjectProperty<T>(object source, string propertyName) where T : class
        {
            if (source == null || string.IsNullOrEmpty(propertyName))
                return null;

            PropertyInfo property = source.GetType().GetProperty(propertyName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (property == null)
                return null;

            return property.GetValue(source, null) as T;
        }

        static bool GetReflectedBoolProperty(object source, string propertyName)
        {
            if (source == null || string.IsNullOrEmpty(propertyName))
                return false;

            PropertyInfo property = source.GetType().GetProperty(propertyName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (property == null || property.PropertyType != typeof(bool))
                return false;

            object value = property.GetValue(source, null);
            return value is bool boolValue && boolValue;
        }

        void RegisterAnimatedTargetRotationIfNeeded(Transform target)
        {
            RegisterAnimatedTransformIfNeeded(target, includePosition: false, includeRotation: true);
        }

        void RegisterAnimatedTransformIfNeeded(Transform target, bool includePosition, bool includeRotation)
        {
            if (target == null)
                return;
            if (Application.isPlaying || !AnimationMode.InAnimationMode())
                return;

            Transform root = ResolveAnimatedRootForTarget(target);
            if (root == null)
                return;

            string path = AnimationUtility.CalculateTransformPath(target, root);
            if (string.IsNullOrEmpty(path))
                return;

            if (includePosition)
            {
                Vector3 localPosition = target.localPosition;
                RegisterAnimationTransformFloat(path, target, "m_LocalPosition.x", localPosition.x);
                RegisterAnimationTransformFloat(path, target, "m_LocalPosition.y", localPosition.y);
                RegisterAnimationTransformFloat(path, target, "m_LocalPosition.z", localPosition.z);
            }

            if (includeRotation)
            {
                Quaternion localRotation = target.localRotation;
                RegisterAnimationTransformFloat(path, target, "m_LocalRotation.x", localRotation.x);
                RegisterAnimationTransformFloat(path, target, "m_LocalRotation.y", localRotation.y);
                RegisterAnimationTransformFloat(path, target, "m_LocalRotation.z", localRotation.z);
                RegisterAnimationTransformFloat(path, target, "m_LocalRotation.w", localRotation.w);
            }
        }

        Transform ResolveAnimatedRootForTarget(Transform target)
        {
            var animator = target != null ? target.GetComponentInParent<Animator>() : null;
            if (animator != null)
                return animator.transform;

            var animation = target != null ? target.GetComponentInParent<Animation>() : null;
            if (animation != null)
                return animation.transform;

            return target != null ? target.root : null;
        }

        static void RegisterAnimationTransformFloat(string path, Transform target, string propertyName, float value)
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

        Vector3 GetAbsoluteControlAnglesFromTarget()
        {
            if (_target == null)
                return Vector3.zero;

            Vector3 currentEuler = GetTargetLocalEulerForTracking(out bool usesContinuousHint);
            Vector3 setupEuler = GetSetupTargetLocalEulerForTracking();
            return usesContinuousHint
                ? currentEuler - setupEuler
                : new Vector3(
                    Mathf.DeltaAngle(setupEuler.x, currentEuler.x),
                    Mathf.DeltaAngle(setupEuler.y, currentEuler.y),
                    Mathf.DeltaAngle(setupEuler.z, currentEuler.z));
        }

        Quaternion BuildTargetLocalRotationFromControlAngles(Vector3 controlAnglesLocal)
        {
            return Quaternion.Euler(BuildTargetLocalEulerFromControlAngles(controlAnglesLocal));
        }

        Vector3 BuildTargetLocalEulerFromControlAngles(Vector3 controlAnglesLocal)
        {
            Vector3 setupEuler = GetSetupTargetLocalEulerForTracking();
            return setupEuler + controlAnglesLocal;
        }
#else
        Vector3 GetAbsoluteControlAnglesFromTarget()
        {
            if (_target == null)
                return Vector3.zero;

            Vector3 currentEuler = GetTargetLocalEulerForTracking(out bool usesContinuousHint);
            Vector3 setupEuler = GetSetupTargetLocalEulerForTracking();
            return usesContinuousHint
                ? currentEuler - setupEuler
                : new Vector3(
                    Mathf.DeltaAngle(setupEuler.x, currentEuler.x),
                    Mathf.DeltaAngle(setupEuler.y, currentEuler.y),
                    Mathf.DeltaAngle(setupEuler.z, currentEuler.z));
        }

        Quaternion BuildTargetLocalRotationFromControlAngles(Vector3 controlAnglesLocal)
        {
            return Quaternion.Euler(BuildTargetLocalEulerFromControlAngles(controlAnglesLocal));
        }

        Vector3 BuildTargetLocalEulerFromControlAngles(Vector3 controlAnglesLocal)
        {
            Vector3 setupEuler = GetSetupTargetLocalEulerForTracking();
            return setupEuler + controlAnglesLocal;
        }
#endif

        public bool TryGetControllerRing(out Vector3 center, out Vector3 normal, out float radius, out float halfWidth)
        {
            center = _target != null ? _target.position : transform.position;
            normal = _target != null ? _target.up : transform.up;
            radius = GetControllerRadius();
            halfWidth = radius * _gizmoRingWidth * 0.5f;

            if (_target == null)
                return false;

            if (normal.sqrMagnitude <= Epsilon)
                normal = transform.up;

            return true;
        }

        public void SyncTargetPositionToAnchorIfNeeded()
        {
            if (_target == null || _target != transform)
                return;
            if (!TryGetControllerAnchorPosition(out Vector3 anchorPosition))
                return;
            if ((_target.position - anchorPosition).sqrMagnitude <= 1e-10f)
                return;

            _target.position = anchorPosition;
        }

        bool TryGetControllerAnchorPosition(out Vector3 position)
        {
            position = transform.position;
            if (!TryBuildEffectiveChain(_effectiveBones))
                return false;

            Transform rootBone = _effectiveBones[0];
            Transform endBone = _effectiveBones[_effectiveBones.Count - 1];
            _effectiveBones.Clear();
            if (rootBone == null || endBone == null)
                return false;

            position = Vector3.Lerp(rootBone.position, endBone.position, 0.6f);
            return true;
        }

        float GetControllerRadius()
        {
            float radius = Mathf.Max(0.001f, _gizmoSize * 8f);
            if (_spineBones == null || _spineBones.Count == 0)
                return radius;

            Transform rootBone = _spineBones[0];
            Transform endBone = _spineBones[_spineBones.Count - 1];
            if (rootBone != null && endBone != null)
            {
                float chainLength = Vector3.Distance(rootBone.position, endBone.position);
                radius = Mathf.Max(radius, chainLength * 0.35f);
            }

            return radius;
        }

#if UNITY_EDITOR
        static string GetTransformDebugPath(Transform tr)
        {
            if (tr == null)
                return "<null>";

            string path = tr.name;
            Transform current = tr.parent;
            while (current != null)
            {
                path = current.name + "/" + path;
                current = current.parent;
            }

            return path;
        }

        static string FormatVector3(Vector3 value)
        {
            return $"({value.x:0.###},{value.y:0.###},{value.z:0.###})";
        }

        static string FormatQuaternion(Quaternion value)
        {
            return FormatVector3(NormalizeEuler180(value.eulerAngles));
        }

        static class SpineUndoDebugLog
        {
            internal static void Write(UnimatorSpineConstraint constraint, string eventName, string details = null)
            {
                return;
            }

            internal static void WriteState(UnimatorSpineConstraint constraint, string eventName, string details = null)
            {
                return;
            }

            internal static void WriteStatic(string eventName, string details = null)
            {
                return;
            }

            static string BuildConstraintState(UnimatorSpineConstraint constraint)
            {
                if (constraint == null)
                    return "state=<null>";

                var parts = new List<string>(12)
                {
                    $"active={constraint.Active}",
                    $"weight={constraint.Weight:0.###}",
                    $"clamp={constraint._clampWeight:0.###}",
                    $"clampMax={constraint._clampMaxAngle:0.###}",
                    $"smoothing={constraint._clampSmoothing}",
                    $"maintainOffset={constraint._maintainOffset}",
                    $"accum={FormatVector3(constraint._accumulatedControlEuler)}",
                    $"effective={FormatVector3(constraint._effectiveControlEuler)}",
                    $"lastDelta={FormatVector3(constraint._lastFrameControlDeltaEuler)}",
                    $"observed={constraint._hasObservedTargetRotation}",
                    $"lastObserved={FormatVector3(constraint._lastObservedTargetLocalEuler)}"
                };

                if (constraint._target != null)
                {
                    parts.Add($"targetPath={GetTransformDebugPath(constraint._target)}");
                    parts.Add($"targetLocalRot={FormatQuaternion(constraint._target.localRotation)}");
                    parts.Add($"targetLocalPos={FormatVector3(constraint._target.localPosition)}");
                    parts.Add($"targetHint={FormatVector3(GetLocalEulerHint(constraint._target))}");
                    parts.Add($"targetTracked={FormatVector3(constraint.GetTargetLocalEulerForTracking(out bool usesHint))}");
                    parts.Add($"targetUsesHint={usesHint}");
                }

                if (constraint._hasSetupTargetPose)
                {
                    parts.Add($"setupTargetRot={FormatQuaternion(constraint._setupTargetLocalRotation)}");
                    parts.Add($"setupTargetHint={FormatVector3(constraint._setupTargetLocalEulerHint)}");
                }

                if (constraint._spineBones != null)
                {
                    for (int i = 0; i < constraint._spineBones.Count; i++)
                    {
                        Transform bone = constraint._spineBones[i];
                        if (bone == null)
                        {
                            parts.Add($"bone[{i}]=<null>");
                            continue;
                        }

                        parts.Add(
                            $"bone[{i}]={GetTransformDebugPath(bone)} local={FormatQuaternion(bone.localRotation)} world={FormatQuaternion(bone.rotation)}");
                    }
                }

                return string.Join(" ", parts);
            }

            static Vector3 GetLocalEulerHint(Transform target)
            {
                if (target == null)
                    return Vector3.zero;

                try
                {
                    var serialized = new SerializedObject(target);
                    SerializedProperty hint = serialized.FindProperty("m_LocalEulerAnglesHint");
                    return hint != null ? hint.vector3Value : Vector3.zero;
                }
                catch
                {
                    return Vector3.zero;
                }
            }
        }
#endif
    }
}
