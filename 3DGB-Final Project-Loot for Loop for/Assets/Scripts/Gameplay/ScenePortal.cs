using UnityEngine;

[RequireComponent(typeof(BoxCollider))]
public sealed class ScenePortal : MonoBehaviour
{
    [SerializeField] string destinationScene = "Game";
    bool loading;
    void Reset() => GetComponent<BoxCollider>().isTrigger = true;
    void OnTriggerEnter(Collider other)
    {
        var player = other.GetComponentInParent<TopDownPlayer>();
        if (player && !loading) Travel(player);
    }
    // Fades out with a loading message, loads the destination and fades back in (SceneTransition).
    void Travel(TopDownPlayer player)
    {
        if (!Application.CanStreamedLevelBeLoaded(destinationScene))
        {
            Debug.LogError("Portal destination is not enabled in Build Settings: " + destinationScene, this);
            return;
        }
        string message = destinationScene == "Hideout_Bunker" ? "loading.returning" : "loading.forest";
        if (!SceneTransition.Load(destinationScene, message)) return;
        loading = true;
        player.InputEnabled = false;
        GameAudio.Play(Sfx.Travel, 1, 0);
    }
}
