using UnityEditor;
using UnityEditor.UI;
using UnityEditor.UIElements;
using UnityEngine.UIElements;

namespace StoryFlow.UI.Templates.Editor
{
    /// <summary>
    /// The Inspector of a dialogue template's buttons (<see cref="StoryFlowTemplateOptionButton"/>): the Button's own
    /// fields as Unity's ButtonEditor draws them, then the label and its four text colours, which ButtonEditor leaves
    /// out, so a template's text colours are restyled in the Inspector.
    /// </summary>
    [CustomEditor(typeof(StoryFlowTemplateOptionButton), true)]
    [CanEditMultipleObjects]
    public class StoryFlowTemplateOptionButtonEditor : ButtonEditor
    {
        private static readonly string[] TextFields =
        {
            nameof(StoryFlowTemplateOptionButton.label),
            nameof(StoryFlowTemplateOptionButton.normalTextColor),
            nameof(StoryFlowTemplateOptionButton.hoverTextColor),
            nameof(StoryFlowTemplateOptionButton.pressedTextColor),
            nameof(StoryFlowTemplateOptionButton.disabledTextColor),
        };

        public override VisualElement CreateInspectorGUI()
        {
            var inspector = new VisualElement();
            inspector.Add(new IMGUIContainer(OnInspectorGUI));
            foreach (var field in TextFields) inspector.Add(new PropertyField(serializedObject.FindProperty(field)));
            return inspector;
        }
    }
}
