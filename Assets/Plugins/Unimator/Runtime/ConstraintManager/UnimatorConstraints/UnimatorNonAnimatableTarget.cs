using UnityEngine;
using Object = UnityEngine.Object;

namespace Unimator.ConstraintManaher
{
    [DisallowMultipleComponent]
    [AddComponentMenu("Unimator/Animation/Non Animatable Target")]
    public sealed class UnimatorNonAnimatableTarget : MonoBehaviour, IUnimatorAnimationRecordingPolicy
    {
        public UnimatorAnimationRecordingPolicyDecision ResolveAnimationRecordingPolicy(Object target, string propertyPath)
        {
            return UnimatorAnimationRecordingPolicyDecision.Discard();
        }
    }
}
