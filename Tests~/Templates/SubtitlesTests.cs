using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using StoryFlow.Data;
using StoryFlow.UI.Templates;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace StoryFlow.Tests
{
    /// <summary>
    /// The Subtitles template's prefab (Resources/StoryFlow/Templates/StoryFlowSubtitles) against StoryFlow Editor's
    /// build sheet for it (docs/ui-parity/build-sheet-subtitles-side-log.md in the editor's repository), staged at 1920
    /// du. A real component walks the parity story as the parity contract walks it, with the template's own buttons:
    /// ShowReplies twice, a click on Option1, a hover and Enter on the next line's Option1, then Back. At each state
    /// every part shown sits where the sheet's section 5 measured it, with the engine footer (ShowReplies, Leave, Back),
    /// and every other part is absent. Then made-up lines: ShowReplies on a line waiting for its voice, story text that
    /// looks like markup, white space and a long word, one, ten and input options. Last the template's lifetime.
    /// </summary>
    public class SubtitlesTests : TemplateTestKit
    {
        private const string Prefab = "StoryFlow/Templates/StoryFlowSubtitles";

        // The parts the parity contract measures for Subtitles; Line, ShowReplies and Leave are sized by their text.
        private static readonly string[] Parts =
            { "Line", "Options", "Option1", "Option2", "Option3", "Option4", "Option5", "Option6", "Back", "ShowReplies", "Leave" };
        private static readonly string[] TextSized = { "Line", "ShowReplies", "Leave" };

        // The sheet's section 5 at 1920x1080 with the engine footer: ShowReplies, Leave 24 to its right, Back 8 further.
        private static readonly float[] Line = { 510, 971, 900, 47 };
        private static readonly float[] ShowReplies = { 1630, 1037, 110, 22 };
        private static readonly float[] Leave = { 1764, 1037, 92, 22 };
        private static readonly float[] Back = { 1864, 1032, 32, 32 };

        private static Dictionary<string, float[]> Rows(int count, float top)
        {
            var rows = new Dictionary<string, float[]> { ["Options"] = new[] { 680, top, 560, count * 40 + (count - 1) * 5f } };
            for (int i = 0; i < count; i++) rows["Option" + (i + 1)] = new[] { 680, top + i * 45f, 560, 40 };
            return rows;
        }

        private static Dictionary<string, float[]> With(Dictionary<string, float[]> parts, Dictionary<string, float[]> more)
        {
            var all = new Dictionary<string, float[]>(parts);
            foreach (var pair in more) all[pair.Key] = pair.Value;
            return all;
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
            Assert.That(scaler.screenMatchMode, Is.EqualTo(CanvasScaler.ScreenMatchMode.MatchWidthOrHeight));
            Assert.That(scaler.matchWidthOrHeight, Is.EqualTo(1f));
            Assert.That(prefab.GetComponent<GraphicRaycaster>(), Is.Not.Null);
            var ui = prefab.GetComponent<StoryFlowSubtitlesUI>();
            Assert.That(ui.frame, Is.SameAs(prefab.GetComponent<CanvasGroup>()), "the frame is the root's CanvasGroup");
            Assert.That(Find(ui, "Stage").GetComponent<StoryFlowTemplateStage>(), Is.Not.Null);
            foreach (var part in new[] { "Line", "LineText", "Options", "OptionTemplate", "ShowReplies", "Leave", "Back" })
                Assert.That(Find(Find(ui, "Stage"), part), Is.Not.Null, part + " under the Stage");
            Assert.That(ui.backButton.name, Is.EqualTo("Back"));
            Assert.That(ui.leaveButton.name, Is.EqualTo("Leave"));
            foreach (var button in new Selectable[] { ui.backButton, ui.leaveButton, Find(ui, "ShowReplies").GetComponent<Button>() })
                Assert.That(button.navigation.mode, Is.EqualTo(Navigation.Mode.None), button.name + " is never selected");
            Assert.That(Find(ui, "OptionTemplate").gameObject.activeSelf, Is.False, "the OptionTemplate is hidden");

            var line = Find(ui, "LineText").GetComponent<TMP_Text>();
            Assert.That(line.font.name, Is.EqualTo("Rubik-Regular SDF"));
            Assert.That(line.fontSharedMaterial.name, Is.EqualTo("Rubik-Regular SDF Shadow"), "the Line wears the shadow");
            Assert.That(line.fontSize, Is.EqualTo(22.67f).Within(0.001f));
            AssertColor(line.color, Hex("fcfeff"), 0.5f / 255f, "the Line's text");
            Assert.That(line.richText, Is.False);
            var row = Find(ui, "OptionTemplate").GetComponent<StoryFlowTemplateOptionButton>();
            Assert.That(row.label.fontSize, Is.EqualTo(20f));
            Assert.That(row.label.fontSharedMaterial.name, Is.EqualTo("Rubik-Regular SDF Material"), "the rows' text has no shadow");
            AssertColor(row.normalTextColor, Hex("fcfdfe"), 0.5f / 255f, "the rows' text");
            AssertColor(row.colors.normalColor, Hex("8291a266"), 0.5f / 255f, "the rows' fill");
            AssertColor(row.colors.selectedColor, Hex("8291a2a6"), 0.5f / 255f, "the highlighted row's fill");
            AssertColor(row.colors.pressedColor, Hex("8291a2a6"), 0.5f / 255f, "a pressed row's fill");
            var icon = Find(row, "Icon").GetComponent<Image>();
            Assert.That(icon.sprite.name, Is.EqualTo("option-icon"));
            Assert.That(((RectTransform)icon.transform).rect.size, Is.EqualTo(new Vector2(20f, 20f)));
            foreach (var corner in new[] { ui.backButton, ui.leaveButton })
            {
                AssertColor(corner.colors.highlightedColor, Hex("ffffff1a"), 0.5f / 255f, corner.name + "'s hover fill");
                AssertColor(corner.colors.pressedColor, corner.colors.normalColor, 0f, corner.name + " pressed looks as normal");
            }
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
            var component = Start(Import("parity"), BuiltInUIStyle.Subtitles);
            var ui = (StoryFlowSubtitlesUI)component.DialogueUI;
            Stage(ui, 1920f);
            var line = Find(ui, "LineText").GetComponent<TMP_Text>();
            var showReplies = Find(ui, "ShowReplies").GetComponent<Button>();
            var label = Find(ui, "ShowRepliesLabel").GetComponent<TMP_Text>();
            var plain = new Dictionary<string, float[]> { ["Line"] = Line, ["ShowReplies"] = ShowReplies, ["Leave"] = Leave };
            var chosen = new Dictionary<string, float[]> { ["Line"] = Line, ["Leave"] = Leave, ["Back"] = Back };
            yield return WaitSettled(ui);
            Assert.That(NodeOf(component), Is.EqualTo(Narration));
            AssertParts(ui, "narration", plain);
            Assert.That(line.text, Is.EqualTo("The rain had not stopped since morning."), "narration shows the line alone");
            Assert.That(label.text, Is.EqualTo("Skip line"), "narration: ShowReplies reads Skip line");

            Click(showReplies);
            Assert.That(NodeOf(component), Is.EqualTo(Speaker), "a click on ShowReplies goes on once");
            yield return WaitSettled(ui);
            AssertParts(ui, "speaker", With(plain, new Dictionary<string, float[]> { ["Back"] = Back }));
            Assert.That(line.text, Is.EqualTo("Mara: You came back. I was starting to think you wouldn't."), "Speaker: line");
            Assert.That(label.text, Is.EqualTo("Skip line"), "speaker: ShowReplies reads Skip line");

            Click(showReplies);
            Assert.That(NodeOf(component), Is.EqualTo(Options3), "ShowReplies goes on to the three options");
            Assert.That(Drawn(showReplies), Is.False, "ShowReplies hides as the options show, at once");
            yield return WaitSettled(ui);
            AssertParts(ui, "options-3", With(Rows(3, 775), chosen));
            Assert.That(line.text, Is.EqualTo("Mara: So, what now?"));
            Assert.That(RowTexts(ui), Is.EqualTo(new[] { "Tell me what happened.", "I brought what you asked for.", "We should leave before dark." }));

            Click(Find(ui, "Option1"));
            Assert.That(NodeOf(component), Is.EqualTo(Options6), "a click on Option1 chooses it");
            yield return WaitSettled(ui);
            AssertParts(ui, "options-6", With(Rows(6, 640), chosen));
            Assert.That(line.text, Is.EqualTo("Mara: Then choose carefully."));
            Assert.That(RowTexts(ui), Is.EqualTo(new[] { "Stay here.", "Head for the river.", "Ask about the letter.", "Check the door.", "Wait for Ren.", "Say nothing." }));

            Hover(Find(ui, "Option1"));
            Assert.That(ui.PressKey(StoryFlowTemplateKey.Enter), Is.True, "Enter chooses the hovered row");
            Assert.That(NodeOf(component), Is.EqualTo(Last));
            Assert.That(LastReply(component), Is.EqualTo("Stay here."));
            yield return WaitSettled(ui);
            AssertParts(ui, "log", With(plain, new Dictionary<string, float[]> { ["Back"] = Back }));
            Assert.That(line.text, Is.EqualTo("Ren: Whatever you decide, decide it now."));
            Assert.That(label.text, Is.EqualTo("Skip line"), "log: ShowReplies reads Skip line");

            Click(ui.backButton);
            Assert.That(NodeOf(component), Is.EqualTo(Options6), "a click on Back goes back to the six options");
            yield return WaitSettled(ui);
            AssertParts(ui, "back", With(Rows(6, 640), chosen));
            Assert.That(line.text, Is.EqualTo("Mara: Then choose carefully."));

            Click(ui.leaveButton);
            Assert.That(component.IsDialogueActive(), Is.False, "a click on Leave ends the dialogue");
        }

        // The sheet's pressed row is its hovered one: a row held down draws the hover fill and text.
        [UnityTest]
        public IEnumerator AHeldRowDrawsItsHoverLook()
        {
            var (component, ui) = Staged();
            yield return WaitSettled(ui);
            var showReplies = Find(ui, "ShowReplies").GetComponent<Button>();
            Click(showReplies);
            yield return WaitSettled(ui);
            Click(showReplies);
            yield return WaitSettled(ui);
            Assert.That(NodeOf(component), Is.EqualTo(Options3));
            var row = Find(ui, "Option2").GetComponent<StoryFlowTemplateOptionButton>();
            Hover(row);
            var lit = row.targetGraphic.canvasRenderer.GetColor();
            AssertColor(lit, row.colors.selectedColor, 0.5f / 255f, "hovered, the row draws its lit fill");
            AssertButtonLook(row, StoryFlowButtonLook.Hover, lit, Hex("fcfdfe"), "hovered");
            Press(row);
            AssertButtonLook(row, StoryFlowButtonLook.Pressed, lit, Hex("fcfdfe"), "held down, the hover fill and text still");
            Release(row);
            AssertButtonLook(row, StoryFlowButtonLook.Hover, lit, Hex("fcfdfe"), "let go");
        }

        // ---------------------------------------------------------------------------------------------------------
        // Made-up lines
        // ---------------------------------------------------------------------------------------------------------

        // ShowReplies shows only on a line a click goes on from, and reads Skip line there.
        [UnityTest]
        public IEnumerator ShowRepliesShowsOnlyOnALineThatGoesOn()
        {
            var (component, ui) = Staged();
            yield return WaitSettled(ui);
            var showReplies = Find(ui, "ShowReplies").GetComponent<Button>();
            var stage = Find(ui, "Stage");

            var stuck = Said("Nothing leads on.");
            stuck.CanAdvance = false;
            ui.HandleDialogueUpdated(stuck);
            yield return WaitSettled(ui);
            Assert.That(Drawn(showReplies), Is.False, "a line that can't go on shows no ShowReplies");

            var voiced = Said("Listen.");
            voiced.AudioAdvanceOnEnd = true;
            ui.HandleDialogueUpdated(voiced);
            yield return WaitSettled(ui);
            Assert.That(Drawn(showReplies), Is.False, "a line waiting for its voice without skip shows no ShowReplies");
            Click(stage);
            Assert.That(ui.PressKey(StoryFlowTemplateKey.Space), Is.False);
            Assert.That(NodeOf(component), Is.EqualTo(Narration), "and neither a Stage click nor Space goes on");

            voiced.AudioAllowSkip = true;
            ui.HandleDialogueUpdated(voiced);
            yield return WaitSettled(ui);
            Assert.That(Drawn(showReplies), Is.True, "once its voice may be skipped ShowReplies shows");
            AssertNear(RectOf(showReplies), ShowReplies, 4f, "where the sheet puts it");
            Assert.That(Find(ui, "ShowRepliesLabel").GetComponent<TMP_Text>().text, Is.EqualTo("Skip line"));
            Click(showReplies);
            Assert.That(NodeOf(component), Is.EqualTo(Speaker), "and a click on it goes on");
        }

        // Story text shows as written: markup is text, white space collapses and a long word wraps inside the Line.
        [UnityTest]
        public IEnumerator StoryTextShowsAsWrittenCollapsedAndWrapped()
        {
            var (_, ui) = Staged();
            yield return WaitSettled(ui);
            var line = Find(ui, "LineText").GetComponent<TMP_Text>();

            const string markup = "<b>x</b> {y} <color=red>z</color> <noparse>w</noparse> \\n";
            ui.HandleDialogueUpdated(Said(markup, null, markup));
            yield return WaitSettled(ui);
            line.ForceMeshUpdate();
            Assert.That(line.GetParsedText(), Is.EqualTo(markup), "a line that looks like markup shows exactly its characters");
            var row = Find(Find(ui, "Option1"), "Text").GetComponent<TMP_Text>();
            row.ForceMeshUpdate();
            Assert.That(row.GetParsedText(), Is.EqualTo(markup), "so does an option");

            ui.HandleDialogueUpdated(Said("  One\n\ntwo   three\t\tfour \r\n", "Mara", "Go\n  on. "));
            yield return WaitSettled(ui);
            line.ForceMeshUpdate();
            Assert.That(line.text, Is.EqualTo("Mara: One two three four"), "line breaks and runs of white space collapse");
            Assert.That(line.textInfo.lineCount, Is.EqualTo(1));
            Assert.That(RowTexts(ui), Is.EqualTo(new[] { "Go on." }), "in an option too");

            var word = new string('W', 300);
            ui.HandleDialogueUpdated(Said(word));
            yield return WaitSettled(ui);
            line.ForceMeshUpdate();
            Assert.That(line.GetParsedText(), Is.EqualTo(word), "a 300-character word shows whole");
            int visible = 0;
            for (int i = 0; i < line.textInfo.characterCount; i++)
                if (line.textInfo.characterInfo[i].isVisible) visible++;
            Assert.That(visible, Is.EqualTo(300), "every character drawn");
            Assert.That(line.textInfo.lineCount, Is.GreaterThan(1), "it wraps onto several lines");
            var box = RectOf(Find(ui, "Line"));
            Assert.That(box[0], Is.EqualTo(510f).Within(2f), "the Line keeps its x");
            Assert.That(box[2], Is.EqualTo(900f).Within(2f), "and its 900");
            Assert.That(box[1] + box[3], Is.EqualTo(1018f).Within(2f), "and its bottom");
            Assert.That(line.textBounds.size.x, Is.LessThanOrEqualTo(880.01f), "the text wraps inside the Line's 880 du of text");
            var text = RectOf(line);
            Assert.That(box[3], Is.EqualTo(text[3] + 20f).Within(0.5f), "the Line grows to hold every line");
            Assert.That(text[3], Is.GreaterThanOrEqualTo(line.textInfo.lineCount * 26f), "with room for each");
        }

        // One and ten options give that many rows, stacked 45 apart above the Line; an option with an input type is never drawn.
        [UnityTest]
        public IEnumerator EachShownOptionGetsARowAndInputOptionsNone()
        {
            var (_, ui) = Staged();
            yield return WaitSettled(ui);

            ui.HandleDialogueUpdated(Said("Pick.", null, "Only."));
            yield return WaitSettled(ui);
            AssertRows(ui, 1, "one option");

            var ten = Enumerable.Range(1, 10).Select(i => "Option " + i + ".").ToArray();
            ui.HandleDialogueUpdated(Said("Pick.", null, ten));
            yield return WaitSettled(ui);
            AssertRows(ui, 10, "ten options");
            Assert.That(RowTexts(ui), Is.EqualTo(ten));

            var mixed = Said("Name yourself.", null, "A.", "Your name", "B.", "C.");
            mixed.Options[1].InputType = "string";
            mixed.Options[3].InputType = "button";
            ui.HandleDialogueUpdated(mixed);
            yield return WaitSettled(ui);
            AssertRows(ui, 3, "an input option");
            Assert.That(RowTexts(ui), Is.EqualTo(new[] { "A.", "B.", "C." }), "the input option is never drawn");
        }

        // ---------------------------------------------------------------------------------------------------------
        // Lifetime
        // ---------------------------------------------------------------------------------------------------------

        [UnityTest]
        public IEnumerator TheStyleMakesOneSubtitlesKeptAcrossDialoguesAndDestroyedWithTheComponent()
        {
            var component = Start(Import("parity"), BuiltInUIStyle.Subtitles);
            var made = component.DialogueUI;
            Assert.That(made, Is.InstanceOf<StoryFlowSubtitlesUI>(), "the style makes the Subtitles template");
            Assert.That(made.IsBoundTo(component), Is.True);
            Assert.That(made.transform.parent, Is.Null, "as a root");
            Assert.That(made.gameObject.scene, Is.EqualTo(SceneManager.GetActiveScene()), "of the active scene");
            Assert.That(All<StoryFlowSubtitlesUI>().Length, Is.EqualTo(1), "one instance");
            component.StopDialogue();
            component.StartDialogue();
            Assert.That(component.DialogueUI, Is.SameAs(made), "kept across dialogues");
            Assert.That(All<StoryFlowSubtitlesUI>().Length, Is.EqualTo(1), "still one instance");
            Object.Destroy(made.gameObject);
            yield return null;
            Assert.That(component.DialogueUI == null, Is.True, "destroyed as by a scene load, the component's UI reads null");
            LogAssert.Expect(LogType.Warning, Restarted);
            component.StartDialogue();
            var next = component.DialogueUI;
            Assert.That(next != null && next != made, Is.True, "the next start makes another");
            Object.Destroy(component.gameObject);
            yield return null;
            Assert.That(next == null, Is.True, "destroyed with its component");
            Assert.That(All<StoryFlowSubtitlesUI>(), Is.Empty);
        }

        [UnityTest]
        public IEnumerator ASceneSubtitlesAssignedToTheComponentShowsTheDialogueAndOutlivesIt()
        {
            var ui = Object.Instantiate(Resources.Load<GameObject>(Prefab)).GetComponent<StoryFlowSubtitlesUI>();
            var component = Start(Import("parity"), BuiltInUIStyle.Subtitles, ui);
            Assert.That(component.DialogueUI, Is.SameAs(ui), "the assigned template");
            Assert.That(All<StoryFlowSubtitlesUI>().Length, Is.EqualTo(1), "and no other");
            Stage(ui, 1920f);
            yield return WaitSettled(ui);
            Assert.That(Find(ui, "LineText").GetComponent<TMP_Text>().text, Is.EqualTo("The rain had not stopped since morning."));
            AssertNear(RectOf(Find(ui, "Line")), Line, 4f, "the Line");
            Assert.That(Drawn(Find(ui, "Line")), Is.True, "shows the dialogue");
            Object.Destroy(component.gameObject);
            yield return null;
            Assert.That(ui != null, Is.True, "and outlives its component");
            yield return null;
            Assert.That(ui != null, Is.True);
        }

        // ---------------------------------------------------------------------------------------------------------
        // The Inspector
        // ---------------------------------------------------------------------------------------------------------

#if UNITY_EDITOR
        // Unity's ButtonEditor draws a Button's own fields only; the template buttons' editor adds the label and the
        // four text colours, so restyling them needs no Debug mode.
        [Test]
        public void TheOptionButtonInspectorShowsTheLabelAndTheTextColours()
        {
            var row = Find(Resources.Load<GameObject>(Prefab).transform, "OptionTemplate").GetComponent<StoryFlowTemplateOptionButton>();
            var editor = UnityEditor.Editor.CreateEditor(row);
            try
            {
                Assert.That(editor.GetType().BaseType?.FullName, Is.EqualTo("UnityEditor.UI.ButtonEditor"), "a ButtonEditor, so the Button's fields stay");
                var inspector = editor.CreateInspectorGUI();
                Assert.That(inspector, Is.Not.Null);
                Assert.That(UnityEngine.UIElements.UQueryExtensions.Query<UnityEngine.UIElements.IMGUIContainer>(inspector).ToList(),
                    Has.Count.EqualTo(1), "the Button's own fields, drawn by ButtonEditor");
                var fields = UnityEngine.UIElements.UQueryExtensions.Query<UnityEditor.UIElements.PropertyField>(inspector).ToList();
                Assert.That(fields.Select(field => field.bindingPath),
                    Is.EqualTo(new[] { "label", "normalTextColor", "hoverTextColor", "pressedTextColor", "disabledTextColor" }));
                foreach (var field in fields)
                    Assert.That(editor.serializedObject.FindProperty(field.bindingPath), Is.Not.Null, field.bindingPath);
            }
            finally
            {
                Object.DestroyImmediate(editor);
            }
        }
#endif

        // ---------------------------------------------------------------------------------------------------------
        // Helpers
        // ---------------------------------------------------------------------------------------------------------

        // A Subtitles the style made for a component on the parity story, started and staged at 1920 du.
        private (StoryFlowComponent component, StoryFlowSubtitlesUI ui) Staged()
        {
            var component = Start(Import("parity"), BuiltInUIStyle.Subtitles);
            var ui = (StoryFlowSubtitlesUI)component.DialogueUI;
            Stage(ui, 1920f);
            return (component, ui);
        }

        // The text each shown row reads, Option1 first.
        private static List<string> RowTexts(StoryFlowSubtitlesUI ui)
        {
            var texts = new List<string>();
            for (int i = 1; ; i++)
            {
                var row = Find(ui, "Option" + i);
                if (row == null || !row.gameObject.activeSelf) return texts;
                texts.Add(Find(row, "Text").GetComponent<TMP_Text>().text);
            }
        }

        // count rows drawn, 40 tall and 45 apart with the last 66 above the Line; no row past them.
        private static void AssertRows(StoryFlowSubtitlesUI ui, int count, string because)
        {
            float top = 905f - (count * 40 + (count - 1) * 5f);
            foreach (var pair in Rows(count, top))
            {
                Assert.That(Drawn(Find(ui, pair.Key)), Is.True, because + ": " + pair.Key + " drawn");
                AssertNear(RectOf(Find(ui, pair.Key)), pair.Value, 2f, because + ": " + pair.Key);
            }
            Assert.That(Drawn(Find(ui, "Option" + (count + 1))), Is.False, because + ": no row past them");
        }

        // Every part in expected is drawn where it says, within 2 du or 4 for a box sized by its text; every other
        // part the parity contract measures is absent.
        private static void AssertParts(StoryFlowSubtitlesUI ui, string state, Dictionary<string, float[]> expected)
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
                AssertNear(RectOf(found), rect, TextSized.Contains(part) ? 4f : 2f, state + ": " + part);
            }
        }
    }
}
