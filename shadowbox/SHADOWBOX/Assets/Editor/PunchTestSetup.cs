using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// SHADOWBOX > Punch Test Ground
// Builds Assets/Scenes/PunchTest.unity as a COPY of the Show scene with the show switched off:
// no crowd, entrance or loading screen, a dummy that stands still, and a panel listing every punch
// the camera link delivers. Show.unity and Training.unity are never saved or changed.
public static class PunchTestSetup
{
    const string Source = "Assets/Scenes/Show.unity";
    const string Target = "Assets/Scenes/PunchTest.unity";

    [MenuItem("SHADOWBOX/Punch Test Ground")]
    static void Build()
    {
        if (EditorApplication.isPlaying) { Debug.LogWarning("Stop Play mode first, then run SHADOWBOX > Punch Test Ground."); return; }
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        var scene = EditorSceneManager.OpenScene(Source, OpenSceneMode.Single);

        Off("Show");            // ShowBuilder: crowd, lights, entrances, referee
        Off("ShowGraphics");    // post effects, blood, result card, arena dressing

        var match = Object.FindFirstObjectByType<Match>();
        if (match == null) { Debug.LogError("PunchTest: no Match object in " + Source); return; }
        match.showMode = false;          // one plain round, no loading screen, silent
        match.entrances = false;
        match.rounds = 1;
        match.roundSeconds = 1000000f;   // the round never times out

        var link = Object.FindFirstObjectByType<PiLink>();
        if (link != null)
        {
            link.pilotPlayerFromPi = true;
            link.visionSource = PiLink.VisionSource.ThisPC;
            link.practiceDummy = true;
            link.easierOpponentOnCamera = false;
        }
        else Debug.LogWarning("PunchTest: no PiLink in " + Source + " - the camera will not control anything.");

        var rig = new GameObject("PunchTestRig");
        rig.AddComponent<PunchTestRig>();
        rig.AddComponent<ComboSystem>();           // so punches are buffered exactly as in the real game

        // Save under the new name. SaveScene with a path is "save as": Show.unity on disk is untouched.
        if (EditorSceneManager.SaveScene(scene, Target))
            Debug.Log("PunchTest: ready. Run pi/run_laptop_cam.bat, then press Play. (" + Target + ")");
        else
            Debug.LogError("PunchTest: could not save " + Target);
    }

    [MenuItem("SHADOWBOX/Open Main Game (Show scene)")]
    static void OpenMain()
    {
        if (EditorApplication.isPlaying) { Debug.LogWarning("Stop Play mode first."); return; }
        if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) EditorSceneManager.OpenScene(Source, OpenSceneMode.Single);
    }

    static void Off(string name)
    {
        var g = GameObject.Find(name);
        if (g != null) g.SetActive(false);
        else Debug.LogWarning("PunchTest: object '" + name + "' not found in " + Source + " (already absent, carrying on)");
    }
}
