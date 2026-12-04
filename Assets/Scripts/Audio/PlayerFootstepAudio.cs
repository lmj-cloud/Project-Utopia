using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Animator가 평가한 좌우 밑창의 실제 접촉 시작에만 발소리를 재생한다.</summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(100)]
public sealed class PlayerFootstepAudio : MonoBehaviour
{
    [Serializable]
    private struct SoleSample
    {
        public Vector3 anklePoint;
        public Vector3 toePoint;
        public float toeWeight;
    }

    [Serializable]
    private struct SurfaceBinding
    {
        public Collider collider;
        public FootstepSurface surface;
    }

    private struct Foot
    {
        public Transform ankle;
        public Transform toes;
        public SoleSample[] samples;
        public bool isTouching;
        public float separationTime;
    }

    [SerializeField] private PlayerMovement movement;
    [SerializeField] private PlayerController player;
    [SerializeField] private PlayerStatus status;
    [SerializeField] private Animator animator;
    [SerializeField] private AudioSource source;
    [SerializeField] private CommonSoundClips clips;

    [Header("밑창과 보행 상태")]
    [SerializeField] private SoleSample[] leftSole;
    [SerializeField] private SoleSample[] rightSole;
    [SerializeField] private string[] gaitStates;
    [SerializeField, Min(0.01f)] private float minimumMoveSpeed = 0.25f;
    [SerializeField, Min(0f)] private float contactDistance = 0.025f;
    [SerializeField, Min(0f)] private float releaseDistance = 0.045f;
    [SerializeField, Min(0f)] private float releaseConfirmationTime = 0.055f;

    [Header("발 아래 Collider별 표면")]
    [SerializeField] private LayerMask groundLayers = Physics.DefaultRaycastLayers;
    [SerializeField] private SurfaceBinding[] surfaceBindings;
    [SerializeField] private TerrainCollider terrain;
    [SerializeField] private TerrainLayer[] grassAndDirtLayers;

    private const float ProbeHeight = 0.09f;
    private const float MaximumPenetration = 0.065f;
    private readonly RaycastHit[] hits = new RaycastHit[16];
    private readonly Dictionary<Collider, FootstepSurface> surfaces = new Dictionary<Collider, FootstepSurface>();
    private readonly HashSet<int> gaitHashes = new HashSet<int>();
    private TerrainLayer[] terrainLayers;
    private Foot leftFoot;
    private Foot rightFoot;
    private bool hasContactBaseline;
    private int teleportVersion;

    private void Awake()
    {
        if (animator != null && animator.isHuman)
        {
            leftFoot = new Foot { ankle = animator.GetBoneTransform(HumanBodyBones.LeftFoot),
                toes = animator.GetBoneTransform(HumanBodyBones.LeftToes), samples = leftSole };
            rightFoot = new Foot { ankle = animator.GetBoneTransform(HumanBodyBones.RightFoot),
                toes = animator.GetBoneTransform(HumanBodyBones.RightToes), samples = rightSole };
        }
        if (gaitStates != null)
        {
            foreach (string state in gaitStates)
                if (!string.IsNullOrEmpty(state)) gaitHashes.Add(Animator.StringToHash(state));
        }
        if (surfaceBindings != null)
        {
            foreach (SurfaceBinding binding in surfaceBindings)
                if (binding.collider != null) surfaces[binding.collider] = binding.surface;
        }
        if (terrain != null && terrain.terrainData != null) terrainLayers = terrain.terrainData.terrainLayers;
    }

    private void OnDisable()
    {
        hasContactBaseline = false;
    }

    private void LateUpdate()
    {
        if (!CanObserveFeet())
        {
            hasContactBaseline = false;
            return;
        }

        bool isReset = !hasContactBaseline || teleportVersion != movement.TeleportVersion;
        teleportVersion = movement.TeleportVersion;
        hasContactBaseline = true;
        float speed = movement.HorizontalVelocity.magnitude;
        bool canPlay = !isReset && speed >= minimumMoveSpeed;
        bool isRunning = status.RunSpeed > status.WalkSpeed &&
            speed >= Mathf.Lerp(status.WalkSpeed, status.RunSpeed, 0.5f);

        // 공중·스폰·텔레포트 뒤 첫 표본에서는 접촉 상태만 기록한다.
        CheckFoot(ref leftFoot, isReset, canPlay, isRunning);
        CheckFoot(ref rightFoot, isReset, canPlay, isRunning);
    }

    private bool CanObserveFeet()
    {
        if (movement == null || player == null || status == null || animator == null ||
            !animator.isActiveAndEnabled || !animator.isInitialized || !movement.IsSimulationEnabled ||
            !movement.IsGrounded || movement.IsCrouching || movement.IsDodging ||
            !player.CanControlPlayer || player.HasAnimationControlLock || Time.deltaTime <= 0f) return false;

        if (!gaitHashes.Contains(animator.GetCurrentAnimatorStateInfo(0).fullPathHash)) return false;
        return !animator.IsInTransition(0) || gaitHashes.Contains(animator.GetNextAnimatorStateInfo(0).fullPathHash);
    }

    private void CheckFoot(ref Foot foot, bool isReset, bool canPlay, bool isRunning)
    {
        if (isReset)
        {
            foot.isTouching = TryFindSupport(foot, contactDistance, out _);
            foot.separationTime = 0f;
            return;
        }
        bool wasTouching = foot.isTouching;
        float gap = wasTouching ? Mathf.Max(contactDistance, releaseDistance) : contactDistance;
        if (!TryFindSupport(foot, gap, out RaycastHit hit))
        {
            // 발마다 이탈이 유지된 시간을 검사해 한 번의 접촉 중 짧은 밑창 떨림을 거른다.
            if (wasTouching)
            {
                foot.separationTime += Time.deltaTime;
                if (foot.separationTime >= releaseConfirmationTime) foot.isTouching = false;
            }
            return;
        }
        foot.isTouching = true;
        foot.separationTime = 0f;
        if (!canPlay || wasTouching || source == null || !source.isActiveAndEnabled || clips == null) return;
        AudioClip clip = clips.GetFootstep(GetSurface(hit), isRunning);
        if (clip != null) source.PlayOneShot(clip);
    }

    private FootstepSurface GetSurface(RaycastHit hit)
    {
        if (surfaces.TryGetValue(hit.collider, out FootstepSurface surface)) return surface;
        if (hit.collider != terrain || terrainLayers == null || grassAndDirtLayers == null) return FootstepSurface.Unknown;

        // 같은 Terrain Collider에서도 발 아래의 실제 주 레이어를 확인한다.
        TerrainData data = terrain.terrainData;
        Vector3 local = terrain.transform.InverseTransformPoint(hit.point);
        int x = Mathf.Clamp(Mathf.FloorToInt(local.x / data.size.x * data.alphamapWidth), 0, data.alphamapWidth - 1);
        int z = Mathf.Clamp(Mathf.FloorToInt(local.z / data.size.z * data.alphamapHeight), 0, data.alphamapHeight - 1);
        float[,,] weights = data.GetAlphamaps(x, z, 1, 1);
        int dominantLayer = -1;
        float largestWeight = 0f;
        for (int i = 0; i < terrainLayers.Length; i++)
        {
            if (weights[0, 0, i] <= largestWeight) continue;
            largestWeight = weights[0, 0, i];
            dominantLayer = i;
        }
        if (dominantLayer >= 0 && Array.IndexOf(grassAndDirtLayers, terrainLayers[dominantLayer]) >= 0)
            return FootstepSurface.GrassOrDirt;
        return FootstepSurface.Unknown;
    }

    private bool TryFindSupport(Foot foot, float gap, out RaycastHit nearest)
    {
        nearest = default;
        if (foot.ankle == null || foot.toes == null || foot.samples == null || foot.samples.Length == 0) return false;
        Matrix4x4 ankle = foot.ankle.localToWorldMatrix;
        Matrix4x4 toes = foot.toes.localToWorldMatrix;
        Vector3 lowest = new Vector3(0f, float.PositiveInfinity, 0f);
        foreach (SoleSample sample in foot.samples)
        {
            Vector3 point = Vector3.LerpUnclamped(ankle.MultiplyPoint3x4(sample.anklePoint),
                toes.MultiplyPoint3x4(sample.toePoint), sample.toeWeight);
            if (point.y < lowest.y) lowest = point;
        }

        // IK 보정용 긴 레이와 별도로, 밑창 바로 근처의 실제 지지면만 검사한다.
        int count = Physics.RaycastNonAlloc(lowest + Vector3.up * ProbeHeight, Vector3.down, hits,
            ProbeHeight + gap, groundLayers, QueryTriggerInteraction.Ignore);
        float nearestDistance = float.PositiveInfinity;
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = hits[i];
            if (hit.collider == null || hit.transform.IsChildOf(movement.transform) || hit.normal.y < 0.7f ||
                hit.distance < ProbeHeight - MaximumPenetration || hit.distance >= nearestDistance) continue;
            nearest = hit;
            nearestDistance = hit.distance;
        }
        return nearest.collider != null;
    }
}
