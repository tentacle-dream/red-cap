using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Unimator.ConstraintManaher
{
    [AddComponentMenu("Unimator/Constraints/Dependency")]
    public sealed class UnimatorDependencyConstraint : UnimatorConstraint, IUnimatorConstraintSnap, IUnimatorAnimationRecordingPolicy
    {
        public enum TransformChannel
        {
            TranslateX, TranslateY, TranslateZ,
            RotateX, RotateY, RotateZ,
            ScaleX, ScaleY, ScaleZ
        }

        public enum InterpolationMode { PrimaryChannel, NearestPoses }

        public const int ChannelCount = 9;
        const int ValueCount = 15; // Transform channels followed by knot tangent-in and tangent-out XYZ
        const float Epsilon = 0.000001f;

        [Serializable]
        public sealed class TargetPose
        {
            [SerializeField] private Transform _transform;
            [SerializeField] private Vector3 _localPosition;
            [SerializeField] private Quaternion _localRotation = Quaternion.identity;
            [SerializeField] private Vector3 _localScale = Vector3.one;
            [SerializeField] private float[] _setup = new float[ValueCount];
            [SerializeField] private UnimatorBezierPath.TangentMode _mode;

            public Transform Transform => _transform;
            internal float[] Setup => _setup;
            internal UnimatorBezierPath.TangentMode Mode => _mode;

            internal TargetPose(Transform target) { _transform = target; }

            internal bool Capture(bool local)
            {
                if (_transform == null || !Finite(_transform.localPosition) ||
                    !Finite(_transform.localRotation) || !Finite(_transform.localScale))
                    return false;

                _localPosition = _transform.localPosition;
                _localRotation = _transform.localRotation;
                _localScale = _transform.localScale;
                Ensure();
                for (int i = 0; i < ChannelCount; i++)
                {
                    _setup[i] = Read(_transform, i, local);
                    if (!Finite(_setup[i]))
                        return false;
                }

                var point = _transform.GetComponent<UnimatorBezierPoint>();
                _mode = point != null ? point.Mode : default;
                if (point != null)
                {
                    Vector3 tangentIn = point.TangentInLocal;
                    Vector3 tangentOut = point.TangentOutLocal;
                    if (!Finite(tangentIn) || !Finite(tangentOut))
                        return false;
                    StoreVector(_setup, 9, tangentIn);
                    StoreVector(_setup, 12, tangentOut);
                }
                return true;
            }

            internal void Restore()
            {
                if (_transform == null || !Finite(_localPosition) ||
                    !Finite(_localRotation) || !Finite(_localScale))
                    return;

                _transform.localPosition = _localPosition;
                _transform.localRotation = _localRotation;
                _transform.localScale = _localScale;
                var point = _transform.GetComponent<UnimatorBezierPoint>();
                if (point == null)
                    return;

                Ensure();
                point.Mode = _mode;
                if (_mode != UnimatorBezierPath.TangentMode.Linked)
                    point.TangentInLocal = ReadVector(_setup, 9);
                point.TangentOutLocal = ReadVector(_setup, 12);
            }

            internal void Ensure()
            {
                if (_setup == null || _setup.Length != ValueCount)
                    _setup = new float[ValueCount];
            }
        }

        [Serializable]
        public sealed class TargetDelta
        {
            [SerializeField] private float[] _values = new float[ValueCount];
            [SerializeField] private bool[] _changed = new bool[ValueCount];
            [SerializeField] private UnimatorBezierPath.TangentMode _mode;
            [SerializeField] private bool _modeChanged;

            public float Get(int index) => _values[index];
            public bool Changed(int index) => _changed[index];
            internal UnimatorBezierPath.TangentMode Mode => _mode;
            public bool ModeChanged => _modeChanged;

            internal void Capture(float[] values, bool[] changed, UnimatorBezierPath.TangentMode mode, bool modeChanged)
            {
                Ensure();
                Array.Copy(values, _values, ValueCount);
                Array.Copy(changed, _changed, ValueCount);
                _mode = mode;
                _modeChanged = modeChanged;
            }

            internal bool HasChange(bool[] mask)
            {
                if (_modeChanged)
                    return true;
                for (int i = 0; i < ValueCount; i++)
                {
                    if (_changed[i] && (i >= ChannelCount || mask[i]))
                        return true;
                }
                return false;
            }

            internal void Ensure()
            {
                if (_values == null || _values.Length != ValueCount)
                    _values = new float[ValueCount];
                if (_changed == null || _changed.Length != ValueCount)
                    _changed = new bool[ValueCount];
            }
        }

        [Serializable]
        public sealed class DependencySnap
        {
            [SerializeField] private string _name = "Snap";
            [SerializeField] private bool _enabled = true;
            [SerializeField] private float[] _sourceDeltas = new float[ChannelCount];
            [SerializeField] private List<TargetDelta> _targets = new List<TargetDelta>();

            public string Name { get => string.IsNullOrEmpty(_name) ? "Snap" : _name; set => _name = value; }
            public bool Enabled { get => _enabled; set => _enabled = value; }
            public float GetSourceDelta(TransformChannel channel) => _sourceDeltas[(int)channel];
            public TargetDelta GetTarget(int index) => index >= 0 && index < _targets.Count ? _targets[index] : null;
            internal float SourceDelta(int index) => _sourceDeltas[index];

            internal void CaptureSource(float[] values)
            {
                Ensure();
                Array.Copy(values, _sourceDeltas, ChannelCount);
                _targets.Clear();
            }

            internal void AddTarget(TargetDelta target) => _targets.Add(target);

            internal void ReorderTargets(int[] oldIndices)
            {
                var reordered = new List<TargetDelta>(oldIndices.Length);
                for (int i = 0; i < oldIndices.Length; i++)
                {
                    int oldIndex = oldIndices[i];
                    reordered.Add(oldIndex >= 0 && oldIndex < _targets.Count
                        ? _targets[oldIndex] : new TargetDelta());
                }
                _targets = reordered;
            }

            internal void Ensure()
            {
                if (_sourceDeltas == null || _sourceDeltas.Length != ChannelCount)
                    _sourceDeltas = new float[ChannelCount];
                if (_targets == null)
                    _targets = new List<TargetDelta>();
                for (int i = 0; i < _targets.Count; i++)
                    _targets[i]?.Ensure();
            }
        }

        [SerializeField] private Transform _source;
        [SerializeField] private List<Transform> _targets = new List<Transform>();
        [SerializeField] private bool _sourceLocal = true;
        [SerializeField] private bool _targetLocal = true;
        [SerializeField] private bool _additiveTargets;
        [SerializeField] private InterpolationMode _interpolationMode;
        [SerializeField] private TransformChannel _primarySourceChannel = TransformChannel.RotateZ;
        [SerializeField] private bool[] _sourceChannels = NewMask();
        [SerializeField] private bool[] _targetChannels = NewMask(false);
        [SerializeField, HideInInspector] private bool[] _targetChannelOverrides = NewMask(false);
        [SerializeField, HideInInspector] private bool _targetChannelOverridesInitialized;
        [SerializeField, HideInInspector] private List<TargetPose> _setupTargets = new List<TargetPose>();
        [SerializeField, HideInInspector] private List<DependencySnap> _snaps = new List<DependencySnap>();
        [SerializeField, HideInInspector] private int _activeSnapIndex = -1;
        [SerializeField, HideInInspector] private bool _hasSetupPose;
        [SerializeField, HideInInspector] private Vector3 _sourceLocalPos;
        [SerializeField, HideInInspector] private Quaternion _sourceLocalRot = Quaternion.identity;
        [SerializeField, HideInInspector] private Vector3 _sourceLocalScale = Vector3.one;
        [SerializeField, HideInInspector] private float[] _sourceSetup = new float[ChannelCount];

        [NonSerialized] private bool _pipelineCanEvaluate;
        [NonSerialized] private int _editingSnapIndex = -1;
        [NonSerialized] private string _lastCalculationMessage = string.Empty;
        readonly float[] _sourceDeltas = new float[ChannelCount];
        readonly float[] _values = new float[ValueCount];
        readonly bool[] _changed = new bool[ValueCount];
        readonly float[] _blendValues = new float[ValueCount];
        readonly bool[] _blendWrites = new bool[ValueCount];
        [NonSerialized] private List<float[]> _appliedOffsets = new List<float[]>();

        public Transform Source
        {
            get => _source;
            set { if (_source == value) return; _source = value; ClearSetup(); }
        }
        public IReadOnlyList<Transform> Targets => _targets;
        public int TargetCount => _targets.Count;
        public bool SourceLocal
        {
            get => _sourceLocal;
            set { if (_sourceLocal == value) return; _sourceLocal = value; ClearSetup(); }
        }
        public bool TargetLocal
        {
            get => _targetLocal;
            set { if (_targetLocal == value) return; _targetLocal = value; ClearSetup(); }
        }
        public bool AdditiveTargets { get => _additiveTargets; set => _additiveTargets = value; }
        public InterpolationMode Interpolation { get => _interpolationMode; set => _interpolationMode = value; }
        public TransformChannel PrimarySourceChannel { get => _primarySourceChannel; set => _primarySourceChannel = value; }
        public bool HasSetupPose => _hasSetupPose;
        public bool HasDependency
        {
            get
            {
                foreach (var snap in _snaps)
                    if (snap != null && snap.Enabled && SnapHasChange(snap))
                        return true;
                return false;
            }
        }
        public int SnapCount => _snaps.Count;
        public int ActiveSnapIndex
        {
            get => _activeSnapIndex;
            set => _activeSnapIndex = _snaps.Count == 0 ? -1 : Mathf.Clamp(value, 0, _snaps.Count - 1);
        }
        public string LastCalculationMessage => _lastCalculationMessage;
        public bool IsEditingSnap => _editingSnapIndex >= 0;
        public void CancelSnapEdit() => _editingSnapIndex = -1;
        public DependencySnap GetSnap(int index) => index >= 0 && index < _snaps.Count ? _snaps[index] : null;
        public string GetSnapLabel(int index) => (index + 1) + ": " + (GetSnap(index)?.Name ?? "Snap");
        public bool GetSourceChannelEnabled(TransformChannel channel) => _sourceChannels[(int)channel];
        public void SetSourceChannelEnabled(TransformChannel channel, bool enabled) => _sourceChannels[(int)channel] = enabled;
        public bool GetTargetChannelEnabled(TransformChannel channel) => _targetChannels[(int)channel];
        public void SetTargetChannelEnabled(TransformChannel channel, bool enabled)
        {
            EnsureData();
            _targetChannels[(int)channel] = enabled;
            _targetChannelOverrides[(int)channel] = true;
        }

        public void SetTargets(IEnumerable<Transform> targets)
        {
            EnsureData();
            var next = new List<Transform>();
            if (targets != null)
                foreach (var target in targets)
                    if (target != null && target != _source && !next.Contains(target))
                        next.Add(target);
            if (_targets.Count == next.Count)
            {
                bool same = true;
                for (int i = 0; i < next.Count; i++)
                    same &= _targets[i] == next[i];
                if (same) return;
            }

            _editingSnapIndex = -1;

            if (_hasSetupPose && next.Count > 0 && _setupTargets.Count == _targets.Count)
            {
                var poses = new List<TargetPose>(next.Count);
                var offsets = new List<float[]>(next.Count);
                var oldIndices = new int[next.Count];
                for (int i = 0; i < next.Count; i++)
                {
                    int oldIndex = _targets.IndexOf(next[i]);
                    oldIndices[i] = oldIndex;
                    offsets.Add(oldIndex >= 0 && oldIndex < _appliedOffsets.Count
                        ? _appliedOffsets[oldIndex] : new float[ValueCount]);
                    if (oldIndex >= 0)
                    {
                        poses.Add(_setupTargets[oldIndex]);
                        continue;
                    }

                    var pose = new TargetPose(next[i]);
                    if (!pose.Capture(_targetLocal))
                    {
                        _lastCalculationMessage = "New Target has invalid transform or tangent values";
                        return;
                    }
                    poses.Add(pose);
                }

                foreach (var snap in _snaps)
                    snap?.ReorderTargets(oldIndices);
                _targets = next;
                _setupTargets = poses;
                _appliedOffsets = offsets;
                _lastCalculationMessage = "Targets updated; existing snaps preserved";
                return;
            }

            _targets = next;
            ClearSetup();
        }

        public void AddTarget(Transform target)
        {
            if (target == null || target == _source || _targets.Contains(target))
                return;
            var next = new List<Transform>(_targets) { target };
            SetTargets(next);
        }

        public void RemoveTargetAt(int index)
        {
            if (index < 0 || index >= _targets.Count) return;
            var next = new List<Transform>(_targets);
            next.RemoveAt(index);
            SetTargets(next);
        }

        void Reset() { _source = transform; }
        void OnValidate()
        {
            EnsureData();
            if (_hasSetupPose && !ValidTargets())
                ClearSetup();
        }

        void EnsureData()
        {
            if (_targets == null) _targets = new List<Transform>();
            if (_setupTargets == null) _setupTargets = new List<TargetPose>();
            if (_snaps == null) _snaps = new List<DependencySnap>();
            if (_sourceChannels == null || _sourceChannels.Length != ChannelCount) _sourceChannels = NewMask();
            if (_targetChannels == null || _targetChannels.Length != ChannelCount) _targetChannels = NewMask(false);
            if (_targetChannelOverrides == null || _targetChannelOverrides.Length != ChannelCount) _targetChannelOverrides = NewMask(false);
            if (_sourceSetup == null || _sourceSetup.Length != ChannelCount) _sourceSetup = new float[ChannelCount];
            if (_appliedOffsets == null) _appliedOffsets = new List<float[]>();
            foreach (var pose in _setupTargets) pose?.Ensure();
            foreach (var snap in _snaps) snap?.Ensure();
            if (!_targetChannelOverridesInitialized)
            {
                // Migrate existing learned-but-disabled channels as explicit exclusions.
                foreach (var snap in _snaps)
                    for (int targetIndex = 0; targetIndex < _targets.Count; targetIndex++)
                    {
                        var data = snap?.GetTarget(targetIndex);
                        if (data == null) continue;
                        for (int channel = 0; channel < ChannelCount; channel++)
                            _targetChannelOverrides[channel] |= data.Changed(channel) && !_targetChannels[channel];
                    }
                _targetChannelOverridesInitialized = true;
            }
        }

        bool ValidTargets()
        {
            if (_source == null || _targets.Count == 0) return false;
            var seen = new HashSet<Transform>();
            foreach (var target in _targets)
                if (target == null || target == _source || !seen.Add(target))
                    return false;
            return true;
        }

        void ClearSetup()
        {
            _hasSetupPose = false;
            _setupTargets.Clear();
            PrepareAdditiveSample();
            ClearDependency();
        }

        public void ClearDependency()
        {
            PrepareAdditiveSample();
            _editingSnapIndex = -1;
            _snaps.Clear();
            _activeSnapIndex = -1;
            Array.Clear(_targetChannels, 0, ChannelCount);
            Array.Clear(_targetChannelOverrides, 0, ChannelCount);
        }

        public void Snap()
        {
            EnsureData();
            ClearSetup();
            if (!ValidTargets() || !Finite(_source.localPosition) ||
                !Finite(_source.localRotation) || !Finite(_source.localScale))
            {
                _lastCalculationMessage = "Source and at least one different Target are required with valid transforms";
                return;
            }

            _sourceLocalPos = _source.localPosition;
            _sourceLocalRot = _source.localRotation;
            _sourceLocalScale = _source.localScale;
            for (int i = 0; i < ChannelCount; i++)
            {
                _sourceSetup[i] = Read(_source, i, _sourceLocal);
                if (!Finite(_sourceSetup[i]))
                {
                    ClearSetup();
                    _lastCalculationMessage = "Source setup values are invalid";
                    return;
                }
            }

            foreach (var target in _targets)
            {
                var pose = new TargetPose(target);
                if (!pose.Capture(_targetLocal))
                {
                    ClearSetup();
                    _lastCalculationMessage = "Target setup values are invalid";
                    return;
                }
                _setupTargets.Add(pose);
            }
            _hasSetupPose = true;
            _lastCalculationMessage = "Matched";
        }

        public void ResetToSetupPose()
        {
            if (!_hasSetupPose) return;
            PrepareAdditiveSample();
            if (_source != null && Finite(_sourceLocalPos) &&
                Finite(_sourceLocalRot) && Finite(_sourceLocalScale))
            {
                _source.localPosition = _sourceLocalPos;
                _source.localRotation = _sourceLocalRot;
                _source.localScale = _sourceLocalScale;
            }
            foreach (var pose in _setupTargets)
                pose?.Restore();
        }

        public bool CalculateDependency() => AddCalculatedSnap();
        public bool AddCalculatedSnap()
        {
            if (!CaptureDemonstration(out var snap)) return false;
            snap.Name = "Snap " + (_snaps.Count + 1);
            if (_snaps.Count == 0)
            {
                int best = 0;
                for (int i = 1; i < ChannelCount; i++)
                    if (Mathf.Abs(_sourceDeltas[i]) > Mathf.Abs(_sourceDeltas[best]))
                        best = i;
                _primarySourceChannel = (TransformChannel)best;
            }
            _snaps.Add(snap);
            _activeSnapIndex = _snaps.Count - 1;
            RefreshTargetMask();
            SeedAppliedOffsets(snap);
            _lastCalculationMessage = "Snap added";
            return true;
        }

        public bool UpdateCalculatedSnap(int index)
        {
            if (index < 0 || index >= _snaps.Count)
            {
                _lastCalculationMessage = "Select a snap before Update";
                return false;
            }
            if (!CaptureDemonstration(out var snap, allowNeutralTarget: true)) return false;
            snap.Name = _snaps[index].Name;
            snap.Enabled = _snaps[index].Enabled;
            _snaps[index] = snap;
            _activeSnapIndex = index;
            RefreshTargetMask();
            SeedAppliedOffsets(snap);
            _lastCalculationMessage = "Snap updated";
            return true;
        }

        public bool BeginSnapEdit(int index)
        {
            if (!_hasSetupPose || !ValidTargets() || _setupTargets.Count != _targets.Count ||
                index < 0 || index >= _snaps.Count || _snaps[index] == null)
            {
                _lastCalculationMessage = "Select a valid snap before Update snap";
                return false;
            }

            DependencySnap snap = _snaps[index];
            for (int i = 0; i < _targets.Count; i++)
                if (_setupTargets[i] == null || _setupTargets[i].Transform != _targets[i])
                {
                    _lastCalculationMessage = "Target list changed; run Match again";
                    return false;
                }

            _editingSnapIndex = index;
            _activeSnapIndex = index;
            ResetToSetupPose();
            ApplySourceSnap(snap);
            for (int targetIndex = 0; targetIndex < _targets.Count; targetIndex++)
            {
                TargetDelta data = snap.GetTarget(targetIndex);
                Array.Clear(_blendValues, 0, ValueCount);
                Array.Clear(_blendWrites, 0, ValueCount);
                for (int channel = 0; channel < ChannelCount; channel++)
                {
                    _blendValues[channel] = data != null ? data.Get(channel) : 0f;
                    _blendWrites[channel] = true;
                }
                for (int channel = ChannelCount; channel < ValueCount; channel++)
                {
                    _blendValues[channel] = data != null ? data.Get(channel) : 0f;
                    _blendWrites[channel] = data != null && data.Changed(channel);
                }
                ApplyTarget(targetIndex, _blendValues, _blendWrites,
                    data != null && data.ModeChanged ? data.Mode : _setupTargets[targetIndex].Mode,
                    data != null && data.ModeChanged ? 1f : 0f, 1f, true);
            }
            _lastCalculationMessage = "Editing snap";
            return true;
        }

        public bool EndSnapEdit()
        {
            if (_editingSnapIndex < 0)
                return false;
            if (!UpdateCalculatedSnap(_editingSnapIndex))
                return false;
            _editingSnapIndex = -1;
            return true;
        }

        void ApplySourceSnap(DependencySnap snap)
        {
            Vector3 position = ReadVector(_sourceSetup, 0);
            Vector3 rotation = ReadVector(_sourceSetup, 3);
            Vector3 scale = ReadVector(_sourceSetup, 6);
            for (int i = 0; i < ChannelCount; i++)
            {
                float delta = snap.SourceDelta(i);
                if (!Finite(delta)) continue;
                if (i < 3) position[i] += delta;
                else if (i < 6) rotation[i - 3] += delta;
                else scale[i - 6] += delta;
            }
            if (_sourceLocal)
            {
                if (Finite(position)) _source.localPosition = position;
                if (Finite(rotation)) _source.localEulerAngles = rotation;
                if (Finite(scale)) _source.localScale = scale;
            }
            else
            {
                if (Finite(position)) _source.position = position;
                if (Finite(rotation)) _source.eulerAngles = rotation;
                SetLossyScale(_source, scale);
            }
        }

        public void RemoveSnapAt(int index)
        {
            if (index < 0 || index >= _snaps.Count) return;
            _editingSnapIndex = -1;
            _snaps.RemoveAt(index);
            ActiveSnapIndex = index;
            RefreshTargetMask();
        }

        // Call when a separate system has replaced every target pose.
        public void PrepareAdditiveSample()
        {
            _appliedOffsets?.Clear();
        }

        // Remove our last solve before a fresh animation sample. Animation may leave
        // unkeyed targets untouched, so clearing the offsets after sampling would drift.
        public void RestoreAdditiveBasePoseBeforeAnimationSample()
        {
            if (!_additiveTargets || _appliedOffsets == null) return;
            int count = Mathf.Min(_targets.Count, _appliedOffsets.Count);
            for (int index = 0; index < count; index++)
            {
                Transform target = _targets[index];
                float[] offsets = _appliedOffsets[index];
                if (target == null || offsets == null) continue;

                Vector3 position = _targetLocal ? target.localPosition : target.position;
                Vector3 rotation = _targetLocal ? target.localEulerAngles : target.eulerAngles;
                Vector3 scale = _targetLocal ? target.localScale : target.lossyScale;
                bool move = false, rotate = false, resize = false;
                for (int axis = 0; axis < 3; axis++)
                {
                    position[axis] -= offsets[axis];
                    rotation[axis] -= offsets[axis + 3];
                    scale[axis] -= offsets[axis + 6];
                    move |= offsets[axis] != 0f;
                    rotate |= offsets[axis + 3] != 0f;
                    resize |= offsets[axis + 6] != 0f;
                }
                if (_targetLocal)
                {
                    if (move && Finite(position)) target.localPosition = position;
                    if (rotate && Finite(rotation)) target.localEulerAngles = rotation;
                    if (resize && Finite(scale)) target.localScale = scale;
                }
                else
                {
                    if (move && Finite(position)) target.position = position;
                    if (rotate && Finite(rotation)) target.eulerAngles = rotation;
                    if (resize) SetLossyScale(target, scale);
                }

                var point = target.GetComponent<UnimatorBezierPoint>();
                if (point == null) continue;
                Vector3 outOffset = ReadVector(offsets, 12);
                if (point.Mode != UnimatorBezierPath.TangentMode.Linked)
                {
                    Vector3 inOffset = ReadVector(offsets, 9);
                    if (inOffset != Vector3.zero)
                    {
                        Vector3 tangentIn = point.TangentInLocal - inOffset;
                        if (Finite(tangentIn)) point.TangentInLocal = tangentIn;
                    }
                }
                if (outOffset != Vector3.zero)
                {
                    Vector3 tangentOut = point.TangentOutLocal - outOffset;
                    if (Finite(tangentOut)) point.TangentOutLocal = tangentOut;
                }
            }
            PrepareAdditiveSample();
        }

        void SeedAppliedOffsets(DependencySnap snap)
        {
            PrepareAdditiveSample();
            if (snap == null) return;
            for (int targetIndex = 0; targetIndex < _targets.Count; targetIndex++)
            {
                var offsets = AppliedOffsets(targetIndex);
                var data = snap.GetTarget(targetIndex);
                if (data == null) continue;
                for (int channel = 0; channel < ValueCount; channel++)
                    if (data.Changed(channel)) offsets[channel] = data.Get(channel);
            }
        }

        float[] AppliedOffsets(int index)
        {
            if (_appliedOffsets == null) _appliedOffsets = new List<float[]>();
            while (_appliedOffsets.Count <= index) _appliedOffsets.Add(new float[ValueCount]);
            return _appliedOffsets[index];
        }

        bool CaptureDemonstration(out DependencySnap snap, bool allowNeutralTarget = false)
        {
            EnsureData();
            snap = null;
            if (!_hasSetupPose || !ValidTargets() || _setupTargets.Count != _targets.Count)
            {
                _lastCalculationMessage = "Run Match with valid Source and Targets first";
                return false;
            }
            bool sourceChanged = false;
            for (int i = 0; i < ChannelCount; i++)
            {
                float delta = _sourceChannels[i] ? ReadDelta(_source, i, _sourceLocal, _sourceSetup[i]) : 0f;
                _sourceDeltas[i] = Finite(delta) ? delta : 0f;
                sourceChanged |= Mathf.Abs(_sourceDeltas[i]) > ChannelEpsilon(i);
            }
            if (!sourceChanged)
            {
                _lastCalculationMessage = "Move, rotate, or scale Source before Add snap";
                return false;
            }

            snap = new DependencySnap();
            snap.CaptureSource(_sourceDeltas);
            bool anyTargetChanged = false;
            for (int targetIndex = 0; targetIndex < _targets.Count; targetIndex++)
            {
                var target = _targets[targetIndex];
                var pose = _setupTargets[targetIndex];
                if (pose == null || pose.Transform != target)
                {
                    _lastCalculationMessage = "Target list changed; run Match again";
                    return false;
                }
                Array.Clear(_values, 0, ValueCount);
                Array.Clear(_changed, 0, ValueCount);
                for (int i = 0; i < ChannelCount; i++)
                {
                    float delta = ReadDelta(target, i, _targetLocal, pose.Setup[i]);
                    _changed[i] = Finite(delta) && Mathf.Abs(delta) > ChannelEpsilon(i);
                    _values[i] = _changed[i] ? delta : 0f;
                    anyTargetChanged |= _changed[i];
                }
                var point = target.GetComponent<UnimatorBezierPoint>();
                bool modeChanged = point != null && point.Mode != pose.Mode;
                if (point != null)
                {
                    CaptureTangent(point.TangentInLocal, pose.Setup, 9);
                    CaptureTangent(point.TangentOutLocal, pose.Setup, 12);
                    for (int i = 9; i < ValueCount; i++)
                        anyTargetChanged |= _changed[i];
                }
                anyTargetChanged |= modeChanged;
                var data = new TargetDelta();
                data.Capture(_values, _changed, point != null ? point.Mode : default, modeChanged);
                snap.AddTarget(data);
            }
            if (anyTargetChanged || allowNeutralTarget) return true;
            _lastCalculationMessage = "Change at least one Target or knot tangent before Add snap";
            return false;
        }

        void CaptureTangent(Vector3 current, float[] setup, int offset)
        {
            for (int axis = 0; axis < 3; axis++)
            {
                int i = offset + axis;
                float delta = current[axis] - setup[i];
                _changed[i] = Finite(delta) && Mathf.Abs(delta) > 0.00001f;
                _values[i] = _changed[i] ? delta : 0f;
            }
        }

        void RefreshTargetMask()
        {
            var learned = new bool[ChannelCount];
            foreach (var snap in _snaps)
                for (int targetIndex = 0; targetIndex < _targets.Count; targetIndex++)
                {
                    var data = snap?.GetTarget(targetIndex);
                    if (data == null) continue;
                    for (int i = 0; i < ChannelCount; i++)
                        learned[i] |= data.Changed(i);
                }
            for (int i = 0; i < ChannelCount; i++)
                if (!_targetChannelOverrides[i]) _targetChannels[i] = learned[i];
        }

        protected override void OnEvaluate(float weight)
        {
            CancelSnapEditOutsideSetup();
            EvaluateWithCurrentContext(weight);
        }
        protected override void OnPipelineReadPoseInternal(float weight)
        {
            CancelSnapEditOutsideSetup();
            _pipelineCanEvaluate = !IsEditingSnap && _hasSetupPose && ValidTargets() && HasDependency;
        }
        protected override void OnPipelineSolveInternal(float weight, int iteration, int iterationCount)
        {
            if (_pipelineCanEvaluate && iteration == iterationCount - 1)
                EvaluateWithCurrentContext(weight);
        }
        protected override void OnPipelineWritePoseInternal(float weight) => _pipelineCanEvaluate = false;

        void CancelSnapEditOutsideSetup()
        {
#if UNITY_EDITOR
            if (_editingSnapIndex >= 0 && (Application.isPlaying || UnityEditor.AnimationMode.InAnimationMode()))
                CancelSnapEdit();
#endif
        }

        void EvaluateWithCurrentContext(float weight)
        {
            if (IsEditingSnap || !_hasSetupPose || !ValidTargets() || !HasDependency ||
                _setupTargets.Count != _targets.Count)
                return;
            for (int i = 0; i < ChannelCount; i++)
            {
                float delta = _sourceChannels[i]
                    ? ReadDelta(_source, i, _sourceLocal, _sourceSetup[i]) : 0f;
                _sourceDeltas[i] = Finite(delta) ? delta : 0f;
            }

            float clampedWeight = Mathf.Clamp01(weight);
            for (int targetIndex = 0; targetIndex < _targets.Count; targetIndex++)
            {
                var pose = _setupTargets[targetIndex];
                if (pose == null || pose.Transform != _targets[targetIndex]) continue;
                var values = _blendValues;
                var writes = _blendWrites;
                Array.Clear(values, 0, ValueCount);
                Array.Clear(writes, 0, ValueCount);
                UnimatorBezierPath.TangentMode mode = pose.Mode;
                float modeInfluence = 0f;
                if (_interpolationMode == InterpolationMode.NearestPoses)
                    BlendNearest(targetIndex, values, writes, ref mode, ref modeInfluence);
                else
                    BlendPrimary(targetIndex, values, writes, ref mode, ref modeInfluence);
                ApplyTarget(targetIndex, values, writes, mode, modeInfluence, clampedWeight);
            }
        }

        bool SnapHasChange(DependencySnap snap)
        {
            for (int i = 0; i < _targets.Count; i++)
                if (snap.GetTarget(i)?.HasChange(_targetChannels) == true)
                    return true;
            return false;
        }

        void BlendPrimary(int targetIndex, float[] values, bool[] writes,
            ref UnimatorBezierPath.TangentMode mode, ref float modeInfluence)
        {
            int axis = (int)_primarySourceChannel;
            float driver = _sourceDeltas[axis];
            DependencySnap lower = null, upper = null;
            float lowerValue = 0f, upperValue = 0f;
            bool hasLower = driver >= 0f, hasUpper = driver <= 0f;
            foreach (var snap in _snaps)
            {
                if (snap == null || !snap.Enabled || !SnapHasChange(snap)) continue;
                float value = snap.SourceDelta(axis);
                if (Mathf.Abs(value) <= ChannelEpsilon(axis)) continue;
                if (value <= driver && (!hasLower || value > lowerValue))
                { lower = snap; lowerValue = value; hasLower = true; }
                if (value >= driver && (!hasUpper || value < upperValue))
                { upper = snap; upperValue = value; hasUpper = true; }
            }
            if (hasLower && hasUpper && Mathf.Abs(upperValue - lowerValue) > Epsilon)
            {
                float t = Mathf.InverseLerp(lowerValue, upperValue, driver);
                AddTargetDelta(lower, targetIndex, 1f - t, values, writes, ref mode, ref modeInfluence);
                AddTargetDelta(upper, targetIndex, t, values, writes, ref mode, ref modeInfluence);
            }
            else
                AddTargetDelta(hasLower ? lower : upper, targetIndex, 1f, values, writes, ref mode, ref modeInfluence);
            MarkLearnedWrites(targetIndex, writes);
        }

        void BlendNearest(int targetIndex, float[] values, bool[] writes,
            ref UnimatorBezierPath.TangentMode mode, ref float modeInfluence)
        {
            float baseDistance = Distance(null);
            if (baseDistance <= Epsilon) { MarkLearnedWrites(targetIndex, writes); return; }
            float totalWeight = 1f / (baseDistance + Epsilon);
            foreach (var snap in _snaps)
            {
                if (snap == null || !snap.Enabled || !SnapHasChange(snap)) continue;
                float distance = Distance(snap);
                if (!Finite(distance)) continue;
                if (distance <= Epsilon)
                {
                    Array.Clear(values, 0, ValueCount);
                    AddTargetDelta(snap, targetIndex, 1f, values, writes, ref mode, ref modeInfluence);
                    MarkLearnedWrites(targetIndex, writes);
                    return;
                }
                float influence = 1f / (distance + Epsilon);
                AddTargetDelta(snap, targetIndex, influence, values, writes, ref mode, ref modeInfluence);
                totalWeight += influence;
            }
            if (Finite(totalWeight) && totalWeight > Epsilon)
                for (int i = 0; i < ValueCount; i++)
                    values[i] /= totalWeight;
            modeInfluence /= totalWeight;
            MarkLearnedWrites(targetIndex, writes);
        }

        float Distance(DependencySnap snap)
        {
            float distance = 0f;
            for (int i = 0; i < ChannelCount; i++)
                if (_sourceChannels[i])
                {
                    float delta = _sourceDeltas[i] - (snap?.SourceDelta(i) ?? 0f);
                    distance += delta * delta;
                }
            return distance;
        }

        void AddTargetDelta(DependencySnap snap, int targetIndex, float influence,
            float[] values, bool[] writes, ref UnimatorBezierPath.TangentMode mode, ref float modeInfluence)
        {
            var data = snap?.GetTarget(targetIndex);
            if (data == null || !Finite(influence) || influence <= 0f) return;
            for (int i = 0; i < ValueCount; i++)
            {
                if (!data.Changed(i) || (i < ChannelCount && !_targetChannels[i])) continue;
                values[i] += data.Get(i) * influence;
                writes[i] = true;
            }
            if (data.ModeChanged && influence > modeInfluence)
            {
                mode = data.Mode;
                modeInfluence = influence;
            }
        }

        void MarkLearnedWrites(int targetIndex, bool[] writes)
        {
            foreach (var snap in _snaps)
            {
                if (snap == null || !snap.Enabled) continue;
                var data = snap.GetTarget(targetIndex);
                if (data == null) continue;
                for (int i = 0; i < ValueCount; i++)
                    writes[i] |= data.Changed(i) && (i >= ChannelCount || _targetChannels[i]);
            }
        }

        void ApplyTarget(int index, float[] values, bool[] writes,
            UnimatorBezierPath.TangentMode mode, float modeInfluence, float weight, bool absolute = false)
        {
            Transform target = _targets[index];
            TargetPose pose = _setupTargets[index];
            float[] setup = pose.Setup;
            float[] offsets = AppliedOffsets(index);
            bool additive = _additiveTargets && !absolute;
            Vector3 position = SafeVector(_targetLocal ? target.localPosition : target.position, setup, 0);
            Vector3 rotation = SafeVector(_targetLocal ? target.localEulerAngles : target.eulerAngles, setup, 3);
            Vector3 scale = SafeVector(_targetLocal ? target.localScale : target.lossyScale, setup, 6);
            bool p = false, r = false, s = false;
            for (int i = 0; i < ChannelCount; i++)
            {
                if (!writes[i]) continue;
                float correction = values[i] * weight;
                float current = i < 3 ? position[i] : i < 6 ? rotation[i - 3] : scale[i - 6];
                float value = additive ? current + correction - offsets[i] : setup[i] + correction;
                if (!Finite(value)) continue;
                if (i < 3) { position[i] = value; p = true; }
                else if (i < 6) { rotation[i - 3] = value; r = true; }
                else { scale[i - 6] = value; s = true; }
                offsets[i] = correction;
            }
            if (_targetLocal)
            {
                if (p && Finite(position)) target.localPosition = position;
                if (r && Finite(rotation)) target.localEulerAngles = rotation;
                if (s && Finite(scale)) target.localScale = scale;
            }
            else
            {
                if (p && Finite(position)) target.position = position;
                if (r && Finite(rotation)) target.eulerAngles = rotation;
                if (s && Finite(scale)) SetLossyScale(target, scale);
            }

            var point = target.GetComponent<UnimatorBezierPoint>();
            if (point == null) return;
            bool learnedMode = absolute;
            foreach (var snap in _snaps)
                learnedMode |= snap != null && snap.Enabled && snap.GetTarget(index)?.ModeChanged == true;
            if (learnedMode)
                point.Mode = modeInfluence > 0.5f && weight >= 0.5f ? mode : pose.Mode;
            bool tangentIn = writes[9] || writes[10] || writes[11];
            bool tangentOut = writes[12] || writes[13] || writes[14];
            if (tangentIn && point.Mode != UnimatorBezierPath.TangentMode.Linked)
                point.TangentInLocal = TangentValue(point.TangentInLocal, setup, values, writes, offsets, 9, weight, additive);
            if (tangentOut)
                point.TangentOutLocal = TangentValue(point.TangentOutLocal, setup, values, writes, offsets, 12, weight, additive);
            else if (tangentIn && point.Mode == UnimatorBezierPath.TangentMode.Linked)
                point.TangentInLocal = TangentValue(point.TangentInLocal, setup, values, writes, offsets, 9, weight, additive);
            if (point.Mode == UnimatorBezierPath.TangentMode.Linked && tangentOut)
                for (int axis = 0; axis < 3; axis++) offsets[9 + axis] = -offsets[12 + axis];
        }

        static Vector3 TangentValue(Vector3 current, float[] setup, float[] values, bool[] writes,
            float[] offsets, int offset, float weight, bool additive)
        {
            for (int axis = 0; axis < 3; axis++)
                if (writes[offset + axis])
                {
                    float correction = values[offset + axis] * weight;
                    current[axis] = additive ? current[axis] + correction - offsets[offset + axis]
                        : setup[offset + axis] + correction;
                    offsets[offset + axis] = correction;
                }
            return Finite(current) ? current : ReadVector(setup, offset);
        }

        public UnimatorAnimationRecordingPolicyDecision ResolveAnimationRecordingPolicy(Object target, string propertyPath)
        {
            if (target != this || string.IsNullOrEmpty(propertyPath))
                return UnimatorAnimationRecordingPolicyDecision.Default();
            return propertyPath.StartsWith("_sourceChannels", StringComparison.Ordinal) ||
                   propertyPath.StartsWith("_targetChannels", StringComparison.Ordinal) ||
                   propertyPath.StartsWith("_targetChannelOverrides", StringComparison.Ordinal) ||
                   propertyPath.StartsWith("_setupTargets", StringComparison.Ordinal) ||
                   propertyPath.StartsWith("_snaps", StringComparison.Ordinal) ||
                   propertyPath.StartsWith("_activeSnapIndex", StringComparison.Ordinal) ||
                   propertyPath.StartsWith("_sourceSetup", StringComparison.Ordinal) ||
                   propertyPath.StartsWith("_sourceLocalPos", StringComparison.Ordinal) ||
                   propertyPath.StartsWith("_sourceLocalRot", StringComparison.Ordinal) ||
                   propertyPath.StartsWith("_sourceLocalScale", StringComparison.Ordinal) ||
                   propertyPath.StartsWith("_hasSetupPose", StringComparison.Ordinal) ||
                   propertyPath.StartsWith("_interpolationMode", StringComparison.Ordinal) ||
                   propertyPath.StartsWith("_primarySourceChannel", StringComparison.Ordinal)
                   || propertyPath.StartsWith("_additiveTargets", StringComparison.Ordinal)
                ? UnimatorAnimationRecordingPolicyDecision.Discard()
                : UnimatorAnimationRecordingPolicyDecision.Default();
        }

        static float Read(Transform target, int channel, bool local)
        {
            Vector3 value = channel < 3 ? (local ? target.localPosition : target.position) :
                channel < 6 ? (local ? target.localEulerAngles : target.eulerAngles) :
                (local ? target.localScale : target.lossyScale);
            return value[channel % 3];
        }
        static float ReadDelta(Transform target, int channel, bool local, float setup)
        {
            float current = Read(target, channel, local);
            return channel >= 3 && channel < 6 ? Mathf.DeltaAngle(setup, current) : current - setup;
        }
        static float ChannelEpsilon(int channel) => channel >= 3 && channel < 6 ? 0.001f : 0.00001f;
        static bool[] NewMask(bool enabled = true)
        {
            var mask = new bool[ChannelCount];
            if (enabled) for (int i = 0; i < mask.Length; i++) mask[i] = true;
            return mask;
        }
        static Vector3 ReadVector(float[] values, int offset) =>
            new Vector3(values[offset], values[offset + 1], values[offset + 2]);
        static void StoreVector(float[] values, int offset, Vector3 value)
        {
            values[offset] = value.x; values[offset + 1] = value.y; values[offset + 2] = value.z;
        }
        static Vector3 SafeVector(Vector3 current, float[] setup, int offset)
        {
            Vector3 fallback = ReadVector(setup, offset);
            for (int i = 0; i < 3; i++)
                if (!Finite(current[i])) current[i] = fallback[i];
            return current;
        }
        static void SetLossyScale(Transform target, Vector3 desired)
        {
            if (Finite(desired)) SetWorldScale(target, desired);
        }
        static bool Finite(float value) => float.IsFinite(value);
        static bool Finite(Vector3 value) => Finite(value.x) && Finite(value.y) && Finite(value.z);
        static bool Finite(Quaternion value) =>
            Finite(value.x) && Finite(value.y) && Finite(value.z) && Finite(value.w);

        public static bool IsRotationChannel(TransformChannel channel) => (int)channel >= 3 && (int)channel < 6;
        public static bool IsTranslationChannel(TransformChannel channel) => (int)channel < 3;
        public static bool IsScaleChannel(TransformChannel channel) => (int)channel >= 6;
        public static TransformChannel IndexToChannel(int index) => (TransformChannel)index;
        public static int ChannelToIndex(TransformChannel channel) => (int)channel;
        public static string GetChannelLabel(TransformChannel channel)
        {
            string group = (int)channel < 3 ? "Translate" : (int)channel < 6 ? "Rotate" : "Scale";
            return group + " " + "XYZ"[(int)channel % 3];
        }
    }
}
