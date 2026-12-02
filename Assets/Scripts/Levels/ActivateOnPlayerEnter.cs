using UnityEngine;

/// <summary>
/// Turns on a target object the first time the player walks into this trigger.
/// </summary>
[RequireComponent(typeof(Collider))]
public class ActivateOnPlayerEnter : MonoBehaviour
{
    [Tooltip("Object to switch on. Leave it inactive in the scene until the player arrives.")]
    [SerializeField] private GameObject target;

    private void OnTriggerEnter(Collider other)
    {
        if (!other.CompareTag("Player")) return;

        if (target != null) target.SetActive(true);
        enabled = false;
    }
}
