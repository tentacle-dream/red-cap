using UnityEngine;

namespace S2U.Physics {
	internal static class PhysicsConstraintMath {
		public const float Epsilon = 0.00001f;
		public const float MinFps = 0.0001f;

		// Thresholds for detecting external (e.g. additive-layer) edits to a driven transform.
		// Linear and angular sensitivity are kept comparable so positional and rotational
		// external input are picked up consistently. The angular value stays above the
		// Quaternion.Angle float-noise floor produced by local/world round-trips.
		public const float ExternalPoseLinearEpsilon = Epsilon;
		public const float ExternalPoseAngularEpsilonDeg = 0.002f;

		private const float Pi2 = Mathf.PI * 2f;
		private const float InvPi2 = 1f / (Mathf.PI * 2f);

		public static Vector2 GetWorldBoneAxisScaled (Transform target, Vector3 localAxis) {
			Vector3 axisScaled = target.TransformVector(localAxis);
			return new Vector2(axisScaled.x, axisScaled.y);
		}

		public static float NormalizeRadians (float radians) {
			return radians - Mathf.Ceil(radians * InvPi2 - 0.5f) * Pi2;
		}

		public static float Clamp (float value, float min, float max) {
			if (value < min) return min;
			if (value > max) return max;
			return value;
		}

		public static float SampleSignedNoise (float x, float y) {
			return Mathf.PerlinNoise(x, y) * 2f - 1f;
		}
	}
}
