using System;
using System.Collections;
using System.Collections.Generic;
using StoryFlow.Data;
using StoryFlow.Execution;
using StoryFlow.Execution.NodeHandlers;
using StoryFlow.UI;
using StoryFlow.Utilities;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.Events;

namespace StoryFlow
{
    /// <summary>
    /// Built-in UI style for the auto-created fallback dialogue UI.
    /// </summary>
    public enum BuiltInUIStyle
    {
        /// <summary>Default panel with character portrait inside the dialogue box.</summary>
        Default,
        /// <summary>Large character portrait anchored to bottom center of screen, separate from the dialogue panel.</summary>
        Portrait,
        /// <summary>No fallback UI is created. Use when handling dialogue rendering yourself via C# events on StoryFlowComponent.</summary>
        None,
        /// <summary>The Subtitles template from StoryFlow Editor's Library: a centred subtitle with the replies listed above it.</summary>
        Subtitles = 3,
        /// <summary>The Dialogue Wheel template from StoryFlow Editor's Library: replies on a ring near the bottom of the screen.</summary>
        DialogueWheel = 4,
        /// <summary>The Side Log template from StoryFlow Editor's Library: a side column that keeps the whole conversation.</summary>
        SideLog = 5,
        /// <summary>The Visual Novel template from StoryFlow Editor's Library: a large portrait over a text box, with the scene behind.</summary>
        VisualNovel = 6,
    }

    /// <summary>
    /// Main per-actor runtime component for StoryFlow dialogue execution.
    /// Attach to any GameObject that needs to run dialogue scripts.
    /// Communicates with StoryFlowManager for shared state (global variables, characters).
    /// </summary>
    [AddComponentMenu("StoryFlow/StoryFlow Component")]
    [DisallowMultipleComponent]
    public partial class StoryFlowComponent : MonoBehaviour
    {
        // =====================================================================
        // Inspector Fields
        // =====================================================================

        [Tooltip("The script to run when StartDialogue() is called. If not set, uses the project's startup script.")]
        public StoryFlowScriptAsset Script;

        /// <summary>
        /// PRE-LOCALIZATION ONLY. It is the prefix into an artifact strings block that carries
        /// more than one language, and it is still honored for a project exported before
        /// localization existed. Once a project ships a localization.json the language is the
        /// PLAYER'S and game-wide: StoryFlowManager.SetLanguage owns it and this field is
        /// ignored. See <see cref="ActiveLanguageCode"/>.
        /// </summary>
        [Tooltip("Language code for localized string lookup (e.g. \"en\", \"fr\", \"ja\"). Ignored once the project ships a localization.json - StoryFlowManager.SetLanguage owns the language then.")]
        public string LanguageCode = "en";

        [Header("UI")]
        [Tooltip("Optional dialogue UI handler. Receives dialogue state updates for rendering. When not assigned, a built-in UI is auto-created based on the selected UI Style (or skipped entirely when UIStyle is set to None).")]
        public StoryFlowDialogueUI DialogueUI;

        [Tooltip("Built-in UI style used when no DialogueUI is assigned. Default shows the character portrait inside the dialogue panel. Portrait shows a large character image anchored to the bottom center of the screen. None disables the fallback so you can handle rendering yourself via C# events. Subtitles, Dialogue Wheel, Side Log and Visual Novel create the matching dialogue template from StoryFlow Editor's Library.")]
        public BuiltInUIStyle UIStyle = BuiltInUIStyle.Default;

        [Header("Debugging")]
        [Tooltip("Enable execution trace logging ([SF-TRACE] prefix) for cross-runtime comparison.")]
        public bool TraceEnabled = true;

        [Header("Audio")]
        [Tooltip("When true, stops any playing dialogue audio when the dialogue session ends.")]
        public bool StopAudioOnDialogueEnd = true;

        [Tooltip("Audio mixer group for dialogue audio playback.")]
        public AudioMixerGroup DialogueAudioMixerGroup;

        [Range(0f, 2f)]
        [Tooltip("Volume multiplier applied to dialogue audio playback.")]
        public float DialogueVolumeMultiplier = 1f;

        // =====================================================================
        // C# Events
        // =====================================================================

        /// <summary>Fired when a dialogue session starts.</summary>
        public event Action OnDialogueStarted;

        /// <summary>Fired when the dialogue state is updated (new node reached, text changed, etc.).</summary>
        public event Action<StoryFlowDialogueState> OnDialogueUpdated;

        /// <summary>
        /// Identifies a fresh dialogue entry, including revisits and entries in a called script.
        /// Re-renders keep the same value. This belongs to the component lifetime, not saved dialogue state.
        /// </summary>
        public ulong DialogueEntrySerial { get; internal set; }

        /// <summary>
        /// Fired once per tag when a tagged dialogue node is freshly entered, in authored (array) order.
        /// Parameter: the raw tag string. Fires only on a new dialogue node — re-rendering the same
        /// current line (variable-change refresh, input change, Set* fallthrough) never re-fires;
        /// revisiting the node later fires again. Untagged dialogue fires nothing.
        /// </summary>
        public event Action<string> OnDialogueTagReached;

        /// <summary>Fired when the dialogue session ends.</summary>
        public event Action OnDialogueEnded;

        /// <summary>Fired when a variable value changes during execution. Parameters: the variable, isGlobal flag.</summary>
        public event Action<StoryFlowVariable, bool> OnVariableChanged;

        /// <summary>
        /// Fired when a character variable changes during execution. Parameters: characterPath, variableName, value.
        /// Fires for the built-in "Name" and "Image" fields as well as custom character variables, so non-speaker
        /// UIs can react to SetCharacterVar mutations without inspecting the dialogue state.
        /// </summary>
        public event Action<string, string, StoryFlowVariant> OnCharacterVariableChanged;

        /// <summary>
        /// Fired when a SetCharacterVar node changes a character's built-in "Image" field.
        /// Parameters: characterPath, the resolved portrait Sprite (the new key's sprite, or the
        /// character's baked default; null only when the character has no resolvable image at all).
        /// Fires alongside <see cref="OnCharacterVariableChanged"/>, but carries the resolved Sprite
        /// directly so non-speaker UIs (background characters, portraits that change without
        /// dialogue) can update without a Dialogue node firing or a manual
        /// <see cref="GetCharacterPortrait"/> call.
        /// </summary>
        public event Action<string, Sprite> OnCharacterImageChanged;

        /// <summary>
        /// Fired when a synchronous run of nodes settles — the processing loop reaches a
        /// dialogue awaiting input, an End node, or a dead end. Because Set* nodes execute
        /// synchronously in a single batch, this marks the point where a whole sequence of
        /// variable/character changes has finished, letting listeners (save systems, debug
        /// overlays, character reactions) react once instead of per-change mid-sequence. Fires
        /// once per drain of the loop, which also includes public array/map setters that
        /// re-render the current dialogue.
        /// </summary>
        public event Action OnExecutionSettled;

        /// <summary>
        /// Fired when execution enters a new script via RunScript. Parameter: script path, the one the script has now
        /// even when the Run Script names a path it had before it moved, as OnScriptEnded names it.
        /// </summary>
        public event Action<string> OnScriptStarted;

        /// <summary>Fired when execution returns from a script via RunScript. Parameter: script path.</summary>
        public event Action<string> OnScriptEnded;

        /// <summary>Fired when an execution error occurs. Parameter: error message.</summary>
        public event Action<string> OnError;

        /// <summary>Fired when a SetBackgroundImage node sets a new background. Parameter: the sprite.</summary>
        public event Action<Sprite> OnBackgroundImageChanged;

        /// <summary>Fired when a PlayAudio node requests audio playback. Parameters: the clip, loop flag.</summary>
        public event Action<AudioClip, bool> OnAudioPlayRequested;

        // =====================================================================
        // UnityEvents (Inspector-assignable)
        // =====================================================================

        [Header("Events")]
        public UnityEvent OnDialogueStartedEvent;
        public UnityEvent<StoryFlowDialogueState> OnDialogueUpdatedEvent;

        [Tooltip("Fired once per tag when a tagged dialogue node is freshly entered, in authored order. Passes the raw tag string.")]
        public UnityEvent<string> OnDialogueTagReachedEvent;

        public UnityEvent OnDialogueEndedEvent;

        // =====================================================================
        // Internal State
        // =====================================================================

        private StoryFlowExecutionContext _context;
        private AudioSource _dialogueAudioSource;
        private ulong _dialogueAudioEntrySerial;
        private bool _isDialogueActive;
        private bool _waitingForAudioAdvance;
        private bool _audioAdvanceAllowSkip;
        private bool _isRefreshingDialogue;

        // Errors broadcast so far, so a walk can tell whether it stopped on one
        private int reportedErrors;

        /// <summary>
        /// The audio clip currently assigned to the dialogue audio source.
        /// Used to detect changes and avoid restarting the same clip on re-render
        /// (matches editor behavior where audio only changes when the reference changes).
        /// </summary>
        public AudioClip CurrentDialogueAudioClip { get; private set; }

        // =====================================================================
        // Unity Lifecycle
        // =====================================================================

        private void Update()
        {
            // Poll for audio finish (Unity AudioSource has no finished callback for non-looped clips)
            if (_waitingForAudioAdvance && _dialogueAudioSource != null && !_dialogueAudioSource.isPlaying)
            {
                _waitingForAudioAdvance = false;
                _audioAdvanceAllowSkip = false;
                AdvanceDialogue();
            }
        }

        // =====================================================================
        // Public Control Methods
        // =====================================================================

        /// <summary>
        /// Starts dialogue using the assigned Script asset, or the project's startup script
        /// if none is assigned. A Script whose asset was deleted since is reported as an
        /// error instead.
        /// </summary>
        public void StartDialogue()
        {
            // Use assigned script asset, or fall back to project's startup script
            var script = Script;
            if (script == null)
            {
                // A script asset assigned here and deleted since: the startup script in its place would play what
                // nobody chose
                string missing = GetMissingScriptError();
                if (missing != null)
                {
                    BroadcastError(missing);
                    return;
                }

                var project = GetProject();
                if (project == null)
                {
                    BroadcastError(NoProjectFoundMessage());
                    return;
                }

                script = project.StartupScript;

                if (script == null)
                {
                    BroadcastError("Cannot start dialogue: no script assigned and no startup script in project.");
                    return;
                }
            }

            StartDialogueInternal(script);
        }

        /// <summary>
        /// Starts dialogue using the specified script path. A path the script had before it
        /// moved or was renamed in StoryFlow Editor starts it too, with a warning
        /// (StoryFlowProjectAsset.GetScriptByPath).
        /// </summary>
        public void StartDialogue(string scriptPath)
        {
            if (string.IsNullOrEmpty(scriptPath))
            {
                BroadcastError("Cannot start dialogue: script path is null or empty.");
                return;
            }

            var project = GetProject();
            if (project == null)
            {
                BroadcastError(NoProjectFoundMessage());
                return;
            }

            var script = project.GetScriptByPath(scriptPath);
            if (script == null)
            {
                BroadcastError($"Cannot start dialogue: script not found at path \"{scriptPath}\".");
                return;
            }

            StartDialogueInternal(script);
        }

        /// <summary>
        /// Starts dialogue using a direct reference to a script asset.
        /// </summary>
        public void StartDialogue(StoryFlowScriptAsset script)
        {
            if (script == null)
            {
                BroadcastError("Cannot start dialogue: script asset is null.");
                return;
            }

            StartDialogueInternal(script);
        }

        private void StartDialogueInternal(StoryFlowScriptAsset script)
        {
            // Kept by a sync or Clean Up Leftovers though StoryFlow Editor no longer has its script here, deleted
            // there or now elsewhere, so its content is out of date. Refused before anything else, so a dialogue
            // already running goes on.
            if (script.RemovedFromStoryFlowEditor)
            {
                BroadcastError(RemovedScriptError(script));
                return;
            }

            var generation = ++dialogueLifecycleGeneration;
            // If a dialogue is already active, stop it first
            if (_isDialogueActive)
            {
                Debug.LogWarning("[StoryFlow] Starting new dialogue while one is already active. Stopping previous dialogue.");
                StopDialogue();
                if (dialogueLifecycleGeneration != generation + 1 || _isDialogueActive) return;
                generation = dialogueLifecycleGeneration;
            }

            var manager = StoryFlowManager.Instance;
            if (manager == null || !manager.HasProject())
            {
                BroadcastError(NoProjectFoundMessage());
                return;
            }

            // Reset audio tracking so the first dialogue node's audio always plays
            CurrentDialogueAudioClip = null;

            // Create and initialize the execution context
            _context = new StoryFlowExecutionContext();
            _context.Project = GetProject();
            _context.LanguageCode = LanguageCode;
            _context.TraceEnabled = TraceEnabled;
            _context.Initialize(
                script,
                manager.GlobalVariables,
                manager.RuntimeCharacters,
                manager.UsedOnceOnlyOptions,
                manager.GetDataAssetStore(),
                manager.CharacterIdBridge
            );

            _isDialogueActive = true;
            _context.IsExecuting = true;

            // The last dialogue's log stays readable until this one starts. The start publishes the change at its
            // end, whichever way it ends.
            Log.Clear();
            try
            {
                // Notify manager
                dialogueSessionManager = manager;
                manager.NotifyDialogueStarted();
                if (!IsCurrentDialogueSession(generation)) return;
                BeginRollback(manager);
                if (!IsCurrentDialogueSession(generation)) return;

                // Auto-create fallback UI if none assigned (unless explicitly disabled via UIStyle = None)
                if (DialogueUI == null && UIStyle != BuiltInUIStyle.None)
                {
                    CreateFallbackUI();
                }
                if (!IsCurrentDialogueSession(generation)) return;

                // Auto-initialize UI binding if not already bound
                if (DialogueUI != null && !DialogueUI.IsBoundTo(this))
                    DialogueUI.InitializeWithComponent(this);
                if (!IsCurrentDialogueSession(generation)) return;

                // Fire events (after UI is created and bound so it receives them)
                OnDialogueStarted?.Invoke();
                if (!IsCurrentDialogueSession(generation)) return;
                OnDialogueStartedEvent?.Invoke();
                if (!IsCurrentDialogueSession(generation)) return;

                NotifyScriptStarted(script.ScriptPath);
                if (!IsCurrentDialogueSession(generation)) return;

                // Begin execution from the start node
                var startNode = script.GetNode(script.StartNodeId ?? "0");
                if (startNode == null)
                {
                    BroadcastError($"Cannot start dialogue: start node \"{script.StartNodeId ?? "0"}\" not found in script \"{script.ScriptPath}\".");
                    StopDialogue();
                    return;
                }

                var errorsBefore = reportedErrors;
                ProcessNode(startNode);

                // The first walk stopped on an error before showing a line, so nothing can be shown. The dialogue ends
                // rather than staying active, where it would refuse every save load until the game stopped it.
                if (reportedErrors != errorsBefore && IsCurrentDialogueSession(generation) && !_context.IsWaitingForInput &&
                    _context.NextNode == null && string.IsNullOrEmpty(_context.CurrentDialogueState?.NodeId))
                    StopDialogue();
            }
            finally { PublishDialogueLog(); }
        }
        private bool IsCurrentDialogueSession(ulong generation) => _isDialogueActive && dialogueLifecycleGeneration == generation;

        /// <summary>
        /// Why a script asset marked removed from StoryFlow Editor does not start, naming what this component should
        /// hold instead: the script where it is now, for an older copy of one, else another or the script restored.
        /// </summary>
        private string RemovedScriptError(StoryFlowScriptAsset script)
        {
            string live = script.LiveScriptPath;
            if (string.IsNullOrEmpty(live))
            {
                return $"The script {script.ScriptPath} was deleted in StoryFlow Editor, but {HierarchyPath()} still " +
                       "uses it. Choose another script or restore it in StoryFlow Editor.";
            }
            string copyOf = string.IsNullOrEmpty(script.ScriptPath) || script.ScriptPath == live
                ? live
                : $"{script.ScriptPath}, now at {live}";
            return $"{HierarchyPath()} uses an older copy of the script {copyOf}. Choose that script instead.";
        }

        /// <summary>
        /// Selects a dialogue option by its ID, advancing execution along the option's edge.
        /// </summary>
        public void SelectOption(string optionId)
        {
            if (!_isDialogueActive)
            {
                Debug.LogWarning("[StoryFlow] SelectOption called but no dialogue is active.");
                return;
            }

            if (_context == null || !_context.IsWaitingForInput)
            {
                Debug.LogWarning("[StoryFlow] SelectOption called but dialogue is not waiting for input.");
                return;
            }

            if (string.IsNullOrEmpty(optionId))
            {
                Debug.LogWarning("[StoryFlow] SelectOption called with null or empty option ID.");
                return;
            }

            var inputGeneration = dialogueLifecycleGeneration;
            var inputEntry = DialogueEntrySerial;
            var inputContext = _context;
            var inputOwner = rollback;
            inputOwner?.BeforeLeave();
            if (!IsCurrentDialogueSession(inputGeneration) || DialogueEntrySerial != inputEntry ||
                !ReferenceEquals(_context, inputContext) || !ReferenceEquals(rollback, inputOwner) || !_context.IsWaitingForInput) return;

            // Check if this option is once-only and mark it
            if (_context.CurrentDialogueState?.Options != null)
            {
                foreach (var option in _context.CurrentDialogueState.Options)
                {
                    if (option.Id == optionId && option.IsOnceOnly)
                    {
                        var onceOnlyKey = _context.CurrentDialogueState.NodeId + "-" + optionId;
                        _context.MarkOnceOnlyUsed(onceOnlyKey);
                        break;
                    }
                }
            }

            _context.IsWaitingForInput = false;
            _context.ShouldPause = false;

            // Clear node runtime caches for fresh evaluation
            _context.ClearNodeRuntimeStates();

            // Find the next node from this option's edge
            var handle = StoryFlowHandles.SourceOption(_context.CurrentDialogueState.NodeId, optionId);
            _context.LastSourceHandle = handle;
            var edge = _context.CurrentScript?.FindEdgeBySourceHandle(handle);
            var targetNode = edge != null ? _context.CurrentScript.GetNode(edge.Target) : null;
            if (targetNode == null)
            {
                // Nothing to walk: the line stays up and is shown again at once, without a used once-only option, as
                // StoryFlow Editor does. Like the walk-ended fallthrough it is not entered again: no reply or new log
                // entry, no audio restart, no tags and the same entry serial, so Back stays where it was.
                var dialogueNode = _context.CurrentScript?.GetNode(_context.CurrentDialogueState.NodeId);
                if (dialogueNode == null)
                {
                    _context.IsWaitingForInput = true;
                    _context.ShouldPause = true;
                    return;
                }
                _context.EnteringDialogueViaEdge = false;
                ProcessNode(dialogueNode);
                return;
            }

            // The dialogue log takes the option's label as shown, then the wire takes the story off the line, whose
            // entry keeps what it showed
            Log.Reply(_context.CurrentDialogueState.Options?.Find(option => option.Id == optionId)?.Text);
            Log.Leave();

            if (targetNode.Type == Data.StoryFlowNodeType.Dialogue)
                _context.EnteringDialogueViaEdge = true;

            ProcessNode(targetNode);
        }

        /// <summary>
        /// Advances the dialogue when no options are present (simple continue/next).
        /// Only works if the current dialogue state has CanAdvance set to true.
        /// </summary>
        public void AdvanceDialogue()
        {
            if (!_isDialogueActive)
            {
                Debug.LogWarning("[StoryFlow] AdvanceDialogue called but no dialogue is active.");
                return;
            }

            if (_context == null || !_context.IsWaitingForInput)
            {
                Debug.LogWarning("[StoryFlow] AdvanceDialogue called but dialogue is not waiting for input.");
                return;
            }

            if (_context.CurrentDialogueState == null || !_context.CurrentDialogueState.CanAdvance)
            {
                Debug.LogWarning("[StoryFlow] AdvanceDialogue called but current dialogue cannot advance.");
                return;
            }

            // Audio advance-on-end: block manual advance if skip is not allowed
            if (_waitingForAudioAdvance && !_audioAdvanceAllowSkip)
                return;

            // Audio advance-on-end with skip: stop audio and proceed
            if (_waitingForAudioAdvance && _audioAdvanceAllowSkip)
            {
                StopDialogueAudio();
                _waitingForAudioAdvance = false;
                _audioAdvanceAllowSkip = false;
            }

            var inputGeneration = dialogueLifecycleGeneration;
            var inputEntry = DialogueEntrySerial;
            var inputContext = _context;
            var inputOwner = rollback;
            inputOwner?.BeforeLeave();
            if (!IsCurrentDialogueSession(inputGeneration) || DialogueEntrySerial != inputEntry ||
                !ReferenceEquals(_context, inputContext) || !ReferenceEquals(rollback, inputOwner) || !_context.IsWaitingForInput) return;
            _context.IsWaitingForInput = false;
            _context.ShouldPause = false;

            // Clear node runtime caches for fresh evaluation
            _context.ClearNodeRuntimeStates();

            // Find the next node from the default output edge
            var handle = StoryFlowHandles.Source(_context.CurrentDialogueState.NodeId, "");
            _context.LastSourceHandle = handle;
            var edge = _context.CurrentScript?.FindEdgeBySourceHandle(handle);
            var targetNode = edge != null ? _context.CurrentScript.GetNode(edge.Target) : null;
            if (targetNode == null)
            {
                // Nothing to walk: the line stays up and keeps taking input (HTML handleOptionClick)
                _context.IsWaitingForInput = true;
                _context.ShouldPause = true;
                return;
            }

            // The wire takes the story off the line: its dialogue log entry keeps what it showed
            Log.Leave();

            if (targetNode.Type == Data.StoryFlowNodeType.Dialogue)
                _context.EnteringDialogueViaEdge = true;

            ProcessNode(targetNode);
        }

        /// <summary>
        /// Immediately stops the current dialogue session and cleans up.
        /// </summary>
        public void StopDialogue()
        {
            var generation = ++dialogueLifecycleGeneration;
            mediaGeneration++;
            if (!_isDialogueActive)
                return;

            _waitingForAudioAdvance = false;
            _audioAdvanceAllowSkip = false;

            // Stop audio
            if (StopAudioOnDialogueEnd)
                StopDialogueAudio();

            _isDialogueActive = false;
            // The dialogue log stays readable after the end, until the next start clears it
            Log.Leave();

            if (_context != null)
            {
                _context.IsExecuting = false;
                _context.IsWaitingForInput = false;
                _context.ShouldPause = true;
            }

            // Notify manager
            EndRollback();
            if (dialogueLifecycleGeneration != generation) return;

            // Fire events
            OnDialogueEnded?.Invoke();
            if (dialogueLifecycleGeneration != generation) return;
            OnDialogueEndedEvent?.Invoke();
        }

        /// <summary>Pauses dialogue execution. Node processing will be blocked until resumed.</summary>
        public void PauseDialogue()
        {
            if (_context != null)
                _context.IsPaused = true;
        }

        /// <summary>Resumes dialogue execution after a pause.</summary>
        public void ResumeDialogue()
        {
            if (_context != null)
                _context.IsPaused = false;
        }

        /// <summary>
        /// Pauses node execution after the current node completes.
        /// The next node will be held until ResumeExecution() is called.
        /// </summary>
        public void PauseExecution()
        {
            if (_context != null)
                _context.ShouldPause = true;
        }

        /// <summary>
        /// Resumes execution from where it was paused.
        /// </summary>
        public void ResumeExecution()
        {
            if (_context == null || !_isDialogueActive) return;
            if (_context.NextNode != null)
            {
                _context.ShouldPause = false;
                ProcessNode(_context.NextNode);
            }
        }

        /// <summary>
        /// Pauses execution for the given duration, then resumes automatically.
        /// </summary>
        public Coroutine PauseExecutionFor(float seconds)
        {
            BlockRollback("hostDelay");
            PauseExecution();
            return StartCoroutine(ResumeAfterDelay(seconds));
        }

        private IEnumerator ResumeAfterDelay(float seconds)
        {
            var generation = mediaGeneration;
            yield return new WaitForSeconds(seconds);
            if (generation == mediaGeneration) ResumeExecution();
        }

        // =====================================================================
        // Input Option Handling
        // =====================================================================

        /// <summary>
        /// Called when a dialogue input option value changes (string overload).
        /// Wraps the string in a StoryFlowVariant and delegates to the typed overload.
        /// </summary>
        public void InputChanged(string optionId, string value)
        {
            InputChanged(optionId, StoryFlowVariant.String(value));
        }

        /// <summary>
        /// Called when a dialogue input option (string, integer, float, boolean, enum)
        /// has its value changed by the player. Stores the value on the current dialogue
        /// node, re-interpolates text, broadcasts the update, and optionally follows
        /// the option's "on change" edge.
        /// </summary>
        public void InputChanged(string optionId, StoryFlowVariant value)
        {
            if (!_isDialogueActive || _context == null)
            {
                Debug.LogWarning("[StoryFlow] InputChanged called but no dialogue is active.");
                return;
            }

            if (string.IsNullOrEmpty(optionId))
            {
                Debug.LogWarning("[StoryFlow] InputChanged called with null or empty option ID.");
                return;
            }

            if (_context.CurrentDialogueState == null)
                return;

            // Store the input value on the node's runtime state
            var nodeState = _context.GetNodeRuntimeState(_context.CurrentDialogueState.NodeId);
            nodeState.OutputValues[optionId] = value ?? new StoryFlowVariant();

            // Clear caches so downstream nodes re-evaluate with the new input
            _context.ClearNodeRuntimeStates();

            // Broadcast updated dialogue state (text may re-interpolate based on new value)
            BroadcastDialogueUpdate();

            // Check if there's an "on change" edge from this option
            var onChangeHandle = StoryFlowHandles.SourceOption(_context.CurrentDialogueState.NodeId, optionId);
            var onChangeEdge = _context.CurrentScript?.FindEdgeBySourceHandle(onChangeHandle);

            if (onChangeEdge != null)
            {
                // Execute the on-change flow without leaving the dialogue
                var targetNode = _context.CurrentScript?.GetNode(onChangeEdge.Target);
                if (targetNode != null)
                {
                    ProcessNode(targetNode);
                }
            }
        }

        // =====================================================================
        // State Accessors
        // =====================================================================

        /// <summary>Returns the current dialogue state, or null if no dialogue is active.</summary>
        public StoryFlowDialogueState GetCurrentDialogue()
        {
            return _context?.CurrentDialogueState;
        }

        /// <summary>Returns true if a dialogue session is currently active on this component.</summary>
        public bool IsDialogueActive()
        {
            return _isDialogueActive;
        }

        /// <summary>Returns true if the dialogue is currently waiting for player input.</summary>
        public bool IsWaitingForInput()
        {
            return _context?.IsWaitingForInput ?? false;
        }

        /// <summary>Returns true if the dialogue is currently paused.</summary>
        public bool IsPaused()
        {
            return _context?.IsPaused ?? false;
        }

        /// <summary>Returns the internal execution context. Use with care.</summary>
        internal StoryFlowExecutionContext GetContext()
        {
            return _context;
        }

        /// <summary>
        /// Returns the project asset from the StoryFlowManager singleton.
        /// </summary>
        public StoryFlowProjectAsset GetProject()
        {
            // Manager accessor retries discovery while no project is assigned
            return StoryFlowManager.Instance != null ? StoryFlowManager.Instance.GetProject() : null;
        }

        // =====================================================================
        // Variable Access (by display name)
        // =====================================================================

        /// <summary>
        /// Finds a variable by display name, falling back to the manager's global
        /// variables when no dialogue is active (context is null).
        /// </summary>
        private StoryFlowVariable FindVariableByName(string name, bool global)
        {
            // During dialogue, the context has everything wired up
            if (_context != null)
            {
                return global
                    ? _context.FindVariableByName(name, false, true)
                    : _context.FindVariableByName(name, true, true);
            }

            // Outside dialogue: local variables aren't available
            if (!global)
            {
                Debug.LogWarning($"[StoryFlow] Cannot access local variable \"{name}\" outside of active dialogue.");
                return null;
            }

            // Outside dialogue: scan manager's globals by display name
            var manager = StoryFlowManager.Instance;
            if (manager != null)
            {
                foreach (var kvp in manager.GlobalVariables)
                {
                    if (kvp.Value.Name == name)
                        return kvp.Value;
                }
            }

            Debug.LogWarning($"[StoryFlow] Global variable \"{name}\" not found.");
            return null;
        }

        /// <summary>
        /// Finds a runtime character by character file id or path, falling back to the
        /// manager when no dialogue is active. BOTH lanes run through the context's one
        /// resolution point (ResolveCharacterKeyIn), so this lane cannot drift from the
        /// in-dialogue one.
        /// </summary>
        private StoryFlowCharacterData FindCharacter(string charPath)
        {
            if (string.IsNullOrEmpty(charPath)) return null;

            // During dialogue, the context has characters wired up
            if (_context != null)
                return _context.FindCharacter(charPath);

            // Outside dialogue: the same resolution point over the manager's copies. The
            // null warn latch logs a degraded id on EVERY call (the DA access layer's
            // null-latch precedent) — there is no context out here to own the
            // once-per-run latch.
            var manager = StoryFlowManager.Instance;
            if (manager != null)
            {
                var recordKey = StoryFlowExecutionContext.ResolveCharacterKeyIn(
                    manager.CharacterIdBridge, manager.RuntimeCharacters, charPath, null, manager.Project);
                if (manager.RuntimeCharacters.TryGetValue(recordKey, out var character))
                    return character;
            }

            return null;
        }

        /// <summary>
        /// THE LANGUAGE every lookup on this component runs in (localization spec §9) — the
        /// manager's once the loaded project carries a sidecar, this component's LanguageCode
        /// otherwise. See StoryFlowExecutionContext.ActiveLanguageCodeFor.
        /// </summary>
        internal string ActiveLanguageCode()
        {
            return StoryFlowExecutionContext.ActiveLanguageCodeFor(ResolutionProject(), LanguageCode);
        }

        /// <summary>
        /// The manager owns the installed project. A retained dialogue context may belong to
        /// an outgoing project; its script table joins lookups only while the projects match.
        /// </summary>
        private StoryFlowProjectAsset ResolutionProject()
        {
            return GetProject() ?? _context?.Project;
        }

        /// <summary>
        /// Resolves a string table key to localized text in the component's active language.
        /// Works both during and outside of active dialogue.
        ///
        /// Runs the SAME ladder the execution context runs — one shared method, not a copy, so
        /// a string cannot resolve one way inside dialogue and another way outside it. During
        /// dialogue the current script's table joins the probe; outside there is no script, and
        /// that is the only difference between the two doors. THE LOOKUP RUNS ON THE AUTHORED
        /// TEMPLATE: any caller that interpolates does it on this result, never before it.
        /// </summary>
        private string ResolveString(string key)
        {
            if (string.IsNullOrEmpty(key)) return key;

            var project = ResolutionProject();
            var script = _context?.Project == project ? _context?.CurrentScript : null;
            return StoryFlowExecutionContext.LookUpLocalizedIn(
                project, script, key, ActiveLanguageCode()) ?? key;
        }

        /// <summary>Gets a boolean variable by its display name. When global is true, searches only global; otherwise searches local first then global.</summary>
        public bool GetBoolVariable(string name, bool global = false)
        {
            var v = FindVariableByName(name, global);
            return v?.Value.GetBool() ?? false;
        }

        /// <summary>Sets a boolean variable by its display name. When global is true, targets only global scope.</summary>
        public void SetBoolVariable(string name, bool value, bool global = false)
        {
            using var mutation = BeforeHostMutation();
            var v = FindVariableByName(name, global);
            if (v != null)
            {
                v.Value.SetBool(value);
                bool isGlobal = _context == null || _context.IsGlobal(v);
                BroadcastVariableChanged(v, isGlobal);
            }
            else
            {
                Debug.LogWarning($"[StoryFlow] SetBoolVariable: variable \"{name}\" not found.");
            }
        }

        /// <summary>Gets an integer variable by its display name. When global is true, searches only global; otherwise searches local first then global.</summary>
        public int GetIntVariable(string name, bool global = false)
        {
            var v = FindVariableByName(name, global);
            return v?.Value.GetInt() ?? 0;
        }

        /// <summary>Sets an integer variable by its display name. When global is true, targets only global scope.</summary>
        public void SetIntVariable(string name, int value, bool global = false)
        {
            using var mutation = BeforeHostMutation();
            var v = FindVariableByName(name, global);
            if (v != null)
            {
                v.Value.SetInt(value);
                bool isGlobal = _context == null || _context.IsGlobal(v);
                BroadcastVariableChanged(v, isGlobal);
            }
            else
            {
                Debug.LogWarning($"[StoryFlow] SetIntVariable: variable \"{name}\" not found.");
            }
        }

        /// <summary>Gets a float variable by its display name. When global is true, searches only global; otherwise searches local first then global.</summary>
        public float GetFloatVariable(string name, bool global = false)
        {
            var v = FindVariableByName(name, global);
            return v?.Value.GetFloat() ?? 0f;
        }

        /// <summary>Sets a float variable by its display name. When global is true, targets only global scope.</summary>
        public void SetFloatVariable(string name, float value, bool global = false)
        {
            using var mutation = BeforeHostMutation();
            var v = FindVariableByName(name, global);
            if (v != null)
            {
                v.Value.SetFloat(value);
                bool isGlobal = _context == null || _context.IsGlobal(v);
                BroadcastVariableChanged(v, isGlobal);
            }
            else
            {
                Debug.LogWarning($"[StoryFlow] SetFloatVariable: variable \"{name}\" not found.");
            }
        }

        /// <summary>Gets a string variable by its display name. When global is true, searches only global; otherwise searches local first then global.</summary>
        public string GetStringVariable(string name, bool global = false)
        {
            var v = FindVariableByName(name, global);
            var raw = v?.Value.GetString() ?? "";
            return ResolveString(raw);
        }

        /// <summary>Sets a string variable by its display name. When global is true, targets only global scope.</summary>
        public void SetStringVariable(string name, string value, bool global = false)
        {
            using var mutation = BeforeHostMutation();
            var v = FindVariableByName(name, global);
            if (v != null)
            {
                v.Value.SetString(value);
                bool isGlobal = _context == null || _context.IsGlobal(v);
                BroadcastVariableChanged(v, isGlobal);
            }
            else
            {
                Debug.LogWarning($"[StoryFlow] SetStringVariable: variable \"{name}\" not found.");
            }
        }

        /// <summary>Gets an enum variable by its display name. When global is true, searches only global; otherwise searches local first then global.</summary>
        public string GetEnumVariable(string name, bool global = false)
        {
            var v = FindVariableByName(name, global);
            return v?.Value.GetEnum() ?? "";
        }

        /// <summary>Sets an enum variable by its display name. When global is true, targets only global scope.</summary>
        public void SetEnumVariable(string name, string value, bool global = false)
        {
            using var mutation = BeforeHostMutation();
            var v = FindVariableByName(name, global);
            if (v != null)
            {
                v.Value.SetEnum(value);
                bool isGlobal = _context == null || _context.IsGlobal(v);
                BroadcastVariableChanged(v, isGlobal);
            }
            else
            {
                Debug.LogWarning($"[StoryFlow] SetEnumVariable: variable \"{name}\" not found.");
            }
        }

        /// <summary>
        /// Gets a character variable value by character path and variable name.
        /// Reads from the deep-copied runtime character data, not the original asset.
        /// </summary>
        public StoryFlowVariant GetCharacterVariable(string charPath, string varName)
        {
            var characterData = FindCharacter(charPath);
            if (characterData == null)
            {
                Debug.LogWarning($"[StoryFlow] GetCharacterVariable: character at \"{charPath}\" not found.");
                return null;
            }

            // Name is already refreshed from NameKey, or is literal player-written text.
            // cf_name aliases it per amendment A1/A2(a).
            if (StoryFlowCharacterTokens.IsCharacterNameBuiltin(varName))
            {
                var result = new StoryFlowVariant();
                result.SetString(characterData.Name ?? "");
                return result;
            }

            // Handle built-in "Image" field (current portrait asset key; cf_image aliases it)
            if (StoryFlowCharacterTokens.IsCharacterImageBuiltin(varName))
            {
                var result = new StoryFlowVariant();
                result.SetString(characterData.ImageAssetKey ?? "");
                return result;
            }

            var v = characterData.FindVariableByName(varName);
            if (v != null)
                return v.Value;

            Debug.LogWarning($"[StoryFlow] GetCharacterVariable: variable \"{varName}\" not found on character \"{charPath}\".");
            return null;
        }

        /// <summary>
        /// Sets a character variable value by character path and variable name.
        /// Mutates the deep-copied runtime character data, not the original asset.
        /// </summary>
        public void SetCharacterVariable(string charPath, string varName, StoryFlowVariant value)
        {
            using var mutation = BeforeHostMutation();
            var characterData = FindCharacter(charPath);
            if (characterData == null)
            {
                Debug.LogWarning($"[StoryFlow] SetCharacterVariable: character at \"{charPath}\" not found.");
                return;
            }

            // A2(a): the list search below is case-sensitive, so this lane is second-tier —
            // see RewriteCfTokensOnly for why only cf_ rewrites. No builtin write arms here
            // (pre-P4 posture, unchanged; the data-asset surface's character branch is the
            // API route that writes Name/Image).
            varName = StoryFlowCharacterTokens.RewriteCfTokensOnly(varName);

            var v = characterData.FindVariableByName(varName);
            if (v != null)
            {
                v.Value = value ?? new StoryFlowVariant();
                // Also update the quick-lookup dictionary
                characterData.Variables[varName] = v.Value;
                BroadcastVariableChanged(v, false);
                return;
            }

            Debug.LogWarning($"[StoryFlow] SetCharacterVariable: variable \"{varName}\" not found on character \"{charPath}\".");
        }

        /// <summary>
        /// Returns the live runtime character data for a path, or null if no character is
        /// registered there. Useful when game code needs to read several fields without making
        /// a separate <see cref="GetCharacterVariable"/> call per field.
        /// </summary>
        public StoryFlowCharacterData GetCharacter(string characterPath)
        {
            return FindCharacter(characterPath);
        }

        /// <summary>
        /// Returns the names of all custom variables defined on a character.
        /// Does not include the built-in "Name" and "Image" fields, which are always
        /// available via <see cref="GetCharacterVariable"/> regardless of declaration.
        /// Returns an empty list if the character is missing.
        /// </summary>
        public List<string> GetCharacterVariables(string characterPath)
        {
            var out_ = new List<string>();
            var characterData = FindCharacter(characterPath);
            if (characterData == null) return out_;

            if (characterData.VariablesList != null)
            {
                foreach (var v in characterData.VariablesList)
                {
                    if (v != null && !string.IsNullOrEmpty(v.Name))
                        out_.Add(v.Name);
                }
            }
            else if (characterData.Variables != null)
            {
                foreach (var kvp in characterData.Variables)
                    out_.Add(kvp.Key);
            }
            return out_;
        }

        // =====================================================================
        // Character Access (by character FILE id — P4)
        // =====================================================================
        //
        // The id-taking twins of the path APIs above (characters contract §4), mirrored
        // onto StoryFlowManager like the .sfd surface below — Unity's V2 posture puts
        // per-variable APIs on both surfaces. THIN WRAPPERS by rule: FindCharacter already
        // routes a da_ id through THE resolution point (bridge lookup, warn-once degraded
        // fall-back), so these delegate and never re-resolve or normalize the id
        // themselves — a wrapper that does resolves twice, the exact drift the
        // id-and-path-reach-one-record pin exists to catch.
        //
        // Per amendment A2(b), none of these raise OnCharacterVariableChanged — that
        // event is node-lane only.

        /// <summary>
        /// The live runtime character a character FILE id resolves to, through the id
        /// bridge. <paramref name="found"/> is false for a dangling id (no bridge entry)
        /// and for an id whose record is not among the loaded runtime characters (the
        /// warn-once degraded shapes — amendment A3(a)). <see cref="GetCharacterPathById"/>
        /// can still answer in that second case, because the bridge itself is
        /// project-derived.
        /// </summary>
        public StoryFlowCharacterData GetCharacterById(string characterId, out bool found)
        {
            var character = FindCharacter(characterId);
            found = character != null;
            return character;
        }

        /// <summary>
        /// The character record key (the runtime table's key) for a character FILE id — a
        /// PURE BRIDGE LOOKUP, deliberately NOT the resolution point (amendment A3(a)): it
        /// answers for any indexed id whether or not the record is loaded, and never warns.
        /// An existence query is not a degraded resolution, and the resolution point's
        /// fall-through would answer a normalized spelling of the id instead of not-found.
        /// The key comes back verbatim (lowercase, forward-slash — this plugin's store
        /// form) and is valid input to every path-taking character API.
        /// <paramref name="found"/> is false only for an id the project's character index
        /// never carried.
        /// </summary>
        public string GetCharacterPathById(string characterId, out bool found)
        {
            var store = GetCharacterStore();
            if (store != null && store.IsValid && !string.IsNullOrEmpty(characterId) &&
                store.Bridge.TryGetValue(characterId, out var recordKey))
            {
                found = true;
                return recordKey;
            }

            found = false;
            return "";
        }

        /// <summary>
        /// Record keys of every LOADED character, in map order (no sort promise) — the
        /// amendment A4 enumeration surface. Ids serve stable BINDING, record keys serve
        /// enumeration and the path-taking APIs, so by-id enumeration is deliberately not
        /// provided. The list reflects what the RUNTIME holds, which the project asset
        /// cannot tell you — though in this engine the two coincide: a save load MERGES
        /// per-variable onto the project-derived table and never removes, so after any
        /// load the loaded set still equals the project's character set.
        /// </summary>
        public List<string> GetCharacterPaths()
        {
            var store = GetCharacterStore();
            return store != null && store.IsValid
                ? new List<string>(store.Characters.Keys)
                : new List<string>();
        }

        /// <summary>
        /// Id twin of <see cref="GetCharacterVariable"/> — a pure delegate, since the path
        /// API already resolves ids through the one point. cf_name / cf_image alias the
        /// Name / Image builtins here too (amendment A2(a)).
        ///
        /// OWNERSHIP: a declared variable's variant comes back LIVE — mutating it writes
        /// through to the character — while the builtin arms build fresh variants. Unlike
        /// the .sfd surface below, this getter does not detach (the pre-P4 path API's
        /// ownership, inherited).
        /// </summary>
        public StoryFlowVariant GetCharacterVariableById(string characterId, string variableName)
        {
            return GetCharacterVariable(characterId, variableName);
        }

        /// <summary>
        /// Id twin of <see cref="SetCharacterVariable"/> — the same delegate rule. Warns
        /// and no-ops when the character does not declare the variable (amendment A3(b): a
        /// write never creates one).
        /// </summary>
        public void SetCharacterVariableById(string characterId, string variableName, StoryFlowVariant value)
        {
            using var mutation = BeforeHostMutation();
            SetCharacterVariable(characterId, variableName, value);
        }

        // =====================================================================
        // Data Assets (.sfd) — the typed public surface
        // =====================================================================
        //
        // The same surface StoryFlowManager carries, forwarding into the same
        // StoryFlowDataAssetAccess so the two cannot answer differently. A script on the
        // dialogue object naturally asks the component it already has; a shop or inventory
        // panel with no dialogue asks the manager. See StoryFlowDataAssetAccess for the name
        // binding, the strict type gate (enum deliberately outside the string pair) and the
        // read-any / write-scalar asymmetry.
        //
        // What this side owns, and the only reasons these are not bare forwards to the manager:
        //
        //  - WHICH STORE. A live dialogue's context holds a store reference the manager minted,
        //    pointing at the very same two dictionaries; preferring it costs nothing and keeps
        //    this surface answering for a component that has a context but no reachable
        //    singleton. Everything else — the seed, the overlay, the latch — is the manager's.
        //
        //  - WHAT TO INVALIDATE. A successful write clears THIS component's memoized node
        //    results, because a public setter that skipped what the Set NODE does would leave a
        //    mid-dialogue write invisible to any option condition already memoized above a .sfd
        //    accessor. That reach stops at this component: the write is manager-global while the
        //    invalidation is local, so a SECOND component mid-dialogue keeps its memoized
        //    parents until its next rebuild. Global variables have always behaved that way here,
        //    and the blast radius is small because the accessors are cache-exempt — only a
        //    memoized parent ABOVE one goes stale, never the read itself.
        //
        //  - WHICH LANGUAGE A READ RUNS IN. ResolutionProject() + ActiveLanguageCode(), the same
        //    pair ResolveString already uses, so a .sfd string and a dialogue line on this
        //    component can never be read in two different languages. For a localized project
        //    both answer the manager's; for a pre-localization one the component's own
        //    LanguageCode keeps its old meaning, which is the whole point of that helper. What
        //    the language does to a read is StoryFlowDataAssetStore.TryRead's business —
        //    declarations and version 2 authored overrides localize unless their declaration
        //    opts out; session writes stay literal.

        /// <summary>Reads a boolean .sfd variable. <paramref name="found"/> is false for every refusal.</summary>
        public bool GetDataAssetBool(StoryFlowDataAssetAsset asset, string variableName, out bool found)
        {
            return StoryFlowDataAssetAccess.GetBool(
                GetDataAssetStore(), DataAssetRefusals, GetCharacterStore(), ResolutionProject(), ActiveLanguageCode(),
                asset, variableName, out found);
        }

        /// <summary>Reads an integer .sfd variable.</summary>
        public int GetDataAssetInt(StoryFlowDataAssetAsset asset, string variableName, out bool found)
        {
            return StoryFlowDataAssetAccess.GetInt(
                GetDataAssetStore(), DataAssetRefusals, GetCharacterStore(), ResolutionProject(), ActiveLanguageCode(),
                asset, variableName, out found);
        }

        /// <summary>Reads a float .sfd variable.</summary>
        public float GetDataAssetFloat(StoryFlowDataAssetAsset asset, string variableName, out bool found)
        {
            return StoryFlowDataAssetAccess.GetFloat(
                GetDataAssetStore(), DataAssetRefusals, GetCharacterStore(), ResolutionProject(), ActiveLanguageCode(),
                asset, variableName, out found);
        }

        /// <summary>
        /// Reads a string-family .sfd variable: string, image, audio or character. Enum is NOT
        /// reachable here — use <see cref="GetDataAssetEnum"/>.
        /// </summary>
        public string GetDataAssetString(StoryFlowDataAssetAsset asset, string variableName, out bool found)
        {
            return StoryFlowDataAssetAccess.GetString(
                GetDataAssetStore(), DataAssetRefusals, GetCharacterStore(), ResolutionProject(), ActiveLanguageCode(),
                asset, variableName, out found);
        }

        /// <summary>
        /// Replaces a Data Asset's ARRAY variable with these elements. True when the write landed.
        ///
        /// The container half of the surface, which used to be read-only: every type could be READ
        /// and only scalars written, so a Data Asset holding a list was a list host code could not
        /// edit. TYPED CONTAINER SETTERS, NOT A VARIANT ONE — a StoryFlowVariant cannot say whether
        /// it is an array, so a variant setter could not tell an empty-array write from a scalar
        /// passed by mistake, and the second leaves a value nothing can read. The shape is in the
        /// SIGNATURE here, so there is nothing to infer.
        ///
        /// A mismatched element refuses the WHOLE write rather than landing a partial list. An
        /// empty list is a legitimate write and clears the variable.
        /// </summary>
        public bool SetDataAssetArrayVariable(StoryFlowDataAssetAsset asset, string variableName, List<StoryFlowVariant> elements)
        {
            using var mutation = BeforeHostMutation();
            return StoryFlowDataAssetAccess.SetArray(
                GetDataAssetStore(), DataAssetRefusals, GetCharacterStore(), asset, variableName, elements);
        }

        /// <summary>
        /// Replaces a Data Asset's MAP variable with these entries. The map twin of
        /// <see cref="SetDataAssetArrayVariable"/> — parallel lists mirror the map getters' shape,
        /// and a length mismatch refuses rather than truncating to the shorter.
        /// </summary>
        public bool SetDataAssetMapVariable(StoryFlowDataAssetAsset asset, string variableName,
            List<StoryFlowVariant> keys, List<StoryFlowVariant> values)
        {
            using var mutation = BeforeHostMutation();
            return StoryFlowDataAssetAccess.SetMap(
                GetDataAssetStore(), DataAssetRefusals, GetCharacterStore(), asset, variableName, keys, values);
        }

        /// <summary>Reads an enum .sfd variable as its value name.</summary>
        public string GetDataAssetEnum(StoryFlowDataAssetAsset asset, string variableName, out bool found)
        {
            return StoryFlowDataAssetAccess.GetEnum(
                GetDataAssetStore(), DataAssetRefusals, GetCharacterStore(), ResolutionProject(), ActiveLanguageCode(),
                asset, variableName, out found);
        }

        /// <summary>
        /// Reads ANY .sfd variable, arrays and maps included, as a DETACHED copy. Read-only:
        /// there is no matching setter (see StoryFlowDataAssetAccess).
        /// </summary>
        public StoryFlowVariant GetDataAssetVariant(
            StoryFlowDataAssetAsset asset, string variableName, out bool found)
        {
            return StoryFlowDataAssetAccess.GetVariant(
                GetDataAssetStore(), DataAssetRefusals, GetCharacterStore(), ResolutionProject(), ActiveLanguageCode(),
                asset, variableName, out found);
        }

        /// <summary>Writes a boolean .sfd variable at the referenced asset's own level.</summary>
        public bool SetDataAssetBool(StoryFlowDataAssetAsset asset, string variableName, bool value)
        {
            using var mutation = BeforeHostMutation();
            return AfterDataAssetWrite(StoryFlowDataAssetAccess.SetBool(
                GetDataAssetStore(), DataAssetRefusals, GetCharacterStore(), asset, variableName, value));
        }

        /// <summary>Writes an integer .sfd variable.</summary>
        public bool SetDataAssetInt(StoryFlowDataAssetAsset asset, string variableName, int value)
        {
            using var mutation = BeforeHostMutation();
            return AfterDataAssetWrite(StoryFlowDataAssetAccess.SetInt(
                GetDataAssetStore(), DataAssetRefusals, GetCharacterStore(), asset, variableName, value));
        }

        /// <summary>Writes a float .sfd variable.</summary>
        public bool SetDataAssetFloat(StoryFlowDataAssetAsset asset, string variableName, float value)
        {
            using var mutation = BeforeHostMutation();
            return AfterDataAssetWrite(StoryFlowDataAssetAccess.SetFloat(
                GetDataAssetStore(), DataAssetRefusals, GetCharacterStore(), asset, variableName, value));
        }

        /// <summary>
        /// Writes a string-family .sfd variable (string / image / audio / character). Enum
        /// declarations are refused here — use <see cref="SetDataAssetEnum"/>.
        /// </summary>
        public bool SetDataAssetString(StoryFlowDataAssetAsset asset, string variableName, string value)
        {
            using var mutation = BeforeHostMutation();
            return AfterDataAssetWrite(StoryFlowDataAssetAccess.SetString(
                GetDataAssetStore(), DataAssetRefusals, GetCharacterStore(), asset, variableName, value));
        }

        /// <summary>Writes an enum .sfd variable by value name.</summary>
        public bool SetDataAssetEnum(StoryFlowDataAssetAsset asset, string variableName, string value)
        {
            using var mutation = BeforeHostMutation();
            return AfterDataAssetWrite(StoryFlowDataAssetAccess.SetEnum(
                GetDataAssetStore(), DataAssetRefusals, GetCharacterStore(), asset, variableName, value));
        }

        /// <summary>
        /// The store this component reads and writes .sfd values through: the LIVE dialogue's if
        /// there is one, else the manager's.
        ///
        /// Both are the same two dictionaries in a running game — the context holds a reference
        /// the manager minted, and BuildDataAssetSeed refills those dictionaries rather than
        /// replacing them, so the two can never come apart. The context is preferred because it
        /// is the half guaranteed present mid-dialogue, and the fallback is what makes this
        /// surface work before a dialogue starts and after it ends, which is most of when game
        /// code calls it.
        /// </summary>
        private StoryFlowDataAssetStoreRef GetDataAssetStore()
        {
            if (_context != null && _context.DataAssetStore != null && _context.DataAssetStore.IsValid)
                return _context.DataAssetStore;

            var manager = StoryFlowManager.Instance;
            return manager != null ? manager.GetDataAssetStore() : null;
        }

        /// <summary>
        /// The character tables the access layer's character branch (P4 contract §3) consults:
        /// the LIVE dialogue's references if there is one, else the manager's — the same
        /// prefer-the-context rule as <see cref="GetDataAssetStore"/>, and the same two
        /// dictionaries either way, since the context holds the manager's by reference. Null
        /// when neither exists, which the access layer reads as "no character branch".
        /// </summary>
        private StoryFlowCharacterStoreRef GetCharacterStore()
        {
            // The same validity guard the GetDataAssetStore precedent carries: only a
            // context actually holding both tables is preferred, so the manager fallback
            // stays reachable (e.g. a Reset or never-initialized context).
            if (_context != null && _context.Characters != null && _context.CharacterIdBridge != null)
            {
                return new StoryFlowCharacterStoreRef
                {
                    Bridge = _context.CharacterIdBridge,
                    Characters = _context.Characters
                };
            }

            var manager = StoryFlowManager.Instance;
            return manager != null
                ? new StoryFlowCharacterStoreRef
                {
                    Bridge = manager.CharacterIdBridge,
                    Characters = manager.RuntimeCharacters
                }
                : null;
        }

        /// <summary>
        /// The ONE refusal latch, owned by the manager so this component and the manager's own
        /// surface report the same mistake once between them rather than once each. Null when
        /// there is no manager, which the access layer reads as "log every time".
        /// </summary>
        private static StoryFlowDataAssetAccess.RefusalLatch DataAssetRefusals
        {
            get
            {
                var manager = StoryFlowManager.Instance;
                return manager != null ? manager.DataAssetRefusals : null;
            }
        }

        /// <summary>
        /// Drops this component's memoized node results after a successful .sfd write, and
        /// passes the outcome straight through. See the section header for how far that reach
        /// goes and why it stops there.
        /// </summary>
        private bool AfterDataAssetWrite(bool written)
        {
            if (written) _context?.ClearDerivedNodeCaches();
            return written;
        }

        /// <summary>
        /// Resolves a character's portrait to a Sprite.
        /// When <paramref name="assetKey"/> is empty (default), uses the character's current
        /// <see cref="StoryFlowCharacterData.ImageAssetKey"/>, which reflects any runtime mutations
        /// from SetCharacterVar("Image", ...). Pass a non-empty asset key to resolve an alternate
        /// pose, e.g. one stored in a custom image-typed character variable.
        /// Walks the standard three asset pools in priority order: character → script → project.
        /// For the CURRENT portrait (empty assetKey, or an explicit key equal to the character's
        /// current ImageAssetKey), falls back to the character asset's baked <c>ResolvedImage</c>
        /// when no pool holds the key, so it stays reliable even when the portrait isn't in a pool.
        /// Returns null when the character is unknown, when the current portrait has no baked
        /// default, or when an explicit alternate key fails to resolve.
        /// </summary>
        public Sprite GetCharacterPortrait(string characterPath, string assetKey = "")
        {
            var characterData = FindCharacter(characterPath);
            if (characterData == null) return null;

            var key = !string.IsNullOrEmpty(assetKey) ? assetKey : characterData.ImageAssetKey;

            var project = GetProject();
            StoryFlowCharacterAsset characterAsset = null;
            if (project != null)
            {
                var normalizedPath = StoryFlowPathNormalizer.NormalizeCharacterPath(characterPath);
                characterAsset = project.GetCharacterAsset(normalizedPath);
            }

            if (!string.IsNullOrEmpty(key))
            {
                // 1. Check the character asset's own resolved-asset pool first. Currently the
                //    importer registers character-scoped assets into the PROJECT pool (step 2),
                //    not this per-character pool, so this tier is a reserved extension point and
                //    normally empty — the project cascade below does the real work.
                if (characterAsset != null &&
                    characterAsset.ResolvedAssets != null &&
                    characterAsset.ResolvedAssets.TryGetValue(key, out var charAsset) &&
                    charAsset is Sprite charSprite)
                {
                    return charSprite;
                }

                // 2. Fall back to the standard script → project cascade.
                var resolved = ResolveAsset<Sprite>(key);
                if (resolved != null) return resolved;
            }

            // 3. Last resort for the character's CURRENT portrait: the baked default sprite
            //    the importer stores directly on the asset (ResolvedImage). This keeps the API
            //    reliable for characters whose portrait isn't also registered in a resolved-asset
            //    pool. Skipped for an explicit alternate key that genuinely failed to resolve.
            if (string.IsNullOrEmpty(assetKey) || key == characterData.ImageAssetKey)
                return characterAsset != null ? characterAsset.ResolvedImage : null;

            return null;
        }

        /// <summary>
        /// Gets an array variable by its display name.
        /// Returns a list of StoryFlowVariant elements — call GetString(), GetInt(), etc. on each.
        /// String and enum values are resolved through the string table automatically.
        /// When global is true, searches only global; otherwise searches local first then global.
        /// </summary>
        public List<StoryFlowVariant> GetArrayVariable(string name, bool global = false)
        {
            var v = FindVariableByName(name, global);
            if (v == null || !v.IsArray) return new List<StoryFlowVariant>();
            var array = v.Value.GetArray();

            // Return resolved copies so we don't mutate the stored variants
            var result = new List<StoryFlowVariant>(array.Count);
            foreach (var item in array)
            {
                var copy = new StoryFlowVariant(item);
                if (!copy.IsLiteralString && (copy.Type == StoryFlowVariableType.String ||
                    copy.Type == StoryFlowVariableType.Image ||
                    copy.Type == StoryFlowVariableType.Audio ||
                    copy.Type == StoryFlowVariableType.Character))
                {
                    copy.StringValue = ResolveString(copy.StringValue);
                    if (copy.Type == StoryFlowVariableType.String) copy.IsLiteralString = true;
                }
                else if (copy.Type == StoryFlowVariableType.Enum)
                    copy.EnumValue = ResolveString(copy.EnumValue);
                result.Add(copy);
            }
            return result;
        }

        /// <summary>
        /// Every variable name the asset's chain DECLARES, root-most ancestor first (contract
        /// §11.1).
        ///
        /// The .sfd accessors all need a name the caller already knew. This is how code learns the
        /// names — an inventory row per variable, a debug readout, a data-driven UI — and it is the
        /// SAME answer the Get Variable Names graph node gives, because both forward to
        /// StoryFlowDataAssetStore.VariableNames, which owns every rule: root-first order,
        /// declarations only (overrides shadow a name, they never add one), dedupe by id then name.
        ///
        /// Walking ParentId yourself is the thing this exists to prevent: that walk re-implements
        /// those rules, and a re-implementation that disagrees produces a plausible list nobody
        /// notices is wrong. Empty when the asset is null, there is no manager, or the seed does
        /// not carry it.
        /// </summary>
        public List<string> GetDataAssetVariableNames(StoryFlowDataAssetAsset asset)
        {
            // GetDataAssetStore(), not StoryFlowManager.Instance: every sibling accessor prefers a
            // live dialogue's store and falls back to the manager's, and a door that reached past
            // that rule would be the one surface reading a different store.
            var store = GetDataAssetStore();
            if (asset == null || store == null || !store.IsValid) return new List<string>();
            return StoryFlowDataAssetStore.VariableNames(store.Seed, asset.Id);
        }

        /// <summary>
        /// THE GATE THE TYPED ARRAY GETTERS SHARE: <see cref="GetArrayVariable"/>'s list, but only
        /// for a variable whose DECLARED element type is one this caller asked for.
        ///
        /// The typed getters exist because every typed SETTER already did, so a game could write a
        /// List&lt;bool&gt; and then had to read it back as variants and unpack by hand. Unpacking
        /// is the whole job, so the gate is what makes them more than a loop: a missing, non-array
        /// or wrong-typed variable warns and answers empty rather than coercing, matching the
        /// Unreal plugin's Get*ArrayVariable contract.
        ///
        /// Named like FindMapVariableForAccess, and warns in the same shape, because it is the
        /// same idea one family over.
        /// </summary>
        private List<StoryFlowVariant> FindArrayElementsForAccess(
            string accessor, string variableName, StoryFlowVariableType expected, bool global)
        {
            var variable = FindVariableByName(variableName, global);
            if (variable == null)
            {
                Debug.LogWarning($"[StoryFlow] {accessor}: variable \"{variableName}\" not found.");
                return new List<StoryFlowVariant>();
            }
            if (!variable.IsArray)
            {
                Debug.LogWarning($"[StoryFlow] {accessor}: variable \"{variableName}\" is not an array.");
                return new List<StoryFlowVariant>();
            }
            if (variable.Type != expected)
            {
                Debug.LogWarning($"[StoryFlow] {accessor}: variable \"{variableName}\" is not a " +
                                 $"{expected.ToString().ToLowerInvariant()} array.");
                return new List<StoryFlowVariant>();
            }
            // The gate passed, so GetArrayVariable's own empty-on-miss arms cannot fire and its
            // warning cannot double this one. It owns element copying and string resolution.
            return GetArrayVariable(variableName, global);
        }

        /// <summary>
        /// Reads a boolean array variable by display name as a native List&lt;bool&gt;.
        ///
        /// Mirrors <see cref="GetArrayVariable"/>'s scoping (locals during dialogue, then globals)
        /// but unpacks each element, so a caller never handles a variant. A missing, non-array or
        /// wrong-typed variable warns and returns an empty list. Counterpart to
        /// <see cref="SetBoolArrayVariable"/>.
        /// </summary>
        public List<bool> GetBoolArrayVariable(string variableName, bool global = false)
        {
            var result = new List<bool>();
            foreach (var e in FindArrayElementsForAccess(nameof(GetBoolArrayVariable), variableName, StoryFlowVariableType.Boolean, global))
                result.Add(e.GetBool());
            return result;
        }

        /// <summary>
        /// Reads an integer array variable as a native list. See <see cref="GetBoolArrayVariable"/>
        /// for the shared rules.
        /// </summary>
        public List<int> GetIntArrayVariable(string variableName, bool global = false)
        {
            var result = new List<int>();
            foreach (var e in FindArrayElementsForAccess(nameof(GetIntArrayVariable), variableName, StoryFlowVariableType.Integer, global))
                result.Add(e.GetInt());
            return result;
        }

        /// <summary>
        /// Reads a float array variable as a native list. See <see cref="GetBoolArrayVariable"/>
        /// for the shared rules.
        /// </summary>
        public List<float> GetFloatArrayVariable(string variableName, bool global = false)
        {
            var result = new List<float>();
            foreach (var e in FindArrayElementsForAccess(nameof(GetFloatArrayVariable), variableName, StoryFlowVariableType.Float, global))
                result.Add(e.GetFloat());
            return result;
        }

        /// <summary>
        /// Reads a string array variable as a native list. Elements are resolved through the string
        /// table, so callers receive LOCALIZED text — <see cref="GetArrayVariable"/> does that
        /// resolution and this inherits it. See <see cref="GetBoolArrayVariable"/> for the shared
        /// rules.
        /// </summary>
        public List<string> GetStringArrayVariable(string variableName, bool global = false)
        {
            var result = new List<string>();
            foreach (var e in FindArrayElementsForAccess(nameof(GetStringArrayVariable), variableName, StoryFlowVariableType.String, global))
                result.Add(e.GetString());
            return result;
        }

        /// <summary>
        /// Reads an enum array variable as native option strings, resolved through the string table
        /// like the string array above. See <see cref="GetBoolArrayVariable"/> for the shared rules.
        /// </summary>
        public List<string> GetEnumArrayVariable(string variableName, bool global = false)
        {
            var result = new List<string>();
            foreach (var e in FindArrayElementsForAccess(nameof(GetEnumArrayVariable), variableName, StoryFlowVariableType.Enum, global))
                result.Add(e.GetEnum());
            return result;
        }

        /// <summary>
        /// Reads an image array variable as native asset-key strings. See
        /// <see cref="GetBoolArrayVariable"/> for the shared rules.
        /// </summary>
        public List<string> GetImageArrayVariable(string variableName, bool global = false)
        {
            var result = new List<string>();
            foreach (var e in FindArrayElementsForAccess(nameof(GetImageArrayVariable), variableName, StoryFlowVariableType.Image, global))
                result.Add(e.GetString());
            return result;
        }

        /// <summary>
        /// Reads an audio array variable as native asset-key strings. See
        /// <see cref="GetBoolArrayVariable"/> for the shared rules.
        /// </summary>
        public List<string> GetAudioArrayVariable(string variableName, bool global = false)
        {
            var result = new List<string>();
            foreach (var e in FindArrayElementsForAccess(nameof(GetAudioArrayVariable), variableName, StoryFlowVariableType.Audio, global))
                result.Add(e.GetString());
            return result;
        }

        /// <summary>
        /// Gets a map variable by its display name.
        /// Returns the entries as a list of <see cref="StoryFlowMapEntry"/> in insertion
        /// order (entry order is contractual — it matches the editor and mapKeys/mapValues
        /// projection). Call GetString(), GetInt(), etc. on each entry's Key/Value.
        /// String, enum, image, audio, and character VALUES are resolved through the
        /// string table automatically, mirroring <see cref="GetArrayVariable"/>; map KEYS
        /// are raw identifiers and are never localized (the runtime-wide map rule).
        /// When global is true, searches only global; otherwise searches local first then global.
        /// </summary>
        /// <remarks>
        /// The returned list and its entries are DEEP COPIES, never the live storage:
        /// map variables can share storage with each other (setMap aliasing), so handing
        /// out the live entry list would let game code corrupt every aliased variable at
        /// once. Returns an empty list if the variable is missing or is not a map.
        /// </remarks>
        public List<StoryFlowMapEntry> GetMapVariable(string name, bool global = false)
        {
            var v = FindVariableByName(name, global);
            if (v == null || v.Type != StoryFlowVariableType.Map) return new List<StoryFlowMapEntry>();
            var entries = v.Value.GetMap();

            var result = new List<StoryFlowMapEntry>(entries.Count);
            foreach (var entry in entries)
            {
                if (entry == null) continue;
                var copy = new StoryFlowMapEntry
                {
                    Key = entry.Key != null ? new StoryFlowVariant(entry.Key) : new StoryFlowVariant(),
                    Value = entry.Value != null ? new StoryFlowVariant(entry.Value) : new StoryFlowVariant()
                };
                if (copy.Value.Type == StoryFlowVariableType.String ||
                    copy.Value.Type == StoryFlowVariableType.Image ||
                    copy.Value.Type == StoryFlowVariableType.Audio ||
                    copy.Value.Type == StoryFlowVariableType.Character)
                    copy.Value.StringValue = ResolveString(copy.Value.StringValue);
                else if (copy.Value.Type == StoryFlowVariableType.Enum)
                    copy.Value.EnumValue = ResolveString(copy.Value.EnumValue);
                result.Add(copy);
            }
            return result;
        }

        // =====================================================================
        // Typed map get/set accessors (developer-facing)
        //
        // Lets game code read and write StoryFlow map variables as native, typed C#
        // dictionaries, following the typed array setters. The key space collapses to
        // 2 native key types (string — also covers enum keys, which are strings — and
        // int) x 4 native value types (bool, int, float, string — the last also covers
        // enum/image/audio/character values, all stored as strings) = 8 typed
        // signatures, plus GetMapKeysInOrder.
        //
        // ORDERING CAVEAT: a C# Dictionary<TKey,TValue> does not contractually preserve
        // insertion order, yet StoryFlow map entry order IS contractual (it matches the
        // editor and the mapKeys/mapValues/forEachMap projection). The getters below build
        // a Dictionary from the ordered storage for ergonomic typed access, but that view
        // MAY reorder entries. Use GetMapKeysInOrder for the authoritative ordered key list.
        // =====================================================================

        /// <summary>
        /// Shared find + map-type guard for the typed map accessors. Resolves the variable by
        /// display name (local first then global unless <paramref name="global"/>), warns and
        /// returns null when it is missing or not a map. Per-accessor key/value-family validation
        /// happens at the call site.
        /// </summary>
        private StoryFlowVariable FindMapVariableForAccess(string accessor, string variableName, bool global)
        {
            var variable = FindVariableByName(variableName, global);
            if (variable == null)
            {
                Debug.LogWarning($"[StoryFlow] {accessor}: variable \"{variableName}\" not found.");
                return null;
            }
            if (variable.Type != StoryFlowVariableType.Map)
            {
                Debug.LogWarning($"[StoryFlow] {accessor}: variable \"{variableName}\" is not a map.");
                return null;
            }
            return variable;
        }

        // True when the map's key type is one of the string-native families (string or enum;
        // enum keys are stored as strings and read back verbatim).
        private static bool IsStringKeyFamily(StoryFlowVariable v)
            => v.KeyType == StoryFlowVariableType.String || v.KeyType == StoryFlowVariableType.Enum;

        // True when the value type is one of the string-native families. NOTE: StoryFlowVariant
        // stores enum text in a SEPARATE EnumValue field (not the StringValue field), so enum
        // keys/values must be read via GetEnum() — see MapVariantText below.
        private static bool IsStringValueFamily(StoryFlowVariableType vt)
            => vt == StoryFlowVariableType.String || vt == StoryFlowVariableType.Enum ||
               vt == StoryFlowVariableType.Image || vt == StoryFlowVariableType.Audio ||
               vt == StoryFlowVariableType.Character;

        // Reads a variant's text regardless of whether it is enum-typed (EnumValue) or one of
        // the other string-family types (StringValue). Used for string-family map keys and
        // values so enum entries — stored via the enum path — read back correctly.
        private static string MapVariantText(StoryFlowVariant variant)
        {
            if (variant == null) return "";
            return variant.Type == StoryFlowVariableType.Enum ? variant.GetEnum() : variant.GetString();
        }

        /// <summary>
        /// Reads a string-keyed, boolean-valued map variable as a <see cref="Dictionary{TKey,TValue}"/>.
        /// Keys are returned raw (never localized). On a missing/non-map/wrong-key/wrong-value
        /// variable, logs a warning and returns an empty dictionary.
        /// </summary>
        /// <remarks>
        /// The returned dictionary MAY NOT preserve the contractual map insertion order — use
        /// <see cref="GetMapKeysInOrder"/> for the ordered key list. When global is true, searches
        /// only the global scope; otherwise searches local first then global.
        /// </remarks>
        public Dictionary<string, bool> GetStringToBoolMap(string variableName, bool global = false)
        {
            var result = new Dictionary<string, bool>();
            var v = FindMapVariableForAccess(nameof(GetStringToBoolMap), variableName, global);
            if (v == null) return result;
            if (!IsStringKeyFamily(v))
            {
                Debug.LogWarning($"[StoryFlow] GetStringToBoolMap: map \"{variableName}\" does not have string keys.");
                return result;
            }
            if (v.ValueType != StoryFlowVariableType.Boolean)
            {
                Debug.LogWarning($"[StoryFlow] GetStringToBoolMap: map \"{variableName}\" does not have boolean values.");
                return result;
            }
            foreach (var entry in v.Value.GetMap())
            {
                if (entry?.Key == null) continue;
                result[MapVariantText(entry.Key)] = entry.Value?.GetBool() ?? false;
            }
            return result;
        }

        /// <summary>
        /// Reads a string-keyed, integer-valued map variable as a <see cref="Dictionary{TKey,TValue}"/>.
        /// Keys are returned raw. On a missing/non-map/wrong-key/wrong-value variable, logs a
        /// warning and returns an empty dictionary.
        /// </summary>
        /// <remarks>
        /// The returned dictionary MAY NOT preserve insertion order — use <see cref="GetMapKeysInOrder"/>.
        /// When global is true, searches only the global scope; otherwise searches local first then global.
        /// </remarks>
        public Dictionary<string, int> GetStringToIntMap(string variableName, bool global = false)
        {
            var result = new Dictionary<string, int>();
            var v = FindMapVariableForAccess(nameof(GetStringToIntMap), variableName, global);
            if (v == null) return result;
            if (!IsStringKeyFamily(v))
            {
                Debug.LogWarning($"[StoryFlow] GetStringToIntMap: map \"{variableName}\" does not have string keys.");
                return result;
            }
            if (v.ValueType != StoryFlowVariableType.Integer)
            {
                Debug.LogWarning($"[StoryFlow] GetStringToIntMap: map \"{variableName}\" does not have integer values.");
                return result;
            }
            foreach (var entry in v.Value.GetMap())
            {
                if (entry?.Key == null) continue;
                result[MapVariantText(entry.Key)] = entry.Value?.GetInt() ?? 0;
            }
            return result;
        }

        /// <summary>
        /// Reads a string-keyed, float-valued map variable as a <see cref="Dictionary{TKey,TValue}"/>.
        /// Keys are returned raw. On a missing/non-map/wrong-key/wrong-value variable, logs a
        /// warning and returns an empty dictionary.
        /// </summary>
        /// <remarks>
        /// The returned dictionary MAY NOT preserve insertion order — use <see cref="GetMapKeysInOrder"/>.
        /// When global is true, searches only the global scope; otherwise searches local first then global.
        /// </remarks>
        public Dictionary<string, float> GetStringToFloatMap(string variableName, bool global = false)
        {
            var result = new Dictionary<string, float>();
            var v = FindMapVariableForAccess(nameof(GetStringToFloatMap), variableName, global);
            if (v == null) return result;
            if (!IsStringKeyFamily(v))
            {
                Debug.LogWarning($"[StoryFlow] GetStringToFloatMap: map \"{variableName}\" does not have string keys.");
                return result;
            }
            if (v.ValueType != StoryFlowVariableType.Float)
            {
                Debug.LogWarning($"[StoryFlow] GetStringToFloatMap: map \"{variableName}\" does not have float values.");
                return result;
            }
            foreach (var entry in v.Value.GetMap())
            {
                if (entry?.Key == null) continue;
                result[MapVariantText(entry.Key)] = entry.Value?.GetFloat() ?? 0f;
            }
            return result;
        }

        /// <summary>
        /// Reads a string-keyed, string-family-valued map variable (string/enum/image/audio/character
        /// values) as a <see cref="Dictionary{TKey,TValue}"/>. String and enum values are resolved
        /// through the string table (mirroring <see cref="GetArrayVariable"/>); image/audio/character
        /// values are returned raw (asset keys / character paths). Keys are returned raw. On a
        /// missing/non-map/wrong-key/wrong-value variable, logs a warning and returns an empty dictionary.
        /// </summary>
        /// <remarks>
        /// The returned dictionary MAY NOT preserve insertion order — use <see cref="GetMapKeysInOrder"/>.
        /// When global is true, searches only the global scope; otherwise searches local first then global.
        /// </remarks>
        public Dictionary<string, string> GetStringToStringMap(string variableName, bool global = false)
        {
            var result = new Dictionary<string, string>();
            var v = FindMapVariableForAccess(nameof(GetStringToStringMap), variableName, global);
            if (v == null) return result;
            if (!IsStringKeyFamily(v))
            {
                Debug.LogWarning($"[StoryFlow] GetStringToStringMap: map \"{variableName}\" does not have string keys.");
                return result;
            }
            if (!IsStringValueFamily(v.ValueType))
            {
                Debug.LogWarning($"[StoryFlow] GetStringToStringMap: map \"{variableName}\" does not have string-family values.");
                return result;
            }
            bool resolve = v.ValueType == StoryFlowVariableType.String || v.ValueType == StoryFlowVariableType.Enum;
            foreach (var entry in v.Value.GetMap())
            {
                if (entry?.Key == null) continue;
                var raw = MapVariantText(entry.Value);
                result[MapVariantText(entry.Key)] = resolve ? ResolveString(raw) : raw;
            }
            return result;
        }

        /// <summary>
        /// Reads an integer-keyed, boolean-valued map variable as a <see cref="Dictionary{TKey,TValue}"/>.
        /// On a missing/non-map/wrong-key/wrong-value variable, logs a warning and returns an empty dictionary.
        /// </summary>
        /// <remarks>
        /// The returned dictionary MAY NOT preserve insertion order — use <see cref="GetMapKeysInOrder"/>.
        /// When global is true, searches only the global scope; otherwise searches local first then global.
        /// </remarks>
        public Dictionary<int, bool> GetIntToBoolMap(string variableName, bool global = false)
        {
            var result = new Dictionary<int, bool>();
            var v = FindMapVariableForAccess(nameof(GetIntToBoolMap), variableName, global);
            if (v == null) return result;
            if (v.KeyType != StoryFlowVariableType.Integer)
            {
                Debug.LogWarning($"[StoryFlow] GetIntToBoolMap: map \"{variableName}\" does not have integer keys.");
                return result;
            }
            if (v.ValueType != StoryFlowVariableType.Boolean)
            {
                Debug.LogWarning($"[StoryFlow] GetIntToBoolMap: map \"{variableName}\" does not have boolean values.");
                return result;
            }
            foreach (var entry in v.Value.GetMap())
            {
                if (entry?.Key == null) continue;
                result[entry.Key.GetInt()] = entry.Value?.GetBool() ?? false;
            }
            return result;
        }

        /// <summary>
        /// Reads an integer-keyed, integer-valued map variable as a <see cref="Dictionary{TKey,TValue}"/>.
        /// On a missing/non-map/wrong-key/wrong-value variable, logs a warning and returns an empty dictionary.
        /// </summary>
        /// <remarks>
        /// The returned dictionary MAY NOT preserve insertion order — use <see cref="GetMapKeysInOrder"/>.
        /// When global is true, searches only the global scope; otherwise searches local first then global.
        /// </remarks>
        public Dictionary<int, int> GetIntToIntMap(string variableName, bool global = false)
        {
            var result = new Dictionary<int, int>();
            var v = FindMapVariableForAccess(nameof(GetIntToIntMap), variableName, global);
            if (v == null) return result;
            if (v.KeyType != StoryFlowVariableType.Integer)
            {
                Debug.LogWarning($"[StoryFlow] GetIntToIntMap: map \"{variableName}\" does not have integer keys.");
                return result;
            }
            if (v.ValueType != StoryFlowVariableType.Integer)
            {
                Debug.LogWarning($"[StoryFlow] GetIntToIntMap: map \"{variableName}\" does not have integer values.");
                return result;
            }
            foreach (var entry in v.Value.GetMap())
            {
                if (entry?.Key == null) continue;
                result[entry.Key.GetInt()] = entry.Value?.GetInt() ?? 0;
            }
            return result;
        }

        /// <summary>
        /// Reads an integer-keyed, float-valued map variable as a <see cref="Dictionary{TKey,TValue}"/>.
        /// On a missing/non-map/wrong-key/wrong-value variable, logs a warning and returns an empty dictionary.
        /// </summary>
        /// <remarks>
        /// The returned dictionary MAY NOT preserve insertion order — use <see cref="GetMapKeysInOrder"/>.
        /// When global is true, searches only the global scope; otherwise searches local first then global.
        /// </remarks>
        public Dictionary<int, float> GetIntToFloatMap(string variableName, bool global = false)
        {
            var result = new Dictionary<int, float>();
            var v = FindMapVariableForAccess(nameof(GetIntToFloatMap), variableName, global);
            if (v == null) return result;
            if (v.KeyType != StoryFlowVariableType.Integer)
            {
                Debug.LogWarning($"[StoryFlow] GetIntToFloatMap: map \"{variableName}\" does not have integer keys.");
                return result;
            }
            if (v.ValueType != StoryFlowVariableType.Float)
            {
                Debug.LogWarning($"[StoryFlow] GetIntToFloatMap: map \"{variableName}\" does not have float values.");
                return result;
            }
            foreach (var entry in v.Value.GetMap())
            {
                if (entry?.Key == null) continue;
                result[entry.Key.GetInt()] = entry.Value?.GetFloat() ?? 0f;
            }
            return result;
        }

        /// <summary>
        /// Reads an integer-keyed, string-family-valued map variable (string/enum/image/audio/character
        /// values) as a <see cref="Dictionary{TKey,TValue}"/>. String and enum values are resolved
        /// through the string table; image/audio/character values are returned raw. On a
        /// missing/non-map/wrong-key/wrong-value variable, logs a warning and returns an empty dictionary.
        /// </summary>
        /// <remarks>
        /// The returned dictionary MAY NOT preserve insertion order — use <see cref="GetMapKeysInOrder"/>.
        /// When global is true, searches only the global scope; otherwise searches local first then global.
        /// </remarks>
        public Dictionary<int, string> GetIntToStringMap(string variableName, bool global = false)
        {
            var result = new Dictionary<int, string>();
            var v = FindMapVariableForAccess(nameof(GetIntToStringMap), variableName, global);
            if (v == null) return result;
            if (v.KeyType != StoryFlowVariableType.Integer)
            {
                Debug.LogWarning($"[StoryFlow] GetIntToStringMap: map \"{variableName}\" does not have integer keys.");
                return result;
            }
            if (!IsStringValueFamily(v.ValueType))
            {
                Debug.LogWarning($"[StoryFlow] GetIntToStringMap: map \"{variableName}\" does not have string-family values.");
                return result;
            }
            bool resolve = v.ValueType == StoryFlowVariableType.String || v.ValueType == StoryFlowVariableType.Enum;
            foreach (var entry in v.Value.GetMap())
            {
                if (entry?.Key == null) continue;
                var raw = MapVariantText(entry.Value);
                result[entry.Key.GetInt()] = resolve ? ResolveString(raw) : raw;
            }
            return result;
        }

        /// <summary>
        /// Returns a map variable's keys as a <see cref="List{T}"/> of strings in the contractual
        /// insertion order (matching the editor and the mapKeys/forEachMap projection). String and
        /// enum keys come back verbatim; integer keys are stringified via <see cref="int.ToString()"/>.
        /// This is the ordered escape hatch for the typed Get*Map getters, whose Dictionary view does
        /// not contractually preserve order.
        /// </summary>
        /// <remarks>
        /// On a missing or non-map variable, logs a warning and returns an empty list. When global is
        /// true, searches only the global scope; otherwise searches local first then global.
        /// </remarks>
        public List<string> GetMapKeysInOrder(string variableName, bool global = false)
        {
            var result = new List<string>();
            var v = FindMapVariableForAccess(nameof(GetMapKeysInOrder), variableName, global);
            if (v == null) return result;
            bool integerKey = v.KeyType == StoryFlowVariableType.Integer;
            foreach (var entry in v.Value.GetMap())
            {
                if (entry?.Key == null) continue;
                // String/enum keys come back verbatim (enum via EnumValue); integer keys stringified.
                result.Add(integerKey ? entry.Key.GetInt().ToString() : MapVariantText(entry.Key));
            }
            return result;
        }

        /// <summary>
        /// Sets a string-keyed, boolean-valued map variable from a <see cref="Dictionary{TKey,TValue}"/>.
        /// Entries are stored as an ordered list in the dictionary's enumeration order. A null
        /// dictionary is treated as an empty map. On a missing/non-map/wrong-key/wrong-value variable,
        /// logs a warning and no-ops.
        /// </summary>
        /// <remarks>
        /// Broadcasts <c>OnVariableChanged</c> and re-renders the current dialogue node so option
        /// visibility and text interpolation refresh — callers do not need to trigger anything manually.
        /// When global is true, targets only the global scope; otherwise searches local first then global.
        /// </remarks>
        public void SetStringToBoolMap(string variableName, Dictionary<string, bool> values, bool global = false)
        {
            using var mutation = BeforeHostMutation();
            var v = FindMapVariableForAccess(nameof(SetStringToBoolMap), variableName, global);
            if (v == null) return;
            if (!IsStringKeyFamily(v))
            {
                Debug.LogWarning($"[StoryFlow] SetStringToBoolMap: map \"{variableName}\" does not have string keys.");
                return;
            }
            if (v.ValueType != StoryFlowVariableType.Boolean)
            {
                Debug.LogWarning($"[StoryFlow] SetStringToBoolMap: map \"{variableName}\" does not have boolean values.");
                return;
            }
            bool enumKey = v.KeyType == StoryFlowVariableType.Enum;
            var entries = new List<StoryFlowMapEntry>();
            if (values != null)
            {
                foreach (var pair in values)
                    entries.Add(new StoryFlowMapEntry { Key = MakeStringKey(pair.Key, enumKey), Value = StoryFlowVariant.Bool(pair.Value) });
            }
            ApplyMapSet(v, entries, global);
        }

        /// <summary>
        /// Sets a string-keyed, integer-valued map variable from a <see cref="Dictionary{TKey,TValue}"/>.
        /// A null dictionary is treated as an empty map. On a missing/non-map/wrong-key/wrong-value
        /// variable, logs a warning and no-ops.
        /// </summary>
        /// <remarks>
        /// Broadcasts <c>OnVariableChanged</c> and re-renders the current dialogue node. When global is
        /// true, targets only the global scope; otherwise searches local first then global.
        /// </remarks>
        public void SetStringToIntMap(string variableName, Dictionary<string, int> values, bool global = false)
        {
            using var mutation = BeforeHostMutation();
            var v = FindMapVariableForAccess(nameof(SetStringToIntMap), variableName, global);
            if (v == null) return;
            if (!IsStringKeyFamily(v))
            {
                Debug.LogWarning($"[StoryFlow] SetStringToIntMap: map \"{variableName}\" does not have string keys.");
                return;
            }
            if (v.ValueType != StoryFlowVariableType.Integer)
            {
                Debug.LogWarning($"[StoryFlow] SetStringToIntMap: map \"{variableName}\" does not have integer values.");
                return;
            }
            bool enumKey = v.KeyType == StoryFlowVariableType.Enum;
            var entries = new List<StoryFlowMapEntry>();
            if (values != null)
            {
                foreach (var pair in values)
                    entries.Add(new StoryFlowMapEntry { Key = MakeStringKey(pair.Key, enumKey), Value = StoryFlowVariant.Int(pair.Value) });
            }
            ApplyMapSet(v, entries, global);
        }

        /// <summary>
        /// Sets a string-keyed, float-valued map variable from a <see cref="Dictionary{TKey,TValue}"/>.
        /// A null dictionary is treated as an empty map. On a missing/non-map/wrong-key/wrong-value
        /// variable, logs a warning and no-ops.
        /// </summary>
        /// <remarks>
        /// Broadcasts <c>OnVariableChanged</c> and re-renders the current dialogue node. When global is
        /// true, targets only the global scope; otherwise searches local first then global.
        /// </remarks>
        public void SetStringToFloatMap(string variableName, Dictionary<string, float> values, bool global = false)
        {
            using var mutation = BeforeHostMutation();
            var v = FindMapVariableForAccess(nameof(SetStringToFloatMap), variableName, global);
            if (v == null) return;
            if (!IsStringKeyFamily(v))
            {
                Debug.LogWarning($"[StoryFlow] SetStringToFloatMap: map \"{variableName}\" does not have string keys.");
                return;
            }
            if (v.ValueType != StoryFlowVariableType.Float)
            {
                Debug.LogWarning($"[StoryFlow] SetStringToFloatMap: map \"{variableName}\" does not have float values.");
                return;
            }
            bool enumKey = v.KeyType == StoryFlowVariableType.Enum;
            var entries = new List<StoryFlowMapEntry>();
            if (values != null)
            {
                foreach (var pair in values)
                    entries.Add(new StoryFlowMapEntry { Key = MakeStringKey(pair.Key, enumKey), Value = StoryFlowVariant.Float(pair.Value) });
            }
            ApplyMapSet(v, entries, global);
        }

        /// <summary>
        /// Sets a string-keyed, string-family-valued map variable from a <see cref="Dictionary{TKey,TValue}"/>.
        /// Values are stored verbatim via the value type's storage path (enum values via the enum path,
        /// string/image/audio/character via the string path), matching the typed array setters and the
        /// editor importer; resolution happens later at read time. A null dictionary is treated as an
        /// empty map. On a missing/non-map/wrong-key/wrong-value variable, logs a warning and no-ops.
        /// </summary>
        /// <remarks>
        /// Broadcasts <c>OnVariableChanged</c> and re-renders the current dialogue node. When global is
        /// true, targets only the global scope; otherwise searches local first then global.
        /// <para>
        /// Localization: for string/enum values, pass strings-table keys to keep them translatable;
        /// raw display text bypasses the table and will not be re-translated. Image/audio/character
        /// values are asset keys / character paths.
        /// </para>
        /// </remarks>
        public void SetStringToStringMap(string variableName, Dictionary<string, string> values, bool global = false)
        {
            using var mutation = BeforeHostMutation();
            var v = FindMapVariableForAccess(nameof(SetStringToStringMap), variableName, global);
            if (v == null) return;
            if (!IsStringKeyFamily(v))
            {
                Debug.LogWarning($"[StoryFlow] SetStringToStringMap: map \"{variableName}\" does not have string keys.");
                return;
            }
            if (!IsStringValueFamily(v.ValueType))
            {
                Debug.LogWarning($"[StoryFlow] SetStringToStringMap: map \"{variableName}\" does not have string-family values.");
                return;
            }
            bool enumKey = v.KeyType == StoryFlowVariableType.Enum;
            var entries = new List<StoryFlowMapEntry>();
            if (values != null)
            {
                foreach (var pair in values)
                    entries.Add(new StoryFlowMapEntry
                    {
                        Key = MakeStringKey(pair.Key, enumKey),
                        Value = MakeStringValue(pair.Value, v.ValueType)
                    });
            }
            ApplyMapSet(v, entries, global);
        }

        /// <summary>
        /// Sets an integer-keyed, boolean-valued map variable from a <see cref="Dictionary{TKey,TValue}"/>.
        /// A null dictionary is treated as an empty map. On a missing/non-map/wrong-key/wrong-value
        /// variable, logs a warning and no-ops.
        /// </summary>
        /// <remarks>
        /// Broadcasts <c>OnVariableChanged</c> and re-renders the current dialogue node. When global is
        /// true, targets only the global scope; otherwise searches local first then global.
        /// </remarks>
        public void SetIntToBoolMap(string variableName, Dictionary<int, bool> values, bool global = false)
        {
            using var mutation = BeforeHostMutation();
            var v = FindMapVariableForAccess(nameof(SetIntToBoolMap), variableName, global);
            if (v == null) return;
            if (v.KeyType != StoryFlowVariableType.Integer)
            {
                Debug.LogWarning($"[StoryFlow] SetIntToBoolMap: map \"{variableName}\" does not have integer keys.");
                return;
            }
            if (v.ValueType != StoryFlowVariableType.Boolean)
            {
                Debug.LogWarning($"[StoryFlow] SetIntToBoolMap: map \"{variableName}\" does not have boolean values.");
                return;
            }
            var entries = new List<StoryFlowMapEntry>();
            if (values != null)
            {
                foreach (var pair in values)
                    entries.Add(new StoryFlowMapEntry { Key = StoryFlowVariant.Int(pair.Key), Value = StoryFlowVariant.Bool(pair.Value) });
            }
            ApplyMapSet(v, entries, global);
        }

        /// <summary>
        /// Sets an integer-keyed, integer-valued map variable from a <see cref="Dictionary{TKey,TValue}"/>.
        /// A null dictionary is treated as an empty map. On a missing/non-map/wrong-key/wrong-value
        /// variable, logs a warning and no-ops.
        /// </summary>
        /// <remarks>
        /// Broadcasts <c>OnVariableChanged</c> and re-renders the current dialogue node. When global is
        /// true, targets only the global scope; otherwise searches local first then global.
        /// </remarks>
        public void SetIntToIntMap(string variableName, Dictionary<int, int> values, bool global = false)
        {
            using var mutation = BeforeHostMutation();
            var v = FindMapVariableForAccess(nameof(SetIntToIntMap), variableName, global);
            if (v == null) return;
            if (v.KeyType != StoryFlowVariableType.Integer)
            {
                Debug.LogWarning($"[StoryFlow] SetIntToIntMap: map \"{variableName}\" does not have integer keys.");
                return;
            }
            if (v.ValueType != StoryFlowVariableType.Integer)
            {
                Debug.LogWarning($"[StoryFlow] SetIntToIntMap: map \"{variableName}\" does not have integer values.");
                return;
            }
            var entries = new List<StoryFlowMapEntry>();
            if (values != null)
            {
                foreach (var pair in values)
                    entries.Add(new StoryFlowMapEntry { Key = StoryFlowVariant.Int(pair.Key), Value = StoryFlowVariant.Int(pair.Value) });
            }
            ApplyMapSet(v, entries, global);
        }

        /// <summary>
        /// Sets an integer-keyed, float-valued map variable from a <see cref="Dictionary{TKey,TValue}"/>.
        /// A null dictionary is treated as an empty map. On a missing/non-map/wrong-key/wrong-value
        /// variable, logs a warning and no-ops.
        /// </summary>
        /// <remarks>
        /// Broadcasts <c>OnVariableChanged</c> and re-renders the current dialogue node. When global is
        /// true, targets only the global scope; otherwise searches local first then global.
        /// </remarks>
        public void SetIntToFloatMap(string variableName, Dictionary<int, float> values, bool global = false)
        {
            using var mutation = BeforeHostMutation();
            var v = FindMapVariableForAccess(nameof(SetIntToFloatMap), variableName, global);
            if (v == null) return;
            if (v.KeyType != StoryFlowVariableType.Integer)
            {
                Debug.LogWarning($"[StoryFlow] SetIntToFloatMap: map \"{variableName}\" does not have integer keys.");
                return;
            }
            if (v.ValueType != StoryFlowVariableType.Float)
            {
                Debug.LogWarning($"[StoryFlow] SetIntToFloatMap: map \"{variableName}\" does not have float values.");
                return;
            }
            var entries = new List<StoryFlowMapEntry>();
            if (values != null)
            {
                foreach (var pair in values)
                    entries.Add(new StoryFlowMapEntry { Key = StoryFlowVariant.Int(pair.Key), Value = StoryFlowVariant.Float(pair.Value) });
            }
            ApplyMapSet(v, entries, global);
        }

        /// <summary>
        /// Sets an integer-keyed, string-family-valued map variable from a <see cref="Dictionary{TKey,TValue}"/>.
        /// Values are stored verbatim via the value type's storage path (enum via the enum path,
        /// string/image/audio/character via the string path); resolution happens later at read time.
        /// A null dictionary is treated as an empty map. On a missing/non-map/wrong-key/wrong-value
        /// variable, logs a warning and no-ops.
        /// </summary>
        /// <remarks>
        /// Broadcasts <c>OnVariableChanged</c> and re-renders the current dialogue node. When global is
        /// true, targets only the global scope; otherwise searches local first then global.
        /// </remarks>
        public void SetIntToStringMap(string variableName, Dictionary<int, string> values, bool global = false)
        {
            using var mutation = BeforeHostMutation();
            var v = FindMapVariableForAccess(nameof(SetIntToStringMap), variableName, global);
            if (v == null) return;
            if (v.KeyType != StoryFlowVariableType.Integer)
            {
                Debug.LogWarning($"[StoryFlow] SetIntToStringMap: map \"{variableName}\" does not have integer keys.");
                return;
            }
            if (!IsStringValueFamily(v.ValueType))
            {
                Debug.LogWarning($"[StoryFlow] SetIntToStringMap: map \"{variableName}\" does not have string-family values.");
                return;
            }
            var entries = new List<StoryFlowMapEntry>();
            if (values != null)
            {
                foreach (var pair in values)
                    entries.Add(new StoryFlowMapEntry
                    {
                        Key = StoryFlowVariant.Int(pair.Key),
                        Value = MakeStringValue(pair.Value, v.ValueType)
                    });
            }
            ApplyMapSet(v, entries, global);
        }

        // Builds a key variant for the string key family: enum keys go through the enum path,
        // plain string keys through the string path (matching the importer/array-setter split).
        private static StoryFlowVariant MakeStringKey(string key, bool enumKey)
            => enumKey ? StoryFlowVariant.Enum(key ?? "") : StoryFlowVariant.String(key ?? "");

        // Builds a string-family value variant typed to the declared value type. Enum values use
        // the enum path; string/image/audio/character all store the text in StringValue.
        private static StoryFlowVariant MakeStringValue(string value, StoryFlowVariableType valueType)
        {
            if (valueType == StoryFlowVariableType.Enum)
                return StoryFlowVariant.Enum(value ?? "");
            return new StoryFlowVariant { Type = valueType, StringValue = value ?? "" };
        }

        // Shared tail for the typed map setters: assigns the ordered entry list, recomputes the
        // global/local scope, broadcasts the change, and refreshes the current dialogue — exactly
        // like the typed array setters' tail (variable.Value.ArrayValue = ...; broadcast; refresh).
        private void ApplyMapSet(StoryFlowVariable variable, List<StoryFlowMapEntry> entries, bool global)
        {
            variable.Value.SetMap(entries);
            bool isGlobal = _context == null || _context.IsGlobal(variable);
            BroadcastVariableChanged(variable, isGlobal);
            RefreshCurrentDialogueAfterArraySet();
        }

        /// <summary>
        /// Reads a script or global variable of type character-array and returns the character
        /// paths stored in it. Each path is suitable for <see cref="GetCharacter"/>,
        /// <see cref="GetCharacterVariable"/>, and <see cref="GetCharacterPortrait"/>.
        /// </summary>
        /// <remarks>
        /// This reads a <em>script variable whose element type is character</em>, which is distinct
        /// from <see cref="GetCharacterVariable"/>, which reads a variable that lives <em>on</em> a
        /// character. Returns an empty list with a warning when the variable is missing, not an
        /// array, or not a character array.
        /// </remarks>
        public List<string> GetCharacterArrayVariable(string variableName)
        {
            var out_ = new List<string>();
            var variable = FindVariableByName(variableName, false);
            if (variable == null)
            {
                Debug.LogWarning($"[StoryFlow] GetCharacterArrayVariable: variable \"{variableName}\" not found.");
                return out_;
            }
            if (!variable.IsArray)
            {
                Debug.LogWarning($"[StoryFlow] GetCharacterArrayVariable: variable \"{variableName}\" is not an array.");
                return out_;
            }
            if (variable.Type != StoryFlowVariableType.Character)
            {
                Debug.LogWarning($"[StoryFlow] GetCharacterArrayVariable: variable \"{variableName}\" is not a character array.");
                return out_;
            }

            var array = variable.Value?.ArrayValue;
            if (array == null) return out_;
            foreach (var item in array)
            {
                if (item != null)
                    out_.Add(item.StringValue ?? "");
            }
            return out_;
        }

        /// <summary>
        /// Sets a boolean array variable by its display name.
        /// </summary>
        /// <param name="variableName">Display name of the array variable.</param>
        /// <param name="values">New element values. A null list is treated as an empty array.</param>
        /// <param name="global">When true, targets only the global scope; otherwise searches local first then global.</param>
        /// <remarks>
        /// Broadcasts <c>OnVariableChanged</c> and re-renders the current dialogue node so option
        /// visibility and text interpolation refresh — callers do not need to trigger anything manually.
        /// </remarks>
        public void SetBoolArrayVariable(string variableName, List<bool> values, bool global = false)
        {
            using var mutation = BeforeHostMutation();
            var variable = FindVariableByName(variableName, global);
            if (variable == null)
            {
                Debug.LogWarning($"[StoryFlow] SetBoolArrayVariable: variable \"{variableName}\" not found.");
                return;
            }

            var newArray = new List<StoryFlowVariant>();
            if (values != null)
            {
                foreach (var b in values)
                {
                    newArray.Add(new StoryFlowVariant
                    {
                        Type = StoryFlowVariableType.Boolean,
                        BoolValue = b
                    });
                }
            }

            variable.Value.ArrayValue = newArray;
            bool isGlobal = _context == null || _context.IsGlobal(variable);
            BroadcastVariableChanged(variable, isGlobal);

            RefreshCurrentDialogueAfterArraySet();
        }

        /// <summary>
        /// Sets an integer array variable by its display name.
        /// </summary>
        /// <param name="variableName">Display name of the array variable.</param>
        /// <param name="values">New element values. A null list is treated as an empty array.</param>
        /// <param name="global">When true, targets only the global scope; otherwise searches local first then global.</param>
        /// <remarks>
        /// Broadcasts <c>OnVariableChanged</c> and re-renders the current dialogue node so option
        /// visibility and text interpolation refresh — callers do not need to trigger anything manually.
        /// </remarks>
        public void SetIntArrayVariable(string variableName, List<int> values, bool global = false)
        {
            using var mutation = BeforeHostMutation();
            var variable = FindVariableByName(variableName, global);
            if (variable == null)
            {
                Debug.LogWarning($"[StoryFlow] SetIntArrayVariable: variable \"{variableName}\" not found.");
                return;
            }

            var newArray = new List<StoryFlowVariant>();
            if (values != null)
            {
                foreach (var i in values)
                {
                    newArray.Add(new StoryFlowVariant
                    {
                        Type = StoryFlowVariableType.Integer,
                        IntValue = i
                    });
                }
            }

            variable.Value.ArrayValue = newArray;
            bool isGlobal = _context == null || _context.IsGlobal(variable);
            BroadcastVariableChanged(variable, isGlobal);

            RefreshCurrentDialogueAfterArraySet();
        }

        /// <summary>
        /// Sets a float array variable by its display name.
        /// </summary>
        /// <param name="variableName">Display name of the array variable.</param>
        /// <param name="values">New element values. A null list is treated as an empty array.</param>
        /// <param name="global">When true, targets only the global scope; otherwise searches local first then global.</param>
        /// <remarks>
        /// Broadcasts <c>OnVariableChanged</c> and re-renders the current dialogue node so option
        /// visibility and text interpolation refresh — callers do not need to trigger anything manually.
        /// </remarks>
        public void SetFloatArrayVariable(string variableName, List<float> values, bool global = false)
        {
            using var mutation = BeforeHostMutation();
            var variable = FindVariableByName(variableName, global);
            if (variable == null)
            {
                Debug.LogWarning($"[StoryFlow] SetFloatArrayVariable: variable \"{variableName}\" not found.");
                return;
            }

            var newArray = new List<StoryFlowVariant>();
            if (values != null)
            {
                foreach (var f in values)
                {
                    newArray.Add(new StoryFlowVariant
                    {
                        Type = StoryFlowVariableType.Float,
                        FloatValue = f
                    });
                }
            }

            variable.Value.ArrayValue = newArray;
            bool isGlobal = _context == null || _context.IsGlobal(variable);
            BroadcastVariableChanged(variable, isGlobal);

            RefreshCurrentDialogueAfterArraySet();
        }

        /// <summary>
        /// Sets a string array variable by its display name. Pass raw runtime strings — they are
        /// stored as-is and round-tripped cleanly through <see cref="GetArrayVariable"/>.
        /// </summary>
        /// <param name="variableName">Display name of the array variable.</param>
        /// <param name="values">New element values. A null list is treated as an empty array.</param>
        /// <param name="global">When true, targets only the global scope; otherwise searches local first then global.</param>
        /// <remarks>
        /// Broadcasts <c>OnVariableChanged</c> and re-renders the current dialogue node so option
        /// visibility and text interpolation refresh — callers do not need to trigger anything manually.
        /// <para>
        /// Localization: stored values are language-locked. They bypass the strings table and will
        /// not be re-translated when <see cref="LanguageCode"/> changes. Prefer this for IDs, flags,
        /// or player input; for translatable display text, set the value at the editor variable
        /// default and leave it for the strings table to resolve.
        /// </para>
        /// </remarks>
        public void SetStringArrayVariable(string variableName, List<string> values, bool global = false)
        {
            using var mutation = BeforeHostMutation();
            var variable = FindVariableByName(variableName, global);
            if (variable == null)
            {
                Debug.LogWarning($"[StoryFlow] SetStringArrayVariable: variable \"{variableName}\" not found.");
                return;
            }

            var newArray = new List<StoryFlowVariant>();
            if (values != null)
            {
                foreach (var s in values)
                {
                    newArray.Add(new StoryFlowVariant
                    {
                        Type = StoryFlowVariableType.String,
                        IsLiteralString = true,
                        StringValue = s ?? ""
                    });
                }
            }

            variable.Value.ArrayValue = newArray;
            bool isGlobal = _context == null || _context.IsGlobal(variable);
            BroadcastVariableChanged(variable, isGlobal);

            RefreshCurrentDialogueAfterArraySet();
        }

        /// <summary>
        /// Sets an enum array variable by its display name.
        /// </summary>
        /// <param name="variableName">Display name of the array variable.</param>
        /// <param name="values">New element values (enum option strings). A null list is treated as an empty array.</param>
        /// <param name="global">When true, targets only the global scope; otherwise searches local first then global.</param>
        /// <remarks>
        /// Broadcasts <c>OnVariableChanged</c> and re-renders the current dialogue node so option
        /// visibility and text interpolation refresh — callers do not need to trigger anything manually.
        /// <para>
        /// Localization: stored values are language-locked. They bypass the strings table and will
        /// not be re-translated when <see cref="LanguageCode"/> changes. Enum values are typically
        /// code-like identifiers, so this rarely matters in practice.
        /// </para>
        /// </remarks>
        public void SetEnumArrayVariable(string variableName, List<string> values, bool global = false)
        {
            using var mutation = BeforeHostMutation();
            var variable = FindVariableByName(variableName, global);
            if (variable == null)
            {
                Debug.LogWarning($"[StoryFlow] SetEnumArrayVariable: variable \"{variableName}\" not found.");
                return;
            }

            var newArray = new List<StoryFlowVariant>();
            if (values != null)
            {
                foreach (var e in values)
                {
                    newArray.Add(new StoryFlowVariant
                    {
                        Type = StoryFlowVariableType.Enum,
                        EnumValue = e ?? ""
                    });
                }
            }

            variable.Value.ArrayValue = newArray;
            bool isGlobal = _context == null || _context.IsGlobal(variable);
            BroadcastVariableChanged(variable, isGlobal);

            RefreshCurrentDialogueAfterArraySet();
        }

        /// <summary>
        /// Sets an image array variable by its display name. Each entry is the asset key used by
        /// the runtime to resolve a Unity sprite via <see cref="ResolveAsset{T}"/>.
        /// </summary>
        /// <param name="variableName">Display name of the array variable.</param>
        /// <param name="assetKeys">New asset keys. A null list is treated as an empty array.</param>
        /// <param name="global">When true, targets only the global scope; otherwise searches local first then global.</param>
        /// <remarks>
        /// Broadcasts <c>OnVariableChanged</c> and re-renders the current dialogue node so option
        /// visibility and text interpolation refresh — callers do not need to trigger anything manually.
        /// </remarks>
        public void SetImageArrayVariable(string variableName, List<string> assetKeys, bool global = false)
        {
            using var mutation = BeforeHostMutation();
            var variable = FindVariableByName(variableName, global);
            if (variable == null)
            {
                Debug.LogWarning($"[StoryFlow] SetImageArrayVariable: variable \"{variableName}\" not found.");
                return;
            }

            var newArray = new List<StoryFlowVariant>();
            if (assetKeys != null)
            {
                foreach (var key in assetKeys)
                {
                    newArray.Add(new StoryFlowVariant
                    {
                        Type = StoryFlowVariableType.Image,
                        StringValue = key ?? ""
                    });
                }
            }

            variable.Value.ArrayValue = newArray;
            bool isGlobal = _context == null || _context.IsGlobal(variable);
            BroadcastVariableChanged(variable, isGlobal);

            RefreshCurrentDialogueAfterArraySet();
        }

        /// <summary>
        /// Sets an audio array variable by its display name. Each entry is the asset key used by
        /// the runtime to resolve a Unity AudioClip via <see cref="ResolveAsset{T}"/>.
        /// </summary>
        /// <param name="variableName">Display name of the array variable.</param>
        /// <param name="assetKeys">New asset keys. A null list is treated as an empty array.</param>
        /// <param name="global">When true, targets only the global scope; otherwise searches local first then global.</param>
        /// <remarks>
        /// Broadcasts <c>OnVariableChanged</c> and re-renders the current dialogue node so option
        /// visibility and text interpolation refresh — callers do not need to trigger anything manually.
        /// </remarks>
        public void SetAudioArrayVariable(string variableName, List<string> assetKeys, bool global = false)
        {
            using var mutation = BeforeHostMutation();
            var variable = FindVariableByName(variableName, global);
            if (variable == null)
            {
                Debug.LogWarning($"[StoryFlow] SetAudioArrayVariable: variable \"{variableName}\" not found.");
                return;
            }

            var newArray = new List<StoryFlowVariant>();
            if (assetKeys != null)
            {
                foreach (var key in assetKeys)
                {
                    newArray.Add(new StoryFlowVariant
                    {
                        Type = StoryFlowVariableType.Audio,
                        StringValue = key ?? ""
                    });
                }
            }

            variable.Value.ArrayValue = newArray;
            bool isGlobal = _context == null || _context.IsGlobal(variable);
            BroadcastVariableChanged(variable, isGlobal);

            RefreshCurrentDialogueAfterArraySet();
        }

        /// <summary>
        /// Sets a character array variable by its display name. Each entry is the character path
        /// used by the runtime to resolve character data via <see cref="GetCharacterVariable"/>.
        /// </summary>
        /// <param name="variableName">Display name of the array variable.</param>
        /// <param name="characterPaths">New character paths. A null list is treated as an empty array.</param>
        /// <param name="global">When true, targets only the global scope; otherwise searches local first then global.</param>
        /// <remarks>
        /// Broadcasts <c>OnVariableChanged</c> and re-renders the current dialogue node so option
        /// visibility and text interpolation refresh — callers do not need to trigger anything manually.
        /// </remarks>
        public void SetCharacterArrayVariable(string variableName, List<string> characterPaths, bool global = false)
        {
            using var mutation = BeforeHostMutation();
            var variable = FindVariableByName(variableName, global);
            if (variable == null)
            {
                Debug.LogWarning($"[StoryFlow] SetCharacterArrayVariable: variable \"{variableName}\" not found.");
                return;
            }

            var newArray = new List<StoryFlowVariant>();
            if (characterPaths != null)
            {
                foreach (var path in characterPaths)
                {
                    newArray.Add(new StoryFlowVariant
                    {
                        Type = StoryFlowVariableType.Character,
                        StringValue = path ?? ""
                    });
                }
            }

            variable.Value.ArrayValue = newArray;
            bool isGlobal = _context == null || _context.IsGlobal(variable);
            BroadcastVariableChanged(variable, isGlobal);

            RefreshCurrentDialogueAfterArraySet();
        }

        /// <summary>
        /// Appends a boolean to a boolean array variable by its display name.
        /// </summary>
        /// <param name="variableName">Display name of the array variable.</param>
        /// <param name="value">Element to append at the end of the array.</param>
        /// <param name="global">When true, targets only the global scope; otherwise searches local first then global.</param>
        /// <remarks>
        /// Broadcasts <c>OnVariableChanged</c> and re-renders the current dialogue node so option
        /// visibility and text interpolation refresh — callers do not need to trigger anything manually.
        /// </remarks>
        public void AddBoolArrayElement(string variableName, bool value, bool global = false)
        {
            using var mutation = BeforeHostMutation();
            var variable = FindVariableByName(variableName, global);
            if (variable == null)
            {
                Debug.LogWarning($"[StoryFlow] AddBoolArrayElement: variable \"{variableName}\" not found.");
                return;
            }

            if (variable.Value.ArrayValue == null)
                variable.Value.ArrayValue = new List<StoryFlowVariant>();

            variable.Value.ArrayValue.Add(new StoryFlowVariant
            {
                Type = StoryFlowVariableType.Boolean,
                BoolValue = value
            });

            bool isGlobal = _context == null || _context.IsGlobal(variable);
            BroadcastVariableChanged(variable, isGlobal);

            RefreshCurrentDialogueAfterArraySet();
        }

        /// <summary>
        /// Appends an integer to an integer array variable by its display name.
        /// </summary>
        /// <param name="variableName">Display name of the array variable.</param>
        /// <param name="value">Element to append at the end of the array.</param>
        /// <param name="global">When true, targets only the global scope; otherwise searches local first then global.</param>
        /// <remarks>
        /// Broadcasts <c>OnVariableChanged</c> and re-renders the current dialogue node so option
        /// visibility and text interpolation refresh — callers do not need to trigger anything manually.
        /// </remarks>
        public void AddIntArrayElement(string variableName, int value, bool global = false)
        {
            using var mutation = BeforeHostMutation();
            var variable = FindVariableByName(variableName, global);
            if (variable == null)
            {
                Debug.LogWarning($"[StoryFlow] AddIntArrayElement: variable \"{variableName}\" not found.");
                return;
            }

            if (variable.Value.ArrayValue == null)
                variable.Value.ArrayValue = new List<StoryFlowVariant>();

            variable.Value.ArrayValue.Add(new StoryFlowVariant
            {
                Type = StoryFlowVariableType.Integer,
                IntValue = value
            });

            bool isGlobal = _context == null || _context.IsGlobal(variable);
            BroadcastVariableChanged(variable, isGlobal);

            RefreshCurrentDialogueAfterArraySet();
        }

        /// <summary>
        /// Appends a float to a float array variable by its display name.
        /// </summary>
        /// <param name="variableName">Display name of the array variable.</param>
        /// <param name="value">Element to append at the end of the array.</param>
        /// <param name="global">When true, targets only the global scope; otherwise searches local first then global.</param>
        /// <remarks>
        /// Broadcasts <c>OnVariableChanged</c> and re-renders the current dialogue node so option
        /// visibility and text interpolation refresh — callers do not need to trigger anything manually.
        /// </remarks>
        public void AddFloatArrayElement(string variableName, float value, bool global = false)
        {
            using var mutation = BeforeHostMutation();
            var variable = FindVariableByName(variableName, global);
            if (variable == null)
            {
                Debug.LogWarning($"[StoryFlow] AddFloatArrayElement: variable \"{variableName}\" not found.");
                return;
            }

            if (variable.Value.ArrayValue == null)
                variable.Value.ArrayValue = new List<StoryFlowVariant>();

            variable.Value.ArrayValue.Add(new StoryFlowVariant
            {
                Type = StoryFlowVariableType.Float,
                FloatValue = value
            });

            bool isGlobal = _context == null || _context.IsGlobal(variable);
            BroadcastVariableChanged(variable, isGlobal);

            RefreshCurrentDialogueAfterArraySet();
        }

        /// <summary>
        /// Appends a string to a string array variable by its display name. Pass a raw runtime
        /// string — it is stored as-is and round-tripped cleanly through <see cref="GetArrayVariable"/>.
        /// </summary>
        /// <param name="variableName">Display name of the array variable.</param>
        /// <param name="value">Element to append at the end of the array.</param>
        /// <param name="global">When true, targets only the global scope; otherwise searches local first then global.</param>
        /// <remarks>
        /// Broadcasts <c>OnVariableChanged</c> and re-renders the current dialogue node so option
        /// visibility and text interpolation refresh — callers do not need to trigger anything manually.
        /// <para>
        /// Localization: stored values are language-locked. They bypass the strings table and will
        /// not be re-translated when <see cref="LanguageCode"/> changes. Prefer this for IDs, flags,
        /// or player input; for translatable display text, set the value at the editor variable
        /// default and leave it for the strings table to resolve.
        /// </para>
        /// </remarks>
        public void AddStringArrayElement(string variableName, string value, bool global = false)
        {
            using var mutation = BeforeHostMutation();
            var variable = FindVariableByName(variableName, global);
            if (variable == null)
            {
                Debug.LogWarning($"[StoryFlow] AddStringArrayElement: variable \"{variableName}\" not found.");
                return;
            }

            if (variable.Value.ArrayValue == null)
                variable.Value.ArrayValue = new List<StoryFlowVariant>();

            variable.Value.ArrayValue.Add(new StoryFlowVariant
            {
                Type = StoryFlowVariableType.String,
                IsLiteralString = true,
                StringValue = value ?? ""
            });

            bool isGlobal = _context == null || _context.IsGlobal(variable);
            BroadcastVariableChanged(variable, isGlobal);

            RefreshCurrentDialogueAfterArraySet();
        }

        /// <summary>
        /// Appends an enum option to an enum array variable by its display name.
        /// </summary>
        /// <param name="variableName">Display name of the array variable.</param>
        /// <param name="value">Element to append at the end of the array (enum option string).</param>
        /// <param name="global">When true, targets only the global scope; otherwise searches local first then global.</param>
        /// <remarks>
        /// Broadcasts <c>OnVariableChanged</c> and re-renders the current dialogue node so option
        /// visibility and text interpolation refresh — callers do not need to trigger anything manually.
        /// <para>
        /// Localization: stored values are language-locked. They bypass the strings table and will
        /// not be re-translated when <see cref="LanguageCode"/> changes. Enum values are typically
        /// code-like identifiers, so this rarely matters in practice.
        /// </para>
        /// </remarks>
        public void AddEnumArrayElement(string variableName, string value, bool global = false)
        {
            using var mutation = BeforeHostMutation();
            var variable = FindVariableByName(variableName, global);
            if (variable == null)
            {
                Debug.LogWarning($"[StoryFlow] AddEnumArrayElement: variable \"{variableName}\" not found.");
                return;
            }

            if (variable.Value.ArrayValue == null)
                variable.Value.ArrayValue = new List<StoryFlowVariant>();

            variable.Value.ArrayValue.Add(new StoryFlowVariant
            {
                Type = StoryFlowVariableType.Enum,
                EnumValue = value ?? ""
            });

            bool isGlobal = _context == null || _context.IsGlobal(variable);
            BroadcastVariableChanged(variable, isGlobal);

            RefreshCurrentDialogueAfterArraySet();
        }

        /// <summary>
        /// Appends an asset key to an image array variable by its display name. The key is the
        /// identifier the runtime uses to resolve a Unity sprite via <see cref="ResolveAsset{T}"/>.
        /// </summary>
        /// <param name="variableName">Display name of the array variable.</param>
        /// <param name="assetKey">Asset key to append at the end of the array.</param>
        /// <param name="global">When true, targets only the global scope; otherwise searches local first then global.</param>
        /// <remarks>
        /// Broadcasts <c>OnVariableChanged</c> and re-renders the current dialogue node so option
        /// visibility and text interpolation refresh — callers do not need to trigger anything manually.
        /// </remarks>
        public void AddImageArrayElement(string variableName, string assetKey, bool global = false)
        {
            using var mutation = BeforeHostMutation();
            var variable = FindVariableByName(variableName, global);
            if (variable == null)
            {
                Debug.LogWarning($"[StoryFlow] AddImageArrayElement: variable \"{variableName}\" not found.");
                return;
            }

            if (variable.Value.ArrayValue == null)
                variable.Value.ArrayValue = new List<StoryFlowVariant>();

            variable.Value.ArrayValue.Add(new StoryFlowVariant
            {
                Type = StoryFlowVariableType.Image,
                StringValue = assetKey ?? ""
            });

            bool isGlobal = _context == null || _context.IsGlobal(variable);
            BroadcastVariableChanged(variable, isGlobal);

            RefreshCurrentDialogueAfterArraySet();
        }

        /// <summary>
        /// Appends an asset key to an audio array variable by its display name. The key is the
        /// identifier the runtime uses to resolve a Unity AudioClip via <see cref="ResolveAsset{T}"/>.
        /// </summary>
        /// <param name="variableName">Display name of the array variable.</param>
        /// <param name="assetKey">Asset key to append at the end of the array.</param>
        /// <param name="global">When true, targets only the global scope; otherwise searches local first then global.</param>
        /// <remarks>
        /// Broadcasts <c>OnVariableChanged</c> and re-renders the current dialogue node so option
        /// visibility and text interpolation refresh — callers do not need to trigger anything manually.
        /// </remarks>
        public void AddAudioArrayElement(string variableName, string assetKey, bool global = false)
        {
            using var mutation = BeforeHostMutation();
            var variable = FindVariableByName(variableName, global);
            if (variable == null)
            {
                Debug.LogWarning($"[StoryFlow] AddAudioArrayElement: variable \"{variableName}\" not found.");
                return;
            }

            if (variable.Value.ArrayValue == null)
                variable.Value.ArrayValue = new List<StoryFlowVariant>();

            variable.Value.ArrayValue.Add(new StoryFlowVariant
            {
                Type = StoryFlowVariableType.Audio,
                StringValue = assetKey ?? ""
            });

            bool isGlobal = _context == null || _context.IsGlobal(variable);
            BroadcastVariableChanged(variable, isGlobal);

            RefreshCurrentDialogueAfterArraySet();
        }

        /// <summary>
        /// Appends a character path to a character array variable by its display name. The path
        /// is the identifier the runtime uses to resolve character data via <see cref="GetCharacterVariable"/>.
        /// </summary>
        /// <param name="variableName">Display name of the array variable.</param>
        /// <param name="characterPath">Character path to append at the end of the array.</param>
        /// <param name="global">When true, targets only the global scope; otherwise searches local first then global.</param>
        /// <remarks>
        /// Broadcasts <c>OnVariableChanged</c> and re-renders the current dialogue node so option
        /// visibility and text interpolation refresh — callers do not need to trigger anything manually.
        /// </remarks>
        public void AddCharacterArrayElement(string variableName, string characterPath, bool global = false)
        {
            using var mutation = BeforeHostMutation();
            var variable = FindVariableByName(variableName, global);
            if (variable == null)
            {
                Debug.LogWarning($"[StoryFlow] AddCharacterArrayElement: variable \"{variableName}\" not found.");
                return;
            }

            if (variable.Value.ArrayValue == null)
                variable.Value.ArrayValue = new List<StoryFlowVariant>();

            variable.Value.ArrayValue.Add(new StoryFlowVariant
            {
                Type = StoryFlowVariableType.Character,
                StringValue = characterPath ?? ""
            });

            bool isGlobal = _context == null || _context.IsGlobal(variable);
            BroadcastVariableChanged(variable, isGlobal);

            RefreshCurrentDialogueAfterArraySet();
        }

        // Re-renders the current dialogue node after a public Set*ArrayVariable / Add*ArrayElement
        // call so that option visibility and text interpolation pick up the new array values.
        // Mirrors the fallthrough in BooleanNodeHandler.SetNodeFallthrough but calls ProcessNode
        // directly because the public setter runs outside the iterative ProcessNode loop. The
        // re-entry guard prevents recursion when the setter is called from inside OnDialogueUpdated.
        // Clears all node CachedOutput values so option-visibility conditions that read array
        // length or findIn*Array indices via integer/float comparison chains see fresh values
        // rather than caches from the previous render. ProcessBooleanChain only walks boolean
        // chains, so without this clear, integer/float caches downstream of comparisons leak
        // stale results between renders.
        private void RefreshCurrentDialogueAfterArraySet()
        {
            if (_isRefreshingDialogue) return;
            if (_context == null || string.IsNullOrEmpty(_context.LastDialogueNodeId)) return;

            var dialogueNode = _context.CurrentScript?.GetNode(_context.LastDialogueNodeId);
            if (dialogueNode == null) return;

            _context.ClearNodeRuntimeStates();
            _context.EnteringDialogueViaEdge = false;
            _isRefreshingDialogue = true;
            try { ProcessNode(dialogueNode); }
            finally { _isRefreshingDialogue = false; }
        }

        /// <summary>
        /// Clears all cached node runtime states and re-initializes local variables
        /// from the current script asset.
        /// </summary>
        public void ResetVariables()
        {
            using var mutation = BeforeHostMutation();
            _context?.ClearNodeRuntimeStates();

            // Re-initialize local variables from the current script
            if (_context?.CurrentScript != null)
            {
                var script = _context.CurrentScript;
                if (script.Variables != null)
                {
                    foreach (var kvp in script.Variables)
                    {
                        if (_context.LocalVariables.TryGetValue(kvp.Key, out var localVar))
                        {
                            localVar.Value = new StoryFlowVariant(kvp.Value.Value);
                        }
                    }
                    _context.InvalidateLocalNameIndex();
                }
            }
        }

        /// <summary>
        /// Looks up a localized string using the component's LanguageCode.
        /// </summary>
        public string GetLocalizedString(string key)
        {
            return ResolveString(key);
        }

        // =====================================================================
        // Internal Node Processing (called by node handlers / dispatcher)
        // =====================================================================

        /// <summary>
        /// Iterative entry point for node processing. Runs a while-loop that
        /// dispatches nodes one at a time until a handler signals a pause
        /// (dialogue waiting, end reached, error) or no next node is set.
        /// </summary>
        internal void ProcessNode(StoryFlowNode node)
        {
            var controller = rollback;
            controller?.EnterExecution();
            dialogueWalks++;
            try { ProcessNodeCore(node); }
            finally
            {
                dialogueWalks--;
                controller?.ExitExecution();
                // Once the outermost walk is over, so OnDialogueLogChanged's observers never run mid-walk
                PublishDialogueLog();
            }
        }

        // Upper bound on the nodes one walk may process when its loops keep making progress.
        private const int MaxProcessedNodes = 1000000;

        private void ProcessNodeCore(StoryFlowNode node)
        {
            if (node == null)
            {
                BroadcastError("ProcessNode called with null node.");
                return;
            }

            if (!_isDialogueActive || _context == null) return;
            if (_context.IsPaused) return;

            var context = _context;
            _context.NextNode = node;
            _context.ShouldPause = false;
            int iterationCount = 0, totalCount = 0;
            long loopSteps = context.LoopSteps;

            while (_context.NextNode != null && !_context.ShouldPause)
            {
                var current = _context.NextNode;
                _context.NextNode = null;

                // A ForEach that moved on to its next element is progress, not a runaway walk: the
                // guard counts the nodes since the last such step, under a total that still stops a
                // graph that re-enters its loops forever.
                if (loopSteps != _context.LoopSteps) { loopSteps = _context.LoopSteps; iterationCount = 0; }
                iterationCount++; totalCount++;
                if (iterationCount > StoryFlowExecutionContext.MaxProcessingDepth || totalCount > MaxProcessedNodes)
                {
                    BroadcastError($"Processing depth exceeded {StoryFlowExecutionContext.MaxProcessingDepth}. " +
                                   "Possible infinite loop detected. Stopping dialogue.");
                    StopDialogue();
                    return;
                }

                _context.CurrentNodeId = current.Id;

                // Trace: log every node that enters the processing loop.
                // Trace parity: the HTML runtime never processes start nodes — every
                // entry point (initial load, runScript, flows) follows the edge out of
                // node "0" and processes its TARGET directly, so HTML traces contain no
                // start hop. Unity routes through the start node; suppress its NODE line
                // (and the matching EDGE line in ProcessNextNode) so traces diff 1:1
                // against the cross-runtime map-trace-fixture.
                if (TraceEnabled && current.Type != Data.StoryFlowNodeType.Start)
                {
                    var typeName = !string.IsNullOrEmpty(current.RawType) ? current.RawType : current.Type.ToString();
                    Trace($"NODE {current.Id} {typeName}");
                }

                try
                {
                    StoryFlowNodeDispatcher.ProcessNode(this, current);
                }
                catch (System.Exception ex)
                {
                    Debug.LogException(ex);
                    BroadcastError($"Exception in node handler ({current.Type}, id: {current.Id}): {ex.Message}");
                    StopDialogue();
                    return;
                }

                // The walk ran out of connections inside a called script before that script showed a line. The
                // script ends there, as if nothing were connected after its Run Script: back in the caller a For
                // Each around the call moves on, and otherwise the walk ends there too.
                while (_context.NextNode == null && !_context.ShouldPause && ReferenceEquals(_context, context) && _isDialogueActive &&
                       !context.IsWaitingForInput && context.LoopStackDepth == 0 && string.IsNullOrEmpty(context.LastDialogueNodeId) &&
                       context.CallStackDepth > 0 && current.Type != Data.StoryFlowNodeType.Dialogue)
                {
                    ControlFlowNodeHandler.EndCalledScript(this, context);
                    EndLoopBody();
                }

                // The walk ended without reaching a line, outside any loop: the line it started from
                // stays up and keeps taking input, as in the HTML runtime. Re-render it like the Set*
                // fallthrough does.
                if (_context.NextNode == null && !_context.ShouldPause && ReferenceEquals(_context, context) && _isDialogueActive &&
                    !context.IsWaitingForInput && context.LoopStackDepth == 0 && !string.IsNullOrEmpty(context.LastDialogueNodeId) &&
                    current.Type != Data.StoryFlowNodeType.Dialogue)
                {
                    context.NextNode = context.CurrentScript?.GetNode(context.LastDialogueNodeId);
                    context.EnteringDialogueViaEdge = false;
                }
            }

            // The loop has drained: execution paused at a dialogue awaiting input, ended, or
            // hit a dead end. Signal once so listeners can react to the completed batch of
            // synchronous Set*/character changes instead of per-change mid-sequence.
            BroadcastExecutionSettled();
        }

        /// <summary>
        /// A node set up wrong runs nothing after it, so inside a ForEach body it ends the iteration,
        /// as a node with nothing connected after it does. Stopping instead would leave the loop open.
        /// </summary>
        internal void EndLoopBody()
        {
            var loop = _context?.PeekLoop();
            if (loop != null) ArrayNodeHandler.ContinueForEachLoop(this, loop.NodeId);
        }

        /// <summary>
        /// Finds the edge connected to the given source handle and sets the next node
        /// for the iterative loop to pick up.
        /// </summary>
        internal void ProcessNextNode(string sourceHandle)
        {
            if (_context == null || _context.CurrentScript == null) return;

            _context.LastSourceHandle = sourceHandle;
            var edge = _context.CurrentScript.FindEdgeBySourceHandle(sourceHandle);
            if (edge == null)
            {
                // Nothing connected. Inside a ForEach body that is a finished iteration, whichever
                // node the body ends on: the loop moves on to its next element (HTML processNextNode).
                var loop = _context.PeekLoop();
                if (loop != null) ArrayNodeHandler.ContinueForEachLoop(this, loop.NodeId);
                return;
            }

            var targetNodeId = edge.Target;
            if (string.IsNullOrEmpty(targetNodeId)) return;

            var targetNode = _context.CurrentScript.GetNode(targetNodeId);
            if (targetNode == null)
            {
                BroadcastError($"Target node not found: {targetNodeId}");
                return;
            }

            // Trace: log edge traversal.
            // Trace parity: suppress the edge OUT of a start node — the HTML runtime
            // follows it without tracing (see the matching NODE gate in ProcessNode).
            if (TraceEnabled)
            {
                var edgeSourceNode = _context.CurrentScript.GetNode(edge.Source);
                if (edgeSourceNode == null || edgeSourceNode.Type != Data.StoryFlowNodeType.Start)
                {
                    // Extract source node ID from the source handle (format: "source-{nodeId}-{suffix}")
                    var sourceNodeId = _context.CurrentNodeId ?? "";
                    Trace($"EDGE {sourceNodeId}:{sourceHandle} -> {targetNodeId}");
                }
            }

            // Mark fresh entry when following an edge into a dialogue node
            if (targetNode.Type == Data.StoryFlowNodeType.Dialogue)
                _context.EnteringDialogueViaEdge = true;

            _context.NextNode = targetNode;
        }

        /// <summary>
        /// Convenience method: builds a source handle from a node ID and optional suffix,
        /// then sets the next node for the iterative loop.
        /// </summary>
        internal void ProcessNextNodeFromSource(string nodeId, string suffix = "")
        {
            var handle = string.IsNullOrEmpty(suffix)
                ? StoryFlowHandles.Source(nodeId, "")
                : StoryFlowHandles.Source(nodeId, suffix);
            ProcessNextNode(handle);
        }

        // =====================================================================
        // Broadcast Methods (called by node handlers)
        // =====================================================================

        /// <summary>
        /// Broadcasts the current dialogue state to all listeners and the UI handler.
        /// </summary>
        internal void BroadcastDialogueUpdate()
        {
            if (_context?.CurrentDialogueState == null) return;

            if (IsCurrentDialogueRestored)
            {
                _context.CurrentDialogueState.AudioAdvanceOnEnd = false;
                _context.CurrentDialogueState.AudioAllowSkip = false;
            }
            OnDialogueUpdated?.Invoke(_context.CurrentDialogueState);
            OnDialogueUpdatedEvent?.Invoke(_context.CurrentDialogueState);
        }

        /// <summary>
        /// Broadcasts a single dialogue tag. Called once per tag, in authored order, when a
        /// tagged dialogue node is freshly entered. The tag string is passed through untouched.
        /// </summary>
        internal void BroadcastDialogueTag(string tag)
        {
            OnDialogueTagReached?.Invoke(tag);
            OnDialogueTagReachedEvent?.Invoke(tag);
        }

        /// <summary>
        /// Broadcasts a variable change notification. Every variable write by a node or by this component's
        /// public setters reaches here, so it first drops the node results kept for the rest of the
        /// processing pass: a later read in the same pass sees the new value, as in the HTML runtime, whose
        /// set* functions end in clearNotBoolCache.
        /// </summary>
        internal void BroadcastVariableChanged(StoryFlowVariable variable, bool isGlobal)
        {
            _context?.ClearDerivedNodeCaches();

            var settings = StoryFlowSettings.Instance;
            if (settings != null && settings.LogVariableChanges && variable != null)
            {
                var scope = isGlobal ? "global" : "local";
                Debug.Log($"[StoryFlow] Variable changed [{scope}]: \"{variable.Name}\" = {variable.Value}");
            }

            OnVariableChanged?.Invoke(variable, isGlobal);
        }

        /// <summary>
        /// Broadcasts a character variable change notification. Fires alongside (not instead of)
        /// <see cref="OnVariableChanged"/> when a SetCharacterVar node mutates the built-in
        /// "Name"/"Image" fields or a custom character variable. Drops the kept node results like
        /// <see cref="BroadcastVariableChanged"/>, which the Name and Image writes do not go through.
        /// </summary>
        internal void BroadcastCharacterVariableChanged(string characterPath, string variableName, StoryFlowVariant value)
        {
            _context?.ClearDerivedNodeCaches();
            OnCharacterVariableChanged?.Invoke(characterPath, variableName, value);
        }

        /// <summary>
        /// Broadcasts a character portrait change with the resolved Sprite. Called after a
        /// SetCharacterVar node mutates the built-in "Image" field and the new asset key has
        /// been resolved via <see cref="GetCharacterPortrait"/>.
        /// </summary>
        internal void BroadcastCharacterImageChanged(string characterPath, Sprite sprite)
        {
            OnCharacterImageChanged?.Invoke(characterPath, sprite);
        }

        /// <summary>
        /// Broadcasts that a synchronous run of nodes has settled (paused at a dialogue,
        /// ended, or hit a dead end). Fired once per drain of the processing loop.
        /// </summary>
        internal void BroadcastExecutionSettled()
        {
            OnExecutionSettled?.Invoke();
        }

        /// <summary>
        /// Error text for a missing project, with guidance matching where it can
        /// actually be fixed: the import menu in the editor, project settings or an
        /// asset reference for player builds (editor menus don't exist there).
        /// </summary>
        private static string NoProjectFoundMessage()
        {
#if UNITY_EDITOR
            return "Cannot start dialogue: no StoryFlow Editor project found. " +
                   "Import a project via Tools > StoryFlow > Import Project.";
#else
            return "Cannot start dialogue: no StoryFlow Editor project found in this build. " +
                   "Assign Default Project in Edit > Project Settings > StoryFlow and rebuild " +
                   "(plugin 1.2.2+ sets it automatically on import), reference the project asset " +
                   "from a scene or call StoryFlowManager.SetProject() before starting dialogue.";
#endif
        }

        /// <summary>
        /// "Level/NPCs/Guard has no script assigned." when the Script field names a script asset that was deleted since
        /// it was assigned, else null: StartDialogue reports it instead of playing the project's startup script, and
        /// the build check logs it for each scene a build takes. Unity keeps such a reference as an object that says it
        /// is null but still has the id of the asset it named, while a field never assigned is null, or in the editor
        /// a stand-in with no id. GetHashCode is that id: the instance id on 2022.3, the entity id's hash on Unity 6,
        /// where GetInstanceID no longer compiles. A player build writes the reference as none, so only the editor
        /// can tell.
        /// </summary>
        public string GetMissingScriptError()
        {
            var script = Script;
            return script == null && !ReferenceEquals(script, null) && script.GetHashCode() != 0
                ? $"{HierarchyPath()} has no script assigned."
                : null;
        }

        /// <summary>
        /// Where this component is in its scene, as the Hierarchy window nests it: "Level/NPCs/Guard".
        /// </summary>
        private string HierarchyPath()
        {
            string path = name;
            for (var parent = transform.parent; parent != null; parent = parent.parent)
                path = parent.name + "/" + path;
            return path;
        }

        /// <summary>
        /// Logs an error and broadcasts it to listeners.
        /// </summary>
        internal void BroadcastError(string message)
        {
            reportedErrors++;
            Debug.LogError("[StoryFlow] " + message);
            OnError?.Invoke(message);
        }

        /// <summary>
        /// Broadcasts a background image change.
        /// </summary>
        internal void BroadcastBackgroundImageChanged(Sprite image)
        {
            OnBackgroundImageChanged?.Invoke(image);
        }

        /// <summary>
        /// Broadcasts an audio play request.
        /// </summary>
        internal void BroadcastAudioPlayRequested(AudioClip clip, bool loop)
        {
            OnAudioPlayRequested?.Invoke(clip, loop);
        }

        /// <summary>
        /// Logs an execution trace message with the [SF-TRACE] prefix.
        /// Only emits when TraceEnabled is true on this component.
        /// </summary>
        internal void Trace(string message)
        {
            if (TraceEnabled)
                Debug.Log("[SF-TRACE] " + message);
        }

        /// <summary>Fires the OnScriptStarted event.</summary>
        internal void NotifyScriptStarted(string path)
        {
            if (!string.IsNullOrEmpty(path))
                OnScriptStarted?.Invoke(path);
        }

        /// <summary>Fires the OnScriptEnded event.</summary>
        internal void NotifyScriptEnded(string path)
        {
            if (!string.IsNullOrEmpty(path))
                OnScriptEnded?.Invoke(path);
        }

        // =====================================================================
        // Audio
        // =====================================================================

        /// <summary>
        /// Plays a dialogue audio clip. Creates an AudioSource on demand if needed.
        /// </summary>
        public void PlayDialogueAudio(AudioClip clip, bool loop)
        {
            if (clip == null) return;

            // Create AudioSource on demand
            if (_dialogueAudioSource == null)
            {
                _dialogueAudioSource = gameObject.AddComponent<AudioSource>();
                _dialogueAudioSource.playOnAwake = false;
                _dialogueAudioSource.spatialBlend = 0f; // 2D audio
            }

            // Stop any currently playing audio
            if (_dialogueAudioSource.isPlaying)
                _dialogueAudioSource.Stop();

            // Configure
            _dialogueAudioSource.clip = clip;
            _dialogueAudioSource.loop = loop;
            _dialogueAudioSource.outputAudioMixerGroup = DialogueAudioMixerGroup;
            _dialogueAudioSource.volume = DialogueVolumeMultiplier;

            _dialogueAudioSource.Play();
            CurrentDialogueAudioClip = clip;
            _dialogueAudioEntrySerial = DialogueEntrySerial;
        }

        /// <summary>
        /// The source this component started for the displayed entry, including paused playback.
        /// Explicitly stopped playback and sources left over from an earlier entry are not current.
        /// </summary>
        internal AudioSource CurrentDialogueAudioSource =>
            _dialogueAudioSource != null && CurrentDialogueAudioClip != null &&
            _dialogueAudioSource.clip == CurrentDialogueAudioClip && _dialogueAudioEntrySerial == DialogueEntrySerial
                ? _dialogueAudioSource
                : null;

        /// <summary>
        /// Stops the dialogue audio source if it is currently playing.
        /// </summary>
        public void StopDialogueAudio()
        {
            if (_dialogueAudioSource != null && _dialogueAudioSource.isPlaying)
            {
                _dialogueAudioSource.Stop();
                _dialogueAudioSource.clip = null;
            }
            CurrentDialogueAudioClip = null;
            _waitingForAudioAdvance = false;
            _audioAdvanceAllowSkip = false;
        }

        /// <summary>Returns true if dialogue audio is currently playing.</summary>
        public bool IsDialogueAudioPlaying()
        {
            return _dialogueAudioSource != null && _dialogueAudioSource.isPlaying;
        }

        /// <summary>Sets the audio advance-on-end state flags.</summary>
        public void SetAudioAdvanceState(bool waiting, bool allowSkip)
        {
            _waitingForAudioAdvance = waiting;
            _audioAdvanceAllowSkip = allowSkip;
        }

        // =====================================================================
        // Asset Resolution
        // =====================================================================

        /// <summary>
        /// Resolves a Unity asset by its key. Checks the current script's resolved assets
        /// first, then falls back to the project's resolved assets.
        /// </summary>
        public T ResolveAsset<T>(string assetKey) where T : UnityEngine.Object
        {
            if (string.IsNullOrEmpty(assetKey))
                return null;

            // Check current script's resolved assets
            if (_context?.CurrentScript != null &&
                _context.CurrentScript.ResolvedAssets != null &&
                _context.CurrentScript.ResolvedAssets.TryGetValue(assetKey, out var scriptAsset))
            {
                if (scriptAsset is T typedScriptAsset)
                    return typedScriptAsset;
            }

            // Check project's resolved assets
            var project = GetProject();
            if (project != null &&
                project.ResolvedAssets != null &&
                project.ResolvedAssets.TryGetValue(assetKey, out var projectAsset))
            {
                if (projectAsset is T typedProjectAsset)
                    return typedProjectAsset;
            }

            return null;
        }

        // =====================================================================
        // Cleanup
        // =====================================================================

        private void OnDisable()
        {
            if (_isDialogueActive)
            {
                StopDialogue();
            }
        }

        private void OnDestroy()
        {
            if (_isDialogueActive)
                StopDialogue();

            // Clear all C# event subscribers to prevent memory leaks
            OnDialogueStarted = null;
            OnDialogueUpdated = null;
            OnDialogueRestored = null;
            OnRollbackAvailabilityChanged = null;
            OnDialogueTagReached = null;
            OnDialogueEnded = null;
            OnVariableChanged = null;
            OnCharacterVariableChanged = null;
            OnCharacterImageChanged = null;
            OnExecutionSettled = null;
            OnError = null;
            OnAudioPlayRequested = null;
            OnBackgroundImageChanged = null;
            OnScriptStarted = null;
            OnScriptEnded = null;
            OnDialogueLogChanged = null;

            // A template a UI Style made goes with its component; one the game assigned stays.
            if (ownedTemplate != null) Destroy(ownedTemplate);
            ownedTemplate = null;
        }

        // =====================================================================
        // Fallback UI
        // =====================================================================

        // The template instance a template UI Style made, which this component destroys with itself.
        private GameObject ownedTemplate;

        private void CreateFallbackUI()
        {
            if (UIStyle >= BuiltInUIStyle.Subtitles)
            {
                CreateTemplateUI();
                return;
            }

            string typeName = UIStyle == BuiltInUIStyle.Portrait
                ? "StoryFlow.UI.StoryFlowRuntimeUIPortrait"
                : "StoryFlow.UI.StoryFlowRuntimeUI";

            // Use System.Type lookup to avoid hard reference (allows build verify to exclude the UI file)
            var uiType = System.Type.GetType(typeName + ", StoryFlow.Runtime");
            if (uiType == null) uiType = System.Type.GetType(typeName);
            if (uiType != null)
            {
                var runtimeUI = gameObject.AddComponent(uiType);
                uiType.GetMethod("Build")?.Invoke(runtimeUI, null);
                DialogueUI = runtimeUI as StoryFlow.UI.StoryFlowDialogueUI;
            }
        }

        /// <summary>
        /// Makes the template the UI Style names from its prefab in a Resources folder, as a root of the active scene
        /// that this component owns. Without the prefab, or with no dialogue UI on it, it logs one error and the
        /// dialogue runs with no UI.
        /// </summary>
        private void CreateTemplateUI()
        {
            string path = "StoryFlow/Templates/StoryFlow" + UIStyle;
            var prefab = Resources.Load<GameObject>(path);
            var instance = prefab != null ? Instantiate(prefab) : null;
            var ui = instance != null ? instance.GetComponent<StoryFlow.UI.StoryFlowDialogueUI>() : null;
            if (ui == null)
            {
                if (instance != null) Destroy(instance);
                Debug.LogError($"[StoryFlow] No dialogue template prefab with a dialogue UI at Resources/{path} for the UI Style {UIStyle}, so this dialogue runs with no UI.");
                return;
            }

            if (ownedTemplate != null) Destroy(ownedTemplate);
            ownedTemplate = instance;
            DialogueUI = ui;
        }
    }
}
