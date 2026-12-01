using UnityEngine;
using UnityEngine.Rendering;

/// <summary>쓰러짐 중 두 번의 눈꺼풀 깜빡임과 단계적 초점 소실을 표시한다.</summary>
public sealed class Page2ConsciousnessFade : MonoBehaviour
{
    // 눈을 감을 때 위 눈꺼풀이 더 멀리 내려온다. 양쪽 메시가 같은 위치에서 만난다.
    internal const float ClosedSeam = .42f;
    [SerializeField] private RectTransform upperLid;
    [SerializeField] private RectTransform lowerLid;
    [SerializeField] private Volume blur;
    [SerializeField, Min(1f)] private float blinkDurationMultiplier = 2.8f;
    public float EndTime => 5f * blinkDurationMultiplier;
    private UnityEngine.Rendering.Universal.DepthOfField focus;
    private Page2EyelidShape upperShape;
    private Page2EyelidShape lowerShape;
    public float Closure { get; private set; }
    public int BlurStage { get; private set; }

    private void Awake()
    {
        if (upperLid != null) upperShape = upperLid.GetComponent<Page2EyelidShape>();
        if (lowerLid != null) lowerShape = lowerLid.GetComponent<Page2EyelidShape>();
        SetClosure(0f);
    }

    public void Apply(float seconds)
    {
        seconds /= blinkDurationMultiplier;
        float close = 0f;
        if (seconds >= .8f && seconds < 1.3f) close = Smooth(.8f, 1.15f, seconds);
        else if (seconds >= 1.3f && seconds < 1.8f) close = 1f - .7f * Smooth(1.3f, 1.8f, seconds);
        else if (seconds >= 1.8f && seconds < 2f) close = .3f;
        else if (seconds >= 2f && seconds < 2.65f) close = Mathf.Lerp(.3f, 1f, Smooth(2f, 2.45f, seconds));
        else if (seconds >= 2.65f && seconds < 3.3f) close = 1f - .4f * Smooth(2.65f, 3.3f, seconds);
        else if (seconds >= 3.3f && seconds < 3.7f) close = .6f;
        else if (seconds >= 3.7f) close = Mathf.Lerp(.6f, 1f, Smooth(3.7f, 4.7f, seconds));
        SetClosure(close);
        // 재개방 시마다 초점을 한 단계 더 잃는다. 마지막에는 눈꺼풀이 완전히 덮는다.
        BlurStage = seconds >= 2.65f ? 2 : seconds >= 1.3f ? 1 : 0;
        if (blur != null)
        {
            blur.weight = BlurStage > 0 ? 1f : 0f;
            // Volume 가중치로 초점 거리가 섞이면 가까운 천장이 선명할 수 있어 반경만 단계적으로 바꾼다.
            // profile은 이 Volume 전용 런타임 복제본이며 원본 에셋은 수정하지 않는다.
            if (focus == null) blur.profile.TryGet(out focus);
            if (focus != null) focus.gaussianMaxRadius.value = BlurStage == 1 ? .7f : 1.5f;
        }
    }

    private static float Smooth(float from, float to, float time)
    {
        return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, to, time));
    }

    private void SetClosure(float value)
    {
        Closure = Mathf.Clamp01(value);
        if (upperShape != null) upperShape.SetClosure(true, Closure);
        else if (upperLid != null)
        {
            upperLid.anchorMin = new Vector2(0f, 1f - Closure * (1f - ClosedSeam));
            upperLid.anchorMax = Vector2.one;
            upperLid.offsetMin = upperLid.offsetMax = Vector2.zero;
        }
        if (lowerShape != null) lowerShape.SetClosure(false, Closure);
        else if (lowerLid != null)
        {
            lowerLid.anchorMin = Vector2.zero;
            lowerLid.anchorMax = new Vector2(1f, Closure * ClosedSeam);
            lowerLid.offsetMin = lowerLid.offsetMax = Vector2.zero;
        }
    }

    public void Restore()
    {
        SetClosure(0f);
        BlurStage = 0;
        if (blur != null) blur.weight = 0f;
    }

    private void OnDisable() { Restore(); }
}
