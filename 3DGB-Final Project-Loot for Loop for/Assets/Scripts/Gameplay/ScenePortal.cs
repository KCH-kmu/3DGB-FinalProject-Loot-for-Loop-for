using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

[RequireComponent(typeof(BoxCollider))]
public sealed class ScenePortal : MonoBehaviour
{
    [SerializeField] string destinationScene = "Game";
    bool loading;
    GUIStyle messageStyle;
    void Reset() => GetComponent<BoxCollider>().isTrigger = true;
    void OnTriggerEnter(Collider other)
    {
        var player = other.GetComponentInParent<TopDownPlayer>();
        if (player && !loading) StartCoroutine(Travel(player));
    }
    IEnumerator Travel(TopDownPlayer player)
    {
        if (!Application.CanStreamedLevelBeLoaded(destinationScene))
        {
            Debug.LogError("Portal destination is not enabled in Build Settings: " + destinationScene, this);
            yield break;
        }
        loading = true;
        player.InputEnabled = false;
        GameAudio.Play(Sfx.Travel, 1, 0);
        var operation = SceneManager.LoadSceneAsync(destinationScene, LoadSceneMode.Single);
        if (operation == null) { loading = false; player.InputEnabled = true; yield break; }
        yield return operation;
    }
    void OnGUI()
    {
        if (SceneTransition.IsRunning) return; // nothing draws over the fade
        if (!loading) return;
        var player = FindAnyObjectByType<PlayerInventory>();
        if (player && player.IsOpen) return;
        var dialogue = player ? player.GetComponent<HideoutDialogue>() : null;
        if (dialogue && dialogue.IsBlocking) return;
        if (messageStyle == null) messageStyle = GameplayLocalization.MessageStyle(GUI.skin.box);
        GUI.Box(new Rect(16, 16, 410, 52), GameplayLocalization.Text("loading.forest"), messageStyle);
    }
}
