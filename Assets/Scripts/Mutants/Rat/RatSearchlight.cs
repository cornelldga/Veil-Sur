using UnityEngine;

/// <summary>
/// Hearing for the rat mutant. The rat is blind, so it skips the vision cone and alert meter
/// and only remembers where and when the player last made a sound, and which way they were moving.
/// </summary>
public class RatSearchlight : EnemySearchlight
{
    public Vector3 LatestPlayerSound { get; private set; }
    public float LatestPlayerSoundTime { get; private set; } = float.NegativeInfinity;
    public Vector3 PlayerSoundVelocity { get; private set; }

    private EnemyMover mover;

    private bool HasHeardPlayer =>!float.IsNegativeInfinity(LatestPlayerSoundTime);

    /// <summary>
    /// Caches the player. Skips the base setup for the cone, stun effects, and idle sound.
    /// </summary>
    protected override void Start()
    {
        player = GameManager.PlayerInstance.transform;
        mover = GetComponent<EnemyMover>();
    }

    /// <summary>
    /// The rat is blind, so the camera flash does nothing.
    /// </summary>
    public override void Stun() { }

    /// <summary>
    /// Tracks distance to the player for the heart monitor, and moves between walking to a
    /// sound, searching around it, and patrolling. No sight check.
    /// </summary>
    protected override void Update()
    {
        distanceToPlayer = Vector3.Distance(transform.position, player.position);

        if (CurrentState == AlertState.Suspicious && mover.ReachedDestination())
        {
            SearchAround(LastKnownPlayerPosition);
        }
        else if (CurrentState == AlertState.LookAround && timesLookedAround >= investigateCount)
        {
            SetState(AlertState.Patrol);
        }
    }

    /// <summary>
    /// Walks to a sound on the NavMesh.
    /// </summary>
    /// <param name="soundPosition">Where the sound came from.</param>
    public void Investigate(Vector3 soundPosition)
    {
        LastKnownPlayerPosition = soundPosition;
        SetState(AlertState.Suspicious);
    }

    /// <summary>
    /// Wanders to random spots around a sound before going back to patrol.
    /// </summary>
    /// <param name="soundPosition">Center of the search.</param>
    public void SearchAround(Vector3 soundPosition)
    {
        LastKnownPlayerPosition = soundPosition;
        SetState(AlertState.LookAround);
        mover.StartLookAround();
    }

    /// <summary>
    /// Records the newest player sound and how fast those sounds are moving.
    /// Sounds from anything other than the player are ignored.
    /// </summary>
    /// <param name="position">Where the sound came from.</param>
    /// <param name="priority">Type of sense. Unused, since the rat only hears.</param>
    /// <param name="source">Name of the sound's source.</param>
    public override void ReportSense(Vector3 position, Priority priority, string source)
    {
        if (source != "Player") return;

        float elapsed = Time.time - LatestPlayerSoundTime;
        if (HasHeardPlayer && elapsed > 0f)
        {
            Vector3 velocity = (position - LatestPlayerSound) / elapsed;
            velocity.y = 0f;
            PlayerSoundVelocity = velocity;
        }

        LatestPlayerSound = position;
        LatestPlayerSoundTime = Time.time;
    }

    /// <summary>
    /// Shows the latest heard sound and its movement direction in the Scene view.
    /// </summary>
    private void OnDrawGizmos()
    {
        if (!HasHeardPlayer) return;

        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(LatestPlayerSound, 0.5f);
        Gizmos.DrawLine(LatestPlayerSound, LatestPlayerSound + PlayerSoundVelocity);
    }
}
