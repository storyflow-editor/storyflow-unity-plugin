using System;
using System.Collections.Generic;

namespace StoryFlow.Data
{
    /// <summary>What a dialogue log entry records.</summary>
    public enum StoryFlowDialogueLogEntryKind
    {
        /// <summary>A line as it was shown.</summary>
        Line,
        /// <summary>An option the player chose.</summary>
        Reply,
    }

    /// <summary>
    /// One entry of <see cref="StoryFlowComponent.DialogueLog"/>: a line as it was shown or a reply the player chose.
    /// An entry never changes. While its line stays on screen the log replaces it with one that shows what the line
    /// shows now.
    /// </summary>
    public sealed class StoryFlowDialogueLogEntry
    {
        private static readonly IReadOnlyList<string> NoBlocks = Array.AsReadOnly(Array.Empty<string>());

        /// <summary>Counts the entries since the dialogue started. Back never rewinds it.</summary>
        public long Sequence { get; }

        /// <summary>A line or a reply.</summary>
        public StoryFlowDialogueLogEntryKind Kind { get; }

        /// <summary>The line's dialogue node id; null for a reply.</summary>
        public string NodeId { get; }

        /// <summary>The speaker's name as shown; "" for narration and for a reply.</summary>
        public string Speaker { get; }

        /// <summary>The line's text or the chosen option's label, as shown.</summary>
        public string Text { get; }

        /// <summary>The line's text blocks as shown; empty for a reply.</summary>
        public IReadOnlyList<string> Blocks { get; }

        private StoryFlowDialogueLogEntry(long sequence, StoryFlowDialogueLogEntryKind kind, string nodeId, string speaker, string text, IReadOnlyList<string> blocks)
        {
            Sequence = sequence;
            Kind = kind;
            NodeId = nodeId;
            Speaker = speaker;
            Text = text;
            Blocks = blocks;
        }

        internal static StoryFlowDialogueLogEntry Line(long sequence, string nodeId, string speaker, string text, IReadOnlyList<string> blocks)
        {
            var copy = new string[blocks?.Count ?? 0];
            for (int i = 0; i < copy.Length; i++) copy[i] = blocks[i] ?? "";
            return new StoryFlowDialogueLogEntry(sequence, StoryFlowDialogueLogEntryKind.Line, nodeId ?? "", speaker ?? "", text ?? "",
                copy.Length == 0 ? NoBlocks : Array.AsReadOnly(copy));
        }

        internal static StoryFlowDialogueLogEntry Reply(long sequence, string text) =>
            new StoryFlowDialogueLogEntry(sequence, StoryFlowDialogueLogEntryKind.Reply, null, "", text ?? "", NoBlocks);
    }
}
