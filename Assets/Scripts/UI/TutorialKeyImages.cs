using System;
using UnityEngine;

public enum TutorialKeyLayout { None, WASD, Interact, MouseLeft, MouseRight, Medicine, Inventory, QuickSlot, Forward, Weapons, Knife, Confirm, Guard, MmaControls, MeleeTraining, FirearmEquip, FirearmControls }

/// <summary>Inspector에서 구성한 키 이미지 묶음에 현재 단계의 실제 조작 성공 색상을 표시한다.</summary>
public class TutorialKeyImages : MonoBehaviour
{
    [Serializable]
    private class KeyGroup
    {
        public TutorialKeyLayout layout;
        public GameObject root;
        public UnityEngine.UI.Image[] directionKeys = new UnityEngine.UI.Image[0];
    }
    [SerializeField] private KeyGroup[] groups = new KeyGroup[0];
    [SerializeField] private Color normalColor = Color.white;
    [SerializeField] private Color completedColor = new Color(.35f, .95f, .55f, 1f);

    public void Refresh(TutorialKeyLayout layout, int directionMask)
    {
        foreach (KeyGroup group in groups)
        {
            if (group.root == null) continue;
            bool visible = group.layout == layout;
            group.root.SetActive(visible);
            if (!visible) continue;
            for (int i = 0; i < group.directionKeys.Length; i++)
            {
                if (group.directionKeys[i] != null)
                    group.directionKeys[i].color = (directionMask & (1 << i)) != 0 ? completedColor : normalColor;
            }
        }
    }

    /// <summary>표시 중인 키 이미지의 실제 높이만 측정해 설명 아래의 불필요한 공백을 줄인다.</summary>
    public float GetVisibleHeight()
    {
        float height = 0f;
        // 패널이 숨겨졌거나 Show 애니메이션의 Scale이 0인 때도 원래 키 크기로 측정한다.
        foreach (KeyGroup group in groups)
        {
            if (group.root == null || !group.root.activeSelf) continue;
            foreach (Transform child in group.root.transform)
            {
                UnityEngine.UI.Image image = child.GetComponent<UnityEngine.UI.Image>();
                if (image == null || !child.gameObject.activeSelf) continue;
                RectTransform rect = image.rectTransform;
                height = Mathf.Max(height, -rect.anchoredPosition.y + rect.rect.height * rect.pivot.y);
            }
        }
        return height;
    }
}
