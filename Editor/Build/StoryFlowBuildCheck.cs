using System.Collections.Generic;
using StoryFlow.Data;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace StoryFlow.Editor
{
    /// <summary>
    /// Warns at build time when no StoryFlow project will be discoverable in the
    /// built player. Runtime discovery reads StoryFlowSettings.DefaultProject
    /// (settings asset in Resources), then a Resources asset named "Project",
    /// then any loaded project asset. Scene references also work but cannot be
    /// verified cheaply here, so this check only warns and never fails the build.
    /// </summary>
    public class StoryFlowBuildCheck : IPreprocessBuildWithReport
    {
        public int callbackOrder => 0;

        public void OnPreprocessBuild(BuildReport report)
        {
            // No project assets at all: the plugin is installed but unused
            string[] projectGuids = AssetDatabase.FindAssets("t:StoryFlowProjectAsset");
            if (projectGuids.Length == 0)
                return;

            // Anchor 1: settings reachable the way the runtime loads them
            // (Resources.Load), with a project assigned
            var settings = Resources.Load<StoryFlowSettings>("StoryFlowSettings");
            if (settings != null && settings.DefaultProject != null)
                return;

            // Anchor 2: the asset the runtime's Resources.Load("Project") finds, one named Project directly
            // inside a Resources folder. Under another name or in a subfolder it ships but is never loaded.
            foreach (string guid in projectGuids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid).Replace("\\", "/");
                if (path.EndsWith("/Resources/Project.asset", System.StringComparison.Ordinal))
                    return;
            }

            Debug.LogWarning(
                "[StoryFlow] Build check: this project contains project assets imported from StoryFlow Editor, but none is " +
                "anchored for player builds. Unless a scene in the build references the project asset, " +
                "dialogue will fail at runtime with \"no StoryFlow Editor project found\". Fix: open " +
                "Edit > Project Settings > StoryFlow and assign Default Project (or re-import your " +
                "StoryFlow Editor project, which assigns it automatically).");
        }
    }

    /// <summary>
    /// Logs an error at build time for each StoryFlow component of a scene the build takes whose Script names a script
    /// asset deleted since it was assigned (StoryFlowMissingScripts): a build writes such a reference as none, so the
    /// player would play the project's startup script in its place. It only reports: the build goes on and the player
    /// behaves as before. Unity also calls it with no report while entering Play Mode, where it does nothing, since
    /// starting such a component reports it there.
    /// </summary>
    public class StoryFlowSceneBuildCheck : IProcessSceneWithReport
    {
        public int callbackOrder => 0;

        public void OnProcessScene(Scene scene, BuildReport report)
        {
            if (report == null) return;

            var components = new List<StoryFlowComponent>();
            foreach (var root in scene.GetRootGameObjects())
                components.AddRange(root.GetComponentsInChildren<StoryFlowComponent>(true));
            foreach (string error in StoryFlowMissingScripts.BuildErrors(scene.path, components))
                Debug.LogError(error);
        }
    }
}
