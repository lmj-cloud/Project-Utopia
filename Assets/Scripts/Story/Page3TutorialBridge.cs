using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>실제 등록·닫기·사용 이력을 보존하여 한 번의 약 복용을 여러 안내 때문에 반복시키지 않는다.</summary>
[DefaultExecutionOrder(200)]
public class Page3TutorialBridge : MonoBehaviour
{
    [SerializeField] private MissionController missions;
    [SerializeField] private TutorialManager tutorial;
    [SerializeField] private PlayerInventory inventory;
    [SerializeField] private InventoryUI inventoryUI;
    [SerializeField] private ItemUseController itemUse;
    [SerializeField] private ItemData medicine;
    [SerializeField] private VehicleController vehicle;
    [SerializeField] private PlayerController player;
    [SerializeField] private StoryProgress storyProgress;
    [SerializeField] private string registrationFlag = "Page3MedicineRegisteredAndClosed";
    private bool vehicleTutorialStarted;
    private bool started;
    private bool wasInventoryOpen;
    private bool straightArrived;
    private PlayerInteraction playerInteraction;
    internal ItemData Medicine => medicine;
    // 기존 상호작용 시스템이 선택한 차량만 도착으로 인정한다. 별도 거리 판정을 만들지 않는다.
    public bool VehicleInReach
    {
        get
        {
            if (playerInteraction == null && player != null) playerInteraction = player.GetComponent<PlayerInteraction>();
            return playerInteraction != null && playerInteraction.CurrentTarget != null &&
                playerInteraction.CurrentTarget.GetComponent<VehicleController>() == vehicle && vehicle.CanEnter;
        }
    }
    public bool MedicineTutorialCompleted { get { return started && tutorial.StepNumber >= 4; } }
    public bool PickedUp { get; private set; }
    public bool OpenedInventory { get; private set; }
    public bool Registered { get; private set; }
    public bool ClosedAfterRegistration { get; private set; }
    public bool Used { get; private set; }
    public bool UsedViaQuickSlot { get; private set; }
    public void BeginVehicleTutorial()
    {
        vehicleTutorialStarted = true;
        UpdateVehicleTutorialGate();
    }

    internal void EndVehicleTutorial()
    {
        if (tutorial.IsRunning) tutorial.StopTutorial();
    }
    public void StraightArrived()
    {
        if (vehicleTutorialStarted && vehicle.IsOccupied && vehicle.Driver == player) straightArrived = true;
    }
    private void OnEnable()
    {
        if (inventory != null)
        {
            inventory.ItemAdded += Added;
            inventory.Changed += InventoryChanged;
        }
        if (itemUse != null) itemUse.ItemUsed += ItemUsed;
        if (tutorial != null) tutorial.Changed += UpdateVehicleTutorialGate;
    }
    public void Begin()
    {
        if (started) return;
        started = true;
        tutorial.BeginTutorial();
        if (missions != null) missions.BeginMission("P3_Medicine");
    }
    internal void RestoreAfterMedicine()
    {
        started = PickedUp = OpenedInventory = Registered = ClosedAfterRegistration = Used = UsedViaQuickSlot = true;
        if (storyProgress != null) storyProgress.SetFlag(registrationFlag);
        tutorial.BeginTutorialFromStep(4);
    }
    private void Added(ItemData item, int count) { if (started && item == medicine && count > 0) PickedUp = true; }
    private void InventoryChanged()
    {
        if (!started || !inventoryUI.IsOpen || !HasEquippedMedicine()) return;
        OpenedInventory = true;
        Registered = true;
        ClosedAfterRegistration = false;
        wasInventoryOpen = true;
        RecordRegistration();
    }
    private void ItemUsed(ItemData item)
    {
        if (!started || Used || item != medicine) return;
        Used = true;
        UsedViaQuickSlot = itemUse.LastSuccessfulUseWasEquipped;
        if (missions != null) missions.ReportSingle("P3_Medicine");
        RecordMedicineUse();
    }
    private bool HasEquippedMedicine()
    {
        for (int i = 0; i < PlayerInventory.EquippedSlotCount; i++)
        {
            InventoryEntry entry = inventory.GetEntry(true, i);
            if (entry != null && entry.Item == medicine && entry.Quantity > 0) return true;
        }
        return false;
    }
    private void LateUpdate()
    {
        if (!started) return;
        bool open = inventoryUI.IsOpen;
        if (open) OpenedInventory = true;
        bool hasEquippedMedicine = HasEquippedMedicine();
        if (wasInventoryOpen && !open && Registered && hasEquippedMedicine)
        {
            ClosedAfterRegistration = true;
        }
        wasInventoryOpen = open;
        // 약 사용 권한은 실제 등록과 인벤토리 닫기로 정한다. 안내 표시 여부는 관여하지 않는다.
        if (storyProgress != null && !Used)
        {
            if (ClosedAfterRegistration && hasEquippedMedicine) storyProgress.SetFlag(registrationFlag);
            else storyProgress.RemoveFlag(registrationFlag);
        }
        if (!tutorial.IsRunning) return;
        if (tutorial.StepNumber == 2) RecordRegistration();
        if (tutorial.StepNumber == 3) RecordMedicineUse();
        if (tutorial.DisplayState == TutorialManager.TutorialDisplayState.WaitingForShow)
            tutorial.RequestShowCurrentTutorial();
        switch (tutorial.StepNumber)
        {
            case 1: if (PickedUp) tutorial.Report(DemoAction.Pickup, medicine); break;
            case 2: RecordRegistration(); break;
            case 3: RecordMedicineUse(); break;
            case 4: ObserveForwardDrive(); break;
        }
    }

    private void RecordRegistration()
    {
        if (!tutorial.IsRunning || tutorial.StepNumber != 2 || !OpenedInventory) return;
        // 같은 입력이 HUD를 숨기더라도 등록 성공은 남는다. 아직 시작하지 않은 완료 안내는 표시하지 않는다.
        if (Registered && tutorial.DisplayState == TutorialManager.TutorialDisplayState.WaitingForShow)
        {
            tutorial.SkipUnshownStep(DemoAction.Equip, medicine);
            return;
        }
        tutorial.RecordKeySuccess(0);
        if (Registered) tutorial.RecordKeySuccess(1);
    }

    private void RecordMedicineUse()
    {
        if (!tutorial.IsRunning || tutorial.StepNumber != 3 || !UsedViaQuickSlot || !ClosedAfterRegistration) return;
        if (tutorial.DisplayState == TutorialManager.TutorialDisplayState.WaitingForShow)
            tutorial.SkipUnshownStep(DemoAction.Medication, medicine);
        else tutorial.Report(DemoAction.Medication, medicine);
    }

    private void UpdateVehicleTutorialGate()
    {
        if (tutorial != null) tutorial.SetPresentationBlocked(tutorial.StepNumber == 4 && !vehicleTutorialStarted);
    }

    private void ObserveForwardDrive()
    {
        if (!vehicleTutorialStarted || !vehicle.CanDrive || !vehicle.IsOccupied || vehicle.Driver != player ||
            Keyboard.current == null || !Keyboard.current.wKey.isPressed) return;
        Rigidbody body = vehicle.GetComponent<Rigidbody>();
        if (body != null && Vector3.Dot(body.linearVelocity, vehicle.transform.forward) > .15f)
            tutorial.Report(DemoAction.Move, vehicle);
    }

    private void OnDisable()
    {
        if (inventory != null)
        {
            inventory.ItemAdded -= Added;
            inventory.Changed -= InventoryChanged;
        }
        if (itemUse != null) itemUse.ItemUsed -= ItemUsed;
        if (tutorial != null) tutorial.Changed -= UpdateVehicleTutorialGate;
    }
}
