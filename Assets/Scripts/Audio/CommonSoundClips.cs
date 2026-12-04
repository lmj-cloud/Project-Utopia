using UnityEngine;

public enum FootstepSurface
{
    Unknown,
    Wood,
    Concrete,
    GrassOrDirt,
    Metal
}

public enum CommonUiCue
{
    Open,
    TutorialClose,
    Confirm,
    Cancel,
    Pickup
}

/// <summary>공통 효과음에 사용하는 기존 AudioClip 참조를 보관한다.</summary>
public sealed class CommonSoundClips : ScriptableObject
{
    [Header("발소리")]
    [SerializeField] private AudioClip woodWalk;
    [SerializeField] private AudioClip concreteWalk;
    [SerializeField] private AudioClip concreteRun;
    [SerializeField] private AudioClip grassWalk;
    [SerializeField] private AudioClip metalWalk;

    [Header("UI 및 아이템")]
    [SerializeField] private AudioClip uiOpen;
    [SerializeField] private AudioClip tutorialClose;
    [SerializeField] private AudioClip uiConfirm;
    [SerializeField] private AudioClip uiCancel;
    [SerializeField] private AudioClip pickup;

    public AudioClip GetFootstep(FootstepSurface surface, bool isRunning)
    {
        switch (surface)
        {
            case FootstepSurface.Wood: return woodWalk;
            case FootstepSurface.Concrete:
                if (isRunning) return concreteRun;
                return concreteWalk;
            case FootstepSurface.GrassOrDirt: return grassWalk;
            case FootstepSurface.Metal: return metalWalk;
            default: return null;
        }
    }

    public AudioClip GetUiClip(CommonUiCue cue)
    {
        switch (cue)
        {
            case CommonUiCue.Open: return uiOpen;
            case CommonUiCue.TutorialClose: return tutorialClose;
            case CommonUiCue.Confirm: return uiConfirm;
            case CommonUiCue.Cancel: return uiCancel;
            case CommonUiCue.Pickup: return pickup;
            default: return null;
        }
    }
}
