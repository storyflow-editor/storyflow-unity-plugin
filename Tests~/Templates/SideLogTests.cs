using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using StoryFlow.Data;
using StoryFlow.UI.Templates;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
#if STORYFLOW_INPUT_SYSTEM && ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.UI;
#endif
using Object = UnityEngine.Object;

namespace StoryFlow.Tests
{
    /// <summary>
    /// The Side Log template's prefab (Resources/StoryFlow/Templates/StoryFlowSideLog) against StoryFlow Editor's build
    /// sheet for it (docs/ui-parity/build-sheet-subtitles-side-log.md in the editor's repository), staged at 1920 du. A
    /// real component walks the parity story as the parity contract walks it, with the template's own input: a click on
    /// the Continue twice, a click on Option1, a hover and Enter on the next line's Option1, then Back. At each state every
    /// part shown sits where the sheet's section 5 measured it, with Leave at the header's right end (E7), every other part
    /// is absent and the entries read what the component's log holds. Then made-up logs and lines: the entries as section
    /// 3 draws them, story text that looks like markup with its line breaks and a long word (Review Focus 2, E13), the
    /// Continue and the Options by the line, the rows' looks, a log too long for the panel (E15), a highlighted row
    /// scrolled into view and the mouse wheel (P7). Last a 4:3 stage, the Linear fills (U17) and the template's lifetime.
    /// </summary>
    public class SideLogTests : TemplateTestKit
    {
        private const string Prefab = "StoryFlow/Templates/StoryFlowSideLog";

        // The parts the parity contract measures for the Side Log; the Log is sized by its text.
        private static readonly string[] Parts =
            { "Panel", "Log", "Options", "Option1", "Option2", "Option3", "Option4", "Option5", "Option6", "Continue", "Back", "Leave" };

        // The sheet's section 5 at 1920x1080, with Leave at the header's [W - 56, 24] (E7).
        private static readonly float[] Panel = { 1280, 0, 640, 1080 };
        private static readonly float[] Back = { 1304, 24, 32, 32 };
        private static readonly float[] Leave = { 1864, 24, 32, 32 };
        private const float LineHeight = 27f;
        private const float Gap = 14f;

        // The parity walk's entries as the log reads them: a line's speaker in upper case before its text, a reply alone.
        private const string NarrationText = "The rain had not stopped since morning.";
        private const string SpeakerText = "You came back. I was starting to think you wouldn't.";

        // The template's own markup around story text, each colour as ColorUtility writes it.
        private static string Named(string speaker, string text) =>
            "<b><color=#E2B04AFF><noparse>" + speaker + "</noparse></color></b><space=11.33><noparse>" + text + "</noparse>";

        private static string Narrated(string text) => "<noparse>" + text + "</noparse>";

        private static string Replied(string text) => "<i><color=#9AA4B1FF><noparse>" + text + "</noparse></color></i>";

        // A parity state's parts on the 1920 stage: the Panel and Leave; Back when back; the Log logHeight tall at the
        // column's top; under it, 14 below, rows option rows 40 tall with no gap or, with none, the Continue.
        private static Dictionary<string, float[]> State(float logHeight, int rows, bool back)
        {
            float under = 88f + logHeight + Gap;
            var parts = new Dictionary<string, float[]>
            {
                ["Panel"] = Panel,
                ["Log"] = new[] { 1312f, 88f, 576f, logHeight },
                ["Leave"] = Leave,
            };
            if (back) parts["Back"] = Back;
            if (rows == 0) parts["Continue"] = new[] { 1312f, under, 32f, 32f };
            else
            {
                parts["Options"] = new[] { 1312f, under, 576f, rows * 40f };
                for (int i = 0; i < rows; i++) parts["Option" + (i + 1)] = new[] { 1312f, under + i * 40f, 576f, 40f };
            }
            return parts;
        }

        // ---------------------------------------------------------------------------------------------------------
        // The prefab
        // ---------------------------------------------------------------------------------------------------------

        [Test]
        public void ThePrefabIsAnOverlayCanvasWithTheSheetsLook()
        {
            var prefab = Resources.Load<GameObject>(Prefab);
            Assert.That(prefab, Is.Not.Null, "Resources/" + Prefab);
            var canvas = prefab.GetComponent<Canvas>();
            Assert.That(canvas.renderMode, Is.EqualTo(RenderMode.ScreenSpaceOverlay));
            Assert.That(canvas.sortingOrder, Is.EqualTo(100));
            var scaler = prefab.GetComponent<CanvasScaler>();
            Assert.That(scaler.uiScaleMode, Is.EqualTo(CanvasScaler.ScaleMode.ScaleWithScreenSize));
            Assert.That(scaler.referenceResolution, Is.EqualTo(new Vector2(1920f, 1080f)));
            Assert.That(scaler.matchWidthOrHeight, Is.EqualTo(1f));
            var ui = prefab.GetComponent<StoryFlowSideLogUI>();
            Assert.That(ui, Is.Not.Null, "the root holds the Side Log");
            Assert.That(ui.frame, Is.SameAs(prefab.GetComponent<CanvasGroup>()), "the frame is the root's CanvasGroup");
            Assert.That(ui.lineFade, Is.EqualTo(0f), "lines appear whole, with no fade (sheet 1)");
            Assert.That(ui.optionsFade, Is.EqualTo(0f), "options show at once (sheet 3, Options)");
            var stage = Find(ui, "Stage");
            Assert.That(stage.GetComponent<StoryFlowTemplateStage>(), Is.Not.Null);
            foreach (var part in new[] { "Panel", "Header", "Back", "Leave", "Scroll", "Log", "EntryTemplate", "Options", "OptionTemplate", "Continue" })
                Assert.That(Find(stage, part), Is.Not.Null, part + " under the Stage");
            Assert.That(ui.backButton.name, Is.EqualTo("Back"));
            Assert.That(ui.leaveButton.name, Is.EqualTo("Leave"));
            Assert.That(ui.log, Is.SameAs(Find(ui, "Log")));
            Assert.That(ui.options, Is.SameAs(Find(ui, "Options")));
            Assert.That(ui.continueHint, Is.SameAs(Find(ui, "Continue").gameObject));
            Assert.That(Find(ui, "EntryTemplate").gameObject.activeSelf, Is.False, "the EntryTemplate is hidden");
            Assert.That(Find(ui, "OptionTemplate").gameObject.activeSelf, Is.False, "the OptionTemplate is hidden");

            var panel = Find(ui, "Panel");
            AssertColor(panel.GetComponent<Image>().color, Hex("080a0ed9"), 0.5f / 255f, "the Panel's fill");
            Assert.That(panel.GetComponent<RectMask2D>(), Is.Not.Null, "the Panel clips");
            AssertColor(panel.GetComponent<StoryFlowTemplateBackdrop>().color, Hex("080a0ed9"), 0.5f / 255f, "the Panel is its fills' backdrop (U17)");

            var scroll = ui.scroll;
            Assert.That(scroll, Is.SameAs(Find(ui, "Scroll").GetComponent<ScrollRect>()));
            Assert.That(scroll.vertical, Is.True);
            Assert.That(scroll.horizontal, Is.False);
            Assert.That(scroll.movementType, Is.EqualTo(ScrollRect.MovementType.Clamped));
            Assert.That(scroll.verticalScrollbarVisibility, Is.EqualTo(ScrollRect.ScrollbarVisibility.AutoHideAndExpandViewport), "E15");
            Assert.That(scroll.verticalScrollbar, Is.Not.Null);
            Assert.That(scroll.verticalScrollbar.navigation.mode, Is.EqualTo(Navigation.Mode.None), "the bar is never selected");
            AssertColor(scroll.verticalScrollbar.handleRect.GetComponent<Image>().color, Hex("7a7a7a"), 0.5f / 255f, "the thumb");
            Assert.That(scroll.scrollSensitivity, Is.GreaterThan(1f), "a notch of the wheel scrolls by lines, not a du");

            var entry = Find(ui, "EntryTemplate").GetComponent<TMP_Text>();
            Assert.That(entry.font.name, Is.EqualTo("Rubik-Regular SDF"));
            Assert.That(entry.fontSize, Is.EqualTo(22.67f).Within(0.001f));
            AssertColor(entry.color, Hex("e6e9ee"), 0.5f / 255f, "an entry's text");
            Assert.That(entry.richText, Is.True, "for the template's own markup");
            Assert.That(entry.font.italicStyle, Is.EqualTo(25), "italic slants by Play's 0.25 (sheet 7.1)");
            Assert.That(entry.font.fontWeightTable[7].regularTypeface.name, Is.EqualTo("Rubik-Bold SDF"), "bold is the Bold file (sheet 7.2)");
            AssertColor(ui.speakerColor, Hex("e2b04a"), 0.5f / 255f, "a speaker's name");
            AssertColor(ui.replyColor, Hex("9aa4b1"), 0.5f / 255f, "a reply");
            Assert.That(ui.speakerGap, Is.EqualTo(11.33f).Within(0.001f));

            var row = Find(ui, "OptionTemplate").GetComponent<StoryFlowTemplateOptionButton>();
            Assert.That(row.label.font.name, Is.EqualTo("Rubik-Regular SDF"));
            Assert.That(row.label.fontSize, Is.EqualTo(22.67f).Within(0.001f));
            AssertColor(row.normalTextColor, Hex("e2b04a"), 0.5f / 255f, "the rows' text");
            AssertColor(row.hoverTextColor, Hex("e2b04a"), 0.5f / 255f, "a hovered row's text");
            AssertColor(row.disabledTextColor, Hex("e2b04a80"), 0.5f / 255f, "a disabled row's text");
            AssertColor(row.colors.normalColor, Color.clear, 0.5f / 255f, "a row has no fill");
            AssertColor(row.colors.highlightedColor, Hex("ffffff0f"), 0.5f / 255f, "a hovered row's fill");
            AssertColor(row.colors.pressedColor, Hex("ffffff0f"), 0.5f / 255f, "a pressed row's fill");
            AssertColor(row.colors.selectedColor, Hex("ffffff0f"), 0.5f / 255f, "the highlighted row's fill (sheet 7.6)");
            var go = Find(ui, "Continue").GetComponent<Image>();
            Assert.That(go.sprite.name, Is.EqualTo("continue"));
            Assert.That(go.preserveAspect, Is.True);
            foreach (var corner in new[] { ui.backButton, ui.leaveButton })
            {
                Assert.That(corner.navigation.mode, Is.EqualTo(Navigation.Mode.None), corner.name + " is never selected");
                AssertColor(corner.colors.highlightedColor, Hex("ffffff1a"), 0.5f / 255f, corner.name + "'s hover fill");
                AssertColor(corner.colors.pressedColor, corner.colors.normalColor, 0f, corner.name + " pressed looks as normal (E10)");
            }
            Assert.That(Find(ui.leaveButton, "LeaveIcon").GetComponent<Image>().sprite.name, Is.EqualTo("leave"));
            Assert.That(Find(ui.backButton, "BackIcon").GetComponent<Image>().sprite.name, Is.EqualTo("back"));
            // A Linear project converts each colour block once: the Image under it stays opaque.
            foreach (var selectable in prefab.GetComponentsInChildren<Selectable>(true))
                if (selectable.transition == Selectable.Transition.ColorTint && selectable.targetGraphic != null)
                    Assert.That(selectable.targetGraphic.color.a, Is.EqualTo(1f), selectable.name + "'s tinted fill is opaque");
        }

        // ---------------------------------------------------------------------------------------------------------
        // The parity walk
        // ---------------------------------------------------------------------------------------------------------

        [UnityTest]
        public IEnumerator TheParityWalkShowsEveryPartWhereTheSheetMeasuredIt()
        {
            var component = Start(Import("parity"), BuiltInUIStyle.SideLog);
            var ui = (StoryFlowSideLogUI)component.DialogueUI;
            Stage(ui, 1920f);
            var go = Find(ui, "Continue");
            yield return WaitSettled(ui);
            Assert.That(NodeOf(component), Is.EqualTo(Narration));
            AssertParts(ui, "narration", State(27, 0, false));
            AssertLog(ui, component, "narration", Narrated(NarrationText));

            ClickThrough(go);
            Assert.That(NodeOf(component), Is.EqualTo(Speaker), "a click on the Continue reaches the Stage and goes on (E11)");
            yield return WaitSettled(ui);
            AssertParts(ui, "speaker", State(95, 0, true));
            AssertLog(ui, component, "speaker", Narrated(NarrationText), Named("MARA", SpeakerText));
            Assert.That(Entries(ui)[1].textInfo.lineCount, Is.EqualTo(2), "Mara's entry wraps onto two lines");
            var mara = Entries(ui)[1].textInfo;
            Assert.That(mara.characterInfo[mara.lineInfo[1].firstCharacterIndex].origin, Is.EqualTo(mara.characterInfo[0].origin).Within(0.01f),
                "its second line starts back at the column's left edge, under the name");

            ClickThrough(go);
            Assert.That(NodeOf(component), Is.EqualTo(Options3));
            yield return WaitSettled(ui);
            AssertParts(ui, "options-3", State(136, 3, true));
            AssertLog(ui, component, "options-3", Narrated(NarrationText), Named("MARA", SpeakerText), Named("MARA", "So, what now?"));
            Assert.That(RowTexts(ui), Is.EqualTo(new[] { "1. Tell me what happened.", "2. I brought what you asked for.", "3. We should leave before dark." }));

            Click(Find(ui, "Option1"));
            Assert.That(NodeOf(component), Is.EqualTo(Options6), "a click on Option1 chooses it");
            yield return WaitSettled(ui);
            AssertParts(ui, "options-6", State(218, 6, true));
            AssertLog(ui, component, "options-6", Narrated(NarrationText), Named("MARA", SpeakerText), Named("MARA", "So, what now?"),
                Replied("Tell me what happened."), Named("MARA", "Then choose carefully."));
            Assert.That(RowTexts(ui), Is.EqualTo(new[] { "1. Stay here.", "2. Head for the river.", "3. Ask about the letter.", "4. Check the door.", "5. Wait for Ren.", "6. Say nothing." }));

            Hover(Find(ui, "Option1"));
            Assert.That(ui.PressKey(StoryFlowTemplateKey.Enter), Is.True, "Enter chooses the hovered row");
            Assert.That(NodeOf(component), Is.EqualTo(Last));
            Assert.That(LastReply(component), Is.EqualTo("Stay here."));
            yield return WaitSettled(ui);
            AssertParts(ui, "log", State(300, 0, true));
            AssertLog(ui, component, "log", Narrated(NarrationText), Named("MARA", SpeakerText), Named("MARA", "So, what now?"),
                Replied("Tell me what happened."), Named("MARA", "Then choose carefully."), Replied("Stay here."),
                Named("REN", "Whatever you decide, decide it now."));

            Click(ui.backButton);
            Assert.That(NodeOf(component), Is.EqualTo(Options6), "a click on Back goes back to the six options");
            yield return WaitSettled(ui);
            AssertParts(ui, "back", State(218, 6, true));
            AssertLog(ui, component, "back", Narrated(NarrationText), Named("MARA", SpeakerText), Named("MARA", "So, what now?"),
                Replied("Tell me what happened."), Named("MARA", "Then choose carefully."));

            Click(ui.leaveButton);
            Assert.That(component.IsDialogueActive(), Is.False, "a click on Leave ends the dialogue");
        }

        // ---------------------------------------------------------------------------------------------------------
        // Entries
        // ---------------------------------------------------------------------------------------------------------

        // Section 3's entries: a line's name in upper case in Rubik-Bold #e2b04a, 11.33 before its text, then its text
        // and its text blocks each on a line of its own (an empty one takes none) in Rubik-Regular #e6e9ee, 27 a line
        // and 14 apart; narration with no name; a reply alone, slanted, in #9aa4b1. An empty log hides the Log.
        [UnityTest]
        public IEnumerator EntriesAreDrawnAsTheSheetSays()
        {
            var (_, ui) = Staged();
            yield return WaitSettled(ui);
            ShowLog(ui, LoggedLine(1, "The rain fell."), LoggedLine(2, "You came back.", "Mara"), LoggedReply(3, "Tell me what happened."),
                LoggedLine(4, "It began at the mill.", "Ren", "The mill burned down.", "", "Nobody saw who did it."));
            yield return WaitSettled(ui);
            var shown = Entries(ui);
            Assert.That(shown.Select(entry => entry.text), Is.EqualTo(new[]
            {
                Narrated("The rain fell."), Named("MARA", "You came back."), Replied("Tell me what happened."),
                Named("REN", "It began at the mill.\nThe mill burned down.\nNobody saw who did it."),
            }));
            Assert.That(shown.Select(entry => entry.name), Is.EqualTo(new[] { "Entry1", "Entry2", "Entry3", "Entry4" }));
            Assert.That(shown.Select(entry => RectOf(entry)[3]), Is.EqualTo(new[] { 27f, 27f, 27f, 81f }).Within(0.5f), "27 a line");
            for (int i = 1; i < shown.Count; i++)
                Assert.That(RectOf(shown[i])[1] - (RectOf(shown[i - 1])[1] + RectOf(shown[i - 1])[3]), Is.EqualTo(Gap).Within(0.01f), "14 apart");
            foreach (var entry in shown)
            {
                Assert.That(RectOf(entry)[0], Is.EqualTo(1312f).Within(0.01f), entry.name + " at the column's left");
                Assert.That(RectOf(entry)[2], Is.EqualTo(576f).Within(0.01f), entry.name + " across the column");
            }

            var line = shown[1];
            line.ForceMeshUpdate();
            Assert.That(line.GetParsedText(), Is.EqualTo("MARAYou came back."), "the gap is space, not a character");
            var info = line.textInfo.characterInfo;
            for (int i = 0; i < 4; i++)
            {
                Assert.That(info[i].fontAsset.name, Is.EqualTo("Rubik-Bold SDF"), "the name is drawn from Rubik-Bold");
                AssertColor(info[i].color, Hex("e2b04a"), 0.5f / 255f, "the name's colour");
            }
            for (int i = 4; i < line.textInfo.characterCount; i++)
            {
                Assert.That(info[i].fontAsset.name, Is.EqualTo("Rubik-Regular SDF"), "the text is drawn from Rubik-Regular");
                AssertColor(info[i].color, Hex("e6e9ee"), 0.5f / 255f, "the text's colour");
                Assert.That(info[i].style & FontStyles.Italic, Is.EqualTo(FontStyles.Normal), "the text is upright");
            }
            Assert.That(info[4].origin - info[3].xAdvance, Is.EqualTo(11.33f).Within(0.05f), "11.33 du between the name and the text");

            var reply = shown[2];
            reply.ForceMeshUpdate();
            Assert.That(reply.GetParsedText(), Is.EqualTo("Tell me what happened."));
            for (int i = 0; i < reply.textInfo.characterCount; i++)
            {
                Assert.That(reply.textInfo.characterInfo[i].style & FontStyles.Italic, Is.EqualTo(FontStyles.Italic), "a reply is slanted");
                Assert.That(reply.textInfo.characterInfo[i].fontAsset.name, Is.EqualTo("Rubik-Regular SDF"));
                AssertColor(reply.textInfo.characterInfo[i].color, Hex("9aa4b1"), 0.5f / 255f, "a reply's colour");
            }
            shown[3].ForceMeshUpdate();
            Assert.That(shown[3].textInfo.lineCount, Is.EqualTo(3), "each text block on a line of its own");

            ShowLog(ui, LoggedLine(1, "Short again."));
            yield return WaitSettled(ui);
            Assert.That(Entries(ui).Select(entry => entry.text), Is.EqualTo(new[] { Narrated("Short again.") }), "a shorter log hides the rest");
            ShowLog(ui);
            yield return WaitSettled(ui);
            Assert.That(Entries(ui), Is.Empty);
            Assert.That(Drawn(Find(ui, "Log")), Is.False, "an empty log hides the Log");
            AssertNear(RectOf(Find(ui, "Continue")), new[] { 1312f, 88f, 32f, 32f }, 2f, "and what follows it moves up");
        }

        // Review Focus 2 and E13: story text shows exactly as written, in an entry, a reply and a row after its number.
        // An entry keeps its line breaks and runs of spaces, a CRLF as one break, and a long word wraps inside the column.
        [UnityTest]
        public IEnumerator StoryTextShowsAsWrittenWithItsBreaks()
        {
            var (_, ui) = Staged();
            yield return WaitSettled(ui);
            const string markup = "<b>x</b> </noparse> <color=red>";
            ShowLog(ui, LoggedLine(1, markup, "Mara"), LoggedReply(2, markup), LoggedLine(3, markup), LoggedLine(4, "x", "<i>Ren</noparse>"));
            ui.HandleDialogueUpdated(Said("Pick.", null, markup));
            yield return WaitSettled(ui);
            var shown = Entries(ui);
            foreach (var entry in shown) entry.ForceMeshUpdate();
            Assert.That(shown[0].GetParsedText(), Is.EqualTo("MARA" + markup), "a line that looks like markup shows exactly its characters");
            Assert.That(shown[1].GetParsedText(), Is.EqualTo(markup), "so does a reply");
            Assert.That(shown[2].GetParsedText(), Is.EqualTo(markup), "and narration");
            Assert.That(shown[3].GetParsedText(), Is.EqualTo("<I>REN</NOPARSE>x"), "and a speaker's name");
            AssertColor(shown[0].textInfo.characterInfo[shown[0].textInfo.characterCount - 1].color, Hex("e6e9ee"), 0.5f / 255f,
                "the text's own colour tag colours nothing");
            var row = Find(Find(ui, "Option1"), "Text").GetComponent<TMP_Text>();
            row.ForceMeshUpdate();
            Assert.That(row.GetParsedText(), Is.EqualTo("1. " + markup), "and a row, after its number");

            const string breaks = "One\nTwo\n\nThree  four\r\nfive";
            ShowLog(ui, LoggedLine(1, breaks, "Mara"));
            yield return WaitSettled(ui);
            var only = Entries(ui).Single();
            only.ForceMeshUpdate();
            Assert.That(only.GetParsedText(), Is.EqualTo("MARA" + "One\nTwo\n\nThree  four\nfive"), "line breaks and spaces kept, a CRLF as one break");
            Assert.That(only.textInfo.lineCount, Is.EqualTo(5));
            // TextMeshPro's line is Rubik's 1.185 em, 26.86 du, where Chromium rounds its line box to 27.
            Assert.That(RectOf(only)[3], Is.EqualTo(5 * LineHeight).Within(1f), "a line apiece, 27 each");

            var word = new string('W', 300);
            ShowLog(ui, LoggedLine(1, word, "Mara"));
            yield return WaitSettled(ui);
            only = Entries(ui).Single();
            only.ForceMeshUpdate();
            Assert.That(only.GetParsedText(), Is.EqualTo("MARA" + word), "a 300-character word shows whole");
            Assert.That(only.textInfo.lineCount, Is.GreaterThan(1), "it wraps onto several lines");
            Assert.That(only.textBounds.size.x, Is.LessThanOrEqualTo(576.01f), "inside the column");
            Assert.That(RectOf(only)[3] / only.textInfo.lineCount, Is.EqualTo(LineHeight).Within(0.2f), "27 a line");
        }

        // ---------------------------------------------------------------------------------------------------------
        // The Continue and the Options
        // ---------------------------------------------------------------------------------------------------------

        // Section 0.6 and the graph: the Continue shows 14 under the Log only on a line with no options that a click goes
        // on from; the Options show only while the line has options, numbered, 576 by 40 and touching, their labels
        // from x 1324. A long option wraps and grows its row, 27 a line.
        [UnityTest]
        public IEnumerator TheContinueAndTheOptionsFollowTheLine()
        {
            var (component, ui) = Staged();
            yield return WaitSettled(ui);
            var go = Find(ui, "Continue");
            var options = Find(ui, "Options");
            var under = new[] { 1312f, 88f + LineHeight + Gap };

            var stuck = Said("Nothing leads on.");
            stuck.CanAdvance = false;
            ui.HandleDialogueUpdated(stuck);
            yield return WaitSettled(ui);
            Assert.That(Drawn(go), Is.False, "a line that can't go on shows no Continue");
            Assert.That(Drawn(options), Is.False, "and a line without options no Options");
            ClickThrough(go);
            Assert.That(NodeOf(component), Is.EqualTo(Narration), "and a click goes nowhere");

            var voiced = Said("Listen.");
            voiced.AudioAdvanceOnEnd = true;
            ui.HandleDialogueUpdated(voiced);
            yield return WaitSettled(ui);
            Assert.That(Drawn(go), Is.False, "a line waiting for its voice without skip shows no Continue");
            voiced.AudioAllowSkip = true;
            ui.HandleDialogueUpdated(voiced);
            yield return WaitSettled(ui);
            Assert.That(Drawn(go), Is.True, "once its voice may be skipped the Continue shows");
            AssertNear(RectOf(go), new[] { under[0], under[1], 32f, 32f }, 2f, "14 under the Log at the column's left edge");

            var longText = "I brought what you asked for, though it cost me far more than I want to say out loud to anyone here.";
            ui.HandleDialogueUpdated(Said("Which?", "Mara", "Left.", longText, "Right."));
            yield return WaitSettled(ui);
            Assert.That(Drawn(go), Is.False, "a line with options shows no Continue");
            Assert.That(Drawn(options), Is.True, "but the Options");
            Assert.That(RowTexts(ui), Is.EqualTo(new[] { "1. Left.", "2. " + longText, "3. Right." }));
            var rows = new[] { Find(ui, "Option1"), Find(ui, "Option2"), Find(ui, "Option3") };
            var label = Find(rows[1], "Text").GetComponent<TMP_Text>();
            label.ForceMeshUpdate();
            Assert.That(label.textInfo.lineCount, Is.EqualTo(2), "the long option wraps");
            AssertNear(RectOf(rows[0]), new[] { 1312f, under[1], 576f, 40f }, 0.5f, "Option1, 14 under the Log");
            AssertNear(RectOf(rows[1]), new[] { 1312f, under[1] + 40f, 576f, 2 * LineHeight }, 0.5f, "Option2 grows to its two lines");
            AssertNear(RectOf(rows[2]), new[] { 1312f, under[1] + 40f + 2 * LineHeight, 576f, 40f }, 0.5f, "Option3 right under it");
            var first = RectOf(Find(rows[0], "Text"));
            Assert.That(first[0], Is.EqualTo(1324f).Within(0.5f), "the label starts at x 1324");
            Assert.That(first[2], Is.EqualTo(552f).Within(0.5f), "and ends 12 short of its row's right edge");
            Assert.That(first[1] + first[3] / 2f, Is.EqualTo(under[1] + 20f).Within(0.5f), "centred in the row");
        }

        // Task 4 review Minor 3: the template looks at each Graphic once, so one added after the start lets its clicks
        // through from the next line on, while the Stage and the rows keep theirs.
        [UnityTest]
        public IEnumerator AGraphicAddedLaterLetsItsClicksThroughFromTheNextLine()
        {
            var (_, ui) = Staged();
            yield return WaitSettled(ui);
            var added = new GameObject("Added", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            added.transform.SetParent(Find(ui, "Header"), false);
            Assert.That(added.raycastTarget, Is.True);
            ui.HandleDialogueUpdated(Said("Next.", null, "A.", "B."));
            yield return WaitSettled(ui);
            Assert.That(added.raycastTarget, Is.False, "the next line lets its clicks through to the Stage");
            Assert.That(Find(ui, "Stage").GetComponent<StoryFlowTemplateStage>().raycastTarget, Is.True, "the Stage takes them");
            Assert.That(Find(ui, "Option2").GetComponent<Image>().raycastTarget, Is.True, "and a row keeps its own");
            Assert.That(ui.scroll.GetComponent<Image>().raycastTarget, Is.True, "and so does the Scroll, for the wheel");
        }

        // ---------------------------------------------------------------------------------------------------------
        // Scrolling and the wheel
        // ---------------------------------------------------------------------------------------------------------

        // E15 and section 1's scrolling, on the revisit story with Again chosen 29 times: thirty lines and their replies
        // overflow the panel, which shows the bar 6 wide along its right edge and gives the log 570 of its 576. The Scroll
        // is at its end, the last line and the rows inside the Panel and the Scroll. A scroll the player gives stays until
        // the next change, which jumps back to the end.
        [UnityTest]
        public IEnumerator ALongLogShowsItsEndWithTheBarTakingItsWidth()
        {
            var (component, ui) = Revisited();
            yield return ChooseAgain(ui, 29);
            var scroll = ui.scroll;
            var shown = Entries(ui);
            Assert.That(component.DialogueLog.Count, Is.EqualTo(59), "thirty lines and twenty-nine replies");
            Assert.That(shown.Count, Is.EqualTo(59), "an entry each");
            var bar = scroll.verticalScrollbar;
            Assert.That(Drawn(bar), Is.True, "the log overflows and shows the bar");
            AssertNear(RectOf(bar), new[] { 1914f, 56f, 6f, 1024f }, 0.5f, "6 wide along the panel's right edge for the Scroll's height");
            Assert.That(RectOf(Find(ui, "Log"))[2], Is.EqualTo(570f).Within(0.01f), "while shown the bar takes its width from the log");
            AssertAtEnd(scroll, "after 30 lines");
            var panel = RectOf(Find(ui, "Panel"));
            var view = RectOf(scroll);
            foreach (var part in new Component[] { shown.Last(), Find(ui, "Option1"), Find(ui, "Option2") })
            {
                Assert.That(Inside(RectOf(part), panel), Is.True, part.name + " inside the Panel: " + string.Join(", ", RectOf(part)));
                Assert.That(Inside(RectOf(part), view), Is.True, part.name + " inside the Scroll");
            }
            Assert.That(RectOf(Find(ui, "Option2"))[1] + 40f, Is.EqualTo(1048f).Within(0.5f), "the column's padding of 32 under the rows");

            Hover(scroll);
            float end = scroll.content.anchoredPosition.y;
            WheelOver(scroll, 1f);
            float up = scroll.content.anchoredPosition.y;
            Assert.That(up, Is.LessThan(end), "the wheel scrolls the log up");
            yield return null;
            yield return null;
            Assert.That(scroll.content.anchoredPosition.y, Is.EqualTo(up).Within(0.01f), "and the scroll stays while nothing changes");
            Unhover(scroll);

            Assert.That(ui.PressKey(StoryFlowTemplateKey.Digit1), Is.True, "Again");
            yield return WaitSettled(ui);
            AssertAtEnd(scroll, "the next change jumps back to the end");

            ShowLog(ui, LoggedLine(1, "Short again."));
            yield return WaitSettled(ui);
            Assert.That(Drawn(bar), Is.False, "a log that fits again hides the bar");
            Assert.That(RectOf(Find(ui, "Log"))[2], Is.EqualTo(576f).Within(0.01f), "and gives the log back its 576");
        }

        // A row the highlight moves to scrolls into view whole and no further; a row in view already leaves the scroll.
        [UnityTest]
        public IEnumerator AHighlightedRowScrollsIntoView()
        {
            var (_, ui) = Revisited();
            yield return ChooseAgain(ui, 29);
            var scroll = ui.scroll;
            var view = RectOf(scroll);
            scroll.verticalNormalizedPosition = 1f;
            yield return null;
            Assert.That(Inside(RectOf(Find(ui, "Option1")), view), Is.False, "scrolled up, the rows are below the view");
            Assert.That(ui.PressKey(StoryFlowTemplateKey.Down), Is.True);
            yield return WaitSettled(ui);
            var row = RectOf(Find(ui, "Option1"));
            Assert.That(Inside(row, view), Is.True, "Down highlights Option1 and scrolls it into view: " + string.Join(", ", row));
            Assert.That(view[1] + view[3] - (row[1] + row[3]), Is.EqualTo(0f).Within(0.5f), "its bottom on the Scroll's, no further");
            Assert.That(ui.PressKey(StoryFlowTemplateKey.Down), Is.True);
            yield return WaitSettled(ui);
            row = RectOf(Find(ui, "Option2"));
            Assert.That(view[1] + view[3] - (row[1] + row[3]), Is.EqualTo(0f).Within(0.5f), "Option2 comes up whole and no further");
            float kept = scroll.content.anchoredPosition.y;
            Assert.That(ui.PressKey(StoryFlowTemplateKey.Up), Is.True);
            yield return WaitSettled(ui);
            Assert.That(scroll.content.anchoredPosition.y, Is.EqualTo(kept).Within(0.01f), "Up to Option1, whole in view, leaves the scroll");
            Assert.That(Events.currentSelectedGameObject, Is.EqualTo(Find(ui, "Option1").gameObject));
        }

        // P7: while the log can scroll, the wheel over it, rows included, only scrolls it and never moves the highlight,
        // at its end too; over the header strip (Back, Leave) and outside the panel it moves the highlight. With no bar
        // the wheel over the log moves the highlight.
        [UnityTest]
        public IEnumerator TheWheelScrollsALogThatCanScrollAndElseMovesTheHighlight()
        {
            var (_, ui) = Revisited();
            yield return ChooseAgain(ui, 29);
            var scroll = ui.scroll;
            var first = Find(ui, "Option1").gameObject;
            var second = Find(ui, "Option2").gameObject;
            Assert.That(ui.PressKey(StoryFlowTemplateKey.Down), Is.True);
            yield return WaitSettled(ui);
            Assert.That(Events.currentSelectedGameObject, Is.EqualTo(first));

            Hover(scroll);
            float end = scroll.content.anchoredPosition.y;
            WheelOver(Entries(ui)[40], 1f);
            ui.Scroll(1f);
            Assert.That(scroll.content.anchoredPosition.y, Is.LessThan(end), "over the log the wheel scrolls it up");
            Assert.That(Events.currentSelectedGameObject, Is.EqualTo(first), "and leaves the highlight alone");
            WheelOver(Entries(ui)[40], -1f);
            ui.Scroll(-1f);
            Assert.That(scroll.content.anchoredPosition.y, Is.EqualTo(end).Within(0.01f), "back down to its end");
            WheelOver(Find(ui, "Option1"), -1f);
            ui.Scroll(-1f);
            Assert.That(scroll.content.anchoredPosition.y, Is.EqualTo(end).Within(0.01f), "at its end the wheel over a row moves nothing");
            Assert.That(Events.currentSelectedGameObject, Is.EqualTo(first), "and still leaves the highlight alone");
            Unhover(scroll);

            Hover(ui.leaveButton);
            ui.Scroll(-1f);
            Assert.That(Events.currentSelectedGameObject, Is.EqualTo(second), "over the header the wheel moves the highlight");
            Unhover(ui.leaveButton);
            ui.Scroll(1f);
            Assert.That(Events.currentSelectedGameObject, Is.EqualTo(first), "outside the panel too");
            Assert.That(scroll.content.anchoredPosition.y, Is.EqualTo(end).Within(0.01f), "without scrolling the log");

            // The parity story's three options fit: no bar, and the wheel over the log moves the highlight.
            var (_, fits) = Staged();
            yield return WaitSettled(fits);
            fits.HandleDialogueUpdated(Said("Pick.", null, "A.", "B.", "C."));
            yield return WaitSettled(fits);
            Assert.That(Drawn(fits.scroll.verticalScrollbar), Is.False, "a log that fits shows no bar");
            Hover(fits.scroll);
            float top = fits.scroll.content.anchoredPosition.y;
            WheelOver(Entries(fits)[0], -1f);
            fits.Scroll(-1f);
            Assert.That(Events.currentSelectedGameObject, Is.EqualTo(Find(fits, "Option1").gameObject), "with no bar the wheel over the log moves the highlight");
            Assert.That(fits.scroll.content.anchoredPosition.y, Is.EqualTo(top).Within(0.01f), "and scrolls nothing");
            Unhover(fits.scroll);
        }

        // One notch of the wheel scrolls the log three of its lines, 81 du, through the legacy input manager's module: the
        // template's own canvas, an overlay, with the module's raycast finding the Scroll under the pointer.
        [UnityTest]
        public IEnumerator ANotchOfTheLegacyWheelScrollsTheLog81()
        {
            var (_, ui) = Revisited(overlay: true);
            yield return ChooseAgain(ui, 29);
            var input = UseScriptedLegacyInput();
            input.Position = ScreenMiddle(ui.scroll);
            yield return null;
            yield return null;
            float end = ui.scroll.content.anchoredPosition.y;
            input.Wheel = new Vector2(0f, 1f);
            yield return null;
            input.Wheel = Vector2.zero;
            yield return null;
            Assert.That(end - ui.scroll.content.anchoredPosition.y, Is.EqualTo(81f).Within(0.01f), "one notch up scrolls the log 81 du");
        }

#if STORYFLOW_INPUT_SYSTEM && ENABLE_INPUT_SYSTEM
        // The same notch through the Input System's UI module: a test mouse queues one notch, which Input System 1.7's
        // module hands on as 6 lines (a Windows notch is 120 there) and 1.8 on as its scrollDeltaPerTick lines (a notch
        // is the runtime's scrollWheelDeltaPerTick there). The log still scrolls 81 du.
        [UnityTest]
        public IEnumerator ANotchOfTheInputSystemWheelScrollsTheLog81()
        {
            var (_, ui) = Revisited(overlay: true);
            yield return ChooseAgain(ui, 29);
            var settings = InputSystem.settings;
            var background = settings.backgroundBehavior;
            var editorInput = settings.editorInputBehaviorInPlayMode;
            settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            var mouse = InputSystem.AddDevice<Mouse>();
            try
            {
                Events.gameObject.AddComponent<InputSystemUIInputModule>().AssignDefaultActions();
                var at = ScreenMiddle(ui.scroll);
                InputSystem.QueueStateEvent(mouse, new MouseState { position = at });
                yield return null;
                yield return null;
                float end = ui.scroll.content.anchoredPosition.y;
                float notch = OneNotch();
                TestContext.WriteLine("One notch reads as " + notch + " on the mouse.");
                InputSystem.QueueStateEvent(mouse, new MouseState { position = at, scroll = new Vector2(0f, notch) });
                yield return null;
                yield return null;
                Assert.That(end - ui.scroll.content.anchoredPosition.y, Is.EqualTo(81f).Within(0.01f), "one notch up scrolls the log 81 du");
            }
            finally
            {
                InputSystem.RemoveDevice(mouse);
                settings.backgroundBehavior = background;
                settings.editorInputBehaviorInPlayMode = editorInput;
            }
        }

        // What one notch of the wheel reads as on the mouse. Input System 1.8 on divides the scroll by its internal
        // InputSystem.scrollWheelDeltaPerTick, a property or a constant by platform; 1.7 has none and reads Windows' 120.
        private static float OneNotch()
        {
            const BindingFlags Internal = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
            var property = typeof(InputSystem).GetProperty("scrollWheelDeltaPerTick", Internal);
            if (property != null) return (float)property.GetValue(null);
            var field = typeof(InputSystem).GetField("scrollWheelDeltaPerTick", Internal);
            return field != null ? (float)field.GetValue(null) : 120f;
        }
#endif

        // ---------------------------------------------------------------------------------------------------------
        // Other stages, Linear and lifetime
        // ---------------------------------------------------------------------------------------------------------

        // Sheet 7.11: the panel is 640 du at every aspect ratio, so on a 4:3 stage it takes 44% at the right.
        [UnityTest]
        public IEnumerator ThePanelKeeps640OnAFourByThreeStage()
        {
            var component = Start(Import("parity"), BuiltInUIStyle.SideLog);
            var ui = (StoryFlowSideLogUI)component.DialogueUI;
            Stage(ui, 1440f);
            yield return WaitSettled(ui);
            AssertNear(RectOf(Find(ui, "Panel")), new[] { 800f, 0f, 640f, 1080f }, 0.5f, "the Panel");
            AssertNear(RectOf(Find(ui, "Log")), new[] { 832f, 88f, 576f, 27f }, 4f, "the Log");
            AssertNear(RectOf(ui.leaveButton), new[] { 1384f, 24f, 32f, 32f }, 0.5f, "Leave");
            AssertNear(RectOf(ui.backButton), new[] { 824f, 24f, 32f, 32f }, 0.5f, "Back keeps its place while hidden");
        }

        // U17: a Linear project converts the translucent fills over the panel, as sheet 7.4's table gives them.
        [Test]
        public void ALinearProjectMatchesTheFillsOverThePanel()
        {
            var ui = Object.Instantiate(Resources.Load<GameObject>(Prefab)).GetComponent<StoryFlowSideLogUI>();
            try
            {
                typeof(StoryFlowTemplateUI).GetMethod("MatchLinearFills", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(ui, null);
                AssertColor(Find(ui, "Panel").GetComponent<Image>().color, Hex("080a0ed9"), 1.5f / 255f, "the Panel, this dark, agrees in both spaces");
                var row = Find(ui, "OptionTemplate").GetComponent<StoryFlowTemplateOptionButton>();
                AssertColor(row.colors.highlightedColor, Hex("585b610f"), 1.5f / 255f, "a row's hover fill");
                AssertColor(row.colors.selectedColor, Hex("585b610f"), 1.5f / 255f, "the highlighted row's fill");
                AssertColor(ui.backButton.colors.highlightedColor, Hex("63656b1a"), 1.5f / 255f, "Back's hover fill");
                AssertColor(ui.leaveButton.colors.highlightedColor, Hex("63656b1a"), 1.5f / 255f, "Leave's hover fill");
                Assert.That(row.targetGraphic.color.a, Is.EqualTo(1f), "a tinted Image stays opaque");
            }
            finally
            {
                Object.DestroyImmediate(ui.gameObject);
            }
        }

        [UnityTest]
        public IEnumerator TheStyleMakesOneSideLogKeptAcrossDialoguesAndDestroyedWithTheComponent()
        {
            var component = Start(Import("parity"), BuiltInUIStyle.SideLog);
            var made = component.DialogueUI;
            Assert.That(made, Is.InstanceOf<StoryFlowSideLogUI>(), "the style makes the Side Log template");
            Assert.That(made.transform.parent, Is.Null, "as a root");
            Assert.That(made.gameObject.scene, Is.EqualTo(SceneManager.GetActiveScene()), "of the active scene");
            Assert.That(All<StoryFlowSideLogUI>().Length, Is.EqualTo(1), "one instance");
            component.StopDialogue();
            component.StartDialogue();
            Assert.That(component.DialogueUI, Is.SameAs(made), "kept across dialogues");
            Object.Destroy(component.gameObject);
            yield return null;
            Assert.That(made == null, Is.True, "destroyed with its component");
            Assert.That(All<StoryFlowSideLogUI>(), Is.Empty);
        }

        // ---------------------------------------------------------------------------------------------------------
        // Helpers
        // ---------------------------------------------------------------------------------------------------------

        // A Side Log the style made for a component on the parity story, started and staged at 1920 du.
        private (StoryFlowComponent component, StoryFlowSideLogUI ui) Staged()
        {
            var component = Start(Import("parity"), BuiltInUIStyle.SideLog);
            var ui = (StoryFlowSideLogUI)component.DialogueUI;
            Stage(ui, 1920f);
            return (component, ui);
        }

        // A Side Log the style made for a component on the revisit story, whose line A offers Again and On, started and
        // staged at 1920 du, or left on its own overlay canvas.
        private (StoryFlowComponent component, StoryFlowSideLogUI ui) Revisited(bool overlay = false)
        {
            var component = Start(Import("revisit"), BuiltInUIStyle.SideLog);
            var ui = (StoryFlowSideLogUI)component.DialogueUI;
            if (!overlay) Stage(ui, 1920f);
            return (component, ui);
        }

        // Once the template settles, chooses Again <paramref name="times"/> times, a frame apart, and waits for it to settle.
        private static IEnumerator ChooseAgain(StoryFlowSideLogUI ui, int times)
        {
            yield return WaitSettled(ui);
            for (int i = 0; i < times; i++)
            {
                Assert.That(ui.PressKey(StoryFlowTemplateKey.Digit1), Is.True, "Again, choice " + (i + 1));
                yield return null;
            }
            yield return WaitSettled(ui);
        }

        // Draws entries as the template draws the component's log, through its private ShowLog.
        private static void ShowLog(StoryFlowSideLogUI ui, params StoryFlowDialogueLogEntry[] entries)
            => typeof(StoryFlowSideLogUI).GetMethod("ShowLog", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(ui, new object[] { (IReadOnlyList<StoryFlowDialogueLogEntry>)entries });

        // The log's entries on screen, oldest first.
        private static List<TMP_Text> Entries(StoryFlowSideLogUI ui)
            => ui.log.Cast<Transform>().Where(child => child.gameObject.activeSelf && child.name != "EntryTemplate")
                .Select(child => child.GetComponent<TMP_Text>()).ToList();

        // The text each shown row reads, Option1 first.
        private static List<string> RowTexts(StoryFlowSideLogUI ui)
        {
            var texts = new List<string>();
            for (int i = 1; ; i++)
            {
                var row = Find(ui, "Option" + i);
                if (row == null || !row.gameObject.activeSelf) return texts;
                texts.Add(Find(row, "Text").GetComponent<TMP_Text>().text);
            }
        }

        // The entries read expected and each reads its entry of the component's log: a line's speaker in upper case and
        // its text, then its text blocks each on a line of its own, a reply's text alone.
        private static void AssertLog(StoryFlowSideLogUI ui, StoryFlowComponent component, string state, params string[] expected)
        {
            var shown = Entries(ui);
            Assert.That(shown.Select(entry => entry.text), Is.EqualTo(expected), state + ": the entries");
            var logged = component.DialogueLog.Select(entry =>
            {
                if (entry.Kind == StoryFlowDialogueLogEntryKind.Reply) return entry.Text;
                var body = string.Join("\n", new[] { entry.Text }.Concat(entry.Blocks).Where(part => !string.IsNullOrEmpty(part)));
                return string.IsNullOrEmpty(entry.Speaker) ? body : entry.Speaker.ToUpperInvariant() + body;
            }).ToList();
            foreach (var entry in shown) entry.ForceMeshUpdate();
            Assert.That(shown.Select(entry => entry.GetParsedText()), Is.EqualTo(logged), state + ": each entry reads the component's log");
        }

        // Every part in expected is drawn where it says, within 2 du or 4 for the Log; every other part the parity
        // contract measures is absent.
        private static void AssertParts(StoryFlowSideLogUI ui, string state, Dictionary<string, float[]> expected)
        {
            foreach (var part in Parts)
            {
                var found = Find(ui, part);
                if (!expected.TryGetValue(part, out var rect))
                {
                    Assert.That(Drawn(found), Is.False, state + ": " + part + " is absent");
                    continue;
                }
                Assert.That(Drawn(found), Is.True, state + ": " + part + " is drawn");
                AssertNear(RectOf(found), rect, part == "Log" ? 4f : 2f, state + ": " + part);
            }
        }

        private static void AssertAtEnd(ScrollRect scroll, string because)
        {
            float far = scroll.content.rect.height - scroll.viewport.rect.height;
            Assert.That(far, Is.GreaterThan(0f), because + ": the log overflows");
            Assert.That(scroll.content.anchoredPosition.y, Is.EqualTo(far).Within(0.01f), because + ": the Scroll is at its end");
        }

        private static bool Inside(float[] part, float[] box) =>
            part[0] >= box[0] - 0.01f && part[1] >= box[1] - 0.01f && part[0] + part[2] <= box[0] + box[2] + 0.01f && part[1] + part[3] <= box[1] + box[3] + 0.01f;
    }
}
