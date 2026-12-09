#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;

namespace WutheringPrototype.EditorTools
{
    /// <summary>
    /// Lets an external process drive play mode deterministically:
    /// create Temp/run_play.trigger  -> enters play mode
    /// create Temp/stop_play.trigger -> exits play mode
    /// Used for automated verification without relying on window focus.
    /// </summary>
    [InitializeOnLoad]
    public static class PlayModeTrigger
    {
        private static readonly string RunFile = Path.GetFullPath(Path.Combine(Application.dataPath, "../Temp/run_play.trigger"));
        private static readonly string StopFile = Path.GetFullPath(Path.Combine(Application.dataPath, "../Temp/stop_play.trigger"));

        static PlayModeTrigger()
        {
            EditorApplication.update += Tick;
        }

        private static void Tick()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                if (EditorApplication.isPlaying && File.Exists(StopFile))
                {
                    TryDelete(StopFile);
                    Debug.Log("[ProtoTrigger] exiting play mode");
                    EditorApplication.ExitPlaymode();
                }
                return;
            }

            if (File.Exists(RunFile))
            {
                TryDelete(RunFile);
                Debug.Log("[ProtoTrigger] entering play mode");
                EditorApplication.EnterPlaymode();
            }
        }

        private static void TryDelete(string path)
        {
            try { File.Delete(path); } catch { /* ignore */ }
        }
    }
}
#endif
