using System.Collections;
using Unity.Cinemachine;
using UnityEngine;

/// <summary>시상대와 회상의 두 공간을 완전 암전으로 연결하고 왼손을 같은 구도로 유지한다.</summary>
[DefaultExecutionOrder(-30)]
public sealed class Page2AwardMemory : MonoBehaviour
{
    [SerializeField] private PageTimelineSequence timeline;
    [SerializeField] private PlayerMovement movement;
    [SerializeField] private Animator actor;
    [SerializeField] private Transform podiumSpawn;
    [SerializeField] private Transform memorySpawn;
    [SerializeField] private GameObject battlefield;
    [SerializeField] private CanvasGroup cover;
    [SerializeField] private CinemachineCamera closeUp;
    [SerializeField] private Transform grip;
    [SerializeField] private GameObject silverMedal;
    [SerializeField] private GameObject dogTags;
    [SerializeField] private GameObject boxingAppearance;
    [SerializeField] private GameObject soldierAppearance;
    [SerializeField] private GameplayUI gameplayUI;
    [SerializeField] private CanvasGroup matchHud;
    [SerializeField, Min(0f)] private float zoomStart = 2.5f;
    [SerializeField, Min(.1f)] private float zoomDuration = 2.5f;
    [SerializeField, Min(0f)] private float lowerHandAfter = 8.7f;
    [SerializeField] private float startFov = 55f;
    [SerializeField] private float endFov = 34f;
    [SerializeField] private Vector3 medalHoldPoint = new Vector3(0f, .065f, 0f);
    [SerializeField] private Vector3 dogTagHoldPoint = new Vector3(0f, .056f, 0f);

    private Transform head;
    private Transform shoulder;
    private Transform elbow;
    private Transform hand;
    private Transform indexFinger;
    private Transform littleFinger;
    private Transform[] fingers;
    private Quaternion[] relaxedFingerRotations;
    private bool boxingWasVisible;
    private bool soldierWasVisible;
    private bool isRunning;
    private bool hasSwapped;
    private Vector3 returnPosition;
    private Quaternion returnRotation;
    private float matchHudAlpha;
    public bool Completed { get; private set; }
    public bool IsPlaying => isRunning;
    public bool IsMemory => isRunning && hasSwapped;

    public IEnumerator Play()
    {
        if (isRunning || Completed || !isActiveAndEnabled || timeline == null || movement == null ||
            actor == null || !actor.isHuman || podiumSpawn == null || memorySpawn == null ||
            battlefield == null || cover == null || cover.alpha < .999f || closeUp == null ||
            grip == null || silverMedal == null || dogTags == null) yield break;

        head = actor.GetBoneTransform(HumanBodyBones.Head);
        shoulder = actor.GetBoneTransform(HumanBodyBones.LeftUpperArm);
        elbow = actor.GetBoneTransform(HumanBodyBones.LeftLowerArm);
        hand = actor.GetBoneTransform(HumanBodyBones.LeftHand);
        indexFinger = actor.GetBoneTransform(HumanBodyBones.LeftIndexProximal);
        littleFinger = actor.GetBoneTransform(HumanBodyBones.LeftLittleProximal);
        if (head == null || shoulder == null || elbow == null || hand == null) yield break;
        CacheFingerBones();

        returnPosition = movement.transform.position;
        returnRotation = movement.transform.rotation;
        movement.Teleport(podiumSpawn.position, podiumSpawn.rotation);
        isRunning = true;
        grip.gameObject.SetActive(true);
        if (gameplayUI != null) gameplayUI.AcquireHidden(this);
        if (matchHud != null)
        {
            matchHudAlpha = matchHud.alpha;
            matchHud.alpha = 0f;
        }
        silverMedal.SetActive(true);
        dogTags.SetActive(false);
        yield return timeline.Play();
        Completed = timeline.Completed && hasSwapped && cover.alpha >= .999f;
        ClearPresentation();
    }

    // Timeline의 완전 암전 구간에서만 공간과 이미 쥐고 있던 소품을 바꾼다.
    public void SwapUnderCover()
    {
        if (!isRunning || hasSwapped) return;
        cover.alpha = 1f;
        battlefield.SetActive(true);
        movement.Teleport(memorySpawn.position, memorySpawn.rotation);
        if (boxingAppearance != null && soldierAppearance != null)
        {
            boxingWasVisible = boxingAppearance.activeSelf;
            soldierWasVisible = soldierAppearance.activeSelf;
            boxingAppearance.SetActive(false);
            soldierAppearance.SetActive(true);
        }
        silverMedal.SetActive(false);
        dogTags.SetActive(true);
        hasSwapped = true;
    }

    private void LateUpdate()
    {
        if (!isRunning || !timeline.IsRunning) return;
        float seconds = (float)timeline.Director.time;
        float lower = Smooth(lowerHandAfter, lowerHandAfter + 1.6f, seconds);
        Transform body = movement.transform;
        // 카메라로부터 같은 거리에 왼손을 유지한다. 정면으로 시선을 든 뒤 손을 내린다.
        Vector3 gripPosition = head.position + body.TransformDirection(new Vector3(-.16f, -.32f, .43f));
        BendArm(gripPosition, body, 1f - lower);
        Vector3 eye = head.position + body.forward * .14f + Vector3.up * .02f;
        Vector3 pinch = PoseGrip(eye, 1f - lower);
        Quaternion propRotation = Quaternion.LookRotation(eye - pinch, Vector3.up);
        Vector3 holdPoint = medalHoldPoint;
        if (hasSwapped) holdPoint = dogTagHoldPoint;
        Vector3 propCenter = pinch - propRotation * holdPoint;
        grip.SetPositionAndRotation(propCenter, propRotation);
        Vector3 subject = Vector3.Lerp(propCenter, pinch, .28f);
        Vector3 gaze = subject - eye;
        if (gaze.sqrMagnitude < .0001f) return;
        float zoom = Smooth(zoomStart, zoomStart + zoomDuration, seconds);
        closeUp.transform.SetPositionAndRotation(eye + gaze * (.16f * zoom),
            Quaternion.LookRotation(gaze, Vector3.up));
        var lens = closeUp.Lens;
        lens.FieldOfView = Mathf.Lerp(startFov, endFov, zoom);
        closeUp.Lens = lens;
    }

    private Vector3 PoseGrip(Vector3 eye, float weight)
    {
        Vector3 cameraSide = (eye - hand.position).normalized;
        if (indexFinger == null || littleFinger == null)
            return hand.position + cameraSide * .04f;

        // 손가락 애니메이션이 없는 프레임에서도 이전 프레임의 구부림을 누적하지 않는다.
        if (relaxedFingerRotations == null)
        {
            relaxedFingerRotations = new Quaternion[fingers.Length];
            for (int i = 0; i < fingers.Length; i++)
                if (fingers[i] != null) relaxedFingerRotations[i] = fingers[i].localRotation;
        }
        RestoreFingerPose();

        Vector3 knuckles = (indexFinger.position + littleFinger.position) * .5f;
        Vector3 fingerDirection = (knuckles - hand.position).normalized;
        Vector3 palmNormal = Vector3.Cross(littleFinger.position - indexFinger.position, fingerDirection);
        Vector3 visiblePalm = Quaternion.AngleAxis(-48f, fingerDirection) * cameraSide;
        float turn = Vector3.SignedAngle(palmNormal, visiblePalm, fingerDirection);
        hand.rotation = Quaternion.AngleAxis(turn * weight, fingerDirection) * hand.rotation;

        knuckles = (indexFinger.position + littleFinger.position) * .5f;
        fingerDirection = (knuckles - hand.position).normalized;
        palmNormal = Vector3.Cross(littleFinger.position - indexFinger.position, knuckles - hand.position).normalized;
        if (fingers[0] == null || fingers[1] == null || fingers[2] == null ||
            fingers[4] == null || fingers[5] == null) return knuckles + cameraSide * .02f;

        Vector3 fingerAcross = (indexFinger.position - littleFinger.position).normalized;
        Vector3 pinchTarget = (fingers[0].position + indexFinger.position) * .5f +
            fingerDirection * .024f + palmNormal * .027f;

        // 엄지와 검지를 같은 리본 위치로 가져오고 끝마디 사이에 리본이 놓일 틈을 남긴다.
        SolveFinger(3, pinchTarget + cameraSide * .006f, fingerDirection - palmNormal, weight);
        SolveFinger(0, pinchTarget - cameraSide * .006f, fingerAcross - palmNormal, weight);
        for (int i = 6; i < fingers.Length; i += 3)
        {
            if (fingers[i] == null) continue;
            Vector3 curled = fingers[i].position + fingerDirection * .018f + palmNormal * .039f;
            SolveFinger(i, curled, fingerDirection - palmNormal, weight);
        }

        Vector3 indexTip = Fingertip(fingers[4], fingers[5]);
        Vector3 thumbTip = Fingertip(fingers[1], fingers[2]);
        // 리본과 군번줄 고리의 윗부분을 엄지와 검지 끝 사이에 붙인다.
        return (indexTip + thumbTip) * .5f;
    }

    private void CacheFingerBones()
    {
        var bases = new[]
        {
            HumanBodyBones.LeftThumbProximal, HumanBodyBones.LeftIndexProximal,
            HumanBodyBones.LeftMiddleProximal, HumanBodyBones.LeftRingProximal, HumanBodyBones.LeftLittleProximal
        };
        fingers = new Transform[bases.Length * 3];
        for (int i = 0; i < bases.Length; i++)
            for (int joint = 0; joint < 3; joint++)
                fingers[i * 3 + joint] = actor.GetBoneTransform(bases[i] + joint);
        relaxedFingerRotations = null;
    }

    private void RestoreFingerPose()
    {
        if (relaxedFingerRotations == null) return;
        for (int i = 0; i < fingers.Length; i++)
            if (fingers[i] != null) fingers[i].localRotation = relaxedFingerRotations[i];
    }

    private void SolveFinger(int start, Vector3 goal, Vector3 bendDirection, float weight)
    {
        Transform proximal = fingers[start];
        Transform middle = fingers[start + 1];
        Transform distal = fingers[start + 2];
        if (proximal == null || middle == null || distal == null) return;

        SolveJointPair(proximal, middle, Fingertip(middle, distal), goal, bendDirection, weight);
    }

    private static Vector3 Fingertip(Transform middle, Transform distal)
    {
        return distal.position + (distal.position - middle.position) * .62f;
    }

    private void BendArm(Vector3 goal, Transform body, float weight)
    {
        SolveJointPair(shoulder, elbow, hand.position, goal, -body.right - body.up, weight);
    }

    // 팔꿈치와 손가락에 같은 두 관절 계산을 사용해 뼈 길이를 보존한다.
    private static void SolveJointPair(Transform start, Transform joint, Vector3 tip,
        Vector3 goal, Vector3 bendDirection, float weight)
    {
        if (weight <= 0f) return;
        Vector3 upper = joint.position - start.position;
        Vector3 lower = tip - joint.position;
        float upperLength = upper.magnitude;
        float lowerLength = lower.magnitude;
        Vector3 reach = Vector3.Lerp(tip, goal, weight) - start.position;
        if (upperLength < .001f || lowerLength < .001f || reach.sqrMagnitude < .000001f) return;
        Vector3 axis = reach.normalized;
        float margin = .035f * Mathf.Min(upperLength, lowerLength);
        float length = Mathf.Clamp(reach.magnitude, Mathf.Abs(upperLength - lowerLength) + margin,
            upperLength + lowerLength - margin);
        Vector3 bend = Vector3.ProjectOnPlane(bendDirection, axis).normalized;
        float along = (upperLength * upperLength - lowerLength * lowerLength + length * length) / (2f * length);
        float outwards = Mathf.Sqrt(Mathf.Max(0f, upperLength * upperLength - along * along));
        Vector3 jointTarget = axis * along + bend * outwards;
        Quaternion rotateStart = Quaternion.FromToRotation(upper, jointTarget);
        start.rotation = rotateStart * start.rotation;
        joint.rotation = Quaternion.FromToRotation(rotateStart * lower, start.position + axis * length - joint.position) *
            joint.rotation;
    }

    private static float Smooth(float start, float end, float time)
    {
        return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(start, end, time));
    }

    public void Cancel()
    {
        if (!isRunning) return;
        timeline.Cancel();
        ClearPresentation();
    }

    private void ClearPresentation()
    {
        if (!isRunning) return;
        isRunning = false;
        if (hasSwapped && boxingAppearance != null && soldierAppearance != null)
        {
            soldierAppearance.SetActive(soldierWasVisible);
            boxingAppearance.SetActive(boxingWasVisible);
        }
        hasSwapped = false;
        RestoreFingerPose();
        // 취소나 씬 인계 때는 흔들림 없이 검정 상태에서 공간과 임시 소품을 정리한다.
        cover.alpha = 1f;
        silverMedal.SetActive(false);
        dogTags.SetActive(false);
        grip.gameObject.SetActive(false);
        battlefield.SetActive(false);
        movement.Teleport(returnPosition, returnRotation);
        if (gameplayUI != null) gameplayUI.ReleaseHidden(this);
        if (matchHud != null) matchHud.alpha = matchHudAlpha;
    }

    private void OnDisable()
    {
        Cancel();
    }
}
