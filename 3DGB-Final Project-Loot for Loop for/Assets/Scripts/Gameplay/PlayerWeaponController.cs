using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

// UI input resolves first; movement/animation consumes this frame's weapon state afterwards.
[DefaultExecutionOrder(-100)]
[DisallowMultipleComponent]
public sealed class PlayerWeaponController : MonoBehaviour
{
    const float FistRange = 1.65f;
    const int FistDamage = 10;
    const float FistDuration = .7f;
    const float FistWindupTime = .12f;
    const float FistHitTime = .28f;
    const float FistCooldown = 1f;

    WeaponState current;
    TopDownPlayer player;
    PlayerInventory inventory;
    PlayerInventoryState loadout;
    HideoutDialogue dialogue;
    WeaponCatalog catalog;
    Camera view;
    Animator bodyAnimator;
    Transform grip, visual;
    Transform leftUpperArm, leftLowerArm, leftHand;
    Transform rightUpperArm, rightLowerArm, rightHand;
    Vector3 idleLeftUpperDirection, idleLeftLowerDirection;
    bool hasIdleArmPose;
    readonly LineRenderer[] tracers = new LineRenderer[48];
    readonly float[] tracerUntil = new float[48];
    int tracerIndex;
    bool requireRelease;
    bool equipSoundReady;
    bool punching, punchHitApplied;
    float punchStartedAt, nextPunchAt;

    public WeaponState Current => current;
    public float AttackRange => Current != null ? Current.Definition.range : FistRange;
    public bool ConsumesAmmunition => gameObject.scene.name != "Hideout_Bunker";
    public WeaponKind SelectedKind => Current == null ? WeaponKind.Revolver : Current.Definition.kind;
    public Vector3 AimDirection { get; private set; } = Vector3.forward;
    public Vector3 AimPoint { get; private set; }
    public bool IsAiming { get; private set; }
    public bool IsPunching => punching;
    public bool IsShooting => CanControl && Current != null && !Current.IsReloading &&
        (Current.BurstRemaining > 0 || Time.time - Current.LastShotTime < .16f);
    public int LastPelletCount { get; private set; }
    public int LastDamageHits { get; private set; }
    public bool CanControl
    {
        get
        {
            var health = GetComponent<RaidHealth>();
            return isActiveAndEnabled && player && player.InputEnabled && (!health || health.health > 0) &&
                (!inventory || !inventory.IsBlocking) && (!dialogue || !dialogue.IsBlocking);
        }
    }

    void Start()
    {
        player = GetComponent<TopDownPlayer>(); inventory = GetComponent<PlayerInventory>(); dialogue = GetComponent<HideoutDialogue>();
        view = Camera.main; catalog = Resources.Load<WeaponCatalog>("WeaponCatalog");
        if (!catalog || catalog.weapons == null || catalog.weapons.Length != 4) { Debug.LogError("Four-weapon catalog is missing."); enabled = false; return; }
        bodyAnimator = GetComponentInChildren<Animator>();
        foreach (var bone in GetComponentsInChildren<Transform>())
        {
            switch (bone.name)
            {
                case "UpperArm.L": leftUpperArm = bone; break;
                case "LowerArm.L": leftLowerArm = bone; break;
                case "Index1.L": leftHand = bone; break;
                case "UpperArm.R": rightUpperArm = bone; break;
                case "LowerArm.R": rightLowerArm = bone; break;
                case "Index1.R": rightHand = grip = bone; break;
            }
        }
        if (!grip) grip = transform;
        for (int i = 0; i < tracers.Length; i++)
        {
            var go = new GameObject("ShotTracer_" + i); go.transform.SetParent(transform, false);
            var line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = true; line.positionCount = 2; line.startWidth = .018f; line.endWidth = .005f;
            line.sharedMaterial = catalog.tracerMaterial; line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false; line.enabled = false; tracers[i] = line;
        }
        requireRelease = Mouse.current != null && Mouse.current.leftButton.isPressed;
        if (inventory) { loadout = inventory.State; loadout.EquipmentChanged += RefreshEquippedWeapon; }
        RefreshEquippedWeapon();
        equipSoundReady = true;
        gameObject.AddComponent<ReloadProgressView>().Initialize(this);
        gameObject.AddComponent<PlayerStatusView>().Initialize(this);
    }
    void Update()
    {
        // Facing follows the pointer even when idle, reloading, or unarmed.
        if (CanControl) UpdateAim();
        var mouse = Mouse.current; var keyboard = Keyboard.current;
        bool held = mouse != null && mouse.leftButton.isPressed;
        bool overUi = EventSystem.current && EventSystem.current.IsPointerOverGameObject();
        if (!held) requireRelease = false;
        if (!CanControl || overUi)
        {
            Current?.CancelActions(Time.time); IsAiming = false; punching = false;
            if (held) requireRelease = true;
            return;
        }
        if (Current == null)
        {
            UpdateFists(mouse);
            return;
        }
        bool pressed = !requireRelease && mouse != null && mouse.leftButton.wasPressedThisFrame;
        bool fireHeld = held && !requireRelease;
        IsAiming = fireHeld || Current.BurstRemaining > 0 || IsShooting;
        bool wasReloading = Current.IsReloading; int loadedBefore = Current.Loaded;
        bool fired = Current.Tick(Time.time, pressed, fireHeld, keyboard != null && keyboard.rKey.wasPressedThisFrame, ConsumesAmmunition);
        if (fired) FirePellets();
        PlayWeaponSounds(fired, pressed, wasReloading, loadedBefore);
    }
    void PlayWeaponSounds(bool fired, bool pressed, bool wasReloading, int loadedBefore)
    {
        var kind = Current.Definition.kind;
        if (fired)
            GameAudio.Play(kind switch
            {
                WeaponKind.Rifle => Sfx.ShotRifle,
                WeaponKind.SubmachineGun => Sfx.ShotSmg,
                WeaponKind.Shotgun => Sfx.ShotShotgun,
                _ => Sfx.ShotRevolver,
            }, 1, .06f);
        else if (pressed && ConsumesAmmunition && Current.Loaded == 0 && !Current.IsReloading)
            GameAudio.Play(Sfx.DryFire);
        // Reload completion adds rounds; a shotgun loads them one shell at a time.
        if (Current.Loaded > loadedBefore && !fired)
            GameAudio.Play(kind == WeaponKind.Shotgun ? Sfx.ReloadShell : Sfx.ReloadEnd);
        else if (!wasReloading && Current.IsReloading)
            GameAudio.Play(Sfx.ReloadStart);
    }
    void UpdateFists(Mouse mouse)
    {
        if (punching)
        {
            if (!punchHitApplied && Time.time >= punchStartedAt + FistHitTime)
            {
                punchHitApplied = true;
                HitWithFist();
            }
            if (Time.time >= punchStartedAt + FistDuration) punching = false;
        }
        if (punching || Time.time < nextPunchAt || requireRelease ||
            mouse == null || !mouse.leftButton.wasPressedThisFrame) return;
        punching = true;
        punchHitApplied = false;
        punchStartedAt = Time.time;
        nextPunchAt = Time.time + FistCooldown;
    }
    void HitWithFist()
    {
        Vector3 direction = Vector3.ProjectOnPlane(AimDirection, Vector3.up).normalized;
        if (direction.sqrMagnitude < .01f) direction = transform.forward;
        Vector3 origin = transform.position + Vector3.up * 1.1f;
        RaycastHit nearest = default;
        float nearestDistance = float.PositiveInfinity;
        foreach (var hit in Physics.SphereCastAll(origin, .25f, direction, FistRange,
            CombatPhysics.RaycastMask, QueryTriggerInteraction.Ignore))
        {
            if (hit.transform.IsChildOf(transform) || hit.distance >= nearestDistance) continue;
            nearest = hit;
            nearestDistance = hit.distance;
        }
        if (float.IsPositiveInfinity(nearestDistance)) return;
        var enemy = nearest.collider.GetComponentInParent<RaidEnemyHealth>();
        if (!enemy || enemy.Health <= 0) return;
        enemy.Damage(FistDamage);
        if (enemy.Health > 0) enemy.GetComponent<RaidEncounter>()?.OnHitByPlayer();
    }
    public bool SelectWeapon(WeaponKind kind)
    {
        if (!CanControl || !inventory || (int)kind < 0 || (int)kind >= 4) return false;
        if (Current != null && Current.Definition.kind == kind) return true;
        foreach (var storage in new[] { inventory.Bag, inventory.Pockets, inventory.Secure })
            foreach (var stack in storage.Stacks)
                if (stack.item.equipment == InventoryEquipment.Weapon && stack.item.weapon && stack.item.weapon.kind == kind)
                    return inventory.State.EquipFrom(storage, stack.Slot);
        return false;
    }
    public WeaponState GetWeapon(WeaponKind kind)
    {
        if (Current != null && Current.Definition.kind == kind) return Current;
        if (!inventory) return null;
        foreach (var storage in new[] { inventory.Bag, inventory.Pockets, inventory.Secure })
            foreach (var stack in storage.Stacks)
                if (stack.item.equipment == InventoryEquipment.Weapon && stack.item.weapon && stack.item.weapon.kind == kind)
                    return stack.GetWeaponState(inventory.Pockets);
        return null;
    }
    void RefreshEquippedWeapon()
    {
        var equipped = inventory ? inventory.State.Weapon?.GetWeaponState(inventory.Pockets) : null;
        if (current == equipped) return;
        current?.CancelActions(Time.time);
        // The weapon already held when the scene starts is not a fresh equip.
        if (equipped != null && equipSoundReady) GameAudio.Play(Sfx.Equip);
        current = equipped;
        current?.CancelActions(Time.time);
        requireRelease = Mouse.current != null && Mouse.current.leftButton.isPressed;
        IsAiming = false; punching = false; EquipVisual();
    }
    void EquipVisual()
    {
        if (visual) { visual.gameObject.SetActive(false); Destroy(visual.gameObject); }
        if (Current != null && Current.Definition.modelPrefab)
        {
            visual = Instantiate(Current.Definition.modelPrefab).transform;
            visual.SetParent(transform, false);
            foreach (var collider in visual.GetComponentsInChildren<Collider>()) collider.enabled = false;
        }
    }
    void UpdateAim()
    {
        Vector3 origin = transform.position + Vector3.up * 1.1f;
        AimPoint = origin + transform.forward * 30;
        if (!view || Mouse.current == null) { AimDirection = transform.forward; return; }
        var ray = view.ScreenPointToRay(Mouse.current.position.ReadValue());
        if (NearestHit(ray.origin, ray.direction, 250, out var hit))
        {
            var enemy = hit.collider.GetComponentInParent<RaidEnemyHealth>();
            AimPoint = enemy ? enemy.transform.position + Vector3.up * 1.1f :
                hit.point + (hit.normal.y > .5f ? Vector3.up * 1.1f : Vector3.zero);
        }
        else
        {
            var plane = new Plane(Vector3.up, origin);
            if (plane.Raycast(ray, out float distance)) AimPoint = ray.GetPoint(distance);
        }
        Vector3 delta = AimPoint - origin;
        AimDirection = delta.sqrMagnitude > .01f ? delta.normalized : transform.forward;
    }
    public static Vector3 SpreadDirection(Vector3 forward, float halfAngle, Vector2 disk)
    {
        disk = Vector2.ClampMagnitude(disk, 1);
        var right = Vector3.Cross(Mathf.Abs(forward.y) > .99f ? Vector3.forward : Vector3.up, forward).normalized;
        var up = Vector3.Cross(forward, right);
        float radius = Mathf.Tan(Mathf.Clamp(halfAngle, 0, 30) * Mathf.Deg2Rad);
        return (forward.normalized + radius * (right * disk.x + up * disk.y)).normalized;
    }
    public bool NearestHit(Vector3 origin, Vector3 direction, float distance, out RaycastHit closest)
    {
        closest = default; float best = float.PositiveInfinity;
        foreach (var hit in Physics.RaycastAll(origin, direction, distance, CombatPhysics.RaycastMask, QueryTriggerInteraction.Ignore))
        {
            if (hit.transform.IsChildOf(transform) || hit.distance >= best) continue;
            best = hit.distance; closest = hit;
        }
        return !float.IsPositiveInfinity(best);
    }
    void FirePellets()
    {
        var definition = Current.Definition;
        Vector3 origin = transform.position + Vector3.up * 1.1f;
        // Ray from the body prevents a muzzle protruding through a wall from bypassing cover.
        Vector3 forward = (AimPoint - origin).normalized;
        Vector3 muzzle = grip.position + forward * definition.muzzleLocalPosition.z;
        LastPelletCount = definition.Pellets; LastDamageHits = 0;
        RaidEnemyHealth struck = null;
        for (int i = 0; i < definition.Pellets; i++)
        {
            var direction = SpreadDirection(forward, definition.spreadHalfAngle, UnityEngine.Random.insideUnitCircle);
            Vector3 end = origin + direction * definition.range;
            if (NearestHit(origin, direction, definition.range, out var hit))
            {
                end = hit.point;
                var enemy = hit.collider.GetComponentInParent<RaidEnemyHealth>();
                if (enemy && enemy.Health > 0)
                {
                    enemy.Damage(definition.damage);
                    struck = enemy;
                    if (enemy.Health > 0)
                        enemy.GetComponent<RaidEncounter>()?.OnHitByPlayer();
                    LastDamageHits++;
                }
            }
            // Very close cover also shortens the visible tracer.
            var start = Vector3.Distance(origin, end) < Vector3.Distance(origin, muzzle) ? origin : muzzle;
            var line = tracers[tracerIndex];
            line.SetPosition(0, start); line.SetPosition(1, end); line.enabled = true;
            tracerUntil[tracerIndex] = Time.time + .07f; tracerIndex = (tracerIndex + 1) % tracers.Length;
        }
        // One impact per shot, even when several shotgun pellets land.
        if (struck) GameAudio.PlayAt(Sfx.HitEnemy, struck.transform.position);
    }
    void LateUpdate()
    {
        for (int i = 0; i < tracers.Length; i++) if (tracers[i] && Time.time >= tracerUntil[i]) tracers[i].enabled = false;
        AnimateUnarmedArms();
        if (visual && Current != null)
        {
            var definition = Current.Definition;
            Vector3 facing = IsAiming ? AimDirection : transform.forward;
            visual.SetPositionAndRotation(grip.position + Quaternion.LookRotation(facing) * definition.gripOffset,
                Quaternion.LookRotation(facing) * Quaternion.Euler(definition.modelEuler));
        }
    }
    void AnimateUnarmedArms()
    {
        if (Current != null || !leftUpperArm || !leftLowerArm || !leftHand ||
            !rightUpperArm || !rightLowerArm || !rightHand) return;

        Vector3 animatedUpper = transform.InverseTransformDirection(leftLowerArm.position - leftUpperArm.position);
        Vector3 animatedLower = transform.InverseTransformDirection(leftHand.position - leftLowerArm.position);
        bool moving = bodyAnimator && bodyAnimator.GetBool("Moving");
        if (!moving && !punching)
        {
            idleLeftUpperDirection = animatedUpper;
            idleLeftLowerDirection = animatedLower;
            hasIdleArmPose = true;
        }

        Vector3 leftUpper = animatedUpper;
        Vector3 leftLower = animatedLower;
        Vector3 rightUpper = animatedUpper;
        Vector3 rightLower = animatedLower;
        if (moving && hasIdleArmPose)
        {
            // Match both arms' swing size while they move in opposite directions.
            leftUpper = Vector3.Slerp(idleLeftUpperDirection, animatedUpper, .75f);
            rightUpper = Vector3.Slerp(idleLeftUpperDirection,
                2f * idleLeftUpperDirection - animatedUpper, .75f);
            leftLower = Vector3.Slerp(idleLeftLowerDirection, animatedLower, .35f);
            rightLower = Vector3.Slerp(idleLeftLowerDirection,
                2f * idleLeftLowerDirection - animatedLower, .35f);
        }
        rightUpper.x = -rightUpper.x;
        rightLower.x = -rightLower.x;

        if (punching)
            AnimateRightFistHit(ref rightUpper, ref rightLower);

        PointBone(leftUpperArm, leftLowerArm, transform.TransformDirection(leftUpper));
        PointBone(leftLowerArm, leftHand, transform.TransformDirection(leftLower));
        PointBone(rightUpperArm, rightLowerArm, transform.TransformDirection(rightUpper));
        PointBone(rightLowerArm, rightHand, transform.TransformDirection(rightLower));
    }
    void AnimateRightFistHit(ref Vector3 upper, ref Vector3 lower)
    {
        float elapsed = Time.time - punchStartedAt;
        // Pull the fist near the chest, extend it, then bring it back to rest.
        Vector3 windupUpper = new Vector3(.55f, -.45f, -.2f);
        Vector3 windupLower = new Vector3(-.4f, .3f, .35f);
        Vector3 hitUpper = new Vector3(.35f, -.25f, .95f);
        Vector3 hitLower = new Vector3(-.2f, .1f, 1f);

        if (elapsed < FistWindupTime)
        {
            float t = Mathf.SmoothStep(0f, 1f, elapsed / FistWindupTime);
            upper = Vector3.Slerp(upper, windupUpper, t);
            lower = Vector3.Slerp(lower, windupLower, t);
        }
        else if (elapsed < FistHitTime)
        {
            float t = Mathf.SmoothStep(0f, 1f,
                (elapsed - FistWindupTime) / (FistHitTime - FistWindupTime));
            upper = Vector3.Slerp(windupUpper, hitUpper, t);
            lower = Vector3.Slerp(windupLower, hitLower, t);
        }
        else
        {
            float t = Mathf.SmoothStep(0f, 1f,
                (elapsed - FistHitTime) / (FistDuration - FistHitTime));
            upper = Vector3.Slerp(hitUpper, upper, t);
            lower = Vector3.Slerp(hitLower, lower, t);
        }
    }
    static void PointBone(Transform bone, Transform child, Vector3 direction)
    {
        Vector3 currentDirection = child.position - bone.position;
        if (currentDirection.sqrMagnitude < .0001f || direction.sqrMagnitude < .0001f) return;
        bone.rotation = Quaternion.FromToRotation(currentDirection, direction) * bone.rotation;
    }
    void OnEnable()
    {
        if (visual) visual.gameObject.SetActive(true);
        requireRelease = Mouse.current != null && Mouse.current.leftButton.isPressed;
    }
    void OnDisable()
    {
        if (Current != null) Current.CancelActions(Time.time);
        IsAiming = false; punching = false;
        if (visual) visual.gameObject.SetActive(false);
        foreach (var line in tracers) if (line) line.enabled = false;
    }
    void OnDestroy()
    {
        if (loadout != null) loadout.EquipmentChanged -= RefreshEquippedWeapon;
    }
    void OnGUI()
    {
        if (!CanControl || Current == null) return;
        if (Mouse.current == null) return;
        var p = Mouse.current.position.ReadValue(); float y = Screen.height - p.y;
        var color = GUI.color; GUI.color = Current.Loaded > 0 ? new Color(1, .85f, .35f) : new Color(1, .3f, .3f);
        GUI.DrawTexture(new Rect(p.x - 6, y, 13, 1), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(p.x, y - 6, 1, 13), Texture2D.whiteTexture); GUI.color = color;
    }

    public string AmmunitionDisplay => Current == null ? "" : Current.Loaded + " / " + Current.Reserve;
}
