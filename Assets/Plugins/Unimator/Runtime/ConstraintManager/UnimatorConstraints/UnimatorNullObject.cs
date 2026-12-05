using UnityEngine;
using System.Collections.Generic;

namespace Unimator.ConstraintManaher
{
    [AddComponentMenu("Unimator/Null Object")]
    [DisallowMultipleComponent]
    public sealed class UnimatorNullObject : MonoBehaviour
    {
        public enum SceneShape
        {
            Cross = 0,
            CrossedRings = 1,
            CrossedSquares = 2,
            CrossedTriangles = 3
        }

        static readonly Color DefaultSceneColor = new Color(0.95f, 0.72f, 0.14f, 0.95f);

        [Min(0.1f)]
        [SerializeField] float sceneSize = 0.1f;
        [SerializeField] Color sceneColor = default;
        [SerializeField] SceneShape sceneShape = SceneShape.Cross;
        [SerializeField] bool drawLinesToObjects;
        [SerializeField] List<Transform> lineTargets = new List<Transform>();

        public float SceneSize => Mathf.Max(0.1f, sceneSize);
        public Color SceneColor => sceneColor.a <= 0f ? DefaultSceneColor : sceneColor;
        public SceneShape Shape => sceneShape;
        public bool DrawLinesToObjects => drawLinesToObjects;
        public List<Transform> LineTargets => lineTargets;

        void Reset()
        {
            sceneSize = 0.1f;
            sceneColor = DefaultSceneColor;
            sceneShape = SceneShape.Cross;
            drawLinesToObjects = false;
            lineTargets = new List<Transform>();
        }

        void OnValidate()
        {
            if (sceneSize < 0.1f)
                sceneSize = 0.1f;

            if (sceneColor.a <= 0f)
                sceneColor = DefaultSceneColor;

            if (lineTargets == null)
                lineTargets = new List<Transform>();
        }
    }
}
