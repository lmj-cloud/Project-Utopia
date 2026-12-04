using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public sealed class UtopiaTitlePresentation : MonoBehaviour
{
    private const float MinimumLight = .035f;

    [Header("복도 점등")]
    [SerializeField] private Renderer lampRenderer;
    [SerializeField] private Material tubeMaterial;
    [SerializeField] private Light[] corridorLights;
    [SerializeField, ColorUsage(false, true)] private Color lampEmission = new Color(2.5f, 2.9f, 3.2f);
    [SerializeField, Min(.1f)] private float warmupSeconds = 3.2f;
    // 키 시간은 점등 시간에 대한 비율이다. 마지막 저점은 1.10초부터 1.60초까지 유지한다.
    [SerializeField] private AnimationCurve powerOn = new(
        new Keyframe(0f, MinimumLight), new Keyframe(.078125f, MinimumLight),
        new Keyframe(.140625f, .68f), new Keyframe(.203125f, MinimumLight),
        new Keyframe(.28125f, .90f), new Keyframe(.34375f, MinimumLight),
        new Keyframe(.5f, MinimumLight), new Keyframe(1f, 1f));
    [Header("제목과 메뉴 등장")]
    [SerializeField] private Image titleImage;
    [SerializeField] private CanvasGroup titleGroup;
    [SerializeField] private Material glitchTemplate;
    [SerializeField] private CanvasGroup[] menuItems;
    [SerializeField, Min(0f)] private float delayAfterLights = 1.5f;
    [SerializeField, Min(.01f)] private float titleFadeSeconds = .7f;
    [SerializeField, Range(.2f, .35f)] private float titleGlitchSeconds = .28f;
    [SerializeField, Min(0f)] private float buttonStagger = .18f;
    [SerializeField, Min(.01f)] private float buttonSeconds = .45f;
    [SerializeField, Min(0f)] private float buttonSlide = 22f;
    [Header("입력이 없을 때 감광")]
    [SerializeField] private Vector2 idleInterval = new(6f, 12f);
    [SerializeField, Range(.5f, 1f)] private float idleMinBrightness = .78f;
    [SerializeField, Min(.03f)] private float idleRecoverySeconds = .20f;

    private static readonly int Emission = Shader.PropertyToID("_EmissionColor");
    private static readonly int TubePower = Shader.PropertyToID("_TubePower");
    private static readonly int GlitchIntensity = Shader.PropertyToID("_Intensity");
    private Material oldTitle;
    private Material[] oldLampMaterials;
    private Material titleInstance;
    private Material lampInstance;
    private Material tubeInstance;
    private float[] intensities;
    private bool[] lightsWereEnabled;
    private Vector2[] menuPositions;
    private float lastInput;
    private float nextDip;
    private bool isDipping;
    private float brightness = 1f;

    internal bool Ready { get; private set; }
    internal float StableAt { get; private set; }
    internal float TitleAt { get; private set; }
    internal float Brightness => brightness;

    private void Awake()
    {
        int lightCount = corridorLights == null ? 0 : corridorLights.Length;
        intensities = new float[lightCount];
        lightsWereEnabled = new bool[lightCount];
        for (int i = 0; i < lightCount; i++)
        {
            Light light = corridorLights[i];
            if (light == null) continue;
            intensities[i] = light.intensity;
            lightsWereEnabled[i] = light.enabled;
        }

        PrepareMenu();
        PrepareLampMaterial();
        PrepareTitleMaterial();
        SetLights(GetWarmupBrightness(0f, UtopiaUserSettings.Current.reduceTitleEffects));

        // 원래 꺼진 조명도 첫 프레임부터 참여하도록 초기 밝기를 적용한 뒤 켠다.
        for (int i = 0; i < lightCount; i++)
        {
            if (corridorLights[i] != null) corridorLights[i].enabled = true;
        }
    }

    private void PrepareMenu()
    {
        if (titleGroup != null) titleGroup.alpha = 0f;
        if (menuItems == null) return;

        menuPositions = new Vector2[menuItems.Length];
        for (int i = 0; i < menuItems.Length; i++)
        {
            CanvasGroup item = menuItems[i];
            if (item == null) continue;
            if (item.transform is RectTransform itemTransform)
                menuPositions[i] = itemTransform.anchoredPosition;
            item.alpha = 0f;
        }
    }

    private void PrepareLampMaterial()
    {
        if (lampRenderer == null) return;
        oldLampMaterials = lampRenderer.sharedMaterials;
        if (oldLampMaterials.Length == 0 || oldLampMaterials[0] == null) return;

        lampInstance = new Material(oldLampMaterials[0]) { name = "Title lamp runtime" };
        lampInstance.EnableKeyword("_EMISSION");

        // 마지막 서브메시에 형광관 마스크를 한 번 더 그려 기존 하우징을 유지한다.
        if (tubeMaterial != null && tubeMaterial.HasProperty(TubePower))
            tubeInstance = new Material(tubeMaterial) { name = "Title fluorescent tube runtime" };

        int extraSlots = tubeInstance == null ? 0 : 1;
        Material[] materials = new Material[oldLampMaterials.Length + extraSlots];
        oldLampMaterials.CopyTo(materials, 0);
        materials[0] = lampInstance;
        if (tubeInstance != null) materials[materials.Length - 1] = tubeInstance;
        lampRenderer.sharedMaterials = materials;
    }

    private void PrepareTitleMaterial()
    {
        if (titleImage == null || glitchTemplate == null) return;
        oldTitle = titleImage.material;
        titleInstance = new Material(glitchTemplate) { name = "Title glyph glitch runtime" };
        titleInstance.SetFloat("_Distortion", .15f);
        titleInstance.SetFloat("_BandCount", 79f);
        titleInstance.SetFloat("_BandThreshold", .15f);
        titleInstance.SetFloat("_Speed", 39f);
        titleInstance.SetFloat("_RGBSplit", 0f);
        titleInstance.SetFloat("_NoiseAmount", 0f);
        titleInstance.SetFloat("_ScanlineAmount", .08f);
        titleInstance.SetFloat("_FlickerAmount", 0f);
        titleInstance.SetFloat(GlitchIntensity, 0f);
        titleImage.material = titleInstance;
    }

    private float GetWarmupBrightness(float progress, bool reduced)
    {
        if (reduced || powerOn == null || powerOn.length == 0)
            return Mathf.SmoothStep(MinimumLight, 1f, progress);
        return powerOn.Evaluate(progress);
    }

    private IEnumerator Start()
    {
        // 첫 Play의 로딩 프레임 시간을 빼고, Awake에서 적용한 암부부터 점등을 시작한다.
        yield return null;
        bool reduced = UtopiaUserSettings.Current.reduceTitleEffects;
        float start = Time.unscaledTime;
        while (Time.unscaledTime - start < warmupSeconds)
        {
            float progress = Mathf.Clamp01((Time.unscaledTime - start) / warmupSeconds);
            SetLights(GetWarmupBrightness(progress, reduced));
            yield return null;
        }

        SetLights(1f);
        StableAt = Time.unscaledTime;
        // 안정 점등을 실제로 적용한 프레임을 기준으로 세며 게임 시간 배율에 영향받지 않는다.
        while (Time.unscaledTime - StableAt < delayAfterLights) yield return null;
        TitleAt = Time.unscaledTime;
        // 같은 프레임에 시작한 글리치가 먼저 끝나도 제목 페이드는 독립적으로 계속한다.
        float titleDuration = titleFadeSeconds;
        if (!reduced) titleDuration = Mathf.Max(titleDuration, titleGlitchSeconds);
        while (Time.unscaledTime - TitleAt < titleDuration)
        {
            SetTitleEntrance(Time.unscaledTime - TitleAt, reduced);
            yield return null;
        }
        SetTitleEntrance(titleDuration, reduced);

        // 마지막 버튼이 제 위치에 도착한 뒤 메뉴 입력을 푼다.
        int itemCount = menuItems == null ? 0 : menuItems.Length;
        start = Time.unscaledTime;
        float duration = 0f;
        if (itemCount > 0) duration = (itemCount - 1) * buttonStagger + buttonSeconds;
        while (Time.unscaledTime - start < duration)
        {
            for (int i = 0; i < itemCount; i++)
            {
                float progress = Mathf.Clamp01((Time.unscaledTime - start - i * buttonStagger) / buttonSeconds);
                SetMenuItem(i, 1f - Mathf.Pow(1f - progress, 3f), reduced);
            }
            yield return null;
        }
        for (int i = 0; i < itemCount; i++) SetMenuItem(i, 1f, reduced);
        Ready = true;
        NoteInput();
    }

    private void SetTitleEntrance(float elapsed, bool reduced)
    {
        if (titleGroup != null)
        {
            float remaining = 1f - Mathf.Clamp01(elapsed / titleFadeSeconds);
            titleGroup.alpha = 1f - remaining * remaining;
        }

        if (titleInstance == null) return;
        float pulse = 0f;
        if (!reduced && elapsed < titleGlitchSeconds)
        {
            float progress = elapsed / titleGlitchSeconds;
            pulse = Mathf.Sin(Mathf.PI * progress) * (.64f + .17f * Mathf.Abs(Mathf.Sin(18f * progress)));
        }
        titleInstance.SetFloat(GlitchIntensity, pulse);
    }

    private void SetMenuItem(int index, float progress, bool reduced)
    {
        CanvasGroup item = menuItems[index];
        if (item == null) return;
        item.alpha = progress;
        if (item.transform is RectTransform itemTransform)
        {
            float offset = reduced ? 0f : buttonSlide * (1f - progress);
            itemTransform.anchoredPosition = menuPositions[index] + Vector2.left * offset;
        }
    }

    private void Update()
    {
        if (!Ready) return;
        Keyboard keyboard = Keyboard.current;
        Mouse mouse = Mouse.current;
        Gamepad gamepad = Gamepad.current;
        bool hasInput = (keyboard != null && keyboard.anyKey.wasPressedThisFrame) ||
            (mouse != null && (mouse.delta.ReadValue().sqrMagnitude > 1f || mouse.leftButton.wasPressedThisFrame)) ||
            (gamepad != null && (gamepad.leftStick.ReadValue().sqrMagnitude > .12f ||
                gamepad.dpad.ReadValue().sqrMagnitude > .12f || gamepad.buttonSouth.wasPressedThisFrame ||
                gamepad.buttonEast.wasPressedThisFrame));
        if (hasInput) NoteInput();
        if (UtopiaUserSettings.Current.reduceTitleEffects)
        {
            if (!isDipping && brightness != 1f) SetLights(1f);
            return;
        }
        if (!isDipping && Time.unscaledTime - lastInput >= nextDip)
            StartCoroutine(Dip());
    }

    internal void NoteInput()
    {
        lastInput = Time.unscaledTime;
        nextDip = Random.Range(Mathf.Max(.5f, idleInterval.x), Mathf.Max(idleInterval.x, idleInterval.y));
    }

    private IEnumerator Dip()
    {
        isDipping = true;
        float initialInput = lastInput;
        int pulses = Random.Range(1, 3);
        for (int i = 0; i < pulses; i++)
        {
            float minimum = Random.Range(idleMinBrightness, Mathf.Min(1f, idleMinBrightness + .07f));
            float started = Time.unscaledTime;
            while (Time.unscaledTime - started < idleRecoverySeconds && lastInput == initialInput &&
                !UtopiaUserSettings.Current.reduceTitleEffects)
            {
                float time = (Time.unscaledTime - started) / idleRecoverySeconds;
                SetLights(Mathf.Lerp(1f, minimum, Mathf.Sin(time * Mathf.PI)));
                yield return null;
            }
            if (lastInput != initialInput || UtopiaUserSettings.Current.reduceTitleEffects) break;
            SetLights(1f);
            yield return new WaitForSecondsRealtime(.09f);
        }
        SetLights(1f);
        isDipping = false;
        NoteInput();
    }

    private void SetLights(float level)
    {
        brightness = Mathf.Clamp01(level);
        for (int i = 0; i < intensities.Length; i++)
        {
            if (corridorLights[i] != null) corridorLights[i].intensity = intensities[i] * brightness;
        }

        float emissionLevel = brightness;
        if (tubeInstance != null)
        {
            float tubePower = Mathf.InverseLerp(MinimumLight, 1f, brightness);
            tubeInstance.SetFloat(TubePower, tubePower);
            emissionLevel = tubePower * tubePower * tubePower;
        }
        if (lampInstance != null && lampInstance.HasProperty(Emission))
            lampInstance.SetColor(Emission, lampEmission * emissionLevel);
    }

    private void OnDestroy()
    {
        if (titleImage != null && titleInstance != null) titleImage.material = oldTitle;
        if (lampRenderer != null && lampInstance != null) lampRenderer.sharedMaterials = oldLampMaterials;
        if (intensities != null)
        {
            for (int i = 0; i < intensities.Length; i++)
            {
                Light light = corridorLights[i];
                if (light == null) continue;
                light.intensity = intensities[i];
                light.enabled = lightsWereEnabled[i];
            }
        }
        if (titleInstance != null) Destroy(titleInstance);
        if (lampInstance != null) Destroy(lampInstance);
        if (tubeInstance != null) Destroy(tubeInstance);
    }
}
