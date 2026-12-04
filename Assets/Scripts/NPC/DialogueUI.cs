using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// 대사에 사용할 화자 이름과 표시 정보를 보관한다.
/// </summary>
public enum DialogueSpeaker { NPC = 0, Player = 1, Narration = 2, Internal = 3 }
public enum DialogueProgressMode { Manual = 0, Auto = 1 }

/// <summary>
/// 대사 타이핑과 Space·좌클릭 진행, 화자 표시 및 대화 완료·취소 콜백을 관리한다.
/// </summary>
public class DialogueUI : MonoBehaviour
{
    [Header("UI References")]
    [SerializeField] private GameObject dialoguePanel;
    [SerializeField] private TMP_Text dialogueText;
    [SerializeField] private TMP_Text speakerNameText;
    [Header("Speaker")]
    [SerializeField] private string playerName = "플레이어";
    [Header("Speaker Name Colors")]
    [SerializeField] private Color playerNameColor = Color.white;
    [SerializeField] private Color sonNameColor = new Color32(0, 52, 255, 255);
    [SerializeField] private Color daughterNameColor = new Color32(255, 0, 255, 255);
    [SerializeField] private Color wifeNameColor = new Color32(131, 56, 236, 255);
    [SerializeField] private Color officerNameColor = new Color32(6, 255, 165, 255);
    [SerializeField] private Color otherNameColor = new Color32(57, 255, 20, 255);

    [Header("Typewriter Settings")]
    [SerializeField, Min(1f)] private float charactersPerSecond = 30f;
    [SerializeField] private bool fitLongCards;
    private float defaultLineSpacing;

    [Header("Dialogue Advance Timing")]
    [SerializeField, Min(0f)] private float autoAdvanceDelay = 2f;
    [SerializeField] private bool allowAutoAdvance = true;

    [Header("Per-dialogue Auto Reading")]
    [SerializeField, Min(0f)] private float autoReadBaseDelay = 1.5f;
    [SerializeField, Min(0f)] private float autoReadSecondsPerCharacter = .04f;
    [SerializeField] private bool useLengthBasedReadingByDefault;
    [Tooltip("진행 방식만 바꾸고 기존 UI의 읽기 시간 규칙은 유지합니다.")]
    [SerializeField] private bool separateProgressModeFromReadingTiming;
    [SerializeField, Min(0f)] private float autoReadMaximumDelay;
    private bool currentAutoAdvance;
    private bool currentManualAdvance;
    private bool allowAfterPlayerDeath;
    public bool CanContinueAfterPlayerDeath => IsOpen && currentAutoAdvance && !currentManualAdvance && allowAfterPlayerDeath;
    private int manualClosedFrame = -1;
    public bool WasManualClosedThisFrame => manualClosedFrame == Time.frameCount;
    private bool lengthBasedReading;
    private float currentReadDelayMultiplier = 1f;
    private Func<int, IEnumerator> beforeNextLine;
    private Coroutine lineTransitionRoutine;
    private int dialogueRevision;
    public event Action<int> LineCompleted;
    private float lineDisplayedAt = -1f;
    private int inputFrame = -1;
    private int processedFrame = -1;
    private int advanceRequestedFrame = -1;
    private bool wasTypingOnAdvanceRequest;
    private bool isAdvanceInputHeld;
    private bool isWaitingForAutoReadRelease;

    private Coroutine typingCoroutine;
    private string[] lines;
    private string[] speakerNames;
    private DialogueSpeaker[] sequenceSpeakers;
    public event Action<DialogueSpeaker> SpeakerChanged;
    private int lineIndex;
    private int openedFrame = -1;
    private int closedFrame = -1;
    private bool isTyping;
    private bool isOpen;
    private Action completedCallback;
    private Action cancelledCallback;

    public bool IsOpen => isOpen;
    public DialogueSpeaker CurrentSpeaker => isOpen && sequenceSpeakers != null
        ? sequenceSpeakers[lineIndex] : DialogueSpeaker.NPC;
    private bool HasVisibleDialogue => IsOpen && isActiveAndEnabled &&
        dialoguePanel != null && dialoguePanel.activeInHierarchy;
    // 진행 방식과 게임플레이 잠금은 별개다. Auto는 차단 여부와 관계없이 입력을 받지 않는다.
    public bool CanReceiveAdvanceInput => HasVisibleDialogue && currentManualAdvance;
    private bool blocksGameplay = true;
    private int blockingClosedFrame = -1;
    public bool BlocksGameplay => isOpen && blocksGameplay;
    public bool WasBlockingClosedThisFrame => blockingClosedFrame == Time.frameCount;
    public event Action<int, string, string> LinePresented;
    public bool WasClosedThisFrame => closedFrame == Time.frameCount;
    public bool IsReady => isActiveAndEnabled && dialoguePanel != null && dialogueText != null;

    /// <summary>
    /// 다른 실행 로직이 시작되기 전에 필요한 참조와 초기 상태를 준비한다.
    /// </summary>
    private void Awake()
    {
        if (dialoguePanel != null) dialoguePanel.SetActive(false);
        if (dialogueText != null)
        {
            defaultLineSpacing = dialogueText.lineSpacing;
            dialogueText.text = string.Empty;
        }
        if (speakerNameText != null) speakerNameText.text = string.Empty;
        ResetAdvanceState();
    }

    // 기존 NPCDialogue나 Inspector의 UnityEvent에서도 호출할 수 있는 메서드.
    /// <summary>
    /// 기존 대사 열기 호출을 현재 대화 시퀀스 요청 경로로 전달한다.
    /// </summary>
    public void OpenDialogue(string text)
    {
        TryOpenSequence(new[] { text }, null, null);
    }

    /// <summary>
    /// 표시 참조와 대사·화자 정보를 확인하고 완료·취소 콜백을 가진 대화 시퀀스를 연다.
    /// </summary>
    public bool TryOpenSequence(string[] dialogueLines, Action onCompleted, Action onCancelled)
        => TryOpenSequence(dialogueLines, null, null, DialogueSpeaker.Player, onCompleted, onCancelled);

    /// <summary>
    /// 표시 참조와 대사·화자 정보를 확인하고 완료·취소 콜백을 가진 대화 시퀀스를 연다.
    /// </summary>
    public bool TryOpenSequence(string[] dialogueLines, DialogueSpeaker[] speakers, string npcName, Action onCompleted, Action onCancelled, DialogueProgressMode? progressMode = null)
        => TryOpenSequence(dialogueLines, speakers, npcName, DialogueSpeaker.NPC, onCompleted, onCancelled, progressMode: progressMode);

    /// <summary>
    /// 표시 참조와 대사·화자 정보를 확인하고 완료·취소 콜백을 가진 대화 시퀀스를 연다.
    /// </summary>
    public bool TryOpenNamedSequence(string[] dialogueLines, string[] names, bool blockInput, Action onCompleted, Action onCancelled, DialogueSpeaker[] speakers = null, DialogueProgressMode? progressMode = null, Func<int, IEnumerator> lineTransition = null, float autoReadDelayMultiplier = 1f, bool playAfterPlayerDeath = false)
    {
        return TryOpenSequence(dialogueLines, speakers, null, DialogueSpeaker.NPC, onCompleted, onCancelled,
            names, blockInput, progressMode, lineTransition, autoReadDelayMultiplier, playAfterPlayerDeath);
    }
    private bool TryOpenSequence(string[] dialogueLines, DialogueSpeaker[] speakers, string npcName,
        DialogueSpeaker defaultSpeaker, Action onCompleted, Action onCancelled, string[] names = null, bool blockInput = true, DialogueProgressMode? progressMode = null, Func<int, IEnumerator> lineTransition = null, float autoReadDelayMultiplier = 1f,
        bool playAfterPlayerDeath = false)
    {
        if (!IsReady || IsOpen || dialogueLines == null) return false;
        List<string> validLines = new();
        List<string> validNames = new();
        List<DialogueSpeaker> validSpeakers = new List<DialogueSpeaker>();
        // 원본 인덱스로 화자를 찾은 뒤 문장과 이름을 함께 거른다.
        for (int i = 0; i < dialogueLines.Length; i++)
        {
            if (string.IsNullOrWhiteSpace(dialogueLines[i])) continue;
            DialogueSpeaker speaker = speakers != null && i < speakers.Length ? speakers[i] : defaultSpeaker;
            string displayName = speaker == DialogueSpeaker.Player ? playerName : npcName;
            if (names != null && i < names.Length) displayName = names[i];
            validLines.Add(dialogueLines[i]);
            validSpeakers.Add(speaker);
            validNames.Add(string.IsNullOrWhiteSpace(displayName)
                ? speaker == DialogueSpeaker.Player ? "플레이어" : "NPC" : displayName.Trim());
        }
        if (validLines.Count == 0) return false;

        ResetAdvanceState();
        dialogueRevision++;
        // 명시된 구간만 Manual/Auto를 강제한다. 미지정 호출은 이전 혼합/자동 설정을 보존한다.
        currentManualAdvance = progressMode.HasValue ? progressMode.Value == DialogueProgressMode.Manual : blockInput;
        currentAutoAdvance = progressMode.HasValue ? progressMode.Value == DialogueProgressMode.Auto : !blockInput || allowAutoAdvance;
        lengthBasedReading = useLengthBasedReadingByDefault;
        if (!separateProgressModeFromReadingTiming && progressMode.HasValue)
            lengthBasedReading = progressMode.Value == DialogueProgressMode.Auto;
        currentReadDelayMultiplier = Mathf.Max(0f, autoReadDelayMultiplier);
        beforeNextLine = lineTransition;
        allowAfterPlayerDeath = playAfterPlayerDeath;
        lines = validLines.ToArray();
        speakerNames = validNames.ToArray();
        sequenceSpeakers = validSpeakers.ToArray();
        lineIndex = 0;
        completedCallback = onCompleted;
        cancelledCallback = onCancelled;
        isOpen = true;
        blocksGameplay = blockInput;
        openedFrame = Time.frameCount;
        dialoguePanel.SetActive(true);
        ShowCurrentLine();
        return true;
    }

    /// <summary>
    /// PlayerController에서 같은 프레임에 감지한 Space·좌클릭 입력을 받는다.
    /// </summary>
    public void SetAdvanceInput(bool pressed, bool held, bool released)
    {
        if (!CanReceiveAdvanceInput || Time.frameCount <= openedFrame || WasClosedThisFrame) return;

        inputFrame = Time.frameCount;
        isAdvanceInputHeld = held && !released;
        if (pressed) AdvanceDialogue();
    }

    /// <summary>
    /// 현재 누름을 기록해 키보드·마우스와 UnityEvent 요청을 한 프레임에 한 번 처리한다.
    /// </summary>
    public void AdvanceDialogue()
    {
        int frame = Time.frameCount;
        if (!CanReceiveAdvanceInput || frame <= openedFrame || WasClosedThisFrame ||
            lineTransitionRoutine != null || processedFrame == frame || advanceRequestedFrame == frame) return;

        advanceRequestedFrame = frame;
        // Update에서 받은 누름은 LateUpdate 전에 타이핑이 자연히 끝나더라도 이 줄의 요청이다.
        wasTypingOnAdvanceRequest = isTyping;
    }

    /// <summary>
    /// 현재 프레임의 누름을 한 번 처리하고, 자동 대사의 읽기 시간이 끝났는지 검사한다.
    /// </summary>
    private void LateUpdate()
    {
        int frame = Time.frameCount;
        if (!HasVisibleDialogue || lineTransitionRoutine != null || frame <= openedFrame ||
            WasClosedThisFrame || processedFrame == frame) return;

        processedFrame = frame;
        float now = Time.unscaledTime;
        bool isHeld = inputFrame == frame && isAdvanceInputHeld;
        if (currentAutoAdvance && !isHeld && isWaitingForAutoReadRelease)
        {
            // 수동 진행과 자동 진행을 함께 사용하는 대사는 입력 해제 후부터 다시 읽기 시간을 준다.
            isWaitingForAutoReadRelease = false;
            if (!isTyping) lineDisplayedAt = now;
        }

        if (advanceRequestedFrame == frame)
        {
            if (currentAutoAdvance && isHeld) isWaitingForAutoReadRelease = true;
            if (wasTypingOnAdvanceRequest)
            {
                if (isTyping) CompleteCurrentLine();
                return;
            }

            AdvanceCurrentLine();
            return;
        }

        if (currentAutoAdvance && !isHeld && !isTyping &&
            lineDisplayedAt >= 0f && now - lineDisplayedAt >= CurrentReadDelay())
        {
            AdvanceCurrentLine();
        }
    }

    /// <summary>
    /// 타이핑이 끝난 줄을 넘기고 마지막 줄이면 대화 완료를 처리한다.
    /// </summary>
    private void AdvanceCurrentLine()
    {
        int revision = dialogueRevision;
        LineCompleted?.Invoke(lineIndex);
        if (!IsOpen || lines == null || revision != dialogueRevision) return;
        int next = lineIndex + 1;
        if (next < lines.Length && beforeNextLine != null)
        {
            // Manual/Auto 모두 같은 카메라 전환 완료를 기다린 뒤 다음 문장을 표시한다.
            lineTransitionRoutine = StartCoroutine(AdvanceAfterTransition(next, dialogueRevision));
            return;
        }
        lineIndex = next;
        if (lineIndex >= lines.Length) CloseDialogue();
        else ShowCurrentLine();
    }

    private float CurrentReadDelay()
    {
        if (!lengthBasedReading) return Mathf.Max(0f, autoAdvanceDelay) * currentReadDelayMultiplier;
        float delay = autoReadBaseDelay + autoReadSecondsPerCharacter * dialogueText.textInfo.characterCount;
        if (autoReadMaximumDelay > 0f) delay = Mathf.Min(delay, autoReadMaximumDelay);
        return delay * currentReadDelayMultiplier;
    }
    private IEnumerator AdvanceAfterTransition(int next, int revision)
    {
        yield return beforeNextLine(next);
        if (!IsOpen || revision != dialogueRevision) yield break;
        lineTransitionRoutine = null;
        lineIndex = next;
        ShowCurrentLine();
    }
    private void CancelLineTransition()
    {
        dialogueRevision++;
        if (lineTransitionRoutine != null) StopCoroutine(lineTransitionRoutine);
        lineTransitionRoutine = null;
        beforeNextLine = null;
    }

    /// <summary>
    /// 진행 중 타이핑을 끝내 현재 줄 전체를 표시한다.
    /// </summary>
    private void CompleteCurrentLine()
    {
        StopTyping();
        dialogueText.maxVisibleCharacters = int.MaxValue;
        lineDisplayedAt = Time.unscaledTime;
    }

    /// <summary>
    /// 대화가 새로 열리거나 종료될 때 이전 입력과 읽기 시간을 초기화한다.
    /// </summary>
    private void ResetAdvanceState()
    {
        lineDisplayedAt = -1f;
        inputFrame = -1;
        advanceRequestedFrame = -1;
        wasTypingOnAdvanceRequest = false;
        isAdvanceInputHeld = false;
        isWaitingForAutoReadRelease = false;
    }

    // 마지막 문장을 넘긴 경우만 정상 완료이고 중간 닫기는 취소다.
    /// <summary>
    /// 현재 대화 시퀀스의 정상 종료를 요청한다.
    /// </summary>
    public void CloseDialogue() => FinishDialogue(lines != null && lineIndex >= lines.Length);
    /// <summary>
    /// 현재 대화를 취소 종료하여 완료와 구분된 콜백을 전달한다.
    /// </summary>
    public void CancelDialogue() => FinishDialogue(false);

    /// <summary>
    /// 괄호 지시문과 별칭을 포함한 화자 이름으로 이름칸 색상을 선택한다.
    /// </summary>
    private Color GetSpeakerNameColor(string displayName, DialogueSpeaker speaker)
    {
        string label = string.IsNullOrWhiteSpace(displayName) ? "" : displayName.Trim().ToLowerInvariant();
        if (speaker == DialogueSpeaker.Player || speaker == DialogueSpeaker.Narration || label.Contains("주인공") || label.Contains("플레이어") ||
            label == "나" || label.StartsWith("나(") || label.StartsWith("player") || label.StartsWith("protagonist"))
            return playerNameColor;
        if (label.Contains("아들") || label.StartsWith("son")) return sonNameColor;
        if (label.Contains("딸") || label.StartsWith("daughter")) return daughterNameColor;
        if (label.Contains("아내") || label.Contains("와이프") || label.StartsWith("wife")) return wifeNameColor;
        if (label.Contains("장교") || label.StartsWith("officer")) return officerNameColor;
        return otherNameColor;
    }

    /// <summary>현재 줄과 화자 표시를 설정하고 대사 타이핑을 시작한다.</summary>
    private void ShowCurrentLine()
    {
        StopTyping();
        lineDisplayedAt = -1f;
        // 문장이 바뀔 때 같은 인덱스의 화자 이름도 바로 갱신한다.
        if (speakerNameText != null)
        {
            speakerNameText.text = speakerNames[lineIndex];
            speakerNameText.color = GetSpeakerNameColor(speakerNames[lineIndex], sequenceSpeakers[lineIndex]);
        }
        // 타이핑 완성 여부와 관계없이 현재 문장의 실제 발언자를 알린다.
        SpeakerChanged?.Invoke(sequenceSpeakers[lineIndex]);
        // 화자 이벤트가 대화를 즉시 취소하면 정리된 대사 배열을 다시 읽지 않는다.
        if (!isOpen || lines == null) return;
        dialogueText.text = lines[lineIndex];
        FitLongCard();
        LinePresented?.Invoke(lineIndex, speakerNames[lineIndex], lines[lineIndex]);
        dialogueText.maxVisibleCharacters = 0;
        dialogueText.ForceMeshUpdate();
        int characterCount = dialogueText.textInfo.characterCount;
        if (characterCount == 0)
        {
            CompleteCurrentLine();
            return;
        }
        isTyping = true;
        typingCoroutine = StartCoroutine(TypeText(characterCount));
    }

    private void FitLongCard()
    {
        if (!fitLongCards) return;
        dialogueText.lineSpacing = defaultLineSpacing;
        Rect bounds = dialogueText.rectTransform.rect;
        // 글자 크기와 줄바꿈 폭은 유지하고 마지막 줄과 그림자가 화면 안에 들어오는 데 필요한 만큼만 줄 간격을 줄인다.
        float availableHeight = bounds.height - 4f;
        float height = dialogueText.GetPreferredValues(dialogueText.text, bounds.width, 0f).y;
        if (availableHeight <= 0f || height <= availableHeight) return;

        const float probeSpacing = 12f;
        dialogueText.lineSpacing = defaultLineSpacing - probeSpacing;
        float compactHeight = dialogueText.GetPreferredValues(dialogueText.text, bounds.width, 0f).y;
        float measuredEffect = height - compactHeight;
        if (measuredEffect <= .01f) dialogueText.lineSpacing = defaultLineSpacing;
        else dialogueText.lineSpacing = defaultLineSpacing - (height - availableHeight) * probeSpacing / measuredEffect;
    }

    /// <summary>
    /// 시간에 따라 표시 문자 수를 늘려 대사 타이핑을 진행한다.
    /// </summary>
    private IEnumerator TypeText(int characterCount)
    {
        float visibleCharacters = 0f;
        while (visibleCharacters < characterCount)
        {
            visibleCharacters += Mathf.Max(1f, charactersPerSecond) * Time.unscaledDeltaTime;
            dialogueText.maxVisibleCharacters = Mathf.Min(characterCount, (int)visibleCharacters);
            if (visibleCharacters >= characterCount) break;
            yield return null;
        }
        dialogueText.maxVisibleCharacters = int.MaxValue;
        isTyping = false;
        typingCoroutine = null;
        lineDisplayedAt = Time.unscaledTime;
    }

    /// <summary>
    /// 남아 있는 대사 타이핑 Coroutine을 중단하고 참조를 해제한다.
    /// </summary>
    private void StopTyping()
    {
        if (typingCoroutine != null) StopCoroutine(typingCoroutine);
        typingCoroutine = null;
        isTyping = false;
    }

    /// <summary>
    /// 대화 표시·입력을 정리하고 해당 종료 종류에 맞는 콜백을 한 번 전달한다.
    /// </summary>
    private void FinishDialogue(bool completed)
    {
        if (!IsOpen) return;
        // 입력·타이머·표시를 먼저 정리해 완료 콜백에서 연 새 대화를 지우지 않는다.
        Action callback = completed ? completedCallback : cancelledCallback;
        completedCallback = null;
        cancelledCallback = null;
        CancelLineTransition();
        StopTyping();
        ResetAdvanceState();
        isOpen = false;
        allowAfterPlayerDeath = false;
        if (blocksGameplay) blockingClosedFrame = Time.frameCount;
        if (currentManualAdvance) manualClosedFrame = Time.frameCount;
        currentManualAdvance = false;
        closedFrame = Time.frameCount;
        lines = null;
        speakerNames = null;
        sequenceSpeakers = null;
        if (speakerNameText != null) speakerNameText.text = string.Empty;
        if (dialogueText != null) dialogueText.text = string.Empty;
        if (dialoguePanel != null) dialoguePanel.SetActive(false);
        // 먼저 UI를 정리한 뒤, 이 대화에만 연결된 완료 동작을 실행한다.
        callback?.Invoke();
    }

    /// <summary>
    /// 비활성화 시 이 컴포넌트가 남긴 진행 상태나 이벤트 연결을 정리한다.
    /// </summary>
    private void OnDisable()
    {
        CancelDialogue();
        ResetAdvanceState();
    }
}
