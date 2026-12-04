using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

public sealed class UtopiaTitleMenu : MonoBehaviour
{
    [Serializable]
    private sealed class SlotCard
    {
        public Button button;
        public CanvasGroup appearance;
        public TMP_Text heading;
        public TMP_Text progress;
        public TMP_Text details;
    }

    private enum Panel { Main, Slots, Settings, Dialog, Loading }

    [Header("타이틀과 입력")]
    [SerializeField] private UtopiaTitlePresentation presentation;
    [SerializeField] private CommonUiAudio commonAudio;
    [SerializeField] private EventSystem eventSystem;
    [SerializeField] private InputSystemUIInputModule inputModule;
    [SerializeField] private CanvasGroup main;
    [SerializeField] private Button[] mainActions;
    [SerializeField] private TMP_Text continueHint;

    [Header("저장 파일")]
    [SerializeField] private CanvasGroup slots;
    [SerializeField] private SlotCard[] cards;
    [SerializeField] private Button slotsBack;
    [SerializeField, Min(0f)] private float slotStagger = .03f;
    [SerializeField, Min(.01f)] private float slotSeconds = .12f;
    [SerializeField, Range(12, 20)] private float slotSlide = 16f;

    [Header("설정")]
    [SerializeField] private CanvasGroup settings;
    [SerializeField] private Slider volume;
    [SerializeField] private Slider sensitivity;
    [SerializeField] private Button displayMode;
    [SerializeField] private Button resolution;
    [SerializeField] private Button reduceEffects;
    [SerializeField] private TMP_Text displayModeValue;
    [SerializeField] private TMP_Text resolutionValue;
    [SerializeField] private TMP_Text reduceEffectsValue;
    [SerializeField] private TMP_Text volumeValue;
    [SerializeField] private TMP_Text sensitivityValue;
    [SerializeField] private Button applySettings;
    [SerializeField] private Button resetSettings;
    [SerializeField] private Button cancelSettings;

    [Header("확인 / 오류")]
    [SerializeField] private CanvasGroup dialog;
    [SerializeField] private TMP_Text dialogTitle;
    [SerializeField] private TMP_Text dialogContent;
    [SerializeField] private Button dialogPrimary;
    [SerializeField] private Button dialogSecondary;
    [SerializeField] private Button dialogCancel;
    [SerializeField] private TMP_Text primaryLabel;
    [SerializeField] private TMP_Text secondaryLabel;
    [SerializeField] private TMP_Text cancelLabel;

    private Panel current;
    private Panel parentPanel;
    private Action accept;
    private Action secondary;
    private Action backFromDialog;
    private UtopiaUserSettings.Values draft;
    private UtopiaSlotInfo[] slotViews;
    private int lastInputFrame = -1;
    private int rememberedSlot = 1;
    private bool isReady;
    private Coroutine slotEntrance;
    private Vector2[] cardPositions;
    private bool quitRequested;
    private Button focusAfterFade;
    private UtopiaSaveSession Session => UtopiaSaveSession.Instance;

    private void Awake()
    {
        mainActions[0].onClick.AddListener(() => Dispatch(OpenSlots));
        mainActions[1].onClick.AddListener(() => Dispatch(ContinueLatest));
        mainActions[2].onClick.AddListener(() => Dispatch(OpenSettings));
        mainActions[3].onClick.AddListener(() => Dispatch(ConfirmQuit));
        slotsBack.onClick.AddListener(() => Dispatch(BackToMain));
        cardPositions = new Vector2[cards.Length];
        for (int i = 0; i < cards.Length; i++)
        {
            int index = i + 1;
            cards[i].button.onClick.AddListener(() => Dispatch(() => ChooseSlot(index)));
            cardPositions[i] = ((RectTransform)cards[i].appearance.transform).anchoredPosition;
        }

        displayMode.onClick.AddListener(() => Dispatch(ToggleDisplayMode));
        resolution.onClick.AddListener(() => Dispatch(NextResolution));
        reduceEffects.onClick.AddListener(() => Dispatch(ToggleReducedEffects));
        applySettings.onClick.AddListener(() => Dispatch(ApplySettings));
        resetSettings.onClick.AddListener(() => Dispatch(ResetSettings));
        cancelSettings.onClick.AddListener(() => Dispatch(BackToMain));
        volume.onValueChanged.AddListener(SetDraftVolume);
        sensitivity.onValueChanged.AddListener(SetDraftSensitivity);

        dialogPrimary.onClick.AddListener(() => Dispatch(() => accept?.Invoke()));
        dialogSecondary.onClick.AddListener(() => Dispatch(() => secondary?.Invoke()));
        dialogCancel.onClick.AddListener(() => Dispatch(DismissDialog));

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        ShowOnly(Panel.Main);
        main.interactable = main.blocksRaycasts = false;
        ReadSlots(showHint: false);
        SetEntranceAppearance(true);
    }

    private void Update()
    {
        if (!isReady && presentation.Ready && Session != null && !Session.IsBusy)
        {
            isReady = true;
            OpenMain();
            SetEntranceAppearance(false);
        }
        if (!isReady || quitRequested || Session == null || Session.IsBusy) return;
        if (Session.TakeTitleProblem(out int index, out string error))
        {
            if (index > 0) ShowLoadError(index, error, Panel.Main);
            else ShowDialog(Panel.Main, "불러오기 실패", error);
        }
        if (inputModule.cancel.action != null && inputModule.cancel.action.WasPressedThisFrame())
            Dispatch(CancelInput);
    }

    // UI 모듈과 모달 전환에서 같은 입력 프레임을 두 번 소비하지 않는다.
    private void Dispatch(Action action)
    {
        if (!isReady || quitRequested || lastInputFrame == Time.frameCount || Session == null || Session.IsBusy) return;
        lastInputFrame = Time.frameCount;
        presentation.NoteInput();
        action();
    }

    private void CancelInput()
    {
        switch (current)
        {
            case Panel.Dialog: CancelDialog(); break;
            case Panel.Slots:
            case Panel.Settings: BackToMain(); break;
        }
    }

    private void PlayCue(CommonUiCue cue)
    {
        if (commonAudio != null) commonAudio.Play(cue);
    }

    private void BackToMain()
    {
        if (current != Panel.Slots && current != Panel.Settings) return;
        OpenMain();
        PlayCue(CommonUiCue.Cancel);
    }

    private void OpenMain()
    {
        ReadSlots();
        ShowOnly(Panel.Main);
        Select(mainActions[0]);
    }

    private void SetEntranceAppearance(bool isEntering)
    {
        // 등장 중의 기본 강조는 화면에만 적용한다. 실제 선택은 입력을 푼 뒤 OpenMain에서 지정한다.
        for (int i = 0; i < mainActions.Length; i++)
        {
            if (mainActions[i].TryGetComponent<UtopiaTitleButtonFeedback>(out var feedback))
                feedback.SetEntranceAppearance(isEntering, i == 0);
        }
    }

    private void ReadSlots(bool showHint = true)
    {
        slotViews = new UtopiaSlotInfo[UtopiaSlotStore.SlotCount];
        for (int i = 0; i < slotViews.Length; i++) slotViews[i] = UtopiaSlotStore.Read(i + 1);
        bool hasRecent = slotViews.Any(slot => slot.CanLoad && slot.Data.lastPlayedUtc > 0);
        mainActions[1].interactable = hasRecent;
        if (!showHint)
        {
            continueHint.text = "";
            return;
        }

        bool hasUnreadable = slotViews.Any(slot => slot.State == UtopiaSlotState.Damaged ||
            slot.State == UtopiaSlotState.Incompatible);
        continueHint.text = hasRecent ? "" :
            hasUnreadable ? "읽을 수 있는 진행이 없습니다. 새 게임에서 파일을 확인하세요." : "이어갈 진행이 없습니다.";
    }

    private void OpenSlots()
    {
        if (current != Panel.Main) return;
        ReadSlots();
        RefreshCards();
        ShowOnly(Panel.Slots);
        slots.interactable = slots.blocksRaycasts = false;
        eventSystem.SetSelectedGameObject(null);
        slotEntrance = StartCoroutine(ShowSlots());
        PlayCue(CommonUiCue.Open);
    }

    private IEnumerator ShowSlots()
    {
        float start = Time.unscaledTime;
        float duration = (cards.Length - 1) * slotStagger + slotSeconds;
        while (Time.unscaledTime - start < duration)
        {
            for (int i = 0; i < cards.Length; i++)
            {
                float t = Mathf.Clamp01((Time.unscaledTime - start - i * slotStagger) / slotSeconds);
                ShowCard(i, 1f - Mathf.Pow(1f - t, 3f));
            }
            yield return null;
        }
        for (int i = 0; i < cards.Length; i++) ShowCard(i, 1f);
        slotEntrance = null;
        if (current == Panel.Slots)
        {
            slots.interactable = slots.blocksRaycasts = true;
            Select(cards[0].button);
        }
    }

    private void ShowCard(int index, float t)
    {
        CanvasGroup appearance = cards[index].appearance;
        appearance.alpha = t;
        ((RectTransform)appearance.transform).anchoredPosition = cardPositions[index] + Vector2.up * (slotSlide * (1f - t));
    }

    private void RefreshCards()
    {
        for (int i = 0; i < cards.Length; i++)
        {
            UtopiaSlotInfo slot = slotViews[i];
            SlotCard card = cards[i];
            card.heading.text = FileLabel(slot.Index);
            if (slot.CanLoad)
            {
                var data = slot.Data;
                card.progress.text = data.scene + " · " + UtopiaCheckpoints.Describe(data.checkpoint);
                string time = data.lastPlayedUtc == 0 ? "시작 대기" :
                    new DateTime(data.lastPlayedUtc, DateTimeKind.Utc).ToLocalTime().ToString("yyyy.MM.dd HH:mm", CultureInfo.InvariantCulture);
                long seconds = (long)data.playSeconds;
                string played = $"{seconds / 3600:00}:{seconds / 60 % 60:00}:{seconds % 60:00}";
                string label = data.completed ? "  ·  완료" : slot.State == UtopiaSlotState.Backup ? "  ·  백업" : "";
                card.details.text = played + label + "\n" + time;
            }
            else if (slot.State == UtopiaSlotState.Empty)
            {
                card.progress.text = "빈 파일";
                card.details.text = "";
            }
            else
            {
                card.progress.text = slot.State == UtopiaSlotState.Damaged ? "손상된 파일" : "호환되지 않는 파일";
                card.details.text = "파일 관리";
            }
        }
    }

    private void ChooseSlot(int index, bool playOpeningCue = true)
    {
        if (current != Panel.Slots || slotEntrance != null) return;
        rememberedSlot = index;
        UtopiaSlotInfo slot = UtopiaSlotStore.Read(index);
        if (slot.State == UtopiaSlotState.Empty)
        {
            LoadSlot(index, true, Panel.Slots);
            return;
        }

        string progress = SlotDescription(slot);
        if (slot.CanLoad)
            ShowDialog(Panel.Slots, FileLabel(index), progress, "이 파일 불러오기", () => LoadSlot(index, false, Panel.Slots),
                "파일 삭제", () => ConfirmDelete(index));
        else
            ShowDialog(Panel.Slots, FileLabel(index), progress, "파일 삭제", () => ConfirmDelete(index));
        if (playOpeningCue) PlayCue(CommonUiCue.Open);
    }

    private void ConfirmDelete(int index)
    {
        UtopiaSlotInfo slot = UtopiaSlotStore.Read(index);
        ShowDialog(Panel.Slots, FileLabel(index) + " 삭제", SlotDescription(slot) + "\n이 파일의 진행을 삭제할까요?",
            "삭제", () => DeleteSlot(index), onCancel: () =>
            {
                ShowOnly(Panel.Slots);
                ChooseSlot(index, playOpeningCue: false);
            });
        PlayCue(CommonUiCue.Open);
    }

    private void DeleteSlot(int index)
    {
        if (!UtopiaSlotStore.TryDelete(index, out string error))
        {
            ShowDialog(Panel.Slots, "삭제 실패", error, "다시 시도", () => DeleteSlot(index));
            return;
        }
        ReadSlots();
        RefreshCards();
        ShowOnly(Panel.Slots);
        Select(cards[index - 1].button);
        PlayCue(CommonUiCue.Confirm);
    }

    private void ContinueLatest()
    {
        if (current != Panel.Main) return;
        ReadSlots();
        UtopiaSlotInfo recent = slotViews.Where(slot => slot.CanLoad && slot.Data.lastPlayedUtc > 0)
            .OrderByDescending(slot => slot.Data.lastPlayedUtc).ThenBy(slot => slot.Index).FirstOrDefault();
        if (recent == null) return;
        string skipped = string.Join(", ", slotViews.Where(slot => slot.State == UtopiaSlotState.Damaged ||
            slot.State == UtopiaSlotState.Incompatible).Select(slot => FileLabel(slot.Index)));
        if (recent.State == UtopiaSlotState.Backup || skipped.Length > 0)
        {
            string text = SlotDescription(recent);
            if (skipped.Length > 0) text += "\n읽을 수 없는 파일 " + skipped;
            ShowDialog(Panel.Main, "이어하기", text, "이 파일 이어하기", () => LoadSlot(recent.Index, false, Panel.Main));
            PlayCue(CommonUiCue.Open);
            return;
        }
        LoadSlot(recent.Index, false, Panel.Main);
    }

    private static string FileLabel(int index)
    {
        return "파일 " + index.ToString("00", CultureInfo.InvariantCulture);
    }

    private static string SlotDescription(UtopiaSlotInfo info)
    {
        if (!info.CanLoad) return info.Problem ?? "빈 파일";
        string status = info.Data.scene + " · " + UtopiaCheckpoints.Describe(info.Data.checkpoint);
        if (info.Data.completed) status += "  ·  엔딩 완료";
        if (!string.IsNullOrEmpty(info.Problem)) status += "\n" + info.Problem;
        return status;
    }

    private void LoadSlot(int index, bool create, Panel returnTo)
    {
        bool started;
        string failure;
        if (create) started = Session.TryStartNew(index, out failure);
        else started = Session.TryResume(index, out failure);
        if (started)
        {
            ShowOnly(Panel.Loading);
            eventSystem.SetSelectedGameObject(null);
            PlayCue(CommonUiCue.Confirm);
        }
        else ShowLoadError(index, failure, returnTo);
    }

    private void ShowLoadError(int index, string message, Panel returnTo)
    {
        ShowDialog(returnTo, FileLabel(index) + " 불러오기", message,
            "다시 시도", () => LoadSlot(index, UtopiaSlotStore.Read(index).State == UtopiaSlotState.Empty, returnTo));
    }

    private void OpenSettings()
    {
        if (current != Panel.Main) return;
        SetSettingsDraft(UtopiaUserSettings.Current.Copy());
        ShowOnly(Panel.Settings);
        Select(volume);
        PlayCue(CommonUiCue.Open);
    }

    private void SetSettingsDraft(UtopiaUserSettings.Values values)
    {
        draft = values;
        NormalizeResolution();
        volume.SetValueWithoutNotify(draft.volume);
        sensitivity.SetValueWithoutNotify(draft.mouseMultiplier);
        RefreshSettingsText();
    }

    private void SetDraftVolume(float value)
    {
        if (current != Panel.Settings || draft == null) return;
        draft.volume = value;
        RefreshSettingsText();
    }

    private void SetDraftSensitivity(float value)
    {
        if (current != Panel.Settings || draft == null) return;
        draft.mouseMultiplier = value;
        RefreshSettingsText();
    }

    private void ToggleDisplayMode()
    {
        draft.fullscreen = !draft.fullscreen;
        NormalizeResolution();
        RefreshSettingsText();
        PlayCue(CommonUiCue.Confirm);
    }

    private void NormalizeResolution()
    {
        List<Vector2Int> modes = UtopiaUserSettings.Modes(draft.fullscreen);
        if (modes.Contains(new Vector2Int(draft.width, draft.height))) return;
        var nearest = modes.OrderBy(mode => Mathf.Abs(mode.x - draft.width) + Mathf.Abs(mode.y - draft.height)).First();
        draft.width = nearest.x;
        draft.height = nearest.y;
    }

    private void NextResolution()
    {
        List<Vector2Int> modes = UtopiaUserSettings.Modes(draft.fullscreen);
        int index = modes.IndexOf(new Vector2Int(draft.width, draft.height));
        Vector2Int mode = modes[(index + 1) % modes.Count];
        draft.width = mode.x;
        draft.height = mode.y;
        RefreshSettingsText();
        PlayCue(CommonUiCue.Confirm);
    }

    private void ToggleReducedEffects()
    {
        draft.reduceTitleEffects = !draft.reduceTitleEffects;
        RefreshSettingsText();
        PlayCue(CommonUiCue.Confirm);
    }

    private void RefreshSettingsText()
    {
        displayModeValue.text = draft.fullscreen ? "전체화면" : "창 모드";
        resolutionValue.text = draft.width + " × " + draft.height;
        reduceEffectsValue.text = draft.reduceTitleEffects ? "켬" : "끔";
        volumeValue.text = Mathf.RoundToInt(draft.volume * 100f) + "%";
        sensitivityValue.text = draft.mouseMultiplier.ToString("0.00", CultureInfo.InvariantCulture) + "×";
    }

    private void ApplySettings()
    {
        if (UtopiaUserSettings.TryApply(draft, out string error))
        {
            OpenMain();
            PlayCue(CommonUiCue.Confirm);
        }
        else ShowDialog(Panel.Settings, "설정 적용 실패", error, "다시 시도", ApplySettings);
    }

    private void ResetSettings()
    {
        SetSettingsDraft(UtopiaUserSettings.Defaults());
        PlayCue(CommonUiCue.Confirm);
    }

    private void ConfirmQuit()
    {
        if (current != Panel.Main) return;
        ShowDialog(Panel.Main, "게임 종료", "UTOPIA를 종료할까요?", "종료", Quit);
        PlayCue(CommonUiCue.Open);
    }

    private void Quit()
    {
        if (Session.IsBusy || quitRequested) return;
        quitRequested = true;
        PlayCue(CommonUiCue.Confirm);
#if UNITY_EDITOR
        UnityEditor.EditorApplication.ExitPlaymode();
#else
        Application.Quit();
#endif
    }

    private void ShowDialog(Panel from, string title, string body, string primary = null,
        Action onPrimary = null, string second = null, Action onSecond = null, Action onCancel = null)
    {
        if (current != Panel.Dialog) focusAfterFade = eventSystem.currentSelectedGameObject?.GetComponent<Button>();
        parentPanel = from;
        dialogTitle.text = title;
        dialogContent.text = body;
        accept = onPrimary;
        secondary = onSecond;
        backFromDialog = onCancel;
        primaryLabel.text = primary;
        secondaryLabel.text = second;
        cancelLabel.text = primary == null ? "확인" : "취소";
        dialogPrimary.gameObject.SetActive(onPrimary != null);
        dialogSecondary.gameObject.SetActive(onSecond != null);
        ShowOnly(Panel.Dialog);
        Select(dialogCancel);
    }

    private void DismissDialog()
    {
        if (current != Panel.Dialog) return;
        CommonUiCue cue = accept == null ? CommonUiCue.Confirm : CommonUiCue.Cancel;
        CloseDialog();
        PlayCue(cue);
    }

    private void CancelDialog()
    {
        if (current != Panel.Dialog) return;
        CloseDialog();
        PlayCue(CommonUiCue.Cancel);
    }

    private void CloseDialog()
    {
        if (backFromDialog != null)
        {
            Action reopen = backFromDialog;
            backFromDialog = null;
            reopen();
            return;
        }
        Panel restore = parentPanel;
        ShowOnly(restore);
        if (restore == Panel.Slots) Select(cards[rememberedSlot - 1].button);
        else if (restore == Panel.Settings) Select(applySettings);
        else Select(focusAfterFade != null && focusAfterFade.IsInteractable() ? focusAfterFade : mainActions[0]);
    }

    private void ShowOnly(Panel panel)
    {
        if (slotEntrance != null)
        {
            StopCoroutine(slotEntrance);
            slotEntrance = null;
            for (int i = 0; i < cards.Length; i++) ShowCard(i, 1f);
        }
        current = panel;
        SetPanel(main, panel == Panel.Main);
        SetPanel(slots, panel == Panel.Slots);
        SetPanel(settings, panel == Panel.Settings);
        SetPanel(dialog, panel == Panel.Dialog);
    }

    private static void SetPanel(CanvasGroup group, bool visible)
    {
        group.alpha = visible ? 1f : 0f;
        group.interactable = group.blocksRaycasts = visible;
        if (group.gameObject.activeSelf != visible) group.gameObject.SetActive(visible);
    }

    private void Select(Selectable item)
    {
        eventSystem.SetSelectedGameObject(null);
        if (item != null && item.IsInteractable()) eventSystem.SetSelectedGameObject(item.gameObject);
    }
}
