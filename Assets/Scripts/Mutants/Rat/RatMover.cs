using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Movement for the rat mutant. A player sound makes it burrow and tunnel out of sight toward
/// the sound, leaving a dirt trail, then surface on open ground near it.
/// </summary>
public class RatMover : EnemyMover
{
    [Header("Burrow")]
    [Tooltip("Tunneling speed while underground.")]
    [SerializeField] private float undergroundSpeed = 4f;
    [Tooltip("Seconds after surfacing before a sound can make it burrow again.")]
    [SerializeField] private float burrowCooldown = 5f;
    [Tooltip("How far from the latest sound it can surface.")]
    [SerializeField] private float emergeRadius = 3f;
    [Tooltip("Random spots tried before giving up and surfacing where it is.")]
    [SerializeField] private int emergeAttempts = 10;
    [Tooltip("Layers that count as obstacles when picking where to surface.")]
    [SerializeField] private LayerMask emergeBlockers = ~0;
    [Tooltip("Rubble burst played where the rat goes under and where it comes up.")]
    [SerializeField] private ParticleSystem digEffect;
    [Tooltip("Child particle system that trails dirt behind the rat while it tunnels. Play On Awake off.")]
    [SerializeField] private ParticleSystem undergroundTrail;

    // Lifts the overlap check off the floor so the ground itself never counts as blocking.
    private const float GroundClearance = 0.1f;
    private const float NavMeshSnapDistance = 1f;

    private RatSearchlight hearing;
    private readonly List<Renderer> hiddenRenderers = new();
    private readonly List<Collider> solidColliders = new();
    private Vector3 emergeTarget;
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
            Tunnel();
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
    /// Hides the rat, turns off its solid colliders, and starts tunneling toward the latest sound.
    /// </summary>
    private void Burrow()
    {
        IsUnderground = true;
        SpawnDigEffect(transform.position);

        // Only renderers that are on now get hidden, so the disabled cone stays off on surfacing.
        // The trail stays visible, since it is how the player tracks the rat underground.
        hiddenRenderers.Clear();
        foreach (Renderer rend in GetComponentsInChildren<Renderer>())
        {
            if (!rend.enabled || IsTrailRenderer(rend)) continue;
            rend.enabled = false;
            hiddenRenderers.Add(rend);
        }

        foreach (Collider col in solidColliders) col.enabled = false;

        // Off the NavMesh so the tunnel runs straight under walls instead of pathing around them.
        agent.enabled = false;
        PickEmergeTarget();
        if (undergroundTrail != null) undergroundTrail.Play();
    }

    /// <summary>
    /// Moves in a straight line toward the emerge point, ignoring walls, and surfaces on arrival.
    /// </summary>
    private void Tunnel()
    {
        if (hearing.LatestPlayerSoundTime > lastHandledSoundTime)
        {
            lastHandledSoundTime = hearing.LatestPlayerSoundTime;

            if (Vector3.Distance(hearing.LatestPlayerSound, emergeTarget) > emergeRadius) PickEmergeTarget();
        }

        // The root rides baseOffset above the floor, same as when the agent moves it.
        Vector3 goal = emergeTarget + Vector3.up * agent.baseOffset;
        transform.position = Vector3.MoveTowards(transform.position, goal, undergroundSpeed * Time.deltaTime);
        if (transform.position == goal) Emerge();
    }

    /// <summary>
    /// Aims the tunnel at open ground near the latest sound, or surfaces in place if none is found.
    /// </summary>
    private void PickEmergeTarget()
    {
        emergeTarget = TryFindEmergePoint(hearing.LatestPlayerSound, out Vector3 found)
            ? found
            : transform.position - Vector3.up * agent.baseOffset;
    }

    /// <summary>
    /// Brings the rat back up where the tunnel ended.
    /// </summary>
    private void Emerge()
    {
        agent.enabled = true;
        agent.Warp(emergeTarget);
        SpawnDigEffect(transform.position);
        if (undergroundTrail != null) undergroundTrail.Stop();

        foreach (Renderer rend in hiddenRenderers) rend.enabled = true;
        foreach (Collider col in solidColliders) col.enabled = true;

        IsUnderground = false;
        canBurrowAfter = Time.time + burrowCooldown;
        hearing.SearchAround(hearing.LatestPlayerSound);
    }

    /// <summary>
    /// Checks whether a renderer belongs to the underground trail.
    /// </summary>
    /// <param name="rend">Renderer under the rat.</param>
    /// <returns>True if it is the trail or one of its children.</returns>
    private bool IsTrailRenderer(Renderer rend)
    {
        return undergroundTrail != null && rend.transform.IsChildOf(undergroundTrail.transform);
    }

    /// <summary>
    /// Plays the rubble burst at a floor point. Spawned unparented so it stays put after the rat moves on.
    /// </summary>
    /// <param name="floorPoint">Where the rat goes under or comes up.</param>
    private void SpawnDigEffect(Vector3 floorPoint)
    {
        if (digEffect == null) return;
        // Keeps the prefab's own tilt so the cone points up.
        Instantiate(digEffect, floorPoint, digEffect.transform.rotation);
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
