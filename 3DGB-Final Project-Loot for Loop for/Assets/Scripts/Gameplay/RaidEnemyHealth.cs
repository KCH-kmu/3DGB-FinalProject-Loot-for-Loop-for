using System.Collections;
using UnityEngine;
using UnityEngine.AI;

[DisallowMultipleComponent]
[RequireComponent(typeof(RaidEncounter))]
public sealed class RaidEnemyHealth : MonoBehaviour
{
    public const int MaxHealth = 100;
    public int Health { get; private set; } = MaxHealth;
    public float LastDamagedAt { get; private set; } = float.NegativeInfinity;

    Transform visual;
    Quaternion restingRotation;
    Vector3 restingPosition;
    Coroutine hurtAnimation;

    void Awake()
    {
        var animator = GetComponentInChildren<Animator>();
        if (!animator) return;
        visual = animator.transform;
        restingRotation = visual.localRotation;
        restingPosition = visual.localPosition;
    }

    public void Heal(int amount)
    {
        if (amount > 0 && Health > 0)
            Health = Mathf.Min(MaxHealth, Health + amount);
    }

    public void Damage(int amount)
    {
        if (amount <= 0 || Health <= 0) return;
        Health = Mathf.Max(0, Health - amount);
        LastDamagedAt = Time.time;

        if (hurtAnimation != null) StopCoroutine(hurtAnimation);
        if (Health > 0)
        {
            hurtAnimation = StartCoroutine(PlayHurt());
            return;
        }

        GameAudio.PlayAt(Sfx.EnemyDeath, transform.position);
        var encounter = GetComponent<RaidEncounter>();
        if (encounter) { encounter.CreateBodyLoot(); encounter.enabled = false; }
        var agent = GetComponent<NavMeshAgent>();
        if (agent && agent.isOnNavMesh) { agent.isStopped = true; agent.ResetPath(); }
        foreach (var collider in GetComponentsInChildren<Collider>()) collider.enabled = false;
        StartCoroutine(PlayDeath());
    }

    IEnumerator PlayHurt()
    {
        if (!visual) yield break;
        float time = 0f;
        const float duration = .35f;
        while (time < duration)
        {
            float tilt = -20f * Mathf.Sin(time / duration * Mathf.PI);
            visual.localRotation = restingRotation * Quaternion.Euler(tilt, 0f, 0f);
            time += Time.deltaTime;
            yield return null;
        }
        visual.localRotation = restingRotation;
        hurtAnimation = null;
    }

    IEnumerator PlayDeath()
    {
        if (visual)
        {
            var animator = visual.GetComponent<Animator>();
            if (animator) animator.enabled = false;
            Quaternion startRotation = visual.localRotation;
            Vector3 startPosition = visual.localPosition;
            float time = 0f;
            const float duration = .7f;
            while (time < duration)
            {
                float progress = Mathf.Clamp01(time / duration);
                visual.localRotation = Quaternion.Slerp(startRotation,
                    restingRotation * Quaternion.Euler(85f, 0f, 0f), progress);
                visual.localPosition = Vector3.Lerp(startPosition,
                    restingPosition + Vector3.down * .15f, progress);
                time += Time.deltaTime;
                yield return null;
            }
            visual.localRotation = restingRotation * Quaternion.Euler(85f, 0f, 0f);
            visual.localPosition = restingPosition + Vector3.down * .15f;
        }
        // The body stays in the world so it can be looted.
    }
}
