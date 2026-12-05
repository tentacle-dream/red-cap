using System;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Unimator.ConstraintManaher
{
    public enum UnimatorAnimationRecordingPolicyMode
    {
        Default,
        Discard,
        Proxy
    }

    public readonly struct UnimatorAnimationRecordingPolicyDecision
    {
        public readonly UnimatorAnimationRecordingPolicyMode Mode;
        public readonly Object ProxyTarget;

        private UnimatorAnimationRecordingPolicyDecision(UnimatorAnimationRecordingPolicyMode mode, Object proxyTarget)
        {
            Mode = mode;
            ProxyTarget = proxyTarget;
        }

        public static UnimatorAnimationRecordingPolicyDecision Default()
        {
            return new UnimatorAnimationRecordingPolicyDecision(UnimatorAnimationRecordingPolicyMode.Default, null);
        }

        public static UnimatorAnimationRecordingPolicyDecision Discard()
        {
            return new UnimatorAnimationRecordingPolicyDecision(UnimatorAnimationRecordingPolicyMode.Discard, null);
        }

        public static UnimatorAnimationRecordingPolicyDecision Proxy(Object proxyTarget)
        {
            return proxyTarget != null
                ? new UnimatorAnimationRecordingPolicyDecision(UnimatorAnimationRecordingPolicyMode.Proxy, proxyTarget)
                : Discard();
        }
    }

    public interface IUnimatorAnimationRecordingPolicy
    {
        UnimatorAnimationRecordingPolicyDecision ResolveAnimationRecordingPolicy(Object target, string propertyPath);
    }
}
