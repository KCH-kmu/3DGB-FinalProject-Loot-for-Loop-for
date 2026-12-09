using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(CharacterController))]
public sealed class TopDownPlayer : MonoBehaviour
{
    [SerializeField] float moveSpeed = 4.5f;
    [SerializeField] float sprintSpeed = 7f;
    [SerializeField] float turnSpeed = 720f;
    [SerializeField] Animator animator;
    CharacterController controller;
    float verticalSpeed;
    float stepDistance;
    [SerializeField, Min(0)] float groundSnapDistance = 0.35f;
    readonly RaycastHit[] groundHits = new RaycastHit[16];
    PlayerInventory inventory;
    HideoutDialogue dialogue;
    PlayerWeaponController weapons;
    public bool InputEnabled { get; set; } = true;
    public bool IsRunning { get; private set; }
    // True while an item use or a reload keeps the player at walking speed.
    public bool IsBusy { get; private set; }
    PlayerVitals vitals;
    RaidHealth health;
    // ?섎쪟??levels raise both speeds; fullness (PlayerVitals) scales running speed.
    public float WalkSpeed => moveSpeed * NpcLevelRewards.WalkSpeedMultiplier * (vitals ? vitals.WalkSpeedMultiplier : 1f);
    public float RunSpeed => sprintSpeed * NpcLevelRewards.SprintSpeedMultiplier * (vitals ? vitals.RunSpeedMultiplier : 1f);
    public Animator Animator { set => animator = value; }

    void Awake()
    {
        controller = GetComponent<CharacterController>();
        inventory = GetComponent<PlayerInventory>();
        if (!inventory) inventory = gameObject.AddComponent<PlayerInventory>();
        dialogue = GetComponent<HideoutDialogue>();
        weapons = GetComponent<PlayerWeaponController>();
        if (!weapons) weapons = gameObject.AddComponent<PlayerWeaponController>();
    }
    void Update()
    {
        var keyboard = Keyboard.current;
        Vector2 input = Vector2.zero;
        bool sprint = false;
        bool canControl = InputEnabled && !inventory.IsBlocking && (!dialogue || !dialogue.IsBlocking);
        if (canControl && keyboard != null)
        {
            input.x = (keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed ? 1 : 0)
                    - (keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed ? 1 : 0);
            input.y = (keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed ? 1 : 0)
                    - (keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed ? 1 : 0);
            sprint = keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed;
        }
        Vector3 direction = new Vector3(input.x, 0, input.y).normalized;
        // Using an item or reloading allows walking only (작업장 max level: items may be used while running).
        var current = weapons ? weapons.Current : null;
        IsBusy = (inventory.IsUsingItem && !NpcLevelRewards.CanUseItemsWhileRunning) || (current != null && current.IsReloading);
        if (!vitals) vitals = GetComponent<PlayerVitals>();
        bool wantsToRun = canControl && sprint && direction.sqrMagnitude > .01f && !IsBusy;
        IsRunning = wantsToRun && (!vitals || vitals.CanRun);
        if (vitals) vitals.TickStamina(IsRunning, Time.deltaTime);
        sprint = IsRunning;
        Vector3 facing = canControl && weapons
            ? Vector3.ProjectOnPlane(weapons.AimDirection, Vector3.up) : Vector3.zero;
        if (facing.sqrMagnitude > 0)
            transform.rotation = Quaternion.RotateTowards(transform.rotation,
                Quaternion.LookRotation(facing), turnSpeed * Time.deltaTime);
        bool wasGrounded = controller.isGrounded;
        if (wasGrounded && verticalSpeed < 0) verticalSpeed = -2f;
        verticalSpeed = Mathf.Max(verticalSpeed + Physics.gravity.y * Time.deltaTime, -30f);
        Vector3 before = transform.position;
        controller.Move((direction * (sprint ? RunSpeed : WalkSpeed)
            + Vector3.up * verticalSpeed) * Time.deltaTime);
        if (wasGrounded && verticalSpeed <= 0) SnapToGround();
        Footsteps(before, sprint, wasGrounded);
        if (!health) health = GetComponent<RaidHealth>();
        bool dead = health && health.health <= 0;
        if (animator && dead)
        {
            // Death state (PlayerLocomotion "Dead"): blocks every other any-state transition.
            animator.SetBool("Dead", true);
            animator.SetBool("Moving", false); animator.SetBool("Shooting", false); animator.SetBool("Sprinting", false);
            animator.speed = 1f;
        }
        else if (animator)
        {
            bool moving = direction.sqrMagnitude > .01f;
            bool shooting = canControl && weapons && weapons.IsShooting;
            animator.SetBool("Moving", moving);
            animator.SetBool("Sprinting", moving && sprint);
            animator.SetBool("Shooting", shooting);
            // Run_Shoot has its own cadence; only accelerate the original unarmed run clip.
            animator.speed = moving && sprint && !shooting ? RunSpeed / moveSpeed : 1f;
        }
    }
    // One step sound per stride actually travelled, so walls and blocked input stay silent.
    void Footsteps(Vector3 before, bool sprint, bool grounded)
    {
        Vector3 moved = transform.position - before; moved.y = 0;
        if (!grounded || moved.sqrMagnitude < 1e-6f) return;
        stepDistance += moved.magnitude;
        float stride = sprint ? 2.1f : 1.6f;
        if (stepDistance < stride) return;
        stepDistance -= stride;
        GameAudio.Play(Sfx.Footstep, sprint ? 1.2f : 1, .08f);
    }
    // Keep contact over small downward steps without pulling the player off a cliff.
    void SnapToGround()
    {
        const float lift = 0.1f;
        float radius = controller.radius * 0.9f;
        Vector3 foot = transform.position + controller.center - Vector3.up * (controller.height * 0.5f);
        int count = Physics.SphereCastNonAlloc(foot + Vector3.up * (radius + lift), radius,
            Vector3.down, groundHits, lift + groundSnapDistance, Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.Ignore);
        float closest = float.PositiveInfinity;
        float minimumNormalY = Mathf.Cos(controller.slopeLimit * Mathf.Deg2Rad);
        for (int i = 0; i < count; i++)
        {
            var hit = groundHits[i];
            if (hit.collider.transform.IsChildOf(transform) || hit.normal.y < minimumNormalY) continue;
            closest = Mathf.Min(closest, hit.distance);
        }
        float drop = closest - lift;
        if (drop > 0.01f && drop <= groundSnapDistance)
            controller.Move(Vector3.down * drop);
    }}

