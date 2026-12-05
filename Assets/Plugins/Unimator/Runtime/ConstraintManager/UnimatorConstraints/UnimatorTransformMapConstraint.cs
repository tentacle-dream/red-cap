using System;
using UnityEngine;

namespace Unimator.ConstraintManaher
{
    [AddComponentMenu("Unimator/Constraints/Transform Map")]
    public sealed class UnimatorTransformMapConstraint : UnimatorConstraint, IUnimatorConstraintSnap
    {
        public enum TransformProperty
        {
            Rotate = 0, // Z axis (legacy)
            TranslateX = 1,
            TranslateY = 2,
            ScaleX = 3,
            ScaleY = 4,
            RotateY = 5,
            TranslateZ = 6,
            ScaleZ = 7,
            RotateX = 8
        }

        private struct AngleTracker
        {
            public bool Initialized;
            public float LastRawDegrees;
            public float ContinuousDegrees;
        }

        [Serializable]
        public sealed class ChannelMapping
        {
            [SerializeField] private bool _enabled;
            [SerializeField] private TransformProperty _sourceProperty = TransformProperty.Rotate;
            [SerializeField] private float _sourceMin = -180f;
            [SerializeField] private float _sourceMax = 180f;
            [SerializeField] private float _targetMin = -180f;
            [SerializeField] private float _targetMax = 180f;
            [SerializeField] private float _offset;
            [SerializeField] private float _mix = 1f;
            [NonSerialized] private AngleTracker _targetAngleTracker;
            [NonSerialized] internal bool HasAppliedContribution;
            [NonSerialized] internal float AppliedBase;
            [NonSerialized] internal float AppliedOutput;

            public bool Enabled
            {
                get => _enabled;
                set => _enabled = value;
            }

            public TransformProperty SourceProperty
            {
                get => _sourceProperty;
                set
                {
                    if (_sourceProperty == value)
                        return;
                    _sourceProperty = value;
                }
            }

            public float SourceMin
            {
                get => _sourceMin;
                set
                {
                    if (Mathf.Approximately(_sourceMin, value))
                        return;
                    _sourceMin = value;
                }
            }

            public float SourceMax
            {
                get => _sourceMax;
                set
                {
                    if (Mathf.Approximately(_sourceMax, value))
                        return;
                    _sourceMax = value;
                }
            }

            public float TargetMin
            {
                get => _targetMin;
                set
                {
                    if (Mathf.Approximately(_targetMin, value))
                        return;
                    _targetMin = value;
                    ResetTargetAngleTracking();
                }
            }

            public float TargetMax
            {
                get => _targetMax;
                set
                {
                    if (Mathf.Approximately(_targetMax, value))
                        return;
                    _targetMax = value;
                    ResetTargetAngleTracking();
                }
            }

            public float Offset
            {
                get => _offset;
                set => _offset = value;
            }

            public float Mix
            {
                get => _mix;
                set => _mix = float.IsFinite(value) ? value : 0f;
            }

            public static ChannelMapping Create(TransformProperty sourceProperty, float sourceMin, float sourceMax, float targetMin, float targetMax, bool enabled)
            {
                return new ChannelMapping
                {
                    _enabled = enabled,
                    _sourceProperty = sourceProperty,
                    _sourceMin = sourceMin,
                    _sourceMax = sourceMax,
                    _targetMin = targetMin,
                    _targetMax = targetMax,
                    _offset = 0f,
                    _mix = 1f
                };
            }

            internal void ResetAngleTracking()
            {
                ResetTargetAngleTracking();
            }

            internal float ReadTrackedSourceRotation(Transform transform, bool local, TransformProperty property)
            {
                // Transform rotations have no revolution counter. Choose the same
                // representative for the same pose, regardless of seek/loop history.
                return WrapAngleAroundReference(ReadRawRotationDegrees(transform, property, local), GetRangeCenter(_sourceMin, _sourceMax));
            }

            internal float ReadTrackedTargetRotation(Transform transform, bool local, TransformProperty property)
            {
                return ReadTrackedRotation(transform, property, local, GetRangeCenter(_targetMin, _targetMax), ref _targetAngleTracker);
            }

            private void ResetTargetAngleTracking()
            {
                _targetAngleTracker = default;
            }
        }

        [Header("References")]
        [SerializeField] private Transform _source;
        [SerializeField] private Transform _target;

        [Header("Options")]
        [SerializeField] private bool _sourceLocal = true;
        [SerializeField] private bool _targetLocal = true;
        [SerializeField] private bool _additive;
        [SerializeField] private bool _clamp;

        [Header("Properties")]
        [SerializeField] private ChannelMapping _rotate = ChannelMapping.Create(TransformProperty.Rotate, -180f, 180f, -180f, 180f, false);
        [SerializeField] private ChannelMapping _rotateY = ChannelMapping.Create(TransformProperty.RotateY, -180f, 180f, -180f, 180f, false);
        [SerializeField] private ChannelMapping _rotateX = ChannelMapping.Create(TransformProperty.RotateX, -180f, 180f, -180f, 180f, false);
        [SerializeField] private ChannelMapping _translateX = ChannelMapping.Create(TransformProperty.TranslateX, -1f, 1f, -1f, 1f, false);
        [SerializeField] private ChannelMapping _translateY = ChannelMapping.Create(TransformProperty.TranslateY, -1f, 1f, -1f, 1f, false);
        [SerializeField] private ChannelMapping _translateZ = ChannelMapping.Create(TransformProperty.TranslateZ, -1f, 1f, -1f, 1f, false);
        [SerializeField] private ChannelMapping _scaleX = ChannelMapping.Create(TransformProperty.ScaleX, 0f, 1f, 0f, 1f, false);
        [SerializeField] private ChannelMapping _scaleY = ChannelMapping.Create(TransformProperty.ScaleY, 0f, 1f, 0f, 1f, false);
        [SerializeField] private ChannelMapping _scaleZ = ChannelMapping.Create(TransformProperty.ScaleZ, 0f, 1f, 0f, 1f, false);

        [SerializeField, HideInInspector] private bool _hasSetupPose;
        [SerializeField, HideInInspector] private Vector3 _sourceLocalPos;
        [SerializeField, HideInInspector] private Quaternion _sourceLocalRot = Quaternion.identity;
        [SerializeField, HideInInspector] private Vector3 _sourceLocalScale = Vector3.one;
        [SerializeField, HideInInspector] private Vector3 _targetLocalPos;
        [SerializeField, HideInInspector] private Quaternion _targetLocalRot = Quaternion.identity;
        [SerializeField, HideInInspector] private Vector3 _targetLocalScale = Vector3.one;
        [System.NonSerialized] private bool _pipelineCanEvaluate;
        [NonSerialized] private bool _hasAppliedRotation;
        [NonSerialized] private Quaternion _rotationBase, _rotationOutput;
        [NonSerialized] private Vector3 _translationBaseLocal, _translationOutputLocal;
        [NonSerialized] private int _appliedTranslationMask;
        private readonly float[] _mappedValues = new float[9];

        public Transform Source
        {
            get => _source;
            set
            {
                if (_source == value)
                    return;
                RestoreAdditiveBasePoseBeforeAnimationSample();
                _source = value;
                _hasSetupPose = false;
                ResetAngleTracking();
            }
        }

        public Transform Target
        {
            get => _target;
            set
            {
                if (_target == value)
                    return;
                RestoreAdditiveBasePoseBeforeAnimationSample();
                _target = value;
                _hasSetupPose = false;
                ResetAngleTracking();
            }
        }

        public bool SourceLocal
        {
            get => _sourceLocal;
            set
            {
                if (_sourceLocal == value)
                    return;
                RestoreAdditiveBasePoseBeforeAnimationSample();
                _sourceLocal = value;
                ClearAdditiveContributions();
                ResetAngleTracking();
            }
        }

        public bool TargetLocal
        {
            get => _targetLocal;
            set
            {
                if (_targetLocal == value)
                    return;
                RestoreAdditiveBasePoseBeforeAnimationSample();
                _targetLocal = value;
                ClearAdditiveContributions();
                ResetAngleTracking();
            }
        }

        public bool Additive
        {
            get => _additive;
            set
            {
                if (_additive == value)
                    return;
                RestoreAdditiveBasePoseBeforeAnimationSample();
                _additive = value;
                ClearAdditiveContributions();
            }
        }

        public bool Clamp
        {
            get => _clamp;
            set => _clamp = value;
        }

        public ChannelMapping Rotate => _rotate;
        public ChannelMapping RotateY => _rotateY;
        public ChannelMapping RotateX => _rotateX;
        public ChannelMapping TranslateX => _translateX;
        public ChannelMapping TranslateY => _translateY;
        public ChannelMapping TranslateZ => _translateZ;
        public ChannelMapping ScaleX => _scaleX;
        public ChannelMapping ScaleY => _scaleY;
        public ChannelMapping ScaleZ => _scaleZ;

        public void ConnectChannel(TransformProperty targetProperty, TransformProperty sourceProperty)
        {
            EnsureMappings();
            var channel = GetChannel(targetProperty);
            if (channel == null) return;
            bool wasEnabled = channel.Enabled;
            channel.SourceProperty = sourceProperty;
            channel.Enabled = true;
            if (!wasEnabled) MatchChannel(targetProperty);
        }

        public void DisconnectChannel(TransformProperty targetProperty)
        {
            var channel = GetChannel(targetProperty);
            if (channel != null) channel.Enabled = false;
        }

        public void SetChannelInfluence(TransformProperty targetProperty, float influence)
        {
            var channel = GetChannel(targetProperty);
            if (channel != null) channel.Mix = influence;
        }
        public void MatchChannel(TransformProperty targetProperty)
        {
            EnsureMappings();
            if (_target == null)
                _target = transform;

            if (_source == null || _target == null)
                return;

            ChannelMapping mapping = GetChannel(targetProperty);
            if (mapping == null)
                return;

            RestoreAdditiveBasePoseBeforeAnimationSample();
            SnapChannel(mapping, targetProperty);
        }

        void Reset()
        {
            _target = transform;
            _source = transform;
            _sourceLocal = true;
            _targetLocal = true;
            _additive = false;
            _clamp = false;
            EnsureMappings();
            Snap();
        }

        void OnEnable()
        {
            EnsureMappings();
            if (_target == null)
                _target = transform;
            ClearAdditiveContributions();
            ResetAngleTracking();
        }

        void OnValidate()
        {
            EnsureMappings();
            SanitizeMapping(_rotate);
            SanitizeMapping(_rotateY);
            SanitizeMapping(_rotateX);
            SanitizeMapping(_translateX);
            SanitizeMapping(_translateY);
            SanitizeMapping(_translateZ);
            SanitizeMapping(_scaleX);
            SanitizeMapping(_scaleY);
            SanitizeMapping(_scaleZ);

            if (!_additive)
                RestoreAdditiveBasePoseBeforeAnimationSample();

            ResetAngleTracking();
        }

        public void Snap()
        {
            EnsureMappings();
            RestoreAdditiveBasePoseBeforeAnimationSample();
            if (_target == null)
                _target = transform;

            if (_source == null || _target == null)
            {
                ResetOffsets();
                _hasSetupPose = false;
                ClearAdditiveContributions();
                return;
            }

            CacheSetupPose();
            ClearAdditiveContributions();
            ResetAngleTracking();
            int matchedSources = 0;
            for (int pass = 0; pass < 2; pass++)
                for (int index = 0; index < 9; index++)
                {
                    var property = (TransformProperty)index;
                    var mapping = GetChannel(property);
                    if (mapping.Enabled != (pass == 0)) continue;
                    int sourceBit = 1 << (int)mapping.SourceProperty;
                    if ((matchedSources & sourceBit) != 0) continue;
                    SnapChannel(mapping, property);
                    matchedSources |= sourceBit;
                }
        }

        public void ResetToSetupPose()
        {
            if (!_hasSetupPose)
                return;

            if (_source != null)
            {
                _source.localPosition = _sourceLocalPos;
                _source.localRotation = _sourceLocalRot;
                _source.localScale = _sourceLocalScale;
            }

            if (_target != null)
            {
                _target.localPosition = _targetLocalPos;
                _target.localRotation = _targetLocalRot;
                _target.localScale = _targetLocalScale;
            }

            ClearAdditiveContributions();
            ResetAngleTracking();
            Snap();
        }

        public void RestoreAdditiveBasePoseBeforeAnimationSample()
        {
            if (_target != null)
            {
                Vector3 translationBase = _targetLocal || _target.parent == null ? _translationBaseLocal : _target.parent.TransformPoint(_translationBaseLocal);
                Vector3 translationOutput = _targetLocal || _target.parent == null ? _translationOutputLocal : _target.parent.TransformPoint(_translationOutputLocal);
                Vector3 position = _targetLocal ? _target.localPosition : _target.position;
                for (int axis = 0; axis < 3; axis++)
                    if ((_appliedTranslationMask & (1 << axis)) != 0 && Mathf.Approximately(position[axis], translationOutput[axis]))
                        position[axis] = translationBase[axis];
                if (_appliedTranslationMask != 0)
                {
                    if (_targetLocal) _target.localPosition = position;
                    else _target.position = position;
                }
                for (int index = 8; index >= 0; index--)
                {
                    var property = (TransformProperty)index;
                    var mapping = GetChannel(property);
                    if (mapping == null || !mapping.HasAppliedContribution || IsRotationProperty(property) || IsTranslationProperty(property)) continue;
                    float current = ReadTargetProperty(property, mapping);
                    if (Mathf.Approximately(current, mapping.AppliedOutput))
                        WriteProperty(_target, property, _targetLocal, mapping.AppliedBase);
                }
                Quaternion currentRotation = _target.localRotation;
                if (_hasAppliedRotation && Mathf.Abs(Quaternion.Dot(currentRotation, _rotationOutput)) > 0.999999f)
                {
                    _target.localRotation = _rotationBase;
                }
            }
            ClearAdditiveContributions();
        }

        protected override void Update()
        {
            if (!Application.isPlaying && (!Active || Weight <= 0 || !UpdateInEditMode)) RestoreAdditiveBasePoseBeforeAnimationSample();
            base.Update();
        }
        protected override void LateUpdate()
        {
            if (Application.isPlaying && (!Active || Weight <= 0 || !UpdateInPlayMode)) RestoreAdditiveBasePoseBeforeAnimationSample();
            base.LateUpdate();
        }
        void OnDisable() => RestoreAdditiveBasePoseBeforeAnimationSample();
        void OnDestroy() => RestoreAdditiveBasePoseBeforeAnimationSample();

        protected override void OnEvaluate(float weight)
        {
            EvaluateWithCurrentContext(weight);
        }

        protected override void OnPipelineReadPoseInternal(float weight)
        {
            EnsureMappings();
            _pipelineCanEvaluate = _source != null && _target != null;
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

        private void EvaluateWithCurrentContext(float weight)
        {
            EnsureMappings();
            RestoreAdditiveBasePoseBeforeAnimationSample();
            if (_source == null || _target == null || !float.IsFinite(weight))
                return;

            _rotationBase = _target.localRotation;
            _translationBaseLocal = _target.localPosition;
            for (int index = 0; index < 9; index++) _mappedValues[index] = ComputeMappedValue(GetChannel((TransformProperty)index));

            ApplyChannel(_rotate, TransformProperty.Rotate, weight);
            ApplyChannel(_rotateY, TransformProperty.RotateY, weight);
            ApplyChannel(_rotateX, TransformProperty.RotateX, weight);
            ApplyChannel(_translateX, TransformProperty.TranslateX, weight);
            ApplyChannel(_translateY, TransformProperty.TranslateY, weight);
            ApplyChannel(_translateZ, TransformProperty.TranslateZ, weight);
            ApplyChannel(_scaleX, TransformProperty.ScaleX, weight);
            ApplyChannel(_scaleY, TransformProperty.ScaleY, weight);
            ApplyChannel(_scaleZ, TransformProperty.ScaleZ, weight);
            _hasAppliedRotation = _rotate.HasAppliedContribution || _rotateY.HasAppliedContribution || _rotateX.HasAppliedContribution;
            _rotationOutput = _target.localRotation;
            _translationOutputLocal = _target.localPosition;
        }

        private void EnsureMappings()
        {
            _rotate ??= ChannelMapping.Create(TransformProperty.Rotate, -180f, 180f, -180f, 180f, false);
            _rotateY ??= ChannelMapping.Create(TransformProperty.RotateY, -180f, 180f, -180f, 180f, false);
            _rotateX ??= ChannelMapping.Create(TransformProperty.RotateX, -180f, 180f, -180f, 180f, false);
            _translateX ??= ChannelMapping.Create(TransformProperty.TranslateX, -1f, 1f, -1f, 1f, false);
            _translateY ??= ChannelMapping.Create(TransformProperty.TranslateY, -1f, 1f, -1f, 1f, false);
            _translateZ ??= ChannelMapping.Create(TransformProperty.TranslateZ, -1f, 1f, -1f, 1f, false);
            _scaleX ??= ChannelMapping.Create(TransformProperty.ScaleX, 0f, 1f, 0f, 1f, false);
            _scaleY ??= ChannelMapping.Create(TransformProperty.ScaleY, 0f, 1f, 0f, 1f, false);
            _scaleZ ??= ChannelMapping.Create(TransformProperty.ScaleZ, 0f, 1f, 0f, 1f, false);
        }

        private ChannelMapping GetChannel(TransformProperty property)
        {
            return property switch
            {
                TransformProperty.Rotate => _rotate,
                TransformProperty.RotateY => _rotateY,
                TransformProperty.RotateX => _rotateX,
                TransformProperty.TranslateX => _translateX,
                TransformProperty.TranslateY => _translateY,
                TransformProperty.TranslateZ => _translateZ,
                TransformProperty.ScaleX => _scaleX,
                TransformProperty.ScaleY => _scaleY,
                TransformProperty.ScaleZ => _scaleZ,
                _ => null
            };
        }

        private static void SanitizeMapping(ChannelMapping mapping)
        {
            if (mapping == null)
                return;
            mapping.Mix = mapping.Mix;
        }

        private void CacheSetupPose()
        {
            _sourceLocalPos = _source.localPosition;
            _sourceLocalRot = _source.localRotation;
            _sourceLocalScale = _source.localScale;

            _targetLocalPos = _target.localPosition;
            _targetLocalRot = _target.localRotation;
            _targetLocalScale = _target.localScale;

            _hasSetupPose = true;
        }

        private void ResetOffsets()
        {
            _rotate.Offset = 0f;
            _rotateY.Offset = 0f;
            _rotateX.Offset = 0f;
            _translateX.Offset = 0f;
            _translateY.Offset = 0f;
            _translateZ.Offset = 0f;
            _scaleX.Offset = 0f;
            _scaleY.Offset = 0f;
            _scaleZ.Offset = 0f;
        }

        private void SnapChannel(ChannelMapping mapping, TransformProperty targetProperty)
        {
            if (mapping == null) return;
            float sourceSpan = mapping.SourceMax - mapping.SourceMin;
            float targetSpan = mapping.TargetMax - mapping.TargetMin;
            if (Mathf.Abs(sourceSpan) <= 1e-6f || Mathf.Abs(targetSpan) <= 1e-6f) return;
            float desired = _additive ? (IsScaleProperty(targetProperty) ? 1f : 0f) : ReadTargetProperty(targetProperty, mapping);
            float sourceValue = mapping.SourceMin + (desired - mapping.TargetMin) * sourceSpan / targetSpan;
            if (!float.IsFinite(sourceValue)) return;
            var property = mapping.SourceProperty;
            if (IsTranslationProperty(property))
            {
                Vector3 point = ReadSourceTranslation();
                point[TranslationAxis(property)] = sourceValue;
                Vector3 offset = _sourceLocal ? point - _source.localPosition : _source.InverseTransformPoint(point);
                if (!float.IsFinite(offset.x) || !float.IsFinite(offset.y) || !float.IsFinite(offset.z)) return;
                _translateX.Offset = offset.x;
                _translateY.Offset = offset.y;
                _translateZ.Offset = offset.z;
            }
            else
            {
                float raw = IsRotationProperty(property)
                    ? mapping.ReadTrackedSourceRotation(_source, _sourceLocal, property)
                    : ReadProperty(_source, property, _sourceLocal);
                float offset = sourceValue - raw;
                GetChannel(property).Offset = IsRotationProperty(property) ? offset / SourceRotationOffsetSign() : offset;
            }
        }

        private static bool IsTranslationProperty(TransformProperty property)
        {
            return property == TransformProperty.TranslateX || property == TransformProperty.TranslateY || property == TransformProperty.TranslateZ;
        }

        private static int TranslationAxis(TransformProperty property)
        {
            return property == TransformProperty.TranslateX ? 0 : property == TransformProperty.TranslateY ? 1 : 2;
        }

        private static bool IsScaleProperty(TransformProperty property)
        {
            return property == TransformProperty.ScaleX || property == TransformProperty.ScaleY || property == TransformProperty.ScaleZ;
        }

        private Vector3 ReadSourceTranslation()
        {
            Vector3 offset = new Vector3(_translateX.Offset, _translateY.Offset, _translateZ.Offset);
            return _sourceLocal ? _source.localPosition + offset : _source.TransformPoint(offset);
        }

        private float SourceRotationOffsetSign()
        {
            return !_sourceLocal && _source.localToWorldMatrix.determinant < 0f ? -1f : 1f;
        }

        private void ApplyChannel(ChannelMapping mapping, TransformProperty targetProperty, float constraintWeight)
        {
            if (mapping == null || !mapping.Enabled)
            {
                ClearAdditiveContribution(targetProperty);
                return;
            }

            float mix = mapping.Mix * Mathf.Clamp01(constraintWeight);
            if (mix == 0f)
            {
                ClearAdditiveContribution(targetProperty);
                return;
            }

            float current = ReadTargetProperty(targetProperty, mapping);
            float mapped = _mappedValues[(int)targetProperty];
            if (!float.IsFinite(current) || !float.IsFinite(mapped) || !float.IsFinite(mix)) return;
            float result;
            if (_additive)
                result = IsScaleProperty(targetProperty) ? current * (1f + (mapped - 1f) * mix) : current + mapped * mix;
            else if (!_targetLocal && IsRotationProperty(targetProperty))
                result = current + Mathf.DeltaAngle(current, mapped) * mix;
            else result = Mathf.LerpUnclamped(current, mapped, mix);
            if (!float.IsFinite(result)) return;
            WriteProperty(_target, targetProperty, _targetLocal, result);
            mapping.AppliedBase = current;
            mapping.AppliedOutput = ReadTargetProperty(targetProperty, mapping);
            mapping.HasAppliedContribution = true;
            if (IsTranslationProperty(targetProperty)) _appliedTranslationMask |= 1 << TranslationAxis(targetProperty);
        }

        private float ComputeMappedValue(ChannelMapping mapping)
        {
            float sourceValue = ReadSourceProperty(mapping);
            return RemapValue(sourceValue, mapping.SourceMin, mapping.SourceMax, mapping.TargetMin, mapping.TargetMax, _clamp);
        }

        private static float RemapValue(float value, float sourceMin, float sourceMax, float targetMin, float targetMax, bool clamp)
        {
            if (Mathf.Abs(sourceMax - sourceMin) <= 1e-6f)
                return targetMin;

            float t = (value - sourceMin) / (sourceMax - sourceMin);
            float result = Mathf.LerpUnclamped(targetMin, targetMax, t);
            return clamp ? Mathf.Clamp(result, Mathf.Min(targetMin, targetMax), Mathf.Max(targetMin, targetMax)) : result;
        }

        private static float ReadProperty(Transform t, TransformProperty property, bool local)
        {
            if (t == null)
                return 0f;

            switch (property)
            {
                case TransformProperty.Rotate:
                    return NormalizeAngle(local ? t.localEulerAngles.z : t.eulerAngles.z);
                case TransformProperty.RotateY:
                    return NormalizeAngle(local ? t.localEulerAngles.y : t.eulerAngles.y);
                case TransformProperty.RotateX:
                    return NormalizeAngle(local ? t.localEulerAngles.x : t.eulerAngles.x);
                case TransformProperty.TranslateX:
                    return local ? t.localPosition.x : t.position.x;
                case TransformProperty.TranslateY:
                    return local ? t.localPosition.y : t.position.y;
                case TransformProperty.TranslateZ:
                    return local ? t.localPosition.z : t.position.z;
                case TransformProperty.ScaleX:
                    return local ? t.localScale.x : t.lossyScale.x;
                case TransformProperty.ScaleY:
                    return local ? t.localScale.y : t.lossyScale.y;
                case TransformProperty.ScaleZ:
                    return local ? t.localScale.z : t.lossyScale.z;
                default:
                    return 0f;
            }
        }

        private static void WriteProperty(Transform t, TransformProperty property, bool local, float value)
        {
            if (t == null)
                return;

            switch (property)
            {
                case TransformProperty.Rotate:
                {
                    if (local)
                    {
                        Vector3 e = t.localEulerAngles;
                        e.z = value;
                        t.localEulerAngles = e;
                    }
                    else
                    {
                        Vector3 e = t.eulerAngles;
                        e.z = value;
                        t.eulerAngles = e;
                    }
                    break;
                }

                case TransformProperty.RotateY:
                {
                    if (local)
                    {
                        Vector3 e = t.localEulerAngles;
                        e.y = value;
                        t.localEulerAngles = e;
                    }
                    else
                    {
                        Vector3 e = t.eulerAngles;
                        e.y = value;
                        t.eulerAngles = e;
                    }
                    break;
                }

                case TransformProperty.RotateX:
                {
                    if (local)
                    {
                        Vector3 e = t.localEulerAngles;
                        e.x = value;
                        t.localEulerAngles = e;
                    }
                    else
                    {
                        Vector3 e = t.eulerAngles;
                        e.x = value;
                        t.eulerAngles = e;
                    }
                    break;
                }

                case TransformProperty.TranslateX:
                {
                    if (local)
                    {
                        Vector3 p = t.localPosition;
                        p.x = value;
                        t.localPosition = p;
                    }
                    else
                    {
                        Vector3 p = t.position;
                        p.x = value;
                        t.position = p;
                    }
                    break;
                }

                case TransformProperty.TranslateY:
                {
                    if (local)
                    {
                        Vector3 p = t.localPosition;
                        p.y = value;
                        t.localPosition = p;
                    }
                    else
                    {
                        Vector3 p = t.position;
                        p.y = value;
                        t.position = p;
                    }
                    break;
                }

                case TransformProperty.TranslateZ:
                {
                    if (local)
                    {
                        Vector3 p = t.localPosition;
                        p.z = value;
                        t.localPosition = p;
                    }
                    else
                    {
                        Vector3 p = t.position;
                        p.z = value;
                        t.position = p;
                    }
                    break;
                }

                case TransformProperty.ScaleX:
                {
                    if (local)
                    {
                        Vector3 s = t.localScale;
                        s.x = value;
                        t.localScale = s;
                    }
                    else
                    {
                        Vector3 desiredLossy = t.lossyScale;
                        desiredLossy.x = value;
                        SetLossyScale(t, desiredLossy);
                    }
                    break;
                }

                case TransformProperty.ScaleZ:
                {
                    if (local)
                    {
                        Vector3 s = t.localScale;
                        s.z = value;
                        t.localScale = s;
                    }
                    else
                    {
                        Vector3 desiredLossy = t.lossyScale;
                        desiredLossy.z = value;
                        SetLossyScale(t, desiredLossy);
                    }
                    break;
                }

                case TransformProperty.ScaleY:
                {
                    if (local)
                    {
                        Vector3 s = t.localScale;
                        s.y = value;
                        t.localScale = s;
                    }
                    else
                    {
                        Vector3 desiredLossy = t.lossyScale;
                        desiredLossy.y = value;
                        SetLossyScale(t, desiredLossy);
                    }
                    break;
                }
            }
        }

        private static void SetLossyScale(Transform t, Vector3 desiredLossy)
        {
            SetWorldScale(t, desiredLossy);
        }

        private static float NormalizeAngle(float degrees)
        {
            return Mathf.Repeat(degrees + 180f, 360f) - 180f;
        }

        private float ReadSourceProperty(ChannelMapping mapping)
        {
            if (mapping == null)
                return 0f;

            var property = mapping.SourceProperty;
            if (IsTranslationProperty(property)) return ReadSourceTranslation()[TranslationAxis(property)];
            float offset = GetChannel(property).Offset;
            if (IsRotationProperty(property))
                return WrapAngleAroundReference(mapping.ReadTrackedSourceRotation(_source, _sourceLocal, property) + offset * SourceRotationOffsetSign(), GetRangeCenter(mapping.SourceMin, mapping.SourceMax));
            return ReadProperty(_source, property, _sourceLocal) + offset;
        }

        private float ReadTargetProperty(TransformProperty property, ChannelMapping mapping)
        {
            if (!IsRotationProperty(property))
                return ReadProperty(_target, property, _targetLocal);

            return mapping != null
                ? mapping.ReadTrackedTargetRotation(_target, _targetLocal, property)
                : WrapAngleAroundReference(ReadRawRotationDegrees(_target, property, _targetLocal), 0f);
        }

        private static float ReadTrackedRotation(Transform t, TransformProperty property, bool local, float preferredReference, ref AngleTracker tracker)
        {
            float rawDegrees = ReadRawRotationDegrees(t, property, local);
            return UpdateAngleTracker(ref tracker, rawDegrees, preferredReference);
        }

        private static float UpdateAngleTracker(ref AngleTracker tracker, float rawDegrees, float preferredReference)
        {
            if (!tracker.Initialized)
            {
                tracker.Initialized = true;
                tracker.LastRawDegrees = rawDegrees;
                tracker.ContinuousDegrees = WrapAngleAroundReference(rawDegrees, preferredReference);
                return tracker.ContinuousDegrees;
            }

            tracker.ContinuousDegrees += Mathf.DeltaAngle(tracker.LastRawDegrees, rawDegrees);
            tracker.LastRawDegrees = rawDegrees;
            return tracker.ContinuousDegrees;
        }

        private static float ReadRawRotationDegrees(Transform t, TransformProperty property, bool local)
        {
            if (t == null)
                return 0f;

            Vector3 euler = local ? t.localEulerAngles : t.eulerAngles;
            return property switch
            {
                TransformProperty.Rotate => euler.z,
                TransformProperty.RotateY => euler.y,
                TransformProperty.RotateX => euler.x,
                _ => 0f
            };
        }

        private static float GetRangeCenter(float min, float max)
        {
            return (min + max) * 0.5f;
        }

        private static float WrapAngleAroundReference(float rawDegrees, float reference)
        {
            float wrapped = rawDegrees;
            float delta = wrapped - reference;
            if (delta > 180f || delta < -180f)
                wrapped -= Mathf.Round(delta / 360f) * 360f;
            return wrapped;
        }

        private static bool IsRotationProperty(TransformProperty property)
        {
            return property == TransformProperty.Rotate ||
                   property == TransformProperty.RotateY ||
                   property == TransformProperty.RotateX;
        }

        private void ResetAngleTracking()
        {
            _rotate?.ResetAngleTracking();
            _rotateY?.ResetAngleTracking();
            _rotateX?.ResetAngleTracking();
            _translateX?.ResetAngleTracking();
            _translateY?.ResetAngleTracking();
            _translateZ?.ResetAngleTracking();
            _scaleX?.ResetAngleTracking();
            _scaleY?.ResetAngleTracking();
            _scaleZ?.ResetAngleTracking();
        }

        private void ClearAdditiveContributions()
        {
            _hasAppliedRotation = false;
            _appliedTranslationMask = 0;
            for (int index = 0; index < 9; index++)
            {
                var mapping = GetChannel((TransformProperty)index);
                if (mapping != null) mapping.HasAppliedContribution = false;
            }
        }

        private void ClearAdditiveContribution(TransformProperty property)
        {
            var mapping = GetChannel(property);
            if (mapping != null) mapping.HasAppliedContribution = false;
        }
    }
}
