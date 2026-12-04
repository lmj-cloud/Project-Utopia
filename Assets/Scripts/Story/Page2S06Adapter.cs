using System;
using UnityEngine;
using UnityEngine.Playables;
using Unity.Cinemachine;
using Capstone.Direction;

/// <summary>S06 원본 Signal/Timeline/오디오를 실플레이어용으로 받는다. 원본의 더미 이동과 2등 확정 처리는 실행하지 않는다.</summary>
public class Page2S06Adapter : MonoBehaviour
{
    [SerializeField] private DirectionSequence sequence;
    [SerializeField] private OfficialDialoguePlayer officialDialogue;
    [SerializeField] private PlayableDirector director;
    [SerializeField] private CinemachineCamera cinematicCamera;
    [SerializeField] private Transform player;
    [SerializeField] private Transform opponent;
    [SerializeField] private AudioSource crowd;
    [SerializeField] private AudioSource starterSound;
    [SerializeField] private AudioSource approachSound;
    [SerializeField] private AudioSource ringing;
    [SerializeField] private UnityEngine.UI.Image traumaOverlay;
    [SerializeField] private PageTimelineSequence presentation;
    [SerializeField] private Page2TraumaPerspective traumaPerspective;
    private float crowdVolume;
    private bool running;
    private bool sawPlaying;
    public int SignalStep { get; private set; }
    public int StartCount { get; private set; }
    public int CompletionCount { get; private set; }
    public event Action Completed;
    public event Action Cancelled;
    public bool IsReady
    {
        get { return isActiveAndEnabled && sequence != null && director != null && director.playableAsset != null &&
            cinematicCamera != null && player != null && opponent != null && starterSound != null &&
            starterSound.clip != null && presentation != null && presentation.Director != null &&
            presentation.Director.playableAsset != null; }
    }

    private void OnEnable()
    {
        if (director != null) director.played += OriginalTimelineStarted;
    }

    private void OriginalTimelineStarted(PlayableDirector source)
    {
        if (running) sawPlaying = true;
    }

    public bool Begin()
    {
        if (!IsReady || running || CompletionCount != 0 || sequence.IsRunning) return false;
        running = true;
        SignalStep = 0;
        sawPlaying = false;
        sequence.Play();
        if (!sequence.IsRunning) { running = false; return false; }
        return true;
    }

    public void SequenceStarted()
    {
        if (!running) return;
        StartCount++;
        if (crowd != null) crowdVolume = crowd.volume;
        // Page2 전용 Timeline을 한 번만 시작해 첫 신호탄과 1인칭 전환을 맞춘다.
        if (!presentation.Begin()) { sequence.Cancel(); return; }
        // Page2의 첫 신호탄 클립과 같은 시작 프레임에 1인칭 화면을 잡는다.
        if (traumaPerspective != null) traumaPerspective.BeginImpact();
    }

    public void StarterShot()
    {
        if (!running || SignalStep != 0) return;
        SignalStep = 1;
    }
    public void BeginApproach() { if (running && SignalStep == 1) { SignalStep = 2;  } }
    public void BriefHallucination()
    {
        if (!running || SignalStep != 2) return;
        SignalStep = 3;
    }
    public void DisruptBout() { if (running && SignalStep == 3) { SignalStep = 4; } }
    public void ShowSecondPlace() { if (running && SignalStep == 4) SignalStep = 5; }

    public void SequenceCompleted()
    {
        if (!running) return;
        // Director는 정지할 때 time을 초기화할 수 있다. 마지막 Signal 수신과 정상 종료로 완료를 확인한다.
        bool valid = sawPlaying && SignalStep == 5;
        Cleanup();
        if (!valid)
        {
            if (traumaPerspective != null) traumaPerspective.Restore();
            Debug.LogError($"Page2 S06: Timeline 재생 {sawPlaying}, 마지막 수신 Signal 단계 {SignalStep}/5.", this);
            Cancelled?.Invoke();
            return;
        }
        CompletionCount++;
        Completed?.Invoke();
    }

    public void SequenceCancelled()
    {
        if (!running) return;
        if (traumaPerspective != null) traumaPerspective.Restore();
        Cleanup();
        Cancelled?.Invoke();
    }

    public void Cancel()
    {
        if (sequence != null && sequence.IsRunning) sequence.Cancel();
    }

    private void Cleanup()
    {
        running = false;
        if (presentation != null) presentation.StopVisuals();
        if (starterSound != null) starterSound.Stop();
        if (approachSound != null) approachSound.Stop();
        if (ringing != null) ringing.Stop();
        if (crowd != null) crowd.volume = crowdVolume;
        if (traumaOverlay != null) traumaOverlay.color = Color.clear;
    }

    private void OnDisable()
    {
        if (director != null) director.played -= OriginalTimelineStarted;
        Cancel();
        Cleanup();
    }
}

