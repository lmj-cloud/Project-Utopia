using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

public enum MissionCompletion { Single, Unique, Count }

/// <summary>현재 미션의 성공 이벤트와 고유 대상만 집계한다. 스토리 전환은 기존 StoryController가 담당한다.</summary>
public class MissionController : MonoBehaviour
{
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
    private readonly HashSet<NPCDialogue> completedFamily = new HashSet<NPCDialogue>();
    private readonly HashSet<EnemyHealth> subscribedTargets = new HashSet<EnemyHealth>();
    private Mission current;
    private int currentCount;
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
        if (id == "P1_Family")
        {
            for (int i = 0; i < familyMembers.Length && i < 3; i++)
                if (completedFamily.Contains(familyMembers[i])) ReportUnique(id, new[] { "Wife", "Son", "Daughter" }[i]);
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
        completedFamily.Add(member);
        ReportUnique("P1_Family", new[] { "Wife", "Son", "Daughter" }[index]);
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
        string occurrence = target.GetInstanceID() + ":" + life;
        if (weapon == PlayerEquipmentKind.Dagger && Array.IndexOf(meleeTargets, target) >= 0)
            ReportCount("P4_Melee", occurrence);
        else if ((weapon == PlayerEquipmentKind.AssaultRifle || weapon == PlayerEquipmentKind.Pistol) && Array.IndexOf(firearmTargets, target) >= 0)
            ReportCount("P4_Firearms", occurrence);
    }

    public void ReachedLivingRoom()
    {
        if (ReportSingle("P1_LivingRoom")) BeginMission("P1_Family");
    }

    private void Update()
    {
        if (CurrentId == "P1_Family" && IsCompleted("P1_Family")) BeginMission("P1_Exit");
    }

    private void OnDisable()
    {
        foreach (NPCDialogue member in familyMembers) if (member != null) member.Completed -= FamilyCompleted;
        if (inventory != null) inventory.Changed -= SynchronizeOwnership;
        foreach (EnemyHealth target in subscribedTargets) if (target != null) target.Defeated -= TargetDefeated;
        subscribedTargets.Clear();
    }
}
