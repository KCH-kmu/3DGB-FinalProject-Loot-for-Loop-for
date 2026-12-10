using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

public class RaidEncounter : MonoBehaviour
{
    const float SuspicionDuration = 10f;
    const float WarningDuration = 30f;
    const float BattleDuration = 60f;
    const float SearchDelay = 5f;
    const float RunSoundInterval = 1f;
    const float RetreatDistance = 5f;
    const float FistRange = 1.65f;
    const int SuspicionStacksForWarning = 3;
    const int FistDamage = 10;
    // Building landmarks this close to the player's entry stay empty.
    const float LandmarkSafeDistance = 30f;
    const int MinLandmarkGuards = 3;
    const int MaxLandmarkGuards = 4;
    static readonly string[] LandmarkGroups = { "Raid_ExampleLandmarks", "Raid_AddedContent/Landmarks" };

    public float detectionRange = 12f;
    public float audibleRange = 10f;
    public float battleNoticeSeconds = 2f;
    public float attackRange = 10f;
    public float patrolRadius = 6f;
    // Each guard carries one full magazine plus 0.75-1.5 spare magazines.
    const float MinSpareMagazines = .75f;
    const float MaxSpareMagazines = 1.5f;
    // Guards deal half the weapon's damage per bullet and miss more than the player.
    const float EnemyDamageScale = .5f;
    const float EnemyAimError = 6f;
    int EnemyPelletDamage => Mathf.Max(1, Mathf.RoundToInt(gun.damage * EnemyDamageScale));
    const int MinBodyLootItems = 1;
    const int MaxBodyLootItems = 2;
    public const string BodyLabel = "Fallen guard";

    public enum State
    {
        Wait,
        Suspicion,
        Warning,
        Battle
    }

    State state = State.Wait;
    public State CurrentState => state;
    public float MaxEngagementRange => Mathf.Max(detectionRange,
        Mathf.Max(attackRange, Mathf.Max(audibleRange, FistRange)));

    // Suspicion stacks expire independently after SuspicionDuration.
    readonly List<float> suspicionExpiresAt = new List<float>();

    TopDownPlayer playerController;
    PlayerWeaponController weapon;
    Transform player;
    NavMeshAgent agent;
    Animator animator;
    RaidEnemyHealth health;
    WeaponDefinition gun;
    Transform gunGrip;
    Transform gunVisual;
    LineRenderer shotTracer;
    GUIStyle symbolStyle;
    GUIStyle shadowStyle;
    Vector3 spawnPosition;
    Vector3 lastKnownPosition;
    Vector3 lastHeardPosition;

    float warningEndsAt;
    float battleEndsAt;
    float lastDetectedAt;
    float lastHeardAt = float.NegativeInfinity;
    float nextRunSound;
    float lastProcessedPlayerShotAt = -1f;
    float sightProgress;
    float nextPatrol;
    float nextHeal;
    float nextRetreatPath;
    float nextPunch;
    float punchHitAt;
    float punchEndsAt;
    float tracerUntil;
    // The same weapon rules as the player's gun: fire mode, burst, reload and shell loading.
    WeaponState gunState;
    LootInventory ammoPouch;
    float nextTriggerAt;
    int autoBurstLeft;
    bool healing;
    bool playerDetected;
    bool punching;
    bool punchHitApplied;

    void Start()
    {
        SpawnOtherGuards();
        FindPlayer();

        agent = GetComponent<NavMeshAgent>();
        animator = GetComponentInChildren<Animator>();
        health = GetComponent<RaidEnemyHealth>();
        if (!health) health = gameObject.AddComponent<RaidEnemyHealth>();

        EnsureHitbox();
        gunGrip = FindGunGrip();
        SetupGun();
        spawnPosition = transform.position;
    }

    void FindPlayer()
    {
        playerController = FindAnyObjectByType<TopDownPlayer>();
        if (!playerController) return;

        player = playerController.transform;
        weapon = playerController.GetComponent<PlayerWeaponController>();
    }

    void EnsureHitbox()
    {
        // The imported enemy model has no collider, so bullets need a hitbox.
        if (GetComponentInChildren<Collider>()) return;

        var hitbox = gameObject.AddComponent<CapsuleCollider>();
        hitbox.center = Vector3.up;
        hitbox.height = 2f;
        hitbox.radius = .35f;
    }

    Transform FindGunGrip()
    {
        foreach (var bone in GetComponentsInChildren<Transform>())
            if (bone.name == "Index1.R") return bone;
        return transform;
    }

    void SetupGun()
    {
        // Each guard rolls one of the four firearms.
        var catalog = Resources.Load<WeaponCatalog>("WeaponCatalog");
        if (catalog && catalog.weapons != null && catalog.weapons.Length > 0)
            gun = catalog.weapons[Random.Range(0, catalog.weapons.Length)];
        if (gun && gun.ammunition)
        {
            ammoPouch = new LootInventory(2);
            int spare = Mathf.RoundToInt(gun.Capacity * Random.Range(MinSpareMagazines, MaxSpareMagazines));
            if (spare > 0) ammoPouch.Add(gun.ammunition, spare);
            gunState = new WeaponState(gun, ammoPouch);
        }
        if (gun && gun.modelPrefab)
        {
            gunVisual = Instantiate(gun.modelPrefab, animator ? animator.transform : transform).transform;
            foreach (var collider in gunVisual.GetComponentsInChildren<Collider>()) collider.enabled = false;
            gunVisual.gameObject.SetActive(HasAmmunition);
        }

        if (catalog && catalog.tracerMaterial) CreateShotTracer(catalog.tracerMaterial);
    }

    void CreateShotTracer(Material material)
    {
        var tracer = new GameObject("EnemyShotTracer");
        tracer.transform.SetParent(transform, false);
        shotTracer = tracer.AddComponent<LineRenderer>();
        shotTracer.useWorldSpace = true;
        shotTracer.positionCount = 2;
        shotTracer.startWidth = .018f;
        shotTracer.endWidth = .005f;
        shotTracer.sharedMaterial = material;
        shotTracer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        shotTracer.receiveShadows = false;
        shotTracer.enabled = false;
    }

    void SpawnOtherGuards()
    {
        if (gameObject.scene.name != "Game" || name != "Enemy_Guard") return;
        var routes = FindAnyObjectByType<RaidRouteDirector>();
        if (!routes || !routes.SpawnPoint) return;

        var points = new List<RaidRoutePoint>(routes.Points);
        Vector3 playerSpawn = routes.SpawnPoint.transform.position;
        points.Sort((a, b) => Vector3.Distance(b.transform.position, playerSpawn)
            .CompareTo(Vector3.Distance(a.transform.position, playerSpawn)));

        int guardNumber = 2;
        foreach (var point in points)
        {
            if (point == routes.SpawnPoint ||
                Vector3.Distance(point.transform.position, transform.position) < 10f) continue;

            Vector3 position = point.transform.position;
            Vector3 besidePoint = position + point.transform.right * 3f;
            if (NavMesh.SamplePosition(besidePoint, out var nav, 1f, NavMesh.AllAreas) &&
                !Physics.CheckCapsule(nav.position + Vector3.up * .5f,
                    nav.position + Vector3.up * 1.8f, .35f,
                    CombatPhysics.RaycastMask, QueryTriggerInteraction.Ignore))
                position = nav.position;

            var guard = Instantiate(gameObject, position, transform.rotation, transform.parent);
            guard.name = "Enemy_Guard_" + guardNumber;
            guardNumber++;
            if (guardNumber > 5) break;
        }

        SpawnLandmarkGuards(playerSpawn, ref guardNumber);
    }

    // Each building landmark away from the entry gets a squad of 3-4 guards around it.
    void SpawnLandmarkGuards(Vector3 playerSpawn, ref int guardNumber)
    {
        var placed = new List<Vector3>();
        foreach (var landmark in FindBuildingLandmarks())
        {
            Vector3 center = LandmarkCenter(landmark);
            Vector3 flatOffset = center - playerSpawn;
            flatOffset.y = 0f;
            if (flatOffset.magnitude < LandmarkSafeDistance) continue;

            int count = Random.Range(MinLandmarkGuards, MaxLandmarkGuards + 1);
            float startAngle = Random.Range(0f, 360f);
            for (int i = 0; i < count; i++)
            {
                if (!TryFindGuardPosition(center, startAngle + i * 360f / count, placed, out var position))
                {
                    Debug.LogWarning($"No free spot for a guard at {landmark.name}.", landmark);
                    continue;
                }
                placed.Add(position);
                var facing = Quaternion.LookRotation(Vector3.ProjectOnPlane(position - center, Vector3.up).normalized);
                var guard = Instantiate(gameObject, position, facing, transform.parent);
                guard.name = "Enemy_Guard_" + guardNumber;
                guardNumber++;
            }
        }
    }

    static List<Transform> FindBuildingLandmarks()
    {
        var landmarks = new List<Transform>();
        foreach (var path in LandmarkGroups)
        {
            var group = GameObject.Find(path);
            if (!group) continue;
            // Landmark roots are numbered, e.g. "04_West_RangerCamp".
            foreach (Transform child in group.transform)
                if (child.gameObject.activeInHierarchy && child.name.Length > 3 &&
                    char.IsDigit(child.name[0]) && char.IsDigit(child.name[1]) && child.name[2] == '_')
                    landmarks.Add(child);
        }
        return landmarks;
    }

    static Vector3 LandmarkCenter(Transform landmark)
    {
        var renderers = landmark.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0) return landmark.position;
        var bounds = renderers[0].bounds;
        foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
        return bounds.center;
    }

    // Try a ring of spots around the landmark, widening when buildings block the first ones.
    static bool TryFindGuardPosition(Vector3 center, float angle, List<Vector3> placed, out Vector3 position)
    {
        float[] radii = { 5f, 7f, 9f, 12f, 15f, 3.5f };
        foreach (float radius in radii)
            for (int step = 0; step < 6; step++)
            {
                float tryAngle = angle + (step % 2 == 0 ? 1 : -1) * ((step + 1) / 2) * 20f;
                Vector3 desired = center + Quaternion.Euler(0f, tryAngle, 0f) * Vector3.forward * radius;
                // The landmark centre floats at mid-building height; drop the spot onto the ground first.
                if (Physics.Raycast(desired + Vector3.up * 20f, Vector3.down, out var ground, 40f,
                    ~0, QueryTriggerInteraction.Ignore))
                    desired.y = ground.point.y;
                if (!NavMesh.SamplePosition(desired, out var nav, 1.5f, NavMesh.AllAreas)) continue;
                if (Physics.CheckCapsule(nav.position + Vector3.up * .5f, nav.position + Vector3.up * 1.8f, .35f,
                    CombatPhysics.RaycastMask, QueryTriggerInteraction.Ignore)) continue;
                bool crowded = false;
                foreach (var other in placed)
                    if (Vector3.Distance(other, nav.position) < 1.5f) { crowded = true; break; }
                if (crowded) continue;
                position = nav.position;
                return true;
            }
        position = default;
        return false;
    }

    void Update()
    {
        if (!player) return;

        float now = Time.time;
        float distance = Vector3.Distance(transform.position, player.position);

        CheckRunningNoise(now, distance);
        CheckGunshotNoise(now, distance);
        UpdateAlertTimers(now);

        if (state == State.Battle)
            UpdateBattleState(now, distance);
        else
            UpdateSight(now, distance);

        if (state == State.Wait)
            HealWhenLow(now);

        if (!agent || !agent.isOnNavMesh) return;

        if (state == State.Battle)
            UpdateCombat(now, distance);
        else
            Patrol(now);

        if (animator)
            animator.SetBool("Moving", !agent.isStopped && agent.velocity.sqrMagnitude > .05f);
    }

    void CheckRunningNoise(float now, float distance)
    {
        if (!playerController.IsRunning || distance > audibleRange || now < nextRunSound)
            return;

        // Limit continuous running to one sound per second.
        nextRunSound = now + RunSoundInterval;

        if (state == State.Battle)
        {
            RememberPlayerNoise(now);
            return;
        }

        if (state == State.Warning)
        {
            warningEndsAt = now + WarningDuration;
            return;
        }

        RemoveExpiredSuspicion(now);
        suspicionExpiresAt.Add(now + SuspicionDuration);

        if (suspicionExpiresAt.Count >= SuspicionStacksForWarning)
            EnterWarning(now);
        else
            state = State.Suspicion;
    }

    void CheckGunshotNoise(float now, float distance)
    {
        // WeaponState already records the time of each shot.
        if (!weapon || weapon.Current == null) return;

        float shotTime = weapon.Current.LastShotTime;
        if (shotTime <= lastProcessedPlayerShotAt || now - shotTime > .25f) return;

        lastProcessedPlayerShotAt = shotTime;
        if (distance > audibleRange) return;

        if (state == State.Battle)
            RememberPlayerNoise(now);
        else
            EnterWarning(now);
    }

    void RememberPlayerNoise(float now)
    {
        lastHeardPosition = player.position;
        lastHeardAt = now;
    }

    void EnterWarning(float now)
    {
        if (punching && animator) animator.CrossFadeInFixedTime("Idle", .08f);
        punching = false;
        state = State.Warning;
        warningEndsAt = now + WarningDuration;
        suspicionExpiresAt.Clear();
        sightProgress = 0f;
    }

    void UpdateAlertTimers(float now)
    {
        if (state == State.Suspicion)
        {
            RemoveExpiredSuspicion(now);
            if (suspicionExpiresAt.Count == 0) state = State.Wait;
        }
        else if (state == State.Warning && now >= warningEndsAt)
        {
            state = State.Suspicion;
            suspicionExpiresAt.Add(now + SuspicionDuration);
        }
    }

    void RemoveExpiredSuspicion(float now)
    {
        for (int i = suspicionExpiresAt.Count - 1; i >= 0; i--)
            if (now >= suspicionExpiresAt[i]) suspicionExpiresAt.RemoveAt(i);
    }

    void UpdateSight(float now, float distance)
    {
        if (distance > detectionRange || !HasLineOfSightToPlayer())
        {
            sightProgress = 0f;
            return;
        }

        if (state == State.Wait)
        {
            state = State.Suspicion;
            suspicionExpiresAt.Add(now + SuspicionDuration);
        }

        float speed = state == State.Warning ? 1.5f : 1f;
        sightProgress += Time.deltaTime * speed;

        if (sightProgress < battleNoticeSeconds) return;
        if (state == State.Suspicion) EnterWarning(now);
        else if (state == State.Warning) EnterBattle(now);
    }

    public void OnHitByPlayer()
    {
        if (!isActiveAndEnabled || !player || !health || health.Health <= 0) return;
        EnterBattle(Time.time);
    }

    void EnterBattle(float now)
    {
        if (state != State.Battle) GameAudio.PlayAt(Sfx.EnemyAlert, transform.position);
        state = State.Battle;
        battleEndsAt = now + BattleDuration;
        lastDetectedAt = now;
        lastKnownPosition = player.position;
        playerDetected = true;
        sightProgress = 0f;
        suspicionExpiresAt.Clear();
    }

    void UpdateBattleState(float now, float distance)
    {
        playerDetected = distance <= detectionRange && HasLineOfSightToPlayer();
        if (playerDetected)
        {
            lastKnownPosition = player.position;
            lastDetectedAt = now;
            battleEndsAt = now + BattleDuration;
        }
        else if (now >= battleEndsAt)
        {
            EnterWarning(now);
            if (agent && agent.isOnNavMesh) agent.ResetPath();
        }
    }

    bool HasLineOfSightToPlayer()
    {
        Vector3 start = transform.position + Vector3.up;
        Vector3 end = player.position + Vector3.up;

        return !Physics.Linecast(start, end, out var hit, CombatPhysics.RaycastMask,
            QueryTriggerInteraction.Ignore) || hit.transform.IsChildOf(player);
    }

    void HealWhenLow(float now)
    {
        // Once health reaches 50, heal one point per second until full.
        if (health.Health <= 50) healing = true;
        if (!healing || now < nextHeal || now - health.LastDamagedAt < 5f) return;

        health.Heal(1);
        nextHeal = now + 1f;
        if (health.Health >= RaidEnemyHealth.MaxHealth) healing = false;
    }

    void Patrol(float now)
    {
        agent.updateRotation = true;
        agent.isStopped = false;

        if (now < nextPatrol || agent.pathPending ||
            (agent.hasPath && agent.remainingDistance > agent.stoppingDistance + .3f))
            return;

        nextPatrol = now + 2f;
        Vector2 offset = Random.insideUnitCircle * patrolRadius;
        Vector3 point = spawnPosition + new Vector3(offset.x, 0f, offset.y);

        if (NavMesh.SamplePosition(point, out var hit, 2f, agent.areaMask))
            agent.SetDestination(hit.position);
    }

    void UpdateCombat(float now, float distance)
    {
        if (!HasAmmunition)
        {
            UpdateMeleeCombat(now, distance);
            return;
        }

        bool canShoot = playerDetected && distance <= attackRange;

        // The weapon keeps ticking while chasing so a reload finishes on the move.
        if (TickWeapon(now, canShoot)) FireAtPlayer();

        if (canShoot)
        {
            agent.updateRotation = false;
            TurnTowardPlayer();

            if (distance < RetreatDistance)
                RetreatFromPlayer(now, distance);
            else
                StopAgent();
            return;
        }

        ChaseLastKnownPosition(now);
    }

    void UpdateMeleeCombat(float now, float distance)
    {
        if (punching)
        {
            StopAgent();
            ApplyPunchHit(now, distance);
            if (now < punchEndsAt) return;

            punching = false;
            if (animator) animator.CrossFadeInFixedTime("Idle", .08f);
        }

        if (!playerDetected || distance > FistRange)
        {
            ChaseLastKnownPosition(now);
            return;
        }

        agent.updateRotation = false;
        StopAgent();
        TurnTowardPlayer();

        if (now >= nextPunch) BeginPunch(now);
    }

    void TurnTowardPlayer()
    {
        Vector3 direction = player.position - transform.position;
        direction.y = 0f;
        if (direction.sqrMagnitude > .01f)
            transform.rotation = Quaternion.LookRotation(direction);
    }

    void ApplyPunchHit(float now, float distance)
    {
        if (punchHitApplied || now < punchHitAt) return;
        punchHitApplied = true;
        if (!playerDetected || distance > FistRange) return;

        var playerHealth = player.GetComponent<RaidHealth>();
        if (playerHealth) { GameAudio.Play(Sfx.PunchHit); playerHealth.Damage(FistDamage); }
    }

    void BeginPunch(float now)
    {
        punching = true;
        GameAudio.PlayAt(Sfx.PunchSwing, transform.position);
        punchHitApplied = false;
        punchHitAt = now + .35f;
        punchEndsAt = now + .9f;
        nextPunch = now + 1.2f;
        if (animator) animator.CrossFadeInFixedTime("Attack", .08f);
    }

    void ChaseLastKnownPosition(float now)
    {
        agent.updateRotation = true;
        agent.isStopped = false;
        Vector3 destination = lastKnownPosition;
        if (now - lastDetectedAt > SearchDelay && lastHeardAt > lastDetectedAt)
            destination = lastHeardPosition;

        if (NavMesh.SamplePosition(destination, out var target, 1.5f, agent.areaMask))
            agent.SetDestination(target.position);
        else
            agent.isStopped = true;
    }

    void RetreatFromPlayer(float now, float distance)
    {
        if (now < nextRetreatPath) return;
        nextRetreatPath = now + .4f;

        Vector3 away = transform.position - player.position;
        away.y = 0f;
        if (away.sqrMagnitude < .01f) away = -transform.forward;
        Vector3 retreatPoint = transform.position + away.normalized *
            (RetreatDistance - distance + 2f);

        if (NavMesh.SamplePosition(retreatPoint, out var safePoint, 2f, agent.areaMask) &&
            Vector3.Distance(safePoint.position, player.position) > distance + .5f &&
            agent.SetDestination(safePoint.position))
        {
            agent.isStopped = false;
        }
        else
            StopAgent();
    }

    void StopAgent()
    {
        agent.isStopped = true;
        if (agent.hasPath) agent.ResetPath();
        agent.velocity = Vector3.zero;
    }

    bool HasAmmunition => gunState != null && (gunState.Loaded > 0 || gunState.Reserve > 0);

    // Pulls the trigger the way the weapon is meant to be used and returns true when a shot leaves the barrel.
    // Fire rate, burst, damage, spread, range and reload all come from the weapon itself; only the
    // pause between trigger pulls is the guard's own.
    bool TickWeapon(float now, bool wantsToShoot)
    {
        if (gunState == null) return false;
        bool ready = wantsToShoot && !gunState.IsReloading && gunState.Loaded > 0 && now >= nextTriggerAt;
        bool pressed = false, held = false;
        if (ready)
        {
            if (gun.kind == WeaponKind.SubmachineGun)
            {
                // Full auto in short bursts.
                if (autoBurstLeft <= 0) autoBurstLeft = Random.Range(4, 8);
                held = true;
            }
            else
            {
                pressed = true;
                nextTriggerAt = now + gun.kind switch
                {
                    WeaponKind.Rifle => Random.Range(.6f, 1f),   // after the weapon's own burst cooldown
                    WeaponKind.Shotgun => Random.Range(1f, 1.5f),
                    _ => Random.Range(.6f, 1f),
                };
            }
        }

        bool wasReloading = gunState.IsReloading;
        int loadedBefore = gunState.Loaded;
        bool fired = gunState.Tick(now, pressed, held, gunState.Loaded == 0);
        if (fired && gun.kind == WeaponKind.SubmachineGun && --autoBurstLeft <= 0)
            nextTriggerAt = now + Random.Range(.6f, 1f);

        if (gunState.Loaded > loadedBefore && !fired)
            GameAudio.PlayAt(gun.kind == WeaponKind.Shotgun ? Sfx.ReloadShell : Sfx.ReloadEnd, transform.position);
        else if (!wasReloading && gunState.IsReloading)
            GameAudio.PlayAt(Sfx.ReloadStart, transform.position);
        return fired;
    }

    // Called once when this guard dies: the body becomes a lootable container.
    public void CreateBodyLoot()
    {
        if (gunVisual) gunVisual.gameObject.SetActive(false);
        if (GetComponent<LootContainer>()) return;
        var items = ItemCatalog.Load();
        var entries = new List<LootStack>();
        if (gun && items)
        {
            foreach (var item in items.items)
                if (item && item.weapon == gun) { entries.Add(new LootStack(item, 1)); break; }
            int rounds = gunState != null ? gunState.Loaded + gunState.Reserve : 0;
            if (gun.ammunition && rounds > 0) entries.Add(new LootStack(gun.ammunition, rounds));
        }
        var settings = Resources.Load<ItemLootSettings>("ItemLootSettings");
        if (settings && items)
        {
            var pool = settings.CreatePool(items);
            var random = new System.Random(System.Guid.NewGuid().GetHashCode());
            int extra = Random.Range(MinBodyLootItems, MaxBodyLootItems + 1);
            for (int i = 0; i < extra; i++)
            {
                // Different kinds of item: reroll a few times on a repeat.
                LootStack rolled = null;
                for (int attempt = 0; attempt < 6; attempt++)
                {
                    rolled = pool.Roll(1, random)[0];
                    if (!entries.Exists(e => e.item == rolled.item)) break;
                }
                if (rolled != null && !entries.Exists(e => e.item == rolled.item)) entries.Add(rolled);
            }
        }
        if (entries.Count == 0) return;
        var crate = GetComponent<LootCrate>();
        if (!crate) crate = gameObject.AddComponent<LootCrate>();
        crate.crateLabel = BodyLabel;
        crate.lootPreview = "";
        var container = gameObject.AddComponent<LootContainer>();
        container.SetRuntimeContents(entries.ToArray());
        if (playerController) playerController.GetComponent<PlayerInventory>()?.RegisterContainer(container);
    }

    void FireAtPlayer()
    {
        GameAudio.PlayAt(gun.kind switch
        {
            WeaponKind.Rifle => Sfx.ShotRifle,
            WeaponKind.SubmachineGun => Sfx.ShotSmg,
            WeaponKind.Shotgun => Sfx.ShotShotgun,
            _ => Sfx.ShotRevolver,
        }, transform.position);
        Vector3 origin = transform.position + Vector3.up * 1.1f;
        Vector3 aim = player.position + Vector3.up * 1.1f;
        // Guards aim worse than the player: the whole shot drifts before the weapon's own spread.
        Vector3 direction = PlayerWeaponController.SpreadDirection((aim - origin).normalized, EnemyAimError, Random.insideUnitCircle);
        int pellets = gun.Pellets;
        float spread = gun.spreadHalfAngle;
        float range = gun.range;
        int damage = 0;
        Vector3 end = aim;

        // Each pellet stops at the first thing in its path; cover blocks shots.
        for (int i = 0; i < pellets; i++)
        {
            Vector3 pelletDirection = PlayerWeaponController.SpreadDirection(direction, spread, Random.insideUnitCircle);
            float nearestDistance = float.PositiveInfinity;
            RaycastHit nearestHit = default;
            foreach (var hit in Physics.RaycastAll(origin, pelletDirection, range,
                CombatPhysics.RaycastMask, QueryTriggerInteraction.Ignore))
            {
                if (hit.transform.IsChildOf(transform) || hit.distance >= nearestDistance) continue;
                nearestDistance = hit.distance;
                nearestHit = hit;
            }
            bool struck = nearestDistance < float.PositiveInfinity;
            if (i == 0) end = struck ? nearestHit.point : origin + pelletDirection * range;
            if (!struck) continue;
            var playerHealth = nearestHit.collider.GetComponentInParent<RaidHealth>();
            if (playerHealth && playerHealth.transform == player) damage += EnemyPelletDamage;
        }
        // Several pellets landing together count as one hit.
        if (damage > 0) player.GetComponent<RaidHealth>()?.Damage(damage);

        if (shotTracer)
        {
            Vector3 muzzle = gunGrip.position + direction * (gun ? gun.muzzleLocalPosition.z : .7f);
            Vector3 start = Vector3.Distance(origin, end) < Vector3.Distance(origin, muzzle) ? origin : muzzle;
            shotTracer.SetPosition(0, start);
            shotTracer.SetPosition(1, end);
            shotTracer.enabled = true;
            tracerUntil = Time.time + .08f;
        }

        if (!HasAmmunition && gunVisual)
            gunVisual.gameObject.SetActive(false);
    }

    void LateUpdate()
    {
        if (shotTracer && Time.time >= tracerUntil) shotTracer.enabled = false;
        if (!gunVisual) return;

        Vector3 facing = state == State.Battle && playerDetected ?
            player.position - transform.position : transform.forward;
        facing.y = 0f;
        if (facing.sqrMagnitude < .01f) facing = transform.forward;
        Quaternion rotation = Quaternion.LookRotation(facing);
        gunVisual.SetPositionAndRotation(gunGrip.position + rotation * gun.gripOffset,
            rotation * Quaternion.Euler(gun.modelEuler));
    }

    void OnDisable()
    {
        if (shotTracer) shotTracer.enabled = false;
    }

    void OnGUI()
    {
        if (SceneTransition.IsRunning || PauseMenu.IsOpen) return; // nothing draws over the fade or the ESC menu
        if (!player || state == State.Wait) return;

        var camera = Camera.main;
        if (!camera) return;

        Vector3 screen = camera.WorldToScreenPoint(transform.position + Vector3.up * 2.6f);
        if (screen.z <= 0 || screen.x < 0 || screen.x > Screen.width ||
            screen.y < 0 || screen.y > Screen.height) return;

        if (symbolStyle == null)
        {
            symbolStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 32,
                fontStyle = FontStyle.Bold
            };
            shadowStyle = new GUIStyle(symbolStyle);
            shadowStyle.normal.textColor = Color.black;
        }

        string mark = state == State.Suspicion ? new string('?', suspicionExpiresAt.Count) :
            state == State.Warning ? "!" : "!!";
        symbolStyle.normal.textColor = state == State.Suspicion ? Color.yellow : Color.red;

        Rect position = new Rect(screen.x - 48, Screen.height - screen.y - 30, 96, 48);
        GUI.Label(new Rect(position.x + 2, position.y + 2, 96, 48), mark, shadowStyle);
        GUI.Label(position, mark, symbolStyle);
    }
}
