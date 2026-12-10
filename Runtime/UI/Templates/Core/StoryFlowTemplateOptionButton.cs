using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace StoryFlow.UI.Templates
{
    /// <summary>How a template's button looks now.</summary>
    public enum StoryFlowButtonLook { Normal, Hover, Pressed, Disabled }

    /// <summary>
    /// A dialogue template's button: an option row, or Back, Leave or ShowReplies. Its fill follows the Selectable's
    /// own transition and its <see cref="label"/> takes the text colour of its <see cref="Look"/>.
    /// </summary>
    /// <remarks>
    /// On an option the highlight alone lights the row: the template's highlight is the EventSystem's selection, so a
    /// selected option draws its Selected colour (the hover look) and any other draws its Normal colour, whatever else the
    /// pointer does. Only an option the pointer holds down while over it draws its Pressed colour and text, over the
    /// highlight; dragged off it, or let go, it goes back to the highlight's look. Hovering an option gives the template
    /// the highlight, and a click chooses it only while the options take input. Back, Leave and ShowReplies keep every
    /// state, with navigation None and their pressed colour equal to normal. The input module's submit is ignored on a
    /// frame where Space, Enter or Keypad Enter went down, since the template answered that key itself.
    /// </remarks>
    public class StoryFlowTemplateOptionButton : Button, IPointerMoveHandler
    {
        [Tooltip("The button's text, which takes the text colour of the button's look.")]
        public TMP_Text label;

        [Tooltip("The text's colour at rest.")]
        public Color normalTextColor = Color.white;

        [Tooltip("The text's colour while hovered, and on an option while highlighted.")]
        public Color hoverTextColor = Color.white;

        [Tooltip("The text's colour while the button is pressed: on an option, while the pointer holds it down over it.")]
        public Color pressedTextColor = Color.white;

        [Tooltip("The text's colour while the button can't be used.")]
        public Color disabledTextColor = Color.white;

        private StoryFlowTemplateUI template;
        private bool selected;
        private bool pointerInside;

        /// <summary>The option this row shows, counted from 0 among the options on screen; -1 on Back, Leave and ShowReplies.</summary>
        public int Index { get; private set; } = -1;

        /// <summary>How the button looks now.</summary>
        public StoryFlowButtonLook Look { get; private set; }

        /// <summary>Raised when <see cref="Look"/> changes.</summary>
        public event Action LookChanged;

        private bool IsOption => template != null && Index >= 0;

        /// <summary>Makes this button the template's option row <paramref name="index"/>.</summary>
        internal void Bind(StoryFlowTemplateUI owner, int index)
        {
            template = owner;
            Index = index;
            DoStateTransition(currentSelectionState, true);
        }

        protected override void OnEnable()
        {
            selected = EventSystem.current != null && EventSystem.current.currentSelectedGameObject == gameObject;
            base.OnEnable();
        }

        protected override void InstantClearState()
        {
            selected = false;
            pointerInside = false;
            base.InstantClearState();
        }

        public override void OnSelect(BaseEventData eventData)
        {
            selected = true;
            base.OnSelect(eventData);
            if (IsOption) template.RowSelected(this);
        }

        public override void OnDeselect(BaseEventData eventData)
        {
            selected = false;
            base.OnDeselect(eventData);
        }

        public override void OnPointerEnter(PointerEventData eventData)
        {
            pointerInside = true;
            base.OnPointerEnter(eventData);
            if (IsOption) template.PointerEntered(this, eventData.IsPointerMoving());
        }

        public void OnPointerMove(PointerEventData eventData)
        {
            if (IsOption && eventData.IsPointerMoving()) template.PointerMoved(this);
        }

        public override void OnPointerExit(PointerEventData eventData)
        {
            pointerInside = false;
            base.OnPointerExit(eventData);
            if (IsOption) template.PointerLeft(this);
        }

        public override void OnPointerDown(PointerEventData eventData)
        {
            if (IsOption && !template.OptionsAcceptInput) return;
            base.OnPointerDown(eventData);
        }

        public override void OnSubmit(BaseEventData eventData)
        {
            if (StoryFlowTemplateInput.SubmitKeyDown() || (IsOption && !template.OptionsAcceptInput)) return;
            base.OnSubmit(eventData);
        }

        public override void OnMove(AxisEventData eventData)
        {
            if (IsOption && (StoryFlowTemplateInput.MoveKeyDown() || !template.OptionsAcceptInput)) return;
            base.OnMove(eventData);
        }

        protected override void DoStateTransition(SelectionState state, bool instant)
        {
            // An option held down by the pointer over it is pressed; a submit's brief press is not.
            bool held = state == SelectionState.Pressed && pointerInside && IsPressed();
            if (IsOption && state != SelectionState.Disabled && !held)
                state = selected ? SelectionState.Selected : SelectionState.Normal;
            base.DoStateTransition(state, instant);
            switch (state)
            {
                case SelectionState.Disabled: ShowLook(StoryFlowButtonLook.Disabled); break;
                case SelectionState.Pressed: ShowLook(StoryFlowButtonLook.Pressed); break;
                case SelectionState.Highlighted:
                case SelectionState.Selected: ShowLook(StoryFlowButtonLook.Hover); break;
                default: ShowLook(StoryFlowButtonLook.Normal); break;
            }
        }

        private void ShowLook(StoryFlowButtonLook look)
        {
            // Out of Play Mode the Selectable draws its states too: the text keeps its authored colour there.
            if (label != null && Application.isPlaying)
            {
                label.color = look == StoryFlowButtonLook.Hover ? hoverTextColor
                    : look == StoryFlowButtonLook.Pressed ? pressedTextColor
                    : look == StoryFlowButtonLook.Disabled ? disabledTextColor
                    : normalTextColor;
            }
            if (look == Look) return;
            Look = look;
            LookChanged?.Invoke();
        }
    }
}
