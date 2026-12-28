using UnityEngine;

namespace FlagRush
{
    /// <summary>Makes the game run from any scene, even an empty one: press Play and go.</summary>
    public static class Bootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Init()
        {
#if UNITY_2023_1_OR_NEWER
            var gm = Object.FindAnyObjectByType<GameManager>();
#else
            var gm = Object.FindObjectOfType<GameManager>();
#endif
            if (gm == null) gm = new GameObject("GameManager").AddComponent<GameManager>();
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-smoke") >= 0)
                gm.gameObject.AddComponent<SmokeTest>();
        }
    }
}
