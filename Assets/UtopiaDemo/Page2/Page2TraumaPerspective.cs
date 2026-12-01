using UnityEngine;
using Unity.Cinemachine;

/// <summary>Page2의 출발 신호 이후 1인칭 피격, 슬로우와 넉다운 시야를 담당한다.</summary>
[DefaultExecutionOrder(200)]
public sealed class Page2TraumaPerspective : MonoBehaviour
{
    [SerializeField] private PlayerCameraController playerCamera;
    [SerializeField] private PlayerStatus health;
    [SerializeField] private Transform head;
    [SerializeField] private Transform playerRoot;
    [SerializeField] private Animator opponentAnimator;
    [SerializeField] private CinemachineBrain brain;
    [SerializeField] private CinemachineCamera firstPersonCamera;
    [SerializeField] private Renderer[] occludingRenderers = new Renderer[0];
    [SerializeField, HideInInspector] private AudioSource tinnitus;
    [SerializeField] private PlayerMeleeCombat melee;
    [SerializeField] private Page2ConsciousnessFade consciousness;
    [Header("피격과 쓰러짐의 속도")]
    [SerializeField] private AudioSource[] slowedAudio = new AudioSource[0];
    [SerializeField, Range(.05f, 1f)] private float hitTimeScale = .25f;
    [SerializeField, Min(.1f)] private float hitSlowSeconds = .85f;
    [SerializeField, Range(.1f, 1f)] private float hitAudioPitch = .5f;
    [SerializeField, Range(.05f, 1f)] private float fallTimeScale = .45f;
    [SerializeField, Min(.1f)] private float ceilingTurnSeconds = 1.8f;
    [SerializeField, Min(0f)] private float fallBackDistance = .85f;
    [SerializeField, Min(.05f)] private float fallenEyeHeight = .2f;
    private float originalTimeScale, originalFixedStep, hitBeganAt;
    private float[] originalPitches;
    private bool hitSlowing;
    public int SlowPulseCount { get; private set; }
    private bool[] renderingWasOff;
    private bool active;
    private bool falling;
    private int cameraOverride = -1;
    private float fallBeganAt, fallTurnDuration, faceFocusBeganAt;
    private Transform opponentHead;
    private Quaternion initialHeadRotation, initialViewRotation;
    private Vector3 savedPosition;
    private Quaternion savedRotation;
    private bool savedCameraEnabled;
    private Quaternion fallViewRotation;
    private Vector3 fallStartPosition, fallForward;
    private float fallEndHeight;
    public int AcceptedHitCount { get; private set; }
    public bool IsActive => active;
    public bool IsFalling => falling;
    public float CurrentGain => tinnitus != null && tinnitus.isPlaying ? tinnitus.volume : 0f;

    public void BeginImpact()
    {
        if (active || head == null || playerRoot == null || brain == null || firstPersonCamera == null ||
            health == null || playerCamera == null) return;
        // 복싱 피격은 IsStoryFirstPerson 상태에서 거부된다. 게임플레이 시점 모드를 바꾸지 않고
        // 기준점 잠금과 Cinemachine 출력만 소유하여 실제 복싱 전투의 피격 계약을 보존한다.
        playerCamera.AcquireTargetControl(this);
        savedPosition = firstPersonCamera.transform.position;
        savedRotation = firstPersonCamera.transform.rotation;
        savedCameraEnabled = firstPersonCamera.enabled;
        renderingWasOff = new bool[occludingRenderers.Length];
        for (int i = 0; i < occludingRenderers.Length; i++)
        {
            if (occludingRenderers[i] == null) continue;
            renderingWasOff[i] = occludingRenderers[i].forceRenderingOff;
            occludingRenderers[i].forceRenderingOff = true;
        }
        initialHeadRotation = head.rotation;
        initialViewRotation = Quaternion.LookRotation(playerRoot.forward, Vector3.up);
        opponentHead = null;
        if (opponentAnimator != null && opponentAnimator.isHuman)
            opponentHead = opponentAnimator.GetBoneTransform(HumanBodyBones.Head);
        active = true;
        falling = false;
        originalTimeScale = Time.timeScale;
        originalFixedStep = Time.fixedDeltaTime;
        originalPitches = new float[slowedAudio.Length];
        for (int i = 0; i < slowedAudio.Length; i++)
            if (slowedAudio[i] != null) originalPitches[i] = slowedAudio[i].pitch;
        SlowPulseCount = 0;
        hitSlowing = false;
        AcceptedHitCount = 0;
        // 기존 체력바가 읽는 실제 체력이다. 별도의 가짜 UI 수치를 만들지 않는다.
        var state = health.CaptureStatus();
        state.health = health.MaxHealth;
        health.RestoreStatus(state);
        if (melee != null) melee.AttackReceived += ReceivedHit;
        firstPersonCamera.enabled = true;
        ApplyView();
    }

    public void BeginFall(float seconds)
    {
        if (!active || falling) return;
        falling = true;
        fallBeganAt = Time.unscaledTime;
        fallTurnDuration = Mathf.Max(.1f, Mathf.Min(ceilingTurnSeconds, seconds));
        fallStartPosition = firstPersonCamera.transform.position;
        fallViewRotation = firstPersonCamera.transform.rotation;
        // 직전 출력의 수평 방향을 저장해야 상대가 움직이거나 전신 모션이 돌아도 뒤로 넘어진다.
        fallForward = Vector3.ProjectOnPlane(fallViewRotation * Vector3.forward, Vector3.up);
        if (fallForward.sqrMagnitude < .0001f) fallForward = playerRoot.forward;
        fallForward.Normalize();
        fallEndHeight = Mathf.Min(fallStartPosition.y, playerRoot.position.y + fallenEyeHeight);
    }

    private void ReceivedHit(CombatHitResult result)
    {
        if (!active || falling || health.IsDead ||
            (result != CombatHitResult.UnblockedHit && result != CombatHitResult.Blocked)) return;
        AcceptedHitCount++;
        if (AcceptedHitCount == 2) faceFocusBeganAt = Time.unscaledTime;
        // 체력 0 이벤트가 동기 호출되기 전에 네 번째 충격도 기록한다.
        hitBeganAt = Time.unscaledTime;
        hitSlowing = true;
        SlowPulseCount++;
        float target = health.MaxHealth * Mathf.Clamp01(1f - AcceptedHitCount / 4f);
        // 기존 AI 타격이 먼저 준 피해를 포함하여 이번 한 번의 최종 피해를 25로 맞춘다.
        // TakeDamage는 AttackReceived를 발생시키지 않으므로 재귀 타격은 생기지 않는다.
        if (health.CurrentHealth > target) health.TakeDamage(health.CurrentHealth - target);
        else if (target > health.CurrentHealth) health.Heal(target - health.CurrentHealth);
    }

    private void LateUpdate()
    {
        if (!active) return;
        if (head == null || playerRoot == null || brain == null || firstPersonCamera == null)
        {
            Restore();
            return;
        }
        ApplySlowMotion();
        if (falling && consciousness != null) consciousness.Apply(Time.unscaledTime - fallBeganAt);
        ApplyView();
    }

    private void ApplyView()
    {
        // 초반에는 실제 피격 자세를 따르고, 두 번째 피격부터 시선을 상대 얼굴로 모은다.
        Quaternion motion = head.rotation * Quaternion.Inverse(initialHeadRotation);
        Quaternion view = motion * initialViewRotation;
        Vector3 eye = head.position + view * new Vector3(0f, .035f, .12f);
        if (falling)
        {
            float t = Mathf.SmoothStep(0f, 1f, (Time.unscaledTime - fallBeganAt) / fallTurnDuration);
            float angle = t * Mathf.PI * .5f;
            eye = fallStartPosition - fallForward * (fallBackDistance * Mathf.Sin(angle));
            eye.y = Mathf.Lerp(fallEndHeight, fallStartPosition.y, Mathf.Cos(angle));
            // 누웠을 때 화면 위쪽은 정면의 반대 방향이다. 이 축을 유지하면 옆으로 뒤집히지 않는다.
            view = Quaternion.Slerp(fallViewRotation, Quaternion.LookRotation(Vector3.up, -fallForward), t);
        }
        else if (AcceptedHitCount >= 2 && opponentHead != null)
        {
            Vector3 toFace = opponentHead.position + Vector3.up * .07f - eye;
            if (toFace.sqrMagnitude > .0001f)
            {
                float focus = Mathf.SmoothStep(0f, 1f, (Time.unscaledTime - faceFocusBeganAt) / .3f);
                view = Quaternion.Slerp(view, Quaternion.LookRotation(toFace, Vector3.up), focus);
            }
        }
        firstPersonCamera.transform.SetPositionAndRotation(eye, view);
        cameraOverride = brain.SetCameraOverride(cameraOverride, 10000, firstPersonCamera, firstPersonCamera, 1f, Time.unscaledDeltaTime);
    }

    public void Restore()
    {
        if (!active) return;
        active = false;
        falling = false;
        hitSlowing = false;
        Time.timeScale = originalTimeScale;
        Time.fixedDeltaTime = originalFixedStep;
        for (int i = 0; i < slowedAudio.Length; i++)
            if (slowedAudio[i] != null) slowedAudio[i].pitch = originalPitches[i];
        if (melee != null) melee.AttackReceived -= ReceivedHit;
        if (consciousness != null) consciousness.Restore();
        if (brain != null && cameraOverride >= 0) brain.ReleaseCameraOverride(cameraOverride);
        cameraOverride = -1;
        for (int i = 0; i < occludingRenderers.Length; i++)
            if (occludingRenderers[i] != null) occludingRenderers[i].forceRenderingOff = renderingWasOff[i];
        if (firstPersonCamera != null)
        {
            firstPersonCamera.transform.SetPositionAndRotation(savedPosition, savedRotation);
            firstPersonCamera.enabled = savedCameraEnabled;
        }
        if (playerCamera != null) playerCamera.ReleaseTargetControl(this, true);
    }

    private void OnDisable() { Restore(); }

    private void ApplySlowMotion()
    {
        float scale = falling ? fallTimeScale : 1f;
        float pitch = falling ? .55f : 1f;
        if (hitSlowing)
        {
            float t = (Time.unscaledTime - hitBeganAt) / hitSlowSeconds;
            if (t >= 1f) hitSlowing = false;
            else
            {
                // 빠르게 충격에 진입하고 마지막 40% 구간에서 부드럽게 회복한다.
                float weight = t < .1f ? Mathf.SmoothStep(0f, 1f, t / .1f)
                    : t < .6f ? 1f : 1f - Mathf.SmoothStep(0f, 1f, (t - .6f) / .4f);
                scale = Mathf.Lerp(scale, hitTimeScale, weight);
                pitch = Mathf.Lerp(pitch, hitAudioPitch, weight);
            }
        }
        Time.timeScale = originalTimeScale * scale;
        Time.fixedDeltaTime = originalFixedStep * scale;
        for (int i = 0; i < slowedAudio.Length; i++)
            if (slowedAudio[i] != null) slowedAudio[i].pitch = originalPitches[i] * pitch;
    }
}
