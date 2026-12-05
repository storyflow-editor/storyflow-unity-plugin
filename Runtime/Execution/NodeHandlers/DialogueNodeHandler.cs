using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using StoryFlow.Data;
using StoryFlow.Utilities;
using UnityEngine;

namespace StoryFlow.Execution.NodeHandlers
{
    /// <summary>
    /// Handles Dialogue nodes: builds the dialogue state (character, text, options, media)
    /// and pauses execution waiting for user input.
    /// </summary>
    public static class DialogueNodeHandler
    {
        public static void Handle(StoryFlowComponent component, StoryFlowNode node)
        {
            var context = component.GetContext();
            var onScreen = context.CurrentDialogueState?.NodeId;

            // Check if this is a fresh entry or returning from a Set* node
            bool isFreshEntry = context.EnteringDialogueViaEdge;
            context.EnteringDialogueViaEdge = false;

            // The dialogue log enters a line reached by a wire or other than the one on screen, and the line a Set
            // node with no output walks back to from it while the log follows no line, as StoryFlow Editor does.
            // Every other walk back shows the line again without entering it.
            if (isFreshEntry || onScreen != node.Id || (context.ReturningToLineBySet && !component.DialogueLogFollowsLine))
                component.EnterDialogueLine();
            context.ReturningToLineBySet = false;

            // A line ends the walk that led to it, shown fresh or again. Run Flow is a jump, so the flow
            // frames pushed on the way are never returned to, and a story that loops back through Run Flow
            // (a menu's Back, a shop) piled them up until the 50-frame limit stopped it. That limit is for
            // loops with no pause, so the count restarts here, as in the HTML runtime. Exit flows push and
            // end in one step, and a called script's caller keeps its own stack in the call frame.
            context.ClearFlowFrames();

            // Track the last dialogue node so Set* nodes with no outgoing edge can return here
            context.LastDialogueNodeId = node.Id;

            // Build dialogue state
            var state = context.CurrentDialogueState;
            state.NodeId = node.Id;

            // 0. The Image, Audio and Character pins: the wired value, else the one picked in the
            // node. Evaluated when the line is entered by a wire; a re-render of the same line
            // (a Set* fallthrough, an input) keeps what they gave, and so do the node's outputs.
            var runtimeState = context.GetNodeRuntimeState(node.Id);
            if (isFreshEntry || runtimeState.DialogueCharacter == null) runtimeState.DialogueCharacter = CharacterInput(context, node);
            if (isFreshEntry || runtimeState.DialogueImage == null) runtimeState.DialogueImage = ImageInput(context, node);
            if (isFreshEntry || runtimeState.DialogueAudio == null) runtimeState.DialogueAudio = AudioInput(context, node);

            // 1. Resolve character FIRST (before text interpolation so {Character.Name} works).
            var characterPath = runtimeState.DialogueCharacter;
            state.CharacterReference = characterPath;
            if (!string.IsNullOrEmpty(characterPath))
            {
                var characterData = context.FindCharacter(characterPath);
                if (characterData != null)
                {
                    state.Character = characterData;

                    // Re-resolve character image from ImageAssetKey each time.
                    // SetCharacterVar Image updates ImageAssetKey but not the Sprite field,
                    // so we must resolve the current key to keep the UI in sync.
                    if (!string.IsNullOrEmpty(characterData.ImageAssetKey))
                    {
                        var charSprite = component.ResolveAsset<Sprite>(characterData.ImageAssetKey);
                        if (charSprite != null)
                            characterData.Image = charSprite;
                        component.Trace($"CHAR IMAGE \"{characterData.ImageAssetKey}\"");
                    }
                }
                else
                {
                    state.Character = new StoryFlowCharacterData();
                }
            }
            else
            {
                state.Character = new StoryFlowCharacterData();
            }

            // 2. Resolve title.
            //
            // THE AUTHORED-TEMPLATE INVARIANT (localization spec §9) governs every field below:
            // the table lookup runs FIRST and Interpolate runs on its RESULT. A translated line
            // is authored with the same {Variable} tokens as the source line, so interpolating
            // first would hand the lookup a string no table was ever keyed by — and that
            // failure is invisible, because the text still renders, in the source language,
            // only for lines that happen to carry a token. LookUpLocalized is the whole ladder;
            // never rebuild `LanguageCode + "." + key` here.
            var titleKey = node.GetData("title");
            string rawTitle = null;
            if (!string.IsNullOrEmpty(titleKey))
            {
                rawTitle = context.LookUpLocalized(titleKey);
            }
            state.Title = !string.IsNullOrEmpty(rawTitle)
                ? StoryFlowInterpolation.Interpolate(rawTitle, context)
                : "";

            // 3. Resolve text
            var textKey = node.GetData("text");
            string rawText = null;
            if (!string.IsNullOrEmpty(textKey))
            {
                rawText = context.LookUpLocalized(textKey);
            }
            state.Text = !string.IsNullOrEmpty(rawText)
                ? StoryFlowInterpolation.Interpolate(rawText, context)
                : "";

            // 4. Resolve image
            var imageKey = runtimeState.DialogueImage;
            bool imageReset = node.GetDataBool("imageReset");

            if (!string.IsNullOrEmpty(imageKey))
            {
                component.Trace($"IMAGE \"{imageKey}\"");
                var sprite = component.ResolveAsset<Sprite>(imageKey);
                if (sprite != null)
                {
                    context.PersistentBackgroundImage = sprite;
                    state.Image = sprite;
                }
                else
                {
                    state.Image = context.PersistentBackgroundImage;
                }
            }
            else if (imageReset)
            {
                context.PersistentBackgroundImage = null;
                state.Image = null;
            }
            else
            {
                // Keep persistent background image
                state.Image = context.PersistentBackgroundImage;
            }

            // 5. Resolve audio
            var audioKey = runtimeState.DialogueAudio;
            if (!string.IsNullOrEmpty(audioKey))
            {
                component.Trace($"AUDIO \"{audioKey}\"");
                state.Audio = component.ResolveAsset<AudioClip>(audioKey);
            }
            else
            {
                state.Audio = null;
            }

            state.AudioLoop = node.GetDataBool("audioLoop");
            state.AudioReset = node.GetDataBool("audioReset");
            bool advanceOnEnd = node.GetDataBool("audioAdvanceOnEnd") && !state.AudioLoop;
            state.AudioAdvanceOnEnd = advanceOnEnd;
            state.AudioAllowSkip = advanceOnEnd && node.GetDataBool("audioAllowSkip");

            // 6. Build text blocks
            state.TextBlocks.Clear();
            var textBlocksJson = node.GetData("textBlocks");
            if (!string.IsNullOrEmpty(textBlocksJson))
            {
                try
                {
                    var blocks = runtimeState.CachedTextBlocks;
                    if (blocks == null)
                    {
                        blocks = JArray.Parse(textBlocksJson);
                        runtimeState.CachedTextBlocks = blocks;
                    }
                    foreach (var block in blocks)
                    {
                        var blockId = block.Value<string>("id") ?? "";

                        // Check visibility condition (same mechanism as options)
                        if (!StoryFlowEvaluator.EvaluateOptionVisibility(context, node, blockId))
                            continue;

                        var blockTextKey = block.Value<string>("text") ?? "";
                        string blockRawText = null;
                        if (!string.IsNullOrEmpty(blockTextKey))
                        {
                            blockRawText = context.LookUpLocalized(blockTextKey);
                        }
                        var interpolated = !string.IsNullOrEmpty(blockRawText)
                            ? StoryFlowInterpolation.Interpolate(blockRawText, context)
                            : "";

                        state.TextBlocks.Add(new StoryFlowTextBlock
                        {
                            Id = blockId,
                            Text = interpolated
                        });
                    }
                }
                catch (JsonException e)
                {
                    Debug.LogWarning($"[StoryFlow] Failed to parse textBlocks for node {node.Id}: {e.Message}");
                }
            }

            // 7. Build options
            state.Options.Clear();
            var optionsJson = node.GetData("options");
            if (!string.IsNullOrEmpty(optionsJson))
            {
                try
                {
                    var options = runtimeState.CachedOptions;
                    if (options == null)
                    {
                        options = JArray.Parse(optionsJson);
                        runtimeState.CachedOptions = options;
                    }
                    foreach (var opt in options)
                    {
                        var optionId = opt.Value<string>("id") ?? "";
                        var isOnceOnly = opt.Value<bool?>("onceOnly") ?? opt.Value<bool?>("isOnceOnly") ?? false;
                        var inputType = opt.Value<string>("inputType") ?? "";
                        var defaultValue = opt.Value<string>("defaultValue") ?? "";

                        // Skip if once-only and already used
                        if (isOnceOnly)
                        {
                            var onceOnlyKey = node.Id + "-" + optionId;
                            if (context.IsOnceOnlyUsed(onceOnlyKey))
                                continue;
                        }

                        // Check visibility via evaluator
                        if (!StoryFlowEvaluator.EvaluateOptionVisibility(context, node, optionId))
                            continue;

                        // Resolve option text
                        var optTextKey = opt.Value<string>("text") ?? "";
                        string optRawText = null;
                        if (!string.IsNullOrEmpty(optTextKey))
                        {
                            optRawText = context.LookUpLocalized(optTextKey);
                        }
                        var optText = !string.IsNullOrEmpty(optRawText)
                            ? StoryFlowInterpolation.Interpolate(optRawText, context)
                            : "";

                        state.Options.Add(new StoryFlowOption
                        {
                            Id = optionId,
                            Text = optText,
                            IsOnceOnly = isOnceOnly,
                            InputType = inputType,
                            DefaultValue = defaultValue
                        });
                    }
                }
                catch (JsonException e)
                {
                    Debug.LogWarning($"[StoryFlow] Failed to parse options for node {node.Id}: {e.Message}");
                }
            }

            // 7b. Parse tags (optional, additive field). Rebuilt on every render so the
            // read API (state.Tags) reflects the current line; the per-tag event fires only
            // on fresh entry below so a re-render of the same line never re-fires.
            state.Tags.Clear();
            var tagsJson = node.GetData("tags");
            if (!string.IsNullOrEmpty(tagsJson))
            {
                try
                {
                    foreach (var tag in JArray.Parse(tagsJson))
                    {
                        // Only scalar tokens become tags; object/array elements are skipped
                        // (Value<string>() on a JObject/JArray throws InvalidCastException,
                        // which would escape the JsonException catch below).
                        if (tag.Type == JTokenType.Object || tag.Type == JTokenType.Array)
                            continue;
                        // Raw string passed through untouched.
                        state.Tags.Add(tag.Value<string>() ?? "");
                    }
                }
                catch (JsonException e)
                {
                    Debug.LogWarning($"[StoryFlow] Failed to parse tags for node {node.Id}: {e.Message}");
                }
            }

            // 8. CanAdvance: true when no options AND a header edge exists to follow
            if (state.Options.Count == 0)
            {
                var headerHandle = StoryFlowHandles.Source(node.Id, "");
                var headerEdge = context.CurrentScript?.FindEdgeBySourceHandle(headerHandle);
                state.CanAdvance = headerEdge != null;
            }
            else
            {
                state.CanAdvance = false;
            }

            // 9. Mark as valid and waiting for input
            state.IsValid = true;
            context.IsWaitingForInput = true;
            context.ShouldPause = true;

            // 10. Handle audio — only on fresh entry (not on re-render from Set* fallthrough).
            // Matches Godot's is_fresh_entry approach: prevents dialogue audio from
            // overwriting PlayAudio clips or restarting on variable-change re-renders.
            if (isFreshEntry)
            {
                component.DialogueEntrySerial++;
                if (state.Audio != null)
                {
                    component.PlayDialogueAudio(state.Audio, state.AudioLoop);

                    // Set advance-on-end state (non-looped audio that actually played)
                    if (state.AudioAdvanceOnEnd && component.IsDialogueAudioPlaying())
                    {
                        component.SetAudioAdvanceState(true, state.AudioAllowSkip);
                    }
                    else if (state.AudioAdvanceOnEnd && !component.IsDialogueAudioPlaying())
                    {
                        // Audio was expected to play but didn't — clear flags
                        component.SetAudioAdvanceState(false, false);
                    }
                }
                else if (state.AudioReset)
                {
                    component.StopDialogueAudio();
                }
            }

            // 11+12. Notify UI, then fire dialogue tags.
            //
            // Re-entrancy contract: a handler on either broadcast may synchronously
            // advance/select/stop/restart the dialogue. The entered node's tag list is
            // snapshot HERE, before any event fires, so neither an OnDialogueUpdated handler
            // nor an OnDialogueTagReached handler that clears state.Tags (via a re-render) can
            // touch the list being iterated. dialogue-updated is broadcast FIRST (state fully
            // applied) and the whole snapshot then fires even if a handler transitions
            // mid-loop (this may interleave with the next node's events, which is accepted).
            // Iterating a local copy — like HandleForEachMap's entry snapshot — means a
            // mid-loop StopDialogue() can't invalidate the iterator. Tags fire only on fresh
            // entry; re-renders (isFreshEntry == false) never re-fire, revisiting the node
            // later (a new edge entry) fires again, and untagged nodes fire nothing.
            var tagsSnapshot = isFreshEntry ? state.Tags.ToArray() : System.Array.Empty<string>();

            // The dialogue log takes the line as shown first, so OnDialogueUpdated's listeners read it there
            component.PresentDialogueLine(state);
            component.BroadcastDialogueUpdate();

            foreach (var tag in tagsSnapshot)
            {
                component.Trace($"TAG \"{tag}\"");
                component.BroadcastDialogueTag(tag);
            }
        }

        // The picked character is id-first per contract §4: characterRefId, with the authored path
        // field as the fall-back, settled in the context's one resolution point. A wired value is a
        // path or an id as the character evaluator returns it; FindCharacter resolves either, as for
        // Get Character Var's wired character. The picked value is read only when nothing is wired,
        // so a wired-over dangling id never warns.
        private static string CharacterInput(StoryFlowExecutionContext ctx, StoryFlowNode node) =>
            WiredOrPicked(ctx, node, StoryFlowHandles.In_DialogueCharacter,
                () => ctx.ResolveCharacterRef(node.GetData("characterRefId"), node.GetData("character")));

        private static string ImageInput(StoryFlowExecutionContext ctx, StoryFlowNode node) =>
            WiredOrPicked(ctx, node, StoryFlowHandles.In_DialogueImage, () => node.GetData("image"));

        private static string AudioInput(StoryFlowExecutionContext ctx, StoryFlowNode node) =>
            WiredOrPicked(ctx, node, StoryFlowHandles.In_DialogueAudio, () => node.GetData("audio"));

        // The wired value, even an empty one, as the HTML runtime's getImageInput and its twins read it;
        // the picked one when the pin has no wire or its source node is gone.
        private static string WiredOrPicked(StoryFlowExecutionContext ctx, StoryFlowNode node, string pin, System.Func<string> picked)
        {
            var edge = ctx.CurrentScript?.FindInputEdge(node.Id, pin);
            var source = edge != null ? ctx.ResolveInputNode(edge) : null;
            if (source == null) return picked();
            var prevHandle = ctx.LastSourceHandle;
            ctx.LastSourceHandle = edge.SourceHandle;
            string value = StringEvaluator.EvaluateFromNode(ctx, source);
            ctx.LastSourceHandle = prevHandle;
            return value;
        }

        /// <summary>
        /// A dialogue node read through its Image, Audio or Character output: what the line showed,
        /// or, for a line not shown yet, what its pins give now. False for any other output.
        /// </summary>
        internal static bool TryReadMediaOutput(StoryFlowExecutionContext ctx, StoryFlowNode node, string sourceHandle, out string value)
        {
            var state = ctx.GetNodeRuntimeState(node.Id);
            if (sourceHandle == StoryFlowHandles.Source(node.Id, StoryFlowHandles.Out_DialogueImage))
                value = state.DialogueImage ?? ImageInput(ctx, node);
            else if (sourceHandle == StoryFlowHandles.Source(node.Id, StoryFlowHandles.Out_DialogueAudio))
                value = state.DialogueAudio ?? AudioInput(ctx, node);
            else if (sourceHandle == StoryFlowHandles.Source(node.Id, StoryFlowHandles.Out_DialogueCharacter))
                value = state.DialogueCharacter ?? CharacterInput(ctx, node);
            else
            {
                value = null;
                return false;
            }
            return true;
        }
    }
}
