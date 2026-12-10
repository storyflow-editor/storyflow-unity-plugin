using System;
using System.Collections;
using NUnit.Framework;
using StoryFlow.UI.Templates;
using TMPro;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
#if STORYFLOW_INPUT_SYSTEM && ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.UI;
#endif

namespace StoryFlow.Tests
{
    /// <summary>
    /// A player with a gamepad alone, in every template, through the input module the EventSystem uses: a
    /// StandaloneInputModule on scripted axes and buttons, as the legacy input manager reports a gamepad, and an
    /// InputSystemUIInputModule on a test gamepad. Submit goes on from a line, navigation from nothing highlights an
    /// option and submit chooses it. Then the keys while a game's text field has the focus, which the templates leave to
    /// it.
    /// </summary>
    public class TemplateGamepadTests : TemplateTestKit
    {
        [UnityTest] public IEnumerator TheLegacyModuleGoesOnAndChoosesInSubtitles() => LegacyWalk(BuiltInUIStyle.Subtitles);
        [UnityTest] public IEnumerator TheLegacyModuleGoesOnAndChoosesInTheDialogueWheel() => LegacyWalk(BuiltInUIStyle.DialogueWheel);
        [UnityTest] public IEnumerator TheLegacyModuleGoesOnAndChoosesInTheSideLog() => LegacyWalk(BuiltInUIStyle.SideLog);
        [UnityTest] public IEnumerator TheLegacyModuleGoesOnAndChoosesInTheVisualNovel() => LegacyWalk(BuiltInUIStyle.VisualNovel);

        private IEnumerator LegacyWalk(BuiltInUIStyle style)
        {
            var input = UseScriptedLegacyInput();
            return Walk(style, () => Tap(input, "Submit"), () => Push(input, Vector2.down));
        }

        // The parity story from its first line to the six options, by submit and navigation alone.
        private IEnumerator Walk(BuiltInUIStyle style, Func<IEnumerator> submit, Func<IEnumerator> down)
        {
            var component = Start(Import("parity"), style);
            var ui = (StoryFlowTemplateUI)component.DialogueUI;
            yield return WaitSettled(ui);
            Assert.That(Events.currentSelectedGameObject, Is.EqualTo(StageOf(ui)), style + ": the Stage holds the selection");
            foreach (var next in new[] { Speaker, Options3 })
            {
                // A first submit may only complete the line's reveal.
                for (int tries = 0; tries < 3 && NodeOf(component) != next; tries++)
                {
                    yield return submit();
                    yield return WaitSettled(ui);
                }
                Assert.That(NodeOf(component), Is.EqualTo(next), style + ": submit goes on");
            }
            yield return down();
            var first = Events.currentSelectedGameObject;
            Assert.That(OptionOf(ui, first), Is.True, style + ": navigation from nothing highlights an option");
            yield return down();
            var second = Events.currentSelectedGameObject;
            Assert.That(OptionOf(ui, second) && second != first, Is.True, style + ": navigation moves the highlight on");
            yield return submit();
            Assert.That(NodeOf(component), Is.EqualTo(Options6), style + ": submit chooses the highlighted second option");
        }

        private static bool OptionOf(StoryFlowTemplateUI ui, GameObject selected)
        {
            if (selected == null || !selected.transform.IsChildOf(ui.transform)) return false;
            var option = selected.GetComponent<StoryFlowTemplateOptionButton>();
            return option != null && option.isActiveAndEnabled;
        }

#if STORYFLOW_INPUT_SYSTEM && ENABLE_INPUT_SYSTEM
        [UnityTest] public IEnumerator AnInputSystemGamepadGoesOnAndChoosesInSubtitles() => GamepadWalk(BuiltInUIStyle.Subtitles);
        [UnityTest] public IEnumerator AnInputSystemGamepadGoesOnAndChoosesInTheDialogueWheel() => GamepadWalk(BuiltInUIStyle.DialogueWheel);
        [UnityTest] public IEnumerator AnInputSystemGamepadGoesOnAndChoosesInTheSideLog() => GamepadWalk(BuiltInUIStyle.SideLog);
        [UnityTest] public IEnumerator AnInputSystemGamepadGoesOnAndChoosesInTheVisualNovel() => GamepadWalk(BuiltInUIStyle.VisualNovel);

        private IEnumerator GamepadWalk(BuiltInUIStyle style)
        {
            return WithTestDevice<Gamepad>(pad =>
            {
                Events.gameObject.AddComponent<InputSystemUIInputModule>().AssignDefaultActions();
                return Walk(style, () => PadPress(pad, GamepadButton.South), () => PadPress(pad, GamepadButton.DpadDown));
            });
        }

        // Runs <paramref name="test"/> on a test device the Input System takes input from in the batchmode editor, then
        // removes the device. The settings come first: a device added while the editor has no focus is disabled.
        private static IEnumerator WithTestDevice<T>(Func<T, IEnumerator> test) where T : InputDevice
        {
            var settings = InputSystem.settings;
            var background = settings.backgroundBehavior;
            var editorInput = settings.editorInputBehaviorInPlayMode;
            settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            var device = InputSystem.AddDevice<T>();
            if (!device.enabled) InputSystem.EnableDevice(device);
            device.MakeCurrent();
            try
            {
                yield return test(device);
            }
            finally
            {
                InputSystem.RemoveDevice(device);
                settings.backgroundBehavior = background;
                settings.editorInputBehaviorInPlayMode = editorInput;
            }
        }

        private static IEnumerator PadPress(Gamepad pad, GamepadButton button)
        {
            InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(button));
            yield return null;
            yield return null;
            InputSystem.QueueStateEvent(pad, new GamepadState());
            yield return null;
            yield return null;
        }

        // A game's text field with the focus keeps the keys: a digit types into it and chooses no option. Once the field
        // loses the focus the digit chooses again.
        [UnityTest] public IEnumerator ATextMeshProFieldWithTheFocusKeepsTheKeys() => TextFieldKeepsTheKeys(true);
        [UnityTest] public IEnumerator AnInputFieldWithTheFocusKeepsTheKeys() => TextFieldKeepsTheKeys(false);

        private IEnumerator TextFieldKeepsTheKeys(bool textMeshPro)
            => WithTestDevice<Keyboard>(keyboard => TypeIntoAField(keyboard, textMeshPro));

        private IEnumerator TypeIntoAField(Keyboard keyboard, bool textMeshPro)
        {
            var component = Start(Import("parity"), BuiltInUIStyle.Subtitles);
            var ui = (StoryFlowTemplateUI)component.DialogueUI;
            for (int tries = 0; tries < 6 && NodeOf(component) != Options3; tries++)
            {
                yield return WaitSettled(ui);
                ui.PressKey(StoryFlowTemplateKey.Space);
            }
            yield return WaitSettled(ui);
            Assert.That(NodeOf(component), Is.EqualTo(Options3));
            var form = NewObject("Form", typeof(Canvas));
            form.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            GameObject field;
            Func<bool> focused;
            if (textMeshPro)
            {
                field = TMP_DefaultControls.CreateInputField(new TMP_DefaultControls.Resources());
                var input = field.GetComponent<TMP_InputField>();
                focused = () => input.isFocused;
            }
            else
            {
                field = DefaultControls.CreateInputField(new DefaultControls.Resources());
                var input = field.GetComponent<InputField>();
                focused = () => input.isFocused;
            }
            field.transform.SetParent(form.transform, false);
            Events.SetSelectedGameObject(field);
            for (int frames = 0; frames < 5 && !focused(); frames++) yield return null;
            Assert.That(focused(), Is.True, "the field has the focus");
            yield return KeyPress(keyboard, Key.Digit2);
            Assert.That(NodeOf(component), Is.EqualTo(Options3), "2 types into the focused field and chooses nothing");
            yield return KeyPress(keyboard, Key.DownArrow);
            Assert.That(Events.currentSelectedGameObject, Is.EqualTo(field), "Down moves no highlight off the field");
            Events.SetSelectedGameObject(null);
            for (int frames = 0; frames < 5 && focused(); frames++) yield return null;
            yield return KeyPress(keyboard, Key.Digit2);
            Assert.That(NodeOf(component), Is.EqualTo(Options6), "with the field's focus gone 2 chooses the second option");
        }

        // Enter and Keypad Enter on the keyboard go on from a line as Space does, once each even with an input module
        // whose submit the same key fires, and with options shown and none highlighted go nowhere.
        [UnityTest] public IEnumerator EnterGoesOnFromALine() => WithTestDevice<Keyboard>(keyboard => EnterWalk(keyboard, Key.Enter));
        [UnityTest] public IEnumerator KeypadEnterGoesOnFromALine() => WithTestDevice<Keyboard>(keyboard => EnterWalk(keyboard, Key.NumpadEnter));

        private IEnumerator EnterWalk(Keyboard keyboard, Key enter)
        {
            Events.gameObject.AddComponent<InputSystemUIInputModule>().AssignDefaultActions();
            var component = Start(Import("parity"), BuiltInUIStyle.Subtitles);
            var ui = (StoryFlowTemplateUI)component.DialogueUI;
            yield return WaitSettled(ui);
            Assert.That(NodeOf(component), Is.EqualTo(Narration));
            yield return KeyPress(keyboard, enter);
            Assert.That(NodeOf(component), Is.EqualTo(Speaker), enter + " goes on from a line, once");
            yield return WaitSettled(ui);
            yield return KeyPress(keyboard, enter);
            Assert.That(NodeOf(component), Is.EqualTo(Options3), enter + " goes on to the options");
            yield return WaitSettled(ui);
            yield return KeyPress(keyboard, enter);
            Assert.That(NodeOf(component), Is.EqualTo(Options3), enter + " with no option highlighted goes nowhere");
        }

        private static IEnumerator KeyPress(Keyboard keyboard, Key key)
        {
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));
            yield return null;
            yield return null;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return null;
        }
#endif
    }
}
