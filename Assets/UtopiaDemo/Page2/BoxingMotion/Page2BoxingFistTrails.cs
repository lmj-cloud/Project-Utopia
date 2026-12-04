using UnityEngine;

public sealed class Page2BoxingFistTrails : MonoBehaviour
{
    [SerializeField] private PlayerCombatActions actions;
    [SerializeField] private TrailRenderer leftKnuckle;
    [SerializeField] private TrailRenderer rightKnuckle;

    [Header("잔상 시작·종료 (클립 진행률 0~1)")]
    [SerializeField] private Vector2 jabWindow = new Vector2(4f / 26f, 8f / 26f);
    [SerializeField] private Vector2 hookWindow = new Vector2(6f / 19f, 10f / 19f);
    [SerializeField] private Vector2 uppercutWindow = new Vector2(7f / 26f, 12f / 26f);

    private int activeRequest = -1;
    private float tailEndsAt;

    private void OnEnable()
    {
        ClearTrails();
    }

    private void LateUpdate()
    {
        // Animator가 실제 손 위치를 평가한 뒤 현재 공격이 빠르게 뻗는 구간만 표시한다.
        if (actions == null || !actions.TryGetBoxingPunchProgress(out int stage, out float progress))
        {
            if (activeRequest >= 0) ClearTrails();
            return;
        }

        if (activeRequest != actions.RequestId)
        {
            ClearTrails();
            activeRequest = actions.RequestId;
        }

        Vector2 window = jabWindow;
        if (stage == 2) window = hookWindow;
        else if (stage == 3) window = uppercutWindow;

        TrailRenderer fist = stage == 2 ? rightKnuckle : leftKnuckle;
        if (fist == null) return;
        if (progress >= window.x && progress <= window.y)
        {
            if (!fist.enabled)
            {
                fist.enabled = true;
                fist.Clear();
                fist.emitting = true;
            }
        }
        else if (fist.emitting)
        {
            // 정상 종료한 획은 설정한 수명만큼 꼬리가 사라질 시간을 준다.
            fist.emitting = false;
            tailEndsAt = Time.time + fist.time;
        }
        else if (fist.enabled && Time.time >= tailEndsAt)
        {
            HideAndClear(fist);
        }
    }

    private void OnDisable()
    {
        ClearTrails();
    }

    private void ClearTrails()
    {
        // 취소·장비 전환·새 요청 사이에 이전 손 위치와 새 위치를 잇는 선이 남지 않게 한다.
        activeRequest = -1;
        HideAndClear(leftKnuckle);
        HideAndClear(rightKnuckle);
    }

    private static void HideAndClear(TrailRenderer fist)
    {
        if (fist == null) return;
        fist.emitting = false;
        fist.enabled = false;
        fist.Clear();
    }
}
