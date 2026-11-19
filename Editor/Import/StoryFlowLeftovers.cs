using System;
using System.Collections.Generic;
using System.IO;
using StoryFlow.Data;
using UnityEditor;
using UnityEngine;

namespace StoryFlow.Editor
{
    /// <summary>
    /// An asset an import from before the ownership record left in an output folder, which no sync can attribute:
    /// neither the record nor the project holds it (StoryFlowLeftovers.Find).
    /// </summary>
    public sealed class StoryFlowLeftover
    {
        /// <summary>Where the asset is.</summary>
        public string Path;

        public StoryFlowOwnedKind Kind;

        /// <summary>The path of the current asset it is an older copy of, or null when none can be told.</summary>
        public string PairedWith;

        /// <summary>The scenes, prefabs and other assets that use it.</summary>
        public List<string> UsedBy = new List<string>();
    }

    /// <summary>
    /// Clean Up Leftovers, the command StoryFlowLeftoversWindow runs. Imports from before the ownership record left
    /// assets in the output folder that no sync can attribute, since they carry no ids. Find lists them, each paired
    /// with the current asset it is an older copy of where that can be told. CleanUp cleans up those the user chose as
    /// a sync cleans up its own: one nothing uses is removed, one something uses takes the place and content of its
    /// pair when nothing uses the pair, keeping its GUID, and any other stays, a script marked removed. LeaveAlone
    /// keeps the rest out of every later count and listing. Every reconciling sync counts the leftovers (Count) and
    /// names the command.
    /// </summary>
    public static class StoryFlowLeftovers
    {
        /// <summary>The command as the editor's menu shows it.</summary>
        internal const string Command = "Tools > StoryFlow > Clean Up Leftovers...";

        /// <summary>The name of the project asset an import keeps in its output folder.</summary>
        private const string ProjectAssetName = "Project.asset";

        /// <summary>Why a leftover is one, in the report's lines.</summary>
        private const string LeftBehind = "an earlier sync left it behind";

        /// <summary>What a failure of the command tells the user to do once its cause is fixed.</summary>
        private const string RunAgain = "run Clean Up Leftovers again";

        /// <summary>How to find each kind of asset the import makes, by type, scripts first and media last.</summary>
        private static readonly (string Filter, StoryFlowOwnedKind Kind)[] Searches =
        {
            ("t:" + nameof(StoryFlowScriptAsset), StoryFlowOwnedKind.Script),
            ("t:" + nameof(StoryFlowCharacterAsset), StoryFlowOwnedKind.Character),
            ("t:" + nameof(StoryFlowDataAssetAsset), StoryFlowOwnedKind.DataAsset),
            // The import brings images in as sprites
            ("t:" + nameof(Sprite), StoryFlowOwnedKind.Media),
            ("t:" + nameof(AudioClip), StoryFlowOwnedKind.Media)
        };

        /// <summary>
        /// The leftovers in the output folder of project, the folder its asset is in: the scripts, characters and Data
        /// Assets anywhere in it, where every version of the import put them, that neither its ownership record nor the
        /// project itself holds and that it does not leave alone (IgnoredLeftovers), then its media the same way, each
        /// kind by path. A folder in it holding another project asset, another project's output folder, is left out
        /// with all it holds. Each comes with what uses it and its pair, which loads it: only the command finds them
        /// so, never a sync (Count). Media are listed only: Unity can't tell which of them earlier syncs copied, so
        /// CleanUp never removes one and syncs never count them.
        /// </summary>
        public static List<StoryFlowLeftover> Find(StoryFlowProjectAsset project)
        {
            string projectPath = project != null ? AssetDatabase.GetAssetPath(project) : "";
            if (string.IsNullOrEmpty(projectPath)) return new List<StoryFlowLeftover>();
            var leftovers = Unattributed(project, StoryFlowImporter.AssetParentFolder(projectPath));
            var users = StoryFlowReconcile.UsersOf(leftovers.ConvertAll(leftover => leftover.Path), projectPath,
                Array.Empty<string>());
            foreach (var leftover in leftovers)
            {
                leftover.UsedBy = users[leftover.Path];
                leftover.PairedWith = PairOf(leftover, project);
            }
            return leftovers;
        }

        /// <summary>
        /// How many leftovers a reconciling sync of project leaves in its output folder outputPath, as Find finds them
        /// but media, by type and path alone: nothing is loaded and nothing scanned, so every sync can count them.
        /// </summary>
        internal static int Count(StoryFlowProjectAsset project, string outputPath)
        {
            return Unattributed(project, outputPath)
                .FindAll(leftover => leftover.Kind != StoryFlowOwnedKind.Media).Count;
        }

        /// <summary>
        /// What a reconciling sync says of the leftovers it counts, naming the command that cleans them up.
        /// </summary>
        internal static string Note(int count, string outputPath)
        {
            return count == 1
                ? $"Earlier syncs left 1 asset in {outputPath} that no sync tracks. To review it, choose {Command}"
                : $"Earlier syncs left {count} assets in {outputPath} that no sync tracks. To review them, choose " +
                  Command;
        }

        /// <summary>
        /// Cleans up the leftovers chosen, in Find's order, as a sync cleans up the assets it owns. One nothing uses is
        /// removed (StoryFlowReconcile.RemoveEach), the ones removed before it no use of it, and the folders the
        /// removals empty are pruned. One something uses takes the place of its pair when nothing uses the pair and the
        /// project asset can be written (TakeOver): the leftover moves to the pair's path and takes its content, the
        /// project asset is written listing the leftover in the pair's place, and only then does the pair go. Whatever
        /// holds the leftover's GUID, a scene or a prefab, then gets the current item. Any other leftover stays, and
        /// the report says why and what uses it; a script that stays is marked removed, so starting it refuses instead
        /// of playing its old content. A medium is never removed, and one gone since it was found or no longer a
        /// leftover is left as it is. Nothing is done while the editor plays or compiles. Logs the report.
        /// </summary>
        public static StoryFlowImportReport CleanUp(IEnumerable<StoryFlowLeftover> chosen)
        {
            var report = new StoryFlowImportReport { NextStep = RunAgain };
            // What a game plays must not go from under it, nor what a compile is about to reload
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling)
            {
                report.NotReconciledReason =
                    "The editor is in Play Mode or compiling scripts. Clean up again once it is done.";
                Log(report);
                return report;
            }

            var targets = Targets(chosen);
            // One scan for what uses each leftover and each pair
            var scanned = targets.ConvertAll(target => target.Path);
            var projectPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var target in targets)
            {
                projectPaths.Add(target.ProjectPath);
                if (target.Leftover.PairedWith != null) scanned.Add(target.Leftover.PairedWith);
            }
            var users = StoryFlowReconcile.UsersOf(scanned, null, projectPaths);

            // Each one nothing uses goes. Each one in use is left for after the removals.
            var used = new Dictionary<int, List<string>>();
            var kept = new Dictionary<int, string>();
            var removed = StoryFlowReconcile.RemoveEach(targets.ConvertAll(target => target.Path),
                (index, removedPaths) =>
                {
                    var stillUsing = users[targets[index].Path].FindAll(user => !removedPaths.Contains(user));
                    if (stillUsing.Count == 0) return null;
                    used[index] = stillUsing;
                    return StoryFlowReconcile.StillUse(stillUsing);
                }, kept);

            var touched = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            // Whether each project asset can be written, settled once
            var writable = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            for (int index = 0; index < targets.Count; index++)
            {
                var target = targets[index];
                if (removed.Contains(index))
                {
                    report.Removed.Add($"Removed {target.Path}: {LeftBehind} and nothing uses it.");
                    Touch(touched, target);
                    continue;
                }
                // Gone since it was found: nothing to clean up
                if (!kept.TryGetValue(index, out string blocker)) continue;
                if (used.TryGetValue(index, out var stillUsing) && target.Leftover.PairedWith != null)
                {
                    string refusal = TakeOver(target, stillUsing, users, writable, report);
                    if (refusal == null)
                    {
                        Touch(touched, target);
                        continue;
                    }
                    blocker += ", and " + refusal;
                }
                Keep(target, blocker, report);
            }

            foreach (var folders in touched) StoryFlowReconcile.PruneFolders(folders.Value, folders.Key);
            Log(report);
            return report;
        }

        /// <summary>
        /// Leaves these leftovers alone from now on, as the user chose in Clean Up Leftovers: project's
        /// IgnoredLeftovers lists them, so neither a sync's count nor Find offers them again. The list forgets each
        /// asset the record owns again or that is gone, and the project asset is written as an import writes it when
        /// the list changed.
        /// </summary>
        public static StoryFlowImportReport LeaveAlone(StoryFlowProjectAsset project,
            IEnumerable<StoryFlowLeftover> leftAlone)
        {
            var report = new StoryFlowImportReport { NextStep = RunAgain };
            int before = project.IgnoredLeftovers.Count;
            foreach (var leftover in leftAlone)
            {
                string guid = AssetDatabase.AssetPathToGUID(leftover.Path);
                if (guid.Length > 0 && !project.IgnoredLeftovers.Contains(guid)) project.IgnoredLeftovers.Add(guid);
            }
            bool dropped = DropStaleIgnored(project);
            if (dropped || project.IgnoredLeftovers.Count != before)
                StoryFlowImporter.WriteProjectAsset(project, AssetDatabase.GetAssetPath(project), report);
            return report;
        }

        /// <summary>
        /// Drops from project's IgnoredLeftovers each GUID its ownership record owns again and each one whose asset is
        /// gone. True when the list changed.
        /// </summary>
        internal static bool DropStaleIgnored(StoryFlowProjectAsset project)
        {
            var owned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in project.OwnedEntries)
            {
                if (!string.IsNullOrEmpty(entry.Guid)) owned.Add(entry.Guid);
            }
            return project.IgnoredLeftovers.RemoveAll(guid =>
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                return owned.Contains(guid) || string.IsNullOrEmpty(path) || !File.Exists(path);
            }) > 0;
        }

        // ---- Finding ----

        /// <summary>
        /// Find's leftovers, without what uses them or their pairs: found by type in outputPath with
        /// AssetDatabase.FindAssets, nothing loaded but what the project holds, which is loaded with it.
        /// </summary>
        private static List<StoryFlowLeftover> Unattributed(StoryFlowProjectAsset project, string outputPath)
        {
            var folders = new[] { outputPath };
            // Another project synced into a folder inside this one keeps its assets there
            var otherOutputFolders = new List<string>();
            foreach (string guid in AssetDatabase.FindAssets("t:" + nameof(StoryFlowProjectAsset), folders))
            {
                string folder = StoryFlowImporter.AssetParentFolder(AssetDatabase.GUIDToAssetPath(guid));
                if (!StoryFlowReconcile.SamePath(folder, outputPath)) otherOutputFolders.Add(folder + "/");
            }

            var attributed = Attributed(project);
            var leftovers = new List<StoryFlowLeftover>();
            foreach (var (filter, kind) in Searches)
            {
                foreach (string guid in AssetDatabase.FindAssets(filter, folders))
                {
                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    bool elsewhere =
                        otherOutputFolders.Exists(other => path.StartsWith(other, StringComparison.OrdinalIgnoreCase));
                    if (attributed.Contains(guid) || elsewhere ||
                        (kind == StoryFlowOwnedKind.Media && !StoryFlowImporter.IsMediaFile(path)))
                    {
                        continue;
                    }
                    leftovers.Add(new StoryFlowLeftover { Path = path, Kind = kind });
                }
            }
            leftovers.Sort((a, b) =>
                a.Kind != b.Kind ? a.Kind.CompareTo(b.Kind) : string.CompareOrdinal(a.Path, b.Path));
            return leftovers;
        }

        /// <summary>
        /// The GUIDs of what project holds or leaves alone: every asset its ownership record lists, those it leaves
        /// alone (IgnoredLeftovers) and every asset it holds now, its scripts' media and its characters' portraits too.
        /// </summary>
        private static HashSet<string> Attributed(StoryFlowProjectAsset project)
        {
            var guids = new HashSet<string>(project.IgnoredLeftovers, StringComparer.OrdinalIgnoreCase);
            foreach (var entry in project.OwnedEntries)
            {
                if (!string.IsNullOrEmpty(entry.Guid)) guids.Add(entry.Guid);
            }
            void Hold(UnityEngine.Object asset)
            {
                string path = asset != null ? AssetDatabase.GetAssetPath(asset) : null;
                if (!string.IsNullOrEmpty(path)) guids.Add(AssetDatabase.AssetPathToGUID(path));
            }
            Hold(project.StartupScript);
            foreach (var reference in project.ScriptReferences)
            {
                Hold(reference.Asset);
                if (reference.Asset == null) continue;
                foreach (var entry in reference.Asset.ResolvedAssetEntries) Hold(entry.Asset);
            }
            foreach (var reference in project.CharacterReferences)
            {
                Hold(reference.Asset);
                if (reference.Asset != null) Hold(reference.Asset.ResolvedImage);
            }
            foreach (var asset in project.DataAssetReferences) Hold(asset);
            foreach (var entry in project.ResolvedAssetEntries) Hold(entry.Asset);
            return guids;
        }

        /// <summary>
        /// The path of the current asset the leftover is an older copy of. A script pairs with the one current script
        /// it shares a node id other than the start node's "0" with, since a moved script keeps its node ids. A
        /// character pairs with the current character whose da_ id its name key names ("&lt;da_ id&gt;.cf_name"),
        /// unless another current character carries that name key too: the name is inherited then, and the id may be
        /// another character's. Null when there is none. Loads the leftover.
        /// </summary>
        private static string PairOf(StoryFlowLeftover leftover, StoryFlowProjectAsset project)
        {
            UnityEngine.Object pair = null;
            if (leftover.Kind == StoryFlowOwnedKind.Script)
                pair = ScriptPairOf(AssetDatabase.LoadAssetAtPath<StoryFlowScriptAsset>(leftover.Path), project);
            else if (leftover.Kind == StoryFlowOwnedKind.Character)
                pair = CharacterPairOf(AssetDatabase.LoadAssetAtPath<StoryFlowCharacterAsset>(leftover.Path), project);
            string path = pair != null ? AssetDatabase.GetAssetPath(pair) : "";
            return string.IsNullOrEmpty(path) ? null : path;
        }

        private static StoryFlowScriptAsset ScriptPairOf(StoryFlowScriptAsset old, StoryFlowProjectAsset project)
        {
            if (old == null) return null;
            StoryFlowScriptAsset pair = null;
            foreach (var reference in project.ScriptReferences)
            {
                var script = reference.Asset;
                if (script == null || script == pair) continue;
                foreach (string id in old.Nodes.Keys)
                {
                    if (id == "0" || !script.Nodes.ContainsKey(id)) continue;
                    // Node ids shared with two scripts tell neither apart
                    if (pair != null) return null;
                    pair = script;
                    break;
                }
            }
            return pair;
        }

        private static StoryFlowCharacterAsset CharacterPairOf(StoryFlowCharacterAsset old,
            StoryFlowProjectAsset project)
        {
            string name = old != null ? old.CharacterName : null;
            if (string.IsNullOrEmpty(name) || !name.StartsWith("da_", StringComparison.Ordinal)) return null;
            int dot = name.IndexOf('.');
            string id = dot < 0 ? name : name.Substring(0, dot);
            string key = project.CharacterIdEntries.Find(entry => entry.Id == id)?.Path;
            var pair = key == null ? null : project.CharacterReferences.Find(reference => reference.Path == key)?.Asset;
            foreach (var reference in project.CharacterReferences)
            {
                if (reference.Asset != null && reference.Asset != pair && reference.Asset.CharacterName == name)
                    return null;
            }
            return pair;
        }

        // ---- Cleaning up ----

        /// <summary>A chosen leftover as it is now, with the project of the output folder it is in.</summary>
        private sealed class Target
        {
            public StoryFlowLeftover Leftover;
            public string Path;
            public string Guid;

            /// <summary>The GUID of the asset at the leftover's PairedWith, or null when it has no pair.</summary>
            public string PairGuid;

            public StoryFlowProjectAsset Project;
            public string ProjectPath;
            public string OutputPath;
        }

        /// <summary>
        /// The leftovers chosen that are leftovers still of the project of the output folder they are in, in Find's
        /// order. A medium is passed over, and so is one gone since it was found, moved or now held by its project.
        /// </summary>
        private static List<Target> Targets(IEnumerable<StoryFlowLeftover> chosen)
        {
            var leftoversIn = new Dictionary<string, List<StoryFlowLeftover>>(StringComparer.OrdinalIgnoreCase);
            var targets = new List<Target>();
            foreach (var leftover in chosen)
            {
                if (leftover.Kind == StoryFlowOwnedKind.Media) continue;
                string outputPath = OutputFolderOf(leftover.Path);
                if (outputPath == null) continue;
                string projectPath = StoryFlowImporter.CombineAssetPath(outputPath, ProjectAssetName);
                var project = AssetDatabase.LoadAssetAtPath<StoryFlowProjectAsset>(projectPath);
                if (!leftoversIn.TryGetValue(outputPath, out var leftoversNow))
                    leftoversIn[outputPath] = leftoversNow = Unattributed(project, outputPath);
                if (!leftoversNow.Exists(found => found.Kind == leftover.Kind &&
                                                 StoryFlowReconcile.SamePath(found.Path, leftover.Path)) ||
                    targets.Exists(target => StoryFlowReconcile.SamePath(target.Path, leftover.Path)))
                {
                    continue;
                }
                targets.Add(new Target
                {
                    Leftover = leftover,
                    Path = leftover.Path,
                    Guid = AssetDatabase.AssetPathToGUID(leftover.Path),
                    PairGuid = leftover.PairedWith != null ? AssetDatabase.AssetPathToGUID(leftover.PairedWith) : null,
                    Project = project,
                    ProjectPath = projectPath,
                    OutputPath = outputPath
                });
            }
            targets.Sort((a, b) => a.Leftover.Kind != b.Leftover.Kind
                ? a.Leftover.Kind.CompareTo(b.Leftover.Kind)
                : string.CompareOrdinal(a.Path, b.Path));
            return targets;
        }

        /// <summary>
        /// The output folder the asset at path is in: the nearest folder above it with a project asset, or null.
        /// </summary>
        private static string OutputFolderOf(string path)
        {
            for (string folder = StoryFlowImporter.AssetParentFolder(path); !string.IsNullOrEmpty(folder);
                 folder = StoryFlowImporter.AssetParentFolder(folder))
            {
                string projectPath = StoryFlowImporter.CombineAssetPath(folder, ProjectAssetName);
                if (AssetDatabase.LoadAssetAtPath<StoryFlowProjectAsset>(projectPath) != null) return folder;
            }
            return null;
        }

        /// <summary>
        /// Gives the target leftover, which something uses, the place of its pair when nothing uses the pair: the pair
        /// moves aside, the leftover moves to its path and takes its content (StoryFlowImporter.TakeContent), the
        /// project asset is written listing the leftover in the pair's place, and only then does the pair go. So the
        /// project asset on disk always names an asset that is there. Whether the project asset can be written is
        /// settled with the checks that change nothing, once for each project (writable). A step that fails before the
        /// write puts the moves back, and one that can't move back is listed where it is. When the write itself fails,
        /// the pair stays aside, pending. Null when the leftover took the place, else why not.
        /// </summary>
        private static string TakeOver(Target target, List<string> stillUsing, Dictionary<string, List<string>> users,
            Dictionary<string, bool> writable, StoryFlowImportReport report)
        {
            string old = target.Path;
            string place = target.Leftover.PairedWith;
            var project = target.Project;
            var current = LoadOfKind(place, target.Leftover.Kind);
            if (current == null || AssetDatabase.AssetPathToGUID(place) != target.PairGuid || !Holds(project, current))
                return $"its pair {place} is gone";
            if (users[place].Count > 0) return StoryFlowReconcile.StillUse(users[place], "its pair " + place);
            if (StoryFlowReconcile.ReadOnlyRefusal(old) != null)
                return $"its file is read-only, so it can't take the place of its pair {place}";
            if (StoryFlowReconcile.ReadOnlyRefusal(place) != null) return $"the file of its pair {place} is read-only";
            // Last, as under version control it checks the project asset out
            if (!writable.TryGetValue(target.ProjectPath, out bool canWrite))
            {
                writable[target.ProjectPath] = canWrite =
                    StoryFlowImporter.TryMakeAssetWritable(target.ProjectPath, report);
            }
            if (!canWrite)
            {
                return $"the project asset {target.ProjectPath} can't be written, so it can't take the place of its " +
                       $"pair {place}";
            }

            var none = Array.Empty<string>();
            string aside = StoryFlowReconcile.FreePathBeside(place, "_Replaced", none);
            if (!StoryFlowReconcile.MoveTo(place, aside, none, out string reason))
                return $"its pair {place} could not move aside because {reason}";
            if (!StoryFlowReconcile.MoveTo(old, place, none, out reason))
            {
                PutPairBack(aside, place, report);
                return $"it could not move to {place} because {reason}";
            }
            if (!StoryFlowImporter.TakeContent(current, LoadOfKind(place, target.Leftover.Kind), place, report))
            {
                string refusal = "the current content could not be written into it";
                if (!StoryFlowReconcile.MoveTo(place, old, none, out reason))
                    refusal += $", nor could it move back to {old} because {reason}";
                PutPairBack(aside, place, report);
                return refusal;
            }
            report.Moved.Add($"Moved {old} to {place}: {LeftBehind}, and {StoryFlowReconcile.StillUse(stillUsing)}, " +
                             "so it took the place of the copy syncs made there and holds its content now.");

            // The project and its record list it in the pair's place, written before the pair can go. A pair that
            // stays is pending in the record, so the next sync removes it.
            var entry = project.OwnedEntries.Find(item =>
                item.Kind == target.Leftover.Kind && item.Guid == target.PairGuid);
            var pairEntry = entry != null ? StoryFlowReconcile.Copy(entry) : null;
            if (pairEntry != null) pairEntry.Pending = true;
            if (entry != null) entry.Guid = target.Guid;
            PutInPlaceOf(project, current, LoadOfKind(place, target.Leftover.Kind));
            string kept = $"Kept {aside}: the copy syncs made at {place} before {old} took its place, but ";
            if (!StoryFlowImporter.WriteProjectAsset(project, target.ProjectPath, report))
            {
                if (pairEntry != null) project.OwnedEntries.Add(pairEntry);
                report.Kept.Add(kept + $"the project asset {target.ProjectPath} could not be saved, so its file " +
                                "still lists this copy.");
                return null;
            }

            var refused = new Dictionary<int, string>();
            if (StoryFlowReconcile.RemoveEach(new List<string> { aside }, (index, removed) => null, refused).Count > 0)
            {
                report.Removed.Add(
                    $"Removed the copy syncs made at {place}: nothing used it, and {old} took its place.");
            }
            else if (refused.TryGetValue(0, out string why))
            {
                if (pairEntry != null)
                {
                    project.OwnedEntries.Add(pairEntry);
                    StoryFlowImporter.WriteProjectAsset(project, target.ProjectPath, report);
                }
                report.Kept.Add(kept + why + ".");
            }
            return null;
        }

        /// <summary>
        /// Moves the pair back from aside to its place, where the take-over found it. When it can't, the report says
        /// where it is.
        /// </summary>
        private static void PutPairBack(string aside, string place, StoryFlowImportReport report)
        {
            if (StoryFlowReconcile.MoveTo(aside, place, Array.Empty<string>(), out string reason)) return;
            report.Kept.Add(
                $"Kept {aside}: the copy syncs made at {place}, but it could not move back there because {reason}.");
        }

        private static UnityEngine.Object LoadOfKind(string path, StoryFlowOwnedKind kind)
        {
            switch (kind)
            {
                case StoryFlowOwnedKind.Script:
                    return AssetDatabase.LoadAssetAtPath<StoryFlowScriptAsset>(path);
                case StoryFlowOwnedKind.Character:
                    return AssetDatabase.LoadAssetAtPath<StoryFlowCharacterAsset>(path);
                default:
                    return null;
            }
        }

        /// <summary>True when project holds asset as one of its scripts or characters.</summary>
        private static bool Holds(StoryFlowProjectAsset project, UnityEngine.Object asset)
        {
            return project.ScriptReferences.Exists(reference => reference.Asset == asset) ||
                   project.CharacterReferences.Exists(reference => reference.Asset == asset);
        }

        /// <summary>Lists taker wherever project lists current, as its startup script too.</summary>
        private static void PutInPlaceOf(StoryFlowProjectAsset project, UnityEngine.Object current,
            UnityEngine.Object taker)
        {
            if (taker is StoryFlowScriptAsset script)
            {
                foreach (var reference in project.ScriptReferences)
                {
                    if (reference.Asset == current) reference.Asset = script;
                }
                project.SetScriptReferences(project.ScriptReferences);
                if (project.StartupScript == current) project.StartupScript = script;
            }
            else if (taker is StoryFlowCharacterAsset character)
            {
                foreach (var reference in project.CharacterReferences)
                {
                    if (reference.Asset == current) reference.Asset = character;
                }
                project.SetCharacterReferences(project.CharacterReferences);
            }
        }

        /// <summary>
        /// Lists the target leftover as kept, saying why: a script is marked removed first, naming the path its script
        /// has now when it is an older copy of a current one, and its line says so when the mark could not be written.
        /// </summary>
        private static void Keep(Target target, string blocker, StoryFlowImportReport report)
        {
            // Where it is now: a step that failed may not have put it back
            string path = AssetDatabase.GUIDToAssetPath(target.Guid);
            string line = $"Kept {path}: {LeftBehind}, but {blocker}.";
            if (target.Leftover.Kind == StoryFlowOwnedKind.Script &&
                !StoryFlowImporter.MarkRemovedFromStoryFlowEditor(path, report, ScriptPathNow(target, path)))
            {
                line += StoryFlowReconcile.NotMarked;
            }
            report.Kept.Add(line);
        }

        /// <summary>
        /// The path of the current script the target leftover script, now at path, is an older copy of: its pair's
        /// while the project still holds the pair, else its own when a script of the project has it. Null for a script
        /// deleted in StoryFlow Editor.
        /// </summary>
        private static string ScriptPathNow(Target target, string path)
        {
            var project = target.Project;
            if (target.PairGuid != null)
            {
                var pair = AssetDatabase.LoadAssetAtPath<StoryFlowScriptAsset>(
                    AssetDatabase.GUIDToAssetPath(target.PairGuid));
                if (pair != null && Holds(project, pair)) return pair.ScriptPath;
            }
            string own = AssetDatabase.LoadAssetAtPath<StoryFlowScriptAsset>(path)?.ScriptPath;
            return !string.IsNullOrEmpty(own) &&
                   project.ScriptReferences.Exists(reference => reference.Path == own && reference.Asset != null)
                ? own
                : null;
        }

        /// <summary>The folder the target leftover was in held an asset that moved or went.</summary>
        private static void Touch(Dictionary<string, List<string>> touched, Target target)
        {
            if (!touched.TryGetValue(target.OutputPath, out var folders))
                touched[target.OutputPath] = folders = new List<string>();
            folders.Add(StoryFlowImporter.AssetParentFolder(target.Path));
        }

        /// <summary>Logs the clean up's report as a sync logs its own.</summary>
        private static void Log(StoryFlowImportReport report)
        {
            if (report.NotReconciledReason != null)
                Debug.Log("[StoryFlow] Nothing was cleaned up. " + report.NotReconciledReason);
            foreach (var lines in new[] { report.Moved, report.Removed })
            {
                foreach (string line in lines) Debug.Log("[StoryFlow] " + line);
            }
            foreach (string line in report.Kept) Debug.LogWarning("[StoryFlow] " + line);
            foreach (var failure in report.Failures) Debug.LogError("[StoryFlow] Could not write " + failure);
        }
    }
}
