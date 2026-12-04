using UnityEngine;

/// <summary>Page4의 기존 재장전 자세에 맞춰 3인칭 탄창의 표시 위치를 바꾼다.</summary>
[DefaultExecutionOrder(170)]
[DisallowMultipleComponent]
public sealed class Page4ReloadMagazine : MonoBehaviour
{
    [System.Serializable]
    private sealed class MagazineSlot
    {
        public WeaponAssaultRifle weapon;
        public Transform magazine;
        public AnimationClip reloadClip;
        public string statePath;
        [Min(0f)] public float extractFrame;
        [Min(0f)] public float gripBlendFrames;
        public Vector3 gripOnMagazine;
        [Min(0f)] public float approachFrame;
        [Min(0f)] public float seatFrame;

        public bool IsReady()
        {
            return weapon != null && magazine != null && magazine.parent != null &&
                reloadClip != null && !string.IsNullOrEmpty(statePath) &&
                extractFrame < approachFrame && approachFrame < seatFrame &&
                seatFrame <= reloadClip.length * reloadClip.frameRate;
        }
    }

    private enum MagazinePhase { WaitingForHand, FollowingHand, Seated }

    [SerializeField] private Animator animator;
    [SerializeField] private PlayerEquipment equipment;
    [SerializeField] private Transform supportHand;
    [SerializeField] private MagazineSlot rifle = new MagazineSlot();
    [SerializeField] private MagazineSlot pistol = new MagazineSlot();

    private int upperLayer;
    private Transform indexFinger;
    private Transform middleFinger;
    private int activeStateHash;
    private MagazineSlot activeSlot;
    private MagazinePhase phase;
    private Vector3 handLocalPosition;
    private Quaternion handLocalRotation;

    private void Awake()
    {
        upperLayer = animator != null ? animator.GetLayerIndex("UpperLayer") : -1;
        if (animator != null && animator.isHuman)
        {
            indexFinger = animator.GetBoneTransform(HumanBodyBones.LeftIndexIntermediate);
            middleFinger = animator.GetBoneTransform(HumanBodyBones.LeftMiddleIntermediate);
        }
    }

    private void OnEnable()
    {
        // 발사 스크립트가 입력과 탄약 조건을 통과한 재장전만 표시를 시작한다.
        if (rifle.weapon != null) rifle.weapon.OnReloadStarted += BeginReload;
        if (pistol.weapon != null) pistol.weapon.OnReloadStarted += BeginReload;
        if (equipment != null) equipment.OnWeaponChanged += OnWeaponChanged;
    }

    private void OnDisable()
    {
        if (rifle.weapon != null) rifle.weapon.OnReloadStarted -= BeginReload;
        if (pistol.weapon != null) pistol.weapon.OnReloadStarted -= BeginReload;
        if (equipment != null) equipment.OnWeaponChanged -= OnWeaponChanged;
        ClearReload();
    }

    private void BeginReload(WeaponAssaultRifle weapon)
    {
        if (upperLayer < 0 || equipment == null || supportHand == null || weapon != equipment.CurrentWeapon) return;
        ClearReload();

        MagazineSlot slot = weapon == rifle.weapon ? rifle : pistol;
        if (slot.weapon != weapon || !slot.IsReady()) return;
        activeStateHash = Animator.StringToHash(slot.statePath);
        activeSlot = slot;
        phase = MagazinePhase.WaitingForHand;
    }

    private void OnWeaponChanged(WeaponAssaultRifle weapon)
    {
        ClearReload();
    }

    private void LateUpdate()
    {
        if (activeSlot == null) return;
        if (animator == null || !animator.isActiveAndEnabled || supportHand == null || equipment == null ||
            activeSlot.weapon == null || equipment.CurrentWeapon != activeSlot.weapon || !activeSlot.weapon.IsReloading)
        {
            ClearReload();
            return;
        }
        if (phase == MagazinePhase.Seated) return;

        if (!TryGetReloadFrame(out float frame))
        {
            if (phase == MagazinePhase.FollowingHand) ClearReload();
            return;
        }
        if (frame >= activeSlot.seatFrame)
        {
            if (phase == MagazinePhase.FollowingHand) SeatMagazine(activeSlot);
            phase = MagazinePhase.Seated;
            return;
        }
        if (phase == MagazinePhase.WaitingForHand)
        {
            if (frame < activeSlot.extractFrame) return;

            // 분리 순간의 탄창 자세를 손 좌표계에 기록해 처음 붙는 프레임에 위치·회전 차이가 생기지 않게 한다.
            Transform magazine = activeSlot.magazine;
            handLocalPosition = supportHand.InverseTransformPoint(magazine.position);
            handLocalRotation = Quaternion.Inverse(supportHand.rotation) * magazine.rotation;
            phase = MagazinePhase.FollowingHand;
        }

        FollowHand(frame);
    }

    private bool TryGetReloadFrame(out float frame)
    {
        frame = 0f;
        AnimatorStateInfo state = animator.GetCurrentAnimatorStateInfo(upperLayer);
        if (animator.IsInTransition(upperLayer))
        {
            AnimatorStateInfo next = animator.GetNextAnimatorStateInfo(upperLayer);
            if (next.fullPathHash == activeStateHash) state = next;
        }
        if (state.fullPathHash != activeStateHash) return false;

        frame = Mathf.Max(0f, state.normalizedTime) * activeSlot.reloadClip.length * activeSlot.reloadClip.frameRate;
        return true;
    }

    private void FollowHand(float frame)
    {
        Transform magazine = activeSlot.magazine;
        Transform socket = magazine.parent;
        Vector3 handPosition = supportHand.TransformPoint(handLocalPosition);
        Quaternion handRotation = supportHand.rotation * handLocalRotation;

        if (activeSlot.gripBlendFrames > 0f && indexFinger != null && middleFinger != null)
        {
            // 탄창이 총에서 빠진 뒤 원래 손가락 사이로 탄창 표면만 맞춘다.
            Vector3 fingerContact = (indexFinger.position + middleFinger.position) * .5f;
            Vector3 grip = handRotation * Vector3.Scale(activeSlot.gripOnMagazine, magazine.lossyScale);
            float settle = (frame - activeSlot.extractFrame) / activeSlot.gripBlendFrames;
            handPosition = Vector3.Lerp(handPosition, fingerContact - grip, Mathf.SmoothStep(0f, 1f, settle));
        }

        // 손이 돌아오는 구간에서만 탄창을 결합 위치와 축으로 수렴시킨다.
        float approach = Mathf.InverseLerp(activeSlot.approachFrame, activeSlot.seatFrame, frame);
        float weight = Mathf.SmoothStep(0f, 1f, approach);
        magazine.SetPositionAndRotation(Vector3.Lerp(handPosition, socket.position, weight),
            Quaternion.Slerp(handRotation, socket.rotation, weight));
    }

    private void ClearReload()
    {
        if (activeSlot == null) return;
        if (phase == MagazinePhase.FollowingHand) SeatMagazine(activeSlot);
        activeSlot = null;
    }

    private static void SeatMagazine(MagazineSlot slot)
    {
        if (slot.magazine != null) slot.magazine.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
    }
}
