using UnityEngine;

public sealed class TopDownFollowCamera : MonoBehaviour
{
    public Transform target;
    public Vector3 offset = new Vector3(0, 17, -12);
    [SerializeField] float followSharpness = 10f;
    [Tooltip("Keep the screen edges inside the visible area (orthographic only).")]
    [SerializeField] bool clampToArea;
    [Tooltip("Ground-level area (x, z) the screen may show. Edges with tall walls can be left wide.")]
    [SerializeField] Vector2 areaMin = new Vector2(-18, -8.5f);
    [SerializeField] Vector2 areaMax = new Vector2(18, 30);
    Camera cam;

    void Awake() => cam = GetComponent<Camera>();
    void Start()
    {
        if (!target) return;
        transform.position = Focus() + offset;
        transform.rotation = Quaternion.LookRotation(-offset);
    }
    void LateUpdate()
    {
        if (!target) return;
        transform.position = Vector3.Lerp(transform.position, Focus() + offset,
            1f - Mathf.Exp(-followSharpness * Time.deltaTime));
        transform.rotation = Quaternion.LookRotation(-offset);
    }

    // The ground point the camera centres on, moved so the screen does not show past the area.
    Vector3 Focus()
    {
        Vector3 focus = target.position;
        if (!clampToArea || !cam || !cam.orthographic) return focus;
        float halfWidth = cam.orthographicSize * cam.aspect;
        float sinPitch = Mathf.Abs(offset.y) / offset.magnitude;
        float halfDepth = sinPitch > 0.01f ? cam.orthographicSize / sinPitch : 0f;
        focus.x = ClampRange(focus.x, areaMin.x + halfWidth, areaMax.x - halfWidth);
        focus.z = ClampRange(focus.z, areaMin.y + halfDepth, areaMax.y - halfDepth);
        return focus;
    }
    static float ClampRange(float value, float min, float max) =>
        min > max ? (min + max) * 0.5f : Mathf.Clamp(value, min, max);
}
