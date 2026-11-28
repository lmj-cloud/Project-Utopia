using UnityEngine;

/// <summary>Page4 권총 기립 조준에서 장화 밑창이 바닥과 닿는 위치를 맞춘다.</summary>
public sealed class Page4PistolAimFootContact : StateMachineBehaviour
{
    [System.Serializable]
    private struct SoleSample
    {
        public Vector3 anklePosition;
        public Vector3 toePosition;
        public float toeWeight;
    }

    private struct FootHold
    {
        public bool hasAnchor;
        public Vector3 anchor;
        public Vector3 offset;
    }

    // US-Soldier 장화 메시에서 고른 뒤꿈치·앞꿈치·밑창 가장자리 정점의 바인드 위치다.
    [SerializeField] private SoleSample[] leftSole;
    [SerializeField] private SoleSample[] rightSole;
    [SerializeField] private bool holdLateralSteps;

    private const float SoleClearance = 0.003f;
    private const float MaxHoldOffset = 0.11f;
    private static readonly int Speed = Animator.StringToHash("Speed");
    private static readonly int MoveX = Animator.StringToHash("MoveX");
    private static readonly int MoveY = Animator.StringToHash("MoveY");
    private readonly RaycastHit[] groundHits = new RaycastHit[8];
    private Animator cachedAnimator;
    private CharacterController character;
    private PlayerMovement movement;
    private Transform leftAnkle;
    private Transform leftToes;
    private Transform rightAnkle;
    private Transform rightToes;
    private FootHold leftHold;
    private FootHold rightHold;

    public override void OnStateIK(Animator animator, AnimatorStateInfo stateInfo, int layerIndex)
    {
        if (layerIndex != 0) return;
        if (cachedAnimator != animator)
        {
            cachedAnimator = animator;
            character = animator.GetComponentInParent<CharacterController>();
            movement = character != null ? character.GetComponent<PlayerMovement>() : null;
            leftAnkle = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
            leftToes = animator.GetBoneTransform(HumanBodyBones.LeftToes);
            rightAnkle = animator.GetBoneTransform(HumanBodyBones.RightFoot);
            rightToes = animator.GetBoneTransform(HumanBodyBones.RightToes);
        }
        if (character == null || !character.isGrounded)
        {
            leftHold = default;
            rightHold = default;
            return;
        }

        float speed = animator.GetFloat(Speed);
        bool isStill = speed < 0.02f;
        float side = animator.GetFloat(MoveX);
        float depth = animator.GetFloat(MoveY);
        bool canHold = CanHoldLateralStep(animator, speed, side, depth);
        float stanceDuration = Mathf.Lerp(0.50f, 0.535f, Mathf.Clamp01(Mathf.Abs(depth) / Mathf.Max(0.01f, Mathf.Abs(side))));
        float phase = stateInfo.normalizedTime;
        CorrectFoot(animator, AvatarIKGoal.LeftFoot, leftAnkle, leftToes, leftSole, isStill,
            HoldWeight(Mathf.Repeat(phase - 0.25f, 1f), stanceDuration, canHold), ref leftHold);
        CorrectFoot(animator, AvatarIKGoal.RightFoot, rightAnkle, rightToes, rightSole, isStill,
            HoldWeight(Mathf.Repeat(phase - 0.75f, 1f), stanceDuration, canHold), ref rightHold);
    }

    public override void OnStateExit(Animator animator, AnimatorStateInfo stateInfo, int layerIndex)
    {
        leftHold = default;
        rightHold = default;
    }

    private bool CanHoldLateralStep(Animator animator, float speed, float side, float depth)
    {
        if (!holdLateralSteps || movement == null || speed < 0.85f || Mathf.Abs(side) < 0.72f || animator.IsInTransition(0)) return false;
        Vector3 velocity = movement.HorizontalVelocity;
        if (velocity.sqrMagnitude < 0.6f) return false;
        Vector3 direction = character.transform.TransformDirection(new Vector3(side, 0f, depth));
        return Vector3.Dot(velocity.normalized, direction.normalized) >= 0.975f;
    }

    private static float HoldWeight(float phase, float duration, bool canHold)
    {
        if (!canHold) return 0f;

        // 뒤꿈치가 내려온 뒤부터 발끝이 들리기 전까지만 같은 접지 위치를 유지한다.
        float load = phase / duration;
        float enter = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.10f, 0.23f, load));
        float leave = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.88f, 0.68f, load));
        return enter * leave;
    }

    private void CorrectFoot(Animator animator, AvatarIKGoal goal, Transform ankle, Transform toes,
        SoleSample[] samples, bool isStill, float holdWeight, ref FootHold hold)
    {
        if (ankle == null || toes == null || samples == null || samples.Length == 0) return;
        Matrix4x4 ankleToWorld = ankle.localToWorldMatrix;
        Matrix4x4 toesToWorld = toes.localToWorldMatrix;
        Vector3 sole = LowestPoint(samples, ankleToWorld, toesToWorld, Vector3.up);
        if (!TryGetGround(sole, out RaycastHit hit))
        {
            hold = default;
            return;
        }

        // 경사에서는 지면 법선 쪽으로 가장 돌출된 밑창 모서리를 기준으로 삼는다.
        if (hit.normal.y < 0.999f)
            sole = LowestPoint(samples, ankleToWorld, toesToWorld, hit.normal);
        float gap = Vector3.Dot(sole - hit.point, hit.normal);
        float lift = (SoleClearance - gap) / hit.normal.y;
        if (hit.normal.y < 0.995f || gap > 0.026f) holdWeight = 0f;
        bool isLeft = goal == AvatarIKGoal.LeftFoot;
        Transform other = isLeft ? rightAnkle : leftAnkle;
        Vector3 outward = character.transform.right * (isLeft ? -1f : 1f);
        Vector3 horizontal = HoldStep(ankle, other, outward, holdWeight, ref hold);
        if (!isStill) lift = Mathf.Max(0f, lift);
        if (lift <= 0f && !isStill && horizontal.sqrMagnitude < 0.0000001f) return;

        // 보행 중 들린 발은 원래 궤적을 따른다. 발목 회전을 유지해 뒤꿈치와 발끝 구름을 살린다.
        Quaternion rotation = animator.GetIKRotation(goal);
        // 전환 양쪽에서 IK가 평가되어도 같은 발목 위치에 보정을 두 번 더하지 않는다.
        Vector3 position = ankle.position + horizontal + Vector3.up * Mathf.Clamp(lift, -0.09f, 0.22f);
        animator.SetIKPositionWeight(goal, 1f);
        animator.SetIKRotationWeight(goal, 1f);
        animator.SetIKPosition(goal, position);
        animator.SetIKRotation(goal, rotation);
    }

    private static Vector3 HoldStep(Transform ankle, Transform other, Vector3 outward, float weight, ref FootHold hold)
    {
        Vector3 target = Vector3.zero;
        if (weight <= 0f)
        {
            hold.hasAnchor = false;
        }
        else
        {
            Vector3 current = ankle.position;
            current.y = 0f;
            if (!hold.hasAnchor || (hold.anchor - current).sqrMagnitude > 0.0484f)
            {
                hold.anchor = current;
                hold.hasAnchor = true;
            }
            target = Vector3.ClampMagnitude(hold.anchor - current, MaxHoldOffset) * weight;
        }

        // 방향 반전과 발 떼기에서는 기존 오프셋을 점진적으로 해제한다.
        hold.offset = Vector3.MoveTowards(hold.offset, target, 2.6f * Time.deltaTime);
        if (other == null) return hold.offset;

        float spacing = Vector3.Dot(ankle.position - other.position, outward);
        float minOffset = -Mathf.Max(0f, spacing - 0.135f);
        float sideOffset = Vector3.Dot(hold.offset, outward);
        if (sideOffset < minOffset) hold.offset += outward * (minOffset - sideOffset);
        return hold.offset;
    }

    private static Vector3 LowestPoint(SoleSample[] samples, Matrix4x4 ankle, Matrix4x4 toes, Vector3 normal)
    {
        Vector3 lowest = Vector3.zero;
        float minimum = float.PositiveInfinity;
        foreach (SoleSample sample in samples)
        {
            Vector3 heel = ankle.MultiplyPoint3x4(sample.anklePosition);
            Vector3 toe = toes.MultiplyPoint3x4(sample.toePosition);
            Vector3 point = Vector3.LerpUnclamped(heel, toe, sample.toeWeight);
            float height = Vector3.Dot(point, normal);
            if (height < minimum)
            {
                minimum = height;
                lowest = point;
            }
        }
        return lowest;
    }

    private bool TryGetGround(Vector3 sole, out RaycastHit ground)
    {
        ground = default;
        float closest = float.PositiveInfinity;
        float minNormalY = Mathf.Cos(character.slopeLimit * Mathf.Deg2Rad);
        int count = Physics.RaycastNonAlloc(sole + Vector3.up * 0.32f, Vector3.down, groundHits, 0.65f,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = groundHits[i];
            if (hit.normal.y <= 0.01f || hit.normal.y < minNormalY || hit.distance >= closest ||
                hit.transform.IsChildOf(character.transform)) continue;
            closest = hit.distance;
            ground = hit;
        }
        return closest < float.PositiveInfinity;
    }
}
