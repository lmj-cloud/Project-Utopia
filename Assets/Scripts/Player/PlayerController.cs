using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Unity.Cinemachine;
using Unity.VisualScripting;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Windows;

/// <summary>
/// 플레이어 입력을 받아 이동, 공격, 장비 변경 및 상호작용을 각 담당 컴포넌트에 요청한다.
/// </summary>
public class PlayerController : MonoBehaviour
{
    [Header("Camera")]
    [SerializeField] private PlayerCameraController cameraController;
    [Header("MMA 전투 방향")]
    [SerializeField, Min(1f)] private float mmaFacingTurnSpeed = 1440f;
    [SerializeField, Range(0f, 15f)] private float mmaAttackFacingTolerance = 4f;
    private bool mmaCombatStance;
    [Header("Page4 단검 전투") ]
    [SerializeField] private bool enableKnifeCombat;
    public bool IsKnifeCombatEnabled { get { return enableKnifeCombat; } }
    public bool IsKnifeCombatStance
    {
        get { return enableKnifeCombat && !IsMmaCombatActive && equipment != null &&
            equipment.CurrentKind == PlayerEquipmentKind.Dagger && CanUseMelee &&
            Mouse.current != null && Mouse.current.rightButton.isPressed; }
    }
    public bool IsMmaCombatStance
    {
        get { return mmaCombatStance && CanUseMma && CanUseMelee && equipment != null && equipment.CurrentKind == PlayerEquipmentKind.Gloves; }
    }
    public Vector3 MmaCameraForward
    {
        get
        {
            Vector3 direction = cameraController != null ? cameraController.Forward : transform.forward;
            direction.y = 0f;
            if (direction.sqrMagnitude < 0.0001f) direction = transform.forward;
            return direction.normalized;
        }
    }

    /// <summary>공격 전 정렬도 이동 담당자에게 요청한다. 정렬이 끝나기 전에는 공격 예약·재생을 시작하지 않는다.</summary>
    public bool PrepareMmaAttackFacing(Vector3 direction)
    {
        if (!CanUseMma || !CanUseMelee || playerMovement == null) return false;
        playerMovement.SetCombatFacingDirection(direction, mmaFacingTurnSpeed);
        return Vector3.Angle(transform.forward, direction) <= mmaAttackFacingTolerance;
    }

    [Header("Weapon")]
    [SerializeField] private WeaponAssaultRifle weapon;
    [SerializeField] private PlayerEquipment equipment;
    public WeaponAssaultRifle CurrentWeapon => weapon;
    [Header("Interaction Input")]
    [SerializeField] private Key interactionKey = Key.F;
    public Key InteractionKey => interactionKey;

    [Header("Interaction / UI")]
    [SerializeField] private PlayerInteraction playerInteraction;
    [SerializeField] private PlayerInventory playerInventory;
    [SerializeField] private DialogueUI dialogueUI;
    [SerializeField] private InventoryUI inventoryUI;
    [SerializeField] private StoryProgress storyProgress;
    internal StoryProgress CheckpointStory => storyProgress;
    [SerializeField] private GameplayUI gameplayUI;
    [SerializeField] private Page3MedicineNotice medicineNotice;

    [Header("Quick Slot Wheel")]
    [SerializeField] private QuickSlotWheelUI quickSlotWheel;
    [SerializeField] private Key quickSlotKey = Key.E;
    private bool suppressQuickSlotMouse;

    [Header("Temporary Tutorial Display Input")]
    [SerializeField] private TutorialManager tutorial;
    [SerializeField] private bool enableTutorialDisplayKey = true;
    [SerializeField] private Key tutorialDisplayKey = Key.T;

    [Header("Animation")]
    [SerializeField] private float animationChangedSecond = 1f;
    private Page4RifleAimPresentation rifleAimPresentation;

    [Header("Demo Actions")]
    [SerializeField] private PlayerMeleeCombat melee;
    [SerializeField] private ItemUseController itemUse;
    // 맨손 선택 키. None이면 이 키 경로를 사용하지 않는다.
    [SerializeField] private Key bareHandsKey = Key.None;
    // 글러브 장비 선택 키. None이면 이 키 경로를 사용하지 않는다.
    [SerializeField] private Key glovesKey = Key.None;
    [SerializeField] private Key daggerKey = Key.Digit3;
    // 기존 직렬화 값의 호환성을 위해 남아 있는 이전 입력 필드.
    [SerializeField, HideInInspector] private Key medicineKey = Key.None;
    [SerializeField] private Key itemUseKey = Key.Digit4;
    // 회피 입력 키. None이면 별도 키 입력을 사용하지 않는다.
    [SerializeField] private Key dodgeKey = Key.None;
    // 글러브 장비의 방어 입력 키.
    [SerializeField] private Key blockKey = Key.Q;
    // 기존 잡기 행동을 요청하는 키.
    [SerializeField] private Key grabKey = Key.G;
    // 암살 조건 검사를 요청하는 키.
    [SerializeField] private Key assassinationKey = Key.H;
    // 일반 마무리 입력 키. None이면 별도 키 입력을 사용하지 않는다.
    [SerializeField] private Key finisherKey = Key.None;
    private PlayerCombatActions combatActions;
    /// <summary>
    /// 유효한 키보드와 지정 키의 이번 프레임 눌림을 확인한다.
    /// </summary>
    private static bool Pressed(Keyboard keyboard, Key key) => keyboard != null && key != Key.None && keyboard[key].wasPressedThisFrame;
    [SerializeField] private bool allowWeapons = true;
    [SerializeField] private bool allowMelee = true;
    [SerializeField] private bool allowEquipmentChanges = true;
    private bool CanSelectCombatWeapon => CanControlPlayer && allowWeapons && !DialogueConsumesActionInput;
    private bool IsDrawingEquipment => equipment != null && equipment.IsDrawingEquipment;
    public bool CanUseWeapons => CanSelectCombatWeapon && !IsDrawingEquipment;
    // 장착 중 우클릭은 도착 자세 선택에만 사용한다. 공격 허용은 기존 잠금이 관리한다.
    private bool HasEquipmentStanceInput => IsDrawingEquipment && cameraController != null &&
        cameraController.IsThirdPerson && Mouse.current != null && Mouse.current.rightButton.isPressed;
    internal bool WantsEquipmentAimPose => HasEquipmentStanceInput && CanSelectCombatWeapon && weapon != null;
    internal bool WantsEquipmentKnifePose => HasEquipmentStanceInput && enableKnifeCombat && !IsMmaCombatActive &&
        equipment.CurrentKind == PlayerEquipmentKind.Dagger && allowMelee && CanControlPlayer && !DialogueConsumesActionInput;
    public bool CanChangeEquipment => CanControlPlayer && allowEquipmentChanges && mmaCombatOwner == null &&
        (playerAnimator == null || !playerAnimator.IsHitReacting);
    [Header("MMA 행동 권한 (다른 장비에는 적용하지 않음)")]
    [SerializeField] private bool allowMmaOutsideCombat;
    private Object mmaCombatOwner;
    private PlayerEquipmentKind equipmentBeforeMma;
    public bool IsMmaCombatActive { get { return mmaCombatOwner != null; } }
    public bool CanUseMma { get { return CanControlPlayer && allowMelee && (mmaCombatOwner != null || allowMmaOutsideCombat); } }
    public bool CanUseMelee => CanControlPlayer && allowMelee && !DialogueConsumesActionInput && !IsDrawingEquipment &&
        (playerAnimator == null || !playerAnimator.IsHitReacting) &&
        (equipment == null || (equipment.CurrentKind != PlayerEquipmentKind.Gloves && equipment.CurrentKind != PlayerEquipmentKind.BareHands) || mmaCombatOwner != null || allowMmaOutsideCombat);

    /// <summary>안전지대의 MMA 권한만 바꾼다. 소총·권총·단검의 권한은 유지한다.</summary>
    public void SetMmaActionsEnabled(bool value)
    {
        allowMmaOutsideCombat = value;
        if (!CanUseMma && equipment != null && equipment.CurrentKind == PlayerEquipmentKind.Gloves && melee != null)
        {
            melee.CancelActions();
        }
    }

    /// <summary>현재 장비를 기억하고 기존 행동을 취소한 뒤 소유자 전용 MMA 전투를 시작한다.</summary>
    public bool TryBeginMmaCombat(Object owner)
    {
        if (owner == null || !CanControlPlayer || !allowMelee || equipment == null) return false;
        if (mmaCombatOwner != null) return mmaCombatOwner == owner;
        PlayerEquipmentKind previous = equipment.CurrentKind;
        if (weapon != null) weapon.CancelWeaponActions();
        if (melee != null) melee.CancelActions();
        if (!equipment.RestoreEquipment(PlayerEquipmentKind.Gloves)) return false;
        equipmentBeforeMma = previous;
        mmaCombatOwner = owner;
        if (combatActions != null) combatActions.ResetMmaCombo();
        isAiming = false;
        return true;
    }

    /// <summary>자기 전투만 종료하고 이전 장비를 복구한다. 다른 컷신의 입력 잠금은 해제하지 않는다.</summary>
    public void EndMmaCombat(Object owner)
    {
        if (owner == null || mmaCombatOwner != owner) return;
        if (melee != null) melee.CancelActions();
        mmaCombatOwner = null;
        if (combatActions != null) combatActions.ResetMmaCombo();
        if (equipment != null && !equipment.RestoreEquipment(equipmentBeforeMma))
        {
            equipment.RestoreEquipment(PlayerEquipmentKind.BareHands);
        }
    }
    /// <summary>
    /// 총기 행동 허용 여부를 변경하고 금지 시 진행 중 무기 동작을 취소한다.
    /// </summary>
    public void SetWeaponActionsEnabled(bool value) { allowWeapons = value; if (!value && weapon != null) weapon.CancelWeaponActions(); }
    /// <summary>
    /// 근접 행동 허용 여부를 변경하고 금지 시 진행 중 동작을 정리한다.
    /// </summary>
    public void SetMeleeActionsEnabled(bool value) { allowMelee = value; if (!value && melee != null) melee.CancelActions(); }
    /// <summary>
    /// 플레이어의 장비 변경 허용 여부를 설정한다.
    /// </summary>
    public void SetEquipmentChangesEnabled(bool value) => allowEquipmentChanges = value;
    public bool IsAlive => playerStatus != null && !playerStatus.IsDead;
    private PlayerStatus playerStatus;
    private PlayerMovement playerMovement;
    private PlayerAnimatorController playerAnimator;
    private bool canMove = true;
    private bool isAiming;
    private Vector2 animationInput;
    private bool isAimDirectionReversing;
    [SerializeField, Min(0f)] private float fireFacingHold = 0.3f;
    [SerializeField, Min(1f)] private float firearmTurnSpeed = 540f;
    private float fireFacingUntil;

    // 우클릭 조준은 기존 입력 상태로 유지하고, 총기 자세만 좌클릭과 공유한다.
    public bool CharacterAimActive => CanUseWeapons && weapon != null &&
        (IsAiming || Time.time < fireFacingUntil ||
         (!suppressNoticeMouse && Mouse.current != null && Mouse.current.leftButton.isPressed));
    // 입력을 잠근 소유자 집합. 자기 소유자만 제거해야 다른 컷신 잠금이 유지된다.
    private readonly HashSet<Object> controlLocks = new();

    // 이동 시뮬레이션을 중지한 소유자 집합. 마지막 잠금 해제 시에만 이동을 복구한다.
    private readonly HashSet<Object> movementSimulationLocks = new();
    public bool HasAnimationControlLock => !isActiveAndEnabled || !canMove || controlLocks.Count != 0;
    public bool CanControlAnimations => isActiveAndEnabled && canMove && controlLocks.Count == 0 &&
        playerStatus != null && !playerStatus.IsDead;

    /// <summary>
    /// 소유자를 이동 잠금에 등록하고 CharacterController 이동 시뮬레이션을 중지한다.
    /// </summary>
    public void AcquireMovementSimulationLock(Object owner)
    {
        if (owner == null) return;
        movementSimulationLocks.Add(owner);
        if (playerMovement != null) playerMovement.SetSimulationEnabled(false);
    }

    /// <summary>
    /// 자기 이동 잠금만 제거하고 남은 소유자가 없을 때 이동 시뮬레이션을 복구한다.
    /// </summary>
    public void ReleaseMovementSimulationLock(Object owner)
    {
        if (owner == null || !movementSimulationLocks.Remove(owner)) return;
        if (movementSimulationLocks.Count == 0 && playerMovement != null)
            playerMovement.SetSimulationEnabled(true);
    }

    public bool IsAiming => isAiming;
    public bool CanApplyRifleAim => CanUseWeapons && equipment != null &&
        equipment.CurrentKind == PlayerEquipmentKind.AssaultRifle && weapon != null &&
        equipment.CurrentWeapon == weapon && weapon.isActiveAndEnabled && !weapon.IsReloading;
    public bool CanApplyPistolAim => CanUseWeapons && equipment != null &&
        equipment.CurrentKind == PlayerEquipmentKind.Pistol && weapon != null &&
        equipment.CurrentWeapon == weapon && weapon.isActiveAndEnabled && !weapon.IsReloading;
    public bool WantsPistolAimCorrection => CanApplyPistolAim && CharacterAimActive;
    public bool WantsRifleAimCorrection => CanApplyRifleAim && CharacterAimActive;
    private bool suppressDialogueMouse;
    private bool suppressDialogueSpace;
    private bool suppressNoticeMouse;
    private bool suppressNoticeSpace;
    private bool waitForNoticeMouseRelease;
    private bool waitForNoticeSpaceRelease;
    // 동행 대화는 이동을 유지하되 진행 입력이 공격·점프로 전달되지 않게 한다.
    private bool DialogueConsumesActionInput => suppressDialogueMouse || suppressDialogueSpace || HasDialogueAdvanceInput ||
        (dialogueUI != null && (dialogueUI.BlocksGameplay ||
            dialogueUI.WasBlockingClosedThisFrame || dialogueUI.WasManualClosedThisFrame));

    // 비차단 Manual은 일반 조작을 허용하되 실제 진행 키를 사용하는 프레임만 소비한다.
    private bool HasDialogueAdvanceInput
    {
        get
        {
            if (dialogueUI == null || !dialogueUI.CanReceiveAdvanceInput) return false;
            Mouse mouse = Mouse.current;
            Keyboard keyboard = Keyboard.current;
            return (!suppressNoticeMouse && mouse != null && (mouse.leftButton.isPressed || mouse.leftButton.wasPressedThisFrame)) ||
                (!suppressNoticeSpace && keyboard != null && (keyboard.spaceKey.isPressed || keyboard.spaceKey.wasPressedThisFrame));
        }
    }

    // 차량의 Space 브레이크와 수동 대화 진행이 같은 입력을 중복 사용하지 않게 한다.
    public bool ConsumesDialogueSpace => suppressNoticeSpace || suppressDialogueSpace || (dialogueUI != null &&
        (dialogueUI.CanReceiveAdvanceInput || dialogueUI.WasManualClosedThisFrame));

    public bool CanControlPlayer => isActiveAndEnabled && canMove && controlLocks.Count == 0 &&
        playerStatus != null && !playerStatus.IsDead &&
        !(cameraController != null && cameraController.IsStoryFirstPerson) &&
        !(dialogueUI != null && (dialogueUI.BlocksGameplay || dialogueUI.WasBlockingClosedThisFrame)) &&
        !(inventoryUI != null && (inventoryUI.IsOpen || inventoryUI.WasClosedThisFrame));

    /// <summary>
    /// 다른 실행 로직이 시작되기 전에 필요한 참조와 초기 상태를 준비한다.
    /// </summary>
    private void Awake()
    {
        combatActions = GetComponent<PlayerCombatActions>();
        if (equipment == null) equipment = GetComponent<PlayerEquipment>();
        if (melee == null) melee = GetComponent<PlayerMeleeCombat>();
        if (itemUse == null) itemUse = GetComponent<ItemUseController>();
        playerStatus = GetComponent<PlayerStatus>();
        playerMovement = GetComponent<PlayerMovement>();
        playerAnimator = GetComponent<PlayerAnimatorController>();
        rifleAimPresentation = GetComponent<Page4RifleAimPresentation>();
        if (playerInteraction == null) playerInteraction = GetComponent<PlayerInteraction>();
        if (playerInventory == null) playerInventory = GetComponent<PlayerInventory>();
    }

    /// <summary>
    /// 선택 무기 변경 이벤트를 구독하고 현재 장비의 발사와 Animator 연결을 준비한다.
    /// </summary>
    private void OnEnable()
    {
        if (equipment != null)
        {
            equipment.Initialize();
            equipment.OnWeaponChanged += SetCurrentWeapon;
            SetCurrentWeapon(equipment.CurrentWeapon);
        }
        else SetCurrentWeapon(weapon);
    }

    /// <summary>
    /// 현재 무기를 바꾸고 이전 무기의 사격 추적 상태를 정리한다.
    /// </summary>
    private void SetCurrentWeapon(WeaponAssaultRifle next)
    {
        weapon = next;
        fireFacingUntil = 0f;
        if (playerAnimator != null && equipment != null) playerAnimator.OnEquipmentChanged(equipment.CurrentKind);
        else if (playerAnimator != null && weapon != null) playerAnimator.OnWeaponChanged(weapon.WeaponName);
    }

    /// <summary>
    /// 이번 발사에 맞추어 플레이어의 방향과 조준 보정 유지 시간을 갱신한다.
    /// </summary>
    internal void NotifyWeaponShot(WeaponAssaultRifle source)
    {
        if (source != weapon || !CanUseWeapons) return;
        fireFacingUntil = Time.time + fireFacingHold;
    }

    /// <summary>
    /// 생존·UI·잠금을 우선 검사한 뒤 시선, 이동, 장비별 전투와 상호작용 입력을 분배한다.
    /// </summary>
    private void Update()
    {
        if (UtopiaSaveSession.HidesPlayerInput(this)) return;
        mmaCombatStance = false;
        Keyboard keyboard = Keyboard.current;
        Mouse mouse = Mouse.current;
        if (HandleMedicineNoticeInput(keyboard, mouse))
        {
            BlockControl();
            return;
        }

        // 수동 진행 또는 차단 대화에서 쓴 입력만 해제까지 소비한다. 비차단 Auto는 입력을 빼앗지 않는다.
        suppressDialogueMouse = !suppressNoticeMouse && mouse != null && mouse.leftButton.isPressed &&
            (suppressDialogueMouse || (dialogueUI != null && (dialogueUI.CanReceiveAdvanceInput || dialogueUI.BlocksGameplay)));
        suppressDialogueSpace = !suppressNoticeSpace && keyboard != null && keyboard.spaceKey.isPressed &&
            (suppressDialogueSpace || (dialogueUI != null && (dialogueUI.CanReceiveAdvanceInput || dialogueUI.BlocksGameplay)));
        // 잠금 중에도 해제는 전달한다. 공격 실행은 아래의 기존 MMA 권한 검사를 통과해야 한다.
        if (combatActions != null)
            combatActions.SetMmaAttackHeld(!suppressNoticeMouse && !DialogueConsumesActionInput && mouse != null && mouse.leftButton.isPressed);
        // 휠이 가진 잠금 때문에 일반 입력 검사에서 조기 반환되기 전에 해제·취소를 처리한다.
        if (HandleQuickSlotInput())
        {
            BlockControl();
            return;
        }
        if (playerStatus == null || playerStatus.IsDead)
        {
            if (inventoryUI != null) inventoryUI.Close();
            // 패배 뒤 자동으로 읽는 나레이션만 남기고 상호작용 대화는 기존대로 취소한다.
            if (dialogueUI != null && !dialogueUI.CanContinueAfterPlayerDeath) dialogueUI.CancelDialogue();
            BlockControl();
            return;
        }

        if (gameplayUI != null && gameplayUI.IsDemoEndVisible) { BlockControl(); return; }

        // Timeline에서 띄운 대사도 진행할 수 있도록, 대사 입력을 먼저 처리한다.
        if (dialogueUI != null && dialogueUI.CanReceiveAdvanceInput)
        {
            bool canReadSpace = !suppressNoticeSpace && keyboard != null;
            bool canReadMouse = !suppressNoticeMouse && mouse != null;
            bool spaceHeld = canReadSpace && keyboard.spaceKey.isPressed;
            bool mouseHeld = canReadMouse && mouse.leftButton.isPressed;
            dialogueUI.SetAdvanceInput(
                (canReadSpace && keyboard.spaceKey.wasPressedThisFrame) ||
                (canReadMouse && mouse.leftButton.wasPressedThisFrame),
                spaceHeld || mouseHeld,
                !spaceHeld && !mouseHeld && ((canReadSpace && keyboard.spaceKey.wasReleasedThisFrame) ||
                (canReadMouse && mouse.leftButton.wasReleasedThisFrame)));
        }
        // 자동 컷씬도 blockInput이 true이면 기존 이동·시점·전투 잠금을 유지한다.
        if (dialogueUI != null && dialogueUI.BlocksGameplay) { BlockControl(); return; }

        if (!canMove || controlLocks.Count > 0 || (cameraController != null && cameraController.IsStoryFirstPerson) ||
            (dialogueUI != null && dialogueUI.WasBlockingClosedThisFrame) ||
            (inventoryUI != null && inventoryUI.WasClosedThisFrame))
        {
            BlockControl();
            return;
        }

        if (inventoryUI != null && inventoryUI.IsOpen)
        {
            BlockControl();
            if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame)
                inventoryUI.CloseFromInput();
            else if (keyboard != null && keyboard.tabKey.wasPressedThisFrame)
                inventoryUI.Toggle();
            return;
        }

        if (keyboard != null && keyboard.tabKey.wasPressedThisFrame && inventoryUI != null && !IsMmaCombatActive)
        {
            inventoryUI.Open();
            BlockControl();
            return;
        }

        if (playerInteraction != null) playerInteraction.SetInteractionEnabled(true);
        if (keyboard != null && interactionKey != Key.None && keyboard[interactionKey].wasPressedThisFrame && playerInteraction != null)
        {
            playerInteraction.TryInteract(playerInventory, dialogueUI, storyProgress);
            // 같은 프레임에 시작한 대사/컷씬이 이동·발사보다 우선한다.
            if (!CanControlPlayer)
            {
                BlockControl();
                return;
            }
        }

        if (enableTutorialDisplayKey && CanControlPlayer && Pressed(keyboard, tutorialDisplayKey) && tutorial != null)
            tutorial.RequestShowCurrentTutorial();

        if (equipment != null && keyboard != null && CanChangeEquipment)
        {
            if (keyboard.digit1Key.wasPressedThisFrame) equipment.Equip(WeaponName.AssaultRifle);
            else if (keyboard.digit2Key.wasPressedThisFrame) equipment.Equip(WeaponName.Pistol);
            else if (enableKnifeCombat && !IsMmaCombatActive && CanSelectCombatWeapon && keyboard.digit3Key.wasPressedThisFrame) equipment.EquipDagger();
            else if (Pressed(keyboard, daggerKey)) equipment.EquipDagger();
            else if (Pressed(keyboard, glovesKey)) equipment.EquipGloves();
            else if (Pressed(keyboard, bareHandsKey)) equipment.EquipBareHands();
        }
        UpdateCameraInput();
        playerMovement.SetCrouching(keyboard != null && keyboard.leftCtrlKey.isPressed);
        Vector2 input = GetMoveInput();
        UpdateJump();
        if (playerInventory != null && Mouse.current != null && (itemUse == null || !itemUse.IsUsing) &&
            (gameplayUI == null || !gameplayUI.IsDemoEndVisible))
        {
            float wheel = Mouse.current.scroll.ReadValue().y;
            if (wheel != 0f) playerInventory.SelectEquipped(wheel > 0f ? -1 : 1);
        }
        if (Pressed(keyboard, itemUseKey) && itemUse != null && (gameplayUI == null || !gameplayUI.IsDemoEndVisible))
            itemUse.UseSelectedItem();
        if (!CanControlPlayer) { BlockControl(); return; }
        bool useMelee = equipment != null && equipment.IsMelee && melee != null && CanUseMelee;
        if (!useMelee) UpdateWeaponAction();
        UpdateSpeed(input);
        if (playerAnimator != null) playerAnimator.OnAiming(CharacterAimActive);
        UpdateMove(input);
        if (useMelee)
        {
            isAiming = false;
            bool mma = equipment.CurrentKind == PlayerEquipmentKind.Gloves;
            melee.SetBlocking(mma && keyboard != null && blockKey != Key.None && keyboard[blockKey].isPressed);
            if (Mouse.current != null)
            {
                if (mma)
                {
                    // 클릭과 누르기 반복 모두 같은 1칸 버퍼와 요청 번호를 사용한다.
                    if (combatActions != null && combatActions.UsesDirectionalInput)
                    {
                        if (!suppressNoticeMouse && Mouse.current.leftButton.wasPressedThisFrame) combatActions.TryMmaComboAttack();
                        combatActions.TryMmaHeldAttack();
                    }
                }
                else if (enableKnifeCombat && equipment.CurrentKind == PlayerEquipmentKind.Dagger)
                {
                    // 유지 입력은 재공격으로 취급하지 않는다. 우클릭은 전술 이동 전용이다.
                    if (!suppressNoticeMouse && Mouse.current.leftButton.wasPressedThisFrame && combatActions != null) combatActions.TryKnifeComboAttack();
                }
                else
                {
                    if (Mouse.current.rightButton.wasPressedThisFrame) melee.TryStrongAttack();
                    else if (!suppressNoticeMouse && Mouse.current.leftButton.wasPressedThisFrame) melee.TryAttack();
                }
            }
            if (mma && Pressed(keyboard, grabKey)) melee.TryGrab(false);
            if (Pressed(keyboard, assassinationKey))
            {
                if (mma && combatActions != null && combatActions.UsesDirectionalInput) combatActions.TryExecution(true);
                else melee.TryGrab(true);
            }
            if (Pressed(keyboard, finisherKey) && combatActions != null && combatActions.UsesDirectionalInput)
                combatActions.TryExecution(false);
            if (mma && Pressed(keyboard, dodgeKey)) melee.TryDodge(cameraController.GetMoveDirection(input));
        }
        else
        {
            if (melee != null) melee.SetBlocking(false);
        }
    }

    private bool HandleMedicineNoticeInput(Keyboard keyboard, Mouse mouse)
    {
        if (medicineNotice == null) return false;

        // 확인 입력의 해제 프레임도 소비하되, 다음 누름은 버튼별로 다시 받을 수 있다.
        bool mouseHeld = mouse != null && mouse.leftButton.isPressed;
        bool spaceHeld = keyboard != null && keyboard.spaceKey.isPressed;
        suppressNoticeMouse = waitForNoticeMouseRelease;
        suppressNoticeSpace = waitForNoticeSpaceRelease;
        if (!mouseHeld || mouse.leftButton.wasReleasedThisFrame) waitForNoticeMouseRelease = false;
        if (!spaceHeld || keyboard.spaceKey.wasReleasedThisFrame) waitForNoticeSpaceRelease = false;
        medicineNotice.UpdatePointerShield(suppressNoticeMouse);
        if (!medicineNotice.IsOpen) return false;
        if (!medicineNotice.CanReadConfirmation) return true;

        bool mousePressed = mouse != null && mouse.leftButton.wasPressedThisFrame;
        bool spacePressed = keyboard != null && keyboard.spaceKey.wasPressedThisFrame;
        if (!mousePressed && !spacePressed) return true;

        suppressNoticeMouse = mousePressed || mouseHeld;
        suppressNoticeSpace = spacePressed || spaceHeld;
        waitForNoticeMouseRelease = mouseHeld;
        waitForNoticeSpaceRelease = spaceHeld;
        medicineNotice.Confirm();
        return true;
    }

    /// <summary>
    /// 휠 소유 잠금 이외의 UI·컷신·차량·사망 상태가 생기면 선택을 취소한다.
    /// </summary>
    public bool CanKeepQuickSlotOpen(QuickSlotWheelUI owner)
    {
        return owner != null && isActiveAndEnabled && canMove && IsAlive && !IsMmaCombatActive && !HasOtherControlLock(owner) &&
            !DialogueConsumesActionInput &&
            !(cameraController != null && cameraController.IsStoryFirstPerson) &&
            !(dialogueUI != null && (dialogueUI.BlocksGameplay || dialogueUI.WasBlockingClosedThisFrame)) &&
            !(inventoryUI != null && (inventoryUI.IsOpen || inventoryUI.WasClosedThisFrame)) &&
            !(gameplayUI != null && gameplayUI.IsDemoEndVisible) &&
            !(itemUse != null && itemUse.IsUsing) && !(playerInventory != null && playerInventory.IsUseLocked);
    }

    /// <summary>
    /// 키 누름 한 번당 휠 세션 하나만 처리한다. 닫힌 프레임과 확인 클릭은 총기 입력으로 넘기지 않는다.
    /// </summary>
    private bool HandleQuickSlotInput()
    {
        Keyboard keyboard = Keyboard.current;
        Mouse mouse = Mouse.current;
        if (quickSlotWheel != null && quickSlotWheel.IsOpen)
        {
            if (!CanKeepQuickSlotOpen(quickSlotWheel) || keyboard == null || mouse == null ||
                quickSlotKey == Key.None)
            {
                quickSlotWheel.Cancel();
            }
            else if (keyboard.escapeKey.wasPressedThisFrame)
            {
                quickSlotWheel.CancelFromInput();
            }
            else if (keyboard.tabKey.wasPressedThisFrame)
            {
                quickSlotWheel.Cancel();
                if (inventoryUI != null) inventoryUI.Open();
            }
            else
            {
                quickSlotWheel.UpdatePointer(mouse.position.ReadValue());
                if ((!suppressNoticeMouse && mouse.leftButton.wasPressedThisFrame) || !keyboard[quickSlotKey].isPressed)
                    quickSlotWheel.ConfirmAndClose(itemUse);
            }
            suppressQuickSlotMouse = mouse != null && mouse.leftButton.isPressed;
            return true;
        }
        if (quickSlotWheel != null && quickSlotWheel.WasClosedThisFrame) return true;
        if (suppressQuickSlotMouse)
        {
            suppressQuickSlotMouse = mouse != null && mouse.leftButton.isPressed;
            if (suppressQuickSlotMouse) return true;
        }
        if (quickSlotWheel == null || !quickSlotWheel.isActiveAndEnabled || !CanControlPlayer ||
            !CanKeepQuickSlotOpen(quickSlotWheel) || !Pressed(keyboard, quickSlotKey) || mouse == null) return false;
        return quickSlotWheel.TryOpen(this, playerInventory);
    }

    /// <summary>
    /// 총기와 제어 조건에 맞는 조준 상태를 계산하고 마우스 시선을 전달한다.
    /// </summary>
    private void UpdateCameraInput()
    {
        mmaCombatStance = equipment != null && equipment.CurrentKind == PlayerEquipmentKind.Gloves &&
            CanUseMma && CanUseMelee && Mouse.current != null && Mouse.current.rightButton.isPressed;
        RefreshWeaponAimInput();
        if (Mouse.current != null) cameraController.Look(Mouse.current.delta.ReadValue());
    }

    internal void RefreshWeaponAimInput()
    {
        isAiming = (equipment == null || !equipment.IsMelee) && weapon != null && CanUseWeapons &&
            Mouse.current != null && Mouse.current.rightButton.isPressed;
    }

    /// <summary>
    /// 현재 이동 상태에 맞는 속도를 계산하여 적용한다.
    /// </summary>
    private void UpdateSpeed(Vector2 input)
    {
        if (playerMovement.IsMmaMovementLocked) return;
        playerMovement.TargetSpeed = playerStatus.WalkSpeed;
        if (CharacterAimActive || IsMmaCombatStance || IsKnifeCombatStance)
        {
            // Page4 기립 조준 진입에는 기존 이동 감속을 사용해 보폭과 실제 속도를 함께 낮춘다.
            bool useAimDeceleration = (IsAiming && playerAnimator != null && playerAnimator.UsesStandingPistolLowReady()) ||
                (rifleAimPresentation != null && rifleAimPresentation.UsesStandingAim);
            if (!useAimDeceleration) playerMovement.LimitHorizontalSpeed(playerStatus.WalkSpeed);
            return;
        }
        bool wantsToSprint = Keyboard.current != null && Keyboard.current.leftShiftKey.isPressed;
        if (wantsToSprint && !playerMovement.IsCrouching && input.sqrMagnitude > 0.01f &&
            playerStatus.TryUseStamina(playerStatus.RunStaminaCostPerSecond * Time.deltaTime))
            playerMovement.TargetSpeed = playerStatus.RunSpeed;
    }

    /// <summary>
    /// 카메라 기준 입력 방향으로 이동을 요청하고 이동·조준 상태에 맞는 몸 방향을 전달한다.
    /// </summary>
    private void UpdateMove(Vector2 input)
    {
        Vector3 moveDirection = cameraController.GetMoveDirection(input);
        playerMovement.MoveTo(moveDirection);
        bool usePistolAimDirectionBlend = (IsAiming || WantsEquipmentAimPose) && cameraController.IsThirdPerson &&
            playerAnimator != null && playerAnimator.UsesStandingPistolLowReady();
        bool useRifleAimDirectionBlend = rifleAimPresentation != null && (rifleAimPresentation.UsesStandingAim ||
            (WantsEquipmentAimPose && rifleAimPresentation.AppliesToCurrentRifle));
        if (!usePistolAimDirectionBlend && !useRifleAimDirectionBlend) isAimDirectionReversing = false;
        if (combatActions != null && combatActions.HasMmaAttackFacing && CanUseMma)
        {
            // 한 공격의 정렬 방향은 모션이 끝날 때까지 유지한다. 카메라 자체는 계속 자유롭게 움직인다.
            playerMovement.SetCombatFacingDirection(combatActions.MmaAttackFacingDirection, mmaFacingTurnSpeed);
        }
        else if (IsMmaCombatStance || IsKnifeCombatStance)
            playerMovement.SetCombatFacingDirection(MmaCameraForward, mmaFacingTurnSpeed);
        else if (cameraController.IsThirdPerson && CharacterAimActive)
            playerMovement.SetCombatFacingDirection(cameraController.Forward, firearmTurnSpeed);
        else if (cameraController.IsThirdPerson && playerMovement.IsCrouching && weapon != null &&
            weapon.WeaponName == WeaponName.AssaultRifle)
            playerMovement.SetTravelFacingDirection(moveDirection);
        // 일반 앉기에서도 시선과 이동을 분리해야 옆걸음과 뒷걸음을 사용할 수 있다.
        else if (cameraController.IsThirdPerson && playerMovement.IsCrouching)
            playerMovement.SetFacingDirection(cameraController.Forward, false);
        else if (cameraController.IsThirdPerson && !isAiming)
            playerMovement.SetFacingDirection(moveDirection, false);
        else
            playerMovement.SetFacingDirection(cameraController.Forward, true);

        if (playerAnimator != null && !playerMovement.IsCrouching && UsesLocalMovementAnimation())
        {
            // 요청 방향 대신 실제 수평 속도를 현재 몸의 로컬 축으로 변환한다.
            Vector3 localMove = Quaternion.Inverse(transform.rotation) * playerMovement.HorizontalVelocity;
            localMove = Vector3.ClampMagnitude(localMove / Mathf.Max(0.01f, playerStatus.WalkSpeed), 1f);
            // 물리 이동은 단위 원으로 정규화한다. Tree의 대각선 (±1,±1)에만 좌표를 맞춘다.
            bool knifeTactical = IsKnifeCombatStance || WantsEquipmentKnifePose;
            if (knifeTactical || CharacterAimActive || WantsEquipmentAimPose)
            {
                float amount = localMove.magnitude;
                float largest = Mathf.Max(Mathf.Abs(localMove.x), Mathf.Abs(localMove.z));
                if (largest > .0001f) localMove = localMove / largest * amount;
            }
            Vector2 direction = new Vector2(localMove.x, localMove.z);
            float animationRate = animationChangedSecond;
            if (usePistolAimDirectionBlend || useRifleAimDirectionBlend)
                animationRate = GetStandingAimDirectionRate(direction, useRifleAimDirectionBlend);
            else if (knifeTactical && playerAnimator.UsesKnifeTacticalDirectionBlend)
            {
                playerAnimator.SetKnifeTacticalDirection(direction);
                animationRate = Mathf.Max(animationRate, 14f);
            }
            float maxDelta = animationRate * Time.deltaTime;
            animationInput.x = Mathf.MoveTowards(animationInput.x, localMove.x, maxDelta);
            animationInput.y = Mathf.MoveTowards(animationInput.y, localMove.z, maxDelta);
            playerAnimator.MoveHorizontal = animationInput.x;
            playerAnimator.MoveVertical = animationInput.y;
        }
    }

    private float GetStandingAimDirectionRate(Vector2 target, bool isRifle)
    {
        float regularRate = isRifle ? Mathf.Max(animationChangedSecond, 10f) : animationChangedSecond;
        if (target.sqrMagnitude < .20f)
        {
            isAimDirectionReversing = false;
            return Mathf.Max(animationChangedSecond, 20f);
        }

        // 반전 시에는 같은 보행 주기 안에서 새 방향의 가중치를 즉시 올리기 시작한다.
        if ((target - animationInput).sqrMagnitude <= .0004f) isAimDirectionReversing = false;
        if (animationInput.sqrMagnitude >= .20f && Vector2.Dot(animationInput.normalized, target.normalized) <= -.7071f)
            isAimDirectionReversing = true;

        return isAimDirectionReversing ? Mathf.Max(animationChangedSecond, 14f) : regularRate;
    }

    /// <summary>
    /// 점프 키의 이번 프레임 입력을 이동 담당자에게 전달한다.
    /// </summary>
    private void UpdateJump()
    {
        if (!suppressNoticeSpace && !DialogueConsumesActionInput && Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame)
            playerMovement.Jump();
    }

    /// <summary>
    /// 키보드의 방향 입력을 모으고 Animator용 이동 입력 값을 갱신한다.
    /// </summary>
    private Vector2 GetMoveInput()
    {
        float horizontal = 0f;
        float vertical = 0f;
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null)
        {
            if (keyboard.aKey.isPressed) horizontal -= 1f;
            if (keyboard.dKey.isPressed) horizontal += 1f;
            if (keyboard.sKey.isPressed) vertical -= 1f;
            if (keyboard.wKey.isPressed) vertical += 1f;
        }
        // 앉기와 전투 방향 이동은 실제 속도 기준으로 별도 갱신한다.
        if (playerAnimator != null && (playerMovement.IsCrouching || UsesLocalMovementAnimation()))
            return new Vector2(horizontal, vertical);
        float maxDelta = animationChangedSecond * Time.deltaTime;
        animationInput.x = Mathf.MoveTowards(animationInput.x, horizontal, maxDelta);
        animationInput.y = Mathf.MoveTowards(animationInput.y, vertical, maxDelta);
        if (playerAnimator != null)
        {
            playerAnimator.MoveHorizontal = animationInput.x;
            playerAnimator.MoveVertical = animationInput.y;
        }
        return new Vector2(horizontal, vertical);
    }

    private bool UsesLocalMovementAnimation()
    {
        return playerAnimator.UsesMmaCombatLocomotion || IsKnifeCombatStance || WantsEquipmentKnifePose || WantsEquipmentAimPose ||
            (CharacterAimActive && equipment != null && !equipment.IsMelee);
    }

    /// <summary>
    /// 마우스와 재장전 키 입력을 현재 총기의 발사·중단·재장전에 전달한다.
    /// </summary>
    private void UpdateWeaponAction()
    {
        if (weapon == null) return;
        if (!CanUseWeapons) { weapon.CancelWeaponActions(); return; }
        if (Mouse.current != null)
        {
            if (!suppressNoticeMouse && Mouse.current.leftButton.wasPressedThisFrame)
            {
                // 연타가 발사 간격에 걸려도 다음 유효 발사까지 몸 방향은 계속 추적한다.
                fireFacingUntil = Time.time + fireFacingHold;
                weapon.StartWeaponAction();
            }
            // 한 프레임에 누름과 해제가 함께 들어오면 첫 발만 처리한 뒤 연사를 멈춘다.
            if (suppressNoticeMouse || !Mouse.current.leftButton.isPressed) weapon.StopWeaponAction();
        }
        else weapon.StopWeaponAction();
        if (Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame)
        {
            weapon.StartReload();
            // 재장전 시작만으로 Root를 카메라 방향으로 돌리지 않는다.
            // UpdateMove가 현재 조준 여부에 맞는 기존 회전 정책을 계속 담당한다.
        }
    }

    /// <summary>
    /// 제어할 수 없는 동안 남은 입력과 플레이어 행동을 중단한다.
    /// </summary>
    private void BlockControl()
    {
        StopPlayerActions();
        if (playerInteraction != null) playerInteraction.SetInteractionEnabled(false);
    }

    /// <summary>
    /// 이동 입력과 발사·근접 행동을 정리하여 잠금 중 동작이 이어지지 않게 한다.
    /// </summary>
    private void StopPlayerActions()
    {
        isAiming = false;
        fireFacingUntil = 0f;
        animationInput = Vector2.zero;
        rifleCrouchWalkWeight = 0f;
        if (playerMovement != null) playerMovement.Stop();
        if (weapon != null) weapon.CancelWeaponActions();
        if (melee != null) melee.CancelActions();
        // 컷씬이 애니메이터를 제어 중이면 파라미터를 계속 덮어쓰지 않는다.
        if (playerAnimator != null && canMove && controlLocks.Count == 0)
        {
            playerAnimator.MoveHorizontal = 0f;
            playerAnimator.MoveVertical = 0f;
            playerAnimator.CurrentSpeed = 0f;
            playerAnimator.SetRifleCrouchWalkWeight(0f);
            playerAnimator.SetCrouchPlayback(0f, 0f);
            playerAnimator.OnAiming(false);
        }
    }

    /// <summary>
    /// 일반 Update 이후 최종 상태에 맞추어 표시나 자세를 갱신한다.
    /// </summary>
    private void LateUpdate()
    {
        if (playerMovement != null)
        {
            if (cameraController != null) cameraController.SetCrouching(playerMovement.IsCrouching);
            if (playerAnimator != null) playerAnimator.OnCrouching(playerMovement.IsCrouching);
        }
        bool inventoryOpen = (inventoryUI != null && inventoryUI.IsOpen) || (gameplayUI != null && gameplayUI.IsDemoEndVisible);
        bool wheelOpen = quickSlotWheel != null && quickSlotWheel.IsOpen;
        Cursor.visible = inventoryOpen || wheelOpen;
        Cursor.lockState = inventoryOpen || wheelOpen ? CursorLockMode.None : CursorLockMode.Locked;
        if (playerAnimator != null && playerMovement != null && canMove && controlLocks.Count == 0)
        {
            playerAnimator.CurrentSpeed = CanControlPlayer ? playerMovement.HorizontalVelocity.magnitude : 0f;
            if (CanControlPlayer && playerMovement.IsCrouching) UpdateCrouchAnimation();
            else rifleCrouchWalkWeight = 0f;
        }
    }

    private float rifleCrouchWalkWeight;

    private void UpdateCrouchAnimation()
    {
        // 이번 프레임의 이동과 충돌 처리 후 속도를 몸의 로컬 축으로 변환한다.
        Vector3 localVelocity = Quaternion.Inverse(transform.rotation) * playerMovement.HorizontalVelocity;
        Vector2 direction = new Vector2(localVelocity.x, localVelocity.z);
        float speed = direction.magnitude;
        float crouchMovementSpeed = playerMovement.CrouchMovementSpeed;
        // 거의 멈췄을 때만 Idle을 섞고, 저속 이동에서는 걷기 주기 자체를 늦춘다.
        float idleBlendSpeed = Mathf.Min(crouchMovementSpeed, 0.05f);
        Vector2 target = Vector2.zero;
        if (speed > 0.0001f && idleBlendSpeed > 0f)
        {
            // 물리 이동은 단위 원을 유지하고 Blend Tree에서만 대각선을 (±1, ±1)로 맞춘다.
            float largestAxis = Mathf.Max(Mathf.Abs(direction.x), Mathf.Abs(direction.y));
            float amount = Mathf.Clamp01(speed / idleBlendSpeed);
            target = direction / largestAxis * amount;
        }

        if (weapon != null && weapon.WeaponName == WeaponName.AssaultRifle)
        {
            UpdateRifleCrouchBlend(target, speed);
            return;
        }
        rifleCrouchWalkWeight = 0f;

        // 방향과 이동량을 분리해야 정반대 방향으로 바꿀 때 달리는 중간에 Idle이 섞이지 않는다.
        const float crouchBlendTime = 0.1f;
        float maxDelta = Time.deltaTime / crouchBlendTime;
        if (target != Vector2.zero && animationInput != Vector2.zero)
        {
            float oldDirection = Mathf.Atan2(animationInput.x, animationInput.y) * Mathf.Rad2Deg;
            float newDirection = Mathf.Atan2(target.x, target.y) * Mathf.Rad2Deg;
            float angle = Mathf.MoveTowardsAngle(oldDirection, newDirection, 180f * maxDelta) * Mathf.Deg2Rad;
            Vector2 directionOnBlendTree = new Vector2(Mathf.Sin(angle), Mathf.Cos(angle));
            float currentAmount = Mathf.Max(Mathf.Abs(animationInput.x), Mathf.Abs(animationInput.y));
            float targetAmount = Mathf.Max(Mathf.Abs(target.x), Mathf.Abs(target.y));
            float nextAmount = Mathf.MoveTowards(currentAmount, targetAmount, maxDelta);
            float largestDirectionAxis = Mathf.Max(Mathf.Abs(directionOnBlendTree.x), Mathf.Abs(directionOnBlendTree.y));
            animationInput = directionOnBlendTree * (nextAmount / largestDirectionAxis);
        }
        else
        {
            animationInput = Vector2.MoveTowards(animationInput, target, maxDelta);
        }
        playerAnimator.MoveHorizontal = animationInput.x;
        playerAnimator.MoveVertical = animationInput.y;
        float walkBlendAmount = Mathf.Max(Mathf.Abs(animationInput.x), Mathf.Abs(animationInput.y));
        playerAnimator.SetCrouchPlayback(speed, walkBlendAmount);
    }

    private void UpdateRifleCrouchBlend(Vector2 target, float actualSpeed)
    {
        const float startBlendTime = 0.18f;
        const float stopBlendTime = 0.22f;
        const float reversalBlendTime = 0.15f;
        float targetWeight = Mathf.Max(Mathf.Abs(target.x), Mathf.Abs(target.y));
        bool hasPreviousDirection = rifleCrouchWalkWeight > 0f && animationInput != Vector2.zero;
        float blendTime = targetWeight > rifleCrouchWalkWeight ? startBlendTime : stopBlendTime;
        rifleCrouchWalkWeight = Mathf.MoveTowards(rifleCrouchWalkWeight, targetWeight, Time.deltaTime / blendTime);

        // 정지할 때 마지막 방향을 유지하고, 반전할 때 중앙 Idle을 거치지 않는다.
        float direction = Mathf.Atan2(animationInput.x, animationInput.y) * Mathf.Rad2Deg;
        // 조준 해제 중에는 사라지는 조준 자세의 마지막 이동 방향을 유지한다.
        bool isLeavingAimPose = !CharacterAimActive &&
            playerAnimator.CurrentAnimationIs("Base Layer.Rifle.CrouchAimLocomotion");
        if (targetWeight > 0f && !isLeavingAimPose)
        {
            float targetDirection = Mathf.Atan2(target.x, target.y) * Mathf.Rad2Deg;
            direction = hasPreviousDirection
                ? Mathf.MoveTowardsAngle(direction, targetDirection, 180f * Time.deltaTime / reversalBlendTime)
                : targetDirection;
        }

        float radians = direction * Mathf.Deg2Rad;
        Vector2 blendDirection = new Vector2(Mathf.Sin(radians), Mathf.Cos(radians));
        float largestAxis = Mathf.Max(Mathf.Abs(blendDirection.x), Mathf.Abs(blendDirection.y));
        animationInput = blendDirection * (rifleCrouchWalkWeight / largestAxis);
        playerAnimator.MoveHorizontal = animationInput.x;
        playerAnimator.MoveVertical = animationInput.y;
        playerAnimator.SetRifleCrouchWalkWeight(rifleCrouchWalkWeight);
        playerAnimator.SetCrouchPlayback(actualSpeed, rifleCrouchWalkWeight);
    }

    /// <summary>
    /// 이동 허용 상태를 변경하고 중단 시 남은 입력과 동작을 정리한다.
    /// </summary>
    public void SetMovementEnabled(bool enabled)
    {
        canMove = enabled;
        if (!enabled && quickSlotWheel != null) quickSlotWheel.Cancel();
        if (!enabled) StopPlayerActions();
        if (!enabled && playerInteraction != null) playerInteraction.SetInteractionEnabled(false);
    }

    /// <summary>
    /// 요청 소유자를 입력 잠금에 등록하고 플레이어의 진행 중 일반 동작을 정리한다.
    /// </summary>
    public void AcquireControlLock(Object owner)
    {
        if (owner == null) return;
        controlLocks.Add(owner);
        if (quickSlotWheel != null && quickSlotWheel.IsOpen && owner != quickSlotWheel) quickSlotWheel.Cancel();
        if (itemUse != null && itemUse.IsUsing && owner != itemUse) itemUse.CancelUse();
        StopPlayerActions();
        if (inventoryUI != null) inventoryUI.Close();
        if (playerInteraction != null) playerInteraction.SetInteractionEnabled(false);
    }

    /// <summary>
    /// 지정 소유자의 입력 잠금만 해제하여 다른 시스템의 잠금은 유지한다.
    /// </summary>
    public void ReleaseControlLock(Object owner)
    {
        if (owner != null) controlLocks.Remove(owner);
    }

    /// <summary>
    /// 차량처럼 자기 입력 잠금을 보유한 동작이 다른 소유자의 잠금과 충돌하는지 확인한다.
    /// </summary>
    public bool HasOtherControlLock(Object owner)
    {
        foreach (Object lockOwner in controlLocks)
        {
            if (lockOwner != owner) return true;
        }
        return false;
    }

    /// <summary>
    /// 자기 전투 잠금 이외의 방해 요인과 생존·장비 제어 조건을 검사한다.
    /// </summary>
    public bool CanContinueOwnedCombat(Object owner)
    {
        if (owner == null || !isActiveAndEnabled || !canMove || !IsAlive || !allowMelee ||
            (cameraController != null && cameraController.IsStoryFirstPerson)) return false;
        foreach (Object lockOwner in controlLocks)
        {
            if (lockOwner != owner) return false;
        }
        return true;
    }

    /// <summary>
    /// 장비·발사 이벤트를 해제하고 남은 동작과 커서 상태를 정리한다.
    /// </summary>
    private void OnDisable()
    {
        if (medicineNotice != null) medicineNotice.Cancel();
        if (quickSlotWheel != null) quickSlotWheel.Cancel();
        if (equipment != null) equipment.OnWeaponChanged -= SetCurrentWeapon;
        BlockControl();
        Cursor.visible = true;
        Cursor.lockState = CursorLockMode.None;
    }
}
