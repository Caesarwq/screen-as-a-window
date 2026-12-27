// Menu: AR462 > 1 Sahneyi Kur, AR462 > 2 Derle ve Calistir
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class ProjectSetup
{
    const string ScenePath = "Assets/Scenes/Main.unity";

    [MenuItem("AR462/1 Sahneyi Kur")]
    public static void CreateScene()
    {
        if (System.IO.File.Exists(ScenePath) &&
            !EditorUtility.DisplayDialog("AR462", "Main sahnesi zaten var. Bastan kurulsun mu?", "Evet", "Hayir"))
            return;

        var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
        var go = new GameObject("Tracker");
        go.AddComponent<CvTest>();
        go.AddComponent<WindowModel>();
        go.AddComponent<MarkerOverlay>();
        go.AddComponent<MonitorTracker>();

        System.IO.Directory.CreateDirectory("Assets/Scenes");
        EditorSceneManager.SaveScene(scene, ScenePath);
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        PlayerSettings.runInBackground = true;
        AssetDatabase.SaveAssets();
        Debug.Log("[AR462] Sahne hazir: " + ScenePath);
    }

    [MenuItem("AR462/2 Derle ve Calistir")]
    public static void BuildAndRun()
    {
        BuildPipeline.BuildPlayer(new[] { ScenePath }, "Builds/ScreenAsWindow.exe",
            BuildTarget.StandaloneWindows64, BuildOptions.AutoRunPlayer);
    }
}
