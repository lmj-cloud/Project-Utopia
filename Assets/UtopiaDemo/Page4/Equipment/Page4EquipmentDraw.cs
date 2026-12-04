using System;
using UnityEngine;

/// <summary>Page4 장착 포즈의 접촉 시점과 플레이어 몸에 붙는 보관용 Renderer를 맞춘다.</summary>
[DefaultExecutionOrder(130)]
public sealed class Page4EquipmentDraw : MonoBehaviour
{
    [Serializable]
    private sealed class DrawSlot
    {
        public PlayerEquipmentKind kind;
        public string state;
        public int contactFrame;
        public float duration;
        public Transform storedGrip;
        public Renderer[] storedRenderers;
    }

    private const float FramesPerSecond = 30f;
    private const float IntroBlend = 0.105f;
    private const float GunOutroBlend = 0.23f;
    private const float ReachBefore = 0.11f;
    private const float ReachAfter = 0.07f;
    private const float PistolWristReachBefore = 0.205f;
    private const float GunLocomotionLead = 0.065f;
    private const float GunLocomotionBlend = 0.12f;
    private const float DaggerOutroBlend = 0.255f;
    private const float DaggerLocomotionLead = 0.105f;
    private const float DaggerLocomotionBlend = 0.10f;
    private const float LowReadyGripDepth = 0.016f;
    private const float RaisedGripDepth = 0.024f;
    private static readonly int PistolLocomotion = Animator.StringToHash("Base Layer.Pistol.Locomotion");
    private static readonly int PistolAimUpper = Animator.StringToHash("UpperLayer.PistolAim");
    private static readonly int PistolCrouchAimUpper = Animator.StringToHash("UpperLayer.PistolCrouchAim");
    private static readonly int PistolFireUpper = Animator.StringToHash("UpperLayer.PistolFire");
    // 실제 장갑과 손잡이 메시에서 측정한 오른손 축 기준 거리(m). 총구 방향은 유지한다.
    private static readonly Vector3 PistolGripOffsetMeters = new Vector3(0.02058f, -0.03490f, -0.00936f);

    [SerializeField] private PlayerController player;
    [SerializeField] private PlayerEquipment equipment;
    [SerializeField] private PlayerAnimatorController playerAnimator;
    [SerializeField] private Transform rightUpperArm;
    [SerializeField] private Transform rightLowerArm;
    [SerializeField] private Transform rightHand;
    [SerializeField] private DrawSlot[] slots;

    private DrawSlot activeSlot;
    private bool hasTransferred;
    private bool hasRestoredLocomotion;
    private float lastEvaluatedAt;
    private float gripMatchedAt;
    private Vector3 lastGripBend;
    private Transform pistolMount;
    private Vector3 originalPistolPosition;
    private Vector3 lowReadyPistolPosition;
    private Vector3 pistolGripDepthAxis;
    private int pistolUpperLayer;
    private int pistolDrawLayer;

    public bool IsDrawing => activeSlot != null;
    internal bool IsHandModelVisible => !IsDrawing || hasTransferred;

    internal bool TryBegin(PlayerEquipmentKind kind)
    {
        if (!isActiveAndEnabled || slots == null || playerAnimator == null ||
            rightUpperArm == null || rightLowerArm == null || rightHand == null)
        {
            return false;
        }

        foreach (DrawSlot slot in slots)
        {
            if (slot == null || slot.kind != kind || slot.storedGrip == null || slot.duration <= 0f) continue;
            if (!playerAnimator.PlayEquipmentDraw(slot.state)) return false;

            activeSlot = slot;
            hasTransferred = false;
            hasRestoredLocomotion = false;
            lastEvaluatedAt = Time.time;
            lastGripBend = Vector3.zero;
            return true;
        }
        return false;
    }

    internal void RefreshStoredModels(bool isVisible)
    {
        if (equipment == null || slots == null) return;

        foreach (DrawSlot slot in slots)
        {
            if (slot == null || slot.storedRenderers == null) continue;
            bool isInHand = slot.kind == equipment.CurrentKind && IsHandModelVisible;
            bool show = isVisible && isActiveAndEnabled && !isInHand && equipment.HasOwnership(slot.kind);
            foreach (Renderer renderer in slot.storedRenderers)
            {
                if (renderer != null) renderer.enabled = show;
            }
        }
    }

    private void LateUpdate()
    {
        UpdateEquipmentDraw();
        UpdatePistolGrip();
    }

    // 권총과 총구가 같은 소켓을 따라간다. 장착·조준·발사 상체가 섞일 때는 원래 부착점으로 복귀한다.
    private void UpdatePistolGrip()
    {
        if (equipment == null || playerAnimator == null) return;
        Animator animator = playerAnimator.CombatAnimator;
        if (animator == null || !animator.isInitialized) return;
        if (pistolMount == null)
        {
            if (rightHand == null || equipment.CurrentKind != PlayerEquipmentKind.Pistol || equipment.CurrentWeapon == null) return;
            Transform mount = equipment.CurrentWeapon.transform;
            if (mount.parent != rightHand) return;
            pistolMount = mount;
            originalPistolPosition = mount.localPosition;
            lowReadyPistolPosition = originalPistolPosition + rightHand.InverseTransformVector(rightHand.rotation * PistolGripOffsetMeters);
            // Page4 권총 총구는 소켓의 -Z를 향한다. 손가락을 맞춘 뒤 남은 간격은 총열 축을 따라 조정한다.
            pistolGripDepthAxis = rightHand.InverseTransformVector(mount.forward);
            pistolUpperLayer = animator.GetLayerIndex("UpperLayer");
            pistolDrawLayer = animator.GetLayerIndex("EquipmentDraw");
        }

        float weight = 0f;
        float raisedWeight = 0f;
        if (equipment.CurrentKind == PlayerEquipmentKind.Pistol)
        {
            if (animator.GetCurrentAnimatorStateInfo(0).fullPathHash == PistolLocomotion) weight = 1f;
            if (animator.IsInTransition(0))
            {
                float target = animator.GetNextAnimatorStateInfo(0).fullPathHash == PistolLocomotion ? 1f : 0f;
                weight = Mathf.Lerp(weight, target, animator.GetAnimatorTransitionInfo(0).normalizedTime);
            }
            if (pistolUpperLayer >= 0)
            {
                float upperWeight = animator.GetLayerWeight(pistolUpperLayer);
                weight *= 1f - upperWeight;
                raisedWeight = upperWeight * GetRaisedPistolGripWeight(animator);
            }
            if (pistolDrawLayer >= 0)
            {
                float locomotionWeight = 1f - animator.GetLayerWeight(pistolDrawLayer);
                weight *= locomotionWeight;
                raisedWeight *= locomotionWeight;
            }
        }

        float gripDepth = weight * LowReadyGripDepth + raisedWeight * RaisedGripDepth;
        // 기존 탄창이 왼손에 넘어가는 순간에는 재장전용 부착 좌표를 사용한다.
        if (equipment.CurrentWeapon != null && equipment.CurrentWeapon.IsReloading) gripDepth = 0f;
        pistolMount.localPosition = Vector3.Lerp(originalPistolPosition, lowReadyPistolPosition, weight) +
            pistolGripDepthAxis * gripDepth;
    }

    private float GetRaisedPistolGripWeight(Animator animator)
    {
        int currentState = animator.GetCurrentAnimatorStateInfo(pistolUpperLayer).fullPathHash;
        float weight = UsesRaisedPistolGrip(currentState) ? 1f : 0f;
        if (animator.IsInTransition(pistolUpperLayer))
        {
            int nextState = animator.GetNextAnimatorStateInfo(pistolUpperLayer).fullPathHash;
            float next = UsesRaisedPistolGrip(nextState) ? 1f : 0f;
            weight = Mathf.Lerp(weight, next, animator.GetAnimatorTransitionInfo(pistolUpperLayer).normalizedTime);
        }
        return weight;
    }

    private static bool UsesRaisedPistolGrip(int state)
    {
        return state == PistolAimUpper || state == PistolCrouchAimUpper || state == PistolFireUpper;
    }

    private void UpdateEquipmentDraw()
    {
        if (!IsDrawing) return;
        if (player == null || !player.CanControlPlayer || !player.IsAlive || playerAnimator.IsHitReacting)
        {
            CancelDraw(player != null && player.IsAlive && !playerAnimator.IsHitReacting);
            return;
        }
        if (!playerAnimator.TryGetEquipmentDrawTime(out float normalizedTime))
        {
            // Animator.Play 요청 및 다음 상태 평가에 필요한 짧은 시간만 허용한다.
            if (Time.time - lastEvaluatedAt > 0.25f) CancelDraw(true);
            return;
        }
        lastEvaluatedAt = Time.time;

        float elapsed = normalizedTime * activeSlot.duration;
        float contact = (activeSlot.contactFrame - 1) / FramesPerSecond;
        float outroBlend = activeSlot.kind == PlayerEquipmentKind.Dagger ? DaggerOutroBlend : GunOutroBlend;
        float enter = Mathf.InverseLerp(0f, IntroBlend, elapsed);
        float leave = Mathf.InverseLerp(activeSlot.duration, activeSlot.duration - outroBlend, elapsed);
        playerAnimator.SetEquipmentDrawWeight(Mathf.SmoothStep(0f, 1f, Mathf.Min(enter, leave)));

        bool transfer = !hasTransferred && elapsed >= contact;
        if (transfer) gripMatchedAt = elapsed;
        float release = 1f;
        if (transfer || hasTransferred)
        {
            release = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(gripMatchedAt, gripMatchedAt + ReachAfter, elapsed));
        }

        // 움직이는 허벅지의 각도를 손목이 먼저 따라간다. 손 위치 보정은 접촉 직전까지 기다린다.
        float wristLead = ReachBefore;
        if (activeSlot.kind == PlayerEquipmentKind.Pistol) wristLead = PistolWristReachBefore;
        float reach = Mathf.InverseLerp(contact - ReachBefore, contact - .015f, elapsed);
        float wristReach = Mathf.InverseLerp(contact - wristLead, contact - .015f, elapsed);
        float reachWeight = Mathf.SmoothStep(0f, 1f, reach) * release;
        float wristWeight = Mathf.SmoothStep(0f, 1f, wristReach) * release;
        MatchStoredGrip(reachWeight, wristWeight);
        if (transfer)
        {
            hasTransferred = true;
            equipment.RefreshDisplays();
        }

        float restoreAt = activeSlot.duration - outroBlend - GunLocomotionLead;
        float locomotionBlend = GunLocomotionBlend;
        if (activeSlot.kind == PlayerEquipmentKind.Dagger)
        {
            // 칼을 드는 동안 현재 보행 위상의 단검 준비 자세를 먼저 연결해 빈 왼손도 같은 흐름으로 복귀시킨다.
            restoreAt = activeSlot.duration - outroBlend - DaggerLocomotionLead;
            locomotionBlend = DaggerLocomotionBlend;
        }

        // 장착 후반의 입력 변경도 반영한다. 같은 목적지에는 Animator가 새 전환을 시작하지 않는다.
        if (elapsed >= restoreAt)
        {
            hasRestoredLocomotion = true;
            playerAnimator.BlendEquipmentDrawLocomotion(locomotionBlend);
        }
        if (normalizedTime >= 1f) FinishDraw(!hasRestoredLocomotion, true);
    }

    /// <summary>Animator가 결정한 팔꿈치 굽힘을 따라가면서 오른손만 실제 그립에 도달시킨다.</summary>
    private void MatchStoredGrip(float positionWeight, float rotationWeight)
    {
        if (positionWeight <= 0f && rotationWeight <= 0f) return;

        Transform grip = activeSlot.storedGrip;
        // 보관 소켓에 연결된 그립은 모델 축이 아니라 오른손 본의 목표 좌표계다.
        Quaternion wristRotation = Quaternion.Slerp(rightHand.rotation, grip.rotation, rotationWeight);
        if (positionWeight > 0f) MatchGripPosition(grip.position, positionWeight);
        if (activeSlot.kind == PlayerEquipmentKind.Pistol) SharePistolWristRoll(wristRotation);
        rightHand.rotation = wristRotation;
    }

    private void MatchGripPosition(Vector3 gripPosition, float weight)
    {
        Vector3 shoulder = rightUpperArm.position;
        Vector3 elbow = rightLowerArm.position;
        Vector3 wrist = rightHand.position;
        Vector3 target = Vector3.Lerp(wrist, gripPosition, weight);
        float upperLength = Vector3.Distance(shoulder, elbow);
        float lowerLength = Vector3.Distance(elbow, wrist);
        Vector3 offset = target - shoulder;
        if (upperLength < .001f || lowerLength < .001f || offset.sqrMagnitude < .000001f) return;

        Vector3 axis = offset.normalized;
        Vector3 animatedAxis = (wrist - shoulder).normalized;
        Vector3 bend = Vector3.ProjectOnPlane(elbow - shoulder, animatedAxis);
        // 보정 대상 축에 바로 투영하면 팔이 거의 펴졌을 때 팔꿈치가 반대쪽으로 넘어갈 수 있다.
        if (bend.sqrMagnitude >= .000025f)
            lastGripBend = transform.InverseTransformDirection(bend.normalized);
        else
            bend = Vector3.ProjectOnPlane(transform.TransformDirection(lastGripBend), animatedAxis);
        if (bend.sqrMagnitude < .000001f) bend = Vector3.ProjectOnPlane(transform.right, animatedAxis);
        if (bend.sqrMagnitude < .000001f) bend = Vector3.ProjectOnPlane(transform.up, animatedAxis);
        bend = Quaternion.FromToRotation(animatedAxis, axis) * bend.normalized;

        float distance = Mathf.Clamp(offset.magnitude, Mathf.Abs(upperLength - lowerLength) + .0001f,
            upperLength + lowerLength - .0001f);
        float projection = (upperLength * upperLength - lowerLength * lowerLength + distance * distance) / (2f * distance);
        float height = Mathf.Sqrt(Mathf.Max(0f, upperLength * upperLength - projection * projection));

        Vector3 newElbow = shoulder + axis * projection + bend * height;
        rightUpperArm.rotation = Quaternion.FromToRotation(elbow - shoulder, newElbow - shoulder) * rightUpperArm.rotation;
        Vector3 forearm = rightHand.position - rightLowerArm.position;
        Vector3 newForearm = shoulder + axis * distance - rightLowerArm.position;
        rightLowerArm.rotation = Quaternion.FromToRotation(forearm, newForearm) * rightLowerArm.rotation;
    }

    private void SharePistolWristRoll(Quaternion wristRotation)
    {
        Vector3 forearmAxis = (rightHand.position - rightLowerArm.position).normalized;
        Quaternion correction = wristRotation * Quaternion.Inverse(rightHand.rotation);
        Vector3 imaginary = new Vector3(correction.x, correction.y, correction.z);
        float roll = 2f * Mathf.Atan2(Vector3.Dot(imaginary, forearmAxis), correction.w) * Mathf.Rad2Deg;
        // 전완의 길이 축으로만 분담해 접촉 위치를 움직이지 않는다.
        rightLowerArm.rotation = Quaternion.AngleAxis(Mathf.DeltaAngle(0f, roll) * 0.55f, forearmAxis) * rightLowerArm.rotation;
    }

    internal void CancelDraw(bool restoreLocomotion)
    {
        FinishDraw(restoreLocomotion, false);
    }

    private void FinishDraw(bool restoreLocomotion, bool completed)
    {
        if (!IsDrawing) return;

        activeSlot = null;
        hasTransferred = false;
        // Animator가 다음 Update를 먼저 실행해도 장착 잠금이 풀린 현재 조준 입력을 사용한다.
        if (completed && player != null) player.RefreshWeaponAimInput();
        playerAnimator.EndEquipmentDraw(restoreLocomotion, completed);
        if (equipment != null) equipment.RefreshDisplays();
    }

    private void OnDisable()
    {
        if (pistolMount != null) pistolMount.localPosition = originalPistolPosition;
        CancelDraw(true);
        RefreshStoredModels(false);
    }
}
