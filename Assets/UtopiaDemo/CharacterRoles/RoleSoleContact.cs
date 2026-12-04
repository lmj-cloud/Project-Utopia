using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(Animator))]
public sealed class RoleSoleContact : MonoBehaviour
{
    [System.Serializable]
    private struct SolePoint
    {
        public Vector3 anklePoint;
        public Vector3 toePoint;
        public float toeWeight;
    }

    [SerializeField] private SolePoint[] leftSole;
    [SerializeField] private SolePoint[] rightSole;
    [SerializeField] private string[] locomotionStates;
    [SerializeField, Min(0.01f)] private float maximumLift = 0.13f;

    private const float SoleClearance = 0.003f;
    private readonly RaycastHit[] groundHits = new RaycastHit[12];
    private Animator animator;
    private PlayerController player;
    private PlayerMovement movement;
    private CharacterController character;
    private Transform leftAnkle;
    private Transform leftToes;
    private Transform rightAnkle;
    private Transform rightToes;
    private int[] locomotionHashes;

    private void Awake()
    {
        animator = GetComponent<Animator>();
        if (!animator.isHuman || locomotionStates == null) return;

        player = GetComponentInParent<PlayerController>();
        movement = GetComponentInParent<PlayerMovement>();
        character = GetComponentInParent<CharacterController>();
        leftAnkle = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
        leftToes = animator.GetBoneTransform(HumanBodyBones.LeftToes);
        rightAnkle = animator.GetBoneTransform(HumanBodyBones.RightFoot);
        rightToes = animator.GetBoneTransform(HumanBodyBones.RightToes);
        locomotionHashes = new int[locomotionStates.Length];
        for (int i = 0; i < locomotionStates.Length; i++)
        {
            locomotionHashes[i] = Animator.StringToHash(locomotionStates[i]);
        }
    }

    private void OnAnimatorIK(int layerIndex)
    {
        // 접지는 실제 지면 위의 일반 이동에서만 적용한다. 컷씬·공격·점프의 발 움직임은 해당 모션이 소유한다.
        if (layerIndex != 0 || locomotionHashes == null || movement == null || !movement.IsSimulationEnabled) return;
        if (character == null || !character.isGrounded || player == null || !player.CanControlPlayer || player.HasAnimationControlLock) return;
        if (!IsLocomotion(animator.GetCurrentAnimatorStateInfo(0))) return;
        if (animator.IsInTransition(0) && !IsLocomotion(animator.GetNextAnimatorStateInfo(0))) return;

        ResolveContact(AvatarIKGoal.LeftFoot, leftAnkle, leftToes, leftSole);
        ResolveContact(AvatarIKGoal.RightFoot, rightAnkle, rightToes, rightSole);
    }

    private bool IsLocomotion(AnimatorStateInfo state)
    {
        foreach (int hash in locomotionHashes)
        {
            if (state.fullPathHash == hash) return true;
        }
        return false;
    }

    private void ResolveContact(AvatarIKGoal goal, Transform ankle, Transform toes, SolePoint[] points)
    {
        if (ankle == null || toes == null || points == null || points.Length == 0) return;
        var ankleMatrix = ankle.localToWorldMatrix;
        var toeMatrix = toes.localToWorldMatrix;
        var sole = new Vector3(0f, float.PositiveInfinity, 0f);
        foreach (SolePoint sample in points)
        {
            Vector3 heel = ankleMatrix.MultiplyPoint3x4(sample.anklePoint);
            Vector3 front = toeMatrix.MultiplyPoint3x4(sample.toePoint);
            Vector3 point = Vector3.LerpUnclamped(heel, front, sample.toeWeight);
            if (point.y < sole.y) sole = point;
        }

        int count = Physics.RaycastNonAlloc(sole + Vector3.up * maximumLift, Vector3.down, groundHits,
            maximumLift + SoleClearance, ~0, QueryTriggerInteraction.Ignore);
        float distance = maximumLift + SoleClearance;
        Vector3 normal = Vector3.up;
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = groundHits[i];
            if (hit.distance >= distance || hit.normal.y < 0.7f || hit.collider.transform.IsChildOf(character.transform)) continue;
            distance = hit.distance;
            normal = hit.normal;
        }
        float lift = maximumLift + SoleClearance - distance;
        if (lift <= 0f) return;

        // 애니메이션이 만든 발목 회전과 수평 궤적을 쓴다. 밑창이 침범한 거리만큼 접촉 법선 위로 보정한다.
        Quaternion rotation = animator.GetIKRotation(goal);
        animator.SetIKPositionWeight(goal, 1f);
        animator.SetIKRotationWeight(goal, 1f);
        animator.SetIKPosition(goal, ankle.position + normal * (lift * normal.y));
        animator.SetIKRotation(goal, rotation);
    }
}
