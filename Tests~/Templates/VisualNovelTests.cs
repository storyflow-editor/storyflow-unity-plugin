using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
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
    /// The Visual Novel template's prefab (Resources/StoryFlow/Templates/StoryFlowVisualNovel) against StoryFlow Editor's
    /// build sheet for it (docs/ui-parity/build-sheet-wheel-visual-novel.md in the editor's repository), staged at 1920
    /// du. A real component walks the parity story as the parity contract walks it, with the template's own input: a
    /// click on the Continue twice, a click on Option1, a hover and Enter on the next line's Option1, then Back. At each
    /// state every part shown sits where the sheet's section 6 measured it, with Back under Leave (E7), and every other
    /// part is absent. The story has no pictures, so the Background and the Portrait are absent there; made-up lines with
    /// pictures place them. Then the Line's text (Review Focus 2), the typewriter and the options after it (U6), Leave,
    /// Back and a restart while it types (Review Focus 4), the Continue, a stage narrower than the options (P8), a
    /// missing OptionTemplate (P12), a real pointer through the input module, the Linear fills (U17) and the lifetime.
    /// </summary>
    public class VisualNovelTests : TemplateTestKit
    {
        private const string Prefab = "StoryFlow/Templates/StoryFlowVisualNovel";

        // The parts the parity contract measures for the Visual Novel.
        private static readonly string[] Parts =
        {
            "Background", "Portrait", "TextBox", "Speaker", "Line", "Options",
            "Option1", "Option2", "Option3", "Option4", "Option5", "Option6", "Continue", "Back", "Leave",
        };

        // StoryFlow Editor's capture at 1920x1080: the box at least 300 tall along the bottom, padded 28 by 48, the Line
        // one 34 line at its top and the options' 900 column 14 under it, rows 40 tall and 4 apart; the box grows upward
        // past 300, with the plate on its top edge, Leave at the top of its right column with Back under it (E7) and the
        // Continue at the column's bottom.
        private const float BoxHeight = 300f;
        private const float LineHeight = 34f;
        private const float RowsTop = 14f;
        private static readonly float[] Continue = { 1840, 1020, 32, 32 };
        private const float PlateHeight = 44.004f;
        private const float MaraPlate = 101f;
        private const float RenPlate = 87f;

        // The parity walk's lines.
        private const string NarrationText = "The rain had not stopped since morning.";
        private const string SpeakerText = "You came back. I was starting to think you wouldn't.";
        private const string Options6Text = "Then choose carefully.";

        private readonly List<Object> made = new List<Object>();

        [TearDown]
        public void DestroyPictures()
        {
            foreach (var each in made)
                if (each != null) Object.Destroy(each);
            made.Clear();
        }

        // A parity state's parts on the 1920 stage: the TextBox, the Line and Leave; the plate plate du wide when the
        // line has a speaker; Back when back; rows option rows 40 tall and 4 apart in the box under the Line or, with
        // none, the Continue. Six rows grow the box to 364.
        private static Dictionary<string, float[]> State(float plate, int rows, bool back)
        {
            float list = rows > 0 ? 44f * rows - 4f : 0f;
            float height = Mathf.Max(BoxHeight, 56f + LineHeight + (rows > 0 ? RowsTop + list : 0f));
            float top = 1080f - height;
            var parts = new Dictionary<string, float[]>
            {
                ["TextBox"] = new[] { 0f, top, 1920f, height },
                ["Line"] = new[] { 48f, top + 28f, 1768f, LineHeight },
                ["Leave"] = new[] { 1840f, top + 28f, 32f, 32f },
            };
            if (plate > 0f) parts["Speaker"] = new[] { 48f, top - 22f, plate, PlateHeight };
            if (back) parts["Back"] = new[] { 1840f, top + 76f, 32f, 32f };
            if (rows == 0) parts["Continue"] = Continue;
            else
            {
                float first = top + 28f + LineHeight + RowsTop;
                parts["Options"] = new[] { 48f, first, 900f, list };
                for (int i = 0; i < rows; i++) parts["Option" + (i + 1)] = new[] { 48f, first + 44f * i, 900f, 40f };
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
            Assert.That(prefab.GetComponent<GraphicRaycaster>(), Is.Not.Null);
            var ui = prefab.GetComponent<StoryFlowVisualNovelUI>();
            Assert.That(ui, Is.Not.Null, "the root holds the Visual Novel");
            Assert.That(ui.frame, Is.SameAs(prefab.GetComponent<CanvasGroup>()), "the frame is the root's CanvasGroup");
            Assert.That(ui.fadeInDelay, Is.EqualTo(0.22f).Within(0.0001f), "the frame stays clear 0.22 s (sheet 1)");
            Assert.That(ui.fadeInDuration, Is.EqualTo(0.22f).Within(0.0001f), "then fades in over 0.22 s");
            Assert.That(ui.lineFade, Is.EqualTo(0f), "no line fade (sheet 1): the Line types");
            Assert.That(ui.optionsFade, Is.EqualTo(0.18f).Within(0.0001f), "the rows fade in over 180 ms (sheet 1)");
            Assert.That(ui.typeSpeed, Is.EqualTo(30f), "30 characters a second (sheet 3, Line)");
            var stage = Find(ui, "Stage");
            Assert.That(stage.GetComponent<StoryFlowTemplateStage>(), Is.Not.Null);
            Assert.That(stage.GetComponent<CanvasRenderer>(), Is.Not.Null, "the raycaster reads the Stage's CanvasRenderer");
            foreach (var part in new[] { "Background", "Portrait", "Picture", "Dock", "Options", "OptionTemplate", "TextBox", "Body", "LineArea", "Line", "Back", "Leave", "Continue", "Speaker", "SpeakerName" })
                Assert.That(Find(stage, part), Is.Not.Null, part + " under the Stage");
            Assert.That(ui.backButton.name, Is.EqualTo("Back"));
            Assert.That(ui.leaveButton.name, Is.EqualTo("Leave"));
            Assert.That(ui.lineText, Is.SameAs(Find(ui, "Line").GetComponent<TMP_Text>()));
            Assert.That(ui.background, Is.SameAs(Find(ui, "Background").GetComponent<Image>()));
            Assert.That(ui.portrait, Is.SameAs(Find(ui, "Portrait")));
            Assert.That(ui.portraitPicture, Is.SameAs(Find(ui, "Picture").GetComponent<Image>()));
            Assert.That(ui.speaker, Is.SameAs(Find(ui, "Speaker").gameObject));
            Assert.That(ui.speakerName, Is.SameAs(Find(ui, "SpeakerName").GetComponent<TMP_Text>()));
            Assert.That(ui.options, Is.SameAs(Find(ui, "Options")));
            Assert.That(ui.continueHint, Is.SameAs(Find(ui, "Continue").gameObject));
            Assert.That(Find(ui, "OptionTemplate").gameObject.activeSelf, Is.False, "the OptionTemplate is hidden");

            // Paint order: the Background, the Portrait, then the Dock: the box and the plate over it. The options sit in
            // the box's Body under the Line.
            var order = new[] { "Background", "Portrait", "Dock" }.Select(part => Find(stage, part).GetSiblingIndex()).ToList();
            Assert.That(order, Is.Ordered.Ascending, "sheet 2's paint order");
            Assert.That(Find(stage, "Background").parent, Is.SameAs(stage));
            var dock = Find(stage, "Dock");
            Assert.That(dock.parent, Is.SameAs(stage));
            Assert.That(Find(stage, "TextBox").parent, Is.SameAs(dock));
            Assert.That(Find(stage, "Speaker").parent, Is.SameAs(dock));
            Assert.That(Find(stage, "Speaker").GetSiblingIndex(), Is.GreaterThan(Find(stage, "TextBox").GetSiblingIndex()), "the plate over the box");
            var body = Find(stage, "Body");
            Assert.That(body.parent, Is.SameAs(Find(stage, "TextBox")), "the Body in the box");
            Assert.That(Find(stage, "LineArea").parent, Is.SameAs(body));
            Assert.That(Find(stage, "Options").parent, Is.SameAs(body), "the options in the box, under the Line");
            Assert.That(Find(stage, "Options").GetSiblingIndex(), Is.GreaterThan(Find(stage, "LineArea").GetSiblingIndex()));

            var fitter = ui.background.GetComponent<AspectRatioFitter>();
            Assert.That(fitter.aspectMode, Is.EqualTo(AspectRatioFitter.AspectMode.EnvelopeParent), "the Background covers the frame");
            Assert.That(ui.background.rectTransform.pivot, Is.EqualTo(new Vector2(0.5f, 0.5f)), "centred, cropped equally");
            Assert.That(ui.portraitPicture.rectTransform.pivot, Is.EqualTo(new Vector2(0.5f, 0f)), "the picture stands on its bottom centre (sheet 7.2)");

            var box = Find(ui, "TextBox");
            AssertColor(box.GetComponent<Image>().color, Hex("080a0ed1"), 0.5f / 255f, "the box's fill");
            Assert.That(box.GetComponent<RectMask2D>(), Is.Not.Null, "the box clips");
            Assert.That(Find(ui, "LineArea").GetComponent<RectMask2D>(), Is.Not.Null, "the line area clips");
            AssertColor(box.GetComponent<StoryFlowTemplateBackdrop>().color, Hex("080a0ed1"), 0.5f / 255f, "the box is Back's and Leave's backdrop (U17)");

            var line = ui.lineText;
            Assert.That(line.font.name, Is.EqualTo("Rubik-Regular SDF"));
            Assert.That(line.fontSize, Is.EqualTo(29.33f).Within(0.001f));
            AssertColor(line.color, Hex("f2f4f8"), 0.5f / 255f, "the Line's text");
            Assert.That(line.richText, Is.False, "story text is never markup");
            Assert.That(line.margin.z, Is.EqualTo(4f), "4 du short of its box (sheet 7.4)");
            Assert.That(line.overflowMode, Is.EqualTo(TextOverflowModes.Overflow), "nothing cut: the box grows with the Line");

            var plate = Find(ui, "Speaker").GetComponent<Image>();
            AssertColor(plate.color, Hex("e2b04a"), 0.5f / 255f, "the gold plate");
            var name = ui.speakerName;
            Assert.That(name.font.name, Is.EqualTo("Rubik-Bold SDF"), "the Bold file, never a synthetic bold (sheet 7.11)");
            Assert.That(name.fontSize, Is.EqualTo(26.67f).Within(0.001f));
            AssertColor(name.color, Hex("14171c"), 0.5f / 255f, "the name's colour");
            Assert.That(name.richText, Is.False);

            var row = Find(ui, "OptionTemplate").GetComponent<StoryFlowTemplateOptionButton>();
            Assert.That(row.label.font.name, Is.EqualTo("Rubik-Regular SDF"));
            Assert.That(row.label.fontSize, Is.EqualTo(24f).Within(0.001f));
            Assert.That(row.label.alignment, Is.EqualTo(TextAlignmentOptions.Left), "left aligned");
            AssertColor(row.normalTextColor, Hex("f2f4f8"), 0.5f / 255f, "the rows' text");
            AssertColor(row.hoverTextColor, Hex("14171c"), 0.5f / 255f, "a highlighted row's text");
            AssertColor(row.pressedTextColor, Hex("14171c"), 0.5f / 255f, "a pressed row's text");
            AssertColor(row.disabledTextColor, Hex("f2f4f866"), 0.5f / 255f, "a disabled row's text");
            AssertColor(row.colors.normalColor, Hex("ffffff12"), 0.5f / 255f, "a row's fill");
            AssertColor(row.colors.highlightedColor, Hex("e2b04a"), 0.5f / 255f, "a hovered row's fill, the plate's gold");
            AssertColor(row.colors.selectedColor, Hex("e2b04a"), 0.5f / 255f, "the highlighted row's fill");
            AssertColor(row.colors.pressedColor, Hex("c99a3c"), 0.5f / 255f, "a pressed row's fill");
            AssertColor(row.colors.disabledColor, Hex("ffffff08"), 0.5f / 255f, "a disabled row's fill");
            Assert.That(Find(row, "Icon"), Is.Null, "no icon");
            var rowStack = row.GetComponent<HorizontalLayoutGroup>();
            Assert.That(rowStack.padding.left, Is.EqualTo(16), "16 du either side of the text");
            Assert.That(rowStack.padding.right, Is.EqualTo(16));
            Assert.That(row.GetComponent<LayoutElement>().minHeight, Is.EqualTo(40f), "rows 40 tall");
            Assert.That(ui.options.GetComponent<VerticalLayoutGroup>().spacing, Is.EqualTo(4f), "4 apart");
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
            var (component, ui) = Staged();
            var go = Find(ui, "Continue");
            yield return WaitSettled(ui);
            Assert.That(NodeOf(component), Is.EqualTo(Narration));
            AssertParts(ui, "narration", State(0f, 0, false));
            AssertLine(ui, NarrationText, "narration");

            ClickThrough(go);
            Assert.That(NodeOf(component), Is.EqualTo(Speaker), "a click on the Continue reaches the Stage and goes on (E11)");
            yield return WaitSettled(ui);
            AssertParts(ui, "speaker", State(MaraPlate, 0, true));
            AssertLine(ui, SpeakerText, "speaker");
            Assert.That(ui.speakerName.text, Is.EqualTo("Mara"));

            ClickThrough(go);
            Assert.That(NodeOf(component), Is.EqualTo(Options3));
            yield return WaitSettled(ui);
            AssertParts(ui, "options-3", State(MaraPlate, 3, true));
            Assert.That(RowTexts(ui), Is.EqualTo(new[] { "Tell me what happened.", "I brought what you asked for.", "We should leave before dark." }));

            Click(Find(ui, "Option1"));
            Assert.That(NodeOf(component), Is.EqualTo(Options6), "a click on Option1 chooses it");
            yield return WaitSettled(ui);
            AssertParts(ui, "options-6", State(MaraPlate, 6, true));
            AssertLine(ui, Options6Text, "options-6");
            Assert.That(RowTexts(ui), Is.EqualTo(new[] { "Stay here.", "Head for the river.", "Ask about the letter.", "Check the door.", "Wait for Ren.", "Say nothing." }));

            Hover(Find(ui, "Option1"));
            Assert.That(ui.PressKey(StoryFlowTemplateKey.Enter), Is.True, "Enter chooses the hovered row");
            Assert.That(NodeOf(component), Is.EqualTo(Last));
            yield return WaitSettled(ui);
            AssertParts(ui, "log", State(RenPlate, 0, true));
            Assert.That(ui.speakerName.text, Is.EqualTo("Ren"));

            Click(ui.backButton);
            Assert.That(NodeOf(component), Is.EqualTo(Options6), "a click on Back goes back to the six options");
            yield return WaitSettled(ui);
            AssertParts(ui, "back", State(MaraPlate, 6, true));
            AssertLine(ui, Options6Text, "back");

            Click(ui.leaveButton);
            Assert.That(component.IsDialogueActive(), Is.False, "a click on Leave ends the dialogue");
        }

        // ---------------------------------------------------------------------------------------------------------
        // Background, Portrait and the plate
        // ---------------------------------------------------------------------------------------------------------

        // Sections 3 and 7.2: the Background covers the stage, centred; the Portrait is the 1026 square standing on the
        // stage's bottom centre, its picture contained in it and standing on its bottom edge. Narration hides the plate
        // and the Portrait, a speaker without a picture only the Portrait and a line without a picture the Background.
        [UnityTest]
        public IEnumerator ThePicturesAndThePlateFollowTheLine()
        {
            var (_, ui) = Staged();
            yield return WaitSettled(ui);
            var background = Find(ui, "Background");
            var portrait = Find(ui, "Portrait");
            var speaker = Find(ui, "Speaker");
            var picture = ui.portraitPicture;

            var tall = Said("You came back.", "Mara");
            tall.Character.Image = Picture(800, 1200);
            tall.Image = Picture(1920, 1080);
            ui.HandleDialogueUpdated(tall);
            yield return WaitSettled(ui);
            Assert.That(Drawn(background), Is.True, "a line with a picture shows the Background");
            Assert.That(ui.background.sprite, Is.SameAs(tall.Image));
            AssertNear(RectOf(background), new[] { 0f, 0f, 1920f, 1080f }, 0.5f, "a 16:9 picture covers the stage exactly");
            Assert.That(Drawn(portrait), Is.True, "a speaker with a picture shows the Portrait");
            AssertNear(RectOf(portrait), new[] { 447f, 54f, 1026f, 1026f }, 0.5f, "the Portrait's square");
            Assert.That(picture.sprite, Is.SameAs(tall.Character.Image));
            AssertNear(RectOf(picture), new[] { 618f, 54f, 684f, 1026f }, 0.5f, "Mara's 800x1200 picture draws 684x1026, centred (sheet 3)");
            Assert.That(Drawn(speaker), Is.True);

            var wide = Said("Look.", "Mara");
            wide.Character.Image = Picture(1600, 800);
            wide.Image = Picture(1000, 1000);
            ui.HandleDialogueUpdated(wide);
            yield return WaitSettled(ui);
            AssertNear(RectOf(picture), new[] { 447f, 567f, 1026f, 513f }, 0.5f, "a wide picture shrinks to the square's width and sits on its bottom edge");
            var covered = RectOf(background);
            Assert.That(covered[2], Is.EqualTo(covered[3]).Within(0.5f), "a square picture keeps its shape");
            AssertNear(covered, new[] { 0f, -420f, 1920f, 1920f }, 0.5f, "covering the stage, cropped equally above and below");

            var narration = Said("The rain fell.");
            ui.HandleDialogueUpdated(narration);
            yield return WaitSettled(ui);
            Assert.That(Drawn(speaker), Is.False, "narration hides the plate");
            Assert.That(Drawn(portrait), Is.False, "and the Portrait");
            Assert.That(Drawn(background), Is.False, "a line without a picture hides the Background");

            var plain = Said("Whatever you decide.", "Ren");
            plain.Image = Picture(1920, 1080);
            ui.HandleDialogueUpdated(plain);
            yield return WaitSettled(ui);
            Assert.That(Drawn(speaker), Is.True, "a speaker without a picture shows the plate");
            AssertNear(RectOf(speaker), new[] { 48f, 758f, RenPlate, PlateHeight }, 4f, "the plate straddles the box's top edge");
            Assert.That(Drawn(portrait), Is.False, "but no Portrait");
            Assert.That(Drawn(background), Is.True, "and the Background shows the line's picture");

            ui.OnBackgroundImageChanged(null);
            Assert.That(Drawn(background), Is.False, "a cleared background hides it");
            var set = Picture(1920, 1080);
            ui.OnBackgroundImageChanged(set);
            Assert.That(Drawn(background), Is.True, "Set Background Image shows its picture");
            Assert.That(ui.background.sprite, Is.SameAs(set));
        }

        // ---------------------------------------------------------------------------------------------------------
        // The Line's text
        // ---------------------------------------------------------------------------------------------------------

        // Review Focus 2, E13 and sheet 7.3 to 7.7: the Line shows story text as written, keeps its breaks (a CRLF as one),
        // shows each text block on a line of its own after it and wraps at W - 156. A Line past the box's 244 grows the
        // box upward, the plate, Leave and Back with it, its bottom and the Continue staying put.
        [UnityTest]
        public IEnumerator TheLineShowsItsTextAsWrittenWithItsBreaksAndSevenLines()
        {
            var (_, ui) = Staged();
            yield return WaitSettled(ui);
            var line = ui.lineText;

            const string markup = "<b>x</b> </noparse> <color=red>{y}";
            ui.HandleDialogueUpdated(Said(markup, "<i>Mara</i>"));
            yield return WaitSettled(ui);
            line.ForceMeshUpdate();
            Assert.That(line.GetParsedText(), Is.EqualTo(markup), "text that looks like markup shows literally");
            ui.speakerName.ForceMeshUpdate();
            Assert.That(ui.speakerName.GetParsedText(), Is.EqualTo("<i>Mara</i>"), "and so does a name");

            var broken = Said("One\r\nTwo\rThree\nFour");
            broken.TextBlocks.Add(new StoryFlowTextBlock { Id = "a", Text = "A block." });
            broken.TextBlocks.Add(new StoryFlowTextBlock { Id = "b", Text = "" });
            broken.TextBlocks.Add(new StoryFlowTextBlock { Id = "c", Text = "Another." });
            ui.HandleDialogueUpdated(broken);
            yield return WaitSettled(ui);
            Assert.That(line.text, Is.EqualTo("One\nTwo\nThree\nFour\nA block.\nAnother."), "breaks kept, each block on a line of its own");
            line.ForceMeshUpdate();
            Assert.That(VisibleLines(line), Is.EqualTo(6));

            var nine = Said(string.Join("\n", Enumerable.Range(1, 9).Select(i => "Line " + i)), "Mara");
            ui.HandleDialogueUpdated(nine);
            yield return WaitSettled(ui);
            line.ForceMeshUpdate();
            Assert.That(VisibleLines(line), Is.EqualTo(9), "a 9-line text shows all 9");
            Assert.That(LastVisibleText(line), Does.EndWith("Line 9"));
            var grown = RectOf(Find(ui, "TextBox"));
            var lineRect = RectOf(line);
            Assert.That(lineRect[3], Is.GreaterThan(244f), "nine lines pass the box's 244");
            AssertNear(grown, new[] { 0f, 1080f - (56f + lineRect[3]), 1920f, 56f + lineRect[3] }, 1f, "the box grows upward around the Line");
            AssertNear(lineRect, new[] { 48f, grown[1] + 28f, 1768f, lineRect[3] }, 1f, "the Line at the box's top");
            AssertNear(RectOf(ui.leaveButton), new[] { 1840f, grown[1] + 28f, 32f, 32f }, 1f, "Leave moves up with the box");
            AssertNear(RectOf(ui.backButton), new[] { 1840f, grown[1] + 76f, 32f, 32f }, 1f, "and Back under it");
            AssertNear(RectOf(Find(ui, "Speaker")), new[] { 48f, grown[1] - 22f, MaraPlate, PlateHeight }, 4f, "the plate stays on its top edge");
            AssertNear(RectOf(Find(ui, "Continue")), Continue, 1f, "the Continue stays at the bottom");

            var words = string.Join(" ", Enumerable.Repeat("Whatever you decide, decide it now.", 80));
            ui.HandleDialogueUpdated(Said(words));
            yield return WaitSettled(ui);
            line.ForceMeshUpdate();
            Assert.That(VisibleLines(line), Is.EqualTo(line.textInfo.lineCount), "a long line wraps and shows every line");
            Assert.That(VisibleLines(line), Is.GreaterThan(7));
            Assert.That(line.textBounds.size.x, Is.LessThanOrEqualTo(1764.01f), "it wraps at W - 156");
            Assert.That(line.textBounds.size.x, Is.GreaterThan(1600f), "and uses the width");

            var word = new string('W', 300);
            ui.HandleDialogueUpdated(Said(word));
            yield return WaitSettled(ui);
            line.ForceMeshUpdate();
            Assert.That(line.text, Is.EqualTo(word));
            Assert.That(VisibleLines(line), Is.GreaterThan(1), "a 300-character word breaks across lines");
        }

        // ---------------------------------------------------------------------------------------------------------
        // The typewriter
        // ---------------------------------------------------------------------------------------------------------

        // U6: the Line types at 30 characters a second, its layout reserved, and the template is not settled while it
        // types; the options wait hidden and take no input. A Stage click completes the line and the options fade in.
        [UnityTest]
        public IEnumerator TheLineTypesAndItsOptionsFollowTheReveal()
        {
            var (component, ui) = Staged();
            yield return ToOptions6(component, ui);
            float shownAt = Time.unscaledTime;
            var line = ui.lineText;
            Assert.That(line.text, Is.EqualTo(Options6Text), "the whole text is set, so its layout is reserved");
            Assert.That(line.maxVisibleCharacters, Is.EqualTo(0), "and it starts from nothing");
            while (Time.unscaledTime < shownAt + 0.5f) yield return null;
            Assert.That(line.maxVisibleCharacters, Is.InRange(10, 20), "0.5 s in, about 15 characters show");
            Assert.That(ui.IsSettled, Is.False, "the template is not settled while it types");
            Assert.That(Drawn(ui.options), Is.False, "no option shows while it types");
            Assert.That(ui.options.GetComponent<CanvasGroup>().blocksRaycasts, Is.False, "and none takes a click");
            Assert.That(ui.PressKey(StoryFlowTemplateKey.Digit1), Is.False, "nor a key");
            Assert.That(ui.PressKey(StoryFlowTemplateKey.Down), Is.False);
            Assert.That(NodeOf(component), Is.EqualTo(Options6));

            ClickThrough(line);
            Assert.That(NodeOf(component), Is.EqualTo(Options6), "a Stage click completes the line and goes nowhere");
            line.ForceMeshUpdate();
            Assert.That(line.maxVisibleCharacters, Is.GreaterThanOrEqualTo(line.textInfo.characterCount), "the whole line shows");
            var options = ui.options.GetComponent<CanvasGroup>();
            Assert.That(options.alpha, Is.EqualTo(0f), "the options start their fade");
            Assert.That(options.blocksRaycasts, Is.True, "and take clicks again");
            Assert.That(ui.IsSettled, Is.False, "while they fade in");
            yield return WaitSettled(ui);
            Assert.That(options.alpha, Is.EqualTo(1f), "the options have faded in");
            Assert.That(Drawn(Find(ui, "Option6")), Is.True);
            Assert.That(ui.PressKey(StoryFlowTemplateKey.Digit1), Is.True, "and now take the keys");
            Assert.That(NodeOf(component), Is.EqualTo(Last));
        }

        // U6 and the sheet's line 385: options an Update brings in while the line types, as a variable write or an input
        // does, wait hidden for the reveal as a fresh line's do and take no input meanwhile; the typing carries on.
        [UnityTest]
        public IEnumerator OptionsAnUpdateBringsInWhileTheLineTypesWaitForTheReveal()
        {
            var (component, ui) = Staged();
            var line = ui.lineText;
            while (line.maxVisibleCharacters < 5) yield return null;
            int typed = line.maxVisibleCharacters;
            ui.HandleDialogueUpdated(Said(NarrationText, null, "Wait.", "Go on."));
            Assert.That(line.text, Is.EqualTo(NarrationText));
            Assert.That(line.maxVisibleCharacters, Is.InRange(typed, NarrationText.Length - 1), "the Update leaves the typing where it was");
            Assert.That(ui.IsSettled, Is.False, "it still types");
            var options = ui.options.GetComponent<CanvasGroup>();
            Assert.That(Find(ui, "Option2"), Is.Not.Null, "the Update drew its rows");
            Assert.That(Drawn(ui.options), Is.False, "but no option shows while the line types");
            Assert.That(options.blocksRaycasts, Is.False, "and none takes a click");
            Assert.That(ui.PressKey(StoryFlowTemplateKey.Digit1), Is.False, "nor a key");
            Assert.That(ui.PressKey(StoryFlowTemplateKey.Down), Is.False);
            float updatedAt = Time.unscaledTime;
            while (Time.unscaledTime < updatedAt + 0.2f) yield return null;
            Assert.That(line.maxVisibleCharacters, Is.GreaterThan(typed), "the typing carries on");
            Assert.That(line.maxVisibleCharacters, Is.LessThan(NarrationText.Length), "rather than starting again or ending");
            Assert.That(Drawn(ui.options), Is.False, "the options still wait");
            Assert.That(options.blocksRaycasts, Is.False);

            ClickThrough(line);
            Assert.That(NodeOf(component), Is.EqualTo(Narration), "a Stage click completes the line");
            Assert.That(line.maxVisibleCharacters, Is.GreaterThanOrEqualTo(NarrationText.Length));
            Assert.That(options.blocksRaycasts, Is.True, "the options take clicks again");
            yield return WaitSettled(ui);
            Assert.That(options.alpha, Is.EqualTo(1f), "and have faded in");
            Assert.That(Drawn(Find(ui, "Option2")), Is.True);
            Assert.That(ui.PressKey(StoryFlowTemplateKey.Down), Is.True, "and now take the keys");
        }

        // Space completes a line that types, then goes on; the Continue shows from a line's start on a line that goes on
        // and hides on a line with options (sheet 7.10).
        [UnityTest]
        public IEnumerator SpaceCompletesTheLineThenGoesOnAndTheContinueShowsFromTheStart()
        {
            var (component, ui) = Staged();
            var go = Find(ui, "Continue");
            yield return null;
            Assert.That(ui.lineText.maxVisibleCharacters, Is.LessThan(NarrationText.Length), "the first line types");
            Assert.That(go.gameObject.activeInHierarchy, Is.True, "the Continue shows while it types");
            Assert.That(ui.PressKey(StoryFlowTemplateKey.Space), Is.True, "Space completes it");
            Assert.That(NodeOf(component), Is.EqualTo(Narration), "without going on");
            Assert.That(ui.lineText.maxVisibleCharacters, Is.GreaterThanOrEqualTo(NarrationText.Length));
            Assert.That(ui.PressKey(StoryFlowTemplateKey.Space), Is.True);
            Assert.That(NodeOf(component), Is.EqualTo(Speaker), "then Space goes on");
            yield return WaitSettled(ui);
            Assert.That(ui.PressKey(StoryFlowTemplateKey.Space), Is.True);
            Assert.That(NodeOf(component), Is.EqualTo(Options3));
            Assert.That(go.gameObject.activeInHierarchy, Is.False, "a line with options shows no Continue, while it types too");
            Assert.That(ui.PressKey(StoryFlowTemplateKey.Space), Is.True, "Space completes a line with options");
            Assert.That(ui.PressKey(StoryFlowTemplateKey.Space), Is.False, "and then does nothing there");
            Assert.That(NodeOf(component), Is.EqualTo(Options3));
        }

        // U6 and Review Focus 4: Back while a line types shows the restored line at once; Leave while it types ends
        // the dialogue with every alpha at rest; a restart while it types types the new first line from its start. None
        // logs an error.
        [UnityTest]
        public IEnumerator BackLeaveAndARestartWhileTypingLogNoError()
        {
            var (component, ui) = Staged();
            yield return ToOptions6(component, ui);
            yield return WaitSettled(ui);
            Assert.That(ui.PressKey(StoryFlowTemplateKey.Digit1), Is.True);
            Assert.That(NodeOf(component), Is.EqualTo(Last));
            yield return null;
            Assert.That(ui.IsSettled, Is.False, "the last line types");
            Click(ui.backButton);
            Assert.That(NodeOf(component), Is.EqualTo(Options6), "Back while it types");
            var line = ui.lineText;
            line.ForceMeshUpdate();
            Assert.That(line.text, Is.EqualTo(Options6Text));
            Assert.That(line.maxVisibleCharacters, Is.GreaterThanOrEqualTo(line.textInfo.characterCount), "a restored line shows at once");
            yield return WaitSettled(ui);
            Assert.That(ui.options.GetComponent<CanvasGroup>().alpha, Is.EqualTo(1f), "its options faded in");

            Assert.That(ui.PressKey(StoryFlowTemplateKey.Digit1), Is.True);
            yield return null;
            Assert.That(ui.IsSettled, Is.False, "the last line types again");
            LogAssert.Expect(LogType.Warning, Restarted);
            component.StartDialogue();
            Assert.That(NodeOf(component), Is.EqualTo(Narration), "a restart while it types");
            Assert.That(component.DialogueUI, Is.SameAs(ui), "on the same template");
            float restartedAt = Time.unscaledTime;
            Assert.That(line.text, Is.EqualTo(NarrationText));
            Assert.That(line.maxVisibleCharacters, Is.EqualTo(0), "the new first line types from its start");
            while (Time.unscaledTime < restartedAt + 0.5f) yield return null;
            Assert.That(line.maxVisibleCharacters, Is.InRange(10, 20), "0.5 s in, about 15 characters show");

            Click(ui.leaveButton);
            Assert.That(component.IsDialogueActive(), Is.False, "Leave while it types ends the dialogue");
            Assert.That(ui.frame.alpha, Is.EqualTo(0f), "the template hides at once");
            Assert.That(ui.options.GetComponent<CanvasGroup>().alpha, Is.EqualTo(1f), "the options' alpha is at rest");
            Assert.That(ui.options.GetComponent<CanvasGroup>().blocksRaycasts, Is.True);
            yield return null;
            Assert.That(ui.IsSettled, Is.True, "nothing runs on");
        }

        // ---------------------------------------------------------------------------------------------------------
        // Other stages
        // ---------------------------------------------------------------------------------------------------------

        // P8: on a stage narrower than the options' 900 du, the box, the plate, Back, Leave and the Continue stay where W
        // places them, and only the option column overflows, to the right inside the clipping box. A 1080x1920 screen is
        // 607.5 du wide.
        [UnityTest]
        public IEnumerator ANarrowStageKeepsTheBoxAndItsButtonsWhereWPlacesThem()
        {
            var component = Start(Import("parity"), BuiltInUIStyle.VisualNovel);
            var ui = (StoryFlowVisualNovelUI)component.DialogueUI;
            Stage(ui, 607.5f);
            yield return WaitSettled(ui);
            AssertNear(RectOf(Find(ui, "TextBox")), new[] { 0f, 780f, 607.5f, 300f }, 0.5f, "the TextBox");
            var narrowLine = RectOf(Find(ui, "Line"));
            AssertNear(narrowLine, new[] { 48f, 808f, 455.5f, narrowLine[3] }, 0.5f, "the Line");
            Assert.That(narrowLine[3], Is.LessThanOrEqualTo(244f), "in the box's 300");
            AssertNear(RectOf(ui.leaveButton), new[] { 527.5f, 808f, 32f, 32f }, 0.5f, "Leave");
            AssertNear(RectOf(ui.backButton), new[] { 527.5f, 856f, 32f, 32f }, 0.5f, "Back keeps its place while hidden");
            AssertNear(RectOf(Find(ui, "Continue")), new[] { 527.5f, 1020f, 32f, 32f }, 0.5f, "the Continue");
            Assert.That(ui.PressKey(StoryFlowTemplateKey.Space), Is.True);
            yield return WaitSettled(ui);
            AssertNear(RectOf(Find(ui, "Speaker")), new[] { 48f, 758f, MaraPlate, PlateHeight }, 4f, "the plate");
            Assert.That(ui.PressKey(StoryFlowTemplateKey.Space), Is.True);
            yield return WaitSettled(ui);
            Assert.That(NodeOf(component), Is.EqualTo(Options3));
            var lineNow = RectOf(Find(ui, "Line"));
            AssertNear(RectOf(Find(ui, "Options")), new[] { 48f, lineNow[1] + lineNow[3] + 14f, 900f, 128f }, 0.5f, "only the options overflow, to the right");
            AssertNear(RectOf(Find(ui, "TextBox")), new[] { 0f, 780f, 607.5f, 300f }, 0.5f, "the TextBox stays");
            AssertNear(RectOf(ui.backButton), new[] { 527.5f, 856f, 32f, 32f }, 0.5f, "and Back");
        }

        // ---------------------------------------------------------------------------------------------------------
        // A missing OptionTemplate
        // ---------------------------------------------------------------------------------------------------------

        [UnityTest]
        public IEnumerator AMissingOptionTemplateLogsOneErrorAndDrawsNoRows() => MissingRows(true);

        [UnityTest]
        public IEnumerator AnOptionTemplateWithoutItsTextLogsOneErrorAndDrawsNoRows() => MissingRows(false);

        // P12: without the OptionTemplate, or its text, the template logs one error naming both and draws no rows, line
        // after line; the dialogue still runs.
        private IEnumerator MissingRows(bool optionTemplate)
        {
            var ui = Object.Instantiate(Resources.Load<GameObject>(Prefab)).GetComponent<StoryFlowVisualNovelUI>();
            var model = Find(ui, "OptionTemplate");
            Object.DestroyImmediate(optionTemplate ? model.gameObject : Find(model, "Text").gameObject);
            LogAssert.Expect(LogType.Error, new Regex(Regex.Escape("'" + ui.name + "'") + ".*OptionTemplate under Options.*Text"));
            var component = Start(Import("parity"), BuiltInUIStyle.None, ui);
            yield return WaitSettled(ui);
            Assert.That(ui.PressKey(StoryFlowTemplateKey.Space), Is.True);
            yield return WaitSettled(ui);
            Assert.That(ui.PressKey(StoryFlowTemplateKey.Space), Is.True);
            yield return WaitSettled(ui);
            Assert.That(NodeOf(component), Is.EqualTo(Options3));
            Assert.That(Find(ui, "Option1"), Is.Null, "no rows");
            component.SelectOption(component.GetCurrentDialogue().Options[0].Id);
            yield return WaitSettled(ui);
            Assert.That(NodeOf(component), Is.EqualTo(Options6));
            Assert.That(Find(ui, "Option1"), Is.Null, "line after line, with one error");
        }

        // ---------------------------------------------------------------------------------------------------------
        // A real pointer, Linear and lifetime
        // ---------------------------------------------------------------------------------------------------------

        // The template's own overlay canvas with a legacy input module: the module's raycast finds the Stage under the
        // Line and an option under the pointer once it moves there, with no error.
        [UnityTest]
        public IEnumerator ARealPointerRaycastsThroughTheInputModule()
        {
            var component = Start(Import("parity"), BuiltInUIStyle.VisualNovel);
            var ui = (StoryFlowVisualNovelUI)component.DialogueUI;
            var input = UseScriptedLegacyInput();
            input.Position = ScreenMiddle(ui.lineText);
            yield return WaitSettled(ui);
            Assert.That(ui.PressKey(StoryFlowTemplateKey.Space), Is.True);
            yield return WaitSettled(ui);
            Assert.That(ui.PressKey(StoryFlowTemplateKey.Space), Is.True);
            yield return WaitSettled(ui);
            Assert.That(NodeOf(component), Is.EqualTo(Options3));
            Assert.That(Events.currentSelectedGameObject, Is.EqualTo(StageOf(ui)), "the pointer over the Line highlights nothing, the Stage holding the selection");
            input.Position = ScreenMiddle(Find(ui, "Option2"));
            yield return null;
            yield return null;
            Assert.That(Events.currentSelectedGameObject, Is.EqualTo(Find(ui, "Option2").gameObject), "the pointer's move onto Option2 highlights it");
        }

        // Section 3: a row held down draws the pressed look, #c99a3c under #14171c, over the highlight's gold; dragged
        // off it is unlit, back on it is pressed again and let go it is the highlight's gold, choosing nothing alone.
        [UnityTest]
        public IEnumerator AHeldRowDrawsThePressedLook()
        {
            var (component, ui) = Staged();
            yield return ToOptions6(component, ui);
            yield return WaitSettled(ui);
            var row = Find(ui, "Option2").GetComponent<StoryFlowTemplateOptionButton>();
            var rest = row.colors.normalColor;
            AssertButtonLook(row, StoryFlowButtonLook.Normal, rest, Hex("f2f4f8"), "a row at rest");
            Hover(row);
            AssertButtonLook(row, StoryFlowButtonLook.Hover, Hex("e2b04a"), Hex("14171c"), "hovered, the row is the plate's gold");
            Press(row);
            AssertButtonLook(row, StoryFlowButtonLook.Pressed, Hex("c99a3c"), Hex("14171c"), "held down, the pressed gold");
            Unhover(row);
            AssertButtonLook(row, StoryFlowButtonLook.Normal, rest, Hex("f2f4f8"), "dragged off with the button held, unlit");
            Hover(row);
            AssertButtonLook(row, StoryFlowButtonLook.Pressed, Hex("c99a3c"), Hex("14171c"), "back on it, pressed again");
            Release(row);
            AssertButtonLook(row, StoryFlowButtonLook.Hover, Hex("e2b04a"), Hex("14171c"), "let go, the highlight's gold");
            Assert.That(NodeOf(component), Is.EqualTo(Options6), "the press and release alone choose nothing");
        }

        // U17: a Linear project converts the translucent fills: the rows, Back and Leave over the box.
        [Test]
        public void ALinearProjectMatchesTheFills()
        {
            var ui = Object.Instantiate(Resources.Load<GameObject>(Prefab)).GetComponent<StoryFlowVisualNovelUI>();
            try
            {
                typeof(StoryFlowTemplateUI).GetMethod("MatchLinearFills", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(ui, null);
                AssertColor(Find(ui, "TextBox").GetComponent<Image>().color, Hex("080a0ed1"), 1.5f / 255f, "the box, this dark, agrees in both spaces");
                var row = Find(ui, "OptionTemplate").GetComponent<StoryFlowTemplateOptionButton>();
                AssertColor(row.colors.normalColor, Hex("5b5d6312"), 1.5f / 255f, "a row's fill over the box");
                AssertColor(row.colors.highlightedColor, Hex("e2b04a"), 1.5f / 255f, "an opaque hover fill as it is");
                AssertColor(row.colors.selectedColor, Hex("e2b04a"), 1.5f / 255f, "the highlighted row's fill");
                AssertColor(row.colors.disabledColor, Hex("51535a08"), 1.5f / 255f, "a disabled row's fill over the box");
                AssertColor(ui.backButton.colors.highlightedColor, Hex("62656a1a"), 1.5f / 255f, "Back's hover fill over the box");
                AssertColor(ui.leaveButton.colors.highlightedColor, Hex("62656a1a"), 1.5f / 255f, "Leave's hover fill over the box");
                Assert.That(row.targetGraphic.color.a, Is.EqualTo(1f), "a tinted Image stays opaque");
            }
            finally
            {
                Object.DestroyImmediate(ui.gameObject);
            }
        }

        [UnityTest]
        public IEnumerator TheStyleMakesOneVisualNovelKeptAcrossDialoguesAndDestroyedWithTheComponent()
        {
            var component = Start(Import("parity"), BuiltInUIStyle.VisualNovel);
            var made = component.DialogueUI;
            Assert.That(made, Is.InstanceOf<StoryFlowVisualNovelUI>(), "the style makes the Visual Novel template");
            Assert.That(made.transform.parent, Is.Null, "as a root");
            Assert.That(made.gameObject.scene, Is.EqualTo(SceneManager.GetActiveScene()), "of the active scene");
            Assert.That(All<StoryFlowVisualNovelUI>().Length, Is.EqualTo(1), "one instance");
            component.StopDialogue();
            component.StartDialogue();
            Assert.That(component.DialogueUI, Is.SameAs(made), "kept across dialogues");
            Object.Destroy(component.gameObject);
            yield return null;
            Assert.That(made == null, Is.True, "destroyed with its component");
            Assert.That(All<StoryFlowVisualNovelUI>(), Is.Empty);
        }

        // ---------------------------------------------------------------------------------------------------------
        // Helpers
        // ---------------------------------------------------------------------------------------------------------

        // A Visual Novel the style made for a component on the parity story, started and staged at 1920 du.
        private (StoryFlowComponent component, StoryFlowVisualNovelUI ui) Staged()
        {
            var component = Start(Import("parity"), BuiltInUIStyle.VisualNovel);
            var ui = (StoryFlowVisualNovelUI)component.DialogueUI;
            Stage(ui, 1920f);
            return (component, ui);
        }

        // Walks to the six options, whose line has just shown when it returns.
        private static IEnumerator ToOptions6(StoryFlowComponent component, StoryFlowVisualNovelUI ui)
        {
            for (int i = 0; i < 2; i++)
            {
                yield return WaitSettled(ui);
                Assert.That(ui.PressKey(StoryFlowTemplateKey.Space), Is.True);
            }
            yield return WaitSettled(ui);
            Assert.That(ui.PressKey(StoryFlowTemplateKey.Digit1), Is.True);
            Assert.That(NodeOf(component), Is.EqualTo(Options6));
        }

        // A picture width by height, as the component hands a template a resolved image.
        private Sprite Picture(int width, int height)
        {
            var texture = new Texture2D(width, height);
            var sprite = Sprite.Create(texture, new Rect(0, 0, width, height), new Vector2(0.5f, 0.5f));
            made.Add(texture);
            made.Add(sprite);
            return sprite;
        }

        // The text each shown row reads, Option1 first.
        private static List<string> RowTexts(StoryFlowVisualNovelUI ui)
        {
            var texts = new List<string>();
            for (int i = 1; ; i++)
            {
                var row = Find(ui, "Option" + i);
                if (row == null || !row.gameObject.activeSelf) return texts;
                texts.Add(Find(row, "Text").GetComponent<TMP_Text>().text);
            }
        }

        // How many lines of the Line show a character.
        private static int VisibleLines(TMP_Text line)
        {
            var info = line.textInfo;
            var lines = new HashSet<int>();
            for (int i = 0; i < info.characterCount && i < line.maxVisibleCharacters; i++)
                if (info.characterInfo[i].isVisible) lines.Add(info.characterInfo[i].lineNumber);
            return lines.Count;
        }

        // The text of the last line of the Line that shows a character.
        private static string LastVisibleText(TMP_Text line)
        {
            var info = line.textInfo;
            int last = -1;
            for (int i = 0; i < info.characterCount && i < line.maxVisibleCharacters; i++)
                if (info.characterInfo[i].isVisible) last = info.characterInfo[i].lineNumber;
            if (last < 0) return "";
            var shown = info.lineInfo[last];
            return line.GetParsedText().Substring(shown.firstCharacterIndex, shown.lastCharacterIndex - shown.firstCharacterIndex + 1).TrimEnd('\n');
        }

        // The Line reads text and, settled, shows all of it.
        private static void AssertLine(StoryFlowVisualNovelUI ui, string text, string state)
        {
            var line = ui.lineText;
            Assert.That(line.text, Is.EqualTo(text), state + ": the Line");
            line.ForceMeshUpdate();
            Assert.That(line.maxVisibleCharacters, Is.GreaterThanOrEqualTo(line.textInfo.characterCount), state + ": typed out");
        }

        // Every part in expected is drawn where it says, within 2 du or 4 for the Line and the plate; every other part the
        // parity contract measures is absent.
        private static void AssertParts(StoryFlowVisualNovelUI ui, string state, Dictionary<string, float[]> expected)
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
                AssertNear(RectOf(found), rect, part == "Line" || part == "Speaker" ? 4f : 2f, state + ": " + part);
            }
        }
    }
}
