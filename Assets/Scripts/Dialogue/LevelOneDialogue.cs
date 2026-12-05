using System.Collections;
using UnityEngine;

/// <summary>Starts LevelOne's introduction after the elevator arrival finishes.</summary>
public class LevelOneDialogue : MonoBehaviour {

    public bool OpeningDialoguePending { get; private set; } = true;
    public bool ShowIntroduction { get; private set; }

    private IEnumerator Start() {
        var m1 = DialogueManager.Instance;
        m1.LoadLevel("1");

        ShowIntroduction = GameManager.Instance != null && GameManager.Instance.ShowLevelOneIntroduction;
        if (!ShowIntroduction) {
            OpeningDialoguePending = false;
            yield break;
        }

        yield return null;
        var elevators = FindObjectsByType<ElevatorController>(FindObjectsSortMode.None);
        yield return new WaitUntil(() => System.Array.TrueForAll(elevators,
            elevator => elevator == null || !elevator.IsArrivalInProgress));

        m1.StartDialogue("welcome");
        OpeningDialoguePending = false;
    }
}
