using System;
using System.Collections.Generic;
using UnityEngine;

namespace Unimator.ConstraintManaher
{
    [ExecuteAlways]
    public sealed class UnimatorBezierPath : MonoBehaviour
    {
        public enum TangentMode
        {
            Broken,
            Linked,
            Smooth
        }

        [Serializable]
        public struct Knot
        {
            public Vector3 Position;
            public Vector3 TangentIn;
            public Vector3 TangentOut;
            public TangentMode Mode;
        }

        [SerializeField] private bool _closed;
        [SerializeField] private List<Knot> _knots = new List<Knot>();
        [SerializeField] private bool _useControlObjects = true;
        [SerializeField, Range(8, 64)] private int _segmentLutResolution = 30;
        [NonSerialized] private readonly List<UnimatorBezierPoint> _pointsCache = new List<UnimatorBezierPoint>();
        [NonSerialized] private bool _pointsCacheDirty = true;
        [NonSerialized] private int _suppressPointNotifications;

        [Header("Gizmo")]
        [SerializeField] private bool _drawGizmo = true;
        [SerializeField, Min(0.0001f)] private float _gizmoSize = 0.07f;
        [SerializeField] private Color _gizmoColor = new Color(0.2f, 1f, 0.2f, 1f);

        [Header("Scene Handles")]
        [SerializeField, Range(0.02f, 0.30f)] private float _knotHandleSize = 0.10f;
        [SerializeField] private bool _showTangentHandles = true;
        [SerializeField, Range(0.02f, 0.40f)] private float _tangentHandleSize = 0.05f;

        [NonSerialized] private bool _dirty = true;
        [NonSerialized] private int _cachedGeometryHash;
        [NonSerialized] private float _length;
        [NonSerialized] private float[] _segmentLengths;
        [NonSerialized] private float[] _segmentStartLengths;
        [NonSerialized] private DistanceToT[][] _distanceToT;
        private const float TangentEpsilon = 1e-4f;

        [Serializable]
        private struct DistanceToT
        {
            public float Distance;
            public float T;
        }

        public bool Closed
        {
            get => _closed;
            set
            {
                if (_closed == value) return;
                _closed = value;
                MarkDirty();
            }
        }

        public IList<Knot> Knots => _knots;

        public int PointCount
        {
            get
            {
                RefreshPointsCache();
                return _pointsCache.Count;
            }
        }

        public bool UseControlObjects
        {
            get => _useControlObjects;
            set
            {
                if (_useControlObjects == value)
                    return;

                _useControlObjects = value;
                if (_useControlObjects)
                {
                    EnsureControlObjects();
                    SyncControlsFromKnots();
                }

                MarkDirty();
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

        public Color GizmoColor
        {
            get => _gizmoColor;
            set => _gizmoColor = value;
        }

        public float KnotHandleSize
        {
            get => _knotHandleSize;
            set => _knotHandleSize = Mathf.Clamp(value, 0.02f, 0.30f);
        }

        public bool ShowTangentHandles
        {
            get => _showTangentHandles;
            set => _showTangentHandles = value;
        }

        public float TangentHandleSize
        {
            get => _tangentHandleSize;
            set => _tangentHandleSize = Mathf.Clamp(value, 0.02f, 0.40f);
        }

        public int SegmentLutResolution
        {
            get => _segmentLutResolution;
            set
            {
                int clamped = Mathf.Clamp(value, 8, 64);
                if (_segmentLutResolution == clamped) return;
                _segmentLutResolution = clamped;
                MarkDirty();
            }
        }

        public float Length
        {
            get
            {
                EnsureCache();
                return _length;
            }
        }

        public void MarkDirty()
        {
            ApplyManagedTangentModes();
            _dirty = true;
        }

        public bool TryGetPoint(int index, out UnimatorBezierPoint point)
        {
            RefreshPointsCache();
            if (index < 0 || index >= _pointsCache.Count)
            {
                point = null;
                return false;
            }

            point = _pointsCache[index];
            return point != null;
        }

        public void NotifyPointChanged()
        {
            if (_suppressPointNotifications > 0)
                return;

            SyncKnotsFromControls();
        }

        public void NotifyPointHierarchyChanged()
        {
            if (_suppressPointNotifications > 0)
                return;

            _pointsCacheDirty = true;
            SyncKnotsFromControls();
        }

        private void OnValidate()
        {
            NormalizeKnots();
#if UNITY_EDITOR
            if (!Application.isPlaying && _useControlObjects)
            {
                EnsureControlObjects();
                SyncControlsFromKnots();
            }
#endif
            MarkDirty();
        }

        private void Awake()
        {
            if (_knots == null)
                _knots = new List<Knot>();

            if (_knots.Count == 0)
                ResetToDefault();

#if UNITY_EDITOR
            if (!Application.isPlaying && _useControlObjects)
            {
                EnsureControlObjects();
                SyncControlsFromKnots();
            }
#endif
        }

        public void ResetToDefault()
        {
            _knots = new List<Knot>
            {
                new Knot
                {
                    Position = new Vector3(-0.5f, 0f, 0f),
                    TangentIn = new Vector3(-0.25f, 0f, 0f),
                    TangentOut = new Vector3(0.25f, 0f, 0f),
                    Mode = TangentMode.Linked,
                },
                new Knot
                {
                    Position = new Vector3(0.5f, 0f, 0f),
                    TangentIn = new Vector3(-0.25f, 0f, 0f),
                    TangentOut = new Vector3(0.25f, 0f, 0f),
                    Mode = TangentMode.Linked,
                }
            };
            NormalizeKnots();
#if UNITY_EDITOR
            if (!Application.isPlaying && _useControlObjects)
            {
                EnsureControlObjects(forceRebuild: true);
            }
#endif
            MarkDirty();
        }

        public void EnsureControlObjects(bool forceRebuild = false)
        {
            if (!_useControlObjects)
                return;

            if (_knots == null)
                _knots = new List<Knot>();

            RefreshPointsCache();
            bool hasPoints = _pointsCache.Count > 0;
            if (hasPoints && _knots.Count == 0)
                SyncKnotsFromControls();

            if (forceRebuild || HasLegacyControlHierarchy() || _pointsCache.Count != _knots.Count)
                RebuildPointsFromKnots();

            RemoveLegacyControlObjects();
        }

        public void SyncControlsFromKnots()
        {
            if (!_useControlObjects)
                return;

            ApplyManagedTangentModes();
            RefreshPointsCache();
            BeginSuppressPointNotifications();
            try
            {
                int count = Mathf.Min(_knots.Count, _pointsCache.Count);
                for (int i = 0; i < count; i++)
                {
                    var point = _pointsCache[i];
                    if (point == null)
                        continue;

                    point.ApplyKnot(_knots[i]);
                    point.transform.name = FormatPointName(i);
                }
            }
            finally
            {
                EndSuppressPointNotifications();
            }
        }

        public bool SyncKnotsFromControls()
        {
            if (!_useControlObjects)
                return false;

            RefreshPointsCache();
            if (_pointsCache.Count == 0)
                return false;

            bool changed = _knots == null || _knots.Count != _pointsCache.Count;
            if (_knots == null)
                _knots = new List<Knot>(_pointsCache.Count);

            if (_knots.Count != _pointsCache.Count)
            {
                _knots.Clear();
                for (int i = 0; i < _pointsCache.Count; i++)
                    _knots.Add(default);
            }

            for (int i = 0; i < _pointsCache.Count; i++)
            {
                var point = _pointsCache[i];
                if (point == null)
                    continue;

                point.transform.name = FormatPointName(i);
                var knot = point.ToKnot();
                var existing = _knots[i];
                if ((existing.Position - knot.Position).sqrMagnitude > 1e-10f ||
                    (existing.TangentOut - knot.TangentOut).sqrMagnitude > 1e-10f ||
                    (existing.TangentIn - knot.TangentIn).sqrMagnitude > 1e-10f ||
                    existing.Mode != knot.Mode)
                {
                    _knots[i] = knot;
                    changed = true;
                }
            }

            if (ApplyManagedTangentModes())
            {
                changed = true;
                SyncControlsFromKnots();
            }

            if (changed)
                _dirty = true;

            return changed;
        }

        public bool SetControlTangentWorldPosition(int index, bool setTangentOut, Vector3 worldPosition, bool linked)
        {
            if (!_useControlObjects)
                return false;

            if (!TryGetPoint(index, out var point) || point == null)
                return false;

            bool isLinkedMode = point.Mode == TangentMode.Linked || linked;

            if (isLinkedMode)
            {
                if (point.Mode != TangentMode.Linked)
                    point.Mode = TangentMode.Linked;

                Vector3 knotWorld = point.PositionWorld;
                Vector3 worldDelta = worldPosition - knotWorld;
                if (worldDelta.sqrMagnitude <= TangentEpsilon * TangentEpsilon)
                    worldDelta = setTangentOut ? (point.TangentOutWorld - knotWorld) : (point.TangentInWorld - knotWorld);

                if (worldDelta.sqrMagnitude <= TangentEpsilon * TangentEpsilon)
                    worldDelta = point.transform.TransformVector(Vector3.right * TangentEpsilon);

                Vector3 outWorld = setTangentOut ? (knotWorld + worldDelta) : (knotWorld - worldDelta);
                Vector3 inWorld = setTangentOut ? (knotWorld - worldDelta) : (knotWorld + worldDelta);

                point.TangentOutWorld = outWorld;
                point.TangentInWorld = inWorld;
            }
            else
            {
                Vector3 tangent = point.transform.InverseTransformPoint(worldPosition);
                if (tangent.sqrMagnitude <= TangentEpsilon * TangentEpsilon)
                {
                    tangent = setTangentOut
                        ? point.TangentOutLocal
                        : point.TangentInLocal;
                }

                if (setTangentOut)
                    point.TangentOutLocal = tangent;
                else
                    point.TangentInLocal = tangent;
            }

            SyncKnotsFromControls();
            return true;
        }

        private void NormalizeKnots()
        {
            ApplyManagedTangentModes();
        }

        private void OnDrawGizmos()
        {
#if UNITY_EDITOR
            var sceneView = UnityEditor.SceneView.currentDrawingSceneView;
            if (sceneView == null)
                sceneView = UnityEditor.SceneView.lastActiveSceneView;
            if (sceneView != null && !sceneView.drawGizmos)
                return;
#endif

            if (_useControlObjects)
                SyncKnotsFromControls();

            if (!_drawGizmo)
                return;

            var points = GetSampledWorldPoints(segmentsPerCurve: 24);
            if (points.Length >= 2)
            {
                Gizmos.color = _gizmoColor;
                for (int i = 0; i < points.Length - 1; i++)
                    Gizmos.DrawLine(points[i], points[i + 1]);
            }

            if (_knots == null)
                return;

            Gizmos.color = _gizmoColor;
            for (int i = 0; i < _knots.Count; i++)
            {
                Vector3 wp = transform.TransformPoint(_knots[i].Position);
                Gizmos.DrawSphere(wp, _gizmoSize);
            }
        }

        public bool Evaluate(float u01, out Vector3 worldPosition, out Vector3 worldTangent)
        {
            EnsureCache();
            u01 = Mathf.Clamp01(u01);

            if (_knots == null || _knots.Count < 2 || _length <= 0f)
            {
                worldPosition = transform.position;
                worldTangent = transform.right;
                return false;
            }

            float distance = u01 * _length;
            int segment = FindSegmentByDistance(distance);

            float segmentStart = _segmentStartLengths[segment];
            float segmentDistance = Mathf.Max(0f, distance - segmentStart);
            float t = DistanceToCurveT(segment, segmentDistance);

            var p = EvaluatePositionLocal(segment, t);
            var tan = EvaluateTangentLocal(segment, t);

            worldPosition = transform.TransformPoint(p);
            worldTangent = transform.TransformVector(tan);
            if (worldTangent.sqrMagnitude > 1e-8f)
                worldTangent.Normalize();

            return true;
        }

        public bool EvaluateUnclamped(float u, out Vector3 worldPosition, out Vector3 worldTangent)
        {
            EnsureCache();

            if (_knots == null || _knots.Count < 2 || _length <= 0f)
            {
                worldPosition = transform.position;
                worldTangent = transform.right;
                return false;
            }

            if (_closed)
                u = Mathf.Repeat(u, 1f);

            if (!_closed && (u < 0f || u > 1f))
            {
                float dist = u * _length;
                Vector3 p0 = transform.TransformPoint(EvaluatePositionLocal(0, 0f));
                Vector3 t0 = transform.TransformVector(EvaluateTangentLocal(0, 0f));
                Vector3 p1 = transform.TransformPoint(EvaluatePositionLocal(SegmentCount - 1, 1f));
                Vector3 t1 = transform.TransformVector(EvaluateTangentLocal(SegmentCount - 1, 1f));

                if (t0.sqrMagnitude > 1e-8f) t0.Normalize();
                if (t1.sqrMagnitude > 1e-8f) t1.Normalize();

                if (u < 0f)
                {
                    worldPosition = p0 + t0 * dist;
                    worldTangent = t0;
                    return true;
                }

                float extra = dist - _length;
                worldPosition = p1 + t1 * extra;
                worldTangent = t1;
                return true;
            }

            return Evaluate(Mathf.Clamp01(u), out worldPosition, out worldTangent);
        }

        public Vector3[] GetSampledWorldPoints(int segmentsPerCurve = 24)
        {
            EnsureCache();
            if (_knots == null || _knots.Count < 2)
                return Array.Empty<Vector3>();

            int segCount = SegmentCount;
            segmentsPerCurve = Mathf.Clamp(segmentsPerCurve, 4, 128);
            var points = new List<Vector3>(segCount * segmentsPerCurve + 1);

            for (int s = 0; s < segCount; s++)
            {
                for (int i = 0; i < segmentsPerCurve; i++)
                {
                    float t = i / (float)segmentsPerCurve;
                    points.Add(transform.TransformPoint(EvaluatePositionLocal(s, t)));
                }
            }

            points.Add(transform.TransformPoint(EvaluatePositionLocal(segCount - 1, 1f)));
            return points.ToArray();
        }

        private int SegmentCount
        {
            get
            {
                int count = _knots != null ? _knots.Count : 0;
                if (count < 2) return 0;
                return _closed ? count : count - 1;
            }
        }

        private void EnsureCache()
        {
            if (_useControlObjects)
                SyncKnotsFromControls();

            int geometryHash = ComputeGeometryHash();
            if (!_dirty && geometryHash == _cachedGeometryHash)
                return;

            _dirty = false;
            BuildCache();
            _cachedGeometryHash = ComputeGeometryHash();
        }

        private int ComputeGeometryHash()
        {
            unchecked
            {
                int hash = 17;
                hash = hash * 31 + (_closed ? 1 : 0);
                hash = hash * 31 + _segmentLutResolution;

                int count = _knots != null ? _knots.Count : 0;
                hash = hash * 31 + count;

                for (int i = 0; i < count; i++)
                {
                    var k = _knots[i];
                    hash = hash * 31 + k.Position.GetHashCode();
                    hash = hash * 31 + k.TangentIn.GetHashCode();
                    hash = hash * 31 + k.TangentOut.GetHashCode();
                    hash = hash * 31 + (int)k.Mode;
                }

                return hash;
            }
        }

        private void BuildCache()
        {
            int segCount = SegmentCount;
            if (segCount <= 0)
            {
                _length = 0f;
                _segmentLengths = Array.Empty<float>();
                _segmentStartLengths = Array.Empty<float>();
                _distanceToT = Array.Empty<DistanceToT[]>();
                return;
            }

            _segmentLengths = new float[segCount];
            _segmentStartLengths = new float[segCount];
            _distanceToT = new DistanceToT[segCount][];

            float total = 0f;
            for (int s = 0; s < segCount; s++)
            {
                _segmentStartLengths[s] = total;

                var lut = new DistanceToT[_segmentLutResolution];
                Vector3 prev = EvaluatePositionLocal(s, 0f);
                float accum = 0f;
                lut[0] = new DistanceToT { Distance = 0f, T = 0f };

                for (int i = 1; i < _segmentLutResolution; i++)
                {
                    float t = i / (_segmentLutResolution - 1f);
                    Vector3 p = EvaluatePositionLocal(s, t);
                    accum += Vector3.Distance(prev, p);
                    lut[i] = new DistanceToT { Distance = accum, T = t };
                    prev = p;
                }

                _distanceToT[s] = lut;
                _segmentLengths[s] = accum;
                total += accum;
            }

            _length = Mathf.Max(0f, total);
        }

        private int FindSegmentByDistance(float distance)
        {
            int segCount = SegmentCount;
            if (segCount <= 1)
                return 0;

            distance = Mathf.Clamp(distance, 0f, _length);

            // Linear scan is fine for small segment counts (bones). Can optimize to binary search later.
            for (int s = 0; s < segCount - 1; s++)
            {
                float start = _segmentStartLengths[s];
                float end = start + _segmentLengths[s];
                if (distance <= end)
                    return s;
            }

            return segCount - 1;
        }

        private float DistanceToCurveT(int segmentIndex, float segmentDistance)
        {
            var lut = _distanceToT[segmentIndex];
            if (lut == null || lut.Length < 2)
                return 0f;

            float segLen = _segmentLengths[segmentIndex];
            if (segLen <= 1e-6f)
                return 0f;

            segmentDistance = Mathf.Clamp(segmentDistance, 0f, segLen);

            int lo = 0;
            int hi = lut.Length - 1;
            while (hi - lo > 1)
            {
                int mid = (lo + hi) / 2;
                if (lut[mid].Distance < segmentDistance)
                    lo = mid;
                else
                    hi = mid;
            }

            var a = lut[lo];
            var b = lut[hi];
            float denom = (b.Distance - a.Distance);
            if (Mathf.Abs(denom) < 1e-6f)
                return a.T;

            float t01 = (segmentDistance - a.Distance) / denom;
            return Mathf.LerpUnclamped(a.T, b.T, t01);
        }

        private Knot GetKnot(int index)
        {
            return _knots[index];
        }

        private Knot GetNextKnot(int index)
        {
            int next = index + 1;
            if (_closed)
                next %= _knots.Count;
            return _knots[next];
        }

        private void RefreshPointsCache()
        {
            if (!_pointsCacheDirty)
                return;

            _pointsCache.Clear();
            if (transform != null)
            {
                for (int i = 0; i < transform.childCount; i++)
                {
                    Transform child = transform.GetChild(i);
                    if (child == null)
                        continue;

                    var point = child.GetComponent<UnimatorBezierPoint>();
                    if (point == null)
                        continue;

                    _pointsCache.Add(point);
                }
            }

            _pointsCacheDirty = false;
        }

        private void RebuildPointsFromKnots()
        {
            BeginSuppressPointNotifications();
            try
            {
                RemoveAllPointChildren();
                RefreshPointsCache();

                if (_knots == null)
                    _knots = new List<Knot>();

                for (int i = 0; i < _knots.Count; i++)
                {
                    var pointObject = new GameObject(FormatPointName(i));
                    pointObject.transform.SetParent(transform, false);
                    pointObject.transform.localRotation = Quaternion.identity;
                    pointObject.transform.localScale = Vector3.one;

                    var point = pointObject.AddComponent<UnimatorBezierPoint>();
                    point.ApplyKnot(_knots[i]);
                }
            }
            finally
            {
                EndSuppressPointNotifications();
            }

            _pointsCacheDirty = true;
            RefreshPointsCache();
            SyncKnotsFromControls();
        }

        private void RemoveAllPointChildren()
        {
            RefreshPointsCache();
            for (int i = _pointsCache.Count - 1; i >= 0; i--)
            {
                var point = _pointsCache[i];
                if (point == null)
                    continue;

                if (Application.isPlaying)
                    Destroy(point.gameObject);
                else
                    DestroyImmediate(point.gameObject);
            }

            _pointsCache.Clear();
            _pointsCacheDirty = false;
        }

        private bool HasLegacyControlHierarchy()
        {
            if (transform == null)
                return false;

            for (int i = 0; i < transform.childCount; i++)
            {
                Transform child = transform.GetChild(i);
                if (child == null || !IsGeneratedKnotRoot(child))
                    continue;

                if (child.GetComponent<UnimatorBezierPoint>() == null)
                    return true;
            }

            return false;
        }

        private void RemoveLegacyControlObjects()
        {
            if (transform == null)
                return;

            var legacyObjects = new List<GameObject>();
            for (int i = 0; i < transform.childCount; i++)
            {
                Transform child = transform.GetChild(i);
                if (child == null || !IsGeneratedKnotRoot(child))
                    continue;

                if (child.GetComponent<UnimatorBezierPoint>() != null)
                    continue;

                legacyObjects.Add(child.gameObject);
            }

            for (int i = 0; i < legacyObjects.Count; i++)
            {
                GameObject legacyObject = legacyObjects[i];
                if (legacyObject == null)
                    continue;

                if (Application.isPlaying)
                    Destroy(legacyObject);
                else
                    DestroyImmediate(legacyObject);
            }
        }

        private static string FormatPointName(int index)
        {
            return $"Knot_{index:00}";
        }

        private bool ApplyManagedTangentModes()
        {
            if (_knots == null || _knots.Count == 0)
                return false;

            bool changed = false;
            Vector3[] smoothOutgoing = null;
            bool hasSmoothSolution = TryCalculateSmoothOutgoingTangents(out smoothOutgoing);

            for (int i = 0; i < _knots.Count; i++)
            {
                var knot = _knots[i];
                if (knot.Mode != TangentMode.Linked)
                    continue;

                Vector3 tangentIn = -knot.TangentOut;
                if ((knot.TangentIn - tangentIn).sqrMagnitude <= 1e-10f)
                    continue;

                knot.TangentIn = tangentIn;
                _knots[i] = knot;
                changed = true;
            }

            for (int i = 0; i < _knots.Count; i++)
            {
                var knot = _knots[i];
                if (knot.Mode != TangentMode.Smooth)
                    continue;

                Vector3 tangentOut = hasSmoothSolution && smoothOutgoing != null && i < smoothOutgoing.Length
                    ? smoothOutgoing[i]
                    : CalculateFallbackSmoothTangentOut(i);
                Vector3 tangentIn = -tangentOut;

                if ((knot.TangentIn - tangentIn).sqrMagnitude <= 1e-10f &&
                    (knot.TangentOut - tangentOut).sqrMagnitude <= 1e-10f)
                {
                    continue;
                }

                knot.TangentIn = tangentIn;
                knot.TangentOut = tangentOut;
                _knots[i] = knot;
                changed = true;
            }

            return changed;
        }

        private bool TryCalculateSmoothOutgoingTangents(out Vector3[] tangentsOut)
        {
            tangentsOut = null;

            if (_closed || _knots == null || _knots.Count < 2)
                return false;

            int count = _knots.Count;
            tangentsOut = new Vector3[count];

            if (count == 2)
            {
                Vector3 delta = _knots[1].Position - _knots[0].Position;
                Vector3 tangent = delta / 3f;
                tangentsOut[0] = tangent;
                tangentsOut[1] = -tangent;
                return true;
            }

            int n = count - 1;
            var rhs = new Vector3[n];
            var firstControl = new Vector3[n];
            var tmp = new float[n];

            rhs[0] = _knots[0].Position + 2f * _knots[1].Position;
            for (int i = 1; i < n - 1; i++)
                rhs[i] = 4f * _knots[i].Position + 2f * _knots[i + 1].Position;

            rhs[n - 1] = (8f * _knots[n - 1].Position + _knots[n].Position) * 0.5f;

            float diagonal = 2f;
            firstControl[0] = rhs[0] / diagonal;

            for (int i = 1; i < n; i++)
            {
                float value = 1f / diagonal;
                tmp[i] = value;
                diagonal = (i < n - 1 ? 4f : 3.5f) - value;
                if (Mathf.Abs(diagonal) <= 1e-6f)
                    diagonal = diagonal >= 0f ? 1e-6f : -1e-6f;

                firstControl[i] = (rhs[i] - firstControl[i - 1]) / diagonal;
            }

            for (int i = 1; i < n; i++)
                firstControl[n - i - 1] -= tmp[n - i] * firstControl[n - i];

            for (int i = 0; i < count; i++)
            {
                if (i < n)
                {
                    tangentsOut[i] = firstControl[i] - _knots[i].Position;
                    if (tangentsOut[i].sqrMagnitude <= TangentEpsilon * TangentEpsilon)
                        tangentsOut[i] = tangentsOut[i].normalized * TangentEpsilon;
                }
                else
                {
                    Vector3 tangentIn = ((_knots[n].Position + firstControl[n - 1]) * 0.5f) - _knots[n].Position;
                    if (tangentIn.sqrMagnitude <= TangentEpsilon * TangentEpsilon)
                        tangentIn = Vector3.left * TangentEpsilon;

                    tangentsOut[i] = -tangentIn;
                }
            }

            return true;
        }

        private Vector3 CalculateFallbackSmoothTangentOut(int index)
        {
            if (_knots == null || index < 0 || index >= _knots.Count)
                return Vector3.right * TangentEpsilon;

            int count = _knots.Count;
            if (count <= 1)
                return Vector3.zero;

            Vector3 current = _knots[index].Position;

            bool hasPrev = _closed || index > 0;
            bool hasNext = _closed || index < count - 1;

            int prevIndex = hasPrev ? ModIndex(index - 1, count) : index;
            int nextIndex = hasNext ? ModIndex(index + 1, count) : index;

            Vector3 prev = hasPrev ? _knots[prevIndex].Position : current;
            Vector3 next = hasNext ? _knots[nextIndex].Position : current;

            Vector3 direction = Vector3.zero;
            if (hasPrev && hasNext)
            {
                direction = (current - prev).normalized + (next - current).normalized;
                if (direction.sqrMagnitude <= 1e-10f)
                    direction = next - prev;
            }
            if (direction.sqrMagnitude <= 1e-10f)
                direction = hasNext ? next - current : current - prev;

            direction.Normalize();
            float length = hasNext
                ? Mathf.Max(TangentEpsilon, Vector3.Distance(current, next) / 3f)
                : Mathf.Max(TangentEpsilon, Vector3.Distance(prev, current) / 3f);

            return direction * length;
        }

        private static int ModIndex(int index, int count)
        {
            if (count <= 0)
                return 0;

            int value = index % count;
            return value < 0 ? value + count : value;
        }

        private void BeginSuppressPointNotifications()
        {
            _suppressPointNotifications++;
        }

        private void EndSuppressPointNotifications()
        {
            _suppressPointNotifications = Mathf.Max(0, _suppressPointNotifications - 1);
        }

        private Vector3 EvaluatePositionLocal(int segmentIndex, float t)
        {
            t = Mathf.Clamp01(t);
            var a = GetKnot(segmentIndex);
            var b = GetNextKnot(segmentIndex);

            Vector3 p0 = a.Position;
            Vector3 p1 = a.Position + a.TangentOut;
            Vector3 p2 = b.Position + b.TangentIn;
            Vector3 p3 = b.Position;

            float u = 1f - t;
            float tt = t * t;
            float uu = u * u;
            float uuu = uu * u;
            float ttt = tt * t;

            return
                (uuu) * p0 +
                (3f * uu * t) * p1 +
                (3f * u * tt) * p2 +
                (ttt) * p3;
        }

        private Vector3 EvaluateTangentLocal(int segmentIndex, float t)
        {
            t = Mathf.Clamp01(t);
            var a = GetKnot(segmentIndex);
            var b = GetNextKnot(segmentIndex);

            Vector3 p0 = a.Position;
            Vector3 p1 = a.Position + a.TangentOut;
            Vector3 p2 = b.Position + b.TangentIn;
            Vector3 p3 = b.Position;

            float tt = t * t;
            float u = 1f - t;
            float uu = u * u;

            // Derivative of cubic Bezier.
            return
                (-3f * uu) * p0 +
                (3f * uu - 6f * u * t) * p1 +
                (6f * u * t - 3f * tt) * p2 +
                (3f * tt) * p3;
        }

        private static bool IsGeneratedKnotRoot(Transform candidate)
        {
            if (candidate == null)
                return false;

            return candidate.name.StartsWith("Knot_", StringComparison.Ordinal);
        }
    }
}
