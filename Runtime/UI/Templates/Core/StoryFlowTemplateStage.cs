using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace StoryFlow.UI.Templates
{
    /// <summary>
    /// A template's Stage: the layer under its parts, stretched over the whole canvas. It draws nothing and takes the
    /// clicks no button, option or scroll view takes, and a left click on it goes on from a line that can go on.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public class StoryFlowTemplateStage : Graphic, IPointerClickHandler
    {
        protected override void OnPopulateMesh(VertexHelper vh) => vh.Clear();

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left) return;
            var template = GetComponentInParent<StoryFlowTemplateUI>();
            if (template != null) template.Advance();
        }
    }
}
