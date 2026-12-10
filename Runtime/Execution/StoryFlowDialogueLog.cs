using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using StoryFlow.Data;
using UnityEngine;

namespace StoryFlow.Execution
{
    /// <summary>How far the dialogue log reached when a line was first shown, so Back trims the log to that.</summary>
    internal struct StoryFlowDialogueLogMark
    {
        /// <summary>The newest sequence handed out.</summary>
        internal long Sequence;
        /// <summary>The sequence of the entry that followed the line on screen; null when none did.</summary>
        internal long? Live;
    }

    /// <summary>
    /// The dialogue log: each line as shown and each reply chosen, oldest first. A port of StoryFlow Editor's
    /// runtime-dialogue-log.js without its save, its load and its adoption of a loaded log's last line.
    /// </summary>
    internal sealed class StoryFlowDialogueLog
    {
        private const int DefaultLimit = 200;
        private readonly int limit;
        private readonly Action onChange;
        private readonly List<StoryFlowDialogueLogEntry> entries = new List<StoryFlowDialogueLogEntry>();
        private long sequence; // the newest sequence handed out
        private long? live; // the sequence of the entry that follows the line on screen
        private bool armed; // the next Present is a fresh entry into a line

        internal StoryFlowDialogueLog(int limit = DefaultLimit, Action onChange = null)
        {
            this.limit = limit > 0 ? limit : DefaultLimit;
            this.onChange = onChange;
        }

        /// <summary>Whether an entry follows the line on screen.</summary>
        internal bool FollowsLine => live.HasValue;

        /// <summary>A fresh entry into a line. It leaves the previous one, even with no Leave first: its entry freezes.</summary>
        internal void Enter()
        {
            live = null;
            armed = true;
        }

        /// <summary>The line as shown: a fresh entry adds it, and while it stays on screen its entry follows it.</summary>
        internal void Present(string nodeId, string speaker, string text, IReadOnlyList<string> blocks)
        {
            speaker ??= "";
            text ??= "";
            blocks ??= Array.Empty<string>();
            if (armed)
            {
                armed = false;
                if (text.Length > 0 || blocks.Count > 0)
                {
                    live = ++sequence;
                    Add(StoryFlowDialogueLogEntry.Line(sequence, nodeId, speaker, text, blocks));
                }
                return;
            }
            // An entry follows only its own line.
            int index = Find(live);
            if (index < 0) return;
            var entry = entries[index];
            if (entry.NodeId != nodeId || SameContent(entry, speaker, text, blocks)) return;
            entries[index] = StoryFlowDialogueLogEntry.Line(entry.Sequence, nodeId, speaker, text, blocks);
            Changed();
        }

        /// <summary>The story leaves the line on screen: its entry keeps what it showed from here on.</summary>
        internal void Leave()
        {
            live = null;
            armed = false;
        }

        /// <summary>The chosen option's label as shown. An empty one adds nothing.</summary>
        internal void Reply(string text)
        {
            if (!string.IsNullOrEmpty(text)) Add(StoryFlowDialogueLogEntry.Reply(++sequence, text));
        }

        /// <summary>Empties the log and starts its count again.</summary>
        internal void Clear()
        {
            bool had = entries.Count > 0;
            entries.Clear();
            sequence = 0;
            live = null;
            armed = false;
            if (had) Changed();
        }

        internal StoryFlowDialogueLogMark Mark() => new StoryFlowDialogueLogMark { Sequence = sequence, Live = live };

        /// <summary>
        /// Back to a mark: drops every entry made since and follows the mark's line again. The count never rewinds.
        /// Null does nothing.
        /// </summary>
        internal void Restore(StoryFlowDialogueLogMark? mark)
        {
            if (!mark.HasValue) return;
            var value = mark.Value;
            int dropped = entries.RemoveAll(entry => entry.Sequence > value.Sequence);
            live = Find(value.Live) >= 0 ? value.Live : null;
            // A restored line whose entry the cap dropped enters anew; one that showed nothing had none to lose.
            armed = !live.HasValue && value.Live.HasValue;
            if (dropped > 0) Changed();
        }

        /// <summary>A copy of the entries, oldest first.</summary>
        internal IReadOnlyList<StoryFlowDialogueLogEntry> Entries() => entries.ToArray();

        private void Changed() => onChange?.Invoke();

        private void Add(StoryFlowDialogueLogEntry entry)
        {
            entries.Add(entry);
            if (entries.Count > limit) entries.RemoveAt(0);
            Changed();
        }

        private int Find(long? target)
        {
            if (!target.HasValue) return -1;
            for (int i = entries.Count - 1; i >= 0; i--)
                if (entries[i].Sequence == target.Value) return i;
            return -1;
        }

        // What a line shows: its speaker, text and blocks.
        private static bool SameContent(StoryFlowDialogueLogEntry entry, string speaker, string text, IReadOnlyList<string> blocks)
        {
            if (entry.Speaker != speaker || entry.Text != text || entry.Blocks.Count != blocks.Count) return false;
            for (int i = 0; i < blocks.Count; i++)
                if (entry.Blocks[i] != (blocks[i] ?? "")) return false;
            return true;
        }
    }
}

namespace StoryFlow
{
    public partial class StoryFlowComponent
    {
        private Execution.StoryFlowDialogueLog dialogueLog;
        private bool dialogueLogChanged, publishingDialogueLog;
        // The walks running now, nested ones included: the log is published only between walks.
        private int dialogueWalks;

        /// <summary>
        /// The dialogue log, oldest first: each line as it was shown and each option the player chose. It stays
        /// readable after the dialogue ends; the next start clears it. Each read returns a new copy.
        /// </summary>
        public IReadOnlyList<StoryFlowDialogueLogEntry> DialogueLog => Log.Entries();

        /// <summary>
        /// Fired once after a start, a walk of the story or a Back that changed <see cref="DialogueLog"/>, never in
        /// the middle of one.
        /// </summary>
        public event Action OnDialogueLogChanged;

        private Execution.StoryFlowDialogueLog Log => dialogueLog ??= new Execution.StoryFlowDialogueLog(onChange: () => dialogueLogChanged = true);

        internal bool DialogueLogFollowsLine => Log.FollowsLine;

        internal void EnterDialogueLine() => Log.Enter();

        internal Execution.StoryFlowDialogueLogMark MarkDialogueLog() => Log.Mark();

        /// <summary>Back trims the log to the mark and the restored line's entry follows it again.</summary>
        internal void RestoreDialogueLog(Execution.StoryFlowDialogueLogMark? mark, StoryFlowDialogueState state)
        {
            Log.Restore(mark);
            PresentDialogueLine(state);
        }

        /// <summary>
        /// The line on screen, as the log takes it. A text block whose authored text is empty stays on the state but
        /// out of the log, as StoryFlow Editor's Play leaves it out (K2); one with authored text is logged as shown,
        /// even when that is "".
        /// </summary>
        internal void PresentDialogueLine(StoryFlowDialogueState state)
        {
            if (string.IsNullOrEmpty(state?.NodeId)) return;
            var blocks = new List<string>();
            HashSet<string> authored = null;
            if (state.TextBlocks != null)
            {
                foreach (var block in state.TextBlocks)
                {
                    var text = block?.Text ?? "";
                    if (text.Length == 0 && !(authored ??= AuthoredTextBlocks(state.NodeId)).Contains(block?.Id ?? "")) continue;
                    blocks.Add(text);
                }
            }
            Log.Present(state.NodeId, state.Character?.Name ?? "", state.Text ?? "", blocks);
        }

        // The ids of the line's text blocks with authored text. The export writes "" for a block with none.
        private HashSet<string> AuthoredTextBlocks(string nodeId)
        {
            var ids = new HashSet<string>();
            var json = _context?.CurrentScript?.GetNode(nodeId)?.GetData("textBlocks");
            if (string.IsNullOrEmpty(json)) return ids;
            try
            {
                foreach (var block in JArray.Parse(json))
                    if (!string.IsNullOrEmpty(block.Value<string>("text"))) ids.Add(block.Value<string>("id") ?? "");
            }
            catch (JsonException) { } // DialogueNodeHandler has warned about it already
            return ids;
        }

        /// <summary>
        /// Raises <see cref="OnDialogueLogChanged"/> when the log changed, never during a walk. A change made while it
        /// is raised is raised once more after it, and an observer that throws stops none of the others.
        /// </summary>
        internal void PublishDialogueLog()
        {
            if (dialogueWalks > 0 || publishingDialogueLog || !dialogueLogChanged) return;
            publishingDialogueLog = true;
            try
            {
                while (dialogueLogChanged)
                {
                    dialogueLogChanged = false;
                    var observers = OnDialogueLogChanged;
                    if (observers == null) continue;
                    foreach (Action observer in observers.GetInvocationList())
                        try { observer(); } catch (Exception error) { Debug.LogException(error); }
                }
            }
            finally { publishingDialogueLog = false; }
        }
    }
}
