using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 현재 탄약과 최대 탄약 수를 Inspector 이벤트로 전달한다.
/// </summary>
[System.Serializable]
public class AmmoEvent : UnityEngine.Events.UnityEvent<int, int> { }
/// <summary>
/// 예비 탄약 수를 Inspector 이벤트로 전달한다.
/// </summary>
[System.Serializable]
public class ReserveAmmoEvent : UnityEngine.Events.UnityEvent<int> { }

/// <summary>
/// 소총과 권총의 발사, 조준 기준 Raycast 피해, 탄약, 재장전 및 발사 효과를 처리한다.
/// </summary>
// Cinemachine Brain(100)과 상체 조준 보정(120)이 끝난 같은 프레임에 총구 판정을 실행한다.
[DefaultExecutionOrder(150)]
public class WeaponAssaultRifle : MonoBehaviour
{
    /// <summary>
    /// 무기의 기존 동작을 정리한 뒤 소유자와 Animator·카메라를 명시적으로 연결한다.
    /// </summary>
    public bool BindGameplay(PlayerController owner, PlayerAnimatorController animationDriver,
        PlayerCameraController viewController, Camera viewCamera)
    {
        if (owner == null || animationDriver == null || viewController == null || viewCamera == null) return false;
        // 신규 독립 무기를 장착할 때 Scene 검색 없이 소유자와 실제 사격 카메라를 전달한다.
        CancelWeaponActions();
        playerController = owner;
        animator = animationDriver;
        cameraController = viewController;
        mainCamera = viewCamera;
        return true;
    }
    /// <summary>
    /// 총기 종류와 확정된 장탄·예비 탄약 수를 저장하는 스냅샷이다.
    /// </summary>
    [System.Serializable]
    public class AmmoSnapshot
    {
        public WeaponName weaponName;
        public int magazine;
        public int reserve;
    }

    /// <summary>
    /// 총기 종류와 확정된 장탄·예비 탄약 수를 저장용 데이터로 반환한다.
    /// </summary>
    public AmmoSnapshot CaptureAmmo()
    {
        return new AmmoSnapshot { weaponName = WeaponName, magazine = CurrentAmmo, reserve = ReserveAmmo };
    }

    /// <summary>
    /// 저장된 탄약 수의 유효성을 검사하고 진행 중 동작을 취소한 뒤 확정 수량만 복원한다.
    /// </summary>
    public bool RestoreAmmo(AmmoSnapshot snapshot)
    {
        if (snapshot == null || snapshot.weaponName != WeaponName || snapshot.magazine < 0 ||
            snapshot.magazine > MagazineCapacity || snapshot.reserve < 0)
        {
            return false;
        }
        // 발사와 재장전 Coroutine은 재개하지 않고 확정된 탄약 수만 복원한다.
        CancelWeaponActions();
        ammoInitialized = true;
        weaponSetting.currentAmmo = snapshot.magazine;
        weaponSetting.reserveAmmo = snapshot.reserve;
        NotifyAmmoChanged();
        return true;
    }

    public event System.Action<Vector3> OnFired;
    public event System.Action<UnityEngine.Object> OnDamageApplied;
    public event System.Action<WeaponAssaultRifle> OnReloadCompleted;
    public event System.Action<WeaponAssaultRifle> OnReloadStarted;
    public float AttackInterval => weaponSetting.attackRate;
    public bool IsReloading => isReload;
    internal bool IsAutomaticAttack => WeaponName != WeaponName.Pistol && weaponSetting.isAutomaticAttack;

    [HideInInspector]
    public AmmoEvent onAmmoEvent = new AmmoEvent();
    [HideInInspector]
    public ReserveAmmoEvent onReserveAmmoEvent = new ReserveAmmoEvent();

    [Header("Camera")]
    [SerializeField] private PlayerCameraController cameraController;

    [Header("First Person Fire Effects / Spawn Points")]
    [SerializeField] private GameObject firstPersonMuzzleFlashEffect;
    [SerializeField] private Transform firstPersonCasingSpawnPoint;
    [SerializeField] private Transform firstPersonBulletSpawnPoint;

    [Header("Third Person Fire Effects / Spawn Points")]
    [SerializeField] private GameObject muzzleFlashEffect;
    // 탄피를 꺼내 배출할 위치와 방향의 기준점.
    [SerializeField] private Transform casingSpawnPoint;
    // 실제 3인칭 총알 경로를 시작하는 총구 Transform.
    [SerializeField] private Transform bulletSpawnPoint;


    [Header("Audio Clips")]
    [SerializeField] private AudioClip audioClipTakeOutWeapon;
    [SerializeField] private AudioClip audioClipFire;
    [SerializeField] private AudioClip audioClipReload;

    // 실제 탄약 이전을 확정하기 전 재장전을 기다리는 시간.
    [Header("Reload")]
    [SerializeField, Min(0.1f)] private float reloadDuration = 2f;

    // 총기 종류, 탄약 수, 사거리와 피해 등 기존 발사 설정.
    [Header("Weapon Setting")]
    [SerializeField] private WeaponSetting weaponSetting;

    // 총알 Raycast에 포함할 Layer 설정.
    [Header("Shot Raycast Filters")]
    [SerializeField] private LayerMask shotLayers = Physics.DefaultRaycastLayers;
    [SerializeField] private QueryTriggerInteraction shotTriggerInteraction = QueryTriggerInteraction.Collide;
    // 총알 경로 검사에서 자기 몸 등 제외할 Collider 목록.
    [SerializeField] private Collider[] ignoredShotColliders = new Collider[0];

#if UNITY_EDITOR
    [Header("Editor Shot Debug (Rifle Only)")]
    [SerializeField] private bool drawShotDebug;
    private bool hasShotDebug;
    private Vector3 debugCameraOrigin;
    private Vector3 debugCameraDirection;
    private Vector3 debugTargetPoint;
    private Vector3 debugMuzzleOrigin;
    private Vector3 debugMuzzleDirection;
    private Vector3 debugImpactPoint;
    private const float shotDebugDuration = 3.0f;
    private struct ShotDebugTrace
    {
        public Vector3 muzzleOrigin;
        public Vector3 targetPoint;
        public Vector3 impactPoint;
        public float createdAt;
    }
    private readonly List<ShotDebugTrace> shotDebugTraces = new List<ShotDebugTrace>();
#endif

    private float lastAttackTime = float.NegativeInfinity;
    private bool isReload = false;
    private int reloadRequestId;
    private bool ammoInitialized;
    private Coroutine attackRoutine;
    private Coroutine reloadRoutine;
    private bool isEquipped = true;
    private bool hasPendingShot;
    private PlayerController playerController;
    private bool CanUse => isEquipped && isActiveAndEnabled &&
        (playerController == null || playerController.CanUseWeapons) && HasWeaponOwnership();

    /// <summary>
    /// 플레이어 총기의 직접 호출도 인벤토리 소유 조건을 따른다. 독립 NPC 총기는 기존 동작을 유지한다.
    /// </summary>
    private bool HasWeaponOwnership()
    {
        if (playerController == null) return true;
        PlayerEquipment equipment = playerController.GetComponent<PlayerEquipment>();
        if (equipment == null) return true;
        PlayerEquipmentKind kind = WeaponName == WeaponName.Pistol ? PlayerEquipmentKind.Pistol : PlayerEquipmentKind.AssaultRifle;
        return equipment.HasOwnership(kind);
    }

    /// <summary>
    /// 무기의 장착 상태를 바꾸고 남은 발사·재장전과 표시를 정리한다.
    /// </summary>
    public void SetEquipped(bool value)
    {
        if (value && !HasWeaponOwnership()) return;
        if (isEquipped == value) return;
        CancelWeaponActions();
        isEquipped = value;
        if (value && isActiveAndEnabled)
        {
            PlaySound(audioClipTakeOutWeapon);
            NotifyAmmoChanged();
        }
    }

    /// <summary>
    /// 발사·재장전·발광 Coroutine과 소리를 중단하여 이전 동작이 남지 않게 한다.
    /// </summary>
    public void CancelWeaponActions()
    {
        // 장비나 시점이 바뀌기 전에 이미 탄약과 효과가 확정된 발사를 한 번 처리한다.
        ResolvePendingShot();
        StopWeaponAction();
        if (reloadRoutine != null) StopCoroutine(reloadRoutine);
        reloadRoutine = null;
        bool wasReloading = isReload;
        isReload = false;
        if (wasReloading)
        {
            if (animator != null) animator.OnReloadCancelled();
        }
        if (muzzleFlashRoutine != null) StopCoroutine(muzzleFlashRoutine);
        muzzleFlashRoutine = null;
        HideMuzzleFlashes();
        if (audioSource != null) audioSource.Stop();
    }

    private Coroutine muzzleFlashRoutine;

    private AudioSource audioSource;
    private PlayerAnimatorController animator;
    private CasingMemoryPool casingMemoryPool;
    private ImpactMemoryPool impactMemoryPool;
    private Camera mainCamera;

    public WeaponName WeaponName => weaponSetting.weaponName;
    public int MagazineCapacity => weaponSetting.maxAmmo;
    public int CurrentAmmo => weaponSetting.currentAmmo;
    public int ReserveAmmo => weaponSetting.reserveAmmo;
    // 훈련장 소유자가 있을 때만 예비 탄약을 무제한으로 취급한다. 탄창 수량은 기존 경로로만 변경한다.
    private UnityEngine.Object trainingReserveOwner;
    public bool HasUnlimitedReserve { get { return trainingReserveOwner != null; } }
    public bool AcquireTrainingReserve(UnityEngine.Object owner)
    {
        if (owner == null || WeaponName != WeaponName.AssaultRifle ||
            (trainingReserveOwner != null && trainingReserveOwner != owner)) return false;
        if (trainingReserveOwner == owner) return true;
        trainingReserveOwner = owner;
        NotifyAmmoChanged();
        return true;
    }
    public void ReleaseTrainingReserve(UnityEngine.Object owner)
    {
        if (owner == null || trainingReserveOwner != owner) return;
        trainingReserveOwner = null;
        NotifyAmmoChanged();
    }
    public int TotalAmmo => weaponSetting.currentAmmo + weaponSetting.reserveAmmo;
    public int InitialTotalAmmo => weaponSetting.initialTotalAmmo;

    // Gameplay always uses the actual third-person muzzle. First-person references remain for story effects.
    private Transform ActiveBulletSpawnPoint => bulletSpawnPoint;
    private Transform ActiveCasingSpawnPoint => casingSpawnPoint;

    /// <summary>
    /// 다른 실행 로직이 시작되기 전에 필요한 참조와 초기 상태를 준비한다.
    /// </summary>
    void Awake()
    {
        audioSource = GetComponent<AudioSource>();
        playerController = GetComponentInParent<PlayerController>();
        animator = GetComponentInParent<PlayerAnimatorController>();
        casingMemoryPool = GetComponent<CasingMemoryPool>();
        impactMemoryPool = GetComponent<ImpactMemoryPool>();
        mainCamera = Camera.main;

        InitializeAmmo();
    }

    /// <summary>
    /// 무기 동작을 중단한 뒤 초기 설정에 따라 탄약을 다시 채운다.
    /// </summary>
    public void ResetAmmoForDemo()
    {
        CancelWeaponActions();
        ammoInitialized = false;
        InitializeAmmo();
    }

    /// <summary>
    /// 중복 초기화를 막고 설정된 총 탄약을 탄창과 예비 탄약으로 나눈다.
    /// </summary>
    private void InitializeAmmo()
    {
        if (ammoInitialized) return;
        ammoInitialized = true;
        weaponSetting.maxAmmo = Mathf.Max(0, weaponSetting.maxAmmo);
        weaponSetting.initialTotalAmmo = Mathf.Max(0, weaponSetting.initialTotalAmmo);
        weaponSetting.currentAmmo = Mathf.Min(weaponSetting.maxAmmo, weaponSetting.initialTotalAmmo);
        weaponSetting.reserveAmmo = weaponSetting.initialTotalAmmo - weaponSetting.currentAmmo;
    }

    /// <summary>
    /// 현재 장탄 수와 예비 탄약 수를 UI 등 구독자에게 전달한다.
    /// </summary>
    private void NotifyAmmoChanged()
    {
        if (!ammoInitialized) return;
        onAmmoEvent.Invoke(weaponSetting.currentAmmo, weaponSetting.maxAmmo);
        onReserveAmmoEvent.Invoke(weaponSetting.reserveAmmo);
    }

    /// <summary>
    /// 컴포넌트 활성화 시 필요한 알림과 초기 표시를 연결한다.
    /// </summary>
    private void OnEnable()
    {
        PlaySound(audioClipTakeOutWeapon);
        HideMuzzleFlashes();
        NotifyAmmoChanged();
    }

    /// <summary>
    /// 총기 종류와 입력 형태에 따라 단발 또는 연속 발사를 시작한다.
    /// </summary>
    public void StartWeaponAction(int type = 0)
    {
        if (type != 0 || isReload || !CanUse)
            return;

        if (IsAutomaticAttack)
        {
            if (attackRoutine == null)
                attackRoutine = StartCoroutine(OnAttackLoop());
        }
        else
        {
            OnAttack();
        }
    }

    /// <summary>
    /// 지정된 발사 동작을 중단하고 남은 발사 Coroutine을 해제한다.
    /// </summary>
    public void StopWeaponAction(int type = 0)
    {
        if (type != 0 || attackRoutine == null)
            return;

        StopCoroutine(attackRoutine);
        attackRoutine = null;
    }

    /// <summary>
    /// 장착·탄약·동작 조건을 검사하여 재장전 Coroutine을 시작한다.
    /// </summary>
    public void StartReload()
    {
        if (isReload || !CanUse || (!HasUnlimitedReserve && weaponSetting.reserveAmmo <= 0) || weaponSetting.currentAmmo >= weaponSetting.maxAmmo)
            return;

        StopWeaponAction();
        reloadRoutine = StartCoroutine(OnReload());
    }

    /// <summary>
    /// 연속 발사 간격 동안 반복해서 실제 발사 판정을 요청한다.
    /// </summary>
    private IEnumerator OnAttackLoop()
    {
        while (CanUse)
        {
            OnAttack();
            yield return null;
        }
        attackRoutine = null;
    }

    /// <summary>
    /// 발사 조건과 탄약을 검사하고 목표·피해를 계산한 뒤 애니메이션과 효과를 요청한다.
    /// </summary>
    public void OnAttack()
    {
        if (hasPendingShot || isReload || !CanUse || mainCamera == null || ActiveBulletSpawnPoint == null ||
            weaponSetting.currentAmmo <= 0 || Time.time - lastAttackTime <= weaponSetting.attackRate)
            return;

        lastAttackTime = Time.time;
        weaponSetting.currentAmmo--;
        hasPendingShot = true;

        playerController?.NotifyWeaponShot(this);

        if (animator != null)
            animator.OnFire();

        if (muzzleFlashRoutine != null)
            StopCoroutine(muzzleFlashRoutine);
        muzzleFlashRoutine = StartCoroutine(OnMuzzleFlashEffect());
        PlaySound(audioClipFire);
        NotifyAmmoChanged();
    }

    /// <summary>일반 발사는 현재 프레임의 최종 Animator·IK 자세에서 판정한다.</summary>
    private void LateUpdate()
    {
        ResolvePendingShot();
    }

    private void ResolvePendingShot()
    {
        if (!hasPendingShot) return;
        // 구독자에서 다시 정리 요청이 와도 같은 탄을 다시 처리하지 않는다.
        hasPendingShot = false;
        if (mainCamera == null || ActiveBulletSpawnPoint == null) return;
        Vector3 targetPoint = GetTargetPoint();
        OnFired?.Invoke(targetPoint);
        TwoStepRaycast(targetPoint);
        SpawnCasing();
    }

    /// <summary>현재 장비의 탄피 배출구에서 기존 풀을 사용해 탄피를 배출한다.</summary>
    private void SpawnCasing()
    {
        Transform spawnPoint = ActiveCasingSpawnPoint;
        if (casingMemoryPool != null && spawnPoint != null)
            casingMemoryPool.SpawnCasing(spawnPoint.position, spawnPoint.right);

    }

    /// <summary>
    /// 짧은 시간 동안 발광 효과를 켠 뒤 끄고 발광 Coroutine 상태를 해제한다.
    /// </summary>
    private IEnumerator OnMuzzleFlashEffect()
    {
        float endTime = Time.time + Mathf.Max(0.01f, weaponSetting.attackRate * 0.3f);
        while (Time.time < endTime)
        {
            // 짧은 발사 효과 도중 시점을 바꾸더라도 현재 시점의 효과만 표시한다.
            bool firstPerson = false;
            if (muzzleFlashEffect != null)
                muzzleFlashEffect.SetActive(!firstPerson);
            if (firstPersonMuzzleFlashEffect != null)
                firstPersonMuzzleFlashEffect.SetActive(firstPerson);
            yield return null;
        }

        HideMuzzleFlashes();
        muzzleFlashRoutine = null;
    }

    /// <summary>
    /// 연결된 1·3인칭 발광 효과를 숨긴다.
    /// </summary>
    private void HideMuzzleFlashes()
    {
        if (muzzleFlashEffect != null)
            muzzleFlashEffect.SetActive(false);
        if (firstPersonMuzzleFlashEffect != null)
            firstPersonMuzzleFlashEffect.SetActive(false);
    }

    /// <summary>
    /// 재장전 대기 후 요청이 유효하면 탄약을 이동하고 완료를 알린다.
    /// </summary>
    private IEnumerator OnReload()
    {
        isReload = true;
        int requestId = ++reloadRequestId;
        if (!isReload || requestId != reloadRequestId) yield break;
        if (!CanUse) { CancelWeaponActions(); yield break; }

        if (animator != null) animator.OnReload();
        // 탄약·장비·취소 검사를 통과하여 실제 재장전이 시작된 경우만 알린다.
        OnReloadStarted?.Invoke(this);
        PlaySound(audioClipReload);

        yield return new WaitForSeconds(reloadDuration);

        if (!isReload || requestId != reloadRequestId) yield break;
        if (!CanUse)
        {
            isReload = false;
            reloadRoutine = null;
            if (animator != null) animator.OnReloadCancelled();
            yield break;
        }
        int amount = Mathf.Max(0, weaponSetting.maxAmmo - weaponSetting.currentAmmo);
        if (!HasUnlimitedReserve) amount = Mathf.Min(amount, Mathf.Max(0, weaponSetting.reserveAmmo));
        weaponSetting.currentAmmo += amount;
        if (!HasUnlimitedReserve) weaponSetting.reserveAmmo -= amount;
        isReload = false;
        reloadRoutine = null;
        if (animator != null)
            animator.OnWeaponReloadCompleted();

        NotifyAmmoChanged();
        OnReloadCompleted?.Invoke(this);
    }

    /// <summary>
    /// 실제 플레이 카메라의 조준선에서 총알이 향할 목표점을 계산한다.
    /// </summary>
    private Vector3 GetTargetPoint()
    {
        Ray ray = mainCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
#if UNITY_EDITOR
        debugCameraOrigin = ray.origin;
        debugCameraDirection = ray.direction;
#endif

        return GetCameraTargetPoint(ray);
    }

    /// <summary>
    /// 실제 사격과 같은 카메라·충돌 정책으로 조준 목표를 읽는다. 피해나 디버그 기록은 생성하지 않는다.
    /// </summary>
    public bool TryGetAimTarget(out Vector3 targetPoint)
    {
        targetPoint = Vector3.zero;
        if (mainCamera == null) return false;
        targetPoint = GetCameraTargetPoint(mainCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f)));
        return true;
    }

    /// <summary>카메라 광선의 첫 유효 충돌점 또는 기존 사거리 끝점을 반환한다.</summary>
    private Vector3 GetCameraTargetPoint(Ray ray)
    {
        if (TryGetShotHit(ray.origin, ray.direction, out RaycastHit hit))
            return hit.point;
        return ray.origin + ray.direction * weaponSetting.attackDistance;
    }

    /// <summary>
    /// 카메라 조준 목표와 총구의 실제 발사 경로를 나누어 가까운 장애물과 피격을 처리한다.
    /// </summary>
    private void TwoStepRaycast(Vector3 targetPoint)
    {
        // 회전과 상체 IK가 끝난 현재 프레임의 총구 위치를 사용한다.
        Transform spawnPoint = ActiveBulletSpawnPoint;
        if (spawnPoint == null)
            return;

        Vector3 delta = targetPoint - spawnPoint.position;
        if (delta.sqrMagnitude < 0.0001f)
            return;

        Vector3 attackDirection = delta.normalized;
#if UNITY_EDITOR
        // 실제 Physics 검사에 전달할 총구 좌표를 기록한다. 이후 IK로 바뀐 위치와 혼동하지 않는다.
        hasShotDebug = true;
        debugTargetPoint = targetPoint;
        debugMuzzleOrigin = spawnPoint.position;
        debugMuzzleDirection = attackDirection;
        debugImpactPoint = spawnPoint.position + attackDirection * weaponSetting.attackDistance;
#endif
        if (TryGetMuzzleObstruction(spawnPoint.position, out RaycastHit hit) ||
            TryGetShotHit(spawnPoint.position, attackDirection, out hit))
        {
#if UNITY_EDITOR
            debugImpactPoint = hit.point;
#endif
            ResolveShotHit(hit);
        }
#if UNITY_EDITOR
        if (drawShotDebug && WeaponName == WeaponName.AssaultRifle)
        {
            // 각 발사의 실제 검사 좌표와 충돌점을 고정한다. DrawLine 자체의 수명도 발사마다 독립적이다.
            Debug.DrawLine(debugCameraOrigin, debugTargetPoint, Color.blue, shotDebugDuration);
            Debug.DrawLine(debugMuzzleOrigin, debugImpactPoint, Color.green, shotDebugDuration);
            RemoveExpiredShotDebug();
            shotDebugTraces.Add(new ShotDebugTrace
            {
                muzzleOrigin = debugMuzzleOrigin,
                targetPoint = debugTargetPoint,
                impactPoint = debugImpactPoint,
                createdAt = Time.time
            });
        }
#endif

    }

    /// <summary>총구가 벽 안이나 건너편으로 들어간 경우 몸과 총구 사이의 표면에서 탄을 막는다.</summary>
    private bool TryGetMuzzleObstruction(Vector3 muzzlePosition, out RaycastHit hit)
    {
        hit = default;
        if (playerController == null) return false;

        Vector3 origin = playerController.transform.position;
        origin.y = muzzlePosition.y;
        Vector3 offset = muzzlePosition - origin;
        float distance = offset.magnitude;
        if (distance < 0.01f) return false;
        return TryGetShotHit(origin, offset / distance, out hit, distance);
    }

#if UNITY_EDITOR
    /// <summary>각 발사의 총구·목표·충돌 표식을 선과 같은 3초 동안만 표시한다.</summary>
    private void OnDrawGizmos()
    {
        if (!Application.isPlaying || !drawShotDebug || !hasShotDebug || WeaponName != WeaponName.AssaultRifle) return;
        RemoveExpiredShotDebug();
        foreach (ShotDebugTrace trace in shotDebugTraces)
        {
            Gizmos.color = Color.green;
            Gizmos.DrawWireSphere(trace.muzzleOrigin, 0.015f);
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(trace.targetPoint, 0.04f);
            Gizmos.color = Color.magenta;
            Gizmos.DrawWireSphere(trace.impactPoint, 0.03f);
        }
    }

    /// <summary>뒤에 발사한 선의 수명을 건드리지 않고 만료된 표식만 제거한다.</summary>
    private void RemoveExpiredShotDebug()
    {
        for (int i = shotDebugTraces.Count - 1; i >= 0; i--)
        {
            if (Time.time - shotDebugTraces[i].createdAt >= shotDebugDuration)
                shotDebugTraces.RemoveAt(i);
        }
    }
#endif

    /// <summary>
    /// 발사 경로에서 제외 Collider를 걸러 가장 가까운 유효 충돌을 찾는다.
    /// </summary>
    private bool TryGetShotHit(Vector3 origin, Vector3 direction, out RaycastHit hit,
        float maximumDistance = float.PositiveInfinity)
    {
        float distance = Mathf.Min(maximumDistance, weaponSetting.attackDistance);
        if (playerController == null && (ignoredShotColliders == null || ignoredShotColliders.Length == 0))
            return Physics.Raycast(origin, direction, out hit, distance, shotLayers, shotTriggerInteraction);

        // RaycastAll is unordered: choose the nearest non-ignored hit, including walls.
        hit = default;
        float nearestDistance = float.PositiveInfinity;
        bool found = false;
        foreach (RaycastHit candidate in Physics.RaycastAll(origin, direction, distance, shotLayers, shotTriggerInteraction))
        {
            if (playerController != null && candidate.collider.transform.IsChildOf(playerController.transform)) continue;
            bool ignored = System.Array.IndexOf(ignoredShotColliders ?? System.Array.Empty<Collider>(), candidate.collider) >= 0;
            if (ignored || candidate.distance >= nearestDistance) continue;

            // 사격장 입장·탄약 볼륨은 통과하되 Trigger로 설정한 피격 Collider는 판정한다.
            if (playerController != null && candidate.collider.isTrigger &&
                candidate.collider.GetComponent<EnemyHitbox>() == null &&
                candidate.collider.GetComponentInParent<CombatTarget>() == null)
                continue;

            nearestDistance = candidate.distance;
            hit = candidate;
            found = true;
        }
        return found;
    }

    /// <summary>피해가 확정되면 표적 효과를 고른다. 치명탄의 폭발은 기존 사망 콜백에서 재생한다.</summary>
    private void ResolveShotHit(RaycastHit hit)
    {
        Collider hitCollider = hit.collider;
        EnemyHitbox hitbox = hitCollider.GetComponent<EnemyHitbox>();
        ShootingRangeTarget rangeTarget = null;
        if (hitbox != null && hitbox.Health != null)
        {
            rangeTarget = hitbox.Health.GetComponent<ShootingRangeTarget>();
        }

        // 사망 콜백이 표적을 끄기 전에 전용 프리팹을 확인한다.
        GameObject rangeImpactPrefab = null;
        if (rangeTarget != null)
        {
            rangeImpactPrefab = rangeTarget.HitImpactPrefab;
        }

        bool applied = ApplyHitDamage(hitCollider, hitbox);
        if (impactMemoryPool == null) return;

        if (rangeImpactPrefab != null)
        {
            if (applied && rangeTarget != null && !rangeTarget.IsDead)
            {
                float surfaceOffset = rangeTarget.GetHitImpactSurfaceOffset(hitCollider);
                impactMemoryPool.SpawnTargetImpact(hit, rangeImpactPrefab, surfaceOffset);
            }
            return;
        }

        impactMemoryPool.SpawnImpact(hit);
    }

    /// <summary>충돌한 Hitbox 또는 과녁에 피해를 전달하고 실제 적용 여부를 반환한다.</summary>
    private bool ApplyHitDamage(Collider hitCollider, EnemyHitbox hitbox)
    {
        if (hitbox != null)
        {
            // A missing EnemyHealth must not fall back to another damage recipient.
            EnemyHealth owner = hitbox.Health;
            bool applied = hitbox.TryTakeDamage(weaponSetting.attackDamage, playerController,
                WeaponName == WeaponName.Pistol ? PlayerEquipmentKind.Pistol : PlayerEquipmentKind.AssaultRifle);
            if (applied && owner != null) OnDamageApplied?.Invoke(owner);
            return applied;
        }

        CombatTarget target = hitCollider.GetComponentInParent<CombatTarget>();
        if (target == null || !target.TryTakeDamage(weaponSetting.attackDamage)) return false;

        OnDamageApplied?.Invoke(target);
        return true;
    }

    /// <summary>
    /// 연결된 오디오 소스와 Clip이 있으면 해당 무기 소리를 재생한다.
    /// </summary>
    private void PlaySound(AudioClip clip)
    {
        if (audioSource == null || clip == null) return;
        audioSource.Stop();
        audioSource.clip = clip;
        audioSource.Play();
    }

    /// <summary>
    /// 비활성화 시 이 컴포넌트가 남긴 진행 상태나 이벤트 연결을 정리한다.
    /// </summary>
    private void OnDisable()
    {
        CancelWeaponActions();
        StopAllCoroutines();
        attackRoutine = null;
        muzzleFlashRoutine = null;
        isReload = false;
        HideMuzzleFlashes();
        if (audioSource != null)
            audioSource.Stop();
    }
}
