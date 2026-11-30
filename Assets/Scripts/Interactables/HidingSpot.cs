using System.Collections;
using UnityEngine;

/// <summary>
/// A box the player can hide in. Look at it and interact to climb in. Inside, look
/// out through the crack with limited mouse look, and press interact again to climb out.
/// </summary>
public class HidingSpot : MonoBehaviour, Interactable
{
    [Header("Points")]
    [Tooltip("Where the player's camera sits, just behind the crack. Only its position and Y rotation are used; Z should point out through the crack.")]
    [SerializeField] private Transform hidePoint;
    [Tooltip("Where the player's FEET end up after leaving. Z should point away from the box.")]
    [SerializeField] private Transform exitPoint;

    [Header("Entering")]
    [Tooltip("Only allow entering from the front (the side the crack faces).")]
    [SerializeField] private bool mustBeInFront = true;

    [Header("Look limits (degrees, either side of center)")]
    [SerializeField] private float maxYaw = 35f;
    [SerializeField] private float maxPitch = 15f;
    [SerializeField] private float lookSensitivity = 0.15f;

    [Header("Timing")]
    [SerializeField] private float transitionTime = 0.35f;

    private PlayerState playerState;
    private FirstPersonController fpc;
    private CharacterController controller;
    private Camera cam;
    private Vector3 camOffsetLocal;

    private bool occupied;  // moving in, inside, or moving out
    private bool isInside;  // fully inside: look limits and exit are active
    private float baseYaw;
    private float lookYaw;
    private float lookPitch;

    /// <summary>
    /// Called by PlayerInteraction when the player presses interact while looking at the box.
    /// </summary>
    public void Interact()
    {
        if (occupied) return;

        GameObject playerObj = GameManager.PlayerInstance;
        if (playerObj == null) return;

        playerState = playerObj.GetComponent<PlayerState>();
        fpc = playerObj.GetComponent<FirstPersonController>();
        controller = playerObj.GetComponent<CharacterController>();
        cam = GameManager.PlayerCamera;

        if (playerState.GetHidden() || !playerState.GetPlayerHasControl()) return;

        if (mustBeInFront)
        {
            Vector3 toPlayer = fpc.transform.position - transform.position;
            toPlayer.y = 0f;
            if (Vector3.Dot(toPlayer.normalized, transform.forward) < 0.2f) return;
        }

        camOffsetLocal = fpc.transform.InverseTransformPoint(cam.transform.position);
        StartCoroutine(EnterRoutine());
    }

    private void Update()
    {
        if (!isInside) return;
        // Ignore input while paused, etc.
        if (GameManager.Instance.state != GameManager.GameState.DEFAULT) return;

        PlayerControls controls = GameManager.Controls;

        // isInside only becomes true after the climb-in finishes,
        // so the entering press can't also exit.
        if (controls.PlayerMovement.Interact.WasPerformedThisFrame())
        {
            StartCoroutine(ExitRoutine());
            return;
        }

        // Same convention as FirstPersonController: positive pitch looks down.
        Vector2 look = controls.PlayerMovement.Look.ReadValue<Vector2>();
        float sens = lookSensitivity * GameManager.Instance.MouseSensitivity;
        lookYaw = Mathf.Clamp(lookYaw + look.x * sens, -maxYaw, maxYaw);
        lookPitch = Mathf.Clamp(lookPitch - look.y * sens, -maxPitch, maxPitch);
        fpc.SetLook(baseYaw + lookYaw, lookPitch);
    }

    private IEnumerator EnterRoutine()
    {
        occupied = true;
        playerState.SetHidden(true);   // enemies stop detecting immediately
        fpc.BeginScriptedMovement();   // stops move, look, crouch
        controller.enabled = false;    // so we can place the player freely

        float targetYaw = hidePoint.eulerAngles.y;
        Vector3 targetPos = hidePoint.position - Quaternion.Euler(0f, targetYaw, 0f) * camOffsetLocal;
        yield return MovePlayer(targetPos, targetYaw, 0f);

        baseYaw = targetYaw;
        lookYaw = 0f;
        lookPitch = 0f;
        isInside = true;
    }

    private IEnumerator ExitRoutine()
    {
        isInside = false;
        float yaw = exitPoint.eulerAngles.y;
        yield return MovePlayer(exitPoint.position, yaw, 0f);

        fpc.PlacePositionAt(exitPoint.position, yaw, 0f); // re-enables the CharacterController
        fpc.EndScriptedMovement();
        playerState.SetHidden(false);
        occupied = false;
    }

    private IEnumerator MovePlayer(Vector3 endPos, float endYaw, float endPitch)
    {
        Transform t = fpc.transform;
        Vector3 startPos = t.position;
        float startYaw = fpc.Yaw;
        float startPitch = fpc.Pitch;
        float duration = Mathf.Max(transitionTime, 0.01f);

        for (float e = 0f; e < duration; e += Time.deltaTime)
        {
            float k = Mathf.SmoothStep(0f, 1f, e / duration);
            t.position = Vector3.Lerp(startPos, endPos, k);
            fpc.SetLook(Mathf.LerpAngle(startYaw, endYaw, k), Mathf.Lerp(startPitch, endPitch, k));
            yield return null;
        }

        t.position = endPos;
        fpc.SetLook(endYaw, endPitch);
    }

    /// <summary>
    /// If this box is destroyed or disabled while the player is in it (level reload,
    /// etc.) give the player back, since PlayerState persists between levels.
    /// </summary>
    private void OnDisable()
    {
        if (!occupied) return;
        occupied = false;
        isInside = false;
        if (playerState != null) playerState.SetHidden(false);
        if (controller != null) controller.enabled = true;
        if (fpc != null) fpc.EndScriptedMovement();
    }
}