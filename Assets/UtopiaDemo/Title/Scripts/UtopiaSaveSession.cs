using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class UtopiaSaveSession : MonoBehaviour
{
    [Serializable]
    private sealed class ItemBinding
    {
        public string id;
        public ItemData item;
    }

    [SerializeField] private CanvasGroup loadingCover;
    [SerializeField, Min(.05f)] private float fadeSeconds = .32f;
    [SerializeField] private ItemBinding[] itemCatalog = Array.Empty<ItemBinding>();

    private static UtopiaSaveSession instance;
    private readonly Dictionary<string, ItemData> itemsById = new(StringComparer.Ordinal);
    private readonly Dictionary<ItemData, string> itemIds = new();
    private UtopiaSaveData active;
    private UtopiaSaveData pending;
    private bool isLoading;
    private bool arrivalReported;
    private bool arrivalSucceeded;
    private double countedThrough;
    private string pendingProblem;
    private string reportOnTitle;
    private int reportSlot;

    internal static UtopiaSaveSession Instance => instance;
    internal bool IsBusy => isLoading;
    internal int ActiveSlot => active?.slot ?? 0;
    internal string LastSaveProblem { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetSession()
    {
        instance = null;
    }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }
        instance = this;
        DontDestroyOnLoad(gameObject);
        foreach (ItemBinding entry in itemCatalog)
        {
            if (entry == null || entry.item == null || string.IsNullOrWhiteSpace(entry.id) ||
                itemsById.ContainsKey(entry.id) || itemIds.ContainsKey(entry.item))
            {
                Debug.LogError("타이틀의 저장 아이템 목록에 누락 또는 중복이 있습니다.", this);
                continue;
            }
            itemsById.Add(entry.id, entry.item);
            itemIds.Add(entry.item, entry.id);
        }
        SetCover(0f);
    }

    private void OnDestroy()
    {
        if (instance == this) instance = null;
    }

    internal static bool HidesPlayerInput(PlayerController player)
    {
        return instance != null && instance.isLoading && instance.pending != null &&
            instance.pending.scene == player.gameObject.scene.name;
    }

    internal static bool IsRestoringCheckpoint(PlayerController player, string checkpoint)
    {
        return HidesPlayerInput(player) && instance.pending.checkpoint == checkpoint;
    }

    internal bool TryStartNew(int slot, out string error)
    {
        error = null;
        if (!CanLoad("Page1", out error)) return false;
        var record = new UtopiaSaveData
        {
            slot = slot,
            checkpoint = UtopiaCheckpoints.Page1Start,
            scene = "Page1"
        };
        // 실제 수신 전에 중단돼도 파일은 Page1 처음부터 시작할 수 있는 유효한 데이터다.
        if (!UtopiaSlotStore.TryWrite(record, true, out error)) return false;
        StartLoad(record);
        return true;
    }

    internal bool TryResume(int slot, out string error)
    {
        UtopiaSlotInfo info = UtopiaSlotStore.Read(slot);
        if (!info.CanLoad)
        {
            error = info.Problem ?? "이어갈 진행이 없습니다.";
            return false;
        }
        if (!CanLoad(info.Data.scene, out error)) return false;
        if (!ValidateItems(info.Data.player, out error)) return false;
        StartLoad(info.Data);
        return true;
    }

    private bool CanLoad(string scene, out string error)
    {
        if (isLoading)
        {
            error = "이미 씬을 불러오는 중입니다.";
            return false;
        }
        if (loadingCover == null || !Application.CanStreamedLevelBeLoaded(scene))
        {
            error = scene + "의 빌드 등록 또는 전환 화면을 확인해 주세요.";
            return false;
        }
        error = null;
        return true;
    }

    private void StartLoad(UtopiaSaveData record)
    {
        isLoading = true;
        arrivalReported = arrivalSucceeded = false;
        pendingProblem = null;
        pending = record;
        active = null;
        StartCoroutine(LoadPage(record.scene));
    }

    private IEnumerator LoadPage(string scene)
    {
        yield return FadeTo(1f);
        AsyncOperation operation = null;
        try
        {
            operation = SceneManager.LoadSceneAsync(scene, LoadSceneMode.Single);
        }
        catch (Exception exception)
        {
            pendingProblem = exception.Message;
        }
        if (operation == null)
        {
            reportSlot = pending.slot;
            reportOnTitle = "씬을 불러올 수 없습니다. " + pendingProblem;
            yield return FadeTo(0f);
            EndLoad();
            yield break;
        }
        yield return operation;

        double deadline = Time.realtimeSinceStartupAsDouble + 30d;
        while (!arrivalReported && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
        if (!arrivalSucceeded)
        {
            reportSlot = pending.slot;
            reportOnTitle = pendingProblem ?? "씬에서 이어하기 준비를 완료하지 못했습니다.";
            if (Application.CanStreamedLevelBeLoaded("Title Scene"))
                yield return SceneManager.LoadSceneAsync("Title Scene", LoadSceneMode.Single);
            yield return FadeTo(0f);
            EndLoad();
            yield break;
        }

        pending.lastPlayedUtc = DateTime.UtcNow.Ticks;
        active = pending;
        countedThrough = Time.realtimeSinceStartupAsDouble;
        if (!UtopiaSlotStore.TryWrite(active, false, out string error))
        {
            reportSlot = active.slot;
            reportOnTitle = error;
            active = null;
            yield return SceneManager.LoadSceneAsync("Title Scene", LoadSceneMode.Single);
            yield return FadeTo(0f);
            EndLoad();
            yield break;
        }

        // 씬의 준비 확인 뒤 검정을 걷는다. Page1 기상은 이보다 뒤에 입력과 화면 효과를 얻는다.
        yield return FadeTo(0f);
        EndLoad();
    }

    private void EndLoad()
    {
        isLoading = false;
        pending = null;
        arrivalReported = arrivalSucceeded = false;
    }

    internal bool TakeTitleProblem(out int slot, out string message)
    {
        slot = reportSlot;
        message = reportOnTitle;
        if (string.IsNullOrEmpty(message) || isLoading) return false;
        reportOnTitle = null;
        reportSlot = 0;
        return true;
    }

    private IEnumerator FadeTo(float alpha)
    {
        float start = loadingCover.alpha;
        float elapsed = 0f;
        while (elapsed < fadeSeconds)
        {
            elapsed += Time.unscaledDeltaTime;
            SetCover(Mathf.SmoothStep(start, alpha, Mathf.Clamp01(elapsed / fadeSeconds)));
            yield return null;
        }
        SetCover(alpha);
    }

    private void SetCover(float alpha)
    {
        if (loadingCover == null) return;
        loadingCover.alpha = alpha;
        loadingCover.blocksRaycasts = alpha > 0f;
        loadingCover.interactable = alpha > 0f;
        loadingCover.gameObject.SetActive(alpha > 0f);
    }

    // 각 Page의 기존 Start 초기화가 끝난 뒤 호출한다. 일반 씬 실행에는 활성 슬롯을 부여하지 않는다.
    internal static IEnumerator PreparePage(string entry, PlayerController player, MissionController missions,
        Func<UtopiaSaveData, bool> restoreWorld, Action<bool> shouldPlayIntro)
    {
        UtopiaSaveSession session = instance;
        if (session == null || player == null)
        {
            shouldPlayIntro(true);
            yield break;
        }
        string scene = UtopiaCheckpoints.Scene(entry);
        UtopiaSaveData record = session.pending;
        if (!session.isLoading || record == null || record.scene != scene)
        {
            if (session.active != null && session.active.scene != scene)
                Commit(entry, player, missions, 0);
            shouldPlayIntro(true);
            yield break;
        }

        bool entryPoint = UtopiaCheckpoints.IsEntry(record.checkpoint);
        bool prepared = false;
        try
        {
            prepared = session.RestorePlayer(record, player, missions, !entryPoint);
            if (prepared && !entryPoint)
                prepared = restoreWorld != null && restoreWorld(record);
            if (prepared && record.player == null)
            {
                record.player = session.CapturePlayer(player);
                record.storyFlags = player.CheckpointStory?.CaptureFlags() ?? new List<string>();
                record.missions = missions?.CaptureCheckpoint();
                record.affinity = GetAffinityStore(player)?.CaptureCheckpoint();
            }
        }
        catch (Exception exception)
        {
            session.pendingProblem = "체크포인트 복원 중 오류가 발생했습니다. " + exception.Message;
        }
        if (!prepared && string.IsNullOrEmpty(session.pendingProblem))
            session.pendingProblem = "저장된 진행과 현재 씬의 참조가 일치하지 않습니다.";
        session.arrivalSucceeded = prepared;
        session.arrivalReported = true;
        while (session.isLoading) yield return null;
        shouldPlayIntro(prepared && entryPoint);
    }

    internal static bool Commit(string checkpoint, PlayerController player, MissionController missions, int tutorialStep, bool refresh = false)
    {
        UtopiaSaveSession session = instance;
        if (session == null || session.isLoading || session.active == null || player == null || !player.IsAlive ||
            UtopiaCheckpoints.Scene(checkpoint) != player.gameObject.scene.name)
            return false;
        if (session.active.checkpoint == checkpoint && !refresh) return true;
        try
        {
            var next = new UtopiaSaveData
            {
                slot = session.active.slot,
                scene = player.gameObject.scene.name,
                checkpoint = checkpoint,
                lastPlayedUtc = session.active.lastPlayedUtc,
                playSeconds = session.GetElapsedPlay(),
                completed = session.active.completed && checkpoint == UtopiaCheckpoints.Page4Exit,
                player = session.CapturePlayer(player),
                storyFlags = player.CheckpointStory?.CaptureFlags() ?? new List<string>(),
                affinity = GetAffinityStore(player)?.CaptureCheckpoint(),
                missions = missions?.CaptureCheckpoint(),
                tutorialStep = tutorialStep
            };
            if (!UtopiaSlotStore.TryWrite(next, false, out string error))
                return session.RecordSaveProblem(error);
            session.active = next;
            session.countedThrough = Time.realtimeSinceStartupAsDouble;
            session.LastSaveProblem = null;
            return true;
        }
        catch (InvalidOperationException exception)
        {
            return session.RecordSaveProblem(exception.Message);
        }
    }

    internal static void MarkCompleted()
    {
        if (instance?.active == null || instance.isLoading || instance.active.checkpoint != UtopiaCheckpoints.Page4Exit)
            return;
        instance.FlushElapsed(true);
    }

    private double GetElapsedPlay()
    {
        return active.playSeconds + Math.Max(0d, Time.realtimeSinceStartupAsDouble - countedThrough);
    }

    private void FlushElapsed(bool completed)
    {
        if (active == null || isLoading) return;
        double priorSeconds = active.playSeconds;
        bool previousCompletion = active.completed;
        active.playSeconds = GetElapsedPlay();
        active.completed |= completed;
        if (UtopiaSlotStore.TryWrite(active, false, out string error))
        {
            countedThrough = Time.realtimeSinceStartupAsDouble;
            LastSaveProblem = null;
        }
        else
        {
            active.playSeconds = priorSeconds;
            active.completed = previousCompletion;
            RecordSaveProblem(error);
        }
    }

    private void OnApplicationQuit()
    {
        FlushElapsed(false);
    }

    private bool RecordSaveProblem(string error)
    {
        LastSaveProblem = error;
        Debug.LogWarning("UTOPIA 저장 실패 · " + error, this);
        return false;
    }

    private UtopiaPlayerSave CapturePlayer(PlayerController player)
    {
        var inventory = player.GetComponent<PlayerInventory>();
        var equipment = player.GetComponent<PlayerEquipment>();
        var cameraController = player.GetComponent<PlayerCameraController>();
        var snapshot = new UtopiaPlayerSave
        {
            position = player.transform.position,
            rotation = player.transform.rotation,
            cameraRotation = cameraController.ThirdPersonTarget.rotation,
            status = player.GetComponent<PlayerStatus>().CaptureStatus(),
            equipment = equipment.CurrentKind
        };
        foreach (InventoryEntry entry in inventory.CaptureInventory())
        {
            if (entry.snapshotSelection != -2)
                snapshot.selectedQuickSlot = entry.snapshotSelection;
            else if (entry.snapshotAssignment != null)
                snapshot.quickSlots.Add(new UtopiaItemSave { id = IdFor(entry.snapshotAssignment), index = entry.snapshotSlot });
            else
                snapshot.stacks.Add(new UtopiaItemSave { id = IdFor(entry.Item), index = entry.snapshotSlot, quantity = entry.Quantity });
        }
        foreach (WeaponName name in Enum.GetValues(typeof(WeaponName)))
        {
            WeaponAssaultRifle weapon = equipment.GetCheckpointWeapon(name);
            if (weapon != null) snapshot.ammo.Add(weapon.CaptureAmmo());
        }
        return snapshot;
    }

    private string IdFor(ItemData item)
    {
        if (item != null && itemIds.TryGetValue(item, out string id)) return id;
        throw new InvalidOperationException("저장 목록에 없는 아이템이 있습니다. " + (item == null ? "" : item.name));
    }

    private bool ValidateItems(UtopiaPlayerSave snapshot, out string error)
    {
        error = null;
        if (snapshot == null) return true;
        foreach (UtopiaItemSave item in snapshot.stacks)
        {
            if (itemsById.ContainsKey(item.id)) continue;
            error = "현재 버전에 없는 아이템입니다. " + item.id;
            return false;
        }
        foreach (UtopiaItemSave item in snapshot.quickSlots)
        {
            if (itemsById.ContainsKey(item.id)) continue;
            error = "현재 버전에 없는 퀵슬롯 아이템입니다. " + item.id;
            return false;
        }
        return true;
    }

    private bool RestorePlayer(UtopiaSaveData record, PlayerController player, MissionController missions, bool restorePosition)
    {
        UtopiaPlayerSave saved = record.player;
        if (!ValidateItems(saved, out pendingProblem)) return false;
        if (saved == null) return true;
        if (record.missions != null && (missions == null || !missions.RestoreCheckpoint(record.missions, record.storyFlags))) return false;
        StoryProgress story = player.CheckpointStory;
        if (story != null)
        {
            story.ClearProgress();
            foreach (string flag in record.storyFlags) story.SetFlag(flag);
        }
        GetAffinityStore(player)?.RestoreCheckpoint(record.affinity);
        var entries = new List<InventoryEntry>
        {
            new InventoryEntry(null, 0) { snapshotSelection = saved.selectedQuickSlot }
        };
        foreach (UtopiaItemSave item in saved.stacks)
            entries.Add(new InventoryEntry(itemsById[item.id], item.quantity) { snapshotSlot = item.index });
        foreach (UtopiaItemSave item in saved.quickSlots)
            entries.Add(new InventoryEntry(null, 0) { snapshotSlot = item.index, snapshotAssignment = itemsById[item.id] });
        PlayerInventory inventory = player.GetComponent<PlayerInventory>();
        if (inventory.IsUseLocked) return false;
        inventory.RestoreInventory(entries);
        if (!player.GetComponent<PlayerStatus>().RestoreStatus(saved.status)) return false;
        var equipment = player.GetComponent<PlayerEquipment>();
        if (!equipment.RestoreEquipment(saved.equipment)) return false;
        foreach (WeaponAssaultRifle.AmmoSnapshot ammo in saved.ammo)
        {
            WeaponAssaultRifle weapon = equipment.GetCheckpointWeapon(ammo.weaponName);
            if (weapon == null || !weapon.RestoreAmmo(ammo)) return false;
        }
        if (restorePosition)
        {
            player.GetComponent<PlayerMovement>().Teleport(saved.position, saved.rotation);
            PlayerCameraController cameraController = player.GetComponent<PlayerCameraController>();
            cameraController.SetView(true);
            cameraController.SynchronizeDirection(saved.cameraRotation);
        }
        return true;
    }

    // 환경이 교체된 씬의 복원에서 저장 좌표와 단계별 대체 위치가 실제로 설 수 있는지 확인한다.
    internal static bool IsSafeCheckpointPosition(PlayerController player, Vector3 position)
    {
        var controller = player.GetComponent<CharacterController>();
        if (controller == null) return false;

        Transform body = controller.transform;
        Vector3 scale = body.lossyScale;
        float horizontalScale = Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
        float verticalScale = Mathf.Abs(scale.y);
        float radius = Mathf.Max(.02f, (controller.radius - controller.skinWidth * .5f) * horizontalScale);
        float halfHeight = Mathf.Max(controller.height * verticalScale * .5f, radius);
        Vector3 center = position + body.TransformVector(controller.center);
        Vector3 bottom = center + Vector3.down * halfHeight;

        Physics.SyncTransforms();
        bool hasGround = false;
        foreach (RaycastHit hit in Physics.RaycastAll(bottom + Vector3.up * .16f, Vector3.down, .50f,
                     ~0, QueryTriggerInteraction.Ignore))
        {
            if (!IsCheckpointCollider(controller, hit.collider) ||
                Vector3.Angle(Vector3.up, hit.normal) > controller.slopeLimit)
                continue;
            hasGround = true;
            break;
        }
        if (!hasGround) return false;

        // 발바닥 접촉을 장애물로 보지 않도록 캡슐 아래쪽에 여유를 둔다.
        Vector3 lower = bottom + Vector3.up * (radius + .17f);
        Vector3 upper = center + Vector3.up * Mathf.Max(halfHeight - radius, 0f);
        if (upper.y < lower.y) upper = lower;
        foreach (Collider collider in Physics.OverlapCapsule(lower, upper, radius, ~0, QueryTriggerInteraction.Ignore))
        {
            if (IsCheckpointCollider(controller, collider)) return false;
        }
        return true;
    }

    private static bool IsCheckpointCollider(CharacterController controller, Collider collider)
    {
        return collider.gameObject.scene == controller.gameObject.scene &&
            !collider.transform.IsChildOf(controller.transform) &&
            !Physics.GetIgnoreLayerCollision(controller.gameObject.layer, collider.gameObject.layer);
    }

    internal static bool TryRestoreAtCheckpointAnchor(PlayerController player, Transform anchor)
    {
        if (anchor == null || !IsSafeCheckpointPosition(player, anchor.position)) return false;
        player.GetComponent<PlayerMovement>().Teleport(anchor.position, anchor.rotation);
        player.GetComponent<PlayerCameraController>().SynchronizeDirection(anchor.rotation);
        return true;
    }

    private static AffinityDataStore GetAffinityStore(PlayerController player)
    {
        foreach (GameObject root in player.gameObject.scene.GetRootGameObjects())
        {
            AffinityDataStore store = root.GetComponentInChildren<AffinityDataStore>(true);
            if (store != null) return store;
        }
        return null;
    }
}
