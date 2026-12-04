using UnityEngine;
using System.Collections;
using Capstone.Direction.Workspace.S13;

/// <summary>장교 안내 완료 후 기존 F 상호작용으로 원본 S13만 시작하고 정상 종료를 인계한다.</summary>
public class Page4S13Adapter : MonoBehaviour
{
    [SerializeField] private Page4StoryController story;
    [SerializeField] private InteractableObject exitInteraction;
    [SerializeField] private S13EndingAdapter ending;
    [SerializeField] private OfficialDialoguePlayer officialDialogue;
    [SerializeField] private PageTimelineSequence departureTimeline;
    [SerializeField] private Animator exitReactionAnimator;
    [SerializeField] private AudioSource departureAlarm;
    private readonly StoryNod exitNod = new StoryNod();
    private bool asked;
    private bool answered;
    private bool resolved;
    private bool started;
    private bool completed;
    public int StartCount { get; private set; }
    public int CompletionCount { get; private set; }
    public S13EndingSequence Sequence { get { return ending.target; } }
    private void OnEnable()
    {
        if (ending != null)
        {
            ending.onEndingRequested.AddListener(Finished);
            ending.target.onCancelled.AddListener(Cancelled);
            ending.target.onStarted.AddListener(PlayAlarm);
        }
    }
    private void Update()
    {
        RefreshExitAvailability();
    }

    internal void RefreshExitAvailability()
    {
        if (exitInteraction != null) exitInteraction.enabled = !started && story.CanUseExit;
    }

    internal bool IsExitInReach(PlayerInteraction interaction)
    {
        return Sequence.InRange && interaction != null && exitInteraction != null &&
            exitInteraction.TryGetComponent(out Collider target) && interaction.IsObjectInReach(target);
    }

    public void UseExit()
    {
        if (started || completed || !story.CanUseExit || !exitInteraction.IsExternalInteractionPending ||
            !ending.target.InRange) { exitInteraction.CancelExternalInteraction(); return; }
        if (!story.TryBeginS13()) { exitInteraction.CancelExternalInteraction(); return; }
        started = true;
        StartCoroutine(DepartureDialogue());
    }
    private IEnumerator DepartureDialogue()
    {
        // F 성공 안내의 Hide 완료 뒤에만 컷씬 UI 잠금과 대화를 시작한다.
        yield return story.WaitForExitTutorial();
        if (story.Stage != Page4Stage.S13Starting) { Cancelled(); yield break; }
        if (!asked)
        {
            yield return officialDialogue.Play(16, true, 0, 1, this, DialogueProgressMode.Manual);
            if (!officialDialogue.LastCompleted) { Cancelled(); yield break; }
            asked = true;
            yield return exitNod.Play(exitReactionAnimator);
        }
        if (!answered)
        {
            yield return officialDialogue.Play(16, true, 1, 1, this, DialogueProgressMode.Manual);
            if (!officialDialogue.LastCompleted) { Cancelled(); yield break; }
            answered = true;
        }
        if (!resolved)
        {
            yield return officialDialogue.Play(16, true, 2, 1, this, DialogueProgressMode.Manual);
            if (!officialDialogue.LastCompleted) { Cancelled(); yield break; }
            resolved = true;
        }
        yield return null;
        BeginOriginalEnding();
    }
    private void BeginOriginalEnding()
    {
        if (!isActiveAndEnabled || story.Stage != Page4Stage.S13Starting) { Cancelled(); return; }
        ending.target.enabled = true;
        if (!ending.TryStartFromExit()) { Cancelled(); return; }
        StartCount++;
        story.S13Started();
    }
    private void Finished()
    {
        if (!started || completed || !ending.target.Completed || ending.target.CompletionCount != 1 ||
            !ending.target.WhiteHeld || !ending.endingState.whiteCovered) return;
        completed = true;
        if (departureAlarm != null) departureAlarm.Stop();
        CompletionCount++;
        exitInteraction.CompleteExternalInteraction();
        story.S13Ready();
    }
    public void ReleaseWhite()
    {
        if (completed) ending.ReleaseWhiteAfterHostReady();
    }
    private void PlayAlarm()
    {
        if (started && !completed && departureAlarm != null) departureAlarm.Play();
    }

    private void LateUpdate()
    {
        exitNod.Apply();
    }

    private void Cancelled()
    {
        if (!started || completed) return;
        started = false;
        exitNod.Clear();
        if (departureAlarm != null) departureAlarm.Stop();
        if (officialDialogue != null) officialDialogue.CancelOwned(this);
        exitInteraction.CancelExternalInteraction();
        story.S13Cancelled();
    }
    private void OnDisable()
    {
        if (departureTimeline != null) departureTimeline.Cancel();
        exitNod.Clear();
        if (departureAlarm != null) departureAlarm.Stop();
        if (officialDialogue != null) officialDialogue.CancelOwned(this);
        if (ending == null) return;
        ending.onEndingRequested.RemoveListener(Finished);
        ending.target.onCancelled.RemoveListener(Cancelled);
        ending.target.onStarted.RemoveListener(PlayAlarm);
        if (ending.target.Active) ending.Cancel();
    }
}
