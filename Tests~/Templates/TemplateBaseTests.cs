using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using StoryFlow.Data;
using StoryFlow.UI;
using StoryFlow.UI.Templates;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace StoryFlow.Tests
{
    /// <summary>
    /// The template base on <see cref="TestTemplate"/>, a template made in code with the parts the base looks for, bound
    /// to a real component on the dialogue log fixture's parity story: the Stage at other widths, Back and Leave, the
    /// keys, the highlight and its look, clicks, the fades, the log, the selection handed back to the game and the
    /// styles' fallbacks. The base's helpers (text, Linear match, curves) are checked without a dialogue.
    /// </summary>
    public class TemplateBaseTests : TemplateTestKit
    {
        // The option rows' fills: the sheets' Subtitles fills for normal, lit and disabled, the raw hover the base must
        // never draw on an option and the press, drawn while a row is held down.
        private static readonly Color Fill = Hex("8291a266");
        private static readonly Color LitFill = Hex("8291a2a6");
        private static readonly Color OffFill = Hex("8291a233");
        private static readonly Color RawHoverFill = Hex("ff000080");
        private static readonly Color PressFill = Hex("00ff0080");
        private static readonly Color BackHover = Hex("ffffff1a");

        // ---------------------------------------------------------------------------------------------------------
        // Set-up
        // ---------------------------------------------------------------------------------------------------------

        [Test]
        public void AwakeHidesTheFrameStretchesTheStageAndLetsClicksThrough()
        {
            var template = Build();
            Assert.That(template.frame != null, Is.True, "the base adds the frame");
            Assert.That(template.frame.gameObject, Is.EqualTo(template.gameObject), "on the template's root");
            Assert.That(template.frame.alpha, Is.EqualTo(0f), "hidden until a dialogue starts");
            Assert.That(template.frame.blocksRaycasts, Is.False);
            Assert.That(template.frame.interactable, Is.False);
            var stage = (RectTransform)Find(template, "Stage");
            Assert.That(stage.anchorMin, Is.EqualTo(Vector2.zero));
            Assert.That(stage.anchorMax, Is.EqualTo(Vector2.one));
            Assert.That(stage.offsetMin, Is.EqualTo(Vector2.zero));
            Assert.That(stage.offsetMax, Is.EqualTo(Vector2.zero));
            Assert.That(template.line.raycastTarget, Is.False, "the Line lets its clicks through to the Stage");
            Assert.That(stage.GetComponent<StoryFlowTemplateStage>().raycastTarget, Is.True, "the Stage takes them");
            Assert.That(template.backButton.navigation.mode, Is.EqualTo(Navigation.Mode.None));
            Assert.That(template.leaveButton.navigation.mode, Is.EqualTo(Navigation.Mode.None));
        }

        // Stages 1440 and 2520 du wide, and a stage turned from 1920 to 1440 du while a line shows.
        [UnityTest]
        public IEnumerator TheStageFillsTheCanvasWithBackAndLeaveInsideAtEveryWidth()
        {
            var template = Build();
            var component = Start(Import("parity"), BuiltInUIStyle.None, template);
            yield return WaitSettled(template);
            var stage = Find(template, "Stage");
            foreach (var width in new[] { 1920f, 1440f, 2520f })
            {
                Stage(template, width);
                AssertRect(RectOf(stage), 0f, 0f, width, 1080f, "the Stage at " + width);
                AssertRect(RectOf(template.backButton), 24f, 1024f, 32f, 32f, "Back at " + width);
                AssertRect(RectOf(template.leaveButton), width - 56f, 1024f, 32f, 32f, "Leave at " + width);
            }
            Stage(template, 1920f);
            component.AdvanceDialogue();
            yield return WaitSettled(template);
            Stage(template, 1440f);
            yield return null;
            Assert.That(NodeOf(component), Is.EqualTo(Speaker));
            AssertRect(RectOf(stage), 0f, 0f, 1440f, 1080f, "the Stage changed to 1440 while a line shows");
            AssertRect(RectOf(template.backButton), 24f, 1024f, 32f, 32f, "Back changed to 1440 while a line shows");
            AssertRect(RectOf(template.leaveButton), 1384f, 1024f, 32f, 32f, "Leave changed to 1440 while a line shows");
        }

        // ---------------------------------------------------------------------------------------------------------
        // Back and Leave
        // ---------------------------------------------------------------------------------------------------------

        [UnityTest]
        public IEnumerator BackHidesOnTheFirstLineAndShowsOnceThereIsALineToGoBackTo()
        {
            var template = Build();
            var component = Start(Import("parity"), BuiltInUIStyle.None, template);
            var back = template.backButton;
            yield return WaitSettled(template);
            Assert.That(back.interactable, Is.False, "the base still makes Back not interactable on the first line");
            AssertBack(template, false, "Back is hidden on the first line");
            Assert.That(back.gameObject.activeSelf, Is.True, "hidden Back keeps its place");
            Assert.That(((RectTransform)back.transform).rect.size, Is.EqualTo(new Vector2(32f, 32f)), "hidden Back keeps its space");
            component.AdvanceDialogue();
            Assert.That(back.interactable, Is.True, "the base makes Back interactable after an advance");
            yield return null;
            AssertBack(template, true, "Back shows after an advance");
            yield return WaitSettled(template);
            Click(back);
            Assert.That(NodeOf(component), Is.EqualTo(Narration), "a click on Back goes back");
            Assert.That(template.Shown.Last(), Is.EqualTo((StoryFlowTemplateShow.Restored, Narration)));
            yield return WaitSettled(template);
            AssertBack(template, false, "Back hides again on the first line");
            component.AdvanceDialogue();
            yield return WaitSettled(template);
            template.SetBackAllowed(false);
            Assert.That(back.interactable, Is.False);
            yield return null;
            AssertBack(template, false, "SetBackAllowed(false) hides Back");
            template.SetBackAllowed(true);
            yield return null;
            AssertBack(template, true, "SetBackAllowed(true) shows it again");
        }

        [UnityTest]
        public IEnumerator LeaveAndEscapeEachEndTheDialogue()
        {
            var template = Build();
            var component = Start(Import("parity"), BuiltInUIStyle.None, template);
            yield return WaitSettled(template);
            Click(template.leaveButton);
            Assert.That(component.IsDialogueActive(), Is.False, "Leave ends the dialogue");
            Assert.That(template.frame.alpha, Is.EqualTo(0f), "and the template hides at once");
            Assert.That(template.frame.blocksRaycasts, Is.False, "and lets the game's clicks through");
            component.StartDialogue();
            yield return WaitSettled(template);
            Assert.That(template.PressKey(StoryFlowTemplateKey.Escape), Is.True);
            Assert.That(component.IsDialogueActive(), Is.False, "Escape ends the dialogue");
        }

        // ---------------------------------------------------------------------------------------------------------
        // Keys, the highlight and the wheel
        // ---------------------------------------------------------------------------------------------------------

        [UnityTest]
        public IEnumerator KeysChooseMoveTheHighlightAdvanceAndLeave()
        {
            var template = Build();
            var component = Start(Import("parity"), BuiltInUIStyle.None, template);
            yield return WaitSettled(template);
            Assert.That(template.PressKey(StoryFlowTemplateKey.Space), Is.True);
            Assert.That(NodeOf(component), Is.EqualTo(Speaker), "Space goes on from a line that can");
            template.PressKey(StoryFlowTemplateKey.Space);
            Assert.That(NodeOf(component), Is.EqualTo(Options3), "Space goes on to the options");
            var three = OptionTexts(component);
            Assert.That(template.PressKey(StoryFlowTemplateKey.Digit1), Is.False);
            Assert.That(template.PressKey(StoryFlowTemplateKey.Down), Is.False);
            Assert.That(NodeOf(component), Is.EqualTo(Options3), "keys do nothing while the options fade in");
            Assert.That(template.Highlights, Is.Empty);
            Assert.That(Events.currentSelectedGameObject, Is.EqualTo(StageOf(template)), "with no option highlighted the Stage holds the selection");
            yield return WaitSettled(template);
            Assert.That(template.PressKey(StoryFlowTemplateKey.Enter), Is.False);
            Assert.That(NodeOf(component), Is.EqualTo(Options3), "Enter with no highlight does nothing");
            Assert.That(template.PressKey(StoryFlowTemplateKey.Digit7), Is.False);
            Assert.That(NodeOf(component), Is.EqualTo(Options3), "7 on a line with 3 options does nothing");
            Assert.That(template.PressKey(StoryFlowTemplateKey.Space), Is.False);
            Assert.That(NodeOf(component), Is.EqualTo(Options3), "Space does nothing on a line with options");
            template.PressKey(StoryFlowTemplateKey.Down);
            AssertHighlight(template, 0, "with no highlight Down highlights the first option");
            template.PressKey(StoryFlowTemplateKey.Down);
            AssertHighlight(template, 1, "Down moves the highlight down");
            template.PressKey(StoryFlowTemplateKey.Down);
            template.PressKey(StoryFlowTemplateKey.Down);
            AssertHighlight(template, 2, "Down stops at the last option, no wrap");
            template.PressKey(StoryFlowTemplateKey.Up);
            AssertHighlight(template, 1, "Up moves the highlight up");
            template.PressKey(StoryFlowTemplateKey.Up);
            template.PressKey(StoryFlowTemplateKey.Up);
            AssertHighlight(template, 0, "Up stops at the first option, no wrap");
            Assert.That(template.PressKey(StoryFlowTemplateKey.Digit1), Is.True);
            Assert.That(NodeOf(component), Is.EqualTo(Options6), "1 chooses the first option");
            Assert.That(LastReply(component), Is.EqualTo(three[0]));
            AssertHighlight(template, -1, "a new line has no highlight");
            var six = OptionTexts(component);
            yield return WaitSettled(template);
            template.PressKey(StoryFlowTemplateKey.Up);
            AssertHighlight(template, 5, "with no highlight Up highlights the last option");
            template.PressKey(StoryFlowTemplateKey.Up);
            Assert.That(template.PressKey(StoryFlowTemplateKey.F), Is.True);
            Assert.That(NodeOf(component), Is.EqualTo(Last), "F chooses the highlighted option");
            Assert.That(LastReply(component), Is.EqualTo(six[4]));
            yield return WaitSettled(template);
            component.GoBack();
            Assert.That(NodeOf(component), Is.EqualTo(Options6), "Back returns to the six options");
            Assert.That(template.Shown.Last(), Is.EqualTo((StoryFlowTemplateShow.Restored, Options6)));
            yield return WaitSettled(template);
            template.PressKey(StoryFlowTemplateKey.Down);
            template.PressKey(StoryFlowTemplateKey.Down);
            template.PressKey(StoryFlowTemplateKey.Enter);
            Assert.That(NodeOf(component), Is.EqualTo(Last), "Enter chooses the highlighted option of a restored line");
            Assert.That(LastReply(component), Is.EqualTo(six[1]));
            yield return WaitSettled(template);
            template.PressKey(StoryFlowTemplateKey.Space);
            Assert.That(component.IsDialogueActive(), Is.False, "Space goes on from the last line, which ends the dialogue");
        }

        // Enter with no highlighted option does what Space does: completes a line's reveal, else goes on from a line
        // that can, else nothing. With an option highlighted it chooses it, and F only ever chooses.
        [UnityTest]
        public IEnumerator EnterWithNoHighlightDoesWhatSpaceDoes()
        {
            var template = Build();
            var component = Start(Import("parity"), BuiltInUIStyle.None, template);
            yield return WaitSettled(template);
            Assert.That(template.PressKey(StoryFlowTemplateKey.F), Is.False, "F never goes on from a line");
            Assert.That(NodeOf(component), Is.EqualTo(Narration));
            template.revealing = true;
            Assert.That(template.PressKey(StoryFlowTemplateKey.Enter), Is.True, "Enter completes a line's reveal");
            Assert.That(template.Completed, Is.EqualTo(1));
            Assert.That(NodeOf(component), Is.EqualTo(Narration), "and goes no further");
            Assert.That(template.PressKey(StoryFlowTemplateKey.Enter), Is.True);
            Assert.That(NodeOf(component), Is.EqualTo(Speaker), "Enter goes on from a line without options");
            Submit(StageOf(template).transform);
            Assert.That(NodeOf(component), Is.EqualTo(Speaker), "the input module's submit on the frame of an Enter is the Enter the template answered");
            Assert.That(template.PressKey(StoryFlowTemplateKey.Enter), Is.True, "even while the line fades in");
            Assert.That(NodeOf(component), Is.EqualTo(Options3), "Enter goes on to the options");
            yield return WaitSettled(template);
            Assert.That(template.PressKey(StoryFlowTemplateKey.Enter), Is.False);
            Assert.That(NodeOf(component), Is.EqualTo(Options3), "Enter with options shown and none highlighted goes nowhere");
            var three = OptionTexts(component);
            template.PressKey(StoryFlowTemplateKey.Down);
            Assert.That(template.PressKey(StoryFlowTemplateKey.Enter), Is.True);
            Assert.That(NodeOf(component), Is.EqualTo(Options6), "Enter chooses the highlighted option");
            Assert.That(LastReply(component), Is.EqualTo(three[0]));
        }

        [UnityTest]
        public IEnumerator TheInputModulesSubmitAndMoveWaitForAFrameWithoutTheDialogueKeys()
        {
            var template = Build();
            var component = Start(Import("parity"), BuiltInUIStyle.None, template);
            yield return ToOptions(template);
            var three = OptionTexts(component);
            template.PressKey(StoryFlowTemplateKey.Down);
            AssertHighlight(template, 0, "Down highlights the first option");
            template.PressKey(StoryFlowTemplateKey.Space);
            Submit(template.Rows[0]);
            Assert.That(NodeOf(component), Is.EqualTo(Options3), "a submit on a frame with Space down chooses nothing");
            template.PressKey(StoryFlowTemplateKey.Down);
            Navigate(template.Rows[1], MoveDirection.Down);
            AssertHighlight(template, 1, "a move on a frame with Down down moves the highlight no further");
            yield return null;
            Navigate(template.Rows[1], MoveDirection.Down);
            AssertHighlight(template, 2, "the next frame the input module's move moves the highlight");
            Submit(template.Rows[2]);
            Assert.That(NodeOf(component), Is.EqualTo(Options6), "and its submit chooses");
            Assert.That(LastReply(component), Is.EqualTo(three[2]));
        }

        [UnityTest]
        public IEnumerator HoverGivesTheHighlightAndTheMouseWheelMovesIt()
        {
            var template = Build();
            Start(Import("parity"), BuiltInUIStyle.None, template);
            yield return ToOptions(template);
            var rows = template.Rows;
            Hover(rows[1]);
            AssertHighlight(template, 1, "hover highlights the option under the pointer");
            Unhover(rows[1]);
            AssertHighlight(template, -1, "the highlight hover gave goes when the pointer leaves");
            Hover(rows[0]);
            AssertHighlight(template, 0, "hover highlights the first option");
            template.PressKey(StoryFlowTemplateKey.Down);
            template.PressKey(StoryFlowTemplateKey.Up);
            Unhover(rows[0]);
            AssertHighlight(template, 0, "a highlight the keys gave the row under the pointer stays after it leaves");
            template.PressKey(StoryFlowTemplateKey.Down);
            AssertHighlight(template, 1, "Down moves the highlight on");
            template.Scroll(-1f);
            AssertHighlight(template, 2, "the mouse wheel turned down moves the highlight down");
            template.Scroll(1f);
            AssertHighlight(template, 1, "the mouse wheel turned up moves the highlight up");
            template.overScrollable = true;
            template.Scroll(-1f);
            AssertHighlight(template, 1, "over a scroll view the wheel leaves the highlight alone");
        }

        // ---------------------------------------------------------------------------------------------------------
        // The lit look and the hover rules
        // ---------------------------------------------------------------------------------------------------------

        [UnityTest]
        public IEnumerator TheHighlightAloneLightsAnOptionAndBackPressesAsAuthored()
        {
            var template = Build();
            var component = Start(Import("parity"), BuiltInUIStyle.None, template);
            yield return ToOptions(template);
            var row = template.Rows[0];
            Assert.That(row.label.richText, Is.False, "an option's text is drawn as written");
            Assert.That(row.label.fontStyle, Is.EqualTo(FontStyles.Bold), "the developer's TMP styling stays");
            int changes = 0;
            Action counted = () => changes++;
            row.LookChanged += counted;
            try
            {
                AssertLook(row, StoryFlowButtonLook.Normal, Fill, Color.white, "an option at rest");
                Hover(row, false);
                AssertLook(row, StoryFlowButtonLook.Normal, Fill, Color.white, "the raw hover of a still pointer draws as normal");
                Assert.That(changes, Is.EqualTo(0));
                Move(row);
                AssertLook(row, StoryFlowButtonLook.Hover, LitFill, Color.yellow, "the highlight lights the row with the selected colour");
                Assert.That(changes, Is.EqualTo(1));
                Press(row);
                AssertLook(row, StoryFlowButtonLook.Pressed, PressFill, Color.cyan, "a held option draws its pressed colours over the highlight");
                Assert.That(changes, Is.EqualTo(2));
                Release(row);
                AssertLook(row, StoryFlowButtonLook.Hover, LitFill, Color.yellow, "let go, the highlight's look");
                Assert.That(changes, Is.EqualTo(3));
                Unhover(row);
                AssertLook(row, StoryFlowButtonLook.Normal, Fill, Color.white, "the highlight gone, the row is unlit");
                Assert.That(changes, Is.EqualTo(4));
                template.PressKey(StoryFlowTemplateKey.Down);
                AssertLook(row, StoryFlowButtonLook.Hover, LitFill, Color.yellow, "a highlight the keys gave lights the row too");
                AssertLook(template.Rows[1], StoryFlowButtonLook.Normal, Fill, Color.white, "the others stay unlit");
                Assert.That(changes, Is.EqualTo(5));
            }
            finally
            {
                row.LookChanged -= counted;
            }
            var back = (StoryFlowTemplateOptionButton)template.backButton;
            AssertLook(back, StoryFlowButtonLook.Normal, Color.clear, Color.white, "Back at rest");
            Hover(back);
            AssertLook(back, StoryFlowButtonLook.Hover, BackHover, Color.yellow, "Back hovered");
            Press(back);
            AssertLook(back, StoryFlowButtonLook.Pressed, Color.clear, Color.cyan, "Back pressed draws its pressed colour, normal's");
            Assert.That(Events.currentSelectedGameObject, Is.Not.EqualTo(back.gameObject), "a press never selects Back");
            Release(back);
            Unhover(back);
            AssertLook(back, StoryFlowButtonLook.Normal, Color.clear, Color.white, "Back at rest again");
            component.GoBack();
            component.GoBack();
            Assert.That(NodeOf(component), Is.EqualTo(Narration));
            AssertLook(back, StoryFlowButtonLook.Disabled, Color.clear, Color.gray, "Back disabled on the first line");
        }

        // A row a new line keeps under the still pointer is unlit until the pointer moves over it.
        [UnityTest]
        public IEnumerator ARowArrivingUnderAStillPointerStaysUnlitUntilThePointerMoves()
        {
            var template = Build();
            var component = Start(Import("parity"), BuiltInUIStyle.None, template);
            yield return ToOptions(template);
            var row = template.Rows[1];
            Hover(row);
            AssertHighlight(template, 1, "hover highlights the row under the pointer");
            template.PressKey(StoryFlowTemplateKey.Digit1);
            var six = OptionTexts(component);
            yield return WaitSettled(template);
            Assert.That(template.Rows[1], Is.SameAs(row), "the next line keeps the row under the still pointer");
            AssertHighlight(template, -1, "and has no highlight");
            Assert.That(row.Look, Is.EqualTo(StoryFlowButtonLook.Normal));
            Assert.That(template.PressKey(StoryFlowTemplateKey.Enter), Is.False);
            Assert.That(NodeOf(component), Is.EqualTo(Options6), "so Enter chooses nothing");
            Move(row);
            AssertHighlight(template, 1, "the pointer's first motion over the kept row highlights it, as entering does");
            template.PressKey(StoryFlowTemplateKey.Down);
            Move(row);
            AssertHighlight(template, 2, "a later motion over it leaves the highlight the keys moved");
            template.PressKey(StoryFlowTemplateKey.Enter);
            Assert.That(NodeOf(component), Is.EqualTo(Last), "and Enter chooses the highlighted option");
            Assert.That(LastReply(component), Is.EqualTo(six[2]));
        }

        // A press dragged off an option leaves it unlit; dragged onto another, the one under the pointer lights.
        [UnityTest]
        public IEnumerator APressDraggedOffAnOptionLeavesItUnlit()
        {
            var template = Build();
            var component = Start(Import("parity"), BuiltInUIStyle.None, template);
            yield return ToOptions(template);
            var three = OptionTexts(component);
            var rows = template.Rows;
            Hover(rows[1]);
            Press(rows[1]);
            AssertHighlight(template, 1, "a press on the hovered row keeps it highlighted");
            Unhover(rows[1]);
            AssertHighlight(template, -1, "dragged off it with the button held, the press leaves nothing highlighted");
            Assert.That(rows[1].Look, Is.EqualTo(StoryFlowButtonLook.Normal), "and the row unlit");
            Release(rows[1]);
            Assert.That(NodeOf(component), Is.EqualTo(Options3), "let go away from the row, the press chooses nothing");
            Assert.That(template.PressKey(StoryFlowTemplateKey.Enter), Is.False, "so Enter chooses nothing");
            Hover(rows[0]);
            Press(rows[0]);
            Unhover(rows[0]);
            Hover(rows[2]);
            AssertHighlight(template, 2, "a press dragged onto another row highlights the row under the pointer");
            Move(rows[2]);
            AssertHighlight(template, 2, "and keeps it there as the held pointer moves over it");
            Release(rows[0]);
            Assert.That(NodeOf(component), Is.EqualTo(Options3), "let go there, the press chooses nothing");
            template.PressKey(StoryFlowTemplateKey.Enter);
            Assert.That(NodeOf(component), Is.EqualTo(Options6), "and Enter chooses the option under the pointer");
            Assert.That(LastReply(component), Is.EqualTo(three[2]));
        }

        // A keyboard highlight on a kept row does not carry into the next line.
        [UnityTest]
        public IEnumerator AKeyboardHighlightDoesNotCarryIntoTheNextLine()
        {
            var template = Build();
            var component = Start(Import("parity"), BuiltInUIStyle.None, template);
            yield return ToOptions(template);
            var first = template.Rows[0];
            template.PressKey(StoryFlowTemplateKey.Down);
            Assert.That(first.Look, Is.EqualTo(StoryFlowButtonLook.Hover));
            template.PressKey(StoryFlowTemplateKey.Enter);
            Assert.That(NodeOf(component), Is.EqualTo(Options6));
            Assert.That(template.Rows[0], Is.SameAs(first), "the next line keeps the row");
            AssertHighlight(template, -1, "and has no highlight");
            yield return WaitSettled(template);
            AssertLook(first, StoryFlowButtonLook.Normal, Fill, Color.white, "Option1 draws normal on the next line");
        }

        // ---------------------------------------------------------------------------------------------------------
        // Clicks and advancing
        // ---------------------------------------------------------------------------------------------------------

        [UnityTest]
        public IEnumerator AClickOnTheStageAdvancesALineThatCan()
        {
            var template = Build();
            var component = Start(Import("parity"), BuiltInUIStyle.None, template);
            var stage = template.GetComponentInChildren<StoryFlowTemplateStage>();
            yield return WaitSettled(template);
            Click(stage);
            Assert.That(NodeOf(component), Is.EqualTo(Speaker), "a click on the Stage goes on");
            Click(stage);
            Assert.That(NodeOf(component), Is.EqualTo(Options3), "and again");
            var three = OptionTexts(component);
            Assert.That(template.TakesOptions, Is.False, "the options fade in");
            Click(template.Rows[0]);
            Assert.That(NodeOf(component), Is.EqualTo(Options3), "a click on an option while the options fade in does nothing");
            Click(stage);
            Assert.That(NodeOf(component), Is.EqualTo(Options3), "a click on the Stage does nothing on a line with options");
            yield return WaitSettled(template);
            Click(template.Rows[2]);
            Assert.That(NodeOf(component), Is.EqualTo(Options6), "a click on an option chooses it");
            Assert.That(LastReply(component), Is.EqualTo(three[2]));
        }

        [UnityTest]
        public IEnumerator CanAdvanceNowFollowsTheLineOnScreen()
        {
            var template = Build();
            var component = Start(Import("parity"), BuiltInUIStyle.None, template);
            yield return WaitSettled(template);
            Assert.That(template.AdvancesNow(), Is.True, "the narration can advance");
            var said = new StoryFlowDialogueState { NodeId = "made-up", Text = "A line.", IsValid = true, CanAdvance = true };
            template.HandleDialogueUpdated(said);
            Assert.That(template.AdvancesNow(), Is.True, "a line with no options that can advance can advance now");
            said.CanAdvance = false;
            Assert.That(template.AdvancesNow(), Is.False, "not when nothing leads on");
            said.CanAdvance = true;
            said.AudioAdvanceOnEnd = true;
            Assert.That(template.AdvancesNow(), Is.False, "not while its voice must play to the end");
            said.AudioAllowSkip = true;
            Assert.That(template.AdvancesNow(), Is.True, "but when the voice may be skipped");
            said.Options.Add(new StoryFlowOption { Id = "name", Text = "Your name", InputType = "string" });
            template.HandleDialogueUpdated(said);
            Assert.That(template.Rows, Is.Empty, "an option with an input type is never drawn");
            Assert.That(template.AdvancesNow(), Is.True, "and leaves the line able to advance");
            said.Options.Add(new StoryFlowOption { Id = "yes", Text = "Yes.", InputType = "button" });
            said.Options.Add(new StoryFlowOption { Id = "no", Text = "No." });
            template.HandleDialogueUpdated(said);
            Assert.That(template.Rows.Select(row => row.label.text), Is.EqualTo(new[] { "Yes.", "No." }), "button options and options with no input type are drawn");
            Assert.That(template.AdvancesNow(), Is.False, "a line with options can't advance now");
            template.HandleDialogueUpdated(component.GetCurrentDialogue());
            Assert.That(template.AdvancesNow(), Is.True);
        }

        // The reveal hooks: while a line reveals itself its options wait hidden and take no input, a fresh line's and
        // those an Update brings in alike; a Stage click and Space complete the reveal rather than go on, and the
        // options then fade in; the end of the dialogue lets held options go at rest. A template that never reveals
        // (Subtitles, the Wheel and the Side Log) never holds them, as every other test here shows.
        [UnityTest]
        public IEnumerator ARevealingLineHoldsItsOptionsUntilTheReveal()
        {
            var template = Build();
            var component = Start(Import("parity"), BuiltInUIStyle.None, template);
            var stage = template.GetComponentInChildren<StoryFlowTemplateStage>();
            var options = template.OptionsGroup;
            yield return WaitSettled(template);
            component.AdvanceDialogue();
            template.revealing = true;
            component.AdvanceDialogue();
            Assert.That(NodeOf(component), Is.EqualTo(Options3));
            Assert.That(template.Rows.Count, Is.EqualTo(3));
            Assert.That(options.alpha, Is.EqualTo(0f), "a fresh line's options wait hidden while it reveals");
            Assert.That(options.blocksRaycasts, Is.False, "taking no click");
            Assert.That(template.TakesOptions, Is.False);
            Assert.That(template.PressKey(StoryFlowTemplateKey.Digit1), Is.False, "nor a key");
            yield return null;
            Assert.That(options.alpha, Is.EqualTo(0f), "no fade runs while they wait");

            Click(stage);
            Assert.That(template.Completed, Is.EqualTo(1), "a Stage click completes the reveal");
            Assert.That(NodeOf(component), Is.EqualTo(Options3), "and goes nowhere");
            Assert.That(options.blocksRaycasts, Is.True, "the options take clicks again");
            Assert.That(template.TakesOptions, Is.False, "once they have faded in");
            yield return WaitSettled(template);
            Assert.That(options.alpha, Is.EqualTo(1f));
            Assert.That(template.TakesOptions, Is.True);

            // An Update that brings options in while the line reveals holds them as a fresh line does.
            var said = Said("A line.");
            template.HandleDialogueUpdated(said);
            Assert.That(template.Shown.Last().how, Is.EqualTo(StoryFlowTemplateShow.Update));
            template.revealing = true;
            said.Options.Add(new StoryFlowOption { Id = "yes", Text = "Yes." });
            template.HandleDialogueUpdated(said);
            Assert.That(template.Shown.Last().how, Is.EqualTo(StoryFlowTemplateShow.Update));
            Assert.That(template.Rows.Count, Is.EqualTo(1));
            Assert.That(options.alpha, Is.EqualTo(0f), "options an Update brings in wait hidden while the line reveals");
            Assert.That(options.blocksRaycasts, Is.False);
            Assert.That(template.TakesOptions, Is.False);
            Assert.That(template.PressKey(StoryFlowTemplateKey.Digit1), Is.False);
            Assert.That(template.PressKey(StoryFlowTemplateKey.Space), Is.True, "Space completes the reveal");
            Assert.That(template.Completed, Is.EqualTo(2));
            yield return WaitSettled(template);
            Assert.That(options.alpha, Is.EqualTo(1f), "then they fade in");
            Assert.That(template.TakesOptions, Is.True);

            // Held options are let go at rest when the dialogue ends.
            template.revealing = true;
            template.HandleDialogueUpdated(component.GetCurrentDialogue());
            Assert.That(options.alpha, Is.EqualTo(0f));
            component.StopDialogue();
            Assert.That(options.alpha, Is.EqualTo(1f), "the end of the dialogue lets them go at rest");
            Assert.That(options.blocksRaycasts, Is.True);
            template.revealing = false;
        }

        // Options a template keeps up between lines: when a new line's options come while the last line's are shown, they
        // take their place at full strength, with no fade, and take input at once. The fade plays only as options come
        // up: after a line with none, after options still waiting for their line's reveal, or for a template that
        // doesn't keep them up. Kept up options a reveal holds back show at once when it ends.
        [UnityTest]
        public IEnumerator KeptUpOptionsTakeTheLastLinesPlaceWithNoFade()
        {
            var template = Build();
            template.keepsUp = true;
            var component = Start(Import("parity"), BuiltInUIStyle.None, template);
            var options = template.OptionsGroup;
            yield return WaitSettled(template);

            NewLine(component, template, Said("One.", null, "A.", "B."));
            Assert.That(options.alpha, Is.EqualTo(0f), "the first options fade in as they come up");
            Assert.That(template.TakesOptions, Is.False);
            yield return WaitSettled(template);

            NewLine(component, template, Said("Two.", null, "C.", "D.", "E."));
            Assert.That(template.Rows.Count, Is.EqualTo(3));
            Assert.That(options.alpha, Is.EqualTo(1f), "the next line's options take their place at full strength");
            Assert.That(template.TakesOptions, Is.True, "and take input at once");
            Assert.That(template.LineGroup.alpha, Is.LessThan(1f), "while the Line still fades in");
            yield return WaitSettled(template);

            // Held for a reveal, they show at once when it ends.
            template.revealing = true;
            NewLine(component, template, Said("Three.", null, "F."));
            Assert.That(options.alpha, Is.EqualTo(0f), "options kept up still wait for their line's reveal");
            Assert.That(options.blocksRaycasts, Is.False);
            Assert.That(template.TakesOptions, Is.False);
            Assert.That(template.PressKey(StoryFlowTemplateKey.Space), Is.True, "Space completes the reveal");
            Assert.That(options.alpha, Is.EqualTo(1f), "and they show at once");
            Assert.That(options.blocksRaycasts, Is.True);
            Assert.That(template.TakesOptions, Is.True);
            yield return WaitSettled(template);

            // Options whose line was left before its reveal were never up: the next line's fade in.
            template.revealing = true;
            NewLine(component, template, Said("Four.", null, "G."));
            template.revealing = false;
            NewLine(component, template, Said("Five.", null, "H."));
            Assert.That(options.alpha, Is.EqualTo(0f), "after options that never showed, the next fade in");
            Assert.That(template.TakesOptions, Is.False);
            yield return WaitSettled(template);

            // A line with none takes them down.
            NewLine(component, template, Said("Six."));
            yield return WaitSettled(template);
            NewLine(component, template, Said("Seven.", null, "I."));
            Assert.That(options.alpha, Is.EqualTo(0f), "after a line with no options, the next fade in");
            yield return WaitSettled(template);

            // An Update of the line on screen never fades, kept up or not.
            template.HandleDialogueUpdated(Said("Seven.", null, "I.", "J."));
            Assert.That(options.alpha, Is.EqualTo(1f));

            // A template that doesn't keep its options up fades them in on every line.
            template.keepsUp = false;
            NewLine(component, template, Said("Eight.", null, "K."));
            Assert.That(options.alpha, Is.EqualTo(0f), "options not kept up fade in on every line");
            yield return WaitSettled(template);
        }

        // ---------------------------------------------------------------------------------------------------------
        // Bindings, the log and fades
        // ---------------------------------------------------------------------------------------------------------

        [UnityTest]
        public IEnumerator InitializingTwiceGivesOneShowStatePerLine()
        {
            var template = Build();
            var component = Start(Import("parity"), BuiltInUIStyle.None, template);
            template.InitializeWithComponent(component);
            Assert.That(template.Shown, Is.EqualTo(new[] { (StoryFlowTemplateShow.New, Narration) }));
            component.AdvanceDialogue();
            Assert.That(template.Shown, Is.EqualTo(new[] { (StoryFlowTemplateShow.New, Narration), (StoryFlowTemplateShow.New, Speaker) }),
                "one ShowState per line after initializing twice");
            yield return WaitSettled(template);
            int redraws = template.LogRedraws;
            component.AdvanceDialogue();
            yield return null;
            Assert.That(template.LogRedraws, Is.EqualTo(redraws + 1), "one log redraw per change");
        }

        [UnityTest]
        public IEnumerator TheLogRedrawsOncePerFrame()
        {
            var template = Build();
            var component = Start(Import("parity"), BuiltInUIStyle.None, template);
            Assert.That(template.LogRedraws, Is.EqualTo(0), "the log redraw waits for the end of the frame");
            Assert.That(template.IsSettled, Is.False);
            yield return null;
            Assert.That(template.LogRedraws, Is.EqualTo(1), "one log redraw for the start");
            component.AdvanceDialogue();
            component.AdvanceDialogue();
            yield return null;
            Assert.That(template.LogRedraws, Is.EqualTo(2), "one log redraw for two lines in one frame");
        }

        [UnityTest]
        public IEnumerator ATemplateHandedAnotherComponentLeavesTheFirstOneAlone()
        {
            var project = Import("parity");
            var template = Build();
            var first = NewComponent(project, BuiltInUIStyle.None, template);
            var second = NewComponent(project, BuiltInUIStyle.None, template);
            first.StartDialogue();
            yield return WaitSettled(template);
            template.InitializeWithComponent(second);
            first.AdvanceDialogue();
            Assert.That(template.Shown, Is.EqualTo(new[] { (StoryFlowTemplateShow.New, Narration) }), "the first component's line no longer reaches the template");
            Assert.That(template.IsSettled, Is.True, "nor does its log");
            second.StartDialogue();
            Assert.That(template.Shown.Count, Is.EqualTo(2));
            yield return WaitSettled(template);
            int redraws = template.LogRedraws;
            first.AdvanceDialogue();
            yield return null;
            Assert.That(template.LogRedraws, Is.EqualTo(redraws), "a log the template no longer follows redraws nothing");
            template.PressKey(StoryFlowTemplateKey.Space);
            Assert.That(NodeOf(second), Is.EqualTo(Speaker), "the keys act on the component the template has now");
            Assert.That(NodeOf(first), Is.EqualTo(Options3), "and not on the first");
        }

        [UnityTest]
        public IEnumerator FadesRunOnUnscaledTimeAndBusyKeepsATemplateUnsettled()
        {
            var template = Build();
            Start(Import("parity"), BuiltInUIStyle.None, template);
            yield return WaitSettled(template);
            var group = template.LineGroup;
            template.FadeNow(group, 0.5f, 0f, template.lineCurve);
            Assert.That(group.alpha, Is.EqualTo(0.5f), "a fade with no duration and no delay sets the alpha at once");
            Assert.That(template.IsSettled, Is.True);
            group.alpha = 0f;
            float timeScale = Time.timeScale;
            Time.timeScale = 0f;
            try
            {
                template.FadeNow(group, 1f, 0.2f, template.lineCurve, 0.1f);
                Assert.That(template.IsSettled, Is.False, "a fade runs");
                yield return WaitSettled(template);
                Assert.That(group.alpha, Is.EqualTo(1f), "and ends at its target while the game's time stands still");
            }
            finally
            {
                Time.timeScale = timeScale;
            }
            template.busy = true;
            Assert.That(template.IsSettled, Is.False, "a template's own motion keeps it unsettled");
            template.busy = false;
            Assert.That(template.IsSettled, Is.True);
        }

        // Leave, Back, a restart and a destroyed component mid-fade: no error is logged, an old binding never acts and
        // every alpha ends at a rest value.
        [UnityTest]
        public IEnumerator LeaveBackRestartsAndADestroyedComponentMidFadeEndAtRest()
        {
            var template = Build();
            var component = Start(Import("parity"), BuiltInUIStyle.None, template);
            Assert.That(template.frame.alpha, Is.EqualTo(0f), "the frame starts transparent");
            Click(template.leaveButton);
            Assert.That(component.IsDialogueActive(), Is.False, "Leave during the frame fade ends the dialogue");
            AssertAtRest(template, false, "ended during the frame fade");
            yield return WaitSettled(template, 1f);
            AssertAtRest(template, false, "ended during the frame fade, a frame later");
            component.StartDialogue();
            Assert.That(template.Shown, Is.EqualTo(new[] { (StoryFlowTemplateShow.New, Narration), (StoryFlowTemplateShow.New, Narration) }),
                "the next start shows its line once");
            yield return WaitSettled(template);
            AssertAtRest(template, true, "the next dialogue faded in");
            component.AdvanceDialogue();
            Assert.That(template.LineGroup.alpha, Is.LessThan(1f), "the line fades in");
            Click(template.backButton);
            Assert.That(NodeOf(component), Is.EqualTo(Narration), "Back during the line fade goes back");
            Assert.That(template.Shown.Last(), Is.EqualTo((StoryFlowTemplateShow.Restored, Narration)));
            yield return WaitSettled(template);
            Assert.That(template.LineGroup.alpha, Is.EqualTo(1f), "the restored line ends fully shown");
            LogAssert.Expect(LogType.Warning, Restarted);
            LogAssert.Expect(LogType.Warning, Restarted);
            int shown = template.Shown.Count;
            component.StartDialogue();
            component.StartDialogue();
            Assert.That(template.Shown.Skip(shown), Is.EqualTo(new[] { (StoryFlowTemplateShow.New, Narration), (StoryFlowTemplateShow.New, Narration) }),
                "two starts in one frame show the line once each");
            template.PressKey(StoryFlowTemplateKey.Space);
            Assert.That(NodeOf(component), Is.EqualTo(Speaker), "one Space goes on once");
            Assert.That(template.Shown.Count, Is.EqualTo(shown + 3));
            yield return WaitSettled(template);
            AssertAtRest(template, true, "after two starts in one frame");
            LogAssert.Expect(LogType.Warning, Restarted);
            component.StartDialogue();
            Assert.That(template.frame.alpha, Is.EqualTo(0f), "the frame fades in again");
            Object.Destroy(component.gameObject);
            yield return WaitSettled(template);
            Assert.That(template != null, Is.True, "a template the game assigned outlives its component");
            AssertAtRest(template, false, "its component destroyed mid-fade");
        }

        // ---------------------------------------------------------------------------------------------------------
        // The input module's navigation and submit, as a gamepad drives them
        // ---------------------------------------------------------------------------------------------------------

        // Through a StandaloneInputModule on scripted axes and buttons, as the legacy input manager reports a gamepad.
        [UnityTest]
        public IEnumerator TheInputModulesNavigationAndSubmitReachTheTemplateWithNothingHighlighted()
        {
            var input = UseScriptedLegacyInput();
            var template = Build();
            var component = Start(Import("parity"), BuiltInUIStyle.None, template);
            yield return WaitSettled(template);
            var stage = StageOf(template);
            Assert.That(Events.currentSelectedGameObject, Is.EqualTo(stage), "with no option highlighted the Stage holds the selection");
            template.revealing = true;
            yield return Tap(input, "Submit");
            Assert.That(template.Completed, Is.EqualTo(1), "submit completes a line's reveal");
            Assert.That(NodeOf(component), Is.EqualTo(Narration), "and goes no further");
            yield return Tap(input, "Submit");
            Assert.That(NodeOf(component), Is.EqualTo(Speaker), "submit goes on from a line that can");
            template.PressKey(StoryFlowTemplateKey.Space);
            Submit(StageOf(template).transform);
            Assert.That(NodeOf(component), Is.EqualTo(Options3), "the input module's submit on the frame of a Space is the Space the template answered");
            yield return Tap(input, "Submit");
            Assert.That(NodeOf(component), Is.EqualTo(Options3), "submit with no highlight chooses nothing");
            yield return WaitSettled(template);
            yield return Push(input, Vector2.up);
            AssertHighlight(template, 2, "up from nothing highlights the last option");
            Events.SetSelectedGameObject(null);
            yield return null;
            AssertHighlight(template, -1, "a selection taken away takes the highlight");
            Assert.That(Events.currentSelectedGameObject, Is.EqualTo(stage), "and the Stage holds the selection again");
            yield return Push(input, Vector2.down);
            AssertHighlight(template, 0, "down from nothing highlights the first option");
            yield return Push(input, Vector2.down);
            AssertHighlight(template, 1, "down again the second");
            yield return Tap(input, "Submit");
            Assert.That(NodeOf(component), Is.EqualTo(Options6), "submit chooses the highlighted option");
            yield return WaitSettled(template);
            template.PressKey(StoryFlowTemplateKey.Escape);
            Assert.That(Events.currentSelectedGameObject, Is.Null, "the ended dialogue's Stage gives the selection up");
        }

        // ---------------------------------------------------------------------------------------------------------
        // The selection handed back to the game
        // ---------------------------------------------------------------------------------------------------------

        [UnityTest]
        public IEnumerator TheGameGetsItsSelectionBackWhenTheDialogueEnds()
        {
            var project = Import("parity");
            var game = NewObject("Talk", typeof(RectTransform), typeof(Button));
            var other = NewObject("Map", typeof(RectTransform), typeof(Button));
            Events.SetSelectedGameObject(game);
            var template = Build();
            var component = Start(project, BuiltInUIStyle.None, template);
            yield return WaitSettled(template);
            Assert.That(Events.currentSelectedGameObject, Is.EqualTo(StageOf(template)),
                "the dialogue starts with the game's selection cleared, the Stage holding the selection");
            yield return ToOptions(template);
            template.PressKey(StoryFlowTemplateKey.Down);
            AssertHighlight(template, 0, "the highlight takes the selection");
            Click(template.leaveButton);
            Assert.That(Events.currentSelectedGameObject, Is.EqualTo(game), "ended by Leave, the game's selection is back");
            component.StartDialogue();
            yield return ToOptions(template);
            template.PressKey(StoryFlowTemplateKey.Down);
            template.PressKey(StoryFlowTemplateKey.Enter);
            yield return WaitSettled(template);
            template.PressKey(StoryFlowTemplateKey.Down);
            template.PressKey(StoryFlowTemplateKey.Enter);
            yield return WaitSettled(template);
            template.PressKey(StoryFlowTemplateKey.Space);
            Assert.That(component.IsDialogueActive(), Is.False, "the last line goes on to the story's end");
            Assert.That(Events.currentSelectedGameObject, Is.EqualTo(game), "ended by the story's end, the game's selection is back");
            component.StartDialogue();
            yield return ToOptions(template);
            template.PressKey(StoryFlowTemplateKey.Down);
            Events.SetSelectedGameObject(other);
            template.PressKey(StoryFlowTemplateKey.Escape);
            Assert.That(Events.currentSelectedGameObject, Is.EqualTo(other), "a selection the game made during the dialogue stays");
            Events.SetSelectedGameObject(game);
            component.StartDialogue();
            yield return ToOptions(template);
            template.PressKey(StoryFlowTemplateKey.Down);
            template.PressKey(StoryFlowTemplateKey.Escape);
            Assert.That(Events.currentSelectedGameObject, Is.EqualTo(game), "a template the game holds gives the selection back as it hides");
            Events.SetSelectedGameObject(null);
            Object.Destroy(template.gameObject);
            yield return null;
            Assert.That(Events.currentSelectedGameObject, Is.Null, "destroyed later, with nothing selected, it selects nothing");
            var dying = Build();
            Start(project, BuiltInUIStyle.None, dying);
            Events.SetSelectedGameObject(game);
            yield return ToOptions(dying);
            Events.SetSelectedGameObject(null);
            dying.PressKey(StoryFlowTemplateKey.Down);
            Object.Destroy(dying.gameObject);
            yield return null;
            Assert.That(Events.currentSelectedGameObject == null, Is.True, "a template that remembered nothing gives nothing back");
            var held = Build();
            Events.SetSelectedGameObject(game);
            Start(project, BuiltInUIStyle.None, held);
            yield return ToOptions(held);
            held.PressKey(StoryFlowTemplateKey.Down);
            Assert.That(Events.currentSelectedGameObject, Is.EqualTo(held.Rows[0].gameObject));
            Object.Destroy(held.gameObject);
            yield return null;
            Assert.That(Events.currentSelectedGameObject, Is.EqualTo(game), "destroyed mid-dialogue, a template gives the selection back");
        }

        // A dialogue restarted from OnDialogueEnded before the template hears the end, and after it.
        [UnityTest]
        public IEnumerator BackToBackDialoguesOnOneTemplateHandTheSelectionOn()
        {
            var project = Import("parity");
            var game = NewObject("Talk", typeof(RectTransform), typeof(Button));
            foreach (var first in new[] { true, false })
            {
                var template = Build();
                var component = NewComponent(project, BuiltInUIStyle.None, template);
                bool restarted = false;
                Action restart = () =>
                {
                    if (restarted) return;
                    restarted = true;
                    component.StartDialogue();
                };
                // Subscribed before the start binds the template, the handler runs before the template's own.
                if (first) component.OnDialogueEnded += restart;
                try
                {
                    Events.SetSelectedGameObject(game);
                    component.StartDialogue();
                    if (!first) component.OnDialogueEnded += restart;
                    yield return ToOptions(template);
                    template.PressKey(StoryFlowTemplateKey.Down);
                    Click(template.leaveButton);
                    Assert.That(restarted && component.IsDialogueActive(), Is.True, "the handler started the next dialogue");
                    yield return WaitSettled(template);
                    template.PressKey(StoryFlowTemplateKey.Escape);
                    Assert.That(Events.currentSelectedGameObject, Is.EqualTo(game),
                        "the game's selection is back once the next dialogue ends, its handler " + (first ? "first" : "last"));
                }
                finally
                {
                    component.OnDialogueEnded -= restart;
                }
            }
        }

        [UnityTest]
        public IEnumerator ADialogueStartedAsAnotherEndsTakesOverItsSelection()
        {
            var project = Import("parity");
            var game = NewObject("Talk", typeof(RectTransform), typeof(Button));
            var ending = Build();
            var starting = Build();
            var first = NewComponent(project, BuiltInUIStyle.None, ending);
            var second = NewComponent(project, BuiltInUIStyle.None, starting);
            bool started = false;
            Action startSecond = () =>
            {
                if (started) return;
                started = true;
                second.StartDialogue();
            };
            first.OnDialogueEnded += startSecond;
            try
            {
                Events.SetSelectedGameObject(game);
                first.StartDialogue();
                yield return ToOptions(ending);
                ending.PressKey(StoryFlowTemplateKey.Down);
                Click(ending.leaveButton);
                Assert.That(second.IsDialogueActive(), Is.True, "the first dialogue's end started the second");
                Assert.That(Events.currentSelectedGameObject, Is.Not.EqualTo(ending.Rows[0].gameObject), "the ended template gave up its row's selection");
                yield return WaitSettled(starting);
                starting.PressKey(StoryFlowTemplateKey.Escape);
                Assert.That(Events.currentSelectedGameObject, Is.EqualTo(game), "the game's selection is back once the second ends");
            }
            finally
            {
                first.OnDialogueEnded -= startSecond;
            }
        }

        // ---------------------------------------------------------------------------------------------------------
        // The options while the Stage fades in, the option rows and a missing OptionTemplate
        // ---------------------------------------------------------------------------------------------------------

        [UnityTest]
        public IEnumerator TheOptionsWaitWhileTheStageFadesIn()
        {
            var template = Build();
            template.fadeInDelay = 60f;
            var component = Start(Import("parity"), BuiltInUIStyle.None, template);
            template.PressKey(StoryFlowTemplateKey.Space);
            template.PressKey(StoryFlowTemplateKey.Space);
            Assert.That(NodeOf(component), Is.EqualTo(Options3), "Space goes on while the Stage fades in");
            Assert.That(template.frame.alpha, Is.EqualTo(0f));
            float until = Time.realtimeSinceStartup + 10f;
            while (template.OptionsGroup.alpha < 1f && Time.realtimeSinceStartup < until) yield return null;
            Assert.That(template.OptionsGroup.alpha, Is.EqualTo(1f), "the options have faded in");
            Assert.That(template.frame.alpha, Is.EqualTo(0f), "while the Stage still fades in");
            Assert.That(template.TakesOptions, Is.False);
            template.PressKey(StoryFlowTemplateKey.Digit1);
            template.PressKey(StoryFlowTemplateKey.Down);
            template.Scroll(-1f);
            Assert.That(NodeOf(component), Is.EqualTo(Options3), "1, Down and the mouse wheel do nothing while the Stage fades in");
            Assert.That(template.Highlights, Is.Empty);
            Assert.That(Events.currentSelectedGameObject, Is.EqualTo(StageOf(template)), "with no option highlighted the Stage holds the selection");
            var rows = template.Rows;
            Hover(rows[1]);
            AssertHighlight(template, 1, "hover highlights an option while the Stage fades in");
            template.PressKey(StoryFlowTemplateKey.Enter);
            template.PressKey(StoryFlowTemplateKey.F);
            Click(rows[1]);
            Assert.That(NodeOf(component), Is.EqualTo(Options3), "Enter, F and a click on an option do nothing while the Stage fades in");
            Events.SetSelectedGameObject(rows[2].gameObject);
            yield return null;
            AssertHighlight(template, 1, "a row taking the selection while the Stage fades in leaves the highlight where it was");
            template.FadeNow(template.frame, 1f, 0f, null);
            template.PressKey(StoryFlowTemplateKey.Digit2);
            Assert.That(NodeOf(component), Is.EqualTo(Options6), "once the Stage is in, the keys choose");
        }

        [Test]
        public void AMissingOptionTemplateIsReportedOnceAndDrawsNoRows() => MissingRows(false, true);

        [Test]
        public void AnOptionTemplateWithoutItsTextIsReportedOnceAndDrawsNoRows() => MissingRows(true, false);

        private void MissingRows(bool optionTemplate, bool label)
        {
            LogAssert.Expect(LogType.Error, new Regex("OptionTemplate.*Text"));
            var template = Build(optionTemplate, label);
            var component = Start(Import("parity"), BuiltInUIStyle.None, template);
            component.AdvanceDialogue();
            component.AdvanceDialogue();
            Assert.That(NodeOf(component), Is.EqualTo(Options3));
            Assert.That(template.Rows, Is.Empty);
            component.SelectOption(component.GetCurrentDialogue().Options[0].Id);
            Assert.That(NodeOf(component), Is.EqualTo(Options6));
            Assert.That(template.Rows, Is.Empty, "line after line, with one error");
        }

        // The Options list also holds a Footer after the OptionTemplate, which the rows must stay before.
        [UnityTest]
        public IEnumerator TheRowsAreCopiesOfTheOptionTemplateKeptFromLineToLine()
        {
            var template = Build();
            template.format = (index, text) => (index + 1) + ". <b>\\n" + text;
            var model = Find(template, "OptionTemplate");
            var footer = new GameObject("Footer", typeof(RectTransform)).transform;
            footer.SetParent(model.parent, false);
            var component = Start(Import("parity"), BuiltInUIStyle.None, template);
            yield return ToOptions(template);
            var three = OptionTexts(component);
            AssertRows(template, model, footer, three, "three options");
            var kept = template.Rows.ToList();
            template.PressKey(StoryFlowTemplateKey.Digit1);
            var six = OptionTexts(component);
            AssertRows(template, model, footer, six, "six options");
            Assert.That(template.Rows.Take(3), Is.EqualTo(kept), "the rows the last line had are kept");
            var all = template.Rows.ToList();
            yield return WaitSettled(template);
            template.PressKey(StoryFlowTemplateKey.Digit1);
            Assert.That(NodeOf(component), Is.EqualTo(Last));
            Assert.That(template.Rows, Is.Empty);
            Assert.That(all.All(row => row != null && !row.gameObject.activeSelf), Is.True, "a line without options hides every row and destroys none");
            all[2].transform.SetSiblingIndex(0);
            yield return WaitSettled(template);
            component.GoBack();
            AssertRows(template, model, footer, six, "the six options Back brought back, Option3 moved back after Option2");
            Assert.That(template.Rows, Is.EqualTo(all), "on the same rows");
            yield return WaitSettled(template);
            component.GoBack();
            Assert.That(NodeOf(component), Is.EqualTo(Options3));
            AssertRows(template, model, footer, three, "the three options Back brought back");
            Assert.That(all.Skip(3).All(row => !row.gameObject.activeSelf), Is.True, "the rows past the options are hidden");
        }

        // Each row is Option1, Option2 and so on in the options' order right after the hidden OptionTemplate, the Footer
        // after every row, showing what the template's formatter makes of its text, drawn as written.
        private static void AssertRows(TestTemplate template, Transform model, Transform footer, List<string> texts, string because)
        {
            Assert.That(model.gameObject.activeSelf, Is.False, because + ": the OptionTemplate stays hidden");
            Assert.That(footer.GetSiblingIndex(), Is.EqualTo(footer.parent.childCount - 1), because + ": the Footer stays after the rows");
            Assert.That(template.Rows.Count, Is.EqualTo(texts.Count), because);
            for (int i = 0; i < texts.Count; i++)
            {
                var row = template.Rows[i];
                Assert.That(row.name, Is.EqualTo("Option" + (i + 1)), because);
                Assert.That(row.gameObject.activeSelf, Is.True, because + ": " + row.name + " shows");
                Assert.That(row.transform.parent, Is.EqualTo(model.parent), because + ": " + row.name + " beside the OptionTemplate");
                Assert.That(row.transform.GetSiblingIndex(), Is.EqualTo(model.GetSiblingIndex() + 1 + i), because + ": " + row.name + "'s place");
                Assert.That(row.label.text, Is.EqualTo((i + 1) + ". <b>\\n" + texts[i]), because + ": " + row.name + "'s text");
                row.label.ForceMeshUpdate();
                Assert.That(row.label.GetParsedText(), Is.EqualTo(row.label.text), because + ": " + row.name + " draws its text as written");
                // TextMeshPro 3.0.7 reads a written \n as a line break only in text typed in the Inspector, so the parsed
                // text alone can't show this flag.
                Assert.That(row.label.parseCtrlCharacters, Is.False, because + ": " + row.name + " reads no escapes");
            }
        }

        // ---------------------------------------------------------------------------------------------------------
        // The styles
        // ---------------------------------------------------------------------------------------------------------

        [Test]
        public void TheTemplateStylesComeAfterTheOldOnes()
        {
            Assert.That((int)BuiltInUIStyle.Default, Is.EqualTo(0));
            Assert.That((int)BuiltInUIStyle.Portrait, Is.EqualTo(1));
            Assert.That((int)BuiltInUIStyle.None, Is.EqualTo(2));
            Assert.That((int)BuiltInUIStyle.Subtitles, Is.EqualTo(3));
            Assert.That((int)BuiltInUIStyle.DialogueWheel, Is.EqualTo(4));
            Assert.That((int)BuiltInUIStyle.SideLog, Is.EqualTo(5));
            Assert.That((int)BuiltInUIStyle.VisualNovel, Is.EqualTo(6));
        }

        // Every style has its prefab now, so a style past the four names one no Resources folder holds: the component's
        // own loading code finds nothing there, as it would for a template whose prefab is missing.
        [Test]
        public void ATemplateStyleWithoutItsPrefabLogsOneErrorAndTheDialogueRuns()
        {
            var unknown = (BuiltInUIStyle)7;
            Assert.That(Enum.IsDefined(typeof(BuiltInUIStyle), unknown), Is.False,
                "this seam needs UI Style 7 to stay unnamed: pick a value past the last style");
            LogAssert.Expect(LogType.Error, "[StoryFlow] No dialogue template prefab with a dialogue UI at " +
                "Resources/StoryFlow/Templates/StoryFlow7 for the UI Style 7, so this dialogue runs with no UI.");
            var component = Start(Import("parity"), unknown);
            Assert.That(component.DialogueUI == null, Is.True, "no UI");
            Assert.That(component.IsDialogueActive(), Is.True);
            Assert.That(NodeOf(component), Is.EqualTo(Narration));
            component.AdvanceDialogue();
            Assert.That(NodeOf(component), Is.EqualTo(Speaker), "the dialogue runs");
        }

        [TestCase(BuiltInUIStyle.Default, typeof(StoryFlowRuntimeUI))]
        [TestCase(BuiltInUIStyle.Portrait, typeof(StoryFlowRuntimeUIPortrait))]
        public void DefaultAndPortraitStillMakeTheirUIs(BuiltInUIStyle style, Type expected)
        {
            var component = Start(Import("parity"), style);
            Assert.That(component.DialogueUI, Is.InstanceOf(expected));
            Assert.That(component.DialogueUI.IsBoundTo(component), Is.True);
            Assert.That(component.DialogueUI.gameObject, Is.EqualTo(component.gameObject));
        }

        // ---------------------------------------------------------------------------------------------------------
        // Text, colour and curves
        // ---------------------------------------------------------------------------------------------------------

        [TestCase("a \n\t b  ", "a b")]
        [TestCase("\r\n one\r\n\r\ntwo\fthree ", "one two three")]
        [TestCase("", "")]
        [TestCase(null, "")]
        public void CollapseMakesEachRunOfWhiteSpaceOneSpace(string text, string expected)
        {
            Assert.That(StoryFlowTemplateText.Collapse(text), Is.EqualTo(expected));
        }

        [TestCase("a</noparse>b <b>")]
        [TestCase("<b>x</b> <color=red>y</color> {z}")]
        [TestCase("</NOPARSE><noparse></noparse>")]
        [TestCase("<")]
        public void LiteralShowsTheTextAsWritten(string text)
        {
            var canvas = NewObject("Canvas", typeof(Canvas));
            var label = new GameObject("Label", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
            label.transform.SetParent(canvas.transform, false);
            label.richText = true;
            label.text = StoryFlowTemplateText.Literal(text);
            label.ForceMeshUpdate();
            Assert.That(label.GetParsedText(), Is.EqualTo(text));
        }

        [Test]
        public void LiteralOfNothingIsNothing()
        {
            Assert.That(StoryFlowTemplateText.Literal(""), Is.EqualTo(""));
            Assert.That(StoryFlowTemplateText.Literal(null), Is.EqualTo(""));
        }

        // The sheets' Linear tables: Subtitles 7.6 over black and Side Log 7.4 over its panel, #080a0ed9.
        [TestCase("8291a266", "000000ff", "535b6566")]
        [TestCase("8291a2a6", "000000ff", "687481a6")]
        [TestCase("8291a233", "000000ff", "40464d33")]
        [TestCase("ffffff1a", "000000ff", "5a5a5a1a")]
        [TestCase("080a0ed9", "000000ff", "080a0ed9")]
        [TestCase("ffffff0f", "080a0ed9", "585b610f")]
        [TestCase("ffffff1a", "080a0ed9", "63656b1a")]
        public void LinearMatchGivesTheSheetsLinearTables(string authored, string backdrop, string expected)
        {
            AssertColor(StoryFlowTemplateColor.LinearMatch(Hex(authored), Hex(backdrop)), Hex(expected), 1f / 255f, authored + " over " + backdrop);
        }

        [Test]
        public void LinearMatchLeavesOpaqueAndClearColoursAlone()
        {
            Assert.That(StoryFlowTemplateColor.LinearMatch(Hex("336699ff"), Color.black), Is.EqualTo(Hex("336699ff")));
            Assert.That(StoryFlowTemplateColor.LinearMatch(Hex("33669900"), Color.black), Is.EqualTo(Hex("33669900")));
        }

        // The Dialogue Wheel's back at 0.55 and its dark edge at 0.8.
        [TestCase(0.55f, 0.8294f)]
        [TestCase(0.8f, 0.9669f)]
        public void LinearShadeKeepsBlackBlackAndDarkensWhiteAsAnSrgbBlendDoes(float alpha, float expected)
        {
            var shade = StoryFlowTemplateColor.LinearShade(new Color(0f, 0f, 0f, alpha));
            Assert.That(shade.a, Is.EqualTo(expected).Within(0.0005f));
            Assert.That(1f - shade.a, Is.EqualTo(ToLinear(1f - alpha)).Within(0.00001f), "white lets through what an sRGB blend lets through");
            Assert.That(new[] { shade.r, shade.g, shade.b }, Is.All.EqualTo(0f), "black stays black");
        }

        // Over black a Linear blend of the shade adds what an sRGB blend of the authored colour adds.
        [Test]
        public void LinearShadeAddsOverBlackWhatAnSrgbBlendAdds()
        {
            var authored = Hex("ff8a1f80");
            var shade = StoryFlowTemplateColor.LinearShade(authored);
            Assert.That(1f - shade.a, Is.EqualTo(ToLinear(1f - authored.a)).Within(0.00001f));
            for (int i = 0; i < 3; i++)
                Assert.That(shade.a * ToLinear(shade[i]), Is.EqualTo(ToLinear(authored.a * authored[i])).Within(0.0001f), "channel " + i);
        }

        [Test]
        public void LinearShadeLeavesOpaqueAndClearColoursAlone()
        {
            Assert.That(StoryFlowTemplateColor.LinearShade(Hex("336699ff")), Is.EqualTo(Hex("336699ff")));
            Assert.That(StoryFlowTemplateColor.LinearShade(Hex("33669900")), Is.EqualTo(Hex("33669900")));
        }

        private static float ToLinear(float c) => c <= 0.04045f ? c / 12.92f : Mathf.Pow((c + 0.055f) / 1.055f, 2.4f);

        [Test]
        public void MatchingLinearFillsConvertsEachTranslucentFillOverItsBackdrop()
        {
            var template = Build();
            var stage = Find(template, "Stage");
            var panel = new GameObject("Panel", typeof(RectTransform), typeof(Image), typeof(StoryFlowTemplateBackdrop));
            panel.transform.SetParent(stage, false);
            panel.GetComponent<Image>().color = Hex("080a0ed9");
            panel.GetComponent<StoryFlowTemplateBackdrop>().color = Hex("080a0ed9");
            var entry = new GameObject("Entry", typeof(RectTransform), typeof(Image));
            entry.transform.SetParent(panel.transform, false);
            entry.GetComponent<Image>().color = Hex("ffffff1a");
            var solid = new GameObject("Solid", typeof(RectTransform), typeof(Image));
            solid.transform.SetParent(stage, false);
            solid.GetComponent<Image>().color = Hex("336699ff");
            template.MatchFills();
            AssertColor(panel.GetComponent<Image>().color, Hex("080a0ed9"), 1f / 255f, "the panel over black");
            AssertColor(entry.GetComponent<Image>().color, Hex("63656b1a"), 1f / 255f, "an entry over the panel");
            Assert.That(solid.GetComponent<Image>().color, Is.EqualTo(Hex("336699ff")), "an opaque fill stays");
            var colors = Find(template, "OptionTemplate").GetComponent<StoryFlowTemplateOptionButton>().colors;
            AssertColor(colors.normalColor, Hex("535b6566"), 1f / 255f, "the OptionTemplate's normal colour");
            AssertColor(colors.selectedColor, Hex("687481a6"), 1f / 255f, "its selected colour");
            AssertColor(colors.disabledColor, Hex("40464d33"), 1f / 255f, "its disabled colour");
            AssertColor(template.backButton.colors.highlightedColor, Hex("5a5a5a1a"), 1f / 255f, "Back's hover colour");
            Assert.That(template.backButton.colors.normalColor, Is.EqualTo(Color.clear), "a clear colour stays");
        }

        [Test]
        public void TheFadesKeepTheSheetsTimingsAndCurves()
        {
            var template = Build();
            Assert.That(template.fadeInDelay, Is.EqualTo(0.22f));
            Assert.That(template.fadeInDuration, Is.EqualTo(0.22f));
            Assert.That(template.lineFade, Is.EqualTo(0.12f));
            Assert.That(template.optionsFade, Is.EqualTo(0.18f));
            for (int i = 1; i <= 9; i++)
            {
                float t = i / 10f;
                Assert.That(template.frameCurve.Evaluate(t), Is.EqualTo(t).Within(0.001f), "the frame is linear at " + t);
                Assert.That(template.lineCurve.Evaluate(t), Is.EqualTo(1f - (1f - t) * (1f - t)).Within(0.001f), "Line In at " + t);
                Assert.That(template.optionsCurve.Evaluate(t), Is.EqualTo(EaseOut(t)).Within(0.012f), "the options at " + t);
            }
        }

        [Test]
        public void EnsureEventSystemMakesOneOnlyWhenTheSceneHasNone()
        {
            StoryFlowTemplateInput.EnsureEventSystem();
            Assert.That(All<EventSystem>(), Is.EqualTo(new[] { Events }), "the test's own EventSystem stays the only one");
            Events.gameObject.SetActive(false);
            try
            {
                StoryFlowTemplateInput.EnsureEventSystem();
                var made = All<EventSystem>();
                Assert.That(made.Length, Is.EqualTo(1));
                Assert.That(made[0].GetComponent<StandaloneInputModule>(), Is.Not.Null, "with the legacy input manager's module");
                Object.DestroyImmediate(made[0].gameObject);
            }
            finally
            {
                Events.gameObject.SetActive(true);
            }
        }

        // ---------------------------------------------------------------------------------------------------------
        // Helpers
        // ---------------------------------------------------------------------------------------------------------

        private static IEnumerator ToOptions(TestTemplate template)
        {
            yield return WaitSettled(template);
            template.PressKey(StoryFlowTemplateKey.Space);
            template.PressKey(StoryFlowTemplateKey.Space);
            yield return WaitSettled(template);
        }

        private static void AssertHighlight(TestTemplate template, int index, string because)
        {
            int last = template.Highlights.Count > 0 ? template.Highlights[template.Highlights.Count - 1] : -1;
            Assert.That(last, Is.EqualTo(index), because);
            // With no option highlighted the Stage holds the selection during a dialogue and nothing does after it.
            var selected = EventSystem.current.currentSelectedGameObject;
            if (index >= 0) Assert.That(selected, Is.EqualTo(template.Rows[index].gameObject), because + ": the selection");
            else Assert.That(selected, Is.Null.Or.EqualTo(StageOf(template)), because + ": the selection");
        }

        private static void AssertLook(StoryFlowTemplateOptionButton button, StoryFlowButtonLook look, Color fill, Color text, string because)
        {
            Assert.That(button.Look, Is.EqualTo(look), because);
            AssertColor(button.targetGraphic.canvasRenderer.GetColor(), fill, 0.5f / 255f, because + ": the fill");
            AssertColor(button.label.color, text, 0.5f / 255f, because + ": the text");
        }

        private static void AssertBack(TestTemplate template, bool shown, string because)
        {
            Assert.That(template.BackGroup.alpha, Is.EqualTo(shown ? 1f : 0f), because);
            Assert.That(template.BackGroup.blocksRaycasts, Is.EqualTo(shown), because + ": its clicks");
        }

        // Every alpha at a rest value: the frame shown or hidden, the line and the options shown.
        private static void AssertAtRest(TestTemplate template, bool shown, string because)
        {
            Assert.That(template.frame.alpha, Is.EqualTo(shown ? 1f : 0f), because + ": the frame");
            Assert.That(template.frame.blocksRaycasts, Is.EqualTo(shown), because + ": the frame's clicks");
            Assert.That(template.LineGroup.alpha, Is.EqualTo(1f), because + ": the line");
            Assert.That(template.OptionsGroup.alpha, Is.EqualTo(1f), because + ": the options");
        }

        private static void AssertRect(float[] actual, float x, float y, float w, float h, string because)
        {
            Assert.That(actual, Is.EqualTo(new[] { x, y, w, h }).Within(0.01f), because + ": " + string.Join(", ", actual));
        }

        // CSS ease-out, cubic-bezier(0, 0, 0.58, 1), at x = t.
        private static float EaseOut(float t)
        {
            double low = 0, high = 1;
            for (int i = 0; i < 60; i++)
            {
                double s = (low + high) / 2;
                if (3 * (1 - s) * s * s * 0.58 + s * s * s < t) low = s;
                else high = s;
            }
            double m = (low + high) / 2;
            return (float)(3 * m * m - 2 * m * m * m);
        }

        /// <summary>
        /// A <see cref="TestTemplate"/> under a canvas scaled as the templates' are: a Stage left at its default anchors
        /// for the base to stretch, a Line, an Options list holding the hidden OptionTemplate (without it or its text
        /// when asked), Back in the Stage's bottom left corner and Leave in its bottom right, 24 du in. The frame is left
        /// unset for the base to add.
        /// </summary>
        private TestTemplate Build(bool optionTemplate = true, bool label = true)
        {
            var root = NewObject("Test Template");
            root.SetActive(false);
            var canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 1f;
            root.AddComponent<GraphicRaycaster>();
            var template = root.AddComponent<TestTemplate>();
            var stage = new GameObject("Stage", typeof(RectTransform), typeof(StoryFlowTemplateStage)).transform;
            stage.SetParent(root.transform, false);
            template.line = Part("Line", stage, new Vector2(0.5f, 0f), new Vector2(0f, 120f), new Vector2(1200f, 60f)).gameObject.AddComponent<TextMeshProUGUI>();
            template.line.richText = false;
            var options = Part("Options", stage, new Vector2(0.5f, 0f), new Vector2(0f, 200f), new Vector2(760f, 300f));
            var list = options.gameObject.AddComponent<VerticalLayoutGroup>();
            list.spacing = 5f;
            list.childControlWidth = true;
            list.childControlHeight = true;
            list.childForceExpandHeight = false;
            template.optionsList = options;
            if (optionTemplate) OptionTemplate(options, label);
            template.backButton = Corner("Back", stage, 0f);
            template.leaveButton = Corner("Leave", stage, 1f);
            root.SetActive(true);
            return template;
        }

        private static RectTransform Part(string name, Transform parent, Vector2 anchor, Vector2 position, Vector2 size)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = anchor;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            return rect;
        }

        private static void OptionTemplate(Transform options, bool label)
        {
            var rect = Part("OptionTemplate", options, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(760f, 40f));
            rect.gameObject.SetActive(false);
            var image = rect.gameObject.AddComponent<Image>();
            rect.gameObject.AddComponent<LayoutElement>().minHeight = 40f;
            var button = rect.gameObject.AddComponent<StoryFlowTemplateOptionButton>();
            button.targetGraphic = image;
            var colors = ColorBlock.defaultColorBlock;
            colors.normalColor = Fill;
            colors.highlightedColor = RawHoverFill;
            colors.pressedColor = PressFill;
            colors.selectedColor = LitFill;
            colors.disabledColor = OffFill;
            colors.fadeDuration = 0f;
            button.colors = colors;
            Ink(button);
            if (!label) return;
            var text = Part("Text", rect, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(700f, 30f)).gameObject.AddComponent<TextMeshProUGUI>();
            text.color = Color.red;
            text.fontStyle = FontStyles.Bold;
            text.richText = true;
            button.label = text;
        }

        private static StoryFlowTemplateOptionButton Corner(string name, Transform stage, float side)
        {
            var rect = Part(name, stage, new Vector2(side, 0f), new Vector2(side == 0f ? 24f : -24f, 24f), new Vector2(32f, 32f));
            var image = rect.gameObject.AddComponent<Image>();
            var button = rect.gameObject.AddComponent<StoryFlowTemplateOptionButton>();
            button.targetGraphic = image;
            var colors = ColorBlock.defaultColorBlock;
            colors.normalColor = Color.clear;
            colors.highlightedColor = BackHover;
            colors.pressedColor = Color.clear;
            colors.selectedColor = BackHover;
            colors.disabledColor = Color.clear;
            colors.fadeDuration = 0f;
            button.colors = colors;
            Ink(button);
            button.label = Part("Text", rect, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(32f, 32f)).gameObject.AddComponent<TextMeshProUGUI>();
            return button;
        }

        private static void Ink(StoryFlowTemplateOptionButton button)
        {
            button.normalTextColor = Color.white;
            button.hoverTextColor = Color.yellow;
            button.pressedTextColor = Color.cyan;
            button.disabledTextColor = Color.gray;
        }
    }

    /// <summary>
    /// A template made in code for <see cref="TemplateBaseTests"/>: it records what the base asks of it and opens the
    /// base's protected helpers to the tests.
    /// </summary>
    public class TestTemplate : StoryFlowTemplateUI
    {
        public TMP_Text line;
        public Transform optionsList;
        public bool busy;
        public bool revealing;
        public bool keepsUp;
        public int Completed;
        public bool overScrollable;
        public Func<int, string, string> format;
        public readonly List<(StoryFlowTemplateShow how, string node)> Shown = new List<(StoryFlowTemplateShow how, string node)>();
        public readonly List<int> Highlights = new List<int>();
        public int LogRedraws;
        private IReadOnlyList<StoryFlowTemplateOptionButton> rows = Array.Empty<StoryFlowTemplateOptionButton>();

        public IReadOnlyList<StoryFlowTemplateOptionButton> Rows => rows;
        public CanvasGroup LineGroup => line.GetComponent<CanvasGroup>();
        public CanvasGroup OptionsGroup => optionsList.GetComponent<CanvasGroup>();
        public CanvasGroup BackGroup => backButton.GetComponent<CanvasGroup>();
        public bool TakesOptions => OptionsAcceptInput;
        public bool AdvancesNow() => CanAdvanceNow();
        public void FadeNow(CanvasGroup group, float to, float duration, AnimationCurve curve, float delay = 0f) => Fade(group, to, duration, curve, delay);
        public void MatchFills() => MatchLinearFills();

        protected override IReadOnlyList<Selectable> OptionControls => rows;
        protected override bool Busy => busy;
        protected override bool Revealing => revealing;
        protected override bool KeepsOptionsUp => keepsUp;

        protected override void CompleteReveal()
        {
            Completed++;
            revealing = false;
            RevealOptions();
        }

        protected override void ShowState(StoryFlowDialogueState state, StoryFlowTemplateShow how)
        {
            Shown.Add((how, state.NodeId));
            line.text = StoryFlowTemplateText.Collapse(state.Text);
            rows = ShowRows(optionsList, ButtonOptions(state).Select(option => option.Text).ToList(), format);
        }

        protected override void OnHighlightChanged(int index) => Highlights.Add(index);
        protected override void OnLogChanged() => LogRedraws++;
        protected override bool PointerOverScrollable() => overScrollable;
    }
}
