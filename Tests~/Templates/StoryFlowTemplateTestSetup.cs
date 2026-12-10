using System;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Readies the disposable project RunTemplatesUnity.ps1 runs the template tests in. It imports TextMeshPro's
/// Essential Resources and waits for them, as StoryFlow Editor's Live Sync probe does, sets the colour space to Gamma,
/// in which the parity captures are compared, and sets Active Input Handling to Both with -sfInputSystem, else to the
/// Input Manager. Unity runs it with -executeMethod and without -quit, so it exits itself: 0 once the project is
/// ready, 1 with the reason in the log.
/// </summary>
public static class StoryFlowTemplateTestSetup
{
    private const string DefaultFont = "Fonts & Materials/LiberationSans SDF";
    // PlayerSettings' activeInputHandler: 0 is the Input Manager alone, 2 both it and the Input System.
    private const int InputManager = 0;
    private const int BothInputs = 2;
    private static DateTime deadline;

    public static void Prepare()
    {
        try
        {
            deadline = DateTime.UtcNow.AddMinutes(4);
            if (!EnsureTextMeshProResources())
            {
                EditorApplication.update += WaitForTextMeshProResources;
                return;
            }
            Finish();
        }
        catch (Exception error)
        {
            Fail(error.ToString());
        }
    }

    private static bool EnsureTextMeshProResources()
    {
        if (Resources.Load<TMP_FontAsset>(DefaultFont) != null) return true;
        var package = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(TextMeshProUGUI).Assembly);
        Require(package != null, "TextMeshPro package is missing from the disposable Unity project");
        var essentials = Path.Combine(package.resolvedPath, "Package Resources", "TMP Essential Resources.unitypackage");
        Require(File.Exists(essentials), "TextMeshPro Essential Resources package is missing: " + essentials);
        // A fresh Unity project has the TMP code package but no default font.
        // Import the same Essentials a user imports before using TMP-based UI.
        // Unity 6.6 marks ImportPackage obsolete for UnityEditor.AssetPackage, which 2022.3 lacks.
#pragma warning disable CS0618
        AssetDatabase.ImportPackage(essentials, false);
#pragma warning restore CS0618
        return false;
    }

    private static void WaitForTextMeshProResources()
    {
        try
        {
            if (Resources.Load<TMP_FontAsset>(DefaultFont) == null)
            {
                if (DateTime.UtcNow > deadline)
                    Fail("Timed out importing TextMeshPro Essential Resources");
                return;
            }
            EditorApplication.update -= WaitForTextMeshProResources;
            Finish();
        }
        catch (Exception error)
        {
            Fail(error.ToString());
        }
    }

    private static void Finish()
    {
        PlayerSettings.colorSpace = ColorSpace.Gamma;
        Require(PlayerSettings.colorSpace == ColorSpace.Gamma, "The colour space stayed " + PlayerSettings.colorSpace);
        // Unity has no API for Active Input Handling, so it is set as the Input System sets it. Unity reads it at
        // startup, so the test run after this one takes it.
        var playerSettings = Resources.FindObjectsOfTypeAll<PlayerSettings>().FirstOrDefault();
        Require(playerSettings != null, "The project has no PlayerSettings");
        var settings = new SerializedObject(playerSettings);
        var inputHandler = settings.FindProperty("activeInputHandler");
        Require(inputHandler != null, "PlayerSettings has no activeInputHandler");
        inputHandler.intValue = Environment.GetCommandLineArgs().Contains("-sfInputSystem") ? BothInputs : InputManager;
        settings.ApplyModifiedPropertiesWithoutUndo();
        AssetDatabase.SaveAssets();
        Debug.Log("StoryFlowTemplateTestSetup: ready in Gamma, activeInputHandler " + inputHandler.intValue);
        EditorApplication.Exit(0);
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void Fail(string message)
    {
        EditorApplication.update -= WaitForTextMeshProResources;
        Debug.LogError("StoryFlowTemplateTestSetup: " + message);
        EditorApplication.Exit(1);
    }
}
