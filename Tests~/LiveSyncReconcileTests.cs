using System;
using System.Collections.Generic;
using System.IO;
using StoryFlow.Data;
using StoryFlow.Editor;
using UnityEditor;
using UnityEngine;

namespace StoryFlow.Tests
{
    // Live Sync follows moves, renames and deletes. These cases cover what a reconcile starts from: what a build says
    // about itself (its project id, export time and contents list), the ownership record Project.asset keeps, and the
    // importer test bed's AssetDatabase, proven to move, remove and scan as Unity does before the reconcile relies on it.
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
    }
}
