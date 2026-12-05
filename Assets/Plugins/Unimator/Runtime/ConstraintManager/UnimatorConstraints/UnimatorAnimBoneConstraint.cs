using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Unimator.ConstraintManaher
{
    /// <summary>Maps a controller value to a pose in a clip, without advancing playback or firing events.</summary>
    [AddComponentMenu("Unimator/Constraints/AnimBone")]
    public sealed partial class UnimatorAnimBoneConstraint : UnimatorConstraint, IUnimatorConstraintSnap, IUnimatorAnimationRecordingPolicy
    {
        public enum SourceChannel { PositionX, PositionY, PositionZ, RotationX, RotationY, RotationZ, ScaleX, ScaleY, ScaleZ }
        [Flags] public enum ChannelMask { Position = 1, Rotation = 2, Scale = 4, Properties = 8, ObjectReferences = 16, All = 31 }

        [Header("Animation")]
        [SerializeField] AnimationClip _clip;
        [SerializeField] Transform _root;
        [Tooltip("Frame in the clip when Source is not assigned")]
        [SerializeField] float _frame;
        [SerializeField] bool _loop;
        [Tooltip("Add the sampled pose relative to the pose captured by Match")]
        [SerializeField] bool _additive;
        [SerializeField] ChannelMask _channels = ChannelMask.All;
        [Header("Controller")]
        [SerializeField] Transform _source;
        [SerializeField] SourceChannel _sourceProperty = SourceChannel.PositionX;
        [SerializeField] bool _sourceLocal = true;
        [SerializeField] float _sourceMin;
        [SerializeField] float _sourceMax = 1;
        [SerializeField] float _frameMin;
        [SerializeField] float _frameMax = 30;
        [SerializeField, HideInInspector] List<TransformTrack> _transforms = new List<TransformTrack>();
        [SerializeField, HideInInspector] List<PropertyTrack> _properties = new List<PropertyTrack>();
        [SerializeField, HideInInspector] List<string> _excludedBindings = new List<string>();
        [SerializeField, HideInInspector] AnimationClip _compiledClip;
        [SerializeField, HideInInspector] Transform _compiledRoot;
        [SerializeField, HideInInspector] string _validationMessage;
        [NonSerialized] bool _applied;
        [NonSerialized] bool _appliedInAnimationMode;

        public AnimationClip Clip { get => _clip; set { if (_clip == value) return; RestoreBasePose(); _clip = value; RebuildBindings(); } }
        public Transform Root { get => _root; set { if (_root == value) return; RestoreBasePose(); _root = value; RebuildBindings(); } }
        public Transform Source { get => _source; set { if (_source == value) return; RestoreBasePose(); _source = value; RebuildBindings(); } }
        public SourceChannel SourceProperty { get => _sourceProperty; set => _sourceProperty = value; }
        public bool SourceLocal { get => _sourceLocal; set => _sourceLocal = value; }
        public float SourceMin { get => _sourceMin; set => _sourceMin = value; }
        public float SourceMax { get => _sourceMax; set => _sourceMax = value; }
        public float FrameMin { get => _frameMin; set => _frameMin = value; }
        public float FrameMax { get => _frameMax; set => _frameMax = value; }
        public float Frame { get => _frame; set => _frame = value; }
        public bool Loop { get => _loop; set => _loop = value; }
        public bool Additive { get => _additive; set { RestoreBasePose(); _additive = value; } }
        public ChannelMask Channels { get => _channels; set { RestoreBasePose(); _channels = value; } }
        public string ValidationMessage => _validationMessage;
        public int BindingCount => _transforms.Count + _properties.Count;
        public bool HasSetupPose => _compiledClip == _clip && _clip != null && _compiledRoot == _root;

        public float ResolveSampleTime()
        {
            if (_clip == null) return 0;
            float frame = _frame;
            if (_source != null)
            {
                float range = _sourceMax - _sourceMin;
                float t = Mathf.Abs(range) > 0.000001f ? (ReadSource() - _sourceMin) / range : 0;
                frame = Mathf.LerpUnclamped(_frameMin, _frameMax, t);
            }
            float time = frame / Mathf.Max(0.000001f, _clip.frameRate);
            if (!Finite(time)) return 0;
            return _loop && _clip.length > 0 ? Mathf.Repeat(time, _clip.length) : Mathf.Clamp(time, 0, _clip.length);
        }

        float ReadSource()
        {
#if UNITY_EDITOR
            if (TryReadSampledEditorRotationSource(out float sampledSource)) return sampledSource;
#endif
            int channel = (int)_sourceProperty;
            Vector3 v = channel < 3 ? (_sourceLocal ? _source.localPosition : _source.position)
                : channel < 6 ? (_sourceLocal ? _source.localEulerAngles : _source.eulerAngles)
                : (_sourceLocal ? _source.localScale : _source.lossyScale);
            float value = v[channel % 3];
            // A Transform has no revolution counter. Rotation inputs use a deterministic signed angle.
            return channel >= 3 && channel < 6 ? Mathf.DeltaAngle(0, value) : value;
        }

        protected override void OnEvaluate(float weight)
        {
            RestoreBasePose();
            if (!HasSetupPose || _root == null || !Finite(weight)) return;
            float time = ResolveSampleTime();
#if UNITY_EDITOR
            _appliedInAnimationMode = UnityEditor.AnimationMode.InAnimationMode();
            RegisterPreviewProperties();
#endif
            foreach (var track in _transforms) track.Apply(time, weight, _additive, _channels);
            foreach (var track in _properties) track.Apply(time, weight, _additive, _channels);
            _applied = true;
        }

        public void RestoreBasePose()
        {
            if (!_applied) return;
            bool editedOutput = false;
#if UNITY_EDITOR
            // Setup handles edit the visible solved pose. Their edits still contain our previous
            // additive contribution; remove it instead of treating the solved edit as a fresh base.
            // Animation sampling and runtime Animator writes supply new base values separately.
            editedOutput = !_appliedInAnimationMode && !Application.isPlaying && !UnityEditor.AnimationMode.InAnimationMode();
#endif
            for (int i = _properties.Count - 1; i >= 0; i--) _properties[i].Restore(editedOutput);
            for (int i = _transforms.Count - 1; i >= 0; i--) _transforms[i].Restore(editedOutput);
            _applied = false;
        }

        public static void RestoreBeforeSample(Transform root)
        {
            if (root == null) return;
            var constraints = root.GetComponentsInChildren<UnimatorConstraint>(true);
            SortForEvaluation(constraints);
            for (int i = constraints.Length - 1; i >= 0; i--)
                if (constraints[i] is UnimatorAnimBoneConstraint animBone) animBone.RestoreBasePose();
        }

        protected override void Update()
        {
            if (!Application.isPlaying && (!Active || Weight <= 0 || !UpdateInEditMode)) RestoreBasePose();
            base.Update();
        }
        protected override void LateUpdate()
        {
            if (Application.isPlaying && (!Active || Weight <= 0 || !UpdateInPlayMode)) RestoreBasePose();
            base.LateUpdate();
        }
        void OnDisable() => RestoreBasePose();
        void OnDestroy() => RestoreBasePose();

        public void Snap()
        {
#if UNITY_EDITOR
            MatchReferencePose();
#endif
        }
        public void ResetToSetupPose()
        {
            RestoreBasePose();
            foreach (var track in _transforms) track.Reset();
            foreach (var track in _properties) track.Reset();
            _frame = _frameMin;
        }
        public void CollectDrivenTransforms(List<Transform> output)
        {
            foreach (var track in _transforms)
                if (track.Target != null && !output.Contains(track.Target)) output.Add(track.Target);
        }
        public void CollectDrivenObjects(List<Object> output)
        {
            foreach (var track in _transforms) if (track.Target != null && !output.Contains(track.Target)) output.Add(track.Target);
            foreach (var track in _properties) if (track.Target != null && !output.Contains(track.Target)) output.Add(track.Target);
        }
        public bool HasAppliedProperty(Object target, string property)
        {
            if (!_applied) return false;
            foreach (var track in _properties)
                if (track.Target == target && track.Property == property && track.Written) return true;
            return false;
        }
        public UnimatorAnimationRecordingPolicyDecision ResolveAnimationRecordingPolicy(Object target, string propertyPath)
        {
            if (target != this || string.IsNullOrEmpty(propertyPath)) return UnimatorAnimationRecordingPolicyDecision.Default();
            return propertyPath == "_frame" || propertyPath == "_weight" || propertyPath == "_active" || propertyPath == "_animationKeyingEnabled"
                ? UnimatorAnimationRecordingPolicyDecision.Default() : UnimatorAnimationRecordingPolicyDecision.Discard();
        }
        public void RebuildBindings()
        {
            RestoreBasePose();
#if UNITY_EDITOR
            CompileEditorBindings();
#endif
        }
        static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);

        [Serializable]
        sealed class TransformTrack
        {
            public Transform Target;
            public AnimationCurve[] Position = new AnimationCurve[3], Scale = new AnimationCurve[3], Euler = new AnimationCurve[3], Rotation = new AnimationCurve[4];
            public Vector3 ReferencePosition, ReferenceScale, ReferenceEuler;
            public Quaternion ReferenceRotation;
            [NonSerialized] Vector3 _basePosition, _baseScale, _lastPosition, _lastScale;
            [NonSerialized] Quaternion _baseRotation, _lastRotation;
            [NonSerialized] ChannelMask _written;
            [NonSerialized] bool _wasAdditive;
            public bool ContainsRotation => Has(Rotation) || Has(Euler);

            public void Apply(float time, float weight, bool additive, ChannelMask mask)
            {
                _written = 0;
                _wasAdditive = additive;
                if (Target == null) return;
                _basePosition = Target.localPosition; _baseScale = Target.localScale; _baseRotation = Target.localRotation;
                if ((mask & ChannelMask.Position) != 0 && Has(Position))
                {
                    Target.localPosition = _lastPosition = BlendVector(Position, time, _basePosition, ReferencePosition, weight, additive);
                    _written |= ChannelMask.Position;
                }
                if ((mask & ChannelMask.Scale) != 0 && Has(Scale))
                {
                    Target.localScale = _lastScale = BlendVector(Scale, time, _baseScale, ReferenceScale, weight, additive);
                    _written |= ChannelMask.Scale;
                }
                if ((mask & ChannelMask.Rotation) != 0 && (Has(Rotation) || Has(Euler)))
                {
                    Quaternion sampled;
                    if (Has(Rotation))
                    {
                        sampled = ReferenceRotation;
                        for (int i = 0; i < 4; i++) if (Rotation[i] != null) sampled[i] = Rotation[i].Evaluate(time);
                        float norm = Mathf.Sqrt(Quaternion.Dot(sampled, sampled));
                        sampled = norm > 0.000001f ? new Quaternion(sampled.x / norm, sampled.y / norm, sampled.z / norm, sampled.w / norm) : ReferenceRotation;
                    }
                    else
                    {
                        // Unauthored Euler axes keep their incoming pose in override mode.
                        Vector3 euler = additive ? ReferenceEuler : Target.localEulerAngles;
                        for (int i = 0; i < 3; i++) if (Euler[i] != null) euler[i] = Euler[i].Evaluate(time);
                        sampled = Quaternion.Euler(euler);
                    }
                    if (!Finite(sampled.x) || !Finite(sampled.y) || !Finite(sampled.z) || !Finite(sampled.w)) return;
                    Quaternion result = additive ? _baseRotation * Quaternion.SlerpUnclamped(Quaternion.identity, Quaternion.Inverse(ReferenceRotation) * sampled, weight)
                        : Quaternion.SlerpUnclamped(_baseRotation, sampled, weight);
                    Target.localRotation = _lastRotation = result;
                    _written |= ChannelMask.Rotation;
                }
            }
            public void Restore(bool editedOutput)
            {
                if (Target == null) { _written = 0; return; }
                bool removeContribution = editedOutput && _wasAdditive;
                if ((_written & ChannelMask.Position) != 0) Target.localPosition = RestoreVector(Position, Target.localPosition, _lastPosition, _basePosition, removeContribution);
                if ((_written & ChannelMask.Scale) != 0) Target.localScale = RestoreVector(Scale, Target.localScale, _lastScale, _baseScale, removeContribution);
                if ((_written & ChannelMask.Rotation) != 0)
                {
                    if (removeContribution) Target.localRotation = Target.localRotation * Quaternion.Inverse(Quaternion.Inverse(_baseRotation) * _lastRotation);
                    else if (Mathf.Abs(Quaternion.Dot(Target.localRotation, _lastRotation)) > 0.999999f) Target.localRotation = _baseRotation;
                }
                _written = 0;
            }
            public void Reset()
            {
                if (Target == null) return;
                Target.localPosition = RestoreAuthored(Position, Target.localPosition, ReferencePosition);
                Target.localScale = RestoreAuthored(Scale, Target.localScale, ReferenceScale);
                if (Has(Rotation) || Has(Euler)) Target.localRotation = ReferenceRotation;
            }
            static bool Has(AnimationCurve[] curves) { foreach (var c in curves) if (c != null && c.length > 0) return true; return false; }
            static Vector3 BlendVector(AnimationCurve[] curves, float time, Vector3 current, Vector3 reference, float weight, bool additive)
            {
                for (int i = 0; i < 3; i++) if (curves[i] != null)
                {
                    float sample = curves[i].Evaluate(time);
                    if (Finite(sample)) current[i] = additive ? current[i] + (sample - reference[i]) * weight : Mathf.LerpUnclamped(current[i], sample, weight);
                }
                return current;
            }
            static Vector3 RestoreVector(AnimationCurve[] curves, Vector3 current, Vector3 last, Vector3 baseline, bool removeContribution)
            {
                for (int i = 0; i < 3; i++) if (curves[i] != null)
                {
                    if (removeContribution) current[i] -= last[i] - baseline[i];
                    else if (Mathf.Approximately(current[i], last[i])) current[i] = baseline[i];
                }
                return current;
            }
            static Vector3 RestoreAuthored(AnimationCurve[] curves, Vector3 current, Vector3 reference)
            { for (int i = 0; i < 3; i++) if (curves[i] != null) current[i] = reference[i]; return current; }
        }

        [Serializable]
        sealed class PropertyTrack
        {
            public Object Target;
            public string Property;
            public AnimationCurve Curve;
            public float[] Times;
            public Object[] Values;
            public float ReferenceValue;
            public Object ReferenceObject;
            [NonSerialized] AnimBonePropertyAccessor _accessor;
            [NonSerialized] object _baseValue, _lastValue;
            [NonSerialized] bool _written;
            [NonSerialized] bool _wasAdditive;
            public bool Written => _written;
            public bool Initialize() => (_accessor = AnimBonePropertyAccessor.Create(Target, Property)) != null;
            public object Read() => (_accessor ??= AnimBonePropertyAccessor.Create(Target, Property))?.Read();
            public void Apply(float time, float weight, bool additive, ChannelMask mask)
            {
                _written = false;
                _wasAdditive = additive;
                bool references = Curve == null;
                if ((mask & (references ? ChannelMask.ObjectReferences : ChannelMask.Properties)) == 0 || Target == null) return;
                _baseValue = Read();
                if (_accessor == null) return;
                object value;
                if (references)
                {
                    if (weight < 0.5f || Times == null || Times.Length == 0) return;
                    int index = 0;
                    while (index + 1 < Times.Length && Times[index + 1] <= time) index++;
                    value = Values[index];
                    // Reference keys matching Match are neutral in additive mode.
                    if (additive && Equals(value, ReferenceObject)) return;
                }
                else
                {
                    float sampled = Curve.Evaluate(time);
                    if (!Finite(sampled)) return;
                    float current = Convert.ToSingle(_baseValue);
                    if (_accessor.Discrete)
                    {
                        if (weight < 0.5f || (additive && Mathf.Approximately(sampled, ReferenceValue))) return;
                        value = sampled;
                    }
                    else value = additive ? current + (sampled - ReferenceValue) * weight : Mathf.LerpUnclamped(current, sampled, weight);
                }
                _accessor.Write(value);
                _lastValue = _accessor.Read();
                _written = true;
            }
            public void Restore(bool editedOutput)
            {
                if (_written && Target != null)
                {
                    object current = Read();
                    if (editedOutput && _wasAdditive && Curve != null && !_accessor.Discrete)
                        _accessor.Write(Convert.ToSingle(current) - (Convert.ToSingle(_lastValue) - Convert.ToSingle(_baseValue)));
                    else if (Equals(current, _lastValue)) _accessor.Write(_baseValue);
                }
                _written = false;
            }
            public void Reset()
            {
                Read();
                _accessor?.Write(Curve == null ? (object)ReferenceObject : ReferenceValue);
            }
        }
    }
}
