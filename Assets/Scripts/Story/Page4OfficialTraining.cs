using System.Collections;
using UnityEngine;

/// <summary>기존 성공 이벤트와 실제 장비/조준 상태를 기존 TutorialManager에 연결한다.</summary>
public class Page4OfficialTraining : MonoBehaviour
{
    [SerializeField] private Page4StoryController story;
    [SerializeField] private TutorialManager tutorial;
    [SerializeField] private OfficialDialoguePlayer dialogue;
    [SerializeField] private PlayerController player;
    [SerializeField] private PlayerEquipment equipment;
    [SerializeField] private PlayerInventory inventory;
    [SerializeField] private WeaponAssaultRifle rifle;
    [SerializeField, Min(.1f)] private float aimHoldSeconds = .2f;
    [SerializeField] private TMPro.TMP_Text objective;
    private void LateUpdate()
    {
        if (!tutorial.IsRunning || tutorial.IsCompleted || !player.CanControlPlayer) return;
        if (!story.RangeTrainingEnabled) return;
        if (tutorial.DisplayState == TutorialManager.TutorialDisplayState.WaitingForShow) tutorial.RequestShowCurrentTutorial();
        if (tutorial.DisplayState != TutorialManager.TutorialDisplayState.Active) return;
        // 장비 완료는 TryEquip이 실제 성공했을 때의 Succeeded 이벤트만 사용한다.
        // 이미 장착 중인 무기에 같은 키를 누른 경우나 실패한 장착 요청은 인정하지 않는다.
        // 처치 수는 MissionController가 마지막 유효 피해를 검사하고 StoryController가 안내 종료를 연결한다.
    }
}
