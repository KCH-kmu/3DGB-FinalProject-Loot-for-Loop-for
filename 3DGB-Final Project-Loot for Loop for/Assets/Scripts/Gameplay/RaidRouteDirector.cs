using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.AI;

[DefaultExecutionOrder(-150)]
public sealed class RaidRouteDirector : MonoBehaviour
{
    [SerializeField] RaidRoutePoint[] points = Array.Empty<RaidRoutePoint>();
    [SerializeField] string hideoutScene = "Hideout_Bunker";
    [SerializeField, Min(.1f)] float extractionSeconds = 3;
    [SerializeField] LootContainer entrySupplyPrefab;
    public LootContainer EntrySupply { get; private set; }
    public IReadOnlyList<RaidRoutePoint> Points => points;
    public int SpawnIndex { get; private set; } = -1;
    public int[] ExitIndices { get; private set; } = Array.Empty<int>();
    public RaidRoutePoint SpawnPoint => SpawnIndex >= 0 ? points[SpawnIndex] : null;
    public RaidRoutePoint CurrentExtraction { get; private set; }
    public float ExtractionProgress { get; private set; }
    public float ExtractionSeconds => extractionSeconds;
    public bool IsExtracting { get; private set; }
    TopDownPlayer player;
    PlayerInventory inventory;
    GUIStyle label;
    GUIStyle messageStyle, exitStyle, mapStyle;
    RaidEnemyHealth[] mapEnemies = System.Array.Empty<RaidEnemyHealth>();
    float nextEnemyScan;
    // Red enemy dots drawn on the route map last frame (안내소 max-level reward).
    public int MapEnemyDots { get; private set; }
    string travelError;

    public void Configure(RaidRoutePoint[] routePoints)
    {
        if (Application.isPlaying) throw new InvalidOperationException("Configure routes in Edit mode.");
        points = routePoints;
    }

    void Awake()
    {
        if (points.Length < 6 || points.Any(p => !p) || points.Distinct().Count() != points.Length)
        {
            Debug.LogError("Raid routes require at least six unique valid points.", this);
            enabled = false;
            return;
        }
        SpawnIndex = new System.Random(Guid.NewGuid().GetHashCode()).Next(points.Length);
        ExitIndices = SelectOppositeExits(points.Select(p => p.transform.position).ToArray(), SpawnIndex);
        for (int i = 0; i < points.Length; i++) points[i].SetRole(i == SpawnIndex, ExitIndices.Contains(i));
        CreateEntrySupply();
        Debug.Log($"RAID_ROUTE: entry={SpawnIndex + 1}; exits={string.Join(",", ExitIndices.Select(i => i + 1))}", this);
    }

    void CreateEntrySupply()
    {
        if (!entrySupplyPrefab)
        {
            Debug.LogError("Raid entry supply prefab is missing.", this);
            return;
        }
        // Awake precedes PlayerInventory.Start's container discovery. Only the selected
        // entry gets an instance; it is independent of the random world-loot quota.
        // Positions are checked against navigation/obstacles when authoring. The
        // scene's NavMeshSurface may not have enabled its data yet during Awake.
        var position = SpawnPoint.transform.TransformPoint(SpawnPoint.entrySupplyLocalPosition);
        EntrySupply = Instantiate(entrySupplyPrefab, position, SpawnPoint.transform.rotation, SpawnPoint.transform);
        EntrySupply.name = "RaidEntrySupply";
    }

    public static bool TryGetSupplyPosition(RaidRoutePoint point, out Vector3 position)
    {
        Physics.SyncTransforms();
        for (int i = 0; i < 16; i++)
        {
            var direction = Quaternion.AngleAxis(i * 22.5f, Vector3.up) * point.transform.forward;
            var desired = point.transform.position + direction * 1.8f;
            if (!NavMesh.SamplePosition(desired, out var hit, .35f, NavMesh.AllAreas)) continue;
            if (Vector3.Distance(hit.position, point.transform.position) >= LootContainer.InteractionRange - .1f) continue;
            if (Physics.CheckBox(hit.position + Vector3.up * .55f, new Vector3(.55f, .35f, .55f),
                point.transform.rotation, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
            position = hit.position;
            return true;
        }
        position = default;
        return false;
    }

    // Rank by direction across the map center, then distance. Nearby exits on the
    // entry side cannot outrank a point on the opposite side merely due to map shape.
    public static int[] SelectOppositeExits(IReadOnlyList<Vector3> positions, int spawnIndex)
    {
        if (positions == null || positions.Count < 4 || spawnIndex < 0 || spawnIndex >= positions.Count)
            throw new ArgumentException("At least four positions and a valid entry index are required.");
        Vector3 center = Vector3.zero;
        for (int i = 0; i < positions.Count; i++) center += positions[i];
        center /= positions.Count;
        Vector3 direction = center - positions[spawnIndex]; direction.y = 0; direction.Normalize();
        var candidates = Enumerable.Range(0, positions.Count).Where(i => i != spawnIndex);
        return candidates.OrderByDescending(i =>
        {
            var offset = positions[i] - center; offset.y = 0;
            return Vector3.Dot(offset.normalized, direction);
        }).ThenByDescending(i => (positions[i] - positions[spawnIndex]).sqrMagnitude).ThenBy(i => i).Take(3).ToArray();
    }

    void Start()
    {
        player = FindAnyObjectByType<TopDownPlayer>();
        if (player) inventory = player.GetComponent<PlayerInventory>();
    }

    void Update()
    {
        if (IsExtracting || !player || !string.IsNullOrEmpty(travelError)) return;
        var health = player.GetComponent<RaidHealth>();
        RaidRoutePoint current = null;
        if (player.InputEnabled && (!health || health.health > 0) && (!inventory || !inventory.IsOpen))
            foreach (int index in ExitIndices)
                if (points[index].Contains(player.transform.position)) { current = points[index]; break; }
        if (current != CurrentExtraction) { CurrentExtraction = current; ExtractionProgress = 0; }
        if (!current) { ExtractionProgress = 0; return; }
        // A beep as the countdown starts and on every following second.
        if (ExtractionProgress == 0 || Mathf.Floor(ExtractionProgress) != Mathf.Floor(ExtractionProgress + Time.deltaTime))
            GameAudio.Play(Sfx.ExtractionTick, 1, 0);
        ExtractionProgress += Time.deltaTime;
        if (ExtractionProgress >= extractionSeconds) StartCoroutine(Extract());
    }

    IEnumerator Extract()
    {
        if (!Application.CanStreamedLevelBeLoaded(hideoutScene))
        {
            travelError = "extraction.unavailable";
            Debug.LogError(GameplayLocalization.Text(travelError), this);
            yield break;
        }
        IsExtracting = true;
        GameAudio.Play(Sfx.ExtractionDone, 1, 0);
        if (inventory) inventory.Close();
        player.InputEnabled = false;
        // Same fade as death and portals: dark screen with a message, then the hideout fades in.
        if (!SceneTransition.Load(hideoutScene, "loading.returning"))
        {
            travelError = "extraction.failed";
            IsExtracting = false; player.InputEnabled = true; ExtractionProgress = 0;
        }
        yield break;
    }

    void OnGUI()
    {
        if (SceneTransition.IsRunning || PauseMenu.IsOpen) return; // nothing draws over the fade or the ESC menu
        if (!player || !SpawnPoint || (inventory && inventory.IsOpen)) return;
        if (label == null)
        {
            label = GameplayLocalization.MessageStyle(GUI.skin.label);
            label.fontSize = 13; label.alignment = TextAnchor.MiddleLeft; label.wordWrap = false;
            exitStyle = GameplayLocalization.MessageStyle(GUI.skin.box);
            mapStyle = new GUIStyle(exitStyle) { alignment = TextAnchor.UpperCenter };
        }
        float x = Screen.width - 278;
        GUI.Box(new Rect(x, 16, 262, 248), "");
        DrawMap(new Rect(x + 48, 28, 166, 154));
        for (int i = 0; i < ExitIndices.Length; i++)
        {
            var point = points[ExitIndices[i]];
            float distance = Vector3.Distance(player.transform.position, point.transform.position);
            string place = GameplayLocalization.Text("route." + (ExitIndices[i] + 1).ToString("00"));
            GUI.Label(new Rect(x + 12, 189 + i * 21, 242, 21), GameplayLocalization.Text("route.distance", place, distance), label);
        }
        var camera = Camera.main;
        if (camera)
            foreach (int index in ExitIndices)
            {
                var p = points[index];
                var screen = camera.WorldToScreenPoint(p.transform.position + Vector3.up * 2.6f);
                if (screen.z > 0 && screen.x > 70 && screen.x < Screen.width - 70 && screen.y > 50 && screen.y < Screen.height - 50)
                    GUI.Box(new Rect(screen.x - 75, Screen.height - screen.y - 15, 150, 32), GameplayLocalization.Text("extraction.exit", index + 1), exitStyle);
            }
        if (CurrentExtraction || IsExtracting || !string.IsNullOrEmpty(travelError))
        {
            if (messageStyle == null) messageStyle = GameplayLocalization.MessageStyle(GUI.skin.box);
            string message = !string.IsNullOrEmpty(travelError) ? GameplayLocalization.Text(travelError) : IsExtracting ? GameplayLocalization.Text("loading.returning") :
                GameplayLocalization.Text("extraction.countdown", Mathf.Max(0, extractionSeconds - ExtractionProgress));
            float width = Mathf.Min(560, Screen.width - 32);
            GUI.Box(new Rect((Screen.width - width) / 2f, Screen.height - 220, width, 64), message, messageStyle);
        }
    }

    void DrawMap(Rect rect)
    {
        float minX = points.Min(p => p.transform.position.x) - 4, maxX = points.Max(p => p.transform.position.x) + 4;
        float minZ = points.Min(p => p.transform.position.z) - 4, maxZ = points.Max(p => p.transform.position.z) + 4;
        GUI.Box(rect, GameplayLocalization.Text("route.north"), mapStyle);
        var previous = GUI.color;
        for (int i = 0; i < points.Length; i++)
        {
            Vector3 p = points[i].transform.position;
            Vector2 pixel = new Vector2(Mathf.Lerp(rect.x, rect.xMax, Mathf.InverseLerp(minX, maxX, p.x)),
                Mathf.Lerp(rect.yMax, rect.y, Mathf.InverseLerp(minZ, maxZ, p.z)));
            GUI.color = points[i].IsExtraction ? new Color(.4f, 1, .5f) : Color.gray;
            GUI.DrawTexture(new Rect(pixel.x - 4, pixel.y - 4, 8, 8), Texture2D.whiteTexture);
            GUI.Label(new Rect(pixel.x + 5, pixel.y - 9, 24, 20), (i + 1).ToString(), label);
        }
        // 안내소 max level: living enemies as red dots.
        MapEnemyDots = 0;
        if (NpcLevelRewards.ShowsEnemiesOnMap)
        {
            if (Time.unscaledTime >= nextEnemyScan)
            {
                nextEnemyScan = Time.unscaledTime + .5f;
                mapEnemies = FindObjectsByType<RaidEnemyHealth>(FindObjectsInactive.Exclude);
            }
            GUI.color = new Color(1, .2f, .2f);
            foreach (var enemy in mapEnemies)
            {
                if (!enemy || enemy.Health <= 0) continue;
                Vector3 e = enemy.transform.position;
                float ex = Mathf.Lerp(rect.x, rect.xMax, Mathf.InverseLerp(minX, maxX, e.x));
                float ez = Mathf.Lerp(rect.yMax, rect.y, Mathf.InverseLerp(minZ, maxZ, e.z));
                GUI.DrawTexture(new Rect(ex - 3, ez - 3, 6, 6), Texture2D.whiteTexture);
                MapEnemyDots++;
            }
        }
        Vector3 playerPosition = player.transform.position;
        float px =Mathf.Lerp(rect.x, rect.xMax, Mathf.InverseLerp(minX, maxX, playerPosition.x));
        float py = Mathf.Lerp(rect.yMax, rect.y, Mathf.InverseLerp(minZ, maxZ, playerPosition.z));
        GUI.color = Color.cyan;
        GUI.DrawTexture(new Rect(px - 3, py - 3, 6, 6), Texture2D.whiteTexture);
        GUI.color = previous;
    }
}
