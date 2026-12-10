using UnityEngine;
using UnityEngine.EventSystems;

namespace StoryFlow.UI.Templates
{
    /// <summary>
    /// Whether the pointer is over this object or anything under it, as the input module tells it: a template asks it
    /// where a part scrolls, so the mouse wheel there scrolls the part rather than moving the highlight. It takes no click,
    /// drag or wheel itself, so those still reach the objects that do.
    /// </summary>
    [DisallowMultipleComponent]
    public class StoryFlowTemplatePointerArea : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        /// <summary>Whether the pointer is over this object or anything under it.</summary>
        public bool PointerInside { get; private set; }

        public void OnPointerEnter(PointerEventData eventData) => PointerInside = true;

        public void OnPointerExit(PointerEventData eventData) => PointerInside = false;

        // A hidden object hears no exit, so the pointer counts as gone.
        private void OnDisable() => PointerInside = false;
    }
}
