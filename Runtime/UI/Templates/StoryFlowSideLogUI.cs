using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using StoryFlow.Data;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace StoryFlow.UI.Templates
{
    /// <summary>
    /// The Side Log dialogue template of StoryFlow Editor's Library: a transcript of the conversation in a dark column at
    /// the right edge, with Back and Leave in its header, the newest entry at the bottom of the log and the line's
    /// numbered options or the Continue chevron under it.
    /// </summary>
    /// <remarks>
    /// The look lives in the StoryFlowSideLog prefab and this script holds behaviour only. The log's entries are copies of
    /// the Log's hidden EntryTemplate, named Entry1, Entry2 and so on, drawn again from the component's dialogue log on
    /// every change. An entry shows story text as written: a line's speaker in upper case, bold (the font asset's bold
    /// typeface) and in <see cref="speakerColor"/>, <see cref="speakerGap"/> before the text, then the text and the line's
    /// text blocks, each on a line of its own and keeping their line breaks; a reply's text alone, in italics and
    /// <see cref="replyColor"/>. The option rows are copies of the Options' hidden OptionTemplate, each reading its number
    /// before its option's text. The Options show while the line has options and the Continue while a click goes on from
    /// it. After each change the Scroll jumps to its end, so the newest entry and the options or the Continue after it
    /// show; the player may scroll back until the next change. A row the highlight moves to scrolls into view, as little
    /// as it takes. While the log can scroll, the mouse wheel over it only scrolls it and never moves the highlight. The
    /// base, <see cref="StoryFlowTemplateUI"/>, does the keys, the highlight, the clicks, Back, Leave and the fades.
    /// </remarks>
    public class StoryFlowSideLogUI : StoryFlowTemplateUI
    {
        [Tooltip("The scroll view holding the Log, the Options and the Continue.")]
        public ScrollRect scroll;

        [Tooltip("What holds the log's entries: copies of the hidden EntryTemplate under it.")]
        public Transform log;

        [Tooltip("What holds the option rows: copies of the hidden OptionTemplate under it.")]
        public Transform options;

        [Tooltip("The chevron under the newest entry, shown only on a line a click goes on from.")]
        public GameObject continueHint;

        [Tooltip("The colour of a speaker's name in the log.")]
        public Color speakerColor = new Color32(0xe2, 0xb0, 0x4a, 0xff);

        [Tooltip("The space between a speaker's name and the line's text in the log, in design units.")]
        public float speakerGap = 11.33f;

        [Tooltip("The colour of a reply in the log.")]
        public Color replyColor = new Color32(0x9a, 0xa4, 0xb1, 0xff);

        [Tooltip("How far a notch of the mouse wheel scrolls the log, in design units, whichever input system reads the " +
                 "wheel. The Scroll's Scroll Sensitivity follows it.")]
        public float wheelStep = 81f;

        private readonly List<string> rowTexts = new List<string>();
        private readonly StringBuilder entryText = new StringBuilder();
        private readonly StringBuilder entryBody = new StringBuilder();
        private IReadOnlyList<StoryFlowTemplateOptionButton> rows = Array.Empty<StoryFlowTemplateOptionButton>();
        private StoryFlowTemplatePointerArea pointerArea;
        private bool showEnd;
        private int revealRow = -1;
        private bool entriesReported;

        protected override IReadOnlyList<Selectable> OptionControls => rows;

        // The jump to the end and a row scrolling into view wait for LateUpdate, which lays the Scroll out first.
        protected override bool Busy => showEnd || revealRow >= 0;

        protected override void Awake()
        {
            base.Awake();
            if (scroll == null) return;
            pointerArea = scroll.GetComponent<StoryFlowTemplatePointerArea>();
            if (pointerArea == null) pointerArea = scroll.gameObject.AddComponent<StoryFlowTemplatePointerArea>();
            MatchWheelStep();
        }

        protected override void ShowState(StoryFlowDialogueState state, StoryFlowTemplateShow how)
        {
            rowTexts.Clear();
            foreach (var option in ButtonOptions(state)) rowTexts.Add(StoryFlowTemplateText.Collapse(option.Text));
            // Shown before its rows, so a row's label wakes before the base sets it.
            if (options != null) options.gameObject.SetActive(rowTexts.Count > 0);
            rows = ShowRows(options, rowTexts, Numbered);
            if (continueHint != null) continueHint.SetActive(CanAdvanceNow());
            showEnd = true;
        }

        protected override void OnLogChanged()
        {
            ShowLog(storyFlowComponent != null ? storyFlowComponent.DialogueLog : null);
        }

        protected override void OnHighlightChanged(int index)
        {
            revealRow = index;
        }

        protected override bool PointerOverScrollable() =>
            pointerArea != null && pointerArea.PointerInside && CanScroll();

        protected override void LateUpdate()
        {
            base.LateUpdate();
            MatchWheelStep();
            if (!showEnd && revealRow < 0) return;
            if (scroll != null && scroll.content != null)
            {
                // The Scroll lays its content out and shows or hides its bar, which takes its width from the content.
                LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)scroll.transform);
                if (showEnd) scroll.verticalNormalizedPosition = 0f;
                if (revealRow >= 0 && revealRow < rows.Count && rows[revealRow] != null) ScrollIntoView((RectTransform)rows[revealRow].transform);
            }
            showEnd = false;
            revealRow = -1;
        }

        // A notch scrolls wheelStep through either input system's module: the Scroll multiplies the lines the module
        // reports for a notch, one through the legacy input manager and six through Input System 1.7 on Windows.
        private void MatchWheelStep()
        {
            if (scroll == null) return;
            var events = EventSystem.current;
            float sensitivity = wheelStep / StoryFlowTemplateInput.WheelLinesPerNotch(events != null ? events.currentInputModule : null);
            if (!Mathf.Approximately(scroll.scrollSensitivity, sensitivity)) scroll.scrollSensitivity = sensitivity;
        }

        private static string Numbered(int index, string text) => (index + 1).ToString(CultureInfo.InvariantCulture) + ". " + text;

        // Draws the log's entries, oldest first: an entry already showing the same text is left alone.
        private void ShowLog(IReadOnlyList<StoryFlowDialogueLogEntry> entries)
        {
            if (log == null) return;
            var model = log.Find("EntryTemplate");
            var template = model != null ? model.GetComponent<TMP_Text>() : null;
            if (template == null)
            {
                if (!entriesReported)
                {
                    entriesReported = true;
                    Debug.LogError($"[StoryFlow] The dialogue template '{name}' has no hidden EntryTemplate under {log.name} holding a " +
                                   "TextMeshPro text, which its log entries copy, so it shows no log.");
                }
                return;
            }
            if (model.gameObject.activeSelf) model.gameObject.SetActive(false);
            int count = entries != null ? entries.Count : 0;
            // Shown before its entries, so an entry wakes before its text is set; with none the Log takes no space.
            log.gameObject.SetActive(count > 0);
            var previous = model;
            for (int i = 0; i < count; i++)
            {
                string entryName = "Entry" + (i + 1);
                var place = log.Find(entryName);
                var entry = place != null ? place.GetComponent<TMP_Text>() : null;
                if (entry == null)
                {
                    entry = Instantiate(template, log);
                    entry.name = entryName;
                }
                int at = entry.transform.GetSiblingIndex();
                int after = previous.GetSiblingIndex();
                if (at != after + 1) entry.transform.SetSiblingIndex(at < after ? after : after + 1);
                previous = entry.transform;
                entry.gameObject.SetActive(true);
                entry.richText = true;
                entry.parseCtrlCharacters = false;
                string text = EntryText(entries[i]);
                if (entry.text != text) entry.text = text;
            }
            for (int i = count + 1; ; i++)
            {
                var extra = log.Find("Entry" + i);
                if (extra == null) break;
                extra.gameObject.SetActive(false);
            }
            showEnd = true;
        }

        // An entry as rich text in which only the template's own tags are markup: story text goes through Literal.
        private string EntryText(StoryFlowDialogueLogEntry entry)
        {
            entryText.Clear();
            if (entry.Kind == StoryFlowDialogueLogEntryKind.Reply)
            {
                entryText.Append("<i><color=#").Append(ColorUtility.ToHtmlStringRGBA(replyColor)).Append('>')
                    .Append(StoryFlowTemplateText.Literal(Breaks(entry.Text))).Append("</color></i>");
                return entryText.ToString();
            }
            if (!string.IsNullOrEmpty(entry.Speaker))
            {
                entryText.Append("<b><color=#").Append(ColorUtility.ToHtmlStringRGBA(speakerColor)).Append('>')
                    .Append(StoryFlowTemplateText.Literal(entry.Speaker.ToUpperInvariant())).Append("</color></b>");
                if (speakerGap > 0f) entryText.Append("<space=").Append(speakerGap.ToString("0.###", CultureInfo.InvariantCulture)).Append('>');
            }
            // The line's text blocks follow its text, each on a line of its own; an empty part takes none.
            entryBody.Clear();
            if (!string.IsNullOrEmpty(entry.Text)) entryBody.Append(entry.Text);
            foreach (var block in entry.Blocks)
            {
                if (string.IsNullOrEmpty(block)) continue;
                if (entryBody.Length > 0) entryBody.Append('\n');
                entryBody.Append(block);
            }
            entryText.Append(StoryFlowTemplateText.Literal(Breaks(entryBody.ToString())));
            return entryText.ToString();
        }

        // Each line break as one line feed, which TextMeshPro breaks on.
        private static string Breaks(string text) =>
            string.IsNullOrEmpty(text) ? "" : text.Replace("\r\n", "\n").Replace('\r', '\n');

        private RectTransform View => scroll.viewport != null ? scroll.viewport : (RectTransform)scroll.transform;

        // Whether the Scroll's content is taller than its view, which shows the bar.
        private bool CanScroll() =>
            scroll != null && scroll.content != null && scroll.content.rect.height - View.rect.height > 0.01f;

        // Scrolls as little as it takes to show the row whole; a row outside the Scroll needs none.
        private void ScrollIntoView(RectTransform row)
        {
            var content = scroll.content;
            if (!row.IsChildOf(content) || !row.gameObject.activeInHierarchy) return;
            var corners = new Vector3[4];
            row.GetWorldCorners(corners);
            // In the content's space, whose origin is its top: how far below that top the row starts and ends.
            float top = -content.InverseTransformPoint(corners[1]).y;
            float bottom = -content.InverseTransformPoint(corners[0]).y;
            float view = View.rect.height;
            float offset = content.anchoredPosition.y;
            float wanted = Mathf.Max(Mathf.Min(offset, top), bottom - view);
            wanted = Mathf.Clamp(wanted, 0f, Mathf.Max(0f, content.rect.height - view));
            if (Mathf.Abs(wanted - offset) > 0.001f) content.anchoredPosition = new Vector2(content.anchoredPosition.x, wanted);
        }
    }
}
