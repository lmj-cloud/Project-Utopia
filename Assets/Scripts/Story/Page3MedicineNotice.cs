using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;

/// <summary>Page3 약 획득 요청을 주의사항 확인까지 보류한다.</summary>
public sealed class Page3MedicineNotice : MonoBehaviour
{
    internal const string AcceptedFlag = "Page3MedicineNoticeAccepted";

    [Header("주의사항")]
    [SerializeField, TextArea(4, 12)] private string noticeBody = string.Empty;
    [SerializeField] private TMP_Text bodyText;
    [SerializeField] private GameObject panel;
    [SerializeField] private GameObject pointerShield;
    [SerializeField] private EventSystem eventSystem;

    [Header("Page3 약 획득")]
    [SerializeField] private Page3StoryController story;
    [SerializeField] private PlayerController player;
    [SerializeField] private PlayerInventory inventory;
    [SerializeField] private DialogueUI dialogue;
    [SerializeField] private StoryProgress progress;
    [SerializeField] private InteractableObject medicine;

    private PlayerStatus openPlayerStatus;
    private int openedFrame;
    private bool isCompleting;

    internal bool IsOpen { get; private set; }
    internal bool CanReadConfirmation => IsOpen && panel != null && panel.activeInHierarchy && Time.frameCount > openedFrame;

    /// <summary>이 약의 획득 조건이 충족되지 않은 첫 상호작용에서 연다.</summary>
    public void OpenForMedicine()
    {
        if (IsOpen || isCompleting || !IsMedicineAvailable() || !player.CanControlPlayer ||
            panel == null || bodyText == null || pointerShield == null || eventSystem == null) return;

        IsOpen = true;
        openedFrame = Time.frameCount;
        openPlayerStatus = player.GetComponent<PlayerStatus>();
        if (openPlayerStatus != null) openPlayerStatus.Died += Cancel;

        player.AcquireControlLock(this);
        // 선택을 해제하여 Space가 패널 뒤에 있던 버튼의 Submit으로 전달되지 않게 한다.
        eventSystem.SetSelectedGameObject(null);
        bodyText.maxVisibleCharacters = int.MaxValue;
        bodyText.text = noticeBody ?? string.Empty;
        pointerShield.SetActive(true);
        panel.SetActive(true);
    }

    internal void Confirm()
    {
        if (!CanReadConfirmation || isCompleting) return;

        isCompleting = true;
        StoryProgress pickupProgress = null;
        try
        {
            HidePanel();
            if (!IsMedicineAvailable() || !player.CanControlPlayer) return;

            // 클릭은 이미 소비했다. 기존 약 오브젝트의 획득 경로에만 잠시 권한을 부여한다.
            pickupProgress = progress;
            pickupProgress.SetFlag(AcceptedFlag);
            medicine.TryInteract(inventory, dialogue, pickupProgress);
        }
        finally
        {
            if (pickupProgress != null) pickupProgress.RemoveFlag(AcceptedFlag);
            isCompleting = false;
        }
    }

    internal void UpdatePointerShield(bool isMouseConsumed)
    {
        // 화면은 즉시 닫되 EventSystem이 확인 클릭의 해제까지 다른 UI에 보내지 못하게 한다.
        if (!IsOpen && !isMouseConsumed && pointerShield != null && pointerShield.activeSelf)
            pointerShield.SetActive(false);
    }

    internal void Cancel()
    {
        HidePanel();
        if (pointerShield != null && pointerShield.activeSelf) pointerShield.SetActive(false);
    }

    private bool IsMedicineAvailable()
    {
        var scene = gameObject.scene;
        return isActiveAndEnabled && scene == SceneManager.GetActiveScene() &&
            story != null && story.isActiveAndEnabled && story.Stage == Page3Stage.MedicineTutorial &&
            player != null && player.isActiveAndEnabled && player.IsAlive && player.gameObject.scene == scene &&
            medicine != null && medicine.gameObject.scene == scene && medicine.CanInteract &&
            inventory != null && dialogue != null && progress != null && progress.gameObject.scene == scene;
    }

    private void HidePanel()
    {
        if (!IsOpen) return;

        IsOpen = false;
        if (openPlayerStatus != null) openPlayerStatus.Died -= Cancel;
        openPlayerStatus = null;
        if (panel != null) panel.SetActive(false);
        if (player != null) player.ReleaseControlLock(this);
    }

    private void Update()
    {
        if (IsOpen && (panel == null || !panel.activeInHierarchy || !IsMedicineAvailable())) Cancel();
    }

    private void OnDisable()
    {
        Cancel();
    }
}
