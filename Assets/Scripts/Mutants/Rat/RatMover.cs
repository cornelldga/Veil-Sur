using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Movement for the rat mutant. A player sound makes it burrow out of sight, then surface
/// on open ground near the latest sound it heard.
/// </summary>
public class RatMover : EnemyMover
{
    [Header("Burrow")]
    [Tooltip("Seconds spent underground before surfacing.")]
    [SerializeField] private float timeUnderground = 2f;
    [Tooltip("Seconds after surfacing before a sound can make it burrow again.")]
    [SerializeField] private float burrowCooldown = 5f;
    [Tooltip("How far from the latest sound it can surface.")]
    [SerializeField] private float emergeRadius = 3f;
    [Tooltip("Random spots tried before giving up and surfacing where it burrowed.")]
    [SerializeField] private int emergeAttempts = 10;
    [Tooltip("Layers that count as obstacles when picking where to surface.")]
    [SerializeField] private LayerMask emergeBlockers = ~0;

    // Lifts the overlap check off the floor so the ground itself never counts as blocking.
    private const float GroundClearance = 0.1f;
    private const float NavMeshSnapDistance = 1f;

    private RatSearchlight hearing;
    private readonly List<Renderer> hiddenRenderers = new();
    private readonly List<Collider> solidColliders = new();
    private Vector3 burrowPosition;
    private float surfaceTime;
    private float canBurrowAfter;
    private float lastHandledSoundTime = float.NegativeInfinity;

    public bool IsUnderground { get; private set; }

    protected override bool CanKillPlayer => !IsUnderground && base.CanKillPlayer;

    protected override void Start()
    {
        base.Start();
        hearing = (RatSearchlight)searchlight;

        // The root trigger stays on underground: sounds find mutants through it.
        foreach (Collider col in GetComponentsInChildren<Collider>())
        {
            if (!col.isTrigger) solidColliders.Add(col);
        }
    }

    protected override void Update()
    {
        if (IsUnderground)
        {
            if (Time.time >= surfaceTime) Emerge();
            return;
        }

        if (hearing.LatestPlayerSoundTime > lastHandledSoundTime)
        {
            lastHandledSoundTime = hearing.LatestPlayerSoundTime;

            if (Time.time >= canBurrowAfter)
            {
                Burrow();
                return;
            }

            // Still on burrow cooldown, so walk to the sound instead.
            hearing.Investigate(hearing.LatestPlayerSound);
        }

        base.Update();
    }

    /// <summary>
    /// Hides the rat, turns off its solid colliders, and takes it off the NavMesh.
    /// </summary>
    private void Burrow()
    {
        IsUnderground = true;
        burrowPosition = transform.position;
        surfaceTime = Time.time + timeUnderground;

        // Only renderers that are on now get hidden, so the disabled cone stays off on surfacing.
        hiddenRenderers.Clear();
        foreach (Renderer rend in GetComponentsInChildren<Renderer>())
        {
            if (!rend.enabled) continue;
            rend.enabled = false;
            hiddenRenderers.Add(rend);
        }

        foreach (Collider col in solidColliders) col.enabled = false;
        agent.enabled = false;
    }

    /// <summary>
    /// Brings the rat back up on open ground near the latest sound.
    /// </summary>
    private void Emerge()
    {
        Vector3 emergePoint = TryFindEmergePoint(hearing.LatestPlayerSound, out Vector3 found)
            ? found
            : burrowPosition;

        agent.enabled = true;
        agent.Warp(emergePoint);

        foreach (Renderer rend in hiddenRenderers) rend.enabled = true;
        foreach (Collider col in solidColliders) col.enabled = true;

        IsUnderground = false;
        canBurrowAfter = Time.time + burrowCooldown;
        hearing.SearchAround(hearing.LatestPlayerSound);
    }

    /// <summary>
    /// Picks a random walkable spot near the sound with room for the rat to stand.
    /// </summary>
    private bool TryFindEmergePoint(Vector3 soundPosition, out Vector3 point)
    {
        for (int i = 0; i < emergeAttempts; i++)
        {
            Vector2 offset = Random.insideUnitCircle * emergeRadius;
            Vector3 candidate = soundPosition + new Vector3(offset.x, 0f, offset.y);

            if (!NavMesh.SamplePosition(candidate, out NavMeshHit hit, NavMeshSnapDistance, agent.areaMask)) continue;
            if (IsBlocked(hit.position)) continue;

            point = hit.position;
            return true;
        }

        point = default;
        return false;
    }

    /// <summary>
    /// Checks for anything solid in a rat-sized capsule standing on the given floor point.
    /// </summary>
    private bool IsBlocked(Vector3 floorPoint)
    {
        float radius = agent.radius;
        Vector3 bottom = floorPoint + Vector3.up * (radius + GroundClearance);
        Vector3 top = floorPoint + Vector3.up * Mathf.Max(agent.height - radius, radius + GroundClearance);
        return Physics.CheckCapsule(bottom, top, radius, emergeBlockers, QueryTriggerInteraction.Ignore);
    }

    /// <summary>
    /// Shows the area around the latest sound where the rat can surface.
    /// </summary>
    private void OnDrawGizmosSelected()
    {
        if (hearing == null || float.IsNegativeInfinity(hearing.LatestPlayerSoundTime)) return;

        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(hearing.LatestPlayerSound, emergeRadius);
    }
}
