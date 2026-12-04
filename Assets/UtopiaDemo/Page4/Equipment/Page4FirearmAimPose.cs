using UnityEngine;

/// <summary>Page4에서 조준한 흉곽과 얼굴의 방향을 정렬하고 두 팔로 기존 무기 파지를 연결한다.</summary>
// 뒤에서 얹은 소총 반동(160)을 먼저 걷어낸 뒤 기준 팔 자세를 복원한다. Apply는 조준 보정(120)이 호출한다.
[DefaultExecutionOrder(165)]
[DisallowMultipleComponent]
public sealed class Page4FirearmAimPose : MonoBehaviour
{
    [SerializeField] private SkinnedMeshRenderer bindPoseMesh;
    [SerializeField] private Transform rifleSupportGrip;

    private const float BlendSeconds = .18f;
    private static readonly int PistolAimState = Animator.StringToHash("UpperLayer.PistolAim");
    private static readonly int PistolCrouchAimState = Animator.StringToHash("UpperLayer.PistolCrouchAim");
    private Animator animator;
    private int weaponLayer;
    private Joint spine;
    private Joint chest;
    private Joint upperChest;
    private Joint neck;
    private Joint head;
    private Joint leftClavicle;
    private Joint rightClavicle;
    private Transform hips;
    private Vector3 hipsForward;
    private Page4RifleAimPresentation.Arm leftArm;
    private Page4RifleAimPresentation.Arm rightArm;
    private float blend;

    private void Awake()
    {
        animator = GetComponent<Animator>();
        if (animator == null || !animator.isHuman || bindPoseMesh == null || bindPoseMesh.sharedMesh == null ||
            rifleSupportGrip == null)
        {
            enabled = false;
            return;
        }

        weaponLayer = animator.GetLayerIndex("UpperLayer");
        Transform[] bones = bindPoseMesh.bones;
        Matrix4x4[] bindPoses = bindPoseMesh.sharedMesh.bindposes;
        // 메시 기준 정면, 위쪽을 각 뼈의 바인드 공간으로 옮긴다.
        Vector3 forward = bindPoseMesh.transform.InverseTransformDirection(animator.transform.forward);
        Vector3 up = bindPoseMesh.transform.InverseTransformDirection(animator.transform.up);
        spine = new Joint(animator.GetBoneTransform(HumanBodyBones.Spine), bones, bindPoses, forward, up);
        chest = new Joint(animator.GetBoneTransform(HumanBodyBones.Chest), bones, bindPoses, forward, up);
        upperChest = new Joint(animator.GetBoneTransform(HumanBodyBones.UpperChest), bones, bindPoses, forward, up);
        neck = new Joint(animator.GetBoneTransform(HumanBodyBones.Neck), bones, bindPoses, forward, up);
        head = new Joint(animator.GetBoneTransform(HumanBodyBones.Head), bones, bindPoses, forward, up);
        hips = animator.GetBoneTransform(HumanBodyBones.Hips);
        int hipsIndex = System.Array.IndexOf(bones, hips);
        if (hipsIndex >= 0 && hipsIndex < bindPoses.Length) hipsForward = bindPoses[hipsIndex].MultiplyVector(forward).normalized;
        leftClavicle = new Joint(animator.GetBoneTransform(HumanBodyBones.LeftShoulder));
        rightClavicle = new Joint(animator.GetBoneTransform(HumanBodyBones.RightShoulder));
        leftArm = new Page4RifleAimPresentation.Arm(animator, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand);
        rightArm = new Page4RifleAimPresentation.Arm(animator, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand);
        enabled = spine.HasBindAxes && chest.HasBindAxes && upperChest.HasBindAxes && head.HasBindAxes &&
            hipsForward != Vector3.zero && leftClavicle.Bone != null && rightClavicle.Bone != null && leftArm.IsValid && rightArm.IsValid;
    }

    private void Update()
    {
        RestoreArms();
    }

    internal float UpdateBlend(bool requested, float aimWeight)
    {
        if (!isActiveAndEnabled) return 0f;
        blend = Mathf.MoveTowards(blend, requested ? 1f : 0f, Time.deltaTime / BlendSeconds);
        // 기존 조준 가중치를 넘지 않고 어깨와 팔이 들어오고 빠지는 양끝의 속도를 낮춘다.
        return Mathf.Min(Mathf.SmoothStep(0f, 1f, blend), aimWeight);
    }

    internal void Apply(Vector3 viewForward, WeaponName weapon, float weight, bool followSupportGrip, Transform pistolMuzzle)
    {
        bool isRifle = weapon == WeaponName.AssaultRifle;
        Vector3 animatedLeftShoulder = leftArm.Root.position;
        Vector3 animatedRightShoulder = rightArm.Root.position;
        Vector3 rightWrist = rightArm.Hand.position;
        Quaternion rightRotation = rightArm.Hand.rotation;
        Vector3 leftGrip = leftArm.Hand.position;
        Quaternion leftRotation = leftArm.Hand.rotation;
        if (isRifle && followSupportGrip)
        {
            leftGrip = Vector3.Lerp(leftGrip, rifleSupportGrip.position, weight);
            leftRotation = Quaternion.Slerp(leftRotation, rifleSupportGrip.rotation, weight);
        }
        Vector3 gripOffset = leftGrip - rightWrist;
        Vector3 muzzlePosition = Vector3.zero;
        Vector3 boreAxis = Vector3.forward;
        float pistolRoll = 0f;
        if (pistolMuzzle != null)
        {
            muzzlePosition = pistolMuzzle.position;
            boreAxis = pistolMuzzle.forward;
            Vector3 vertical = Vector3.ProjectOnPlane(Vector3.up, boreAxis);
            if (vertical.sqrMagnitude > .0001f)
            {
                // Page4 권총은 총구 소켓의 위쪽 축과 슬라이드 윗면의 법선이 일치한다.
                float roll = Vector3.SignedAngle(vertical, pistolMuzzle.up, boreAxis);
                pistolRoll = -roll * Mathf.Min(weight, GetPistolAimWeight());
            }
        }

        AlignTorso(viewForward, weight);
        AlignShoulders(viewForward, isRifle, weight);

        // 견착점이 어깨를 따라가되 반대편 팔의 실제 길이가 허용하는 범위에서 총과 두 손을 함께 옮긴다.
        Vector3 rightShoulderDelta = rightArm.Root.position - animatedRightShoulder;
        Vector3 leftShoulderDelta = leftArm.Root.position - animatedLeftShoulder;
        Vector3 gripTarget = rightWrist + (isRifle ? rightShoulderDelta : (leftShoulderDelta + rightShoulderDelta) * .5f);
        for (int i = 0; i < 3; i++)
        {
            gripTarget = leftArm.LimitReach(gripTarget + gripOffset) - gripOffset;
            gripTarget = rightArm.LimitReach(gripTarget);
        }
        if (Mathf.Abs(pistolRoll) > .01f)
        {
            Vector3 pivot = muzzlePosition + (gripTarget - rightWrist);
            // 총열 축을 중심으로 두 손을 함께 옮긴다. 팔의 남은 가동 범위 안에서만 기울기를 편다.
            for (int attempt = 0; attempt < 4; attempt++)
            {
                Quaternion level = Quaternion.AngleAxis(pistolRoll, boreAxis);
                Vector3 target = pivot + level * (gripTarget - pivot);
                Vector3 offset = level * gripOffset;
                Vector3 leftTarget = target + offset;
                if ((rightArm.LimitReach(target) - target).sqrMagnitude <= .000001f &&
                    (leftArm.LimitReach(leftTarget) - leftTarget).sqrMagnitude <= .000001f)
                {
                    gripTarget = target;
                    gripOffset = offset;
                    rightRotation = level * rightRotation;
                    leftRotation = level * leftRotation;
                    break;
                }
                pistolRoll *= .5f;
            }
        }
        rightArm.Match(gripTarget, rightRotation);
        leftArm.Match(rightArm.Hand.position + gripOffset, leftRotation);
    }

    private float GetPistolAimWeight()
    {
        if (weaponLayer < 0) return 0f;
        float current = IsPistolAim(animator.GetCurrentAnimatorStateInfo(weaponLayer)) ? 1f : 0f;
        if (animator.IsInTransition(weaponLayer))
        {
            float next = IsPistolAim(animator.GetNextAnimatorStateInfo(weaponLayer)) ? 1f : 0f;
            float progress = Mathf.Clamp01(animator.GetAnimatorTransitionInfo(weaponLayer).normalizedTime);
            current = Mathf.Lerp(current, next, progress);
        }
        return current * animator.GetLayerWeight(weaponLayer);
    }

    private static bool IsPistolAim(AnimatorStateInfo state)
    {
        return state.fullPathHash == PistolAimState || state.fullPathHash == PistolCrouchAimState;
    }

    private void AlignTorso(Vector3 viewForward, float weight)
    {
        Vector3 pelvis = Vector3.ProjectOnPlane(hips.TransformDirection(hipsForward), Vector3.up);
        Vector3 spineForward = Vector3.Slerp(viewForward, pelvis.normalized, .5f);
        Quaternion spineGoal = spine.Facing(spineForward, .35f, weight);
        Quaternion chestGoal = chest.Facing(viewForward, .75f, weight);
        Quaternion upperGoal = upperChest.Facing(viewForward, .75f, weight);
        Quaternion faceGoal = head.Facing(viewForward, .55f, weight);

        // 골반 위 첫 마디가 골반과 가슴 사이를 잇고 각 가슴 마디가 같은 정면을 바라본다.
        spine.SetWorldRotation(spineGoal);
        chest.SetWorldRotation(chestGoal);
        upperChest.SetWorldRotation(upperGoal);
        if (neck.Bone != null)
        {
            float remainingYaw = Vector3.SignedAngle(head.HorizontalForward,
                Vector3.ProjectOnPlane(faceGoal * head.LocalForward, Vector3.up), Vector3.up);
            neck.SetWorldRotation(Quaternion.AngleAxis(remainingYaw * .4f, Vector3.up) * neck.Bone.rotation);
        }
        head.SetWorldRotation(faceGoal);
    }

    private void AlignShoulders(Vector3 viewForward, bool isRifle, float weight)
    {
        float heightDifference = rightArm.Root.position.y - leftArm.Root.position.y;
        float preferredDifference = Mathf.Clamp(heightDifference * .45f, -.022f, .022f);
        Vector3 height = Vector3.up * ((preferredDifference - heightDifference) * .5f);
        // 소총은 앞손 쪽 쇄골을 조금 내어 주고 개머리판 쪽 쇄골을 뒤로 보낸다.
        Vector3 brace = isRifle ? viewForward * .026f : Vector3.zero;
        leftClavicle.AimChild(leftArm.Root, brace - height, weight);
        rightClavicle.AimChild(rightArm.Root, height - brace, weight);
    }

    internal void RestoreTorso()
    {
        spine.Restore();
        chest.Restore();
        upperChest.Restore();
        neck.Restore();
        head.Restore();
    }

    internal void ResetBlend()
    {
        blend = 0f;
    }

    private void RestoreArms()
    {
        leftClavicle.Restore();
        rightClavicle.Restore();
        leftArm.Restore();
        rightArm.Restore();
    }

    private void OnDisable()
    {
        RestoreTorso();
        RestoreArms();
        ResetBlend();
    }

    private struct Joint
    {
        internal readonly Transform Bone;
        private readonly Quaternion bindOrientation;
        internal readonly Vector3 LocalForward;
        private Quaternion animatedRotation;
        private Quaternion appliedRotation;
        private bool hasOffset;

        internal Joint(Transform bone)
        {
            this = default;
            Bone = bone;
        }

        internal Joint(Transform bone, Transform[] bones, Matrix4x4[] bindPoses, Vector3 forward, Vector3 up)
            : this(bone)
        {
            if (bone == null) return;
            int index = System.Array.IndexOf(bones, bone);
            if (index < 0 || index >= bindPoses.Length) return;
            LocalForward = bindPoses[index].MultiplyVector(forward).normalized;
            Vector3 localUp = bindPoses[index].MultiplyVector(up).normalized;
            bindOrientation = Quaternion.LookRotation(LocalForward, localUp);
        }

        internal bool HasBindAxes => Bone != null && LocalForward != Vector3.zero;
        internal Vector3 HorizontalForward => Vector3.ProjectOnPlane(Bone.TransformDirection(LocalForward), Vector3.up);

        internal Quaternion Facing(Vector3 direction, float rollCorrection, float weight)
        {
            Vector3 forward = Bone.TransformDirection(LocalForward);
            float yaw = Vector3.SignedAngle(HorizontalForward, direction, Vector3.up);
            Quaternion turn = Quaternion.AngleAxis(yaw, Vector3.up);
            Quaternion regular = turn * Bone.rotation;
            Quaternion upright = Quaternion.LookRotation(turn * forward, Vector3.up) * Quaternion.Inverse(bindOrientation);
            Quaternion goal = Quaternion.Slerp(regular, upright, rollCorrection);
            return Quaternion.Slerp(Bone.rotation, goal, weight);
        }

        internal void AimChild(Transform child, Vector3 displacement, float weight)
        {
            Vector3 offset = child.position - Bone.position;
            Quaternion turn = Quaternion.FromToRotation(offset, offset + displacement);
            SetWorldRotation(Quaternion.Slerp(Quaternion.identity, turn, weight) * Bone.rotation);
        }

        internal void SetWorldRotation(Quaternion rotation)
        {
            animatedRotation = Bone.localRotation;
            Bone.rotation = rotation;
            appliedRotation = Bone.localRotation;
            hasOffset = true;
        }

        internal void Restore()
        {
            if (!hasOffset) return;
            if (Bone != null && Mathf.Abs(Quaternion.Dot(Bone.localRotation, appliedRotation)) > .999999f)
                Bone.localRotation = animatedRotation;
            hasOffset = false;
        }
    }
}
