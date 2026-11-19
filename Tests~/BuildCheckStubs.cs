// The build callback interfaces StoryFlowBuildCheck.cs implements and the Scene one of them takes: the shared Unity
// stubs do not model them.
namespace UnityEditor.Build
{
    public interface IOrderedCallback
    {
        int callbackOrder { get; }
    }

    public interface IPreprocessBuildWithReport : IOrderedCallback
    {
        void OnPreprocessBuild(Reporting.BuildReport report);
    }

    public interface IProcessSceneWithReport : IOrderedCallback
    {
        void OnProcessScene(UnityEngine.SceneManagement.Scene scene, Reporting.BuildReport report);
    }
}

namespace UnityEngine.SceneManagement
{
    public struct Scene
    {
        public string path => "";
        public GameObject[] GetRootGameObjects() => new GameObject[0];
    }
}

namespace UnityEditor.Build.Reporting
{
    public class BuildReport
    {
    }
}
