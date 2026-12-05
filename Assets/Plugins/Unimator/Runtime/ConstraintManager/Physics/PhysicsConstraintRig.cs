using System;
using System.Collections.Generic;
using UnityEngine;

#if UNITY_EDITOR
using UnityEditor;
#endif

namespace S2U.Physics {
	[ExecuteAlways]
	[DisallowMultipleComponent]
	[AddComponentMenu("Unimator/Physics/Physics Constraint Rig")]
	public sealed class PhysicsConstraintRig : MonoBehaviour {
		private const float MaxEditorDeltaTime = 0.1f;

		[SerializeField, Tooltip("How constraints are processed this frame")]
		private PhysicsConstraintMode simulationMode = PhysicsConstraintMode.Update;
		[SerializeField, Tooltip("Unity callback used to tick simulation")]
		private PhysicsConstraintUpdateTiming updateTiming = PhysicsConstraintUpdateTiming.Update;
		[SerializeField, Tooltip("Use unscaled time during Play Mode")]
		private bool unscaledTime;
		[SerializeField, Tooltip("Global simulation speed multiplier")]
		private float timeScale = 1f;
		[SerializeField, Tooltip("Global scale used by wind and gravity terms")]
		private float referenceScale = 1f;
		[SerializeField, Tooltip("Run simulation in Edit Mode without entering Play")]
		private bool simulateInEditMode = true;
		[SerializeField, Tooltip("Keep constraint list synced with child hierarchy")]
		private bool autoCollectFromChildren = true;
		[SerializeField, Tooltip("Include inactive child objects when scanning hierarchy")]
		private bool includeInactiveChildren;
		[SerializeField, Tooltip("Feed root movement into simulation, usually off for normal child chains")]
		private bool applyTransformMovementToPhysics;
		[SerializeField, Tooltip("How much root translation is injected into physics")]
		private Vector2 physicsPositionInheritanceFactor = Vector2.one;
		[SerializeField, Tooltip("How much root rotation is injected into physics")]
		private float physicsRotationInheritanceFactor = 1f;
		[SerializeField, Tooltip("Reference transform used to measure root motion delta")]
		private Transform physicsMovementRelativeTo;
		[SerializeField, Tooltip("Ordered list of constraints controlled by this rig")]
		private List<PhysicsConstraint> constraints = new List<PhysicsConstraint>();
		[SerializeField, HideInInspector, Tooltip("Set by UnimatorPhysicsRigConstraint to disable internal Update callbacks")]
		private bool externalDriverActive;

		private readonly Comparison<PhysicsConstraint> constraintComparison = CompareConstraints;
		private float simulationTime;
		private Vector3 lastPosition;
		private float lastRotation;
		private Quaternion lastRotation3D = Quaternion.identity;

#if UNITY_EDITOR
		private double lastEditorTime;
#endif

		public PhysicsConstraintMode SimulationMode {
			get { return simulationMode; }
			set { simulationMode = value; }
		}

		public PhysicsConstraintUpdateTiming UpdateTiming {
			get { return updateTiming; }
			set { updateTiming = value; }
		}

		public float TimeScale {
			get { return timeScale; }
			set { timeScale = Mathf.Max(0f, value); }
		}

		public bool UnscaledTime {
			get { return unscaledTime; }
			set { unscaledTime = value; }
		}

		public bool SimulateInEditMode {
			get { return simulateInEditMode; }
			set { simulateInEditMode = value; }
		}

		public bool ExternalDriverActive {
			get { return externalDriverActive; }
			set {
				externalDriverActive = value;
#if UNITY_EDITOR
				lastEditorTime = EditorApplication.timeSinceStartup;
#endif
			}
		}

		public IReadOnlyList<PhysicsConstraint> Constraints {
			get { return constraints; }
		}

		private void Reset () {
			RebuildConstraintList();
			ResetTrackingState();
		}

		private void OnEnable () {
			// Keep internal callbacks disabled when an Unimator driver is present,
			// even if driver Active/Weight is 0 (the driver still owns evaluation)
			UnimatorPhysicsRigConstraint driver = GetComponent<UnimatorPhysicsRigConstraint>();
			externalDriverActive = driver != null && driver.KeepRigDrivenExternally;
			if (autoCollectFromChildren) RebuildConstraintList();
			SortConstraints();
			ResetSimulation();

#if UNITY_EDITOR
			lastEditorTime = EditorApplication.timeSinceStartup;
			EditorApplication.update -= EditorUpdate;
			EditorApplication.update += EditorUpdate;
#endif
		}

		private void OnDisable () {
#if UNITY_EDITOR
			EditorApplication.update -= EditorUpdate;
#endif
		}

		private void OnValidate () {
			timeScale      = Mathf.Max(0f, timeScale);
			referenceScale = Mathf.Max(0.00001f, referenceScale);
			CleanupConstraintList();
			SortConstraints();
		}

		private void Update () {
			if (externalDriverActive) return;
			if (!Application.isPlaying) return;
			if (updateTiming != PhysicsConstraintUpdateTiming.Update) return;
			Tick(GetDeltaTime(), true, false);
		}

		private void FixedUpdate () {
			if (externalDriverActive) return;
			if (!Application.isPlaying) return;
			if (updateTiming != PhysicsConstraintUpdateTiming.FixedUpdate) return;
			Tick(Time.fixedDeltaTime, true, false);
		}

		private void LateUpdate () {
			if (externalDriverActive) return;
			if (!Application.isPlaying) return;
			if (updateTiming != PhysicsConstraintUpdateTiming.LateUpdate) return;
			Tick(GetDeltaTime(), true, false);
		}

#if UNITY_EDITOR
		private void EditorUpdate () {
			if (externalDriverActive) return;
			if (Application.isPlaying) return;
			if (!simulateInEditMode) return;
			if (updateTiming == PhysicsConstraintUpdateTiming.Manual) return;
			if (!isActiveAndEnabled) return;
			if (this == null || gameObject == null) return;
			if (!gameObject.activeInHierarchy) return;

			double now = EditorApplication.timeSinceStartup;
			float deltaTime = (float)(now - lastEditorTime);
			lastEditorTime  = now;
			if (deltaTime < 0f) deltaTime = 0f;
			if (deltaTime > MaxEditorDeltaTime) {
				ResetSimulation();
				return;
			}

			if (Tick(deltaTime, false, false)) {
				EditorApplication.QueuePlayerLoopUpdate();
				SceneView.RepaintAll();
			}
		}
#endif

		public void ManualTick (float deltaTime, float weightMultiplier = 1f) {
			Tick(deltaTime, Application.isPlaying, true, weightMultiplier);
		}

		public void ResetSimulation () {
			simulationTime = 0f;
			ResetTrackingState();
			for (int i = 0; i < constraints.Count; i++) {
				PhysicsConstraint constraint = constraints[i];
				if (constraint == null) continue;
				constraint.ResetSimulation(simulationTime);
			}
		}

		public void CaptureSetupPose () {
			for (int i = 0; i < constraints.Count; i++) {
				PhysicsConstraint constraint = constraints[i];
				if (constraint == null) continue;
				constraint.CaptureSetupPose();
			}
		}

		public void RestoreSetupPose (bool resetSimulation = true) {
			for (int i = 0; i < constraints.Count; i++) {
				PhysicsConstraint constraint = constraints[i];
				if (constraint == null) continue;
				constraint.RestoreSetupPose(resetSimulation);
			}
			if (resetSimulation) ResetSimulation();
		}

		public void RebuildConstraintList () {
			constraints.Clear();
			PhysicsConstraint[] found = GetComponentsInChildren<PhysicsConstraint>(includeInactiveChildren);
			for (int i = 0; i < found.Length; i++) {
				PhysicsConstraint constraint = found[i];
				if (constraint == null) continue;
				constraints.Add(constraint);
			}
			SortConstraints();
		}

		public void SortConstraints () {
			CleanupConstraintList();
			constraints.Sort(constraintComparison);
		}

		public void AddConstraint (PhysicsConstraint constraint) {
			if (constraint == null) return;
			if (constraints.Contains(constraint)) return;
			constraints.Add(constraint);
			SortConstraints();
		}

		public void RemoveConstraint (PhysicsConstraint constraint) {
			if (constraint == null) return;
			constraints.Remove(constraint);
		}

		private bool Tick (float deltaTime, bool isPlayMode, bool force, float weightMultiplier = 1f) {
			if (!force && updateTiming == PhysicsConstraintUpdateTiming.Manual) return false;
			if (!isPlayMode && !simulateInEditMode) return false;

			if (autoCollectFromChildren && ConstraintsNeedRefresh()) {
				RebuildConstraintList();
			}

			CleanupConstraintList();
			if (constraints.Count == 0) return false;

			PhysicsConstraintMode frameMode = simulationMode;
			if (frameMode == PhysicsConstraintMode.None) {
				ResetTrackingState();
				return false;
			}

			float scaledDelta = Mathf.Max(0f, deltaTime) * timeScale;
			simulationTime += scaledDelta;
			if (applyTransformMovementToPhysics) ApplyTransformMovement();

			Vector2 rootScaleAbs = new Vector2(Mathf.Abs(transform.lossyScale.x), Mathf.Abs(transform.lossyScale.y));
			float mixWeight      = Mathf.Clamp01(weightMultiplier);
			bool changed = false;
			for (int i = 0; i < constraints.Count; i++) {
				PhysicsConstraint constraint = constraints[i];
				if (constraint == null) continue;
				Transform target = constraint.ConstrainedTransform;
				Vector3 beforePosition = target != null ? target.localPosition : Vector3.zero;
				Quaternion beforeRotation = target != null ? target.localRotation : Quaternion.identity;
				Vector3 beforeScale = target != null ? target.localScale : Vector3.one;
				constraint.ApplyInputPoseForFrame();
				constraint.Simulate(frameMode, simulationTime, referenceScale, rootScaleAbs, mixWeight);
				constraint.RecordPostSimulationPose();
				if (target != null && HasTransformChanged(target, beforePosition, beforeRotation, beforeScale))
					changed = true;
			}

			if (simulationMode == PhysicsConstraintMode.Reset) {
				simulationMode = PhysicsConstraintMode.Update;
			}

			return changed;
		}

		private static bool HasTransformChanged (Transform target, Vector3 localPosition, Quaternion localRotation, Vector3 localScale) {
			float epsSqr = PhysicsConstraintMath.Epsilon * PhysicsConstraintMath.Epsilon;
			if ((target.localPosition - localPosition).sqrMagnitude > epsSqr) return true;
			if ((target.localScale - localScale).sqrMagnitude > epsSqr) return true;
			if (Quaternion.Angle(target.localRotation, localRotation) > 0.01f) return true;
			return false;
		}

		private void ApplyTransformMovement () {
			bool hasEligibleConstraints = false;
			for (int i = 0; i < constraints.Count; i++) {
				PhysicsConstraint candidate = constraints[i];
				if (ShouldApplyAdditionalTransformMovement(candidate)) {
					hasEligibleConstraints = true;
					break;
				}
			}

			if (!hasEligibleConstraints) {
				lastPosition = GetPhysicsTransformPosition();
				lastRotation = GetPhysicsTransformRotation();
				lastRotation3D = GetPhysicsTransformRotation3D();
				return;
			}

			if (physicsPositionInheritanceFactor != Vector2.zero) {
				Vector3 position = GetPhysicsTransformPosition();
				Vector3 positionDelta = position - lastPosition;
				positionDelta = transform.InverseTransformVector(positionDelta);
				if (physicsMovementRelativeTo != null) {
					positionDelta = physicsMovementRelativeTo.TransformVector(positionDelta);
				}

				float translatedX = positionDelta.x * physicsPositionInheritanceFactor.x;
				float translatedY = positionDelta.y * physicsPositionInheritanceFactor.y;
				for (int i = 0; i < constraints.Count; i++) {
					PhysicsConstraint constraint = constraints[i];
					if (constraint == null) continue;
					if (!ShouldApplyAdditionalTransformMovement(constraint)) continue;
					constraint.Translate(translatedX, translatedY);
				}
				lastPosition = position;
			}

			if (Mathf.Abs(physicsRotationInheritanceFactor) > 0.00001f) {
				float rotation = GetPhysicsTransformRotation();
				float delta    = Mathf.DeltaAngle(lastRotation, rotation);
				float translatedRotation = physicsRotationInheritanceFactor * delta;
				Quaternion rotation3D = GetPhysicsTransformRotation3D();
				Quaternion delta3D = rotation3D * Quaternion.Inverse(lastRotation3D);
				delta3D.ToAngleAxis(out float deltaAngle3D, out Vector3 deltaAxis3D);
				if (deltaAngle3D > 180f) deltaAngle3D -= 360f;
				Vector3 worldDeltaAxis3D = ToWorldRotationAxis(deltaAxis3D);

				for (int i = 0; i < constraints.Count; i++) {
					PhysicsConstraint constraint = constraints[i];
					if (constraint == null) continue;
					if (!ShouldApplyAdditionalTransformMovement(constraint)) continue;
					if (constraint.Use2DPhysics) {
						constraint.Rotate(0f, 0f, translatedRotation);
						continue;
					}

					float translatedRotation3D = physicsRotationInheritanceFactor * deltaAngle3D;
					constraint.Rotate(Vector3.zero, worldDeltaAxis3D, translatedRotation3D);
				}
				lastRotation = rotation;
				lastRotation3D = rotation3D;
			}
		}

		private bool ShouldApplyAdditionalTransformMovement (PhysicsConstraint constraint) {
			if (constraint == null) return false;
			Transform target = constraint.ConstrainedTransform;
			if (target == null) return false;
			// Unity parent/child rigs movement is already part of world transform (- spine matrix abcd)
			// Applying extra translation/rotation compensation causes double-accounting
			if (target == transform || target.IsChildOf(transform)) return false;
			return true;
		}

		private Vector3 GetPhysicsTransformPosition () {
			if (physicsMovementRelativeTo == null) {
				return transform.position;
			}

			if (physicsMovementRelativeTo == transform.parent) {
				return transform.localPosition;
			}

			return physicsMovementRelativeTo.InverseTransformPoint(transform.position);
		}

		private float GetPhysicsTransformRotation () {
			if (physicsMovementRelativeTo == null) {
				return transform.rotation.eulerAngles.z;
			}

			if (physicsMovementRelativeTo == transform.parent) {
				return transform.localRotation.eulerAngles.z;
			}

			Quaternion relative = Quaternion.Inverse(physicsMovementRelativeTo.rotation) * transform.rotation;
			return relative.eulerAngles.z;
		}

		private Quaternion GetPhysicsTransformRotation3D () {
			if (physicsMovementRelativeTo == null) {
				return transform.rotation;
			}

			if (physicsMovementRelativeTo == transform.parent) {
				return transform.localRotation;
			}

			return Quaternion.Inverse(physicsMovementRelativeTo.rotation) * transform.rotation;
		}

		private Vector3 ToWorldRotationAxis (Vector3 axis) {
			if (axis.sqrMagnitude <= 0.0000001f) return Vector3.forward;

			if (physicsMovementRelativeTo == null)
				return axis.normalized;

			if (physicsMovementRelativeTo == transform.parent) {
				Transform parent = transform.parent;
				if (parent == null) return axis.normalized;
				return parent.TransformDirection(axis).normalized;
			}

			return physicsMovementRelativeTo.TransformDirection(axis).normalized;
		}

		private void ResetTrackingState () {
			lastPosition = GetPhysicsTransformPosition();
			lastRotation = GetPhysicsTransformRotation();
			lastRotation3D = GetPhysicsTransformRotation3D();
		}

		private float GetDeltaTime () {
			if (unscaledTime) return Time.unscaledDeltaTime;
			return Time.deltaTime;
		}

		private bool ConstraintsNeedRefresh () {
			bool hasExternalConstraint = false;
			for (int i = 0; i < constraints.Count; i++) {
				PhysicsConstraint constraint = constraints[i];
				if (constraint == null) continue;
				if (constraint.transform != transform && !constraint.transform.IsChildOf(transform)) {
					hasExternalConstraint = true;
					break;
				}
			}

			// A rig can drive a manually assembled list of bones that are not its children.
			// Rebuilding from this rig's hierarchy would discard that list.
			if (hasExternalConstraint) return false;
			if (!autoCollectFromChildren) return false;
			int childConstraintCount = GetComponentsInChildren<PhysicsConstraint>(includeInactiveChildren).Length;
			return childConstraintCount != constraints.Count;
		}

		private void CleanupConstraintList () {
			for (int i = constraints.Count - 1; i >= 0; i--) {
				PhysicsConstraint constraint = constraints[i];
				if (constraint == null) constraints.RemoveAt(i);
			}
		}

		private static int CompareConstraints (PhysicsConstraint left, PhysicsConstraint right) {
			if (ReferenceEquals(left, right)) return 0;
			if (left == null) return 1;
			if (right == null) return -1;

			int orderCompare = left.Order.CompareTo(right.Order);
			if (orderCompare != 0) return orderCompare;

			string leftPath = GetHierarchyPath(left.transform);
			string rightPath = GetHierarchyPath(right.transform);
			return string.CompareOrdinal(leftPath, rightPath);
		}

	private static string GetHierarchyPath (Transform target) {
		if (target == null) return string.Empty;
		string path = target.name;
		Transform current = target.parent;
		while (current != null) {
			path = current.name + "/" + path;
			current = current.parent;
		}
		return path;
	}
	}

}
