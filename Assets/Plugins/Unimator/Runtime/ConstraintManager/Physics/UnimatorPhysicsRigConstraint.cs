using System;
using Unimator.ConstraintManaher;
using UnityEngine;

#if UNITY_EDITOR
using UnityEditor;
#endif

namespace S2U.Physics {
	[ExecuteAlways]
	[DisallowMultipleComponent]
	[AddComponentMenu("Unimator/Constraints/Physics Rig")]
	public sealed class UnimatorPhysicsRigConstraint : UnimatorConstraint, IUnimatorConstraintSnap {
		[SerializeField] private PhysicsConstraintRig rig;
		[SerializeField] private bool autoAssignRig = true;
		[SerializeField] private bool applyConstraintWeightToRigMix = true;
		[SerializeField] private bool keepRigDrivenExternally = true;

#if UNITY_EDITOR
		[NonSerialized] private double lastEditorTickTime;
#endif

		public PhysicsConstraintRig Rig {
			get { return rig; }
			set {
				if (rig == value) return;
				ToggleRigExternalDriver(false);
				rig = value;
				ToggleRigExternalDriver(true);
			}
		}

		public bool AutoAssignRig {
			get { return autoAssignRig; }
			set { autoAssignRig = value; }
		}

		public bool ApplyConstraintWeightToRigMix {
			get { return applyConstraintWeightToRigMix; }
			set { applyConstraintWeightToRigMix = value; }
		}

		public bool KeepRigDrivenExternally {
			get { return keepRigDrivenExternally; }
			set {
				if (keepRigDrivenExternally == value) return;
				keepRigDrivenExternally = value;
				ToggleRigExternalDriver(value);
			}
		}

		private void OnEnable () {
			if (autoAssignRig && rig == null) TryAutoAssignRig();
			ToggleRigExternalDriver(true);
			ResetEditorTickClock();
#if UNITY_EDITOR
			EditorApplication.update -= EditorForceRealtimeUpdate;
			EditorApplication.update += EditorForceRealtimeUpdate;
#endif
		}

		private void OnDisable () {
			ToggleRigExternalDriver(false);
#if UNITY_EDITOR
			EditorApplication.update -= EditorForceRealtimeUpdate;
#endif
		}

		private void OnValidate () {
			if (autoAssignRig && rig == null) TryAutoAssignRig();
			if (keepRigDrivenExternally) ToggleRigExternalDriver(true);
		}

		public void Snap () {
			if (rig == null) return;
			rig.CaptureSetupPose();
			rig.ResetSimulation();
		}

		public void ResetToSetupPose () {
			if (rig == null) return;
			rig.RestoreSetupPose(true);
			ResetEditorTickClock();
		}

		protected override void Update () {
			if (Application.isPlaying) {
				base.Update();
			}
		}

		protected override void OnEvaluate (float weight) {
			EvaluateRigAtWeight(weight);
		}

		private void EvaluateRigAtWeight (float weight) {
			if (autoAssignRig && rig == null) TryAutoAssignRig();
			if (rig == null || !rig.isActiveAndEnabled) return;
			if (!Application.isPlaying && !rig.SimulateInEditMode) return;

			if (keepRigDrivenExternally) rig.ExternalDriverActive = true;

			if (rig.Constraints == null || rig.Constraints.Count == 0)
				rig.RebuildConstraintList();
			if (rig.Constraints == null || rig.Constraints.Count == 0) return;

			float deltaTime = ResolveDeltaTime();
			if (deltaTime <= 0f)
				deltaTime = 1f / 120f;

			float mixWeight = applyConstraintWeightToRigMix ? Mathf.Clamp01(weight) : 1f;
			rig.ManualTick(deltaTime, mixWeight);
		}

		private void TryAutoAssignRig () {
			PhysicsConstraintRig current = GetComponent<PhysicsConstraintRig>();
			if (current == null) current = GetComponentInChildren<PhysicsConstraintRig>(true);
			if (current != null) rig = current;
		}

		private void ToggleRigExternalDriver (bool enabled) {
			if (!keepRigDrivenExternally || rig == null) return;
			rig.ExternalDriverActive = enabled;
		}

		private float ResolveDeltaTime () {
			if (Application.isPlaying)
				return rig != null && rig.UnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;

#if UNITY_EDITOR
			double now = EditorApplication.timeSinceStartup;
			float delta = 0f;
			if (lastEditorTickTime > 0d)
				delta = (float)(now - lastEditorTickTime);
			lastEditorTickTime = now;

			if (delta < 0f) delta = 0f;
			if (delta > 0.1f) delta = 0.1f;
			return delta;
#else
			return 0f;
#endif
		}

		private void ResetEditorTickClock () {
#if UNITY_EDITOR
			lastEditorTickTime = EditorApplication.timeSinceStartup;
#endif
		}

#if UNITY_EDITOR
		private void EditorForceRealtimeUpdate () {
			if (Application.isPlaying) return;
			if (!isActiveAndEnabled) return;
			if (!Active || !UpdateInEditMode || Mathf.Clamp01(Weight) <= 0f) return;
			if (autoAssignRig && rig == null) TryAutoAssignRig();
			if (rig == null || !rig.isActiveAndEnabled || !rig.SimulateInEditMode) return;

			// Physics needs a continuous editor tick both in and out of AnimationMode.
			// The generic ExecuteAlways Update path is not reliable enough for realtime simulation.
			EvaluateRigAtWeight(Weight);

			EditorApplication.QueuePlayerLoopUpdate();
			SceneView.RepaintAll();
		}
#endif
	}
}
