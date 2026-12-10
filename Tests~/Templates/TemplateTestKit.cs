using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using StoryFlow.Data;
using StoryFlow.UI;
using StoryFlow.UI.Templates;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace StoryFlow.Tests
{
    /// <summary>
    /// What the template suites share: the dialogue log fixture's projects, a component started on one, a template
    /// staged at a width in du with the rects of its parts, pointer events sent through ExecuteEvents and waiting for a
    /// template to settle. Each test runs with an EventSystem of its own that has no input module, so only the events
    /// a test sends reach a template. Teardown destroys what the test made, every new root of the scene included, and
    /// forgets the manager, as RollbackUiTests does.
    /// </summary>
    public abstract class TemplateTestKit
    {
        // The parity story's lines (TemplateFixtures/dialogue-log-v1/parity): a narration, a speaker, three options,
        // six options and a last line before the end.
        protected const string Narration = "b9568c11723c4fe883682894e51e5c40";
        protected const string Speaker = "0dc413f68bdc4bc29f42dbce73719fdd";
        protected const string Options3 = "3b13255852244761b557e85c684c5198";
        protected const string Options6 = "82444aa3015e4e529f6e88441314c307";
        protected const string Last = "a39ca5eb08c94383b689b035e2a3eb7e";

        /// <summary>The warning a start logs while a dialogue runs.</summary>
        protected const string Restarted = "[StoryFlow] Starting new dialogue while one is already active. Stopping previous dialogue.";

        private static readonly Dictionary<string, StoryFlowProjectAsset> Imported = new Dictionary<string, StoryFlowProjectAsset>();
        private readonly List<GameObject> objects = new List<GameObject>();
        private HashSet<GameObject> rootsBefore;

        /// <summary>The test's EventSystem, with no input module.</summary>
        protected EventSystem Events { get; private set; }

        /// <summary>
        /// The dialogue log fixture's case <paramref name="caseName"/>, imported once per run through the Editor's
        /// StoryFlowImporter. A PlayMode assembly can't reference StoryFlow.Editor, so the importer is reached by name.
        /// </summary>
        protected static StoryFlowProjectAsset Import(string caseName)
        {
            if (Imported.TryGetValue(caseName, out var cached) && cached != null) return cached;
#if UNITY_EDITOR
            var importer = Type.GetType("StoryFlow.Editor.StoryFlowImporter, StoryFlow.Editor", true);
            var import = importer.GetMethod("ImportProject", new[] { typeof(string), typeof(string) });
            var project = (StoryFlowProjectAsset)import.Invoke(null, new object[]
            {
                Path.Combine(Directory.GetCurrentDirectory(), "TemplateFixtures", "dialogue-log-v1", caseName),
                "Assets/TemplateImported/" + caseName,
            });
            Assert.That(project, Is.Not.Null, "The importer gave no project for " + caseName);
            Imported[caseName] = project;
            return project;
#else
            throw new NotSupportedException("The template tests import their fixtures through the Editor's importer.");
#endif
        }

        [SetUp]
        public void SetUpKit()
        {
            rootsBefore = new HashSet<GameObject>(SceneManager.GetActiveScene().GetRootGameObjects());
            Events = NewObject("EventSystem", typeof(EventSystem)).GetComponent<EventSystem>();
        }

        [UnityTearDown]
        public IEnumerator TearDownKit()
        {
            for (int i = objects.Count - 1; i >= 0; --i)
                if (objects[i] != null) Object.Destroy(objects[i]);
            objects.Clear();
            yield return null;
            foreach (var root in SceneManager.GetActiveScene().GetRootGameObjects())
                if (!rootsBefore.Contains(root)) Object.Destroy(root);
            yield return null;
            typeof(StoryFlowManager).GetProperty("Instance").GetSetMethod(true).Invoke(null, new object[] { null });
        }

        /// <summary>A GameObject the teardown destroys.</summary>
        protected GameObject NewObject(string name, params Type[] types)
        {
            var go = new GameObject(name, types);
            objects.Add(go);
            return go;
        }

        /// <summary>
        /// A component on <paramref name="project"/> with <paramref name="style"/>, and <paramref name="ui"/> as its
        /// DialogueUI when given, not started yet.
        /// </summary>
        protected StoryFlowComponent NewComponent(StoryFlowProjectAsset project, BuiltInUIStyle style, StoryFlowDialogueUI ui = null)
        {
            var manager = StoryFlowManager.Instance != null ? StoryFlowManager.Instance : NewObject("Manager").AddComponent<StoryFlowManager>();
            typeof(StoryFlowManager).GetProperty("Instance").GetSetMethod(true).Invoke(null, new object[] { manager });
            manager.SetProject(project);
            var component = NewObject("Dialogue").AddComponent<StoryFlowComponent>();
            component.UIStyle = style;
            component.TraceEnabled = false;
            component.DialogueUI = ui;
            return component;
        }

        /// <summary><see cref="NewComponent"/>, started.</summary>
        protected StoryFlowComponent Start(StoryFlowProjectAsset project, BuiltInUIStyle style, StoryFlowDialogueUI ui = null)
        {
            var component = NewComponent(project, style, ui);
            component.StartDialogue();
            return component;
        }

        /// <summary>
        /// Turns <paramref name="template"/>'s canvas to World Space at <paramref name="widthDu"/> x 1080 with its
        /// scaler off, so one unit is one du.
        /// </summary>
        protected static void Stage(Component template, float widthDu)
        {
            var canvas = template.GetComponentInParent<Canvas>().rootCanvas;
            var scaler = canvas.GetComponent<CanvasScaler>();
            if (scaler != null) scaler.enabled = false;
            canvas.renderMode = RenderMode.WorldSpace;
            var rect = (RectTransform)canvas.transform;
            rect.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            rect.localScale = Vector3.one;
            rect.sizeDelta = new Vector2(widthDu, 1080f);
            Canvas.ForceUpdateCanvases();
        }

        /// <summary><paramref name="part"/>'s rect as [x, y, w, h] in du from its canvas's top left.</summary>
        protected static float[] RectOf(Component part)
        {
            Canvas.ForceUpdateCanvases();
            var root = (RectTransform)part.GetComponentInParent<Canvas>().rootCanvas.transform;
            var corners = new Vector3[4];
            ((RectTransform)part.transform).GetWorldCorners(corners);
            var bottomLeft = root.InverseTransformPoint(corners[0]);
            var topRight = root.InverseTransformPoint(corners[2]);
            var canvas = root.rect;
            return new[] { bottomLeft.x - canvas.xMin, canvas.yMax - topRight.y, topRight.x - bottomLeft.x, topRight.y - bottomLeft.y };
        }

        /// <summary>The first object named <paramref name="name"/> under <paramref name="root"/>, inactive ones too.</summary>
        protected static Transform Find(Component root, string name)
            => root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == name);

        /// <summary>
        /// Whether <paramref name="part"/> is drawn, as StoryFlow Editor's capture measures a part: active, of some
        /// size and not made clear by a CanvasGroup on it or above it. A missing part is not drawn.
        /// </summary>
        protected static bool Drawn(Component part)
        {
            if (part == null || !part.gameObject.activeInHierarchy) return false;
            Canvas.ForceUpdateCanvases();
            var rect = ((RectTransform)part.transform).rect;
            if (rect.width <= 0f || rect.height <= 0f) return false;
            for (var at = part.transform; at != null; at = at.parent)
            {
                var group = at.GetComponent<CanvasGroup>();
                if (group == null || !group.enabled) continue;
                if (group.alpha <= 0f) return false;
                if (group.ignoreParentGroups) break;
            }
            return true;
        }

        /// <summary>Every object of type <typeparamref name="T"/> in the loaded scenes.</summary>
        protected static T[] All<T>() where T : Object
        {
            // Unity 6.6 marks the FindObjectsSortMode overload obsolete. The guard starts at 6.6, not lower, because 6.6
            // is the only Unity 6 these tests have run on: an earlier 6000 release may lack the parameterless overload.
#if UNITY_6000_6_OR_NEWER
            return Object.FindObjectsByType<T>();
#elif UNITY_2023_1_OR_NEWER
            return Object.FindObjectsByType<T>(FindObjectsSortMode.None);
#else
            return Object.FindObjectsOfType<T>();
#endif
        }

        /// <summary>Checks a rect <see cref="RectOf"/> gave against [x, y, w, h], each within <paramref name="tolerance"/> du.</summary>
        protected static void AssertNear(float[] actual, float[] expected, float tolerance, string because)
        {
            Assert.That(actual, Is.EqualTo(expected).Within(tolerance), because + ": got " + string.Join(", ", actual));
        }

        /// <summary>Checks each channel of <paramref name="actual"/> within <paramref name="tolerance"/>.</summary>
        protected static void AssertColor(Color actual, Color expected, float tolerance, string because)
        {
            for (int i = 0; i < 4; i++)
                Assert.That(actual[i], Is.EqualTo(expected[i]).Within(tolerance), because + ": " + actual + " not " + expected);
        }

        /// <summary>
        /// Checks a template button's <see cref="StoryFlowTemplateOptionButton.Look"/>, its fill as drawn and its text's
        /// colour, each within half a step.
        /// </summary>
        protected static void AssertButtonLook(StoryFlowTemplateOptionButton button, StoryFlowButtonLook look, Color fill, Color text, string because)
        {
            Assert.That(button.Look, Is.EqualTo(look), because);
            AssertColor(button.targetGraphic.canvasRenderer.GetColor(), fill, 0.5f / 255f, because + ": the fill");
            AssertColor(button.label.color, text, 0.5f / 255f, because + ": the text");
        }

        /// <summary>The colour <c>#</c><paramref name="rgba"/>.</summary>
        protected static Color Hex(string rgba)
        {
            Assert.That(ColorUtility.TryParseHtmlString("#" + rgba, out var color), Is.True, rgba);
            return color;
        }

        private static PointerEventData Pointer(bool moving) => new PointerEventData(EventSystem.current)
        {
            button = PointerEventData.InputButton.Left,
            delta = moving ? Vector2.one : Vector2.zero,
        };

        /// <summary>
        /// The pointer comes onto <paramref name="target"/>: an enter, then a move, as the input module sends them.
        /// Without <paramref name="moving"/> the pointer is still, as when a row arrives under it.
        /// </summary>
        protected static void Hover(Component target, bool moving = true)
        {
            var pointer = Pointer(moving);
            ExecuteEvents.Execute(target.gameObject, pointer, ExecuteEvents.pointerEnterHandler);
            ExecuteEvents.Execute(target.gameObject, pointer, ExecuteEvents.pointerMoveHandler);
        }

        /// <summary>The pointer moves over <paramref name="target"/>.</summary>
        protected static void Move(Component target)
            => ExecuteEvents.Execute(target.gameObject, Pointer(true), ExecuteEvents.pointerMoveHandler);

        /// <summary>The pointer leaves <paramref name="target"/>.</summary>
        protected static void Unhover(Component target)
            => ExecuteEvents.Execute(target.gameObject, Pointer(false), ExecuteEvents.pointerExitHandler);

        /// <summary>The left button goes down on <paramref name="target"/>.</summary>
        protected static void Press(Component target)
            => ExecuteEvents.Execute(target.gameObject, Pointer(false), ExecuteEvents.pointerDownHandler);

        /// <summary>The left button comes up on <paramref name="target"/>, the object it went down on.</summary>
        protected static void Release(Component target)
            => ExecuteEvents.Execute(target.gameObject, Pointer(false), ExecuteEvents.pointerUpHandler);

        /// <summary>A left click on <paramref name="target"/>: down, up, then the click.</summary>
        protected static void Click(Component target)
        {
            Press(target);
            Release(target);
            ExecuteEvents.Execute(target.gameObject, Pointer(false), ExecuteEvents.pointerClickHandler);
        }

        /// <summary>
        /// A left click on <paramref name="target"/> as the input module sends one: down, up and the click each go to the
        /// nearest object on or above the target that takes them, so a click on a part that takes none reaches the Stage.
        /// </summary>
        protected static void ClickThrough(Component target)
        {
            var pointer = Pointer(false);
            ExecuteEvents.ExecuteHierarchy(target.gameObject, pointer, ExecuteEvents.pointerDownHandler);
            ExecuteEvents.ExecuteHierarchy(target.gameObject, pointer, ExecuteEvents.pointerUpHandler);
            ExecuteEvents.ExecuteHierarchy(target.gameObject, pointer, ExecuteEvents.pointerClickHandler);
        }

        /// <summary>
        /// The mouse wheel turned by <paramref name="lines"/> over <paramref name="target"/>, above 0 away from the player:
        /// the input module's scroll, sent to the nearest object on or above the target that takes it. The template's own
        /// answer to the turn is <see cref="StoryFlowTemplateUI.Scroll"/>, which a test calls too.
        /// </summary>
        protected static void WheelOver(Component target, float lines)
            => ExecuteEvents.ExecuteHierarchy(target.gameObject, new PointerEventData(EventSystem.current) { scrollDelta = new Vector2(0f, lines) },
                ExecuteEvents.scrollHandler);

        /// <summary>
        /// The screen point at the middle of <paramref name="target"/>, a part of a Screen Space Overlay canvas, where an
        /// input module's raycast finds it.
        /// </summary>
        protected static Vector2 ScreenMiddle(Component target)
        {
            Canvas.ForceUpdateCanvases();
            var corners = new Vector3[4];
            ((RectTransform)target.transform).GetWorldCorners(corners);
            return (corners[0] + corners[2]) / 2f;
        }

        /// <summary>
        /// A legacy input module's input, as the test sets it: the pointer's place and this frame's wheel turn in notches,
        /// above 0 away from the player. The legacy input manager reports a notch as one.
        /// </summary>
        protected sealed class ScriptedInput : BaseInput
        {
            public Vector2 Position;
            public Vector2 Wheel;
            public override bool mousePresent => true;
            public override Vector2 mousePosition => Position;
            public override Vector2 mouseScrollDelta => Wheel;
            public override bool GetMouseButton(int button) => button == 0 && Held;
            public override bool GetMouseButtonDown(int button) => button == 0 && Pressed;
            public override bool GetMouseButtonUp(int button) => button == 0 && Released;
            public override int touchCount => 0;

            /// <summary>The left button: held down, gone down this frame and come up this frame.</summary>
            public bool Held, Pressed, Released;

            /// <summary>The Horizontal and Vertical axes, as a gamepad's stick or D-pad drives them.</summary>
            public Vector2 Axis;

            /// <summary>The buttons, Submit or Cancel among them, that went down this frame.</summary>
            public readonly HashSet<string> Down = new HashSet<string>();

            public override bool GetButtonDown(string buttonName) => Down.Contains(buttonName);
            public override float GetAxisRaw(string axisName) => axisName == "Horizontal" ? Axis.x : axisName == "Vertical" ? Axis.y : 0f;
        }

        /// <summary>
        /// <paramref name="input"/>'s <paramref name="button"/> down for one frame and up again, as the legacy input
        /// manager reports a gamepad's button.
        /// </summary>
        protected static IEnumerator Tap(ScriptedInput input, string button)
        {
            input.Down.Add(button);
            yield return null;
            input.Down.Remove(button);
            yield return null;
        }

        /// <summary>
        /// <paramref name="input"/>'s pointer moved to <paramref name="screen"/>, then two frames for the input module to
        /// raycast there and send the exit, the enter and the move.
        /// </summary>
        protected static IEnumerator PointerTo(ScriptedInput input, Vector2 screen)
        {
            input.Position = screen;
            yield return null;
            yield return null;
        }

        /// <summary>
        /// A left click of <paramref name="input"/>'s mouse at <paramref name="screen"/>: the pointer moves there, the
        /// button goes down one frame and comes up the next, so the input module sends the down, the up and the click to
        /// what its raycast finds there.
        /// </summary>
        protected static IEnumerator ClickAt(ScriptedInput input, Vector2 screen)
        {
            yield return PointerTo(input, screen);
            input.Pressed = input.Held = true;
            yield return null;
            input.Pressed = input.Held = false;
            input.Released = true;
            yield return null;
            input.Released = false;
            yield return null;
        }

        /// <summary>
        /// <paramref name="state"/> shown on <paramref name="template"/> as a new line of <paramref name="component"/>'s:
        /// the component's entry serial moves on, as entering a dialogue node moves it, so the template takes the state as
        /// New rather than as an Update of the line on screen.
        /// </summary>
        protected static void NewLine(StoryFlowComponent component, StoryFlowDialogueUI template, StoryFlowDialogueState state)
        {
            typeof(StoryFlowComponent).GetProperty("DialogueEntrySerial").GetSetMethod(true)
                .Invoke(component, new object[] { component.DialogueEntrySerial + 1 });
            template.HandleDialogueUpdated(state);
        }

        /// <summary>
        /// <paramref name="input"/>'s axes pushed to <paramref name="axis"/> for one frame and let go, then long enough
        /// that the StandaloneInputModule takes the next push as a new move rather than a repeat.
        /// </summary>
        protected static IEnumerator Push(ScriptedInput input, Vector2 axis)
        {
            input.Axis = axis;
            yield return null;
            input.Axis = Vector2.zero;
            float until = Time.unscaledTime + 0.15f;
            while (Time.unscaledTime < until) yield return null;
        }

        /// <summary>
        /// Gives the test's EventSystem a StandaloneInputModule reading <see cref="ScriptedInput"/>, as the legacy input
        /// manager drives one.
        /// </summary>
        protected ScriptedInput UseScriptedLegacyInput()
        {
            var input = Events.gameObject.AddComponent<ScriptedInput>();
            Events.gameObject.AddComponent<StandaloneInputModule>().inputOverride = input;
            return input;
        }

        /// <summary>The Stage of <paramref name="template"/>, which holds the selection while no option is highlighted.</summary>
        protected static GameObject StageOf(StoryFlowTemplateUI template)
            => template.GetComponentInChildren<StoryFlowTemplateStage>(true).gameObject;

        /// <summary>The input module's submit on <paramref name="target"/>, as Enter or a gamepad's button sends it.</summary>
        protected static void Submit(Component target)
            => ExecuteEvents.Execute(target.gameObject, new BaseEventData(EventSystem.current), ExecuteEvents.submitHandler);

        /// <summary>The input module's navigation from <paramref name="target"/> in <paramref name="direction"/>.</summary>
        protected static void Navigate(Component target, MoveDirection direction)
            => ExecuteEvents.Execute(target.gameObject, new AxisEventData(EventSystem.current) { moveDir = direction }, ExecuteEvents.moveHandler);

        /// <summary>The node of the line <paramref name="component"/> shows.</summary>
        protected static string NodeOf(StoryFlowComponent component) => component.GetCurrentDialogue()?.NodeId;

        /// <summary>The options of the line <paramref name="component"/> shows.</summary>
        protected static List<string> OptionTexts(StoryFlowComponent component)
            => component.GetCurrentDialogue().Options.Select(option => option.Text).ToList();

        /// <summary>The text of the newest reply in <paramref name="component"/>'s dialogue log.</summary>
        protected static string LastReply(StoryFlowComponent component)
            => component.DialogueLog.LastOrDefault(entry => entry.Kind == StoryFlowDialogueLogEntryKind.Reply)?.Text;

        /// <summary>A made-up line that goes on, said by <paramref name="speaker"/> when given, with button options.</summary>
        protected static StoryFlowDialogueState Said(string text, string speaker = null, params string[] options)
        {
            var state = new StoryFlowDialogueState { NodeId = "made-up", Text = text, IsValid = true, CanAdvance = true };
            if (speaker != null) state.Character = new StoryFlowCharacterData { Name = speaker };
            for (int i = 0; i < options.Length; i++)
                state.Options.Add(new StoryFlowOption { Id = "made-up-" + i, Text = options[i] });
            return state;
        }

        /// <summary>A line's entry of a dialogue log, as the component logs one, with its text blocks after it.</summary>
        protected static StoryFlowDialogueLogEntry LoggedLine(long sequence, string text, string speaker = "", params string[] blocks)
            => (StoryFlowDialogueLogEntry)typeof(StoryFlowDialogueLogEntry).GetMethod("Line", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, new object[] { sequence, "node-" + sequence, speaker, text, (IReadOnlyList<string>)blocks });

        /// <summary>A reply's entry of a dialogue log, as the component logs one.</summary>
        protected static StoryFlowDialogueLogEntry LoggedReply(long sequence, string text)
            => (StoryFlowDialogueLogEntry)typeof(StoryFlowDialogueLogEntry).GetMethod("Reply", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, new object[] { sequence, text });

        /// <summary>
        /// The object named <paramref name="name"/> under <paramref name="root"/> that is active in the hierarchy, where
        /// two parts share a name and only one shows at a time; null when none is.
        /// </summary>
        protected static Transform Shown(Component root, string name)
            => root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == name && t.gameObject.activeInHierarchy);

        /// <summary>Waits until <paramref name="template"/> settles, at least a frame, and fails past <paramref name="seconds"/>.</summary>
        protected static IEnumerator WaitSettled(StoryFlowTemplateUI template, float seconds = 10f)
        {
            float until = Time.realtimeSinceStartup + seconds;
            do yield return null;
            while (!template.IsSettled && Time.realtimeSinceStartup < until);
            Assert.That(template.IsSettled, Is.True, template.name + " did not settle within " + seconds + " s");
        }
    }
}
