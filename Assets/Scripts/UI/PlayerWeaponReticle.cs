using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 일반 플레이에서 총을 손에 들고 있는지에 따라 기존 HUD 조준점을 바꾼다.
/// </summary>
[DisallowMultipleComponent]
public sealed class PlayerWeaponReticle : MonoBehaviour
{
    [SerializeField] private PlayerEquipment equipment;
    [SerializeField] private Image crosshairImage;
    [SerializeField] private Sprite dotSprite;
    [SerializeField] private Sprite firearmSprite;
    [SerializeField] private Vector2 dotSize = new Vector2(8f, 8f);
    [SerializeField] private Vector2 firearmSize = new Vector2(100f, 100f);

    private void OnEnable()
    {
        // HUD가 닫힌 동안 장비가 바뀔 수 있으므로 활성화할 때 현재 표시 상태도 읽는다.
        if (equipment != null)
        {
            equipment.HandFirearmVisibilityChanged += ApplyReticle;
        }
        ApplyReticle(equipment != null && equipment.IsHandFirearmVisible);
    }

    private void OnDisable()
    {
        if (equipment != null)
        {
            equipment.HandFirearmVisibilityChanged -= ApplyReticle;
        }
    }

    private void ApplyReticle(bool isHandFirearmVisible)
    {
        if (crosshairImage == null || dotSprite == null) return;

        bool showFirearm = isHandFirearmVisible && firearmSprite != null;
        crosshairImage.sprite = showFirearm ? firearmSprite : dotSprite;
        crosshairImage.rectTransform.sizeDelta = showFirearm ? firearmSize : dotSize;
    }
}
