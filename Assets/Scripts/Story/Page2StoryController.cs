using System.Collections;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.AI;
using Unity.Cinemachine;

public enum Page2Stage { Arrival, Intro, Combat, TraumaSequence, GlitchStunned, PlayerDefeated, FadeToBlack, Completed, Failed }

/// <summary>기존 MMA와 S06의 성공 이벤트를 Page2 스토리 패배 흐름으로 연결한다. 피해는 기존 AI 타격만 적용한다.</summary>
public class Page2StoryController : MonoBehaviour
{
    [SerializeField] private MissionController missions;
    [SerializeField] private PlayerController player;
    [SerializeField] private PlayerStatus status;
    [SerializeField] private PlayerMeleeCombat melee;
    [SerializeField] private PlayerCombatActions combatActions;
    [SerializeField] private PlayerAnimatorController playerAnimator;
    [SerializeField] private PlayerCameraController playerCamera;
    [SerializeField] private GameplayUI gameplayUI;
    [SerializeField] private MMATestSceneStarter combatStarter;
    [SerializeField] private SparringOpponent opponent;
    [SerializeField] private EnemyHealth opponentHealth;
    [SerializeField] private NavMeshAgent opponentAgent;
    [SerializeField] private CutsceneController intro;
    [SerializeField] private CinemachineCamera storyCamera;
    [SerializeField] private Page2S06Adapter trauma;
    [SerializeField] private Page2GlitchUI glitch;
    [SerializeField] private Page2TraumaPerspective traumaPerspective;
    [SerializeField] private ScreenEffectController screenEffects;
    [SerializeField] private CanvasGroup blackOverlay;
    [SerializeField] private StoryProgress story;
    [SerializeField] private TMPro.TMP_Text statusText;
    [SerializeField] private TMPro.TMP_Text healthText;
    [SerializeField] private UnityEngine.UI.Image playerHealthFill;
    [SerializeField] private UnityEngine.UI.Image kevinHealthFill;
    [SerializeField] private RectTransform kevinHealthBar;
    [SerializeField] private Transform kevinHealthAnchor;
    [SerializeField] private Camera healthCamera;
    [Header("기존 쓰러짐 모션 / 내일 교체 가능")]
    [SerializeField] private AnimationClip defeatClip;
    [SerializeField, Min(.01f)] private float defeatPlaybackSpeed = 1f;
    [SerializeField, Range(.08f, .15f)] private float defeatPoseBlendSeconds = .12f;
    private DefeatPoseBone[] defeatPose;
    private float defeatPoseElapsed;
    private double previousDefeatTime;

    private readonly struct DefeatPoseBone
    {
        private readonly Transform bone;
        private readonly Vector3 position;
        private readonly Quaternion rotation;

        public DefeatPoseBone(Transform bone)
        {
            this.bone = bone;
            position = bone.localPosition;
            rotation = bone.localRotation;
        }

        public void BlendToTimeline(float weight)
        {
            if (bone == null) return;
            bone.SetLocalPositionAndRotation(
                Vector3.Lerp(position, bone.localPosition, weight),
                Quaternion.Slerp(rotation, bone.localRotation, weight));
        }
    }
    [SerializeField, Min(1f)] private float readinessTimeout = 10f;
    [SerializeField] private UnityEvent onPage2DefeatStarted = new UnityEvent();
    [SerializeField] private UnityEvent onDefeatAnimationRequested = new UnityEvent();
    [SerializeField] private UnityEvent onPage2FadeCompleted = new UnityEvent();
    [SerializeField] private UnityEvent onPage2Completed = new UnityEvent();
    [SerializeField] private Page2Stage stage = Page2Stage.Arrival;
    [SerializeField] private OfficialDialoguePlayer officialDialogue;
    [SerializeField] private TutorialManager combatTutorial;
    [SerializeField] private Animator opponentStoryAnimator;
    [SerializeField] private AudioSource boutStartBell;
    private readonly StoryNod introNod = new StoryNod();
    private bool opponentReleasedAfterWarning;
    public Page2Stage Stage { get { return stage; } }
    public UnityEvent OnPage2DefeatStarted { get { return onPage2DefeatStarted; } }
    public UnityEvent OnPage2FadeCompleted { get { return onPage2FadeCompleted; } }
    public UnityEvent OnPage2Completed { get { return onPage2Completed; } }
    public UnityEvent OnDefeatAnimationRequested { get { return onDefeatAnimationRequested; } }
    public int TraumaCount { get; private set; }
    public int DefeatCount { get; private set; }
    public int CompletionCount { get; private set; }
    public int DefeatStartedFrame { get; private set; } = -1;
    public int FadeStartedFrame { get; private set; } = -1;
    public bool DefeatAnimationStarted { get; private set; }
    public int DefeatAnimationStartedFrame { get; private set; } = -1;
    public int DefeatAnimationCompletedFrame { get; private set; } = -1;
    public float BlackAlpha { get { return blackOverlay != null ? blackOverlay.alpha : 0; } }
    private const int TraumaPauseRequest = 1;
    private bool ownsEffects;
    private bool arrivalNotified;
    [SerializeField] private Page2ArenaEntrance arenaEntrance;
    private Coroutine defeatRoutine;
    [Header("Page2 편집용 Timeline")]
    [SerializeField] private PageTimelineSequence arrivalTimeline;
    [SerializeField] private PageTimelineSequence introTimeline;
    [SerializeField] private PageTimelineSequence glitchTimeline;
    [SerializeField] private PageTimelineSequence defeatTimeline;
    [SerializeField] private Page2AwardMemory awardMemory;

    private void Awake()
    {
        stage = Page2Stage.Arrival;
        BlockGameplay();
    }

    private void OnEnable()
    {
        if (status != null) status.Died += PlayerDied;
        if (glitchTimeline != null) glitchTimeline.DialogueCueFinished += GlitchWarningFinished;
        if (opponentHealth != null) opponentHealth.Damaged += KevinThresholdReached;
        if (intro != null) { intro.Completed += IntroCompleted; intro.Cancelled += IntroCancelled; }
        if (trauma != null) { trauma.Completed += TraumaCompleted; trauma.Cancelled += TraumaCancelled; }
    }

    private IEnumerator Start()
    {
        // Player/Animator/NavMesh 및 기존 Starter의 초기화를 먼저 끝낸다.
        yield return null;
        BlockGameplay();
        float deadline = Time.realtimeSinceStartup + readinessTimeout;
        while (!ReferencesReady() && Time.realtimeSinceStartup < deadline) yield return null;
        if (!ReferencesReady()) { Fail("Player/Camera/NavMesh/S06 준비가 확인되지 않았습니다."); yield break; }
        if (UtopiaSaveSession.IsRestoringCheckpoint(player, UtopiaCheckpoints.Page2Bout))
        {
            // 공통 로딩이 입력을 차단하는 동안 인벤토리 닫힘 프레임까지 끝내야 기존 MMA 진입 검사를 통과한다.
            ReleaseGameplayLocks();
            while (!player.CanControlPlayer && Time.realtimeSinceStartup < deadline) yield return null;
        }
        bool playIntro = true;
        yield return UtopiaSaveSession.PreparePage(UtopiaCheckpoints.Page2Arrival, player, missions,
            RestoreCheckpoint, value => playIntro = value);
        if (!playIntro) yield break;
        if (Page1RingTransition.Active != null)
        {
            blackOverlay.alpha = 0;
            if (!Page1RingTransition.Active.NotifyPage2Ready(this)) Fail("Page1의 씬 인계 요청이 일치하지 않습니다.");
            yield break;
        }
        // Page2를 직접 실행할 때도 도착 화면을 검정에서 공개한다.
        if (!screenEffects.TryAcquire(this)) { Fail("도착 Fade 소유권을 얻지 못했습니다."); yield break; }
        ownsEffects = true;
        yield return arrivalTimeline.Play();
        if (!arrivalTimeline.Completed) { Fail("도착 Timeline 취소"); yield break; }
        screenEffects.Release(this);
        ownsEffects = false;
        ArrivalRevealed();
    }

    private bool ReferencesReady()
    {
        return player != null && player.IsAlive && status != null && melee != null && combatActions != null &&
            playerAnimator != null && playerAnimator.CombatAnimator != null && playerAnimator.CombatAnimator.isInitialized &&
            playerCamera != null && combatStarter != null && opponent != null && opponentHealth != null &&
            opponentAgent != null && opponentAgent.enabled &&
            (!opponent.gameObject.activeInHierarchy || opponentAgent.isOnNavMesh) && trauma != null && trauma.IsReady &&
            arrivalTimeline != null && introTimeline != null && glitchTimeline != null && defeatTimeline != null &&
            intro != null && intro.CanPlay() && screenEffects != null && screenEffects.IsReady && blackOverlay != null;
    }

    internal void SaveFamilyCheckpoint()
    {
        UtopiaSaveSession.Commit(UtopiaCheckpoints.Page2Family, player, missions, 0);
    }

    private bool RestoreCheckpoint(UtopiaSaveData record)
    {
        bool inRing = record.checkpoint == UtopiaCheckpoints.Page2Bout;
        if ((!inRing && record.checkpoint != UtopiaCheckpoints.Page2Family) ||
            arenaEntrance == null || !arenaEntrance.RestoreAfterFamily(inRing))
            return false;
        arrivalNotified = true;
        blackOverlay.alpha = 0;
        storyCamera.Priority = 0;
        ReleaseGameplayLocks();
        if (!inRing) return true;
        BeginBout();
        if (stage != Page2Stage.Combat) return false;
        if (combatTutorial != null) combatTutorial.BeginTutorial();
        return true;
    }

    public void ArrivalRevealed()
    {
        if (stage != Page2Stage.Arrival || arrivalNotified || !ReferencesReady()) return;
        arrivalNotified = true;
        if (arenaEntrance != null)
        {
            arenaEntrance.BeginArrival();
            ReleaseGameplayLocks();
            return;
        }
        TryBeginArenaIntro();
    }

    /// <summary>가족 발견과 실제 링 입장이 정상 완료된 뒤 기존 경기 소개를 재사용한다.</summary>
    public bool TryBeginArenaIntro()
    {
        if (stage != Page2Stage.Arrival || !arrivalNotified || !ReferencesReady()) return false;
        BlockGameplay();
        SetStage(Page2Stage.Intro);
        if (intro.TryPlay(intro, out _)) return true;
        Fail("경기 소개 시간축을 시작하지 못했습니다.");
        return false;
    }

    private void IntroCompleted(CutsceneController source, int request)
    {
        if (stage != Page2Stage.Intro || source != intro) return;
        if (officialDialogue != null) StartCoroutine(BeginOfficialBout());
        else BeginBout();
    }
    private IEnumerator BeginOfficialBout()
    {
        // 대사 시작은 Intro Signal이 담당한다. 여기서는 실제 완료만 확인한다.
        if (introTimeline == null) { Fail("Intro Timeline 연결 누락"); yield break; }
        if (!officialDialogue.LastCompleted) { Fail("경기 시작 대화 취소"); yield break; }
        yield return introNod.Play(opponentStoryAnimator);
        if (boutStartBell != null)
        {
            boutStartBell.Play();
            yield return new WaitForSecondsRealtime(.20f);
        }
        // 상대의 인사 뒤 마지막 아나운서 멘트가 끝난 다음 기존 경기를 시작한다.
        yield return officialDialogue.Play(4, true, 4, 1, this, DialogueProgressMode.Manual);
        if (!officialDialogue.LastCompleted) { Fail("경기 시작 신호 대화 취소"); yield break; }
        yield return null;
        BeginBout();
        if (stage == Page2Stage.Combat && combatTutorial != null) combatTutorial.BeginTutorial();
    }
    private void BeginBout()
    {
        storyCamera.Priority = 0;
        ReleaseGameplayLocks();
        combatStarter.BeginCombat();
        if (!combatStarter.IsCombatActive || !opponent.IsTraining) { BlockGameplay(); Fail("기존 MMA 전투가 시작되지 않았습니다."); return; }
        SetStage(Page2Stage.Combat);
        if (missions != null) missions.BeginMission("P2_Bout");
        UtopiaSaveSession.Commit(UtopiaCheckpoints.Page2Bout, player, missions, 1);
        // 구독 전에 임계값에 도달했더라도 현재 실제 체력으로 한 번 확인한다.
        KevinThresholdReached();
    }

    private void IntroCancelled(CutsceneController source, int request)
    {
        if (stage == Page2Stage.Intro) Fail("경기 소개가 취소되었습니다.");
    }

    public void KevinThresholdReached()
    {
        // 피해 이벤트와 완료 이벤트가 겹쳐도 Stage가 중복 실행을 막는다.
        if (gameObject.scene.name != "Page2" || stage != Page2Stage.Combat ||
            opponent == null || !opponent.IsTraining || !opponent.IsStoryMode ||
            opponentHealth == null || opponent.GetComponent<EnemyHealth>() != opponentHealth ||
            opponentHealth.IsDead || opponentHealth.MaxHealth <= 0f || !opponent.IsAtStoryThreshold || TraumaCount != 0) return;
        if (missions != null) missions.ReportSingle("P2_Bout");
        SetStage(Page2Stage.TraumaSequence);
        TraumaCount++;
        if (combatTutorial != null && combatTutorial.IsRunning) combatTutorial.StopTutorial();
        // 이 연출은 플레이어 Animator를 재생하지 않는다. 잠금 전에 기존 취소 API로
        // 공격 자세까지 복구해야 마지막 펀치 상태가 패닉 구간에 남지 않는다.
        if (combatActions != null) combatActions.CancelAction();
        if (melee != null) melee.CancelActions();
        BlockGameplay();
        if (!opponent.PauseForExecution(this, TraumaPauseRequest)) { Fail("Kevin의 진행 중 공격을 안전하게 정지하지 못했습니다."); return; }
        if (!trauma.Begin()) Fail("S06 Timeline 실행을 시작하지 못했습니다.");
    }

    private void TraumaCompleted()
    {
        if (stage == Page2Stage.TraumaSequence && trauma.CompletionCount == 1)
            StartCoroutine(EnterGlitchAfterTraumaDialogue());
    }

    private IEnumerator EnterGlitchAfterTraumaDialogue()
    {
        while (officialDialogue != null && officialDialogue.IsBusy) yield return null;
        if (stage != Page2Stage.TraumaSequence) yield break;
        if (!melee.TryBeginScriptedMmaVictim(this))
        {
            Fail("입력 잠금과 스토리 피격 소유권이 일치하지 않습니다.");
            yield break;
        }
        SetStage(Page2Stage.GlitchStunned);
        if (glitch != null) glitch.SetGlitch(false);
        if (!glitchTimeline.Begin(true)) Fail("경기장 환각 Timeline 연결 실패");
    }

    private void GlitchWarningFinished(int cue, bool completed)
    {
        if (stage != Page2Stage.GlitchStunned || cue != 0 || opponentReleasedAfterWarning) return;
        if (!completed)
        {
            StartCoroutine(RetryGlitchWarning(cue));
            return;
        }
        // 이 Timeline이 소유한 마지막 경고가 정상 종료됐을 때만 실제 공격을 돌려준다.
        opponentReleasedAfterWarning = true;
        opponent.ReleaseExecution(this, TraumaPauseRequest);
    }

    private IEnumerator RetryGlitchWarning(int cue)
    {
        yield return null;
        if (isActiveAndEnabled && stage == Page2Stage.GlitchStunned) glitchTimeline.RestartDialogueCue(cue);
    }

    private void TraumaCancelled()
    {
        if (stage == Page2Stage.TraumaSequence) Fail("S06이 취소되었거나 마지막 Signal까지 실행되지 않았습니다.");
    }

    private void PlayerDied()
    {
        if (status == null || !status.IsDead || status.CurrentHealth > 0 || stage >= Page2Stage.PlayerDefeated) return;
        SetStage(Page2Stage.PlayerDefeated);
        DefeatCount++;
        DefeatStartedFrame = Time.frameCount;
        CaptureDefeatPose();
        BlockGameplay();
        if (!melee.OwnsScriptedMmaVictim(this)) melee.TryBeginScriptedMmaVictim(this);
        opponent.PauseForExecution(this, TraumaPauseRequest + 1);
        opponent.EndTraining();
        glitchTimeline.StopVisuals();
        if (glitch != null) glitch.SetGlitch(false);
        var motion = GetDefeatMotion();
        if (motion == null || !screenEffects.TryAcquire(this))
        {
            Fail("패배 애니메이션 또는 화면 효과를 준비하지 못했습니다.");
            return;
        }

        ownsEffects = true;
        // Died 이벤트 안에서 0초의 전신 클립을 시작한다. Fade는 같은 Timeline의 후반 키가 담당한다.
        if (!defeatTimeline.Begin())
        {
            screenEffects.Release(this);
            ownsEffects = false;
            Fail("패배 Timeline 재생을 시작하지 못했습니다.");
            return;
        }

        DefeatAnimationStarted = true;
        // 체력 0 시점에 이명이 정점에 도달하고 기존 쓰러짐 클립 길이 동안 잦아든다.
        if (traumaPerspective != null) traumaPerspective.BeginFall((float)motion.duration);
        DefeatAnimationStartedFrame = Time.frameCount;
        onPage2DefeatStarted.Invoke();
        onDefeatAnimationRequested.Invoke();
        defeatRoutine = StartCoroutine(FinishDefeat(motion.end));
    }

    private UnityEngine.Timeline.TimelineClip GetDefeatMotion()
    {
        if (defeatTimeline == null || defeatTimeline.Director == null || defeatClip == null ||
            !defeatClip.humanMotion || playerAnimator == null || playerAnimator.CombatAnimator == null ||
            !playerAnimator.CombatAnimator.isActiveAndEnabled ||
            !(defeatTimeline.Director.playableAsset is UnityEngine.Timeline.TimelineAsset timeline)) return null;

        foreach (var track in timeline.GetOutputTracks())
        {
            if (!(track is UnityEngine.Timeline.AnimationTrack animation) || animation.muted ||
                defeatTimeline.Director.GetGenericBinding(track) != playerAnimator.CombatAnimator) continue;
            foreach (var clip in track.GetClips())
                if (clip.animationClip == defeatClip && clip.start == 0d && clip.clipIn < defeatClip.length &&
                    clip.clipIn + clip.duration * clip.timeScale + .001d >= defeatClip.length) return clip;
        }
        return null;
    }

    private void CaptureDefeatPose()
    {
        Animator animator = playerAnimator != null ? playerAnimator.CombatAnimator : null;
        if (animator == null || !animator.isHuman) return;

        var bones = new System.Collections.Generic.List<DefeatPoseBone> { new DefeatPoseBone(animator.transform) };
        for (int i = 0; i < (int)HumanBodyBones.LastBone; i++)
        {
            Transform bone = animator.GetBoneTransform((HumanBodyBones)i);
            if (bone != null) bones.Add(new DefeatPoseBone(bone));
        }
        defeatPose = bones.ToArray();
        defeatPoseElapsed = 0f;
        previousDefeatTime = 0d;
    }

    private void BlendDefeatPose()
    {
        if (defeatPose == null) return;
        if (!DefeatAnimationStarted || !defeatTimeline.IsRunning)
        {
            defeatPose = null;
            return;
        }

        // Timeline has already evaluated the incoming fall pose for this frame.
        double time = defeatTimeline.Director.time;
        float step = Mathf.Max(0f, (float)(time - previousDefeatTime));
        previousDefeatTime = time;
        // A slow frame must not consume the whole blend before any intermediate pose is rendered.
        defeatPoseElapsed += Mathf.Min(step, defeatPoseBlendSeconds * .25f);
        if (defeatPoseElapsed >= defeatPoseBlendSeconds)
        {
            defeatPose = null;
            return;
        }

        float weight = Mathf.SmoothStep(0f, 1f, defeatPoseElapsed / defeatPoseBlendSeconds);
        foreach (var bone in defeatPose) bone.BlendToTimeline(weight);
    }

    private IEnumerator FinishDefeat(double motionEnd)
    {
        var playback = defeatTimeline.WaitForCompletion();
        while (playback.MoveNext())
        {
            double time = defeatTimeline.Director.time;
            if (DefeatAnimationCompletedFrame < 0 && time >= motionEnd)
                DefeatAnimationCompletedFrame = Time.frameCount;
            if (FadeStartedFrame < 0 && BlackAlpha > .001f)
            {
                if (DefeatAnimationCompletedFrame < 0)
                {
                    defeatTimeline.Cancel();
                    Fail("쓰러짐 완료 전에 패배 Fade가 시작됐습니다.");
                    yield break;
                }
                SetStage(Page2Stage.FadeToBlack);
                FadeStartedFrame = Time.frameCount;
            }
            yield return playback.Current;
        }
        if (FadeStartedFrame < 0) { Fail("패배 Fade 시작을 확인하지 못했습니다."); yield break; }
        if (!defeatTimeline.Completed) { Fail("패배 Timeline 취소"); yield break; }
        if (BlackAlpha < .999f) { Fail("패배 화면이 완전히 검어지지 않았습니다."); yield break; }
        // 완전 암전 아래에서 넉다운 카메라의 소유권을 시상대 Timeline으로 넘긴다.
        blackOverlay.alpha = 1f;
        if (traumaPerspective != null) traumaPerspective.Restore();
        onPage2FadeCompleted.Invoke();
        if (officialDialogue != null && TraumaCount != 0)
        {
            // 기존 경기 종료 대사는 시상대 공개 전 암전에서 마친다.
            yield return officialDialogue.Play(7, false, 4, 1, this, DialogueProgressMode.Auto, playAfterPlayerDeath: true);
            if (!officialDialogue.LastCompleted) { Fail("경기 종료 대화 취소"); yield break; }
        }
        if (awardMemory == null) { Fail("시상대 Timeline 연결 누락"); yield break; }
        yield return awardMemory.Play();
        if (!awardMemory.Completed || BlackAlpha < .999f)
        {
            Fail("시상대 회상 완료 또는 인계 암전을 확인하지 못했습니다.");
            yield break;
        }
        SetStage(Page2Stage.Completed);
        CompletionCount++;
        if (story != null) story.SetFlag("Page2DefeatCompleted");
        onPage2Completed.Invoke();
        Debug.Log("[Page2] 시상대 회상 완료. 검은 화면을 유지하며 Page3로 인계합니다.", this);
        defeatRoutine = null;
        // 다음 구간의 준비 알림 전에는 입력 잠금과 검은 화면을 해제하지 않는다.
    }

    private void BlockGameplay()
    {
        if (player != null) { player.AcquireControlLock(this); player.AcquireMovementSimulationLock(this); }
        if (playerCamera != null) playerCamera.AcquireTargetControl(this);
        if (combatActions != null) combatActions.CancelAction();
        if (melee != null) melee.CancelActions();
    }

    private void ReleaseGameplayLocks()
    {
        if (player != null) { player.ReleaseMovementSimulationLock(this); player.ReleaseControlLock(this); }
        if (playerCamera != null) playerCamera.ReleaseTargetControl(this, true);
    }

    private void SetStoryCamera(bool visible)
    {
        // 실제 Shot과 카메라 위치/회전은 Page2 Timeline Track에서 편집한다.
        if (!visible && storyCamera != null) storyCamera.Priority = 0;
    }

    private void SetStage(Page2Stage next)
    {
        if (next <= stage) return;
        stage = next;
        if (statusText != null) statusText.text = "PAGE 2 · " + stage;
    }

    private void Fail(string reason)
    {
        if (traumaPerspective != null) traumaPerspective.Restore();
        SetStage(Page2Stage.Failed);
        if (opponent != null) opponent.PauseForExecution(this, TraumaPauseRequest + 2);
        Debug.LogError("Page2 진행 중단: " + reason, this);
    }

    private void Update()
    {
        if (status == null || opponentHealth == null) return;
        if (playerHealthFill != null) playerHealthFill.fillAmount = status.HealthNormalized;
        if (kevinHealthFill != null) kevinHealthFill.fillAmount = opponentHealth.CurrentHealth / opponentHealth.MaxHealth;
    }

    private void LateUpdate()
    {
        introNod.Apply();
        BlendDefeatPose();
        if (kevinHealthBar == null || kevinHealthAnchor == null || healthCamera == null) return;
        Vector3 viewport = healthCamera.WorldToViewportPoint(kevinHealthAnchor.position);
        bool visible = (awardMemory == null || !awardMemory.IsPlaying) &&
            healthCamera.isActiveAndEnabled && kevinHealthAnchor.gameObject.activeInHierarchy &&
            viewport.z > 0f && viewport.x > 0f && viewport.x < 1f && viewport.y > 0f && viewport.y < 1f;
        if (visible && RectTransformUtility.ScreenPointToLocalPointInRectangle(
            (RectTransform)kevinHealthBar.parent, healthCamera.ViewportToScreenPoint(viewport), null, out Vector2 local))
        {
            kevinHealthBar.localPosition = new Vector3(local.x, local.y, 0f);
        }
        if (kevinHealthBar.gameObject.activeSelf != visible) kevinHealthBar.gameObject.SetActive(visible);
    }

    private void OnDisable()
    {
        introNod.Clear();
        if (glitchTimeline != null) glitchTimeline.DialogueCueFinished -= GlitchWarningFinished;
        if (officialDialogue != null)
        {
            officialDialogue.CancelOwned(this);
        }
        if (traumaPerspective != null) traumaPerspective.Restore();
        defeatPose = null;
        if (status != null) status.Died -= PlayerDied;
        if (opponentHealth != null) opponentHealth.Damaged -= KevinThresholdReached;
        if (intro != null) { intro.Completed -= IntroCompleted; intro.Cancelled -= IntroCancelled; }
        if (trauma != null) { trauma.Completed -= TraumaCompleted; trauma.Cancelled -= TraumaCancelled; trauma.Cancel(); }
        if (defeatRoutine != null) StopCoroutine(defeatRoutine);
        if (arrivalTimeline != null) arrivalTimeline.Cancel();
        if (introTimeline != null) introTimeline.Cancel();
        if (glitchTimeline != null) glitchTimeline.Cancel();
        if (defeatTimeline != null) defeatTimeline.Cancel();
        if (awardMemory != null) awardMemory.Cancel();
        if (ownsEffects && screenEffects != null) screenEffects.Release(this);
        if (opponent != null) { opponent.ReleaseExecution(this, TraumaPauseRequest); opponent.ReleaseExecution(this, TraumaPauseRequest + 1); }
        if (melee != null) melee.EndScriptedMmaVictim(this);
        ReleaseGameplayLocks();
    }
}

