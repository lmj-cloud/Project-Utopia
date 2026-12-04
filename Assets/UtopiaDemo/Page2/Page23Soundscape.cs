using UnityEngine;

/// <summary>Page2와 Page3의 현재 진행 구간에 따라 각 씬의 음악, 환경음, 효과음을 재생한다.</summary>
public sealed class Page23Soundscape : MonoBehaviour
{
    [SerializeField] private Page2StoryController boxing;
    [SerializeField] private Page2AwardMemory award;
    [SerializeField] private Page3StoryController evening;
    [SerializeField] private PlayerMeleeCombat combat;
    [SerializeField] private Page2TraumaPerspective trauma;
    [SerializeField] private PlayerMovement movement;
    [SerializeField] private OfficialDialoguePlayer dialogue;
    [SerializeField] private AudioSource music;
    [SerializeField] private AudioSource ambience;
    [SerializeField] private AudioSource effects;
    [SerializeField] private AudioSource road;
    [SerializeField] private AudioClip openingMusic;
    [SerializeField] private AudioClip laterMusic;
    [SerializeField] private AudioClip memoryMusic;
    [SerializeField] private AudioClip normalAmbience;
    [SerializeField] private AudioClip alternateAmbience;
    [SerializeField] private AudioClip impact;
    [SerializeField] private AudioClip fall;
    [SerializeField] private AudioClip step;
    [SerializeField] private AudioClip propCue;
    [SerializeField] private AudioClip vehicleCue;
    [SerializeField, Range(0f, 1f)] private float musicVolume = .22f;
    [SerializeField, Range(0f, 1f)] private float ambienceVolume = .44f;
    [SerializeField, Range(0f, 1f)] private float effectsVolume = .75f;
    private Page3Stage previousEvening;
    private float nextStepTime;
    private bool hasPlayedFall;

    private void OnEnable()
    {
        if (combat != null) combat.AttackReceived += Hit;
        if (evening != null) previousEvening = evening.Stage;
    }

    private void Update()
    {
        if (boxing != null) MixBoxing();
        else if (evening != null) MixEvening();
    }

    private void MixBoxing()
    {
        bool inMatch = boxing.Stage == Page2Stage.Combat;
        bool arriving = boxing.Stage == Page2Stage.Arrival || boxing.Stage == Page2Stage.Intro;
        bool onPodium = award != null && award.IsPlaying;
        bool inMemory = onPodium && award.IsMemory;
        bool voice = dialogue != null && dialogue.IsBusy;
        AudioClip cue = arriving || inMatch ? openingMusic : null;
        if (onPodium) cue = inMemory ? memoryMusic : laterMusic;
        PlayLoop(music, cue, musicVolume * (voice ? .35f : 1f), .32f);

        // S06의 출발 신호와 관중 트랙이 재생되는 동안 관중 소리를 겹치지 않는다.
        AudioClip background = arriving || inMatch || (onPodium && !inMemory) ? normalAmbience : null;
        PlayLoop(ambience, background, ambienceVolume * (voice ? .45f : onPodium ? .45f : 1f), .65f);
        if (!hasPlayedFall && boxing.DefeatAnimationCompletedFrame >= 0)
        {
            hasPlayedFall = true;
            PlayEffect(fall, .78f);
        }
        if (boxing.Stage == Page2Stage.Arrival && movement != null && movement.IsGrounded &&
            movement.HorizontalVelocity.sqrMagnitude > 1f && Time.unscaledTime >= nextStepTime)
        {
            nextStepTime = Time.unscaledTime + .38f;
            PlayEffect(step, .42f);
        }
    }

    private void MixEvening()
    {
        Page3Stage stage = evening.Stage;
        bool driving = stage == Page3Stage.Driving;
        bool inHouse = stage == Page3Stage.WakeUp || stage == Page3Stage.MedicineTutorial ||
            stage == Page3Stage.MedicineUsing || stage == Page3Stage.SeatedAfterBlackout ||
            stage == Page3Stage.WifeDialogue || stage == Page3Stage.WifeLeavingRoom ||
            stage == Page3Stage.PlayerStandingUp || stage == Page3Stage.WalkToCarTutorial ||
            stage == Page3Stage.VehicleBoarding;
        bool voice = dialogue != null && dialogue.IsBusy;
        PlayLoop(music, driving ? laterMusic : inHouse ? openingMusic : null,
            musicVolume * (voice ? .35f : 1f), .75f);
        PlayLoop(ambience, driving ? alternateAmbience : inHouse ? normalAmbience : null,
            ambienceVolume * (driving ? .65f : .8f), .65f);
        if (road != null) PlayLoop(road, driving ? road.clip : null, ambienceVolume * .42f, .65f, true);

        if (stage == previousEvening) return;
        previousEvening = stage;
        if (stage == Page3Stage.MedicineUsing) PlayEffect(propCue, .48f);
        if (stage == Page3Stage.Driving) PlayEffect(vehicleCue, .5f);
    }

    private static void PlayLoop(AudioSource source, AudioClip clip, float volume, float fade, bool keepClip = false)
    {
        if (source == null) return;
        bool matches = clip != null && source.clip == clip;
        float target = matches && source.isPlaying ? volume : 0f;
        source.volume = Mathf.MoveTowards(source.volume, target, Time.unscaledDeltaTime / fade);
        if (source.volume > .001f) return;
        if (source.isPlaying && !matches) source.Stop();
        if (matches && source.isPlaying) return;
        if (!keepClip) source.clip = clip;
        if (clip != null) source.Play();
    }

    private void Hit(CombatHitResult result)
    {
        if (boxing.Stage != Page2Stage.Combat && (trauma == null || !trauma.IsActive)) return;
        if (result == CombatHitResult.UnblockedHit || result == CombatHitResult.Blocked)
            PlayEffect(impact, result == CombatHitResult.Blocked ? .42f : .85f);
    }

    private void PlayEffect(AudioClip clip, float gain)
    {
        if (effects != null && clip != null) effects.PlayOneShot(clip, gain * effectsVolume);
    }

    private void OnDisable()
    {
        if (combat != null) combat.AttackReceived -= Hit;
        if (music != null) music.Stop();
        if (ambience != null) ambience.Stop();
        if (effects != null) effects.Stop();
        if (road != null) road.Stop();
    }
}
