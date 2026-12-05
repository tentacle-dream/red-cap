#if UNITY_EDITOR
using System.Globalization;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Unimator.ConstraintManaher.Editor
{
    internal static class UnimatorBezierPathGizmoVisibility
    {
        internal static bool IsSceneGizmosEnabled(SceneView sceneView = null)
        {
            if (sceneView != null)
                return sceneView.drawGizmos;

            SceneView drawingView = SceneView.currentDrawingSceneView;
            if (drawingView != null)
                return drawingView.drawGizmos;

            SceneView activeView = SceneView.lastActiveSceneView;
            if (activeView != null)
                return activeView.drawGizmos;

            return true;
        }
    }

    [CustomEditor(typeof(UnimatorBezierPath))]
#if UNITY_6000_5_OR_NEWER
    // Knot selection is editor state that persists across Play mode transitions
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    internal sealed class UnimatorBezierPathEditor : UnityEditor.Editor
    {
        private static int _selectedKnotIndex = -1;
        private const float SmoothTangentDashSize = 4f;

        private readonly struct CurveHitInfo
        {
            public readonly int SegmentIndex;
            public readonly float T;
            public readonly Vector3 WorldPosition;

            public CurveHitInfo(int segmentIndex, float t, Vector3 worldPosition)
            {
                SegmentIndex = segmentIndex;
                T = t;
                WorldPosition = worldPosition;
            }
        }

        public override void OnInspectorGUI()
        {
            var path = (UnimatorBezierPath)target;
            if (path == null)
                return;

            if (path.UseControlObjects)
                path.SyncKnotsFromControls();

            EditorGUILayout.LabelField("Bezier Path", EditorStyles.boldLabel);

            EditorGUI.BeginChangeCheck();
            bool closed = EditorGUILayout.Toggle("Closed", path.Closed);
            bool useControlObjects = EditorGUILayout.Toggle("Use Control Objects", path.UseControlObjects);
            int lut = EditorGUILayout.IntSlider("LUT Resolution", path.SegmentLutResolution, 8, 64);
            bool drawGizmo = EditorGUILayout.Toggle("Draw Gizmo", path.DrawGizmo);
            float gizmoSize = EditorGUILayout.Slider("Gizmo Size", path.GizmoSize, 0.005f, 0.5f);
            Color gizmoColor = EditorGUILayout.ColorField("Gizmo Color", path.GizmoColor);
            float knotHandleSize = EditorGUILayout.Slider("Knot Handle Size", path.KnotHandleSize, 0.02f, 0.30f);
            bool showTangentHandles = EditorGUILayout.Toggle("Show Tangent Handles", path.ShowTangentHandles);
            float tangentHandleSize = EditorGUILayout.Slider("Tangent Handle Size", path.TangentHandleSize, 0.02f, 0.40f);
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(path, "Edit Path Settings");
                path.Closed = closed;
                path.UseControlObjects = useControlObjects;
                path.SegmentLutResolution = lut;
                path.DrawGizmo = drawGizmo;
                path.GizmoSize = gizmoSize;
                path.GizmoColor = gizmoColor;
                path.KnotHandleSize = knotHandleSize;
                path.ShowTangentHandles = showTangentHandles;
                path.TangentHandleSize = tangentHandleSize;

                if (path.UseControlObjects)
                {
                    path.EnsureControlObjects();
                    path.SyncControlsFromKnots();
                }

                path.MarkDirty();
                EditorUtility.SetDirty(path);
            }

            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField($"Knots: {path.Knots.Count}", EditorStyles.miniLabel);
            EditorGUILayout.LabelField($"Length: {path.Length:0.###}", EditorStyles.miniLabel);

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Add Knot"))
                    AddKnot(path);

                if (GUILayout.Button("Reset"))
                {
                    Undo.RecordObject(path, "Reset Path");
                    path.ResetToDefault();
                    if (path.UseControlObjects)
                    {
                        path.EnsureControlObjects(forceRebuild: true);
                        path.SyncControlsFromKnots();
                    }
                    EditorUtility.SetDirty(path);
                }
            }

            if (path.UseControlObjects)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.FlexibleSpace();
                    if (GUILayout.Button("Rebuild Path Points", GUILayout.Width(190f)))
                    {
                        Undo.RecordObject(path, "Rebuild Path Controls");
                        path.EnsureControlObjects(forceRebuild: true);
                        path.SyncControlsFromKnots();
                        path.MarkDirty();
                        EditorUtility.SetDirty(path);
                    }
                }
            }

            EditorGUILayout.Space(8);
            DrawKnotsList(path);
        }

        private static void AddKnot(UnimatorBezierPath path)
        {
            Undo.RecordObject(path, "Add Knot");
            var knots = path.Knots;
            if (knots.Count == 0)
            {
                path.ResetToDefault();
                if (path.UseControlObjects)
                {
                    path.EnsureControlObjects(forceRebuild: true);
                    path.SyncControlsFromKnots();
                }
                EditorUtility.SetDirty(path);
                return;
            }

            var last = knots[knots.Count - 1];
            var added = new UnimatorBezierPath.Knot
            {
                Position = last.Position + new Vector3(0.5f, 0f, 0f),
                TangentIn = new Vector3(-0.25f, 0f, 0f),
                TangentOut = new Vector3(0.25f, 0f, 0f),
                Mode = UnimatorBezierPath.TangentMode.Linked,
            };
            knots.Add(added);
            _selectedKnotIndex = knots.Count - 1;

            if (path.UseControlObjects)
            {
                path.EnsureControlObjects(forceRebuild: true);
                path.SyncControlsFromKnots();
                SelectPointByIndex(path, _selectedKnotIndex);
            }

            path.MarkDirty();
            EditorUtility.SetDirty(path);
            SceneView.RepaintAll();
        }

        private static void DrawKnotsList(UnimatorBezierPath path)
        {
            var knots = path.Knots;
            if (knots == null)
                return;

            EditorGUILayout.LabelField("Knots", EditorStyles.boldLabel);

            for (int i = 0; i < knots.Count; i++)
            {
                var k = knots[i];

                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        EditorGUILayout.LabelField($"Knot {i}", EditorStyles.boldLabel);
                        GUILayout.FlexibleSpace();

                        using (new EditorGUI.DisabledScope(knots.Count <= 2))
                        {
                            if (GUILayout.Button("Delete", GUILayout.Width(70f)))
                            {
                                Undo.RecordObject(path, "Delete Knot");
                                knots.RemoveAt(i);
                                _selectedKnotIndex = Mathf.Clamp(_selectedKnotIndex, 0, knots.Count - 1);

                                if (path.UseControlObjects)
                                {
                                    path.EnsureControlObjects(forceRebuild: true);
                                    path.SyncControlsFromKnots();
                                }

                                path.MarkDirty();
                                EditorUtility.SetDirty(path);
                                GUIUtility.ExitGUI();
                            }
                        }
                    }

                    EditorGUI.BeginChangeCheck();
                    var mode = (UnimatorBezierPath.TangentMode)EditorGUILayout.EnumPopup("Tangents", k.Mode);
                    Vector3 pos = EditorGUILayout.Vector3Field("Position", k.Position);
                    Vector3 tanOut;
                    Vector3 tanIn;
                    using (new EditorGUI.DisabledScope(mode == UnimatorBezierPath.TangentMode.Smooth))
                    {
                        tanOut = EditorGUILayout.Vector3Field("Tangent Out", k.TangentOut);
                        tanIn = EditorGUILayout.Vector3Field("Tangent In", k.TangentIn);
                    }

                    if (mode == UnimatorBezierPath.TangentMode.Smooth)
                        EditorGUILayout.HelpBox("Smooth tangents are calculated automatically from neighboring knots.", MessageType.None);

                    if (EditorGUI.EndChangeCheck())
                    {
                        Undo.RecordObject(path, "Edit Knot");
                        k.Mode = mode;
                        k.Position = pos;
                        if (mode != UnimatorBezierPath.TangentMode.Smooth)
                        {
                            k.TangentOut = tanOut;
                            k.TangentIn = mode == UnimatorBezierPath.TangentMode.Linked ? -tanOut : tanIn;
                        }

                        knots[i] = k;

                        if (path.UseControlObjects)
                        {
                            path.EnsureControlObjects();
                            path.SyncControlsFromKnots();
                        }

                        path.MarkDirty();
                        EditorUtility.SetDirty(path);
                    }
                }
            }
        }

        private void OnSceneGUI()
        {
            if (!UnimatorBezierPathGizmoVisibility.IsSceneGizmosEnabled())
                return;

            var path = (UnimatorBezierPath)target;
            DrawSceneHandles(path);
        }

        internal static void DrawSceneHandles(UnimatorBezierPath path)
        {
            if (path == null)
                return;

            if (path.UseControlObjects)
            {
                path.EnsureControlObjects();
                path.SyncKnotsFromControls();
            }

            SyncSelectedKnotFromActiveSelection(path);
            HandleMouseEvents(path);
            DrawCurve(path);
            DrawKnotHandles(path);
        }

        private static void SyncSelectedKnotFromActiveSelection(UnimatorBezierPath path)
        {
            if (path == null || !path.UseControlObjects)
                return;

            Transform active = Selection.activeTransform;
            if (active == null)
                return;

            for (int i = 0; i < path.PointCount; i++)
            {
                if (!path.TryGetPoint(i, out UnimatorBezierPoint point) || point == null)
                    continue;

                if (active == point.transform)
                {
                    _selectedKnotIndex = i;
                    return;
                }
            }
        }

        private static void HandleMouseEvents(UnimatorBezierPath path)
        {
            var evt = Event.current;
            if (evt == null)
                return;

            int index = FindKnotUnderMouseGui(path, evt.mousePosition, radiusPx: 14f);
            if ((evt.type == EventType.MouseDown && evt.button == 1 && index >= 0) ||
                (evt.type == EventType.ContextClick && index >= 0))
            {
                _selectedKnotIndex = index;
                ShowKnotContextMenu(path, index);
                evt.Use();
                GUIUtility.ExitGUI();
            }

            if ((evt.type == EventType.MouseDown && evt.button == 1) || evt.type == EventType.ContextClick)
            {
                if (TryFindCurveUnderMouseGui(path, evt.mousePosition, radiusPx: 10f, out CurveHitInfo hit))
                {
                    ShowCurveContextMenu(path, hit);
                    evt.Use();
                    GUIUtility.ExitGUI();
                }
            }
        }

        private static int FindKnotUnderMouseGui(UnimatorBezierPath path, Vector2 mousePosition, float radiusPx)
        {
            var knots = path.Knots;
            if (knots == null || knots.Count == 0)
                return -1;

            float best = float.PositiveInfinity;
            int bestIndex = -1;

            for (int i = 0; i < knots.Count; i++)
            {
                Vector3 wp = GetKnotWorldPosition(path, i, knots[i]);
                Vector2 gui = HandleUtility.WorldToGUIPoint(wp);
                float d = Vector2.Distance(gui, mousePosition);
                if (d < best)
                {
                    best = d;
                    bestIndex = i;
                }
            }

            return best <= radiusPx ? bestIndex : -1;
        }

        private static void ShowKnotContextMenu(UnimatorBezierPath path, int knotIndex)
        {
            var menu = new GenericMenu();

            var knots = path.Knots;
            if (knots == null || knotIndex < 0 || knotIndex >= knots.Count)
                return;

            var current = knots[knotIndex];

            menu.AddItem(new GUIContent("Add Knot Before"), false, () =>
            {
                InsertKnot(path, knotIndex, before: true);
            });

            menu.AddItem(new GUIContent("Add Knot After"), false, () =>
            {
                InsertKnot(path, knotIndex, before: false);
            });

            if (knots.Count <= 2)
            {
                menu.AddDisabledItem(new GUIContent("Delete Knot"));
            }
            else
            {
                menu.AddItem(new GUIContent("Delete Knot"), false, () =>
                {
                    Undo.RecordObject(path, "Delete Knot");
                    knots.RemoveAt(knotIndex);
                    _selectedKnotIndex = Mathf.Clamp(knotIndex - 1, 0, knots.Count - 1);

                    if (path.UseControlObjects)
                    {
                        path.EnsureControlObjects(forceRebuild: true);
                        path.SyncControlsFromKnots();
                    }

                    path.MarkDirty();
                    EditorUtility.SetDirty(path);
                    SceneView.RepaintAll();
                });
            }

            menu.AddSeparator("");

            menu.AddItem(new GUIContent("Tangents/Broken"), current.Mode == UnimatorBezierPath.TangentMode.Broken, () =>
            {
                Undo.RecordObject(path, "Set Tangent Mode");
                current.Mode = UnimatorBezierPath.TangentMode.Broken;
                knots[knotIndex] = current;

                if (path.UseControlObjects)
                {
                    path.EnsureControlObjects();
                    path.SyncControlsFromKnots();
                }

                path.MarkDirty();
                EditorUtility.SetDirty(path);
                SceneView.RepaintAll();
            });

            menu.AddItem(new GUIContent("Tangents/Linked"), current.Mode == UnimatorBezierPath.TangentMode.Linked, () =>
            {
                Undo.RecordObject(path, "Set Tangent Mode");
                current.Mode = UnimatorBezierPath.TangentMode.Linked;
                current.TangentIn = -current.TangentOut;
                knots[knotIndex] = current;

                if (path.UseControlObjects)
                {
                    path.EnsureControlObjects();
                    path.SyncControlsFromKnots();
                }

                path.MarkDirty();
                EditorUtility.SetDirty(path);
                SceneView.RepaintAll();
            });

            menu.AddItem(new GUIContent("Tangents/Smooth"), current.Mode == UnimatorBezierPath.TangentMode.Smooth, () =>
            {
                Undo.RecordObject(path, "Set Tangent Mode");
                current.Mode = UnimatorBezierPath.TangentMode.Smooth;
                knots[knotIndex] = current;

                if (path.UseControlObjects)
                {
                    path.EnsureControlObjects();
                    path.SyncControlsFromKnots();
                }

                path.MarkDirty();
                EditorUtility.SetDirty(path);
                SceneView.RepaintAll();
            });

            menu.ShowAsContext();
        }

        private static void ShowCurveContextMenu(UnimatorBezierPath path, CurveHitInfo hit)
        {
            var menu = new GenericMenu();
            menu.AddItem(new GUIContent("Add Knot"), false, () =>
            {
                InsertKnotOnCurve(path, hit);
            });

            menu.ShowAsContext();
        }

        private static void InsertKnot(UnimatorBezierPath path, int anchorIndex, bool before)
        {
            var knots = path.Knots;
            if (knots == null || knots.Count < 2)
                return;

            int insertIndex = before ? anchorIndex : anchorIndex + 1;

            int aIndex = before ? anchorIndex - 1 : anchorIndex;
            int bIndex = before ? anchorIndex : anchorIndex + 1;

            if (path.Closed)
            {
                aIndex = Mod(aIndex, knots.Count);
                bIndex = Mod(bIndex, knots.Count);
            }
            else
            {
                aIndex = Mathf.Clamp(aIndex, 0, knots.Count - 1);
                bIndex = Mathf.Clamp(bIndex, 0, knots.Count - 1);
            }

            var a = knots[aIndex];
            var b = knots[bIndex];

            Vector3 midPos;
            if (!path.Closed && before && anchorIndex == 0)
            {
                Vector3 dir = (a.TangentOut.sqrMagnitude > 1e-6f) ? a.TangentOut : (b.Position - a.Position);
                if (dir.sqrMagnitude < 1e-6f) dir = Vector3.right * 0.5f;
                midPos = a.Position - dir * 0.5f;
            }
            else if (!path.Closed && !before && anchorIndex == knots.Count - 1)
            {
                Vector3 dir = (-b.TangentIn.sqrMagnitude > 1e-6f) ? -b.TangentIn : (b.Position - a.Position);
                if (dir.sqrMagnitude < 1e-6f) dir = Vector3.right * 0.5f;
                midPos = b.Position + dir * 0.5f;
            }
            else
            {
                midPos = 0.5f * (a.Position + b.Position);
            }

            Vector3 baseDir = b.Position - a.Position;
            if (baseDir.sqrMagnitude < 1e-6f)
                baseDir = Vector3.right * 0.5f;

            var newKnot = new UnimatorBezierPath.Knot
            {
                Position = midPos,
                Mode = UnimatorBezierPath.TangentMode.Linked,
                TangentOut = baseDir * 0.25f,
                TangentIn = -baseDir * 0.25f,
            };

            Undo.RecordObject(path, "Insert Knot");
            insertIndex = Mathf.Clamp(insertIndex, 0, knots.Count);
            knots.Insert(insertIndex, newKnot);
            _selectedKnotIndex = insertIndex;

            if (path.UseControlObjects)
            {
                path.EnsureControlObjects(forceRebuild: true);
                path.SyncControlsFromKnots();
                SelectPointByIndex(path, _selectedKnotIndex);
            }

            path.MarkDirty();
            EditorUtility.SetDirty(path);
            SceneView.RepaintAll();
        }

        private static void InsertKnotOnCurve(UnimatorBezierPath path, CurveHitInfo hit)
        {
            var knots = path.Knots;
            if (path == null || knots == null || knots.Count < 2)
                return;

            int count = knots.Count;
            int segmentIndex = Mathf.Clamp(hit.SegmentIndex, 0, path.Closed ? count - 1 : count - 2);
            int nextIndex = path.Closed ? (segmentIndex + 1) % count : segmentIndex + 1;
            if (nextIndex < 0 || nextIndex >= count)
                return;

            float t = Mathf.Clamp(hit.T, 0.001f, 0.999f);

            var a = knots[segmentIndex];
            var b = knots[nextIndex];

            Vector3 p0 = a.Position;
            Vector3 p1 = a.Position + a.TangentOut;
            Vector3 p2 = b.Position + b.TangentIn;
            Vector3 p3 = b.Position;

            Vector3 a1 = Vector3.Lerp(p0, p1, t);
            Vector3 a2 = Vector3.Lerp(p1, p2, t);
            Vector3 a3 = Vector3.Lerp(p2, p3, t);
            Vector3 b1 = Vector3.Lerp(a1, a2, t);
            Vector3 b2 = Vector3.Lerp(a2, a3, t);
            Vector3 c = Vector3.Lerp(b1, b2, t);

            a.TangentOut = a1 - p0;
            a.Mode = UnimatorBezierPath.TangentMode.Broken;

            b.TangentIn = a3 - p3;
            b.Mode = UnimatorBezierPath.TangentMode.Broken;

            var inserted = new UnimatorBezierPath.Knot
            {
                Position = c,
                TangentIn = b1 - c,
                TangentOut = b2 - c,
                Mode = UnimatorBezierPath.TangentMode.Broken,
            };

            Undo.RecordObject(path, "Insert Knot On Curve");
            knots[segmentIndex] = a;
            knots[nextIndex] = b;

            int insertIndex = segmentIndex + 1;
            if (path.Closed && insertIndex > knots.Count)
                insertIndex = knots.Count;

            knots.Insert(insertIndex, inserted);
            _selectedKnotIndex = insertIndex;

            if (path.UseControlObjects)
            {
                path.EnsureControlObjects(forceRebuild: true);
                path.SyncControlsFromKnots();
                SelectPointByIndex(path, _selectedKnotIndex);
            }

            path.MarkDirty();
            EditorUtility.SetDirty(path);
            SceneView.RepaintAll();
        }

        private static int Mod(int x, int m)
        {
            if (m <= 0) return 0;
            int r = x % m;
            return r < 0 ? r + m : r;
        }

        private static void DrawCurve(UnimatorBezierPath path)
        {
            var points = path.GetSampledWorldPoints(segmentsPerCurve: 20);
            if (points == null || points.Length < 2)
                return;

            Handles.color = new Color(0.2f, 1f, 0.2f, 0.9f);
            Handles.DrawAAPolyLine(3f, points);
        }

        private static bool TryFindCurveUnderMouseGui(UnimatorBezierPath path, Vector2 mousePosition, float radiusPx, out CurveHitInfo hit)
        {
            hit = default;

            var knots = path != null ? path.Knots : null;
            if (path == null || knots == null || knots.Count < 2)
                return false;

            int segmentCount = path.Closed ? knots.Count : knots.Count - 1;
            if (segmentCount <= 0)
                return false;

            const int samplesPerSegment = 28;
            float bestDistance = float.PositiveInfinity;
            int bestSegment = -1;
            float bestT = 0f;
            Vector3 bestWorld = Vector3.zero;

            for (int segmentIndex = 0; segmentIndex < segmentCount; segmentIndex++)
            {
                Vector3 prevWorld = EvaluateSegmentWorldPosition(path, segmentIndex, 0f);
                Vector2 prevGui = HandleUtility.WorldToGUIPoint(prevWorld);

                for (int sampleIndex = 1; sampleIndex <= samplesPerSegment; sampleIndex++)
                {
                    float t = sampleIndex / (float)samplesPerSegment;
                    Vector3 world = EvaluateSegmentWorldPosition(path, segmentIndex, t);
                    Vector2 gui = HandleUtility.WorldToGUIPoint(world);

                    float distance = DistanceToSegment(mousePosition, prevGui, gui, out float segmentT);
                    if (distance < bestDistance)
                    {
                        bestDistance = distance;
                        bestSegment = segmentIndex;
                        float prevT = (sampleIndex - 1) / (float)samplesPerSegment;
                        bestT = Mathf.Lerp(prevT, t, segmentT);
                        bestWorld = Vector3.Lerp(prevWorld, world, segmentT);
                    }

                    prevWorld = world;
                    prevGui = gui;
                }
            }

            if (bestSegment < 0 || bestDistance > radiusPx)
                return false;

            hit = new CurveHitInfo(bestSegment, bestT, bestWorld);
            return true;
        }

        private static Vector3 EvaluateSegmentWorldPosition(UnimatorBezierPath path, int segmentIndex, float t)
        {
            var knots = path.Knots;
            int nextIndex = path.Closed ? (segmentIndex + 1) % knots.Count : segmentIndex + 1;

            var a = knots[segmentIndex];
            var b = knots[nextIndex];

            Vector3 p0 = a.Position;
            Vector3 p1 = a.Position + a.TangentOut;
            Vector3 p2 = b.Position + b.TangentIn;
            Vector3 p3 = b.Position;

            float u = 1f - Mathf.Clamp01(t);
            float tt = t * t;
            float uu = u * u;
            float uuu = uu * u;
            float ttt = tt * t;

            Vector3 local =
                uuu * p0 +
                (3f * uu * t) * p1 +
                (3f * u * tt) * p2 +
                ttt * p3;

            return path.transform.TransformPoint(local);
        }

        private static float DistanceToSegment(Vector2 point, Vector2 a, Vector2 b, out float t)
        {
            Vector2 ab = b - a;
            float denom = ab.sqrMagnitude;
            if (denom <= 1e-6f)
            {
                t = 0f;
                return Vector2.Distance(point, a);
            }

            t = Mathf.Clamp01(Vector2.Dot(point - a, ab) / denom);
            Vector2 projection = a + ab * t;
            return Vector2.Distance(point, projection);
        }

        private static void DrawKnotHandles(UnimatorBezierPath path)
        {
            var knots = path.Knots;
            if (knots == null || knots.Count == 0)
                return;

            Transform pathTransform = path.transform;

            for (int i = 0; i < knots.Count; i++)
            {
                var knot = knots[i];
                bool linked = knot.Mode == UnimatorBezierPath.TangentMode.Linked;
                bool smooth = knot.Mode == UnimatorBezierPath.TangentMode.Smooth;

                UnimatorBezierPoint point = null;
                bool hasControls = path.UseControlObjects && path.TryGetPoint(i, out point) && point != null;
                Transform knotTransform = hasControls ? point.transform : null;

                Vector3 wp = hasControls ? knotTransform.position : pathTransform.TransformPoint(knot.Position);
                Vector3 win = hasControls ? point.TangentInWorld : pathTransform.TransformPoint(knot.Position + knot.TangentIn);
                Vector3 wout = hasControls ? point.TangentOutWorld : pathTransform.TransformPoint(knot.Position + knot.TangentOut);

                float size = HandleUtility.GetHandleSize(wp) * path.KnotHandleSize;
                float pick = HandleUtility.GetHandleSize(wp) * path.TangentHandleSize;
                bool showTangentHandles = path.ShowTangentHandles;

                bool selected = i == _selectedKnotIndex;
                bool usingUnityTransformTool = hasControls && selected && Selection.activeTransform == knotTransform;
                Handles.color = GetKnotHandleColor(selected);
                if (showTangentHandles)
                {
                    DrawTangentGuide(wp, win, knot.Mode, selected);
                    DrawTangentGuide(wp, wout, knot.Mode, selected);
                }

                if (hasControls)
                {
                    if (usingUnityTransformTool)
                    {
                        DrawVisualSphereHandle(wp, size);
                    }
                    else if (Handles.Button(wp, Quaternion.identity, size, size, DrawPickableSphereHandleCap))
                    {
                        _selectedKnotIndex = i;
                        SelectKnotOrPath(path, knotTransform);
                        SceneView.RepaintAll();
                    }
                }
                else
                {
                    EditorGUI.BeginChangeCheck();
                    Vector3 newWp = Handles.FreeMoveHandle(wp, size, Vector3.zero, DrawPickableSphereHandleCap);
                    if (EditorGUI.EndChangeCheck())
                    {
                        Undo.RecordObject(path, "Move Knot");
                        knot.Position = pathTransform.InverseTransformPoint(newWp);
                        knots[i] = knot;

                        _selectedKnotIndex = i;
                        SelectKnotOrPath(path, knotTransform);
                        path.MarkDirty();
                        EditorUtility.SetDirty(path);
                        continue;
                    }
                }

                if (!showTangentHandles)
                    continue;

                if (smooth)
                    continue;

                Handles.color = GetTangentHandleColor(selected);
                if (!selected || smooth)
                {
                    int tangentOutControlId = GUIUtility.GetControlID(FocusType.Passive);
                    TrySelectKnotFromPassiveHandleOnMouseDown(path, knotTransform, tangentOutControlId, i);
                    DrawPassiveTangentHandle(tangentOutControlId, wout, pick);
                }
                else
                {
                    EditorGUI.BeginChangeCheck();
                    Vector3 newOut = Handles.FreeMoveHandle(wout, pick, Vector3.zero, DrawRingOnlyHandleCap);
                    if (EditorGUI.EndChangeCheck())
                    {
                        if (hasControls)
                        {
                            RecordUndo("Move Tangent", path, point);

                            path.SetControlTangentWorldPosition(i, true, newOut, linked);
                            path.SyncKnotsFromControls();
                            RegisterBezierPointAnimationRecording(point);
                        }
                        else
                        {
                            Undo.RecordObject(path, "Move Tangent");
                            knot.TangentOut = pathTransform.InverseTransformPoint(newOut) - knot.Position;
                            if (linked)
                                knot.TangentIn = -knot.TangentOut;
                            knots[i] = knot;
                        }

                        _selectedKnotIndex = i;
                        path.MarkDirty();
                        EditorUtility.SetDirty(path);
                    }
                }

                Handles.color = GetTangentHandleColor(selected);
                if (!selected || smooth)
                {
                    int tangentInControlId = GUIUtility.GetControlID(FocusType.Passive);
                    TrySelectKnotFromPassiveHandleOnMouseDown(path, knotTransform, tangentInControlId, i);
                    DrawPassiveTangentHandle(tangentInControlId, win, pick);
                }
                else
                {
                    EditorGUI.BeginChangeCheck();
                    Vector3 newIn = Handles.FreeMoveHandle(win, pick, Vector3.zero, DrawRingOnlyHandleCap);
                    if (EditorGUI.EndChangeCheck())
                    {
                        if (hasControls)
                        {
                            RecordUndo("Move Tangent", path, point);

                            path.SetControlTangentWorldPosition(i, false, newIn, linked);
                            path.SyncKnotsFromControls();
                            RegisterBezierPointAnimationRecording(point);
                        }
                        else
                        {
                            Undo.RecordObject(path, "Move Tangent");
                            knot.TangentIn = pathTransform.InverseTransformPoint(newIn) - knot.Position;
                            if (linked)
                                knot.TangentOut = -knot.TangentIn;
                            knots[i] = knot;
                        }

                        _selectedKnotIndex = i;
                        path.MarkDirty();
                        EditorUtility.SetDirty(path);
                    }
                }
            }
        }

        private static void TrySelectKnotFromPassiveHandleOnMouseDown(
            UnimatorBezierPath path,
            Transform knotTransform,
            int controlId,
            int knotIndex)
        {
            Event evt = Event.current;
            if (evt == null || evt.type != EventType.MouseDown || evt.button != 0 || evt.alt)
                return;

            if (HandleUtility.nearestControl != controlId)
                return;

            _selectedKnotIndex = knotIndex;
            SelectKnotOrPath(path, knotTransform);

            evt.Use();
            SceneView.RepaintAll();
        }

        private static void SelectKnotOrPath(UnimatorBezierPath path, Transform knotTransform)
        {
            if (knotTransform != null)
            {
                SelectSingleTransform(knotTransform);
                return;
            }

            if (path != null)
                SelectSingleTransform(path.transform);
        }

        private static void SelectSingleTransform(Transform transform)
        {
            if (transform == null)
                return;

            if (Selection.activeTransform == transform &&
                Selection.transforms != null &&
                Selection.transforms.Length == 1)
                return;

            Selection.activeTransform = transform;
        }

        private static void SelectPointByIndex(UnimatorBezierPath path, int index)
        {
            if (path == null || index < 0)
                return;

            if (path.TryGetPoint(index, out UnimatorBezierPoint point) && point != null)
                SelectSingleTransform(point.transform);
        }

        private static void RecordUndo(string label, params Object[] objects)
        {
            if (objects == null || objects.Length == 0)
                return;

            List<Object> filtered = null;
            for (int i = 0; i < objects.Length; i++)
            {
                var obj = objects[i];
                if (obj == null)
                    continue;

                if (filtered == null)
                    filtered = new List<Object>(objects.Length);

                if (!filtered.Contains(obj))
                    filtered.Add(obj);
            }

            if (filtered != null && filtered.Count > 0)
                Undo.RecordObjects(filtered.ToArray(), label);
        }

        private static void RegisterBezierPointAnimationRecording(UnimatorBezierPoint point)
        {
            if (!AnimationMode.InAnimationMode() || point == null)
                return;

            Transform targetTransform = point.transform;
            Transform root = GetAnimatedRoot(targetTransform);
            if (root == null)
                return;

            string path = AnimationUtility.CalculateTransformPath(targetTransform, root);
            if (string.IsNullOrEmpty(path))
                return;

            Vector3 tangentIn = point.TangentInLocal;
            Vector3 tangentOut = point.TangentOutLocal;

            RegisterBezierPointFloat(point, path, "_tangentInLocal.x", tangentIn.x);
            RegisterBezierPointFloat(point, path, "_tangentInLocal.y", tangentIn.y);
            RegisterBezierPointFloat(point, path, "_tangentInLocal.z", tangentIn.z);
            RegisterBezierPointFloat(point, path, "_tangentOutLocal.x", tangentOut.x);
            RegisterBezierPointFloat(point, path, "_tangentOutLocal.y", tangentOut.y);
            RegisterBezierPointFloat(point, path, "_tangentOutLocal.z", tangentOut.z);
        }

        private static Transform GetAnimatedRoot(Transform target)
        {
            if (target == null)
                return null;

            Animator animator = target.GetComponentInParent<Animator>();
            if (animator != null)
                return animator.transform;

            Animation legacyAnimation = target.GetComponentInParent<Animation>();
            if (legacyAnimation != null)
                return legacyAnimation.transform;

            return target.root;
        }

        private static void RegisterBezierPointFloat(UnimatorBezierPoint point, string path, string propertyName, float value)
        {
            if (point == null || string.IsNullOrEmpty(path) || string.IsNullOrEmpty(propertyName))
                return;

            PropertyModification modification = new PropertyModification
            {
                target = point,
                propertyPath = propertyName,
                value = value.ToString(CultureInfo.InvariantCulture),
                objectReference = null
            };

            EditorCurveBinding binding = EditorCurveBinding.FloatCurve(path, typeof(UnimatorBezierPoint), propertyName);
            AnimationMode.AddPropertyModification(binding, modification, false);
        }

        private static Vector3 GetKnotWorldPosition(UnimatorBezierPath path, int index, UnimatorBezierPath.Knot knot)
        {
            if (path.UseControlObjects && path.TryGetPoint(index, out UnimatorBezierPoint point) && point != null)
                return point.PositionWorld;

            return path.transform.TransformPoint(knot.Position);
        }

        private static void DrawTangentGuide(
            Vector3 knotWorldPosition,
            Vector3 tangentWorldPosition,
            UnimatorBezierPath.TangentMode mode,
            bool selected)
        {
            Handles.color = GetTangentLineColor(mode, selected);
            if (mode == UnimatorBezierPath.TangentMode.Smooth)
                Handles.DrawDottedLine(knotWorldPosition, tangentWorldPosition, SmoothTangentDashSize);
            else
                Handles.DrawLine(knotWorldPosition, tangentWorldPosition);
        }

        private static Color GetKnotHandleColor(bool selected)
        {
            return selected ? new Color(1f, 1f, 1f, 0.95f) : new Color(1f, 1f, 1f, 0.7f);
        }

        private static Color GetTangentHandleColor(bool selected)
        {
            return selected ? new Color(1f, 1f, 1f, 0.95f) : new Color(1f, 1f, 1f, 0.8f);
        }

        private static Color GetTangentLineColor(UnimatorBezierPath.TangentMode mode, bool selected)
        {
            Color color = mode == UnimatorBezierPath.TangentMode.Broken ? Color.yellow : Color.white;
            color.a = selected ? 0.95f : 0.7f;
            return color;
        }

        private static void DrawPassiveTangentHandle(int controlId, Vector3 position, float size)
        {
            Event evt = Event.current;
            if (evt == null)
                return;

            switch (evt.type)
            {
                case EventType.Layout:
                    HandleUtility.AddControl(controlId, HandleUtility.DistanceToCircle(position, size) + 4f);
                    break;

                case EventType.Repaint:
                    Vector3 normal = Camera.current != null ? Camera.current.transform.forward : Vector3.forward;
                    Handles.DrawWireDisc(position, normal, size);
                    break;
            }
        }

        private static void DrawVisualSphereHandle(Vector3 position, float size)
        {
            Event evt = Event.current;
            if (evt == null || evt.type != EventType.Repaint)
                return;

            Handles.SphereHandleCap(0, position, Quaternion.identity, size, EventType.Repaint);
        }

        private static void DrawPickableSphereHandleCap(int controlId, Vector3 position, Quaternion rotation, float size, EventType eventType)
        {
            switch (eventType)
            {
                case EventType.Layout:
                    HandleUtility.AddControl(controlId, DistanceToFilledSphereHandle(position, size));
                    break;

                case EventType.Repaint:
                    Handles.SphereHandleCap(controlId, position, rotation, size, EventType.Repaint);
                    break;
            }
        }

        private static float DistanceToFilledSphereHandle(Vector3 position, float size)
        {
            Event evt = Event.current;
            if (evt == null)
                return HandleUtility.DistanceToCircle(position, size);

            Camera camera = Camera.current;
            if (camera == null)
                return HandleUtility.DistanceToCircle(position, size);

            Vector2 center = HandleUtility.WorldToGUIPoint(position);
            Vector3 screenRightWorld = camera.transform.right * size;
            Vector2 edge = HandleUtility.WorldToGUIPoint(position + screenRightWorld);
            float radius = Vector2.Distance(center, edge);
            if (radius <= 0.01f)
                return HandleUtility.DistanceToCircle(position, size);

            float distanceToCenter = Vector2.Distance(evt.mousePosition, center);
            return Mathf.Max(0f, distanceToCenter - radius);
        }

        // Tangent cap without center dot/pin: draw only a pickable ring.
        private static void DrawRingOnlyHandleCap(int controlId, Vector3 position, Quaternion rotation, float size, EventType eventType)
        {
            switch (eventType)
            {
                case EventType.Layout:
                    HandleUtility.AddControl(controlId, HandleUtility.DistanceToCircle(position, size));
                    break;

                case EventType.Repaint:
                    Vector3 normal = Camera.current != null ? Camera.current.transform.forward : Vector3.forward;
                    Handles.DrawWireDisc(position, normal, size);
                    break;
            }
        }
    }

    [InitializeOnLoad]
#if UNITY_6000_5_OR_NEWER
    // The flag tracks Tools.hidden and must remain synchronized with the Scene GUI lifecycle
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
#endif
    internal static class UnimatorBezierPathSceneGui
    {
        private static bool s_HidingSceneToolsForPathControls;

        static UnimatorBezierPathSceneGui()
        {
            SceneView.duringSceneGui -= OnSceneGUI;
            SceneView.duringSceneGui += OnSceneGUI;
        }

        private static void OnSceneGUI(SceneView sceneView)
        {
            if (!UnimatorBezierPathGizmoVisibility.IsSceneGizmosEnabled(sceneView))
            {
                SetPathControlToolsHidden(false);
                return;
            }

            Transform active = Selection.activeTransform;
            if (active == null)
            {
                SetPathControlToolsHidden(false);
                return;
            }

            UnimatorBezierPath path = active.GetComponentInParent<UnimatorBezierPath>();
            if (path == null)
            {
                SetPathControlToolsHidden(false);
                return;
            }

            if (active == path.transform)
            {
                SetPathControlToolsHidden(false);
                return;
            }

            if (!path.gameObject.scene.IsValid())
            {
                SetPathControlToolsHidden(false);
                return;
            }

            // Keep Unity transform tools visible for selected knots.
            SetPathControlToolsHidden(false);

            UnimatorBezierPathEditor.DrawSceneHandles(path);
        }

        private static void SetPathControlToolsHidden(bool hidden)
        {
            if (hidden)
            {
                if (!s_HidingSceneToolsForPathControls)
                {
                    Tools.hidden = true;
                    s_HidingSceneToolsForPathControls = true;
                }
                return;
            }

            if (s_HidingSceneToolsForPathControls)
            {
                Tools.hidden = false;
                s_HidingSceneToolsForPathControls = false;
            }
        }
    }
}
#endif
