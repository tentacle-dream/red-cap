using System;
using System.Collections.Generic;
using UnityEngine;

namespace Unimator.ConstraintManaher
{
    /// <summary>
    /// Shared staged evaluation pipeline for constraints under one root.
    /// </summary>
#if UNITY_6000_5_OR_NEWER
    // Subscribers own their lifetime and may remain active across Play mode transitions
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    public static class UnimatorSolverPipeline
    {
        public static event Action<Transform> OnPreRead;
        public static event Action<Transform> OnPreSolve;
        public static event Action<Transform, int, int> OnPreIteration;
        public static event Action<Transform, int, int> OnPostIteration;
        public static event Action<Transform> OnPostSolve;

        internal static void Evaluate(Transform root, List<UnimatorConstraint> constraints, List<float> weights)
        {
            if (root == null || constraints == null || weights == null)
                return;

            int count = constraints.Count;
            if (count == 0 || weights.Count != count)
                return;

            OnPreRead?.Invoke(root);
            for (int i = 0; i < count; i++)
            {
                var constraint = constraints[i];
                if (constraint == null)
                    continue;
                constraint.OnPipelineReadPose(weights[i]);
            }

            OnPreSolve?.Invoke(root);
            for (int i = 0; i < count; i++)
            {
                var constraint = constraints[i];
                if (constraint == null)
                    continue;
                constraint.OnPipelinePreSolve(weights[i]);
            }

            int maxIterations = 1;
            int[] iterationBudgets = new int[count];
            for (int i = 0; i < count; i++)
            {
                var constraint = constraints[i];
                if (constraint == null)
                    continue;
                int budget = Mathf.Max(1, constraint.GetPipelineIterations());
                iterationBudgets[i] = budget;
                maxIterations = Mathf.Max(maxIterations, budget);
            }

            for (int iteration = 0; iteration < maxIterations; iteration++)
            {
                OnPreIteration?.Invoke(root, iteration, maxIterations);

                for (int i = 0; i < count; i++)
                {
                    var constraint = constraints[i];
                    if (constraint == null)
                        continue;
                    if (iterationBudgets[i] <= 0)
                        continue;
                    constraint.OnPipelineSolve(weights[i], iteration, maxIterations);
                }

                OnPostIteration?.Invoke(root, iteration, maxIterations);
            }

            for (int i = 0; i < count; i++)
            {
                var constraint = constraints[i];
                if (constraint == null)
                    continue;
                constraint.OnPipelinePostSolve(weights[i]);
            }

            OnPostSolve?.Invoke(root);

            for (int i = 0; i < count; i++)
            {
                var constraint = constraints[i];
                if (constraint == null)
                    continue;
                constraint.OnPipelineWritePose(weights[i]);
            }
        }
    }
}
