using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using StoryFlow.Data;
using UnityEditor;
using UnityEngine;

namespace StoryFlow.Editor
{
    /// <summary>
    /// One project import run as a sync that follows what was moved and deleted in StoryFlow Editor. The outermost
    /// StoryFlowImporter.ImportProject run drives it: Begin before the import creates anything, Refuses as the import
    /// makes each item, AfterImport once the import has saved what it made. A nested run never reconciles.
    ///
    /// Begin reads the build and checks the gates that need no import: a build that lists its contents with valid ids
    /// and paths inside it and has both sidecars, not older than the last one reconciled, whose export skipped no
    /// source it could not read, every listed script read and parsed. Then it plans
    /// (StoryFlowReconcilePlanner) and moves, before the per-script import would give a moved script a fresh asset:
    /// each asset of an item gone from the build that holds a path the build gives another item is moved aside, then
    /// each moved asset goes to its item's path with AssetDatabase.MoveAsset, which keeps its GUID and .meta, so
    /// whatever holds it by GUID (a scene, a prefab, a ScriptableObject) follows. Swaps and cycles go through temporary
    /// names. A move to a path held by anything else is blocked: the import makes the item there, and the old asset
    /// goes as a removal would. What a refused move leaves at a path the build gives another item is moved aside last.
    /// An asset that can't be moved aside never goes to another item: it stays, pending, and the import refuses the
    /// item at its path this sync.
    ///
    /// AfterImport removes, one asset at a time, what the plan removes, once the import made and saved every listed
    /// script and every item of that kind, and only what nothing uses, found by one pass over the project's assets:
    /// through version control when Unity has a provider, else to the trash. No pass runs when the import's errors
    /// hold every removal, nor when each asset an earlier sync this editor session kept is still used by what used it
    /// then. While the editor plays, removals wait for the next sync. It prunes the folders that emptied, writes the
    /// record and the aliases onto the project asset, counts what imports from before the record left
    /// (StoryFlowLeftovers) and logs the report. An asset it keeps goes back in the record pending, and the report says
    /// why. A script asset it keeps, whatever keeps it, is marked removed, so starting it refuses: its script was
    /// deleted in StoryFlow Editor, or it is an older copy of a script the build still has, whose path the mark names.
    /// The import clears the mark when it writes a script into the asset again. Nothing is moved or removed past a
    /// read-only file without version control or an asset modification processor's refusal.
    /// </summary>
    internal sealed class StoryFlowReconcile
    {
        /// <summary>Set once this editor session has logged that a newer StoryFlow Editor enables cleanup.</summary>
        private const string OlderEditorNoteKey = "StoryFlow.Reconcile.OlderEditorNoteLogged";

        /// <summary>
        /// With the output folder after it, the SessionState key holding what used each asset a sync into that folder
        /// kept because something used it: a "GUID=user GUID,user GUID" line for each.
        /// </summary>
        private const string KeptUsersKey = "StoryFlow.Reconcile.KeptUsers:";

        /// <summary>The title of the progress bar a pass over the project shows.</summary>
        private const string ScanTitle = "Finding what uses the synced assets";

        /// <summary>How many assets a pass reads between two updates of its progress bar.</summary>
        private const int ScanProgressEvery = 100;

        internal const string RefusedRemoval = "Unity refused to remove it";

        /// <summary>What a kept script's line adds when its removed mark could not be written.</summary>
        internal const string NotMarked =
            " Its file could not be written, so starting it still plays its old content instead of refusing.";

        private readonly string _buildDirectory;
        private readonly string _outputPath;
        private readonly string _projectAssetPath;
        private readonly StoryFlowImportReport _report;

        private StoryFlowBuildInfo _build;
        private ReconcilePlan _plan;

        // The record as the sync found it.
        private List<StoryFlowOwnedEntry> _previousEntries = new List<StoryFlowOwnedEntry>();
        private List<StoryFlowProjectAsset.PathAlias> _previousScriptAliases =
            new List<StoryFlowProjectAsset.PathAlias>();
        private List<StoryFlowProjectAsset.PathAlias> _previousCharacterAliases =
            new List<StoryFlowProjectAsset.PathAlias>();
        private string _previousProjectId;
        private string _previousExport;
        private int _previousVersion;

        /// <summary>True once the sync acts on the plan, which ends with writing the record.</summary>
        private bool _writesRecord;

        /// <summary>True for a build from an older StoryFlow Editor, which logs a note once a session.</summary>
        private bool _olderEditor;

        /// <summary>The asset path the import gives each item of the build.</summary>
        private readonly HashSet<string> _buildAssetPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>An owned asset to remove after the import: its entry and why it goes.</summary>
        private sealed class Candidate
        {
            public StoryFlowOwnedEntry Entry;
            public string Why;

            /// <summary>
            /// Why the sync could not move it to its item's path, for an asset left behind its moved item.
            /// </summary>
            public string MoveRefusal;
        }

        private readonly List<Candidate> _candidates = new List<Candidate>();

        /// <summary>An asset the sync moves before the import: its entry, where it is and where it goes.</summary>
        private sealed class Move
        {
            public StoryFlowOwnedEntry Entry;

            /// <summary>The item's key under the identity it has now.</summary>
            public string Key;

            public string From;
            public string OriginalPath;
            public string To;

            /// <summary>The item's path in the build.</summary>
            public string ItemPath;

            public int CandidateIndex = -1;
        }

        /// <summary>The assets refused moves left at a path the build gives another item: moved aside last.</summary>
        private readonly List<Move> _leftBehind = new List<Move>();

        /// <summary>The plan's removals already vacated before the import, each a candidate since.</summary>
        private readonly HashSet<StoryFlowOwnedEntry> _vacatedRemovals = new HashSet<StoryFlowOwnedEntry>();

        /// <summary>Assets that could not be moved aside: the candidate, where it is and why.</summary>
        private readonly List<(int Candidate, string Path, string Reason)> _unmovable =
            new List<(int Candidate, string Path, string Reason)>();

        /// <summary>Items whose asset the plan moves and those whose asset moved, by their key now.</summary>
        private readonly HashSet<string> _movingItems = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _movedItems = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// The asset paths the import must not make an item at, each with the reason its failure gives: an owned asset
        /// of another item could not be moved aside from there.
        /// </summary>
        private readonly Dictionary<string, string> _refusedPaths =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// The items the import must not make, by their key of kind and build path, each with the reason its failure
        /// gives: another moved item claimed the path both are made at.
        /// </summary>
        private readonly Dictionary<string, string> _refusedItems =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// The failures the import reported for the items refused: gate 2 counts them by the refused item.
        /// </summary>
        private readonly HashSet<StoryFlowImportReport.Failure> _refusals =
            new HashSet<StoryFlowImportReport.Failure>();

        // After the import: each item's asset by its key, every asset an item or a current source has, each asset the
        // import holds with its kind and the folders that held an asset this sync moved or removed.
        private readonly Dictionary<string, string> _itemGuids =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _held = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, StoryFlowOwnedKind> _importedAssets =
            new Dictionary<string, StoryFlowOwnedKind>(StringComparer.OrdinalIgnoreCase);
        private readonly List<string> _touchedFolders = new List<string>();

        /// <summary>Owned assets the sync keeps, back in the record pending.</summary>
        private readonly List<StoryFlowOwnedEntry> _keptEntries = new List<StoryFlowOwnedEntry>();

        private StoryFlowReconcile(string buildDirectory, string outputPath, StoryFlowImportReport report)
        {
            _buildDirectory = buildDirectory;
            _outputPath = outputPath;
            _projectAssetPath = StoryFlowImporter.CombineAssetPath(outputPath, "Project.asset");
            _report = report;
        }

        /// <summary>
        /// Before the import: snapshot the record, read the build, check the gates, plan, then vacate and move. A build
        /// the sync can't reconcile stops only the reconcile: the report says why, and the import goes on as before.
        /// </summary>
        public static StoryFlowReconcile Begin(string buildDirectory, string outputPath, StoryFlowImportReport report)
        {
            var sync = new StoryFlowReconcile(buildDirectory, outputPath, report);
            var project = AssetDatabase.LoadAssetAtPath<StoryFlowProjectAsset>(sync._projectAssetPath);
            // A folder with no project yet has an empty record: its first sync adopts the build's project.
            var record = project != null ? project : ScriptableObject.CreateInstance<StoryFlowProjectAsset>();
            try
            {
                sync.BeforeImport(record);
            }
            finally
            {
                if (project == null) UnityEngine.Object.DestroyImmediate(record);
            }
            return sync;
        }

        private void BeforeImport(StoryFlowProjectAsset record)
        {
            _previousEntries = record.OwnedEntries.ConvertAll(Copy);
            _previousScriptAliases = record.ScriptAliases.ConvertAll(Copy);
            _previousCharacterAliases = record.CharacterAliases.ConvertAll(Copy);
            _previousProjectId = record.SyncedProjectId;
            _previousExport = record.LastReconciledExport;
            _previousVersion = record.RecordVersion;

            try
            {
                _build = StoryFlowBuildInfo.Read(_buildDirectory);
            }
            catch (InvalidDataException e)
            {
                _report.NotReconciledReason = e.Message;
                return;
            }

            var mediaHashes = HashBuildMedia();
            _plan = StoryFlowReconcilePlanner.Plan(record, _build, Locate, mediaHashes);
            if (_plan.Skip != null)
            {
                _olderEditor = _plan.Skip == StoryFlowReconcileSkip.NoManifest && !_build.HasContents;
                _report.NotReconciledReason = SkipSentence(_plan.Skip);
                _report.ReasonAlreadyShown = _olderEditor && SessionState.GetBool(OlderEditorNoteKey, false);
                return;
            }
            // What the export could not read is missing from the build as if deleted in StoryFlow Editor
            if (_build.SkippedSources.Count > 0)
            {
                _report.NotReconciledReason = SkippedSentence(_build.SkippedSources);
                return;
            }
            string unread = FirstUnreadScript();
            if (unread != null)
            {
                _report.NotReconciledReason = $"The build is incomplete: {unread} is missing or can't be read. Sync " +
                                              "again once StoryFlow Editor has finished exporting.";
                return;
            }

            _writesRecord = true;
            CollectBuildAssetPaths();
            if (_plan.SwitchedProject)
            {
                _report.NotReconciledReason = "This output folder switched to another StoryFlow Editor project. " +
                                              "Use a separate output folder for each project.";
                return;
            }
            if (_plan.MediaHeld) _report.MediaHeldReason = MediaHeldSentence(mediaHashes);
            MoveBeforeImport();
        }

        /// <summary>
        /// Whether the import must not make the item of kind at sourcePath, its build path, whose asset goes to
        /// assetPath: another item's asset stays there, or another moved item claimed the path. A refused item is
        /// reported as a failure of the import, so its kind's removals wait.
        /// </summary>
        public bool Refuses(StoryFlowOwnedKind kind, string sourcePath, string assetPath)
        {
            if (!_refusedItems.TryGetValue(ItemKey(kind, sourcePath), out string reason) &&
                !_refusedPaths.TryGetValue(assetPath, out reason))
            {
                return false;
            }
            int before = _report.Failures.Count;
            if (kind == StoryFlowOwnedKind.Media) _report.RecordMediaFailure(assetPath, reason);
            else _report.RecordAssetFailure(assetPath, reason);
            if (_report.Failures.Count > before) _refusals.Add(_report.Failures[_report.Failures.Count - 1]);
            return true;
        }

        /// <summary>
        /// After the import has saved what it made: remove, prune, write the record onto project, count the leftovers
        /// earlier imports left (StoryFlowLeftovers) and log the report. True when the record changed: the caller
        /// writes the project asset again then.
        /// </summary>
        public bool AfterImport(StoryFlowProjectAsset project)
        {
            bool changed = false;
            if (_writesRecord)
            {
                CollectItems(project);
                if (!_plan.SwitchedProject)
                {
                    foreach (var entry in _plan.Removals)
                    {
                        if (!_vacatedRemovals.Contains(entry) && AssetPathOf(entry) != null)
                            AddCandidate(entry, GoneWhy(entry));
                    }
                    Remove();
                    MarkKeptScripts();
                    PruneFolders(_touchedFolders, _outputPath);
                    foreach (var entry in _plan.Releases)
                    {
                        _report.Released.Add($"Released {AssetDatabase.GUIDToAssetPath(entry.Guid)}: it is outside " +
                                             $"{_outputPath}, so syncs leave it alone from now on.");
                    }
                }
                changed = WriteRecord(project);
                AliasLines(_plan.ScriptAliases, _previousScriptAliases, "script path");
                AliasLines(_plan.CharacterAliases, _previousCharacterAliases, "character key");
                // Once the record lists what this sync keeps
                if (!_plan.SwitchedProject) _report.Leftovers = StoryFlowLeftovers.Count(project, _outputPath);
            }
            LogReport();
            return changed;
        }

        // ---- Before the import ----

        private string SkipSentence(string skip)
        {
            switch (skip)
            {
                case StoryFlowReconcileSkip.NoManifest:
                    return _build.HasContents
                        ? "The project has no project id yet, which happens when its .storyflow file is read-only. " +
                          "Make that file writable, open the project in StoryFlow Editor and sync again."
                        : "The build comes from an older StoryFlow Editor, which lists no contents. A newer " +
                          "StoryFlow Editor is needed to move and remove synced assets.";
                case StoryFlowReconcileSkip.InvalidIds:
                    return "The build lists a script with a missing or repeated id. Export it again from " +
                           "StoryFlow Editor.";
                case StoryFlowReconcileSkip.PathOutsideBuild:
                    return "The build lists a file outside its build folder. Export it again from StoryFlow Editor.";
                default:
                    return "The build is older than the last one synced, so it removes nothing newer.";
            }
        }

        /// <summary>
        /// Why the sync moves and removes no media: a Data Only build holds none, and a media file the build lists and
        /// does not hold would read as unused. StoryFlow Editor lists a medium whose file is missing from its project,
        /// so one broken reference holds every media move and removal: the sentence names the first such file and how
        /// many more. buildMediaHashes holds each media file the build holds.
        /// </summary>
        private string MediaHeldSentence(Dictionary<string, string> buildMediaHashes)
        {
            const string held = "Media were neither moved nor removed: ";
            if (_build.DataOnly)
                return held + "the build was exported with Data Only (Skip Assets), so it holds no media.";
            var missing = _build.Media.FindAll(path => !buildMediaHashes.ContainsKey(path));
            int more = missing.Count - 1;
            return more == 0
                ? held + $"{missing[0]} is listed in the build but isn't in it, as happens when its file is missing " +
                  "from the StoryFlow Editor project. Fix that reference in StoryFlow Editor, then sync again."
                : held + $"{missing[0]} and {more} more media {(more == 1 ? "file" : "files")} are listed in the " +
                  "build but aren't in it, as happens when their files are missing from the StoryFlow Editor " +
                  "project. Fix those references in StoryFlow Editor, then sync again.";
        }

        /// <summary>
        /// Why a build whose export skipped sources it could not read reconciles nothing: the first of them, and how
        /// many more.
        /// </summary>
        private static string SkippedSentence(List<string> skipped)
        {
            int more = skipped.Count - 1;
            return more == 0
                ? $"StoryFlow Editor could not read {skipped[0]} when it exported this build. Fix it in StoryFlow " +
                  "Editor, then sync again."
                : $"StoryFlow Editor could not read {skipped[0]} and {more} more {(more == 1 ? "file" : "files")} " +
                  "when it exported this build. Fix them in StoryFlow Editor, then sync again.";
        }

        /// <summary>
        /// Where an entry's asset is now, by its GUID: at the path the import gives its item, elsewhere in the output
        /// folder, outside it or gone.
        /// </summary>
        private EntryLocation Locate(StoryFlowOwnedEntry entry)
        {
            string path = AssetPathOf(entry);
            if (path == null) return EntryLocation.Missing;
            if (!IsInFolder(path)) return EntryLocation.Outside;
            return SamePath(path, AssetPath(entry.Kind, entry.SourcePath))
                ? EntryLocation.Inside
                : EntryLocation.InsideElsewhere;
        }

        /// <summary>The content hash of each media file the build holds, by its contents.media path.</summary>
        private Dictionary<string, string> HashBuildMedia()
        {
            var hashes = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string path in _build.Media)
            {
                string file = FileInBuild(path);
                if (file == null || !File.Exists(file)) continue;
                try
                {
                    hashes[path] = StoryFlowImporter.CachedFileHash(file);
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    // A file that can't be read counts as not in the build: media are held this sync.
                }
            }
            return hashes;
        }

        /// <summary>
        /// The file a path the build lists names, the way the import combines it, or null for a path that would leave
        /// the build (absolute or with a ".." in it) or that no file can have.
        /// </summary>
        private string FileInBuild(string buildPath)
        {
            if (string.IsNullOrEmpty(buildPath)) return null;
            foreach (string segment in buildPath.Replace('\\', '/').Split('/'))
            {
                if (segment == "..") return null;
            }
            try
            {
                return Path.IsPathRooted(buildPath) ? null : Path.Combine(_buildDirectory, buildPath);
            }
            catch (ArgumentException)
            {
                return null;
            }
        }

        /// <summary>Gate 1: every script the build lists reads and parses, or the first that doesn't.</summary>
        private string FirstUnreadScript()
        {
            foreach (var (path, _) in _build.Scripts)
            {
                string file = FileInBuild(path);
                try
                {
                    if (file == null) return path;
                    JObject.Parse(File.ReadAllText(file));
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is JsonException ||
                                          e is NotSupportedException)
                {
                    return path;
                }
            }
            return null;
        }

        private void CollectBuildAssetPaths()
        {
            foreach (var (path, _) in _build.Scripts)
                _buildAssetPaths.Add(AssetPath(StoryFlowOwnedKind.Script, path));
            foreach (string key in _build.CharacterIdToKey.Values)
                _buildAssetPaths.Add(AssetPath(StoryFlowOwnedKind.Character, key));
            foreach (string id in _build.DataAssetIds)
                _buildAssetPaths.Add(AssetPath(StoryFlowOwnedKind.DataAsset, id));
            foreach (string path in _build.Media)
            {
                if (StoryFlowImporter.IsMediaFile(path))
                    _buildAssetPaths.Add(AssetPath(StoryFlowOwnedKind.Media, path));
            }
        }

        /// <summary>
        /// Before the import: move aside each vacated asset, then move the moved ones, a move waiting while its
        /// destination holds an asset that moves away first. Last, move aside what a refused move left at a path the
        /// build gives another item. An asset that can't be moved aside stays, and the import is refused at its path.
        /// </summary>
        private void MoveBeforeImport()
        {
            var asides = new List<Move>();
            foreach (var (entry, _) in _plan.Vacate)
            {
                string path = AssetPathOf(entry);
                if (path != null) asides.Add(Aside(entry, path));
            }
            // So is an asset of an item gone from the build that was moved by hand to another item's path.
            foreach (var entry in _plan.Removals)
            {
                string path = AssetPathOf(entry);
                if (path == null || !_buildAssetPaths.Contains(path)) continue;
                _vacatedRemovals.Add(entry);
                asides.Add(Aside(entry, path));
            }

            var moves = new List<Move>();
            foreach (var (entry, to) in _plan.Moves)
            {
                string key = ItemKey(entry.Kind, entry.Kind == StoryFlowOwnedKind.Media ? to : entry.Identity);
                _movingItems.Add(key);
                string path = AssetPathOf(entry);
                if (path == null) continue;
                var move = new Move
                {
                    Entry = entry, Key = key, From = path, OriginalPath = path, To = AssetPath(entry.Kind, to),
                    ItemPath = to
                };
                if (entry.Kind == StoryFlowOwnedKind.Media && !StoryFlowImporter.IsMediaFile(to))
                    RefuseMove(move, "its new file is of a format the import makes no asset of");
                else if (!string.Equals(path, move.To, StringComparison.Ordinal))
                    moves.Add(move);
            }

            // The first move to a path claims it. A later one is a blocked move whose item is not imported there, so it
            // never goes into the asset the first one brings.
            var claims = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int index = 0; index < moves.Count;)
            {
                var move = moves[index];
                if (claims.TryGetValue(move.To, out string claimant))
                {
                    RefuseMove(move, $"another item of the build also goes to {move.To}");
                    _refusedItems[ItemKey(move.Entry.Kind, move.ItemPath)] =
                        $"it would be made into {move.To}, where {claimant} goes too. Rename one of them in " +
                        "StoryFlow Editor, then sync again";
                    moves.RemoveAt(index);
                    continue;
                }
                claims.Add(move.To, move.ItemPath);
                index++;
            }

            foreach (var aside in asides) MoveAside(aside);

            var pending = new List<Move>();
            foreach (var move in moves)
            {
                string refusal = ReadOnlyRefusal(move.From);
                if (refusal != null) RefuseMove(move, refusal);
                else pending.Add(move);
            }
            while (pending.Count > 0)
            {
                bool progress = false;
                for (int index = 0; index < pending.Count;)
                {
                    var move = pending[index];
                    var occupant = OccupantAt(move, pending, out string reason);
                    if (occupant == Occupant.Mover)
                    {
                        index++;
                        continue;
                    }
                    if (occupant == Occupant.Taken)
                    {
                        RefuseMove(move, reason);
                    }
                    else if (MoveTo(move.From, move.To, _buildAssetPaths, out reason))
                    {
                        _report.Moved.Add($"Moved {move.OriginalPath} to {move.To}.");
                        Touch(move.OriginalPath);
                        _movedItems.Add(move.Key);
                    }
                    else
                    {
                        RefuseMove(move, reason);
                    }
                    pending.RemoveAt(index);
                    progress = true;
                }
                if (!progress)
                {
                    // Every move left waits on another. One whose path another waits on goes to a temporary name,
                    // which lets that one move. Nothing waits on a temporary name, so no move goes to one twice and the
                    // moves end. A pass without progress always has such a move: a move waits only on an asset another
                    // pending move takes away.
                    int awaited = pending.FindIndex(move => pending.Exists(other => SamePath(other.To, move.From)));
                    int index = Math.Max(awaited, 0);
                    var move = pending[index];
                    string reason = "it waits on a move that never comes";
                    string temporary =
                        awaited < 0 ? null : FreePathBeside(move.OriginalPath, "_Moving", _buildAssetPaths);
                    if (temporary != null && MoveTo(move.From, temporary, _buildAssetPaths, out reason))
                    {
                        move.From = temporary;
                    }
                    else
                    {
                        RefuseMove(move, reason);
                        pending.RemoveAt(index);
                    }
                }
            }

            foreach (var left in _leftBehind) MoveAside(left);
            if (_unmovable.Count > 0) RefuseImportsOverUnmovable();
        }

        private enum Occupant
        {
            Free,

            /// <summary>An asset that moves away first.</summary>
            Mover,

            Taken
        }

        /// <summary>What is at the path a move goes to, with reason saying why for one that is taken.</summary>
        private static Occupant OccupantAt(Move move, List<Move> pending, out string reason)
        {
            reason = null;
            // A move that changes only the case finds the asset itself there on a file system that ignores case.
            if (SamePath(move.To, move.From) || !(File.Exists(move.To) || Directory.Exists(move.To)))
                return Occupant.Free;
            reason = $"another asset is already at {move.To}";
            return pending.Exists(other => other != move && SamePath(other.From, move.To))
                ? Occupant.Mover
                : Occupant.Taken;
        }

        /// <summary>
        /// A move that can't happen: the import makes the item a new asset at its path, and the old one goes as a
        /// removal would. Left at a path the build gives another item, the old one is moved aside first, once every
        /// move is done.
        /// </summary>
        private void RefuseMove(Move move, string reason)
        {
            int index = AddCandidate(move.Entry, $"its item is now at {move.ItemPath}");
            _candidates[index].MoveRefusal = reason;
            string path = AssetPathOf(move.Entry);
            if (path != null && _buildAssetPaths.Contains(path))
            {
                _leftBehind.Add(new Move
                {
                    Entry = move.Entry, From = path, ItemPath = move.ItemPath, CandidateIndex = index
                });
            }
        }

        /// <summary>
        /// Vacate a path the build gives another item: move the asset there aside, beside it, where it goes with the
        /// removals once the import has made that item. One that can't be moved stays, and the import is refused at it.
        /// </summary>
        private void MoveAside(Move aside)
        {
            string reason = ReadOnlyRefusal(aside.From);
            if (reason == null &&
                MoveTo(aside.From, FreePathBeside(aside.From, "_Replaced", _buildAssetPaths), _buildAssetPaths,
                    out reason))
            {
                return;
            }
            _unmovable.Add((aside.CandidateIndex, aside.From, reason));
        }

        /// <summary>
        /// An owned asset that could not be moved aside from the path an item of the build now has never goes to that
        /// item. The import is refused at the path, with a failure that says why and what uses the asset, so the item
        /// is not imported this sync, and the asset stays in the record, pending, listed as kept.
        /// </summary>
        private void RefuseImportsOverUnmovable()
        {
            // StoryFlow's own assets, which the import is about to write, are no use of it.
            var own = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in _previousEntries)
            {
                string path = AssetPathOf(entry);
                if (path != null) own.Add(path);
            }
            var users = UsersOf(_unmovable.ConvertAll(item => item.Path), _projectAssetPath, own);
            foreach (var (index, path, reason) in _unmovable)
            {
                var candidate = _candidates[index];
                string inUse = users[path].Count > 0 ? " " + StillUse(users[path]) + "." : "";
                _refusedPaths[path] = "the asset there " +
                    (IsItemOfBuild(candidate.Entry)
                        ? "is an older copy of an item the build has elsewhere"
                        : candidate.Entry.Kind == StoryFlowOwnedKind.Media
                            ? "is a media file nothing in StoryFlow Editor uses any more"
                            : "belongs to an item that was deleted in StoryFlow Editor") +
                    $", and the sync could not move it aside because {reason}.{inUse} Move or delete that asset by " +
                    "hand, then sync again";

                KeepPending(candidate.Entry);
                string couldNot = candidate.MoveRefusal == null
                    ? $"the sync could not move it aside because {reason}"
                    : candidate.MoveRefusal == reason
                        ? $"the sync could not move it there or aside because {reason}"
                        : $"the sync could not move it there because {candidate.MoveRefusal}, nor aside because " +
                          reason;
                _report.Kept.Add($"Kept {path}: {candidate.Why}, but {couldNot}, so the item now at its path was not " +
                                 $"imported.{inUse}");
            }
        }

        /// <summary>
        /// Moves the asset at from to to through the AssetDatabase, which keeps its GUID and .meta: validated first,
        /// the destination's folder made, and a change of case alone through a temporary name, none of reserved. What
        /// is there afterwards decides, since an asset modification processor may refuse the move or make it itself.
        /// </summary>
        internal static bool MoveTo(string from, string to, ICollection<string> reserved, out string reason)
        {
            if (SamePath(from, to) && !string.Equals(from, to, StringComparison.Ordinal))
            {
                string temporary = FreePathBeside(from, "_Moving", reserved);
                return MoveTo(from, temporary, reserved, out reason) && MoveTo(temporary, to, reserved, out reason);
            }
            StoryFlowImporter.EnsureDirectory(StoryFlowImporter.AssetParentFolder(to));
            string guid = AssetDatabase.AssetPathToGUID(from);
            string error = AssetDatabase.ValidateMoveAsset(from, to);
            if (error.Length == 0) error = AssetDatabase.MoveAsset(from, to);
            if (error.Length == 0 && SamePath(AssetDatabase.GUIDToAssetPath(guid), to) && File.Exists(to))
            {
                reason = null;
                return true;
            }
            reason = error.Length > 0 ? $"Unity refused to move it ({error.TrimEnd('.')})" : "Unity did not move it";
            return false;
        }

        /// <summary>
        /// A free path beside path, its name with suffix, none of reserved: the paths the build's items are made at.
        /// </summary>
        internal static string FreePathBeside(string path, string suffix, ICollection<string> reserved)
        {
            string folder = StoryFlowImporter.AssetParentFolder(path);
            string name = Path.GetFileNameWithoutExtension(path);
            string extension = Path.GetExtension(path);
            for (int number = 1; ; number++)
            {
                string free = StoryFlowImporter.CombineAssetPath(folder,
                    name + suffix + (number == 1 ? "" : number.ToString(CultureInfo.InvariantCulture)) + extension);
                if (!File.Exists(free) && !Directory.Exists(free) && !reserved.Contains(free)) return free;
            }
        }

        // ---- After the import ----

        /// <summary>Each item's asset now and every asset an item has or a current source maps to.</summary>
        private void CollectItems(StoryFlowProjectAsset project)
        {
            foreach (var reference in project.ScriptReferences)
                Imported(reference.Asset, StoryFlowOwnedKind.Script);
            foreach (var reference in project.CharacterReferences)
                Imported(reference.Asset, StoryFlowOwnedKind.Character);
            foreach (var asset in project.DataAssetReferences)
                Imported(asset, StoryFlowOwnedKind.DataAsset);
            foreach (var entry in project.ResolvedAssetEntries) Hold(entry.Asset);
            foreach (var reference in project.ScriptReferences)
            {
                if (reference.Asset == null) continue;
                foreach (var entry in reference.Asset.ResolvedAssetEntries) Hold(entry.Asset);
            }
            foreach (var reference in project.CharacterReferences)
            {
                if (reference.Asset != null) Hold(reference.Asset.ResolvedImage);
            }
            // What a current source maps to stays even when the import made nothing there.
            _held.UnionWith(_buildAssetPaths);

            foreach (var (path, id) in _build.Scripts)
            {
                string key = StoryFlowImporter.ScriptKey(path);
                MadeItem(StoryFlowOwnedKind.Script, id, project.ScriptReferences.Find(item => item.Path == key)?.Asset);
            }
            foreach (var character in _build.CharacterIdToKey)
            {
                MadeItem(StoryFlowOwnedKind.Character, character.Key,
                    project.CharacterReferences.Find(item => item.Path == character.Value)?.Asset);
            }
            foreach (string id in _build.DataAssetIds)
            {
                MadeItem(StoryFlowOwnedKind.DataAsset, id,
                    project.DataAssetReferences.Find(item => item != null && item.Id == id));
            }
            foreach (string path in _build.Media)
            {
                string assetPath = AssetPath(StoryFlowOwnedKind.Media, path);
                // At a refused path the asset is another item's, and a refused item made none.
                if (!StoryFlowImporter.IsMediaFile(path) || _refusedPaths.ContainsKey(assetPath) ||
                    _refusedItems.ContainsKey(ItemKey(StoryFlowOwnedKind.Media, path)) || !File.Exists(assetPath))
                {
                    continue;
                }
                Type type = AssetDatabase.GetMainAssetTypeAtPath(assetPath);
                string guid = AssetDatabase.AssetPathToGUID(assetPath);
                if (type != null && IsOfKind(type, StoryFlowOwnedKind.Media) && guid.Length > 0)
                    _itemGuids[ItemKey(StoryFlowOwnedKind.Media, path)] = guid;
            }
        }

        /// <summary>An asset the import holds for an item now: no use of its counts, and it is never removed.</summary>
        private void Imported(UnityEngine.Object asset, StoryFlowOwnedKind kind)
        {
            string path = asset != null ? AssetDatabase.GetAssetPath(asset) : null;
            if (string.IsNullOrEmpty(path)) return;
            _importedAssets[path] = kind;
            _held.Add(path);
        }

        private void Hold(UnityEngine.Object asset)
        {
            string path = asset != null ? AssetDatabase.GetAssetPath(asset) : null;
            if (!string.IsNullOrEmpty(path)) _held.Add(path);
        }

        private void MadeItem(StoryFlowOwnedKind kind, string identity, UnityEngine.Object asset)
        {
            string path = asset != null ? AssetDatabase.GetAssetPath(asset) : null;
            string guid = string.IsNullOrEmpty(path) ? "" : AssetDatabase.AssetPathToGUID(path);
            if (guid.Length > 0) _itemGuids[ItemKey(kind, identity)] = guid;
        }

        /// <summary>
        /// After the import: each candidate, one at a time, when the import of its kind went cleanly, the editor is not
        /// playing and nothing uses it. A candidate drops out without a word when its asset is gone, an item now has
        /// it, a current source maps to it or it is outside the output folder.
        /// </summary>
        private void Remove()
        {
            var removable = new List<(Candidate Candidate, string Path)>();
            foreach (var candidate in _candidates)
            {
                string path = AssetPathOf(candidate.Entry);
                if (path != null && !_held.Contains(path) && IsInFolder(path)) removable.Add((candidate, path));
            }
            if (removable.Count == 0) return;
            // Scripts, characters and Data Assets before media, which they hold
            var ordered = new List<(Candidate Candidate, string Path)>();
            foreach (StoryFlowOwnedKind kind in Enum.GetValues(typeof(StoryFlowOwnedKind)))
                ordered.AddRange(removable.FindAll(item => item.Candidate.Entry.Kind == kind));

            bool playing = EditorApplication.isPlayingOrWillChangePlaymode;
            var paths = ordered.ConvertAll(item => item.Path);
            // Gate 2 first: what uses a candidate is asked only when a removal could take it
            var unclean = playing ? null : UncleanImport();
            var asked = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int index = 0; !playing && index < ordered.Count; index++)
            {
                if (unclean[ordered[index].Candidate.Entry.Kind] == null) asked.Add(paths[index]);
            }
            var remembered = RememberedUsers();
            var users = asked.Count > 0 ? UsersOfCandidates(new List<string>(asked), remembered) : null;
            var kept = new Dictionary<int, string>();
            var usedBy = new Dictionary<int, List<string>>();
            var removed = RemoveEach(paths, (index, removedPaths) =>
            {
                if (playing) return "the editor is in Play Mode, so removals wait for the next sync";
                string blocker = unclean[ordered[index].Candidate.Entry.Kind];
                if (blocker != null) return blocker;
                // What this sync removed already is no use
                var stillUsing = users[paths[index]].FindAll(user => !removedPaths.Contains(user));
                if (stillUsing.Count == 0) return null;
                usedBy[index] = stillUsing;
                return StillUse(stillUsing);
            }, kept);
            RememberUsers(paths, asked, removed, usedBy, remembered);

            for (int index = 0; index < ordered.Count; index++)
            {
                var (candidate, path) = ordered[index];
                if (kept.TryGetValue(index, out string blocker))
                {
                    Keep(candidate, path, blocker);
                }
                else if (removed.Contains(index))
                {
                    _report.Removed.Add(candidate.MoveRefusal == null
                        ? $"Removed {path}: {candidate.Why}."
                        : $"Removed {path}: {candidate.Why}, where the sync could not move it because " +
                          $"{candidate.MoveRefusal}.");
                    Touch(path);
                }
            }
        }

        /// <summary>
        /// What uses each of targets, the candidates a removal could take. One a sync kept earlier this editor session
        /// is asked first of what used it then (remembered, by GUID), and one of those that still uses it keeps it,
        /// with no pass over the project. When a target has none that still does, one full pass (UsersOf) answers for
        /// every target, since it costs the same for all: so every list is whole whenever a removal may follow, and a
        /// candidate is never removed for a user remembered for it that this sync removes, while something else uses
        /// it.
        /// </summary>
        private Dictionary<string, List<string>> UsersOfCandidates(List<string> targets,
            Dictionary<string, List<string>> remembered)
        {
            var users = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (string target in targets)
            {
                var still = new List<string>();
                if (remembered.TryGetValue(AssetDatabase.AssetPathToGUID(target), out var userGuids))
                {
                    foreach (string userGuid in userGuids)
                    {
                        string user = AssetDatabase.GUIDToAssetPath(userGuid);
                        if (IsUser(user, _projectAssetPath, _importedAssets.Keys) && !SamePath(user, target) &&
                            Array.Exists(AssetDatabase.GetDependencies(user, false), path => SamePath(path, target)))
                        {
                            still.Add(user);
                        }
                    }
                }
                if (still.Count == 0) return UsersOf(targets, _projectAssetPath, _importedAssets.Keys);
                users[target] = still;
            }
            return users;
        }

        /// <summary>
        /// What used each asset a sync into this output folder kept this editor session because something used it,
        /// by the asset's GUID: SessionState keeps it across domain reloads until the editor quits.
        /// </summary>
        private Dictionary<string, List<string>> RememberedUsers()
        {
            var remembered = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (string line in SessionState.GetString(KeptUsersKey + _outputPath, "").Split('\n'))
            {
                int equals = line.IndexOf('=');
                if (equals <= 0) continue;
                remembered[line.Substring(0, equals)] = new List<string>(
                    line.Substring(equals + 1).Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries));
            }
            return remembered;
        }

        /// <summary>
        /// Remembers for this editor session what uses each candidate at paths that the sync kept because something
        /// uses it (usedBy), so the next sync asks those first. One removed, or asked about and used by nothing, is
        /// forgotten; one the sync could not ask about (not in asked: the editor plays, or its kind's import had
        /// errors) keeps what was remembered. Only this sync's candidates stay remembered.
        /// </summary>
        private void RememberUsers(List<string> paths, HashSet<string> asked, HashSet<int> removed,
            Dictionary<int, List<string>> usedBy, Dictionary<string, List<string>> remembered)
        {
            var lines = new List<string>();
            for (int index = 0; index < paths.Count; index++)
            {
                string guid = AssetDatabase.AssetPathToGUID(paths[index]);
                if (removed.Contains(index) || guid.Length == 0) continue;
                List<string> userGuids = null;
                if (usedBy.TryGetValue(index, out var users))
                    userGuids = users.ConvertAll(user => AssetDatabase.AssetPathToGUID(user));
                else if (!asked.Contains(paths[index]))
                    remembered.TryGetValue(guid, out userGuids);
                userGuids?.RemoveAll(string.IsNullOrEmpty);
                if (userGuids != null && userGuids.Count > 0) lines.Add(guid + "=" + string.Join(",", userGuids));
            }
            SessionState.SetString(KeptUsersKey + _outputPath, string.Join("\n", lines));
        }

        /// <summary>
        /// Removes in turn each asset at paths that blockerOf lets go, one at a time inside one asset editing scope,
        /// and never past a read-only file without version control. blockerOf(index, removed) is asked in order, with
        /// the paths removed so far: null to remove the asset at paths[index], else why it stays. One gone by then,
        /// with an earlier one, is passed over. What is left once the scope has closed decides, not the call: Unity
        /// may finish a removal only then. Gives the indexes removed, and kept gets why each other one stays.
        /// </summary>
        internal static HashSet<int> RemoveEach(List<string> paths, Func<int, ICollection<string>, string> blockerOf,
            Dictionary<int, string> kept)
        {
            var tried = new List<int>();
            var removedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            AssetDatabase.StartAssetEditing();
            try
            {
                for (int index = 0; index < paths.Count; index++)
                {
                    string path = paths[index];
                    // Gone with an earlier one: nothing to remove
                    if (AssetDatabase.AssetPathToGUID(path).Length == 0 || !File.Exists(path)) continue;
                    string blocker = blockerOf(index, removedPaths) ?? ReadOnlyRefusal(path);
                    if (blocker == null && !RemoveAsset(path)) blocker = RefusedRemoval;
                    if (blocker != null)
                    {
                        kept[index] = blocker;
                        continue;
                    }
                    tried.Add(index);
                    removedPaths.Add(path);
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }

            var removed = new HashSet<int>();
            foreach (int index in tried)
            {
                if (File.Exists(paths[index])) kept[index] = RefusedRemoval;
                else removed.Add(index);
            }
            return removed;
        }

        /// <summary>
        /// Through version control when Unity has a provider, which the trash would leave out of step; else to the
        /// trash, where the user can get it back. An asset modification processor may refuse either.
        /// </summary>
        private static bool RemoveAsset(string path)
        {
            return StoryFlowImporter.HasActiveVersionControl()
                ? AssetDatabase.DeleteAsset(path)
                : AssetDatabase.MoveAssetToTrash(path);
        }

        /// <summary>
        /// Gate 2, by kind: null when the import made and saved every listed script and every item of the kind, else
        /// why nothing of the kind is removed. Every error the import reports leaves one of those marks: an item it
        /// refused or could not make is missing, and one it could not write has a failure at its asset's path.
        /// </summary>
        private Dictionary<StoryFlowOwnedKind, string> UncleanImport()
        {
            var failed = new HashSet<StoryFlowOwnedKind>();
            bool projectFailed = false;
            foreach (var failure in _report.Failures)
            {
                // A refused item is missing, which counts it.
                if (_refusals.Contains(failure)) continue;
                if (failure.Kind != StoryFlowImportReport.FailureKind.Asset) failed.Add(StoryFlowOwnedKind.Media);
                else if (SamePath(failure.Path, _projectAssetPath)) projectFailed = true;
                else if (_importedAssets.TryGetValue(failure.Path, out var kind)) failed.Add(kind);
            }
            bool Made(StoryFlowOwnedKind kind, string identity) => _itemGuids.ContainsKey(ItemKey(kind, identity));
            bool scripts = !failed.Contains(StoryFlowOwnedKind.Script) &&
                           !_build.Scripts.Exists(script => !Made(StoryFlowOwnedKind.Script, script.Id));

            var unclean = new Dictionary<StoryFlowOwnedKind, string>();
            foreach (StoryFlowOwnedKind kind in Enum.GetValues(typeof(StoryFlowOwnedKind)))
            {
                bool clean = !failed.Contains(kind);
                switch (kind)
                {
                    case StoryFlowOwnedKind.Character:
                        foreach (string id in _build.CharacterIdToKey.Keys) clean &= Made(kind, id);
                        break;
                    case StoryFlowOwnedKind.DataAsset:
                        foreach (string id in _build.DataAssetIds) clean &= Made(kind, id);
                        break;
                    case StoryFlowOwnedKind.Media:
                        // A file of a format the import makes no asset of has none to look for
                        foreach (string path in _build.Media)
                            clean &= !StoryFlowImporter.IsMediaFile(path) || Made(kind, path);
                        break;
                }

                unclean[kind] = projectFailed
                    ? "this sync could not save the project asset, so it removed nothing"
                    : !scripts
                        ? "this sync could not import and save every script the build lists, so it removed nothing"
                        : clean ? null : $"this sync had errors importing {KindNoun(kind)}, so it removed none of them";
            }
            return unclean;
        }

        private void Keep(Candidate candidate, string path, string blocker)
        {
            KeepPending(candidate.Entry);
            if (candidate.MoveRefusal == null)
                _report.Kept.Add($"Kept {path}: {candidate.Why}, but {blocker}.");
            else if (candidate.MoveRefusal == blocker)
                _report.Kept.Add($"Kept {path}: {candidate.Why}, but the sync could neither move it there nor " +
                                 $"remove it because {blocker}.");
            else
                _report.Kept.Add($"Kept {path}: {candidate.Why}. The sync could not move it there because " +
                                 $"{candidate.MoveRefusal}, nor remove it because {blocker}.");
        }

        private void KeepPending(StoryFlowOwnedEntry entry)
        {
            var kept = Copy(entry);
            kept.Pending = true;
            _keptEntries.Add(kept);
        }

        /// <summary>
        /// Marks every script asset the sync keeps, whatever keeps it, so starting it refuses instead of playing its
        /// old content: one whose script was deleted in StoryFlow Editor, and a kept copy of a script the build still
        /// has, whose mark names the path that script has now. A mark that can't be written is said in the asset's
        /// Kept line.
        /// </summary>
        private void MarkKeptScripts()
        {
            foreach (var entry in _keptEntries)
            {
                if (entry.Kind != StoryFlowOwnedKind.Script) continue;
                string path = AssetPathOf(entry);
                if (path == null ||
                    StoryFlowImporter.MarkRemovedFromStoryFlowEditor(path, _report, ScriptPathNow(entry)))
                {
                    continue;
                }
                string listed = "Kept " + path + ": ";
                int line = _report.Kept.FindIndex(kept => kept.StartsWith(listed, StringComparison.Ordinal));
                if (line >= 0) _report.Kept[line] += NotMarked;
            }
        }

        /// <summary>
        /// The path the build gives the script of a script entry, as GetScriptByPath looks it up, or null when its
        /// script is gone from the build.
        /// </summary>
        private string ScriptPathNow(StoryFlowOwnedEntry entry)
        {
            foreach (var (path, id) in _build.Scripts)
            {
                if (string.Equals(id, entry.Identity, StringComparison.OrdinalIgnoreCase))
                    return StoryFlowImporter.ScriptKey(path);
            }
            return null;
        }

        /// <summary>
        /// Bottom up, each of the touched folders in the output folder outputPath, which held an asset that was moved
        /// or removed, once empty of every file, and each emptied folder above it: never the output folder itself, and
        /// never past a read-only .meta without version control.
        /// </summary>
        internal static void PruneFolders(List<string> touched, string outputPath)
        {
            touched.Sort((a, b) => b.Length.CompareTo(a.Length));
            var pruned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string start in touched)
            {
                for (string folder = start;
                     IsInFolder(folder, outputPath) && !pruned.Contains(folder) &&
                     AssetDatabase.IsValidFolder(folder) && Directory.Exists(folder) &&
                     Directory.GetFileSystemEntries(folder).Length == 0;
                     folder = StoryFlowImporter.AssetParentFolder(folder))
                {
                    if (ReadOnlyRefusal(folder) != null || !AssetDatabase.DeleteAsset(folder)) break;
                    pruned.Add(folder);
                }
            }
        }

        /// <summary>
        /// The record after this sync: the plan's entries with the asset each item has now and every owned asset the
        /// sync kept, pending. After a switch to another project, what the previous project's record held is left alone
        /// by Clean Up Leftovers from now on (IgnoredLeftovers), and that list forgets what the record owns again or is
        /// gone. True when the record or that list differs from what the sync found.
        /// </summary>
        private bool WriteRecord(StoryFlowProjectAsset project)
        {
            var entries = new List<StoryFlowOwnedEntry>();
            foreach (var planned in _plan.NewEntries)
            {
                var entry = Copy(planned);
                if (entry.Pending || !IsItemOfBuild(entry))
                {
                    // Media held, kept as they are
                    entries.Add(entry);
                    continue;
                }
                string key = ItemKey(entry.Kind, entry.Identity);
                if (_itemGuids.TryGetValue(key, out string guid))
                {
                    entry.Guid = guid;
                    entries.Add(entry);
                }
                else if ((_movedItems.Contains(key) || !_movingItems.Contains(key)) && AssetPathOf(entry) != null)
                {
                    // The import made no asset for the item: it keeps the one it has, moved or not. A blocked move's
                    // old asset went with the candidates.
                    entries.Add(entry);
                }
            }
            entries.AddRange(_keptEntries);

            bool changed = !SameEntries(entries, _previousEntries) ||
                           !SameAliases(_plan.ScriptAliases, _previousScriptAliases) ||
                           !SameAliases(_plan.CharacterAliases, _previousCharacterAliases) ||
                           !string.Equals(_previousProjectId, _build.ProjectId, StringComparison.Ordinal) ||
                           !string.Equals(_previousExport, _build.Modified, StringComparison.Ordinal) ||
                           _previousVersion != 1;
            project.OwnedEntries = entries;
            project.ScriptAliases = _plan.ScriptAliases;
            project.CharacterAliases = _plan.CharacterAliases;
            project.SyncedProjectId = _build.ProjectId;
            project.LastReconciledExport = _build.Modified;
            project.RecordVersion = 1;

            // The previous project's assets stay where they are, and this project never offers them as its leftovers
            int ignored = project.IgnoredLeftovers.Count;
            if (_plan.SwitchedProject)
            {
                foreach (var entry in _previousEntries)
                {
                    if (!string.IsNullOrEmpty(entry.Guid) && !project.IgnoredLeftovers.Contains(entry.Guid))
                        project.IgnoredLeftovers.Add(entry.Guid);
                }
            }
            bool dropped = StoryFlowLeftovers.DropStaleIgnored(project);
            return changed || dropped || project.IgnoredLeftovers.Count != ignored;
        }

        private void AliasLines(List<StoryFlowProjectAsset.PathAlias> aliases,
            List<StoryFlowProjectAsset.PathAlias> previous, string what)
        {
            foreach (var alias in aliases)
            {
                var before = previous.Find(item =>
                    string.Equals(item.From, alias.From, StringComparison.OrdinalIgnoreCase));
                if (before == null || !string.Equals(before.To, alias.To, StringComparison.Ordinal))
                {
                    _report.Aliased.Add($"Aliased the old {what} {alias.From} to {alias.To}, so anything still " +
                                        "naming it finds the moved item. Update those names when you can.");
                }
            }
        }

        private void LogReport()
        {
            if (_olderEditor)
            {
                // Once a session, the note in place of the reason, which says the same
                if (!_report.ReasonAlreadyShown)
                {
                    SessionState.SetBool(OlderEditorNoteKey, true);
                    Debug.Log("[StoryFlow] This build comes from an older StoryFlow Editor, so syncs only add and " +
                              "update assets. A newer StoryFlow Editor enables cleanup: syncs then also move and " +
                              "remove assets when files are moved or deleted.");
                }
            }
            else if (_report.NotReconciledReason != null)
            {
                Debug.Log("[StoryFlow] Nothing was moved or removed. " + _report.NotReconciledReason);
            }
            if (_report.MediaHeldReason != null) Debug.Log("[StoryFlow] " + _report.MediaHeldReason);
            foreach (var lines in new[] { _report.Moved, _report.Removed, _report.Released, _report.Aliased })
            {
                foreach (string line in lines) Debug.Log("[StoryFlow] " + line);
            }
            foreach (string line in _report.Kept) Debug.LogWarning("[StoryFlow] " + line);
            if (_report.Leftovers > 0)
                Debug.Log("[StoryFlow] " + StoryFlowLeftovers.Note(_report.Leftovers, _outputPath));
        }

        // ---- Shared ----

        /// <summary>
        /// What uses each of targets: one pass over the project's assets, scenes and prefabs, each asked for what it
        /// holds directly, with a progress bar while it reads them. StoryFlow's own assets are no use: the project
        /// asset at projectAssetPath and own.
        /// </summary>
        internal static Dictionary<string, List<string>> UsersOf(List<string> targets, string projectAssetPath,
            ICollection<string> own)
        {
            var users = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (string target in targets) users[target] = new List<string>();
            string[] paths = AssetDatabase.GetAllAssetPaths();
            try
            {
                for (int index = 0; index < paths.Length; index++)
                {
                    string path = paths[index];
                    if (index % ScanProgressEvery == 0)
                        EditorUtility.DisplayProgressBar(ScanTitle, path, (float)index / paths.Length);
                    if (!IsUser(path, projectAssetPath, own)) continue;
                    foreach (string dependency in AssetDatabase.GetDependencies(path, false))
                    {
                        if (users.TryGetValue(dependency, out var list) && !SamePath(dependency, path)) list.Add(path);
                    }
                }
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
            return users;
        }

        /// <summary>
        /// True for an asset at path whose references count as uses: one of the project's assets, scenes and prefabs,
        /// never a folder, the project asset at projectAssetPath or one of StoryFlow's own (own).
        /// </summary>
        private static bool IsUser(string path, string projectAssetPath, ICollection<string> own)
        {
            return !string.IsNullOrEmpty(path) && path.StartsWith("Assets/", StringComparison.Ordinal) &&
                   !SamePath(path, projectAssetPath) && !own.Contains(path) && !AssetDatabase.IsValidFolder(path);
        }

        /// <summary>
        /// Why the asset at path must not be moved or removed: its file or .meta is read-only with no version control
        /// to check it out. Such a file is nearly always owned by version control Unity is not driving, so it is never
        /// forced. Null when it may be.
        /// </summary>
        internal static string ReadOnlyRefusal(string path)
        {
            return !StoryFlowImporter.HasActiveVersionControl() &&
                   (StoryFlowImporter.IsReadOnlyOnDisk(path) || StoryFlowImporter.IsReadOnlyOnDisk(path + ".meta"))
                ? "its file is read-only"
                : null;
        }

        private int AddCandidate(StoryFlowOwnedEntry entry, string why)
        {
            _candidates.Add(new Candidate { Entry = entry, Why = why });
            return _candidates.Count - 1;
        }

        /// <summary>
        /// Why an owned asset goes when its entry is not carried on: its item was deleted, nothing uses a medium any
        /// more or it is an older copy.
        /// </summary>
        private string GoneWhy(StoryFlowOwnedEntry entry)
        {
            return IsItemOfBuild(entry) ? "it is an older copy of an item the build has elsewhere" : LeftWhy(entry);
        }

        /// <summary>
        /// Why an item left the build: a script, character or Data Asset was deleted in StoryFlow Editor, while a media
        /// file leaves it once nothing there uses it, though the file may still be in the project.
        /// </summary>
        private static string LeftWhy(StoryFlowOwnedEntry entry)
        {
            return entry.Kind == StoryFlowOwnedKind.Media
                ? "nothing in StoryFlow Editor uses it any more"
                : "it was deleted in StoryFlow Editor";
        }

        /// <summary>
        /// The move aside of an owned asset from a path the build gives another item, with its candidate.
        /// </summary>
        private Move Aside(StoryFlowOwnedEntry entry, string path)
        {
            string why = IsItemOfBuild(entry)
                ? "it is an older copy of an item the build has elsewhere, and another item now has its path"
                : LeftWhy(entry) + " and another item now has its path";
            return new Move { Entry = entry, From = path, CandidateIndex = AddCandidate(entry, why) };
        }

        private bool IsItemOfBuild(StoryFlowOwnedEntry entry)
        {
            switch (entry.Kind)
            {
                case StoryFlowOwnedKind.Script:
                    return _build.Scripts.Exists(script =>
                        string.Equals(script.Id, entry.Identity, StringComparison.OrdinalIgnoreCase));
                case StoryFlowOwnedKind.Character:
                    return _build.CharacterIdToKey.ContainsKey(entry.Identity);
                case StoryFlowOwnedKind.DataAsset:
                    return _build.DataAssetIds.Contains(entry.Identity);
                default:
                    return _build.Media.Exists(path =>
                        string.Equals(path, entry.Identity, StringComparison.OrdinalIgnoreCase));
            }
        }

        private void Touch(string path)
        {
            _touchedFolders.Add(StoryFlowImporter.AssetParentFolder(path));
        }

        private string AssetPath(StoryFlowOwnedKind kind, string sourcePath)
        {
            return StoryFlowImporter.ItemAssetPath(kind, sourcePath, _outputPath);
        }

        /// <summary>True for a path in the output folder, not the folder itself and not the project asset.</summary>
        private bool IsInFolder(string path)
        {
            return IsInFolder(path, _outputPath) && !SamePath(path, _projectAssetPath);
        }

        /// <summary>True for a path in the folder outputPath, not the folder itself.</summary>
        private static bool IsInFolder(string path, string outputPath)
        {
            return path.StartsWith(outputPath + "/", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Where the entry's asset is now, by its GUID, or null when no asset of its kind is there.</summary>
        private static string AssetPathOf(StoryFlowOwnedEntry entry)
        {
            if (string.IsNullOrEmpty(entry.Guid)) return null;
            string path = AssetDatabase.GUIDToAssetPath(entry.Guid);
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
            Type type = AssetDatabase.GetMainAssetTypeAtPath(path);
            return type != null && IsOfKind(type, entry.Kind) ? path : null;
        }

        /// <summary>True when an asset of the type is one the import makes for kind.</summary>
        private static bool IsOfKind(Type type, StoryFlowOwnedKind kind)
        {
            switch (kind)
            {
                case StoryFlowOwnedKind.Script:
                    return typeof(StoryFlowScriptAsset).IsAssignableFrom(type);
                case StoryFlowOwnedKind.Character:
                    return typeof(StoryFlowCharacterAsset).IsAssignableFrom(type);
                case StoryFlowOwnedKind.DataAsset:
                    return typeof(StoryFlowDataAssetAsset).IsAssignableFrom(type);
                default:
                    return typeof(Texture).IsAssignableFrom(type) || typeof(Sprite).IsAssignableFrom(type) ||
                           typeof(AudioClip).IsAssignableFrom(type);
            }
        }

        private static string KindNoun(StoryFlowOwnedKind kind)
        {
            switch (kind)
            {
                case StoryFlowOwnedKind.Script:
                    return "scripts";
                case StoryFlowOwnedKind.Character:
                    return "characters";
                case StoryFlowOwnedKind.DataAsset:
                    return "Data Assets";
                default:
                    return "media";
            }
        }

        private static string ItemKey(StoryFlowOwnedKind kind, string identity)
        {
            return (int)kind + ":" + identity;
        }

        /// <summary>
        /// True when two asset paths name the same file: Unity's paths ignore case on the file systems it runs on most.
        /// </summary>
        internal static bool SamePath(string a, string b)
        {
            return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// "A still uses it", "A and B still use it", "A, B and C still use it", with what in place of "it" when given.
        /// </summary>
        internal static string StillUse(List<string> users, string what = "it")
        {
            string names = users.Count == 1
                ? users[0]
                : string.Join(", ", users.GetRange(0, users.Count - 1)) + " and " + users[users.Count - 1];
            return names + (users.Count == 1 ? " still uses " : " still use ") + what;
        }

        private static bool SameEntries(List<StoryFlowOwnedEntry> a, List<StoryFlowOwnedEntry> b)
        {
            if (a.Count != b.Count) return false;
            for (int index = 0; index < a.Count; index++)
            {
                var x = a[index];
                var y = b[index];
                if (x.Kind != y.Kind || x.Pending != y.Pending ||
                    !string.Equals(x.Identity, y.Identity, StringComparison.Ordinal) ||
                    !string.Equals(x.SourcePath, y.SourcePath, StringComparison.Ordinal) ||
                    !string.Equals(x.Guid, y.Guid, StringComparison.Ordinal) ||
                    !string.Equals(x.ContentHash, y.ContentHash, StringComparison.Ordinal))
                {
                    return false;
                }
            }
            return true;
        }

        private static bool SameAliases(List<StoryFlowProjectAsset.PathAlias> a,
            List<StoryFlowProjectAsset.PathAlias> b)
        {
            if (a.Count != b.Count) return false;
            for (int index = 0; index < a.Count; index++)
            {
                if (!string.Equals(a[index].From, b[index].From, StringComparison.Ordinal) ||
                    !string.Equals(a[index].To, b[index].To, StringComparison.Ordinal))
                {
                    return false;
                }
            }
            return true;
        }

        /// <summary>A copy of the entry: every field of it, so a field added to the entry belongs here too.</summary>
        internal static StoryFlowOwnedEntry Copy(StoryFlowOwnedEntry entry)
        {
            return new StoryFlowOwnedEntry
            {
                Kind = entry.Kind,
                Identity = entry.Identity,
                SourcePath = entry.SourcePath,
                Guid = entry.Guid,
                ContentHash = entry.ContentHash,
                Pending = entry.Pending
            };
        }

        private static StoryFlowProjectAsset.PathAlias Copy(StoryFlowProjectAsset.PathAlias alias)
        {
            return new StoryFlowProjectAsset.PathAlias { From = alias.From, To = alias.To };
        }
    }
}
