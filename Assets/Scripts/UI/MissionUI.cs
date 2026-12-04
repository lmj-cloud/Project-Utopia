using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>미션 한 개의 제목·원형 진행률과 자기 소유의 표시 애니메이션만 관리한다.</summary>
public class MissionUI : MonoBehaviour
{
    [SerializeField] private CanvasGroup missionPanel;
    [SerializeField] private InventoryUI inventoryUI;
    [SerializeField] private TMP_Text missionTitleText;
    [Tooltip("미션 제목에 굵게 효과를 추가합니다.")]
    [SerializeField] private bool useBoldMissionTitle = true;
    [SerializeField] private Image missionProgressFill;
    [SerializeField] private TMP_Text missionProgressText;
    [SerializeField, Min(.01f)] private float animationDuration = .25f;
    private Coroutine animationRoutine;
    private string missionId = "";
    private string visibleMissionId = "";
    private int version;
    private int latestCount;
    private int latestTarget;
    private MissionCompletion latestCompletion;
    private bool isShowing;
    private bool hideAfterShow;
    private float presentationAlpha;
    public string MissionId => missionId;
    public float FillAmount => missionProgressFill == null ? 0f : missionProgressFill.fillAmount;

    private void Awake()
    {
        if (missionPanel == null) return;
        ApplyVisibility();
        missionPanel.interactable = false;
        missionPanel.blocksRaycasts = false;
        missionPanel.transform.localScale = Vector3.one * .94f;
    }

    public void ShowMission(string id, string title, string description, MissionCompletion completion, int count, int target)
    {
        missionId = id;
        latestCount = count;
        latestTarget = target;
        latestCompletion = completion;
        isShowing = true;
        hideAfterShow = false;
        version++;
        if (animationRoutine != null) StopCoroutine(animationRoutine);
        if (missionPanel == null || !isActiveAndEnabled) return;
        animationRoutine = StartCoroutine(Show(version, id, title, description, completion, count, target));
    }

    private IEnumerator Show(int request, string id, string title, string description, MissionCompletion completion, int count, int target)
    {
        if (visibleMissionId != id && presentationAlpha > 0f) yield return Animate(false, request);
        if (request != version) yield break;
        visibleMissionId = id;
        string formattedTitle = "<size=22>" + title + "</size>";
        if (useBoldMissionTitle)
        {
            formattedTitle = "<b>" + formattedTitle + "</b>";
        }
        missionTitleText.text = formattedTitle + "\n<size=16>" + description + "</size>";
        SetProgress(id, latestCount, latestTarget, latestCompletion);
        yield return Animate(true, request);
        isShowing = false;
        if (hideAfterShow && request == version) yield return Hide(request);
        if (request == version) animationRoutine = null;
    }

    public void SetProgress(string id, int count, int target, MissionCompletion completion)
    {
        if (id != missionId) return;
        latestCount = count;
        latestTarget = target;
        latestCompletion = completion;
        if (visibleMissionId != id) return;
        float progress = target <= 0 ? 0 : Mathf.Clamp01((float)count / target);
        if (missionProgressFill != null) missionProgressFill.fillAmount = progress;
        if (missionProgressText != null)
        {
            if (completion == MissionCompletion.Single)
                missionProgressText.text = progress >= 1f ? "완료" : "진행 중";
            else missionProgressText.text = count + " / " + target;
        }
    }

    public void HideMission(string id)
    {
        if (id != missionId || missionPanel == null) return;
        if (isShowing) { hideAfterShow = true; return; }
        version++;
        if (animationRoutine != null) StopCoroutine(animationRoutine);
        animationRoutine = StartCoroutine(Hide(version));
    }

    private IEnumerator Hide(int request)
    {
        yield return new WaitForSecondsRealtime(.35f);
        yield return Animate(false, request);
        if (request == version) animationRoutine = null;
    }

    private IEnumerator Animate(bool show, int request)
    {
        float alpha = presentationAlpha;
        Vector3 scale = missionPanel.transform.localScale;
        float elapsed = 0f;
        do
        {
            if (request != version) yield break;
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / animationDuration));
            presentationAlpha = Mathf.Lerp(alpha, show ? 1f : 0f, t);
            ApplyVisibility();
            missionPanel.transform.localScale = Vector3.Lerp(scale, Vector3.one * (show ? 1f : .94f), t);
            missionPanel.interactable = false;
            missionPanel.blocksRaycasts = false;
            yield return null;
        } while (elapsed < animationDuration);
        presentationAlpha = show ? 1f : 0f;
        ApplyVisibility();
        missionPanel.transform.localScale = Vector3.one * (show ? 1f : .94f);
    }

    private void LateUpdate()
    {
        ApplyVisibility();
    }

    private void ApplyVisibility()
    {
        // 인벤토리로 가려도 미션 페이드는 별도로 진행한다.
        if (missionPanel == null) return;
        float alpha = inventoryUI != null && inventoryUI.IsOpen ? 0f : presentationAlpha;
        if (missionPanel.alpha != alpha) missionPanel.alpha = alpha;
    }

    private void OnDisable()
    {
        isShowing = false;
        hideAfterShow = false;
        version++;
        if (animationRoutine != null) StopCoroutine(animationRoutine);
        animationRoutine = null;
        if (missionPanel != null)
        {
            presentationAlpha = 0f;
            ApplyVisibility();
            missionPanel.interactable = false;
            missionPanel.blocksRaycasts = false;
        }
    }
}
