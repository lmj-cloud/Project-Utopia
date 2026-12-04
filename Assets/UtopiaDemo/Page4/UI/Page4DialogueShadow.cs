using TMPro;
using UnityEngine;

/// <summary>Page4 대사 본문과 그림자가 같은 렌더링 프레임에 표시되도록 맞춘다.</summary>
[DisallowMultipleComponent]
public sealed class Page4DialogueShadow : MonoBehaviour
{
    [SerializeField] private TMP_Text speakerNameText;
    [SerializeField] private RectTransform divider;
    [SerializeField] private TMP_Text dialogueText;
    [SerializeField] private TMP_Text shadowText;

    private void OnEnable()
    {
        // 프리팹에서 물려받은 순서는 씬을 다시 열면 복원된다. Page4 패널이 열릴 때 그리기 순서를 맞춘다.
        if (speakerNameText != null && divider != null && shadowText != null)
        {
            shadowText.transform.SetAsFirstSibling();
            divider.SetAsFirstSibling();
            speakerNameText.transform.SetAsFirstSibling();
        }

        Canvas.preWillRenderCanvases += SyncShadow;
        SyncShadow();
    }

    private void OnDisable()
    {
        Canvas.preWillRenderCanvases -= SyncShadow;
        if (shadowText == null) return;

        shadowText.maxVisibleCharacters = 0;
        shadowText.text = string.Empty;
    }

    private void SyncShadow()
    {
        if (dialogueText == null || shadowText == null) return;

        // DialogueUI의 타이핑과 넘기기 입력이 처리된 뒤, Canvas가 그리기 전에 맞춘다.
        if (shadowText.maxVisibleCharacters != dialogueText.maxVisibleCharacters)
            shadowText.maxVisibleCharacters = dialogueText.maxVisibleCharacters;

        if (shadowText.text != dialogueText.text)
            shadowText.text = dialogueText.text;

        if (shadowText.lineSpacing != dialogueText.lineSpacing)
            shadowText.lineSpacing = dialogueText.lineSpacing;
    }
}
