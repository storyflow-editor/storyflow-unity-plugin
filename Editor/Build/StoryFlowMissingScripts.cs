using System.Collections.Generic;

namespace StoryFlow.Editor
{
    /// <summary>
    /// What the build check says about the StoryFlow components of a scene a build takes: an error for each whose
    /// Script names a script asset deleted since it was assigned. A player build writes such a reference as none, so
    /// the component would play the project's startup script in its place. Only the editor can still tell.
    /// StoryFlowSceneBuildCheck logs them; the build goes on.
    /// </summary>
    internal static class StoryFlowMissingScripts
    {
        /// <summary>
        /// "[StoryFlow] Build check, Assets/Scenes/Level.unity: NPCs/Guard has no script assigned." for each component
        /// of the scene at scenePath whose script asset is gone, in the order given.
        /// </summary>
        internal static List<string> BuildErrors(string scenePath, IEnumerable<StoryFlowComponent> components)
        {
            var errors = new List<string>();
            foreach (var component in components)
            {
                string error = component.GetMissingScriptError();
                if (error != null) errors.Add($"[StoryFlow] Build check, {scenePath}: {error}");
            }
            return errors;
        }
    }
}
