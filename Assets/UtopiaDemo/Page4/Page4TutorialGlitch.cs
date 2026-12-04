using UnityEngine;
using UnityEngine.UI;

/// <summary>튜토리얼의 표시·숨김 애니메이션에 맞춰 배경 글리치 강도를 조절한다.</summary>
[DisallowMultipleComponent]
public sealed class Page4TutorialGlitch : MonoBehaviour
{
    [SerializeField] private Image background;
    [SerializeField] private Animator animator;
    [SerializeField] private TutorialManager tutorial;
    [SerializeField] private Material materialTemplate;

    private static readonly int Intensity = Shader.PropertyToID("_Intensity");
    private static readonly int ShowState = Animator.StringToHash("Base Layer.TutorialShow");
    private static readonly int HideState = Animator.StringToHash("Base Layer.TutorialHide");
    // 키의 접선을 0으로 두고 0.5초 클립의 정규화 시간에서 보간한다.
    private static readonly AnimationCurve ShowIntensity = new AnimationCurve(
        new Keyframe(0f, 0f),
        new Keyframe(0.18f, 0f),
        new Keyframe(0.44f, 0.65f),
        new Keyframe(0.53f, 0.19f),
        new Keyframe(0.65f, 0.78f),
        new Keyframe(0.73f, 0.23f),
        new Keyframe(0.84f, 0.82f),
        new Keyframe(0.91f, 0.82f),
        new Keyframe(1f, 0f));
    private static readonly AnimationCurve HideIntensity = new AnimationCurve(
        new Keyframe(0f, 0f),
        new Keyframe(0.10f, 0.56f),
        new Keyframe(0.18f, 0.15f),
        new Keyframe(0.28f, 0.55f),
        new Keyframe(0.37f, 0.16f),
        new Keyframe(0.49f, 0.52f),
        new Keyframe(0.65f, 0f),
        new Keyframe(1f, 0f));

    private Material originalMaterial;
    private Material runtimeMaterial;
    private float currentIntensity;
    private int enabledFrame;

    private void OnEnable()
    {
        if (background == null || animator == null || tutorial == null || materialTemplate == null) return;
        if (runtimeMaterial == null)
        {
            runtimeMaterial = new Material(materialTemplate)
            {
                name = "Page4 Tutorial Glitch Runtime",
                hideFlags = HideFlags.DontSave
            };
            runtimeMaterial.SetFloat("_Distortion", 0.15f);
            runtimeMaterial.SetFloat("_BandCount", 79f);
            runtimeMaterial.SetFloat("_BandThreshold", 0.15f);
            runtimeMaterial.SetFloat("_Speed", 39f);
            runtimeMaterial.SetFloat("_NoiseAmount", 0.045f);
            runtimeMaterial.SetFloat("_NoiseScale", 160f);
            runtimeMaterial.SetFloat("_ScanlineAmount", 0.14f);
            runtimeMaterial.SetFloat("_ScanlineCount", 90f);
            runtimeMaterial.SetFloat("_FlickerAmount", 0.018f);
            runtimeMaterial.SetFloat("_RGBSplit", 0f);
            runtimeMaterial.SetFloat(Intensity, 0f);
        }

        enabledFrame = Time.frameCount;
        originalMaterial = background.material;
        background.material = runtimeMaterial;
    }

    private void LateUpdate()
    {
        if (runtimeMaterial == null) return;
        SetIntensity(ReadAnimationIntensity());
    }

    private float ReadAnimationIntensity()
    {
        if (tutorial == null || !tutorial.isActiveAndEnabled || background == null || !background.isActiveAndEnabled ||
            animator == null || !animator.isActiveAndEnabled || !animator.isInitialized) return 0f;

        TutorialManager.TutorialDisplayState displayState = tutorial.DisplayState;
        if (displayState != TutorialManager.TutorialDisplayState.Showing &&
            displayState != TutorialManager.TutorialDisplayState.Hiding) return 0f;

        // GameplayUI가 다음 프레임에 Show를 시작하기 전, 취소된 이전 Show의 강도를 다시 표시하지 않는다.
        if (displayState == TutorialManager.TutorialDisplayState.Showing && enabledFrame == Time.frameCount) return 0f;

        // HUD가 잠시 숨었다 돌아와도 Animator가 보존한 위치에서 이어간다.
        AnimatorStateInfo state = animator.GetCurrentAnimatorStateInfo(0);
        if (state.loop || animator.IsInTransition(0)) return 0f;
        float time = Mathf.Clamp01(state.normalizedTime);
        if (displayState == TutorialManager.TutorialDisplayState.Showing && state.fullPathHash == ShowState)
            return ShowIntensity.Evaluate(time);
        if (displayState == TutorialManager.TutorialDisplayState.Hiding && state.fullPathHash == HideState)
            return HideIntensity.Evaluate(time);
        return 0f;
    }

    private void SetIntensity(float intensity)
    {
        if (currentIntensity == intensity) return;
        runtimeMaterial.SetFloat(Intensity, intensity);
        currentIntensity = intensity;
    }

    private void OnDisable()
    {
        if (runtimeMaterial == null) return;
        SetIntensity(0f);
        if (background != null && background.material == runtimeMaterial)
            background.material = originalMaterial;
        originalMaterial = null;
    }

    private void OnDestroy()
    {
        if (runtimeMaterial != null) Destroy(runtimeMaterial);
    }
}
