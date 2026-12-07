using System;
using System.Collections.Generic;
using StoryFlow.Data;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace StoryFlow.UI.Templates
{
    /// <summary>
    /// The Dialogue Wheel dialogue template of StoryFlow Editor's Library: the line as one centred subtitle above a ring
    /// of up to six options lying tilted back near the bottom of the screen, Back at the bottom left and Leave at the
    /// bottom right, drawn over the game with no background.
    /// </summary>
    /// <remarks>
    /// The look lives in the StoryFlowDialogueWheel prefab and this script holds behaviour only. The Line shows the line
    /// as "Speaker: text", or the text alone for narration, with each run of white space made one space. The
    /// <see cref="wheel"/> draws the ring, holds its colours and turns its pointer to the highlighted option. With no
    /// options it hides, keeping its place, so the Line never moves. Seven options or more fit no ring: the Wheel is put
    /// away and the options are listed in its place, in rows that are copies of the <see cref="list"/>'s hidden
    /// OptionTemplate named Option1, Option2 and so on, so restyling a row means editing that row. The Line stands above
    /// the Wheel or the list, rising with the list. The base, <see cref="StoryFlowTemplateUI"/>, does the keys, the
    /// highlight, the clicks, Back, Leave and the fades. The ring stays up between lines: while its options are shown, the
    /// next line's ring takes its place with no fade (<see cref="KeepsOptionsUp"/>). The list fades in on every line.
    /// </remarks>
    public class StoryFlowDialogueWheelUI : StoryFlowTemplateUI
    {
        [Tooltip("The Line: the line as \"Speaker: text\", or the text alone for narration.")]
        public TMP_Text lineText;

        [Tooltip("The ring of up to six options.")]
        public StoryFlowWheelGraphic wheel;

        [Tooltip("What holds the rows of seven options or more: copies of the hidden OptionTemplate under it.")]
        public Transform list;

        private readonly List<string> optionTexts = new List<string>();
        private IReadOnlyList<StoryFlowTemplateOptionButton> rows = Array.Empty<StoryFlowTemplateOptionButton>();
        private CanvasGroup wheelGroup;
        private bool listed;
        private bool keptUp;

        protected override IReadOnlyList<Selectable> OptionControls
        {
            get
            {
                if (listed) return rows;
                return wheel != null ? wheel.Buttons : (IReadOnlyList<Selectable>)Array.Empty<Selectable>();
            }
        }

        // A ring takes the place of the ring before it; a list, or a ring after one, comes up with its fade.
        protected override bool KeepsOptionsUp => keptUp;

        // The pointer's turn, and its rest still to come, keep the template unsettled.
        protected override bool Busy => wheel != null && wheel.Moving;

        protected override void Awake()
        {
            base.Awake();
            if (wheel == null) return;
            wheel.TurnCurve = optionsCurve;
            wheelGroup = wheel.GetComponent<CanvasGroup>();
            if (wheelGroup == null) wheelGroup = wheel.gameObject.AddComponent<CanvasGroup>();
        }

        protected override void ShowState(StoryFlowDialogueState state, StoryFlowTemplateShow how)
        {
            if (lineText != null)
            {
                string text = StoryFlowTemplateText.Collapse(StoryFlowTemplateText.Subtitle(state));
                // An empty line shows no text, so the Line takes no room.
                lineText.gameObject.SetActive(text.Length > 0);
                lineText.richText = false;
                lineText.parseCtrlCharacters = false;
                lineText.text = text;
            }
            optionTexts.Clear();
            foreach (var option in ButtonOptions(state)) optionTexts.Add(StoryFlowTemplateText.Collapse(option.Text));
            bool ringBefore = !listed;
            listed = StoryFlowWheelLayout.Slots(optionTexts.Count) == null;
            keptUp = wheel != null && ringBefore && !listed;
            rows = ShowRows(list, listed ? optionTexts : (IReadOnlyList<string>)Array.Empty<string>());
            if (list != null) list.gameObject.SetActive(listed);
            if (wheel == null) return;
            wheel.gameObject.SetActive(!listed);
            if (listed) return;
            wheel.ShowOptions(optionTexts, how != StoryFlowTemplateShow.Update);
            // With no options the Wheel hides and keeps its place, so the Line stays where it is.
            bool shown = optionTexts.Count > 0;
            wheelGroup.alpha = shown ? 1f : 0f;
            wheelGroup.blocksRaycasts = shown;
            wheelGroup.interactable = shown;
        }

        // The highlighted option takes the hover look through its button, and on the ring the pointer turns to it.
        protected override void OnHighlightChanged(int index)
        {
            if (!listed && wheel != null && wheel.isActiveAndEnabled) wheel.Highlight(index);
        }

        protected override void MatchLinearFills()
        {
            base.MatchLinearFills();
            if (wheel != null) wheel.MatchLinearFills(BackdropOf(wheel.transform));
        }
    }
}
