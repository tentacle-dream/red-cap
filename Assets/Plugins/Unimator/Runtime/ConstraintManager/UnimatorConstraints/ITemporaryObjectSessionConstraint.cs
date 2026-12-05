using UnityEngine;

namespace Unimator.ConstraintManaher
{
    public interface ITemporaryObjectSessionConstraint
    {
        Transform TargetBone { get; set; }
        Transform Dummy { get; set; }
        Transform AnimatorRoot { get; set; }
        bool SessionActive { get; }
        Quaternion DummyToTargetRotationOffset { get; set; }

        void BeginSession(Transform animatorRoot, Transform targetBone, Transform dummy, Quaternion dummyToTargetRotationOffset);
        void EndSession(bool clearDummyReference = true);
    }
}
