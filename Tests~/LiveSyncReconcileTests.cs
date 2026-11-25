using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using StoryFlow.Data;
using StoryFlow.Editor;
using UnityEditor;
using UnityEngine;

namespace StoryFlow.Tests
{
    // Live Sync follows moves, renames and deletes. These cases cover what a reconcile starts from: what a build says
    // about itself (its project id, export time and contents list), the ownership record Project.asset keeps, and the
    // importer test bed's AssetDatabase, proven to move, remove and scan as Unity does before the reconcile relies on it.
    // Then the planner, which decides from the record and the build what a sync moves, removes and aliases, and the
    // import that carries the plan out.
    internal static partial class Program
    {
        private static void RunLiveSyncReconcileTests()
        {
            Run(nameof(BuildInfoReadsContents), BuildInfoReadsContents);
            Run(nameof(BuildInfoWithoutContentsIsOld), BuildInfoWithoutContentsIsOld);
            Run(nameof(BuildInfoThatCannotBeReadWholeThrows), BuildInfoThatCannotBeReadWholeThrows);
            Run(nameof(BuildInfoReadsSkippedSources), BuildInfoReadsSkippedSources);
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
            Run(nameof(PlanRotatedAliasNeverRevives), PlanRotatedAliasNeverRevives);
            Run(nameof(PlanSkipNoManifest), PlanSkipNoManifest);
            Run(nameof(PlanSkipInvalidIds), PlanSkipInvalidIds);
            Run(nameof(PlanSkipPathOutsideBuild), PlanSkipPathOutsideBuild);
            Run(nameof(PlanSkipOlderBuild), PlanSkipOlderBuild);
            Run(nameof(PlanIsPureAndDeterministic), PlanIsPureAndDeterministic);

            Run(nameof(SyncMovesTheScriptAndKeepsItsGuid), SyncMovesTheScriptAndKeepsItsGuid);
            Run(nameof(MovedScriptWritesItsNewPath), MovedScriptWritesItsNewPath);
            Run(nameof(DeleteUnusedGoesToTrashWithoutVcs), DeleteUnusedGoesToTrashWithoutVcs);
            Run(nameof(DeleteWithProviderGoesThroughProvider), DeleteWithProviderGoesThroughProvider);
            Run(nameof(UsedAssetIsKeptAndListed), UsedAssetIsKeptAndListed);
            Run(nameof(ReadOnlyWithoutProviderIsKeptNotForced), ReadOnlyWithoutProviderIsKeptNotForced);
            Run(nameof(RefusedMoveAndRemovalAreKept), RefusedMoveAndRemovalAreKept);
            Run(nameof(RemovalsWaitWhilePlaying), RemovalsWaitWhilePlaying);
            Run(nameof(NestedImportNeverReconciles), NestedImportNeverReconciles);
            Run(nameof(ProjectSwitchForgetsAndRemovesNothing), ProjectSwitchForgetsAndRemovesNothing);
            Run(nameof(OlderBuildRemovesNothing), OlderBuildRemovesNothing);
            Run(nameof(DataOnlyHoldsMedia), DataOnlyHoldsMedia);
            Run(nameof(MissingMediaFileHoldsMediaAndIsNamed), MissingMediaFileHoldsMediaAndIsNamed);
            Run(nameof(TornBuildRemovesNothing), TornBuildRemovesNothing);
            Run(nameof(BuildMissingASidecarReconcilesNothing), BuildMissingASidecarReconcilesNothing);
            Run(nameof(SkippedSourcesReconcileNothing), SkippedSourcesReconcileNothing);
            Run(nameof(UnreadableBuildInfoStopsOnlyTheReconcile), UnreadableBuildInfoStopsOnlyTheReconcile);
            Run(nameof(ScriptNamedLikeASidecarInAFolderSyncs), ScriptNamedLikeASidecarInAFolderSyncs);
            Run(nameof(OutsidePathSaysToExportAgain), OutsidePathSaysToExportAgain);
            Run(nameof(BlockedMoveFallsBackToCreate), BlockedMoveFallsBackToCreate);
            Run(nameof(OldEditorBuildLogsOnce), OldEditorBuildLogsOnce);
            Run(nameof(SwapGoesThroughATemporaryName), SwapGoesThroughATemporaryName);
            Run(nameof(CaseOnlyMoveGoesThroughATemporaryName), CaseOnlyMoveGoesThroughATemporaryName);
            Run(nameof(TwoMovesToOnePathBlockTheSecond), TwoMovesToOnePathBlockTheSecond);
            Run(nameof(CharacterAndMediaMovesKeepTheirGuids), CharacterAndMediaMovesKeepTheirGuids);
            Run(nameof(PathReusedMovesTheOldAssetAside), PathReusedMovesTheOldAssetAside);
            Run(nameof(PathReusedUnmovableRefusesTheItem), PathReusedUnmovableRefusesTheItem);
            Run(nameof(HandMovedAssetOnANewItemsPathIsMovedAside), HandMovedAssetOnANewItemsPathIsMovedAside);
            Run(nameof(UnchangedReconcilingSyncWritesNothing), UnchangedReconcilingSyncWritesNothing);
            Run(nameof(MovedOutOfTheFolderIsReleased), MovedOutOfTheFolderIsReleased);
            Run(nameof(CurrentSourceKeepsItsAsset), CurrentSourceKeepsItsAsset);
            Run(nameof(RemovedScriptTakesItsMediumAlong), RemovedScriptTakesItsMediumAlong);
            Run(nameof(HandMovedMediumOnANewMediumsPathIsMovedAside), HandMovedMediumOnANewMediumsPathIsMovedAside);
            Run(nameof(ScanWaitsForAnImportThatCanRemove), ScanWaitsForAnImportThatCanRemove);
            Run(nameof(KeptAssetIsAskedOfItsUsersOnly), KeptAssetIsAskedOfItsUsersOnly);
            Run(nameof(RememberedUserLettingGoScansForTheRest), RememberedUserLettingGoScansForTheRest);
            Run(nameof(EmptiedFoldersArePruned), EmptiedFoldersArePruned);
            Run(nameof(TrailingSlashNamesTheSameOutputFolder), TrailingSlashNamesTheSameOutputFolder);

            Run(nameof(RemovedScriptRefusesToStart), RemovedScriptRefusesToStart);
            Run(nameof(EveryKeptDeletedScriptIsMarked), EveryKeptDeletedScriptIsMarked);
            Run(nameof(KeptCopyOfAMovedScriptNamesWhereItIs), KeptCopyOfAMovedScriptNamesWhereItIs);
            Run(nameof(DeletedScriptKeptWhilePlayingIsMarked), DeletedScriptKeptWhilePlayingIsMarked);
            Run(nameof(DeletedScriptKeptBeforeTheImportIsMarked), DeletedScriptKeptBeforeTheImportIsMarked);
            Run(nameof(KeptMarkSurvivesARefusedRewrite), KeptMarkSurvivesARefusedRewrite);
            Run(nameof(RestoredScriptClearsMark), RestoredScriptClearsMark);
            Run(nameof(MissingScriptLogsInsteadOfStartup), MissingScriptLogsInsteadOfStartup);
            Run(nameof(MissingScriptIsReportedAtBuildTime), MissingScriptIsReportedAtBuildTime);
            Run(nameof(OldPathStartsMovedScript), OldPathStartsMovedScript);
            Run(nameof(RotatedAliasNeverRevives), RotatedAliasNeverRevives);
            Run(nameof(ScriptEventsNameTheCurrentPath), ScriptEventsNameTheCurrentPath);
            Run(nameof(RealScriptWinsOverAnAlias), RealScriptWinsOverAnAlias);
            Run(nameof(OldCharacterPathFindsMovedCharacter), OldCharacterPathFindsMovedCharacter);
            Run(nameof(RealCharacterWinsOverAnAlias), RealCharacterWinsOverAnAlias);
            Run(nameof(LookupsByPathAllocateNothingOnAHit), LookupsByPathAllocateNothingOnAHit);
            Run(nameof(SaveWithOldCharacterKeyLoads), SaveWithOldCharacterKeyLoads);
            Run(nameof(SaveWithOldAndNewKeyLoadsTheNewOne), SaveWithOldAndNewKeyLoadsTheNewOne);
            Run(nameof(SavedKeysMovingToOneCharacterStayPut), SavedKeysMovingToOneCharacterStayPut);

            Run(nameof(FindsLeftoversByTypeAndRecord), FindsLeftoversByTypeAndRecord);
            Run(nameof(SkipsAnotherProjectsSubtree), SkipsAnotherProjectsSubtree);
            Run(nameof(FindsLeftoversInTheOldLayout), FindsLeftoversInTheOldLayout);
            Run(nameof(PairsByNodeIds), PairsByNodeIds);
            Run(nameof(PairsCharactersByTheirId), PairsCharactersByTheirId);
            Run(nameof(TakesOverOldGuidWhenCurrentIsUnused), TakesOverOldGuidWhenCurrentIsUnused);
            Run(nameof(TakesOverACharacterToo), TakesOverACharacterToo);
            Run(nameof(TakeOverWaitsForAWritableProjectAsset), TakeOverWaitsForAWritableProjectAsset);
            Run(nameof(TakeOverKeepsThePairWhenTheProjectAssetFailsToSave),
                TakeOverKeepsThePairWhenTheProjectAssetFailsToSave);
            Run(nameof(TakeOverPutsEverythingBackWhenTheContentFailsToSave),
                TakeOverPutsEverythingBackWhenTheContentFailsToSave);
            Run(nameof(TakeOverReportsAPairItCouldNotMoveBack), TakeOverReportsAPairItCouldNotMoveBack);
            Run(nameof(TakeOverReportsAnOlderCopyItCouldNotMoveBack), TakeOverReportsAnOlderCopyItCouldNotMoveBack);
            Run(nameof(LiveSyncNamesTheCommandAfterAFailure), LiveSyncNamesTheCommandAfterAFailure);
            Run(nameof(LiveSyncSuccessLineHasNoDash), LiveSyncSuccessLineHasNoDash);
            Run(nameof(ReadOnlyMediumIsRefusedInPlainWords), ReadOnlyMediumIsRefusedInPlainWords);
            Run(nameof(UserFacingTextHasNoEmDash), UserFacingTextHasNoEmDash);
            Run(nameof(MarksKeptLeftoverRemoved), MarksKeptLeftoverRemoved);
            Run(nameof(SyncCountsLeftoversAndNamesTheCommand), SyncCountsLeftoversAndNamesTheCommand);
            Run(nameof(IgnoresWhatASwitchForgot), IgnoresWhatASwitchForgot);
            Run(nameof(UntickedLeftoverStaysAndIsNoLongerCounted), UntickedLeftoverStaysAndIsNoLongerCounted);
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
                // Every export that lists its contents writes both sidecars before project.json: a build without one
                // is damaged, and read as it is it would take every character or Data Asset for deleted
                ("character-index.json is missing", "character-index.json", smallProject, null, EmptyDataAssets),
                ("data-assets.json is missing", "data-assets.json", smallProject, EmptyCharacterIndex, null),
                ("skippedSources is not a list", "project.json",
                    smallProject.Replace("'contents'", "'skippedSources':'characters/hero.sfc','contents'"),
                    EmptyCharacterIndex, EmptyDataAssets),
                ("a skipped source is not a path", "project.json",
                    smallProject.Replace("'contents'", "'skippedSources':[{}],'contents'"),
                    EmptyCharacterIndex, EmptyDataAssets),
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

        private static void BuildInfoReadsSkippedSources()
        {
            string Project(string skipped) => "{'projectId':'" + ReconcileProjectId + "'," + skipped +
                "'contents':{'scripts':[{'path':'scripts/main.json','id':'fedcba9876543210fedcba9876543210'}]," +
                "'media':[]}}";
            // The export writes the key only when it skipped a source it could not read
            AssertEqual(0, ReadBuild(Project(""), EmptyCharacterIndex, EmptyDataAssets).SkippedSources.Count,
                "a build without the key skipped nothing");
            AssertEqual(0, ReadBuild(Project("'skippedSources':[],"), EmptyCharacterIndex, EmptyDataAssets)
                .SkippedSources.Count, "nor does one whose list is empty");
            AssertEqual(0, ReadBuild(Project("'skippedSources':null,"), EmptyCharacterIndex, EmptyDataAssets)
                .SkippedSources.Count, "nor one whose key holds nothing");
            var info = ReadBuild(Project("'skippedSources':['global-variables.json','characters/hero.sfc'],"),
                EmptyCharacterIndex, EmptyDataAssets);
            AssertEqual("global-variables.json|characters/hero.sfc", string.Join("|", info.SkippedSources),
                "each source the export skipped, in its order and as written");
            AssertTrue(!ReadBuild(OlderBuild).HasContents && ReadBuild(OlderBuild).SkippedSources.Count == 0,
                "a build from an older StoryFlow Editor has none");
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

            // The next sync of the same build moves nothing, and the swap's aliases go: each leads from a path the other
            // script held in the previous sync, so it was never used, and it would come back to life once that script
            // is deleted.
            var again = PlanFor(Following(plan), build);
            AssertNothingDone("the same build again", again);
            AssertEqual(0, again.ScriptAliases.Count, "the same build again drops the swap's aliases");
        }

        private static void PlanRotatedAliasNeverRevives()
        {
            // One sync renames intro to intro_old and intro_new to intro, a script and a character alike. It keeps both
            // aliases, intro's inert while the new intro holds the path.
            var oldIntro = ScriptEntry(IdA, "scripts/intro.json");
            var newIntro = ScriptEntry(IdB, "scripts/intro_new.json");
            var oldHero = CharacterEntry(CharacterA, "characters/hero.sfc");
            var newHero = CharacterEntry(CharacterB, "characters/hero_new.sfc");
            var rotation = new PlanBuild().Script("scripts/intro_old.json", IdA).Script("scripts/intro.json", IdB)
                .Character(CharacterA, "characters/hero_old.sfc").Character(CharacterB, "characters/hero.sfc");
            var rotated = PlanFor(NewRecord(oldIntro, newIntro, oldHero, newHero), rotation);
            AssertEqual("scripts/intro_old.json", AliasTo(rotated.ScriptAliases, "scripts/intro.json"),
                "the rotation keeps intro's alias");
            AssertEqual("scripts/intro.json", AliasTo(rotated.ScriptAliases, "scripts/intro_new.json"),
                "and intro_new's");
            AssertEqual("characters/hero_old.sfc", AliasTo(rotated.CharacterAliases, "characters/hero.sfc"),
                "the same for the characters");
            AssertEqual("characters/hero.sfc", AliasTo(rotated.CharacterAliases, "characters/hero_new.sfc"),
                "both of them");

            // The next sync deletes what is now at intro: its path finds nothing, as a deleted script's does
            var deleted = PlanFor(Following(rotated), new PlanBuild().Script("scripts/intro_old.json", IdA)
                .Character(CharacterA, "characters/hero_old.sfc"));
            AssertEqual(0, deleted.ScriptAliases.Count,
                "intro's alias does not come back to life, and intro_new's goes with its script: " +
                Describe(deleted.ScriptAliases));
            AssertEqual(0, deleted.CharacterAliases.Count,
                "nor does the character's: " + Describe(deleted.CharacterAliases));

            // Without the delete, an alias carried from a path another item held goes, and the other one stays
            var unchanged = PlanFor(Following(rotated), rotation);
            AssertEqual(null, AliasTo(unchanged.ScriptAliases, "scripts/intro.json"),
                "the next sync drops intro's alias, carried from a path the new intro held");
            AssertEqual("scripts/intro.json", AliasTo(unchanged.ScriptAliases, "scripts/intro_new.json"),
                "and keeps intro_new's, from a path nothing held");
            AssertEqual(null, AliasTo(unchanged.CharacterAliases, "characters/hero.sfc"),
                "the same for the characters: the alias from the old hero's path goes");
            AssertEqual("characters/hero.sfc", AliasTo(unchanged.CharacterAliases, "characters/hero_new.sfc"),
                "and the other stays");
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

        /// <summary>The record a sync acting on plan leaves, which the next sync plans from.</summary>
        private static StoryFlowProjectAsset Following(ReconcilePlan plan)
        {
            var record = NewRecord();
            record.OwnedEntries = plan.NewEntries;
            record.ScriptAliases = plan.ScriptAliases;
            record.CharacterAliases = plan.CharacterAliases;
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

        // ---- The import that carries the plan out ----
        //
        // StoryFlowReconcile, which the outermost ImportProject runs: moves before the import, removals after it, the
        // record and the report. Each test syncs a project into Assets/StoryFlow more than once from builds written as
        // StoryFlow Editor exports them, against the test bed's AssetDatabase, whose moves keep an asset's GUID as its
        // .meta does. ReconcileUnityTests.cs checks the same moves, references and refusals in the real editor.

        private const string SyncOutput = "Assets/StoryFlow";
        private const string SyncProjectAsset = SyncOutput + "/Project.asset";
        private const string UserScene = "Assets/Scenes/Level.unity";
        private const string Villain = "da_villain0002";

        private static void SyncMovesTheScriptAndKeepsItsGuid()
        {
            using (var sync = new SyncFixture())
            {
                sync.Sync(new SyncBuild { Modified = LastExport }.Script("scripts/intro.json", IdA)
                    .Script("scripts/main.json", IdB));
                string from = SyncOutput + "/scripts/intro.asset";
                string to = SyncOutput + "/act1/intro.asset";
                var script = AssetDatabase.LoadAssetAtPath<StoryFlowScriptAsset>(from);
                string guid = AssetDatabase.AssetPathToGUID(from);
                sync.UserSceneUses(from);

                var project = sync.Sync(new SyncBuild().Script("act1/intro.json", IdA).Script("scripts/main.json", IdB),
                    out var report);

                AssertTrue(EditorStubs.HasCall("MoveAsset:" + from + "->" + to), "the asset moves before the import");
                AssertEqual(to, AssetDatabase.GUIDToAssetPath(guid), "its GUID moves with it");
                AssertTrue(ReferenceEquals(script, AssetDatabase.LoadAssetAtPath<StoryFlowScriptAsset>(to)),
                    "the same asset is at the new path");
                AssertEqual(0, EditorStubs.CountCalls("CreateAsset:" + to), "the import makes no new one");
                AssertEqual("act1/intro.json", script.ScriptPath, "the import updates it in place");
                AssertTrue(ReferenceEquals(script, project.GetScriptByPath("act1/intro.json")),
                    "the project finds it at its new path");
                AssertEqual(to, string.Join("|", AssetDatabase.GetDependencies(UserScene, false)),
                    "the user's scene still holds it");

                AssertEqual("Moved " + from + " to " + to + ".", string.Join("|", report.Moved), "the report says so");
                AssertEqual(0, report.Removed.Count + report.Kept.Count + report.Released.Count,
                    "nothing else is reported");
                AssertEqual(null, report.NotReconciledReason, "the sync reconciled");
                AssertTrue(report.Summarize().Contains("1 moved"),
                    "the summary counts the move: " + report.Summarize());

                var entry = FindEntry(project.OwnedEntries, IdA);
                AssertTrue(entry != null && entry.SourcePath == "act1/intro.json" && entry.Guid == guid &&
                    !entry.Pending,
                    "the record follows the script to its new path, with its asset");
                AssertEqual(1, project.RecordVersion, "the record is written");
                AssertEqual(ReconcileProjectId, project.SyncedProjectId, "for the build's project");
                AssertEqual(NextExport, project.LastReconciledExport, "as of the build's export");
                AssertEqual("act1/intro.json", AliasTo(project.ScriptAliases, "scripts/intro.json"),
                    "the old path leads to the new one");
                AssertTrue(report.Aliased.Count == 1 && report.Aliased[0].Contains("scripts/intro.json"),
                    "and the report says so: " + string.Join("|", report.Aliased));
                AssertTrue(sync.Logs.Contains("[StoryFlow] Moved " + from + " to " + to + "."),
                    "the console gets the line");
            }
        }

        // A moved script keeps its JSON, so its new path is all that tells its asset from what the last sync wrote. The
        // runtime names the script by that path, so the sync writes it into the asset's file: held in memory only, it
        // would be the old path again after an editor restart.
        private static void MovedScriptWritesItsNewPath()
        {
            using (var sync = new SyncFixture())
            {
                sync.Sync(new SyncBuild { Modified = LastExport }.Script("scripts/intro.json", IdA)
                    .Script("scripts/main.json", IdB));
                var written = new List<string>();
                EditorStubs.OnAssetWritten = (path, asset) =>
                {
                    if (asset is StoryFlowScriptAsset script) written.Add(path + " holds " + script.ScriptPath);
                };
                var build = new SyncBuild().Script("act1/intro.json", IdA).Script("scripts/main.json", IdB);

                sync.Sync(build);

                AssertEqual(SyncOutput + "/act1/intro.asset holds act1/intro.json", string.Join("|", written),
                    "the moved script's asset is written once, with its new path, and the script that stayed is not");

                written.Clear();
                EditorStubs.Calls.Clear();
                sync.Sync(build);
                AssertEqual("", string.Join("|", written), "the same build again writes no script");
                AssertEqual(0, EditorStubs.CountCalls("SaveAssetIfDirty:"), "nor any other asset");

                // A move whose write version control refuses: the path stays in memory only, so the next sync writes it
                string act2 = SyncOutput + "/act2/intro.asset";
                EditorStubs.VersionControlActive = true;
                EditorStubs.CheckoutDenied.Add(act2);
                build = new SyncBuild().Script("act2/intro.json", IdA).Script("scripts/main.json", IdB);
                sync.Sync(build, out var report);
                AssertEqual("", string.Join("|", written), "the refused write writes nothing");
                AssertTrue(report.Failures.Count == 1 && report.Failures[0].Path == act2,
                    "and the report names it: " + string.Join("|", report.Failures));
                EditorStubs.CheckoutDenied.Clear();
                sync.Sync(build);
                AssertEqual(act2 + " holds act2/intro.json", string.Join("|", written),
                    "the next sync writes the path the refused write left in memory");
            }
        }

        private static void DeleteUnusedGoesToTrashWithoutVcs()
        {
            using (var sync = new SyncFixture())
            {
                sync.Sync(new SyncBuild { Modified = LastExport }.Script("scripts/main.json", IdA)
                    .Script("scripts/side.json", IdB).DataAsset(Sword).DataAsset(Blade));
                string side = SyncOutput + "/scripts/side.asset";
                string blade = SyncOutput + "/DataAssets/" + Blade + ".asset";
                string guid = AssetDatabase.AssetPathToGUID(side);

                var project = sync.Sync(new SyncBuild().Script("scripts/main.json", IdA).DataAsset(Sword),
                    out var report);

                AssertTrue(!File.Exists(blade) && EditorStubs.HasCall("MoveAssetToTrash:" + blade),
                    "a deleted Data Asset's asset goes to the trash too");
                AssertTrue(!Lists(project.OwnedEntries, Blade) && Lists(project.OwnedEntries, Sword),
                    "the record forgets it and keeps the other");
                AssertTrue(EditorStubs.HasCall("MoveAssetToTrash:" + side), "an unused asset goes to the trash");
                AssertTrue(!EditorStubs.HasCall("DeleteAsset:" + side),
                    "never deleted outright without version control");
                int start = EditorStubs.Calls.LastIndexOf("StartAssetEditing");
                int trash = EditorStubs.Calls.IndexOf("MoveAssetToTrash:" + side);
                int stop = EditorStubs.Calls.LastIndexOf("StopAssetEditing");
                AssertTrue(start >= 0 && start < trash && trash < stop, "inside one asset editing scope");
                AssertEqual(0, EditorStubs.AssetEditingDepth, "which is closed again");
                AssertEqual("", AssetDatabase.GUIDToAssetPath(guid), "the asset is gone, its GUID with it");
                AssertTrue(!File.Exists(side), "and its file");
                AssertEqual("Removed " + side + ": it was deleted in StoryFlow Editor.|Removed " + blade + ": it was " +
                    "deleted in StoryFlow Editor.", string.Join("|", report.Removed),
                    "the report says so, scripts first");
                AssertTrue(report.Summarize().Contains("2 removed"), "the summary counts them: " + report.Summarize());
                AssertTrue(!Lists(project.OwnedEntries, IdB), "the record forgets it");
                AssertTrue(Lists(project.OwnedEntries, IdA), "and keeps the script still in the build");
            }
        }

        private static void DeleteWithProviderGoesThroughProvider()
        {
            using (var sync = new SyncFixture())
            {
                EditorStubs.VersionControlActive = true;
                sync.Sync(new SyncBuild { Modified = LastExport }.Script("scripts/main.json", IdA)
                    .Script("scripts/side.json", IdB));
                string side = SyncOutput + "/scripts/side.asset";
                EditorStubs.Calls.Clear();

                var project = sync.Sync(new SyncBuild().Script("scripts/main.json", IdA), out var report);

                AssertTrue(EditorStubs.HasCall("DeleteAsset:" + side), "with version control the asset is deleted");
                AssertTrue(EditorStubs.HasCall("Provider.Delete:" + side), "which Unity routes through the provider");
                AssertTrue(!EditorStubs.HasCall("MoveAssetToTrash:" + side), "the trash would bypass it");
                AssertTrue(!File.Exists(side), "the asset is gone");
                AssertEqual(1, report.Removed.Count, "the report says so");
                AssertTrue(!Lists(project.OwnedEntries, IdB), "the record forgets it");
                AssertTrue(EditorStubs.HasCall("MakeEditable:" + SyncProjectAsset),
                    "the record is written through the import's checkout");
            }
        }

        private static void UsedAssetIsKeptAndListed()
        {
            using (var sync = new SyncFixture())
            {
                sync.Sync(new SyncBuild { Modified = LastExport }.Script("scripts/main.json", IdA)
                    .Script("scripts/side.json", IdB));
                string side = SyncOutput + "/scripts/side.asset";
                string guid = AssetDatabase.AssetPathToGUID(side);
                sync.UserSceneUses(side);

                var deleted = new SyncBuild().Script("scripts/main.json", IdA);
                var project = sync.Sync(deleted, out var report);

                AssertEqual(side, AssetDatabase.GUIDToAssetPath(guid), "a used asset stays");
                AssertTrue(!EditorStubs.HasCall("MoveAssetToTrash:" + side) &&
                    !EditorStubs.HasCall("DeleteAsset:" + side),
                    "nothing tries to remove it");
                string kept = "Kept " + side + ": it was deleted in StoryFlow Editor, but " + UserScene +
                    " still uses it.";
                AssertEqual(kept, string.Join("|", report.Kept), "listed with what uses it");
                AssertTrue(sync.Warnings.Contains("[StoryFlow] " + kept), "as a console warning");
                AssertTrue(report.Summarize().Contains("1 kept"), "the summary counts it: " + report.Summarize());
                AssertTrue(report.ReconcileLines().Contains(kept), "the windows' lines list it");
                var entry = FindEntry(project.OwnedEntries, IdB);
                AssertTrue(entry != null && entry.Pending && entry.Guid == guid &&
                    entry.SourcePath == "scripts/side.json",
                    "the record keeps it pending at its asset");

                // The user lets go of it: the next sync of the same build removes it, a change to nothing but the
                // record, which the import's skip-unchanged check must not skip.
                EditorStubs.DependencyGuids.Clear();
                EditorStubs.Calls.Clear();
                project = sync.Sync(deleted, out report);

                AssertEqual("", AssetDatabase.GUIDToAssetPath(guid), "the asset nothing uses goes");
                AssertEqual(1, report.Removed.Count, "the report says so");
                AssertTrue(!Lists(project.OwnedEntries, IdB), "the record forgets it");
                AssertEqual(1, EditorStubs.CountCalls("SaveAssetIfDirty:" + SyncProjectAsset),
                    "the record alone is written, once");
            }
        }

        private static void ReadOnlyWithoutProviderIsKeptNotForced()
        {
            using (var sync = new SyncFixture())
            {
                sync.Sync(new SyncBuild { Modified = LastExport }.Script("scripts/main.json", IdA)
                    .Script("scripts/side.json", IdB).Script("scripts/c.json", IdC));
                string side = SyncOutput + "/scripts/side.asset";
                string c = SyncOutput + "/scripts/c.asset";
                string cGuid = AssetDatabase.AssetPathToGUID(c);
                SetReadOnly(side, true);
                SetReadOnly(c, true);

                var project = sync.Sync(new SyncBuild().Script("scripts/main.json", IdA).Script("act1/c.json", IdC),
                    out var report);

                AssertTrue(File.Exists(side) && IsReadOnly(side),
                    "the deleted script's read-only asset stays, read-only");
                AssertTrue(!EditorStubs.HasCall("MoveAssetToTrash:" + side) &&
                    !EditorStubs.HasCall("DeleteAsset:" + side),
                    "nothing tries to remove it");
                AssertEqual(0, EditorStubs.CountCalls("MoveAsset:" + c),
                    "nor to move the moved script's read-only asset");
                AssertTrue(File.Exists(c) && IsReadOnly(c) && AssetDatabase.GUIDToAssetPath(cGuid) == c,
                    "which stays where it was");
                var moved = project.GetScriptByPath("act1/c.json");
                AssertTrue(moved != null && AssetDatabase.GetAssetPath(moved) == SyncOutput + "/act1/c.asset" &&
                    AssetDatabase.AssetPathToGUID(SyncOutput + "/act1/c.asset") != cGuid,
                    "the import makes the moved script a new asset at its path");
                AssertTrue(report.Kept.Contains("Kept " + side +
                    ": it was deleted in StoryFlow Editor, but its file is read-only." + NotMarked),
                    "listed, its mark not written either: " + string.Join("|", report.Kept));
                AssertTrue(report.Kept.Contains("Kept " + c + ": its item is now at act1/c.json, but the sync could " +
                    "neither move it there nor remove it because its file is read-only." + NotMarked),
                    "listed, the mark every kept script gets not written either: " + string.Join("|", report.Kept));
                AssertTrue(FindEntry(project.OwnedEntries, IdB)?.Pending == true, "the deleted script stays pending");
                var copies = project.OwnedEntries.FindAll(entry => entry.Identity == IdC);
                AssertTrue(copies.Exists(entry =>
                    entry.Pending && entry.Guid == cGuid && entry.SourcePath == "scripts/c.json"),
                    "the moved script's old asset stays pending, a kept copy");
                AssertTrue(copies.Exists(entry =>
                    !entry.Pending && entry.SourcePath == "act1/c.json" && entry.Guid != cGuid),
                    "beside the new asset the record now carries it on");
            }
        }

        private static void RefusedMoveAndRemovalAreKept()
        {
            using (var sync = new SyncFixture())
            {
                sync.Sync(new SyncBuild { Modified = LastExport }.Script("scripts/main.json", IdA)
                    .Script("scripts/side.json", IdB).Script("scripts/c.json", IdC));
                string side = SyncOutput + "/scripts/side.asset";
                string c = SyncOutput + "/scripts/c.asset";
                // As an asset modification processor refuses them (OnWillDeleteAsset, OnWillMoveAsset)
                EditorStubs.RefusedDeletes.Add(side);
                EditorStubs.RefusedMoves.Add(c);

                var project = sync.Sync(new SyncBuild().Script("scripts/main.json", IdA).Script("act1/c.json", IdC),
                    out var report);

                AssertTrue(File.Exists(side), "a refused removal leaves the asset");
                AssertTrue(report.Kept.Contains("Kept " + side +
                    ": it was deleted in StoryFlow Editor, but Unity refused to remove it."),
                    "listed: " + string.Join("|", report.Kept));
                AssertTrue(FindEntry(project.OwnedEntries, IdB)?.Pending == true, "and pending");
                AssertTrue(EditorStubs.HasCall("MoveAsset:" + c + "->" + SyncOutput + "/act1/c.asset"),
                    "the move is tried");
                AssertTrue(project.GetScriptByPath("act1/c.json") != null, "refused, the import makes the script anew");
                AssertTrue(!File.Exists(c), "and the old asset, which nothing uses, goes");
                AssertEqual(1, report.Removed.Count, "one removal");
                string removed = "Removed " + c + ": its item is now at act1/c.json, where the sync could not move " +
                    "it because Unity refused to move it (";
                AssertTrue(report.Removed.Count == 1 && report.Removed[0].StartsWith(removed, StringComparison.Ordinal),
                    "listed with why it could not move: " + string.Join("|", report.Removed));
                AssertEqual(0, report.Moved.Count, "nothing moved");
            }
        }

        private static void RemovalsWaitWhilePlaying()
        {
            using (var sync = new SyncFixture())
            {
                sync.Sync(new SyncBuild { Modified = LastExport }.Script("scripts/main.json", IdA)
                    .Script("scripts/side.json", IdB).Script("scripts/c.json", IdC));
                string side = SyncOutput + "/scripts/side.asset";
                string cGuid = AssetDatabase.AssetPathToGUID(SyncOutput + "/scripts/c.asset");
                EditorApplication.isPlayingOrWillChangePlaymode = true;

                var build = new SyncBuild().Script("scripts/main.json", IdA).Script("act1/c.json", IdC);
                var project = sync.Sync(build, out var report);

                AssertEqual(SyncOutput + "/act1/c.asset", AssetDatabase.GUIDToAssetPath(cGuid),
                    "a move keeps its asset, so it happens while the editor plays");
                AssertTrue(File.Exists(side), "a removal waits");
                AssertTrue(!EditorStubs.HasCall("MoveAssetToTrash:" + side), "nothing tries it");
                AssertEqual("Kept " + side + ": it was deleted in StoryFlow Editor, but the editor is in Play Mode, " +
                    "so removals wait for the next sync.", string.Join("|", report.Kept), "the report says why");
                AssertTrue(FindEntry(project.OwnedEntries, IdB)?.Pending == true, "pending for the next sync");

                EditorApplication.isPlayingOrWillChangePlaymode = false;
                project = sync.Sync(build, out report);

                AssertTrue(!File.Exists(side), "the next sync out of Play Mode removes it");
                AssertTrue(!Lists(project.OwnedEntries, IdB), "and the record forgets it");
            }
        }

        private static void NestedImportNeverReconciles()
        {
            using (var sync = new SyncFixture())
            {
                // The nested run's project, synced on its own first, then deleting one script and moving the other: an
                // outermost sync of it would remove and move.
                const string nestedOutput = "Assets/Nested";
                string nestedBuild = Path.Combine(sync.Root, "nested-build");
                new SyncBuild { ProjectId = OtherProjectId, Modified = LastExport }.Script("scripts/n1.json", IdC)
                    .Script("scripts/n2.json", IdD).WriteTo(nestedBuild);
                var nested = StoryFlowImporter.ImportProject(nestedBuild, nestedOutput, out _);
                string recordBefore = DescribeRecord(nested);
                AssertEqual(1, nested.RecordVersion, "on its own, the nested project reconciles");
                new SyncBuild { ProjectId = OtherProjectId }.Script("act/n1.json", IdC).WriteTo(nestedBuild);

                // Unity runs asset postprocessors from inside ImportAsset, and this package's re-imports.
                int nestedRuns = 0;
                StoryFlowImportReport nestedReport = null;
                EditorStubs.OnImportAsset = path =>
                {
                    if (nestedRuns > 0) return;
                    nestedRuns++;
                    EditorStubs.OnImportAsset = null;
                    StoryFlowImporter.ImportProject(nestedBuild, nestedOutput, out nestedReport);
                };
                var outer = sync.Sync(
                    new SyncBuild().Script("scripts/main.json", IdA).Medium("images/bg.png", Bytes(1)), out _);
                EditorStubs.OnImportAsset = null;

                AssertEqual(1, nestedRuns, "the nested import ran inside the outer one");
                AssertTrue(File.Exists(nestedOutput + "/scripts/n2.asset"), "the nested run removes nothing");
                AssertTrue(File.Exists(nestedOutput + "/scripts/n1.asset") &&
                    EditorStubs.CountCalls("MoveAsset:" + nestedOutput) == 0, "nor moves anything");
                AssertEqual(recordBefore, DescribeRecord(nested), "nor writes its record");
                AssertTrue(nestedReport != null && nestedReport.Moved.Count + nestedReport.Removed.Count +
                    nestedReport.Kept.Count == 0 && nestedReport.NotReconciledReason == null,
                    "and reports no reconcile at all");
                AssertTrue(Lists(outer.OwnedEntries, IdA) && outer.RecordVersion == 1, "the outer run reconciles");
            }
        }

        private static void ProjectSwitchForgetsAndRemovesNothing()
        {
            using (var sync = new SyncFixture())
            {
                sync.Sync(new SyncBuild { Modified = LastExport }.Script("scripts/main.json", IdA)
                    .Script("scripts/side.json", IdB));
                string mainGuid = AssetDatabase.AssetPathToGUID(SyncOutput + "/scripts/main.asset");
                string sideGuid = AssetDatabase.AssetPathToGUID(SyncOutput + "/scripts/side.asset");

                var project = sync.Sync(new SyncBuild { ProjectId = OtherProjectId }.Script("scripts/other.json", IdC),
                    out var report);

                AssertEqual(SyncOutput + "/scripts/main.asset", AssetDatabase.GUIDToAssetPath(mainGuid),
                    "the previous project's assets stay");
                AssertEqual(SyncOutput + "/scripts/side.asset", AssetDatabase.GUIDToAssetPath(sideGuid), "every one");
                AssertEqual(0, EditorStubs.CountCalls("MoveAssetToTrash:") + EditorStubs.CountCalls("DeleteAsset:"),
                    "nothing is removed");
                AssertEqual(OtherProjectId, project.SyncedProjectId, "the folder switches to the exporting project");
                AssertEqual(IdC, string.Join("|", project.OwnedEntries.ConvertAll(entry => entry.Identity)),
                    "whose items alone the record lists");
                AssertTrue(!string.IsNullOrEmpty(FindEntry(project.OwnedEntries, IdC)?.Guid), "each with its asset");
                AssertEqual("This output folder switched to another StoryFlow Editor project. Use a separate output " +
                    "folder for each project.", report.NotReconciledReason,
                    "the report says why nothing was reconciled");
                AssertEqual(0, report.Moved.Count + report.Removed.Count + report.Kept.Count, "and lists nothing");
            }
        }

        private static void OlderBuildRemovesNothing()
        {
            using (var sync = new SyncFixture())
            {
                var project = sync.Sync(new SyncBuild().Script("scripts/main.json", IdA)
                    .Script("scripts/side.json", IdB));
                string recordBefore = DescribeRecord(project);

                project = sync.Sync(new SyncBuild { Modified = LastExport }.Script("scripts/main.json", IdA),
                    out var report);

                AssertTrue(File.Exists(SyncOutput + "/scripts/side.asset"), "an older build removes nothing");
                AssertEqual(recordBefore, DescribeRecord(project), "and leaves the record as it was");
                AssertEqual("The build is older than the last one synced, so it removes nothing newer.",
                    report.NotReconciledReason, "the report says why");
                AssertEqual(1, sync.Logs.FindAll(line => line.Contains("Nothing was moved or removed.")).Count,
                    "the reason is logged once");
            }
        }

        private static void DataOnlyHoldsMedia()
        {
            using (var sync = new SyncFixture())
            {
                sync.Sync(new SyncBuild { Modified = LastExport }.Script("scripts/main.json", IdA)
                    .Script("scripts/side.json", IdB).Medium("images/bg.png", Bytes(1)));
                string image = SyncOutput + "/images/bg.png";
                string imageGuid = AssetDatabase.AssetPathToGUID(image);
                AssertTrue(imageGuid.Length > 0, "the image was imported");

                // A data-only sync copies no media: the file is listed, not in the build.
                var project = sync.Sync(new SyncBuild { DataOnly = true }.Script("scripts/main.json", IdA)
                    .Medium("images/bg.png", null), out var report);

                AssertEqual(image, AssetDatabase.GUIDToAssetPath(imageGuid), "media are held where they are");
                AssertTrue(!File.Exists(SyncOutput + "/scripts/side.asset"), "scripts still reconcile");
                var entry = FindEntry(project.OwnedEntries, "images/bg.png");
                AssertTrue(entry != null && entry.Guid == imageGuid, "the record keeps the image");
                AssertEqual(1, report.Removed.Count, "only the script is removed");
                const string held = "Media were neither moved nor removed: the build was exported with Data Only " +
                    "(Skip Assets), so it holds no media.";
                AssertEqual(held, report.MediaHeldReason, "the report says why media were held");
                AssertTrue(report.ReconcileLines().Contains(held), "the windows' lines say so");
                AssertTrue(sync.Logs.Contains("[StoryFlow] " + held), "and the console");
                AssertEqual(null, report.NotReconciledReason, "which is no reason the sync did not reconcile");
            }
        }

        private static void MissingMediaFileHoldsMediaAndIsNamed()
        {
            using (var sync = new SyncFixture())
            {
                sync.Sync(new SyncBuild { Modified = LastExport }.Script("scripts/main.json", IdA)
                    .Medium("images/a.png", Bytes(1)).Medium("images/b.png", Bytes(2))
                    .Medium("images/c.png", Bytes(3)));
                string b = SyncOutput + "/images/b.png";

                // b is no longer used, and a's source file went missing in StoryFlow Editor: listed, not copied
                var project = sync.Sync(new SyncBuild().Script("scripts/main.json", IdA)
                    .Medium("images/a.png", null).Medium("images/c.png", Bytes(3)), out var report);

                AssertTrue(File.Exists(b), "media are held: the medium no longer used stays");
                AssertTrue(FindEntry(project.OwnedEntries, "images/b.png") != null, "in the record");
                string held = "Media were neither moved nor removed: images/a.png is listed in the build but isn't " +
                    "in it, as happens when its file is missing from the StoryFlow Editor project. Fix that " +
                    "reference in StoryFlow Editor, then sync again.";
                AssertEqual(held, report.MediaHeldReason, "the report names the missing file");
                AssertTrue(report.ReconcileLines().Contains(held) && sync.Logs.Contains("[StoryFlow] " + held),
                    "in the windows' lines and the console");

                sync.Sync(new SyncBuild().Script("scripts/main.json", IdA).Medium("images/a.png", null)
                    .Medium("images/c.png", null), out report);
                AssertEqual("Media were neither moved nor removed: images/a.png and 1 more media file are listed in " +
                    "the build but aren't in it, as happens when their files are missing from the StoryFlow Editor " +
                    "project. Fix those references in StoryFlow Editor, then sync again.", report.MediaHeldReason,
                    "two missing: the first named, and how many more");
                AssertTrue(File.Exists(b), "still held");

                sync.Sync(new SyncBuild().Script("scripts/main.json", IdA).Medium("images/a.png", Bytes(1))
                    .Medium("images/c.png", Bytes(3)), out report);
                AssertEqual(null, report.MediaHeldReason, "a build holding every medium it lists holds none back");
                AssertTrue(!File.Exists(b), "and removes the one no longer used");
            }
        }

        private static void TornBuildRemovesNothing()
        {
            using (var sync = new SyncFixture())
            {
                var project = sync.Sync(new SyncBuild { Modified = LastExport }.Script("scripts/main.json", IdA)
                    .Script("scripts/side.json", IdB).Script("scripts/c.json", IdC));
                string recordBefore = DescribeRecord(project);
                string c = SyncOutput + "/scripts/c.asset";

                // Still exporting: a listed script is not in the build yet.
                var torn = new SyncBuild().Script("scripts/main.json", IdA).Script("act1/c.json", IdC)
                    .Script("scripts/new.json", IdD);
                torn.MissingScripts.Add("scripts/new.json");
                project = sync.Sync(torn, out var report);

                AssertEqual("The build is incomplete: scripts/new.json is missing or can't be read. Sync again once " +
                    "StoryFlow Editor has finished exporting.", report.NotReconciledReason, "the report says why");
                AssertTrue(File.Exists(SyncOutput + "/scripts/side.asset"), "a torn build removes nothing");
                AssertTrue(File.Exists(c) && EditorStubs.CountCalls("MoveAsset:") == 0, "and moves nothing");
                AssertEqual(recordBefore, DescribeRecord(project), "nor changes the record");
            }
        }

        private static void BuildMissingASidecarReconcilesNothing()
        {
            foreach (string sidecar in new[] { "character-index.json", "data-assets.json" })
            {
                using (var sync = new SyncFixture())
                {
                    var project = sync.Sync(new SyncBuild { Modified = LastExport }.Script("scripts/main.json", IdA)
                        .Script("scripts/side.json", IdB).Character(Hero, "characters/hero.sfc").DataAsset(Sword));
                    string recordBefore = DescribeRecord(project);

                    // side is deleted, and the build lacks a sidecar every export that lists its contents writes
                    var damaged = new SyncBuild().Script("scripts/main.json", IdA)
                        .Character(Hero, "characters/hero.sfc").DataAsset(Sword);
                    damaged.MissingSidecars.Add(sidecar);
                    project = sync.Sync(damaged, out var report);

                    // Every export writes both before project.json, so only a damaged build lacks one
                    AssertEqual("The build is incomplete: " + sidecar + " is missing. Export it again from StoryFlow " +
                        "Editor.", report.NotReconciledReason, sidecar + ": the reason names the missing file");
                    AssertTrue(File.Exists(SyncOutput + "/scripts/side.asset") &&
                        File.Exists(SyncOutput + "/characters/hero.asset") &&
                        File.Exists(SyncOutput + "/DataAssets/" + Sword + ".asset"),
                        sidecar + ": nothing is removed, though the build reads as if a kind were deleted");
                    AssertEqual(recordBefore, DescribeRecord(project), sidecar + ": the record stays as it was");
                    AssertTrue(project.GetScriptByPath("scripts/main.json") != null,
                        sidecar + ": the import goes on as today");
                    AssertEqual(1, sync.Logs.FindAll(line => line == "[StoryFlow] Nothing was moved or removed. " +
                        report.NotReconciledReason).Count, sidecar + ": the console says why");
                }
            }
        }

        private static void SkippedSourcesReconcileNothing()
        {
            using (var sync = new SyncFixture())
            {
                var project = sync.Sync(new SyncBuild { Modified = LastExport }.Script("scripts/main.json", IdA)
                    .Script("scripts/side.json", IdB));
                string recordBefore = DescribeRecord(project);
                string side = SyncOutput + "/scripts/side.asset";

                // side is deleted, but the export could not read a character, which then reads as deleted too
                var skipped = new SyncBuild().Script("scripts/main.json", IdA);
                skipped.SkippedSources.Add("characters/hero.sfc");
                project = sync.Sync(skipped, out var report);

                AssertEqual("StoryFlow Editor could not read characters/hero.sfc when it exported this build. Fix it " +
                    "in StoryFlow Editor, then sync again.", report.NotReconciledReason, "the reason names the file");
                AssertTrue(File.Exists(side), "nothing is removed");
                AssertEqual(recordBefore, DescribeRecord(project), "the record stays as it was");
                AssertTrue(report.Summarize().Contains("nothing moved or removed"), "the summary says so");
                AssertTrue(
                    sync.Logs.Contains("[StoryFlow] Nothing was moved or removed. " + report.NotReconciledReason),
                    "and the console");
                AssertTrue(project.GetScriptByPath("scripts/main.json") != null, "the import goes on as today");

                skipped.SkippedSources.Clear();
                skipped.SkippedSources.AddRange(
                    new[] { "global-variables.json", "characters/hero.sfc", "ui/menu.sfui" });
                sync.Sync(skipped, out report);
                AssertEqual("StoryFlow Editor could not read global-variables.json and 2 more files when it exported " +
                    "this build. Fix them in StoryFlow Editor, then sync again.", report.NotReconciledReason,
                    "the first file named, and how many more");
                skipped.SkippedSources.RemoveAt(2);
                sync.Sync(skipped, out report);
                AssertTrue(report.NotReconciledReason != null &&
                    report.NotReconciledReason.Contains("global-variables.json and 1 more file when"),
                    "one more: " + report.NotReconciledReason);
                AssertTrue(File.Exists(side), "still nothing is removed");

                skipped.SkippedSources.Clear();
                project = sync.Sync(skipped, out report);
                AssertEqual(null, report.NotReconciledReason, "a build that skipped nothing reconciles");
                AssertTrue(!File.Exists(side) && !Lists(project.OwnedEntries, IdB), "and removes the deleted script");
            }
        }

        private static void UnreadableBuildInfoStopsOnlyTheReconcile()
        {
            using (var sync = new SyncFixture())
            {
                var project = sync.Sync(new SyncBuild { Modified = LastExport }.Script("scripts/main.json", IdA)
                    .Script("scripts/side.json", IdB).Character(Hero, "characters/hero.sfc"));
                string recordBefore = DescribeRecord(project);

                var unreadable = new SyncBuild().Script("scripts/main.json", IdA)
                    .Character(Hero, "characters/hero.sfc");
                unreadable.CharacterIndexText = "{'schemaVersion':";
                project = sync.Sync(unreadable, out var report);

                AssertTrue(report.NotReconciledReason != null &&
                    report.NotReconciledReason.Contains("character-index.json"),
                    "the reason names the file: " + report.NotReconciledReason);
                AssertTrue(File.Exists(SyncOutput + "/scripts/side.asset"), "nothing is removed");
                AssertEqual(recordBefore, DescribeRecord(project), "the record stays as it was");
                AssertTrue(project.GetScriptByPath("scripts/main.json") != null &&
                    project.GetCharacterAsset("characters/hero.sfc") != null, "the import goes on as today");
            }
        }

        private static void ScriptNamedLikeASidecarInAFolderSyncs()
        {
            using (var sync = new SyncFixture())
            {
                // Only the build's own sidecars, at its root, are no scripts: act1/characters.json is one
                sync.Sync(new SyncBuild { Modified = LastExport }.Script("scripts/main.json", IdA)
                    .Script("act1/characters.json", IdB).Character(Hero, "characters/hero.sfc"));
                string first = SyncOutput + "/act1/characters.asset";
                string guid = AssetDatabase.AssetPathToGUID(first);
                AssertTrue(guid.Length > 0, "the script is imported");

                var project = sync.Sync(new SyncBuild().Script("scripts/main.json", IdA)
                    .Script("act2/characters.json", IdB).Character(Hero, "characters/hero.sfc"), out var report);
                AssertEqual(null, report.NotReconciledReason, "the build reads whole, so the sync reconciles");
                AssertEqual(SyncOutput + "/act2/characters.asset", AssetDatabase.GUIDToAssetPath(guid),
                    "and moves the script, keeping its GUID");
                AssertTrue(ReferenceEquals(AssetDatabase.LoadAssetAtPath<StoryFlowScriptAsset>(
                    SyncOutput + "/act2/characters.asset"), project.GetScriptByPath("act2/characters.json")),
                    "the project finds it at its path");

                project = sync.Sync(new SyncBuild().Script("scripts/main.json", IdA)
                    .Character(Hero, "characters/hero.sfc"), out report);
                AssertTrue(!File.Exists(SyncOutput + "/act2/characters.asset") && report.Removed.Count == 1,
                    "deleted, it is removed: " + string.Join("|", report.Removed));
                AssertTrue(project.GetCharacterAsset("characters/hero.sfc") != null,
                    "while the build's own characters.json still imports the hero");
            }
        }

        private static void OutsidePathSaysToExportAgain()
        {
            using (var sync = new SyncFixture())
            {
                sync.Sync(new SyncBuild { Modified = LastExport }.Script("scripts/main.json", IdA));
                // A damaged project.json lists a script outside the build
                var outside = new SyncBuild().Script("scripts/main.json", IdA).Script("../stray.json", IdB);
                outside.MissingScripts.Add("../stray.json");
                sync.Sync(outside, out var report);

                AssertEqual("The build lists a file outside its build folder. Export it again from StoryFlow Editor.",
                    report.NotReconciledReason, "the reason says what to do next");
            }
        }

        private static void BlockedMoveFallsBackToCreate()
        {
            using (var sync = new SyncFixture())
            {
                sync.Sync(new SyncBuild { Modified = LastExport }.Script("scripts/main.json", IdA)
                    .Script("scripts/c.json", IdC));
                string c = SyncOutput + "/scripts/c.asset";
                string destination = SyncOutput + "/act1/c.asset";
                // The user's own script asset sits where the script moves to.
                var occupant = CreateStubScript(destination);
                string occupantGuid = AssetDatabase.AssetPathToGUID(destination);

                var project = sync.Sync(new SyncBuild().Script("scripts/main.json", IdA).Script("act1/c.json", IdC),
                    out var report);

                AssertEqual(0, report.Moved.Count, "the move is blocked");
                AssertTrue(ReferenceEquals(occupant, project.GetScriptByPath("act1/c.json")),
                    "the import makes the item at its path, as it always has");
                AssertEqual("n-" + IdC, occupant.StartNodeId, "with the moved script's data");
                AssertEqual(occupantGuid, FindEntry(project.OwnedEntries, IdC)?.Guid, "the record carries it on there");
                AssertTrue(!File.Exists(c), "the old asset, which nothing uses, goes");
                AssertEqual("Removed " + c + ": its item is now at act1/c.json, where the sync could not move it " +
                    "because another asset is already at " + destination + ".", string.Join("|", report.Removed),
                    "the report says why");
            }
        }

        private static void OldEditorBuildLogsOnce()
        {
            using (var sync = new SyncFixture())
            {
                var project = sync.Sync(new SyncBuild { ListsContents = false }.Script("scripts/main.json", IdA)
                    .Script("scripts/side.json", IdB), out var first);
                sync.Sync(new SyncBuild { ListsContents = false }.Script("scripts/main.json", IdA), out var second);

                AssertTrue(File.Exists(SyncOutput + "/scripts/side.asset"), "nothing is removed");
                AssertEqual(0, project.RecordVersion, "no record is written");
                AssertEqual(0, project.OwnedEntries.Count, "the record lists nothing");
                AssertTrue(string.IsNullOrEmpty(project.SyncedProjectId), "and adopts no project");
                int notes = sync.Logs.FindAll(line => line.Contains("A newer StoryFlow Editor enables cleanup")).Count;
                AssertEqual(1, notes,
                    "one line, once a session, says a newer StoryFlow Editor enables cleanup");
                AssertEqual(0, sync.Logs.FindAll(line => line.Contains("Nothing was moved or removed.")).Count,
                    "no reason line repeats it");
                AssertEqual("The build comes from an older StoryFlow Editor, which lists no contents. A newer " +
                    "StoryFlow Editor is needed to move and remove synced assets.", first.NotReconciledReason,
                    "the reason");
                AssertTrue(first.Summarize().Contains("nothing moved or removed"), "the first summary says so");
                AssertTrue(!second.Summarize().Contains("nothing moved or removed") &&
                    second.ReconcileLines().Count == 0,
                    "the next one says nothing of it again: " + second.Summarize());
            }
        }

        private static void SwapGoesThroughATemporaryName()
        {
            using (var sync = new SyncFixture())
            {
                sync.Sync(new SyncBuild { Modified = LastExport }.Script("scripts/a.json", IdA)
                    .Script("scripts/b.json", IdB));
                string a = SyncOutput + "/scripts/a.asset";
                string b = SyncOutput + "/scripts/b.asset";
                string aGuid = AssetDatabase.AssetPathToGUID(a);
                string bGuid = AssetDatabase.AssetPathToGUID(b);

                var project = sync.Sync(new SyncBuild().Script("scripts/b.json", IdA).Script("scripts/a.json", IdB),
                    out var report);

                AssertEqual(b, AssetDatabase.GUIDToAssetPath(aGuid), "a's asset is at b's path");
                AssertEqual(a, AssetDatabase.GUIDToAssetPath(bGuid), "and b's at a's");
                AssertTrue(EditorStubs.Calls.Exists(call => call.StartsWith("MoveAsset:", StringComparison.Ordinal) &&
                    call.EndsWith("_Moving.asset", StringComparison.Ordinal)), "through a temporary name");
                AssertTrue(!new List<string>(EditorStubs.GuidsByPath.Keys).Exists(path => path.Contains("_Moving")),
                    "which nothing is left at");
                AssertEqual("n-" + IdA, AssetDatabase.LoadAssetAtPath<StoryFlowScriptAsset>(b).StartNodeId,
                    "each asset holds its own script");
                AssertEqual(2, report.Moved.Count, "two moves");
                AssertEqual(0, report.Removed.Count + report.Kept.Count, "nothing removed or kept");
                AssertEqual(aGuid, FindEntry(project.OwnedEntries, IdA)?.Guid, "the record follows a");
                AssertEqual(bGuid, FindEntry(project.OwnedEntries, IdB)?.Guid, "and b");
            }
        }

        private static void CaseOnlyMoveGoesThroughATemporaryName()
        {
            using (var sync = new SyncFixture())
            {
                sync.Sync(new SyncBuild { Modified = LastExport }.Script("scripts/main.json", IdA)
                    .Medium("images/BG.png", Bytes(7)));
                string from = SyncOutput + "/images/BG.png";
                string to = SyncOutput + "/images/bg.png";
                string guid = AssetDatabase.AssetPathToGUID(from);

                var project = sync.Sync(
                    new SyncBuild().Script("scripts/main.json", IdA).Medium("images/bg.png", Bytes(7)), out var report);

                AssertEqual(to, AssetDatabase.GUIDToAssetPath(guid), "the image's name changes case, its GUID kept");
                AssertTrue(EditorStubs.HasCall("MoveAsset:" + from + "->" + SyncOutput + "/images/BG_Moving.png") &&
                    EditorStubs.HasCall("MoveAsset:" + SyncOutput + "/images/BG_Moving.png->" + to),
                    "through a temporary name, which a file system that ignores case needs");
                AssertEqual("Moved " + from + " to " + to + ".", string.Join("|", report.Moved), "the report says so");
                AssertEqual(guid, FindEntry(project.OwnedEntries, "images/bg.png")?.Guid, "the record follows it");
            }
        }

        private static void TwoMovesToOnePathBlockTheSecond()
        {
            using (var sync = new SyncFixture())
            {
                sync.Sync(new SyncBuild { Modified = LastExport }.Script("scripts/p.json", IdA)
                    .Character(Hero, "characters/q.sfc"));
                string script = SyncOutput + "/scripts/p.asset";
                string character = SyncOutput + "/characters/q.asset";
                string shared = SyncOutput + "/shared/x.asset";
                string scriptGuid = AssetDatabase.AssetPathToGUID(script);
                string characterGuid = AssetDatabase.AssetPathToGUID(character);

                // A script and a character moved to one stem: the import makes both into one asset path.
                var project = sync.Sync(new SyncBuild().Script("shared/x.json", IdA).Character(Hero, "shared/x.sfc"),
                    out var report);

                AssertEqual(shared, AssetDatabase.GUIDToAssetPath(scriptGuid), "the first move claims the path");
                AssertEqual(character, AssetDatabase.GUIDToAssetPath(characterGuid), "the second is blocked");
                AssertTrue(project.GetCharacterAsset("shared/x.sfc") == null, "and its item is not imported there");
                var failures = new List<StoryFlowImportReport.Failure>(report.Failures);
                AssertTrue(failures.Exists(failure => failure.Path == shared &&
                    failure.Reason.Contains("Rename one of them in StoryFlow Editor, then sync again")),
                    "the import says why: " + string.Join("|", report.Failures));
                AssertTrue(report.Kept.Contains("Kept " + character + ": its item is now at shared/x.sfc. The sync " +
                    "could not move it there because another item of the build also goes to " + shared + ", nor " +
                    "remove it because this sync had errors importing characters, so it removed none of them."),
                    "the old character stays, listed: " + string.Join("|", report.Kept));
            }
        }

        private static void CharacterAndMediaMovesKeepTheirGuids()
        {
            using (var sync = new SyncFixture())
            {
                sync.Sync(new SyncBuild { Modified = LastExport }.Script("scripts/main.json", IdA)
                    .Character(Hero, "characters/hero.sfc").Medium("images/a.png", Bytes(3)));
                string heroGuid = AssetDatabase.AssetPathToGUID(SyncOutput + "/characters/hero.asset");
                string imageGuid = AssetDatabase.AssetPathToGUID(SyncOutput + "/images/a.png");

                // The character moves and the image is renamed, its bytes unchanged.
                var project = sync.Sync(new SyncBuild().Script("scripts/main.json", IdA)
                    .Character(Hero, "characters/heroes/hero.sfc").Medium("images/b.png", Bytes(3)), out var report);

                AssertEqual(SyncOutput + "/characters/heroes/hero.asset", AssetDatabase.GUIDToAssetPath(heroGuid),
                    "the character's asset moves");
                AssertEqual(SyncOutput + "/images/b.png", AssetDatabase.GUIDToAssetPath(imageGuid),
                    "the renamed image's asset moves");
                var moved = AssetDatabase.LoadAssetAtPath<StoryFlowCharacterAsset>(
                    SyncOutput + "/characters/heroes/hero.asset");
                AssertTrue(moved != null &&
                    ReferenceEquals(moved, project.GetCharacterAsset("characters/heroes/hero.sfc")),
                    "the project holds the moved character");
                AssertEqual(2, report.Moved.Count, "two moves");
                AssertEqual("characters/heroes/hero.sfc", AliasTo(project.CharacterAliases, "characters/hero.sfc"),
                    "the old character key leads to the new one");
                AssertEqual(heroGuid, FindEntry(project.OwnedEntries, Hero)?.Guid, "the record follows the character");
                AssertEqual(imageGuid, FindEntry(project.OwnedEntries, "images/b.png")?.Guid, "and the image");
            }
        }

        private static void PathReusedMovesTheOldAssetAside()
        {
            using (var sync = new SyncFixture())
            {
                sync.Sync(new SyncBuild { Modified = LastExport }.Script("scripts/a.json", IdA)
                    .Script("scripts/b.json", IdB));
                string a = SyncOutput + "/scripts/a.asset";
                string b = SyncOutput + "/scripts/b.asset";
                string aGuid = AssetDatabase.AssetPathToGUID(a);
                string bGuid = AssetDatabase.AssetPathToGUID(b);
                sync.UserSceneUses(a);

                // a and b are deleted, and new scripts c and d take their paths.
                var project = sync.Sync(new SyncBuild().Script("scripts/a.json", IdC).Script("scripts/b.json", IdD),
                    out var report);

                string aside = SyncOutput + "/scripts/a_Replaced.asset";
                AssertEqual(aside, AssetDatabase.GUIDToAssetPath(aGuid), "a's asset, in use, is moved aside");
                AssertEqual(aside, string.Join("|", AssetDatabase.GetDependencies(UserScene, false)),
                    "where the scene still holds it");
                AssertEqual("n-" + IdA, AssetDatabase.LoadAssetAtPath<StoryFlowScriptAsset>(aside)?.StartNodeId,
                    "never written with another script");
                AssertTrue(AssetDatabase.AssetPathToGUID(a) != aGuid &&
                    AssetDatabase.LoadAssetAtPath<StoryFlowScriptAsset>(a)?.StartNodeId == "n-" + IdC,
                    "c has an asset of its own at the path");
                AssertEqual("", AssetDatabase.GUIDToAssetPath(bGuid), "b's asset, unused, is moved aside and removed");
                AssertTrue(AssetDatabase.LoadAssetAtPath<StoryFlowScriptAsset>(b)?.StartNodeId == "n-" + IdD,
                    "and d has its own");
                AssertEqual("Kept " + aside + ": it was deleted in StoryFlow Editor and another item now has its " +
                    "path, but " + UserScene + " still uses it.", string.Join("|", report.Kept), "the report keeps a");
                AssertEqual("Removed " + SyncOutput + "/scripts/b_Replaced.asset: it was deleted in StoryFlow Editor " +
                    "and another item now has its path.", string.Join("|", report.Removed), "and removes b");
                var kept = project.OwnedEntries.Find(entry => entry.Identity == IdA);
                AssertTrue(kept != null && kept.Pending && kept.Guid == aGuid, "a stays pending at its asset");
                AssertTrue(FindEntry(project.OwnedEntries, IdC)?.Guid == AssetDatabase.AssetPathToGUID(a),
                    "the record carries c on at its own asset");
            }
        }

        private static void PathReusedUnmovableRefusesTheItem()
        {
            using (var sync = new SyncFixture())
            {
                sync.Sync(new SyncBuild { Modified = LastExport }.Script("scripts/a.json", IdA)
                    .Script("scripts/b.json", IdB).Script("scripts/main.json", IdE));
                string a = SyncOutput + "/scripts/a.asset";
                string b = SyncOutput + "/scripts/b.asset";
                string aGuid = AssetDatabase.AssetPathToGUID(a);
                SetReadOnly(a, true);

                // a and b are deleted, and a new script c takes a's path, where a's read-only asset can't move aside.
                var project = sync.Sync(new SyncBuild().Script("scripts/a.json", IdC).Script("scripts/main.json", IdE),
                    out var report);

                AssertEqual(a, AssetDatabase.GUIDToAssetPath(aGuid), "a's asset stays");
                AssertEqual("n-" + IdA, AssetDatabase.LoadAssetAtPath<StoryFlowScriptAsset>(a).StartNodeId,
                    "never written with c");
                AssertTrue(project.GetScriptByPath("scripts/a.json") == null, "c is not imported this sync");
                var failure = new List<StoryFlowImportReport.Failure>(report.Failures).Find(item => item.Path == a);
                AssertTrue(failure != null && failure.Reason.Contains("read-only") &&
                    failure.Reason.EndsWith("Move or delete that asset by hand, then sync again",
                    StringComparison.Ordinal),
                    "the import's error says why and what to do: " + string.Join("|", report.Failures));
                AssertEqual(1, sync.Errors.Count, "the import's one console error");
                AssertTrue(report.Kept.Contains("Kept " + a + ": it was deleted in StoryFlow Editor and another item " +
                    "now has its path, but the sync could not move it aside because its file is read-only, so the " +
                    "item now at its path was not imported." + NotMarked), "listed: " + string.Join("|", report.Kept));
                AssertTrue(File.Exists(b), "an import error holds the removals");
                AssertTrue(report.Kept.Contains("Kept " + b + ": it was deleted in StoryFlow Editor, but this sync " +
                    "could not import and save every script the build lists, so it removed nothing."),
                    "listed: " + string.Join("|", report.Kept));
                var kept = FindEntry(project.OwnedEntries, IdA);
                AssertTrue(kept != null && kept.Pending && kept.Guid == aGuid, "a stays pending at its asset");
                AssertTrue(!Lists(project.OwnedEntries, IdC), "c is not recorded");
            }
        }

        private static void HandMovedAssetOnANewItemsPathIsMovedAside()
        {
            using (var sync = new SyncFixture())
            {
                sync.Sync(new SyncBuild { Modified = LastExport }.Script("scripts/a.json", IdA)
                    .Script("scripts/main.json", IdB));
                string a = SyncOutput + "/scripts/a.asset";
                string c = SyncOutput + "/scripts/c.asset";
                string aGuid = AssetDatabase.AssetPathToGUID(a);
                // The user moves a's asset by hand to where a new script will go, and a scene holds it there.
                AssertEqual("", AssetDatabase.MoveAsset(a, c), "the user's move");
                sync.UserSceneUses(c);

                // a is deleted, and a new script c takes the path its asset was moved to.
                var project = sync.Sync(new SyncBuild().Script("scripts/c.json", IdC).Script("scripts/main.json", IdB),
                    out var report);

                string aside = SyncOutput + "/scripts/c_Replaced.asset";
                AssertEqual(aside, AssetDatabase.GUIDToAssetPath(aGuid), "a's asset is moved aside");
                AssertEqual("n-" + IdA, AssetDatabase.LoadAssetAtPath<StoryFlowScriptAsset>(aside)?.StartNodeId,
                    "never written with c");
                AssertTrue(AssetDatabase.AssetPathToGUID(c) != aGuid &&
                    AssetDatabase.LoadAssetAtPath<StoryFlowScriptAsset>(c)?.StartNodeId == "n-" + IdC,
                    "c has an asset of its own");
                AssertEqual("Kept " + aside + ": it was deleted in StoryFlow Editor and another item now has its " +
                    "path, but " + UserScene + " still uses it.", string.Join("|", report.Kept),
                    "kept, with what uses it");
                AssertTrue(FindEntry(project.OwnedEntries, IdA)?.Pending == true, "and pending");
            }
        }

        private static void UnchangedReconcilingSyncWritesNothing()
        {
            using (var sync = new SyncFixture())
            {
                var build = new SyncBuild().Script("scripts/main.json", IdA).Character(Hero, "characters/hero.sfc")
                    .Medium("images/bg.png", Bytes(2));
                var project = sync.Sync(build);
                string recordBefore = DescribeRecord(project);
                EditorStubs.Calls.Clear();

                project = sync.Sync(build, out var report);

                AssertEqual(0, EditorStubs.CountCalls("SaveAssetIfDirty:"), "an unchanged sync writes no asset");
                AssertEqual(0, EditorStubs.CountCalls("MoveAsset:"), "moves nothing");
                AssertEqual(0, report.ReconcileLines().Count, "and reports nothing");
                AssertEqual(recordBefore, DescribeRecord(project), "the record stays as it was");
            }
        }

        private static void MovedOutOfTheFolderIsReleased()
        {
            using (var sync = new SyncFixture())
            {
                var build = new SyncBuild().Script("scripts/main.json", IdA).Script("scripts/side.json", IdB);
                sync.Sync(build);
                string side = SyncOutput + "/scripts/side.asset";
                string mine = "Assets/Mine/side.asset";
                string guid = AssetDatabase.AssetPathToGUID(side);
                StubFolder("Assets/Mine");
                AssertEqual("", AssetDatabase.MoveAsset(side, mine), "the user moves it out of the output folder");

                var project = sync.Sync(build, out var report);

                AssertEqual(mine, AssetDatabase.GUIDToAssetPath(guid), "the sync leaves it where the user put it");
                AssertEqual("Released " + mine + ": it is outside " + SyncOutput + ", so syncs leave it alone from " +
                    "now on.", string.Join("|", report.Released), "and says so");
                string fresh = AssetDatabase.AssetPathToGUID(side);
                AssertTrue(fresh.Length > 0 && fresh != guid,
                    "the import makes the script a fresh asset at its path");
                AssertEqual(AssetDatabase.AssetPathToGUID(side), FindEntry(project.OwnedEntries, IdB)?.Guid,
                    "which the record carries on");
                AssertEqual(1, CountEntries(project.OwnedEntries, IdB), "the released asset is no longer recorded");
            }
        }

        private static void CurrentSourceKeepsItsAsset()
        {
            using (var sync = new SyncFixture())
            {
                sync.Sync(new SyncBuild { Modified = LastExport }.Script("scripts/main.json", IdA)
                    .Character(Hero, "characters/hero.sfc").Character(Villain, "characters/villain.sfc"));
                string villain = SyncOutput + "/characters/villain.asset";
                string villainGuid = AssetDatabase.AssetPathToGUID(villain);

                // characters.json still lists the villain, character-index.json no longer does.
                var build = new SyncBuild().Script("scripts/main.json", IdA).Character(Hero, "characters/hero.sfc");
                build.UnindexedCharacters.Add("characters/villain.sfc");
                var project = sync.Sync(build, out var report);

                AssertEqual(villain, AssetDatabase.GUIDToAssetPath(villainGuid),
                    "an asset a current source maps to stays");
                AssertTrue(project.GetCharacterAsset("characters/villain.sfc") != null, "imported as today");
                AssertEqual(0, report.Removed.Count + report.Kept.Count, "nothing is removed or listed");
                AssertTrue(!Lists(project.OwnedEntries, Villain), "the record drops it rather than keep it pending");
            }
        }

        private static void RemovedScriptTakesItsMediumAlong()
        {
            using (var sync = new SyncFixture())
            {
                var first = new SyncBuild { Modified = LastExport }.Script("scripts/main.json", IdA)
                    .Script("scripts/side.json", IdB).Medium("images/side.png", Bytes(5));
                first.ScriptMedia["scripts/side.json"] = "images/side.png";
                sync.Sync(first);
                string side = SyncOutput + "/scripts/side.asset";
                string image = SyncOutput + "/images/side.png";
                // As Unity records a script asset's references to the media it resolved
                EditorStubs.AddDependency(side, image);
                sync.UserSceneUses(side);

                var deleted = new SyncBuild().Script("scripts/main.json", IdA);
                sync.Sync(deleted, out var report);

                AssertTrue(File.Exists(side) && File.Exists(image), "a kept script keeps the medium it holds");
                // A medium nothing uses any more may well still be a file of the project: never "deleted"
                AssertTrue(report.Kept.Contains("Kept " + image + ": nothing in StoryFlow Editor uses it any more, " +
                    "but " + side + " still uses it."), "listed with the script: " + string.Join("|", report.Kept));

                EditorStubs.DependencyGuids.Remove(AssetDatabase.AssetPathToGUID(UserScene));
                sync.Sync(deleted, out report);

                AssertTrue(!File.Exists(side) && !File.Exists(image), "removed together, the script first");
                AssertEqual("Removed " + side + ": it was deleted in StoryFlow Editor.|Removed " + image +
                    ": nothing in StoryFlow Editor uses it any more.", string.Join("|", report.Removed), "both listed");
            }
        }

        private static void ScanWaitsForAnImportThatCanRemove()
        {
            using (var sync = new SyncFixture())
            {
                sync.Sync(new SyncBuild { Modified = LastExport }.Script("scripts/main.json", IdA, line: "main")
                    .Script("scripts/side.json", IdB));
                string side = SyncOutput + "/scripts/side.asset";
                // main changes while its asset is read-only with no version control, so the import of scripts fails
                SetReadOnly(SyncOutput + "/scripts/main.asset", true);
                EditorStubs.AllAssetPathsCalls = 0;
                EditorStubs.DependencyQueries.Clear();

                sync.Sync(new SyncBuild().Script("scripts/main.json", IdA, line: "changed"), out var report);

                AssertTrue(File.Exists(side), "the deleted script stays, held by the import's error");
                AssertTrue(report.Kept.Contains("Kept " + side + ": it was deleted in StoryFlow Editor, but this " +
                    "sync could not import and save every script the build lists, so it removed nothing."),
                    "listed: " + string.Join("|", report.Kept));
                AssertEqual(0, EditorStubs.AllAssetPathsCalls,
                    "no pass over the project looks for what uses it, as nothing could be removed anyway");
                AssertEqual(0, EditorStubs.DependencyQueries.Count, "nothing is asked what it uses");
                SetReadOnly(SyncOutput + "/scripts/main.asset", false);
            }
        }

        private static void KeptAssetIsAskedOfItsUsersOnly()
        {
            using (var sync = new SyncFixture())
            {
                sync.Sync(new SyncBuild { Modified = LastExport }.Script("scripts/main.json", IdA)
                    .Script("scripts/side.json", IdB));
                string side = SyncOutput + "/scripts/side.asset";
                sync.UserSceneUses(side);
                var deleted = new SyncBuild().Script("scripts/main.json", IdA);
                string kept = "Kept " + side + ": it was deleted in StoryFlow Editor, but " + UserScene +
                    " still uses it.";

                // The sync that first keeps it reads the whole project for what uses it, showing its progress
                EditorStubs.AllAssetPathsCalls = 0;
                sync.Sync(deleted, out var report);
                AssertEqual(kept, string.Join("|", report.Kept), "kept, with what uses it");
                AssertEqual(1, EditorStubs.AllAssetPathsCalls, "found by one pass over the project");
                AssertTrue(EditorStubs.ProgressBars.Count > 0 && EditorStubs.ProgressBarsCleared > 0,
                    "with a progress bar, cleared afterwards: " + string.Join("|", EditorStubs.ProgressBars));

                // The next sync asks only what used it then, which still does
                EditorStubs.AllAssetPathsCalls = 0;
                EditorStubs.DependencyQueries.Clear();
                EditorStubs.ProgressBars.Clear();
                sync.Sync(deleted, out report);
                AssertEqual(kept, string.Join("|", report.Kept), "kept again, with what uses it");
                AssertEqual(0, EditorStubs.AllAssetPathsCalls, "with no pass over the project");
                AssertEqual(UserScene, string.Join("|", EditorStubs.DependencyQueries), "the scene alone is asked");
                AssertEqual(0, EditorStubs.ProgressBars.Count, "and no progress bar");

                // The scene lets go of it: only a pass can tell whether anything else uses it
                EditorStubs.DependencyGuids.Clear();
                EditorStubs.AllAssetPathsCalls = 0;
                sync.Sync(deleted, out report);
                AssertEqual(1, EditorStubs.AllAssetPathsCalls, "one pass over the project");
                AssertTrue(!File.Exists(side) && report.Removed.Count == 1, "which finds nothing, so it goes");
            }
        }

        private static void RememberedUserLettingGoScansForTheRest()
        {
            using (var sync = new SyncFixture())
            {
                var first = new SyncBuild { Modified = LastExport }.Script("scripts/main.json", IdA)
                    .Script("scripts/side.json", IdB).Medium("images/side.png", Bytes(5));
                first.ScriptMedia["scripts/side.json"] = "images/side.png";
                sync.Sync(first);
                string side = SyncOutput + "/scripts/side.asset";
                string image = SyncOutput + "/images/side.png";
                EditorStubs.AddDependency(side, image);
                sync.UserSceneUses(side);
                var deleted = new SyncBuild().Script("scripts/main.json", IdA);
                sync.Sync(deleted);
                AssertTrue(File.Exists(side) && File.Exists(image),
                    "the scene keeps the script, which keeps the image");

                // The scene lets go of the script, and a prefab starts using the image
                EditorStubs.DependencyGuids.Remove(AssetDatabase.AssetPathToGUID(UserScene));
                const string prefab = "Assets/Prefabs/Banner.prefab";
                EditorStubs.Register(new UnityEngine.Object { name = "Banner" }, prefab);
                EditorStubs.AddDependency(prefab, image);
                sync.Sync(deleted, out var report);

                AssertTrue(!File.Exists(side), "the script nothing uses goes");
                AssertTrue(File.Exists(image),
                    "the image stays: the script it was kept for went, but the prefab uses it now");
                AssertTrue(report.Kept.Contains("Kept " + image + ": nothing in StoryFlow Editor uses it any more, " +
                    "but " + prefab + " still uses it."), "named with the prefab: " + string.Join("|", report.Kept));
            }
        }

        private static void HandMovedMediumOnANewMediumsPathIsMovedAside()
        {
            using (var sync = new SyncFixture())
            {
                sync.Sync(new SyncBuild { Modified = LastExport }.Script("scripts/main.json", IdA)
                    .Medium("images/old.png", Bytes(1)));
                string old = SyncOutput + "/images/old.png";
                string place = SyncOutput + "/images/new.png";
                string guid = AssetDatabase.AssetPathToGUID(old);
                // The user renames the image's asset by hand to where a new image of the build will go
                AssertEqual("", AssetDatabase.MoveAsset(old, place), "the user's move");

                sync.Sync(new SyncBuild().Script("scripts/main.json", IdA).Medium("images/new.png", Bytes(2)),
                    out var report);

                string aside = SyncOutput + "/images/new_Replaced.png";
                AssertTrue(EditorStubs.HasCall("MoveAsset:" + place + "->" + aside), "the old image is moved aside");
                AssertEqual("", AssetDatabase.GUIDToAssetPath(guid), "and removed, as nothing uses it");
                AssertTrue(AssetDatabase.AssetPathToGUID(place).Length > 0, "the new image has its path");
                AssertEqual("Removed " + aside + ": nothing in StoryFlow Editor uses it any more and another item " +
                    "now has its path.", string.Join("|", report.Removed), "the report never says it was deleted");
            }
        }

        private static void TrailingSlashNamesTheSameOutputFolder()
        {
            using (var sync = new SyncFixture())
            {
                // The output folder as a user may type it in the Live Sync or Import window.
                sync.Sync(new SyncBuild { Modified = LastExport }.Script("scripts/intro.json", IdA)
                    .Script("scripts/side.json", IdB), "Assets/StoryFlow/", out _);
                string from = SyncOutput + "/scripts/intro.asset";
                string guid = AssetDatabase.AssetPathToGUID(from);
                string side = SyncOutput + "/scripts/side.asset";

                var project = sync.Sync(new SyncBuild().Script("act1/intro.json", IdA), @"Assets\StoryFlow\",
                    out var report);

                AssertEqual(0, report.Released.Count, "every asset is in the output folder: " +
                    string.Join("|", report.Released));
                AssertEqual(SyncOutput + "/act1/intro.asset", AssetDatabase.GUIDToAssetPath(guid),
                    "the moved script keeps its asset");
                AssertEqual("Moved " + from + " to " + SyncOutput + "/act1/intro.asset.",
                    string.Join("|", report.Moved), "and the report says so");
                AssertTrue(!File.Exists(side), "the deleted script's asset goes");
                AssertEqual(1, report.Removed.Count, "one removal");
                AssertTrue(!AssetDatabase.IsValidFolder(SyncOutput + "/scripts"), "the folder they left is pruned");
                AssertEqual(guid, FindEntry(project.OwnedEntries, IdA)?.Guid, "the record follows the script");
                AssertTrue(!Lists(project.OwnedEntries, IdB), "and forgets the deleted one");
            }
        }

        private static void EmptiedFoldersArePruned()
        {
            using (var sync = new SyncFixture())
            {
                sync.Sync(new SyncBuild { Modified = LastExport }.Script("scripts/main.json", IdA)
                    .Script("scripts/act/a.json", IdB).Script("scripts/act/b.json", IdC).Script("deep/er/x.json", IdD)
                    .Script("old/y.json", IdE));
                File.WriteAllText(SyncOutput + "/old/readme.txt", "the user's note");

                sync.Sync(new SyncBuild().Script("scripts/main.json", IdA).Script("act1/a.json", IdB), out var report);

                AssertTrue(!AssetDatabase.IsValidFolder(SyncOutput + "/scripts/act") &&
                    !Directory.Exists(SyncOutput + "/scripts/act"), "a folder a move and a removal emptied goes");
                AssertTrue(EditorStubs.HasCall("DeleteAsset:" + SyncOutput + "/scripts/act"),
                    "through the AssetDatabase");
                AssertTrue(!AssetDatabase.IsValidFolder(SyncOutput + "/deep/er") &&
                    !AssetDatabase.IsValidFolder(SyncOutput + "/deep"), "emptied folders go bottom up");
                AssertTrue(AssetDatabase.IsValidFolder(SyncOutput + "/scripts"),
                    "a folder still holding an asset stays");
                AssertTrue(AssetDatabase.IsValidFolder(SyncOutput + "/old") &&
                    File.Exists(SyncOutput + "/old/readme.txt"),
                    "and one holding a file of the user's");
                AssertTrue(AssetDatabase.IsValidFolder(SyncOutput), "the output folder stays");
                AssertEqual(3, report.Removed.Count, "three removals");
            }
        }

        // ---- At run time ----
        //
        // What a game makes of what the syncs left. A script deleted in StoryFlow Editor that something still uses is
        // kept with a mark that makes starting it refuse, and the sync that brings it back clears the mark. A component
        // whose script asset is gone says so instead of playing the startup script. An old script path, and a character
        // key a save holds from before a move, still find the item that moved, through the aliases on the project
        // asset. Each test syncs as above, then plays the project through StoryFlowManager and StoryFlowComponent.

        /// <summary>Where the component a test starts its dialogues on is in its scene.</summary>
        private const string Guard = "Level/NPCs/Guard";

        // Two characters that swap keys.
        private const string CharacterA = "da_chara0003";
        private const string CharacterB = "da_charb0004";

        private static void RemovedScriptRefusesToStart()
        {
            using (var sync = new SyncFixture())
            {
                EditorStubs.VersionControlActive = true;
                sync.Sync(new SyncBuild { Modified = LastExport }.Script("scripts/main.json", IdA, line: "main")
                    .Script("scripts/side.json", IdB, line: "side"));
                string side = SyncOutput + "/scripts/side.asset";
                var script = AssetDatabase.LoadAssetAtPath<StoryFlowScriptAsset>(side);
                string certified = script.ImportedSourceHash;
                sync.UserSceneUses(side);
                EditorStubs.Calls.Clear();

                var deleted = new SyncBuild().Script("scripts/main.json", IdA, line: "main");
                var project = sync.Sync(deleted, out var report);

                AssertTrue(script.RemovedFromStoryFlowEditor, "a deleted script something still uses is kept marked");
                AssertTrue(!project.GetScriptByPath("scripts/main.json").RemovedFromStoryFlowEditor,
                    "a current one is not");
                int checkout = EditorStubs.Calls.IndexOf("MakeEditable:" + side);
                int write = EditorStubs.Calls.IndexOf("SaveAssetIfDirty:" + side);
                AssertTrue(checkout >= 0 && checkout < write,
                    "the mark is written as the import writes an asset, checked out first");
                AssertTrue(script.ImportedSourceHash.Length > 0 && script.ImportedSourceHash != certified,
                    "and certified, though nothing else about the asset changed");
                AssertTrue(!report.HasFailures, "with no failure: " + string.Join("|", report.Failures));

                string refusal = "The script scripts/side.json was deleted in StoryFlow Editor, but " + Guard +
                    " still uses it. Choose another script or restore it in StoryFlow Editor.";
                SetManagerProject(project);
                try
                {
                    var component = Holder(Guard);
                    var errors = new List<string>();
                    component.OnError += errors.Add;
                    bool started = false;
                    component.OnDialogueStarted += () => started = true;

                    component.Script = script;
                    component.StartDialogue();
                    AssertEqual(refusal, string.Join("|", errors),
                        "starting it refuses, naming the script and its holder");
                    AssertTrue(sync.Errors.Contains("[StoryFlow] " + refusal), "as a console error");
                    AssertTrue(!started && !component.IsDialogueActive(), "and nothing plays");

                    component.StartDialogue(script);
                    AssertEqual(refusal + "|" + refusal, string.Join("|", errors), "so does starting it by reference");
                    AssertTrue(!started && !component.IsDialogueActive(), "and still nothing plays");

                    component.StartDialogue("scripts/main.json");
                    component.StartDialogue(script);
                    AssertEqual(3, errors.Count, "refused while another dialogue runs");
                    AssertTrue(component.IsDialogueActive() && component.GetCurrentDialogue()?.Text == "main",
                        "which goes on");
                    component.StopDialogue();
                }
                finally
                {
                    ClearManager();
                }

                // Still used at the next sync of the same build, which finds the mark already there
                EditorStubs.Calls.Clear();
                sync.Sync(deleted);
                AssertTrue(script.RemovedFromStoryFlowEditor, "it stays marked");
                AssertEqual(0, EditorStubs.CountCalls("SaveAssetIfDirty:" + side), "with nothing to write");
            }
        }

        /// <summary>What a kept script's line adds when its mark could not be written.</summary>
        private const string NotMarked =
            " Its file could not be written, so starting it still plays its old content instead of refusing.";

        private static void EveryKeptDeletedScriptIsMarked()
        {
            using (var sync = new SyncFixture())
            {
                sync.Sync(new SyncBuild { Modified = LastExport }.Script("scripts/main.json", IdA)
                    .Script("scripts/used.json", IdB).Script("scripts/vetoed.json", IdC)
                    .Script("scripts/locked.json", IdD).Script("scripts/moved.json", IdE));
                string used = SyncOutput + "/scripts/used.asset";
                string vetoed = SyncOutput + "/scripts/vetoed.asset";
                string locked = SyncOutput + "/scripts/locked.asset";
                string moved = SyncOutput + "/scripts/moved.asset";
                sync.UserSceneUses(used);
                // A processor refuses vetoed's removal, and locked is read-only with no version control
                EditorStubs.RefusedDeletes.Add(vetoed);
                SetReadOnly(locked, true);
                // moved moves, but its asset can't follow: the scene holds the copy left behind
                EditorStubs.RefusedMoves.Add(moved);
                sync.UserSceneUses(moved);

                sync.Sync(new SyncBuild().Script("scripts/main.json", IdA).Script("act1/moved.json", IdE),
                    out var report);

                AssertTrue(Marked(used), "kept because a scene uses it, a deleted script is marked removed");
                AssertTrue(Marked(vetoed), "so is one whose removal was refused");
                AssertTrue(!Marked(locked) && IsReadOnly(locked),
                    "a read-only one is not, since its file can't be written: it is never forced");
                AssertTrue(report.Kept.Contains("Kept " + locked + ": it was deleted in StoryFlow Editor, but its " +
                    "file is read-only." + NotMarked), "its line says so: " + string.Join("|", report.Kept));
                AssertTrue(!report.HasFailures,
                    "which is no failure of the import: " + string.Join("|", report.Failures));
                AssertTrue(File.Exists(moved) && Marked(moved),
                    "so is a kept copy of a script the build still has, which would play the script's old content");
                AssertEqual("act1/moved.json", LivePathOf(moved), "with the path its script has now");
                AssertTrue(string.IsNullOrEmpty(LivePathOf(used)) && string.IsNullOrEmpty(LivePathOf(vetoed)),
                    "while a deleted script's mark names none");
            }
        }

        private static void KeptCopyOfAMovedScriptNamesWhereItIs()
        {
            using (var sync = new SyncFixture())
            {
                sync.Sync(new SyncBuild { Modified = LastExport }.Script("scripts/main.json", IdA, line: "main")
                    .Script("scripts/moved.json", IdE, line: "old"));
                string moved = SyncOutput + "/scripts/moved.asset";
                string place = SyncOutput + "/act1/moved.asset";
                var copy = AssetDatabase.LoadAssetAtPath<StoryFlowScriptAsset>(moved);
                string guid = AssetDatabase.AssetPathToGUID(moved);
                sync.UserSceneUses(moved);
                // The script moves, but its asset can't follow: the import makes it anew, and the scene holds the copy
                EditorStubs.RefusedMoves.Add(moved);
                var build = new SyncBuild().Script("scripts/main.json", IdA, line: "main")
                    .Script("act1/moved.json", IdE, line: "new");
                var project = sync.Sync(build, out var report);

                AssertTrue(copy.RemovedFromStoryFlowEditor, "the kept copy is marked");
                AssertEqual("act1/moved.json", copy.LiveScriptPath, "with the path its script has now");
                AssertTrue(report.Kept.Exists(line =>
                        line.StartsWith("Kept " + moved + ": ", StringComparison.Ordinal) &&
                        !line.EndsWith(NotMarked, StringComparison.Ordinal)),
                    "listed, its mark written: " + string.Join("|", report.Kept));
                SetManagerProject(project);
                try
                {
                    var component = Holder(Guard);
                    var errors = new List<string>();
                    component.OnError += errors.Add;
                    component.Script = copy;
                    component.StartDialogue();
                    AssertEqual(Guard + " uses an older copy of the script scripts/moved.json, now at " +
                        "act1/moved.json. Choose that script instead.", string.Join("|", errors),
                        "starting it says where its script is now, not that it was deleted");
                    AssertTrue(!component.IsDialogueActive(), "and plays nothing old");
                }
                finally
                {
                    ClearManager();
                }

                // The same build again: the mark is there already
                EditorStubs.Calls.Clear();
                sync.Sync(build);
                AssertEqual(0, EditorStubs.CountCalls("SaveAssetIfDirty:" + moved), "so nothing is written");

                // The script moves on, to act2: the kept copy's mark follows it, written again
                EditorStubs.Calls.Clear();
                build = new SyncBuild().Script("scripts/main.json", IdA, line: "main")
                    .Script("act2/moved.json", IdE, line: "new");
                sync.Sync(build);
                place = SyncOutput + "/act2/moved.asset";
                AssertEqual("act2/moved.json", copy.LiveScriptPath, "the mark names where the script is now");
                AssertEqual(1, EditorStubs.CountCalls("SaveAssetIfDirty:" + moved), "written once");

                // A move it can't write, its file read-only with no version control: it names what its file holds
                SetReadOnly(moved, true);
                sync.Sync(new SyncBuild().Script("scripts/main.json", IdA, line: "main")
                    .Script("act3/moved.json", IdE, line: "new"));
                AssertTrue(copy.RemovedFromStoryFlowEditor && copy.LiveScriptPath == "act2/moved.json",
                    "a refused rewrite leaves the mark as its file holds it: " + copy.LiveScriptPath);
                SetReadOnly(moved, false);
                sync.Sync(build);
                AssertEqual("act2/moved.json", copy.LiveScriptPath, "back at act2, as the file says");

                // The current copy is deleted by hand: the kept one carries its script again, and the import clears
                // the mark as it writes the script into it
                AssertTrue(AssetDatabase.DeleteAsset(place), "the user deletes the current copy");
                EditorStubs.RefusedMoves.Clear();
                project = sync.Sync(build);
                AssertEqual(place, AssetDatabase.GUIDToAssetPath(guid), "the kept copy moves to its script's path");
                AssertTrue(!copy.RemovedFromStoryFlowEditor && string.IsNullOrEmpty(copy.LiveScriptPath),
                    "unmarked, the path its mark named cleared with it");
                SetManagerProject(project);
                try
                {
                    var component = Holder(Guard);
                    component.Script = copy;
                    component.StartDialogue();
                    AssertEqual("new", component.GetCurrentDialogue()?.Text, "the scene's copy plays the script now");
                }
                finally
                {
                    ClearManager();
                }
            }
        }

        private static void DeletedScriptKeptWhilePlayingIsMarked()
        {
            using (var sync = new SyncFixture())
            {
                sync.Sync(new SyncBuild { Modified = LastExport }.Script("scripts/main.json", IdA, line: "main")
                    .Script("scripts/side.json", IdB, line: "side"));
                string side = SyncOutput + "/scripts/side.asset";
                EditorApplication.isPlayingOrWillChangePlaymode = true;

                var project = sync.Sync(new SyncBuild().Script("scripts/main.json", IdA, line: "main"));

                AssertTrue(File.Exists(side), "its removal waits while the editor plays");
                AssertTrue(Marked(side), "but it is marked removed at once");
                SetManagerProject(project);
                try
                {
                    var component = Holder(Guard);
                    var errors = new List<string>();
                    component.OnError += errors.Add;
                    component.StartDialogue(AssetDatabase.LoadAssetAtPath<StoryFlowScriptAsset>(side));
                    AssertTrue(errors.Count == 1 && !component.IsDialogueActive(),
                        "so the game playing now can't start it: " + string.Join("|", errors));
                }
                finally
                {
                    ClearManager();
                }
            }
        }

        private static void DeletedScriptKeptBeforeTheImportIsMarked()
        {
            using (var sync = new SyncFixture())
            {
                sync.Sync(new SyncBuild { Modified = LastExport }.Script("scripts/a.json", IdA)
                    .Script("scripts/b.json", IdB).Script("scripts/main.json", IdE));
                string a = SyncOutput + "/scripts/a.asset";
                string b = SyncOutput + "/scripts/b.asset";
                // A processor refuses to move a aside from the path a new script c takes
                EditorStubs.RefusedMoves.Add(a);

                var project = sync.Sync(new SyncBuild().Script("scripts/a.json", IdC).Script("scripts/main.json", IdE),
                    out var report);

                AssertTrue(ReferenceEquals(null, project.GetScriptByPath("scripts/a.json")),
                    "c is not imported over a's asset");
                AssertTrue(Marked(a), "a's asset, kept where it could not be moved aside, is marked removed");
                AssertTrue(report.Kept.Exists(line => line.StartsWith("Kept " + a + ": ", StringComparison.Ordinal) &&
                        !line.EndsWith(NotMarked, StringComparison.Ordinal)),
                    "and listed: " + string.Join("|", report.Kept));
                AssertTrue(File.Exists(b) && Marked(b),
                    "b, kept because this sync could not import every script, is marked too");
            }
        }

        private static void KeptMarkSurvivesARefusedRewrite()
        {
            using (var sync = new SyncFixture())
            {
                sync.Sync(new SyncBuild { Modified = LastExport }.Script("scripts/main.json", IdA)
                    .Script("scripts/side.json", IdB));
                string side = SyncOutput + "/scripts/side.asset";
                var script = AssetDatabase.LoadAssetAtPath<StoryFlowScriptAsset>(side);
                sync.UserSceneUses(side);
                var deleted = new SyncBuild().Script("scripts/main.json", IdA);
                sync.Sync(deleted);
                AssertTrue(script.RemovedFromStoryFlowEditor, "a deleted script still used is kept marked");
                string Note(StoryFlowImportReport report) => report.Kept.Find(line =>
                    line.StartsWith("Kept " + side + ": ", StringComparison.Ordinal) &&
                    line.EndsWith(NotMarked, StringComparison.Ordinal));

                // A plugin upgrade that changes how scripts are parsed rewrites what the import parses: nothing of a
                // kept asset
                EditorStubs.Calls.Clear();
                StoryFlowImporter.ParseSchemaVersionForTests = "test-next";
                try
                {
                    sync.Sync(deleted);
                }
                finally
                {
                    StoryFlowImporter.ParseSchemaVersionForTests = null;
                }
                AssertEqual(0, EditorStubs.CountCalls("SaveAssetIfDirty:" + side),
                    "a new parse schema leaves it alone");

                // A forced import rewrites the kept asset too, whose file is read-only now with no version control
                SetReadOnly(side, true);
                sync.Sync(deleted, SyncOutput, out var report, force: true);
                AssertTrue(script.RemovedFromStoryFlowEditor && IsReadOnly(side),
                    "the refused rewrite leaves the mark its file holds and the file as it was");
                AssertEqual(null, Note(report), "its line does not say the mark could not be set");
                AssertTrue(!report.HasFailures, "and the import has no failure: " + string.Join("|", report.Failures));

                // A save that fails once the asset is dirty: a later Save Project must write the mark, not take it off
                SetReadOnly(side, false);
                EditorStubs.WriteFailurePaths.Add(side);
                sync.Sync(deleted, SyncOutput, out report, force: true);
                AssertTrue(EditorUtility.IsDirty(script) && script.RemovedFromStoryFlowEditor,
                    "a failed save leaves the asset dirty and still marked");
                AssertEqual(null, Note(report), "and its line as it was");
            }
        }

        /// <summary>True when the script asset at path holds the removed mark.</summary>
        private static bool Marked(string path)
        {
            return AssetDatabase.LoadAssetAtPath<StoryFlowScriptAsset>(path)?.RemovedFromStoryFlowEditor == true;
        }

        /// <summary>The path the removed mark of the script asset at path names, its script's now.</summary>
        private static string LivePathOf(string path)
        {
            return AssetDatabase.LoadAssetAtPath<StoryFlowScriptAsset>(path)?.LiveScriptPath;
        }

        private static void RestoredScriptClearsMark()
        {
            using (var sync = new SyncFixture())
            {
                var whole = new SyncBuild { Modified = LastExport }.Script("scripts/main.json", IdA, line: "main")
                    .Script("scripts/side.json", IdB, line: "side");
                sync.Sync(whole);
                string side = SyncOutput + "/scripts/side.asset";
                var script = AssetDatabase.LoadAssetAtPath<StoryFlowScriptAsset>(side);
                string guid = AssetDatabase.AssetPathToGUID(side);
                sync.UserSceneUses(side);
                sync.Sync(new SyncBuild().Script("scripts/main.json", IdA, line: "main"));
                AssertTrue(script.RemovedFromStoryFlowEditor,
                    "deleted in StoryFlow Editor, the used script is kept marked");
                EditorStubs.Calls.Clear();

                // Restored in StoryFlow Editor at its path, which gives it its id back
                whole.Modified = NextExport;
                var project = sync.Sync(whole, out var report);

                AssertTrue(!script.RemovedFromStoryFlowEditor, "the sync that brings its id back clears the mark");
                AssertTrue(ReferenceEquals(script, project.GetScriptByPath("scripts/side.json")),
                    "and the script takes its kept asset back");
                AssertEqual(guid, AssetDatabase.AssetPathToGUID(side), "under its GUID, which the scene holds");
                AssertEqual(0, EditorStubs.CountCalls("CreateAsset:" + side), "the import makes no new one");
                AssertEqual(1, EditorStubs.CountCalls("SaveAssetIfDirty:" + side),
                    "and writes it, though the script's text is what it was before it was deleted");
                var entry = FindEntry(project.OwnedEntries, IdB);
                AssertTrue(entry != null && !entry.Pending && entry.Guid == guid,
                    "the record carries it on, no longer pending");
                AssertEqual(0, report.Kept.Count + report.Removed.Count, "nothing is kept or removed");

                SetManagerProject(project);
                try
                {
                    var component = Holder(Guard);
                    component.Script = script;
                    component.StartDialogue();
                    AssertEqual("side", component.GetCurrentDialogue()?.Text, "the scene's component plays it again");
                }
                finally
                {
                    ClearManager();
                }
            }
        }

        private static void MissingScriptLogsInsteadOfStartup()
        {
            using (var sync = new SyncFixture())
            {
                sync.Sync(new SyncBuild { Modified = LastExport }.Script("scripts/main.json", IdA, line: "main")
                    .Script("scripts/side.json", IdB, line: "side"));
                var side = AssetDatabase.LoadAssetAtPath<StoryFlowScriptAsset>(SyncOutput + "/scripts/side.asset");
                // Deleted in StoryFlow Editor while the scene holding it was not saved, so the sync saw no use of it
                var project = sync.Sync(new SyncBuild().Script("scripts/main.json", IdA, line: "main"));
                AssertTrue(side == null && !ReferenceEquals(side, null),
                    "its asset is gone, and a reference to it says it is null");

                SetManagerProject(project);
                try
                {
                    var component = Holder(Guard);
                    var errors = new List<string>();
                    component.OnError += errors.Add;
                    component.Script = side;
                    component.StartDialogue();
                    string missing = Guard + " has no script assigned.";
                    AssertEqual(missing, string.Join("|", errors), "a component whose script asset is gone says so");
                    AssertTrue(sync.Errors.Contains("[StoryFlow] " + missing), "as a console error");
                    AssertTrue(!component.IsDialogueActive(), "rather than play the startup script");

                    // A field left empty still means the startup script, as before
                    var narrator = Holder("Level/Narrator");
                    narrator.StartDialogue();
                    AssertEqual("main", narrator.GetCurrentDialogue()?.Text,
                        "a component with no script plays the startup script");
                    narrator.StopDialogue();

                    // So does the stand-in the editor keeps in a field never assigned, which says it is null too
                    var unassigned = ScriptableObject.CreateInstance<StoryFlowScriptAsset>();
                    unassigned.GoneForTests(unassignedField: true);
                    narrator.Script = unassigned;
                    narrator.StartDialogue();
                    AssertEqual("main", narrator.GetCurrentDialogue()?.Text,
                        "and so does one the editor left unassigned");
                    narrator.StopDialogue();
                    AssertEqual(1, sync.Errors.FindAll(line => line.EndsWith(" has no script assigned.",
                        StringComparison.Ordinal)).Count, "only the gone one is reported");
                }
                finally
                {
                    ClearManager();
                }
            }
        }

        private static void MissingScriptIsReportedAtBuildTime()
        {
            // A player build writes a reference to a missing asset as none, so only the editor can still tell
            var gone = ScriptableObject.CreateInstance<StoryFlowScriptAsset>();
            gone.GoneForTests();
            var standIn = ScriptableObject.CreateInstance<StoryFlowScriptAsset>();
            standIn.GoneForTests(unassignedField: true);
            var guard = Holder("NPCs/Guard");
            guard.Script = gone;
            var extra = Holder("Crowd/Extra");
            extra.Script = standIn;
            var keeper = Holder("Shop/Keeper");
            keeper.Script = ScriptableObject.CreateInstance<StoryFlowScriptAsset>();

            var errors = StoryFlowMissingScripts.BuildErrors("Assets/Scenes/Level.unity",
                new[] { guard, Holder("Narrator"), extra, keeper });

            AssertEqual("[StoryFlow] Build check, Assets/Scenes/Level.unity: NPCs/Guard has no script assigned.",
                string.Join("|", errors),
                "one error, for the component whose script asset is gone, naming the scene and the component's place");
        }

        private static void OldPathStartsMovedScript()
        {
            using (var sync = new SyncFixture())
            {
                sync.Sync(new SyncBuild { Modified = LastExport }.Script("scripts/main.json", IdA, line: "main")
                    .Script("scripts/intro.json", IdB, line: "intro"));
                // intro moves to act1, while legacy's Run Script still names its old path, as a game's own code may
                var project = sync.Sync(new SyncBuild().Script("scripts/main.json", IdA, line: "main")
                    .Script("act1/intro.json", IdB, line: "intro")
                    .Script("scripts/legacy.json", IdC, runs: "scripts/intro.json"));
                AssertEqual("act1/intro.json", AliasTo(project.ScriptAliases, "scripts/intro.json"),
                    "the sync left an alias from intro's old path");
                string moved = "[StoryFlow] Script \"scripts/intro.json\" moved to \"act1/intro.json\" in StoryFlow " +
                    "Editor. The old path still finds it, but update the reference to the new path.";
                int Warned() => sync.Warnings.FindAll(line => line == moved).Count;

                StartPlaying();
                SetManagerProject(project);
                try
                {
                    var component = Holder(Guard);
                    var errors = new List<string>();
                    component.OnError += errors.Add;
                    component.StartDialogue("scripts/intro.json");
                    AssertEqual("intro", component.GetCurrentDialogue()?.Text, "the old path starts the moved script");
                    AssertEqual(1, Warned(), "with a warning naming both paths");
                    component.StopDialogue();

                    // The same old path again, from another component, the manager and a Run Script: the run has warned
                    var narrator = Holder("Level/Narrator");
                    narrator.StartDialogue("scripts/intro.json");
                    AssertEqual("intro", narrator.GetCurrentDialogue()?.Text,
                        "another component starts it the same way");
                    narrator.StopDialogue();
                    AssertTrue(ReferenceEquals(project.GetScriptByPath("act1/intro.json"),
                            StoryFlowManager.Instance.GetScript("scripts/intro.json")),
                        "the manager finds it by the old path");
                    component.StartDialogue("scripts/legacy.json");
                    AssertEqual("intro", component.GetCurrentDialogue()?.Text,
                        "a Run Script naming the old path reaches it");
                    component.StopDialogue();
                    AssertEqual(1, Warned(), "one warning a game run, not one a lookup");
                    AssertEqual(0, errors.Count, "and no error: " + string.Join("|", errors));

                    AssertTrue(ReferenceEquals(null, project.GetScriptByPath("Scripts/Intro.json")),
                        "an old path is matched as a script's own path is, case included");
                    var listed = StoryFlowManager.Instance.GetAllScriptPaths();
                    listed.Sort(StringComparer.Ordinal);
                    AssertEqual("act1/intro.json|scripts/legacy.json|scripts/main.json", string.Join("|", listed),
                        "the scripts listed are only the current ones");

                    // The next game run, which Unity starts by resetting what a run keeps, with domain reload off too
                    StartPlaying();
                    component.StartDialogue("scripts/intro.json");
                    component.StopDialogue();
                    AssertEqual(2, Warned(), "the next run warns again");
                }
                finally
                {
                    ClearManager();
                }
            }
        }

        private static void RotatedAliasNeverRevives()
        {
            using (var sync = new SyncFixture())
            {
                sync.Sync(new SyncBuild { Modified = LastExport }.Script("scripts/main.json", IdA, line: "main")
                    .Script("scripts/intro.json", IdB, line: "old intro")
                    .Script("scripts/intro_new.json", IdC, line: "new intro"));
                // One sync renames intro to intro_old and intro_new to intro
                var project = sync.Sync(new SyncBuild().Script("scripts/main.json", IdA, line: "main")
                    .Script("scripts/intro_old.json", IdB, line: "old intro")
                    .Script("scripts/intro.json", IdC, line: "new intro"));
                AssertEqual("scripts/intro_old.json", AliasTo(project.ScriptAliases, "scripts/intro.json"),
                    "the rotation leaves an alias from intro, inert while the new intro holds the path");

                // The next sync deletes the script now at intro
                project = sync.Sync(new SyncBuild().Script("scripts/main.json", IdA, line: "main")
                    .Script("scripts/intro_old.json", IdB, line: "old intro"));

                AssertTrue(ReferenceEquals(null, project.GetScriptByPath("scripts/intro.json")),
                    "the deleted script's path finds nothing, not the old intro");
                StartPlaying();
                SetManagerProject(project);
                try
                {
                    var component = Holder(Guard);
                    var errors = new List<string>();
                    component.OnError += errors.Add;
                    component.StartDialogue("scripts/intro.json");
                    AssertEqual("Cannot start dialogue: script not found at path \"scripts/intro.json\".",
                        string.Join("|", errors), "starting it says the script is not found");
                    AssertTrue(!component.IsDialogueActive(), "and nothing plays");
                    AssertEqual(0, sync.Warnings.FindAll(line => line.Contains(" moved to ")).Count,
                        "with no warning that it moved");
                }
                finally
                {
                    ClearManager();
                }
            }
        }

        private static void ScriptEventsNameTheCurrentPath()
        {
            using (var sync = new SyncFixture())
            {
                sync.Sync(new SyncBuild { Modified = LastExport }.Script("scripts/main.json", IdA, line: "main")
                    .Script("scripts/intro.json", IdB, ends: true));
                // intro moves to act1, while legacy's Run Script still names its old path
                var project = sync.Sync(new SyncBuild().Script("scripts/main.json", IdA, line: "main")
                    .Script("act1/intro.json", IdB, ends: true)
                    .Script("scripts/legacy.json", IdC, runs: "scripts/intro.json"));

                StartPlaying();
                SetManagerProject(project);
                try
                {
                    var component = Holder(Guard);
                    var started = new List<string>();
                    var ended = new List<string>();
                    component.OnScriptStarted += started.Add;
                    component.OnScriptEnded += ended.Add;
                    component.StartDialogue("scripts/legacy.json");

                    AssertEqual("scripts/legacy.json|act1/intro.json", string.Join("|", started),
                        "a Run Script naming the old path starts the script under the path it has now");
                    AssertEqual("act1/intro.json", string.Join("|", ended),
                        "and ends it under the same path, so a host pairing the two by path finds the pair");

                    started.Clear();
                    component.StartDialogue("scripts/intro.json");
                    AssertEqual("act1/intro.json", string.Join("|", started),
                        "starting the old path directly names the current path too");
                }
                finally
                {
                    ClearManager();
                }
            }
        }

        private static void RealScriptWinsOverAnAlias()
        {
            // A swap leaves an alias each way while both paths hold scripts, and an alias can lead to a script that is
            // gone since
            var project = ScriptableObject.CreateInstance<StoryFlowProjectAsset>();
            var a = ScriptableObject.CreateInstance<StoryFlowScriptAsset>();
            var b = ScriptableObject.CreateInstance<StoryFlowScriptAsset>();
            project.SetScriptReferences(new List<StoryFlowProjectAsset.ScriptReference>
            {
                new StoryFlowProjectAsset.ScriptReference { Path = "scripts/a.json", Asset = a },
                new StoryFlowProjectAsset.ScriptReference { Path = "scripts/b.json", Asset = b }
            });
            project.ScriptAliases.Add(Alias("scripts/a.json", "scripts/b.json"));
            project.ScriptAliases.Add(Alias("scripts/b.json", "scripts/a.json"));
            project.ScriptAliases.Add(Alias("scripts/gone.json", "scripts/nowhere.json"));
            var warnings = new List<string>();
            Debug.OnWarning += message => warnings.Add(message?.ToString());
            try
            {
                StartPlaying();
                AssertTrue(ReferenceEquals(a, project.GetScriptByPath("scripts/a.json")),
                    "a path a script has finds that script, not the one its alias leads to");
                AssertTrue(ReferenceEquals(b, project.GetScriptByPath("scripts/b.json")), "the other way too");
                AssertTrue(ReferenceEquals(null, project.GetScriptByPath("scripts/gone.json")),
                    "an alias to a script no longer there finds nothing");
                AssertEqual(0, warnings.Count, "and none of them warns");
            }
            finally
            {
                Debug.ClearHandlers();
            }
        }

        private static void OldCharacterPathFindsMovedCharacter()
        {
            using (var sync = new SyncFixture())
            {
                sync.Sync(new SyncBuild { Modified = LastExport }.Script("scripts/main.json", IdA, line: "main")
                    .Character(Hero, "characters/hero.sfc", coins: 7));
                var project = sync.Sync(new SyncBuild().Script("scripts/main.json", IdA, line: "main")
                    .Character(Hero, "characters/heroes/hero.sfc", coins: 7));
                AssertEqual("characters/heroes/hero.sfc", AliasTo(project.CharacterAliases, "characters/hero.sfc"),
                    "the sync left an alias from the hero's old path");
                string moved = "[StoryFlow] Character \"characters/hero.sfc\" moved to " +
                    "\"characters/heroes/hero.sfc\" in StoryFlow Editor. The old path still finds it, but update the " +
                    "reference to the new path.";
                int Warned() => sync.Warnings.FindAll(line => line == moved).Count;

                StartPlaying();
                SetManagerProject(project);
                try
                {
                    var manager = StoryFlowManager.Instance;
                    var component = Holder(Guard);
                    AssertEqual(7, component.GetCharacterVariable("characters/hero.sfc", "Coins")?.GetInt() ?? -1,
                        "the old path reads the moved character");
                    AssertEqual(1, Warned(), "with a warning naming both paths");

                    // Spelled as the export writes record keys: the old path goes through the lookup's own normalizing
                    component.SetCharacterVariable("Characters\\Hero.sfc", "Coins", StoryFlowVariant.Int(9));
                    AssertEqual(9, Coins(manager, Hero), "and writes it, spelled any way the lookup takes");
                    AssertTrue(ReferenceEquals(manager.GetCharacterById(Hero, out _),
                        component.GetCharacter("characters/hero.sfc")), "and gives its live record");
                    var asset = project.GetCharacterAsset("characters/hero.sfc");
                    AssertTrue(asset != null &&
                        ReferenceEquals(asset, project.GetCharacterAsset("characters/heroes/hero.sfc")),
                        "the project gives the moved character's asset for the old path");

                    // During a dialogue, whose own tables the lookup goes through
                    component.StartDialogue();
                    AssertTrue(component.IsDialogueActive(), "a dialogue is running");
                    AssertEqual(9, component.GetCharacterVariable("characters/hero.sfc", "Coins")?.GetInt() ?? -1,
                        "the old path reads it during a dialogue");
                    component.StopDialogue();
                    AssertEqual(1, Warned(), "one warning a game run, not one a lookup");

                    StartPlaying();
                    component.GetCharacterVariable("characters/hero.sfc", "Coins");
                    AssertEqual(2, Warned(), "the next run warns again");
                }
                finally
                {
                    ClearManager();
                }
            }
        }

        private static void RealCharacterWinsOverAnAlias()
        {
            using (var sync = new SyncFixture())
            {
                var project = sync.Sync(new SyncBuild().Script("scripts/main.json", IdA)
                    .Character(CharacterA, "characters/a.sfc", coins: 1)
                    .Character(CharacterB, "characters/b.sfc", coins: 2));
                // a and b swapped paths, leaving an alias each way. An alias can also lead to a character that is
                // gone since.
                project.CharacterAliases.Add(Alias("characters/a.sfc", "characters/b.sfc"));
                project.CharacterAliases.Add(Alias("characters/b.sfc", "characters/a.sfc"));
                project.CharacterAliases.Add(Alias("characters/gone.sfc", "characters/nowhere.sfc"));

                StartPlaying();
                SetManagerProject(project);
                try
                {
                    var component = Holder(Guard);
                    AssertEqual(1, component.GetCharacterVariable("characters/a.sfc", "Coins")?.GetInt() ?? -1,
                        "a path a character has finds that character, not the one its alias leads to");
                    AssertEqual(2, component.GetCharacterVariable("characters/b.sfc", "Coins")?.GetInt() ?? -1,
                        "the other way too");
                    AssertTrue(ReferenceEquals(project.Characters["characters/a.sfc"],
                        project.GetCharacterAsset("characters/a.sfc")), "and so does the project's own lookup");
                    AssertTrue(component.GetCharacter("characters/gone.sfc") == null &&
                        project.GetCharacterAsset("characters/gone.sfc") == null,
                        "an alias to a character no longer there finds nothing");
                    AssertEqual(0, sync.Warnings.FindAll(line => line.Contains(" moved to ")).Count,
                        "and nothing warns of a move");
                }
                finally
                {
                    ClearManager();
                }
            }
        }

        private static void LookupsByPathAllocateNothingOnAHit()
        {
            using (var sync = new SyncFixture())
            {
                var project = sync.Sync(new SyncBuild().Script("scripts/main.json", IdA)
                    .Character(Hero, "characters/hero.sfc", coins: 7));
                // An alias of each kind, which a lookup that finds its item must not go near
                project.ScriptAliases.Add(Alias("scripts/old.json", "scripts/main.json"));
                project.CharacterAliases.Add(Alias("characters/old.sfc", "characters/hero.sfc"));
                SetManagerProject(project);
                try
                {
                    var component = Holder(Guard);
                    // Game code polls these, so a lookup that finds its item allocates nothing
                    long Allocated(Action lookup)
                    {
                        long least = long.MaxValue;
                        for (int round = 0; round < 3; round++)
                        {
                            lookup();
                            long before = GC.GetAllocatedBytesForCurrentThread();
                            for (int call = 0; call < 100; call++) lookup();
                            least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
                        }
                        return least;
                    }
                    AssertEqual(0L, Allocated(() => project.GetScriptByPath("scripts/main.json")),
                        "a script found at its path");
                    AssertEqual(0L, Allocated(() => project.GetCharacterAsset("characters/hero.sfc")),
                        "a character's asset found at its key");
                    AssertEqual(0L, Allocated(() => component.GetCharacter("characters/hero.sfc")),
                        "a component's lookup by path, through the one resolution point");
                }
                finally
                {
                    ClearManager();
                }
            }
        }

        private static void SaveWithOldCharacterKeyLoads()
        {
            using (var sync = new SyncFixture())
            {
                var project = sync.Sync(new SyncBuild { Modified = LastExport }.Script("scripts/main.json", IdA)
                    .Character(Hero, "characters/hero.sfc", coins: 7)
                    .Character(Villain, "characters/villain.sfc", coins: 1));
                string save;
                SetManagerProject(project);
                try
                {
                    // A player saves before the hero moves, once the story wrote its Coins, its name and its image
                    var manager = StoryFlowManager.Instance;
                    manager.SetCharacterVariableById(Hero, "Coins", StoryFlowVariant.Int(21));
                    manager.SetCharacterVariableById(Villain, "Coins", StoryFlowVariant.Int(3));
                    var hero = manager.GetCharacterById(Hero, out _);
                    hero.Name = "Saved Hero";
                    hero.NameKey = null;
                    hero.ImageAssetKey = "saved_image";
                    save = manager.ExportState();
                }
                finally
                {
                    ClearManager();
                }

                project = sync.Sync(new SyncBuild().Script("scripts/main.json", IdA)
                    .Character(Hero, "characters/heroes/hero.sfc", coins: 7)
                    .Character(Villain, "characters/villain.sfc", coins: 1));
                AssertEqual("characters/heroes/hero.sfc", AliasTo(project.CharacterAliases, "characters/hero.sfc"),
                    "the sync left an alias from the hero's old key");

                SetManagerProject(project);
                try
                {
                    var manager = StoryFlowManager.Instance;
                    int warnings = sync.Warnings.Count;
                    AssertTrue(manager.ImportState(save), "the save loads");
                    var hero = manager.GetCharacterById(Hero, out _);
                    AssertEqual(21, Coins(manager, Hero), "the hero's saved Coins load at its new key");
                    AssertEqual("Saved Hero", hero?.Name, "so does its saved name");
                    AssertEqual("saved_image", hero?.ImageAssetKey, "and its saved image");
                    AssertEqual(3, Coins(manager, Villain), "the villain, which did not move, loads at its own key");
                    AssertTrue(!manager.GetCharacterPaths().Contains("characters/hero.sfc"),
                        "nothing loads at the old key");
                    string put = "[StoryFlow] Loading the save put character \"characters/hero.sfc\" at " +
                        "\"characters/heroes/hero.sfc\", where it moved in StoryFlow Editor.";
                    AssertEqual(1, sync.Logs.FindAll(line => line == put).Count, "the log names both keys");
                    AssertEqual(warnings, sync.Warnings.Count,
                        "as a log line, not a warning: a save has nothing to update");

                    var keys = new List<string>();
                    foreach (var property in ((JObject)JObject.Parse(manager.ExportState())["characters"]).Properties())
                        keys.Add(property.Name);
                    keys.Sort(StringComparer.Ordinal);
                    AssertEqual("characters/heroes/hero.sfc|characters/villain.sfc", string.Join("|", keys),
                        "the next save writes the hero under its new key, in the same format");
                }
                finally
                {
                    ClearManager();
                }
            }
        }

        private static void SaveWithOldAndNewKeyLoadsTheNewOne()
        {
            using (var sync = new SyncFixture())
            {
                var project = sync.Sync(new SyncBuild().Script("scripts/main.json", IdA)
                    .Character(Hero, "characters/heroes/hero.sfc", coins: 7)
                    .Character(CharacterA, "characters/a.sfc", coins: 1)
                    .Character(CharacterB, "characters/b.sfc", coins: 2));
                // The hero moved from characters/hero.sfc, and a and b swapped keys, which leaves an alias each way
                project.CharacterAliases.Add(Alias("characters/hero.sfc", "characters/heroes/hero.sfc"));
                project.CharacterAliases.Add(Alias("characters/a.sfc", "characters/b.sfc"));
                project.CharacterAliases.Add(Alias("characters/b.sfc", "characters/a.sfc"));

                SetManagerProject(project);
                try
                {
                    var manager = StoryFlowManager.Instance;
                    var saves = new[]
                    {
                        SaveHolding(manager, ("characters/hero.sfc", 21), ("characters/heroes/hero.sfc", 30),
                            ("characters/a.sfc", 11), ("characters/b.sfc", 12)),
                        SaveHolding(manager, ("characters/b.sfc", 12), ("characters/a.sfc", 11),
                            ("characters/heroes/hero.sfc", 30), ("characters/hero.sfc", 21))
                    };
                    foreach (string save in saves)
                    {
                        manager.ResetRuntimeCharacters();
                        AssertTrue(manager.ImportState(save), "the save loads");
                        AssertEqual(30, Coins(manager, Hero),
                            "a save holding an old key and its new one loads the new one's entry, in either order");
                        AssertEqual(11, Coins(manager, CharacterA), "a saved key a character has loads at that key");
                        AssertEqual(12, Coins(manager, CharacterB), "so does its swap partner's");
                    }

                    // Also when the save does not hold the key its alias leads to: a real character always wins
                    manager.ResetRuntimeCharacters();
                    AssertTrue(manager.ImportState(SaveHolding(manager, ("characters/a.sfc", 11))),
                        "a save holding a alone loads");
                    AssertEqual(11, Coins(manager, CharacterA), "at a, the key a character has");
                    AssertEqual(2, Coins(manager, CharacterB), "not at b, where its alias leads");
                    AssertEqual(0, sync.Logs.FindAll(line =>
                            line.StartsWith("[StoryFlow] Loading the save put character", StringComparison.Ordinal))
                        .Count, "no saved character moves");
                }
                finally
                {
                    ClearManager();
                }
            }
        }

        private static void SavedKeysMovingToOneCharacterStayPut()
        {
            using (var sync = new SyncFixture())
            {
                var project = sync.Sync(new SyncBuild().Script("scripts/main.json", IdA)
                    .Character(Hero, "characters/c.sfc", coins: 7));
                // The hero moved from a to b, then to c: the aliases collapse, so a and b both lead to c
                project.CharacterAliases.Add(Alias("characters/a.sfc", "characters/c.sfc"));
                project.CharacterAliases.Add(Alias("characters/b.sfc", "characters/c.sfc"));

                SetManagerProject(project);
                try
                {
                    var manager = StoryFlowManager.Instance;
                    var saves = new[]
                    {
                        SaveHolding(manager, ("characters/a.sfc", 5), ("characters/b.sfc", 6)),
                        SaveHolding(manager, ("characters/b.sfc", 6), ("characters/a.sfc", 5))
                    };
                    foreach (string save in saves)
                    {
                        manager.ResetRuntimeCharacters();
                        AssertTrue(manager.ImportState(save), "the save loads");
                        AssertEqual(7, Coins(manager, Hero),
                            "two saved keys that lead to one character each stay at their own key, in either order");
                    }
                    AssertEqual(0, sync.Logs.FindAll(line =>
                            line.StartsWith("[StoryFlow] Loading the save put character", StringComparison.Ordinal))
                        .Count, "so neither moves");

                    manager.ResetRuntimeCharacters();
                    AssertTrue(manager.ImportState(SaveHolding(manager, ("characters/b.sfc", 6))),
                        "a save holding one of them loads");
                    AssertEqual(6, Coins(manager, Hero), "and that one moves to where it leads");
                }
                finally
                {
                    ClearManager();
                }
            }
        }

        // ---- Leftovers ----
        //
        // What imports from before the ownership record left in the output folder, which no sync can attribute: Clean
        // Up Leftovers (StoryFlowLeftovers) finds them by type and folder and pairs each with the current asset it is
        // an older copy of where it can. Its Remove takes away the unused ones, gives a used one whose pair nothing
        // uses that pair's place and content, and keeps the rest, a kept script marked removed. Every reconciling sync
        // counts them and names the command. Each test makes its leftovers the way they came about: syncs of builds
        // from an older StoryFlow Editor, which attribute nothing, then the first sync of a newer one, which adopts
        // only what its build has.

        private static void FindsLeftoversByTypeAndRecord()
        {
            using (var sync = new SyncFixture())
            {
                var project = sync.SyncBeforeTheRecord(new SyncBuild().Script("scripts/main.json", IdA)
                    .Script("scripts/side.json", IdB).Script("scripts/kept.json", IdC)
                    .Character(Hero, "characters/hero.sfc").Character(Villain, "characters/villain.sfc")
                    .DataAsset(Sword).DataAsset(Blade).Medium("images/old.png", Bytes(1)));
                AssertEqual("", Describe(StoryFlowLeftovers.Find(project)),
                    "what the project holds is no leftover, though no record lists it yet");

                // The first sync of a newer StoryFlow Editor adopts main, moved to act1, kept, the hero, the sword and
                // a new image. The next one deletes kept, which a scene uses, so the record keeps it pending.
                sync.Sync(new SyncBuild { Modified = LastExport }.Script("act1/main.json", IdA)
                    .Script("scripts/kept.json", IdC).Character(Hero, "characters/hero.sfc").DataAsset(Sword)
                    .Medium("images/new.png", Bytes(2)));
                sync.UserSceneUses(SyncOutput + "/scripts/kept.asset");
                project = sync.Sync(new SyncBuild().Script("act1/main.json", IdA)
                    .Character(Hero, "characters/hero.sfc").DataAsset(Sword).Medium("images/new.png", Bytes(2)));
                AssertTrue(FindEntry(project.OwnedEntries, IdC)?.Pending == true, "the record keeps kept, pending");
                // A script asset outside the output folder, and an asset of the user's own type inside it
                CreateStubScript("Assets/Elsewhere/stray.asset");
                EditorStubs.Register(new UnityEngine.Object { name = "notes" }, SyncOutput + "/notes.asset");

                var leftovers = StoryFlowLeftovers.Find(project);

                string image = SyncOutput + "/images/old.png";
                AssertEqual("Script " + SyncOutput + "/scripts/main.asset|Script " + SyncOutput +
                    "/scripts/side.asset|Character " + SyncOutput + "/characters/villain.asset|DataAsset " +
                    SyncOutput + "/DataAssets/" + Blade + ".asset|Media " + image, Describe(leftovers),
                    "the scripts, characters and Data Assets in the folder that neither the record nor the project " +
                    "holds, then the media the same way, by kind and path");
                AssertTrue(leftovers.TrueForAll(leftover => leftover.UsedBy.Count == 0 && leftover.PairedWith == null),
                    "nothing uses them and none has a pair");

                // A medium is listed only: Unity can't tell which of them earlier syncs copied
                var report = StoryFlowLeftovers.CleanUp(leftovers);
                AssertTrue(File.Exists(image), "Clean Up leaves the medium where it is");
                AssertEqual(4, report.Removed.Count,
                    "and removes the rest, which nothing uses: " + string.Join("|", report.Removed));
                AssertTrue(report.ReconcileLines().TrueForAll(line => !line.Contains(image)),
                    "saying nothing of the medium");
            }
        }

        private static void SkipsAnotherProjectsSubtree()
        {
            using (var sync = new SyncFixture())
            {
                // Another project synced into a folder inside this one's, and a script asset no sync made in a folder
                // whose name only starts like that one
                sync.Sync(new SyncBuild { ProjectId = OtherProjectId }.Script("scripts/b.json", IdB),
                    SyncOutput + "/Other", out _);
                CreateStubScript(SyncOutput + "/Other2/x.asset");

                var project = sync.Sync(new SyncBuild().Script("scripts/main.json", IdA), out var report);
                var leftovers = StoryFlowLeftovers.Find(project);

                AssertEqual("Script " + SyncOutput + "/Other2/x.asset", Describe(leftovers),
                    "the other project's folder holds its own assets, never this one's leftovers");
                AssertEqual(1, report.Leftovers, "nor does a sync count them");
            }
        }

        private static void FindsLeftoversInTheOldLayout()
        {
            using (var sync = new SyncFixture())
            {
                // The first release imported into Scripts, Characters and Media with SF_ names, beside an
                // SF_Project.asset that holds its scripts
                string oldProject = SyncOutput + "/SF_Project.asset";
                string oldScript = SyncOutput + "/Scripts/SF_main.asset";
                string oldCharacter = SyncOutput + "/Characters/SF_Char_hero.asset";
                string oldImage = SyncOutput + "/Media/Images/bg.png";
                // An older copy of the script the build has at act1/main.json, sharing no node id with it
                CreateStubScript(oldScript).ScriptPath = "act1/main.json";
                StubFolder(SyncOutput + "/Characters");
                AssetDatabase.CreateAsset(ScriptableObject.CreateInstance<StoryFlowCharacterAsset>(), oldCharacter);
                StubFolder(SyncOutput + "/Media/Images");
                File.WriteAllBytes(oldImage, Bytes(3));
                AssetDatabase.LoadAssetAtPath<Sprite>(oldImage);
                AssetDatabase.CreateAsset(ScriptableObject.CreateInstance<StoryFlowProjectAsset>(), oldProject);
                EditorStubs.AddDependency(oldProject, oldScript);

                var project = sync.Sync(new SyncBuild().Script("act1/main.json", IdA), out var report);
                var leftovers = StoryFlowLeftovers.Find(project);

                AssertEqual("Script " + oldScript + "|Character " + oldCharacter + "|Media " + oldImage,
                    Describe(leftovers), "found in the old folders under the old names, the old project asset in the " +
                    "output folder itself hiding none of them");
                var script = LeftoverAt(leftovers, oldScript);
                AssertEqual(oldProject, script != null ? string.Join("|", script.UsedBy) : null,
                    "the old project asset uses its script");
                AssertEqual(2, report.Leftovers, "the sync counts both");

                report = StoryFlowLeftovers.CleanUp(leftovers);

                AssertTrue(!File.Exists(oldCharacter) && !AssetDatabase.IsValidFolder(SyncOutput + "/Characters"),
                    "the unused character goes, and the folder it emptied");
                AssertTrue(File.Exists(oldScript) && Marked(oldScript),
                    "the script the old project asset holds stays, marked removed");
                AssertEqual("act1/main.json", LivePathOf(oldScript),
                    "unpaired, its mark names its own path, which a current script has");
                SetManagerProject(project);
                try
                {
                    var component = Holder(Guard);
                    var errors = new List<string>();
                    component.OnError += errors.Add;
                    component.StartDialogue(AssetDatabase.LoadAssetAtPath<StoryFlowScriptAsset>(oldScript));
                    AssertEqual(Guard + " uses an older copy of the script act1/main.json. Choose that script instead.",
                        string.Join("|", errors), "starting it names the script, whose path did not change");
                }
                finally
                {
                    ClearManager();
                }
                AssertTrue(File.Exists(oldImage), "the image is listed only");
            }
        }

        private static void PairsByNodeIds()
        {
            using (var sync = new SyncFixture())
            {
                string IdF = new string('f', 32);
                // Before the record, intro moves to act1 with its node ids. lonely is deleted, sharing only the start
                // node's "0" with what stays, and split is deleted, sharing a node id with each of two current scripts.
                sync.SyncBeforeTheRecord(new SyncBuild().Script("scripts/main.json", IdA)
                    .Nodes("scripts/main.json", "0", "main-1")
                    .Script("scripts/intro.json", IdB).Nodes("scripts/intro.json", "0", "intro-1", "intro-2")
                    .Script("scripts/lonely.json", IdC).Nodes("scripts/lonely.json", "0", "lonely-1")
                    .Script("scripts/split.json", IdD).Nodes("scripts/split.json", "0", "half-1", "half-2"));
                var project = sync.Sync(new SyncBuild().Script("scripts/main.json", IdA)
                    .Nodes("scripts/main.json", "0", "main-1")
                    .Script("act1/intro.json", IdB).Nodes("act1/intro.json", "0", "intro-1", "intro-2")
                    .Script("act2/one.json", IdE).Nodes("act2/one.json", "0", "half-1")
                    .Script("act2/two.json", IdF).Nodes("act2/two.json", "0", "half-2"));

                var leftovers = StoryFlowLeftovers.Find(project);

                AssertEqual(SyncOutput + "/scripts/intro.asset -> " + SyncOutput + "/act1/intro.asset|" +
                    SyncOutput + "/scripts/lonely.asset -> none|" + SyncOutput + "/scripts/split.asset -> none",
                    Pairs(leftovers), "an older copy pairs with the one current script it shares a node id with, the " +
                    "start node's 0 apart, and with none when it shares ids with two");
            }
        }

        private static void PairsCharactersByTheirId()
        {
            using (var sync = new SyncFixture())
            {
                // A character's name key is "<da_ id>.cf_name", keyed on the character that declares the name
                string heroName = Hero + ".cf_name";
                string villainName = Villain + ".cf_name";
                sync.SyncBeforeTheRecord(new SyncBuild().Script("scripts/main.json", IdA)
                    .Character(Hero, "characters/hero.sfc").Named("characters/hero.sfc", heroName)
                    .Character(Villain, "characters/villain.sfc").Named("characters/villain.sfc", villainName)
                    .Character(CharacterB, "characters/guard.sfc").Named("characters/guard.sfc", "Old Guard"));
                // The hero and the villain move, the twin inherits the villain's name and the guard, named before
                // characters had ids, is deleted
                var project = sync.Sync(new SyncBuild().Script("scripts/main.json", IdA)
                    .Character(Hero, "characters/heroes/hero.sfc").Named("characters/heroes/hero.sfc", heroName)
                    .Character(Villain, "characters/v/villain.sfc").Named("characters/v/villain.sfc", villainName)
                    .Character(CharacterA, "characters/twin.sfc").Named("characters/twin.sfc", villainName));

                var leftovers = StoryFlowLeftovers.Find(project);

                AssertEqual(SyncOutput + "/characters/guard.asset -> none|" + SyncOutput +
                    "/characters/hero.asset -> " + SyncOutput + "/characters/heroes/hero.asset|" + SyncOutput +
                    "/characters/villain.asset -> none",
                    Pairs(leftovers), "an older copy pairs with the current character its name key's id names, but " +
                    "not when another current character carries the name too, nor when its name is no key");
            }
        }

        private static void TakesOverOldGuidWhenCurrentIsUnused()
        {
            using (var sync = new SyncFixture())
            {
                // Before the record, intro moves from scripts to act1: a scene holds its older copy, and the sync made
                // the current one fresh
                sync.SyncBeforeTheRecord(new SyncBuild().Script("main.json", IdA)
                    .Script("scripts/intro.json", IdB, line: "old").Nodes("scripts/intro.json", "intro-1"));
                string old = SyncOutput + "/scripts/intro.asset";
                string place = SyncOutput + "/act1/intro.asset";
                var script = AssetDatabase.LoadAssetAtPath<StoryFlowScriptAsset>(old);
                string oldGuid = AssetDatabase.AssetPathToGUID(old);
                sync.UserSceneUses(old);
                var build = new SyncBuild().Script("act1/intro.json", IdB, line: "new")
                    .Nodes("act1/intro.json", "intro-1").Script("main.json", IdA);
                var project = sync.Sync(build);
                string currentGuid = AssetDatabase.AssetPathToGUID(place);

                var leftovers = StoryFlowLeftovers.Find(project);
                AssertEqual(old + " -> " + place, Pairs(leftovers), "the older copy pairs with the current one");
                AssertEqual(UserScene, leftovers.Count == 1 ? string.Join("|", leftovers[0].UsedBy) : null,
                    "which the scene uses");

                SetManagerProject(project);
                try
                {
                    var component = Holder(Guard);
                    component.Script = script;
                    component.StartDialogue();
                    AssertEqual("old", component.GetCurrentDialogue()?.Text,
                        "the scene's older copy plays its old content");
                    component.StopDialogue();

                    EditorStubs.Calls.Clear();
                    var report = StoryFlowLeftovers.CleanUp(leftovers);

                    AssertEqual(place, AssetDatabase.GUIDToAssetPath(oldGuid),
                        "the older copy moves to the current one's path, keeping its GUID");
                    AssertTrue(ReferenceEquals(script, AssetDatabase.LoadAssetAtPath<StoryFlowScriptAsset>(place)),
                        "the same asset is there");
                    AssertEqual("", AssetDatabase.GUIDToAssetPath(currentGuid),
                        "the current copy, which nothing used, goes");
                    AssertTrue(EditorStubs.HasCall("MoveAssetToTrash:" + SyncOutput + "/act1/intro_Replaced.asset"),
                        "moved aside, then removed as a sync removes an asset");
                    AssertEqual(place, string.Join("|", AssetDatabase.GetDependencies(UserScene, false)),
                        "the scene still holds the older copy");
                    AssertEqual("act1/intro.json", script.ScriptPath, "which holds the current script now");
                    AssertTrue(!script.RemovedFromStoryFlowEditor, "unmarked");
                    AssertTrue(ReferenceEquals(script, project.GetScriptByPath("act1/intro.json")) &&
                        ReferenceEquals(script, project.StartupScript),
                        "the project lists it in the current copy's place");
                    var entry = FindEntry(project.OwnedEntries, IdB);
                    AssertTrue(entry != null && entry.Guid == oldGuid && !entry.Pending, "and so does the record");
                    AssertEqual(1, EditorStubs.CountCalls("SaveAssetIfDirty:" + SyncProjectAsset),
                        "written with the project asset");
                    AssertEqual(1, EditorStubs.CountCalls("SaveAssetIfDirty:" + place),
                        "as is the older copy, with the current content");
                    AssertEqual("Moved " + old + " to " + place + ": an earlier sync left it behind, and " + UserScene +
                        " still uses it, so it took the place of the copy syncs made there and holds its content now.",
                        string.Join("|", report.Moved), "the report says so");
                    AssertEqual("Removed the copy syncs made at " + place + ": nothing used it, and " + old +
                        " took its place.", string.Join("|", report.Removed), "and that the current copy went");
                    AssertEqual(0, report.Kept.Count + report.Failures.Count, "nothing is kept or failed");
                    AssertTrue(!AssetDatabase.IsValidFolder(SyncOutput + "/scripts"), "the folder it left is pruned");

                    component.StartDialogue();
                    AssertEqual("new", component.GetCurrentDialogue()?.Text,
                        "the scene's component plays the current script, though it read the old one this session");
                    component.StopDialogue();
                }
                finally
                {
                    ClearManager();
                }

                // The next sync finds the older copy in the current one's place, up to date
                EditorStubs.Calls.Clear();
                project = sync.Sync(build, out var next);
                AssertEqual(0, EditorStubs.CountCalls("SaveAssetIfDirty:" + place) +
                    EditorStubs.CountCalls("CreateAsset:" + place), "the next sync has nothing to write into it");
                AssertEqual(0, next.Leftovers + next.Moved.Count + next.Removed.Count + next.Kept.Count,
                    "nor anything to move, remove, keep or count");
                AssertEqual(oldGuid, FindEntry(project.OwnedEntries, IdB)?.Guid, "and carries it on");
            }
        }

        private static void TakesOverACharacterToo()
        {
            using (var sync = new SyncFixture())
            {
                // Before the record, the hero moves into a heroes folder: something holds its older copy
                string heroName = Hero + ".cf_name";
                sync.SyncBeforeTheRecord(new SyncBuild().Script("scripts/main.json", IdA)
                    .Character(Hero, "characters/hero.sfc", coins: 5).Named("characters/hero.sfc", heroName));
                string old = SyncOutput + "/characters/hero.asset";
                string place = SyncOutput + "/characters/heroes/hero.asset";
                var character = AssetDatabase.LoadAssetAtPath<StoryFlowCharacterAsset>(old);
                string oldGuid = AssetDatabase.AssetPathToGUID(old);
                sync.UserSceneUses(old);
                var project = sync.Sync(new SyncBuild().Script("scripts/main.json", IdA)
                    .Character(Hero, "characters/heroes/hero.sfc", coins: 9)
                    .Named("characters/heroes/hero.sfc", heroName));
                string certified = AssetDatabase.LoadAssetAtPath<StoryFlowCharacterAsset>(place).ImportedSourceHash;

                var report = StoryFlowLeftovers.CleanUp(StoryFlowLeftovers.Find(project));

                AssertEqual(place, AssetDatabase.GUIDToAssetPath(oldGuid),
                    "the older copy takes the current one's place, keeping its GUID");
                AssertTrue(ReferenceEquals(character, project.GetCharacterAsset("characters/heroes/hero.sfc")),
                    "and the project lists it there");
                AssertEqual("characters/heroes/hero.sfc", character.CharacterPath, "with the current content");
                AssertEqual(certified, character.ImportedSourceHash, "certified as the current copy was");
                var entry = FindEntry(project.OwnedEntries, Hero);
                AssertTrue(entry != null && entry.Guid == oldGuid, "and the record carries it");
                AssertTrue(report.Moved.Count == 1 && report.Removed.Count == 1 && report.Kept.Count == 0,
                    "one move and one removal: " + string.Join("|", report.ReconcileLines()));
            }
        }

        // The take-over's failures. Each leaves no script missing: the project asset on disk always names an asset that
        // is there.

        private static void TakeOverWaitsForAWritableProjectAsset()
        {
            using (var sync = new SyncFixture())
            {
                var project = SyncATakeOver(sync, out string old, out string place);
                string oldGuid = AssetDatabase.AssetPathToGUID(old);
                string currentGuid = AssetDatabase.AssetPathToGUID(place);
                var current = AssetDatabase.LoadAssetAtPath<StoryFlowScriptAsset>(place);
                var leftovers = StoryFlowLeftovers.Find(project);
                // A teammate holds the project asset checked out, as Perforce and Plastic lock it
                EditorStubs.VersionControlActive = true;
                EditorStubs.CheckoutDenied.Add(SyncProjectAsset);
                EditorStubs.Calls.Clear();

                var report = StoryFlowLeftovers.CleanUp(leftovers);

                AssertEqual(0, EditorStubs.CountCalls("MoveAsset:"), "nothing moves");
                AssertEqual(old, AssetDatabase.GUIDToAssetPath(oldGuid), "the older copy stays where it is");
                AssertEqual(place, AssetDatabase.GUIDToAssetPath(currentGuid), "and so does the current one");
                AssertTrue(ReferenceEquals(current, project.GetScriptByPath("act1/intro.json")),
                    "which the project still lists");
                string kept = "Kept " + old + ": an earlier sync left it behind, but " + UserScene + " still uses " +
                    "it, and the project asset " + SyncProjectAsset + " can't be written, so it can't take the place " +
                    "of its pair " + place + ".";
                AssertEqual(kept, string.Join("|", report.Kept), "the report says why");
                AssertTrue(Marked(old), "and the older copy is marked removed");
                AssertTrue(report.Failures.Count == 1 && report.Failures[0].Path == SyncProjectAsset,
                    "the refused checkout is the one failure: " + string.Join("|", report.Failures));
                AssertEqual("version control refused to check the asset out. Check it out manually and run Clean Up " +
                    "Leftovers again", report.Failures.Count == 1 ? report.Failures[0].Reason : null,
                    "its next step is Clean Up Leftovers, not a sync");

                // Read-only with no version control: the same
                EditorStubs.VersionControlActive = false;
                EditorStubs.CheckoutDenied.Clear();
                SetReadOnly(SyncProjectAsset, true);
                EditorStubs.Calls.Clear();
                report = StoryFlowLeftovers.CleanUp(StoryFlowLeftovers.Find(project));
                AssertEqual(0, EditorStubs.CountCalls("MoveAsset:"), "nothing moves when it is read-only either");
                AssertEqual(kept, string.Join("|", report.Kept), "for the same reason");
                string readOnly = report.Failures.Count == 1 ? report.Failures[0].Reason : "";
                AssertTrue(readOnly.StartsWith("the asset is read-only. This plugin will not clear the attribute " +
                        "for you: ", StringComparison.Ordinal) &&
                    readOnly.EndsWith("Check the file out, or clear its read-only attribute, then run Clean Up " +
                        "Leftovers again", StringComparison.Ordinal),
                    "the refusal says what refuses and that Clean Up Leftovers runs again: " + readOnly);
                SetReadOnly(SyncProjectAsset, false);
            }
        }

        private static void TakeOverKeepsThePairWhenTheProjectAssetFailsToSave()
        {
            using (var sync = new SyncFixture())
            {
                var project = SyncATakeOver(sync, out string old, out string place);
                string oldGuid = AssetDatabase.AssetPathToGUID(old);
                string currentGuid = AssetDatabase.AssetPathToGUID(place);
                var script = AssetDatabase.LoadAssetAtPath<StoryFlowScriptAsset>(old);
                var leftovers = StoryFlowLeftovers.Find(project);
                // It can be checked out, but its save fails
                EditorStubs.WriteFailurePaths.Add(SyncProjectAsset);

                var report = StoryFlowLeftovers.CleanUp(leftovers);

                string aside = SyncOutput + "/act1/intro_Replaced.asset";
                AssertEqual(place, AssetDatabase.GUIDToAssetPath(oldGuid), "the older copy takes the place");
                AssertEqual(1, report.Moved.Count, "as the report says");
                AssertEqual(aside, AssetDatabase.GUIDToAssetPath(currentGuid),
                    "but the current copy, which the project asset's file still names, is not removed");
                AssertTrue(!EditorStubs.HasCall("MoveAssetToTrash:" + aside) &&
                    !EditorStubs.HasCall("DeleteAsset:" + aside), "nothing tries to remove it");
                AssertEqual("Kept " + aside + ": the copy syncs made at " + place + " before " + old + " took its " +
                    "place, but the project asset " + SyncProjectAsset + " could not be saved, so its file still " +
                    "lists this copy.", string.Join("|", report.Kept), "the report says why");
                AssertTrue(project.OwnedEntries.Exists(entry => entry.Guid == currentGuid && entry.Pending),
                    "the record keeps it pending");

                // The next sync, which can save the project asset, removes it
                EditorStubs.WriteFailurePaths.Clear();
                project = sync.Sync(TakeOverBuild());
                AssertEqual("", AssetDatabase.GUIDToAssetPath(currentGuid), "the next sync removes it");
                AssertEqual(oldGuid, FindEntry(project.OwnedEntries, IdB)?.Guid, "and carries the older copy on");
                AssertTrue(ReferenceEquals(script, project.GetScriptByPath("act1/intro.json")),
                    "which the project lists");
            }
        }

        private static void TakeOverPutsEverythingBackWhenTheContentFailsToSave()
        {
            using (var sync = new SyncFixture())
            {
                var project = SyncATakeOver(sync, out string old, out string place);
                string oldGuid = AssetDatabase.AssetPathToGUID(old);
                string currentGuid = AssetDatabase.AssetPathToGUID(place);
                var script = AssetDatabase.LoadAssetAtPath<StoryFlowScriptAsset>(old);
                var current = AssetDatabase.LoadAssetAtPath<StoryFlowScriptAsset>(place);
                var leftovers = StoryFlowLeftovers.Find(project);
                // The older copy's file, once at the current one's path, can't be written
                EditorStubs.WriteFailurePaths.Add(place);

                var report = StoryFlowLeftovers.CleanUp(leftovers);

                AssertEqual(old, AssetDatabase.GUIDToAssetPath(oldGuid), "the older copy moves back");
                AssertEqual(place, AssetDatabase.GUIDToAssetPath(currentGuid), "and so does the current one");
                AssertTrue(!EditorStubs.HasCall("MoveAssetToTrash:" + SyncOutput + "/act1/intro_Replaced.asset"),
                    "which nothing removes");
                AssertTrue(ReferenceEquals(current, project.GetScriptByPath("act1/intro.json")),
                    "the project still lists the current copy");
                AssertEqual("scripts/intro.json", script.ScriptPath,
                    "the older copy holds its own content again, as its file does");
                AssertTrue(Marked(old), "kept, marked removed");
                AssertEqual("Kept " + old + ": an earlier sync left it behind, but " + UserScene + " still uses it, " +
                    "and the current content could not be written into it.", string.Join("|", report.Kept),
                    "the report says why");
                AssertEqual(0, report.Moved.Count + report.Removed.Count, "nothing moved or removed");
                AssertTrue(report.Failures.Count == 1 && report.Failures[0].Path == place,
                    "the failed save is the one failure: " + string.Join("|", report.Failures));
                AssertEqual("Unity could not write the asset. It is almost certainly read-only or checked in under " +
                    "version control: check it out or clear its read-only attribute, then run Clean Up Leftovers " +
                    "again", report.Failures.Count == 1 ? report.Failures[0].Reason : null,
                    "with no dash, and Clean Up Leftovers the next step");
            }
        }

        private static void TakeOverReportsAPairItCouldNotMoveBack()
        {
            using (var sync = new SyncFixture())
            {
                var project = SyncATakeOver(sync, out string old, out string place);
                string oldGuid = AssetDatabase.AssetPathToGUID(old);
                string currentGuid = AssetDatabase.AssetPathToGUID(place);
                var leftovers = StoryFlowLeftovers.Find(project);
                // A processor refuses to move the older copy, then to move the current one back from aside
                string aside = SyncOutput + "/act1/intro_Replaced.asset";
                EditorStubs.RefusedMoves.Add(old);
                EditorStubs.RefusedMoves.Add(aside);

                var report = StoryFlowLeftovers.CleanUp(leftovers);

                AssertEqual(old, AssetDatabase.GUIDToAssetPath(oldGuid), "the older copy stays where it was");
                AssertEqual(aside, AssetDatabase.GUIDToAssetPath(currentGuid), "the current one is left aside");
                string refused = "Unity refused to move it (Asset move was refused by an AssetModificationProcessor)";
                AssertEqual("Kept " + aside + ": the copy syncs made at " + place + ", but it could not move back " +
                    "there because " + refused + ".|Kept " + old + ": an earlier sync left it behind, but " +
                    UserScene + " still uses it, and it could not move to " + place + " because " + refused + ".",
                    string.Join("|", report.Kept), "the report says where each one is and why");
                AssertTrue(Marked(old), "the older copy is marked removed");

                // The next sync puts the current copy back at its path
                EditorStubs.RefusedMoves.Clear();
                project = sync.Sync(TakeOverBuild(), out var next);
                AssertEqual(place, AssetDatabase.GUIDToAssetPath(currentGuid), "the next sync moves it back");
                AssertTrue(next.Moved.Contains("Moved " + aside + " to " + place + "."),
                    "and says so: " + string.Join("|", next.Moved));
            }
        }

        private static void TakeOverReportsAnOlderCopyItCouldNotMoveBack()
        {
            using (var sync = new SyncFixture())
            {
                var project = SyncATakeOver(sync, out string old, out string place);
                string oldGuid = AssetDatabase.AssetPathToGUID(old);
                string currentGuid = AssetDatabase.AssetPathToGUID(place);
                var script = AssetDatabase.LoadAssetAtPath<StoryFlowScriptAsset>(old);
                var leftovers = StoryFlowLeftovers.Find(project);
                // The older copy's file can't take the content at the current one's path, nor move back from there
                EditorStubs.WriteFailurePaths.Add(place);
                EditorStubs.RefusedMoveTargets.Add(old);

                var report = StoryFlowLeftovers.CleanUp(leftovers);

                string aside = SyncOutput + "/act1/intro_Replaced.asset";
                AssertEqual(place, AssetDatabase.GUIDToAssetPath(oldGuid),
                    "the older copy stays at the current one's path");
                AssertEqual(aside, AssetDatabase.GUIDToAssetPath(currentGuid), "so the current one stays aside");
                AssertEqual("Kept " + aside + ": the copy syncs made at " + place + ", but it could not move back " +
                    "there because Unity refused to move it (Destination path name does already exist).|Kept " +
                    place + ": an earlier sync left it behind, but " + UserScene + " still uses it, and the current " +
                    "content could not be written into it, nor could it move back to " + old + " because Unity " +
                    "refused to move it (Asset move was refused by an AssetModificationProcessor)." + NotMarked,
                    string.Join("|", report.Kept), "the report says where each one is and why");

                // The next sync imports the script into the older copy at its path, and removes the copy left aside
                EditorStubs.WriteFailurePaths.Clear();
                EditorStubs.RefusedMoveTargets.Clear();
                project = sync.Sync(TakeOverBuild());
                AssertTrue(ReferenceEquals(script, project.GetScriptByPath("act1/intro.json")) &&
                    script.ScriptPath == "act1/intro.json" && !Marked(place),
                    "the next sync imports the current script into the older copy, at its path");
                AssertEqual("", AssetDatabase.GUIDToAssetPath(currentGuid), "and removes the copy left aside");
            }
        }

        /// <summary>
        /// Syncs a take-over's case: before the ownership record, intro moves from scripts to act1 and a scene holds
        /// its older copy, then a newer StoryFlow Editor's first sync adopts the build. Gives the project, the older
        /// copy's path and the current one's.
        /// </summary>
        private static StoryFlowProjectAsset SyncATakeOver(SyncFixture sync, out string old, out string place)
        {
            sync.SyncBeforeTheRecord(new SyncBuild().Script("main.json", IdA)
                .Script("scripts/intro.json", IdB, line: "old").Nodes("scripts/intro.json", "intro-1"));
            old = SyncOutput + "/scripts/intro.asset";
            place = SyncOutput + "/act1/intro.asset";
            sync.UserSceneUses(old);
            return sync.Sync(TakeOverBuild());
        }

        /// <summary>The build of the take-over's case once intro moved to act1.</summary>
        private static SyncBuild TakeOverBuild()
        {
            return new SyncBuild().Script("act1/intro.json", IdB, line: "new").Nodes("act1/intro.json", "intro-1")
                .Script("main.json", IdA);
        }

        private static void MarksKeptLeftoverRemoved()
        {
            using (var sync = new SyncFixture())
            {
                EditorStubs.VersionControlActive = true;
                // Before the record, side, gone and vetoed are deleted and twin moves to act1. A scene uses side and
                // both copies of twin, and a processor refuses vetoed's removal.
                sync.SyncBeforeTheRecord(new SyncBuild().Script("main.json", IdA)
                    .Script("scripts/side.json", IdB, line: "side").Script("scripts/gone.json", IdC)
                    .Script("scripts/twin.json", IdD).Nodes("scripts/twin.json", "twin-1")
                    .Script("scripts/vetoed.json", IdE));
                var project = sync.Sync(new SyncBuild().Script("main.json", IdA).Script("act1/twin.json", IdD)
                    .Nodes("act1/twin.json", "twin-1"));
                string side = SyncOutput + "/scripts/side.asset";
                string gone = SyncOutput + "/scripts/gone.asset";
                string twin = SyncOutput + "/scripts/twin.asset";
                string vetoed = SyncOutput + "/scripts/vetoed.asset";
                string currentTwin = SyncOutput + "/act1/twin.asset";
                sync.UserSceneUses(side);
                sync.UserSceneUses(twin);
                sync.UserSceneUses(currentTwin);
                EditorStubs.RefusedDeletes.Add(vetoed);
                var leftovers = StoryFlowLeftovers.Find(project);
                AssertEqual(gone + " -> none|" + side + " -> none|" + twin + " -> " + currentTwin + "|" + vetoed +
                    " -> none", Pairs(leftovers), "the leftovers");

                // Not while the editor plays
                EditorApplication.isPlayingOrWillChangePlaymode = true;
                var report = StoryFlowLeftovers.CleanUp(leftovers);
                AssertEqual("The editor is in Play Mode or compiling scripts. Clean up again once it is done.",
                    report.NotReconciledReason, "Clean Up says why it waits");
                AssertTrue(File.Exists(gone) && !Marked(side) && report.ReconcileLines().Count == 1,
                    "and does nothing");
                EditorApplication.isPlayingOrWillChangePlaymode = false;

                EditorStubs.Calls.Clear();
                report = StoryFlowLeftovers.CleanUp(leftovers);

                AssertTrue(!File.Exists(gone) && EditorStubs.HasCall("DeleteAsset:" + gone) &&
                    EditorStubs.HasCall("Provider.Delete:" + gone),
                    "an unused leftover is removed as a sync removes an asset, through version control here");
                AssertEqual("Removed " + gone + ": an earlier sync left it behind and nothing uses it.",
                    string.Join("|", report.Removed), "the report says so");
                AssertTrue(File.Exists(side) && Marked(side), "a used one stays, marked removed");
                int checkout = EditorStubs.Calls.IndexOf("MakeEditable:" + side);
                int write = EditorStubs.Calls.IndexOf("SaveAssetIfDirty:" + side);
                AssertTrue(checkout >= 0 && checkout < write,
                    "written as the import writes an asset, checked out first");
                AssertTrue(File.Exists(twin) && Marked(twin) && File.Exists(currentTwin) && !Marked(currentTwin),
                    "so does one whose pair is in use too, and the pair stays as it was");
                AssertEqual("act1/twin.json", LivePathOf(twin), "its mark naming its pair's path, its script's now");
                AssertTrue(File.Exists(vetoed) && Marked(vetoed), "so does one whose removal is refused");
                AssertTrue(string.IsNullOrEmpty(LivePathOf(side)) && string.IsNullOrEmpty(LivePathOf(vetoed)),
                    "a deleted script's mark names no path");
                string keptSide = "Kept " + side + ": an earlier sync left it behind, but " + UserScene +
                    " still uses it.";
                AssertEqual(keptSide + "|Kept " + twin + ": an earlier sync left it behind, but " + UserScene +
                    " still uses it, and " + UserScene + " still uses its pair " + currentTwin + ".|Kept " + vetoed +
                    ": an earlier sync left it behind, but Unity refused to remove it.",
                    string.Join("|", report.Kept), "each listed with what uses it or why it stays");
                AssertTrue(sync.Warnings.Contains("[StoryFlow] " + keptSide), "as a console warning");
                AssertTrue(!report.HasFailures, "with no failure: " + string.Join("|", report.Failures));

                SetManagerProject(project);
                try
                {
                    var component = Holder(Guard);
                    var errors = new List<string>();
                    component.OnError += errors.Add;
                    component.StartDialogue(AssetDatabase.LoadAssetAtPath<StoryFlowScriptAsset>(side));
                    AssertTrue(errors.Count == 1 && !component.IsDialogueActive(),
                        "starting the kept script refuses instead of playing its old content: " +
                        string.Join("|", errors));
                    component.StartDialogue(AssetDatabase.LoadAssetAtPath<StoryFlowScriptAsset>(twin));
                    AssertEqual(Guard + " uses an older copy of the script scripts/twin.json, now at act1/twin.json. " +
                        "Choose that script instead.", errors.Count == 2 ? errors[1] : string.Join("|", errors),
                        "and so does the older copy, naming where its script is now");
                }
                finally
                {
                    ClearManager();
                }
            }
        }

        private static void SyncCountsLeftoversAndNamesTheCommand()
        {
            using (var sync = new SyncFixture())
            {
                sync.SyncBeforeTheRecord(new SyncBuild().Script("scripts/main.json", IdA)
                    .Script("scripts/side.json", IdB).Script("scripts/c.json", IdC).DataAsset(Blade)
                    .Medium("images/old.png", Bytes(1)));
                var build = new SyncBuild().Script("scripts/main.json", IdA).DataAsset(Sword);
                var project = sync.Sync(build, out var report);

                AssertEqual(3, report.Leftovers,
                    "a sync counts the scripts and the Data Asset earlier syncs left, not the medium");
                AssertTrue(report.Summarize().EndsWith(", 3 leftovers to review in Tools > StoryFlow > Clean Up " +
                    "Leftovers...", StringComparison.Ordinal), "the summary names the command: " + report.Summarize());
                AssertTrue(sync.Logs.Contains("[StoryFlow] Earlier syncs left 3 assets in " + SyncOutput + " that no " +
                    "sync tracks. To review them, choose Tools > StoryFlow > Clean Up Leftovers..."),
                    "and so does the console");

                // A build that reconciles nothing counts nothing
                sync.Logs.Clear();
                sync.Sync(new SyncBuild { Modified = LastExport }.Script("scripts/main.json", IdA).DataAsset(Sword),
                    out report);
                AssertEqual(0, report.Leftovers, "an older build counts none");
                AssertTrue(!sync.Logs.Exists(line => line.Contains("Clean Up Leftovers")), "nor names the command");

                StoryFlowLeftovers.CleanUp(StoryFlowLeftovers.Find(project)
                    .FindAll(leftover => leftover.Kind == StoryFlowOwnedKind.Script));
                sync.Sync(build, out report);
                AssertEqual(1, report.Leftovers, "the one left");
                AssertTrue(report.Summarize().EndsWith(", 1 leftover to review in Tools > StoryFlow > Clean Up " +
                    "Leftovers...", StringComparison.Ordinal), "named as one: " + report.Summarize());
                AssertTrue(sync.Logs.Contains("[StoryFlow] Earlier syncs left 1 asset in " + SyncOutput + " that no " +
                    "sync tracks. To review it, choose Tools > StoryFlow > Clean Up Leftovers..."),
                    "in the console too");

                StoryFlowLeftovers.CleanUp(StoryFlowLeftovers.Find(project));
                sync.Logs.Clear();
                sync.Sync(build, out report);
                AssertEqual(0, report.Leftovers, "none left");
                AssertTrue(!report.Summarize().Contains("leftover") &&
                    !sync.Logs.Exists(line => line.Contains("Clean Up Leftovers")),
                    "and the command goes unnamed: " + report.Summarize());
            }
        }

        private static void LiveSyncNamesTheCommandAfterAFailure()
        {
            using (var sync = new SyncFixture())
            {
                sync.SyncBeforeTheRecord(new SyncBuild().Script("scripts/main.json", IdA)
                    .Script("scripts/side.json", IdB));
                // main changes while its asset is read-only, which the sync reports as a failure
                SetReadOnly(SyncOutput + "/scripts/main.asset", true);
                string folder = Path.Combine(sync.Root, "build");
                new SyncBuild().Script("scripts/main.json", IdA, line: "changed").WriteTo(folder);

                var window = ScriptableObject.CreateInstance<StoryFlowLiveSyncServer>();
                const BindingFlags member = BindingFlags.NonPublic | BindingFlags.Instance;
                typeof(StoryFlowLiveSyncServer).GetMethod("PerformImport", member)
                    .Invoke(window, new object[] { folder, SyncOutput });
                var log = (List<string>)typeof(StoryFlowLiveSyncServer).GetField("logMessages", member)
                    .GetValue(window);

                string line = log.Find(entry => entry.Contains("Import finished with"));
                AssertTrue(line != null && line.Contains("] Import finished with 1 failure(s): Sync Fixture (") &&
                    line.EndsWith(", 1 leftover to review in Tools > StoryFlow > Clean Up Leftovers...",
                        StringComparison.Ordinal) && !line.Contains("...."),
                    "the failure line names the command at its end, its own dots ending the line: " + line);
                string detail = log.Find(entry => entry.Contains("/scripts/main.asset: the asset is read-only."));
                AssertTrue(detail != null && detail.Contains(" This plugin will not clear the attribute for you: ") &&
                    detail.EndsWith(", then sync again", StringComparison.Ordinal),
                    "a sync's failure says what refuses and to sync again: " + detail);
            }
        }

        private static void LiveSyncSuccessLineHasNoDash()
        {
            using (var sync = new SyncFixture())
            {
                string folder = Path.Combine(sync.Root, "build");
                new SyncBuild().Script("scripts/main.json", IdA).WriteTo(folder);

                var window = ScriptableObject.CreateInstance<StoryFlowLiveSyncServer>();
                const BindingFlags member = BindingFlags.NonPublic | BindingFlags.Instance;
                typeof(StoryFlowLiveSyncServer).GetMethod("PerformImport", member)
                    .Invoke(window, new object[] { folder, SyncOutput });
                var log = (List<string>)typeof(StoryFlowLiveSyncServer).GetField("logMessages", member)
                    .GetValue(window);

                string line = log.Find(entry => entry.Contains("Import complete: "));
                AssertTrue(line != null &&
                    line.Contains("] Import complete: Sync Fixture (1 scripts, 0 characters, 0 global variables), ") &&
                    line.IndexOf('\u2014') < 0,
                    "the success line follows its counts with the summary, as the failure line does: " + line);
            }
        }

        private static void ReadOnlyMediumIsRefusedInPlainWords()
        {
            using (var sync = new SyncFixture())
            {
                sync.Sync(new SyncBuild().Script("scripts/main.json", IdA).Medium("images/bg.png", Bytes(1)));
                string image = SyncOutput + "/images/bg.png";
                SetReadOnly(image, true);

                sync.Sync(new SyncBuild().Script("scripts/main.json", IdA).Medium("images/bg.png", Bytes(2)),
                    out var report);

                var failure = new List<StoryFlowImportReport.Failure>(report.Failures).Find(item => item.Path == image);
                AssertTrue(failure != null && failure.Reason.StartsWith("the file is read-only. This plugin will not " +
                        "clear the attribute for you: ", StringComparison.Ordinal) &&
                    failure.Reason.EndsWith(", then sync again", StringComparison.Ordinal),
                    "the refusal says what refuses: " + failure);
                SetReadOnly(image, false);
            }
        }

        private static void UserFacingTextHasNoEmDash()
        {
            // The copy rules: nothing the plugin shows or logs holds an em dash. Comments may.
            var literal = new Regex("\\$?@?\"((?:[^\"\\\\]|\\\\.)*)\"");
            var found = new List<string>();
            string root = PluginRoot();
            foreach (string folder in new[] { "Editor", "Runtime" })
            {
                foreach (string file in Directory.GetFiles(Path.Combine(root, folder), "*.cs",
                             SearchOption.AllDirectories))
                {
                    string[] lines = File.ReadAllLines(file);
                    for (int index = 0; index < lines.Length; index++)
                    {
                        string code = lines[index].TrimStart();
                        if (code.StartsWith("//", StringComparison.Ordinal) ||
                            code.StartsWith("*", StringComparison.Ordinal))
                        {
                            continue;
                        }
                        foreach (Match match in literal.Matches(lines[index]))
                        {
                            if (match.Groups[1].Value.IndexOf('\u2014') >= 0)
                                found.Add(Path.GetFileName(file) + ":" + (index + 1));
                        }
                    }
                }
            }
            AssertEqual("", string.Join("|", found), "no string of the plugin holds an em dash");
        }

        /// <summary>The package folder, holding package.json, Editor and Runtime, above the harness's own.</summary>
        private static string PluginRoot()
        {
            var folder = new DirectoryInfo(AppContext.BaseDirectory);
            while (folder != null && !(File.Exists(Path.Combine(folder.FullName, "package.json")) &&
                                       Directory.Exists(Path.Combine(folder.FullName, "Runtime"))))
            {
                folder = folder.Parent;
            }
            return folder?.FullName ??
                   throw new InvalidOperationException("No package folder above " + AppContext.BaseDirectory);
        }

        private static void IgnoresWhatASwitchForgot()
        {
            using (var sync = new SyncFixture())
            {
                sync.Sync(new SyncBuild { Modified = LastExport }.Script("scripts/a.json", IdA)
                    .Script("scripts/shared.json", IdB));
                string a = SyncOutput + "/scripts/a.asset";
                string aGuid = AssetDatabase.AssetPathToGUID(a);

                // Another project syncs into the folder: its record forgets a, and owns shared.json's asset again
                var other = new SyncBuild { ProjectId = OtherProjectId }.Script("scripts/shared.json", IdC)
                    .Script("scripts/b.json", IdD);
                var project = sync.Sync(other, out var report);

                AssertEqual(aGuid, string.Join("|", project.IgnoredLeftovers),
                    "what the switch forgot is left alone, but what the new record owns");
                AssertEqual(0, report.Leftovers, "a switch counts nothing");
                AssertEqual("", Describe(StoryFlowLeftovers.Find(project)), "and Clean Up offers none of it");
                project = sync.Sync(other, out report);
                AssertEqual(0, report.Leftovers, "nor does the next sync count it");
                AssertTrue(File.Exists(a), "which stays where it is");

                // Gone, it leaves the list: a change to nothing but the list, which the sync writes with the record
                AssertTrue(AssetDatabase.DeleteAsset(a), "the user deletes it");
                EditorStubs.Calls.Clear();
                project = sync.Sync(other, out report);
                AssertEqual(0, project.IgnoredLeftovers.Count, "an asset gone leaves the list");
                AssertEqual(1, EditorStubs.CountCalls("SaveAssetIfDirty:" + SyncProjectAsset), "written, once");
            }
        }

        private static void UntickedLeftoverStaysAndIsNoLongerCounted()
        {
            using (var sync = new SyncFixture())
            {
                EditorStubs.VersionControlActive = true;
                sync.SyncBeforeTheRecord(new SyncBuild().Script("scripts/main.json", IdA)
                    .Script("scripts/side.json", IdB).Script("scripts/c.json", IdC));
                var build = new SyncBuild().Script("scripts/main.json", IdA);
                var project = sync.Sync(build, out var report);
                AssertEqual(2, report.Leftovers, "two leftovers");
                string side = SyncOutput + "/scripts/side.asset";
                string c = SyncOutput + "/scripts/c.asset";
                var leftovers = StoryFlowLeftovers.Find(project);

                // Remove with side unticked: c goes, side stays and is left alone from now on
                EditorStubs.Calls.Clear();
                StoryFlowLeftovers.CleanUp(leftovers.FindAll(leftover => leftover.Path == c));
                StoryFlowLeftovers.LeaveAlone(project, leftovers.FindAll(leftover => leftover.Path == side));

                AssertTrue(!File.Exists(c) && File.Exists(side), "the ticked one goes and the unticked one stays");
                AssertTrue(!Marked(side), "as it was");
                AssertEqual(AssetDatabase.AssetPathToGUID(side), string.Join("|", project.IgnoredLeftovers),
                    "the project leaves it alone");
                int checkout = EditorStubs.Calls.IndexOf("MakeEditable:" + SyncProjectAsset);
                int write = EditorStubs.Calls.IndexOf("SaveAssetIfDirty:" + SyncProjectAsset);
                AssertTrue(checkout >= 0 && checkout < write,
                    "written as the import writes the project, checked out first");
                AssertEqual("", Describe(StoryFlowLeftovers.Find(project)), "Clean Up offers it no more");
                project = sync.Sync(build, out report);
                AssertEqual(0, report.Leftovers, "and syncs stop counting it");
                AssertTrue(File.Exists(side) && project.IgnoredLeftovers.Count == 1, "while it stays, left alone");

                // Leaving it alone again changes nothing
                EditorStubs.Calls.Clear();
                StoryFlowLeftovers.LeaveAlone(project, leftovers.FindAll(leftover => leftover.Path == side));
                AssertEqual(0, EditorStubs.CountCalls("SaveAssetIfDirty:" + SyncProjectAsset), "so nothing is written");
            }
        }

        /// <summary>Each leftover's kind and path, in order.</summary>
        private static string Describe(List<StoryFlowLeftover> leftovers)
        {
            return string.Join("|", leftovers.ConvertAll(leftover => leftover.Kind + " " + leftover.Path));
        }

        /// <summary>Each leftover's path and its pair's, or none, in order.</summary>
        private static string Pairs(List<StoryFlowLeftover> leftovers)
        {
            return string.Join("|",
                leftovers.ConvertAll(leftover => leftover.Path + " -> " + (leftover.PairedWith ?? "none")));
        }

        private static StoryFlowLeftover LeftoverAt(List<StoryFlowLeftover> leftovers, string path)
        {
            return leftovers.Find(leftover => leftover.Path == path);
        }

        // ---- Run-time helpers ----

        /// <summary>
        /// A component on a GameObject at path in its scene's hierarchy: "Level/NPCs/Guard" is a Guard under NPCs under
        /// Level. It shows no built-in UI.
        /// </summary>
        private static StoryFlowComponent Holder(string path)
        {
            string[] names = path.Split('/');
            Transform parent = null;
            for (int index = 0; index < names.Length - 1; index++)
                parent = new Transform { name = names[index], parent = parent };
            var component = new StoryFlowComponent
            {
                name = names[names.Length - 1], UIStyle = BuiltInUIStyle.None, TraceEnabled = false
            };
            component.transform.parent = parent;
            return component;
        }

        /// <summary>
        /// Starts a game run as Unity does, by calling the SubsystemRegistration methods that reset what a run keeps,
        /// with domain reload off too: the project asset's, which keep the old script paths that warned.
        /// </summary>
        private static void StartPlaying()
        {
            foreach (var method in typeof(StoryFlowProjectAsset).GetMethods(
                         BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
            {
                var attribute = method.GetCustomAttribute<RuntimeInitializeOnLoadMethodAttribute>();
                if (attribute != null && attribute.loadType == RuntimeInitializeLoadType.SubsystemRegistration)
                    method.Invoke(null, null);
            }
        }

        /// <summary>
        /// The Coins of the character with this id, as the manager holds them now, or -1 when it has none.
        /// </summary>
        private static int Coins(StoryFlowManager manager, string characterId)
        {
            return manager.GetCharacterVariableById(characterId, "Coins")?.GetInt() ?? -1;
        }

        /// <summary>
        /// A save in the manager's own format holding one character for each key, in this order, each a copy of a
        /// character the manager has with the Coins given: a save from before characters moved, put together by hand.
        /// </summary>
        private static string SaveHolding(StoryFlowManager manager, params (string Key, int Coins)[] characters)
        {
            var save = JObject.Parse(manager.ExportState());
            JObject template = null;
            foreach (var property in ((JObject)save["characters"]).Properties())
            {
                template = (JObject)property.Value;
                break;
            }
            var entries = new JObject();
            foreach (var (key, coins) in characters)
            {
                var entry = (JObject)template.DeepClone();
                entry["variables"]["Coins"]["value"] = coins;
                entries[key] = entry;
            }
            save["characters"] = entries;
            return save.ToString();
        }

        // ---- Sync helpers ----

        /// <summary>A small media file, its bytes set by seed.</summary>
        private static byte[] Bytes(byte seed) => new byte[] { 0x89, 0x50, 0x4E, 0x47, seed, seed };

        private static void SetReadOnly(string path, bool readOnly)
        {
            var attributes = File.GetAttributes(path);
            File.SetAttributes(path,
                readOnly ? attributes | FileAttributes.ReadOnly : attributes & ~FileAttributes.ReadOnly);
        }

        private static bool IsReadOnly(string path) => (File.GetAttributes(path) & FileAttributes.ReadOnly) != 0;

        /// <summary>
        /// A build as StoryFlow Editor exports it, of the project ReconcileProjectId exported at NextExport unless set:
        /// project.json with its contents list, each script, characters.json and character-index.json, data-assets.json
        /// and each media file, referenced from global-variables.json or the script ScriptMedia names.
        /// </summary>
        private sealed class SyncBuild
        {
            public string ProjectId = ReconcileProjectId;
            public string Modified = NextExport;
            public bool DataOnly;

            /// <summary>False for a build from an older StoryFlow Editor: no project id, no contents list.</summary>
            public bool ListsContents = true;

            public readonly List<(string Path, string Id)> Scripts = new List<(string Path, string Id)>();

            /// <summary>
            /// What a script's start leads to, by its path: a line it shows, a script it runs or, with neither, an End
            /// node, so a test can tell which script plays. A script not here has a start node that leads nowhere.
            /// </summary>
            public readonly Dictionary<string, (string Line, string Runs)> Starts =
                new Dictionary<string, (string Line, string Runs)>();

            /// <summary>Listed scripts the build has no file for yet.</summary>
            public readonly HashSet<string> MissingScripts = new HashSet<string>();

            /// <summary>Characters character-index.json lists, by id, with their record keys.</summary>
            public readonly List<(string Id, string Key)> Characters = new List<(string Id, string Key)>();

            /// <summary>
            /// The Coins each character starts with, by record key. A character not here has no variables.
            /// </summary>
            public readonly Dictionary<string, int> CharacterCoins = new Dictionary<string, int>();

            /// <summary>Record keys characters.json lists and character-index.json does not.</summary>
            public readonly List<string> UnindexedCharacters = new List<string>();

            /// <summary>character-index.json as written, in place of the one Characters makes.</summary>
            public string CharacterIndexText;

            /// <summary>The ids of data-assets.json's Data Assets.</summary>
            public readonly List<string> DataAssets = new List<string>();

            /// <summary>Listed media with the bytes of each file, null for a file the build does not hold.</summary>
            public readonly List<(string Path, byte[] Bytes)> Media = new List<(string Path, byte[] Bytes)>();

            /// <summary>
            /// The medium each script path uses: referenced from the script, not from global-variables.json.
            /// </summary>
            public readonly Dictionary<string, string> ScriptMedia = new Dictionary<string, string>();

            /// <summary>
            /// More node ids a script holds, by its path: a script keeps its node ids when it moves, which is what
            /// tells an older copy of it from another script.
            /// </summary>
            public readonly Dictionary<string, string[]> ScriptNodes = new Dictionary<string, string[]>();

            /// <summary>The name each character carries, by record key, in place of its record key.</summary>
            public readonly Dictionary<string, string> CharacterNames = new Dictionary<string, string>();

            /// <summary>
            /// Of character-index.json and data-assets.json, which StoryFlow Editor writes into every build that lists
            /// its contents, those this one lacks: a damaged build.
            /// </summary>
            public readonly HashSet<string> MissingSidecars = new HashSet<string>();

            /// <summary>
            /// The sources the export could not read and skipped, as project.json's skippedSources lists them.
            /// </summary>
            public readonly List<string> SkippedSources = new List<string>();

            /// <summary>
            /// A script whose start leads to a line showing line, to a Run Script of the path runs or, when it ends,
            /// to an End node.
            /// </summary>
            public SyncBuild Script(string path, string id, string line = null, string runs = null, bool ends = false)
            {
                Scripts.Add((path, id));
                if (line != null || runs != null || ends) Starts[path] = (line, runs);
                return this;
            }

            /// <summary>The script at path holds nodes with these ids too.</summary>
            public SyncBuild Nodes(string path, params string[] ids)
            {
                ScriptNodes[path] = ids;
                return this;
            }

            public SyncBuild Character(string id, string key, int? coins = null)
            {
                Characters.Add((id, key));
                if (coins != null) CharacterCoins[key] = coins.Value;
                return this;
            }

            /// <summary>The character at key carries name.</summary>
            public SyncBuild Named(string key, string name)
            {
                CharacterNames[key] = name;
                return this;
            }

            public SyncBuild DataAsset(string id)
            {
                DataAssets.Add(id);
                return this;
            }

            public SyncBuild Medium(string path, byte[] bytes)
            {
                Media.Add((path, bytes));
                return this;
            }

            public void WriteTo(string folder)
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
                Directory.CreateDirectory(folder);

                var project = new JObject
                {
                    ["version"] = "1.8.3",
                    ["apiVersion"] = "1.0",
                    ["metadata"] = new JObject
                    {
                        ["title"] = "Sync Fixture", ["description"] = "", ["created"] = Modified,
                        ["modified"] = Modified
                    },
                    ["startupScript"] = Scripts.Count > 0 ? Scripts[0].Path : ""
                };
                if (ListsContents)
                {
                    var scripts = new JArray();
                    foreach (var (path, id) in Scripts) scripts.Add(new JObject { ["path"] = path, ["id"] = id });
                    var media = new JArray();
                    foreach (var (path, _) in Media) media.Add(path);
                    project["projectId"] = ProjectId;
                    project["dataOnly"] = DataOnly;
                    project["contents"] = new JObject { ["scripts"] = scripts, ["media"] = media };
                    if (SkippedSources.Count > 0) project["skippedSources"] = new JArray(SkippedSources.ToArray());
                }
                Write(folder, "project.json", project.ToString());

                var poolMedia = new List<string>();
                foreach (var (path, bytes) in Media)
                {
                    if (bytes != null) WriteBytes(folder, path, bytes);
                    if (!ScriptMedia.ContainsValue(path)) poolMedia.Add(path);
                }
                Write(folder, "global-variables.json", new JObject
                {
                    ["variables"] = new JObject(), ["strings"] = new JObject(), ["assets"] = Registry(poolMedia)
                }.ToString());

                foreach (var (path, id) in Scripts)
                {
                    if (MissingScripts.Contains(path)) continue;
                    var used = new List<string>();
                    if (ScriptMedia.TryGetValue(path, out string medium)) used.Add(medium);
                    // Each script's start node names its id, so a test can tell whose data an asset holds. One that
                    // leads somewhere is node 0, as StoryFlow Editor exports it.
                    var script = new JObject
                    {
                        ["id"] = id,
                        ["startNode"] = "n-" + id,
                        ["nodes"] = new JObject(),
                        ["connections"] = new JArray(),
                        ["variables"] = new JObject(),
                        ["strings"] = new JObject(),
                        ["assets"] = Registry(used),
                        ["flows"] = new JArray()
                    };
                    if (Starts.TryGetValue(path, out var start))
                    {
                        script["startNode"] = "0";
                        script["nodes"] = new JObject
                        {
                            ["0"] = new JObject { ["type"] = "start", ["id"] = "0" },
                            ["next"] = start.Line != null
                                ? new JObject { ["type"] = "dialogue", ["id"] = "next", ["text"] = "line" }
                                : start.Runs != null
                                    ? new JObject { ["type"] = "runScript", ["id"] = "next", ["script"] = start.Runs }
                                    : new JObject { ["type"] = "end", ["id"] = "next" }
                        };
                        if (start.Line != null)
                            script["strings"] = new JObject { ["en"] = new JObject { ["line"] = start.Line } };
                        script["connections"] = new JArray
                        {
                            new JObject
                            {
                                ["id"] = "start", ["source"] = "0", ["target"] = "next", ["sourceHandle"] = "source-0-",
                                ["targetHandle"] = "target-next-"
                            }
                        };
                    }
                    if (ScriptNodes.TryGetValue(path, out var nodeIds))
                    {
                        foreach (string nodeId in nodeIds)
                            ((JObject)script["nodes"])[nodeId] = new JObject { ["type"] = "end", ["id"] = nodeId };
                    }
                    Write(folder, path, script.ToString());
                }

                var characters = new JObject();
                var index = new JObject();
                foreach (var (id, key) in Characters)
                {
                    var variables = new JObject();
                    if (CharacterCoins.TryGetValue(key, out int coins))
                    {
                        variables["var_coins"] = new JObject
                        {
                            ["id"] = "var_coins", ["name"] = "Coins", ["type"] = "integer", ["value"] = coins
                        };
                    }
                    characters[key] = new JObject
                    {
                        ["name"] = CharacterNames.TryGetValue(key, out string name) ? name : key,
                        ["variables"] = variables
                    };
                    index[id] = key;
                }
                foreach (string key in UnindexedCharacters)
                    characters[key] = new JObject { ["name"] = key, ["variables"] = new JObject() };
                if (characters.Count > 0)
                {
                    Write(folder, "characters.json", new JObject
                    {
                        ["characters"] = characters, ["strings"] = new JObject(), ["assets"] = new JObject()
                    }.ToString());
                }
                // A build that lists its contents always has both sidecars, empty or not, as an export writes them
                bool sidecars = ListsContents;
                if (CharacterIndexText != null)
                    Write(folder, "character-index.json", CharacterIndexText.Replace('\'', '"'));
                else if ((index.Count > 0 || sidecars) && !MissingSidecars.Contains("character-index.json"))
                {
                    Write(folder, "character-index.json",
                        new JObject { ["schemaVersion"] = "1", ["characters"] = index }.ToString());
                }

                var dataAssets = new JObject();
                foreach (string id in DataAssets)
                {
                    dataAssets[id] = new JObject
                    {
                        ["id"] = id, ["name"] = id, ["parent"] = null, ["variables"] = new JArray()
                    };
                }
                if ((dataAssets.Count > 0 || sidecars) && !MissingSidecars.Contains("data-assets.json"))
                    Write(folder, "data-assets.json", new JObject { ["dataAssets"] = dataAssets }.ToString());
            }

            private static JObject Registry(List<string> media)
            {
                var registry = new JObject();
                for (int i = 0; i < media.Count; i++)
                {
                    string type = media[i].EndsWith(".wav", StringComparison.Ordinal) ? "audio" : "image";
                    registry["m" + i] = new JObject { ["id"] = "m" + i, ["path"] = media[i], ["type"] = type };
                }
                return registry;
            }

            private static void Write(string folder, string path, string text)
            {
                string file = Path.Combine(folder, path);
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                File.WriteAllText(file, text);
            }

            private static void WriteBytes(string folder, string path, byte[] bytes)
            {
                string file = Path.Combine(folder, path);
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                File.WriteAllBytes(file, bytes);
            }
        }

        /// <summary>
        /// An empty Unity project, with fresh editor stubs and every console line captured, that syncs builds into
        /// Assets/StoryFlow. Put back as it was afterwards.
        /// </summary>
        private sealed class SyncFixture : IDisposable
        {
            private readonly string _previousDirectory;
            public readonly string Root;
            public readonly List<string> Logs = new List<string>();
            public readonly List<string> Warnings = new List<string>();
            public readonly List<string> Errors = new List<string>();

            public SyncFixture()
            {
                _previousDirectory = Directory.GetCurrentDirectory();
                Root = Path.Combine(Path.GetTempPath(), "storyflow-sync-tests-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(Path.Combine(Root, "Assets"));
                EditorStubs.Reset();
                Debug.OnLog += message => Logs.Add(message?.ToString());
                Debug.OnWarning += message => Warnings.Add(message?.ToString());
                Debug.OnError += message => Errors.Add(message?.ToString());
                Directory.SetCurrentDirectory(Root);
            }

            public StoryFlowProjectAsset Sync(SyncBuild build) => Sync(build, out _);

            public StoryFlowProjectAsset Sync(SyncBuild build, out StoryFlowImportReport report)
                => Sync(build, SyncOutput, out report);

            /// <summary>
            /// Syncs into the output folder as the caller names it, Assets/StoryFlow as typed. force is
            /// ImportProject's: every asset is rewritten.
            /// </summary>
            public StoryFlowProjectAsset Sync(SyncBuild build, string outputPath, out StoryFlowImportReport report,
                bool force = false)
            {
                string folder = Path.Combine(Root, "build");
                build.WriteTo(folder);
                return StoryFlowImporter.ImportProject(folder, outputPath, out report, force);
            }

            /// <summary>
            /// Syncs the build as every import did before the ownership record: as a build of an older StoryFlow
            /// Editor, which lists no contents, so the sync adds and updates assets and attributes none. What it made
            /// that a later build drops stays behind, a leftover.
            /// </summary>
            public StoryFlowProjectAsset SyncBeforeTheRecord(SyncBuild build)
            {
                build.ListsContents = false;
                return Sync(build);
            }

            /// <summary>The user's scene holds the asset at path, by its GUID.</summary>
            public void UserSceneUses(string path)
            {
                if (AssetDatabase.AssetPathToGUID(UserScene).Length == 0)
                    EditorStubs.Register(new UnityEngine.Object { name = "Level" }, UserScene);
                EditorStubs.AddDependency(UserScene, path);
            }

            public void Dispose()
            {
                Directory.SetCurrentDirectory(_previousDirectory);
                Debug.ClearHandlers();
                EditorStubs.Reset();
                try
                {
                    foreach (string file in Directory.GetFiles(Root, "*", SearchOption.AllDirectories))
                        File.SetAttributes(file, FileAttributes.Normal);
                }
                catch (IOException) { }
                TryDeleteDirectory(Root);
            }
        }
    }
}
