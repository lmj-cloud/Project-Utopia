using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[RequireComponent(typeof(Button))]
public sealed class UtopiaTitleButtonFeedback : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler,
    IPointerDownHandler, IPointerUpHandler, ISelectHandler, IDeselectHandler
{
    [SerializeField] private TMP_Text label;
    [SerializeField] private Image underline;
    [SerializeField] private RectTransform visual;
    [SerializeField] private Color idle = new Color(.76f, .81f, .84f);
    [SerializeField] private Color highlight = Color.white;
    [SerializeField] private Color disabled = new Color(.45f, .50f, .54f);

    private Button button;
    private Vector3 startingScale;
    private bool hovered;
    private bool selected;
    private bool pressed;
    private bool isEntering;
    private bool isEntranceSelection;

    private void Awake()
    {
        button = GetComponent<Button>();
        startingScale = visual.localScale;
    }

    private void OnDisable()
    {
        hovered = pressed = selected = false;
        if (visual != null) visual.localScale = startingScale;
    }

    internal void SetEntranceAppearance(bool entering, bool defaultSelection)
    {
        isEntering = entering;
        isEntranceSelection = defaultSelection;
    }

    private void Update()
    {
        bool canUse = button.IsInteractable();
        bool isAvailable = canUse;
        bool isHighlighted = hovered || selected;
        // 부모 CanvasGroup의 입력 잠금은 유지하고 버튼 자체의 가용 상태로 등장 색만 결정한다.
        if (isEntering)
        {
            isAvailable = button.interactable;
            isHighlighted = isEntranceSelection;
        }

        Color color = idle;
        if (!isAvailable) color = disabled;
        else if (isHighlighted) color = highlight;
        float amount = 1f - Mathf.Exp(-25f * Time.unscaledDeltaTime);
        label.color = Color.Lerp(label.color, color, amount);
        Color line = underline.color;
        line.a = Mathf.Lerp(line.a, isAvailable && isHighlighted ? 1f : 0f, amount);
        underline.color = line;
        visual.localScale = Vector3.Lerp(visual.localScale, startingScale * (pressed && canUse ? .965f : 1f), amount);
    }

    public void OnPointerEnter(PointerEventData eventData) { hovered = true; }
    public void OnPointerExit(PointerEventData eventData) { hovered = pressed = false; }
    public void OnPointerDown(PointerEventData eventData) { if (eventData.button == 0) pressed = true; }
    public void OnPointerUp(PointerEventData eventData) { pressed = false; }
    public void OnSelect(BaseEventData eventData) { selected = true; }
    public void OnDeselect(BaseEventData eventData) { selected = pressed = false; }
}
