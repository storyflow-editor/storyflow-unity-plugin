using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace StoryFlow.UI.Templates
{
    /// <summary>
    /// One option's place on the Dialogue Wheel: a Graphic that draws nothing over its segment's box, beside the option's
    /// button, so the pointer finds the option. It takes a point on its segment's polygon, on its share of the hub, on the
    /// band along its leader line or in its <see cref="label"/>'s box, and lets every other point through. The
    /// <see cref="StoryFlowWheelGraphic"/> above it places it, gives it its shapes and paints it.
    /// </summary>
    /// <remarks>
    /// The share of the hub and the leader's band reach past the segment's box, so the option's raycast padding grows its
    /// raycast area to the box round all three shapes, and the shapes themselves decide which of its points it takes.
    /// </remarks>
    [RequireComponent(typeof(CanvasRenderer))]
    public class StoryFlowWheelOption : Graphic, ICanvasRaycastFilter
    {
        [Tooltip("The option's label, a child of this option, so hovering or clicking it acts on the option too.")]
        public TMP_Text label;

        // The outlines of the segment, the share of the hub and the leader's band in this option's box, from its top
        // left with y down.
        private Vector2[][] outlines = System.Array.Empty<Vector2[]>();

        // Gives the option its slot's shapes and grows its raycast area to the box round them.
        internal void Place(StoryFlowWheelLayout.WheelPart part)
        {
            var box = part.Box;
            outlines = new[] { part.Points, Moved(part.HubHit, box.position), Moved(part.LeaderHit, box.position) };
            var reach = Union(Union(box, part.HubHit.Box), part.LeaderHit.Box);
            // Left, bottom, right and top, each at most 0: a negative padding grows the area.
            raycastPadding = new Vector4(reach.xMin - box.xMin, box.yMax - reach.yMax, box.xMax - reach.xMax, reach.yMin - box.yMin);
        }

        protected override void OnPopulateMesh(VertexHelper vh) => vh.Clear();

        public bool IsRaycastLocationValid(Vector2 screenPoint, Camera eventCamera)
        {
            if (label != null && label.isActiveAndEnabled &&
                RectTransformUtility.RectangleContainsScreenPoint(label.rectTransform, screenPoint, eventCamera))
                return true;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rectTransform, screenPoint, eventCamera, out var local))
                return false;
            var box = rectTransform.rect;
            var point = new Vector2(local.x - box.xMin, box.yMax - local.y);
            foreach (var outline in outlines)
                if (Inside(point, outline))
                    return true;
            return false;
        }

        // A shape's outline moved from its own box into the box at origin.
        private static Vector2[] Moved(StoryFlowWheelLayout.WheelShape shape, Vector2 origin)
        {
            var points = new Vector2[shape.Points.Length];
            for (int i = 0; i < points.Length; i++) points[i] = shape.Points[i] + shape.Box.position - origin;
            return points;
        }

        private static Rect Union(Rect a, Rect b) => Rect.MinMaxRect(
            Mathf.Min(a.xMin, b.xMin), Mathf.Min(a.yMin, b.yMin), Mathf.Max(a.xMax, b.xMax), Mathf.Max(a.yMax, b.yMax));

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
