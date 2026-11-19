using System.Collections.Generic;
using StoryFlow.Data;
using UnityEditor;
using UnityEngine;

namespace StoryFlow.Editor
{
    /// <summary>
    /// The Clean Up Leftovers window, Tools > StoryFlow > Clean Up Leftovers...: what imports from before the ownership
    /// record left in an output folder (StoryFlowLeftovers.Find), each with its path, its kind, what uses it and its
    /// pair, ticked to go. Nothing happens until Remove, which cleans up the ticked ones (StoryFlowLeftovers.CleanUp)
    /// and leaves the unticked ones alone from then on (StoryFlowLeftovers.LeaveAlone), so syncs stop counting them.
    /// Media are listed only. Remove waits while the editor plays or compiles.
    /// </summary>
    public class StoryFlowLeftoversWindow : EditorWindow
    {
        [MenuItem("Tools/StoryFlow/Clean Up Leftovers...")]
        private static void ShowWindow()
        {
            var window = GetWindow<StoryFlowLeftoversWindow>("Clean Up Leftovers");
            window.minSize = new Vector2(760, 360);
            window.Find();
        }

        /// <summary>A leftover listed, and whether it is ticked to go.</summary>
        private sealed class Row
        {
            public StoryFlowLeftover Leftover;
            public bool Ticked = true;
        }

        private string outputPath;
        private StoryFlowProjectAsset project;
        private readonly List<Row> rows = new List<Row>();
        private string status = "";
        private MessageType statusType = MessageType.None;
        private Vector2 scroll;

        // OnGUI is a message Unity calls by name: Unity's EditorWindow declares none. The build-verification stubs
        // declare a virtual one, which this would hide.
#pragma warning disable CS0114
        private void OnGUI()
#pragma warning restore CS0114
        {
            EditorGUILayout.Space(8);
            EditorGUILayout.HelpBox(
                "Earlier syncs left these assets in the output folder, and no sync tracks them. Remove takes away " +
                "each ticked one that nothing uses. A ticked one in use takes the place of its pair when nothing " +
                "uses the pair, so what uses it gets the current content. Any other one stays, and a script that " +
                "stays refuses to start instead of playing old content. Unticked ones stay as they are, and syncs " +
                "stop counting them.",
                MessageType.Info);
            EditorGUILayout.Space(4);

            EditorGUILayout.LabelField("Output Path", EditorStyles.label);
            EditorGUILayout.BeginHorizontal();
            outputPath = EditorGUILayout.TextField(OutputPath());
            if (GUILayout.Button("Find", GUILayout.Width(80))) Find();
            EditorGUILayout.EndHorizontal();

            bool busy = EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling;
            if (busy)
            {
                EditorGUILayout.HelpBox(
                    "Clean Up Leftovers waits while the editor is in Play Mode or compiling scripts. Stop playing or " +
                    "let the compile finish, then press Remove.",
                    MessageType.Warning);
            }

            var candidates = rows.FindAll(row => row.Leftover.Kind != StoryFlowOwnedKind.Media);
            var media = rows.FindAll(row => row.Leftover.Kind == StoryFlowOwnedKind.Media);
            scroll = EditorGUILayout.BeginScrollView(scroll);
            if (candidates.Count > 0)
            {
                EditorGUILayout.Space(4);
                DrawHeader();
                foreach (var row in candidates) DrawRow(row, true);
            }
            if (media.Count > 0)
            {
                EditorGUILayout.Space(8);
                EditorGUILayout.LabelField("Media, listed only", EditorStyles.boldLabel);
                EditorGUILayout.HelpBox(
                    "Unity can't tell which media earlier syncs copied, so Remove leaves them where they are. Delete " +
                    "any you no longer need by hand.",
                    MessageType.None);
                DrawHeader();
                foreach (var row in media) DrawRow(row, false);
            }
            EditorGUILayout.EndScrollView();

            EditorGUILayout.Space(4);
            EditorGUI.BeginDisabledGroup(busy || project == null || candidates.Count == 0);
            if (GUILayout.Button("Remove", GUILayout.Height(28))) Remove();
            EditorGUI.EndDisabledGroup();

            if (!string.IsNullOrEmpty(status))
            {
                EditorGUILayout.Space(4);
                EditorGUILayout.HelpBox(status, statusType);
            }
        }

        /// <summary>The folder typed in, at first the one the Live Sync window syncs into.</summary>
        private string OutputPath()
        {
            if (outputPath == null)
                outputPath = EditorPrefs.GetString(StoryFlowLiveSyncServer.PrefKeyOutputPath, "Assets/StoryFlow");
            return outputPath;
        }

        private static void DrawHeader()
        {
            EditorGUILayout.BeginHorizontal();
            GUILayout.Space(24);
            GUILayout.Label("Asset", EditorStyles.boldLabel, GUILayout.MinWidth(200), GUILayout.ExpandWidth(true));
            GUILayout.Label("Kind", EditorStyles.boldLabel, GUILayout.Width(80));
            GUILayout.Label("Used by", EditorStyles.boldLabel, GUILayout.Width(220));
            GUILayout.Label("Pair", EditorStyles.boldLabel, GUILayout.Width(220));
            EditorGUILayout.EndHorizontal();
        }

        /// <summary>One leftover: its tick when it can go, its path, kind, what uses it and its pair.</summary>
        private static void DrawRow(Row row, bool tickable)
        {
            var leftover = row.Leftover;
            string usedBy = leftover.UsedBy.Count > 0 ? string.Join(", ", leftover.UsedBy) : "Nothing";
            EditorGUILayout.BeginHorizontal();
            if (tickable) row.Ticked = EditorGUILayout.Toggle(row.Ticked, GUILayout.Width(20));
            else GUILayout.Space(24);
            GUILayout.Label(new GUIContent(leftover.Path, leftover.Path), GUILayout.MinWidth(200),
                GUILayout.ExpandWidth(true));
            GUILayout.Label(KindName(leftover.Kind), GUILayout.Width(80));
            GUILayout.Label(new GUIContent(usedBy, usedBy), GUILayout.Width(220));
            GUILayout.Label(new GUIContent(leftover.PairedWith ?? "None", leftover.PairedWith), GUILayout.Width(220));
            EditorGUILayout.EndHorizontal();
        }

        private static string KindName(StoryFlowOwnedKind kind)
        {
            switch (kind)
            {
                case StoryFlowOwnedKind.Script:
                    return "Script";
                case StoryFlowOwnedKind.Character:
                    return "Character";
                case StoryFlowOwnedKind.DataAsset:
                    return "Data Asset";
                default:
                    return "Media";
            }
        }

        /// <summary>
        /// Lists what earlier syncs left in the output folder, every leftover ticked, or says there is none.
        /// </summary>
        private void Find()
        {
            rows.Clear();
            string folder = OutputPath().Replace('\\', '/').TrimEnd('/');
            project = AssetDatabase.LoadAssetAtPath<StoryFlowProjectAsset>(folder + "/Project.asset");
            if (project == null)
            {
                SetStatus($"Nothing to clean up: no project has been synced to {folder} yet.", MessageType.Info);
                return;
            }
            foreach (var leftover in StoryFlowLeftovers.Find(project)) rows.Add(new Row { Leftover = leftover });
            SetStatus(rows.Count == 0 ? $"Nothing to clean up: earlier syncs left nothing in {folder}." : "",
                MessageType.Info);
        }

        /// <summary>
        /// Cleans up the ticked leftovers and leaves the unticked ones alone, then lists what is left and says what
        /// happened to each.
        /// </summary>
        private void Remove()
        {
            if (project == null || EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling)
                return;
            var ticked = new List<StoryFlowLeftover>();
            var unticked = new List<StoryFlowLeftover>();
            foreach (var row in rows)
            {
                if (row.Leftover.Kind != StoryFlowOwnedKind.Media) (row.Ticked ? ticked : unticked).Add(row.Leftover);
            }

            var lines = new List<string>();
            var failures = new List<StoryFlowImportReport.Failure>();
            bool kept = false;
            if (ticked.Count > 0)
            {
                var report = StoryFlowLeftovers.CleanUp(ticked);
                lines.AddRange(report.ReconcileLines());
                failures.AddRange(report.Failures);
                kept = report.Kept.Count > 0;
            }
            if (unticked.Count > 0)
            {
                failures.AddRange(StoryFlowLeftovers.LeaveAlone(project, unticked).Failures);
                lines.Add(unticked.Count == 1
                    ? "Left 1 asset alone, and syncs no longer count it."
                    : $"Left {unticked.Count} assets alone, and syncs no longer count them.");
            }
            foreach (var failure in failures) lines.Add("Could not write " + failure);

            Find();
            SetStatus(string.Join("\n", lines),
                failures.Count > 0 ? MessageType.Error : kept ? MessageType.Warning : MessageType.Info);
        }

        private void SetStatus(string message, MessageType type)
        {
            status = message;
            statusType = type;
            Repaint();
        }
    }
}
