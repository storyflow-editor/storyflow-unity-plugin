using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using StoryFlow.Data;
using StoryFlow.UI.Templates;
using TMPro;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace StoryFlow.Tests
{
    /// <summary>
    /// The Dialogue Wheel template's prefab (Resources/StoryFlow/Templates/StoryFlowDialogueWheel) against StoryFlow
    /// Editor's build sheet for it (docs/ui-parity/build-sheet-wheel-visual-novel.md), staged at 1920 du. A real
    /// component walks the parity story as the parity contract walks it: two Stage clicks, a click on Option1, a hover and
    /// Enter on the next line's Option1, then Back. At each state every part shown sits where the sheet's section 6
    /// measured it, with Leave at the bottom right, and every other part is absent. Then the ring itself: which points
    /// an option takes, the list from seven options, the pointer following the highlight, the mesh and the numbers
    /// StoryFlow Editor's runtime-layout.js gives the labels and the pointer.
    /// </summary>
    public class DialogueWheelTests : TemplateTestKit
    {
        private const string Prefab = "StoryFlow/Templates/StoryFlowDialogueWheel";

        // The parts the parity contract measures for the Dialogue Wheel; the Line is sized by its text.
        private static readonly string[] Parts =
            { "Line", "Wheel", "Option1", "Option2", "Option3", "Option4", "Option5", "Option6", "Back", "Leave" };

        // The sheet's section 6 at 1920x1080, unrounded, with Leave at [W - 56, 1024, 32, 32] (E7), and the Line, the
        // Wheel and its options 32 lower, as the sheet's changes since 2026-12-07 move them.
        private static readonly float[] Line = { 520, 699, 880, 27 };
        private static readonly float[] Wheel = { 410, 752, 1100, 320 };
        private static readonly float[] Back = { 24, 1024, 32, 32 };
        private static readonly float[] Leave = { 1864, 1024, 32, 32 };
        private static readonly Dictionary<string, float[]> Segments = new Dictionary<string, float[]>
        {
            ["Option1"] = new[] { 994.188f, 838.083f, 104.159f, 40.552f },
            ["Option2"] = new[] { 1074.838f, 879.991f, 38.481f, 63.552f },
            ["Option3"] = new[] { 994.188f, 933.216f, 104.159f, 52.701f },
            ["Option4"] = new[] { 821.653f, 838.083f, 104.159f, 40.552f },
            ["Option5"] = new[] { 806.681f, 879.991f, 38.481f, 63.552f },
            ["Option6"] = new[] { 821.653f, 933.216f, 104.159f, 52.701f },
        };

        private static Dictionary<string, float[]> With(params Dictionary<string, float[]>[] parts)
        {
            var all = new Dictionary<string, float[]>();
            foreach (var part in parts)
            foreach (var pair in part)
                all[pair.Key] = pair.Value;
            return all;
        }

        private static Dictionary<string, float[]> Ring(int count)
        {
            var ring = new Dictionary<string, float[]> { ["Wheel"] = Wheel };
            for (int i = 1; i <= count; i++) ring["Option" + i] = Segments["Option" + i];
            return ring;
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
            var ui = prefab.GetComponent<StoryFlowDialogueWheelUI>();
            Assert.That(ui.frame, Is.SameAs(prefab.GetComponent<CanvasGroup>()), "the frame is the root's CanvasGroup");
            var stage = Find(ui, "Stage");
            Assert.That(stage.GetComponent<StoryFlowTemplateStage>(), Is.Not.Null);
            foreach (var part in new[] { "Line", "Options", "Wheel", "List", "OptionTemplate", "Back", "BackIcon", "Leave", "LeaveIcon" })
                Assert.That(Find(stage, part), Is.Not.Null, part + " under the Stage");
            Assert.That(ui.wheel, Is.SameAs(Find(ui, "Wheel").GetComponent<StoryFlowWheelGraphic>()), "the Wheel draws the ring");
            Assert.That(ui.list, Is.SameAs(Find(ui, "List")));
            Assert.That(ui.lineText, Is.SameAs(Find(ui, "Line").GetComponent<TMP_Text>()), "the Line is the text itself");
            Assert.That(Find(ui, "OptionTemplate").gameObject.activeSelf, Is.False, "the OptionTemplate is hidden");
            Assert.That(ui.backButton.name, Is.EqualTo("Back"));
            Assert.That(ui.leaveButton.name, Is.EqualTo("Leave"));
            Assert.That(Find(ui, "BackIcon").GetComponent<Image>().sprite.name, Is.EqualTo("back"));
            Assert.That(Find(ui, "LeaveIcon").GetComponent<Image>().sprite.name, Is.EqualTo("leave"));
            foreach (var corner in new Selectable[] { ui.backButton, ui.leaveButton })
            {
                Assert.That(corner.navigation.mode, Is.EqualTo(Navigation.Mode.None), corner.name + " is never selected");
                AssertColor(corner.colors.highlightedColor, Hex("ffffff1a"), 0.5f / 255f, corner.name + "'s hover fill");
                AssertColor(corner.colors.pressedColor, corner.colors.normalColor, 0f, corner.name + " pressed looks as normal");
            }

            var line = ui.lineText;
            Assert.That(line.font.name, Is.EqualTo("Rubik-Regular SDF Outline"));
            Assert.That(line.fontSharedMaterial.name, Is.EqualTo("Rubik-Regular SDF Outline Shadow"), "the Line wears the shadow and the outline");
            Assert.That(line.fontSize, Is.EqualTo(22.67f).Within(0.001f));
            AssertColor(line.color, Hex("fcfeff"), 0.5f / 255f, "the Line's text");
            Assert.That(line.richText, Is.False);

            // Sheet 3 Wheel and 4.2 to 4.6: every colour by state but the rims' and the pointer's, which Play derives.
            var wheel = ui.wheel;
            AssertColor(wheel.normalFill, Hex("8291a28c"), 0.5f / 255f, "normal fill");
            AssertColor(wheel.hoverFill, Hex("ff8a1fd9"), 0.5f / 255f, "hover fill");
            AssertColor(wheel.pressedFill, Hex("ff8a1fd9"), 0.5f / 255f, "pressed fill");
            AssertColor(wheel.disabledFill, Hex("8291a233"), 0.5f / 255f, "disabled fill");
            AssertColor(wheel.normalLeader, Hex("8291a2"), 0.5f / 255f, "normal leader");
            AssertColor(wheel.hoverLeader, Hex("ff8a1f"), 0.5f / 255f, "hover leader");
            AssertColor(wheel.pressedLeader, Hex("ff8a1f"), 0.5f / 255f, "pressed leader");
            AssertColor(wheel.normalText, Hex("fcfdfe"), 0.5f / 255f, "normal label");
            AssertColor(wheel.hoverText, Hex("ff8a1f"), 0.5f / 255f, "hover label");
            AssertColor(wheel.pressedText, Hex("ff8a1f"), 0.5f / 255f, "pressed label");
            AssertColor(wheel.disabledText, Hex("fcfdfe80"), 0.5f / 255f, "disabled label");
            AssertColor(wheel.hubFar, new Color32(7, 9, 12, 199), 0.5f / 255f, "the hub's far edge, #07090c at 0.78");
            AssertColor(wheel.hubNear, new Color32(130, 145, 162, 66), 0.5f / 255f, "the hub's near edge, the fill's colour at 0.26");
            AssertColor(wheel.shadeLight, Color.white, 0f, "the shade's light");
            AssertColor(wheel.shadeDark, Color.black, 0f, "the shade's shadow");
            AssertColor(wheel.backFill, new Color(0f, 0f, 0f, 0.55f), 0.5f / 255f, "the back's fill, black at 0.55");
            AssertColor(wheel.edgeColor, new Color(0f, 0f, 0f, 0.8f), 0.5f / 255f, "the back's line and the leaders' edges, black at 0.8");
            Assert.That(wheel.labelGap, Is.EqualTo(16f));
            Assert.That(wheel.raycastTarget, Is.False, "the ring lets clicks through to the Stage");
            for (int i = 1; i <= 6; i++)
            {
                var option = Find(ui, "Option" + i);
                var hit = option.GetComponent<StoryFlowWheelOption>();
                Assert.That(hit, Is.Not.Null, "Option" + i + " takes the points of its segment");
                Assert.That(wheel.options[i - 1], Is.SameAs(hit));
                var button = option.GetComponent<StoryFlowTemplateOptionButton>();
                Assert.That(button.transition, Is.EqualTo(Selectable.Transition.None), "the Wheel draws Option" + i);
                var label = Find(option, "OptionLabel" + i).GetComponent<TMP_Text>();
                Assert.That(hit.label, Is.SameAs(label));
                Assert.That(label.font.name, Is.EqualTo("Rubik-Regular SDF Outline"));
                Assert.That(label.fontSharedMaterial.name, Is.EqualTo("Rubik-Regular SDF Outline Material"), "labels have an outline and no shadow");
                Assert.That(label.fontSize, Is.EqualTo(20f));
                Assert.That(label.richText, Is.False);
            }

            // Sheet 4.8: the list's rows.
            var row = Find(ui, "OptionTemplate").GetComponent<StoryFlowTemplateOptionButton>();
            Assert.That(row.label.fontSize, Is.EqualTo(20f));
            Assert.That(row.label.font.name, Is.EqualTo("Rubik-Regular SDF Outline"));
            Assert.That(row.label.fontSharedMaterial.name, Is.EqualTo("Rubik-Regular SDF Outline Material"), "a row's text has an outline");
            Assert.That(row.label.alignment, Is.EqualTo(TextAlignmentOptions.Center));
            AssertColor(row.normalTextColor, Hex("fcfdfe"), 0.5f / 255f, "a row's text");
            AssertColor(row.hoverTextColor, Hex("ff8a1f"), 0.5f / 255f, "the highlighted row's text");
            AssertColor(row.colors.normalColor, Hex("8291a28c"), 0.5f / 255f, "a row's fill");
            AssertColor(row.colors.selectedColor, Hex("ff8a1fd9"), 0.5f / 255f, "the highlighted row's fill");
            AssertColor(row.colors.pressedColor, Hex("ff8a1fd9"), 0.5f / 255f, "a pressed row's fill");
            AssertColor(row.colors.disabledColor, Hex("8291a233"), 0.5f / 255f, "a disabled row's fill");
            foreach (var selectable in prefab.GetComponentsInChildren<Selectable>(true))
                if (selectable.transition == Selectable.Transition.ColorTint && selectable.targetGraphic != null)
                    Assert.That(selectable.targetGraphic.color.a, Is.EqualTo(1f), selectable.name + "'s tinted fill is opaque");
        }

#if UNITY_EDITOR
        // Restyling needs no code: the Inspector draws the Wheel's colours.
        [Test]
        public void TheWheelInspectorShowsItsColours()
        {
            var wheel = Resources.Load<GameObject>(Prefab).GetComponent<StoryFlowDialogueWheelUI>().wheel;
            var editor = UnityEditor.Editor.CreateEditor(wheel);
            try
            {
                Assert.That(editor.GetType().Name, Is.EqualTo("GenericInspector"), "every serialized field drawn");
                foreach (var field in new[] { "normalFill", "hoverFill", "disabledFill", "hubFar", "backFill", "edgeColor", "normalLeader", "hoverText", "labelGap" })
                    Assert.That(editor.serializedObject.FindProperty(field), Is.Not.Null, field);
            }
            finally
            {
                Object.DestroyImmediate(editor);
            }
        }
#endif

        // ---------------------------------------------------------------------------------------------------------
        // The parity walk
        // ---------------------------------------------------------------------------------------------------------

        [UnityTest]
        public IEnumerator TheParityWalkShowsEveryPartWhereTheSheetMeasuredIt()
        {
            var component = Start(Import("parity"), BuiltInUIStyle.DialogueWheel);
            var ui = (StoryFlowDialogueWheelUI)component.DialogueUI;
            Stage(ui, 1920f);
            var stage = Find(ui, "Stage");
            var plain = new Dictionary<string, float[]> { ["Line"] = Line, ["Leave"] = Leave };
            var back = new Dictionary<string, float[]> { ["Back"] = Back };
            yield return WaitSettled(ui);
            Assert.That(NodeOf(component), Is.EqualTo(Narration));
            AssertParts(ui, "narration", plain);
            Assert.That(ui.lineText.text, Is.EqualTo("The rain had not stopped since morning."), "narration shows the line alone");

            Click(stage);
            Assert.That(NodeOf(component), Is.EqualTo(Speaker), "a click on the Stage goes on");
            yield return WaitSettled(ui);
            AssertParts(ui, "speaker", With(plain, back));
            Assert.That(ui.lineText.text, Is.EqualTo("Mara: You came back. I was starting to think you wouldn't."));

            Click(stage);
            Assert.That(NodeOf(component), Is.EqualTo(Options3));
            yield return WaitSettled(ui);
            AssertParts(ui, "options-3", With(plain, back, Ring(3)));
            Assert.That(ui.lineText.text, Is.EqualTo("Mara: So, what now?"));
            Assert.That(Labels(ui), Is.EqualTo(new[] { "Tell me what happened.", "I brought what you asked for.", "We should leave before dark." }));
            Assert.That(ui.wheel.PointerSlide, Is.EqualTo(0f), "the pointer rests");
            Assert.That(ui.wheel.PointerAngle, Is.EqualTo(0f), "at angle 0");
            Click(stage);
            Assert.That(NodeOf(component), Is.EqualTo(Options3), "a click on the Stage beside the ring doesn't go on from options");

            Click(Shown(ui, "Option1"));
            Assert.That(NodeOf(component), Is.EqualTo(Options6), "a click on Option1 chooses it");
            yield return WaitSettled(ui);
            AssertParts(ui, "options-6", With(plain, back, Ring(6)));
            Assert.That(ui.wheel.PointerSlide, Is.EqualTo(0f), "the click lit Option1, but the next line's pointer rests");
            Assert.That(ui.wheel.PointerAngle, Is.EqualTo(0f), "at angle 0");
            Assert.That(Labels(ui), Is.EqualTo(new[] { "Stay here.", "Head for the river.", "Ask about the letter.", "Check the door.", "Wait for Ren.", "Say nothing." }));

            Hover(Shown(ui, "Option1"));
            Assert.That(ui.PressKey(StoryFlowTemplateKey.Enter), Is.True, "Enter chooses the hovered option");
            Assert.That(NodeOf(component), Is.EqualTo(Last));
            Assert.That(LastReply(component), Is.EqualTo("Stay here."));
            yield return WaitSettled(ui);
            AssertParts(ui, "log", With(plain, back));
            Assert.That(ui.lineText.text, Is.EqualTo("Ren: Whatever you decide, decide it now."));

            Click(ui.backButton);
            Assert.That(NodeOf(component), Is.EqualTo(Options6), "a click on Back goes back to the six options");
            yield return WaitSettled(ui);
            AssertParts(ui, "back", With(plain, back, Ring(6)));
            Assert.That(ui.wheel.PointerSlide, Is.EqualTo(0f), "the restored wheel's pointer rests");
            Assert.That(ui.wheel.PointerAngle, Is.EqualTo(0f));

            Click(ui.leaveButton);
            Assert.That(component.IsDialogueActive(), Is.False, "a click on Leave ends the dialogue");
        }

        // Leave sits at [W - 56, 1024] (E7) and everything else follows the stage's width.
        [UnityTest]
        public IEnumerator BackAndLeaveSitInTheBottomCornersAtEveryWidth()
        {
            var (component, ui) = Staged(1440f);
            yield return WaitSettled(ui);
            Assert.That(ui.PressKey(StoryFlowTemplateKey.Space), Is.True);
            Assert.That(NodeOf(component), Is.EqualTo(Speaker));
            yield return WaitSettled(ui);
            AssertNear(RectOf(ui.backButton), Back, 2f, "Back at 1440");
            AssertNear(RectOf(ui.leaveButton), new[] { 1384f, 1024f, 32f, 32f }, 2f, "Leave at 1440");
            AssertNear(RectOf(ui.lineText), new[] { 280f, 699f, 880f, 27f }, 4f, "the Line at 1440");
            AssertNear(RectOf(ui.wheel), new[] { 170f, 752f, 1100f, 320f }, 2f, "the Wheel at 1440");
            Stage(ui, 2520f);
            AssertNear(RectOf(ui.leaveButton), new[] { 2464f, 1024f, 32f, 32f }, 2f, "Leave at 2520");
            AssertNear(RectOf(ui.backButton), Back, 2f, "Back at 2520");
        }

        // ---------------------------------------------------------------------------------------------------------
        // The ring
        // ---------------------------------------------------------------------------------------------------------

        // An option takes the points of its segment's polygon and its label's box, nothing else of its box.
        [UnityTest]
        public IEnumerator AnOptionTakesThePointsOfItsSegmentAndItsLabel()
        {
            var (_, ui) = Staged(1920f);
            ui.HandleDialogueUpdated(Said("Pick.", null, "A.", "B.", "C.", "D.", "E.", "F."));
            yield return WaitSettled(ui);
            var options = Enumerable.Range(1, 6).Select(i => Shown(ui, "Option" + i).GetComponent<StoryFlowWheelOption>()).ToArray();
            var geometry = StoryFlowWheelLayout.Compute(1100f, 320f, 16f);
            var segment = geometry.Slots["right-middle"];
            var outline = segment.Points;
            // Halfway from the outer arc's fourth point to the inner arc's, across the segment's middle.
            var inside = segment.Box.position + (outline[3] + outline[outline.Length - 1 - 3]) / 2f;
            var corner = new Vector2(segment.Box.xMax - 1f, segment.Box.yMin + 1f);
            AssertTakenBy(options, ui.wheel, inside, 1, "a point inside segment 2's polygon");
            AssertTakenBy(options, ui.wheel, corner, -1, "a point in Option2's box but outside its polygon");
            var label = (RectTransform)options[1].label.transform;
            var corners = new Vector3[4];
            label.GetWorldCorners(corners);
            var onLabel = (corners[0] + corners[2]) / 2f;
            for (int i = 0; i < options.Length; i++)
                Assert.That(options[i].IsRaycastLocationValid(onLabel, null), Is.EqualTo(i == 1), "a point on OptionLabel2 takes Option" + (i + 1));
            Assert.That(options[1].label.raycastTarget, Is.True, "the label takes the pointer for its option");
        }

        // Sheet, changes since 2026-12-07, Input: an option also takes the pointer on its share of the hub, a slice from
        // the hub's centre out to the inner arc its segment ends on, and on a band LEADER.HIT wide along its leader line and
        // on across the gap to its label. Neither draws anything; hovering one lights the option and turns the pointer to
        // it, and a click chooses it. The slots no option takes, the stretches and the hub outside the options' slices
        // take nothing. The pointer goes through the template's own overlay canvas and the input module's raycast, and the
        // shapes are the editor's, read from the wheel golden.
        [UnityTest]
        public IEnumerator AnOptionTakesThePointerOnItsShareOfTheHubAndAlongItsLeader()
        {
            var component = Start(Import("parity"), BuiltInUIStyle.DialogueWheel);
            var ui = (StoryFlowDialogueWheelUI)component.DialogueUI;
            var input = UseScriptedLegacyInput();
            input.Position = Vector2.one;
            yield return WaitSettled(ui);
            Assert.That(ui.PressKey(StoryFlowTemplateKey.Space), Is.True);
            yield return WaitSettled(ui);
            Assert.That(ui.PressKey(StoryFlowTemplateKey.Space), Is.True);
            yield return WaitSettled(ui);
            Assert.That(NodeOf(component), Is.EqualTo(Options3));
            var wheel = ui.wheel;
            var stage = StageOf(ui);

            var none = new[]
            {
                ("left-middle's share of the hub, a slot no option takes", InHub("left-middle")),
                ("left-middle's leader band", OnLeader("left-middle")),
                ("the top stretch", InSection(GoldenShape("stretches", "top"))),
                ("the bottom stretch", InSection(GoldenShape("stretches", "bottom"))),
                ("the hub below its centre, between the options' slices", HubCentre() + new Vector2(0f, 30f)),
                ("beside right-middle's leader band", OnLeader("right-middle") + new Vector2(0f, 14f)),
            };
            foreach (var (where, point) in none)
            {
                yield return ClickAt(input, OnScreen(wheel, point));
                Assert.That(Events.currentSelectedGameObject, Is.EqualTo(stage), where + " highlights nothing");
                Assert.That(NodeOf(component), Is.EqualTo(Options3), where + " chooses nothing");
            }

            var three = StoryFlowWheelLayout.Slots(3);
            for (int i = 0; i < three.Length; i++)
            {
                var option = Shown(ui, "Option" + (i + 1));
                var places = new[]
                {
                    ("its share of the hub", InHub(three[i])),
                    ("its leader line", OnLeader(three[i])),
                    ("the gap between its leader's end and its label", BeforeLabel(three[i])),
                };
                foreach (var (where, point) in places)
                {
                    yield return PointerTo(input, OnScreen(wheel, point));
                    Assert.That(Events.currentSelectedGameObject, Is.EqualTo(option.gameObject), "Option" + (i + 1) + " takes the pointer on " + where);
                    AssertColor(wheel.options[i].label.color, wheel.hoverText, 0.5f / 255f, "Option" + (i + 1) + "'s label lights from " + where);
                }
                yield return WaitSettled(ui);
                Assert.That(wheel.PointerAngle, Is.EqualTo(StoryFlowWheelLayout.SlotAngle(three[i])).Within(0.001f), "the pointer turns to Option" + (i + 1));
                Assert.That(wheel.PointerSlide, Is.EqualTo(1f));
                Assert.That(Colours(wheel), Has.Member((Color32)wheel.hoverFill), "Option" + (i + 1) + "'s segment wears the hover fill");
            }

            yield return ClickAt(input, OnScreen(wheel, OnLeader("right-top")));
            Assert.That(NodeOf(component), Is.EqualTo(Options6), "a click on Option1's leader line chooses it");
            yield return WaitSettled(ui);
            var six = StoryFlowWheelLayout.Slots(6);
            for (int i = 0; i < six.Length; i++)
            {
                var option = Shown(ui, "Option" + (i + 1)).gameObject;
                yield return PointerTo(input, OnScreen(wheel, InHub(six[i])));
                Assert.That(Events.currentSelectedGameObject, Is.EqualTo(option), "of six, Option" + (i + 1) + " takes its share of the hub");
                yield return PointerTo(input, OnScreen(wheel, OnLeader(six[i])));
                Assert.That(Events.currentSelectedGameObject, Is.EqualTo(option), "of six, Option" + (i + 1) + " takes its leader line");
            }
            yield return ClickAt(input, OnScreen(wheel, InHub("right-top")));
            Assert.That(NodeOf(component), Is.EqualTo(Last), "a click on Option1's share of the hub chooses it");
            Assert.That(LastReply(component), Is.EqualTo("Stay here."));
        }

        // Sheet, changes since 2026-12-07, Held between lines: while a wheel's options are shown, the next line's wheel
        // takes its place at full strength with no fade and takes a choice at once. The fade plays only as a wheel comes
        // up: the first line with options and after a line with none. The list of seven options or more fades in on every
        // line, as does a wheel after it.
        [UnityTest]
        public IEnumerator TheWheelStaysUpBetweenLinesAndFadesInOnlyAsItComesUp()
        {
            var (component, ui) = Staged(1920f);
            var options = Find(ui, "Options").GetComponent<CanvasGroup>();
            var stage = Find(ui, "Stage");
            yield return WaitSettled(ui);
            Click(stage);
            yield return WaitSettled(ui);
            Click(stage);
            Assert.That(NodeOf(component), Is.EqualTo(Options3));
            Assert.That(options.alpha, Is.EqualTo(0f), "the first wheel fades in as it comes up");
            yield return WaitSettled(ui);

            Click(Shown(ui, "Option1"));
            Assert.That(NodeOf(component), Is.EqualTo(Options6));
            Assert.That(options.alpha, Is.EqualTo(1f), "the next line's wheel takes its place at full strength");
            Assert.That(Drawn(Shown(ui, "Option6")), Is.True);
            Hover(Shown(ui, "Option1"));
            Assert.That(ui.PressKey(StoryFlowTemplateKey.Enter), Is.True, "and takes a choice as it shows");
            Assert.That(NodeOf(component), Is.EqualTo(Last));
            yield return WaitSettled(ui);

            Click(ui.backButton);
            Assert.That(NodeOf(component), Is.EqualTo(Options6));
            Assert.That(options.alpha, Is.EqualTo(0f), "after a line with no options the wheel fades in");
            yield return WaitSettled(ui);

            var seven = Enumerable.Range(1, 7).Select(i => "Option " + i + ".").ToArray();
            NewLine(component, ui, Said("Pick.", null, seven));
            Assert.That(ui.wheel.gameObject.activeInHierarchy, Is.False, "seven options are listed");
            Assert.That(options.alpha, Is.EqualTo(0f), "the list fades in after the wheel");
            yield return WaitSettled(ui);
            NewLine(component, ui, Said("Pick.", null, seven.Append("Option 8.").ToArray()));
            Assert.That(options.alpha, Is.EqualTo(0f), "and on every line");
            yield return WaitSettled(ui);
            NewLine(component, ui, Said("Pick.", null, "A.", "B."));
            Assert.That(ui.wheel.gameObject.activeInHierarchy, Is.True);
            Assert.That(options.alpha, Is.EqualTo(0f), "a wheel after the list comes up with its fade");
            yield return WaitSettled(ui);
            NewLine(component, ui, Said("Pick.", null, "C.", "D.", "E."));
            Assert.That(options.alpha, Is.EqualTo(1f), "and the next stays up");
        }

        // One to six options take the slots runtime-layout.js gives them; from seven they are listed in the Wheel's place.
        [UnityTest]
        public IEnumerator OneOptionTakesTheRightMiddleAndSevenOrMoreAreListed()
        {
            var (component, ui) = Staged(1920f);
            yield return WaitSettled(ui);

            ui.HandleDialogueUpdated(Said("Pick.", null, "Only."));
            yield return WaitSettled(ui);
            Assert.That(Drawn(ui.wheel), Is.True);
            AssertNear(RectOf(Shown(ui, "Option1")), Segments["Option2"], 2f, "one option takes right-middle");
            Assert.That(Drawn(Shown(ui, "Option2")), Is.False, "and no other");
            Assert.That(ui.PressKey(StoryFlowTemplateKey.Digit2), Is.False, "2 with one option does nothing");

            foreach (int count in new[] { 7, 10 })
            {
                var texts = Enumerable.Range(1, count).Select(i => "Option " + i + ".").ToArray();
                ui.HandleDialogueUpdated(Said("Pick.", null, texts));
                yield return WaitSettled(ui);
                Assert.That(ui.wheel.gameObject.activeInHierarchy, Is.False, count + " options: the Wheel is inactive");
                float height = count * 40 + (count - 1) * 16f;
                float top = 1072f - height;
                for (int i = 1; i <= count; i++)
                {
                    var row = Shown(ui, "Option" + i);
                    Assert.That(row, Is.Not.Null, count + " options: Option" + i + " shown");
                    Assert.That(row.parent, Is.SameAs(ui.list), "a row of the list");
                    Assert.That(Drawn(row), Is.True);
                    AssertNear(RectOf(row), new[] { 410f, top + (i - 1) * 56f, 1100f, 40f }, 2f, count + " options: Option" + i);
                    Assert.That(row.GetComponent<StoryFlowTemplateOptionButton>().label.text, Is.EqualTo(texts[i - 1]));
                }
                Assert.That(Shown(ui, "Option" + (count + 1)), Is.Null, "no row past them");
                var line = RectOf(ui.lineText);
                Assert.That(line[1] + line[3], Is.EqualTo(top - 26f).Within(2f), count + " options: the Line rises with the list");
                Assert.That(ui.PressKey((StoryFlowTemplateKey)(StoryFlowTemplateKey.Digit1 + 7)), Is.EqualTo(count > 7),
                    count + " options: 8 reaches a row only when there is an eighth");
                Assert.That(NodeOf(component), Is.EqualTo(Narration), "a made-up option leads nowhere");
            }
            Assert.That(ui.PressKey(StoryFlowTemplateKey.Digit9), Is.True, "9 chooses the ninth of ten rows");

            ui.HandleDialogueUpdated(Said("Pick.", null, "A.", "B.", "C."));
            yield return WaitSettled(ui);
            Assert.That(ui.wheel.gameObject.activeInHierarchy, Is.True, "back to three: the ring again");
            Assert.That(Shown(ui.list, "Option1"), Is.Null, "the list's rows hidden");
            AssertParts(ui, "three again", With(new Dictionary<string, float[]> { ["Line"] = Line, ["Leave"] = Leave }, Ring(3)));
            Assert.That(ui.PressKey(StoryFlowTemplateKey.Digit4), Is.False, "4 with three options does nothing");

            ui.HandleDialogueUpdated(Said("Pick.", null));
            yield return WaitSettled(ui);
            Assert.That(Drawn(ui.wheel), Is.False, "no options: the Wheel hides");
            AssertNear(RectOf(ui.lineText), Line, 4f, "and the Line stays put");
        }

        // Options with an input type are never drawn, and the keys reach only the options shown.
        [UnityTest]
        public IEnumerator InputOptionsAreNeverDrawn()
        {
            var (_, ui) = Staged(1920f);
            yield return WaitSettled(ui);
            var mixed = Said("Name yourself.", null, "A.", "Your name", "B.", "C.");
            mixed.Options[1].InputType = "string";
            ui.HandleDialogueUpdated(mixed);
            yield return WaitSettled(ui);
            AssertParts(ui, "an input option", With(new Dictionary<string, float[]> { ["Line"] = Line, ["Leave"] = Leave }, Ring(3)));
            Assert.That(Labels(ui), Is.EqualTo(new[] { "A.", "B.", "C." }));
            Assert.That(ui.PressKey(StoryFlowTemplateKey.Digit4), Is.False, "4 reaches no fourth option");
        }

        // Story text shows as written in the Line and on the labels, white space collapsed.
        [UnityTest]
        public IEnumerator TextShowsAsWrittenWithItsWhiteSpaceCollapsed()
        {
            var (_, ui) = Staged(1920f);
            yield return WaitSettled(ui);
            const string markup = "<b>x</b> {y} <color=red>z</color> <noparse>w</noparse> \\n";
            ui.HandleDialogueUpdated(Said(markup, null, markup, "Go\n  on. "));
            yield return WaitSettled(ui);
            ui.lineText.ForceMeshUpdate();
            Assert.That(ui.lineText.GetParsedText(), Is.EqualTo(markup), "a line that looks like markup shows its characters");
            var label = ui.wheel.options[0].label;
            label.ForceMeshUpdate();
            Assert.That(label.GetParsedText(), Is.EqualTo(markup), "so does a label");
            Assert.That(ui.wheel.options[1].label.text, Is.EqualTo("Go on."), "a label's white space collapses");
            ui.HandleDialogueUpdated(Said("  One\n\ntwo   three \r\n", "Mara"));
            yield return WaitSettled(ui);
            Assert.That(ui.lineText.text, Is.EqualTo("Mara: One two three"));
        }

        // The highlight lights its option's segment and label, and the pointer turns to it the short way round. From
        // rest it faces a new angle at once, and it rests a moment after the highlight goes.
        [UnityTest]
        public IEnumerator ThePointerFollowsTheHighlight()
        {
            var (_, ui) = Staged(1920f);
            var six = Said("Pick.", null, "A.", "B.", "C.", "D.", "E.", "F.");
            ui.HandleDialogueUpdated(six);
            yield return WaitSettled(ui);
            var wheel = ui.wheel;
            Assert.That(Colours(wheel), Has.No.Member((Color32)wheel.hoverFill), "nothing lit at first");

            Hover(Shown(ui, "Option3"));
            Assert.That(ui.IsSettled, Is.False, "the pointer's turn keeps the template unsettled");
            yield return WaitSettled(ui);
            Assert.That(wheel.PointerAngle, Is.EqualTo(StoryFlowWheelLayout.SlotAngle("right-bottom")), "the pointer faces Option3");
            Assert.That(wheel.PointerSlide, Is.EqualTo(1f), "out of the hub");
            Assert.That(Colours(wheel), Has.Member((Color32)wheel.hoverFill), "Option3's segment wears the hover fill");
            AssertColor(wheel.options[2].label.color, wheel.hoverText, 0.5f / 255f, "and its label the hover text colour");
            AssertColor(wheel.options[0].label.color, wheel.normalText, 0.5f / 255f, "the others keep theirs");

            Assert.That(ui.PressKey(StoryFlowTemplateKey.Down), Is.True);
            yield return WaitSettled(ui);
            Assert.That(wheel.PointerAngle, Is.EqualTo(-130f).Within(0.001f), "from right-bottom to left-top the short way: 50 to -130");
            AssertColor(wheel.options[2].label.color, wheel.normalText, 0.5f / 255f, "Option3 unlit");
            AssertColor(wheel.options[3].label.color, wheel.hoverText, 0.5f / 255f, "Option4 lit");

            ui.HandleDialogueUpdated(six);
            yield return WaitSettled(ui);
            Assert.That(wheel.PointerAngle, Is.EqualTo(-130f).Within(0.001f), "the line drawn again keeps the pointer");
            Assert.That(wheel.PointerSlide, Is.EqualTo(1f));

            Hover(Shown(ui, "Option1"));
            yield return WaitSettled(ui);
            Assert.That(wheel.PointerAngle, Is.EqualTo(-50f).Within(0.001f), "out already, it turns to Option1: -130 to -50");
            Unhover(Shown(ui, "Option1"));
            Assert.That(wheel.PointerSlide, Is.EqualTo(1f), "it stays out for a moment after the highlight goes");
            Assert.That(ui.IsSettled, Is.False, "the rest still to come keeps the template unsettled");
            yield return WaitSettled(ui);
            Assert.That(wheel.PointerSlide, Is.EqualTo(0f), "then rests");
            Assert.That(wheel.PointerAngle, Is.EqualTo(-50f).Within(0.001f), "facing where it pointed");

            Hover(Shown(ui, "Option6"));
            Assert.That(wheel.PointerAngle, Is.EqualTo(130f).Within(0.001f), "from rest it faces Option6 at once, with no sweep");
            yield return WaitSettled(ui);
            Assert.That(wheel.PointerAngle, Is.EqualTo(130f).Within(0.001f));
            Assert.That(wheel.PointerSlide, Is.EqualTo(1f), "and slides out");
        }

        // The ring's mesh draws something, all of it inside the Wheel's 1100 x 320, at rest and with the pointer out.
        [UnityTest]
        public IEnumerator TheMeshLiesInsideTheWheel()
        {
            var (_, ui) = Staged(1920f);
            ui.HandleDialogueUpdated(Said("Pick.", null, "A.", "B.", "C.", "D.", "E.", "F."));
            yield return WaitSettled(ui);
            AssertMeshInside(ui.wheel, "at rest");
            Hover(Shown(ui, "Option4"));
            yield return WaitSettled(ui);
            AssertMeshInside(ui.wheel, "with the pointer out at left-top");
        }

        // The back is painted first, under every other part: its fill, the ellipse of the outer edge, then the line round
        // it, the band out to the ellipse EDGE.WIDTH wider, the two sharing their seam. Then each option's leader lies on
        // its dark edge, one colour in every look, and the slots no option takes have none.
        [UnityTest]
        public IEnumerator TheBackLiesUnderTheRingAndEachLeaderOverItsEdge()
        {
            var (_, ui) = Staged(1920f);
            ui.HandleDialogueUpdated(Said("Pick.", null, "A.", "B.", "C."));
            yield return WaitSettled(ui);
            var wheel = ui.wheel;
            var g = StoryFlowWheelLayout.Compute(1100f, 320f, 16f);
            var rect = wheel.rectTransform.rect;
            var centre = new Vector2(g.Cx, g.Cy);
            Vector2 OnWheel(UIVertex v) => new Vector2(v.position.x - rect.xMin, rect.yMax - v.position.y);
            float Reach(Vector2 p, float rx, float ry) => new Vector2((p.x - centre.x) / rx, (p.y - centre.y) / ry).magnitude;

            var triangles = Triangles(wheel);
            Color32 fill = wheel.backFill, edge = wheel.edgeColor;
            int at = 0;
            while (at < triangles.Count && triangles[at].All(v => v.color.Equals(fill))) at++;
            Assert.That(at, Is.GreaterThan(0), "the back's fill comes first");
            float outer = g.Outer, tilt = (float)StoryFlowWheelLayout.WHEEL.TILT, w = (float)StoryFlowWheelLayout.WHEEL.EDGE.WIDTH;
            foreach (var v in triangles.Take(at).SelectMany(t => t))
                Assert.That(Reach(OnWheel(v), outer, tilt * outer), Is.LessThanOrEqualTo(1.0005f), "the fill lies inside the outer edge's ellipse: " + OnWheel(v));
            Assert.That(triangles.Take(at).SelectMany(t => t).Max(v => Reach(OnWheel(v), outer, tilt * outer)), Is.EqualTo(1f).Within(0.0005f),
                "and reaches it");
            int band = at;
            while (at < triangles.Count && triangles[at].All(v => v.color.Equals(edge))) at++;
            Assert.That(at, Is.GreaterThan(band), "the line round the back comes next");
            foreach (var v in triangles.Skip(band).Take(at - band).SelectMany(t => t))
            {
                var p = OnWheel(v);
                Assert.That(Reach(p, outer, tilt * outer), Is.GreaterThanOrEqualTo(0.9995f), "the line lies outside the fill: " + p);
                Assert.That(Reach(p, outer + w, tilt * outer + w), Is.LessThanOrEqualTo(1.0005f), "and inside the ellipse EDGE.WIDTH wider: " + p);
            }
            Assert.That(triangles.Skip(at).SelectMany(t => t).Count(v => v.color.Equals(fill)), Is.Zero, "the back is drawn once");

            AssertEdges(wheel, g, triangles.Skip(at).ToList(), 3, "at rest");
            Hover(Shown(ui, "Option2"));
            yield return WaitSettled(ui);
            AssertEdges(wheel, g, Triangles(wheel).Skip(at).ToList(), 3, "with Option2 hovered");
            ui.HandleDialogueUpdated(Said("Pick.", null, "A.", "B.", "C.", "D.", "E.", "F."));
            yield return WaitSettled(ui);
            AssertEdges(wheel, g, Triangles(wheel).Skip(at).ToList(), 6, "with six options");
        }

        // A Linear project converts the Wheel's translucent fills and its hub once, over black (U17), and its back and dark
        // edge as shades over the scene.
        [Test]
        public void ALinearProjectConvertsTheWheelsFills()
        {
            var ui = Object.Instantiate(Resources.Load<GameObject>(Prefab)).GetComponent<StoryFlowDialogueWheelUI>();
            try
            {
                typeof(StoryFlowTemplateUI).GetMethod("MatchLinearFills", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(ui, null);
                AssertColor(ui.wheel.normalFill, StoryFlowTemplateColor.LinearMatch(Hex("8291a28c"), Color.black), 0.5f / 255f, "normal fill");
                AssertColor(ui.wheel.hoverFill, StoryFlowTemplateColor.LinearMatch(Hex("ff8a1fd9"), Color.black), 0.5f / 255f, "hover fill");
                AssertColor(ui.wheel.disabledFill, StoryFlowTemplateColor.LinearMatch(Hex("8291a233"), Color.black), 0.5f / 255f, "disabled fill");
                AssertColor(ui.wheel.hubFar, StoryFlowTemplateColor.LinearMatch(Hex("07090cc7"), Color.black), 0.5f / 255f, "hub's far edge");
                AssertColor(ui.wheel.hubNear, StoryFlowTemplateColor.LinearMatch(Hex("8291a242"), Color.black), 0.5f / 255f, "hub's near edge");
                AssertColor(ui.wheel.backFill, new Color(0f, 0f, 0f, 0.8294f), 0.5f / 255f, "the back's fill, a shade that darkens white as StoryFlow Editor's 0.55 does");
                AssertColor(ui.wheel.edgeColor, new Color(0f, 0f, 0f, 0.9669f), 0.5f / 255f, "the dark edge, a shade that darkens white as StoryFlow Editor's 0.8 does");
                Assert.That(ui.wheel.normalFill, Is.Not.EqualTo(Hex("8291a28c")), "converted");
            }
            finally
            {
                Object.DestroyImmediate(ui.gameObject);
            }
        }

        // ---------------------------------------------------------------------------------------------------------
        // runtime-layout.js
        // ---------------------------------------------------------------------------------------------------------

        // wheelLabelCss and the label anchors: worked out by hand at [1100, 320] gap 16. The ring's middle radius is
        // (153.6 + 125.952) / 2 = 139.776, so right-top's label centres on 160 + 139.776 sin(-50 deg) = 52.925.
        [UnityTest]
        public IEnumerator TheLabelsCentreOnTheirAnchors()
        {
            var geometry = StoryFlowWheelLayout.Compute(1100f, 320f, 16f);
            var label = geometry.Slots["right-top"].Label;
            Assert.That(label.Y, Is.EqualTo(52.925f).Within(0.0011f));
            var box = StoryFlowWheelLayout.LabelRect(label, 24f);
            Assert.That(new[] { box.x, box.y, box.width, box.height }, Is.EqualTo(new[] { 799.472f, 40.925f, 300.528f, 24f }).Within(0.0011f),
                "translateY(-50%): a 24 du label from 40.925 to 64.925");

            var (_, ui) = Staged(1920f);
            ui.HandleDialogueUpdated(Said("Pick.", null, "A.", "B.", "C.", "D.", "E.", "F."));
            yield return WaitSettled(ui);
            var expected = new[] { (1209.472f, 804.925f), (1209.472f, 912f), (1209.472f, 1019.075f), (410f, 804.925f), (410f, 912f), (410f, 1019.075f) };
            for (int i = 0; i < 6; i++)
            {
                var text = ui.wheel.options[i].label;
                var rect = RectOf(text);
                Assert.That(rect[0], Is.EqualTo(expected[i].Item1).Within(0.5f), "OptionLabel" + (i + 1) + "'s x");
                Assert.That(rect[2], Is.EqualTo(300.528f).Within(0.5f), "OptionLabel" + (i + 1) + "'s width");
                Assert.That(rect[1] + rect[3] / 2f, Is.EqualTo(expected[i].Item2).Within(0.5f), "OptionLabel" + (i + 1) + " centres on its y");
                Assert.That(rect[3], Is.GreaterThan(20f), "OptionLabel" + (i + 1) + " is a line tall");
                Assert.That(text.alignment, Is.EqualTo(i < 3 ? TextAlignmentOptions.Left : TextAlignmentOptions.Right), "right labels left aligned, left ones right aligned");
            }
        }

        // wheelPointerTurnCss and wheelPointerCircleTurnCss, worked out by hand at [1100, 320] gap 16: the arrow's box is
        // [534.64, 138.496, 30.72, 30.72] about (550, 153.856), its tip (28.262, 15.36) in it, 12.902 right of the
        // middle. Out, translateX(310.5%) is 95.3856, so the tip lies 108.2876 along the angle: at -50 deg that is
        // (69.6059, -82.9529), squashed by scaleY(0.5) to (69.6059, -41.4764), so (619.6059, 112.3794).
        [Test]
        public void ThePointersTurnChainMatchesTheRuntime()
        {
            var geometry = StoryFlowWheelLayout.Compute(1100f, 320f, 16f);
            var points = StoryFlowWheelLayout.PointerPoints(geometry);
            var outPose = StoryFlowWheelLayout.PointerArrow(geometry, true);
            Assert.That(outPose.Out, Is.EqualTo(95.3856f).Within(0.0011f));
            Assert.That(outPose.Scale, Is.EqualTo(1f));
            Assert.That(outPose.Opacity, Is.EqualTo(1f));
            var restPose = StoryFlowWheelLayout.PointerArrow(geometry, false);
            Assert.That(new[] { restPose.Out, restPose.Scale, restPose.Opacity }, Is.EqualTo(new[] { 0f, 0.35f, 0f }));
            Assert.That(StoryFlowWheelLayout.PointerCircle(false), Is.EqualTo((1f, 0.4f)));
            Assert.That(StoryFlowWheelLayout.PointerCircle(true), Is.EqualTo((0.35f, 0f)));

            AssertPoint(StoryFlowWheelLayout.PointerChain(geometry, points[0], -50f, outPose.Out, 1f), 619.6059f, 112.3794f, "the tip out at right-top");
            // The notch, (9.83, 15.36), 5.53 left of the middle: 89.8556 along -50 deg is (57.7581, -68.8335), so
            // (607.7581, 119.4393) after the squash.
            AssertPoint(StoryFlowWheelLayout.PointerChain(geometry, points[2], -50f, outPose.Out, 1f), 607.7581f, 119.4393f, "the notch out at right-top");
            // At rest, scale(0.35) about the middle at 0 deg: the tip 12.902 x 0.35 = 4.5157 right, the back corner
            // (2.458, 0.614) 12.902 left and 14.746 up, x 0.35 then halved: (545.4843, 151.2755).
            AssertPoint(StoryFlowWheelLayout.PointerChain(geometry, points[0], 0f, restPose.Out, restPose.Scale), 554.5157f, 153.856f, "the tip at rest");
            AssertPoint(StoryFlowWheelLayout.PointerChain(geometry, points[1], 0f, restPose.Out, restPose.Scale), 545.4843f, 151.2755f, "a back corner at rest");
            AssertPoint(StoryFlowWheelLayout.PointerChain(geometry, points[0], 50f, outPose.Out, 1f), 619.6059f, 195.3326f, "the tip out at right-bottom");
        }

        // ---------------------------------------------------------------------------------------------------------
        // Helpers
        // ---------------------------------------------------------------------------------------------------------

        // A Dialogue Wheel the style made for a component on the parity story, started and staged at widthDu.
        private (StoryFlowComponent component, StoryFlowDialogueWheelUI ui) Staged(float widthDu)
        {
            var component = Start(Import("parity"), BuiltInUIStyle.DialogueWheel);
            var ui = (StoryFlowDialogueWheelUI)component.DialogueUI;
            Stage(ui, widthDu);
            return (component, ui);
        }

        // The wheel golden's case for the prefab's Wheel: 1100 x 320, labels 16 after their leaders.
        private static readonly System.Lazy<JObject> GoldenWheel = new System.Lazy<JObject>(() =>
            ((JArray)JObject.Parse(File.ReadAllText(Path.Combine(Directory.GetCurrentDirectory(), "TemplateFixtures", "wheel-golden.json")))["cases"])
            .Cast<JObject>()
            .Single(c => (float)c["size"][0] == 1100f && (float)c["size"][1] == 320f && (float)c["gap"] == 16f)
            .Value<JObject>("geometry"));

        // A shape of the golden's geometry, its points placed on the Wheel: a stretch, or with part, one of a slot's.
        private static Vector2[] GoldenShape(string group, string name, string part = null)
        {
            var shape = GoldenWheel.Value[group][name];
            if (part != null) shape = shape[part];
            var box = shape["box"];
            return shape["points"].Select(p => new Vector2((float)p[0] + (float)box[0], (float)p[1] + (float)box[1])).ToArray();
        }

        // The hub's centre: the first point of every slot's share of the hub.
        private static Vector2 HubCentre() => GoldenShape("slots", "right-middle", "hubHit")[0];

        // A point well inside slot's share of the hub: 0.6 of the way from the hub's centre to the middle of its arc.
        private static Vector2 InHub(string slot)
        {
            var hub = GoldenShape("slots", slot, "hubHit");
            return Vector2.Lerp(hub[0], (hub[4] + hub[5]) / 2f, 0.6f);
        }

        // The bend of slot's leader band, on its leader line.
        private static Vector2 OnLeader(string slot)
        {
            var band = GoldenShape("slots", slot, "leaderHit");
            return (band[1] + band[4]) / 2f;
        }

        // A point of slot's leader band 3 du before its label, past the line's drawn end.
        private static Vector2 BeforeLabel(string slot)
        {
            var band = GoldenShape("slots", slot, "leaderHit");
            float side = slot.StartsWith("right-") ? 1f : -1f;
            return (band[2] + band[3]) / 2f - new Vector2(3f * side, 0f);
        }

        // The middle of a section, halfway across it between its outer arc's fourth point and the inner arc's.
        private static Vector2 InSection(Vector2[] outline) => (outline[3] + outline[outline.Length - 1 - 3]) / 2f;

        // The text of each label on the ring, Option1 first.
        private static List<string> Labels(StoryFlowDialogueWheelUI ui)
            => ui.wheel.options.Where(option => option.gameObject.activeInHierarchy).Select(option => option.label.text).ToList();

        // Every part in expected is drawn where it says, within 2 du or 4 for the Line; every other part the parity
        // contract measures is absent, under every name it may have.
        private static void AssertParts(StoryFlowDialogueWheelUI ui, string state, Dictionary<string, float[]> expected)
        {
            foreach (var part in Parts)
            {
                var drawn = ui.GetComponentsInChildren<Transform>(true).Where(t => t.name == part && Drawn(t)).ToList();
                if (!expected.TryGetValue(part, out var rect))
                {
                    Assert.That(drawn, Is.Empty, state + ": " + part + " is absent");
                    continue;
                }
                Assert.That(drawn, Has.Count.EqualTo(1), state + ": " + part + " is drawn once");
                AssertNear(RectOf(drawn[0]), rect, part == "Line" ? 4f : 2f, state + ": " + part);
            }
        }

        // The point at wheelPoint on the Wheel, as a screen point of the World Space canvas Stage made: one unit a pixel.
        private static Vector2 OnScreen(StoryFlowWheelGraphic wheel, Vector2 wheelPoint)
        {
            var rect = wheel.rectTransform.rect;
            return wheel.rectTransform.TransformPoint(new Vector3(rect.xMin + wheelPoint.x, rect.yMax - wheelPoint.y, 0f));
        }

        // Exactly the option at index (-1 for none) takes wheelPoint.
        private static void AssertTakenBy(StoryFlowWheelOption[] options, StoryFlowWheelGraphic wheel, Vector2 wheelPoint, int index, string because)
        {
            var screen = OnScreen(wheel, wheelPoint);
            for (int i = 0; i < options.Length; i++)
                Assert.That(options[i].IsRaycastLocationValid(screen, null), Is.EqualTo(i == index), because + ": Option" + (i + 1));
        }

        // The vertices the Wheel would draw now.
        private static List<UIVertex> MeshOf(Graphic graphic)
        {
            var populate = typeof(Graphic).GetMethod("OnPopulateMesh", BindingFlags.Instance | BindingFlags.NonPublic, null, new[] { typeof(VertexHelper) }, null);
            using (var helper = new VertexHelper())
            {
                populate.Invoke(graphic, new object[] { helper });
                var vertices = new List<UIVertex>();
                helper.GetUIVertexStream(vertices);
                return vertices;
            }
        }

        // The triangles the Wheel would draw now, in the order it draws them.
        private static List<UIVertex[]> Triangles(Graphic graphic)
        {
            var vertices = MeshOf(graphic);
            return Enumerable.Range(0, vertices.Count / 3).Select(i => vertices.Skip(i * 3).Take(3).ToArray()).ToList();
        }

        // After the back, each shown option's edge, two quads in edgeColor at its edge's outline, comes right before its
        // leader, two quads in its leader's colour; no other triangle wears edgeColor.
        private static void AssertEdges(StoryFlowWheelGraphic wheel, StoryFlowWheelLayout.WheelGeometry g, List<UIVertex[]> triangles, int shown, string state)
        {
            Color32 edge = wheel.edgeColor;
            var rect = wheel.rectTransform.rect;
            var slots = StoryFlowWheelLayout.Slots(shown);
            var leaders = new HashSet<Color32>(new Color32[] { wheel.normalLeader, wheel.hoverLeader, wheel.pressedLeader, wheel.disabledLeader });
            var edges = Enumerable.Range(0, triangles.Count).Where(i => triangles[i].All(v => v.color.Equals(edge))).ToList();
            Assert.That(edges, Has.Count.EqualTo(4 * shown), state + ": two quads of edge for each option");
            Assert.That(triangles.SelectMany(t => t).Count(v => v.color.Equals(edge)), Is.EqualTo(12 * shown), state + ": nothing else wears the edge's colour");
            for (int i = 0; i < shown; i++)
            {
                int first = edges[4 * i];
                Assert.That(edges.Skip(4 * i).Take(4), Is.EqualTo(Enumerable.Range(first, 4)), state + ": Option" + (i + 1) + "'s edge is one run");
                Assert.That(triangles.Skip(first + 4).Take(4).All(t => t.All(v => leaders.Contains(v.color))), Is.True,
                    state + ": Option" + (i + 1) + "'s leader lies right over its edge");
                var outline = StoryFlowWheelLayout.Placed(g.Slots[slots[i]].Edge);
                foreach (var v in triangles.Skip(first).Take(4).SelectMany(t => t))
                {
                    var p = new Vector2(v.position.x - rect.xMin, rect.yMax - v.position.y);
                    Assert.That(outline.Min(o => (o - p).magnitude), Is.LessThan(0.001f), state + ": Option" + (i + 1) + "'s edge is drawn at its outline: " + p);
                }
            }
        }

        private static List<Color32> Colours(Graphic graphic) => MeshOf(graphic).Select(vertex => vertex.color).Distinct().ToList();

        private static void AssertMeshInside(StoryFlowWheelGraphic wheel, string because)
        {
            var vertices = MeshOf(wheel);
            Assert.That(vertices, Is.Not.Empty, because + ": the Wheel draws");
            var rect = wheel.rectTransform.rect;
            foreach (var vertex in vertices)
            {
                Assert.That(vertex.position.x, Is.InRange(rect.xMin - 0.01f, rect.xMax + 0.01f), because + ": " + vertex.position);
                Assert.That(vertex.position.y, Is.InRange(rect.yMin - 0.01f, rect.yMax + 0.01f), because + ": " + vertex.position);
            }
        }

        private static void AssertPoint(Vector2 actual, float x, float y, string because)
        {
            Assert.That(actual.x, Is.EqualTo(x).Within(0.002f), because + ": " + actual);
            Assert.That(actual.y, Is.EqualTo(y).Within(0.002f), because + ": " + actual);
        }
    }
}
