using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Dog barks every so often while idle, and plays footsteps while it moves.
/// Sounds go through the pooled AudioManager, so every bark and step gets its own
/// AudioSource and is never stopped by the next sound or by a state change.
/// </summary>
[RequireComponent(typeof(EnemySearchlight))]
public class DogSounds : MonoBehaviour
{
    [Header("Loudness")]
    [Tooltip("How far (m) the dog's sounds stay at full volume before fading. Raise to make the dog louder from a distance. The volume sliders below can't go past 1, so this is the main loudness control.")]
    [SerializeField, Min(0.1f)] private float soundMinDistance = 5f;

    [Header("Bark")]
    [SerializeField] private AudioClip barkClip;
    [SerializeField, Range(0f, 1f)] private float barkVolume = 1f;
    [Tooltip("Random wait between barks, in seconds (min, max). Counted from the end of the last bark.")]
    [SerializeField] private Vector2 barkIntervalRange = new Vector2(6f, 14f);
    [Tooltip("Random pitch for each bark (min, max) so they don't all sound the same.")]
    [SerializeField] private Vector2 barkPitchRange = new Vector2(0.92f, 1.08f);
    [Tooltip("Also bark in the Patrol state. Patrolling dogs never enter Idle, so without this they never bark.")]
    [SerializeField] private bool barkWhilePatrolling = true;

    [Header("Footsteps")]
    [SerializeField] private AudioClip footstepClip;
    [SerializeField, Range(0f, 1f)] private float footstepVolume = 0.8f;
    [Tooltip("The dog counts as moving above this speed (m/s).")]
    [SerializeField] private float moveSpeedThreshold = 0.2f;
    [SerializeField] private float walkStepPitch = 1f;
    [SerializeField] private float chaseStepPitch = 1.2f;

    private EnemySearchlight searchlight;
    private NavMeshAgent agent;
    private Vector3 lastPosition;
    private float nextBarkTime;
    private float nextFootstepTime;

    private void Awake()
    {
        searchlight = GetComponent<EnemySearchlight>();
        agent = GetComponent<NavMeshAgent>();
    }

    private void Start()
    {
        lastPosition = transform.position;

        // Load the clip data up front so the first bark/step isn't silent or late.
        if (barkClip != null) barkClip.LoadAudioData();
        if (footstepClip != null) footstepClip.LoadAudioData();

        ScheduleNextBark(0f);
    }

    private void Update()
    {
        float speed = GetSpeed();
        bool isMoving = speed > moveSpeedThreshold;

        HandleBark(isMoving);
        HandleFootsteps(isMoving);
    }

    private float GetSpeed()
    {
        Vector3 delta = transform.position - lastPosition;
        lastPosition = transform.position;
        delta.y = 0f;

        if (agent != null && agent.isActiveAndEnabled)
        {
            Vector3 v = agent.velocity;
            v.y = 0f;
            return v.magnitude;
        }
        return Time.deltaTime > 0f ? delta.magnitude / Time.deltaTime : 0f;
    }

    private bool IsCalm()
    {
        var state = searchlight.CurrentState;
        return state == EnemySearchlight.AlertState.Idle ||
               (barkWhilePatrolling && state == EnemySearchlight.AlertState.Patrol);
    }

    private void HandleBark(bool isMoving)
    {
        if (barkClip == null) return;

        // Hold the timer while not calm (or walking back to the idle spot),
        // so the dog doesn't bark the instant it settles down.
        if (!IsCalm() || isMoving)
        {
            if (Time.time >= nextBarkTime) ScheduleNextBark(0f);
            return;
        }

        if (Time.time < nextBarkTime) return;

        float pitch = Random.Range(barkPitchRange.x, barkPitchRange.y);
        // Played at a fixed point (the dog is standing still), so the sound
        // survives even if the dog is disabled or destroyed mid-bark.
        AudioManager.Instance.PlaySfxAtPosition(barkClip, transform.position, barkVolume, pitch, soundMinDistance);

        // Wait for this bark to finish before the next one can start.
        ScheduleNextBark(barkClip.length / pitch);
    }

    private void ScheduleNextBark(float extraDelay)
    {
        nextBarkTime = Time.time + extraDelay + Random.Range(barkIntervalRange.x, barkIntervalRange.y);
    }

    private void HandleFootsteps(bool isMoving)
    {
        if (footstepClip == null || !isMoving) return;
        if (searchlight.CurrentState == EnemySearchlight.AlertState.Stun) return;
        if (Time.time < nextFootstepTime) return;

        float pitch = searchlight.CurrentState == EnemySearchlight.AlertState.Alert
            ? chaseStepPitch
            : walkStepPitch;

        AudioManager.Instance.PlaySfxAttached(footstepClip, transform, footstepVolume, pitch, soundMinDistance);

        // Next step only after this one has fully played.
        nextFootstepTime = Time.time + footstepClip.length / pitch;
    }
}
