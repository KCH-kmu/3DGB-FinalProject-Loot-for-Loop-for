using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

// Re-renders the actual equipped models; never edits their meshes or materials.
public static class WeaponIconAuthoring
{
    const string Folder = "Assets/Gameplay/InventoryIcons";
    static readonly string[] Names = { "Revolver", "Rifle", "SubmachineGun", "Shotgun" };
    static readonly string[] Ids = { "revolver", "rifle", "smg", "shotgun" };

    public static void Batch()
    {
        try { Generate(); EditorApplication.Exit(0); }
        catch (Exception error) { Debug.LogException(error); EditorApplication.Exit(1); }
    }

    [MenuItem("Tools/Gameplay/Inventory/Render Weapon Icons")]
    public static void Generate()
    {
        Directory.CreateDirectory(Folder);
        for (int i = 0; i < Names.Length; i++)
        {
            var definition = AssetDatabase.LoadAssetAtPath<WeaponDefinition>("Assets/Gameplay/Weapons/" + Names[i] + ".asset");
            if (!definition || !definition.modelPrefab) throw new InvalidOperationException("Missing model: " + Names[i]);
            string weaponPath = Folder + "/weapon_" + Ids[i] + ".png";
            Render(definition.modelPrefab, weaponPath);
            definition.icon = Import(weaponPath);
            definition.ammoIcon = Import(Folder + "/ammo_" + Ids[i] + ".png");
            EditorUtility.SetDirty(definition);
        }
        AssetDatabase.SaveAssets();
        Debug.Log("WEAPON_ICONS: PASS four model renders, four ammo sprites, alpha and padding checks, definition assignments.");
    }

    static Sprite Import(string path)
    {
        var image = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        try
        {
            if (!image.LoadImage(File.ReadAllBytes(path))) throw new InvalidOperationException("Invalid PNG: " + path);
            var pixels = image.GetPixels32();
            int solid = pixels.Count(p => p.a > 127);
            if (solid < pixels.Length / 30 || solid > pixels.Length * .9f)
                throw new InvalidOperationException("Missing subject or transparent background: " + path);
            for (int x = 0; x < image.width; x++)
                if (pixels[x].a > 10 || pixels[(image.height - 1) * image.width + x].a > 10)
                    throw new InvalidOperationException("Subject touches horizontal border: " + path);
            for (int y = 0; y < image.height; y++)
                if (pixels[y * image.width].a > 10 || pixels[y * image.width + image.width - 1].a > 10)
                    throw new InvalidOperationException("Subject touches vertical border: " + path);
        }
        finally { Object.DestroyImmediate(image); }
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.alphaSource = TextureImporterAlphaSource.FromInput;
        importer.alphaIsTransparency = true;
        importer.mipmapEnabled = false;
        importer.maxTextureSize = 512;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.filterMode = FilterMode.Bilinear;
        importer.spritePixelsPerUnit = 100;
        importer.SaveAndReimport();
        var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
        if (!sprite) throw new InvalidOperationException("Sprite import failed: " + path);
        return sprite;
    }

    static void Render(GameObject prefab, string path)
    {
        var scene = EditorSceneManager.NewPreviewScene();
        var stage = new GameObject("WeaponIconStage");
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(stage, scene);
        var texture = new RenderTexture(512, 512, 24, RenderTextureFormat.ARGB32);
        var image = new Texture2D(512, 512, TextureFormat.RGBA32, false);
        var previous = RenderTexture.active;
        try
        {
            var model = Object.Instantiate(prefab, stage.transform);
            foreach (var collider in model.GetComponentsInChildren<Collider>()) collider.enabled = false;
            var renderers = model.GetComponentsInChildren<Renderer>();
            var bounds = renderers[0].bounds;
            foreach (var renderer in renderers)
            {
                bounds.Encapsulate(renderer.bounds);
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
            model.transform.position -= bounds.center;
            model.transform.localScale *= 1 / Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z);
            bounds = renderers[0].bounds;
            foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
            var cameraObject = new GameObject("IconCamera", typeof(Camera));
            cameraObject.transform.SetParent(stage.transform, false);
            var camera = cameraObject.GetComponent<Camera>();
            camera.enabled = false;
            camera.cameraType = CameraType.Preview;
            camera.scene = scene;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.clear;
            camera.orthographic = true; camera.aspect = 1;
            camera.allowHDR = false; camera.allowMSAA = false;
            camera.nearClipPlane = .01f; camera.farClipPlane = 20;
            camera.transform.position = bounds.center + new Vector3(2, .85f, -.35f);
            camera.transform.LookAt(bounds.center);
            camera.transform.Rotate(0, 0, -25, Space.Self);
            var data = camera.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = false; data.renderShadows = false;
            float extent = 0;
            for (int x = -1; x <= 1; x += 2)
                for (int y = -1; y <= 1; y += 2)
                    for (int z = -1; z <= 1; z += 2)
                    {
                        var corner = bounds.center + Vector3.Scale(bounds.extents, new Vector3(x, y, z));
                        var local = camera.transform.InverseTransformPoint(corner);
                        extent = Mathf.Max(extent, Mathf.Abs(local.x), Mathf.Abs(local.y));
                    }
            camera.orthographicSize = extent * 1.12f;
            AddLight(stage.transform, "Key", new Vector3(1, 2, -1), 1.2f, new Color(1, .95f, .86f));
            AddLight(stage.transform, "Fill", new Vector3(-1, .5f, 2), .55f, new Color(.75f, .86f, 1));
            texture.Create(); camera.targetTexture = texture;
            camera.Render();
            RenderTexture.active = texture;
            image.ReadPixels(new Rect(0, 0, 512, 512), 0, 0); image.Apply();
            File.WriteAllBytes(path, image.EncodeToPNG());
        }
        finally
        {
            RenderTexture.active = previous;
            Object.DestroyImmediate(image);
            texture.Release(); Object.DestroyImmediate(texture);
            EditorSceneManager.ClosePreviewScene(scene);
        }
    }

    static void AddLight(Transform parent, string name, Vector3 position, float intensity, Color color)
    {
        var light = new GameObject(name, typeof(Light)).GetComponent<Light>();
        light.transform.SetParent(parent, false); light.transform.localPosition = position;
        light.transform.LookAt(Vector3.zero);
        light.type = LightType.Directional; light.intensity = intensity; light.color = color;
        light.shadows = LightShadows.None;
    }
}
