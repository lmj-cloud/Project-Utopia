using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

public enum MissionCompletion { Single, Unique, Count }

/// <summary>현재 미션의 성공 이벤트와 고유 대상만 집계한다. 스토리 전환은 기존 StoryController가 담당한다.</summary>
public class MissionController : MonoBehaviour
{
    internal const string FamilyMissionId = "P1_Family";
    internal const string WifeObjective = "Wife";
    internal const string ChildrenObjective = "Children";

    [Serializable]
    public class Mission
    {
        public string id;
        public string title;
        [TextArea] public string description;
        public MissionCompletion completion;
        [Min(1)] public int targetCount = 1;
        public string[] uniqueTargets = new string[0];
    }

    [SerializeField] private MissionUI missionUI;
    [SerializeField] private Mission[] missions = new Mission[0];
    [SerializeField] private PlayerController player;
    [SerializeField] private PlayerEquipment equipment;
    [SerializeField] private PlayerInventory inventory;
    [SerializeField] private NPCDialogue[] familyMembers = new NPCDialogue[0];
    [SerializeField] private EnemyHealth[] meleeTargets = new EnemyHealth[0];
    [SerializeField] private EnemyHealth[] firearmTargets = new EnemyHealth[0];
    [SerializeField] private UnityEvent onMissionCompleted = new UnityEvent();
    private readonly HashSet<string> completedMissions = new HashSet<string>();
    private readonly HashSet<string> accepted = new HashSet<string>();
    private readonly HashSet<string> completedFamily = new HashSet<string>();
    private readonly HashSet<EnemyHealth> subscribedTargets = new HashSet<EnemyHealth>();
    private Mission current;
    private int currentCount;
    // 보관하는 대상은 미션 ID와 고유 목표 키다. 런타임 처치 ID는 새 대상 생명 주기에서 다시 기록한다.
    [Serializable]
    internal sealed class CheckpointState
    {
        public string currentId;
        public int count;
        public List<string> completed = new();
        public List<string> uniqueObjectives = new();
    }

    internal CheckpointState CaptureCheckpoint()
    {
        var result = new CheckpointState
        {
            currentId = CurrentId,
            count = currentCount,
            completed = new List<string>(completedMissions)
        };
        if (current != null && current.completion == MissionCompletion.Unique)
            result.uniqueObjectives.AddRange(accepted);
        return result;
    }

    internal bool RestoreCheckpoint(CheckpointState state, List<string> storyFlags = null)
    {
        if (state == null || state.completed == null || state.uniqueObjectives == null || state.count < 0)
            return false;
        Mission next = null;
        if (!string.IsNullOrEmpty(state.currentId))
        {
            next = Array.Find(missions, value => value != null && value.id == state.currentId);
            if (next == null) return false;
        }

        var restoredCompleted = new HashSet<string>();
        foreach (string id in state.completed)
        {
            if (Array.Find(missions, value => value != null && value.id == id) == null)
                return false;
            restoredCompleted.Add(id);
        }
        var restoredObjectives = new HashSet<string>();
        int restoredCount = state.count;
        if (next != null && next.completion == MissionCompletion.Unique)
        {
            foreach (string key in state.uniqueObjectives)
            {
                bool legacyChild = next.id == FamilyMissionId && (key == "Son" || key == "Daughter");
                if (!legacyChild && Array.IndexOf(next.uniqueTargets, key) < 0) return false;
                restoredObjectives.Add(key);
            }
            if (state.count != restoredObjectives.Count) return false;
            if (next.id == FamilyMissionId)
            {
                bool hasSon = restoredObjectives.Remove("Son");
                bool hasDaughter = restoredObjectives.Remove("Daughter");
                if (hasSon || hasDaughter)
                {
                    if (restoredObjectives.Contains(ChildrenObjective) ||
                        restoredCompleted.Contains(FamilyMissionId) != (state.count == 3)) return false;
                    // 자녀 한 명의 옛 기록만으로 공동 대화 완료를 추정하지 않는다.
                    bool sharedDialogueCompleted = storyFlags != null &&
                        storyFlags.Contains("Page1SonDialogueCompleted") &&
                        storyFlags.Contains("Page1DaughterDialogueCompleted");
                    if ((hasSon && hasDaughter) || sharedDialogueCompleted) restoredObjectives.Add(ChildrenObjective);
                    restoredCount = restoredObjectives.Count;
                    if (restoredCount == next.uniqueTargets.Length) restoredCompleted.Add(FamilyMissionId);
                }
            }
        }
        if (next == null && state.count != 0) return false;
        if (next != null)
        {
            int max = next.completion == MissionCompletion.Unique ? next.uniqueTargets.Length :
                next.completion == MissionCompletion.Count ? Mathf.Max(1, next.targetCount) : 1;
            // 이전 Page4 저장에서 근접 완료는 더미 다섯 개였다. 이미 완료한 미션은 보존한다.
            if (next.id == "P4_Melee" && max == 6 && restoredCount == 5 && restoredCompleted.Contains(next.id))
                restoredCount = max;
            if (restoredCount > max || (restoredCount == max) != restoredCompleted.Contains(next.id))
                return false;
        }

        if (missionUI != null && current != null) missionUI.HideMission(current.id);
        current = next;
        currentCount = restoredCount;
        completedMissions.Clear();
        completedMissions.UnionWith(restoredCompleted);
        accepted.Clear();
        accepted.UnionWith(restoredObjectives);
        completedFamily.Clear();
        if (restoredCompleted.Contains(FamilyMissionId))
        {
            completedFamily.Add(WifeObjective);
            completedFamily.Add(ChildrenObjective);
        }
        else if (next != null && next.id == FamilyMissionId) completedFamily.UnionWith(restoredObjectives);
        // 표시만 재구성한다. 성공 이벤트와 소유권 보상을 재실행하지 않는다.
        if (IsActive && missionUI != null)
            missionUI.ShowMission(current.id, current.title, current.description, current.completion, currentCount, TargetCount);
        return true;
    }
    public event Action<string> Completed;
    public string CurrentId => current == null ? "" : current.id;
    public int CurrentCount => currentCount;
    public int TargetCount
    {
        get
        {
            if (current == null) return 0;
            if (current.completion == MissionCompletion.Single) return 1;
            if (current.completion == MissionCompletion.Unique) return current.uniqueTargets.Length;
            return Mathf.Max(1, current.targetCount);
        }
    }
    public float Progress => TargetCount == 0 ? 0f : Mathf.Clamp01((float)currentCount / TargetCount);
    public bool IsActive => current != null && !completedMissions.Contains(current.id);
    public bool IsCompleted(string id) => completedMissions.Contains(id);
    internal bool HasCompletedFamilyGroup(string group) => completedFamily.Contains(group);

    private void OnEnable()
    {
        foreach (NPCDialogue member in familyMembers) if (member != null) member.Completed += FamilyCompleted;
        if (inventory != null) inventory.Changed += SynchronizeOwnership;
        foreach (EnemyHealth target in meleeTargets) Subscribe(target);
        foreach (EnemyHealth target in firearmTargets) Subscribe(target);
    }

    private void Subscribe(EnemyHealth target)
    {
        if (target != null && subscribedTargets.Add(target)) target.Defeated += TargetDefeated;
    }

    public bool BeginMission(string id)
    {
        if (completedMissions.Contains(id)) return false;
        if (current != null && current.id == id) return true;
        Mission next = null;
        foreach (Mission mission in missions) if (mission != null && mission.id == id) { next = mission; break; }
        if (next == null) { Debug.LogError("미션 정의 누락: " + id, this); return false; }
        if (next.completion == MissionCompletion.Unique && (next.uniqueTargets == null || next.uniqueTargets.Length == 0))
        { Debug.LogError("Unique 미션의 대상 누락: " + id, this); return false; }
        current = next;
        currentCount = 0;
        accepted.Clear();
        if (missionUI != null) missionUI.ShowMission(current.id, current.title, current.description, current.completion, 0, TargetCount);
        if (id == FamilyMissionId)
        {
            if (completedFamily.Contains(WifeObjective)) ReportUnique(id, WifeObjective);
            if (completedFamily.Contains(ChildrenObjective)) ReportUnique(id, ChildrenObjective);
        }
        SynchronizeOwnership();
        return true;
    }

    public bool ReportSingle(string id)
    {
        if (!Accepts(id, MissionCompletion.Single)) return false;
        currentCount = 1;
        Publish();
        return true;
    }

    public bool ReportUnique(string id, string target)
    {
        if (!Accepts(id, MissionCompletion.Unique) || Array.IndexOf(current.uniqueTargets, target) < 0 || !accepted.Add(target)) return false;
        currentCount = accepted.Count;
        Publish();
        return true;
    }

    public bool ReportCount(string id, string occurrence)
    {
        if (!Accepts(id, MissionCompletion.Count) || string.IsNullOrEmpty(occurrence) || !accepted.Add(occurrence)) return false;
        currentCount = Mathf.Min(TargetCount, currentCount + 1);
        Publish();
        return true;
    }

    private bool Accepts(string id, MissionCompletion completion)
    {
        return isActiveAndEnabled && IsActive && current.id == id && current.completion == completion;
    }

    private void Publish()
    {
        string id = current.id;
        if (missionUI != null) missionUI.SetProgress(id, currentCount, TargetCount, current.completion);
        if (currentCount < TargetCount || !completedMissions.Add(id)) return;
        if (missionUI != null) missionUI.HideMission(id);
        // 상태를 먼저 확정해 같은 프레임의 재진입과 다음 미션으로의 오래된 이벤트 전파를 차단한다.
        onMissionCompleted.Invoke();
        Completed?.Invoke(id);
    }

    private void FamilyCompleted(NPCDialogue member)
    {
        int index = Array.IndexOf(familyMembers, member);
        if (index < 0 || index >= 3) return;
        string group = index == 0 ? WifeObjective : ChildrenObjective;
        if (completedFamily.Add(group)) ReportUnique(FamilyMissionId, group);
    }

    private void SynchronizeOwnership()
    {
        if (CurrentId != "P4_Equipment" || equipment == null || !IsActive) return;
        if (equipment.HasOwnership(PlayerEquipmentKind.AssaultRifle)) ReportUnique("P4_Equipment", "Rifle");
        if (equipment.HasOwnership(PlayerEquipmentKind.Pistol)) ReportUnique("P4_Equipment", "Pistol");
        if (equipment.HasOwnership(PlayerEquipmentKind.Dagger)) ReportUnique("P4_Equipment", "Knife");
    }

    private void TargetDefeated(EnemyHealth target, PlayerController attacker, PlayerEquipmentKind weapon, int life)
    {
        if (attacker != player || target == null || !target.IsDead || target.LifeVersion != life) return;
        // 같은 더미가 리스폰해도 이 미션에서 다른 훈련 목표로 세지 않는다.
        string occurrence = target.GetInstanceID().ToString();
        if (weapon == PlayerEquipmentKind.Dagger && Array.IndexOf(meleeTargets, target) >= 0)
            ReportCount("P4_Melee", occurrence);
        else if ((weapon == PlayerEquipmentKind.AssaultRifle || weapon == PlayerEquipmentKind.Pistol) && Array.IndexOf(firearmTargets, target) >= 0)
            ReportCount("P4_Firearms", occurrence);
    }

    public void ReachedLivingRoom()
    {
        if (ReportSingle("P1_LivingRoom")) BeginMission(FamilyMissionId);
    }

    private void Update()
    {
        if (CurrentId == FamilyMissionId && IsCompleted(FamilyMissionId)) BeginMission("P1_Exit");
    }

    private void OnDisable()
    {
        foreach (NPCDialogue member in familyMembers) if (member != null) member.Completed -= FamilyCompleted;
        if (inventory != null) inventory.Changed -= SynchronizeOwnership;
        foreach (EnemyHealth target in subscribedTargets) if (target != null) target.Defeated -= TargetDefeated;
        subscribedTargets.Clear();
    }
}
