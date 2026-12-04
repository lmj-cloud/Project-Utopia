using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>기존 링 진입 또는 Page1 현관 Timeline Signal을 Page2 비동기 전환으로 연결한다.</summary>
[RequireComponent(typeof(BoxCollider), typeof(Rigidbody))]
public class Page1RingTransition : MonoBehaviour
{
    [SerializeField] private PlayerController player;
    [SerializeField] private PlayerCameraController playerCamera;
    [SerializeField] private GameplayUI gameplayUI;
    [SerializeField] private StoryProgress story;
    [SerializeField] private S03PlayerIntegration s03;
    [SerializeField] private ScreenEffectController screenEffects;
    [SerializeField] private CanvasGroup blackOverlay;
    [SerializeField] private string destinationScene = "Assets/Scenes/Page2.unity";
    [SerializeField, Min(1f)] private float readinessTimeout = 15f;
    [Header("현관 Timeline의 완전 백색 인계")]
    [SerializeField] private bool useDoorTimeline;
    [SerializeField] private Capstone.Direction.DirectionSequence doorSequence;
    [SerializeField] private Capstone.Direction.DirectionScreen doorScreen;
    [SerializeField] private UnityEngine.UI.Image transitionImage;
    [SerializeField] private Page1OfficialStory officialStory;
    private bool isWhiteHandoffArmed;
    private bool usesDoorHandoff;
    private bool triggerWasEnabled;
    private float previousAlpha;
    private bool previousRaycasts;
    private Color previousColor;
    private Sprite previousSprite;
    private Material previousMaterial;

    public static Page1RingTransition Active { get; private set; }
    public bool IsTransitioning { get; private set; }
    public int TriggerCount { get; private set; }
    public int LoadCount { get; private set; }
    public float CoverageAtLoad { get; private set; }
    private Page2StoryController receiver;
    private bool ownsEffects;

    private void OnTriggerEnter(Collider other) { TryBegin(other); }
    private void OnTriggerStay(Collider other) { TryBegin(other); }

    private void TryBegin(Collider other)
    {
        if (useDoorTimeline || IsTransitioning || Active != null || other == null || player == null ||
            other.GetComponentInParent<PlayerController>() != player || !player.CanControlPlayer ||
            s03 == null || !s03.HasCompleted || story == null || !story.HasFlag("ArenaIntroCompleted")) return;
        BeginSceneTransition(false);
    }

    /// <summary>기존 완전 가림 이벤트에서만 화면을 유지한다. Timeline Signal 전에는 씬을 로드하지 않는다.</summary>
    public void HoldDoorWhiteCoverage()
    {
        if (!useDoorTimeline || IsTransitioning || isWhiteHandoffArmed || s03 == null || !s03.IsRunning)
            return;
        if (doorSequence == null || !doorSequence.IsRunning || doorScreen == null || doorScreen.overlay == null ||
            doorScreen.overlay.color.a < .999f || transitionImage == null || doorSequence.screen != doorScreen)
            throw new System.InvalidOperationException("Page1 현관 전환: 완전 백색 화면과 기존 화면 참조가 필요합니다.");

        // DirectionSequence의 후속 Reveal만 보류한다. 원본 화면·Signal·카메라 연출은 바꾸지 않는다.
        isWhiteHandoffArmed = true;
        doorSequence.screen = null;
    }

    /// <summary>기존 StartArenaShot Signal에서 완전 가림만 인수한다. 실제 로드는 대사 완료가 결정한다.</summary>
    public void LoadPage2FromTimeline()
    {
        if (!useDoorTimeline || !isWhiteHandoffArmed || IsTransitioning || Active != null ||
            doorSequence == null || !doorSequence.IsRunning || s03 == null || !s03.IsRunning)
            return;
        if (doorScreen == null || doorScreen.overlay == null || doorScreen.overlay.color.a < .999f)
        {
            CancelDoorHandoff();
            s03.Cancel();
            return;
        }
        BeginSceneTransition(true);
    }

    /// <summary>실제 로드 전 취소는 기존 S03 취소 경로와 함께 보류한 화면 참조만 복구한다.</summary>
    public void CancelDoorHandoff()
    {
        if (IsTransitioning) return;
        RestoreDoorScreen();
    }

    private void RestoreDoorScreen()
    {
        if (isWhiteHandoffArmed && doorSequence != null && doorSequence.screen == null)
            doorSequence.screen = doorScreen;
        isWhiteHandoffArmed = false;
    }

    private void BeginSceneTransition(bool doorHandoff)
    {
        if (IsTransitioning || Active != null) return;
        if (screenEffects == null || !screenEffects.IsReady || blackOverlay == null ||
            player == null || playerCamera == null || (doorHandoff && (transitionImage == null ||
                officialStory == null || !officialStory.CanPresentDeparture(player, gameplayUI, screenEffects, blackOverlay))) ||
            !Application.CanStreamedLevelBeLoaded(destinationScene))
        {
            Debug.LogError("Page1 링 전환: Fade 참조와 Page2 Build 등록을 확인하세요.", this);
            if (doorHandoff) CancelSourceDoor();
            return;
        }
        if (!screenEffects.TryAcquire(this))
        {
            if (doorHandoff) CancelSourceDoor();
            return;
        }
        ownsEffects = true;
        usesDoorHandoff = doorHandoff;
        Active = this;
        IsTransitioning = true;
        TriggerCount++;
        previousAlpha = blackOverlay.alpha;
        previousRaycasts = blackOverlay.blocksRaycasts;
        player.AcquireControlLock(this);
        player.AcquireMovementSimulationLock(this);
        playerCamera.AcquireTargetControl(this);
        if (gameplayUI != null) gameplayUI.AcquireHidden(this);
        Collider trigger = GetComponent<Collider>();
        triggerWasEnabled = trigger.enabled;
        trigger.enabled = false;
        if (usesDoorHandoff)
        {
            previousSprite = transitionImage.sprite;
            previousMaterial = transitionImage.material;
            previousColor = transitionImage.color;
            // 원본의 흰 화면을 걷기 전에 불투명한 검정 화면을 준비한다.
            transitionImage.sprite = null;
            transitionImage.material = null;
            transitionImage.color = Color.black;
            blackOverlay.alpha = 1f;
            blackOverlay.blocksRaycasts = true;
            RestoreDoorScreen();
            // 대사를 기다리는 동안 원본 S03의 타임아웃과 카메라가 동작하지 않게 한다.
            s03.StopForDoorHandoff();
        }
        StartCoroutine(LoadPage2());
    }

    private IEnumerator LoadPage2()
    {
        if (usesDoorHandoff)
        {
            // 완전 암전이 먼저 렌더링된 뒤 기존 수동 대사 UI를 연다.
            yield return null;
            yield return officialStory.PlayCoveredDeparture();
            if (!officialStory.ReadyToLoad)
            {
                AbortBeforeLoad();
                yield break;
            }
        }
        else yield return screenEffects.Fade(Color.black, 1f);

        CoverageAtLoad = blackOverlay.alpha;
        if (usesDoorHandoff) CoverageAtLoad *= transitionImage.color.a;
        if (CoverageAtLoad < 0.999f)
        {
            Debug.LogError("Page1 → Page2: 화면이 완전히 덮이지 않아 로드를 중단했습니다.", this);
            AbortBeforeLoad();
            yield break;
        }
        AsyncOperation loading = SceneManager.LoadSceneAsync(destinationScene, LoadSceneMode.Single);
        if (loading == null)
        {
            Debug.LogError("Page1 → Page2: 비동기 로드를 시작하지 못했습니다.", this);
            AbortBeforeLoad();
            yield break;
        }
        if (usesDoorHandoff) officialStory.CommitDeparture();
        LoadCount++;
        transform.SetParent(null, true);
        DontDestroyOnLoad(gameObject);
        yield return loading;
        float deadline = Time.realtimeSinceStartup + readinessTimeout;
        while (receiver == null && Time.realtimeSinceStartup < deadline) yield return null;
        if (receiver == null) { Fail("Page2 Player/Camera/NavMesh 준비가 확인되지 않았습니다. 덮인 화면을 유지합니다."); yield break; }
        yield return screenEffects.Fade(Color.black, 0f);
        Page2StoryController readyReceiver = receiver;
        ReleaseOwnLocks();
        screenEffects.Release(this);
        ownsEffects = false;
        Active = null;
        readyReceiver.ArrivalRevealed();
        Destroy(gameObject);
    }

    private void CancelSourceDoor()
    {
        RestoreDoorScreen();
        if (s03 != null) s03.Cancel();
        if (officialStory != null) officialStory.CancelDeparture();
    }

    private void AbortBeforeLoad()
    {
        if (usesDoorHandoff)
        {
            CancelSourceDoor();
            if (transitionImage != null)
            {
                transitionImage.sprite = previousSprite;
                transitionImage.material = previousMaterial;
                transitionImage.color = previousColor;
            }
        }
        if (blackOverlay != null)
        {
            blackOverlay.alpha = previousAlpha;
            blackOverlay.blocksRaycasts = previousRaycasts;
        }
        Collider trigger = GetComponent<Collider>();
        if (trigger != null) trigger.enabled = triggerWasEnabled;
        ReleaseOwnLocks();
        if (ownsEffects && screenEffects != null) screenEffects.Release(this);
        ownsEffects = false;
        IsTransitioning = false;
        if (Active == this) Active = null;
    }

    public bool NotifyPage2Ready(Page2StoryController ready)
    {
        if (!IsTransitioning || receiver != null || ready == null || ready.gameObject.scene.path != destinationScene) return false;
        receiver = ready;
        return true;
    }

    private void Fail(string reason)
    {
        Debug.LogError("Page1 → Page2: " + reason, this);
        // 실패를 성공 이벤트로 바꾸지 않는다. 로드 후 실패라면 덮인 화면을 그대로 유지한다.
        ReleaseOwnLocks();
    }

    private void ReleaseOwnLocks()
    {
        if (player != null) { player.ReleaseMovementSimulationLock(this); player.ReleaseControlLock(this); }
        if (playerCamera != null) playerCamera.ReleaseTargetControl(this, false);
        if (gameplayUI != null) gameplayUI.ReleaseHidden(this);
    }

    private void OnDisable()
    {
        if (IsTransitioning && LoadCount == 0) AbortBeforeLoad();
        RestoreDoorScreen();
        ReleaseOwnLocks();
        if (ownsEffects && screenEffects != null) screenEffects.Release(this);
        if (Active == this) Active = null;
    }
}
