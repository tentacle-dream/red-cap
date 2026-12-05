using UnityEngine;

namespace Unimator.ConstraintManaher
{
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public sealed class UnimatorBezierPoint : MonoBehaviour
    {
        [SerializeField] private Vector3 _tangentInLocal = new Vector3(-0.25f, 0f, 0f);
        [SerializeField] private Vector3 _tangentOutLocal = new Vector3(0.25f, 0f, 0f);
        [SerializeField] private UnimatorBezierPath.TangentMode _mode = UnimatorBezierPath.TangentMode.Linked;

        [System.NonSerialized] private UnimatorBezierPath _path;
        [System.NonSerialized] private bool _hasTrackedState;
        [System.NonSerialized] private Vector3 _trackedLocalPosition;
        [System.NonSerialized] private Quaternion _trackedLocalRotation;
        [System.NonSerialized] private Vector3 _trackedLocalScale;
        [System.NonSerialized] private Vector3 _trackedTangentInLocal;
        [System.NonSerialized] private Vector3 _trackedTangentOutLocal;
        [System.NonSerialized] private UnimatorBezierPath.TangentMode _trackedMode;

        public UnimatorBezierPath Path
        {
            get
            {
                if (_path == null)
                    _path = GetComponentInParent<UnimatorBezierPath>();
                return _path;
            }
        }

        public Vector3 PositionLocal
        {
            get => transform.localPosition;
            set
            {
                if (transform.localPosition == value)
                    return;

                transform.localPosition = value;
                NotifyPathChanged();
            }
        }

        public Vector3 PositionWorld
        {
            get => transform.position;
            set
            {
                if (transform.position == value)
                    return;

                transform.position = value;
                NotifyPathChanged();
            }
        }

        public UnimatorBezierPath.TangentMode Mode
        {
            get => _mode;
            set
            {
                if (_mode == value)
                    return;

                _mode = value;
                if (_mode == UnimatorBezierPath.TangentMode.Linked)
                    _tangentInLocal = -_tangentOutLocal;

                NotifyPathChanged();
            }
        }

        public Vector3 TangentInLocal
        {
            get => _tangentInLocal;
            set
            {
                if (_mode == UnimatorBezierPath.TangentMode.Linked)
                {
                    if (_tangentOutLocal == -value)
                        return;

                    _tangentInLocal = value;
                    _tangentOutLocal = -value;
                }
                else
                {
                    if (_tangentInLocal == value)
                        return;

                    _tangentInLocal = value;
                }

                NotifyPathChanged();
            }
        }

        public Vector3 TangentOutLocal
        {
            get => _tangentOutLocal;
            set
            {
                if (_mode == UnimatorBezierPath.TangentMode.Linked)
                {
                    if (_tangentOutLocal == value)
                        return;

                    _tangentOutLocal = value;
                    _tangentInLocal = -value;
                }
                else
                {
                    if (_tangentOutLocal == value)
                        return;

                    _tangentOutLocal = value;
                }

                NotifyPathChanged();
            }
        }

        public Vector3 TangentInWorld
        {
            get => transform.TransformPoint(_tangentInLocal);
            set => TangentInLocal = transform.InverseTransformPoint(value);
        }

        public Vector3 TangentOutWorld
        {
            get => transform.TransformPoint(_tangentOutLocal);
            set => TangentOutLocal = transform.InverseTransformPoint(value);
        }

        internal void ApplyKnot(UnimatorBezierPath.Knot knot)
        {
            transform.localPosition = knot.Position;
            _mode = knot.Mode;
            _tangentOutLocal = ConvertPathLocalTangentToControlLocalPoint(knot.TangentOut);
            _tangentInLocal = knot.Mode == UnimatorBezierPath.TangentMode.Linked
                ? -_tangentOutLocal
                : ConvertPathLocalTangentToControlLocalPoint(knot.TangentIn);
            CaptureTrackedState();
        }

        internal UnimatorBezierPath.Knot ToKnot()
        {
            Vector3 tangentOut = ConvertControlLocalPointToPathLocalTangent(_tangentOutLocal);
            Vector3 tangentIn = _mode == UnimatorBezierPath.TangentMode.Linked
                ? -tangentOut
                : ConvertControlLocalPointToPathLocalTangent(_tangentInLocal);

            return new UnimatorBezierPath.Knot
            {
                Position = transform.localPosition,
                TangentIn = tangentIn,
                TangentOut = tangentOut,
                Mode = _mode
            };
        }

        internal void ApplySetupState(
            Vector3 localPosition,
            Quaternion localRotation,
            Vector3 localScale,
            Vector3 tangentInLocal,
            Vector3 tangentOutLocal,
            UnimatorBezierPath.TangentMode mode)
        {
            transform.localPosition = localPosition;
            transform.localRotation = localRotation;
            transform.localScale = localScale;
            _mode = mode;
            _tangentInLocal = tangentInLocal;
            _tangentOutLocal = tangentOutLocal;
            if (_mode == UnimatorBezierPath.TangentMode.Linked)
                _tangentInLocal = -_tangentOutLocal;
            CaptureTrackedState();
        }

        private void OnEnable()
        {
            CaptureTrackedState();
            NotifyPathHierarchyChanged();
        }

        private void OnDisable()
        {
            NotifyPathHierarchyChanged();
        }

        private void OnValidate()
        {
            if (_mode == UnimatorBezierPath.TangentMode.Linked)
                _tangentInLocal = -_tangentOutLocal;

            CaptureTrackedState();
            NotifyPathChanged();
        }

        private void OnTransformParentChanged()
        {
            _path = null;
            NotifyPathHierarchyChanged();
        }

        private void OnDestroy()
        {
            NotifyPathHierarchyChanged();
        }

        private void Update()
        {
            if (!HasTrackedStateChanged())
                return;

            CaptureTrackedState();
            NotifyPathChanged();
        }

        private void NotifyPathChanged()
        {
            Path?.NotifyPointChanged();
        }

        private void NotifyPathHierarchyChanged()
        {
            Path?.NotifyPointHierarchyChanged();
        }

        private bool HasTrackedStateChanged()
        {
            if (!_hasTrackedState)
                return true;

            return _trackedLocalPosition != transform.localPosition ||
                   Quaternion.Angle(_trackedLocalRotation, transform.localRotation) > 0.001f ||
                   _trackedLocalScale != transform.localScale ||
                   _trackedTangentInLocal != _tangentInLocal ||
                   _trackedTangentOutLocal != _tangentOutLocal ||
                   _trackedMode != _mode;
        }

        private void CaptureTrackedState()
        {
            _trackedLocalPosition = transform.localPosition;
            _trackedLocalRotation = transform.localRotation;
            _trackedLocalScale = transform.localScale;
            _trackedTangentInLocal = _tangentInLocal;
            _trackedTangentOutLocal = _tangentOutLocal;
            _trackedMode = _mode;
            _hasTrackedState = true;
        }

        // Knots are serialized in path-local space even when the editable knot transform is rotated or scaled.
        private Vector3 ConvertControlLocalPointToPathLocalTangent(Vector3 controlLocalPoint)
        {
            var path = Path;
            if (path == null)
                return controlLocalPoint;

            Vector3 worldPoint = transform.TransformPoint(controlLocalPoint);
            return path.transform.InverseTransformPoint(worldPoint) - transform.localPosition;
        }

        private Vector3 ConvertPathLocalTangentToControlLocalPoint(Vector3 pathLocalTangent)
        {
            var path = Path;
            if (path == null)
                return pathLocalTangent;

            Vector3 worldPoint = path.transform.TransformPoint(transform.localPosition + pathLocalTangent);
            return transform.InverseTransformPoint(worldPoint);
        }
    }
}
