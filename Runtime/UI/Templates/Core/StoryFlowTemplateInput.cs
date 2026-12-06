using UnityEngine;
using UnityEngine.EventSystems;
#if STORYFLOW_INPUT_SYSTEM && ENABLE_INPUT_SYSTEM
using System.Text;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
#endif
#if STORYFLOW_INPUT_SYSTEM && ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
using UnityEngine.InputSystem.UI;
#endif

namespace StoryFlow.UI.Templates
{
    /// <summary>The keys a dialogue template answers.</summary>
    public enum StoryFlowTemplateKey
    {
        Digit1, Digit2, Digit3, Digit4, Digit5, Digit6, Digit7, Digit8, Digit9,
        Up, Down, Enter, F, Space, Escape,
    }

    /// <summary>
    /// How the dialogue templates read the keyboard and the mouse wheel: through the Input System when the project has
    /// it on, preferred when both are on, else through the legacy input manager.
    /// </summary>
    /// <remarks>
    /// A key labelled Up, Down, Enter, F, Space or Escape goes by its label, and so does every key of the keypad: its
    /// digits count only while NumLock is on, told by the digit they type, and with NumLock off its 8, 2 and Enter count
    /// as Up, Down and Enter while its other keys are left to the game. Any other key counts as a digit by its place on
    /// the top row, so the digits work on any layout.
    /// </remarks>
    public static class StoryFlowTemplateInput
    {
        private static int notedFrame = -1;
        private static int noted;

        /// <summary>Whether <paramref name="key"/> went down this frame.</summary>
        public static bool KeyDown(StoryFlowTemplateKey key)
        {
#if STORYFLOW_INPUT_SYSTEM && ENABLE_INPUT_SYSTEM
            var keyboard = Keyboard.current;
            if (keyboard == null) return false;
            FollowTyping(keyboard);
            switch (key)
            {
                case StoryFlowTemplateKey.Up: return keyboard.upArrowKey.wasPressedThisFrame || (keyboard.numpad8Key.wasPressedThisFrame && !Typed('8'));
                case StoryFlowTemplateKey.Down: return keyboard.downArrowKey.wasPressedThisFrame || (keyboard.numpad2Key.wasPressedThisFrame && !Typed('2'));
                case StoryFlowTemplateKey.Enter: return keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame;
                case StoryFlowTemplateKey.F:
                    var f = LabelledF(keyboard);
                    return f != null && f.wasPressedThisFrame;
                case StoryFlowTemplateKey.Space: return keyboard.spaceKey.wasPressedThisFrame;
                case StoryFlowTemplateKey.Escape: return keyboard.escapeKey.wasPressedThisFrame;
                default:
                    int digit = key - StoryFlowTemplateKey.Digit1;
                    return keyboard[Key.Digit1 + digit].wasPressedThisFrame ||
                           (keyboard[Key.Numpad1 + digit].wasPressedThisFrame && Typed((char)('1' + digit)));
            }
#elif ENABLE_LEGACY_INPUT_MANAGER
            switch (key)
            {
                case StoryFlowTemplateKey.Up: return Input.GetKeyDown(KeyCode.UpArrow) || (Input.GetKeyDown(KeyCode.Keypad8) && !Typed('8'));
                case StoryFlowTemplateKey.Down: return Input.GetKeyDown(KeyCode.DownArrow) || (Input.GetKeyDown(KeyCode.Keypad2) && !Typed('2'));
                case StoryFlowTemplateKey.Enter: return Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter);
                case StoryFlowTemplateKey.F: return Input.GetKeyDown(KeyCode.F);
                case StoryFlowTemplateKey.Space: return Input.GetKeyDown(KeyCode.Space);
                case StoryFlowTemplateKey.Escape: return Input.GetKeyDown(KeyCode.Escape);
                default:
                    int digit = key - StoryFlowTemplateKey.Digit1;
                    return Input.GetKeyDown(KeyCode.Alpha1 + digit) ||
                           (Input.GetKeyDown(KeyCode.Keypad1 + digit) && Typed((char)('1' + digit)));
            }
#else
            return false;
#endif
        }

        /// <summary>How far the mouse wheel turned this frame: above 0 away from the player, below 0 towards them.</summary>
        public static float ScrollDelta()
        {
#if STORYFLOW_INPUT_SYSTEM && ENABLE_INPUT_SYSTEM
            var mouse = Mouse.current;
            return mouse != null ? mouse.scroll.ReadValue().y : 0f;
#elif ENABLE_LEGACY_INPUT_MANAGER
            return Input.mouseScrollDelta.y;
#else
            return 0f;
#endif
        }

        /// <summary>
        /// How many lines one notch of the mouse wheel gives a scroll view through <paramref name="module"/>, the unit its
        /// scrollSensitivity multiplies. The legacy input manager reports a notch as one. The Input System's UI module
        /// gives its scrollDeltaPerTick where it has one (1.8 on); Input System 1.7 has none and divides the mouse's scroll
        /// by its 20 pixels a line, and Windows reports a notch as 120, so a notch is 6 lines there.
        /// </summary>
        public static float WheelLinesPerNotch(BaseInputModule module)
        {
#if STORYFLOW_INPUT_SYSTEM && ENABLE_INPUT_SYSTEM
            if (module is UnityEngine.InputSystem.UI.InputSystemUIInputModule)
            {
                if (!perTickLooked)
                {
                    perTickLooked = true;
                    perTick = typeof(UnityEngine.InputSystem.UI.InputSystemUIInputModule).GetProperty("scrollDeltaPerTick",
                        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public);
                }
                float lines = perTick != null && perTick.PropertyType == typeof(float) ? (float)perTick.GetValue(module) : 120f / 20f;
                return lines > 0f ? lines : 1f;
            }
#endif
            return 1f;
        }

#if STORYFLOW_INPUT_SYSTEM && ENABLE_INPUT_SYSTEM
        private static bool perTickLooked;
        private static System.Reflection.PropertyInfo perTick;
#endif

        /// <summary>
        /// Whether Space, Enter or Keypad Enter went down this frame, on the keyboard or through a template's
        /// <see cref="StoryFlowTemplateUI.PressKey"/>: the input module's submit on such a frame is the key the template
        /// already answered.
        /// </summary>
        public static bool SubmitKeyDown() =>
            Noted(StoryFlowTemplateKey.Space) || Noted(StoryFlowTemplateKey.Enter) ||
            KeyDown(StoryFlowTemplateKey.Space) || KeyDown(StoryFlowTemplateKey.Enter);

        /// <summary>Whether Up or Down went down this frame, which the template moves its highlight by itself.</summary>
        internal static bool MoveKeyDown() =>
            Noted(StoryFlowTemplateKey.Up) || Noted(StoryFlowTemplateKey.Down) ||
            KeyDown(StoryFlowTemplateKey.Up) || KeyDown(StoryFlowTemplateKey.Down);

        /// <summary>Counts <paramref name="key"/>, given to a template in code, as gone down this frame.</summary>
        internal static void Note(StoryFlowTemplateKey key)
        {
            if (notedFrame != Time.frameCount)
            {
                notedFrame = Time.frameCount;
                noted = 0;
            }
            noted |= 1 << (int)key;
        }

        private static bool Noted(StoryFlowTemplateKey key) => notedFrame == Time.frameCount && (noted & (1 << (int)key)) != 0;

        /// <summary>Whether Ctrl, Alt or a Command or Windows key is held: a key or a wheel turn with one is the game's.</summary>
        internal static bool CommandModifierHeld()
        {
#if STORYFLOW_INPUT_SYSTEM && ENABLE_INPUT_SYSTEM
            var keyboard = Keyboard.current;
            return keyboard != null && (keyboard.ctrlKey.isPressed || keyboard.altKey.isPressed ||
                                        keyboard.leftMetaKey.isPressed || keyboard.rightMetaKey.isPressed);
#elif ENABLE_LEGACY_INPUT_MANAGER
            return Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl) ||
                   Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt) ||
                   Input.GetKey(KeyCode.LeftCommand) || Input.GetKey(KeyCode.RightCommand) ||
                   Input.GetKey(KeyCode.LeftWindows) || Input.GetKey(KeyCode.RightWindows);
#else
            return false;
#endif
        }

        /// <summary>
        /// Whether the selection is a TextMesh Pro or uGUI text field with the focus: the keys typed into it are its own.
        /// </summary>
        internal static bool TextFieldFocused()
        {
            var events = EventSystem.current;
            var selected = events != null ? events.currentSelectedGameObject : null;
            if (selected == null) return false;
            var textMeshPro = selected.GetComponent<TMPro.TMP_InputField>();
            if (textMeshPro != null && textMeshPro.isFocused) return true;
            var field = selected.GetComponent<UnityEngine.UI.InputField>();
            return field != null && field.isFocused;
        }

        /// <summary>
        /// Makes an EventSystem when the scene has no active one, so the options take clicks: with the Input System's UI
        /// module in a project that has only the Input System, else with the StandaloneInputModule.
        /// </summary>
        public static void EnsureEventSystem()
        {
#if UNITY_2023_1_OR_NEWER
            if (Object.FindAnyObjectByType<EventSystem>() != null) return;
#else
            if (Object.FindObjectOfType<EventSystem>() != null) return;
#endif
#if STORYFLOW_INPUT_SYSTEM && ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
            new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
#else
            new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
#endif
        }

#if STORYFLOW_INPUT_SYSTEM && ENABLE_INPUT_SYSTEM
        private static readonly StringBuilder typed = new StringBuilder();
        private static int typedFrame = -1;
        private static Keyboard typingKeyboard;
        private static Keyboard fKeyboard;
        private static string fLayout;
        private static KeyControl fKey;

        // The keypad types its digits only while NumLock is on: the Input System names the key the same either way.
        private static void FollowTyping(Keyboard keyboard)
        {
            if (typingKeyboard == keyboard) return;
            if (typingKeyboard != null) typingKeyboard.onTextInput -= OnTyped;
            typingKeyboard = keyboard;
            keyboard.onTextInput += OnTyped;
        }

        private static void OnTyped(char character)
        {
            if (typedFrame != Time.frameCount)
            {
                typedFrame = Time.frameCount;
                typed.Clear();
            }
            typed.Append(character);
        }

        private static bool Typed(char character)
        {
            if (typedFrame != Time.frameCount) return false;
            for (int i = 0; i < typed.Length; i++)
                if (typed[i] == character) return true;
            return false;
        }

        // The key labelled F on the keyboard's layout, looked up again when the layout changes.
        private static KeyControl LabelledF(Keyboard keyboard)
        {
            if (fKeyboard != keyboard || fLayout != keyboard.keyboardLayout)
            {
                fKeyboard = keyboard;
                fLayout = keyboard.keyboardLayout;
                fKey = keyboard.FindKeyOnCurrentKeyboardLayout("f");
            }
            return fKey;
        }
#elif ENABLE_LEGACY_INPUT_MANAGER
        // The keypad types its digits only while NumLock is on.
        private static bool Typed(char character) => Input.inputString.IndexOf(character) >= 0;
#endif
    }
}
