using UnityEngine;

namespace S2U.Physics {
	[ExecuteAlways]
	[DisallowMultipleComponent]
	[AddComponentMenu("Unimator/Physics/Physics Constraint")]
	public sealed class PhysicsConstraint : MonoBehaviour {
		public enum BoneAxisMode {
			Auto,
			X,
			Y,
			Z
		}

		[Header("Target")]
		[SerializeField, Tooltip("Transform this constraint drives (defaults to this object)")]
		private Transform constrainedTransform;
		[SerializeField, Tooltip("Execution order inside the rig")]
		private int order;
		[SerializeField, Tooltip("Axis treated as bone forward for solving")]
		private BoneAxisMode boneAxis = BoneAxisMode.Auto;
		[SerializeField, Tooltip("Use distance to the furthest child as effective length")]
		private bool autoDetectLengthFromFirstChild = true;
		[SerializeField, Tooltip("Manual length used when auto length is off")]
		private float localLength = 1f;

		[Header("Influence")]
		[SerializeField, Tooltip("Translation influence on X")]
		private float x;
		[SerializeField, Tooltip("Translation influence on Y")]
		private float y;
		[SerializeField, Tooltip("Rotation influence multiplier")]
		private float rotate = 1f;
		[SerializeField, Tooltip("Scale influence multiplier on the chosen axis")]
		private float scaleX;
		[SerializeField, Tooltip("Shear-like influence multiplier")]
		private float shearX;
		[SerializeField, Tooltip("Blend between constrained and unconstrained pose")]
		private float mix = 1f;

		[Header("Rotation Limits")]
		[SerializeField, Tooltip("Fade rotation physics influence near angular limits")]
		private bool useRotationLimits;
		[SerializeField, Tooltip("Minimum rotation angle from setup pose in degrees")]
		private float minRotationLimit = -45f;
		[SerializeField, Tooltip("Maximum rotation angle from setup pose in degrees")]
		private float maxRotationLimit = 45f;
		[SerializeField, Tooltip("Degrees before the limit where rotation influence starts fading")]
		private float rotationLimitSoftness = 15f;

		[Header("Simulation")]
		[SerializeField, HideInInspector]
		private float step = 1f / 60f;
		[SerializeField, Tooltip("Simulation updates per second")]
		private float physicsFps = 60f;
		[SerializeField, Tooltip("Maximum injected positional impulse per frame")]
		private float limit = 20f;
		[SerializeField, Tooltip("Lag amount from parent movement")]
		private float inertia = 1f;
		[SerializeField, Tooltip("Time in seconds used to smooth frame-to-frame input movement before applying inertia; 0 disables smoothing")]
		private float inputVelocitySmoothing;
		[SerializeField, Tooltip("Spring pullback force")]
		private float strength = 100f;
		[SerializeField, Tooltip("Velocity retention per simulation step")]
		private float damping = 0.85f;
		[SerializeField, Tooltip("Inverse mass, higher values react faster")]
		private float massInverse = 1f;
		[SerializeField, Tooltip("Constant directional force")]
		private float wind;
		[SerializeField, Tooltip("Enable dynamic wind variation for natural swaying")]
		private bool useDynamicWind;
		[SerializeField, Tooltip("Random wind variation strength")]
		private float windTurbulence;
		[SerializeField, Tooltip("Random wind variation speed")]
		private float windTurbulenceFrequency = 0.75f;
		[SerializeField, Tooltip("Occasional gust strength")]
		private float windGustStrength;
		[SerializeField, Tooltip("Occasional gust frequency")]
		private float windGustFrequency = 0.25f;
		[SerializeField, Tooltip("Wind pattern seed")]
		private float windSeed = 1f;
		[SerializeField, Tooltip("Constant gravity-like force")]
		private float gravity;
		[SerializeField, Tooltip("Legacy XY-plane solver. Disable for full 3D solving.")]
		private bool use2DPhysics = true;

		[Header("Setup Pose")]
		[SerializeField, Tooltip("Whether setup pose has been captured")]
		private bool hasSetupPose;
		[SerializeField, Tooltip("Use captured setup pose as input baseline; external edits override it")]
		private bool useSetupPoseAsInputPose = true;
		[SerializeField] private bool limitMigrationDone;
		[SerializeField] private bool stepToFpsMigrationDone;
		[SerializeField, Tooltip("Captured setup local position")]
		private Vector3 setupLocalPosition;
		[SerializeField, Tooltip("Captured setup local scale")]
		private Vector3 setupLocalScale = Vector3.one;
		[SerializeField, Tooltip("Captured setup local rotation")]
		private Quaternion setupLocalRotation = Quaternion.identity;

		private bool reset = true;
		private float ux;
		private float uy;
		private float cx;
		private float cy;
		private float tx;
		private float ty;
		private float xOffset;
		private float xVelocity;
		private float yOffset;
		private float yVelocity;
		private Vector2 smoothedInputDelta2D;
		private float rotateOffset;
		private float rotateVelocity;
		private float scaleOffset;
		private float scaleVelocity;
		private float previousXOffset;
		private float previousYOffset;
		private float previousRotateOffset;
		private float previousScaleOffset;
		private float remaining;
		private float lastTime;
		private bool has3DState;
		private Vector3 tipOffset3D;
		private Vector3 previousTipOffset3D;
		private Vector3 tipVelocity3D;
		private Vector3 smoothedInputDelta3D;
		private Vector3 externalTranslation3D;
		private Vector3 lastRestTipWorld3D;
		private bool hasExternalInputPose;
		private Vector3 externalInputLocalPosition;
		private Vector3 externalInputLocalScale = Vector3.one;
		private Quaternion externalInputLocalRotation = Quaternion.identity;
		private bool hasLastSimulatedLocalPose;
#if UNITY_EDITOR
		private bool warnedFrozenByMassInverse;
#endif
		private Vector3 lastSimulatedLocalPosition;
		private Vector3 lastSimulatedLocalScale = Vector3.one;
		private Quaternion lastSimulatedLocalRotation = Quaternion.identity;

		public Transform ConstrainedTransform {
			get { return constrainedTransform != null ? constrainedTransform : transform; }
			set { constrainedTransform = value; }
		}

		public int Order {
			get { return order; }
			set { order = value; }
		}

		public BoneAxisMode BoneAxis {
			get { return boneAxis; }
			set { boneAxis = value; }
		}

		public float X {
			get { return x; }
			set { x = value; }
		}

		public float Y {
			get { return y; }
			set { y = value; }
		}

		public float RotateInfluence {
			get { return rotate; }
			set { rotate = value; }
		}

		public bool UseRotationLimits {
			get { return useRotationLimits; }
			set { useRotationLimits = value; }
		}

		public float MinRotationLimit {
			get { return minRotationLimit; }
			set { minRotationLimit = value; }
		}

		public float MaxRotationLimit {
			get { return maxRotationLimit; }
			set { maxRotationLimit = value; }
		}

		public float RotationLimitSoftness {
			get { return rotationLimitSoftness; }
			set { rotationLimitSoftness = Mathf.Max(0f, value); }
		}

		public float ScaleXInfluence {
			get { return scaleX; }
			set { scaleX = value; }
		}

		public float ShearXInfluence {
			get { return shearX; }
			set { shearX = value; }
		}

		public float Step {
			get { return step; }
			set {
				step       = Mathf.Max(PhysicsConstraintMath.Epsilon, value);
				physicsFps = Mathf.Max(PhysicsConstraintMath.MinFps, 1f / step);
			}
		}

		public float PhysicsFps {
			get { return physicsFps; }
			set {
				physicsFps = Mathf.Max(PhysicsConstraintMath.MinFps, value);
				step       = 1f / physicsFps;
			}
		}

		public float Limit {
			get { return limit; }
			set { limit = Mathf.Max(0f, value); }
		}

		public float Inertia {
			get { return inertia; }
			set { inertia = Mathf.Max(0f, value); }
		}

		public float InputVelocitySmoothing {
			get { return inputVelocitySmoothing; }
			set { inputVelocitySmoothing = Mathf.Max(0f, value); }
		}

		public float Strength {
			get { return strength; }
			set { strength = Mathf.Max(0f, value); }
		}

		public float Damping {
			get { return damping; }
			set { damping = Mathf.Clamp01(value); }
		}

		public float MassInverse {
			get { return massInverse; }
			set { massInverse = Mathf.Max(0f, value); }
		}

		public float Wind {
			get { return wind; }
			set { wind = value; }
		}

		public bool UseDynamicWind {
			get { return useDynamicWind; }
			set { useDynamicWind = value; }
		}

		public float WindTurbulence {
			get { return windTurbulence; }
			set { windTurbulence = Mathf.Max(0f, value); }
		}

		public float WindTurbulenceFrequency {
			get { return windTurbulenceFrequency; }
			set { windTurbulenceFrequency = Mathf.Max(0f, value); }
		}

		public float WindGustStrength {
			get { return windGustStrength; }
			set { windGustStrength = Mathf.Max(0f, value); }
		}

		public float WindGustFrequency {
			get { return windGustFrequency; }
			set { windGustFrequency = Mathf.Max(0f, value); }
		}

		public float WindSeed {
			get { return windSeed; }
			set { windSeed = value; }
		}

		public float Gravity {
			get { return gravity; }
			set { gravity = value; }
		}

		public bool Use2DPhysics {
			get { return use2DPhysics; }
			set {
				if (use2DPhysics == value) return;
				use2DPhysics = value;
				ResetSimulation(lastTime);
			}
		}

		public float Mix {
			get { return mix; }
			set { mix = Mathf.Clamp01(value); }
		}

		public float LocalLength {
			get { return localLength; }
			set { localLength = Mathf.Max(PhysicsConstraintMath.Epsilon, value); }
		}

		public bool AutoDetectLengthFromFirstChild {
			get { return autoDetectLengthFromFirstChild; }
			set { autoDetectLengthFromFirstChild = value; }
		}

		public bool UseSetupPoseAsInputPose {
			get { return useSetupPoseAsInputPose; }
			set { useSetupPoseAsInputPose = value; }
		}

		private void Reset () {
			constrainedTransform = transform;
			CaptureSetupPose();
		}

		private void OnEnable () {
			if (constrainedTransform == null) constrainedTransform = transform;
			EnsureLegacyLimitMigration();
			EnsureStepToFpsMigration();
			if (!hasSetupPose) CaptureSetupPose();
		}

		private void OnValidate () {
			if (constrainedTransform == null) constrainedTransform = transform;
			EnsureLegacyLimitMigration();
			EnsureStepToFpsMigration();
			limit                   = Mathf.Max(0f, limit);
			inertia                 = Mathf.Max(0f, inertia);
			inputVelocitySmoothing = Mathf.Max(0f, inputVelocitySmoothing);
			strength                = Mathf.Max(0f, strength);
			damping                 = Mathf.Clamp01(damping);
			massInverse             = Mathf.Max(0f, massInverse);
			windTurbulence          = Mathf.Max(0f, windTurbulence);
			windTurbulenceFrequency = Mathf.Max(0f, windTurbulenceFrequency);
			windGustStrength        = Mathf.Max(0f, windGustStrength);
			windGustFrequency       = Mathf.Max(0f, windGustFrequency);
			localLength             = Mathf.Max(PhysicsConstraintMath.Epsilon, localLength);
			mix                     = Mathf.Clamp01(mix);
			NormalizeRotationLimits();
		}

		private void EnsureLegacyLimitMigration () {
			if (limitMigrationDone) return;
			if (Mathf.Abs(limit - 0.2f) < 0.0001f) {
				limit = 20f;
			}
			limitMigrationDone = true;
		}

		private void EnsureStepToFpsMigration () {
			if (!stepToFpsMigrationDone) {
				bool fpsLooksDefault = Mathf.Abs(physicsFps - 60f) < 0.0001f;
				bool hasLegacyStep  = step > PhysicsConstraintMath.Epsilon && step <= 10f;
				if (fpsLooksDefault && hasLegacyStep) {
					physicsFps = 1f / step;
				}
				stepToFpsMigrationDone = true;
			}

			physicsFps = Mathf.Max(PhysicsConstraintMath.MinFps, physicsFps);
			step       = Mathf.Max(PhysicsConstraintMath.Epsilon, 1f / physicsFps);
		}

		private void NormalizeRotationLimits () {
			if (minRotationLimit <= maxRotationLimit) {
				rotationLimitSoftness = Mathf.Max(0f, rotationLimitSoftness);
				return;
			}

			float temp = minRotationLimit;
			minRotationLimit = maxRotationLimit;
			maxRotationLimit = temp;
			rotationLimitSoftness = Mathf.Max(0f, rotationLimitSoftness);
		}

		public void CaptureSetupPose () {
			Transform target   = ConstrainedTransform;
			setupLocalPosition = target.localPosition;
			setupLocalRotation = target.localRotation;
			setupLocalScale    = target.localScale;
			hasSetupPose       = true;
			CacheExternalInputPose(target);
		}

		public void RestoreSetupPose (bool resetSimulation = true) {
			if (!hasSetupPose) return;
			Transform target     = ConstrainedTransform;
			target.localPosition = setupLocalPosition;
			target.localRotation = setupLocalRotation;
			target.localScale    = setupLocalScale;
			CacheExternalInputPose(target);
			if (resetSimulation) ResetSimulation(lastTime);
			RecordPostSimulationPose();
		}

		public void ApplyInputPoseForFrame () {
			Transform target = ConstrainedTransform;
			if (target == null) return;

			if (useSetupPoseAsInputPose) {
				if (!hasSetupPose) return;
				ApplyExternalInputPose(target, true);
				return;
			}

			ApplyExternalInputPose(target, false);
		}

		public void RecordPostSimulationPose () {
			Transform target = ConstrainedTransform;
			if (target == null) return;

			lastSimulatedLocalPosition = target.localPosition;
			lastSimulatedLocalRotation = target.localRotation;
			lastSimulatedLocalScale    = target.localScale;
			hasLastSimulatedLocalPose  = true;
		}

		public void ResetSimulation (float currentTime = 0f) {
			remaining      = 0f;
			lastTime       = currentTime;
			reset          = true;
			has3DState     = false;
			xOffset        = 0f;
			xVelocity      = 0f;
			yOffset        = 0f;
			yVelocity      = 0f;
			smoothedInputDelta2D = Vector2.zero;
			rotateOffset   = 0f;
			rotateVelocity = 0f;
			scaleOffset    = 0f;
			scaleVelocity  = 0f;
			previousXOffset = 0f;
			previousYOffset = 0f;
			previousRotateOffset = 0f;
			previousScaleOffset = 0f;
			tipOffset3D    = Vector3.zero;
			previousTipOffset3D = Vector3.zero;
			tipVelocity3D  = Vector3.zero;
			smoothedInputDelta3D = Vector3.zero;
			externalTranslation3D = Vector3.zero;
			lastRestTipWorld3D = Vector3.zero;
			hasLastSimulatedLocalPose = false;
		}

		public void Translate (float deltaX, float deltaY) {
			if (!use2DPhysics) {
				externalTranslation3D -= new Vector3(deltaX, deltaY, 0f);
				return;
			}

			ux -= deltaX;
			uy -= deltaY;
			cx -= deltaX;
			cy -= deltaY;
		}

		public void Rotate (float worldX, float worldY, float degrees) {
			if (!use2DPhysics) {
				Rotate(new Vector3(worldX, worldY, 0f), Vector3.forward, degrees);
				return;
			}

			float radians = degrees * Mathf.Deg2Rad;
			float cos     = Mathf.Cos(radians);
			float sin     = Mathf.Sin(radians);
			float dx      = cx - worldX;
			float dy      = cy - worldY;
			Translate(dx * cos - dy * sin - dx, dx * sin + dy * cos - dy);
		}

		public void Rotate (Vector3 worldPivot, Vector3 worldAxis, float degrees) {
			if (Mathf.Abs(degrees) <= PhysicsConstraintMath.Epsilon) return;
			if (worldAxis.sqrMagnitude <= PhysicsConstraintMath.Epsilon * PhysicsConstraintMath.Epsilon) return;

			Vector3 normalizedAxis = worldAxis.normalized;
			Quaternion rotation = Quaternion.AngleAxis(degrees, normalizedAxis);

			if (!use2DPhysics) {
				externalTranslation3D = rotation * externalTranslation3D;
				tipOffset3D = rotation * tipOffset3D;
				tipVelocity3D = rotation * tipVelocity3D;
				return;
			}

			Vector3 rotated = rotation * (new Vector3(cx, cy, 0f) - worldPivot) + worldPivot;
			Translate(rotated.x - cx, rotated.y - cy);
		}

		public void Simulate (PhysicsConstraintMode mode, float simulationTime, float referenceScale, Vector2 rootScaleAbs, float mixMultiplier = 1f) {
			Transform target = ConstrainedTransform;
			if (!isActiveAndEnabled || target == null) return;

			float mixed = mix * Mathf.Clamp01(mixMultiplier);
			if (mixed <= 0f) return;

#if UNITY_EDITOR
			// massInverse == 0 zeroes every velocity update, freezing the bone with no visible
			// cause. Surface a one-time warning so the misconfiguration is discoverable.
			if (massInverse <= 0f) {
				if (!warnedFrozenByMassInverse) {
					warnedFrozenByMassInverse = true;
					Debug.LogWarning($"PhysicsConstraint on '{target.name}' has MassInverse = 0; the bone will not move. Set MassInverse above 0 to enable simulation.", this);
				}
			} else {
				warnedFrozenByMassInverse = false;
			}
#endif

			Vector3 baseLocalPosition = target.localPosition;
			Quaternion baseLocalRotation = target.localRotation;
			Vector3 baseLocalScale = target.localScale;

			if (!use2DPhysics) {
				Simulate3D(target, mode, simulationTime, referenceScale, rootScaleAbs, mixed, baseLocalPosition, baseLocalRotation, baseLocalScale);
				return;
			}

			bool affectX              = Mathf.Abs(x) > PhysicsConstraintMath.Epsilon;
			bool affectY              = Mathf.Abs(y) > PhysicsConstraintMath.Epsilon;
			bool affectRotateOrShear  = Mathf.Abs(rotate) > PhysicsConstraintMath.Epsilon || Mathf.Abs(shearX) > PhysicsConstraintMath.Epsilon;
			bool affectScaleX         = Mathf.Abs(scaleX) > PhysicsConstraintMath.Epsilon;
			float length              = GetEffectiveLength(target);
			Vector3 localAxis         = GetLocalBoneAxis(target);
			bool scaleAlongLocalX     = Mathf.Abs(localAxis.x) >= Mathf.Abs(localAxis.y);

			if (mode == PhysicsConstraintMode.None) return;
			if (mode == PhysicsConstraintMode.Reset) {
				ResetSimulation(simulationTime);
				mode = PhysicsConstraintMode.Update;
			}

			float bx              = target.position.x;
			float by              = target.position.y;
			float integrationTime = remaining;

			if (mode == PhysicsConstraintMode.Update) {
				float delta = Mathf.Max(simulationTime - lastTime, 0f);
				integrationTime += delta;
				lastTime = simulationTime;

				if (reset) {
					reset = false;
					ux = bx;
					uy = by;
				} else {
					float i            = inertia;
					float t            = step;
					float dampingFrame = -1f;
					float qx           = limit * delta * Mathf.Abs(rootScaleAbs.x);
					float qy           = limit * delta * Mathf.Abs(rootScaleAbs.y);
					float a            = integrationTime;

					if (affectX || affectY) {
						Vector2 rawInputDelta = new Vector2(ux - bx, uy - by);
						Vector2 inputDelta = SmoothInputDelta(rawInputDelta, ref smoothedInputDelta2D, delta);
						if (affectX) {
							float u = inputDelta.x * i;
							xOffset += PhysicsConstraintMath.Clamp(u, -qx, qx);
							ux = bx;
						}
						if (affectY) {
							float u = inputDelta.y * i;
							yOffset += PhysicsConstraintMath.Clamp(u, -qy, qy);
							uy = by;
						}

						if (a >= t) {
							dampingFrame = Mathf.Pow(damping, 60f * t);
							float mass   = massInverse * t;
							float force  = strength;
							float gravityForce = gravity * referenceScale * rootScaleAbs.y;
							do {
								CaptureCurrent2DPresentationState();
								float sampleTime = simulationTime - a;
								float windForce  = EvaluateWind(sampleTime) * referenceScale * rootScaleAbs.x;
								if (affectX) {
									xVelocity += (windForce - xOffset * force) * mass;
									xOffset   += xVelocity * t;
									xVelocity *= dampingFrame;
								}
								if (affectY) {
									yVelocity -= (gravityForce + yOffset * force) * mass;
									yOffset   += yVelocity * t;
									yVelocity *= dampingFrame;
								}
								a -= t;
							} while (a >= t);
						}

						if (affectX) bx += xOffset * mixed * x;
						if (affectY) by += yOffset * mixed * y;
					}

					if (affectRotateOrShear || affectScaleX) {
						Vector2 axisScaledForRotation = PhysicsConstraintMath.GetWorldBoneAxisScaled(target, localAxis);
						float currentRotation = Mathf.Atan2(axisScaledForRotation.y, axisScaledForRotation.x);
						float c               = 0f;
						float s               = 0f;
						float rotateMix       = 0f;
						float dx              = cx - bx;
						float dy              = cy - by;

						dx = PhysicsConstraintMath.Clamp(dx, -qx, qx);
						dy = PhysicsConstraintMath.Clamp(dy, -qy, qy);

						if (affectRotateOrShear) {
							rotateMix = (rotate + shearX) * mixed;
							float r = Mathf.Atan2(dy + ty, dx + tx) - currentRotation - rotateOffset * rotateMix;
							rotateOffset += PhysicsConstraintMath.NormalizeRadians(r) * i;
							rotateOffset = NormalizeUnboundedRotateOffset(rotateOffset, rotateMix);
							if (!IsFinite(rotateOffset)) {
								ResetSimulation(simulationTime);
								return;
							}
							r = rotateOffset * rotateMix + currentRotation;
							c = Mathf.Cos(r);
							s = Mathf.Sin(r);
							if (affectScaleX) {
								float radius = length * axisScaledForRotation.magnitude;
								if (radius > PhysicsConstraintMath.Epsilon) scaleOffset += (dx * c + dy * s) * i / radius;
							}
						} else {
							c = Mathf.Cos(currentRotation);
							s = Mathf.Sin(currentRotation);
							float radius = length * axisScaledForRotation.magnitude;
							if (radius > PhysicsConstraintMath.Epsilon) scaleOffset += (dx * c + dy * s) * i / radius;
						}

						a = integrationTime;
						if (a >= t) {
							if (dampingFrame < 0f) dampingFrame = Mathf.Pow(damping, 60f * t);
							float mass         = massInverse * t;
							float force        = strength;
							float gravityForce = gravity;
							float h            = length / Mathf.Max(referenceScale, PhysicsConstraintMath.Epsilon);
							while (true) {
								CaptureCurrent2DPresentationState();
								float sampleTime = simulationTime - a;
								float windForce  = EvaluateWind(sampleTime);
								a -= t;
								if (affectScaleX) {
									scaleVelocity += (windForce * c - gravityForce * s - scaleOffset * force) * mass;
									scaleOffset   += scaleVelocity * t;
									scaleVelocity *= dampingFrame;
								}
								if (affectRotateOrShear) {
									float limitSpringOffset = GetRotationLimitSpringOffset(rotateOffset, rotateMix);
									rotateVelocity -= ((windForce * s + gravityForce * c) * h + rotateOffset * force + limitSpringOffset * force) * mass;
									rotateVelocity = DampRotationLimitVelocity(rotateOffset, rotateVelocity, rotateMix);
									rotateOffset   += rotateVelocity * t;
									ProjectRotationLimitState(ref rotateOffset, ref rotateVelocity, rotateMix);
									rotateOffset = NormalizeUnboundedRotateOffset(rotateOffset, rotateMix);
									if (!IsFinite(rotateOffset) || !IsFinite(rotateVelocity)) {
										ResetSimulation(simulationTime);
										return;
									}
									rotateVelocity *= dampingFrame;
									if (a < t) break;
									float r = rotateOffset * rotateMix + currentRotation;
									c = Mathf.Cos(r);
									s = Mathf.Sin(r);
								} else if (a < t) {
									break;
								}
							}
						}

						integrationTime = a;
					}
				}

				cx        = bx;
				cy        = by;
				remaining = integrationTime;
			} else if (mode == PhysicsConstraintMode.Pose) {
				bx += affectX ? xOffset * mixed * x : 0f;
				by += affectY ? yOffset * mixed * y : 0f;
			}

			Apply2DPresentation(
				target,
				baseLocalPosition,
				baseLocalRotation,
				baseLocalScale,
				affectX,
				affectY,
				affectRotateOrShear,
				affectScaleX,
				localAxis,
				scaleAlongLocalX,
				mixed,
				xOffset,
				yOffset,
				rotateOffset,
				scaleOffset);

			if (mode != PhysicsConstraintMode.Pose) {
				Vector2 axisScaled = PhysicsConstraintMath.GetWorldBoneAxisScaled(target, localAxis);
				tx = length * axisScaled.x;
				ty = length * axisScaled.y;
			}

			float presentationAlpha = GetPresentationAlpha(mode);
			if (mode == PhysicsConstraintMode.Update && presentationAlpha < 1f) {
				Apply2DPresentation(
					target,
					baseLocalPosition,
					baseLocalRotation,
					baseLocalScale,
					affectX,
					affectY,
					affectRotateOrShear,
					affectScaleX,
					localAxis,
					scaleAlongLocalX,
					mixed,
					Mathf.Lerp(previousXOffset, xOffset, presentationAlpha),
					Mathf.Lerp(previousYOffset, yOffset, presentationAlpha),
					Mathf.Lerp(previousRotateOffset, rotateOffset, presentationAlpha),
					Mathf.Lerp(previousScaleOffset, scaleOffset, presentationAlpha));
			}
		}

		private void Simulate3D (
			Transform target,
			PhysicsConstraintMode mode,
			float simulationTime,
			float referenceScale,
			Vector2 rootScaleAbs,
			float mixed,
			Vector3 baseLocalPosition,
			Quaternion baseLocalRotation,
			Vector3 baseLocalScale) {
			bool affectRotateOrShear = Mathf.Abs(rotate) > PhysicsConstraintMath.Epsilon || Mathf.Abs(shearX) > PhysicsConstraintMath.Epsilon;
			bool affectScaleX = Mathf.Abs(scaleX) > PhysicsConstraintMath.Epsilon;
			bool affectX = Mathf.Abs(x) > PhysicsConstraintMath.Epsilon;
			bool affectY = Mathf.Abs(y) > PhysicsConstraintMath.Epsilon;

			if (mode == PhysicsConstraintMode.None) return;
			if (mode == PhysicsConstraintMode.Reset) {
				ResetSimulation(simulationTime);
				mode = PhysicsConstraintMode.Update;
			}

			float length = GetEffectiveLength(target);
			Vector3 localAxis = GetLocalBoneAxis(target);
			Vector3 axisWorld = target.TransformDirection(localAxis);
			if (axisWorld.sqrMagnitude <= PhysicsConstraintMath.Epsilon * PhysicsConstraintMath.Epsilon)
				axisWorld = target.right;
			if (axisWorld.sqrMagnitude <= PhysicsConstraintMath.Epsilon * PhysicsConstraintMath.Epsilon)
				axisWorld = Vector3.right;
			axisWorld.Normalize();

			Vector3 rootWorld = target.position;
			Vector3 restTipWorld = rootWorld + axisWorld * length;

			if (reset || !has3DState) {
				reset = false;
				has3DState = true;
				tipOffset3D = Vector3.zero;
				previousTipOffset3D = Vector3.zero;
				tipVelocity3D = Vector3.zero;
				externalTranslation3D = Vector3.zero;
				lastRestTipWorld3D = restTipWorld;
			}

			float integrationTime = remaining;
			if (mode == PhysicsConstraintMode.Update) {
				float delta = Mathf.Max(simulationTime - lastTime, 0f);
				lastTime = simulationTime;
				integrationTime += delta;

				float t = step;
				float i = inertia;
				float maxScale = Mathf.Max(rootScaleAbs.x, rootScaleAbs.y);
				float maxOffset = limit * delta * Mathf.Max(maxScale, 1f);
				// Match legacy behavior: parent/root motion should inject lag every frame.
				Vector3 rawInputDelta = lastRestTipWorld3D - restTipWorld;
				Vector3 inputDelta = SmoothInputDelta(rawInputDelta, ref smoothedInputDelta3D, delta);
				Vector3 inherited = inputDelta * i + externalTranslation3D * i;
				if (inherited.sqrMagnitude > 0f) {
					if (maxOffset > PhysicsConstraintMath.Epsilon) {
						float inheritedLen = inherited.magnitude;
						if (inheritedLen > maxOffset)
							inherited = inherited / inheritedLen * maxOffset;
					}
					tipOffset3D += inherited;
				}
				externalTranslation3D = Vector3.zero;
				lastRestTipWorld3D = restTipWorld;

				if (integrationTime >= t) {
					float dampingFrame = Mathf.Pow(damping, 60f * t);
					float mass = massInverse * t;
					float force = strength;
					float maxOffsetPerFrame = Mathf.Max(PhysicsConstraintMath.Epsilon, limit * Mathf.Max(maxScale, 1f));
					float a = integrationTime;
					while (a >= t) {
						previousTipOffset3D = tipOffset3D;
						float sampleTime = simulationTime - a;
						Vector3 windVector = EvaluateWindVector3D(sampleTime, axisWorld) * referenceScale * Mathf.Max(maxScale, 1f);
						Vector3 gravityVector = EvaluateGravityVector3D(axisWorld) * (gravity * referenceScale);
						Vector3 spring = -tipOffset3D * force;
						Vector3 acceleration = spring + windVector + gravityVector;

						tipVelocity3D += acceleration * mass;
						tipOffset3D += tipVelocity3D * t;
						tipVelocity3D *= dampingFrame;
						float maxVelocity = maxOffsetPerFrame / Mathf.Max(t, PhysicsConstraintMath.Epsilon);
						if (!TryClampFiniteVector(ref tipVelocity3D, maxVelocity) ||
						    !TryClampFiniteVector(ref tipOffset3D, maxOffsetPerFrame)) {
							ResetSimulation(simulationTime);
							return;
						}

						float offsetLength = tipOffset3D.magnitude;
						if (offsetLength > maxOffsetPerFrame)
							tipOffset3D = tipOffset3D / offsetLength * maxOffsetPerFrame;

						a -= t;
					}
					integrationTime = a;
				}
			}

			remaining = integrationTime;

			Apply3DPresentation(
				target,
				baseLocalPosition,
				baseLocalRotation,
				baseLocalScale,
				affectX,
				affectY,
				affectRotateOrShear,
				affectScaleX,
				localAxis,
				length,
				mixed,
				tipOffset3D);

			float presentationAlpha = GetPresentationAlpha(mode);
			if (mode == PhysicsConstraintMode.Update && presentationAlpha < 1f) {
				Apply3DPresentation(
					target,
					baseLocalPosition,
					baseLocalRotation,
					baseLocalScale,
					affectX,
					affectY,
					affectRotateOrShear,
					affectScaleX,
					localAxis,
					length,
					mixed,
					Vector3.Lerp(previousTipOffset3D, tipOffset3D, presentationAlpha));
			}
		}

		private Vector3 EvaluateWindVector3D (float time, Vector3 axisWorld) {
			Vector3 axis = axisWorld.sqrMagnitude > PhysicsConstraintMath.Epsilon * PhysicsConstraintMath.Epsilon
				? axisWorld.normalized
				: Vector3.forward;

			Vector3 baseDirection = GetPerpendicularDirection(axis, Vector3.right);
			if (baseDirection.sqrMagnitude <= PhysicsConstraintMath.Epsilon * PhysicsConstraintMath.Epsilon)
				baseDirection = GetPerpendicularDirection(axis, Vector3.forward);
			if (baseDirection.sqrMagnitude <= PhysicsConstraintMath.Epsilon * PhysicsConstraintMath.Epsilon)
				baseDirection = GetPerpendicularDirection(axis, Vector3.up);
			if (baseDirection.sqrMagnitude <= PhysicsConstraintMath.Epsilon * PhysicsConstraintMath.Epsilon)
				baseDirection = Vector3.right;
			baseDirection.Normalize();

			float magnitude = EvaluateWind(time);
			if (!useDynamicWind || Mathf.Abs(magnitude) <= PhysicsConstraintMath.Epsilon)
				return baseDirection * magnitude;

			Vector3 sideDirection = Vector3.Cross(axis, baseDirection);
			if (sideDirection.sqrMagnitude <= PhysicsConstraintMath.Epsilon * PhysicsConstraintMath.Epsilon)
				sideDirection = GetPerpendicularDirection(axis, Vector3.up);
			if (sideDirection.sqrMagnitude <= PhysicsConstraintMath.Epsilon * PhysicsConstraintMath.Epsilon)
				sideDirection = GetPerpendicularDirection(axis, Vector3.forward);
			if (sideDirection.sqrMagnitude <= PhysicsConstraintMath.Epsilon * PhysicsConstraintMath.Epsilon)
				sideDirection = Vector3.up;
			sideDirection.Normalize();

			float directionalNoise = PhysicsConstraintMath.SampleSignedNoise(windSeed + 201.53f, time * (windTurbulenceFrequency + 0.11f));
			float sideBlend = Mathf.Clamp(directionalNoise * 0.7f, -1f, 1f);
			Vector3 direction = (baseDirection + sideDirection * sideBlend).normalized;
			return direction * magnitude;
		}

		private static Vector3 EvaluateGravityVector3D (Vector3 axisWorld) {
			Vector3 axis = axisWorld.sqrMagnitude > PhysicsConstraintMath.Epsilon * PhysicsConstraintMath.Epsilon
				? axisWorld.normalized
				: Vector3.forward;
			return GetPerpendicularDirection(axis, Vector3.down);
		}

		private static Vector3 GetPerpendicularDirection (Vector3 axis, Vector3 direction) {
			Vector3 projected = Vector3.ProjectOnPlane(direction, axis);
			float sqrMagnitude = projected.sqrMagnitude;
			if (sqrMagnitude <= PhysicsConstraintMath.Epsilon * PhysicsConstraintMath.Epsilon)
				return Vector3.zero;
			return projected / Mathf.Sqrt(sqrMagnitude);
		}

		private float GetEffectiveLength (Transform target) {
			if (autoDetectLengthFromFirstChild && target.childCount > 0) {
				float detectedLength = 0f;
				for (int i = 0; i < target.childCount; i++) {
					float candidateLength = target.GetChild(i).localPosition.magnitude;
					if (candidateLength > detectedLength) detectedLength = candidateLength;
				}
				if (detectedLength > PhysicsConstraintMath.Epsilon) return detectedLength;
			}
			return Mathf.Max(PhysicsConstraintMath.Epsilon, localLength);
		}

		private Vector3 GetLocalBoneAxis (Transform target) {
			switch (boneAxis) {
			case BoneAxisMode.X:
				return Vector3.right;
			case BoneAxisMode.Y:
				return Vector3.up;
			case BoneAxisMode.Z:
				return Vector3.forward;
			default:
				if (target.childCount > 0) {
					Vector3 localDirection = Vector3.zero;
					float bestSqrMagnitude = 0f;
					for (int i = 0; i < target.childCount; i++) {
						Vector3 candidate  = target.GetChild(i).localPosition;
						float sqrMagnitude = candidate.sqrMagnitude;
						if (sqrMagnitude <= bestSqrMagnitude) continue;
						bestSqrMagnitude = sqrMagnitude;
						localDirection   = candidate;
					}
					if (localDirection.sqrMagnitude > PhysicsConstraintMath.Epsilon * PhysicsConstraintMath.Epsilon) {
						float ax = Mathf.Abs(localDirection.x);
						float ay = Mathf.Abs(localDirection.y);
						float az = Mathf.Abs(localDirection.z);
						if (ax >= ay && ax >= az)
							return localDirection.x >= 0f ? Vector3.right : Vector3.left;
						if (ay >= ax && ay >= az)
							return localDirection.y >= 0f ? Vector3.up : Vector3.down;
						return localDirection.z >= 0f ? Vector3.forward : Vector3.back;
					}
				}
				return Vector3.right;
			}
		}

		private float EvaluateWind (float time) {
			if (!useDynamicWind) return wind;

			float baseDirection = Mathf.Sign(wind);
			if (Mathf.Abs(baseDirection) < PhysicsConstraintMath.Epsilon) {
				baseDirection = 1f;
			}

			float baseMagnitude = Mathf.Abs(wind);
			float turbulence    = PhysicsConstraintMath.SampleSignedNoise(windSeed + 13.7f, time * windTurbulenceFrequency) * windTurbulence;

			float gustNoise = Mathf.PerlinNoise(windSeed + 47.3f, time * windGustFrequency);
			float gustMask  = Mathf.Clamp01((gustNoise - 0.65f) / 0.35f);
			float gust      = gustMask * gustMask * windGustStrength;

			if (baseMagnitude < PhysicsConstraintMath.Epsilon) {
				float zeroBaseSwing = PhysicsConstraintMath.SampleSignedNoise(windSeed + 91.1f, time * (windTurbulenceFrequency + 0.3f));
				return turbulence + gust * zeroBaseSwing;
			}

			float finalMagnitude = Mathf.Max(0f, baseMagnitude + turbulence + gust);
			return finalMagnitude * baseDirection;
		}

		private void CaptureCurrent2DPresentationState () {
			previousXOffset = xOffset;
			previousYOffset = yOffset;
			previousRotateOffset = rotateOffset;
			previousScaleOffset = scaleOffset;
		}

		private float GetPresentationAlpha (PhysicsConstraintMode mode) {
			if (mode != PhysicsConstraintMode.Update)
				return 1f;
			if (step <= PhysicsConstraintMath.Epsilon)
				return 1f;
			return Mathf.Clamp01(remaining / step);
		}

		private float NormalizeUnboundedRotateOffset (float currentRotateOffset, float rotateMix) {
			if (useRotationLimits && Mathf.Abs(rotateMix) > PhysicsConstraintMath.Epsilon)
				return currentRotateOffset;

			if (Mathf.Abs(rotateMix) > PhysicsConstraintMath.Epsilon)
				return PhysicsConstraintMath.NormalizeRadians(currentRotateOffset * rotateMix) / rotateMix;

			return PhysicsConstraintMath.NormalizeRadians(currentRotateOffset);
		}

		private static bool IsFinite (float value) {
			return !float.IsNaN(value) && !float.IsInfinity(value);
		}

		private static bool IsFinite (Vector3 value) {
			return IsFinite(value.x) && IsFinite(value.y) && IsFinite(value.z);
		}

		private static bool TryClampFiniteVector (ref Vector3 value, float maxMagnitude) {
			if (!IsFinite(value) || !IsFinite(maxMagnitude))
				return false;

			maxMagnitude = Mathf.Max(PhysicsConstraintMath.Epsilon, maxMagnitude);
			float magnitude = value.magnitude;
			if (!IsFinite(magnitude))
				return false;
			if (magnitude > maxMagnitude)
				value = value / magnitude * maxMagnitude;
			return true;
		}

		private void Apply2DPresentation (
			Transform target,
			Vector3 baseLocalPosition,
			Quaternion baseLocalRotation,
			Vector3 baseLocalScale,
			bool affectX,
			bool affectY,
			bool affectRotateOrShear,
			bool affectScaleX,
			Vector3 localAxis,
			bool scaleAlongLocalX,
			float mixed,
			float presentationXOffset,
			float presentationYOffset,
			float presentationRotateOffset,
			float presentationScaleOffset) {
			target.localPosition = baseLocalPosition;
			target.localRotation = baseLocalRotation;
			target.localScale = baseLocalScale;

			Vector3 position = target.position;
			if (affectX) position.x += presentationXOffset * mixed * x;
			if (affectY) position.y += presentationYOffset * mixed * y;
			target.position = position;

			if (affectRotateOrShear) {
				float degrees = presentationRotateOffset * mixed * (rotate + shearX) * Mathf.Rad2Deg;
				if (Mathf.Abs(degrees) > PhysicsConstraintMath.Epsilon)
					target.Rotate(0f, 0f, degrees, Space.World);
			}

			if (affectScaleX) {
				float scaleMultiplier = 1f + presentationScaleOffset * mixed * scaleX;
				if (Mathf.Abs(scaleMultiplier) > PhysicsConstraintMath.Epsilon) {
					Vector3 localScale = target.localScale;
					if (scaleAlongLocalX)
						localScale.x *= scaleMultiplier;
					else
						localScale.y *= scaleMultiplier;
					target.localScale = localScale;
				}
			}
		}

		private void Apply3DPresentation (
			Transform target,
			Vector3 baseLocalPosition,
			Quaternion baseLocalRotation,
			Vector3 baseLocalScale,
			bool affectX,
			bool affectY,
			bool affectRotateOrShear,
			bool affectScaleX,
			Vector3 localAxis,
			float length,
			float mixed,
			Vector3 presentationTipOffset) {
			target.localPosition = baseLocalPosition;
			target.localRotation = baseLocalRotation;
			target.localScale = baseLocalScale;

			Vector3 axisWorld = target.TransformDirection(localAxis);
			if (axisWorld.sqrMagnitude <= PhysicsConstraintMath.Epsilon * PhysicsConstraintMath.Epsilon)
				axisWorld = target.right;
			if (axisWorld.sqrMagnitude <= PhysicsConstraintMath.Epsilon * PhysicsConstraintMath.Epsilon)
				axisWorld = Vector3.right;
			axisWorld.Normalize();

			Vector3 rootWorld = target.position;
			Vector3 weightedOffset = presentationTipOffset * mixed;
			if (affectX || affectY) {
				Vector3 position = rootWorld;
				if (affectX) position.x += weightedOffset.x * x;
				if (affectY) position.y += weightedOffset.y * y;
				target.position = position;
				rootWorld = position;
			}

			Vector3 restTipWorld = rootWorld + axisWorld * length;
			Vector3 desiredTipWorld = restTipWorld + weightedOffset;
			Vector3 desiredDirection = desiredTipWorld - rootWorld;
			if (desiredDirection.sqrMagnitude <= PhysicsConstraintMath.Epsilon * PhysicsConstraintMath.Epsilon)
				desiredDirection = axisWorld;
			desiredDirection.Normalize();

			if (affectRotateOrShear) {
				Vector3 currentAxis = target.TransformDirection(localAxis);
				if (currentAxis.sqrMagnitude <= PhysicsConstraintMath.Epsilon * PhysicsConstraintMath.Epsilon)
					currentAxis = axisWorld;
				currentAxis.Normalize();

				Quaternion deltaRotation = Quaternion.FromToRotation(currentAxis, desiredDirection);
				deltaRotation.ToAngleAxis(out float angle, out Vector3 rotationAxis);
				if (angle > 180f) angle -= 360f;

				float weightedAngle = angle * (rotate + shearX) * mixed;
				if (Mathf.Abs(weightedAngle) > PhysicsConstraintMath.Epsilon &&
					rotationAxis.sqrMagnitude > PhysicsConstraintMath.Epsilon * PhysicsConstraintMath.Epsilon) {
					target.Rotate(rotationAxis.normalized, weightedAngle, Space.World);
				}
			}

			if (affectScaleX) {
				float stretch = (desiredTipWorld - rootWorld).magnitude / Mathf.Max(length, PhysicsConstraintMath.Epsilon);
				float scaleMultiplier = 1f + (stretch - 1f) * scaleX;
				if (Mathf.Abs(scaleMultiplier) > PhysicsConstraintMath.Epsilon) {
					Vector3 localScale = target.localScale;
					bool scaleAlongLocalX = Mathf.Abs(localAxis.x) >= Mathf.Abs(localAxis.y) && Mathf.Abs(localAxis.x) >= Mathf.Abs(localAxis.z);
					bool scaleAlongLocalY = Mathf.Abs(localAxis.y) >= Mathf.Abs(localAxis.z);
					if (scaleAlongLocalX)
						localScale.x *= scaleMultiplier;
					else if (scaleAlongLocalY)
						localScale.y *= scaleMultiplier;
					else
						localScale.z *= scaleMultiplier;
					target.localScale = localScale;
				}
			}
		}

		private float GetRotationLimitSpringOffset (float currentRotateOffset, float rotateMix) {
			if (!useRotationLimits || Mathf.Abs(rotateMix) <= PhysicsConstraintMath.Epsilon)
				return 0f;

			NormalizeRotationLimits();

			float range = maxRotationLimit - minRotationLimit;
			if (range <= PhysicsConstraintMath.Epsilon)
				return 0f;

			float angle = currentRotateOffset * rotateMix * Mathf.Rad2Deg;
			float effectiveSoftness = Mathf.Clamp(rotationLimitSoftness, 0f, range * 0.5f);
			float minSpringStart = minRotationLimit + effectiveSoftness;
			float maxSpringStart = maxRotationLimit - effectiveSoftness;
			float penetration = 0f;

			if (angle < minSpringStart)
				penetration = angle - minSpringStart;
			else if (angle > maxSpringStart)
				penetration = angle - maxSpringStart;
			else
				return 0f;

			if (effectiveSoftness > PhysicsConstraintMath.Epsilon) {
				float absolutePenetration = Mathf.Abs(penetration);
				float normalized = Mathf.Clamp01(absolutePenetration / effectiveSoftness);
				float softPart = effectiveSoftness * normalized * normalized;
				float hardPart = Mathf.Max(0f, absolutePenetration - effectiveSoftness);
				penetration = Mathf.Sign(penetration) * (softPart + hardPart);
			}

			return penetration * Mathf.Deg2Rad / rotateMix;
		}

		private float DampRotationLimitVelocity (float currentRotateOffset, float currentRotateVelocity, float rotateMix) {
			if (!useRotationLimits || Mathf.Abs(rotateMix) <= PhysicsConstraintMath.Epsilon)
				return currentRotateVelocity;

			NormalizeRotationLimits();

			float range = maxRotationLimit - minRotationLimit;
			if (range <= PhysicsConstraintMath.Epsilon)
				return currentRotateVelocity;

			float angle = currentRotateOffset * rotateMix * Mathf.Rad2Deg;
			float angularVelocity = currentRotateVelocity * rotateMix * Mathf.Rad2Deg;
			float effectiveSoftness = Mathf.Clamp(rotationLimitSoftness, 0f, range * 0.5f);
			float minSpringStart = minRotationLimit + effectiveSoftness;
			float maxSpringStart = maxRotationLimit - effectiveSoftness;
			float penetration = 0f;

			if (angle < minSpringStart && angularVelocity < 0f)
				penetration = minSpringStart - angle;
			else if (angle > maxSpringStart && angularVelocity > 0f)
				penetration = angle - maxSpringStart;
			else
				return currentRotateVelocity;

			float normalized = effectiveSoftness > PhysicsConstraintMath.Epsilon
				? Mathf.Clamp01(penetration / effectiveSoftness)
				: 1f;
			float velocityMultiplier = Mathf.Lerp(1f, 0.05f, normalized * normalized);
			return currentRotateVelocity * velocityMultiplier;
		}

		private void ProjectRotationLimitState (ref float currentRotateOffset, ref float currentRotateVelocity, float rotateMix) {
			if (!useRotationLimits || Mathf.Abs(rotateMix) <= PhysicsConstraintMath.Epsilon)
				return;

			NormalizeRotationLimits();

			float angle = currentRotateOffset * rotateMix * Mathf.Rad2Deg;
			if (angle < minRotationLimit) {
				currentRotateOffset = minRotationLimit * Mathf.Deg2Rad / rotateMix;
				if (currentRotateVelocity * rotateMix < 0f)
					currentRotateVelocity = 0f;
			} else if (angle > maxRotationLimit) {
				currentRotateOffset = maxRotationLimit * Mathf.Deg2Rad / rotateMix;
				if (currentRotateVelocity * rotateMix > 0f)
					currentRotateVelocity = 0f;
			}
		}

		public bool TryGetRotationLimitGizmo (out Vector3 origin, out Vector3 minDirection, out Vector3 maxDirection, out float length) {
			origin = Vector3.zero;
			minDirection = Vector3.right;
			maxDirection = Vector3.right;
			length = 0f;

			Transform target = ConstrainedTransform;
			if (target == null || !useRotationLimits)
				return false;

			Vector3 localAxis = GetLocalBoneAxis(target);
			Quaternion setupWorldRotation = target.parent != null
				? target.parent.rotation * setupLocalRotation
				: setupLocalRotation;
			Vector3 setupDirection = setupWorldRotation * localAxis;
			if (setupDirection.sqrMagnitude <= PhysicsConstraintMath.Epsilon * PhysicsConstraintMath.Epsilon)
				return false;

			origin = target.position;
			length = GetEffectiveLength(target);
			minDirection = Quaternion.AngleAxis(minRotationLimit, Vector3.forward) * setupDirection.normalized;
			maxDirection = Quaternion.AngleAxis(maxRotationLimit, Vector3.forward) * setupDirection.normalized;
			return true;
		}

		private void ApplyExternalInputPose (Transform target, bool initializeFromSetupPose) {
			if (!hasLastSimulatedLocalPose) {
				if (initializeFromSetupPose) {
					CacheSetupPoseAsExternalInput();
					target.localPosition = externalInputLocalPosition;
					target.localRotation = externalInputLocalRotation;
					target.localScale    = externalInputLocalScale;
					return;
				}

				CacheExternalInputPose(target);
				return;
			}

			if (HasExternalPoseChange(target)) {
				CacheExternalInputPose(target);
				return;
			}

			if (!hasExternalInputPose) {
				if (initializeFromSetupPose) {
					CacheSetupPoseAsExternalInput();
					target.localPosition = externalInputLocalPosition;
					target.localRotation = externalInputLocalRotation;
					target.localScale = externalInputLocalScale;
					return;
				}

				CacheExternalInputPose(target);
				return;
			}

			target.localPosition = externalInputLocalPosition;
			target.localRotation = externalInputLocalRotation;
			target.localScale    = externalInputLocalScale;
		}

		private void CacheSetupPoseAsExternalInput () {
			externalInputLocalPosition = setupLocalPosition;
			externalInputLocalRotation = setupLocalRotation;
			externalInputLocalScale    = setupLocalScale;
			hasExternalInputPose       = true;
		}

		private void CacheExternalInputPose (Transform target) {
			externalInputLocalPosition = target.localPosition;
			externalInputLocalRotation = target.localRotation;
			externalInputLocalScale    = target.localScale;
			hasExternalInputPose       = true;
		}

		private bool HasExternalPoseChange (Transform target) {
			float epsSqr = PhysicsConstraintMath.ExternalPoseLinearEpsilon * PhysicsConstraintMath.ExternalPoseLinearEpsilon;
			if ((target.localPosition - lastSimulatedLocalPosition).sqrMagnitude > epsSqr) return true;
			if ((target.localScale - lastSimulatedLocalScale).sqrMagnitude > epsSqr)       return true;
			if (Quaternion.Angle(target.localRotation, lastSimulatedLocalRotation) > PhysicsConstraintMath.ExternalPoseAngularEpsilonDeg) return true;
			return false;
		}

		private Vector2 SmoothInputDelta (Vector2 rawDelta, ref Vector2 smoothedDelta, float deltaTime) {
			if (inputVelocitySmoothing <= PhysicsConstraintMath.Epsilon) {
				smoothedDelta = rawDelta;
				return rawDelta;
			}

			float alpha = 1f - Mathf.Exp(-Mathf.Max(0f, deltaTime) / inputVelocitySmoothing);
			smoothedDelta = Vector2.LerpUnclamped(smoothedDelta, rawDelta, alpha);
			return smoothedDelta;
		}

		private Vector3 SmoothInputDelta (Vector3 rawDelta, ref Vector3 smoothedDelta, float deltaTime) {
			if (inputVelocitySmoothing <= PhysicsConstraintMath.Epsilon) {
				smoothedDelta = rawDelta;
				return rawDelta;
			}

			float alpha = 1f - Mathf.Exp(-Mathf.Max(0f, deltaTime) / inputVelocitySmoothing);
			smoothedDelta = Vector3.LerpUnclamped(smoothedDelta, rawDelta, alpha);
			return smoothedDelta;
		}
	}
}
