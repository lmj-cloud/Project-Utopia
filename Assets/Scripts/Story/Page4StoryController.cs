using System.Collections;
using UnityEngine;
using UnityEngine.Events;
using Unity.Cinemachine;
using TMPro;

public enum Page4Stage
{
    Loading, HospitalIntro, DoctorDialogue, Blackout, PlayerAwakening, OfficerGreeting,
    OfficerWalkingToArmory, ArmoryArrival, RiflePickupTutorial, OfficerWalkingToRange,
    RangeBriefing, FreePractice, S13Starting, S13Playing, DemoCompleted, Failed, CorridorWaiting, OfficerCutscene, TrainingReview, TimePassing
}

/// <summary>기존 플레이어·화면 효과·대화·튜토리얼을 Page4의 정상 완료 순서로 연결한다.</summary>
public class Page4StoryController : MonoBehaviour
{
    [SerializeField] private PlayerController player;
    [SerializeField] private MissionController missions;
    [SerializeField] private NPCDialogue trainingReview;
    [SerializeField] private Transform exitView;
    private bool reviewCompleted;
    [SerializeField] private Transform trainingOfficerResume;
    [SerializeField] private Transform trainingPlayerResume;
    private bool resumeTraining;
    private bool memoryStarted;
    private bool memoryCompleted;
    private bool finishingDemo;
    private Vector3 previousFreePosition;
    private float freeDistance;
    private const string MemoryHeard = "Page4WifeMemoryHeard";
    [SerializeField] private PlayerCameraController playerCamera;
    [SerializeField] private GameplayUI gameplayUI;
    [SerializeField] private ScreenEffectController effects;
    [SerializeField] private CanvasGroup blackOverlay;
    [SerializeField] private CinemachineCamera hospitalCamera;
    [SerializeField] private Transform wakeSpawn;
    [SerializeField] private TMP_Text subtitle;
    [SerializeField] private TMP_Text objective;
    [SerializeField, TextArea] private string[] doctorLines = { "환자분, 제 목소리 들리십니까?", "큰 사고를 당하셨습니다.", "의식이 아직 불안정합니다. 조금만 더 버텨주세요.", "환자분...?", "환자분! 환자분!!" };
    [SerializeField, Min(.2f)] private float doctorLineDuration = 2.5f;
    [SerializeField] private UnityEvent onHospitalCompleted = new UnityEvent();
    [Header("장교와 무기고")]
    [SerializeField] private Transform officer;
    [SerializeField] private Animator officerAnimator;
    [SerializeField] private NPCDialogue greeting;
    [SerializeField] private NPCDialogue armoryDialogue;
    [SerializeField] private NPCDialogue rangeDialogue;
    [SerializeField] private Transform[] armoryWaypoints;
    [SerializeField] private Transform[] rangeWaypoints;
    [SerializeField, Min(.1f)] private float officerWalkSpeed = 1.05f;
    [SerializeField, Min(1f)] private float officerTurnSpeed = 180f;
    [SerializeField, Min(2f)] private float followDistance = 6f;
    [SerializeField] private InteractableObject riflePickup;
    [SerializeField] private TutorialManager rifleTutorial;
    [SerializeField] private GameObject rangeGate;
    [SerializeField, TextArea] private string[] armoryWalkingLines = { "자세한 건 차차 알게 될 거다.", "일단 나를 따라오도록." };
    [SerializeField, TextArea] private string[] rangeWalkingLines = { "이제 사격장으로 안내하지." };
    public int OfficerDialogueCount { get; private set; }
    public int ArmoryArrivalCount { get; private set; }
    public int RangeArrivalCount { get; private set; }
    public bool RangeBriefingCompleted { get; private set; }
    private NPCDialogue activeConversation;
    private bool conversationCompleted;

    [Header("원본 S13 종료")]
    [SerializeField] private Page4S13Adapter ending;
    [SerializeField] private UnityEvent onDemoCompleted = new UnityEvent();
    public int DemoCompletionCount { get; private set; }
    public bool CanUseExit => stage == Page4Stage.FreePractice && RangeBriefingCompleted && memoryCompleted;
    public UnityEvent OnDemoCompleted { get { return onDemoCompleted; } }
    [SerializeField] private Page4Stage stage;
    [Header("공식 병원·훈련 대본")]
    [SerializeField] private OfficialDialoguePlayer officialDialogue;
    [SerializeField] private GameObject nurse;
    [SerializeField] private Animator nurseAnimator;
    [SerializeField] private NPCDialogue nurseDialogue;
    [SerializeField] private Transform[] nurseEntryWaypoints;
    [SerializeField] private Transform[] nurseExitWaypoints;
    [SerializeField] private Transform[] officerEntryWaypoints;
    [SerializeField] private Transform hospitalDoor;
    [SerializeField] private Transform armoryDoor;
    [SerializeField] private NPCDialogue equipmentDialogue;
    [SerializeField] private InteractableObject knifePickup;
    [SerializeField] private GameObject familyKeepsake;
    [SerializeField] private UnityEvent onNurseCalledOfficer = new UnityEvent();
    [SerializeField] private UnityEvent onWorldExplanationRequested = new UnityEvent();
    [SerializeField] private UnityEvent onRehabilitationTimePassed = new UnityEvent();
    public int NurseDialogueCount { get; private set; }
    public bool RangeTrainingEnabled { get; private set; }
    public bool CanStartRangeAim => gunRangeEntered && RangeTrainingEnabled;
    public Page4Stage Stage { get { return stage; } }
    public bool IntroStarted { get; private set; }
    public int HospitalCompletionCount { get; private set; }
    public float BlackAlpha { get { return blackOverlay.alpha; } }
    [Header("Page4 편집용 Timeline")]
    [SerializeField] private PageTimelineSequence hospitalIntroTimeline;
    [SerializeField] private PageTimelineSequence hospitalDoorTimeline;
    [SerializeField] private PageTimelineSequence nurseEntryTimeline;
    [SerializeField] private PageTimelineSequence nurseDialogueTimeline;
    [SerializeField] private PageTimelineSequence nurseExitTimeline;
    [SerializeField] private PageTimelineSequence officerEntryTimeline;
    [SerializeField] private PageTimelineSequence officerGreetingTimeline;
    [SerializeField] private PageTimelineSequence lossTimeline;
    [SerializeField] private PageTimelineSequence armoryWalkTimeline;
    [SerializeField] private PageTimelineSequence armoryDialogueTimeline;
    [SerializeField] private PageTimelineSequence equipmentTimeline;
    [SerializeField] private PageTimelineSequence rangeWalkTimeline;
    [SerializeField] private PageTimelineSequence gunRangeWalkTimeline;
    [SerializeField] private PageTimelineSequence rangeDialogueTimeline;
    [SerializeField] private PageTimelineSequence rehabilitationTimeline;
    [SerializeField] private PageTimelineSequence endingFadeTimeline;
    [Header("복도·장비 보관함 Timeline")]
    [SerializeField] private PageTimelineSequence officerLockerTimeline;
    [SerializeField] private Transform officerCutsceneStart;
    [SerializeField] private Transform officerCutsceneFinish;
    [SerializeField] private InteractableObject pistolPickup;
    private bool corridorEntered;
    private bool gunRangeEntered;
    private bool gunRangeEscortCompleted;
    private bool officerSignalCompleted;
    private bool officerSceneOwnsRestore;
    private Vector3 officerStartPosition;
    private Quaternion officerStartRotation;
    private Quaternion officerStartCamera;
    private bool hospitalHandoffStarted;
    private bool ownsEffects;
    private Renderer[] playerRenderers;
    private bool[] hiddenStates;

    private void Awake()
    {
        stage = Page4Stage.Loading;
        Block();
        blackOverlay.alpha = 1;
        hospitalCamera.Priority = 110;
        // 병원 1인칭 카메라 안쪽에 몸/장비 메시가 보이지 않도록 기존 표시 상태를 보관한다.
        HideRenderers();
        if (officialDialogue != null)
        {
            nurse.SetActive(true);
            officer.gameObject.SetActive(true);
            if (familyKeepsake != null) familyKeepsake.SetActive(false);
        }
    }
    private IEnumerator Start()
    {
        yield return null;
        player.GetComponent<PlayerStatus>().RestoreFullStatus();
        player.GetComponent<PlayerEquipment>().RestoreEquipment(PlayerEquipmentKind.BareHands);
        gameplayUI.AcquireHidden(this);
        bool playIntro = true;
        yield return UtopiaSaveSession.PreparePage(UtopiaCheckpoints.Page4Hospital, player, missions,
            RestoreExitCheckpoint, value => playIntro = value);
        if (!playIntro)
        {
            if (resumeTraining) yield return OrderedTraining();
            yield break;
        }
        if (Page3Page4Transition.Active != null)
        {
            if (!Page3Page4Transition.Active.NotifyReady(this)) Fail("Page3 인계 불일치");
        }
        else AcceptArrival();
    }
    private bool RestoreExitCheckpoint(UtopiaSaveData record)
    {
        if ((record.checkpoint != UtopiaCheckpoints.Page4Exit && record.checkpoint != UtopiaCheckpoints.Page4Training) ||
            exitView == null || ending == null || missions == null) return false;
        bool exercisesCompleted = missions.IsCompleted("P4_Firearms") && missions.IsCompleted("P4_Melee");
        reviewCompleted = missions.IsCompleted("P4_Review");
        resumeTraining = record.checkpoint == UtopiaCheckpoints.Page4Training || !exercisesCompleted || !reviewCompleted;
        if (resumeTraining && trainingOfficerResume == null) return false;

        // 구형 슬롯이 새 벽이나 바닥 밖을 가리키면 장교와 만나는 사격장 위치에서 계속한다.
        if (resumeTraining && !UtopiaSaveSession.IsSafeCheckpointPosition(player, player.transform.position) &&
            !UtopiaSaveSession.TryRestoreAtCheckpointAnchor(player, trainingPlayerResume))
            return false;

        RangeTrainingEnabled = false;
        corridorEntered = gunRangeEntered = gunRangeEscortCompleted = true;
        HospitalCompletionCount = ArmoryArrivalCount = RangeArrivalCount = 1;
        if (nurse != null) nurse.SetActive(false);
        if (officer != null)
        {
            officer.gameObject.SetActive(true);
            if (trainingOfficerResume != null)
                officer.SetPositionAndRotation(trainingOfficerResume.position, trainingOfficerResume.rotation);
        }
        if (trainingReview != null) trainingReview.enabled = false;
        rangeGate.SetActive(false);
        RefreshPickups();
        rifleTutorial.StopTutorial();
        hospitalCamera.Priority = 0;
        subtitle.text = "";
        subtitle.enabled = false;
        blackOverlay.alpha = 0;
        RestoreRenderers();
        if (resumeTraining)
        {
            stage = Page4Stage.RangeBriefing;
            Release();
            return true;
        }
        var exitSequence = ending.Sequence;
        var interaction = player.GetComponent<PlayerInteraction>();
        if (exitSequence == null || interaction == null) return false;
        if (!ending.IsExitInReach(interaction) ||
            !UtopiaSaveSession.IsSafeCheckpointPosition(player, player.transform.position))
        {
            // 구형 저장이 문에서 멀면 연출 범위와 실제 F 선택 범위를 모두 만족하는 문 앞에서 복원한다.
            Transform doorView = exitSequence.doorView;
            Transform exitAnchor = exitSequence.exitAnchor;
            if (doorView == null || exitAnchor == null) return false;
            Vector3 position = Vector3.Lerp(exitAnchor.position, doorView.position, .5f);
            position.y = exitAnchor.position.y;
            if (!UtopiaSaveSession.IsSafeCheckpointPosition(player, position)) return false;
            Quaternion rotation = Quaternion.Euler(0f, doorView.eulerAngles.y, 0f);
            player.GetComponent<PlayerMovement>().Teleport(position, rotation);
            playerCamera.SynchronizeDirection(rotation);
            if (!ending.IsExitInReach(interaction)) return false;
        }
        // 기존 출구 체크포인트는 이미 자유 이동을 완료한 상태로 복원한다.
        memoryCompleted = true;
        EnterFreePractice();
        return true;
    }
    public void AcceptArrival()
    {
        if (stage != Page4Stage.Loading) return;
        IntroStarted = true;
        StartCoroutine(HospitalIntro());
    }
    private IEnumerator HospitalIntro()
    {
        if (officialDialogue == null || doctorLineDuration <= 0 || officerWalkSpeed <= 0 || officerTurnSpeed <= 0 || followDistance < 2)
        { Fail("공식 대본/연출 설정 누락"); yield break; }
        yield return OfficialHospital();
    }

    private IEnumerator Speak(NPCDialogue conversation, Transform actor = null)
    {
        if (conversation == null) { Fail("장교 대화 참조 누락"); yield break; }
        if (actor == null) actor = officer;
        while (Vector3.Distance(player.transform.position, actor.position) > 4) yield return null;
        // 병실의 최종 시선은 Timeline 회전 키가 담당한다. 대화 시작 때 다시 꺾지 않는다.
        if (conversation != nurseDialogue && conversation != greeting)
        {
            Quaternion facing = Quaternion.LookRotation(Vector3.ProjectOnPlane(player.transform.position - actor.position, Vector3.up));
            if (actor.parent != null && actor.parent.name.EndsWith("Motion"))
                actor.parent.rotation = facing * Quaternion.Inverse(actor.localRotation);
            else actor.rotation = facing;
        }
        activeConversation = conversation;
        conversationCompleted = false;
        conversation.enabled = true;
        while (!conversation.CanStartDialogue) yield return null;
        conversation.StartDialogue();
        // 간호사 완료 이벤트가 다음 대화를 시작해도 이전 대화의 정리가 새 소유자를 지우지 않는다.
        while (activeConversation == conversation && conversation.IsDialogueInProgress && !conversationCompleted) yield return null;
        conversation.enabled = false;
        if (activeConversation == conversation)
        {
            activeConversation = null;
            if (!conversationCompleted) Fail("장교 또는 간호사 대화 취소");
        }
    }
    public void OfficerDialogueCompleted()
    {
        if (activeConversation == null || conversationCompleted) return;
        conversationCompleted = true;
        if (activeConversation == nurseDialogue)
        {
            NurseDialogueCount++;
            BeginHospitalHandoff();
        }
        else OfficerDialogueCount++;
    }
    private void BeginHospitalHandoff()
    {
        if (hospitalHandoffStarted) return;
        hospitalHandoffStarted = true;
        // 마지막 간호사 대화의 실제 완료 이벤트에서 두 재생을 함께 시작한다.
        StartCoroutine(nurseExitTimeline.Play());
        StartCoroutine(FinishNurseExit());
        if (stage == Page4Stage.Failed) return;
        onNurseCalledOfficer.Invoke();
        StartCoroutine(officerGreetingTimeline.Play());
    }
    private IEnumerator FinishNurseExit()
    {
        // 퇴장 완료는 간호사 숨김만 담당하고 장교 대화의 시작 조건으로 사용하지 않는다.
        while (nurseExitTimeline.IsRunning) yield return null;
        if (!nurseExitTimeline.Completed)
        {
            if (officerGreetingTimeline.IsRunning) officerGreetingTimeline.Cancel();
            if (lossTimeline.IsRunning) lossTimeline.Cancel();
            Fail("간호사 퇴장 Timeline 취소");
            yield break;
        }
        if (nurse.activeSelf) nurse.SetActive(false);
    }
    private IEnumerator OfficialHospital()
    {
        stage = Page4Stage.HospitalIntro;
        if (!effects.TryAcquire(this)) { Fail("병원 화면 효과 소유권 실패"); yield break; }
        ownsEffects = true;
        subtitle.text = "";
        subtitle.enabled = false;
        yield return hospitalIntroTimeline.Play();
        yield return hospitalDoorTimeline.Play();
        yield return nurseEntryTimeline.Play();
        if (!hospitalIntroTimeline.Completed || !hospitalDoorTimeline.Completed || !nurseEntryTimeline.Completed)
        { Fail("병원 입장 Timeline 취소"); yield break; }
        if (stage == Page4Stage.Failed) yield break;
        stage = Page4Stage.DoctorDialogue;
        yield return nurseDialogueTimeline.Play();
        if (!nurseDialogueTimeline.Completed || !hospitalHandoffStarted) { Fail("간호사 대화 인계 취소"); yield break; }
        // 퇴장은 독립 진행한다. 병실 다음 장면은 장교 대화 완료에만 맞춘다.
        while (officerGreetingTimeline.IsRunning && stage != Page4Stage.Failed) yield return null;
        if (stage == Page4Stage.Failed) yield break;
        if (!officerGreetingTimeline.Completed) { Fail("장교 대화 Timeline 취소"); yield break; }
        stage = Page4Stage.Blackout;
        yield return lossTimeline.Play();
        if (!officerGreetingTimeline.Completed || !lossTimeline.Completed) { Fail("병원 인계 Timeline 취소"); yield break; }
        effects.Release(this);
        ownsEffects = false;
        Release();
        HospitalCompletionCount++;
        onHospitalCompleted.Invoke();
        yield return OfficialArmoryAndRange();
    }
    public void TimelineNurseDialogue()
    {
        if (Application.isPlaying) nurseDialogueTimeline.WaitFor(Speak(nurseDialogue, nurse.transform));
    }
    public void TimelineOfficerGreeting()
    {
        if (Application.isPlaying) officerGreetingTimeline.WaitFor(Speak(greeting));
    }
    public void TimelineArmoryDialogue()
    {
        if (Application.isPlaying) armoryDialogueTimeline.WaitFor(Speak(armoryDialogue));
    }
    public void TimelineEquipmentDialogue()
    {
        if (Application.isPlaying) equipmentTimeline.WaitFor(Speak(equipmentDialogue));
    }
    public void TimelineRangeDialogue()
    {
        if (Application.isPlaying) rangeDialogueTimeline.WaitFor(Speak(rangeDialogue));
    }
    public void TimelineWorldExplanation()
    {
        if (!Application.isPlaying || stage != Page4Stage.Blackout) return;
        onWorldExplanationRequested.Invoke();
        // 완전 암전이 퇴장 도착보다 빠르면 가려진 상태에서 퇴장을 마무리한다.
        if (nurse.activeSelf && blackOverlay.alpha >= .999f)
        {
            nurseExitTimeline.StopVisuals();
            if (nurse.activeSelf) nurse.SetActive(false);
        }
    }
    public void TimelineHospitalWake()
    {
        if (!Application.isPlaying || stage != Page4Stage.Blackout) return;
        // 병렬 퇴장은 계속 재생한다. 완전 암전에서만 기다려 복도 재등장을 막는다.
        if (nurse.activeSelf) lossTimeline.WaitFor(WaitForNurseThenWake());
        else ApplyHospitalWake();
    }
    private IEnumerator WaitForNurseHidden()
    {
        while (nurse.activeSelf && stage == Page4Stage.Blackout) yield return null;
    }
    private IEnumerator WaitForNurseThenWake()
    {
        yield return WaitForNurseHidden();
        if (stage == Page4Stage.Blackout) ApplyHospitalWake();
    }
    private void ApplyHospitalWake()
    {
        player.GetComponent<PlayerMovement>().Teleport(wakeSpawn.position, wakeSpawn.rotation);
        playerCamera.SynchronizeDirection(wakeSpawn.rotation);
        hospitalCamera.Priority = 0;
        RestoreRenderers();
        stage = Page4Stage.PlayerAwakening;
    }
    public void TimelineRehabilitation()
    {
        if (!Application.isPlaying || stage != Page4Stage.TimePassing || BlackAlpha < .99f) return;
        player.GetComponent<PlayerMovement>().Teleport(exitView.position, exitView.rotation);
        playerCamera.SynchronizeDirection(exitView.rotation);
        onRehabilitationTimePassed.Invoke();
    }

    private IEnumerator OfficialArmoryAndRange()
    {
        // 병실 11번 장면의 정상 완료 뒤에만 실제 복도 도착을 기다린다.
        stage = Page4Stage.CorridorWaiting;
        objective.text = "";
        rifleTutorial.StopTutorial();
        gameplayUI.AcquireHidden(this);
        CorridorArrived();
        while (!corridorEntered) yield return null;
        officerSignalCompleted = false;
        Block();
        gameplayUI.AcquireHidden(this);
        stage = Page4Stage.OfficerCutscene;
        objective.text = "";
        // 진입 위치를 즉시 이동시키지 않는다. 경로 Track의 Ease In이 현재 자세에서 시작점을 연결한다.
        yield return officerLockerTimeline.Play();
        if (!officerLockerTimeline.Completed || !officerSignalCompleted) { Fail("장교 보관함 Timeline 취소"); yield break; }
        player.GetComponent<PlayerMovement>().Teleport(officerCutsceneFinish.position, officerCutsceneFinish.rotation);
        playerCamera.SynchronizeDirection(officerCutsceneFinish.rotation);
        officerSceneOwnsRestore = false;
        OfficerDialogueCount += 2;
        ArmoryArrivalCount++;
        Release();
        stage = Page4Stage.RiflePickupTutorial;
        missions.BeginMission("P4_Equipment");
        RefreshPickups();
        while (!missions.IsCompleted("P4_Equipment")) yield return null;
        rangeGate.SetActive(false);
        missions.BeginMission("P4_Follow");
        stage = Page4Stage.OfficerWalkingToRange;
        yield return rangeWalkTimeline.Play();
        if (!rangeWalkTimeline.Completed) { Fail("훈련장 입구 이동 취소"); yield break; }
        while (Vector3.Distance(player.transform.position, officer.position) > 4f) yield return null;
        missions.ReportSingle("P4_Follow");
        // 훈련장 입구의 두 줄을 끝낸 뒤 사격장까지 기존 안내 경로를 이어 간다.
        yield return Speak(rangeDialogue);
        if (stage == Page4Stage.Failed) yield break;
        yield return gunRangeWalkTimeline.Play();
        if (!gunRangeWalkTimeline.Completed) { Fail("사격장 이동 취소"); yield break; }
        gunRangeEscortCompleted = true;
        while (Vector3.Distance(player.transform.position, officer.position) > 4f) yield return null;
        gunRangeEntered = true;
        RangeArrivalCount++;
        UtopiaSaveSession.Commit(UtopiaCheckpoints.Page4Training, player, missions, 0);
        yield return OrderedTraining();
    }

    private IEnumerator OrderedTraining()
    {
        stage = Page4Stage.RangeBriefing;
        if (!missions.IsCompleted("P4_Firearms"))
        {
            yield return rangeDialogueTimeline.Play();
            if (!rangeDialogueTimeline.Completed || !officialDialogue.LastCompleted)
            { Fail("사격 안내 대화 취소"); yield break; }
            yield return RunTrainingMission("P4_Firearms", 1);
            yield return officialDialogue.Play(14, true, 1, 1, this, DialogueProgressMode.Auto);
            if (!officialDialogue.LastCompleted) { Fail("사격 완료 대화 취소"); yield break; }
            SaveTrainingProgress();
        }
        if (!missions.IsCompleted("P4_Melee"))
        {
            yield return officialDialogue.Play(14, true, 2, 1, this, DialogueProgressMode.Auto);
            if (!officialDialogue.LastCompleted) { Fail("근접 안내 대화 취소"); yield break; }
            yield return RunTrainingMission("P4_Melee", 3);
            yield return officialDialogue.Play(14, true, 3, 1, this, DialogueProgressMode.Auto);
            if (!officialDialogue.LastCompleted) { Fail("근접 완료 대화 취소"); yield break; }
            SaveTrainingProgress();
        }
        if (!missions.IsCompleted("P4_Review"))
        {
            stage = Page4Stage.TrainingReview;
            missions.BeginMission("P4_Review");
            reviewCompleted = false;
            trainingReview.enabled = true;
            while (!reviewCompleted) yield return null;
            trainingReview.enabled = false;
            SaveTrainingProgress();
        }
        yield return TrainingTimePassage();
    }

    private IEnumerator RunTrainingMission(string mission, int firstTutorialStep)
    {
        RangeTrainingEnabled = true;
        missions.BeginMission(mission);
        rifleTutorial.BeginTutorialRange(firstTutorialStep, firstTutorialStep + 1);
        while (!missions.IsCompleted(mission)) yield return null;
        // 표적을 모두 처치하면 기존 후속 대화를 준비한다. 이미 확정된 닫힘만 끝까지 표시한다.
        while (rifleTutorial.DisplayState == TutorialManager.TutorialDisplayState.Hiding) yield return null;
        rifleTutorial.StopTutorial();
        RangeTrainingEnabled = false;
    }

    private void SaveTrainingProgress()
    {
        UtopiaSaveSession.Commit(UtopiaCheckpoints.Page4Training, player, missions, 0, refresh: true);
    }

    public void TrainingReviewCompleted()
    {
        if (stage != Page4Stage.TrainingReview || reviewCompleted) return;
        reviewCompleted = true;
        missions.ReportSingle("P4_Review");
    }

    private IEnumerator TrainingTimePassage()
    {
        stage = Page4Stage.TimePassing;
        Block();
        if (!effects.TryAcquire(this)) { Fail("시간 경과 화면 효과 소유권 실패"); yield break; }
        ownsEffects = true;
        // 기존 재활 Timeline의 0.5초 암전 Signal에서만 출입문 시점으로 이동한다.
        yield return rehabilitationTimeline.Play();
        if (!rehabilitationTimeline.Completed) { Fail("시간 경과 Timeline 취소"); yield break; }
        subtitle.enabled = true;
        subtitle.text = "";
        const string caption = "몇 달 뒤...";
        for (int i = 1; i <= caption.Length; i++)
        {
            subtitle.text = caption.Substring(0, i);
            yield return new WaitForSeconds(.12f);
        }
        yield return new WaitForSeconds(.8f);
        yield return effects.Fade(Color.black, 1f);
        subtitle.text = "";
        yield return effects.Fade(Color.black, 0f);
        effects.Release(this);
        ownsEffects = false;
        memoryCompleted = player.CheckpointStory != null && player.CheckpointStory.HasFlag(MemoryHeard);
        EnterFreePractice();
    }

    private void EnterFreePractice()
    {
        RangeBriefingCompleted = true;
        stage = Page4Stage.FreePractice;
        previousFreePosition = player.transform.position;
        freeDistance = 0f;
        Release();
        if (memoryCompleted) OpenExitObjective(false);
    }

    private void ObserveFreeWalking()
    {
        Vector3 position = player.transform.position;
        if (player.CanControlPlayer)
            freeDistance += Vector3.ProjectOnPlane(position - previousFreePosition, Vector3.up).magnitude;
        previousFreePosition = position;
        if (freeDistance < .35f || officialDialogue.IsBusy) return;
        memoryStarted = true;
        StartCoroutine(PlayWifeMemory());
    }

    private IEnumerator PlayWifeMemory()
    {
        bool accepted = false;
        yield return officialDialogue.Play(15, false, 0, 1, this, DialogueProgressMode.Auto,
            onCompleted: () => accepted = true);
        memoryStarted = false;
        if (!accepted || stage != Page4Stage.FreePractice) yield break;
        memoryCompleted = true;
        if (player.CheckpointStory != null) player.CheckpointStory.SetFlag(MemoryHeard);
        OpenExitObjective(true);
    }

    private void OpenExitObjective(bool refreshCheckpoint)
    {
        // 기억을 듣고 문을 사용할 수 있는 같은 시점에 미션 UI도 갱신한다.
        if (ending != null) ending.RefreshExitAvailability();
        missions.BeginMission("P4_Exit");
        UtopiaSaveSession.Commit(UtopiaCheckpoints.Page4Exit, player, missions, 0, refresh: refreshCheckpoint);
    }
    public void GunRangeArrived()
    {
        if (stage == Page4Stage.OfficerWalkingToRange && gunRangeEscortCompleted)
            gunRangeEntered = true;
    }

    public void CorridorArrived()
    {
        if (corridorEntered || stage != Page4Stage.CorridorWaiting ||
            HospitalCompletionCount != 1 || !player.CanControlPlayer) return;
        officerStartPosition = player.transform.position;
        officerStartRotation = player.transform.rotation;
        officerStartCamera = playerCamera.ThirdPersonTarget.rotation;
        officerSceneOwnsRestore = true;
        // 잠금 뒤에는 Animator 파라미터 갱신도 차단된다. 이동 중 남은 Walk 값을 먼저 정리한다.
        PlayerAnimatorController animator = player.GetComponent<PlayerAnimatorController>();
        animator.CurrentSpeed = 0f;
        animator.MoveHorizontal = 0f;
        animator.MoveVertical = 0f;
        player.AcquireControlLock(this);
        player.AcquireMovementSimulationLock(this);
        corridorEntered = true;
    }
    public void TimelineOfficerLock()
    {
        if (Application.isPlaying && stage == Page4Stage.OfficerCutscene) Block();
    }
    public void TimelineWaitForCorridorDialogue()
    {
        if (Application.isPlaying && stage == Page4Stage.OfficerCutscene)
            officerLockerTimeline.WaitFor(WaitForCorridorDialogue());
    }
    private IEnumerator WaitForCorridorDialogue()
    {
        // 마지막 복도 발화가 끝나야 선반 방향으로 이동을 재개한다.
        while (officialDialogue.IsBusy || officerLockerTimeline.IsDialoguePresentationBusy) yield return null;
    }
    public void TimelineOfficerFinished()
    {
        if (Application.isPlaying && stage == Page4Stage.OfficerCutscene && officerLockerTimeline.IsRunning)
            officerSignalCompleted = true;
    }
    private void Update()
    {
        if (stage == Page4Stage.RiflePickupTutorial || stage == Page4Stage.OfficerWalkingToRange ||
            stage == Page4Stage.RangeBriefing || stage == Page4Stage.FreePractice) RefreshPickups();
        if (stage == Page4Stage.FreePractice && !memoryCompleted && !memoryStarted) ObserveFreeWalking();
    }
    private void RefreshPickups()
    {
        PlayerEquipment equipment = player.GetComponent<PlayerEquipment>();
        RefreshPickup(riflePickup, equipment.HasOwnership(PlayerEquipmentKind.AssaultRifle));
        RefreshPickup(pistolPickup, equipment.HasOwnership(PlayerEquipmentKind.Pistol));
        RefreshPickup(knifePickup, equipment.HasOwnership(PlayerEquipmentKind.Dagger));
    }
    private void RefreshPickup(InteractableObject pickup, bool owned)
    {
        if (pickup == null) return;
        pickup.enabled = !owned;
        if (owned && pickup.gameObject.activeSelf) pickup.gameObject.SetActive(false);
    }
    private void RestoreOfficerPlayer()
    {
        if (!officerSceneOwnsRestore || player == null) return;
        officerSceneOwnsRestore = false;
        player.GetComponent<PlayerMovement>().Teleport(officerStartPosition, officerStartRotation);
        if (playerCamera != null) playerCamera.SynchronizeDirection(officerStartCamera);
    }

    private void Block()
    {
        player.AcquireControlLock(this);
        player.AcquireMovementSimulationLock(this);
        playerCamera.AcquireTargetControl(this);
    }
    public bool TryBeginS13()
    {
        if (!CanUseExit || DemoCompletionCount != 0) return false;
        // 기존 TutorialUI가 실제 F 상호작용 성공을 받은 뒤 마지막 목표를 완료한다.
        if (rifleTutorial.CurrentStep != null && rifleTutorial.CurrentStep.action == DemoAction.DoorOpened)
        {
            if (rifleTutorial.DisplayState != TutorialManager.TutorialDisplayState.Active) return false;
            rifleTutorial.Report(DemoAction.DoorOpened, this);
            if (rifleTutorial.DisplayState != TutorialManager.TutorialDisplayState.Hiding) return false;
        }
        stage = Page4Stage.S13Starting;
        WeaponAssaultRifle weapon = player.GetComponent<PlayerEquipment>().CurrentWeapon;
        if (weapon != null) weapon.CancelWeaponActions();
        player.GetComponent<PlayerMeleeCombat>().CancelActions();
        player.GetComponent<PlayerCombatActions>().CancelAction();
        Block();
        objective.enabled = false;
        subtitle.text = "";
        return true;
    }
    public IEnumerator WaitForExitTutorial()
    {
        // Hide가 시작된 프레임에 패널을 끄면 기존 UI의 완료 검사가 실패한다.
        while (rifleTutorial.DisplayState == TutorialManager.TutorialDisplayState.Hiding) yield return null;
        if (!RangeBriefingCompleted) { Fail("훈련 완료 조건 누락"); yield break; }
        gameplayUI.AcquireHidden(this);
    }
    public void S13Started()
    {
        if (stage == Page4Stage.S13Starting) { HideRenderers(); stage = Page4Stage.S13Playing; }
    }
    public void S13Ready()
    {
        if (stage != Page4Stage.S13Playing || DemoCompletionCount != 0 || finishingDemo) return;
        finishingDemo = true;
        StartCoroutine(CompleteDemo());
    }
    private IEnumerator CompleteDemo()
    {
        if (!effects.TryAcquire(this)) { Fail("종료 화면 효과 소유권 실패"); yield break; }
        ownsEffects = true;
        // 원본 S13이 유지한 백색 화면 위로 검은 화면을 덮은 뒤에만 백색 소유권을 해제한다.
        yield return endingFadeTimeline.Play();
        if (!endingFadeTimeline.Completed) { Fail("종료 Fade Timeline 취소"); yield break; }
        ending.ReleaseWhite();
        effects.Release(this);
        ownsEffects = false;
        yield return officialDialogue.Play(16, true, 3, 1, this, DialogueProgressMode.Manual);
        if (!officialDialogue.LastCompleted) { Fail("출구 마지막 대화 취소"); yield break; }
        missions.ReportSingle("P4_Exit");
        stage = Page4Stage.DemoCompleted;
        DemoCompletionCount++;
        gameplayUI.ShowDemoEnd();
        UtopiaSaveSession.MarkCompleted();
        onDemoCompleted.Invoke();
    }
    public void S13Cancelled()
    {
        if (!isActiveAndEnabled || finishingDemo ||
            (stage != Page4Stage.S13Starting && stage != Page4Stage.S13Playing)) return;
        // 취소 시 진행 플래그를 찍기 전 상태로 돌아가므로 같은 출입구에서 재시도할 수 있다.
        stage = Page4Stage.FreePractice;
        if (objective != null) objective.enabled = true;
        RestoreRenderers();
        Release();
    }
    private void Release()
    {
        if (player != null) { player.ReleaseMovementSimulationLock(this); player.ReleaseControlLock(this); }
        if (playerCamera != null) playerCamera.ReleaseTargetControl(this, false);
        if (gameplayUI != null) gameplayUI.ReleaseHidden(this);
    }
    private void Fail(string message)
    {
        stage = Page4Stage.Failed;
        if (officerLockerTimeline != null && officerLockerTimeline.IsRunning) officerLockerTimeline.Cancel();
        RestoreOfficerPlayer();
        RestoreRenderers();
        Release();
        Debug.LogError("[Page4] " + message, this);
    }
    private void RestoreRenderers()
    {
        if (playerRenderers == null) return;
        for (int i = 0; i < playerRenderers.Length; i++)
            if (playerRenderers[i] != null) playerRenderers[i].forceRenderingOff = hiddenStates[i];
        playerRenderers = null;
    }
    private void HideRenderers()
    {
        if (playerRenderers != null) return;
        playerRenderers = player.GetComponentsInChildren<Renderer>(true);
        hiddenStates = new bool[playerRenderers.Length];
        for (int i = 0; i < playerRenderers.Length; i++)
        {
            hiddenStates[i] = playerRenderers[i].forceRenderingOff;
            playerRenderers[i].forceRenderingOff = true;
        }
    }
    private void OnDisable()
    {
        if (officialDialogue != null) officialDialogue.CancelOwned(this);
        StopAllCoroutines();
        foreach (PageTimelineSequence timeline in new[] { officerLockerTimeline, hospitalIntroTimeline, hospitalDoorTimeline, nurseEntryTimeline, nurseDialogueTimeline, nurseExitTimeline, officerEntryTimeline, officerGreetingTimeline, lossTimeline, armoryWalkTimeline, armoryDialogueTimeline, equipmentTimeline, rangeWalkTimeline, gunRangeWalkTimeline, rangeDialogueTimeline, rehabilitationTimeline, endingFadeTimeline })
            if (timeline != null) timeline.Cancel();
        RestoreOfficerPlayer();
        if (activeConversation != null) activeConversation.enabled = false;
        if (ownsEffects && effects != null) effects.Release(this);
        if (hospitalCamera != null) hospitalCamera.Priority = 0;
        RestoreRenderers();
        Release();
    }
}
