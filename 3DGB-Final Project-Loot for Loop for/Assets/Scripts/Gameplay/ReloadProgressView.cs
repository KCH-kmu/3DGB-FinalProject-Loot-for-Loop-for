using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Screen-space ring follows the pointer and never intercepts shooting or inventory input.
public sealed class ReloadProgressView : MonoBehaviour
{
    PlayerWeaponController weapons;
    PlayerInventory inventory;
    RectTransform ring;
    Image progress;
    Sprite ringSprite;
    Texture2D ringTexture;
    public bool IsVisible => ring && ring.gameObject.activeSelf;
    public float FillAmount => progress ? progress.fillAmount : 0;

    public void Initialize(PlayerWeaponController controller)
    {
        weapons = controller;
        var canvasObject = new GameObject("ReloadTimerCanvas", typeof(RectTransform), typeof(Canvas));
        canvasObject.transform.SetParent(transform, false);
        var canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 150;
        ring = new GameObject("ReloadTimer", typeof(RectTransform)).GetComponent<RectTransform>();
        ring.SetParent(canvasObject.transform, false);
        ring.anchorMin = ring.anchorMax = Vector2.zero;
        ring.sizeDelta = new Vector2(52, 52);

        ringTexture = new Texture2D(96, 96, TextureFormat.RGBA32, false) { name = "ReloadRing", filterMode = FilterMode.Bilinear };
        var pixels = new Color[96 * 96];
        for (int y = 0; y < 96; y++)
            for (int x = 0; x < 96; x++)
            {
                float distance = Vector2.Distance(new Vector2(x + .5f, y + .5f), new Vector2(48, 48));
                pixels[y * 96 + x] = new Color(1, 1, 1, Mathf.Clamp01(Mathf.Min(distance - 36, 44 - distance)));
            }
        ringTexture.SetPixels(pixels); ringTexture.Apply(false, false);
        ringSprite = Sprite.Create(ringTexture, new Rect(0, 0, 96, 96), new Vector2(.5f, .5f), 100, 0, SpriteMeshType.FullRect);
        MakeRing("Track", new Color(.04f, .06f, .08f, .85f));
        progress = MakeRing("Progress", new Color(1, .82f, .3f, 1));
        progress.type = Image.Type.Filled; progress.fillMethod = Image.FillMethod.Radial360;
        progress.fillOrigin = (int)Image.Origin360.Top; progress.fillClockwise = true;

        ring.gameObject.SetActive(false);
    }
    Image MakeRing(string name, Color color)
    {
        var image = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        image.transform.SetParent(ring, false);
        image.rectTransform.anchorMin = Vector2.zero; image.rectTransform.anchorMax = Vector2.one;
        image.rectTransform.offsetMin = image.rectTransform.offsetMax = Vector2.zero;
        image.sprite = ringSprite; image.color = color; image.raycastTarget = false;
        return image;
    }
    void LateUpdate()
    {
        if (!ring) return;
        var state = weapons ? weapons.Current : null;
        if (!inventory) inventory = GetComponent<PlayerInventory>();
        // The same ring shows a food/drink/medicine use timer (green) and the reload timer (amber).
        bool usingItem = inventory && inventory.IsUsingItem && Mouse.current != null;
        bool visible = usingItem || (weapons && weapons.CanControl && state != null && state.IsReloading && Mouse.current != null);
        ring.gameObject.SetActive(visible);
        if (!visible) return;
        ring.anchoredPosition = Mouse.current.position.ReadValue();
        progress.color = usingItem ? new Color(.45f, .9f, .55f, 1) : new Color(1, .82f, .3f, 1);
        progress.fillAmount = usingItem ? inventory.ItemUseProgress : state.ReloadProgress(Time.time);
    }
    void OnDisable() { if (ring) ring.gameObject.SetActive(false); }
    void OnDestroy()
    {
        if (ringSprite) Destroy(ringSprite);
        if (ringTexture) Destroy(ringTexture);
    }
}
