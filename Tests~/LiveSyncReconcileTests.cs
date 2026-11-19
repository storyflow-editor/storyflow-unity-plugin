using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using StoryFlow.Data;
using StoryFlow.Editor;
using UnityEditor;
using UnityEngine;

namespace StoryFlow.Tests
{
    // Live Sync follows moves, renames and deletes. These cases cover what a reconcile starts from: what a build says
    // about itself (its project id, export time and contents list), the ownership record Project.asset keeps, and the
    // importer test bed's AssetDatabase, proven to move, remove and scan as Unity does before the reconcile relies on it.
    // Then the planner, which decides from the record and the build what a sync moves, removes and aliases.
    internal static partial class Program
    {
        private static void RunLiveSyncReconcileTests()
        {
            Run(nameof(BuildInfoReadsContents), BuildInfoReadsContents);
            Run(nameof(BuildInfoWithoutContentsIsOld), BuildInfoWithoutContentsIsOld);
            Run(nameof(BuildInfoThatCannotBeReadWholeThrows), BuildInfoThatCannotBeReadWholeThrows);
            Run(nameof(OwnershipRecordStartsEmpty), OwnershipRecordStartsEmpty);
            Run(nameof(StubMoveKeepsGuid), StubMoveKeepsGuid);
            Run(nameof(StubDeleteAndTrashRemoveTheAsset), StubDeleteAndTrashRemoveTheAsset);
            Run(nameof(StubAssetEditingNests), StubAssetEditingNests);
            Run(nameof(StubDependenciesAreDirect), StubDependenciesAreDirect);

            Run(nameof(PlanP1), PlanP1);
            Run(nameof(PlanP2), PlanP2);
            Run(nameof(PlanP3), PlanP3);
            Run(nameof(PlanP4), PlanP4);
            Run(nameof(PlanP5), PlanP5);
            Run(nameof(PlanP6), PlanP6);
            Run(nameof(PlanP7), PlanP7);
            Run(nameof(PlanP8), PlanP8);
            Run(nameof(PlanP9), PlanP9);
            Run(nameof(PlanP10), PlanP10);
            Run(nameof(PlanP11), PlanP11);
            Run(nameof(PlanP12), PlanP12);
            Run(nameof(PlanP13), PlanP13);
            Run(nameof(PlanP14), PlanP14);
            Run(nameof(PlanP15), PlanP15);
            Run(nameof(PlanP16), PlanP16);
            Run(nameof(PlanP17), PlanP17);
            Run(nameof(PlanP18), PlanP18);
            Run(nameof(PlanP19), PlanP19);
            Run(nameof(PlanP20), PlanP20);
            Run(nameof(PlanP21), PlanP21);
            Run(nameof(PlanP22), PlanP22);
            Run(nameof(PlanP23), PlanP23);
            Run(nameof(PlanKeptCopy), PlanKeptCopy);
            Run(nameof(PlanRestoredKeptCopies), PlanRestoredKeptCopies);
            Run(nameof(PlanCarrierInFolder), PlanCarrierInFolder);
            Run(nameof(PlanSkipNoManifest), PlanSkipNoManifest);
            Run(nameof(PlanSkipInvalidIds), PlanSkipInvalidIds);
            Run(nameof(PlanSkipPathOutsideBuild), PlanSkipPathOutsideBuild);
            Run(nameof(PlanSkipOlderBuild), PlanSkipOlderBuild);
            Run(nameof(PlanIsPureAndDeterministic), PlanIsPureAndDeterministic);
        }

        // Fixture builds in the shapes StoryFlow Editor exports, with single quotes for readability: ReadBuild writes
        // them as the real double-quoted JSON.

        private const string ReconcileProjectId = "6f1c2a4e-8b3d-4c5e-9f70-1a2b3c4d5e6f";

        // A build that lists its contents. An export writes created and modified as the same export time; they differ
        // here so the test can tell which one Modified reads. Two listed scripts have no valid id: one has none and one
        // a malformed one.
        private const string BuildWithContents = @"{
            'version': '1.8.3',
            'apiVersion': '1.0',
            'metadata': {
                'title': 'Build Info Fixture',
                'description': '',
                'created': '2026-11-17T09:00:00.000Z',
                'modified': '2026-11-18T10:30:00.000Z',
                'maxScriptNesting': 0,
                'dialogueRollback': {}
            },
            'startupScript': 'scripts/main.json',
            'projectId': '6f1c2a4e-8b3d-4c5e-9f70-1a2b3c4d5e6f',
            'dataOnly': true,
            'contents': {
                'scripts': [
                    { 'path': 'act1/intro.json', 'id': '0123456789abcdef0123456789abcdef' },
                    { 'path': 'scripts/main.json', 'id': 'fedcba9876543210fedcba9876543210' },
                    { 'path': 'scripts/no_id.json' },
                    { 'path': 'scripts/bad_id.json', 'id': 'Not-A-Script-Id' }
                ],
                'media': ['audio/intro/intro_01.mp3', 'images/bg.png']
            }
        }";

        // The record keys as the exporter writes them, and one entry the importer skips: its value is not a key.
        private const string BuildCharacterIndex = @"{
            'schemaVersion': '1',
            'characters': {
                'da_hero0000000000000000000000000a': 'characters\\Hero.sfc',
                'da_elder000000000000000000000000b': 'characters\\npc\\elder.sfc',
                'da_broken00000000000000000000000c': { 'path': 'characters\\broken.sfc' }
            }
        }";

        // Two Data Assets, and one entry the importer makes no asset for: its value is not an object.
        private const string BuildDataAssets = @"{
            'localizationVersion': 2,
            'dataAssets': {
                'da_sword000000000000000000000000d': {
                    'id': 'da_sword000000000000000000000000d', 'name': 'Sword', 'parent': null, 'variables': []
                },
                'da_blade000000000000000000000000e': {
                    'id': 'da_blade000000000000000000000000e', 'name': 'Blade', 'parent': 'da_sword000000000000000000000000d',
                    'variables': []
                },
                'da_notanasset0000000000000000000f': 'not an asset'
            },
            'strings': { 'en': {} },
            'assets': {}
        }";

        // A build from a StoryFlow Editor before this one: no project id, no dataOnly and no contents.
        private const string OlderBuild = @"{
            'version': '1.8.2',
            'apiVersion': '1.0',
            'metadata': {
                'title': 'Older Build Fixture',
                'description': '',
                'created': '2026-10-01T08:00:00.000Z',
                'modified': '2026-10-01T08:00:00.000Z',
                'maxScriptNesting': 0,
                'dialogueRollback': {}
            },
            'startupScript': 'scripts/main.json'
        }";

        private const string EmptyCharacterIndex = "{'schemaVersion':'1','characters':{}}";
        private const string EmptyDataAssets = "{'dataAssets':{}}";

        private static void BuildInfoReadsContents()
        {
            var info = ReadBuild(BuildWithContents, BuildCharacterIndex, BuildDataAssets);

            AssertEqual(ReconcileProjectId, info.ProjectId, "the project id");
            AssertEqual("2026-11-18T10:30:00.000Z", info.Modified, "the export time is metadata.modified, exactly as written");
            AssertTrue(info.DataOnly, "dataOnly");
            AssertTrue(info.HasContents, "the build lists its contents");

            // In the build's order and as written, a script with no id or a malformed one too: judging the ids is the
            // planner's, and a dropped entry would read as a deleted script.
            AssertEqual(4, info.Scripts.Count, "every listed script");
            if (info.Scripts.Count == 4)
            {
                AssertEqual(("act1/intro.json", "0123456789abcdef0123456789abcdef"), info.Scripts[0], "the first script");
                AssertEqual(("scripts/main.json", "fedcba9876543210fedcba9876543210"), info.Scripts[1], "the second script");
                AssertEqual(("scripts/no_id.json", (string)null), info.Scripts[2], "a script with no id has none");
                AssertEqual(("scripts/bad_id.json", "Not-A-Script-Id"), info.Scripts[3], "a malformed id is kept as written");
            }
            AssertEqual("audio/intro/intro_01.mp3|images/bg.png", string.Join("|", info.Media), "every media path, as written");

            // By the importer's own rules: each record key as the importer stores it, and an entry it skips is skipped.
            AssertEqual(2, info.CharacterIdToKey.Count, "the characters the importer bridges");
            info.CharacterIdToKey.TryGetValue("da_hero0000000000000000000000000a", out string heroKey);
            AssertEqual("characters/hero.sfc", heroKey, "the hero's record key, as the importer stores it");
            info.CharacterIdToKey.TryGetValue("da_elder000000000000000000000000b", out string elderKey);
            AssertEqual("characters/npc/elder.sfc", elderKey, "the elder's record key, as the importer stores it");
            AssertTrue(!info.CharacterIdToKey.ContainsKey("da_broken00000000000000000000000c"), "an index entry the importer skips");

            AssertEqual(2, info.DataAssetIds.Count, "the Data Assets the importer makes");
            AssertTrue(info.DataAssetIds.Contains("da_sword000000000000000000000000d"), "the sword's id");
            AssertTrue(info.DataAssetIds.Contains("da_blade000000000000000000000000e"), "the blade's id");
            AssertTrue(!info.DataAssetIds.Contains("da_notanasset0000000000000000000f"), "an entry the importer makes no asset for");
        }

        private static void BuildInfoWithoutContentsIsOld()
        {
            // An older build reads, it just lists nothing. Its sidecars are not even JSON here: an older build is read no
            // further than project.json, so nothing else in it can stop the read.
            var info = ReadBuild(OlderBuild, "{'schemaVersion':", "{'dataAssets':");
            AssertTrue(!info.HasContents, "an older build lists no contents");
            AssertEqual(null, info.ProjectId, "an older build has no project id");
            AssertEqual("2026-10-01T08:00:00.000Z", info.Modified, "an older build's export time");
            AssertTrue(!info.DataOnly, "an older build is not data only");
            AssertEqual(0, info.Scripts.Count, "an older build lists no scripts");
            AssertEqual(0, info.Media.Count, "an older build lists no media");
            AssertEqual(0, info.CharacterIdToKey.Count, "an older build's characters are not read");
            AssertEqual(0, info.DataAssetIds.Count, "an older build's Data Assets are not read");

            // A build whose project.json is missing or is not JSON lists no contents either.
            AssertTrue(!ReadBuild(null).HasContents, "a build with no project.json reads as old");
            AssertTrue(!ReadBuild("{'projectId':").HasContents, "a project.json that is not JSON reads as old");
        }

        private static void BuildInfoThatCannotBeReadWholeThrows()
        {
            // The smallest readable build with contents, and empty sidecars: each refusal below breaks one part of it.
            string Project(string contents) => "{'projectId':'" + ReconcileProjectId + "','contents':" + contents + "}";
            string smallProject = Project("{'scripts':[{'path':'scripts/main.json','id':'fedcba9876543210fedcba9876543210'}],'media':[]}");
            AssertTrue(ReadBuild(smallProject, EmptyCharacterIndex, EmptyDataAssets).HasContents, "the build each refusal breaks reads");

            // A reconcile that saw half a build would take the other half for deleted, so each of these refuses the read.
            var refusals = new[]
            {
                ("contents is not an object", "project.json", Project("[]"), EmptyCharacterIndex, EmptyDataAssets),
                ("contents has no scripts list", "project.json", Project("{'media':[]}"), EmptyCharacterIndex, EmptyDataAssets),
                ("contents has no media list", "project.json", Project("{'scripts':[]}"), EmptyCharacterIndex, EmptyDataAssets),
                ("a listed script is not an object", "project.json", Project("{'scripts':['scripts/main.json'],'media':[]}"),
                    EmptyCharacterIndex, EmptyDataAssets),
                ("a listed script has no path", "project.json",
                    Project("{'scripts':[{'id':'fedcba9876543210fedcba9876543210'}],'media':[]}"),
                    EmptyCharacterIndex, EmptyDataAssets),
                ("a listed media entry is not a path", "project.json", Project("{'scripts':[],'media':[{}]}"), EmptyCharacterIndex,
                    EmptyDataAssets),
                ("character-index.json is not JSON", "character-index.json", smallProject, "{'schemaVersion':", EmptyDataAssets),
                ("character-index.json declares no schemaVersion", "character-index.json", smallProject, "{'characters':{}}",
                    EmptyDataAssets),
                ("character-index.json declares a schemaVersion this plugin does not read", "character-index.json", smallProject,
                    "{'schemaVersion':'2','characters':{}}", EmptyDataAssets),
                ("character-index.json has no characters object", "character-index.json", smallProject, "{'schemaVersion':'1'}",
                    EmptyDataAssets),
                ("data-assets.json is not JSON", "data-assets.json", smallProject, EmptyCharacterIndex, "{'dataAssets':"),
                ("data-assets.json has no dataAssets object", "data-assets.json", smallProject, EmptyCharacterIndex,
                    "{'localizationVersion':2}"),
            };
            foreach (var (what, file, project, characterIndex, dataAssets) in refusals)
            {
                InvalidDataException refused = null;
                try { ReadBuild(project, characterIndex, dataAssets); }
                catch (InvalidDataException e) { refused = e; }
                AssertTrue(refused != null, what + ": the read is refused");
                AssertTrue(refused != null && refused.Message.Contains(file), what + ": the reason names " + file);
            }
        }

        private static void OwnershipRecordStartsEmpty()
        {
            // A Project.asset from before the record loads with the new fields at their defaults: an empty record, which
            // the first reconciling sync adopts.
            var project = ScriptableObject.CreateInstance<StoryFlowProjectAsset>();
            AssertTrue(string.IsNullOrEmpty(project.SyncedProjectId), "no project id yet");
            AssertTrue(string.IsNullOrEmpty(project.LastReconciledExport), "no build reconciled yet");
            AssertEqual(0, project.RecordVersion, "the record was never written");
            AssertTrue(project.OwnedEntries != null && project.OwnedEntries.Count == 0, "no owned entries");
            AssertTrue(project.ScriptAliases != null && project.ScriptAliases.Count == 0, "no script aliases");
            AssertTrue(project.CharacterAliases != null && project.CharacterAliases.Count == 0, "no character aliases");
        }

        private static void StubMoveKeepsGuid()
        {
            InStubProject(() =>
            {
                const string from = "Assets/StoryFlow/scripts/x.asset";
                const string to = "Assets/StoryFlow/act1/x.asset";
                var script = CreateStubScript(from);
                StubFolder("Assets/StoryFlow/act1");
                string guid = AssetDatabase.AssetPathToGUID(from);
                AssertTrue(guid.Length > 0, "the script has a GUID");

                AssertEqual("", AssetDatabase.ValidateMoveAsset(from, to), "the move is valid");
                AssertEqual(guid, AssetDatabase.AssetPathToGUID(from), "validating it moves nothing");

                AssertEqual("", AssetDatabase.MoveAsset(from, to), "the move succeeds");
                AssertEqual(guid, AssetDatabase.AssetPathToGUID(to), "the GUID moves with the asset, as its .meta does");
                AssertEqual(to, AssetDatabase.GUIDToAssetPath(guid), "the GUID finds the new path");
                AssertEqual("", AssetDatabase.AssetPathToGUID(from), "the old path holds nothing");
                AssertTrue(ReferenceEquals(script, AssetDatabase.LoadAssetAtPath<StoryFlowScriptAsset>(to)),
                    "the same object is at the new path");
                AssertTrue(AssetDatabase.LoadAssetAtPath<StoryFlowScriptAsset>(from) == null, "and nothing at the old one");
                AssertEqual(to, AssetDatabase.GetAssetPath(script), "the object knows its new path");
                AssertTrue(File.Exists(to) && !File.Exists(from), "the file moved on disk");

                // Onto an occupied path: Unity's error, from both calls, and nothing moves.
                const string occupied = "Assets/StoryFlow/scripts/y.asset";
                var occupant = CreateStubScript(occupied);
                string refusal = AssetDatabase.ValidateMoveAsset(to, occupied);
                AssertEqual("Destination path name does already exist", refusal, "Unity's error for an occupied path");
                AssertEqual(refusal, AssetDatabase.MoveAsset(to, occupied), "MoveAsset fails with the same error");
                AssertEqual(guid, AssetDatabase.AssetPathToGUID(to), "the refused asset stays where it was");
                AssertTrue(ReferenceEquals(occupant, AssetDatabase.LoadAssetAtPath<StoryFlowScriptAsset>(occupied)),
                    "the occupant stays too");

                // Into a folder the database does not have, or from a path with no asset: refused as well.
                AssertEqual("Parent directory is not in asset database", AssetDatabase.MoveAsset(to, "Assets/StoryFlow/act2/x.asset"),
                    "Unity's error for a missing folder");
                AssertTrue(AssetDatabase.ValidateMoveAsset("Assets/StoryFlow/scripts/none.asset", from).Length > 0,
                    "a path with no asset can't be moved");
                AssertEqual(guid, AssetDatabase.AssetPathToGUID(to), "and still nothing moved");

                // Unity moves through an active version control provider.
                EditorStubs.VersionControlActive = true;
                AssertEqual("", AssetDatabase.MoveAsset(to, from), "the move back succeeds");
                AssertTrue(EditorStubs.HasCall("Provider.Move:" + to + "->" + from), "the provider moves it");
                AssertEqual(guid, AssetDatabase.AssetPathToGUID(from), "with the same GUID");
            });
        }

        private static void StubDeleteAndTrashRemoveTheAsset()
        {
            InStubProject(() =>
            {
                const string deleted = "Assets/StoryFlow/scripts/a.asset";
                const string trashed = "Assets/StoryFlow/scripts/b.asset";
                CreateStubScript(deleted);
                CreateStubScript(trashed);
                string deletedGuid = AssetDatabase.AssetPathToGUID(deleted);
                string trashedGuid = AssetDatabase.AssetPathToGUID(trashed);

                AssertTrue(AssetDatabase.DeleteAsset(deleted), "DeleteAsset removes the asset");
                AssertTrue(AssetDatabase.MoveAssetToTrash(trashed), "MoveAssetToTrash removes the asset");
                foreach (var (path, guid) in new[] { (deleted, deletedGuid), (trashed, trashedGuid) })
                {
                    AssertTrue(AssetDatabase.LoadAssetAtPath<StoryFlowScriptAsset>(path) == null, path + ": no object is left");
                    AssertEqual("", AssetDatabase.AssetPathToGUID(path), path + ": no GUID is left at the path");
                    AssertEqual("", AssetDatabase.GUIDToAssetPath(guid), path + ": the GUID went with it");
                    AssertTrue(!File.Exists(path), path + ": the file left the project");
                }
                AssertTrue(!AssetDatabase.DeleteAsset(deleted), "nothing left to delete answers false");

                // A folder goes with everything in it.
                const string nested = "Assets/StoryFlow/old/deep/c.asset";
                CreateStubScript(nested);
                AssertTrue(AssetDatabase.DeleteAsset("Assets/StoryFlow/old"), "DeleteAsset removes a folder");
                AssertTrue(!AssetDatabase.IsValidFolder("Assets/StoryFlow/old") &&
                    !AssetDatabase.IsValidFolder("Assets/StoryFlow/old/deep"),
                    "the folder and its subfolder are gone");
                AssertEqual("", AssetDatabase.AssetPathToGUID(nested), "and the asset in them");
                AssertTrue(!Directory.Exists("Assets/StoryFlow/old"), "and they left the disk");

                // Unity deletes through an active version control provider, and the trash bypasses it.
                EditorStubs.VersionControlActive = true;
                CreateStubScript(deleted);
                CreateStubScript(trashed);
                AssertTrue(AssetDatabase.DeleteAsset(deleted) && AssetDatabase.MoveAssetToTrash(trashed), "both remove their asset");
                AssertTrue(EditorStubs.HasCall("Provider.Delete:" + deleted), "the provider deletes what DeleteAsset removes");
                AssertTrue(!EditorStubs.HasCall("Provider.Delete:" + trashed), "the provider never hears of the trash");
            });
        }

        private static void StubAssetEditingNests()
        {
            InStubProject(() =>
            {
                AssetDatabase.StartAssetEditing();
                AssetDatabase.StartAssetEditing();
                AssertEqual(2, EditorStubs.AssetEditingDepth, "two editing scopes are open");
                AssetDatabase.StopAssetEditing();
                AssertEqual(1, EditorStubs.AssetEditingDepth, "the inner one closes");
                AssetDatabase.StopAssetEditing();
                AssertEqual(0, EditorStubs.AssetEditingDepth, "then the outer one");

                var errors = new List<string>();
                Action<object> collect = message => errors.Add(message.ToString());
                Debug.OnError += collect;
                try { AssetDatabase.StopAssetEditing(); }
                finally { Debug.OnError -= collect; }
                AssertEqual(1, errors.Count, "a Stop with no scope open is an error, as in Unity");
                AssertEqual(0, EditorStubs.AssetEditingDepth, "and closes nothing");
            });
        }

        private static void StubDependenciesAreDirect()
        {
            InStubProject(() =>
            {
                const string scene = "Assets/Scenes/Level.unity";
                const string script = "Assets/StoryFlow/scripts/a.asset";
                const string moved = "Assets/StoryFlow/act1/a.asset";
                const string character = "Assets/StoryFlow/characters/hero.asset";
                CreateStubScript(script);
                CreateStubScript(character);
                EditorStubs.Register(new UnityEngine.Object { name = "Level" }, scene);
                // The scene holds the script, which holds the character.
                EditorStubs.AddDependency(scene, script);
                EditorStubs.AddDependency(script, character);

                string DirectDependencies(string path) => string.Join("|", AssetDatabase.GetDependencies(path, false));
                AssertEqual(script, DirectDependencies(scene), "the scene's direct dependency only");
                AssertEqual(character, DirectDependencies(script), "the script's, without the script itself");
                AssertEqual("", DirectDependencies(character), "an asset is no dependency of its own");

                // A reference is kept by GUID, so it follows a move, and one to a deleted asset leads nowhere.
                StubFolder("Assets/StoryFlow/act1");
                AssertEqual("", AssetDatabase.MoveAsset(script, moved), "the script moves");
                AssertEqual(moved, DirectDependencies(scene), "the reference follows the move");
                AssertTrue(AssetDatabase.DeleteAsset(moved), "the script is deleted");
                AssertEqual("", DirectDependencies(scene), "a deleted asset is no dependency");
            });
        }

        // ---- Helpers ----

        /// <summary>Reads a fresh build folder holding the given files, each written only when its JSON is given.</summary>
        private static StoryFlowBuildInfo ReadBuild(string projectJson, string characterIndexJson = null, string dataAssetsJson = null)
        {
            string build = Path.Combine(Path.GetTempPath(), "storyflow-build-info-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(build);
            try
            {
                WriteBuildFile(build, "project.json", projectJson);
                WriteBuildFile(build, "character-index.json", characterIndexJson);
                WriteBuildFile(build, "data-assets.json", dataAssetsJson);
                return StoryFlowBuildInfo.Read(build);
            }
            finally { TryDeleteDirectory(build); }
        }

        private static void WriteBuildFile(string build, string file, string json)
        {
            if (json != null) File.WriteAllText(Path.Combine(build, file), json.Replace('\'', '"'));
        }

        /// <summary>Runs a test in an empty project folder with fresh editor stubs, put back as they were afterwards.</summary>
        private static void InStubProject(Action test)
        {
            string previousDirectory = Directory.GetCurrentDirectory();
            string projectRoot = Path.Combine(Path.GetTempPath(), "storyflow-stub-project-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(projectRoot, "Assets"));
            Directory.SetCurrentDirectory(projectRoot);
            EditorStubs.Reset();
            try { test(); }
            finally
            {
                EditorStubs.Reset();
                Directory.SetCurrentDirectory(previousDirectory);
                TryDeleteDirectory(projectRoot);
            }
        }

        /// <summary>A script asset at path, its folders made first, as an import leaves one.</summary>
        private static StoryFlowScriptAsset CreateStubScript(string path)
        {
            StubFolder(path.Substring(0, path.LastIndexOf('/')));
            var script = ScriptableObject.CreateInstance<StoryFlowScriptAsset>();
            AssetDatabase.CreateAsset(script, path);
            return script;
        }

        /// <summary>Makes each missing folder of an Assets/ path, as the importer's EnsureDirectory does.</summary>
        private static void StubFolder(string folder)
        {
            string parent = "Assets";
            foreach (string name in folder.Substring(parent.Length + 1).Split('/'))
            {
                if (!AssetDatabase.IsValidFolder(parent + "/" + name)) AssetDatabase.CreateFolder(parent, name);
                parent += "/" + name;
            }
        }

        // ---- The reconcile planner ----
        //
        // StoryFlowReconcilePlanner.Plan: what a sync moves, vacates, removes, releases and aliases, planned from the
        // ownership record and the build. One test per case P1 to P23 of the planner table the Unreal and Godot
        // planners share, the kept copy and carrier cases, one test per skip reason for its edges, then what C# adds:
        // the planner leaves the record as it was. The names are the Unreal planner tests' (StoryFlow.Reconcile.Plan.P1
        // is PlanP1, StoryFlow.Reconcile.Plan.Skip.NoManifest is PlanSkipNoManifest), so the engines can be compared.
        //
        // The planner is pure. Each test writes a record on a fresh project asset and a build info by hand, says where
        // each entry's asset is (Inside unless placed) and reads the plan: no asset is made, moved or removed. Paths
        // are in the form the plan uses: a script's contents path with .json, a character's record key, a Data Asset's
        // id and a media path.

        private const string OtherProjectId = "0b9e8d7c-6a5f-4e3d-8c2b-1a0f9e8d7c6b";

        // The export the record last reconciled, and a later one, the export time of every build below unless set.
        private const string LastExport = "2026-11-17T09:00:00.000Z";
        private const string NextExport = "2026-11-18T10:30:00.000Z";

        // Script ids, named after the table's scripts a, b, c, d and e.
        private static readonly string IdA = new string('a', 32);
        private static readonly string IdB = new string('b', 32);
        private static readonly string IdC = new string('c', 32);
        private static readonly string IdD = new string('d', 32);
        private static readonly string IdE = new string('e', 32);

        private const string Hero = "da_hero0001";
        private const string Sword = "da_sword0001";
        private const string Blade = "da_blade0002";

        private static void PlanP1()
        {
            // An empty record and a build with ids: the record adopts the build's project and lists every item. A
            // script's path keeps .json, the key GetScriptByPath looks up.
            var record = ScriptableObject.CreateInstance<StoryFlowProjectAsset>();
            var build = new PlanBuild()
                .Script("scripts/main.json", IdA).Script("act1/intro.json", IdB)
                .Character(Hero, "characters/hero.sfc")
                .DataAsset(Sword)
                .Media("images/bg.png", "hash-bg").Media("audio/intro/intro_01.mp3", "hash-intro");
            var plan = PlanFor(record, build);

            AssertReconciles("adopting", plan);
            AssertNothingDone("adopting", plan);
            AssertEqual(0, plan.ScriptAliases.Count, "no script aliases");
            AssertEqual(0, plan.CharacterAliases.Count, "no character aliases");
            AssertTrue(!plan.MediaHeld, "media are not held");
            AssertEqual(6, plan.NewEntries.Count, "the record lists every item");
            AssertRecorded("the main script", plan, StoryFlowOwnedKind.Script, IdA, "scripts/main.json", null);
            AssertRecorded("the intro script", plan, StoryFlowOwnedKind.Script, IdB, "act1/intro.json", null);
            AssertRecorded("the hero", plan, StoryFlowOwnedKind.Character, Hero, "characters/hero.sfc", null);
            AssertRecorded("the sword", plan, StoryFlowOwnedKind.DataAsset, Sword, Sword, null);
            AssertRecorded("the background", plan, StoryFlowOwnedKind.Media, "images/bg.png", "images/bg.png", null);
            AssertRecorded("the intro line", plan, StoryFlowOwnedKind.Media, "audio/intro/intro_01.mp3",
                "audio/intro/intro_01.mp3", null);
            AssertEqual("hash-bg", FindEntry(plan.NewEntries, "images/bg.png")?.ContentHash,
                "the background's content hash");
        }

        private static void PlanP2()
        {
            // Script a moved from scripts/x.json to act1/x.json.
            var a = ScriptEntry(IdA, "scripts/x.json");
            var plan = PlanFor(NewRecord(a), new PlanBuild().Script("act1/x.json", IdA));

            AssertReconciles("a moved", plan);
            AssertEqual(1, plan.Moves.Count, "one move");
            AssertMove("a", plan, a, "act1/x.json");
            AssertEqual(0, plan.Vacate.Count, "nothing vacated");
            AssertEqual(0, plan.Removals.Count, "nothing removed");
            AssertEqual(1, plan.ScriptAliases.Count, "one script alias");
            AssertEqual("act1/x.json", AliasTo(plan.ScriptAliases, "scripts/x.json"),
                "scripts/x.json leads to act1/x.json");
            AssertEqual(1, plan.NewEntries.Count, "the record lists a alone");
            AssertRecorded("a", plan, StoryFlowOwnedKind.Script, IdA, "act1/x.json", a);
        }

        private static void PlanP3()
        {
            // A folder of three scripts moved into act1.
            var a = ScriptEntry(IdA, "chapter1/a.json");
            var b = ScriptEntry(IdB, "chapter1/b.json");
            var c = ScriptEntry(IdC, "chapter1/c.json");
            var build = new PlanBuild()
                .Script("act1/chapter1/a.json", IdA).Script("act1/chapter1/b.json", IdB)
                .Script("act1/chapter1/c.json", IdC);
            var plan = PlanFor(NewRecord(a, b, c), build);

            AssertReconciles("a folder moved", plan);
            AssertEqual(3, plan.Moves.Count, "three moves");
            AssertMove("a", plan, a, "act1/chapter1/a.json");
            AssertMove("b", plan, b, "act1/chapter1/b.json");
            AssertMove("c", plan, c, "act1/chapter1/c.json");
            AssertEqual(3, plan.ScriptAliases.Count, "three script aliases");
            AssertEqual("act1/chapter1/a.json", AliasTo(plan.ScriptAliases, "chapter1/a.json"),
                "chapter1/a.json leads to its path now");
            AssertEqual("act1/chapter1/b.json", AliasTo(plan.ScriptAliases, "chapter1/b.json"),
                "chapter1/b.json leads to its path now");
            AssertEqual("act1/chapter1/c.json", AliasTo(plan.ScriptAliases, "chapter1/c.json"),
                "chapter1/c.json leads to its path now");
            AssertEqual(0, plan.Removals.Count, "nothing removed");
            AssertEqual(3, plan.NewEntries.Count, "the record lists the three scripts");
        }

        private static void PlanP4()
        {
            // Scripts a and b swap paths: two moves the act layer makes through temporary names, and two aliases.
            var a = ScriptEntry(IdA, "scripts/x.json");
            var b = ScriptEntry(IdB, "scripts/y.json");
            var build = new PlanBuild().Script("scripts/x.json", IdB).Script("scripts/y.json", IdA);
            var plan = PlanFor(NewRecord(a, b), build);

            AssertReconciles("a swap", plan);
            AssertEqual(2, plan.Moves.Count, "two moves");
            AssertMove("a", plan, a, "scripts/y.json");
            AssertMove("b", plan, b, "scripts/x.json");
            AssertEqual(0, plan.Vacate.Count, "nothing vacated: both items are still in the build");
            AssertEqual(0, plan.Removals.Count, "nothing removed");
            AssertEqual(2, plan.ScriptAliases.Count, "two script aliases");
            AssertEqual("scripts/y.json", AliasTo(plan.ScriptAliases, "scripts/x.json"),
                "scripts/x.json leads to scripts/y.json");
            AssertEqual("scripts/x.json", AliasTo(plan.ScriptAliases, "scripts/y.json"),
                "scripts/y.json leads to scripts/x.json");
            AssertRecorded("a", plan, StoryFlowOwnedKind.Script, IdA, "scripts/y.json", a);
            AssertRecorded("b", plan, StoryFlowOwnedKind.Script, IdB, "scripts/x.json", b);

            // The next sync of the same build changes nothing: the swap's aliases stay.
            var next = NewRecord();
            next.OwnedEntries = plan.NewEntries;
            next.ScriptAliases = plan.ScriptAliases;
            var again = PlanFor(next, build);
            AssertNothingDone("the same build again", again);
            AssertEqual(Describe(plan.ScriptAliases), Describe(again.ScriptAliases),
                "the same build again keeps the swap's aliases");
        }

        private static void PlanP5()
        {
            // Script a deleted; b stays.
            var a = ScriptEntry(IdA, "scripts/x.json");
            var b = ScriptEntry(IdB, "scripts/y.json");
            var plan = PlanFor(NewRecord(a, b), new PlanBuild().Script("scripts/y.json", IdB));

            AssertReconciles("a deleted", plan);
            if (AssertCount(1, plan.Removals, "one removal"))
            {
                AssertEqual(IdA, plan.Removals[0].Identity, "a is removed");
                AssertEqual(a.Guid, plan.Removals[0].Guid, "the removal names a's asset");
            }
            AssertEqual(0, plan.Vacate.Count, "nothing vacated");
            AssertEqual(0, plan.Moves.Count, "nothing moves");
            AssertEqual(0, plan.ScriptAliases.Count, "no script aliases");
            AssertEqual(1, plan.NewEntries.Count, "the record lists b alone");
            AssertRecorded("b", plan, StoryFlowOwnedKind.Script, IdB, "scripts/y.json", b);
        }

        private static void PlanP6()
        {
            // a deleted, and a new script c made at a's path: a's asset makes way, c is imported fresh.
            var a = ScriptEntry(IdA, "scripts/x.json");
            var record = NewRecord(a);
            var build = new PlanBuild().Script("scripts/x.json", IdC);
            var plan = PlanFor(record, build);

            AssertReconciles("a path reused", plan);
            if (AssertCount(1, plan.Vacate, "one vacate"))
            {
                AssertEqual(IdA, plan.Vacate[0].Entry.Identity, "a is vacated");
                AssertEqual("scripts/x.json", plan.Vacate[0].For, "a is vacated for its path");
                AssertEqual(a.Guid, plan.Vacate[0].Entry.Guid, "the vacate names a's asset");
            }
            AssertEqual(0, plan.Removals.Count, "a is vacated, not removed after the import");
            AssertEqual(0, plan.Moves.Count, "nothing moves");
            AssertEqual(1, plan.NewEntries.Count, "the record lists c alone");
            AssertRecorded("c", plan, StoryFlowOwnedKind.Script, IdC, "scripts/x.json", null);

            // An asset moved elsewhere by hand no longer holds the path: removed after the import like any other, not
            // vacated.
            var elsewhere = new Dictionary<string, EntryLocation>();
            Place(elsewhere, a, EntryLocation.InsideElsewhere);
            var moved = PlanFor(record, build, elsewhere);
            AssertEqual(0, moved.Vacate.Count, "a moved by hand: nothing vacated");
            if (AssertCount(1, moved.Removals, "a moved by hand: one removal"))
                AssertEqual(IdA, moved.Removals[0].Identity, "a moved by hand: a is removed");
        }

        private static void PlanP7()
        {
            // A script deleted and made again at the same path gets the same path-derived id: the import updates it in
            // place.
            var a = ScriptEntry(IdA, "scripts/x.json");
            var plan = PlanFor(NewRecord(a), new PlanBuild().Script("scripts/x.json", IdA));

            AssertReconciles("made again", plan);
            AssertNothingDone("made again", plan);
            AssertEqual(0, plan.ScriptAliases.Count, "no script aliases");
            AssertEqual(1, plan.NewEntries.Count, "the record lists a alone");
            AssertRecorded("a", plan, StoryFlowOwnedKind.Script, IdA, "scripts/x.json", a);
        }

        private static void PlanP8()
        {
            // Character da_hero0001 moved: its asset moves and its old record key leads to the new one.
            var hero = CharacterEntry(Hero, "characters/hero.sfc");
            var plan = PlanFor(NewRecord(hero), new PlanBuild().Character(Hero, "characters/heroes/hero.sfc"));

            AssertReconciles("a character moved", plan);
            AssertEqual(1, plan.Moves.Count, "one move");
            AssertMove("the hero", plan, hero, "characters/heroes/hero.sfc");
            AssertEqual(1, plan.CharacterAliases.Count, "one character alias");
            AssertEqual("characters/heroes/hero.sfc", AliasTo(plan.CharacterAliases, "characters/hero.sfc"),
                "the old key leads to the new key");
            AssertEqual(0, plan.ScriptAliases.Count, "no script aliases");
            AssertEqual(0, plan.Removals.Count, "nothing removed");
            AssertRecorded("the hero", plan, StoryFlowOwnedKind.Character, Hero, "characters/heroes/hero.sfc", hero);
        }

        private static void PlanP9()
        {
            // Data Asset da_blade0002 gone from data-assets.json; da_sword0001 stays.
            var sword = DataAssetEntry(Sword);
            var blade = DataAssetEntry(Blade);
            var plan = PlanFor(NewRecord(sword, blade), new PlanBuild().DataAsset(Sword));

            AssertReconciles("a Data Asset deleted", plan);
            if (AssertCount(1, plan.Removals, "one removal"))
                AssertEqual(Blade, plan.Removals[0].Identity, "the blade is removed");
            AssertEqual(0, plan.Moves.Count, "nothing moves");
            AssertEqual(0, plan.Vacate.Count, "nothing vacated");
            AssertEqual(1, plan.NewEntries.Count, "the record lists the sword alone");
            AssertRecorded("the sword", plan, StoryFlowOwnedKind.DataAsset, Sword, Sword, sword);
        }

        private static void PlanP10()
        {
            // A media file renamed, its content hash unique on both sides: its asset moves. A file whose content
            // changed at the same path is the same item: it stays, and the record takes its new hash.
            var old = MediaEntry("images/old.png", "hash-bg");
            var edited = MediaEntry("images/edited.png", "hash-before");
            var build = new PlanBuild().Media("images/new.png", "hash-bg").Media("images/edited.png", "hash-after");
            var plan = PlanFor(NewRecord(old, edited), build);

            AssertReconciles("a media file renamed", plan);
            AssertTrue(!plan.MediaHeld, "media are not held");
            AssertEqual(1, plan.Moves.Count, "one move");
            AssertMove("the image", plan, old, "images/new.png");
            AssertEqual(0, plan.Removals.Count, "nothing removed");
            AssertEqual(0, plan.ScriptAliases.Count, "media get no script aliases");
            AssertEqual(0, plan.CharacterAliases.Count, "media get no character aliases");
            AssertEqual(2, plan.NewEntries.Count, "the record lists each image once");
            AssertRecorded("the image", plan, StoryFlowOwnedKind.Media, "images/new.png", "images/new.png", old);
            AssertEqual("hash-bg", FindEntry(plan.NewEntries, "images/new.png")?.ContentHash,
                "the image keeps its content hash");
            AssertRecorded("the edited image", plan, StoryFlowOwnedKind.Media, "images/edited.png", "images/edited.png",
                edited);
            AssertEqual("hash-after", FindEntry(plan.NewEntries, "images/edited.png")?.ContentHash,
                "the edited image takes its new content hash");

            // A gone file's hash, unique on both sides, names a file another entry carries on by its path: bg.png took
            // old.png's content and old.png was deleted. Nothing is renamed onto bg.png, and old.png is removed.
            const string what = "a path already carried";
            var gone = MediaEntry("images/old.png", "hash-old");
            var background = MediaEntry("images/bg.png", "hash-bg");
            var taken = PlanFor(NewRecord(gone, background), new PlanBuild().Media("images/bg.png", "hash-old"));
            AssertEqual(0, taken.Moves.Count, what + ": nothing moves");
            if (AssertCount(1, taken.Removals, what + ": one removal"))
                AssertEqual(gone.Guid, taken.Removals[0].Guid, what + ": old.png is removed");
            AssertEqual(1, CountEntries(taken.NewEntries, "images/bg.png"), what + ": one entry for bg.png");
            AssertRecorded(what, taken, StoryFlowOwnedKind.Media, "images/bg.png", "images/bg.png", background);
        }

        private static void PlanP11()
        {
            // Two media files of the build share the gone file's hash: no move, the old one is removed.
            {
                const string what = "two build files share a hash";
                var build = new PlanBuild().Media("images/a.png", "hash-same").Media("images/b.png", "hash-same");
                var plan = PlanFor(NewRecord(MediaEntry("images/old.png", "hash-same")), build);

                AssertReconciles(what, plan);
                AssertEqual(0, plan.Moves.Count, what + ": nothing moves");
                if (AssertCount(1, plan.Removals, what + ": one removal"))
                    AssertEqual("images/old.png", plan.Removals[0].Identity, what + ": the old image is removed");
                AssertEqual(2, plan.NewEntries.Count, what + ": the record lists both new files");
                AssertRecorded("images/a.png", plan, StoryFlowOwnedKind.Media, "images/a.png", "images/a.png", null);
                AssertRecorded("images/b.png", plan, StoryFlowOwnedKind.Media, "images/b.png", "images/b.png", null);
            }

            // Two media entries of the record share the hash of the one new file: no move, both are removed.
            {
                const string what = "two record entries share a hash";
                var record = NewRecord(MediaEntry("images/one.png", "hash-twin"),
                    MediaEntry("images/two.png", "hash-twin"));
                var plan = PlanFor(record, new PlanBuild().Media("images/three.png", "hash-twin"));

                AssertReconciles(what, plan);
                AssertEqual(0, plan.Moves.Count, what + ": nothing moves");
                AssertEqual(2, plan.Removals.Count, what + ": both are removed");
                AssertEqual(1, plan.NewEntries.Count, what + ": the record lists the new file");
                AssertRecorded("images/three.png", plan, StoryFlowOwnedKind.Media, "images/three.png",
                    "images/three.png", null);
            }
        }

        private static void PlanP12()
        {
            // A data-only sync holds media; scripts, characters and Data Assets still reconcile.
            var a = ScriptEntry(IdA, "scripts/x.json");
            var keep = MediaEntry("images/keep.png", "hash-keep");
            var gone = MediaEntry("images/gone.png", "hash-gone");
            var record = NewRecord(a, CharacterEntry(Hero, "characters/hero.sfc"), DataAssetEntry(Sword), keep, gone);
            var build = new PlanBuild()
                .Script("act1/x.json", IdA).Media("images/keep.png", null).Media("images/renamed.png", null);
            build.Info.DataOnly = true;
            var plan = PlanFor(record, build);

            AssertReconciles("a data-only sync", plan);
            AssertTrue(plan.MediaHeld, "media are held");
            AssertEqual(1, plan.Moves.Count, "the script alone moves");
            AssertMove("a", plan, a, "act1/x.json");
            AssertEqual("act1/x.json", AliasTo(plan.ScriptAliases, "scripts/x.json"), "the script's alias");
            AssertEqual(2, plan.Removals.Count, "the character and the Data Asset are removed, no media");
            AssertTrue(Lists(plan.Removals, Hero), "the hero is removed");
            AssertTrue(Lists(plan.Removals, Sword), "the sword is removed");
            AssertEqual(3, plan.NewEntries.Count, "the record lists the script and both images");
            AssertRecorded("the image still listed", plan, StoryFlowOwnedKind.Media, "images/keep.png",
                "images/keep.png", keep);
            AssertRecorded("the image gone from the list, held", plan, StoryFlowOwnedKind.Media, "images/gone.png",
                "images/gone.png", gone);
            AssertEqual("hash-keep", FindEntry(plan.NewEntries, "images/keep.png")?.ContentHash,
                "an image with no file in the build keeps its hash");
            AssertTrue(!Lists(plan.NewEntries, "images/renamed.png"), "a media path with no file gets no entry");
        }

        private static void PlanP13()
        {
            // A full sync whose build lacks a media file it lists holds media: no rename, no removal, no move back.
            var old = MediaEntry("images/old.png", "hash-a");
            var gone = MediaEntry("images/gone.png", "hash-gone");
            var moved = MediaEntry("images/moved.png", "hash-moved");
            var build = new PlanBuild()
                .Media("images/a.png", "hash-a").Media("images/missing.png", null)
                .Media("images/moved.png", "hash-moved");
            var locations = new Dictionary<string, EntryLocation>();
            Place(locations, moved, EntryLocation.InsideElsewhere);
            var plan = PlanFor(NewRecord(old, gone, moved), build, locations);

            AssertReconciles("a media file missing", plan);
            AssertTrue(plan.MediaHeld, "media are held");
            AssertNothingDone("held media", plan);
            AssertEqual(4, plan.NewEntries.Count, "the record lists the three held entries and the file in the build");
            AssertRecorded("the image a rename would have moved", plan, StoryFlowOwnedKind.Media, "images/old.png",
                "images/old.png", old);
            AssertRecorded("the image a removal would have taken", plan, StoryFlowOwnedKind.Media, "images/gone.png",
                "images/gone.png", gone);
            AssertRecorded("the image moved by hand", plan, StoryFlowOwnedKind.Media, "images/moved.png",
                "images/moved.png", moved);
            AssertRecorded("the file in the build", plan, StoryFlowOwnedKind.Media, "images/a.png",
                "images/a.png", null);
            AssertTrue(!Lists(plan.NewEntries, "images/missing.png"), "the missing file gets no entry");
        }

        private static void PlanP14()
        {
            // Another project's build: the folder switches, the record forgets the old entries, nothing moves or goes.
            // A script both projects share by its path-derived id is forgotten too: its new entry is fresh.
            var record = NewRecord(ScriptEntry(IdA, "scripts/x.json"), ScriptEntry(IdC, "scripts/old.json"),
                CharacterEntry(Hero, "characters/hero.sfc"));
            record.SyncedProjectId = OtherProjectId;
            record.ScriptAliases.Add(Alias("scripts/older.json", "scripts/old.json"));
            record.CharacterAliases.Add(Alias("characters/old.sfc", "characters/hero.sfc"));
            var build = new PlanBuild()
                .Script("scripts/x.json", IdA).Script("scripts/y.json", IdB).Media("images/bg.png", "hash-bg");
            var plan = PlanCountingAsks(record, build, out int asked);

            AssertEqual(null, plan.Skip, "the build reconciles");
            AssertTrue(plan.SwitchedProject, "the folder switches projects");
            AssertNothingDone("a project switch", plan);
            AssertEqual(0, asked, "a switch never asks where the old project's assets are");
            AssertEqual(0, plan.ScriptAliases.Count, "the old project's script aliases are forgotten");
            AssertEqual(0, plan.CharacterAliases.Count, "the old project's character aliases are forgotten");
            AssertEqual(3, plan.NewEntries.Count, "the record lists the build's items alone");
            AssertRecorded("the shared script", plan, StoryFlowOwnedKind.Script, IdA, "scripts/x.json", null);
            AssertRecorded("b", plan, StoryFlowOwnedKind.Script, IdB, "scripts/y.json", null);
            AssertRecorded("the background", plan, StoryFlowOwnedKind.Media, "images/bg.png", "images/bg.png", null);
            AssertTrue(!Lists(plan.NewEntries, IdC), "the old project's script is forgotten");
            AssertTrue(!Lists(plan.NewEntries, Hero), "the old project's character is forgotten");
        }

        private static void PlanP15()
        {
            // A build older than the last one reconciled: skipped, though it moves a and deletes b.
            var record = NewRecord(ScriptEntry(IdA, "scripts/x.json"), ScriptEntry(IdB, "scripts/y.json"));
            record.ScriptAliases.Add(Alias("scripts/old.json", "scripts/x.json"));
            var build = new PlanBuild().Script("act1/x.json", IdA);
            build.Info.Modified = "2026-11-17T08:59:59.999Z";
            var plan = PlanCountingAsks(record, build, out int asked);

            AssertSkipped("an older build", plan, record, StoryFlowReconcileSkip.OlderBuild);
            AssertEqual("olderBuild", plan.Skip, "the reason is olderBuild");
            AssertEqual(0, asked, "a skip never asks where an asset is");
        }

        private static void PlanP16()
        {
            var record = NewRecord(ScriptEntry(IdA, "scripts/x.json"), MediaEntry("images/bg.png", "hash-bg"));

            // No projectId: the project has none, so nothing tells this build's project from another's.
            var noProjectId = new PlanBuild().Script("act1/x.json", IdA);
            noProjectId.Info.ProjectId = null;
            var withoutId = PlanFor(record, noProjectId);
            AssertSkipped("no project id", withoutId, record, StoryFlowReconcileSkip.NoManifest);
            AssertEqual("noManifest", withoutId.Skip, "no project id: the reason is noManifest");

            // No contents: a build from an older StoryFlow Editor lists nothing, so every item would read as deleted.
            var noContents = new PlanBuild();
            noContents.Info.HasContents = false;
            var withoutContents = PlanFor(record, noContents);
            AssertSkipped("no contents", withoutContents, record, StoryFlowReconcileSkip.NoManifest);
            AssertEqual("noManifest", withoutContents.Skip, "no contents: the reason is noManifest");
        }

        private static void PlanP17()
        {
            // An entry an earlier sync kept pending, still not in the build: a removal again. One whose item came back
            // is carried on, no longer pending.
            var a = Pending(ScriptEntry(IdA, "scripts/x.json"));
            var b = Pending(ScriptEntry(IdB, "scripts/y.json"));
            var plan = PlanFor(NewRecord(a, b), new PlanBuild().Script("scripts/y.json", IdB));

            AssertReconciles("pending entries", plan);
            if (AssertCount(1, plan.Removals, "one removal"))
                AssertEqual(IdA, plan.Removals[0].Identity, "the pending a is removed");
            AssertEqual(0, plan.Moves.Count, "nothing moves");
            AssertEqual(1, plan.NewEntries.Count, "the record lists b alone");
            AssertRecorded("b, back in the build", plan, StoryFlowOwnedKind.Script, IdB, "scripts/y.json", b);

            // A pending entry does not stand for the path it was kept at. e was deleted and kept pending, its asset
            // moved aside for d, which holds scripts/e.json now: the alias to scripts/e.json leads to d and stays, and
            // e is removed.
            var keptE = Pending(ScriptEntry(IdE, "scripts/e.json"));
            var kept = NewRecord(keptE, ScriptEntry(IdD, "scripts/e.json"));
            kept.ScriptAliases.Add(Alias("scripts/old.json", "scripts/e.json"));
            var aside = new Dictionary<string, EntryLocation>();
            Place(aside, keptE, EntryLocation.InsideElsewhere);
            var keptPlan = PlanFor(kept, new PlanBuild().Script("scripts/e.json", IdD), aside);
            AssertEqual("scripts/e.json", AliasTo(keptPlan.ScriptAliases, "scripts/old.json"),
                "a kept entry at d's path: the alias to d stays");
            AssertTrue(Lists(keptPlan.Removals, IdE), "a kept entry at d's path: e is removed");
        }

        private static void PlanP18()
        {
            // Assets moved out of the output folder by hand are released: dropped from the record and left alone,
            // whether or not their item is still in the build. The import makes a fresh asset for an item still there.
            var a = ScriptEntry(IdA, "scripts/x.json");
            var b = ScriptEntry(IdB, "scripts/y.json");
            var hero = CharacterEntry(Hero, "characters/hero.sfc");
            var locations = new Dictionary<string, EntryLocation>();
            Place(locations, a, EntryLocation.Outside);
            Place(locations, hero, EntryLocation.Outside);
            var build = new PlanBuild().Script("scripts/x.json", IdA).Script("scripts/y.json", IdB);
            var plan = PlanFor(NewRecord(a, hero, b), build, locations);

            AssertReconciles("assets moved out", plan);
            AssertEqual(2, plan.Releases.Count, "two releases");
            AssertTrue(Lists(plan.Releases, IdA), "a is released");
            AssertTrue(Lists(plan.Releases, Hero), "the hero is released, not removed");
            AssertEqual(0, plan.Removals.Count, "nothing removed");
            AssertEqual(0, plan.Moves.Count, "nothing moves");
            AssertEqual(0, plan.Vacate.Count, "nothing vacated");
            AssertEqual(2, plan.NewEntries.Count, "the record lists a and b");
            AssertRecorded("a, made fresh", plan, StoryFlowOwnedKind.Script, IdA, "scripts/x.json", null);
            AssertRecorded("b", plan, StoryFlowOwnedKind.Script, IdB, "scripts/y.json", b);
            AssertTrue(!Lists(plan.NewEntries, Hero), "the record drops the hero");
        }

        private static void PlanP19()
        {
            // Assets moved elsewhere inside the output folder by hand move back to their paths: no alias, since no path
            // changed.
            var a = ScriptEntry(IdA, "scripts/x.json");
            var background = MediaEntry("images/bg.png", "hash-bg");
            var sword = DataAssetEntry(Sword);
            var locations = new Dictionary<string, EntryLocation>();
            Place(locations, a, EntryLocation.InsideElsewhere);
            Place(locations, background, EntryLocation.InsideElsewhere);
            Place(locations, sword, EntryLocation.InsideElsewhere);
            var build = new PlanBuild()
                .Script("scripts/x.json", IdA).Media("images/bg.png", "hash-bg").DataAsset(Sword);
            var plan = PlanFor(NewRecord(a, background, sword), build, locations);

            AssertReconciles("assets moved inside", plan);
            AssertEqual(3, plan.Moves.Count, "three moves back");
            AssertMove("a", plan, a, "scripts/x.json");
            AssertMove("the background", plan, background, "images/bg.png");
            AssertMove("the sword", plan, sword, Sword);
            AssertEqual(0, plan.ScriptAliases.Count, "no script alias");
            AssertEqual(0, plan.Removals.Count, "nothing removed");
            AssertEqual(0, plan.Releases.Count, "nothing released");
            AssertRecorded("a", plan, StoryFlowOwnedKind.Script, IdA, "scripts/x.json", a);
            AssertRecorded("the background", plan, StoryFlowOwnedKind.Media, "images/bg.png", "images/bg.png",
                background);
            AssertRecorded("the sword", plan, StoryFlowOwnedKind.DataAsset, Sword, Sword, sword);
        }

        private static void PlanP20()
        {
            // An alias A to B, then the item at B moves to C: A to C and B to C. For a script and for a character.
            var record = NewRecord(ScriptEntry(IdA, "scripts/b.json"), CharacterEntry(Hero, "characters/b.sfc"));
            record.ScriptAliases.Add(Alias("scripts/a.json", "scripts/b.json"));
            record.CharacterAliases.Add(Alias("characters/a.sfc", "characters/b.sfc"));
            var build = new PlanBuild().Script("scripts/c.json", IdA).Character(Hero, "characters/c.sfc");
            var plan = PlanFor(record, build);

            AssertReconciles("a chain", plan);
            AssertEqual(2, plan.Moves.Count, "both items move");
            AssertEqual(2, plan.ScriptAliases.Count, "two script aliases");
            AssertEqual("scripts/c.json", AliasTo(plan.ScriptAliases, "scripts/a.json"),
                "scripts/a.json leads to scripts/c.json");
            AssertEqual("scripts/c.json", AliasTo(plan.ScriptAliases, "scripts/b.json"),
                "scripts/b.json leads to scripts/c.json");
            AssertEqual(2, plan.CharacterAliases.Count, "two character aliases");
            AssertEqual("characters/c.sfc", AliasTo(plan.CharacterAliases, "characters/a.sfc"),
                "characters/a.sfc leads to characters/c.sfc");
            AssertEqual("characters/c.sfc", AliasTo(plan.CharacterAliases, "characters/b.sfc"),
                "characters/b.sfc leads to characters/c.sfc");
        }

        private static void PlanP21()
        {
            // An alias A to B, and a new script appears at A: the alias goes, a lookup of A finds the new script.
            {
                var record = NewRecord(ScriptEntry(IdA, "scripts/b.json"));
                record.ScriptAliases.Add(Alias("scripts/a.json", "scripts/b.json"));
                var plan = PlanFor(record, new PlanBuild().Script("scripts/b.json", IdA).Script("scripts/a.json", IdC));

                AssertReconciles("a new script at an alias's path", plan);
                AssertNothingDone("a new script at an alias's path", plan);
                AssertEqual(0, plan.ScriptAliases.Count, "the alias from scripts/a.json goes");
                AssertRecorded("c", plan, StoryFlowOwnedKind.Script, IdC, "scripts/a.json", null);
            }

            // The same when a script moves there from elsewhere: its own old path gets the only alias.
            {
                var record = NewRecord(ScriptEntry(IdA, "scripts/b.json"), ScriptEntry(IdD, "scripts/d.json"));
                record.ScriptAliases.Add(Alias("scripts/a.json", "scripts/b.json"));
                var plan = PlanFor(record, new PlanBuild().Script("scripts/b.json", IdA).Script("scripts/a.json", IdD));

                AssertReconciles("a script moved to an alias's path", plan);
                AssertEqual(1, plan.ScriptAliases.Count, "a script moved to an alias's path: one alias");
                AssertEqual(null, AliasTo(plan.ScriptAliases, "scripts/a.json"),
                    "a script moved to an alias's path: the alias from scripts/a.json goes");
                AssertEqual("scripts/a.json", AliasTo(plan.ScriptAliases, "scripts/d.json"),
                    "a script moved to an alias's path: scripts/d.json leads to scripts/a.json");
            }
        }

        private static void PlanP22()
        {
            // Aliases whose target is removed go: the script at scripts/b.json is deleted, the character at
            // characters/b.sfc too, and the script at scripts/e.json is deleted while a new one takes its path, which
            // leads nowhere the alias meant.
            var record = NewRecord(ScriptEntry(IdA, "scripts/b.json"), ScriptEntry(IdE, "scripts/e.json"),
                CharacterEntry(Hero, "characters/b.sfc"));
            record.ScriptAliases.Add(Alias("scripts/a.json", "scripts/b.json"));
            record.ScriptAliases.Add(Alias("scripts/f.json", "scripts/e.json"));
            record.CharacterAliases.Add(Alias("characters/a.sfc", "characters/b.sfc"));
            var plan = PlanFor(record, new PlanBuild().Script("scripts/e.json", IdC));

            AssertReconciles("alias targets removed", plan);
            AssertEqual(2, plan.Removals.Count, "the script and the character are removed");
            AssertTrue(Lists(plan.Removals, IdA), "a is removed");
            AssertTrue(Lists(plan.Removals, Hero), "the hero is removed");
            if (AssertCount(1, plan.Vacate, "e makes way for c"))
                AssertEqual(IdE, plan.Vacate[0].Entry.Identity, "e is vacated");
            AssertEqual(0, plan.ScriptAliases.Count, "every script alias goes");
            AssertEqual(0, plan.CharacterAliases.Count, "the character alias goes");
        }

        private static void PlanP23()
        {
            // Assets deleted by hand: their entries are dropped and no removal is tried. An item still in the build
            // gets a fresh entry for the asset the import makes again.
            var a = ScriptEntry(IdA, "scripts/x.json");
            var hero = CharacterEntry(Hero, "characters/hero.sfc");
            var background = MediaEntry("images/bg.png", "hash-bg");
            var locations = new Dictionary<string, EntryLocation>();
            Place(locations, a, EntryLocation.Missing);
            Place(locations, hero, EntryLocation.Missing);
            Place(locations, background, EntryLocation.Missing);
            var build = new PlanBuild().Script("scripts/x.json", IdA);
            var plan = PlanFor(NewRecord(a, hero, background), build, locations);

            AssertReconciles("assets deleted by hand", plan);
            AssertNothingDone("assets deleted by hand", plan);
            AssertEqual(1, plan.NewEntries.Count, "the record lists a alone");
            AssertRecorded("a, made fresh", plan, StoryFlowOwnedKind.Script, IdA, "scripts/x.json", null);
            AssertTrue(!Lists(plan.NewEntries, Hero), "the hero's entry is dropped");
            AssertTrue(!Lists(plan.NewEntries, "images/bg.png"), "the background's entry is dropped");

            // A script deleted by hand that also moved in StoryFlow Editor: nothing to move, but its old path still
            // leads to it.
            var b = ScriptEntry(IdB, "scripts/y.json");
            var deleted = new Dictionary<string, EntryLocation>();
            Place(deleted, b, EntryLocation.Missing);
            var movedPlan = PlanFor(NewRecord(b), new PlanBuild().Script("act1/y.json", IdB), deleted);
            AssertNothingDone("deleted by hand and moved", movedPlan);
            AssertRecorded("deleted by hand and moved: b, made fresh", movedPlan, StoryFlowOwnedKind.Script, IdB,
                "act1/y.json", null);
            AssertEqual("act1/y.json", AliasTo(movedPlan.ScriptAliases, "scripts/y.json"),
                "deleted by hand and moved: scripts/y.json leads to act1/y.json");
        }

        private static void PlanKeptCopy()
        {
            // A kept copy: an asset the caller kept, pending, for an item another entry carries. Here a blocked move's
            // old asset: a's live asset is at act1/x.json, and its old asset stays at scripts/x.json.
            var live = ScriptEntry(IdA, "act1/x.json");
            var copy = Pending(WithGuid(ScriptEntry(IdA, "scripts/x.json"), "guid-a-old"));
            var build = new PlanBuild().Script("act1/x.json", IdA);

            // Listed after the live entry or before it, the copy is a removal: never moved, never made not pending,
            // never a second entry for a.
            var copyAfter = NewRecord(live, copy);
            var copyBefore = NewRecord(copy, live);
            var orders = new[] { ("the copy listed after", copyAfter), ("the copy listed before", copyBefore) };
            foreach (var (what, record) in orders)
            {
                var plan = PlanFor(record, build);
                AssertReconciles(what, plan);
                AssertEqual(0, plan.Moves.Count, what + ": nothing moves");
                AssertEqual(0, plan.Vacate.Count, what + ": nothing vacated");
                if (AssertCount(1, plan.Removals, what + ": one removal"))
                {
                    AssertTrue(plan.Removals[0].Pending && plan.Removals[0].Guid == copy.Guid,
                        what + ": the copy is removed, still pending");
                }
                AssertEqual(1, CountEntries(plan.NewEntries, IdA), what + ": one entry for a");
                AssertRecorded(what + ": a", plan, StoryFlowOwnedKind.Script, IdA, "act1/x.json", live);
            }

            // a moves back to scripts/x.json, where its copy sits: the copy is vacated, so a's move finds the path
            // clear.
            {
                const string what = "moving back over the copy";
                var plan = PlanFor(copyAfter, new PlanBuild().Script("scripts/x.json", IdA));
                AssertEqual(1, plan.Moves.Count, what + ": one move");
                AssertMove(what + ": a", plan, live, "scripts/x.json");
                if (AssertCount(1, plan.Vacate, what + ": one vacate"))
                {
                    AssertEqual(copy.Guid, plan.Vacate[0].Entry.Guid, what + ": the copy is vacated");
                    AssertEqual("scripts/x.json", plan.Vacate[0].For, what + ": from scripts/x.json");
                }
                AssertEqual(0, plan.Removals.Count, what + ": nothing removed");
                AssertEqual(1, CountEntries(plan.NewEntries, IdA), what + ": one entry for a");
                AssertRecorded(what + ": a", plan, StoryFlowOwnedKind.Script, IdA, "scripts/x.json", live);
            }

            // Every kind: the character's copy at a key the build no longer has is a removal, the media file's copy at
            // the path its own item takes is vacated, and the media copy stays as it is while media are held.
            {
                var heroLive = CharacterEntry(Hero, "characters/heroes/hero.sfc");
                var heroCopy = Pending(WithGuid(CharacterEntry(Hero, "characters/hero.sfc"), "guid-hero-old"));
                var imageLive = MediaEntry("images/bg.png", "hash-bg");
                var imageCopy = Pending(WithGuid(MediaEntry("images/bg.png", "hash-bg"), "guid-bg-old"));
                var record = NewRecord(heroLive, heroCopy, imageLive, imageCopy);
                const string what = "a character's and a media file's copies";

                var full = new PlanBuild()
                    .Character(Hero, "characters/heroes/hero.sfc").Media("images/bg.png", "hash-bg");
                var plan = PlanFor(record, full);
                AssertEqual(0, plan.Moves.Count, what + ": nothing moves");
                if (AssertCount(1, plan.Removals, what + ": one removal"))
                    AssertEqual(heroCopy.Guid, plan.Removals[0].Guid, what + ": the hero's copy is removed");
                if (AssertCount(1, plan.Vacate, what + ": one vacate"))
                {
                    AssertEqual(imageCopy.Guid, plan.Vacate[0].Entry.Guid, what + ": the image's copy is vacated");
                    AssertEqual("images/bg.png", plan.Vacate[0].For, what + ": from the image's path");
                }
                AssertEqual(1, CountEntries(plan.NewEntries, Hero), what + ": one entry for the hero");
                AssertEqual(1, CountEntries(plan.NewEntries, "images/bg.png"), what + ": one entry for the image");
                AssertRecorded(what + ": the hero", plan, StoryFlowOwnedKind.Character, Hero,
                    "characters/heroes/hero.sfc", heroLive);
                AssertRecorded(what + ": the image", plan, StoryFlowOwnedKind.Media, "images/bg.png", "images/bg.png",
                    imageLive);

                var dataOnly = new PlanBuild()
                    .Character(Hero, "characters/heroes/hero.sfc").Media("images/bg.png", null);
                dataOnly.Info.DataOnly = true;
                var held = PlanFor(record, dataOnly);
                if (AssertCount(1, held.Removals, "media held: the hero's copy alone is removed"))
                    AssertEqual(heroCopy.Guid, held.Removals[0].Guid, "media held: the removal is the hero's copy");
                AssertTrue(held.NewEntries.Exists(entry => entry.Pending && entry.Guid == imageCopy.Guid),
                    "media held: the image's copy stays as it is");
            }
        }

        private static void PlanRestoredKeptCopies()
        {
            // a's move from scripts/x.json to act1/x.json was blocked and its old asset kept; then a was deleted while
            // in use and kept too. Every entry for a is pending, the old asset's listed first.
            var old = Pending(WithGuid(ScriptEntry(IdA, "scripts/x.json"), "guid-a-old"));
            var last = Pending(ScriptEntry(IdA, "act1/x.json"));
            var record = NewRecord(old, last);

            // Restored at act1/x.json: the entry already at a's path carries it, with no move and no vacate, though it
            // is listed second. The other is a removal.
            {
                const string what = "restored at an entry's path";
                var plan = PlanFor(record, new PlanBuild().Script("act1/x.json", IdA));
                AssertReconciles(what, plan);
                AssertEqual(0, plan.Moves.Count, what + ": nothing moves");
                AssertEqual(0, plan.Vacate.Count, what + ": nothing vacated");
                if (AssertCount(1, plan.Removals, what + ": one removal"))
                    AssertEqual(old.Guid, plan.Removals[0].Guid, what + ": the old asset is removed");
                AssertEqual(1, CountEntries(plan.NewEntries, IdA), what + ": one entry for a");
                AssertRecorded(what + ": a", plan, StoryFlowOwnedKind.Script, IdA, "act1/x.json", last);
            }

            // Restored at a path neither entry has: the first in record order carries a there, and the other is a
            // removal.
            {
                const string what = "restored at a new path";
                var plan = PlanFor(record, new PlanBuild().Script("act2/x.json", IdA));
                AssertReconciles(what, plan);
                AssertEqual(1, plan.Moves.Count, what + ": one move");
                AssertMove(what + ": the first entry", plan, old, "act2/x.json");
                AssertEqual(0, plan.Vacate.Count, what + ": nothing vacated");
                if (AssertCount(1, plan.Removals, what + ": one removal"))
                    AssertEqual(last.Guid, plan.Removals[0].Guid, what + ": the other is removed");
                AssertEqual(1, CountEntries(plan.NewEntries, IdA), what + ": one entry for a");
                AssertRecorded(what + ": a", plan, StoryFlowOwnedKind.Script, IdA, "act2/x.json", old);
            }
        }

        private static void PlanCarrierInFolder()
        {
            // The entry that carries an item is chosen among those whose asset is still in the output folder.

            // The live image moved elsewhere in the folder by hand, its kept copy Inside at the image's path: the live
            // entry carries the image and moves back, and the copy is vacated so the move finds the path clear.
            {
                const string what = "the live image elsewhere";
                var imageLive = MediaEntry("images/bg.png", "hash-bg");
                var imageCopy = Pending(WithGuid(MediaEntry("images/bg.png", "hash-bg"), "guid-bg-old"));
                var locations = new Dictionary<string, EntryLocation>();
                Place(locations, imageLive, EntryLocation.InsideElsewhere);
                var plan = PlanFor(NewRecord(imageLive, imageCopy), new PlanBuild().Media("images/bg.png", "hash-bg"),
                    locations);

                AssertReconciles(what, plan);
                AssertEqual(1, plan.Moves.Count, what + ": one move");
                AssertMove(what + ": the live image", plan, imageLive, "images/bg.png");
                if (AssertCount(1, plan.Vacate, what + ": one vacate"))
                {
                    AssertEqual(imageCopy.Guid, plan.Vacate[0].Entry.Guid, what + ": the copy is vacated");
                    AssertEqual("images/bg.png", plan.Vacate[0].For, what + ": from the image's path");
                }
                AssertEqual(0, plan.Removals.Count, what + ": nothing removed");
                AssertEqual(1, CountEntries(plan.NewEntries, "images/bg.png"), what + ": one entry for the image");
                AssertRecorded(what + ": the image", plan, StoryFlowOwnedKind.Media, "images/bg.png", "images/bg.png",
                    imageLive);
            }

            // a's live asset at act1/x.json, and its old asset kept at scripts/x.json when its move was blocked.
            var live = ScriptEntry(IdA, "act1/x.json");
            var copy = Pending(WithGuid(ScriptEntry(IdA, "scripts/x.json"), "guid-a-old"));
            var record = NewRecord(live, copy);
            var atLivePath = new PlanBuild().Script("act1/x.json", IdA);

            // The live asset deleted by hand and a moved back to scripts/x.json: the copy, Inside at that path, carries
            // a with no move, instead of being vacated beside a fresh asset.
            {
                const string what = "the live asset deleted by hand";
                var locations = new Dictionary<string, EntryLocation>();
                Place(locations, live, EntryLocation.Missing);
                var plan = PlanFor(record, new PlanBuild().Script("scripts/x.json", IdA), locations);

                AssertReconciles(what, plan);
                AssertNothingDone(what, plan);
                AssertEqual(1, CountEntries(plan.NewEntries, IdA), what + ": one entry for a");
                AssertRecorded(what + ": a, on the copy", plan, StoryFlowOwnedKind.Script, IdA, "scripts/x.json", copy);
            }

            // The live asset moved out of the output folder by hand: it is released, and the copy carries a, moved to
            // a's path.
            {
                const string what = "the live asset moved out";
                var locations = new Dictionary<string, EntryLocation>();
                Place(locations, live, EntryLocation.Outside);
                var plan = PlanFor(record, atLivePath, locations);

                AssertReconciles(what, plan);
                if (AssertCount(1, plan.Releases, what + ": one release"))
                    AssertEqual(live.Guid, plan.Releases[0].Guid, what + ": the live asset is released");
                AssertEqual(1, plan.Moves.Count, what + ": one move");
                AssertMove(what + ": the copy", plan, copy, "act1/x.json");
                AssertEqual(0, plan.Vacate.Count, what + ": nothing vacated");
                AssertEqual(0, plan.Removals.Count, what + ": nothing removed");
                AssertEqual(1, CountEntries(plan.NewEntries, IdA), what + ": one entry for a");
                AssertRecorded(what + ": a, on the copy", plan, StoryFlowOwnedKind.Script, IdA, "act1/x.json", copy);
            }

            // No asset of a left in the folder: as before, each entry is released or dropped, and a gets a fresh entry.
            {
                const string what = "no asset left in the folder";
                var locations = new Dictionary<string, EntryLocation>();
                Place(locations, live, EntryLocation.Outside);
                Place(locations, copy, EntryLocation.Missing);
                var plan = PlanFor(record, atLivePath, locations);

                AssertReconciles(what, plan);
                AssertEqual(0, plan.Moves.Count, what + ": nothing moves");
                AssertEqual(0, plan.Vacate.Count, what + ": nothing vacated");
                AssertEqual(0, plan.Removals.Count, what + ": nothing removed");
                if (AssertCount(1, plan.Releases, what + ": one release"))
                    AssertEqual(live.Guid, plan.Releases[0].Guid, what + ": the live asset is released");
                AssertEqual(1, CountEntries(plan.NewEntries, IdA), what + ": one entry for a");
                AssertRecorded(what + ": a, made fresh", plan, StoryFlowOwnedKind.Script, IdA, "act1/x.json", null);
            }

            // Each entry's location is asked once, though the carrier and the plan both use it.
            PlanCountingAsks(record, atLivePath, out int asked);
            AssertEqual(record.OwnedEntries.Count, asked, "each entry's location is asked once");
        }

        private static void PlanSkipNoManifest()
        {
            var record = NewRecord(ScriptEntry(IdA, "scripts/x.json"));

            // Checked first: a build with no project id that every later check would refuse too.
            var everything = new PlanBuild().Script("../x.json", "not-an-id");
            everything.Info.ProjectId = null;
            everything.Info.Modified = "2026-01-01T00:00:00.000Z";
            AssertSkipped("every reason at once", PlanFor(record, everything), record,
                StoryFlowReconcileSkip.NoManifest);

            // A project id written empty is none.
            var emptyId = new PlanBuild().Script("scripts/x.json", IdA);
            emptyId.Info.ProjectId = "";
            AssertSkipped("an empty project id", PlanFor(record, emptyId), record, StoryFlowReconcileSkip.NoManifest);

            // A project id and a contents list are all it takes.
            var plan = PlanFor(record, new PlanBuild().Script("scripts/x.json", IdA));
            AssertReconciles("a project id and contents", plan);
            AssertRecorded("a", plan, StoryFlowOwnedKind.Script, IdA, "scripts/x.json", record.OwnedEntries[0]);
        }

        private static void PlanSkipInvalidIds()
        {
            // A script entry with a bad id would match no entry and read as a deleted script, so the whole build is
            // refused.
            var record = NewRecord(ScriptEntry(IdA, "scripts/x.json"), ScriptEntry(IdB, "scripts/y.json"));

            var badIds = new[]
            {
                ("no id", (string)null),
                ("an empty id", ""),
                ("an uppercase id", new string('B', 32)),
                ("a 31-character id", new string('b', 31)),
                ("a 33-character id", new string('b', 33)),
                ("an id with a letter past f", "g" + new string('b', 31)),
                ("a dashed id", "bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"),
            };
            foreach (var (what, id) in badIds)
            {
                var build = new PlanBuild().Script("scripts/x.json", IdA).Script("scripts/y.json", id);
                AssertSkipped(what, PlanFor(record, build), record, StoryFlowReconcileSkip.InvalidIds);
            }

            // Two scripts sharing one id.
            var shared = new PlanBuild().Script("scripts/x.json", IdA).Script("scripts/y.json", IdA);
            var sharedPlan = PlanFor(record, shared);
            AssertSkipped("two scripts sharing an id", sharedPlan, record, StoryFlowReconcileSkip.InvalidIds);
            AssertEqual("invalidIds", sharedPlan.Skip, "the reason is invalidIds");

            // Checked before the paths and the export time.
            var later = new PlanBuild().Script("../x.json", "not-an-id");
            later.Info.Modified = "2026-01-01T00:00:00.000Z";
            AssertSkipped("a bad id, a path outside and an older build", PlanFor(record, later), record,
                StoryFlowReconcileSkip.InvalidIds);

            // Valid, unique ids reconcile.
            var valid = new PlanBuild().Script("scripts/x.json", IdA).Script("scripts/y.json", IdB);
            AssertReconciles("valid ids", PlanFor(record, valid));
        }

        private static void PlanSkipPathOutsideBuild()
        {
            // A contents path outside the build is never read or hashed, so the whole build is refused.
            var record = NewRecord(ScriptEntry(IdA, "scripts/x.json"), MediaEntry("images/bg.png", "hash-bg"));

            var outside = new[]
            {
                ("a rooted script path", "/scripts/x.json", "images/bg.png"),
                ("a rooted script path with a backslash", @"\scripts\x.json", "images/bg.png"),
                ("a script path on a drive", "C:/scripts/x.json", "images/bg.png"),
                ("a script path on a share", @"\\server\share\x.json", "images/bg.png"),
                ("a script path climbing out", "../x.json", "images/bg.png"),
                ("a script path climbing out with a backslash", @"..\x.json", "images/bg.png"),
                ("a script path climbing out further down", "scripts/../../x.json", "images/bg.png"),
                ("a rooted media path", "scripts/x.json", "/images/bg.png"),
                ("a media path on a drive", "scripts/x.json", @"D:\images\bg.png"),
                ("a media path climbing out", "scripts/x.json", "../images/bg.png"),
                ("a media path climbing out further down", "scripts/x.json", "images/./../../bg.png"),
            };
            foreach (var (what, scriptPath, mediaPath) in outside)
            {
                var build = new PlanBuild().Script(scriptPath, IdA).Media(mediaPath, "hash-bg");
                var plan = PlanFor(record, build);
                AssertSkipped(what, plan, record, StoryFlowReconcileSkip.PathOutsideBuild);
                AssertEqual("pathOutsideBuild", plan.Skip, what + ": the reason is pathOutsideBuild");
            }

            // Checked before the export time.
            var older = new PlanBuild().Script("../x.json", IdA);
            older.Info.Modified = "2026-01-01T00:00:00.000Z";
            AssertSkipped("a path outside and an older build", PlanFor(record, older), record,
                StoryFlowReconcileSkip.PathOutsideBuild);

            // ".." that stays inside the build reconciles.
            var inside = new PlanBuild().Script("scripts/../x.json", IdA).Media("images/./more/../bg.png", "hash-bg");
            AssertReconciles("paths that stay inside", PlanFor(record, inside));
        }

        private static void PlanSkipOlderBuild()
        {
            var record = NewRecord(ScriptEntry(IdA, "scripts/x.json"));

            var times = new[]
            {
                ("a millisecond older", "2026-11-17T08:59:59.999Z", true),
                ("a year older", "2025-11-17T09:00:00.000Z", true),
                ("no export time", (string)null, true),
                ("an empty export time", "", true),
                ("the same export", LastExport, false),
                ("a millisecond newer", "2026-11-17T09:00:00.001Z", false),
            };
            foreach (var (what, modified, older) in times)
            {
                var build = new PlanBuild().Script("scripts/x.json", IdA);
                build.Info.Modified = modified;
                var plan = PlanFor(record, build);
                if (older) AssertSkipped(what, plan, record, StoryFlowReconcileSkip.OlderBuild);
                else AssertReconciles(what, plan);
            }

            // Checked before the project: an older build of another project switches nothing.
            var otherProject = new PlanBuild();
            otherProject.Info.ProjectId = OtherProjectId;
            otherProject.Info.Modified = "2026-01-01T00:00:00.000Z";
            AssertSkipped("an older build of another project", PlanFor(record, otherProject), record,
                StoryFlowReconcileSkip.OlderBuild);

            // A record never reconciled has no time to be older than.
            record.LastReconciledExport = "";
            var early = new PlanBuild().Script("scripts/x.json", IdA);
            early.Info.Modified = "2020-01-01T00:00:00.000Z";
            AssertReconciles("a record never reconciled", PlanFor(record, early));
        }

        private static void PlanIsPureAndDeterministic()
        {
            // What C# adds to the Unreal planner's tests, where the record is const and an entry a value. Planning
            // leaves the record as it was, and the plan shares nothing with it, so a caller that changes the plan, as
            // the act layer does when it keeps an asset, never changes the record.
            var hero = CharacterEntry(Hero, "characters/hero.sfc");
            var record = NewRecord(
                ScriptEntry(IdA, "scripts/x.json"),
                ScriptEntry(IdB, "scripts/y.json"),
                ScriptEntry(IdC, "scripts/z.json"),
                Pending(WithGuid(ScriptEntry(IdA, "scripts/w.json"), "guid-a-old")),
                hero,
                MediaEntry("images/old.png", "hash-bg"));
            record.ScriptAliases.Add(Alias("scripts/v.json", "scripts/x.json"));
            record.CharacterAliases.Add(Alias("characters/old.sfc", "characters/hero.sfc"));
            var build = new PlanBuild()
                .Script("act1/x.json", IdA).Script("scripts/z.json", IdD)
                .Character(Hero, "characters/hero.sfc")
                .Media("images/bg.png", "hash-bg");
            var locations = new Dictionary<string, EntryLocation>();
            Place(locations, hero, EntryLocation.Outside);
            string before = DescribeRecord(record);

            var plan = PlanFor(record, build, locations);
            AssertTrue(plan.Moves.Count == 2 && plan.Vacate.Count == 1 && plan.Removals.Count == 2 &&
                plan.Releases.Count == 1 && plan.ScriptAliases.Count == 3 && plan.CharacterAliases.Count == 1,
                "the plan moves, vacates, removes, releases and aliases");
            AssertEqual(before, DescribeRecord(record), "planning leaves the record as it was");
            ChangeEverything(plan);
            AssertEqual(before, DescribeRecord(record), "changing the plan leaves the record as it was");

            // A skipped plan gives back copies of the record's entries and aliases.
            var older = new PlanBuild().Script("act1/x.json", IdA);
            older.Info.Modified = "2026-01-01T00:00:00.000Z";
            var skipped = PlanFor(record, older);
            AssertEqual(StoryFlowReconcileSkip.OlderBuild, skipped.Skip, "the older build is skipped");
            ChangeEverything(skipped);
            AssertEqual(before, DescribeRecord(record), "changing a skipped plan leaves the record as it was");

            // The build's characters and Data Assets come from dictionaries: the same build read in another order plans
            // the same.
            var empty = ScriptableObject.CreateInstance<StoryFlowProjectAsset>();
            var forward = new PlanBuild()
                .Character("da_elder0002", "characters/elder.sfc").Character(Hero, "characters/hero.sfc")
                .DataAsset(Sword).DataAsset(Blade);
            var backward = new PlanBuild()
                .Character(Hero, "characters/hero.sfc").Character("da_elder0002", "characters/elder.sfc")
                .DataAsset(Blade).DataAsset(Sword);
            AssertEqual(Describe(PlanFor(empty, forward).NewEntries), Describe(PlanFor(empty, backward).NewEntries),
                "the same build read in another order gives the same record");
        }

        // ---- Planner helpers ----

        /// <summary>
        /// The GUID of the asset a sync made for an item: a carried entry keeps it, a fresh one has none.
        /// </summary>
        private static string GuidFor(string identity)
        {
            return "guid-" + identity;
        }

        private static StoryFlowOwnedEntry Owned(StoryFlowOwnedKind kind, string identity, string sourcePath,
            string contentHash = null)
        {
            return new StoryFlowOwnedEntry
            {
                Kind = kind,
                Identity = identity,
                SourcePath = sourcePath,
                Guid = GuidFor(identity),
                ContentHash = contentHash
            };
        }

        private static StoryFlowOwnedEntry ScriptEntry(string id, string path)
        {
            return Owned(StoryFlowOwnedKind.Script, id, path);
        }

        private static StoryFlowOwnedEntry CharacterEntry(string id, string key)
        {
            return Owned(StoryFlowOwnedKind.Character, id, key);
        }

        private static StoryFlowOwnedEntry DataAssetEntry(string id)
        {
            return Owned(StoryFlowOwnedKind.DataAsset, id, id);
        }

        private static StoryFlowOwnedEntry MediaEntry(string path, string hash)
        {
            return Owned(StoryFlowOwnedKind.Media, path, path, hash);
        }

        /// <summary>The entry, made pending.</summary>
        private static StoryFlowOwnedEntry Pending(StoryFlowOwnedEntry entry)
        {
            entry.Pending = true;
            return entry;
        }

        /// <summary>
        /// The entry, naming another asset than its item's usual one: a second asset of the same item.
        /// </summary>
        private static StoryFlowOwnedEntry WithGuid(StoryFlowOwnedEntry entry, string guid)
        {
            entry.Guid = guid;
            return entry;
        }

        private static StoryFlowProjectAsset.PathAlias Alias(string from, string to)
        {
            return new StoryFlowProjectAsset.PathAlias { From = from, To = to };
        }

        /// <summary>A record of the project ReconcileProjectId, last reconciled from LastExport.</summary>
        private static StoryFlowProjectAsset NewRecord(params StoryFlowOwnedEntry[] entries)
        {
            var record = ScriptableObject.CreateInstance<StoryFlowProjectAsset>();
            record.SyncedProjectId = ReconcileProjectId;
            record.LastReconciledExport = LastExport;
            record.OwnedEntries.AddRange(entries);
            return record;
        }

        /// <summary>
        /// A build of the project ReconcileProjectId exported at NextExport that lists its contents, with the content
        /// hash of each of its media files.
        /// </summary>
        private sealed class PlanBuild
        {
            public readonly StoryFlowBuildInfo Info = new StoryFlowBuildInfo
            {
                ProjectId = ReconcileProjectId,
                Modified = NextExport,
                HasContents = true
            };

            public readonly Dictionary<string, string> MediaHashes = new Dictionary<string, string>();

            public PlanBuild Script(string path, string id)
            {
                Info.Scripts.Add((path, id));
                return this;
            }

            public PlanBuild Character(string id, string key)
            {
                Info.CharacterIdToKey[id] = key;
                return this;
            }

            public PlanBuild DataAsset(string id)
            {
                Info.DataAssetIds.Add(id);
                return this;
            }

            /// <summary>
            /// A listed media path, with the hash of its file, or none when the file is not in the build.
            /// </summary>
            public PlanBuild Media(string path, string hash)
            {
                Info.Media.Add(path);
                if (hash != null) MediaHashes[path] = hash;
                return this;
            }
        }

        /// <summary>
        /// Says where an entry's asset is, by its GUID: an entry whose asset is not placed is Inside.
        /// </summary>
        private static void Place(Dictionary<string, EntryLocation> locations, StoryFlowOwnedEntry entry,
            EntryLocation location)
        {
            locations[entry.Guid] = location;
        }

        private static ReconcilePlan PlanFor(StoryFlowProjectAsset record, PlanBuild build,
            Dictionary<string, EntryLocation> locations = null)
        {
            locations = locations ?? new Dictionary<string, EntryLocation>();
            return StoryFlowReconcilePlanner.Plan(record, build.Info,
                entry => locations.TryGetValue(entry.Guid, out var location) ? location : EntryLocation.Inside,
                build.MediaHashes);
        }

        /// <summary>
        /// Plans with every asset Inside, counting how many times the planner asks where an asset is.
        /// </summary>
        private static ReconcilePlan PlanCountingAsks(StoryFlowProjectAsset record, PlanBuild build, out int asked)
        {
            int count = 0;
            var plan = StoryFlowReconcilePlanner.Plan(record, build.Info, entry =>
            {
                count++;
                return EntryLocation.Inside;
            }, build.MediaHashes);
            asked = count;
            return plan;
        }

        private static StoryFlowOwnedEntry FindEntry(List<StoryFlowOwnedEntry> entries, string identity)
        {
            return entries.Find(entry => entry.Identity == identity);
        }

        private static bool Lists(List<StoryFlowOwnedEntry> entries, string identity)
        {
            return FindEntry(entries, identity) != null;
        }

        private static int CountEntries(List<StoryFlowOwnedEntry> entries, string identity)
        {
            return entries.FindAll(entry => entry.Identity == identity).Count;
        }

        /// <summary>Where the alias from this path leads, or null when there is none.</summary>
        private static string AliasTo(List<StoryFlowProjectAsset.PathAlias> aliases, string from)
        {
            return aliases.Find(alias => alias.From == from)?.To;
        }

        /// <summary>Asserts the list holds this many items, and says whether it does.</summary>
        private static bool AssertCount<T>(int expected, List<T> list, string label)
        {
            AssertEqual(expected, list.Count, label);
            return list.Count == expected;
        }

        /// <summary>The build reconciles: no skip, no project switch.</summary>
        private static void AssertReconciles(string what, ReconcilePlan plan)
        {
            AssertEqual(null, plan.Skip, what + ": the build reconciles");
            AssertTrue(!plan.SwitchedProject, what + ": the project is the record's");
        }

        /// <summary>The plan moves, vacates, removes and releases nothing.</summary>
        private static void AssertNothingDone(string what, ReconcilePlan plan)
        {
            AssertEqual(0, plan.Moves.Count, what + ": nothing moves");
            AssertEqual(0, plan.Vacate.Count, what + ": nothing is vacated");
            AssertEqual(0, plan.Removals.Count, what + ": nothing is removed");
            AssertEqual(0, plan.Releases.Count, what + ": nothing is released");
        }

        /// <summary>The plan moves the entry with old's identity from old's path to the path to.</summary>
        private static void AssertMove(string what, ReconcilePlan plan, StoryFlowOwnedEntry old, string to)
        {
            int index = plan.Moves.FindIndex(move => move.Entry.Identity == old.Identity);
            AssertTrue(index >= 0, what + ": it moves");
            if (index < 0) return;
            var (entry, destination) = plan.Moves[index];
            AssertEqual(to, destination, what + ": it moves to its path now");
            AssertEqual(old.SourcePath, entry.SourcePath, what + ": the move names where it was");
            AssertEqual(old.Guid, entry.Guid, what + ": the move names its asset");
        }

        /// <summary>
        /// The new record lists the item at path, not pending: carried on with old's asset when old is given, else
        /// fresh, with no asset yet.
        /// </summary>
        private static void AssertRecorded(string what, ReconcilePlan plan, StoryFlowOwnedKind kind, string identity,
            string path, StoryFlowOwnedEntry old)
        {
            var entry = FindEntry(plan.NewEntries, identity);
            AssertTrue(entry != null, what + ": the new record lists it");
            if (entry == null) return;
            AssertEqual(kind, entry.Kind, what + ": its kind");
            AssertEqual(path, entry.SourcePath, what + ": its path");
            AssertTrue(!entry.Pending, what + ": not pending");
            if (old != null) AssertEqual(old.Guid, entry.Guid, what + ": it keeps its asset");
            else AssertTrue(string.IsNullOrEmpty(entry.Guid), what + ": a fresh entry, the import makes its asset");
        }

        /// <summary>
        /// A skipped plan: the reason, nothing planned, and the record's entries and aliases as they were.
        /// </summary>
        private static void AssertSkipped(string what, ReconcilePlan plan, StoryFlowProjectAsset record, string reason)
        {
            AssertEqual(reason, plan.Skip, what + ": the skip reason");
            AssertNothingDone(what, plan);
            AssertTrue(!plan.SwitchedProject, what + ": no project switch");
            AssertEqual(Describe(record.OwnedEntries), Describe(plan.NewEntries),
                what + ": the record keeps every entry as it was");
            AssertEqual(Describe(record.ScriptAliases), Describe(plan.ScriptAliases),
                what + ": the script aliases stay");
            AssertEqual(Describe(record.CharacterAliases), Describe(plan.CharacterAliases),
                what + ": the character aliases stay");
        }

        /// <summary>Changes every entry and alias the plan holds and empties its lists, as a caller may.</summary>
        private static void ChangeEverything(ReconcilePlan plan)
        {
            var entries = new List<StoryFlowOwnedEntry>(plan.NewEntries);
            entries.AddRange(plan.Removals);
            entries.AddRange(plan.Releases);
            entries.AddRange(plan.Moves.ConvertAll(move => move.Entry));
            entries.AddRange(plan.Vacate.ConvertAll(vacate => vacate.Entry));
            foreach (var entry in entries)
            {
                entry.SourcePath += "-changed";
                entry.Guid += "-changed";
                entry.Pending = !entry.Pending;
            }
            var aliases = new List<StoryFlowProjectAsset.PathAlias>(plan.ScriptAliases);
            aliases.AddRange(plan.CharacterAliases);
            foreach (var alias in aliases) alias.To += "-changed";
            plan.NewEntries.Clear();
            plan.ScriptAliases.Clear();
            plan.CharacterAliases.Clear();
        }

        private static readonly FieldInfo[] OwnedEntryFields = typeof(StoryFlowOwnedEntry).GetFields();

        /// <summary>Every field of every entry, in order: two lists described alike hold alike entries.</summary>
        private static string Describe(List<StoryFlowOwnedEntry> entries)
        {
            return string.Join("; ", entries.ConvertAll(entry =>
                string.Join("|", Array.ConvertAll(OwnedEntryFields, field => field.GetValue(entry)))));
        }

        private static string Describe(List<StoryFlowProjectAsset.PathAlias> aliases)
        {
            return string.Join("; ", aliases.ConvertAll(alias => alias.From + " -> " + alias.To));
        }

        private static string DescribeRecord(StoryFlowProjectAsset record)
        {
            return string.Join(" / ", record.SyncedProjectId, record.LastReconciledExport,
                Describe(record.OwnedEntries), Describe(record.ScriptAliases), Describe(record.CharacterAliases));
        }
    }
}
