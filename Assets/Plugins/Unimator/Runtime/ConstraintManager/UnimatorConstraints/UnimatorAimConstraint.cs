using UnityEngine;

namespace Unimator.ConstraintManaher
{
    [AddComponentMenu("Unimator/Constraints/Aim")]
    public sealed class UnimatorAimConstraint : UnimatorConstraint, IUnimatorConstraintSnap
    {
        public enum RollMode
        {
            Auto,
            TargetRotation,
            UpObject
        }

        [Header("References")]
        [SerializeField] private Transform _constrained;
        [SerializeField] private Transform _target;
        [SerializeField] private Transform _worldUpObject;

        [Header("Axes (Local)")]
        [SerializeField] private Vector3 _localAimAxis = Vector3.forward;
        [SerializeField] private Vector3 _localUpAxis = Vector3.up;

        [Header("Options")]
        [SerializeField] private bool _maintainOffset = true;
        [SerializeField, InspectorName("2D Mode")] private bool _twoDMode;
        [SerializeField] private RollMode _rollMode = RollMode.Auto;

        [Header("Gizmo")]
        [SerializeField] private bool _drawGizmo = true;
        [SerializeField, Min(0.0001f)] private float _gizmoSize = 0.03f;
        [SerializeField] private Color _gizmoColor = new Color(0.2f, 0.8f, 1f, 1f);

        [SerializeField, HideInInspector] private Quaternion _rotationOffset = Quaternion.identity;
        [SerializeField, HideInInspector] private bool _hasRotationOffset;
        [SerializeField, HideInInspector] private float _rotationOffset2D;
        [SerializeField, HideInInspector] private bool _hasRotationOffset2D;
        [SerializeField, HideInInspector] private bool _hasSetupPose;
        [SerializeField, HideInInspector] private Vector3 _constrainedLocalPos;
        [SerializeField, HideInInspector] private Quaternion _constrainedLocalRot = Quaternion.identity;
        [SerializeField, HideInInspector] private Vector3 _targetLocalPos;
        [SerializeField, HideInInspector] private Quaternion _targetLocalRot = Quaternion.identity;
        [SerializeField, HideInInspector] private bool _hasWeightBase;
        [SerializeField, HideInInspector] private Quaternion _weightBaseLocalRot = Quaternion.identity;
        [System.NonSerialized] private bool _pipelineContextValid;

        public Transform Constrained
        {
            get => _constrained;
            set
            {
                if (_constrained == value)
                    return;
                _constrained = value;
                InvalidateCachedSetup();
            }
        }

        public Transform Target
        {
            get => _target;
            set
            {
                if (_target == value)
                    return;
                _target = value;
                InvalidateCachedSetup();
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
                InvalidateCachedSetup();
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
                InvalidateCachedSetup();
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
                InvalidateCachedSetup();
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
                if (!_maintainOffset)
                {
                    _rotationOffset = Quaternion.identity;
                    _hasRotationOffset = true;
                    _rotationOffset2D = 0f;
                    _hasRotationOffset2D = true;
                }
                else
                {
                    _hasRotationOffset = false;
                    _hasRotationOffset2D = false;
                }
            }
        }

        public bool TwoDMode
        {
            get => _twoDMode;
            set
            {
                if (_twoDMode == value)
                    return;
                _twoDMode = value;
                InvalidateCachedSetup();
            }
        }

        public RollMode AimRollMode
        {
            get => _rollMode;
            set
            {
                if (_rollMode == value)
                    return;
                _rollMode = value;
                InvalidateCachedSetup();
            }
        }

        public bool EffectiveTwoDMode => IsTwoDModeActive();
        public bool TwoDModeAutoByScene => !_twoDMode && IsSceneViewIn2DMode();

        public bool DrawGizmo
        {
            get => _drawGizmo;
            set => _drawGizmo = value;
        }

        public bool TrySolveTargetPoseForCurrentConstrainedPose(float fallbackDistance, out Vector3 targetWorldPosition, out Quaternion targetWorldRotation)
        {
            Transform target = _target != null ? _target : transform;
            targetWorldPosition = target != null ? target.position : Vector3.zero;
            targetWorldRotation = target != null ? target.rotation : Quaternion.identity;

            if (_constrained == null || target == null)
                return false;

            bool useTwoDMode = IsTwoDModeActive();
            EnsureSetupPoseCached();

            if (useTwoDMode)
            {
                EnsureRotationOffset2DInitialized(true);
                return TrySolveTargetPose2D(target, fallbackDistance, out targetWorldPosition, out targetWorldRotation);
            }

            EnsureRotationOffsetInitialized(false);
            return TrySolveTargetPose3D(target, fallbackDistance, out targetWorldPosition, out targetWorldRotation);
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

        void Reset()
        {
            _constrained = transform;
            _localAimAxis = Vector3.forward;
            _localUpAxis = Vector3.up;
            Snap();
        }

        public void Snap()
        {
            if (_constrained == null || _target == null)
            {
                _rotationOffset = Quaternion.identity;
                _hasRotationOffset = false;
                _rotationOffset2D = 0f;
                _hasRotationOffset2D = false;
                return;
            }

            bool useTwoDMode = IsTwoDModeActive();
            if (_maintainOffset && useTwoDMode)
            {
                if (TryGet2DAngles(_constrained.localRotation, out float currentAngleDeg, out float targetAngleDeg))
                    _rotationOffset2D = Mathf.DeltaAngle(targetAngleDeg, currentAngleDeg);
                else
                    _rotationOffset2D = 0f;

                _hasRotationOffset2D = true;
                _rotationOffset = Quaternion.identity;
                _hasRotationOffset = false;
            }
            else if (_maintainOffset)
            {
                Quaternion desired = ComputeDesiredRotation(_constrained.rotation);
                _rotationOffset = Quaternion.Inverse(desired) * _constrained.rotation;
                _hasRotationOffset = true;
                _rotationOffset2D = 0f;
                _hasRotationOffset2D = false;
            }
            else
            {
                _rotationOffset = Quaternion.identity;
                _hasRotationOffset = true;
                _rotationOffset2D = 0f;
                _hasRotationOffset2D = true;
            }

            _hasSetupPose = false;
            _constrainedLocalPos = _constrained.localPosition;
            _constrainedLocalRot = _constrained.localRotation;
            _hasSetupPose = true;

            _targetLocalPos = _target.localPosition;
            _targetLocalRot = _target.localRotation;
            _hasSetupPose = true;

            _weightBaseLocalRot = _constrained.localRotation;
            _hasWeightBase = true;
        }

        public void ResetToSetupPose()
        {
            if (!_hasSetupPose)
                return;

            if (_constrained != null)
            {
                _constrained.localPosition = _constrainedLocalPos;
                _constrained.localRotation = _constrainedLocalRot;
            }

            if (_target != null)
            {
                _target.localPosition = _targetLocalPos;
                _target.localRotation = _targetLocalRot;
            }

            Snap();
        }

        public bool TryGetResetRollPose(out Transform rollDriver, out Quaternion worldRotation)
        {
            rollDriver = null;
            worldRotation = Quaternion.identity;

            if (_constrained == null || _target == null || IsTwoDModeActive())
                return false;

            if (!TryGetRollDriver(out rollDriver))
                return false;

            Quaternion baseLocalRot = GetBaseLocalRotationForEvaluation();
            Quaternion parentRot = _constrained.parent != null ? _constrained.parent.rotation : Quaternion.identity;
            Quaternion aimAlignedRotation = ComputeAimAlignedRotation(parentRot * baseLocalRot);

            GetNormalizedAxes(out _, out Vector3 upAxis);
            Vector3 desiredWorldUp = aimAlignedRotation * upAxis;
            Vector3 currentWorldUp = rollDriver.up;
            if (desiredWorldUp.sqrMagnitude <= 1e-8f || currentWorldUp.sqrMagnitude <= 1e-8f)
                return false;

            worldRotation = Quaternion.FromToRotation(currentWorldUp, desiredWorldUp) * rollDriver.rotation;
            return true;
        }

        public bool ResetRoll()
        {
            if (!TryGetResetRollPose(out Transform rollDriver, out Quaternion worldRotation))
                return false;

            rollDriver.rotation = worldRotation;
            return true;
        }

        protected override void OnEvaluate(float weight)
        {
            EvaluateWithCurrentContext(weight);
        }

        protected override void OnPipelineReadPoseInternal(float weight)
        {
            _pipelineContextValid = _constrained != null && _target != null;
            if (_pipelineContextValid)
                EnsureSetupPoseCached();
        }

        protected override void OnPipelineSolveInternal(float weight, int iteration, int iterationCount)
        {
            if (iteration != iterationCount - 1)
                return;
            if (!_pipelineContextValid)
                return;

            EvaluateWithCurrentContext(weight);
        }

        protected override void OnPipelineWritePoseInternal(float weight)
        {
            _pipelineContextValid = false;
        }

        private void EvaluateWithCurrentContext(float weight)
        {
            if (_constrained == null || _target == null) return;

            EnsureSetupPoseCached();
            bool useTwoDMode = IsTwoDModeActive();

            Quaternion baseLocalRot = _constrained.localRotation;
            if (IsInEditorAnimationMode())
            {
                // In AnimationMode the freshly sampled local pose already carries the
                // animated/additive value. Blend from it instead of the frozen setup pose
                // so additive layers are preserved at weight < 1.
            }
            else if (_hasSetupPose)
            {
                baseLocalRot = _constrainedLocalRot;
            }
            else if (_hasWeightBase)
            {
                baseLocalRot = _weightBaseLocalRot;
            }
            else if (weight < 1f)
            {
                _weightBaseLocalRot = _constrained.localRotation;
                _hasWeightBase = true;
                baseLocalRot = _weightBaseLocalRot;
            }

            if (useTwoDMode)
            {
                EnsureRotationOffset2DInitialized(useTwoDMode);
                Quaternion desiredLocal = ComputeDesiredLocalRotation2D(baseLocalRot);
                _constrained.localRotation = Quaternion.Slerp(baseLocalRot, desiredLocal, weight);
                return;
            }

            EnsureRotationOffsetInitialized(useTwoDMode);

            Quaternion parentRot = _constrained.parent != null ? _constrained.parent.rotation : Quaternion.identity;
            Quaternion baseRot = parentRot * baseLocalRot;
            Quaternion desired = ComputeDesiredRotation(baseRot);
            if (_maintainOffset && _hasRotationOffset)
                desired = desired * _rotationOffset;

            _constrained.rotation = Quaternion.Slerp(baseRot, desired, weight);
        }

        private static bool IsInEditorAnimationMode()
        {
#if UNITY_EDITOR
            return UnityEditor.AnimationMode.InAnimationMode();
#else
            return false;
#endif
        }

        private void EnsureSetupPoseCached()
        {
            if (_hasSetupPose || _constrained == null || _target == null)
                return;

            _constrainedLocalPos = _constrained.localPosition;
            _constrainedLocalRot = _constrained.localRotation;
            _targetLocalPos = _target.localPosition;
            _targetLocalRot = _target.localRotation;
            _hasSetupPose = true;
        }

        private void EnsureRotationOffsetInitialized(bool useTwoDMode)
        {
            if (useTwoDMode)
                return;

            if (!_maintainOffset)
            {
                _rotationOffset = Quaternion.identity;
                _hasRotationOffset = true;
                return;
            }

            if (_hasRotationOffset || _constrained == null || _target == null)
                return;

            Vector3 toTarget = _target.position - _constrained.position;
            if (toTarget.sqrMagnitude <= 1e-8f)
                return;

            Quaternion desired = ComputeDesiredRotation(_constrained.rotation);
            _rotationOffset = Quaternion.Inverse(desired) * _constrained.rotation;
            _hasRotationOffset = true;
        }

        private void EnsureRotationOffset2DInitialized(bool useTwoDMode)
        {
            if (!useTwoDMode)
                return;

            if (!_maintainOffset)
            {
                _rotationOffset2D = 0f;
                _hasRotationOffset2D = true;
                return;
            }

            if (_hasRotationOffset2D)
                return;

            if (!TryGet2DAngles(_constrained.localRotation, out float currentAngleDeg, out float targetAngleDeg))
                return;

            _rotationOffset2D = Mathf.DeltaAngle(targetAngleDeg, currentAngleDeg);
            _hasRotationOffset2D = true;
        }

        private void InvalidateCachedSetup()
        {
            _hasSetupPose = false;
            _hasWeightBase = false;
            _hasRotationOffset = !_maintainOffset;
            _hasRotationOffset2D = !_maintainOffset;
            if (!_maintainOffset)
            {
                _rotationOffset = Quaternion.identity;
                _rotationOffset2D = 0f;
            }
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

        private Quaternion ComputeDesiredLocalRotation2D(Quaternion baseLocalRotation)
        {
            if (!TryGet2DAngles(baseLocalRotation, out float currentAngleDeg, out float targetAngleDeg))
                return baseLocalRotation;

            float desiredAngle = targetAngleDeg;
            if (_maintainOffset && _hasRotationOffset2D)
                desiredAngle += _rotationOffset2D;

            float delta = Mathf.DeltaAngle(currentAngleDeg, desiredAngle);
            return Quaternion.AngleAxis(delta, Vector3.forward) * baseLocalRotation;
        }

        private bool TryGet2DAngles(Quaternion localRotation, out float currentAngleDeg, out float targetAngleDeg)
        {
            currentAngleDeg = 0f;
            targetAngleDeg = 0f;

            Vector2 targetDir = GetTargetDirection2DInParentSpace();
            if (targetDir.sqrMagnitude <= 1e-8f)
                return false;

            Vector2 axis = GetLocalAimAxis2D();
            Vector3 currentAxis = localRotation * new Vector3(axis.x, axis.y, 0f);
            Vector2 currentDir = new Vector2(currentAxis.x, currentAxis.y);
            if (currentDir.sqrMagnitude <= 1e-8f)
                return false;

            targetDir.Normalize();
            currentDir.Normalize();

            currentAngleDeg = Mathf.Atan2(currentDir.y, currentDir.x) * Mathf.Rad2Deg;
            targetAngleDeg = Mathf.Atan2(targetDir.y, targetDir.x) * Mathf.Rad2Deg;
            return true;
        }

        private Vector2 GetTargetDirection2DInParentSpace()
        {
            Vector3 toTarget = _target.position - _constrained.position;
            if (toTarget.sqrMagnitude <= 1e-8f)
                return Vector2.zero;

            Vector3 local = _constrained.parent != null
                ? _constrained.parent.InverseTransformDirection(toTarget)
                : toTarget;

            Vector2 v = new Vector2(local.x, local.y);
            if (v.sqrMagnitude <= 1e-8f)
                return Vector2.zero;

            return v.normalized;
        }

        private Vector2 GetLocalAimAxis2D()
        {
            Vector2 axis = new Vector2(_localAimAxis.x, _localAimAxis.y);
            if (axis.sqrMagnitude <= 1e-8f)
                axis = new Vector2(_localUpAxis.x, _localUpAxis.y);
            if (axis.sqrMagnitude <= 1e-8f)
                axis = Vector2.right;
            return axis.normalized;
        }

        Quaternion ComputeDesiredRotation(Quaternion sourceRotation)
        {
            Quaternion desired = ComputeAimAlignedRotation(sourceRotation);
            if (!TryGetRollWorldUp(out Vector3 worldUp))
                return desired;

            GetNormalizedAxes(out Vector3 aim, out Vector3 upAxis);
            Vector3 toTarget = _target.position - _constrained.position;
            if (toTarget.sqrMagnitude <= 1e-8f)
                return desired;

            Vector3 desiredAimWorld = toTarget.normalized;
            Vector3 currentUpWorld = desired * upAxis;
            Vector3 upProjected = Vector3.ProjectOnPlane(worldUp, desiredAimWorld);
            Vector3 currentUpProjected = Vector3.ProjectOnPlane(currentUpWorld, desiredAimWorld);
            if (upProjected.sqrMagnitude <= 1e-8f || currentUpProjected.sqrMagnitude <= 1e-8f)
                return desired;

            float twist = Vector3.SignedAngle(currentUpProjected, upProjected, desiredAimWorld);
            return Quaternion.AngleAxis(twist, desiredAimWorld) * desired;
        }

        private Quaternion ComputeAimAlignedRotation(Quaternion sourceRotation)
        {
            Vector3 toTarget = _target.position - _constrained.position;
            if (toTarget.sqrMagnitude <= 1e-8f)
                return sourceRotation;

            GetNormalizedAxes(out Vector3 aim, out _);
            Vector3 desiredAimWorld = toTarget.normalized;
            Vector3 currentAimWorld = sourceRotation * aim;
            if (currentAimWorld.sqrMagnitude <= 1e-8f)
                return sourceRotation;

            return Quaternion.FromToRotation(currentAimWorld, desiredAimWorld) * sourceRotation;
        }

        private bool TrySolveTargetPose2D(Transform target, float fallbackDistance, out Vector3 targetWorldPosition, out Quaternion targetWorldRotation)
        {
            targetWorldPosition = target.position;
            targetWorldRotation = target.rotation;

            Vector2 axis = GetLocalAimAxis2D();
            Vector3 currentAxis = _constrained.localRotation * new Vector3(axis.x, axis.y, 0f);
            Vector2 currentDirection = new Vector2(currentAxis.x, currentAxis.y);
            if (currentDirection.sqrMagnitude <= 1e-8f)
                return false;

            currentDirection.Normalize();
            float finalAimAngle = Mathf.Atan2(currentDirection.y, currentDirection.x) * Mathf.Rad2Deg;
            float targetAngle = finalAimAngle;
            if (_maintainOffset && _hasRotationOffset2D)
                targetAngle -= _rotationOffset2D;

            float radians = targetAngle * Mathf.Deg2Rad;
            Vector3 parentSpaceDirection = new Vector3(Mathf.Cos(radians), Mathf.Sin(radians), 0f);
            if (parentSpaceDirection.sqrMagnitude <= 1e-8f)
                return false;

            float distance = ResolveTargetSolveDistance(target, fallbackDistance);
            Vector3 worldDirection = _constrained.parent != null
                ? _constrained.parent.TransformDirection(parentSpaceDirection)
                : parentSpaceDirection;
            if (worldDirection.sqrMagnitude <= 1e-8f)
                return false;

            worldDirection.Normalize();
            targetWorldPosition = _constrained.position + worldDirection * distance;
            return true;
        }

        private bool TrySolveTargetPose3D(Transform target, float fallbackDistance, out Vector3 targetWorldPosition, out Quaternion targetWorldRotation)
        {
            targetWorldPosition = target.position;
            targetWorldRotation = target.rotation;

            GetNormalizedAxes(out Vector3 aim, out Vector3 upAxis);

            Quaternion solvedRotation = _constrained.rotation;
            if (_maintainOffset && _hasRotationOffset)
                solvedRotation = solvedRotation * Quaternion.Inverse(_rotationOffset);

            Vector3 desiredAimWorld = solvedRotation * aim;
            if (desiredAimWorld.sqrMagnitude <= 1e-8f)
                return false;

            desiredAimWorld.Normalize();
            targetWorldPosition = _constrained.position + desiredAimWorld * ResolveTargetSolveDistance(target, fallbackDistance);

            bool rollDrivenByTargetRotation = _rollMode == RollMode.TargetRotation;
            bool rollDrivenByTargetUpObject =
                _worldUpObject != null &&
                (_rollMode == RollMode.UpObject || (_rollMode == RollMode.Auto && _worldUpObject != null)) &&
                (_worldUpObject == target || _worldUpObject.IsChildOf(target));

            if (rollDrivenByTargetRotation || rollDrivenByTargetUpObject)
            {
                Vector3 currentWorldUp = rollDrivenByTargetRotation ? target.up : _worldUpObject.up;
                Vector3 desiredWorldUp = solvedRotation * upAxis;
                if (currentWorldUp.sqrMagnitude > 1e-8f && desiredWorldUp.sqrMagnitude > 1e-8f)
                    targetWorldRotation = Quaternion.FromToRotation(currentWorldUp, desiredWorldUp) * target.rotation;
            }

            return true;
        }

        private Quaternion GetBaseLocalRotationForEvaluation()
        {
            EnsureSetupPoseCached();

            if (_hasSetupPose)
                return _constrainedLocalRot;
            if (_hasWeightBase)
                return _weightBaseLocalRot;
            return _constrained != null ? _constrained.localRotation : Quaternion.identity;
        }

        private void GetNormalizedAxes(out Vector3 aim, out Vector3 upAxis)
        {
            aim = _localAimAxis.sqrMagnitude > 1e-8f ? _localAimAxis.normalized : Vector3.forward;
            upAxis = _localUpAxis.sqrMagnitude > 1e-8f ? _localUpAxis.normalized : Vector3.up;
            if (Vector3.Cross(aim, upAxis).sqrMagnitude <= 1e-8f)
                upAxis = Mathf.Abs(Vector3.Dot(aim, Vector3.up)) < 0.99f ? Vector3.up : Vector3.right;
        }

        private bool TryGetRollWorldUp(out Vector3 worldUp)
        {
            worldUp = Vector3.zero;

            switch (_rollMode)
            {
                case RollMode.TargetRotation:
                    if (_target == null)
                        return false;
                    worldUp = _target.up;
                    break;

                case RollMode.UpObject:
                    if (_worldUpObject == null)
                        return false;
                    worldUp = _worldUpObject.up;
                    break;

                case RollMode.Auto:
                default:
                    if (_worldUpObject == null)
                        return false;
                    worldUp = _worldUpObject.up;
                    break;
            }

            return worldUp.sqrMagnitude > 1e-8f;
        }

        private bool TryGetRollDriver(out Transform rollDriver)
        {
            rollDriver = null;

            switch (_rollMode)
            {
                case RollMode.TargetRotation:
                    rollDriver = _target;
                    break;

                case RollMode.UpObject:
                    rollDriver = _worldUpObject;
                    break;

                case RollMode.Auto:
                default:
                    rollDriver = _worldUpObject;
                    break;
            }

            return rollDriver != null;
        }

        private float ResolveTargetSolveDistance(Transform target, float fallbackDistance)
        {
            float distance = fallbackDistance;
            if (distance <= 1e-4f && target != null && _constrained != null)
                distance = Vector3.Distance(target.position, _constrained.position);
            return distance > 1e-4f ? distance : 0.25f;
        }
    }
}
