using System;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Unimator.ConstraintManaher
{
    [DisallowMultipleComponent]
    [AddComponentMenu("Unimator/Animation/Animation Proxy")]
    public sealed class UnimatorAnimationProxy : MonoBehaviour, IUnimatorAnimationRecordingPolicy
    {
        [SerializeField] Object _proxyTarget;
        [SerializeField] bool _transformPropertiesOnly = true;

        public Object ProxyTarget
        {
            get => _proxyTarget;
            set => _proxyTarget = value;
        }

        public bool TransformPropertiesOnly
        {
            get => _transformPropertiesOnly;
            set => _transformPropertiesOnly = value;
        }

        public UnimatorAnimationRecordingPolicyDecision ResolveAnimationRecordingPolicy(Object target, string propertyPath)
        {
            if (_transformPropertiesOnly && !IsTransformRecordingProperty(propertyPath))
                return UnimatorAnimationRecordingPolicyDecision.Default();

            return UnimatorAnimationRecordingPolicyDecision.Proxy(_proxyTarget);
        }

        static bool IsTransformRecordingProperty(string propertyPath)
        {
            if (string.IsNullOrEmpty(propertyPath))
                return false;

            return propertyPath.StartsWith("m_LocalPosition", StringComparison.Ordinal) ||
                   propertyPath.StartsWith("m_LocalRotation", StringComparison.Ordinal) ||
                   propertyPath.StartsWith("m_LocalScale", StringComparison.Ordinal) ||
                   propertyPath.StartsWith("m_LocalEulerAnglesHint", StringComparison.Ordinal) ||
                   propertyPath.StartsWith("m_AnchoredPosition", StringComparison.Ordinal);
        }
    }
}
