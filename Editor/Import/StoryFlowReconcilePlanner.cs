using System;
using System.Collections.Generic;
using StoryFlow.Data;

namespace StoryFlow.Editor
{
    /// <summary>Why a build reconciles nothing: the values of <see cref="ReconcilePlan.Skip"/>.</summary>
    public static class StoryFlowReconcileSkip
    {
        /// <summary>
        /// project.json has no projectId or no contents list: a build from an older StoryFlow Editor.
        /// </summary>
        public const string NoManifest = "noManifest";

        /// <summary>A contents.scripts id is not 32 lowercase hex characters, or two scripts share one.</summary>
        public const string InvalidIds = "invalidIds";

        /// <summary>
        /// A contents path, a script's or a media file's, is absolute or climbs out of the build with "..".
        /// </summary>
        public const string PathOutsideBuild = "pathOutsideBuild";

        /// <summary>metadata.modified is older than the last build reconciled.</summary>
        public const string OlderBuild = "olderBuild";
    }

    /// <summary>Where an ownership record entry's asset is now, as the caller finds it.</summary>
    public enum EntryLocation
    {
        /// <summary>In the output folder, where the sync put it for its path.</summary>
        Inside,

        /// <summary>In the output folder, somewhere else: moved there by hand.</summary>
        InsideElsewhere,

        /// <summary>Outside the output folder: moved out by hand.</summary>
        Outside,

        /// <summary>Gone: deleted by hand.</summary>
        Missing
    }

    /// <summary>
    /// What a sync does with the assets of the ownership record, planned before the import.
    ///
    /// Paths are in the form <see cref="StoryFlowProjectAsset"/> keys each kind by: a script's is its contents path
    /// with ".json" (scripts/main.json, the key GetScriptByPath looks up), a character's is its record key from
    /// character-index.json (characters/hero.sfc, a key of Characters), a Data Asset's is its id, which names its
    /// asset, and a media file's is its contents.media path (images/bg.png). A media entry's identity is its path too.
    /// An entry's asset is the one its Guid names.
    ///
    /// Every entry and alias in a plan is a copy: changing one never changes the record the plan was made from.
    /// </summary>
    public sealed class ReconcilePlan
    {
        /// <summary>
        /// Null when the build reconciles, else why it doesn't (<see cref="StoryFlowReconcileSkip"/>). Nothing is
        /// planned then.
        /// </summary>
        public string Skip;

        /// <summary>
        /// True when the build is another project's than the record's: the folder switches to it, nothing moves or
        /// goes.
        /// </summary>
        public bool SwitchedProject;

        /// <summary>
        /// Entries whose asset moves, with the path it moves to: the item's path changed, or its asset is
        /// InsideElsewhere.
        /// </summary>
        public List<(StoryFlowOwnedEntry Entry, string To)> Moves = new List<(StoryFlowOwnedEntry Entry, string To)>();

        /// <summary>
        /// Entries of items gone from the build, and kept copies, whose asset is Inside at a path an item of the build
        /// now takes, with that path. The caller clears each path before the moves and the import.
        /// </summary>
        public List<(StoryFlowOwnedEntry Entry, string For)> Vacate =
            new List<(StoryFlowOwnedEntry Entry, string For)>();

        /// <summary>
        /// Entries of items gone from the build, and kept copies, whose asset holds no path the build takes.
        /// </summary>
        public List<StoryFlowOwnedEntry> Removals = new List<StoryFlowOwnedEntry>();

        /// <summary>
        /// Entries whose asset was moved out of the output folder: dropped from the record and never touched again.
        /// </summary>
        public List<StoryFlowOwnedEntry> Releases = new List<StoryFlowOwnedEntry>();

        /// <summary>A script's old path to its path now.</summary>
        public List<StoryFlowProjectAsset.PathAlias> ScriptAliases = new List<StoryFlowProjectAsset.PathAlias>();

        /// <summary>A character's old record key to its record key now.</summary>
        public List<StoryFlowProjectAsset.PathAlias> CharacterAliases = new List<StoryFlowProjectAsset.PathAlias>();

        /// <summary>
        /// True when media are neither moved nor removed: a data-only sync, or a media file the build lists is not in
        /// it.
        /// </summary>
        public bool MediaHeld;

        /// <summary>
        /// The record once every move, vacate and removal of the plan is carried out: one entry for each item of the
        /// build, at its path now, plus the media entries held. An entry new to the record has no Guid yet: the import
        /// makes its asset. An entry carried on keeps its Guid, which a move keeps too; the caller writes the asset the
        /// import made when the move failed.
        ///
        /// Every owned asset the caller keeps goes back in, pending, at its current Guid: a removal refused or held
        /// while playing, a vacate moved aside, a blocked move's old asset. One that shares its item with an entry of
        /// the build is a kept copy to the next plan.
        /// </summary>
        public List<StoryFlowOwnedEntry> NewEntries = new List<StoryFlowOwnedEntry>();
    }

    /// <summary>Plans what a Live Sync does with the assets earlier syncs made: see <see cref="Plan"/>.</summary>
    public static class StoryFlowReconcilePlanner
    {
        /// <summary>
        /// Plans what a sync does with the assets <paramref name="previous"/>'s ownership record lists, from the record
        /// and the build. Pure: it reads the record, the build info, where each entry's asset is (locationOf, asked
        /// once per entry, never on a skip or a switch) and the content hash of each media file the build holds
        /// (buildMediaHashes, by contents.media path, absent for a file not in the build), touches no asset and
        /// changes neither the record nor the build info.
        ///
        /// Skip: a build reconciles only when it has a project id and a contents list (else noManifest), its scripts'
        /// ids are 32 lowercase hex characters and unique (invalidIds), every contents path stays inside it
        /// (pathOutsideBuild) and its metadata.modified is not older than the record's LastReconciledExport
        /// (olderBuild; both ISO 8601 UTC times, which sort as text), checked in that order. A skipped plan plans
        /// nothing and gives back the record's entries and aliases as they are.
        ///
        /// Project: a record with no SyncedProjectId adopts the build's project. A record of another project switches:
        /// the plan starts the record over with the build's items, forgets the previous project's entries and aliases
        /// and leaves their assets as they are.
        ///
        /// Otherwise each entry is looked for in the build by its identity: a script by its id, a character by its id
        /// through character-index.json, a Data Asset by its id, a media file by its path or, failing that, by its
        /// content hash when no other media entry of the record and no other media file of the build has that hash and
        /// no entry carries that file on by its path.
        /// - An entry whose asset is Missing is dropped, and one whose asset is Outside is released. Neither is moved,
        ///   vacated or removed. An item of theirs still in the build is carried on by another of its entries, or gets
        ///   a new entry.
        /// - One entry carries each item on, chosen first among the entries whose asset is still in the output folder
        ///   (Inside or InsideElsewhere): the first that is not pending, else the first pending one whose path is the
        ///   item's path in this build, else the first in record order. An entry whose asset is Missing or Outside
        ///   carries only when none of the item's assets is in the folder, and is then dropped or released as above,
        ///   the item getting a new entry. So when the live asset is gone or moved out, a kept copy in the folder
        ///   carries the item. Any other entry is a kept copy: it goes as an item gone from the build would, so it is
        ///   never moved, carried on or made not pending, and a media copy is never taken for a renamed file.
        /// - An item still in the build is carried on at its path now, no longer pending, a media file with the hash
        ///   its file has now. Its asset moves there when its path changed or the asset is InsideElsewhere.
        /// - An item gone from the build is vacated when its asset is Inside at a path an item of the build now takes,
        ///   and removed otherwise. A kept copy is vacated from a path its own item takes too, a media copy included.
        /// - Media are held in a data-only sync or when a media file the build lists is not in it: none is moved,
        ///   vacated or removed, an entry gone from the build and a media copy are kept as they are, and only the media
        ///   files in the build get new entries.
        /// - Aliases, for scripts and characters: an item whose path changed gets an alias from its old path to its
        ///   path now, wherever its asset is. An alias the record has follows the item it led to, the one whose entry
        ///   was at its path and not pending (a pending entry's item had already left the build): to that item's path
        ///   now when the item moved again (A to B, then B to C, gives A to C and B to C), and gone when the item left
        ///   the build. An alias goes as well when its old path, free in the previous build, is a real item's again,
        ///   since a lookup finds the real item first. The aliases a swap or a rotation makes stay for the sync that
        ///   makes them, though neither path was free; an alias the record carries goes once another item held its old
        ///   path in the previous build, so it never comes back to life when that item is deleted.
        ///
        /// These rules are the Unreal plugin's planner's, rule for rule. As there, identities, paths and hashes match
        /// ignoring case, while whether a path changed, an entry is at its item's path and an alias leads to its own
        /// path are decided case included; every build writes its paths and ids in lowercase, so case matters only for
        /// hand-made input. The build's characters and Data Assets are taken in id order, so nothing planned depends
        /// on a dictionary's order.
        ///
        /// The caller acts on the plan: when Skip is null it records build.ProjectId and build.Modified, and it carries
        /// out removals only after an import that read every script the contents list and finished with no errors.
        /// </summary>
        public static ReconcilePlan Plan(StoryFlowProjectAsset previous, StoryFlowBuildInfo build,
            Func<StoryFlowOwnedEntry, EntryLocation> locationOf, IReadOnlyDictionary<string, string> buildMediaHashes)
        {
            var plan = new ReconcilePlan { Skip = SkipReason(previous, build) };
            if (plan.Skip != null)
            {
                plan.NewEntries = previous.OwnedEntries.ConvertAll(Copy);
                plan.ScriptAliases = previous.ScriptAliases.ConvertAll(Copy);
                plan.CharacterAliases = previous.CharacterAliases.ConvertAll(Copy);
                return plan;
            }

            plan.SwitchedProject = !string.IsNullOrEmpty(previous.SyncedProjectId) &&
                !string.Equals(previous.SyncedProjectId, build.ProjectId, StringComparison.OrdinalIgnoreCase);
            plan.MediaHeld = build.DataOnly || build.Media.Exists(path => !buildMediaHashes.ContainsKey(path));

            // A switch starts the record over: the previous project's entries and aliases are forgotten, its assets
            // left alone.
            var oldEntries = plan.SwitchedProject ? new List<StoryFlowOwnedEntry>() : previous.OwnedEntries;
            var items = new BuildItems(build);

            // A media file's content hash recognizes it renamed only when no other media entry of the record and no
            // other media file of the build has it.
            var recordHashCounts = new Dictionary<string, int>(Keys);
            foreach (var entry in oldEntries)
            {
                if (entry.Kind == StoryFlowOwnedKind.Media && !string.IsNullOrEmpty(entry.ContentHash))
                    AddOne(recordHashCounts, entry.ContentHash);
            }
            var buildHashCounts = new Dictionary<string, int>(Keys);
            var buildPathByHash = new Dictionary<string, string>(Keys);
            foreach (string path in items.Media.Paths)
            {
                if (buildMediaHashes.TryGetValue(path, out string hash))
                {
                    AddOne(buildHashCounts, hash);
                    buildPathByHash[hash] = path;
                }
            }

            // Where each entry's asset is, asked once per entry.
            var locations = oldEntries.ConvertAll(entry => locationOf(entry));

            // One entry carries each item on, the first by this rank: an asset still in the output folder (Inside or
            // InsideElsewhere) before one Missing or Outside, then an entry that is not pending, then a pending one
            // already at the item's path in this build, so a restored item keeps the asset at its path. A Missing or
            // Outside entry carries only when none of the item's assets is in the folder, and is then dropped or
            // released, the item recorded fresh. Any other entry is a kept copy, an asset the caller kept for that
            // item, and goes as an item gone from the build.
            int CarryRank(int index)
            {
                var entry = oldEntries[index];
                bool inFolder = locations[index] == EntryLocation.Inside ||
                    locations[index] == EntryLocation.InsideElsewhere;
                bool atItsPath = items.Of(entry.Kind).PathById.TryGetValue(entry.Identity, out string path) &&
                    SamePath(path, entry.SourcePath);
                int standing = !entry.Pending ? 2 : atItsPath ? 1 : 0;
                return (inFolder ? 3 : 0) + standing;
            }
            for (int index = 0; index < oldEntries.Count; index++)
            {
                var entry = oldEntries[index];
                var carriers = items.Of(entry.Kind).Carriers;
                if (!carriers.TryGetValue(entry.Identity, out int carrier))
                    carriers.Add(entry.Identity, index);
                else if (CarryRank(index) > CarryRank(carrier))
                    carriers[entry.Identity] = index;
            }

            var mediaNotListed = new List<StoryFlowOwnedEntry>();
            for (int index = 0; index < oldEntries.Count; index++)
            {
                var entry = oldEntries[index];
                EntryLocation location = locations[index];
                if (location == EntryLocation.Missing)
                {
                    // Deleted by hand: nothing is left to move or remove.
                    continue;
                }
                if (location == EntryLocation.Outside)
                {
                    plan.Releases.Add(Copy(entry));
                    continue;
                }

                KindItems kind = items.Of(entry.Kind);
                bool media = entry.Kind == StoryFlowOwnedKind.Media;
                bool keptCopy = kind.Carriers[entry.Identity] != index;
                if (!keptCopy && kind.PathById.TryGetValue(entry.Identity, out string path))
                {
                    // Still in the build: carried on at its path now, its asset moved there when it isn't.
                    kind.Carried.Add(entry.Identity);
                    if ((!SamePath(path, entry.SourcePath) || location == EntryLocation.InsideElsewhere) &&
                        !(media && plan.MediaHeld))
                    {
                        plan.Moves.Add((Copy(entry), path));
                    }
                    var next = Copy(entry);
                    next.SourcePath = path;
                    next.Pending = false;
                    if (media)
                    {
                        next.Identity = path;
                        if (buildMediaHashes.TryGetValue(path, out string hash))
                            next.ContentHash = hash;
                    }
                    plan.NewEntries.Add(next);
                }
                else if (media && !keptCopy)
                {
                    // Renamed, removed or held: decided once every media file of the build has been matched by its
                    // path.
                    mediaNotListed.Add(entry);
                }
                else if (media && plan.MediaHeld)
                {
                    // A media copy stays as it is while media are held.
                    plan.NewEntries.Add(Copy(entry));
                }
                else if (location == EntryLocation.Inside && kind.Paths.Contains(entry.SourcePath))
                {
                    plan.Vacate.Add((Copy(entry), entry.SourcePath));
                }
                else
                {
                    plan.Removals.Add(Copy(entry));
                }
            }

            foreach (var entry in mediaNotListed)
            {
                if (plan.MediaHeld)
                {
                    plan.NewEntries.Add(Copy(entry));
                    continue;
                }
                string hash = entry.ContentHash;
                bool unique = !string.IsNullOrEmpty(hash) && CountOf(recordHashCounts, hash) == 1 &&
                    CountOf(buildHashCounts, hash) == 1;
                string renamed = unique ? buildPathByHash[hash] : null;
                if (renamed != null && items.Media.Carried.Add(renamed))
                {
                    plan.Moves.Add((Copy(entry), renamed));
                    var next = Copy(entry);
                    next.Identity = renamed;
                    next.SourcePath = renamed;
                    next.Pending = false;
                    plan.NewEntries.Add(next);
                }
                else
                {
                    plan.Removals.Add(Copy(entry));
                }
            }

            // Every item of the build no entry carries on is new to the record: the import makes its asset. A media
            // file not in the build gets no entry: the import makes no asset for it.
            foreach (var (kindOf, identity, path) in items.Listed)
            {
                string hash = null;
                if (kindOf == StoryFlowOwnedKind.Media && !buildMediaHashes.TryGetValue(path, out hash))
                    continue;
                if (items.Of(kindOf).Carried.Add(identity))
                {
                    plan.NewEntries.Add(new StoryFlowOwnedEntry
                    {
                        Kind = kindOf,
                        Identity = identity,
                        SourcePath = path,
                        ContentHash = hash
                    });
                }
            }

            var noAliases = new List<StoryFlowProjectAsset.PathAlias>();
            plan.ScriptAliases = PlanAliases(plan.SwitchedProject ? noAliases : previous.ScriptAliases, oldEntries,
                StoryFlowOwnedKind.Script, items.Scripts);
            plan.CharacterAliases = PlanAliases(plan.SwitchedProject ? noAliases : previous.CharacterAliases,
                oldEntries, StoryFlowOwnedKind.Character, items.Characters);
            return plan;
        }

        /// <summary>
        /// How identities, paths and hashes match: ignoring case, as the Unreal planner's keys do. Whether two paths
        /// are the same path is <see cref="SamePath"/>'s, case included.
        /// </summary>
        private static readonly StringComparer Keys = StringComparer.OrdinalIgnoreCase;

        /// <summary>
        /// The items of one kind in the build: each one's path by identity, every path taken and those an entry carries
        /// on, with the record entry chosen to carry each item, by its index in the record.
        /// </summary>
        private sealed class KindItems
        {
            public readonly Dictionary<string, string> PathById = new Dictionary<string, string>(Keys);
            public readonly HashSet<string> Paths = new HashSet<string>(Keys);
            public readonly HashSet<string> Carried = new HashSet<string>(Keys);
            public readonly Dictionary<string, int> Carriers = new Dictionary<string, int>(Keys);
        }

        /// <summary>
        /// The build's items by kind, with identities and paths in the form the record keeps them, and every item in
        /// one list: scripts and media in the build's order, characters and Data Assets in id order.
        /// </summary>
        private sealed class BuildItems
        {
            public readonly KindItems Scripts = new KindItems();
            public readonly KindItems Characters = new KindItems();
            public readonly KindItems DataAssets = new KindItems();
            public readonly KindItems Media = new KindItems();

            public readonly List<(StoryFlowOwnedKind Kind, string Identity, string Path)> Listed =
                new List<(StoryFlowOwnedKind Kind, string Identity, string Path)>();

            public BuildItems(StoryFlowBuildInfo build)
            {
                foreach (var (path, id) in build.Scripts)
                    Add(StoryFlowOwnedKind.Script, id, path);
                foreach (string id in InIdOrder(build.CharacterIdToKey.Keys))
                    Add(StoryFlowOwnedKind.Character, id, build.CharacterIdToKey[id]);
                foreach (string id in InIdOrder(build.DataAssetIds))
                    Add(StoryFlowOwnedKind.DataAsset, id, id);
                foreach (string path in build.Media)
                    Add(StoryFlowOwnedKind.Media, path, path);
            }

            public KindItems Of(StoryFlowOwnedKind kind)
            {
                switch (kind)
                {
                    case StoryFlowOwnedKind.Script:
                        return Scripts;
                    case StoryFlowOwnedKind.Character:
                        return Characters;
                    case StoryFlowOwnedKind.DataAsset:
                        return DataAssets;
                    default:
                        return Media;
                }
            }

            private void Add(StoryFlowOwnedKind kind, string identity, string path)
            {
                KindItems items = Of(kind);
                items.PathById[identity] = path;
                items.Paths.Add(path);
                Listed.Add((kind, identity, path));
            }

            private static List<string> InIdOrder(IEnumerable<string> ids)
            {
                var ordered = new List<string>(ids);
                ordered.Sort(StringComparer.Ordinal);
                return ordered;
            }
        }

        /// <summary>
        /// Why the build reconciles nothing, or null when it reconciles. The reasons are checked in this order.
        /// </summary>
        private static string SkipReason(StoryFlowProjectAsset previous, StoryFlowBuildInfo build)
        {
            if (string.IsNullOrEmpty(build.ProjectId) || !build.HasContents)
                return StoryFlowReconcileSkip.NoManifest;

            // A script with no id, a malformed one or another script's would match no entry and read as deleted.
            var ids = new HashSet<string>(Keys);
            foreach (var (_, id) in build.Scripts)
            {
                if (!IsScriptId(id) || !ids.Add(id))
                    return StoryFlowReconcileSkip.InvalidIds;
            }

            foreach (var (path, _) in build.Scripts)
            {
                if (IsOutsideBuild(path))
                    return StoryFlowReconcileSkip.PathOutsideBuild;
            }
            foreach (string path in build.Media)
            {
                if (IsOutsideBuild(path))
                    return StoryFlowReconcileSkip.PathOutsideBuild;
            }

            // ISO 8601 UTC times, as StoryFlow Editor writes them, sort as text. No export time sorts first.
            if (!string.IsNullOrEmpty(previous.LastReconciledExport) &&
                string.CompareOrdinal(build.Modified, previous.LastReconciledExport) < 0)
            {
                return StoryFlowReconcileSkip.OlderBuild;
            }
            return null;
        }

        /// <summary>True for a script id as StoryFlow Editor gives one: 32 lowercase hex characters.</summary>
        private static bool IsScriptId(string id)
        {
            if (id == null || id.Length != 32)
                return false;
            foreach (char c in id)
            {
                if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f')))
                    return false;
            }
            return true;
        }

        /// <summary>
        /// True for a contents path that would be read from outside the build: absolute, or climbing out with "..".
        /// </summary>
        private static bool IsOutsideBuild(string path)
        {
            // Rooted, on a share or on a drive.
            if (path.StartsWith("/", StringComparison.Ordinal) || path.StartsWith("\\", StringComparison.Ordinal) ||
                (path.Length >= 2 && path[1] == ':'))
            {
                return true;
            }
            int depth = 0;
            string[] segments = path.Replace('\\', '/').Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string segment in segments)
            {
                if (segment == "..")
                {
                    if (--depth < 0)
                        return true;
                }
                else if (segment != ".")
                {
                    depth++;
                }
            }
            return false;
        }

        /// <summary>
        /// One kind's aliases after this build: the record's own, each following the item it leads to unless another
        /// item held its old path in the previous build, plus one from the old path of each item whose path changed,
        /// less those leading to their own path and those whose old path, free in the previous build, is a real item's
        /// again.
        /// </summary>
        private static List<StoryFlowProjectAsset.PathAlias> PlanAliases(
            List<StoryFlowProjectAsset.PathAlias> oldAliases, List<StoryFlowOwnedEntry> oldEntries,
            StoryFlowOwnedKind kind, KindItems now)
        {
            // The item at each path of the previous build. A pending entry's item had already left it.
            var previousAt = new Dictionary<string, string>(Keys);
            foreach (var entry in oldEntries)
            {
                if (entry.Kind == kind && !entry.Pending && !previousAt.ContainsKey(entry.SourcePath))
                    previousAt.Add(entry.SourcePath, entry.Identity);
            }

            // In the order they are added, a later alias from a path taking the place of an earlier one from it.
            var aliases = new List<StoryFlowProjectAsset.PathAlias>();
            var indexFrom = new Dictionary<string, int>(Keys);
            void Lead(string oldPath, string pathNow)
            {
                var alias = new StoryFlowProjectAsset.PathAlias { From = oldPath, To = pathNow };
                if (indexFrom.TryGetValue(oldPath, out int index))
                {
                    aliases[index] = alias;
                }
                else
                {
                    indexFrom.Add(oldPath, aliases.Count);
                    aliases.Add(alias);
                }
            }

            foreach (var alias in oldAliases)
            {
                if (!previousAt.TryGetValue(alias.To, out string identity) ||
                    !now.PathById.TryGetValue(identity, out string path))
                {
                    continue;
                }
                // Another item held its old path in the previous build, so a lookup found that item first and the alias
                // was never used. It would come back to life once that item is deleted, leading a deleted script's path
                // to another script, so it goes now (a swap's or a rotation's alias, carried from the sync that made it).
                if (previousAt.TryGetValue(alias.From, out string holder) && !Keys.Equals(holder, identity)) continue;
                Lead(alias.From, path);
            }
            foreach (var entry in oldEntries)
            {
                if (entry.Kind == kind && now.PathById.TryGetValue(entry.Identity, out string path) &&
                    !SamePath(path, entry.SourcePath))
                {
                    Lead(entry.SourcePath, path);
                }
            }
            aliases.RemoveAll(alias => SamePath(alias.From, alias.To) ||
                (now.Paths.Contains(alias.From) && !previousAt.ContainsKey(alias.From)));
            return aliases;
        }

        /// <summary>
        /// True when two paths are the same text, case included: a path whose case changed has moved.
        /// </summary>
        private static bool SamePath(string a, string b)
        {
            return string.Equals(a, b, StringComparison.Ordinal);
        }

        private static void AddOne(Dictionary<string, int> counts, string key)
        {
            counts.TryGetValue(key, out int count);
            counts[key] = count + 1;
        }

        private static int CountOf(Dictionary<string, int> counts, string key)
        {
            return counts.TryGetValue(key, out int count) ? count : 0;
        }

        /// <summary>A copy of the entry: every field of it, so a field added to the entry belongs here too.</summary>
        private static StoryFlowOwnedEntry Copy(StoryFlowOwnedEntry entry)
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
