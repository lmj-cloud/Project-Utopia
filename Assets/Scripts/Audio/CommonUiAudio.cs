using UnityEngine;

/// <summary>패널이나 아이템이 사라져도 유지되는 씬의 2D 효과음 출력이다.</summary>
[DisallowMultipleComponent]
public sealed class CommonUiAudio : MonoBehaviour
{
    [SerializeField] private AudioSource source;
    [SerializeField] private CommonSoundClips clips;

    public void Play(CommonUiCue cue)
    {
        if (!isActiveAndEnabled || source == null || !source.isActiveAndEnabled || clips == null) return;
        AudioClip clip = clips.GetUiClip(cue);
        if (clip != null) source.PlayOneShot(clip);
    }
}
