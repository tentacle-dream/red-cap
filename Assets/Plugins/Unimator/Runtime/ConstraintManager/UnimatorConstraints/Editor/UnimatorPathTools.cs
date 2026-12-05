#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

namespace Unimator.ConstraintManaher.Editor
{
    public static class UnimatorPathTools
    {
        public static UnimatorBezierPath CreatePath()
        {
            var go = new GameObject("UnimatorBezierPath");
            Undo.RegisterCreatedObjectUndo(go, "Create Bezier Path");
            var path = go.AddComponent<UnimatorBezierPath>();
            path.ResetToDefault();

            if (Selection.activeTransform != null)
            {
                go.transform.position = Selection.activeTransform.position;
                go.transform.rotation = Selection.activeTransform.rotation;
            }

            Selection.activeGameObject = go;
            return path;
        }

        public static void AddConstraintToSelection()
        {
            var selected = Selection.activeTransform;
            if (selected == null)
            {
                EditorUtility.DisplayDialog("Unimator Path", "Select a target object first", "OK");
                return;
            }

#if UNITY_6000_5_OR_NEWER
            var paths = Object.FindObjectsByType<UnimatorBezierPath>();
#else
            var paths = Object.FindObjectsByType<UnimatorBezierPath>(FindObjectsSortMode.None);
#endif
            if (paths == null || paths.Length == 0)
            {
                EditorUtility.DisplayDialog("Unimator Path", "No UnimatorBezierPath found in the scene", "OK");
                return;
            }

            UnimatorBezierPath path = paths.Length == 1 ? paths[0] : null;
            if (path == null)
            {
                path = paths[0];
                EditorGUIUtility.PingObject(path);
                EditorUtility.DisplayDialog("Unimator Path", "Multiple paths found, assigned the first one (pinged)", "OK");
            }

            var constraint = Undo.AddComponent<UnimatorPathConstraint>(selected.gameObject);
            constraint.Path = path;
            constraint.Target = selected;
            EditorUtility.SetDirty(constraint);
        }

        public static void SelectFirstPath()
        {
#if UNITY_6000_5_OR_NEWER
            var paths = Object.FindObjectsByType<UnimatorBezierPath>();
#else
            var paths = Object.FindObjectsByType<UnimatorBezierPath>(FindObjectsSortMode.None);
#endif
            if (paths == null || paths.Length == 0)
                return;
            Selection.activeObject = paths[0];
        }
    }
}
#endif
