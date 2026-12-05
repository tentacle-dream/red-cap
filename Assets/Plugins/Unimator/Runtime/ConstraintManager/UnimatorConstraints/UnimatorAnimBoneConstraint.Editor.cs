#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Unimator.ConstraintManaher
{
    public sealed partial class UnimatorAnimBoneConstraint
    {
        [NonSerialized] Transform _sampledEditorSource;
        [NonSerialized] SourceChannel _sampledEditorSourceChannel;
        [NonSerialized] Quaternion _sampledEditorSourceRotation;
        [NonSerialized] float _sampledEditorSourceValue;

        // The animation sampler retains authored Euler turns that a Transform cannot store.
        // This transient input is valid only for the sampled local rotation and preview session.
        public void SetSampledEditorRotationSource(float? value)
        {
            _sampledEditorSource = value.HasValue && Finite(value.Value) && _sourceLocal ? _source : null;
            if (_sampledEditorSource == null) return;
            _sampledEditorSourceChannel = _sourceProperty;
            _sampledEditorSourceRotation = _source.localRotation;
            _sampledEditorSourceValue = value.Value;
        }

        bool TryReadSampledEditorRotationSource(out float value)
        {
            value = _sampledEditorSourceValue;
            int channel = (int)_sourceProperty;
            return AnimationMode.InAnimationMode() && _sourceLocal && channel >= 3 && channel < 6 &&
                _source != null && _sampledEditorSource == _source && _sampledEditorSourceChannel == _sourceProperty &&
                Mathf.Abs(Quaternion.Dot(_source.localRotation, _sampledEditorSourceRotation)) > 0.999999f;
        }

        public static string BindingId(EditorCurveBinding binding) => binding.path + " | " + binding.type.FullName + " | " + binding.propertyName;
        public bool IsBindingEnabled(EditorCurveBinding binding) => !_excludedBindings.Contains(BindingId(binding));
        public void SetBindingEnabled(EditorCurveBinding binding, bool enabled)
        {
            string id = BindingId(binding);
            if (enabled) _excludedBindings.Remove(id);
            else if (!_excludedBindings.Contains(id)) _excludedBindings.Add(id);
            RebuildBindings();
        }
        public void RefreshClipBindings() => RebuildBindings();
        public EditorCurveBinding[] GetOutputBindings(Transform animationRoot)
        {
            var output = new List<EditorCurveBinding>();
            if (animationRoot == null) return output.ToArray();
            void Add(Object target, string property, bool reference = false)
            {
                var transform = target is Component component ? component.transform : (target as GameObject)?.transform;
                if (transform == null || !transform.IsChildOf(animationRoot)) return;
                string path = AnimationUtility.CalculateTransformPath(transform, animationRoot);
                output.Add(reference ? EditorCurveBinding.PPtrCurve(path, target.GetType(), property) : EditorCurveBinding.FloatCurve(path, target.GetType(), property));
            }
            foreach (var track in _transforms)
            {
                for (int i = 0; i < 3; i++)
                {
                    if ((_channels & ChannelMask.Position) != 0 && track.Position[i] != null) Add(track.Target, "m_LocalPosition." + "xyz"[i]);
                    if ((_channels & ChannelMask.Scale) != 0 && track.Scale[i] != null) Add(track.Target, "m_LocalScale." + "xyz"[i]);
                }
                bool hasRotation = false;
                foreach (var curve in track.Rotation) hasRotation |= curve != null;
                foreach (var curve in track.Euler) hasRotation |= curve != null;
                if ((_channels & ChannelMask.Rotation) != 0 && hasRotation)
                    for (int i = 0; i < 4; i++) Add(track.Target, "m_LocalRotation." + "xyzw"[i]);
            }
            foreach (var track in _properties)
                if ((_channels & (track.Curve == null ? ChannelMask.ObjectReferences : ChannelMask.Properties)) != 0) Add(track.Target, track.Property, track.Curve == null);
            return output.ToArray();
        }

        void CompileEditorBindings()
        {
            // Keep existing Match references when refreshing curves; Match explicitly recaptures them.
            var oldTransforms = _transforms;
            var oldProperties = _properties;
            bool preserveReference = _compiledClip == _clip && _compiledRoot == _root;
            _transforms = new List<TransformTrack>(); _properties = new List<PropertyTrack>();
            _compiledClip = null; _compiledRoot = null;
            var warnings = new List<string>();
            if (_clip == null || _root == null) { _validationMessage = "Assign an AnimationClip and its root object"; return; }
            if (_clip.humanMotion) { _validationMessage = "Humanoid muscle clips are not supported; use a transform clip"; return; }
            var transforms = new Dictionary<Transform, TransformTrack>();
            foreach (var binding in AnimationUtility.GetCurveBindings(_clip))
            {
                if (binding.type == typeof(AnimationClip) && binding.propertyName == "__UnimatorClipLength") continue;
                if (!IsBindingEnabled(binding)) continue;
                Object target = AnimationUtility.GetAnimatedObject(_root.gameObject, binding);
                if (!ValidateTarget(target, binding, warnings)) continue;
                var curve = AnimationUtility.GetEditorCurve(_clip, binding);
                if (curve == null || curve.length == 0) continue;
                if (target is Transform transform)
                {
                    string property = binding.propertyName;
                    int axis = "xyzw".IndexOf(property[property.Length - 1]);
                    bool position = property.StartsWith("m_LocalPosition.", StringComparison.Ordinal);
                    bool scale = property.StartsWith("m_LocalScale.", StringComparison.Ordinal);
                    bool rotation = property.StartsWith("m_LocalRotation.", StringComparison.Ordinal);
                    bool euler = property.StartsWith("localEulerAngles", StringComparison.Ordinal);
                    if (axis < 0 || (!position && !scale && !rotation && !euler) || (!rotation && axis > 2))
                    { warnings.Add("Unsupported transform channel: " + BindingId(binding)); continue; }
                    if (!transforms.TryGetValue(transform, out var track))
                    {
                        var old = preserveReference ? oldTransforms.Find(t => t.Target == transform) : null;
                        track = new TransformTrack { Target = transform,
                            ReferencePosition = transform.localPosition,
                            ReferenceScale = transform.localScale,
                            ReferenceRotation = old != null && old.ContainsRotation ? old.ReferenceRotation : transform.localRotation,
                            ReferenceEuler = transform.localEulerAngles };
                        if (old != null)
                            for (int i = 0; i < 3; i++)
                            {
                                if (old.Position[i] != null) track.ReferencePosition[i] = old.ReferencePosition[i];
                                if (old.Scale[i] != null) track.ReferenceScale[i] = old.ReferenceScale[i];
                                if (old.Euler[i] != null) track.ReferenceEuler[i] = old.ReferenceEuler[i];
                            }
                        transforms.Add(transform, track); _transforms.Add(track);
                    }
                    (position ? track.Position : scale ? track.Scale : rotation ? track.Rotation : track.Euler)[axis] = curve;
                }
                else
                {
                    var track = new PropertyTrack { Target = target, Property = binding.propertyName, Curve = curve };
                    if (!track.Initialize()) { warnings.Add("Unsupported property: " + BindingId(binding)); continue; }
                    object reference = track.Read();
                    if (reference == null || reference is Object) { warnings.Add("Not a numeric property: " + BindingId(binding)); continue; }
                    var old = preserveReference ? oldProperties.Find(t => t.Target == target && t.Property == binding.propertyName && t.Curve != null) : null;
                    track.ReferenceValue = old?.ReferenceValue ?? Convert.ToSingle(reference);
                    _properties.Add(track);
                }
            }
            foreach (var binding in AnimationUtility.GetObjectReferenceCurveBindings(_clip))
            {
                if (!IsBindingEnabled(binding)) continue;
                Object target = AnimationUtility.GetAnimatedObject(_root.gameObject, binding);
                if (!ValidateTarget(target, binding, warnings)) continue;
                var keys = AnimationUtility.GetObjectReferenceCurve(_clip, binding);
                if (keys.Length == 0) continue;
                var track = new PropertyTrack { Target = target, Property = binding.propertyName, Times = new float[keys.Length], Values = new Object[keys.Length] };
                if (!track.Initialize()) { warnings.Add("Unsupported object reference: " + BindingId(binding)); continue; }
                for (int i = 0; i < keys.Length; i++) { track.Times[i] = keys[i].time; track.Values[i] = keys[i].value; }
                var old = preserveReference ? oldProperties.Find(t => t.Target == target && t.Property == binding.propertyName && t.Curve == null) : null;
                track.ReferenceObject = old != null ? old.ReferenceObject : track.Read() as Object;
                _properties.Add(track);
            }
            _compiledClip = _clip; _compiledRoot = _root;
            _validationMessage = warnings.Count > 0 ? string.Join("\n", warnings) : BindingCount == 0 ? "No enabled supported channels" : "";
            EditorUtility.SetDirty(this);
        }
        bool ValidateTarget(Object target, EditorCurveBinding binding, List<string> warnings)
        {
            if (target == null) { warnings.Add("Missing binding target: " + BindingId(binding)); return false; }
            if (target == this || target is Transform transform && (_source != null && (_source == transform || _source.IsChildOf(transform))))
            { warnings.Add("Controller feedback excluded: " + BindingId(binding)); return false; }
            if (target is GameObject go && binding.propertyName == "m_IsActive" && this.transform.IsChildOf(go.transform))
            { warnings.Add("Cannot deactivate the AnimBone host hierarchy: " + BindingId(binding)); return false; }
            if (target is IUnimatorAnimationRecordingPolicy policy &&
                policy.ResolveAnimationRecordingPolicy(target, binding.propertyName).Mode == UnimatorAnimationRecordingPolicyMode.Discard)
            { warnings.Add("Constraint configuration excluded: " + BindingId(binding)); return false; }
            return true;
        }
        public void MatchReferencePose()
        {
            RestoreBasePose();
            _compiledClip = null;
            CompileEditorBindings();
        }

        void RegisterPreviewProperties()
        {
            if (!AnimationMode.InAnimationMode()) return;
            void Register(Object target, string path, object value, bool reference = false)
            {
                var transform = target is Component component ? component.transform : (target as GameObject)?.transform;
                if (transform == null || !transform.IsChildOf(_root)) return;
                var binding = reference ? EditorCurveBinding.PPtrCurve(AnimationUtility.CalculateTransformPath(transform, _root), target.GetType(), path)
                    : EditorCurveBinding.FloatCurve(AnimationUtility.CalculateTransformPath(transform, _root), target.GetType(), path);
                AnimationMode.AddPropertyModification(binding, new PropertyModification { target = target, propertyPath = path,
                    value = reference ? null : Convert.ToString(value, CultureInfo.InvariantCulture), objectReference = reference ? value as Object : null }, true);
            }
            foreach (var track in _transforms)
            {
                if (track.Target == null) continue;
                for (int axis = 0; axis < 3; axis++)
                {
                    if ((_channels & ChannelMask.Position) != 0 && track.Position[axis] != null) Register(track.Target, "m_LocalPosition." + "xyz"[axis], track.Target.localPosition[axis]);
                    if ((_channels & ChannelMask.Scale) != 0 && track.Scale[axis] != null) Register(track.Target, "m_LocalScale." + "xyz"[axis], track.Target.localScale[axis]);
                }
                if ((_channels & ChannelMask.Rotation) != 0 && track.ContainsRotation)
                    for (int axis = 0; axis < 4; axis++) Register(track.Target, "m_LocalRotation." + "xyzw"[axis], track.Target.localRotation[axis]);
            }
            foreach (var track in _properties)
                if (track.Target != null && (_channels & (track.Curve == null ? ChannelMask.ObjectReferences : ChannelMask.Properties)) != 0)
                    Register(track.Target, track.Property, track.Read(), track.Curve == null);
        }
    }
}
#endif
