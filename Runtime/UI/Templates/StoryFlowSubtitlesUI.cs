using System;
using System.Collections.Generic;
using StoryFlow.Data;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace StoryFlow.UI.Templates
{
    /// <summary>
    /// The Subtitles dialogue template of StoryFlow Editor's Library: the line at the bottom centre, the replies above
    /// it and a footer at the bottom right holding ShowReplies, Leave and Back, drawn over the game with no background.
    /// </summary>
    /// <remarks>
    /// The look lives in the StoryFlowSubtitles prefab and this script holds behaviour only. The Line shows the line as
    /// "Speaker: text", or the text alone for narration, with each run of white space made one space. The option rows
    /// are copies of the prefab's hidden OptionTemplate, named Option1, Option2 and so on, so restyling a row means
    /// editing that row. ShowReplies reads <see cref="skipLineText"/> and shows only on a line a click goes on from; a
    /// click on it goes on. The base, <see cref="StoryFlowTemplateUI"/>, does the keys, the highlight, the clicks, Back,
    /// Leave and the fades.
    /// </remarks>
    public class StoryFlowSubtitlesUI : StoryFlowTemplateUI
    {
        [Tooltip("The Line's text: the line as \"Speaker: text\", or the text alone for narration.")]
        public TMP_Text lineText;

        [Tooltip("What holds the option rows: copies of the hidden OptionTemplate under it.")]
        public Transform options;

        [Tooltip("The button that goes on from the line, shown only on a line a click goes on from.")]
        public Button showReplies;

        [Tooltip("ShowReplies' text.")]
        public TMP_Text showRepliesLabel;

        [Tooltip("What ShowReplies reads on a line it goes on from.")]
        public string skipLineText = "Skip line";

        private readonly List<string> rowTexts = new List<string>();
        private IReadOnlyList<StoryFlowTemplateOptionButton> rows = Array.Empty<StoryFlowTemplateOptionButton>();
        private CanvasGroup showRepliesGroup;

        protected override IReadOnlyList<Selectable> OptionControls => rows;

        protected override void Awake()
        {
            base.Awake();
            if (showReplies == null) return;
            showReplies.onClick.AddListener(Advance);
            showRepliesGroup = showReplies.GetComponent<CanvasGroup>();
            if (showRepliesGroup == null) showRepliesGroup = showReplies.gameObject.AddComponent<CanvasGroup>();
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            if (showReplies != null) showReplies.onClick.RemoveListener(Advance);
        }

        protected override void ShowState(StoryFlowDialogueState state, StoryFlowTemplateShow how)
        {
            if (lineText != null)
            {
                string text = StoryFlowTemplateText.Collapse(Subtitle(state));
                // An empty line shows no text, so the Line shrinks to its padding.
                lineText.gameObject.SetActive(text.Length > 0);
                lineText.richText = false;
                lineText.parseCtrlCharacters = false;
                lineText.text = text;
            }
            rowTexts.Clear();
            foreach (var option in ButtonOptions(state)) rowTexts.Add(StoryFlowTemplateText.Collapse(option.Text));
            rows = ShowRows(options, rowTexts);
            // "Skip line" on a line without options that can go on. Hidden, keeping its place, on a line that can't go
            // on and on a line with options, since they show at once.
            if (showRepliesLabel != null) showRepliesLabel.text = skipLineText;
            ShowShowReplies(CanAdvanceNow());
        }

        private void ShowShowReplies(bool shown)
        {
            if (showRepliesGroup == null) return;
            showRepliesGroup.alpha = shown ? 1f : 0f;
            showRepliesGroup.blocksRaycasts = shown;
            showRepliesGroup.interactable = shown;
        }

        // The line as StoryFlow Editor's subtitle shows it: "Speaker: text", the text alone for narration and nothing while
        // the line has no text.
        private static string Subtitle(StoryFlowDialogueState state)
        {
            if (string.IsNullOrEmpty(state.Text)) return "";
            string speaker = state.Character != null ? state.Character.Name : null;
            return string.IsNullOrEmpty(speaker) ? state.Text : speaker + ": " + state.Text;
        }
    }
}
