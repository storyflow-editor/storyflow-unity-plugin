using System;
using System.Collections.Generic;

namespace StoryFlow.Editor
{
    /// <summary>
    /// Per-file outcome of one import run.
    ///
    /// The importer never aborts on a single unwritable file: every media copy and every
    /// asset save is attempted and its outcome lands here, so a caller can report what
    /// actually reached disk instead of claiming success after a partial write. Failures
    /// carry a message that names the file and the most likely cause, because Unity's own
    /// error for these is "Access is denied", which tells nobody what to do next.
    ///
    /// Counts are per FILE, not per attempt. One media file is routinely referenced by
    /// several scripts and by the project pool, so a locked texture reaches the copy path
    /// once per reference; counting those separately would tell the user that three files
    /// could not be written and send them looking for two that do not exist.
    /// </summary>
    public class StoryFlowImportReport
    {
        public enum FailureKind
        {
            /// <summary>A media file that could not be copied into the project.</summary>
            Media,

            /// <summary>An asset that could not be serialized to disk.</summary>
            Asset,

            /// <summary>
            /// A path the importer refused to act on at all. The Path of such a failure is
            /// the exported relative path from the source JSON, not a location in the Unity
            /// project, so anything that treats failure paths as project paths — retrying
            /// them, checking them out — has to be able to tell the difference without
            /// inspecting the string.
            /// </summary>
            InvalidPath
        }

        /// <summary>
        /// One failed file. The path is kept as data rather than baked into a sentence so
        /// callers can act on it — retry it, check it out, point the user's editor at it —
        /// while <see cref="ToString"/> still yields the one-line form logs want.
        /// </summary>
        public class Failure
        {
            public readonly string Path;
            public readonly string Reason;
            public readonly FailureKind Kind;

            public Failure(string path, string reason, FailureKind kind)
            {
                Path = path;
                Reason = reason;
                Kind = kind;
            }

            public override string ToString()
            {
                return $"{Path}: {Reason}";
            }
        }

        // Destinations already counted this run. Ordinal, not OrdinalIgnoreCase: every media
        // path here is built by the same helper from the same exported relative path, so
        // equal files produce equal strings, and two paths differing only in case are two
        // different files on a case-sensitive filesystem.
        private readonly HashSet<string> _countedMediaPaths = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>Media files copied into the project this run.</summary>
        public int MediaWritten { get; private set; }

        /// <summary>Media files whose destination already held identical bytes.</summary>
        public int MediaUpToDate { get; private set; }

        /// <summary>Media files that could not be written.</summary>
        public int MediaFailed { get; private set; }

        /// <summary>Assets serialized to disk this run.</summary>
        public int AssetsWritten { get; private set; }

        /// <summary>Assets whose serialized data had not changed since the last import.</summary>
        public int AssetsUpToDate { get; private set; }

        /// <summary>Assets that could not be written.</summary>
        public int AssetsFailed { get; private set; }

        private readonly List<Failure> _failures = new List<Failure>();

        /// <summary>One actionable entry per failed file, in the order they failed.</summary>
        public IReadOnlyList<Failure> Failures => _failures;

        /// <summary>
        /// What a failure's message tells the user to do once its cause is fixed: "sync again" after an import, "run
        /// Clean Up Leftovers again" after that command.
        /// </summary>
        internal string NextStep { get; set; } = "sync again";

        public int WrittenCount => MediaWritten + AssetsWritten;
        public int UpToDateCount => MediaUpToDate + AssetsUpToDate;
        public int FailedCount => MediaFailed + AssetsFailed;
        public bool HasFailures => FailedCount > 0;

        // What the sync did with the assets earlier syncs made (StoryFlowReconcile): one sentence per asset, naming it
        // by its path.

        /// <summary>Assets moved to where their item is now.</summary>
        public List<string> Moved { get; } = new List<string>();

        /// <summary>
        /// Assets removed: their item was deleted in StoryFlow Editor, nothing there uses a medium any more or the
        /// asset is an older copy of an item.
        /// </summary>
        public List<string> Removed { get; } = new List<string>();

        /// <summary>Assets the sync could not move or remove, each saying why and what still uses it.</summary>
        public List<string> Kept { get; } = new List<string>();

        /// <summary>Assets moved out of the output folder by hand, which syncs leave alone from now on.</summary>
        public List<string> Released { get; } = new List<string>();

        /// <summary>Old script paths and character keys that now lead to where their item moved.</summary>
        public List<string> Aliased { get; } = new List<string>();

        /// <summary>Null when the sync reconciled, else a sentence naming the gate that stopped it.</summary>
        public string NotReconciledReason { get; internal set; }

        /// <summary>
        /// Null unless a sync that reconciled held its media, moving and removing none of them: a sentence saying why,
        /// a Data Only sync or a media file the build lists and does not hold, which it names.
        /// </summary>
        public string MediaHeldReason { get; internal set; }

        /// <summary>
        /// True when the reason was already shown this editor session: a build from an older StoryFlow Editor says so
        /// once a session. Summarize and ReconcileLines leave it out then.
        /// </summary>
        public bool ReasonAlreadyShown { get; internal set; }

        /// <summary>
        /// Assets earlier syncs left behind that the ownership record does not list (StoryFlowLeftovers). When there
        /// are any, Summarize and the console name the command that cleans them up.
        /// </summary>
        public int Leftovers { get; internal set; }

        /// <summary>
        /// Every line of the reconcile for a window to show: why nothing was reconciled, unless it was shown already
        /// this session, or why media were held, then what was moved, removed, kept, released and aliased.
        /// </summary>
        public List<string> ReconcileLines()
        {
            var lines = new List<string>();
            if (NotReconciledReason != null && !ReasonAlreadyShown)
                lines.Add("Nothing was moved or removed. " + NotReconciledReason);
            if (MediaHeldReason != null) lines.Add(MediaHeldReason);
            lines.AddRange(Moved);
            lines.AddRange(Removed);
            lines.AddRange(Kept);
            lines.AddRange(Released);
            lines.AddRange(Aliased);
            return lines;
        }

        public void RecordMediaWritten(string destinationPath)
        {
            if (ClaimMediaPath(destinationPath)) MediaWritten++;
        }

        public void RecordMediaUpToDate(string destinationPath)
        {
            if (ClaimMediaPath(destinationPath)) MediaUpToDate++;
        }

        public void RecordMediaFailure(
            string destinationPath, string reason, FailureKind kind = FailureKind.Media)
        {
            if (!ClaimMediaPath(destinationPath)) return;

            MediaFailed++;
            _failures.Add(new Failure(destinationPath, reason, kind));
        }

        public void RecordAssetWritten()
        {
            AssetsWritten++;
        }

        public void RecordAssetUpToDate()
        {
            AssetsUpToDate++;
        }

        public void RecordAssetFailure(string assetPath, string reason)
        {
            AssetsFailed++;
            _failures.Add(new Failure(assetPath, reason, FailureKind.Asset));
        }

        /// <summary>
        /// True the first time a media destination is seen this run. The first outcome for a
        /// path wins: a later reference to the same file has, by definition, already been
        /// settled, and re-counting it would inflate every number in the summary.
        ///
        /// Assets get no such guard, deliberately. Two source files whose asset paths
        /// collide — the script keys are lowercased, and a case-sensitive filesystem will
        /// happily hold both — do write over each other, and that is worth seeing in the
        /// counts rather than hiding behind a dedupe that would make the second write look
        /// like it never happened.
        /// </summary>
        private bool ClaimMediaPath(string destinationPath)
        {
            return _countedMediaPaths.Add(destinationPath ?? string.Empty);
        }

        /// <summary>
        /// "12 written, 40 up to date, 2 failed" — the line every caller appends to its own
        /// message so no log claims an unqualified success while files are still stale. What the
        /// sync moved, removed, kept, released and aliased follows when there is any ("12 written,
        /// 40 up to date, 0 failed, 2 moved, 1 kept"), then the leftovers with the command that
        /// cleans them up, and "nothing moved or removed" when it did not reconcile; the lines
        /// themselves are in ReconcileLines.
        /// </summary>
        public string Summarize()
        {
            string summary = $"{WrittenCount} written, {UpToDateCount} up to date, {FailedCount} failed" +
                             Counted(Moved.Count, "moved") + Counted(Removed.Count, "removed") +
                             Counted(Kept.Count, "kept") + Counted(Released.Count, "released") +
                             Counted(Aliased.Count, "aliased") +
                             Counted(Leftovers, (Leftovers == 1 ? "leftover" : "leftovers") + " to review in " +
                                                StoryFlowLeftovers.Command);
            if (NotReconciledReason != null && !ReasonAlreadyShown)
                summary += ", nothing moved or removed";
            return summary;
        }

        private static string Counted(int count, string what)
        {
            return count > 0 ? $", {count} {what}" : "";
        }
    }
}
