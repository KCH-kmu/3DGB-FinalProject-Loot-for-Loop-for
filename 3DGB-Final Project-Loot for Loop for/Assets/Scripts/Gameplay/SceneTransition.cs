using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Full-screen fade: fades to black with a message, loads the scene, then fades back in.
// Lives across the scene change (DontDestroyOnLoad) and removes itself afterwards.
public sealed class SceneTransition : MonoBehaviour
{
    public const float FadeSeconds = .8f;
    public static bool IsRunning => current;
    static SceneTransition current;
    CanvasGroup group;
    Text label;

    public static bool Load(string scene, string messageKey)
    {
        if (current || !Application.CanStreamedLevelBeLoaded(scene)) return false;
        var go = new GameObject("SceneTransition", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(CanvasGroup));
        DontDestroyOnLoad(go);
        current = go.AddComponent<SceneTransition>();
        current.Build(GameplayLocalization.Text(messageKey));
        current.StartCoroutine(current.Run(scene));
        return true;
    }

    void Build(string message)
    {
        var canvas = GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 1000;
        var scaler = GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1565, 870);
        group = GetComponent<CanvasGroup>(); group.alpha = 0; group.blocksRaycasts = true;
        var black = new GameObject("Black", typeof(RectTransform), typeof(Image));
        black.transform.SetParent(transform, false);
        Stretch(black.GetComponent<RectTransform>());
        black.GetComponent<Image>().color = Color.black;
        var text = new GameObject("Message", typeof(RectTransform), typeof(Text));
        text.transform.SetParent(transform, false);
        Stretch(text.GetComponent<RectTransform>());
        label = text.GetComponent<Text>();
        var settings = Resources.Load<InventoryUiSettings>("InventoryUiSettings");
        label.font = settings && settings.font ? settings.font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        label.fontSize = 30; label.alignment = TextAnchor.MiddleCenter; label.color = new Color(.9f, .9f, .9f);
        label.text = message;
    }

    static void Stretch(RectTransform rect) { rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = rect.offsetMax = Vector2.zero; }

    IEnumerator Run(string scene)
    {
        yield return Fade(0, 1);
        var operation = SceneManager.LoadSceneAsync(scene, LoadSceneMode.Single);
        if (operation != null) yield return operation;
        yield return null; // let the new scene run its first frame under the black screen
        label.text = "";
        yield return Fade(1, 0);
        current = null;
        Destroy(gameObject);
    }

    IEnumerator Fade(float from, float to)
    {
        for (float t = 0; t < FadeSeconds; t += Time.unscaledDeltaTime)
        {
            group.alpha = Mathf.Lerp(from, to, Mathf.SmoothStep(0, 1, t / FadeSeconds));
            yield return null;
        }
        group.alpha = to;
    }
}
