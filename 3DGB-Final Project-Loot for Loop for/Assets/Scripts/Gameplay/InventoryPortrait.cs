using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Copy the original visual hierarchy and skin bindings, without any gameplay components.
[DefaultExecutionOrder(200)]
public sealed class InventoryPortrait : MonoBehaviour
{
    readonly Dictionary<Transform, Transform> transforms = new Dictionary<Transform, Transform>();
    GameObject stage;
    RenderTexture texture;
    RawImage display;
    Transform sourcePlayer;
    WeaponState shownWeapon;
    bool pending;
    bool headOnly;
    float stageX;
    const int PortraitLayer = 31;

    public void Initialize(RawImage target, bool headOnly = false, float stageX = -1f)
    {
        display = target;
        display.raycastTarget = false;
        this.headOnly = headOnly;
        this.stageX = stageX < 0 ? (headOnly ? 1000f : 0f) : stageX;
    }

    public void Show(Transform player)
    {
        Release();
        sourcePlayer = player; pending = true;
    }

    void LateUpdate()
    {
        if (!sourcePlayer) return;
        var weapons = sourcePlayer.GetComponent<PlayerWeaponController>();
        var currentWeapon = weapons ? weapons.Current : null;
        if (!pending && currentWeapon == shownWeapon) return;
        // Weapon transforms and animation have settled before taking the front-view snapshot.
        ClearStage(); Build(sourcePlayer);
        shownWeapon = currentWeapon; pending = false;
    }

    Transform CopyTransform(Transform source)
    {
        if (transforms.TryGetValue(source, out var copy)) return copy;
        var parent = CopyTransform(source.parent);
        copy = new GameObject(source.name).transform;
        copy.gameObject.layer = PortraitLayer;
        copy.SetParent(parent, false);
        copy.localPosition = source.localPosition;
        copy.localRotation = source.localRotation;
        copy.localScale = source.localScale;
        transforms.Add(source, copy);
        return copy;
    }

    void Build(Transform player)
    {
        stage = new GameObject("InventoryPortraitStage");
        stage.transform.position = new Vector3(stageX, -10000, 0);
        var visualRoot = new GameObject("CharacterVisual").transform;
        visualRoot.SetParent(stage.transform, false);
        visualRoot.localScale = player.lossyScale;
        transforms.Add(player, visualRoot);
        Bounds bounds = default;
        bool hasBounds = false;
        foreach (var source in player.GetComponentsInChildren<Renderer>())
        {
            if (!source.enabled || source is LineRenderer || source is TrailRenderer || source is ParticleSystemRenderer) continue;
            Renderer renderer;
            var model = CopyTransform(source.transform);
            if (source is SkinnedMeshRenderer skin)
            {
                var copy = model.gameObject.AddComponent<SkinnedMeshRenderer>();
                copy.sharedMesh = skin.sharedMesh;
                var sourceBones = skin.bones;
                var bones = new Transform[sourceBones.Length];
                for (int i = 0; i < bones.Length; i++) bones[i] = sourceBones[i] ? CopyTransform(sourceBones[i]) : null;
                copy.bones = bones;
                copy.rootBone = skin.rootBone ? CopyTransform(skin.rootBone) : null;
                copy.localBounds = skin.localBounds;
                copy.quality = skin.quality;
                copy.updateWhenOffscreen = true;
                for (int i = 0; i < skin.sharedMesh.blendShapeCount; i++) copy.SetBlendShapeWeight(i, skin.GetBlendShapeWeight(i));
                renderer = copy;
            }
            else
            {
                var filter = source.GetComponent<MeshFilter>();
                if (!filter || !filter.sharedMesh) continue;
                model.gameObject.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
                renderer = model.gameObject.AddComponent<MeshRenderer>();
            }
            renderer.sharedMaterials = source.sharedMaterials;
            var properties = new MaterialPropertyBlock();
            source.GetPropertyBlock(properties); renderer.SetPropertyBlock(properties);
            for (int i = 0; i < source.sharedMaterials.Length; i++)
            {
                properties.Clear(); source.GetPropertyBlock(properties, i); renderer.SetPropertyBlock(properties, i);
            }
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            if (!hasBounds) { bounds = renderer.bounds; hasBounds = true; } else bounds.Encapsulate(renderer.bounds);
        }
        if (!hasBounds) { ClearStage(); return; }
        // Evaluate only the visual clone. Never freeze or rewind the live player's Animator.
        var sourceAnimator = player.GetComponentInChildren<Animator>();
        if (sourceAnimator && sourceAnimator.runtimeAnimatorController)
        {
            var pose = CopyTransform(sourceAnimator.transform).gameObject.AddComponent<Animator>();
            pose.avatar = sourceAnimator.avatar;
            pose.runtimeAnimatorController = sourceAnimator.runtimeAnimatorController;
            pose.applyRootMotion = false;
            pose.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            pose.Rebind();
            int idle = Animator.StringToHash("Base Layer.Idle");
            if (pose.HasState(0, idle)) { pose.Play(idle, 0, 0); pose.Update(0); }
            pose.enabled = false;
            hasBounds = false;
            foreach (var renderer in stage.GetComponentsInChildren<Renderer>())
            {
                if (!hasBounds) { bounds = renderer.bounds; hasBounds = true; }
                else bounds.Encapsulate(renderer.bounds);
            }
        }
        texture = new RenderTexture(320, headOnly ? 320 : 480, 24, RenderTextureFormat.ARGB32) { name = "InventoryPortraitTexture" };
        texture.Create(); display.texture = texture;
        var cameraObject = new GameObject("PortraitCamera", typeof(Camera));
        cameraObject.transform.SetParent(stage.transform, false);
        var camera = cameraObject.GetComponent<Camera>();
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(.08f, .12f, .16f, 0);
        camera.cullingMask = 1 << PortraitLayer;
        camera.orthographic = true; camera.aspect = headOnly ? 1 : 2f / 3f;
        camera.orthographicSize = Mathf.Max(bounds.size.y, bounds.size.x / camera.aspect) * .56f;
        Vector3 focus = bounds.center;
        if (headOnly)
        {
            focus.y = bounds.max.y - bounds.size.y * .20f;
            camera.orthographicSize = bounds.size.y * .23f;
        }
        // Imported characters may have large renderer scales. Frame depth as well as height
        // so the camera cannot clip the face or helmet even when the source model is large.
        float radius = Mathf.Max(1, bounds.extents.magnitude);
        camera.nearClipPlane = .01f; camera.farClipPlane = radius * 4 + 2;
        camera.targetTexture = texture;
        camera.transform.position = focus + Vector3.forward * (radius * 2 + 1);
        camera.transform.LookAt(focus);
        var lightObject = new GameObject("PortraitLight", typeof(Light));
        lightObject.transform.SetParent(stage.transform, false);
        lightObject.transform.position = bounds.center + new Vector3(-.5f, .7f, 1.5f) * radius;
        var light = lightObject.GetComponent<Light>();
        light.type = LightType.Point; light.range = radius * 6; light.intensity = 3 * radius * radius;
        light.cullingMask = 1 << PortraitLayer; light.shadows = LightShadows.None;
    }

    public void Release()
    {
        sourcePlayer = null; shownWeapon = null; pending = false;
        ClearStage();
    }

    void ClearStage()
    {
        if (display) display.texture = null;
        if (stage) { stage.SetActive(false); Destroy(stage); stage = null; }
        transforms.Clear();
        if (texture) { texture.Release(); Destroy(texture); texture = null; }
    }
    void OnDisable() => Release();
    void OnDestroy() => Release();
}
