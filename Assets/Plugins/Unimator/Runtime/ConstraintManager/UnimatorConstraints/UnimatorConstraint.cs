using System;
using System.Collections.Generic;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace Unimator.ConstraintManaher
{
    [ExecuteAlways]
#if UNITY_6000_5_OR_NEWER
    // Evaluation scratch buffers and frame guards are owned by the batch evaluator
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    public abstract class UnimatorConstraint : MonoBehaviour
    {
        private static readonly List<UnimatorConstraint> s_EvaluationBuffer = new List<UnimatorConstraint>(128);
        private static readonly List<UnimatorConstraint> s_PipelineBuffer = new List<UnimatorConstraint>(128);
        private static readonly List<float> s_PipelineWeightBuffer = new List<float>(128);
        private static readonly Comparison<UnimatorConstraint> s_EvaluationComparison = CompareForEvaluation;
        private static readonly Dictionary<int, int> s_LastEditEvaluationFrameByRoot = new Dictionary<int, int>(64);
        private static readonly Dictionary<int, int> s_LastPlayEvaluationFrameByRoot = new Dictionary<int, int>(64);
        private static bool s_IsBatchEvaluating;

        [SerializeField] private bool _active = true;
        [SerializeField] private bool _animationKeyingEnabled;
        [SerializeField, Range(0f, 1f)] private float _weight = 1f;
        [SerializeField] private bool _updateInEditMode = true;
        [SerializeField] private bool _updateInPlayMode = true;
        [SerializeField, HideInInspector] private bool _editModeAnimationOnly;
        [SerializeField, HideInInspector] private bool _createdByConstraintManager;
        [SerializeField, HideInInspector] private bool _hasUiOrder;
        [SerializeField, HideInInspector] private int _uiOrder;
#if UNITY_EDITOR
        [System.NonSerialized] private int _lastAnimationWindowSampleFrame = -1;
        [System.NonSerialized] private bool _sampledByAnimationWindowInCurrentAnimationMode;
#endif

        public bool Active
        {
            get => _active;
            set => _active = value;
        }

        public float Weight
        {
            get => _weight;
            set => _weight = Mathf.Clamp01(value);
        }

        public bool AnimationKeyingEnabled
        {
            get => _animationKeyingEnabled;
            set => _animationKeyingEnabled = value;
        }

        public bool UpdateInEditMode
        {
            get => _updateInEditMode;
            set => _updateInEditMode = value;
        }

        public bool UpdateInPlayMode
        {
            get => _updateInPlayMode;
            set => _updateInPlayMode = value;
        }

        public bool EditModeAnimationOnly
        {
            get => _editModeAnimationOnly;
            set => _editModeAnimationOnly = value;
        }

        public bool CreatedByConstraintManager
        {
            get => _createdByConstraintManager;
            set => _createdByConstraintManager = value;
        }

        public bool HasUiOrder => _hasUiOrder;

        public int UiOrder
        {
            get => _uiOrder;
            set
            {
                _uiOrder = value;
                _hasUiOrder = true;
            }
        }

        public static void SortForEvaluation(UnimatorConstraint[] constraints)
        {
            if (constraints == null || constraints.Length <= 1)
                return;

            Array.Sort(constraints, s_EvaluationComparison);
        }

        public static void SortForEvaluation(List<UnimatorConstraint> constraints)
        {
            if (constraints == null || constraints.Count <= 1)
                return;

            constraints.Sort(s_EvaluationComparison);
        }

        // Transform.lossyScale uses the scale in the world rotation basis. A sheared
        // matrix's column lengths (Matrix4x4.lossyScale) do not give that same scale.
        protected static Vector3 GetWorldScaleForLocalPose(Transform target, Quaternion rotation, Vector3 scale)
        {
            Matrix4x4 matrix = Matrix4x4.TRS(Vector3.zero, rotation, scale);
            Quaternion worldRotation = rotation;
            if (target.parent != null)
            {
                matrix = target.parent.localToWorldMatrix * matrix;
                // Mirrored parents reflect the child's rotation as well as its axes.
                Vector3 parentScale = target.parent.lossyScale;
                float x = Mathf.Sign(parentScale.x), y = Mathf.Sign(parentScale.y), z = Mathf.Sign(parentScale.z);
                Quaternion reflected = new Quaternion(rotation.x * y * z, rotation.y * x * z, rotation.z * x * y, rotation.w);
                worldRotation = target.parent.rotation * reflected;
            }
            Quaternion inverse = Quaternion.Inverse(worldRotation);
            return new Vector3((inverse * (Vector3)matrix.GetColumn(0)).x,
                (inverse * (Vector3)matrix.GetColumn(1)).y,
                (inverse * (Vector3)matrix.GetColumn(2)).z);
        }

        protected static void SetWorldScale(Transform target, Vector3 desired)
        {
            if (target == null) return;
            Vector3 factors = GetWorldScaleForLocalPose(target, target.localRotation, Vector3.one);
            Vector3 local = target.localScale;
            for (int axis = 0; axis < 3; axis++)
                if (float.IsFinite(desired[axis]) && float.IsFinite(factors[axis]) && Mathf.Abs(factors[axis]) > 0.000001f)
                {
                    float value = desired[axis] / factors[axis];
                    if (float.IsFinite(value)) local[axis] = value;
                }
            target.localScale = local;
        }

        public static void RestoreBeforeAnimationSample(Transform root)
        {
            if (root == null) return;
            var constraints = root.GetComponentsInChildren<UnimatorConstraint>(true);
            SortForEvaluation(constraints);
            for (int i = constraints.Length - 1; i >= 0; i--)
            {
                if (constraints[i] is UnimatorAnimBoneConstraint animBone)
                {
                    animBone.RestoreBasePose();
#if UNITY_EDITOR
                    animBone.SetSampledEditorRotationSource(null);
#endif
                }
                else if (constraints[i] is UnimatorTransformMapConstraint map) map.RestoreAdditiveBasePoseBeforeAnimationSample();
                else if (constraints[i] is UnimatorDependencyConstraint dependency) dependency.RestoreAdditiveBasePoseBeforeAnimationSample();
                else if (constraints[i] is UnimatorDistancePoseConstraint distancePose) distancePose.RestoreBasePoseBeforeAnimationSample();
            }
        }

        public void Evaluate()
        {
            if (!_active) return;

            bool isPlaying = Application.isPlaying;
            if (!isPlaying && !_updateInEditMode) return;
            if (isPlaying && !_updateInPlayMode) return;

            float w = Mathf.Clamp01(_weight);
            if (w <= 0f) return;

            OnEvaluate(w);
        }

        public void EvaluateAtWeight(float weight)
        {
            float w = Mathf.Clamp01(weight);
            if (w <= 0f) return;
            OnEvaluate(w);
        }

#if UNITY_EDITOR
        public void MarkAnimationWindowSampledThisFrame()
        {
            _lastAnimationWindowSampleFrame = Time.frameCount;
            if (AnimationMode.InAnimationMode())
                _sampledByAnimationWindowInCurrentAnimationMode = true;
        }

        private bool WasSampledByAnimationWindowThisFrame()
        {
            if (!AnimationMode.InAnimationMode())
            {
                _sampledByAnimationWindowInCurrentAnimationMode = false;
                return _lastAnimationWindowSampleFrame == Time.frameCount;
            }

            return _sampledByAnimationWindowInCurrentAnimationMode || _lastAnimationWindowSampleFrame == Time.frameCount;
        }

#endif

        protected abstract void OnEvaluate(float weight);

        protected virtual int GetPipelineIterationsInternal()
        {
            return 1;
        }

        protected virtual void OnPipelineReadPoseInternal(float weight)
        {
        }

        protected virtual void OnPipelinePreSolveInternal(float weight)
        {
        }

        protected virtual void OnPipelineSolveInternal(float weight, int iteration, int iterationCount)
        {
            if (iteration == iterationCount - 1)
                OnEvaluate(weight);
        }

        protected virtual void OnPipelinePostSolveInternal(float weight)
        {
        }

        protected virtual void OnPipelineWritePoseInternal(float weight)
        {
        }

        protected virtual void Update()
        {
            if (Application.isPlaying)
                return;

            TryRunOrderedBatch(this, playPhase: false);
        }

        protected virtual void LateUpdate()
        {
            if (!Application.isPlaying)
                return;

            TryRunOrderedBatch(this, playPhase: true);
        }

        private static int CompareForEvaluation(UnimatorConstraint a, UnimatorConstraint b)
        {
            if (a == null && b == null) return 0;
            if (a == null) return 1;
            if (b == null) return -1;

            UnimatorConstraint aAnchor = ResolveSortAnchor(a);
            UnimatorConstraint bAnchor = ResolveSortAnchor(b);
            if (aAnchor != bAnchor)
            {
                int anchorCmp = CompareByUiOrderNameAndId(aAnchor, bAnchor);
                if (anchorCmp != 0)
                    return anchorCmp;
            }

            bool aManagedChild = IsManagedMultiReferentialChildOf(a, aAnchor);
            bool bManagedChild = IsManagedMultiReferentialChildOf(b, bAnchor);
            if (aManagedChild != bManagedChild)
                return aManagedChild ? -1 : 1;

            return CompareByUiOrderNameAndId(a, b);
        }

        private static UnimatorConstraint ResolveSortAnchor(UnimatorConstraint constraint)
        {
            if (constraint is UnimatorMultiReferentialConstraint multi &&
                multi.IsManagedByTwoBoneIK &&
                multi.OwnerTwoBoneIK != null)
            {
                return multi.OwnerTwoBoneIK;
            }

            return constraint;
        }

        private static bool IsManagedMultiReferentialChildOf(UnimatorConstraint candidate, UnimatorConstraint owner)
        {
            return candidate is UnimatorMultiReferentialConstraint multi &&
                   multi.IsManagedByTwoBoneIK &&
                   multi.OwnerTwoBoneIK == owner;
        }

        private static int CompareByUiOrderNameAndId(UnimatorConstraint a, UnimatorConstraint b)
        {
            if (a == null && b == null) return 0;
            if (a == null) return 1;
            if (b == null) return -1;

            bool aHas = a._hasUiOrder;
            bool bHas = b._hasUiOrder;
            if (aHas != bHas)
                return aHas ? -1 : 1;

            if (aHas && bHas)
            {
                int cmp = a._uiOrder.CompareTo(b._uiOrder);
                if (cmp != 0) return cmp;
            }

            string aName = a.gameObject != null ? a.gameObject.name : a.name;
            string bName = b.gameObject != null ? b.gameObject.name : b.name;
            int nameCmp = string.CompareOrdinal(aName, bName);
            if (nameCmp != 0)
                return nameCmp;

            return UnimatorObjectId.Get(a).CompareTo(UnimatorObjectId.Get(b));
        }
        private static void TryRunOrderedBatch(UnimatorConstraint source, bool playPhase)
        {
            if (source == null || source.transform == null)
                return;
            if (s_IsBatchEvaluating)
                return;

            Transform root = ResolveEvaluationRoot(source.transform);
            if (root == null)
                return;

            int rootId = UnimatorObjectId.Get(root);
            int frame = Time.frameCount;
            int lastFrame;
            if (playPhase)
            {
                if (s_LastPlayEvaluationFrameByRoot.TryGetValue(rootId, out lastFrame) && lastFrame == frame)
                    return;
                s_LastPlayEvaluationFrameByRoot[rootId] = frame;
            }
            else
            {
                if (s_LastEditEvaluationFrameByRoot.TryGetValue(rootId, out lastFrame) && lastFrame == frame)
                    return;
                s_LastEditEvaluationFrameByRoot[rootId] = frame;
            }

            s_IsBatchEvaluating = true;
            try
            {
                EvaluateBatch(root, playPhase);
            }
            finally
            {
                s_IsBatchEvaluating = false;
            }
        }

        private static void EvaluateBatch(Transform root, bool playPhase)
        {
            CollectEvaluatableConstraints(root, s_EvaluationBuffer);
            if (s_EvaluationBuffer.Count == 0)
                return;

            SortForEvaluation(s_EvaluationBuffer);

            // Peel outstanding outputs in reverse order before any solver reads the new pose.
            // A preview-sampled constraint must keep its output until the next AnimationWindow sample.
            for (int i = s_EvaluationBuffer.Count - 1; i >= 0; i--)
                if (s_EvaluationBuffer[i].ShouldEvaluateInPhase(playPhase, ignoreInfluence: true))
                {
                    if (s_EvaluationBuffer[i] is UnimatorAnimBoneConstraint animBone) animBone.RestoreBasePose();
                    else if (s_EvaluationBuffer[i] is UnimatorTransformMapConstraint map) map.RestoreAdditiveBasePoseBeforeAnimationSample();
                }

            s_PipelineBuffer.Clear();
            s_PipelineWeightBuffer.Clear();

            for (int i = 0; i < s_EvaluationBuffer.Count; i++)
            {
                var constraint = s_EvaluationBuffer[i];
                if (constraint == null)
                    continue;
                if (constraint is UnimatorAnimBoneConstraint animBone)
                {
                    // AnimBone is an ordered pose/parameter boundary. Finish earlier solvers before
                    // reading its controller, then let later solvers read its outputs and fresh weights.
                    UnimatorSolverPipeline.Evaluate(root, s_PipelineBuffer, s_PipelineWeightBuffer);
                    s_PipelineBuffer.Clear();
                    s_PipelineWeightBuffer.Clear();
                    if (constraint.ShouldEvaluateInPhase(playPhase)) animBone.EvaluateAtWeight(animBone.Weight);
                    continue;
                }
                if (!constraint.ShouldEvaluateInPhase(playPhase))
                    continue;

                s_PipelineBuffer.Add(constraint);
                s_PipelineWeightBuffer.Add(Mathf.Clamp01(constraint._weight));
            }

            try
            {
                UnimatorSolverPipeline.Evaluate(root, s_PipelineBuffer, s_PipelineWeightBuffer);
            }
            finally
            {
                s_PipelineBuffer.Clear();
                s_PipelineWeightBuffer.Clear();
            }
        }

        private static void CollectEvaluatableConstraints(Transform root, List<UnimatorConstraint> output)
        {
            output.Clear();
            if (root == null)
                return;

            var all = root.GetComponentsInChildren<UnimatorConstraint>(true);
            if (all == null || all.Length == 0)
                return;

            for (int i = 0; i < all.Length; i++)
            {
                var constraint = all[i];
                if (constraint == null || !constraint.isActiveAndEnabled)
                    continue;
                output.Add(constraint);
            }
        }

        private static Transform ResolveEvaluationRoot(Transform tr)
        {
            if (tr == null)
                return null;

            var animator = tr.GetComponentInParent<Animator>();
            if (animator != null)
                return animator.transform;

            return tr.root;
        }

        private bool ShouldEvaluateInPhase(bool playPhase, bool ignoreInfluence = false)
        {
            if (!isActiveAndEnabled || (!_active && !ignoreInfluence))
                return false;

            float w = Mathf.Clamp01(_weight);
            if (w <= 0f && !ignoreInfluence)
                return false;

            if (playPhase)
            {
                if (!Application.isPlaying)
                    return false;
                return _updateInPlayMode;
            }

            if (Application.isPlaying)
                return false;

            if (!_updateInEditMode)
                return false;

#if UNITY_EDITOR
            if (_editModeAnimationOnly && !AnimationMode.InAnimationMode())
                return false;

            // In AnimationMode the AnimationWindow resamples the clip and evaluates constraints
            // from the resample pipeline. Running again in Edit Update causes extra integration
            // (object keeps drifting to target when mouse moves / scene repaints).
            //
            // Important: some constraints can be outside active animation root and therefore
            // are not sampled by AnimationWindow in this frame. Those should still evaluate
            // in Edit Update, otherwise they appear "not working" in preview/bind.
            if (AnimationMode.InAnimationMode())
            {
                bool sampledByAnimationWindow = WasSampledByAnimationWindowThisFrame();
                if (sampledByAnimationWindow)
                    return false;
            }
#endif
            return true;
        }

        internal int GetPipelineIterations()
        {
            return Mathf.Max(1, GetPipelineIterationsInternal());
        }

        internal void OnPipelineReadPose(float weight)
        {
            OnPipelineReadPoseInternal(Mathf.Clamp01(weight));
        }

        internal void OnPipelinePreSolve(float weight)
        {
            OnPipelinePreSolveInternal(Mathf.Clamp01(weight));
        }

        internal void OnPipelineSolve(float weight, int iteration, int iterationCount)
        {
            OnPipelineSolveInternal(Mathf.Clamp01(weight), iteration, Mathf.Max(1, iterationCount));
        }

        internal void OnPipelinePostSolve(float weight)
        {
            OnPipelinePostSolveInternal(Mathf.Clamp01(weight));
        }

        internal void OnPipelineWritePose(float weight)
        {
            OnPipelineWritePoseInternal(Mathf.Clamp01(weight));
        }
    }

    internal static class UnimatorObjectId
    {
        public static int Get(UnityEngine.Object obj)
        {
            if (obj == null)
                return 0;

#if UNITY_6000_5_OR_NEWER
            return unchecked((int)UnityEngine.EntityId.ToULong(obj.GetEntityId()));
#else
            return obj.GetInstanceID();
#endif
        }
    }
}
