using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>기존 튜토리얼에 실제 수행 결과만 전달한다. 이동·시점·F 입력 실행은 PlayerController에 그대로 둔다.</summary>
[DefaultExecutionOrder(200)]
public class Page1TutorialBridge : MonoBehaviour
{
    [SerializeField] private MissionController missions;
    [SerializeField] private NPCDialogue[] familyMembers = new NPCDialogue[0];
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
    private const string InteractionLearnedFlag = "Page1InteractionLearned";
    private static readonly (Key key, Vector2 direction)[] WalkKeys =
    {
        (Key.W, Vector2.up), (Key.A, Vector2.left), (Key.S, Vector2.down), (Key.D, Vector2.right)
    };
    private bool started;
    private bool photoInspected;
    private bool wifeTalked;
    private bool hasArrived;
    private bool livingRoomArrived;
    private bool hasLearnedInteraction;
    private bool doorCheckpointAttempted;
    [SerializeField] private Transform livingRoomTarget;
    internal MissionController CheckpointMissions => missions;

    private void Awake()
    {
        RefreshFamilyDialogue();
    }

    private void OnEnable()
    {
        if (interaction != null) interaction.InteractionAccepted += InteractionAccepted;
        if (tutorial != null) tutorial.Changed += UpdateTutorialGate;
    }

    private void OnDisable()
    {
        if (interaction != null) interaction.InteractionAccepted -= InteractionAccepted;
        if (tutorial != null) tutorial.Changed -= UpdateTutorialGate;
    }

    private void RefreshFamilyDialogue()
    {
        if (missions == null) return;
        // 아들 쪽의 기존 트리거가 자녀 공동 대화를 열고 두 화자의 대사를 모두 진행한다.
        for (int i = 0; i < familyMembers.Length; i++)
        {
            NPCDialogue member = familyMembers[i];
            if (member == null) continue;
            string group = i == 0 ? MissionController.WifeObjective : MissionController.ChildrenObjective;
            member.enabled = livingRoomArrived && i < 2 && !missions.HasCompletedFamilyGroup(group);
        }
    }

    public void LivingRoomArrived()
    {
        if (!started || livingRoomArrived || !player.CanControlPlayer) return;
        livingRoomArrived = true;
        if (missions != null) missions.ReachedLivingRoom();
        RefreshFamilyDialogue();
        UpdateTutorialGate();
    }
    public void SonDialogueCompleted() { if (story != null) story.SetFlag("Page1SonDialogueCompleted"); }
    public void DaughterDialogueCompleted() { if (story != null) story.SetFlag("Page1DaughterDialogueCompleted"); }
    public bool HasPhoto { get { return photoInspected; } }
    public bool HasWifeDialogue { get { return wifeTalked; } }
    public bool HasCompletedFamilyTutorial => started && livingRoomArrived && missions != null &&
        missions.IsCompleted(MissionController.FamilyMissionId);

    public void BeginAfterWake()
    {
        if (started || tutorial == null || !isActiveAndEnabled) return;
        started = true;
        livingRoomArrived = missions != null && missions.IsCompleted("P1_LivingRoom");
        photoInspected = story != null && story.HasFlag("Page1FamilyPhotoInspected");
        wifeTalked = missions != null && missions.HasCompletedFamilyGroup(MissionController.WifeObjective);
        // 구버전에서도 사진 조사나 가족 대화 기록은 이미 유효한 상호작용을 수행했다는 근거다.
        hasLearnedInteraction = photoInspected || wifeTalked ||
            (missions != null && missions.HasCompletedFamilyGroup(MissionController.ChildrenObjective)) ||
            (story != null && (story.HasFlag(InteractionLearnedFlag) || story.HasFlag("Page1WifeDialogueCompleted")));
        tutorial.BeginTutorial();
        if (missions != null)
        {
            if (!livingRoomArrived) missions.BeginMission("P1_LivingRoom");
            else if (!missions.IsCompleted(MissionController.FamilyMissionId)) missions.BeginMission(MissionController.FamilyMissionId);
        }
        RefreshFamilyDialogue();
        RefreshObjective();
    }

    internal bool RestoreHomeCheckpoint(string checkpoint)
    {
        if (checkpoint == UtopiaCheckpoints.Page1Awake)
        {
            BeginAfterWake();
            return started;
        }
        if (checkpoint != UtopiaCheckpoints.Page1Door || missions == null ||
            !missions.IsCompleted("P1_LivingRoom") || !missions.IsCompleted(MissionController.FamilyMissionId)) return false;
        started = livingRoomArrived = wifeTalked = hasLearnedInteraction = true;
        photoInspected = story != null && story.HasFlag("Page1FamilyPhotoInspected");
        doorCheckpointAttempted = true;
        missions.BeginMission("P1_Exit");
        RefreshFamilyDialogue();
        RefreshObjective();
        return HasCompletedFamilyTutorial;
    }

    private void LateUpdate()
    {
        if (!started || player == null || tutorial == null) return;
        RefreshFamilyDialogue();
        if (!doorCheckpointAttempted && player.CanControlPlayer && HasCompletedFamilyTutorial &&
            UtopiaSaveSession.Instance != null)
        {
            doorCheckpointAttempted = true;
            UtopiaSaveSession.Commit(UtopiaCheckpoints.Page1Door, player, missions, tutorial.StepNumber);
        }
        if (hasLearnedInteraction) CompleteInteractionStep();
        if (tutorial.DisplayState == TutorialManager.TutorialDisplayState.WaitingForShow && player.CanControlPlayer)
            tutorial.RequestShowCurrentTutorial();
        if (player.CanControlPlayer) ObserveWalk();
        RefreshObjective();
    }

    private void ObserveWalk()
    {
        TutorialManager.Step step = tutorial.CurrentStep;
        Keyboard keyboard = Keyboard.current;
        if (step == null || step.keys != TutorialKeyLayout.WASD || keyboard == null ||
            movement == null || playerCamera == null || !movement.IsGrounded) return;
        Vector3 velocity = movement.HorizontalVelocity;
        for (int i = 0; i < WalkKeys.Length; i++)
        {
            if (keyboard[WalkKeys[i].key].isPressed &&
                Vector3.Dot(velocity, playerCamera.GetMoveDirection(WalkKeys[i].direction)) > 0.15f)
                tutorial.RecordMovementKey(i);
        }
    }

    private bool IsInteractionStep => tutorial != null && tutorial.CurrentStep != null &&
        tutorial.CurrentStep.action == DemoAction.InteractAccepted && tutorial.CurrentStep.target == this;

    private void UpdateTutorialGate()
    {
        if (tutorial != null) tutorial.SetPresentationBlocked(IsInteractionStep && (!livingRoomArrived || hasLearnedInteraction));
    }

    private void InteractionAccepted()
    {
        if (!started || hasLearnedInteraction) return;
        hasLearnedInteraction = true;
        if (story != null) story.SetFlag(InteractionLearnedFlag);
        UpdateTutorialGate();
        CompleteInteractionStep();
    }

    private void CompleteInteractionStep()
    {
        if (!IsInteractionStep) return;
        if (tutorial.DisplayState == TutorialManager.TutorialDisplayState.WaitingForShow)
            tutorial.SkipUnshownStep(DemoAction.InteractAccepted, this);
        else tutorial.Report(DemoAction.InteractAccepted, this);
    }

    public void DoorInteractionSucceeded(InteractableObject door)
    {
        if (door != null && door.IsExternalInteractionPending && HasCompletedFamilyTutorial) InteractionAccepted();
    }

    public void TutorialCompleted()
    {
        RefreshObjective();
    }

    public void FamilyPhotoCompleted()
    {
        photoInspected = true;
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
        if (tutorial != null && tutorial.IsRunning) tutorial.StopTutorial();
        if (dialogueUI != null && dialogueUI.IsOpen) dialogueUI.CancelDialogue();
        RefreshObjective();
    }

    private void RefreshObjective()
    {
        if (objectiveText == null) return;
        if (hasArrived) { objectiveText.text = "경기장 도착 · 링으로 이동하세요."; return; }
        objectiveText.text = tutorial != null && tutorial.IsPresenting && tutorial.CurrentStep != null ?
            tutorial.CurrentStep.instruction : "집을 둘러보세요.";
        if (interaction != null && interaction.SelectedTarget != null && player.CanControlPlayer)
            objectiveText.text += "\n[F] " + interaction.SelectedTarget.name;
    }
}
