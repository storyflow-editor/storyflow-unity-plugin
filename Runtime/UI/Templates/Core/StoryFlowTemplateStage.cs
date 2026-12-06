using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace StoryFlow.UI.Templates
{
    /// <summary>
    /// A template's Stage: the layer under its parts, stretched over the whole canvas. It draws nothing and takes the
    /// clicks no button, option or scroll view takes, and a left click on it goes on from a line that can go on. While
    /// no option is highlighted it holds the EventSystem's selection, so the input module's navigation and submit, from
    /// a gamepad or the keys the module reads, reach the template: navigation highlights an option and submit goes on.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public class StoryFlowTemplateStage : Graphic, IPointerClickHandler, IMoveHandler, ISubmitHandler
    {
        protected override void OnPopulateMesh(VertexHelper vh) => vh.Clear();

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left) return;
            var template = GetComponentInParent<StoryFlowTemplateUI>();
            if (template != null) template.Advance();
        }

        public void OnMove(AxisEventData eventData)
        {
            var template = GetComponentInParent<StoryFlowTemplateUI>();
            if (template != null) template.NavigateFromStage(eventData.moveDir);
        }

        public void OnSubmit(BaseEventData eventData)
        {
            var template = GetComponentInParent<StoryFlowTemplateUI>();
            if (template != null) template.SubmitFromStage();
        }
    }
}
