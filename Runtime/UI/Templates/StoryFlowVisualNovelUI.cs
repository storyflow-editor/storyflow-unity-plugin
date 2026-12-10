using System;
using System.Collections.Generic;
using System.Text;
using StoryFlow.Data;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace StoryFlow.UI.Templates
{
    /// <summary>
    /// The Visual Novel dialogue template of StoryFlow Editor's Library: the scene's background over the whole stage, the
    /// speaker's portrait standing large at the bottom centre, a dark text box along the bottom with a gold name plate on
    /// its top edge, the line in it and the options in a column under the line. The box keeps its height while its
    /// content fits and grows upward when it needs more, the plate with it. Leave and Back sit at the top of the box's
    /// right column and the Continue chevron at its bottom.
    /// </summary>
    /// <remarks>
    /// The look lives in the StoryFlowVisualNovel prefab and this script holds behaviour only. The option rows are copies
    /// of the prefab's hidden OptionTemplate, named Option1, Option2 and so on, so restyling a row means editing that row.
    /// The Background draws the line's picture or the last one the story set, covering the stage through its
    /// AspectRatioFitter; it hides without one. The Portrait draws the speaker's picture contained in its square and
    /// standing on the square's bottom edge; it hides for narration and for a speaker without one. The plate hides for
    /// narration. The Line keeps the line's breaks, a CRLF as one, and shows each of its text blocks on a line of its own
    /// after it; the box grows to show all of it. A new line types at <see cref="typeSpeed"/> characters a second, its
    /// layout reserved from the start; a Stage click, Space or Enter completes it, and its options fade in only once it is
    /// typed. A line Back brings back shows at once. The Continue shows from a line's start on a line a click goes on
    /// from. The base, <see cref="StoryFlowTemplateUI"/>, does the keys, the highlight, the clicks, Back, Leave and the
    /// fades.
    /// </remarks>
    public class StoryFlowVisualNovelUI : StoryFlowTemplateUI
    {
        [Tooltip("The Line's text: the line, then each of its text blocks on a line of its own.")]
        public TMP_Text lineText;

        [Tooltip("The scene's picture behind everything, covering the stage through an AspectRatioFitter set to Envelope Parent.")]
        public Image background;

        [Tooltip("The square the speaker's picture stands in.")]
        public RectTransform portrait;

        [Tooltip("The speaker's picture, inside the Portrait, its pivot at its bottom centre.")]
        public Image portraitPicture;

        [Tooltip("The name plate, hidden for narration.")]
        public GameObject speaker;

        [Tooltip("The speaker's name on the plate.")]
        public TMP_Text speakerName;

        [Tooltip("What holds the option rows: copies of the hidden OptionTemplate under it.")]
        public Transform options;

        [Tooltip("The chevron at the box's bottom right, shown only on a line a click goes on from.")]
        public GameObject continueHint;

        [Tooltip("How many characters a second a new line types. 0 or less shows it at once.")]
        public float typeSpeed = 30f;

        private readonly List<string> rowTexts = new List<string>();
        private readonly StringBuilder lineBuilder = new StringBuilder();
        private IReadOnlyList<StoryFlowTemplateOptionButton> rows = Array.Empty<StoryFlowTemplateOptionButton>();
        private bool typing;
        private float typeStart;
        private int typeTotal;

        protected override IReadOnlyList<Selectable> OptionControls => rows;

        // The typewriter keeps the template unsettled and the options waiting.
        protected override bool Busy => typing;

        protected override bool Revealing => typing;

        protected override void ShowState(StoryFlowDialogueState state, StoryFlowTemplateShow how)
        {
            ShowBackground(state.Image);
            ShowPortrait(state.Character != null ? state.Character.Image : null);
            string name = StoryFlowTemplateText.Collapse(state.Character != null ? state.Character.Name : null);
            if (speaker != null) speaker.SetActive(name.Length > 0);
            if (speakerName != null)
            {
                speakerName.richText = false;
                speakerName.parseCtrlCharacters = false;
                speakerName.text = name;
            }
            ShowLine(state, how);
            rowTexts.Clear();
            foreach (var option in ButtonOptions(state)) rowTexts.Add(StoryFlowTemplateText.Collapse(option.Text));
            // Shown before its rows, so a row's label wakes before the base sets it.
            if (options != null) options.gameObject.SetActive(rowTexts.Count > 0);
            rows = ShowRows(options, rowTexts);
            // From the line's start, while it types too.
            if (continueHint != null) continueHint.SetActive(CanAdvanceNow());
        }

        protected override void CompleteReveal() => StopTyping();

        public override void OnBackgroundImageChanged(Sprite backgroundImage)
        {
            base.OnBackgroundImageChanged(backgroundImage);
            if (storyFlowComponent != null) ShowBackground(backgroundImage);
        }

        public override void OnDialogueEnded()
        {
            base.OnDialogueEnded();
            // A handler that ran before this one may have started the next dialogue, whose first line types already.
            if (!IsDialogueActive()) StopTyping();
        }

        protected override void Update()
        {
            base.Update();
            if (!typing || lineText == null) return;
            int shown = Mathf.FloorToInt((Time.unscaledTime - typeStart) * typeSpeed);
            if (shown >= typeTotal) StopTyping();
            else lineText.maxVisibleCharacters = shown;
        }

        // A new line types from its start, a restored one shows at once and the line on screen drawn again types on.
        private void ShowLine(StoryFlowDialogueState state, StoryFlowTemplateShow how)
        {
            if (lineText == null) return;
            lineText.richText = false;
            lineText.parseCtrlCharacters = false;
            lineText.text = LineText(state);
            if (how == StoryFlowTemplateShow.Restored || (how == StoryFlowTemplateShow.Update && !typing))
            {
                StopTyping();
                return;
            }
            lineText.ForceMeshUpdate();
            typeTotal = lineText.textInfo.characterCount;
            if (how == StoryFlowTemplateShow.New)
            {
                typeStart = Time.unscaledTime;
                lineText.maxVisibleCharacters = 0;
            }
            typing = typeSpeed > 0f && typeTotal > 0;
            if (!typing) StopTyping();
        }

        // Shows the whole line and lets its options in.
        private void StopTyping()
        {
            typing = false;
            if (lineText != null) lineText.maxVisibleCharacters = int.MaxValue;
            RevealOptions();
        }

        // The line's text, then its text blocks, each on a line of its own; an empty part takes none. Every line break
        // becomes one line feed.
        private string LineText(StoryFlowDialogueState state)
        {
            lineBuilder.Clear();
            if (!string.IsNullOrEmpty(state.Text)) lineBuilder.Append(state.Text);
            if (state.TextBlocks != null)
            {
                foreach (var block in state.TextBlocks)
                {
                    if (block == null || string.IsNullOrEmpty(block.Text)) continue;
                    if (lineBuilder.Length > 0) lineBuilder.Append('\n');
                    lineBuilder.Append(block.Text);
                }
            }
            return lineBuilder.Replace("\r\n", "\n").Replace('\r', '\n').ToString();
        }

        private void ShowBackground(Sprite picture)
        {
            if (background == null) return;
            bool shown = picture != null && picture.rect.width > 0f && picture.rect.height > 0f;
            background.sprite = picture;
            // Shown before its ratio is set, so the fitter lays it out at once.
            background.gameObject.SetActive(shown);
            if (!shown) return;
            var fitter = background.GetComponent<AspectRatioFitter>();
            if (fitter != null) fitter.aspectRatio = picture.rect.width / picture.rect.height;
        }

        // The picture contained in the Portrait's square, standing on its bottom edge: the picture's pivot is its bottom
        // centre, so its size alone places it.
        private void ShowPortrait(Sprite picture)
        {
            bool shown = picture != null && picture.rect.width > 0f && picture.rect.height > 0f;
            if (portrait != null) portrait.gameObject.SetActive(shown);
            if (portraitPicture == null) return;
            portraitPicture.sprite = picture;
            if (!shown || portrait == null) return;
            var box = portrait.rect.size;
            float aspect = picture.rect.width / picture.rect.height;
            var size = aspect >= box.x / box.y ? new Vector2(box.x, box.x / aspect) : new Vector2(box.y * aspect, box.y);
            var rect = portraitPicture.rectTransform;
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = size;
        }
    }
}
