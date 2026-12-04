using UnityEngine;

/// <summary>Page2 복싱 안내를 표시하고 실제 펀치 요청을 공격 단계에 한 번 전달한다.</summary>
public class Page2OfficialTutorial : MonoBehaviour
{
    [SerializeField] private TutorialManager tutorial;
    [SerializeField] private PlayerController player;
    [SerializeField] private PlayerCombatActions actions;
    private int lastRequest = -1;

    private void LateUpdate()
    {
        if (tutorial == null || player == null || !tutorial.IsRunning) return;
        if (player.CanControlPlayer && tutorial.DisplayState == TutorialManager.TutorialDisplayState.WaitingForShow)
            tutorial.RequestShowCurrentTutorial();
        if (!player.CanUseMma || tutorial.DisplayState != TutorialManager.TutorialDisplayState.Active ||
            tutorial.CurrentStep == null || tutorial.CurrentStep.action != DemoAction.MeleeAttackStarted ||
            actions == null || actions.ActiveBoxingStage == 0 || actions.RequestId == lastRequest) return;
        lastRequest = actions.RequestId;
        tutorial.Report(DemoAction.MeleeAttackStarted, actions);
    }
}
