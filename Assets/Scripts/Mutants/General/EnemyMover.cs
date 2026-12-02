using UnityEngine;
using UnityEngine.Serialization;
/// <summary>
/// This class handles enemy movement.
/// </summary>
public class EnemyMover : MonoBehaviour
{
    [Header("Idle")]
    [SerializeField] protected Vector3 idlePosition;

    [Header("Patrol")]
    [SerializeField] protected Transform[] patrolPoints;
    [SerializeField] protected float patrolSpeed = 2f;
    [SerializeField] protected float waypointTolerance = 0.3f;

    [Header("Suspicious")]
    [SerializeField] protected float suspiciousSpeed = 3f;

    [Header("Alert")]
    [SerializeField] protected float chaseSpeed = 5f;
    [SerializeField] protected float normalAcceleration = 10f;
    [SerializeField] protected float chaseAcceleration = 40f;
    [SerializeField] private float closeChaseDistance = 3f;
    [SerializeField] private float accelerationBlendEndDistance = 5f;
   
    protected Transform player;


    [Header("Notice")]
    [Tooltip("Seconds the mutant stands still on first becoming suspicious. Match the notice animation length.")]
    [FormerlySerializedAs("alertPauseDuration")]
    [SerializeField] protected float noticePauseDuration = 0f;
    [Tooltip("Degrees per second the mutant turns toward the player before the notice animation plays.")]
    [SerializeField] protected float noticeTurnSpeed = 360f;
    protected EnemySearchlight.AlertState previousState;
    protected float noticePauseUntil;
    protected bool isTurningToNotice;

    // Half of one billboard slice (360 / 8 / 2), so the camera sees the front-facing clip.
    private const float FacingToleranceDegrees = 22.5f;

    public bool IsNoticePausing => Time.time < noticePauseUntil;

    /// <summary>
    /// Whether touching the player ends the game. Subclasses add their own conditions.
    /// </summary>
    protected virtual bool CanKillPlayer =>
        searchlight.CurrentState != EnemySearchlight.AlertState.Stun && !waitingInCage;

    [Header("Investigate")]
    /** How long the mutant waits at a wander point before choosing a new one */
    [SerializeField] protected float waitTime = 2f;
    /** Area around investigation target that the mutant can check */
    [SerializeField] protected float wanderRadius = 5f;

    [Header("Jumpscare")]
    [SerializeField] private Sprite[] jumpscareFrames;
    [SerializeField] private float jumpscareFps = 8f;
    [SerializeField] private AudioClip jumpscareSound;

    [Header("Door Interactions")]
    [SerializeField] private float doorCheckHeight = 0.5f;
    protected int lastDoorWaitFrame = -10;
    private bool WaitingForDoor =>
        Time.frameCount - lastDoorWaitFrame <= 1;

    [Header("Protected States")]
    protected UnityEngine.AI.NavMeshAgent agent;
    protected EnemySearchlight searchlight;
    protected int currentPatrolIndex;
    protected Vector3 investigateTarget;
    protected bool reachedDestination;
    protected bool reachedWanderTarget;
    protected float nextWanderTime = 0f;

    protected bool isCollidingPlayer = false;


    protected bool waitingInCage;
    protected UnityEngine.AI.ObstacleAvoidanceType cageOriginalAvoidance;

    public bool IsVisitingCage { get; private set; }
    public bool IsWaitingInCage => IsVisitingCage && waitingInCage;
    protected PlayerState cachedPlayerState;
    protected bool PlayerHidden
    {
        get
        {
            if (cachedPlayerState == null && GameManager.PlayerInstance != null)
                cachedPlayerState = GameManager.PlayerInstance.GetComponent<PlayerState>();
            return cachedPlayerState != null && cachedPlayerState.GetHidden();
        }
    }


    protected void Awake()
    {
        agent = GetComponent<UnityEngine.AI.NavMeshAgent>();
        searchlight = GetComponent<EnemySearchlight>();
        agent.updateRotation = false;
        // normalAcceleration = agent.acceleration;
        agent.acceleration = normalAcceleration;
    }

    protected virtual void Start()
    {
        player = GameManager.PlayerInstance.transform;
        idlePosition = transform.position;

    }

    protected virtual void Update()
    {
        // A hidden player can't be caught. Also clears a stale flag in case OnTriggerExit
        // never fires when the CharacterController is disabled.
        if (PlayerHidden) isCollidingPlayer = false;

        // Kill player if they're colliding with mutant after stun expires
        if (isCollidingPlayer && !PlayerHidden && CanKillPlayer)
        {
            GameManager.Instance.LoseGame(jumpscareFrames, jumpscareFps, jumpscareSound, gameObject);
        }

        if (UpdateCageVisit()) return;

        EnemySearchlight.AlertState state = searchlight.CurrentState;
        // LookAround counts as patrolling here 
        bool justNoticed = state == EnemySearchlight.AlertState.Suspicious &&
            (previousState == EnemySearchlight.AlertState.Patrol || previousState == EnemySearchlight.AlertState.LookAround
            || previousState == EnemySearchlight.AlertState.Idle);
        if (justNoticed && noticePauseDuration > 0f)
        {
            isTurningToNotice = true;
            agent.velocity = Vector3.zero;
        }
        previousState = state;

        if (state != EnemySearchlight.AlertState.Suspicious) isTurningToNotice = false;
        if (isTurningToNotice && TurnTowards(searchlight.LastKnownPlayerPosition))
        {
            isTurningToNotice = false;
            noticePauseUntil = Time.time + noticePauseDuration;
        }
        agent.isStopped = isTurningToNotice || IsNoticePausing || WaitingForDoor;

        // Dog acceleration during chase
        bool chasing =
            searchlight.CurrentState == EnemySearchlight.AlertState.Alert;

        float targetAcceleration = normalAcceleration;

        if (chasing && agent.isActiveAndEnabled && agent.isOnNavMesh)
        {
            Vector3 target = searchlight.LastKnownPlayerPosition;

            Vector3 toTarget = target - agent.nextPosition;
            toTarget.y = 0f;

            // Full boost nearby; fade back to normal farther away.
            float boost = 1f - Mathf.InverseLerp(
                closeChaseDistance,
                accelerationBlendEndDistance,
                toTarget.magnitude
            );

            // Only boost if the target can be approached directly
            // across the NavMesh, without going around an obstacle.
            if (boost > 0f && !agent.Raycast(target, out _))
            {
                targetAcceleration = Mathf.Lerp(
                    normalAcceleration,
                    chaseAcceleration,
                    boost
                );
            }
        }

        agent.acceleration = targetAcceleration;
        agent.autoBraking = !chasing;
        
        switch (searchlight.CurrentState)
        {
            case EnemySearchlight.AlertState.Idle:
                agent.SetDestination(idlePosition);
                // Debug.Log(agent.destination);
                if (!agent.pathPending && agent.remainingDistance <= waypointTolerance)
                {
                    agent.isStopped = true;
                }
                else
                {
                    agent.speed = patrolSpeed;
                }
                break;
            case EnemySearchlight.AlertState.Patrol:
                agent.speed = patrolSpeed;
                Patrol();
                break;
            case EnemySearchlight.AlertState.Suspicious:
                agent.speed = suspiciousSpeed;
                agent.SetDestination(searchlight.LastKnownPlayerPosition);
                break;
            case EnemySearchlight.AlertState.Alert:
                agent.speed = chaseSpeed;
                agent.SetDestination(searchlight.LastKnownPlayerPosition);
                break;
            case EnemySearchlight.AlertState.LookAround:
                // agent.speed = suspiciousSpeed;
                // LookAround();
                agent.isStopped = true;
                if (Time.time > nextWanderTime)
                {
                    searchlight.UpdateLookAroundCounter();
                }
                break;
            case EnemySearchlight.AlertState.Stun:
                agent.isStopped = true;
                break;
        }

        reachedDestination = !agent.pathPending && agent.remainingDistance <= waypointTolerance;
    }

    /// <summary>
    /// Walks into a cage and waits there before going back to normal
    /// </summary>
    public bool VisitCage(Vector3 target)
    {
        if (IsVisitingCage || !agent.isActiveAndEnabled || !agent.isOnNavMesh) return false;
        if (!UnityEngine.AI.NavMesh.SamplePosition(target, out var hit, 0.35f, agent.areaMask)) return false;

        var path = new UnityEngine.AI.NavMeshPath();
        if (!agent.CalculatePath(hit.position, path) ||
            path.status != UnityEngine.AI.NavMeshPathStatus.PathComplete) return false;

        if (!agent.SetPath(path)) return false;
        
        searchlight.ReportSense(hit.position, Priority.Event, "Ball");
        searchlight.isLured = true;

        cageOriginalAvoidance = agent.obstacleAvoidanceType;
        agent.obstacleAvoidanceType = UnityEngine.AI.ObstacleAvoidanceType.NoObstacleAvoidance;
        agent.autoBraking = true;
        agent.isStopped = false;
        IsVisitingCage = true;
        reachedDestination = false;
        isTurningToNotice = false;
        noticePauseUntil = 0f;
        waitingInCage = false;
        return true;
    }

    protected bool UpdateCageVisit()
    {
        if (!IsVisitingCage) return false;

        if (IsWaitingInCage) return true;

        agent.speed = searchlight.CurrentState == EnemySearchlight.AlertState.Stun ? 0f : suspiciousSpeed;

        if (!agent.pathPending && agent.hasPath &&
            agent.pathStatus == UnityEngine.AI.NavMeshPathStatus.PathComplete &&
            agent.remainingDistance <= Mathf.Max(agent.stoppingDistance, 0.1f))
        {
            waitingInCage = true;
            agent.isStopped = true;
        }

        return true;
    }

    public void EndCageVisit()
    {
        searchlight.isLured = false;
        IsVisitingCage = false;
        agent.isStopped = false;
        agent.obstacleAvoidanceType = cageOriginalAvoidance;
    }

    public void ResetWaitingInCage()
    {
        waitingInCage = false;
    }

    /// <summary>
    /// Walks the patrol points in order, skipping any empty slots.
    /// A mutant with no usable patrol point just stands idle.
    /// </summary>
    protected void Patrol()
    {
        if (patrolPoints == null || patrolPoints.Length == 0) return;

        // Step past empty slots; if every slot is empty there is nothing to patrol.
        for (int tried = 0; patrolPoints[currentPatrolIndex] == null; tried++)
        {
            if (tried >= patrolPoints.Length) return;
            currentPatrolIndex = (currentPatrolIndex + 1) % patrolPoints.Length;
        }

        agent.speed = patrolSpeed;
        Transform target = patrolPoints[currentPatrolIndex];
        agent.SetDestination(target.position);

        if (!agent.pathPending && agent.remainingDistance <= waypointTolerance)
        {
            currentPatrolIndex = (currentPatrolIndex + 1) % patrolPoints.Length;
        }
    }

    /** Handles enemy movement when investigating either the last known spot of 
    the player, or a sound it heard. */
    protected void LookAround()
    {
        if (reachedWanderTarget && Time.time >= nextWanderTime)
        {
            if (TryGetWanderPosition(out Vector3 newPos))
            {
                if (agent.SetDestination(newPos))
                {
                    reachedWanderTarget = false;
                }
            }
        }
        else if (!reachedWanderTarget)
        {
            if (!agent.pathPending && agent.remainingDistance <= waypointTolerance)
            {
                reachedWanderTarget = true;
                searchlight.UpdateLookAroundCounter();
                nextWanderTime = Time.time + waitTime;
            }
        }
    }

    /** Used to randomly generate a valid position to wander to within a radius. */
    protected bool TryGetWanderPosition(out Vector3 position)
    {
        Vector3 offset = Random.insideUnitSphere * wanderRadius;
        offset.y = 0f;

        Vector3 candidate = investigateTarget + offset;

        if (UnityEngine.AI.NavMesh.SamplePosition(
            candidate, out UnityEngine.AI.NavMeshHit hit, wanderRadius, agent.areaMask))
        {
            position = hit.position;
            return true;
        }

        position = default;
        return false;
    }
    
    // PUBLIC METHODS
    /** Called by EnemySearchlight whenever the mutant enters investigation state;
    necessary because some variables here need to be updated */
    // public void RegisterDetectionEvent(Vector3 pos)
    // {
    //     investigateTarget = pos;
    //     searchlight.setInvestigate();
    //     reachedInvestigateTarget = false;
    //     reachedWanderTarget = false;
    //     nextWanderTime = 0f;
    //     Debug.Log("Now investigating " + pos);
    // }

    /// <summary>
    /// Rotates toward a point at noticeTurnSpeed. Returns true once facing it.
    /// </summary>
    /// <param name="target">world position to face</param>
    protected bool TurnTowards(Vector3 target)
    {
        Vector3 direction = target - transform.position;
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.0001f) return true;

        Quaternion targetRotation = Quaternion.LookRotation(direction);
        transform.rotation = Quaternion.RotateTowards(
            transform.rotation, targetRotation, noticeTurnSpeed * Time.deltaTime);
        return Quaternion.Angle(transform.rotation, targetRotation) <= FacingToleranceDegrees;
    }

    public void StartLookAround()
    {
        // Debug.Log("Beginning to look around");
        investigateTarget = searchlight.LastKnownPlayerPosition;
        searchlight.ResetLookAroundCounter();
        reachedWanderTarget = true;
        // nextWanderTime = 0f;
        nextWanderTime = Time.time + waitTime;
    }

    /// <summary>
    /// Called to make the dog stop while in front of a closed door.
    /// </summary>
    public void WaitForDoor()
    {
        lastDoorWaitFrame = Time.frameCount;
    }

    public bool ReachedDestination()
    {
        return reachedDestination;
    }

    

    public bool IsDoorBlockingPath(Collider doorCollider)
    {
        if (doorCollider == null ||
            !doorCollider.enabled ||
            agent == null ||
            !agent.isActiveAndEnabled ||
            !agent.isOnNavMesh ||
            !agent.hasPath)
        {
            return false;
        }

        // Check the next path segment at the dog's body height.
        Vector3 heightOffset = Vector3.up * doorCheckHeight;

        Vector3 start = agent.nextPosition + heightOffset;

        // A dog already inside the passage volume must also wait.
        Vector3 closestPoint = doorCollider.ClosestPoint(start);

        if ((closestPoint - start).sqrMagnitude < 0.000001f)
        {
            return true;
        }

        Vector3 end = agent.steeringTarget + heightOffset;

        Vector3 direction = end - start;
        float distance = direction.magnitude;

        if (distance < 0.001f)
            return false;

        // Include triggers so the stationary passage volume is detected.
        RaycastHit[] hits = Physics.RaycastAll(
            start,
            direction / distance,
            distance,
            1 << doorCollider.gameObject.layer,
            QueryTriggerInteraction.Collide
        );

        bool blocked = false;

        foreach (RaycastHit hit in hits)
        {
            // Only count the specific passage volume supplied by this door.
            if (hit.collider == doorCollider)
            {
                blocked = true;
                break;
            }
        }

        Debug.DrawLine(
            start,
            end,
            blocked ? Color.red : Color.green
        );

        return blocked;
    }  

    /// <summary>
    /// Calls GameManager.LoseGame when the player enters the mutant's trigger.
    /// </summary>
    /// <param name="other">The collider that entered the trigger.</param>
    private void OnTriggerEnter(Collider other)
    {   
        if (other.CompareTag("Player"))
        {
            isCollidingPlayer = true;
            if (!PlayerHidden && CanKillPlayer)
            {
                GameManager.Instance.LoseGame(jumpscareFrames, jumpscareFps, jumpscareSound, gameObject);
            }
        }
    }

    /// <summary>
    /// Sets isCollidingPlayer flag to false
    /// </summary>
    /// <param name="other">The collider that exited the trigger.</param>
    private void OnTriggerExit(Collider other)
    {
        if (other.CompareTag("Player"))
        {
           isCollidingPlayer = false;
        }
    }

    /// <summary>
    /// Returns the speed of the mutant.
    /// </summary>
    /// <returns>Mutant speed</returns>
    public float getSpeed()
    {
        return agent.speed;
    }

   
}
