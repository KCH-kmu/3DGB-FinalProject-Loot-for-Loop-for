using UnityEngine;

// Builds open as a borderless window covering the monitor. Unity otherwise reuses the
// window mode saved in the registry by an earlier run, so it is applied on every start.
// The title's fullscreen toggle switches to a 1280x720 bordered window and is remembered.
public static class WindowMode
{
    public const string PrefKey = "Title.Fullscreen";
    public static bool Borderless => PlayerPrefs.GetInt(PrefKey, 1) != 0;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void ApplySaved()
    {
        if (!Application.isEditor) Set(Borderless);
    }

    public static void Set(bool borderless)
    {
        PlayerPrefs.SetInt(PrefKey, borderless ? 1 : 0);
        if (Application.isEditor) return;
        if (borderless)
            Screen.SetResolution(Display.main.systemWidth, Display.main.systemHeight, FullScreenMode.FullScreenWindow);
        else
            Screen.SetResolution(1280, 720, FullScreenMode.Windowed);
    }
}
