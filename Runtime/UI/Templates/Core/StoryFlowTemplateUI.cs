using System;
using System.Collections.Generic;
using StoryFlow.Data;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace StoryFlow.UI.Templates
{
    /// <summary>How a line reaches <see cref="StoryFlowTemplateUI.ShowState"/>.</summary>
    public enum StoryFlowTemplateShow
    {
        /// <summary>A line entered anew.</summary>
        New,
        /// <summary>The line on screen drawn again, because a value it shows changed.</summary>
        Update,
        /// <summary>A line Back brought back.</summary>
        Restored,
    }

    /// <summary>What gave a template its highlight: a highlight hover gave goes when the pointer leaves its option.</summary>
    public enum StoryFlowHighlightSource { Keys, Hover }

    /// <summary>
    /// The base of the dialogue templates of StoryFlow Editor's Library (Subtitles, Dialogue Wheel, Side Log and Visual
    /// Novel): what every template does the same way, so a template's script only fills its parts. Its parts are named
    /// as StoryFlow Editor's parity contract names them: a <see cref="StoryFlowTemplateStage"/> under the template's
    /// canvas and, anywhere under it, Line, Options or else Wheel, <see cref="StoryFlowDialogueUI.backButton"/> and
    /// <see cref="leaveButton"/>.
    /// </summary>
    /// <remarks>
    /// <para><b>Showing.</b> The template is hidden (<see cref="frame"/> at alpha 0, taking no clicks) until a dialogue
    /// starts, stays clear for <see cref="fadeInDelay"/>, then fades in over <see cref="fadeInDuration"/>. It hides at
    /// once when the dialogue ends. Each new or restored line fades the Line in over <see cref="lineFade"/> and the options
    /// over <see cref="optionsFade"/>; an update of the line on screen never fades again. A template that keeps its
    /// options up (<see cref="KeepsOptionsUp"/>) fades them only as they come up: while the last line's options are
    /// shown, the next line's take their place at full strength. Fades run in Update on unscaled time. The Stage is stretched over the canvas, whose CanvasScaler sizes it.</para>
    /// <para><b>Back and Leave.</b> The base binds Back and keeps its interactable state; the template hides Back, keeping
    /// its space, in each LateUpdate while Back is not interactable. Leave and Escape end the dialogue. Back and Leave
    /// are never selected.</para>
    /// <para><b>The highlight.</b> No option is highlighted until the player hovers one or uses the keys or the mouse
    /// wheel. The highlight is the EventSystem's selection on the option's control, which wears the hover look. Hover
    /// moves it and a highlight hover gave goes when the pointer leaves. An option a new line shows under a still
    /// pointer is not hovered until the pointer moves over it. While a dialogue runs, 1 to 9 choose, Up and Down move the
    /// highlight (with none, Down takes the first option and Up the last; neither wraps), Enter or F choose the
    /// highlighted option, Space goes on from a line that can, Enter with no option highlighted does what Space does
    /// and Escape leaves (see <see cref="StoryFlowTemplateInput"/> for which keys count). The mouse wheel moves the
    /// highlight unless <see cref="PointerOverScrollable"/>. A key or a wheel turn with Ctrl, Alt or a Command or Windows
    /// key held is the game's. The keys are not consumed: a game's own bindings for them still fire.</para>
    /// <para><b>A line that reveals itself.</b> While <see cref="Revealing"/>, such as while a typewriter types the line,
    /// the line's options wait hidden, taking no input, until the template calls <see cref="RevealOptions"/>; a Stage
    /// click, Space, Enter or any other go on completes the reveal (<see cref="CompleteReveal"/>) rather than going
    /// on.</para>
    /// <para><b>While the template or its options fade in</b> the keys, the wheel and clicks leave the options alone and
    /// an option taking the selection leaves the highlight where it was; hover still moves it. Escape, Leave and Back
    /// still act, and a line without options still goes on.</para>
    /// <para><b>Clicks.</b> A left click on the Stage goes on from a line that can (<see cref="CanAdvanceNow"/>). So that
    /// clicks reach the Stage, every Graphic of the template that is not on or under a Selectable or a ScrollRect has
    /// raycastTarget off, set once as the template first finds it.</para>
    /// <para><b>The selection.</b> When the dialogue ends or the template is destroyed, the object that was selected as
    /// the dialogue started is selected again, if it is still active and the selection is now one of the template's own
    /// objects or nothing. A selection the game made during the dialogue stays.</para>
    /// <para><b>Linear projects.</b> In a Linear project the template converts each translucent fill once in Awake with
    /// <see cref="StoryFlowTemplateColor.LinearMatch"/>, so it looks as it does in StoryFlow Editor.</para>
    /// </remarks>
    public abstract class StoryFlowTemplateUI : StoryFlowDialogueUI
    {
        [Tooltip("Shows and hides the whole template. Left empty, the CanvasGroup on the template's root, added when missing.")]
        public CanvasGroup frame;

        [Tooltip("The button that ends the dialogue, never selected.")]
        public Button leaveButton;

        [Tooltip("Seconds the template stays clear when a dialogue starts, before it fades in.")]
        public float fadeInDelay = 0.22f;

        [Tooltip("Seconds the template takes to fade in when a dialogue starts.")]
        public float fadeInDuration = 0.22f;

        [Tooltip("Seconds each new or restored line takes to fade in.")]
        public float lineFade = 0.12f;

        [Tooltip("Seconds the options take to fade in with a new or restored line.")]
        public float optionsFade = 0.18f;

        [Tooltip("How the template's fade in eases, from 0 to 1 over its duration.")]
        public AnimationCurve frameCurve = AnimationCurve.Linear(0f, 0f, 1f, 1f);

        [Tooltip("How a line's fade in eases, from 0 to 1 over its duration.")]
        public AnimationCurve lineCurve = new AnimationCurve(new Keyframe(0f, 0f, 0f, 2f), new Keyframe(1f, 1f, 0f, 0f));

        [Tooltip("How the options' fade in eases, from 0 to 1 over its duration.")]
        public AnimationCurve optionsCurve = new AnimationCurve(new Keyframe(0f, 0f, 0f, 1.52f), new Keyframe(1f, 1f, 0f, 0f));

        private sealed class FadeEntry
        {
            public CanvasGroup Group;
            public float From;
            public float To;
            public float Duration;
            public float Delay;
            public float Start;
            public AnimationCurve Curve;
        }

        private readonly List<FadeEntry> fades = new List<FadeEntry>();
        private readonly HashSet<Button> boundRows = new HashSet<Button>();
        private readonly List<Graphic> graphicsFound = new List<Graphic>();
        private readonly HashSet<Graphic> graphicsPassed = new HashSet<Graphic>();
        private StoryFlowTemplateStage stage;
        private CanvasGroup lineGroup;
        private CanvasGroup optionsGroup;
        private CanvasGroup backGroup;
        private Button backGroupOwner;
        // The line on screen and the component's entry serial when it was shown: null before the first line.
        private StoryFlowDialogueState shown;
        private ulong? shownSerial;
        private int highlight = -1;
        private StoryFlowHighlightSource highlightSource;
        private bool showing;
        private bool restoring;
        private bool selectionPending;
        private bool selectionToTake;
        private bool logDirty;
        private bool rowsReported;
        // The options of the line on screen wait for its reveal, and show at once when it ends rather than fade in.
        private bool optionsHeld;
        private bool optionsKeptUp;
        // Whether the line on screen shows options.
        private bool shownHasOptions;
        // The option the pointer entered or first moved over since the line showed.
        private Selectable pointerRow;
        private StoryFlowComponent logComponent;
        private Action logHandler;
        private GameObject selectionBefore;
        private bool givesSelectionBack;

        // =====================================================================
        // Hooks
        // =====================================================================

        /// <summary>
        /// Shows <paramref name="state"/>. <paramref name="how"/> is New for a line entered anew, Update for the line on
        /// screen drawn again and Restored for a line Back brought back. After a new or restored line the base fades the
        /// Line and the options in; after an update it selects the highlighted option again. A template that lists the
        /// options as buttons makes them with <see cref="ShowRows"/>.
        /// </summary>
        protected abstract void ShowState(StoryFlowDialogueState state, StoryFlowTemplateShow how);

        /// <summary>
        /// The controls of the options on screen, one per option <see cref="ButtonOptions"/> gives, in its order. The
        /// base links them for Up and Down, gives them the highlight and makes a Button choose its option.
        /// </summary>
        protected abstract IReadOnlyList<Selectable> OptionControls { get; }

        /// <summary>The highlight moved to the option at <paramref name="index"/>, -1 for none. Called again after an update.</summary>
        protected virtual void OnHighlightChanged(int index) { }

        /// <summary>
        /// The dialogue log changed: called in LateUpdate of a frame in which it changed and after the template takes up a
        /// component. Read the component's DialogueLog and redraw; never choose, advance, go back or leave from here.
        /// </summary>
        protected virtual void OnLogChanged() { }

        /// <summary>Whether the pointer is over a part the mouse wheel scrolls, which then leaves the highlight alone.</summary>
        protected virtual bool PointerOverScrollable() => false;

        /// <summary>Whether motion of the template's own runs, such as a typewriter: <see cref="IsSettled"/> waits for it.</summary>
        protected virtual bool Busy => false;

        /// <summary>
        /// Whether the line on screen is still revealing itself, such as while a typewriter types it. Read after
        /// <see cref="ShowState"/>: a new line's options, and options an Update brings in, then wait, hidden and taking
        /// no input, for <see cref="RevealOptions"/>.
        /// </summary>
        protected virtual bool Revealing => false;

        /// <summary>
        /// Completes the line's reveal at once, calling <see cref="RevealOptions"/>: a Stage click, Space, Enter or any
        /// other go on does this while <see cref="Revealing"/>, in place of going on.
        /// </summary>
        protected virtual void CompleteReveal() { }

        /// <summary>
        /// Whether the options of the line just shown take the place of the last line's at full strength, with no fade,
        /// when the last line's options were shown. Read after <see cref="ShowState"/> for a new or restored line.
        /// </summary>
        protected virtual bool KeepsOptionsUp => false;

        // =====================================================================
        // Public
        // =====================================================================

        /// <summary>
        /// Whether nothing is left to happen: no fade runs, the template's own motion is over (<see cref="Busy"/>), no log
        /// redraw or selection waits for the end of the frame and Back shows as it should.
        /// </summary>
        public bool IsSettled => fades.Count == 0 && !Busy && !logDirty && !selectionPending && BackMatches();

        /// <summary>
        /// Answers <paramref name="key"/> as the template answers the keyboard, as if it went down this frame, and gives
        /// whether it acted. Escape leaves and Space completes a line's reveal or goes on from a line that can; while the
        /// options take input, 1 to 9 choose a shown option, Up and Down move the highlight and Enter or F choose the
        /// highlighted option. Enter with no option highlighted, or while the options take no input, does what Space does.
        /// </summary>
        public bool PressKey(StoryFlowTemplateKey key)
        {
            StoryFlowTemplateInput.Note(key);
            if (!Active) return false;
            if (key == StoryFlowTemplateKey.Escape)
            {
                Leave();
                return true;
            }
            // Enter chooses the highlighted option; with none, or while the options take no input, it is Space.
            bool enterChooses = key == StoryFlowTemplateKey.Enter && highlight >= 0 && OptionsAcceptInput;
            if (key == StoryFlowTemplateKey.Space || (key == StoryFlowTemplateKey.Enter && !enterChooses))
            {
                if (Revealing)
                {
                    CompleteReveal();
                    return true;
                }
                if (!CanAdvanceNow()) return false;
                Advance();
                return true;
            }
            if (!OptionsAcceptInput) return false;
            switch (key)
            {
                case StoryFlowTemplateKey.Up: return MoveHighlight(-1);
                case StoryFlowTemplateKey.Down: return MoveHighlight(1);
                case StoryFlowTemplateKey.Enter:
                case StoryFlowTemplateKey.F:
                    if (highlight < 0) return false;
                    Choose(highlight);
                    return true;
                default:
                    int index = key - StoryFlowTemplateKey.Digit1;
                    var rows = OptionControls;
                    if (shown == null || index < 0 || index >= ButtonOptions(shown).Count || rows == null || index >= rows.Count) return false;
                    Choose(index);
                    return true;
            }
        }

        /// <summary>
        /// Turns the mouse wheel by <paramref name="delta"/>: above 0, away from the player, moves the highlight up and
        /// below 0 down, unless the pointer is over a part that scrolls or the options don't take input.
        /// </summary>
        public void Scroll(float delta)
        {
            if (delta == 0f || !Active || PointerOverScrollable() || !OptionsAcceptInput) return;
            MoveHighlight(delta > 0f ? -1 : 1);
        }

        // =====================================================================
        // Unity
        // =====================================================================

        protected virtual void Awake()
        {
            if (frame == null) frame = GetComponent<CanvasGroup>();
            if (frame == null) frame = gameObject.AddComponent<CanvasGroup>();
            stage = GetComponentInChildren<StoryFlowTemplateStage>(true);
            if (stage != null)
            {
                // The raycaster reads a Graphic's CanvasRenderer, which a Stage saved without one gets here.
                if (stage.GetComponent<CanvasRenderer>() == null) stage.gameObject.AddComponent<CanvasRenderer>();
                var rect = stage.rectTransform;
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = Vector2.zero;
                rect.offsetMax = Vector2.zero;
            }
            lineGroup = GroupOf(FindPart("Line"));
            var options = FindPart("Options");
            optionsGroup = GroupOf(options != null ? options : FindPart("Wheel"));
            NeverSelected(backButton);
            NeverSelected(leaveButton);
            if (leaveButton != null) leaveButton.onClick.AddListener(Leave);
            if (QualitySettings.activeColorSpace == ColorSpace.Linear) MatchLinearFills();
            LetClicksThrough();
            Hide();
        }

        protected virtual void Update()
        {
            AdvanceFades();
            if (!Active || StoryFlowTemplateInput.CommandModifierHeld()) return;
            // A game's text field with the focus keeps the keys the player types into it.
            if (!StoryFlowTemplateInput.TextFieldFocused())
                for (var key = StoryFlowTemplateKey.Digit1; key <= StoryFlowTemplateKey.Escape; key++)
                    if (StoryFlowTemplateInput.KeyDown(key)) PressKey(key);
            float delta = StoryFlowTemplateInput.ScrollDelta();
            if (delta != 0f) Scroll(delta);
        }

        protected virtual void LateUpdate()
        {
            TrackLog();
            if (logDirty)
            {
                logDirty = false;
                if (Acts)
                {
                    OnLogChanged();
                    LetClicksThrough();
                }
            }
            UpdateBack();
            ReconcileSelection();
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            if (!ReferenceEquals(logComponent, null)) logComponent.OnDialogueLogChanged -= logHandler;
            logComponent = null;
            logHandler = null;
            if (leaveButton != null) leaveButton.onClick.RemoveListener(Leave);
            GiveSelectionBack();
        }

        // =====================================================================
        // The component
        // =====================================================================

        public override void OnDialogueStarted()
        {
            base.OnDialogueStarted();
            TrackLog();
            if (!Acts) return;
            StoryFlowTemplateInput.EnsureEventSystem();
            RememberSelection();
            shown = null;
            shownSerial = null;
            Highlight(-1, StoryFlowHighlightSource.Keys);
            TakeSelection();
            if (frame == null) return;
            frame.interactable = true;
            frame.blocksRaycasts = true;
            frame.alpha = 0f;
            Fade(frame, 1f, fadeInDuration, frameCurve, fadeInDelay);
        }

        public override void HandleDialogueUpdated(StoryFlowDialogueState state)
        {
            base.HandleDialogueUpdated(state);
            TrackLog();
            if (!Acts || state == null) return;
            var how = restoring ? StoryFlowTemplateShow.Restored
                : shownSerial == storyFlowComponent.DialogueEntrySerial ? StoryFlowTemplateShow.Update
                : StoryFlowTemplateShow.New;
            Present(state, how);
        }

        public override void HandleDialogueRestored(StoryFlowDialogueState state)
        {
            restoring = true;
            try
            {
                base.HandleDialogueRestored(state);
            }
            finally
            {
                restoring = false;
            }
        }

        public override void OnDialogueEnded()
        {
            base.OnDialogueEnded();
            TrackLog();
            // A handler that ran before this one may have started the next dialogue already.
            if (!Acts || IsDialogueActive()) return;
            Highlight(-1, StoryFlowHighlightSource.Keys);
            SelectHighlight();
            EndAnimations();
            ReleaseOptions();
            Hide();
            GiveSelectionBack();
        }

        private bool Acts => storyFlowComponent != null;

        private bool Active => Acts && storyFlowComponent.IsDialogueActive();

        // Follows the log of the component the template has now, and takes up a new one as nothing shown yet.
        private void TrackLog()
        {
            if (ReferenceEquals(logComponent, storyFlowComponent)) return;
            if (!ReferenceEquals(logComponent, null)) logComponent.OnDialogueLogChanged -= logHandler;
            logComponent = storyFlowComponent;
            logHandler = null;
            shown = null;
            shownSerial = null;
            logDirty = true;
            if (ReferenceEquals(logComponent, null)) return;
            var component = logComponent;
            logHandler = () =>
            {
                if (ReferenceEquals(component, storyFlowComponent)) logDirty = true;
            };
            component.OnDialogueLogChanged += logHandler;
        }

        private void Present(StoryFlowDialogueState state, StoryFlowTemplateShow how)
        {
            // The last line's options were up: shown, not waiting for its reveal.
            bool optionsWereUp = shown != null && shownHasOptions && !optionsHeld;
            shown = state;
            shownHasOptions = ButtonOptions(state).Count > 0;
            shownSerial = storyFlowComponent.DialogueEntrySerial;
            bool fresh = how != StoryFlowTemplateShow.Update;
            if (fresh)
            {
                Highlight(-1, StoryFlowHighlightSource.Keys);
                // An option under the still pointer now stands for another: it waits for the pointer's first motion.
                pointerRow = null;
            }
            showing = true;
            try
            {
                ShowState(state, how);
            }
            finally
            {
                showing = false;
            }
            BindOptions();
            LetClicksThrough();
            if (!fresh)
            {
                // Options an Update brings in while the line reveals itself wait for the reveal too.
                if (Revealing && shownHasOptions) HoldOptions(optionsHeld && optionsKeptUp);
                Rehighlight();
                return;
            }
            FadeIn(lineGroup, lineFade, lineCurve);
            ReleaseOptions();
            bool keptUp = optionsWereUp && KeepsOptionsUp;
            if (!shownHasOptions) FinishFade(optionsGroup);
            else if (Revealing) HoldOptions(keptUp);
            else if (keptUp) ShowOptionsNow();
            else FadeIn(optionsGroup, optionsFade, optionsCurve);
        }

        // =====================================================================
        // Helpers
        // =====================================================================

        /// <summary>
        /// Chooses the option at <paramref name="index"/> among the shown options of the line on screen. Does nothing past
        /// them or while the options don't take input.
        /// </summary>
        protected void Choose(int index)
        {
            if (!Active || !OptionsAcceptInput || shown == null) return;
            var options = ButtonOptions(shown);
            if (index >= 0 && index < options.Count) SelectOption(options[index].Id);
        }

        /// <summary>
        /// Goes on from the line on screen when it can (<see cref="CanAdvanceNow"/>). While the line reveals itself it
        /// completes the reveal instead.
        /// </summary>
        protected internal void Advance()
        {
            if (Revealing) CompleteReveal();
            else if (CanAdvanceNow()) AdvanceDialogue();
        }

        // The input module's navigation on the Stage, which holds the selection while no option is highlighted: up
        // highlights the last option and down the first, as the Up and Down keys do, and those keys the template has
        // answered itself.
        internal void NavigateFromStage(MoveDirection direction)
        {
            if (!Active || !OptionsAcceptInput || StoryFlowTemplateInput.MoveKeyDown()) return;
            if (direction == MoveDirection.Up) MoveHighlight(-1);
            else if (direction == MoveDirection.Down) MoveHighlight(1);
        }

        // The input module's submit on the Stage: it chooses the highlighted option, else goes on from the line. Space
        // and Enter the template has answered itself.
        internal void SubmitFromStage()
        {
            if (!Active || StoryFlowTemplateInput.SubmitKeyDown()) return;
            if (highlight >= 0 && OptionsAcceptInput) Choose(highlight);
            else Advance();
        }

        /// <summary>
        /// The line's reveal is over: the options it held back fade in over <see cref="optionsFade"/>, or show at once
        /// when they take the place of options that were up (<see cref="KeepsOptionsUp"/>). Does nothing when no
        /// options wait.
        /// </summary>
        protected void RevealOptions()
        {
            if (!optionsHeld) return;
            optionsHeld = false;
            optionsGroup.blocksRaycasts = true;
            if (optionsKeptUp) ShowOptionsNow();
            else FadeIn(optionsGroup, optionsFade, optionsCurve);
            optionsKeptUp = false;
        }

        /// <summary>Ends the dialogue.</summary>
        protected void Leave()
        {
            if (Acts) storyFlowComponent.StopDialogue();
        }

        /// <summary>Goes back a line when there is one to go back to.</summary>
        protected void Back()
        {
            if (Acts && storyFlowComponent.CanGoBack()) storyFlowComponent.GoBack();
        }

        /// <summary>
        /// Whether the line on screen goes on now: it shows no options, it can advance and its voice need not play to the
        /// end first.
        /// </summary>
        protected bool CanAdvanceNow()
        {
            return Active && shown != null && ButtonOptions(shown).Count == 0 && shown.CanAdvance &&
                   !(shown.AudioAdvanceOnEnd && !shown.AudioAllowSkip);
        }

        /// <summary>
        /// Whether the options take input: they don't wait for the line's reveal and neither the template nor they are
        /// fading in.
        /// </summary>
        protected internal bool OptionsAcceptInput => !optionsHeld && !IsFading(frame) && !IsFading(optionsGroup);

        /// <summary>
        /// Highlights the option at <paramref name="index"/>, -1 or an index past the options for none, selecting its
        /// control. A highlight <see cref="StoryFlowHighlightSource.Hover"/> gave goes when the pointer leaves it.
        /// </summary>
        protected void Highlight(int index, StoryFlowHighlightSource source)
        {
            var rows = OptionControls;
            if (index < 0 || rows == null || index >= rows.Count) index = -1;
            highlightSource = source;
            if (index == highlight) return;
            highlight = index;
            SelectHighlight();
            OnHighlightChanged(index);
        }

        /// <summary>
        /// Fades <paramref name="group"/>'s alpha to <paramref name="to"/> over <paramref name="duration"/> seconds after
        /// <paramref name="delay"/>, eased by <paramref name="curve"/> (linear when null), on unscaled time, in place of
        /// any fade of it running. With no duration and no delay it sets the alpha at once.
        /// </summary>
        protected void Fade(CanvasGroup group, float to, float duration, AnimationCurve curve, float delay = 0f)
        {
            if (group == null) return;
            StopFade(group);
            if (duration <= 0f && delay <= 0f)
            {
                group.alpha = to;
                return;
            }
            fades.Add(new FadeEntry
            {
                Group = group, From = group.alpha, To = to, Duration = Mathf.Max(0f, duration), Delay = Mathf.Max(0f, delay),
                Start = Time.unscaledTime, Curve = curve,
            });
        }

        /// <summary>The options of <paramref name="state"/> a template draws: those whose InputType is empty or "button".</summary>
        protected static IReadOnlyList<StoryFlowOption> ButtonOptions(StoryFlowDialogueState state)
        {
            var options = state?.Options;
            if (options == null || options.Count == 0) return Array.Empty<StoryFlowOption>();
            bool all = true;
            foreach (var option in options)
            {
                if (IsButton(option)) continue;
                all = false;
                break;
            }
            if (all) return options;
            var buttons = new List<StoryFlowOption>(options.Count);
            foreach (var option in options)
                if (IsButton(option)) buttons.Add(option);
            return buttons;
        }

        private static bool IsButton(StoryFlowOption option) =>
            option != null && (string.IsNullOrEmpty(option.InputType) || option.InputType == "button");

        /// <summary>
        /// Shows one option row per text in <paramref name="texts"/>, each its text, or what <paramref name="format"/>
        /// makes of its index and text, drawn as written. The rows are copies of the hidden
        /// <see cref="StoryFlowTemplateOptionButton"/> named OptionTemplate under <paramref name="container"/>, named
        /// Option1, Option2 and so on after it. A row is kept from line to line and never destroyed; rows past the texts
        /// are hidden. Without the OptionTemplate or its label it shows none and logs one error.
        /// </summary>
        protected IReadOnlyList<StoryFlowTemplateOptionButton> ShowRows(Transform container, IReadOnlyList<string> texts,
            Func<int, string, string> format = null)
        {
            var model = container != null ? container.Find("OptionTemplate") : null;
            var template = model != null ? model.GetComponent<StoryFlowTemplateOptionButton>() : null;
            if (template == null || template.label == null)
            {
                if (!rowsReported)
                {
                    rowsReported = true;
                    string where = container != null ? container.name : "its options";
                    Debug.LogError($"[StoryFlow] The dialogue template '{name}' has no hidden OptionTemplate under {where} holding a " +
                                   "StoryFlowTemplateOptionButton whose label is its Text, which its option rows copy, so it shows no options.");
                }
                return Array.Empty<StoryFlowTemplateOptionButton>();
            }
            if (model.gameObject.activeSelf) model.gameObject.SetActive(false);
            int count = texts != null ? texts.Count : 0;
            var rows = new List<StoryFlowTemplateOptionButton>(count);
            var previous = model;
            for (int i = 0; i < count; i++)
            {
                string rowName = "Option" + (i + 1);
                var place = container.Find(rowName);
                var row = place != null ? place.GetComponent<StoryFlowTemplateOptionButton>() : null;
                if (row == null)
                {
                    row = Instantiate(template, container);
                    row.name = rowName;
                }
                // Right after the row before it: a row placed before it moves past it, so it takes its index.
                int at = row.transform.GetSiblingIndex();
                int after = previous.GetSiblingIndex();
                if (at != after + 1) row.transform.SetSiblingIndex(at < after ? after : after + 1);
                previous = row.transform;
                // Shown first: a label that has never woken loads TextMeshPro's default settings over these as it wakes.
                row.gameObject.SetActive(true);
                if (row.label != null)
                {
                    row.label.richText = false;
                    row.label.parseCtrlCharacters = false;
                    row.label.text = format != null ? format(i, texts[i]) : texts[i];
                }
                rows.Add(row);
            }
            for (int i = count + 1; ; i++)
            {
                var extra = container.Find("Option" + i);
                if (extra == null) break;
                extra.gameObject.SetActive(false);
            }
            return rows;
        }

        /// <summary>
        /// Converts each translucent Image colour and Selectable colour of the template for a Linear project, over its
        /// backdrop (<see cref="BackdropOf"/>). Called once in Awake in a Linear project; a template with fills of its own
        /// overrides it, calling base.
        /// </summary>
        protected virtual void MatchLinearFills()
        {
            foreach (var image in GetComponentsInChildren<Image>(true))
                image.color = StoryFlowTemplateColor.LinearMatch(image.color, BackdropOf(image.transform.parent));
            foreach (var selectable in GetComponentsInChildren<Selectable>(true))
            {
                var fill = selectable.targetGraphic != null ? selectable.targetGraphic.transform : selectable.transform;
                var backdrop = BackdropOf(fill.parent);
                var colors = selectable.colors;
                colors.normalColor = StoryFlowTemplateColor.LinearMatch(colors.normalColor, backdrop);
                colors.highlightedColor = StoryFlowTemplateColor.LinearMatch(colors.highlightedColor, backdrop);
                colors.pressedColor = StoryFlowTemplateColor.LinearMatch(colors.pressedColor, backdrop);
                colors.selectedColor = StoryFlowTemplateColor.LinearMatch(colors.selectedColor, backdrop);
                colors.disabledColor = StoryFlowTemplateColor.LinearMatch(colors.disabledColor, backdrop);
                selectable.colors = colors;
            }
        }

        /// <summary>
        /// The colour a fill at <paramref name="place"/> is drawn over: that of the nearest
        /// <see cref="StoryFlowTemplateBackdrop"/> on it or above it in the template, else black.
        /// </summary>
        protected Color BackdropOf(Transform place)
        {
            for (var at = place; at != null; at = at.parent)
            {
                var backdrop = at.GetComponent<StoryFlowTemplateBackdrop>();
                if (backdrop != null) return backdrop.color;
                if (at == transform) break;
            }
            return Color.black;
        }

        // =====================================================================
        // Options and the highlight
        // =====================================================================

        private void BindOptions()
        {
            var rows = OptionControls;
            if (rows == null) return;
            for (int i = 0; i < rows.Count; i++)
            {
                var row = rows[i];
                if (row == null) continue;
                var navigation = row.navigation;
                navigation.mode = Navigation.Mode.Explicit;
                navigation.selectOnUp = i > 0 ? rows[i - 1] : null;
                navigation.selectOnDown = i + 1 < rows.Count ? rows[i + 1] : null;
                navigation.selectOnLeft = null;
                navigation.selectOnRight = null;
                row.navigation = navigation;
                if (row is StoryFlowTemplateOptionButton option) option.Bind(this, i);
                if (row is Button button && boundRows.Add(button)) button.onClick.AddListener(() => Choose(RowIndex(button)));
            }
        }

        // The option's index among those on screen; -1 for a control that is none, while the template draws its options
        // or when no dialogue runs.
        private int RowIndex(Selectable row)
        {
            if (showing || !Active || row == null) return -1;
            var rows = OptionControls;
            if (rows == null) return -1;
            for (int i = 0; i < rows.Count; i++)
                if (rows[i] == row) return i;
            return -1;
        }

        private int RowIndexOf(GameObject selected) => selected != null ? RowIndex(selected.GetComponent<Selectable>()) : -1;

        // An option took the selection: a press, the input module's navigation or the game. While the options don't take
        // input the selection goes back to the highlighted option, or nowhere, at the end of the frame.
        internal void RowSelected(Selectable row)
        {
            int index = RowIndex(row);
            if (index < 0 || index == highlight) return;
            if (OptionsAcceptInput) Highlight(index, StoryFlowHighlightSource.Keys);
            else selectionPending = true;
        }

        // Entering an option highlights it, unless the option came under a still pointer: then its first motion does.
        internal void PointerEntered(Selectable row, bool moving)
        {
            if (moving) RowHovered(row);
        }

        internal void PointerMoved(Selectable row)
        {
            if (row != pointerRow) RowHovered(row);
        }

        internal void PointerLeft(Selectable row)
        {
            if (pointerRow == row) pointerRow = null;
            int index = RowIndex(row);
            if (index >= 0 && index == highlight && highlightSource == StoryFlowHighlightSource.Hover)
                Highlight(-1, StoryFlowHighlightSource.Hover);
        }

        private void RowHovered(Selectable row)
        {
            int index = RowIndex(row);
            if (index < 0) return;
            pointerRow = row;
            Highlight(index, StoryFlowHighlightSource.Hover);
        }

        private bool MoveHighlight(int step)
        {
            var rows = OptionControls;
            int count = rows != null ? rows.Count : 0;
            if (count == 0) return false;
            int index = highlight < 0 ? (step > 0 ? 0 : count - 1) : Mathf.Clamp(highlight + step, 0, count - 1);
            Highlight(index, StoryFlowHighlightSource.Keys);
            return true;
        }

        // After an update, which may have rebuilt the options: the highlighted option takes the selection again.
        private void Rehighlight()
        {
            var rows = OptionControls;
            if (highlight >= (rows != null ? rows.Count : 0)) Highlight(-1, highlightSource);
            else if (highlight >= 0)
            {
                SelectHighlight();
                OnHighlightChanged(highlight);
            }
        }

        private GameObject HighlightedRow()
        {
            var rows = OptionControls;
            if (highlight < 0 || rows == null || highlight >= rows.Count || rows[highlight] == null) return null;
            return rows[highlight].gameObject;
        }

        private bool IsOwn(GameObject selected) => selected != null && selected.transform.IsChildOf(transform);

        // What the selection should be with <paramref name="current"/> selected: the highlighted option; else a selection
        // the game made during the dialogue, which stays; else the Stage while the dialogue runs, so that the input
        // module's navigation and submit reach the template; else nothing of this template's.
        private GameObject Wanted(GameObject current)
        {
            var row = HighlightedRow();
            if (row != null) return row;
            if (current != null && !IsOwn(current)) return current;
            return Active && stage != null && stage.isActiveAndEnabled ? stage.gameObject : null;
        }

        // Selects the highlighted option, or the Stage or nothing in place of an option of this template.
        private void SelectHighlight()
        {
            var events = EventSystem.current;
            if (events == null) return;
            var current = events.currentSelectedGameObject;
            var target = Wanted(current);
            if (current == target) return;
            // The EventSystem refuses a selection made while it selects: the end of the frame makes it.
            if (events.alreadySelecting)
            {
                selectionPending = true;
                return;
            }
            events.SetSelectedGameObject(target);
        }

        // At the end of the frame: an option that took the selection takes the highlight, or gives the selection back to
        // the highlighted option while the options don't take input; a selection elsewhere takes the highlight away; and
        // with nothing highlighted and nothing of the game's selected, the Stage takes the selection.
        private void ReconcileSelection()
        {
            var events = EventSystem.current;
            if (events == null || events.alreadySelecting) return;
            if (selectionToTake)
            {
                selectionToTake = false;
                if (Active) TakeSelection();
            }
            var expected = HighlightedRow();
            var current = events.currentSelectedGameObject;
            if (expected != null && current == expected)
            {
                selectionPending = false;
                return;
            }
            int index = RowIndexOf(current);
            if (index >= 0 && OptionsAcceptInput) Highlight(index, StoryFlowHighlightSource.Keys);
            else if (index >= 0 || selectionPending) SelectHighlight();
            else if (expected != null) Highlight(-1, highlightSource);
            else if (current != Wanted(current)) SelectHighlight();
            selectionPending = false;
        }

        // =====================================================================
        // The selection the game had
        // =====================================================================

        private void RememberSelection()
        {
            var events = EventSystem.current;
            var current = events != null ? events.currentSelectedGameObject : null;
            var owner = current != null ? current.GetComponentInParent<StoryFlowTemplateUI>() : null;
            if (owner == this) return;
            if (owner != null)
            {
                // A template whose dialogue just ended still holds the selection: what it would give back is this one's
                // to give back.
                bool handedOn = owner.givesSelectionBack && !owner.Active;
                selectionBefore = handedOn ? owner.selectionBefore : null;
                givesSelectionBack = handedOn;
                if (handedOn)
                {
                    owner.selectionBefore = null;
                    owner.givesSelectionBack = false;
                }
                return;
            }
            selectionBefore = current;
            givesSelectionBack = current != null;
        }

        // At a dialogue's start a selection outside the template, the game's or that of a template whose dialogue ended,
        // goes: the template remembered it to give back at the end, and the Stage takes the selection.
        private void TakeSelection()
        {
            var events = EventSystem.current;
            var current = events != null ? events.currentSelectedGameObject : null;
            if (current == null || IsOwn(current)) return;
            var owner = current.GetComponentInParent<StoryFlowTemplateUI>();
            if (owner != null && owner.Active) return;
            if (events.alreadySelecting)
            {
                selectionPending = true;
                selectionToTake = true;
                return;
            }
            events.SetSelectedGameObject(null);
            SelectHighlight();
        }

        private void GiveSelectionBack()
        {
            if (!givesSelectionBack) return;
            var before = selectionBefore;
            givesSelectionBack = false;
            selectionBefore = null;
            var events = EventSystem.current;
            if (events == null || before == null || !before.activeInHierarchy || events.alreadySelecting) return;
            var current = events.currentSelectedGameObject;
            if (current == null || IsOwn(current)) events.SetSelectedGameObject(before);
        }

        // =====================================================================
        // Parts
        // =====================================================================

        private Transform FindPart(string partName)
        {
            var root = stage != null ? stage.transform : transform;
            foreach (var part in root.GetComponentsInChildren<Transform>(true))
                if (part.name == partName) return part;
            return null;
        }

        private static CanvasGroup GroupOf(Transform part)
        {
            if (part == null) return null;
            var group = part.GetComponent<CanvasGroup>();
            return group != null ? group : part.gameObject.AddComponent<CanvasGroup>();
        }

        private static void NeverSelected(Selectable button)
        {
            if (button == null) return;
            var navigation = button.navigation;
            navigation.mode = Navigation.Mode.None;
            button.navigation = navigation;
        }

        // Each Graphic is looked at once, the first pass that finds it: a long log adds an entry or two a line, and
        // looking again at every entry on every line took milliseconds.
        private void LetClicksThrough()
        {
            GetComponentsInChildren(true, graphicsFound);
            foreach (var graphic in graphicsFound)
                if (graphicsPassed.Add(graphic) && !(graphic is StoryFlowTemplateStage) && !TakesClicks(graphic.transform))
                    graphic.raycastTarget = false;
            graphicsFound.Clear();
        }

        private bool TakesClicks(Transform part)
        {
            for (var at = part; at != null; at = at.parent)
            {
                if (at.GetComponent<Selectable>() != null || at.GetComponent<ScrollRect>() != null) return true;
                if (at == transform) break;
            }
            return false;
        }

        // Back keeps its space while hidden: its CanvasGroup goes clear and lets clicks through.
        private void UpdateBack()
        {
            if (backButton == null) return;
            if (backGroupOwner != backButton || backGroup == null)
            {
                backGroupOwner = backButton;
                backGroup = backButton.GetComponent<CanvasGroup>();
                if (backGroup == null) backGroup = backButton.gameObject.AddComponent<CanvasGroup>();
            }
            bool showBack = backButton.interactable;
            backGroup.alpha = showBack ? 1f : 0f;
            backGroup.blocksRaycasts = showBack;
        }

        private bool BackMatches()
        {
            if (backButton == null) return true;
            if (backGroupOwner != backButton || backGroup == null) return false;
            bool showBack = backButton.interactable;
            return backGroup.alpha == (showBack ? 1f : 0f) && backGroup.blocksRaycasts == showBack;
        }

        private void Hide()
        {
            if (frame == null) return;
            StopFade(frame);
            frame.alpha = 0f;
            frame.blocksRaycasts = false;
            frame.interactable = false;
        }

        // =====================================================================
        // Fades
        // =====================================================================

        private void AdvanceFades()
        {
            float now = Time.unscaledTime;
            for (int i = fades.Count - 1; i >= 0; i--)
            {
                var fade = fades[i];
                if (fade.Group == null)
                {
                    fades.RemoveAt(i);
                    continue;
                }
                float elapsed = now - fade.Start - fade.Delay;
                if (elapsed < 0f) continue;
                float t = fade.Duration > 0f ? elapsed / fade.Duration : 1f;
                if (t >= 1f)
                {
                    fade.Group.alpha = fade.To;
                    fades.RemoveAt(i);
                    continue;
                }
                float eased = fade.Curve != null ? fade.Curve.Evaluate(t) : t;
                fade.Group.alpha = Mathf.LerpUnclamped(fade.From, fade.To, eased);
            }
        }

        private void FadeIn(CanvasGroup group, float duration, AnimationCurve curve)
        {
            if (group == null) return;
            group.alpha = 0f;
            Fade(group, 1f, duration, curve);
        }

        private bool IsFading(CanvasGroup group)
        {
            if (group == null) return false;
            for (int i = 0; i < fades.Count; i++)
                if (fades[i].Group == group) return true;
            return false;
        }

        private void StopFade(CanvasGroup group)
        {
            for (int i = fades.Count - 1; i >= 0; i--)
                if (fades[i].Group == group) fades.RemoveAt(i);
        }

        // Ends the group's fade where it was going.
        private void FinishFade(CanvasGroup group)
        {
            if (group == null) return;
            for (int i = fades.Count - 1; i >= 0; i--)
            {
                if (fades[i].Group != group) continue;
                group.alpha = fades[i].To;
                fades.RemoveAt(i);
            }
        }

        // The options wait for the line's reveal: clear, letting clicks through to the Stage. Kept up, they show at once
        // when it ends.
        private void HoldOptions(bool keptUp)
        {
            if (optionsGroup == null) return;
            StopFade(optionsGroup);
            optionsHeld = true;
            optionsKeptUp = keptUp;
            optionsGroup.alpha = 0f;
            optionsGroup.blocksRaycasts = false;
        }

        // Options held for a reveal are let go at rest, shown and taking clicks.
        private void ReleaseOptions()
        {
            if (!optionsHeld) return;
            optionsHeld = false;
            optionsKeptUp = false;
            optionsGroup.alpha = 1f;
            optionsGroup.blocksRaycasts = true;
        }

        // The options at full strength at once, with no fade.
        private void ShowOptionsNow()
        {
            if (optionsGroup == null) return;
            StopFade(optionsGroup);
            optionsGroup.alpha = 1f;
        }

        // Ends every fade where it was going.
        private void EndAnimations()
        {
            foreach (var fade in fades)
                if (fade.Group != null) fade.Group.alpha = fade.To;
            fades.Clear();
        }
    }
}
