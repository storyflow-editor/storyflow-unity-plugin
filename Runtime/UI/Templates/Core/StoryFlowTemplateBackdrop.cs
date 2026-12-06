using UnityEngine;

namespace StoryFlow.UI.Templates
{
    /// <summary>
    /// What a template's translucent fills are drawn over, for the Linear match a template makes in a Linear project:
    /// the fills under this object blend with <see cref="color"/>, the nearest backdrop above a fill winning. Fills with
    /// none above them blend with black.
    /// </summary>
    public class StoryFlowTemplateBackdrop : MonoBehaviour
    {
        [Tooltip("The colour the translucent fills under this object are drawn over, as authored.")]
        public Color color = Color.black;
    }
}
