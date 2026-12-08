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
    const float ShotInterval = 1.2f;
    const float RetreatDistance = 5f;
    const float FistRange = 1.8f;
    const int ShotDamage = 10;
    const int FistDamage = 10;

    public float detectionRange = 15f;
    public float attackRange = 12f;
    public int ammunition = 8;

    public float audibleRange = 12f;
    public float patrolRadius = 6f;
    public float battleNoticeSeconds = 2f;

    public enum State { Wait, Suspicion, Warning, Battle }
    State state = State.Wait;
    public State CurrentState => state;

    // Each running sound adds one stack that lasts ten seconds.
    readonly List<float> questionEndsAt = new List<float>();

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
    float lastHandledShot = -1f;
    float sightProgress;
    float nextPatrol;
    float nextHeal;
    float nextShot;
    float nextRetreatPath;
    float nextPunch, punchHitAt, punchEndsAt;
    float tracerUntil;
    bool healing;
    bool playerDetected;
    bool punching, punchHitApplied;

    void Start()
    {
        SpawnOtherGuards();
        playerController = FindAnyObjectByType<TopDownPlayer>();
        if (playerController)
        {
            player = playerController.transform;
            weapon = playerController.GetComponent<PlayerWeaponController>();
        }

        agent = GetComponent<NavMeshAgent>();
        animator = GetComponentInChildren<Animator>();
        health = GetComponent<RaidEnemyHealth>();
        if (!health) health = gameObject.AddComponent<RaidEnemyHealth>();

        // The imported enemy model has no collider, so bullets need a hitbox.
        if (!GetComponentInChildren<Collider>())
        {
            var hitbox = gameObject.AddComponent<CapsuleCollider>();
            hitbox.center = Vector3.up;
            hitbox.height = 2f;
            hitbox.radius = .35f;
        }

        foreach (var bone in GetComponentsInChildren<Transform>())
            if (bone.name == "Index1.R") { gunGrip = bone; break; }
        if (!gunGrip) gunGrip = transform;

        var catalog = Resources.Load<WeaponCatalog>("WeaponCatalog");
        if (catalog && catalog.weapons != null && catalog.weapons.Length > (int)WeaponKind.Rifle)
            gun = catalog.weapons[(int)WeaponKind.Rifle];
        if (gun && gun.modelPrefab)
        {
            gunVisual = Instantiate(gun.modelPrefab, animator ? animator.transform : transform).transform;
            foreach (var collider in gunVisual.GetComponentsInChildren<Collider>()) collider.enabled = false;
            gunVisual.gameObject.SetActive(ammunition > 0);
        }
        if (catalog && catalog.tracerMaterial)
        {
            var tracer = new GameObject("EnemyShotTracer");
            tracer.transform.SetParent(transform, false);
            shotTracer = tracer.AddComponent<LineRenderer>();
            shotTracer.useWorldSpace = true;
            shotTracer.positionCount = 2;
            shotTracer.startWidth = .018f;
            shotTracer.endWidth = .005f;
            shotTracer.sharedMaterial = catalog.tracerMaterial;
            shotTracer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            shotTracer.receiveShadows = false;
            shotTracer.enabled = false;
        }

        spawnPosition = transform.position;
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
    }

    void Update()
    {
        if (!player) return;

        float now = Time.time;
        float distance = Vector3.Distance(transform.position, player.position);

        HearRunning(now, distance);
        HearGunshot(now, distance);
        CheckTimers(now);

        if (state == State.Battle)
            UpdateBattleState(now, distance);
        else
            LookForPlayer(now, distance);

        if (state == State.Wait)
            HealWhenLow(now);

        if (!agent || !agent.isOnNavMesh) return;

        if (state == State.Battle)
            UpdateBattle(now, distance);
        else
            Patrol(now);

        if (animator)
            animator.SetBool("Moving", !agent.isStopped && agent.velocity.sqrMagnitude > .05f);
    }

    void HearRunning(float now, float distance)
    {
        if (!playerController.IsRunning || distance > audibleRange || now < nextRunSound)
            return;

        // Limit continuous running to one sound per second.
        nextRunSound = now + RunSoundInterval;

        if (state == State.Battle)
        {
            RememberSound(now);
            return;
        }

        if (state == State.Warning)
        {
            warningEndsAt = now + WarningDuration;
            return;
        }

        RemoveExpiredQuestions(now);
        questionEndsAt.Add(now + SuspicionDuration);

        if (questionEndsAt.Count >= 3)
            EnterWarning(now);
        else
            state = State.Suspicion;
    }

    void HearGunshot(float now, float distance)
    {
        // WeaponState already records the time of each shot.
        if (!weapon || weapon.Current == null) return;

        float shotTime = weapon.Current.LastShotTime;
        if (shotTime <= lastHandledShot || now - shotTime > .25f) return;

        lastHandledShot = shotTime;
        if (distance > audibleRange) return;

        if (state == State.Battle)
            RememberSound(now);
        else
            EnterWarning(now);
    }

    void RememberSound(float now)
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
        questionEndsAt.Clear();
        sightProgress = 0f;
    }

    void CheckTimers(float now)
    {
        if (state == State.Suspicion)
        {
            RemoveExpiredQuestions(now);
            if (questionEndsAt.Count == 0) state = State.Wait;
        }
        else if (state == State.Warning && now >= warningEndsAt)
        {
            state = State.Suspicion;
            questionEndsAt.Add(now + SuspicionDuration);
        }
    }

    void RemoveExpiredQuestions(float now)
    {
        for (int i = questionEndsAt.Count - 1; i >= 0; i--)
            if (now >= questionEndsAt[i]) questionEndsAt.RemoveAt(i);
    }

    void LookForPlayer(float now, float distance)
    {
        if (distance <= detectionRange && Visible())
        {
            if (state == State.Wait)
            {
                state = State.Suspicion;
                questionEndsAt.Add(now + SuspicionDuration);
            }

            float speed = state == State.Warning ? 1.5f : 1f;
            sightProgress += Time.deltaTime * speed;

            if (sightProgress >= battleNoticeSeconds)
            {
                if (state == State.Suspicion) EnterWarning(now);
                else if (state == State.Warning) EnterBattle(now);
            }
        }
        else
            sightProgress = 0f;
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
        questionEndsAt.Clear();
    }

    void UpdateBattleState(float now, float distance)
    {
        playerDetected = distance <= detectionRange && Visible();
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

    bool Visible()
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

    void UpdateBattle(float now, float distance)
    {
        if (ammunition <= 0)
        {
            UpdateFists(now, distance);
            return;
        }

        bool canShoot = playerDetected && distance <= attackRange;

        if (canShoot)
        {
            agent.updateRotation = false;
            Vector3 direction = player.position - transform.position;
            direction.y = 0f;
            if (direction.sqrMagnitude > .01f)
                transform.rotation = Quaternion.LookRotation(direction);

            if (distance < RetreatDistance)
                RetreatFromPlayer(now, distance);
            else
                StopAgent();

            if (now >= nextShot)
            {
                FireGun();
                nextShot = now + ShotInterval;
            }
            return;
        }

        ChaseLastKnown(now);
    }

    void UpdateFists(float now, float distance)
    {
        if (punching)
        {
            StopAgent();
            if (!punchHitApplied && now >= punchHitAt)
            {
                punchHitApplied = true;
                if (playerDetected && distance <= FistRange)
                {
                    var playerHealth = player.GetComponent<RaidHealth>();
                    if (playerHealth) { GameAudio.Play(Sfx.PunchHit); playerHealth.Damage(FistDamage); }
                }
            }
            if (now < punchEndsAt) return;
            punching = false;
            if (animator) animator.CrossFadeInFixedTime("Idle", .08f);
        }

        if (!playerDetected || distance > FistRange)
        {
            ChaseLastKnown(now);
            return;
        }

        agent.updateRotation = false;
        StopAgent();
        Vector3 direction = player.position - transform.position;
        direction.y = 0f;
        if (direction.sqrMagnitude > .01f)
            transform.rotation = Quaternion.LookRotation(direction);

        if (now < nextPunch) return;
        punching = true;
        GameAudio.PlayAt(Sfx.PunchSwing, transform.position);
        punchHitApplied = false;
        punchHitAt = now + .35f;
        punchEndsAt = now + .9f;
        nextPunch = now + 1.2f;
        if (animator) animator.CrossFadeInFixedTime("Attack", .08f);
    }

    void ChaseLastKnown(float now)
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

    void FireGun()
    {
        ammunition--;
        GameAudio.PlayAt(Sfx.EnemyShot, transform.position);
        Vector3 origin = transform.position + Vector3.up * 1.1f;
        Vector3 aim = player.position + Vector3.up * 1.1f;
        Vector3 direction = (aim - origin).normalized;
        float nearestDistance = float.PositiveInfinity;
        RaycastHit nearestHit = default;

        // The first object in the bullet's path takes the hit; cover blocks shots.
        foreach (var hit in Physics.RaycastAll(origin, direction, attackRange,
            CombatPhysics.RaycastMask, QueryTriggerInteraction.Ignore))
        {
            if (hit.transform.IsChildOf(transform) || hit.distance >= nearestDistance) continue;
            nearestDistance = hit.distance;
            nearestHit = hit;
        }

        Vector3 end = nearestDistance < float.PositiveInfinity ? nearestHit.point : aim;
        if (nearestDistance < float.PositiveInfinity)
        {
            var playerHealth = nearestHit.collider.GetComponentInParent<RaidHealth>();
            if (playerHealth && playerHealth.transform == player)
                playerHealth.Damage(ShotDamage);
        }

        if (shotTracer)
        {
            Vector3 muzzle = gunGrip.position + direction * (gun ? gun.muzzleLocalPosition.z : .7f);
            Vector3 start = Vector3.Distance(origin, end) < Vector3.Distance(origin, muzzle) ? origin : muzzle;
            shotTracer.SetPosition(0, start);
            shotTracer.SetPosition(1, end);
            shotTracer.enabled = true;
            tracerUntil = Time.time + .08f;
        }

        if (ammunition == 0 && gunVisual)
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

        string mark = state == State.Suspicion ? new string('?', questionEndsAt.Count) :
            state == State.Warning ? "!" : "!!";
        symbolStyle.normal.textColor = state == State.Suspicion ? Color.yellow : Color.red;

        Rect position = new Rect(screen.x - 48, Screen.height - screen.y - 30, 96, 48);
        GUI.Label(new Rect(position.x + 2, position.y + 2, 96, 48), mark, shadowStyle);
        GUI.Label(position, mark, symbolStyle);
    }
}
