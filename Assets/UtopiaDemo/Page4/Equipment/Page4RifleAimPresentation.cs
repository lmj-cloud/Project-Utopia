using UnityEngine;

/// <summary>Page4 소총 조준 파지를 유지하고 실제 발사마다 화면에 작은 반동을 겹친다.</summary>
// 기존 조준 보정(120)과 총구 판정(150)이 끝난 뒤 화면에 보이는 팔만 갱신한다.
[DefaultExecutionOrder(160)]
[DisallowMultipleComponent]
public sealed class Page4RifleAimPresentation : MonoBehaviour
{
    [SerializeField] private WeaponAssaultRifle rifle;
    [SerializeField] private Transform muzzle;
    [SerializeField] private Transform supportGrip;

    private const float GripBlendSeconds = 0.14f;
    private const float RecoilAttackSeconds = 0.025f;
    private const float RecoilDuration = 0.145f;
    private const float RecoilTravel = 0.014f;
    private const float RecoilPitch = 1.8f;

    private PlayerController player;
    private PlayerAnimatorController animationDriver;
    private PlayerCameraController view;
    private PlayerMovement movement;
    private Animator animator;
    private Arm rightArm;
    private Arm leftArm;
    private float supportWeight;
    private float lastShot = float.NegativeInfinity;
    private float previousShot = float.NegativeInfinity;

    internal bool AppliesToCurrentRifle => isActiveAndEnabled && rifle != null && muzzle != null &&
        supportGrip != null && player != null && player.CurrentWeapon == rifle && view != null && view.IsThirdPerson;

    internal bool UsesStandingAim => AppliesToCurrentRifle && player.IsAiming && !movement.IsCrouching;

    internal bool HandlesAimRecoil => AppliesToCurrentRifle && player.IsAiming && player.CanApplyRifleAim &&
        animator != null && animator.isActiveAndEnabled && leftArm.IsValid && rightArm.IsValid &&
        !animationDriver.IsHitReacting;

    private void Awake()
    {
        player = GetComponent<PlayerController>();
        animationDriver = GetComponent<PlayerAnimatorController>();
        view = GetComponent<PlayerCameraController>();
        movement = GetComponent<PlayerMovement>();
        if (animationDriver == null || movement == null) { enabled = false; return; }

        animator = animationDriver.CombatAnimator;
        if (animator == null || !animator.isHuman) { enabled = false; return; }
        leftArm = new Arm(animator, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand);
        rightArm = new Arm(animator, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand);
    }

    private void OnEnable()
    {
        if (rifle != null) rifle.OnFired += RecordShot;
    }

    private void OnDisable()
    {
        if (rifle != null) rifle.OnFired -= RecordShot;
        RestoreArms();
        ClearPresentation();
    }

    private void Update()
    {
        // 렌더링에 더한 회전을 걷어내 이번 프레임의 조준과 사격은 원래 Animator 자세에서 계산한다.
        RestoreArms();
    }

    private void RecordShot(Vector3 targetPoint)
    {
        if (!HandlesAimRecoil) return;
        previousShot = lastShot;
        lastShot = Time.time;
    }

    private void LateUpdate()
    {
        float equipmentWeight = animationDriver.EquipmentAimWeight;
        if (!AppliesToCurrentRifle || (!player.CanApplyRifleAim && equipmentWeight <= 0f) || animator == null ||
            !animator.isActiveAndEnabled || animationDriver.IsHitReacting)
        {
            ClearPresentation();
            return;
        }

        bool requested = HandlesAimRecoil || equipmentWeight > 0f;
        supportWeight = Mathf.MoveTowards(supportWeight, requested ? 1f : 0f, Time.deltaTime / GripBlendSeconds);
        float recoil = Pulse(Time.time - lastShot) + Pulse(Time.time - previousShot);
        if (recoil > 0f && rightArm.IsValid)
        {
            // 팔꿈치가 향하던 쪽을 유지하면서 총과 손을 함께 짧게 뒤로 보내고 총구를 들어 올린다.
            Vector3 target = rightArm.Hand.position - muzzle.forward * (RecoilTravel * recoil);
            Quaternion rotation = Quaternion.AngleAxis(-RecoilPitch * recoil, muzzle.right) * rightArm.Hand.rotation;
            rightArm.Match(target, rotation);
        }

        if (supportWeight <= 0f || !leftArm.IsValid) return;
        float weight = Mathf.SmoothStep(0f, 1f, supportWeight);
        if (animationDriver.IsPreparingEquipmentDrawPose) weight *= equipmentWeight;
        Vector3 grip = Vector3.Lerp(leftArm.Hand.position, supportGrip.position, weight);
        Quaternion gripRotation = Quaternion.Slerp(leftArm.Hand.rotation, supportGrip.rotation, weight);
        leftArm.Match(grip, gripRotation);
    }

    private static float Pulse(float age)
    {
        if (age < 0f || age >= RecoilDuration) return 0f;
        if (age < RecoilAttackSeconds) return Mathf.SmoothStep(0f, 1f, age / RecoilAttackSeconds);
        float recovery = (age - RecoilAttackSeconds) / (RecoilDuration - RecoilAttackSeconds);
        return 1f - Mathf.SmoothStep(0f, 1f, recovery);
    }

    private void ClearPresentation()
    {
        supportWeight = 0f;
        lastShot = float.NegativeInfinity;
        previousShot = float.NegativeInfinity;
    }

    private void RestoreArms()
    {
        rightArm.Restore();
        leftArm.Restore();
    }

    internal struct Arm
    {
        private readonly Transform upper;
        private readonly Transform lower;
        public readonly Transform Hand;
        private Quaternion upperPose;
        private Quaternion lowerPose;
        private Quaternion handPose;
        private Quaternion appliedUpper;
        private Quaternion appliedLower;
        private Quaternion appliedHand;
        private bool hasOffset;

        public Arm(Animator animator, HumanBodyBones upper, HumanBodyBones lower, HumanBodyBones hand)
        {
            this = default;
            this.upper = animator.GetBoneTransform(upper);
            this.lower = animator.GetBoneTransform(lower);
            Hand = animator.GetBoneTransform(hand);
        }

        public bool IsValid => upper != null && lower != null && Hand != null;
        internal Transform Root => upper;

        internal Vector3 LimitReach(Vector3 target)
        {
            float upperLength = Vector3.Distance(upper.position, lower.position);
            float lowerLength = Vector3.Distance(lower.position, Hand.position);
            // 양손 그립을 옮길 때 팔꿈치가 완전히 펴지기 전에 멈춘다.
            float reach = (upperLength + lowerLength) * .973f;
            return upper.position + Vector3.ClampMagnitude(target - upper.position, reach);
        }

        public void Match(Vector3 target, Quaternion rotation)
        {
            Vector3 origin = upper.position;
            Vector3 elbow = lower.position - origin;
            Vector3 wrist = Hand.position - origin;
            Vector3 reach = target - origin;
            float upperLength = elbow.magnitude;
            float lowerLength = (wrist - elbow).magnitude;
            if (reach.sqrMagnitude < .000001f || upperLength < .001f || lowerLength < .001f) return;

            Vector3 axis = reach.normalized;
            Vector3 bend = Vector3.ProjectOnPlane(elbow, wrist.normalized);
            bend = Vector3.ProjectOnPlane(bend, axis);
            if (bend.sqrMagnitude < .000001f) return;

            // 두 팔뼈 길이로 목표 팔꿈치를 구한다. 현재 굽힘 방향으로 풀어 프레임마다 팔꿈치가 뒤집히지 않게 한다.
            float distance = Mathf.Clamp(reach.magnitude, Mathf.Abs(upperLength - lowerLength) + .001f,
                upperLength + lowerLength - .001f);
            float longitudinal = (upperLength * upperLength - lowerLength * lowerLength + distance * distance) / (2f * distance);
            float lateral = Mathf.Sqrt(Mathf.Max(0f, upperLength * upperLength - longitudinal * longitudinal));
            Vector3 desiredElbow = axis * longitudinal + bend.normalized * lateral;
            Vector3 desiredWrist = origin + axis * distance;

            upperPose = upper.localRotation;
            lowerPose = lower.localRotation;
            handPose = Hand.localRotation;
            upper.rotation = Quaternion.FromToRotation(elbow, desiredElbow) * upper.rotation;
            lower.rotation = Quaternion.FromToRotation(Hand.position - lower.position, desiredWrist - lower.position) * lower.rotation;
            Hand.rotation = rotation;
            appliedUpper = upper.localRotation;
            appliedLower = lower.localRotation;
            appliedHand = Hand.localRotation;
            hasOffset = true;
        }

        public void Restore()
        {
            if (!hasOffset) return;
            RestoreIfUnchanged(upper, appliedUpper, upperPose);
            RestoreIfUnchanged(lower, appliedLower, lowerPose);
            RestoreIfUnchanged(Hand, appliedHand, handPose);
            hasOffset = false;
        }

        private static void RestoreIfUnchanged(Transform bone, Quaternion applied, Quaternion pose)
        {
            if (bone != null && Mathf.Abs(Quaternion.Dot(bone.localRotation, applied)) > .999999f)
                bone.localRotation = pose;
        }
    }
}
