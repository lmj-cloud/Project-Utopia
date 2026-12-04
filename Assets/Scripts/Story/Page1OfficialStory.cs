using System.Collections;
using UnityEngine;
using UnityEngine.Events;

/// <summary>완전 암전 상태의 가족 대사를 기존 현관 출발과 경기장 인계에 연결한다.</summary>
public class Page1OfficialStory : MonoBehaviour
{
    [SerializeField] private MissionController missions;
    [SerializeField] private OfficialDialoguePlayer dialogue;
    [SerializeField] private S03PlayerIntegration arrival;
    [SerializeField] private InteractableObject door;
    [SerializeField] private Page1TutorialBridge tutorialBridge;
    [SerializeField] private PlayerController player;
    [SerializeField] private GameplayUI gameplayUI;
    [SerializeField] private ScreenEffectController departureEffects;
    [SerializeField] private CanvasGroup departureCover;
    [SerializeField] private UnityEvent onDepartureFamilyVoice = new UnityEvent();
    private bool departing;
    private bool departureCommitted;
    private bool hasRequestedFamilyVoice;
    private int completedDepartureLines;

    // 이어하기와 출발 취소도 같은 미션·현관 상태를 사용한다.
    internal bool CanShowExitGuide => isActiveAndEnabled && !departing && !departureCommitted &&
        missions != null && missions.IsActive && missions.CurrentId == "P1_Exit" &&
        tutorialBridge != null && tutorialBridge.HasCompletedFamilyTutorial &&
        door != null && door.isActiveAndEnabled && !door.IsExternalInteractionPending &&
        arrival != null && !arrival.IsRunning && !arrival.HasCompleted;

    private void Awake()
    {
        // PlayerInteraction의 첫 대상 탐색 전부터 현관 상호작용을 잠근다.
        if (door != null) door.enabled = false;
    }

    private void LateUpdate()
    {
        // 진행 중인 외부 상호작용 토큰은 S03/씬 전환 완료까지 보존한다.
        if (door == null || arrival == null || arrival.IsRunning) return;
        if (departing && door.IsExternalInteractionPending) return;
        departing = false;
        door.enabled = !departureCommitted && !arrival.HasCompleted &&
            tutorialBridge != null && tutorialBridge.HasCompletedFamilyTutorial;
    }
    public void UseDoor()
    {
        if (door == null || !door.IsExternalInteractionPending) return;
        if (arrival == null || tutorialBridge == null || !tutorialBridge.HasCompletedFamilyTutorial)
        {
            door.CancelExternalInteraction();
            return;
        }
        if (departing || departureCommitted || arrival.IsRunning || arrival.HasCompleted) return;
        departing = true;
        arrival.BeginFromDoor();
        if (!arrival.IsRunning) CancelDeparture();
    }

    internal bool CanPresentDeparture(PlayerController owner, GameplayUI hud, ScreenEffectController effects, CanvasGroup cover)
    {
        return departing && !departureCommitted && door != null && door.IsExternalInteractionPending &&
            dialogue != null && player == owner && gameplayUI == hud &&
            departureEffects == effects && departureCover == cover;
    }

    internal IEnumerator PlayCoveredDeparture()
    {
        // 취소 후 다시 출발하면 이미 확인한 문장은 건너뛴다.
        dialogue.LinePresented += DepartureLinePresented;
        try
        {
            while (departing && completedDepartureLines < 2)
            {
                bool accepted = false;
                yield return dialogue.Play(3, true, completedDepartureLines, 1, this, DialogueProgressMode.Manual,
                    onCompleted: () => accepted = true);
                if (!accepted) yield break;
                completedDepartureLines++;
            }
        }
        finally
        {
            dialogue.LinePresented -= DepartureLinePresented;
        }
    }

    internal bool ReadyToLoad => departing && !departureCommitted && completedDepartureLines == 2 &&
        door != null && door.IsExternalInteractionPending;

    private void DepartureLinePresented(OfficialStoryScript.Line line)
    {
        if (hasRequestedFamilyVoice || line.section != 3 || line.speaker != "가족") return;
        hasRequestedFamilyVoice = true;
        onDepartureFamilyVoice.Invoke();
    }

    internal void CommitDeparture()
    {
        if (!ReadyToLoad) return;
        departureCommitted = true;
        if (missions != null) missions.ReportSingle("P1_Exit");
        door.CompleteExternalInteraction();
    }

    internal void CancelDeparture()
    {
        if (departureCommitted) return;
        departing = false;
        if (dialogue != null) dialogue.CancelOwned(this);
        if (door != null) door.CancelExternalInteraction();
    }

    public void Arrived()
    {
        if (arrival.HasCompleted) departing = false;
    }

    private void OnDisable()
    {
        if (dialogue != null)
        {
            dialogue.LinePresented -= DepartureLinePresented;
            dialogue.CancelOwned(this);
        }
        if (departing && !departureCommitted) CancelDeparture();
    }

}
