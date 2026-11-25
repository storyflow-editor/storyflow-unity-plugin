#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using StoryFlow;
using StoryFlow.Data;
using StoryFlow.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

// Live Sync's moves and removals in the real editor, where an asset's GUID lives in its .meta, a scene or a
// ScriptableObject holds an asset by that GUID and an asset modification processor can refuse a move or a removal. Also
// what a component does once the script asset it holds is deleted, which only the real editor shows: Unity keeps such a
// reference as one to an asset that is gone. RunReconcileUnity.ps1 runs these in batch mode, hidden.
// UnusedRemovalGoesToTheTrash puts one small test asset in the recycle bin each run, the way a sync without version
// control removes one.
public class ReconcileUnityTests
{
    private const string Output = "Assets/ReconcileSync";
    private const string User = "Assets/ReconcileUser";
    private const string ProjectId = "6f1c2a4e-8b3d-4c5e-9f70-1a2b3c4d5e6f";
    private const string FirstExport = "2026-11-17T09:00:00.000Z";
    private const string SecondExport = "2026-11-18T10:30:00.000Z";
    private const string ThirdExport = "2026-11-19T08:00:00.000Z";

    private static readonly string IdA = new string('a', 32);
    private static readonly string IdB = new string('b', 32);
    private static readonly string IdC = new string('c', 32);

    private string _build;

    [SetUp]
    public void SetUp()
    {
        _build = Path.Combine(Path.GetTempPath(), "storyflow-reconcile-build-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_build);
        if (!AssetDatabase.IsValidFolder(User)) AssetDatabase.CreateFolder("Assets", "ReconcileUser");
        ReconcileRefusals.Moves.Clear();
        ReconcileRefusals.Removals.Clear();
    }

    [TearDown]
    public void TearDown()
    {
        ReconcileRefusals.Moves.Clear();
        ReconcileRefusals.Removals.Clear();
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        AssetDatabase.DeleteAsset(Output);
        AssetDatabase.DeleteAsset(User);
        Directory.Delete(_build, true);
    }

    [Test]
    public void MoveKeepsGuidAndSceneReference()
    {
        WriteBuild(FirstExport, true, ("old/intro.json", IdA), ("scripts/main.json", IdB));
        StoryFlowImporter.ImportProject(_build, Output);
        string from = Output + "/old/intro.asset";
        string guid = AssetDatabase.AssetPathToGUID(from);

        // A scene of the user's that is open in the editor and a ScriptableObject of theirs hold the script. The script
        // is loaded once the scene is open: opening a scene unloads every asset only a C# variable holds, while the
        // open scene keeps the script loaded, as a user's open scene does.
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var script = AssetDatabase.LoadAssetAtPath<StoryFlowScriptAsset>(from);
        Assert.IsNotNull(script, "the first sync imports the script");
        new GameObject("Dialogue").AddComponent<StoryFlowComponent>().Script = script;
        Assert.IsTrue(EditorSceneManager.SaveScene(scene, User + "/Level.unity"), "the scene is saved");
        var holder = ScriptableObject.CreateInstance<StoryFlowProjectAsset>();
        holder.StartupScript = script;
        AssetDatabase.CreateAsset(holder, User + "/Holder.asset");
        AssetDatabase.SaveAssets();

        // The script moves in StoryFlow Editor.
        WriteBuild(SecondExport, true, ("act1/intro.json", IdA), ("scripts/main.json", IdB));
        var project = StoryFlowImporter.ImportProject(_build, Output, out var report);

        string to = Output + "/act1/intro.asset";
        Assert.AreEqual(to, AssetDatabase.GUIDToAssetPath(guid), "the GUID follows the asset");
        Assert.IsTrue(File.Exists(to + ".meta") && !File.Exists(from) && !File.Exists(from + ".meta"),
            "the .meta moved with it");
        StringAssert.Contains("guid: " + guid, File.ReadAllText(to + ".meta"), "and still names the GUID");
        Assert.AreSame(script, AssetDatabase.LoadAssetAtPath<StoryFlowScriptAsset>(to),
            "the scene open in the editor still holds the same asset, now at its new path");
        Assert.AreSame(script, project.GetScriptByPath("act1/intro.json"), "the project finds it at its new path");
        Assert.AreEqual("act1/intro.json", script.ScriptPath, "the import updated it in place");
        StringAssert.Contains("ScriptPath: act1/intro.json", File.ReadAllText(to), "and saved the path to its file");
        CollectionAssert.Contains(AssetDatabase.GetDependencies(User + "/Holder.asset", false), to,
            "the ScriptableObject still holds it");
        CollectionAssert.Contains(AssetDatabase.GetDependencies(User + "/Level.unity", false), to,
            "and the scene");

        // Opened from disk again, the scene finds the moved script by its GUID.
        EditorSceneManager.OpenScene(User + "/Level.unity", OpenSceneMode.Single);
        var component = SceneManager.GetActiveScene().GetRootGameObjects()[0].GetComponent<StoryFlowComponent>();
        Assert.AreSame(script, component.Script, "the scene's component still holds the script");

        Assert.AreEqual(new[] { "Moved " + from + " to " + to + "." }, report.Moved.ToArray(), "the report says so");
        Assert.IsFalse(AssetDatabase.IsValidFolder(Output + "/old") || Directory.Exists(Output + "/old") ||
            File.Exists(Output + "/old.meta"), "the folder the move emptied is gone, its .meta with it");
        var entry = SyncedProject().OwnedEntries.Find(item => item.Identity == IdA);
        Assert.IsTrue(entry != null && entry.Guid == guid && entry.SourcePath == "act1/intro.json",
            "the record follows the script");
    }

    [Test]
    public void ProjectAssetWrittenBeforeTheRecordSyncs()
    {
        // A build from an older StoryFlow Editor, then the asset as a plugin from before the record wrote it: without
        // the record's fields.
        WriteBuild(FirstExport, false, ("scripts/a.json", IdA), ("scripts/b.json", IdB));
        StoryFlowImporter.ImportProject(_build, Output);
        string projectPath = Output + "/Project.asset";
        string aGuid = AssetDatabase.AssetPathToGUID(Output + "/scripts/a.asset");
        var lines = new List<string>(File.ReadAllLines(projectPath));
        int removed = lines.RemoveAll(line => Regex.IsMatch(line,
            "^  (SyncedProjectId|LastReconciledExport|RecordVersion|OwnedEntries|ScriptAliases|CharacterAliases):"));
        Assert.AreEqual(6, removed, "the record's fields were in the file");
        File.WriteAllLines(projectPath, lines);
        AssetDatabase.ImportAsset(projectPath, ImportAssetOptions.ForceUpdate);
        var project = AssetDatabase.LoadAssetAtPath<StoryFlowProjectAsset>(projectPath);
        Assert.IsNotNull(project, "the older asset loads");
        Assert.AreEqual(0, project.RecordVersion, "with no record");
        Assert.IsEmpty(project.OwnedEntries, "listing nothing");

        // A build that lists its contents syncs into it: the first reconciling sync adopts what is there.
        WriteBuild(SecondExport, true, ("scripts/a.json", IdA), ("scripts/b.json", IdB));
        project = StoryFlowImporter.ImportProject(_build, Output, out var report);
        Assert.IsNull(report.NotReconciledReason, "the sync reconciles");
        Assert.AreEqual(1, project.RecordVersion, "the record is written");
        Assert.AreEqual(ProjectId, project.SyncedProjectId, "for the build's project");
        Assert.AreEqual(aGuid, project.OwnedEntries.Find(item => item.Identity == IdA)?.Guid,
            "the record adopts the asset already there");
        StringAssert.Contains("RecordVersion: 1", File.ReadAllText(projectPath), "and is saved to disk");

        // The next sync follows a move from that record.
        WriteBuild(ThirdExport, true, ("act1/a.json", IdA), ("scripts/b.json", IdB));
        StoryFlowImporter.ImportProject(_build, Output, out report);
        Assert.AreEqual(Output + "/act1/a.asset", AssetDatabase.GUIDToAssetPath(aGuid),
            "a moved script keeps its asset");
        Assert.AreEqual(1, report.Moved.Count, "one move");
    }

    [Test]
    public void RefusedMoveAndRemovalAreKept()
    {
        WriteBuild(FirstExport, true, ("scripts/main.json", IdA), ("scripts/b.json", IdB), ("scripts/c.json", IdC));
        StoryFlowImporter.ImportProject(_build, Output);
        string b = Output + "/scripts/b.asset";
        string c = Output + "/scripts/c.asset";
        string cGuid = AssetDatabase.AssetPathToGUID(c);
        // A processor refuses b's removal and c's move and removal.
        ReconcileRefusals.Removals.Add(b);
        ReconcileRefusals.Moves.Add(c);
        ReconcileRefusals.Removals.Add(c);

        // b is deleted and c moved in StoryFlow Editor.
        WriteBuild(SecondExport, true, ("scripts/main.json", IdA), ("act1/c.json", IdC));
        var project = StoryFlowImporter.ImportProject(_build, Output, out var report);
        TestContext.WriteLine(string.Join("\n", report.ReconcileLines()));

        Assert.IsTrue(File.Exists(b) && File.Exists(b + ".meta"), "a refused removal leaves the asset and its .meta");
        Assert.AreEqual(c, AssetDatabase.GUIDToAssetPath(cGuid), "a refused move leaves the asset where it was");
        string moved = Output + "/act1/c.asset";
        Assert.IsTrue(File.Exists(moved) && AssetDatabase.AssetPathToGUID(moved) != cGuid,
            "and the import makes the moved script a new asset at its path");
        CollectionAssert.Contains(report.Kept,
            "Kept " + b + ": it was deleted in StoryFlow Editor, but Unity refused to remove it.");
        // Kept and listed, both refusals named. MoveAsset may answer a processor's FailedMove with an error or with
        // nothing, and the move's refusal reads accordingly.
        string keptC = report.Kept.Find(line =>
            line.StartsWith("Kept " + c + ": its item is now at act1/c.json. ", StringComparison.Ordinal));
        Assert.IsNotNull(keptC, "c's old asset is listed as kept: " + string.Join(" | ", report.Kept));
        Assert.IsTrue(keptC.Contains("The sync could not move it there because Unity refused to move it") ||
            keptC.Contains("The sync could not move it there because Unity did not move it"),
            "the refused move is named: " + keptC);
        StringAssert.EndsWith(", nor remove it because Unity refused to remove it.", keptC,
            "and so is the refused removal");
        Assert.AreEqual(0, report.Moved.Count + report.Removed.Count, "nothing moved or removed");
        Assert.IsTrue(project.OwnedEntries.Exists(item => item.Identity == IdB && item.Pending), "b stays pending");
        Assert.IsTrue(project.OwnedEntries.Exists(item => item.Identity == IdC && item.Pending && item.Guid == cGuid),
            "and so does c's old asset");
    }

    [Test]
    public void UnusedRemovalGoesToTheTrash()
    {
        WriteBuild(FirstExport, true, ("scripts/main.json", IdA), ("scripts/b.json", IdB), ("scripts/c.json", IdC));
        StoryFlowImporter.ImportProject(_build, Output);
        string b = Output + "/scripts/b.asset";
        string c = Output + "/scripts/c.asset";
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        new GameObject("Dialogue").AddComponent<StoryFlowComponent>().Script =
            AssetDatabase.LoadAssetAtPath<StoryFlowScriptAsset>(c);
        Assert.IsTrue(EditorSceneManager.SaveScene(scene, User + "/Level.unity"), "the scene is saved");

        // b and c are deleted in StoryFlow Editor; a scene of the user's holds c.
        WriteBuild(SecondExport, true, ("scripts/main.json", IdA));
        var project = StoryFlowImporter.ImportProject(_build, Output, out var report);
        TestContext.WriteLine(string.Join("\n", report.ReconcileLines()));

        Assert.IsFalse(File.Exists(b) || File.Exists(b + ".meta"), "an unused asset leaves the project, its .meta too");
        Assert.IsNull(AssetDatabase.LoadAssetAtPath<StoryFlowScriptAsset>(b), "Unity no longer has it");
        Assert.AreEqual(new[] { "Removed " + b + ": it was deleted in StoryFlow Editor." }, report.Removed.ToArray(),
            "the report says so");
        Assert.IsTrue(File.Exists(c), "an asset a scene uses stays");
        Assert.AreEqual(new[] { "Kept " + c + ": it was deleted in StoryFlow Editor, but " + User + "/Level.unity " +
            "still uses it." }, report.Kept.ToArray(), "listed with the scene");
        Assert.IsFalse(project.OwnedEntries.Exists(item => item.Identity == IdB), "the record forgets b");
        Assert.IsTrue(project.OwnedEntries.Exists(item => item.Identity == IdC && item.Pending), "and keeps c pending");
    }

    [Test]
    public void DeletedScriptAssetLogsInsteadOfStartup()
    {
        WriteBuild(FirstExport, true, ("scripts/main.json", IdA), ("scripts/side.json", IdB));
        // The startup script shows a line, so a component that fell back to it would start a dialogue.
        Write("scripts/main.json", "{\"id\":\"" + IdA + "\",\"startNode\":\"0\",\"nodes\":{\"0\":{\"type\":\"start\"," +
            "\"id\":\"0\"},\"line\":{\"type\":\"dialogue\",\"id\":\"line\",\"text\":\"line\"}}," +
            "\"connections\":[{\"id\":\"start\",\"source\":\"0\",\"target\":\"line\",\"sourceHandle\":\"source-0-\"," +
            "\"targetHandle\":\"target-line-\"}],\"variables\":{},\"strings\":{\"en\":{\"line\":\"main\"}}," +
            "\"assets\":{},\"flows\":[]}");
        StoryFlowImporter.ImportProject(_build, Output);
        string side = Output + "/scripts/side.asset";

        // A scene of the user's: Guard holds side. Narrator holds no script, so it plays the startup script.
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var guard = new GameObject("Guard").AddComponent<StoryFlowComponent>();
        guard.transform.SetParent(new GameObject("NPCs").transform);
        guard.UIStyle = BuiltInUIStyle.None;
        guard.Script = AssetDatabase.LoadAssetAtPath<StoryFlowScriptAsset>(side);
        new GameObject("Narrator").AddComponent<StoryFlowComponent>().UIStyle = BuiltInUIStyle.None;
        Assert.IsTrue(EditorSceneManager.SaveScene(scene, User + "/Level.unity"), "the scene is saved");
        const string missing = "[StoryFlow] NPCs/Guard has no script assigned.";
        try
        {
            // side's asset is deleted while the scene is open
            Assert.IsTrue(AssetDatabase.DeleteAsset(side), "side's asset is deleted");
            UseProject(SyncedProject());
            LogAssert.Expect(LogType.Error, missing);
            guard.StartDialogue();
            Assert.IsFalse(guard.IsDialogueActive(), "the component says so instead of playing the startup script");

            // The scene opened again from disk, where the field names an asset that is not there
            EditorSceneManager.OpenScene(User + "/Level.unity", OpenSceneMode.Single);
            UseProject(SyncedProject());
            var roots = SceneManager.GetActiveScene().GetRootGameObjects();
            var reopened = Array.Find(roots, root => root.name == "NPCs").GetComponentInChildren<StoryFlowComponent>();
            var narrator = Array.Find(roots, root => root.name == "Narrator").GetComponent<StoryFlowComponent>();
            LogAssert.Expect(LogType.Error, missing);
            reopened.StartDialogue();
            Assert.IsFalse(reopened.IsDialogueActive(), "so does the reopened scene's component");

            narrator.StartDialogue();
            Assert.IsTrue(narrator.IsDialogueActive(),
                "a component with no script plays the startup script, as before");
            Assert.AreEqual("main", narrator.GetCurrentDialogue().Text, "whose line shows");
            narrator.StopDialogue();
        }
        finally
        {
            UseProject(null);
        }
    }

    /// <summary>
    /// Puts a StoryFlowManager for project in the open scene, or none for null. Edit mode calls no Awake, so the
    /// singleton is set as Awake sets it in a game.
    /// </summary>
    private static void UseProject(StoryFlowProjectAsset project)
    {
        var manager = project != null ? new GameObject("StoryFlow Manager").AddComponent<StoryFlowManager>() : null;
        typeof(StoryFlowManager).GetProperty("Instance").GetSetMethod(true).Invoke(null, new object[] { manager });
        if (manager != null) manager.SetProject(project);
    }

    /// <summary>
    /// The project asset the sync wrote into Output, loaded from the AssetDatabase each time. Opening a scene unloads
    /// every asset only a C# variable holds, so the project ImportProject returned is no longer loaded once one opens.
    /// </summary>
    private static StoryFlowProjectAsset SyncedProject()
    {
        var project = AssetDatabase.LoadAssetAtPath<StoryFlowProjectAsset>(Output + "/Project.asset");
        Assert.IsNotNull(project, "the sync wrote the project asset");
        return project;
    }

    /// <summary>
    /// Writes the build afresh: each script and project.json, with its contents list when listsContents, and then
    /// character-index.json and data-assets.json too, which StoryFlow Editor writes into every such build.
    /// </summary>
    private void WriteBuild(string modified, bool listsContents, params (string Path, string Id)[] scripts)
    {
        foreach (string file in Directory.GetFiles(_build, "*", SearchOption.AllDirectories)) File.Delete(file);
        var contents = new List<string>();
        foreach (var (path, id) in scripts)
        {
            Write(path, "{\"id\":\"" + id + "\",\"startNode\":\"n-" + id + "\",\"nodes\":{},\"connections\":[]," +
                "\"variables\":{},\"strings\":{},\"assets\":{},\"flows\":[]}");
            contents.Add("{\"path\":\"" + path + "\",\"id\":\"" + id + "\"}");
        }
        string project = "{\"version\":\"1.8.3\",\"apiVersion\":\"1.0\",\"metadata\":{\"title\":\"Reconcile\"," +
            "\"description\":\"\",\"created\":\"" + modified + "\",\"modified\":\"" + modified + "\"}," +
            "\"startupScript\":\"" + scripts[0].Path + "\"";
        if (listsContents)
        {
            project += ",\"projectId\":\"" + ProjectId + "\",\"dataOnly\":false,\"contents\":{\"scripts\":[" +
                string.Join(",", contents) + "],\"media\":[]}";
            Write("character-index.json", "{\"schemaVersion\":\"1\",\"characters\":{}}");
            Write("data-assets.json", "{\"dataAssets\":{}}");
        }
        Write("project.json", project + "}");
    }

    private void Write(string path, string text)
    {
        string file = Path.Combine(_build, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        File.WriteAllText(file, text);
    }
}

/// <summary>Refuses the moves and removals a test names, as a team's own asset modification processor may.</summary>
public class ReconcileRefusals : UnityEditor.AssetModificationProcessor
{
    public static readonly HashSet<string> Moves = new HashSet<string>();
    public static readonly HashSet<string> Removals = new HashSet<string>();

    private static AssetMoveResult OnWillMoveAsset(string sourcePath, string destinationPath)
    {
        return Moves.Contains(sourcePath) ? AssetMoveResult.FailedMove : AssetMoveResult.DidNotMove;
    }

    private static AssetDeleteResult OnWillDeleteAsset(string assetPath, RemoveAssetOptions options)
    {
        return Removals.Contains(assetPath) ? AssetDeleteResult.FailedDelete : AssetDeleteResult.DidNotDelete;
    }
}
#endif
