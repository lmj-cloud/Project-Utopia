using System.Collections;
using UnityEngine;
using Unity.Cinemachine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

/// <summary>기존 Page2 도착과 경기 시작 사이의 가족 발견/링 입장만 연결한다.</summary>
public class Page2ArenaEntrance : MonoBehaviour
{
    [SerializeField] private Page2StoryController story;
    [SerializeField] private PlayerController player;
    [SerializeField] private PlayerMovement movement;
    [SerializeField] private PlayerCameraController playerCamera;
    [SerializeField] private GameplayUI gameplayUI;
    [SerializeField] private PageTimelineSequence familySpotting;
    [SerializeField] private PageTimelineSequence ringEntrance;
    [SerializeField] private ScreenEffectController screenEffects;
    [SerializeField] private CanvasGroup blackOverlay;
    [SerializeField] private Transform combatSpawn;
    [SerializeField] private Transform arrivalSpawn;
    [SerializeField] private Collider ringTrigger;
    [Header("실제 링 내부에서만 상대 활성화")]
    [SerializeField] private GameObject ringOpponent;
    [SerializeField] private BoxCollider opponentActivationArea;
    public int OpponentActivationCount { get; private set; }

    private void Awake()
    {
        if (ringOpponent != null) ringOpponent.SetActive(false);
    }

    /// <summary>바닥 표시를 밟고 실제 링 안에 도착한 순간에만 상대를 활성화한다.</summary>
    public void ActivateOpponentInsideRing()
    {
        if (OpponentActivationCount != 0 || !isEnteringRing || ringOpponent == null ||
            opponentActivationArea == null || player == null || !FamilyCompleted) return;
        Vector3 point = player.transform.position + Vector3.up * .8f;
        if (!opponentActivationArea.bounds.Contains(point)) return;
        OpponentActivationCount++;
        ringOpponent.SetActive(true);
    }

    public bool FamilyCompleted { get; private set; }
    public bool AwaitingRing { get; private set; }
    public bool RingCompleted { get; private set; }
    public bool IsRunning { get; private set; }
    public int RingStartCount { get; private set; }
    private bool isEnteringRing;
    private bool ownsEffects;
    private Vector3 entryPosition;
    private Quaternion entryRotation;
    private Quaternion cameraRotation;

    public void BeginArrival()
    {
        if (!isActiveAndEnabled || IsRunning || FamilyCompleted) return;
        Snapshot();
        Acquire();
        StartCoroutine(SpotFamily());
    }
    private IEnumerator SpotFamily()
    {
        yield return familySpotting.Play();
        if (!familySpotting.Completed) { Fail("가족 발견 Timeline 취소"); yield break; }
        FamilyCompleted = true;
        AwaitingRing = true;
        Release();
        story.SaveFamilyCheckpoint();
    }

    internal bool RestoreAfterFamily(bool inRing)
    {
        if (ringTrigger == null || ringOpponent == null || opponentActivationArea == null) return false;
        // 경기 전 저장이 새 링 안쪽을 가리키거나 경기 저장이 상판 밖을 가리키면 해당 단계의 스폰을 쓴다.
        Vector3 position = player.transform.position;
        bool insideRing = opponentActivationArea.bounds.Contains(position + Vector3.up * .8f);
        if (insideRing != inRing || !UtopiaSaveSession.IsSafeCheckpointPosition(player, position))
        {
            Transform spawn = inRing ? combatSpawn : arrivalSpawn;
            if (!UtopiaSaveSession.TryRestoreAtCheckpointAnchor(player, spawn)) return false;
        }
        if (!RestoreFamilyPlayerHeight()) return false;
        FamilyCompleted = true;
        AwaitingRing = !inRing;
        RingCompleted = inRing;
        isEnteringRing = false;
        ringTrigger.gameObject.SetActive(!inRing);
        ringTrigger.enabled = !inRing;
        ringOpponent.SetActive(inRing);
        RingStartCount = inRing ? 1 : 0;
        OpponentActivationCount = inRing ? 1 : 0;
        return true;
    }

    private bool RestoreFamilyPlayerHeight()
    {
        PlayableDirector director = familySpotting != null ? familySpotting.Director : null;
        PlayerAnimatorController playerAnimator = player.GetComponent<PlayerAnimatorController>();
        if (director == null || director.playableAsset == null ||
            playerAnimator == null || playerAnimator.CombatAnimator == null) return false;

        Animator animator = playerAnimator.CombatAnimator;
        foreach (PlayableBinding output in director.playableAsset.outputs)
        {
            AnimationTrack track = output.sourceObject as AnimationTrack;
            if (track == null || director.GetGenericBinding(track) != animator) continue;

            // 가족 연출을 건너뛰어도 기존 보행 높이를 적용해 접지와 표면 발소리를 복원한다.
            Vector3 localPosition = animator.transform.localPosition;
            localPosition.y = track.position.y;
            animator.transform.localPosition = localPosition;
            return true;
        }
        return false;
    }

    public void RingEntered()
    {
        if (!isActiveAndEnabled || !AwaitingRing || IsRunning || RingCompleted || !player.CanControlPlayer) return;
        if (!screenEffects.TryAcquire(this)) return;
        ownsEffects = true;
        Snapshot();
        // 입력 잠금을 얻기 전에 이전 이동 파라미터를 정리한다.
        PlayerAnimatorController animator = player.GetComponent<PlayerAnimatorController>();
        animator.CurrentSpeed = 0f;
        animator.MoveHorizontal = 0f;
        animator.MoveVertical = 0f;
        // OnTriggerStay 및 추가 Collider가 같은 물리 프레임에 도착해도 한 번만 진입한다.
        AwaitingRing = false;
        isEnteringRing = true;
        ringTrigger.enabled = false;
        Acquire();
        TimelineEnterCombat();
    }

    // 기존 Signal의 공개 연결을 보존한다. 바닥 Trigger는 같은 프레임에 이 메서드를 호출한다.
    public void TimelineEnterCombat()
    {
        if (!isEnteringRing || RingCompleted) return;
        Vector3 previousTarget = playerCamera.ThirdPersonTarget.position;
        movement.Teleport(combatSpawn.position, combatSpawn.rotation);
        playerCamera.SynchronizeDirection(combatSpawn.rotation);
        // 이전 추적 위치에서 링 위로 카메라가 미끄러져 오는 현상을 방지한다.
        CinemachineCore.OnTargetObjectWarped(playerCamera.ThirdPersonTarget, playerCamera.ThirdPersonTarget.position - previousTarget);
        ActivateOpponentInsideRing();
        if (OpponentActivationCount != 1 || !story.TryBeginArenaIntro())
        {
            Fail("링 위치 또는 경기 소개 인계 실패");
            return;
        }

        RingStartCount++;
        RingCompleted = true;
        isEnteringRing = false;
        ringTrigger.gameObject.SetActive(false);
        // 기존 경기 소개가 입력과 카메라를 확보한 뒤 입장 측의 잠금만 반환한다.
        Release();
    }
    private void Snapshot()
    {
        entryPosition = player.transform.position;
        entryRotation = player.transform.rotation;
        cameraRotation = playerCamera.ThirdPersonTarget.rotation;
    }
    private void Acquire()
    {
        IsRunning = true;
        player.AcquireControlLock(this);
        player.AcquireMovementSimulationLock(this);
        playerCamera.AcquireTargetControl(this);
        gameplayUI.AcquireHidden(this);
    }
    private void Release()
    {
        if (player != null)
        {
            player.ReleaseMovementSimulationLock(this);
            player.ReleaseControlLock(this);
        }
        if (playerCamera != null) playerCamera.ReleaseTargetControl(this, true);
        if (gameplayUI != null) gameplayUI.ReleaseHidden(this);
        if (ownsEffects && screenEffects != null) screenEffects.Release(this);
        ownsEffects = false;
        IsRunning = false;
    }
    private void Fail(string reason)
    {
        if (familySpotting != null) familySpotting.Cancel();
        if (ringEntrance != null) ringEntrance.Cancel();
        if (movement != null) movement.Teleport(entryPosition, entryRotation);
        if (playerCamera != null) playerCamera.SynchronizeDirection(cameraRotation);
        if (ownsEffects && blackOverlay != null) blackOverlay.alpha = 0;
        ResetRingEntry();
        Release();
        Debug.LogError("[Page2 입장] " + reason, this);
    }
    private void OnDisable()
    {
        if (!IsRunning) return;
        StopAllCoroutines();
        if (familySpotting != null) familySpotting.Cancel();
        if (ringEntrance != null) ringEntrance.Cancel();
        if (movement != null) movement.Teleport(entryPosition, entryRotation);
        if (playerCamera != null) playerCamera.SynchronizeDirection(cameraRotation);
        if (ownsEffects && blackOverlay != null) blackOverlay.alpha = 0;
        ResetRingEntry();
        Release();
    }

    private void ResetRingEntry()
    {
        if (!isEnteringRing) return;
        isEnteringRing = false;
        if (OpponentActivationCount > 0)
        {
            ringOpponent.SetActive(false);
            OpponentActivationCount = 0;
        }
        AwaitingRing = story.Stage == Page2Stage.Arrival;
        ringTrigger.enabled = AwaitingRing;
    }
}
