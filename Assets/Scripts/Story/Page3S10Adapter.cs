using UnityEngine;
using System.Collections;
using UnityEngine.Playables;
using Capstone.Direction.Workspace.S10;

/// <summary>원본 S10의 Signal·트럭 연출을 보존하며 직접 운전 차량에서 연출 리그로 인계한다.</summary>
[DefaultExecutionOrder(-50)]
public class Page3S10Adapter : MonoBehaviour
{
    [SerializeField] private Page3StoryController story;
    [SerializeField] private PlayerController player;
    [SerializeField] private VehicleController vehicle;
    [SerializeField] private Rigidbody vehicleBody;
    [SerializeField] private Camera vehicleCamera;
    [SerializeField] private AudioListener vehicleListener;
    [SerializeField] private GameObject presentationRoot;
    [SerializeField] private GameObject gameplayRoad;
    [SerializeField] private S10CrashSequence sequence;
    [SerializeField] private S10StoryAdapter storyAdapter;
    [SerializeField] private Light homeSun;
    [SerializeField] private OfficialDialoguePlayer officialDialogue;
    [SerializeField] private PageTimelineSequence presentation;
    [SerializeField] private Transform carHandoffOffset;
    [SerializeField] private Transform carRouteStart;
    [SerializeField] private Transform carContact;
    [SerializeField] private Transform truckRouteStart;
    [SerializeField] private Transform contactPoint;
    [SerializeField, Min(0f)] private float authoredEntrySpeed = 15.5f;
    [SerializeField] private bool driveTruckHorn;
    [SerializeField, Range(0f, 1f)] private float hornAtEntry = .04f;
    [SerializeField, Range(0f, 1f)] private float hornAtImpact = .94f;
    private Vector3 entryOffset;
    private Vector3 entryVelocityOffset;
    private Quaternion entryRotation;
    private float hornEntryDistance;
    private bool pending;
    public S10CrashSequence Sequence { get { return sequence; } }
    public int StartCount { get; private set; }
    public int CompletionCount { get; private set; }
    private bool owned;
    private bool completed;
    private bool wasKinematic;
    private bool sunEnabled;
    private bool roadWasActive;
    private Vector3 velocity;
    private Vector3 angularVelocity;
    private Renderer[] renderers;
    private bool[] hidden;

    private void OnEnable()
    {
        if (storyAdapter != null) storyAdapter.onHospitalRequested.AddListener(HospitalRequested);
        if (sequence != null)
        {
            sequence.onCancelled.AddListener(Cancelled);
            sequence.onImpact.AddListener(HoldImpactFrame);
            sequence.sequence.director.played += OriginalTimelineStarted;
        }
    }
    private void OriginalTimelineStarted(UnityEngine.Playables.PlayableDirector source)
    {
        if (!owned || presentation == null || !presentation.IsRunning) return;
        presentation.Director.time = 0;
        presentation.Director.Evaluate();
    }

    public void RequestAccident(VehicleController incoming)
    {
        if (pending || owned || completed || incoming != vehicle || !vehicle.IsOccupied || vehicle.Driver != player || story.Stage != Page3Stage.Driving) return;
        pending = true;
        story.AccidentTriggerReached();
        StartCoroutine(WaitForFamilyDialogue());
    }
    private IEnumerator WaitForFamilyDialogue()
    {
        // 실제 사고 경계에 진입한 뒤에만 기존 차량의 잠금/브레이크 정책으로 대사 순서를 보장한다.
        player.AcquireControlLock(this);
        while (story.Stage == Page3Stage.Driving && !story.CanStartAccident) yield return null;
        player.ReleaseControlLock(this);
        pending = false;
        if (story.CanStartAccident) TryStartAccident(vehicle);
    }

    public bool TryStartAccident(VehicleController incoming)
    {
        // 도보 진입, 빈 차량, 다른 차량, 재진입은 사고를 시작하지 않는다.
        if (owned || completed || incoming != vehicle || !vehicle.IsOccupied || vehicle.Driver != player ||
            !story.CanStartAccident) return false;
        owned = true;
        roadWasActive = gameplayRoad != null && gameplayRoad.activeSelf;
        wasKinematic = vehicleBody.isKinematic;
        velocity = vehicleBody.linearVelocity;
        angularVelocity = vehicleBody.angularVelocity;
        vehicleBody.linearVelocity = Vector3.zero;
        vehicleBody.angularVelocity = Vector3.zero;
        vehicleBody.isKinematic = true;
        renderers = vehicle.GetComponentsInChildren<Renderer>(true);
        hidden = new bool[renderers.Length];
        for (int i = 0; i < renderers.Length; i++)
        {
            hidden[i] = renderers[i].forceRenderingOff;
            renderers[i].forceRenderingOff = true;
        }
        if (carHandoffOffset != null && carRouteStart != null)
        {
            entryOffset = vehicle.transform.position - carRouteStart.position;
            entryRotation = Quaternion.Inverse(carRouteStart.rotation) * vehicle.transform.rotation;
            entryVelocityOffset = Vector3.ProjectOnPlane(velocity, Vector3.up) - carRouteStart.forward * authoredEntrySpeed;
            carHandoffOffset.position = carHandoffOffset.parent.position + entryOffset;
            sequence.car.localRotation = entryRotation;
            sequence.driver.SetEntryCameraPose(new Pose(
                vehicle.transform.InverseTransformPoint(vehicleCamera.transform.position),
                Quaternion.Inverse(vehicle.transform.rotation) * vehicleCamera.transform.rotation));
        }
        else
        {
            Vector3 forward = Vector3.ProjectOnPlane(vehicle.transform.forward, Vector3.up).normalized;
            presentationRoot.transform.SetPositionAndRotation(vehicle.transform.position, Quaternion.LookRotation(forward));
        }
        vehicleCamera.enabled = false;
        if (vehicleListener != null) vehicleListener.enabled = false;
        sunEnabled = homeSun != null && homeSun.enabled;
        if (homeSun != null) homeSun.enabled = false;
        story.AccidentStarted();
        // 주행용 도로와 원본 사고 리그의 도로가 동시에 표시되지 않도록 인계한다.
        if (gameplayRoad != null) gameplayRoad.SetActive(false);
        presentationRoot.SetActive(true);
        sequence.enabled = true;
        sequence.outputCamera.enabled = true;
        AudioListener listener = sequence.outputCamera.GetComponent<AudioListener>();
        if (listener != null) listener.enabled = true;
        storyAdapter.incoming = new S10DriveState { vehicleBoarded = true, departureReady = true, sourceSequence = "Page3Driving" };
        // Director를 직접 Play하지 않고 기존 S10StoryAdapter가 가진 진입 API 하나만 사용한다.
        storyAdapter.ReceiveS09();
        if (!sequence.Active)
        {
            Cancelled();
            return false;
        }
        StartTruckHorn();
        StartCount++;
        if (presentation != null) presentation.Begin();
        return true;
    }

    private void LateUpdate()
    {
        if (!owned || carHandoffOffset == null || carRouteStart == null) return;
        float time = (float)sequence.sequence.director.time;
        UpdateTruckHorn(time);
        float remaining = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(time / 1.4f));
        carHandoffOffset.position = carHandoffOffset.parent.position + GetHandoffOffset(time, remaining);
        sequence.car.localRotation = Quaternion.Slerp(Quaternion.identity, entryRotation, remaining);
    }

    private Vector3 GetHandoffOffset(float time, float remaining)
    {
        float velocityBlend = 1f - Mathf.Clamp01(time / .32f);
        Vector3 momentumOffset = entryVelocityOffset * (time * velocityBlend * velocityBlend);
        Vector3 roadForward = carRouteStart.forward;
        float routeLength = 0f;
        if (carContact != null)
            routeLength = Vector3.Dot(carContact.position - carRouteStart.position, roadForward);
        if (routeLength <= .01f)
            return entryOffset * remaining + momentumOffset;

        Vector3 entryForwardOffset = Vector3.Project(entryOffset, roadForward);
        Vector3 sideOffset = (entryOffset - entryForwardOffset) * remaining;
        Vector3 sideMomentum = Vector3.ProjectOnPlane(momentumOffset, roadForward);
        if (time >= sequence.timing.ImpactAt)
            return sideOffset + sideMomentum;

        // 앞에서 인계됐을 때 시간만으로 위치 차이를 줄이면 컷신 전진이 상쇄될 수 있다.
        // Timeline이 전진한 거리의 비율로 보정해 실제 인계 위치에서 충돌 지점까지 이어 간다.
        Vector3 activeOffset = carHandoffOffset.position - carHandoffOffset.parent.position;
        Vector3 authoredPosition = sequence.car.position - activeOffset;
        float distance = Vector3.Dot(authoredPosition - carRouteStart.position, roadForward);
        float progress = Mathf.Clamp01(distance / routeLength);
        return sideOffset + sideMomentum + entryForwardOffset * (1f - progress);
    }

    private void StartTruckHorn()
    {
        if (!driveTruckHorn || sequence.horn == null) return;

        // 공통 연출이 AudioSource를 백업한 직후 시작해 첫 프레임부터 낮은 음량을 적용한다.
        hornEntryDistance = Vector3.Distance(sequence.car.position, sequence.truck.position);
        sequence.horn.volume = hornAtEntry;
        sequence.horn.Play();
    }

    private void UpdateTruckHorn(float time)
    {
        if (!driveTruckHorn || !sequence.Active || sequence.horn == null) return;

        AudioSource horn = sequence.horn;
        var timing = sequence.timing;
        if (time < timing.ImpactAt)
        {
            // 서로 가까워지는 거리를 음량에 반영하고 충돌 프레임에서 최대 음량에 닿도록 한다.
            float distance = Vector3.Distance(sequence.car.position, sequence.truck.position);
            float approach = Mathf.InverseLerp(hornEntryDistance, 6f, distance);
            horn.volume = Mathf.Lerp(hornAtEntry, hornAtImpact, approach * approach);
            return;
        }

        float fadeEnd = timing.FinishAt - .1f;
        float fade = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(timing.BlackAt, fadeEnd, time));
        horn.volume = Mathf.Lerp(hornAtImpact, 0f, fade);
    }

    private void OnDrawGizmosSelected()
    {
        if (carRouteStart == null || carContact == null || truckRouteStart == null || contactPoint == null) return;
        Gizmos.color = Color.cyan;
        Gizmos.DrawLine(carRouteStart.position, carContact.position);
        Gizmos.color = new Color(1f, .55f, .1f);
        Gizmos.DrawLine(truckRouteStart.position, contactPoint.position);
        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(contactPoint.position, .35f);
    }

    private void HoldImpactFrame()
    {
        if (owned && !completed) StartCoroutine(ImpactPause());
    }

    private IEnumerator ImpactPause()
    {
        // Play 상태를 유지한 채 충돌 프레임만 짧게 잡는다. 게임 전체 시간은 건드리지 않는다.
        var graph = sequence.sequence.director.playableGraph;
        if (!graph.IsValid() || graph.GetRootPlayableCount() == 0) yield break;
        var root = graph.GetRootPlayable(0);
        double speed = root.GetSpeed();
        root.SetSpeed(0d);
        yield return new WaitForSecondsRealtime(.18f);
        if (root.IsValid()) root.SetSpeed(speed);
    }

    private void Update()
    {
        if (owned && !completed && sequence.Phase == "Blackout") story.AccidentFadeStarted();
    }

    private void HospitalRequested()
    {
        S10HospitalState state = storyAdapter.LastHospitalState;
        if (!owned || completed || !sequence.Completed || sequence.CompletionCount != 1 || sequence.ImpactCount != 1 ||
            sequence.HandoffAlpha < .999f || state == null || !state.accidentOccurred || !state.requiresBlackStart) return;
        completed = true;
        CompletionCount++;
        // Page4가 아직 없으므로 원본의 병원 인계 사실만 받아 검은 화면을 유지한다.
        if (presentation != null) presentation.StopVisuals();
        story.S10Completed();
    }

    private void Cancelled()
    {
        if (!owned || completed) return;
        Restore();
        story.AccidentCancelled();
    }

    private void Restore()
    {
        if (!owned) return;
        owned = false;
        if (carHandoffOffset != null) carHandoffOffset.localPosition = Vector3.zero;
        if (carHandoffOffset != null && sequence != null) sequence.car.localRotation = Quaternion.identity;
        if (presentationRoot != null) presentationRoot.SetActive(false);
        if (gameplayRoad != null) gameplayRoad.SetActive(roadWasActive);
        if (vehicleBody != null)
        {
            vehicleBody.isKinematic = wasKinematic;
            if (!wasKinematic) { vehicleBody.linearVelocity = velocity; vehicleBody.angularVelocity = angularVelocity; }
        }
        if (renderers != null)
            for (int i = 0; i < renderers.Length; i++) if (renderers[i] != null) renderers[i].forceRenderingOff = hidden[i];
        if (vehicleCamera != null) vehicleCamera.enabled = true;
        if (vehicleListener != null) vehicleListener.enabled = true;
        if (homeSun != null) homeSun.enabled = sunEnabled;
    }

    private void OnDisable()
    {
        StopAllCoroutines();
        if (presentation != null) presentation.Cancel();
        if (pending && player != null) player.ReleaseControlLock(this);
        pending = false;
        if (storyAdapter != null) storyAdapter.onHospitalRequested.RemoveListener(HospitalRequested);
        if (sequence != null)
        {
            sequence.onCancelled.RemoveListener(Cancelled);
            sequence.onImpact.RemoveListener(HoldImpactFrame);
            sequence.sequence.director.played -= OriginalTimelineStarted;
            if (sequence.Active) sequence.Cancel();
        }
        Restore();
    }
}
