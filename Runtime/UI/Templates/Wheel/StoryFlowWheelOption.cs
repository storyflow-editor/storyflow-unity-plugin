using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace StoryFlow.UI.Templates
{
    /// <summary>
    /// One option's place on the Dialogue Wheel: a Graphic that draws nothing over its segment's box, beside the option's
    /// button, so the pointer finds the option. It takes a point on its segment's polygon or in its
    /// <see cref="label"/>'s box, and lets every other point of its box through. The <see cref="StoryFlowWheelGraphic"/>
    /// above it places it, gives it its outline and paints it.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public class StoryFlowWheelOption : Graphic, ICanvasRaycastFilter
    {
        [Tooltip("The option's label, a child of this option, so hovering or clicking it acts on the option too.")]
        public TMP_Text label;

        // The segment's outline in this option's box, from its top left with y down.
        private Vector2[] outline = System.Array.Empty<Vector2>();

        internal void SetOutline(Vector2[] points) => outline = points ?? System.Array.Empty<Vector2>();

        protected override void OnPopulateMesh(VertexHelper vh) => vh.Clear();

        public bool IsRaycastLocationValid(Vector2 screenPoint, Camera eventCamera)
        {
            if (label != null && label.isActiveAndEnabled &&
                RectTransformUtility.RectangleContainsScreenPoint(label.rectTransform, screenPoint, eventCamera))
                return true;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rectTransform, screenPoint, eventCamera, out var local))
                return false;
            var box = rectTransform.rect;
            return Inside(new Vector2(local.x - box.xMin, box.yMax - local.y), outline);
        }

        // Whether point lies inside the polygon, by the even-odd rule.
        private static bool Inside(Vector2 point, Vector2[] polygon)
        {
            bool inside = false;
            for (int i = 0, j = polygon.Length - 1; i < polygon.Length; j = i++)
            {
                var a = polygon[i];
                var b = polygon[j];
                if ((a.y > point.y) != (b.y > point.y) && point.x < (b.x - a.x) * (point.y - a.y) / (b.y - a.y) + a.x)
                    inside = !inside;
            }
            return inside;
        }
    }
}
