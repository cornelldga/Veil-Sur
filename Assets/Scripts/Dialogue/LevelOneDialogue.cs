using System.Collections;
using UnityEngine;

/// <summary>Starts LevelOne's introduction after the elevator arrival finishes.</summary>
public class LevelOneDialogue : MonoBehaviour {

    public bool OpeningDialoguePending { get; private set; } = true;

    private IEnumerator Start() {
        var m1 = DialogueManager.Instance;
        m1.LoadLevel("1");

        yield return null;
        var elevators = FindObjectsByType<ElevatorController>(FindObjectsSortMode.None);
        yield return new WaitUntil(() => System.Array.TrueForAll(elevators,
            elevator => elevator == null || !elevator.IsArrivalInProgress));

        m1.StartDialogue("welcome");
        OpeningDialoguePending = false;
    }
}
