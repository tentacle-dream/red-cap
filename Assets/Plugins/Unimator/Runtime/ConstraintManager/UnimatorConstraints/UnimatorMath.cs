using UnityEngine;

namespace Unimator.ConstraintManaher
{
    internal static class UnimatorMath
    {
        public static bool DecomposeMatrix(Matrix4x4 matrix, out Vector3 position, out Quaternion rotation, out Vector3 scale)
        {
            position = matrix.GetColumn(3);

            Vector3 x = matrix.GetColumn(0);
            Vector3 y = matrix.GetColumn(1);
            Vector3 z = matrix.GetColumn(2);

            float sx = x.magnitude;
            float sy = y.magnitude;
            float sz = z.magnitude;

            scale = new Vector3(sx, sy, sz);

            if (sx <= Mathf.Epsilon || sy <= Mathf.Epsilon || sz <= Mathf.Epsilon)
            {
                rotation = Quaternion.identity;
                return false;
            }

            Vector3 forward = z / sz;
            Vector3 up = y / sy;
            if (forward.sqrMagnitude <= Mathf.Epsilon || up.sqrMagnitude <= Mathf.Epsilon)
            {
                rotation = Quaternion.identity;
                return false;
            }

            rotation = Quaternion.LookRotation(forward, up);
            return true;
        }

        public static Vector3 MaskedLerp(Vector3 current, Vector3 target, Vector3 mask01, float t)
        {
            return new Vector3(
                Mathf.Lerp(current.x, target.x, t * Mathf.Clamp01(mask01.x)),
                Mathf.Lerp(current.y, target.y, t * Mathf.Clamp01(mask01.y)),
                Mathf.Lerp(current.z, target.z, t * Mathf.Clamp01(mask01.z))
            );
        }

        public static Vector3 MaskedEulerLerp(Vector3 currentEuler, Vector3 targetEuler, Vector3 mask01, float t)
        {
            float tx = t * Mathf.Clamp01(mask01.x);
            float ty = t * Mathf.Clamp01(mask01.y);
            float tz = t * Mathf.Clamp01(mask01.z);

            return new Vector3(
                currentEuler.x + Mathf.DeltaAngle(currentEuler.x, targetEuler.x) * tx,
                currentEuler.y + Mathf.DeltaAngle(currentEuler.y, targetEuler.y) * ty,
                currentEuler.z + Mathf.DeltaAngle(currentEuler.z, targetEuler.z) * tz
            );
        }
    }
}
