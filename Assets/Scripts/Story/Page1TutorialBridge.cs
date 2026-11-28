using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>기존 튜토리얼에 실제 수행 결과만 전달한다. 이동·시점·F 입력 실행은 PlayerController에 그대로 둔다.</summary>
[DefaultExecutionOrder(200)]
public class Page1TutorialBridge : MonoBehaviour
{
    [SerializeField] private MissionController missions;
    [SerializeField] private NPCDialogue[] familyMembers = new NPCDialogue[0];
    private void OnEnable()
    {
        foreach (NPCDialogue member in familyMembers) if (member != null) member.Started += FamilyInteractionSucceeded;
    }
    private void OnDisable()
    {
        foreach (NPCDialogue member in familyMembers) if (member != null) member.Started -= FamilyInteractionSucceeded;
    }
    private void FamilyInteractionSucceeded(NPCDialogue member)
    {
        if (tutorial != null && tutorial.IsRunning && tutorial.CurrentStep != null &&
            tutorial.CurrentStep.action == DemoAction.Dialogue && tutorial.CurrentStep.target == this)
            tutorial.RecordKeySuccess(0);
    }
    [SerializeField] private PlayerController player;
    [SerializeField] private PlayerMovement movement;
    [SerializeField] private PlayerStatus status;
    [SerializeField] private PlayerCameraController playerCamera;
    [SerializeField] private PlayerInteraction interaction;
    [SerializeField] private TutorialManager tutorial;
    [SerializeField] private GameplayUI gameplayUI;
    [SerializeField] private InteractableObject familyPhoto;
    [SerializeField] private StoryProgress story;
    [SerializeField] private DialogueUI dialogueUI;
    [SerializeField] private TMPro.TMP_Text objectiveText;
    [Header("성공 판정")]
    [SerializeField, Min(0.05f)] private float movementDistance = 0.3f;
    [SerializeField, Min(1f)] private float lookDegrees = 12f;
    [SerializeField, Range(0.5f, 1f)] private float runningSpeedFraction = 0.85f;
    [SerializeField] private Transform[] actionTargets = new Transform[6];
    private TutorialManager.Step observedStep;
    private Vector3 lastPosition;
    private Quaternion lastCameraRotation;
    private float progress;
    private bool started;
    private bool photoInspected;
    private bool photoReportPending;
    private bool wifeTalked;
    private bool hasArrived;
    private bool livingRoomArrived;
    private bool sonTalked;
    private bool daughterTalked;
    [SerializeField] private Transform livingRoomTarget;
    public void LivingRoomArrived()
    {
        if (!started || !player.CanControlPlayer) return;
        livingRoomArrived = true;
        tutorial.SetPresentationBlocked(false);
        if (missions != null) missions.ReachedLivingRoom();
    }
    public void SonDialogueCompleted() { sonTalked = true; }
    public void DaughterDialogueCompleted() { daughterTalked = true; }
    public bool HasPhoto { get { return photoInspected; } }
    public bool HasWifeDialogue { get { return wifeTalked; } }
    public bool HasCompletedFamilyTutorial
    {
        get
        {
            // 선행 이동·거실·가족 대화 단계의 실제 완료 후 문 단계로 넘어갔는지 확인한다.
            if (!started || !livingRoomArrived || !wifeTalked || !sonTalked || !daughterTalked || tutorial == null)
                return false;
            return tutorial.IsCompleted || (tutorial.CurrentStep != null &&
                tutorial.CurrentStep.action == DemoAction.DoorOpened && tutorial.CurrentStep.target == this);
        }
    }

    public void BeginAfterWake()
    {
        if (started || tutorial == null || !isActiveAndEnabled) return;
        started = true;
        tutorial.BeginTutorial();
        if (missions != null) missions.BeginMission("P1_LivingRoom");
        RefreshObjective();
    }

    private void LateUpdate()
    {
        if (!started || player == null || tutorial == null || movement == null || playerCamera == null) return;
        TutorialManager.Step step = tutorial.CurrentStep;
        if (observedStep != step)
        {
            observedStep = step;
            progress = 0f;
            lastPosition = player.transform.position;
            lastCameraRotation = playerCamera.ThirdPersonTarget.rotation;
        }
        if (tutorial.DisplayState == TutorialManager.TutorialDisplayState.WaitingForShow && player.CanControlPlayer)
            tutorial.RequestShowCurrentTutorial();
        Vector3 position = player.transform.position;
        Quaternion rotation = playerCamera.ThirdPersonTarget.rotation;
        if (player.CanControlPlayer && tutorial.DisplayState == TutorialManager.TutorialDisplayState.Active)
            ObserveSuccess(position, rotation);
        // 잠금 중 이동이나 컷씬 회전이 다음 단계의 성공으로 누적되지 않도록 항상 기준값을 갱신한다.
        lastPosition = position;
        lastCameraRotation = rotation;
        // 대화 완료 콜백 때 HUD가 아직 숨겨져 있을 수 있어, 다시 표시된 뒤 같은 성공을 전달한다.
        if (photoReportPending && gameplayUI != null && gameplayUI.CanCountTutorial(tutorial) &&
            tutorial.CurrentStep != null && tutorial.CurrentStep.action == DemoAction.Inspect)
        {
            tutorial.Report(DemoAction.Inspect, familyPhoto);
            if (tutorial.DisplayState == TutorialManager.TutorialDisplayState.Hiding) photoReportPending = false;
        }
        RefreshObjective();
    }

    private void ObserveSuccess(Vector3 position, Quaternion rotation)
    {
        TutorialManager.Step step = tutorial.CurrentStep;
        if (step == null) return;
        if (step.keys == TutorialKeyLayout.WASD)
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null) return;
            // 벽 앞에서도 조작 가능한 상태의 각 키 입력을 학습 성공으로 기록한다.
            Key[] keys = { Key.W, Key.A, Key.S, Key.D };
            for (int i = 0; i < keys.Length; i++)
                if (keyboard[keys[i]].isPressed) tutorial.RecordMovementKey(i);
            if (tutorial.MovementKeyMask == 15 || livingRoomArrived)
            {
                // 키 학습만 끝났다면 거실 미션과 가족 안내는 실제 도착을 기다린다.
                tutorial.SetPresentationBlocked(!livingRoomArrived);
                tutorial.Report(DemoAction.Move, livingRoomTarget);
            }
        }
        else if (step.action == DemoAction.Inspect && step.target == livingRoomTarget && livingRoomArrived)
            tutorial.Report(DemoAction.Inspect, livingRoomTarget);
        else if (step.action == DemoAction.Dialogue && wifeTalked && sonTalked && daughterTalked)
            tutorial.Report(DemoAction.Dialogue, this);
        else if (step.action == DemoAction.DoorOpened && hasArrived)
            tutorial.Report(DemoAction.DoorOpened, this);
    }

    // 실제 현관 상호작용 토큰이 생성된 경우만 F 성공을 표시한다. 문/스토리 완료 판정은 기존대로 둔다.
    public void DoorInteractionSucceeded(InteractableObject door)
    {
        if (door == null || !door.IsExternalInteractionPending || !HasCompletedFamilyTutorial ||
            tutorial.CurrentStep == null || tutorial.CurrentStep.action != DemoAction.DoorOpened ||
            tutorial.CurrentStep.target != this) return;
        tutorial.RecordKeySuccess(0);
    }

    public void TutorialCompleted()
    {
        if (story != null) story.SetFlag("Page1ControlsLearned");
        RefreshObjective();
    }

    public void FamilyPhotoCompleted()
    {
        photoInspected = true;
        photoReportPending = true;
        if (story != null) story.SetFlag("Page1FamilyPhotoInspected");
        RefreshObjective();
    }

    public void WifeDialogueCompleted()
    {
        wifeTalked = true;
        if (story != null) story.SetFlag("Page1WifeDialogueCompleted");
        RefreshObjective();
    }

    public void ArenaArrived()
    {
        hasArrived = true;
        // 문 성공은 S03의 실제 정상 도착으로만 인정한다. HUD 복구 뒤 현재 단계에 전달한다.
        if (dialogueUI != null && dialogueUI.IsOpen) dialogueUI.CancelDialogue();
        RefreshObjective();
    }

    private void RefreshObjective()
    {
        if (objectiveText == null) return;
        if (hasArrived) { objectiveText.text = "경기장 도착 · 링으로 이동하세요."; return; }
        objectiveText.text = tutorial != null && tutorial.CurrentStep != null ? tutorial.CurrentStep.instruction : "집을 둘러보세요.";
        if (interaction != null && interaction.SelectedTarget != null && player.CanControlPlayer)
            objectiveText.text += "\n[F] " + interaction.SelectedTarget.name;
    }
}
