using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.Playables;

/// <summary>Page3에서 손에 든 메달과 군번줄을 이어 보여 주는 1인칭 클로즈업.</summary>
[DefaultExecutionOrder(-30)]
[RequireComponent(typeof(CinemachineCamera))]
public sealed class Page3MedalFocus : MonoBehaviour
{
    [SerializeField] private PlayableDirector director;
    [SerializeField] private Transform head;
    [SerializeField] private Transform medal;
    [SerializeField] private Transform playerRoot;
    [SerializeField] private Vector3 medalCenterLocal;
    [SerializeField] private Renderer dogTags;
    [SerializeField] private CinemachineCamera memoryView;
    [SerializeField, Min(0f)] private float dogTagStart = 7.5f;
    [SerializeField, Min(0f)] private float dogTagHold = .6f;
    [SerializeField, Min(.1f)] private float dogTagRelease = 1.35f;
    [SerializeField, Min(0f)] private float zoomStart = 3f;
    [SerializeField, Min(.1f)] private float zoomDuration = 2.5f;
    [SerializeField, Range(25f, 90f)] private float startFov = 55f;
    [SerializeField, Range(20f, 70f)] private float endFov = 34f;
    private CinemachineCamera shot;

    private void Awake()
    {
        shot = GetComponent<CinemachineCamera>();
    }

    private void LateUpdate()
    {
        if (director == null || head == null || medal == null || playerRoot == null || shot == null) return;
        float time = (float)director.time;
        if (time < zoomStart - .12f) return;
        if (time >= dogTagStart)
        {
            if (dogTags != null && memoryView != null && time <= dogTagStart + dogTagHold + dogTagRelease + .12f)
                UpdateDogTagShot(time);
            return;
        }

        Vector3 subject = medal.TransformPoint(medalCenterLocal);
        Vector3 eye = head.position + playerRoot.forward * .13f + Vector3.up * .035f;
        Vector3 gaze = subject - eye;
        if (gaze.sqrMagnitude < .0001f) return;

        // 시선 중앙을 메달에 고정한 상태에서 렌즈와 거리만 완만하게 좁힌다.
        float progress = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(zoomStart, zoomStart + zoomDuration, time));
        SetShot(eye + gaze * (.16f * progress), Quaternion.LookRotation(gaze, Vector3.up), Mathf.Lerp(startFov, endFov, progress));
    }

    private void UpdateDogTagShot(float time)
    {
        Transform memoryEye = memoryView.transform;
        Vector3 gaze = dogTags.bounds.center - memoryEye.position;
        if (gaze.sqrMagnitude < .0001f) return;

        // 암전에서 이어지는 확대를 유지한 뒤 기존 환각 카메라와 위치·회전·렌즈를 맞춘다.
        float releaseStart = dogTagStart + dogTagHold;
        float release = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(releaseStart, releaseStart + dogTagRelease, time));
        SetShot(
            memoryEye.position + gaze * (.16f * (1f - release)),
            Quaternion.Slerp(Quaternion.LookRotation(gaze, Vector3.up), memoryEye.rotation, release),
            Mathf.Lerp(endFov, memoryView.Lens.FieldOfView, release));
    }

    private void SetShot(Vector3 position, Quaternion rotation, float fieldOfView)
    {
        transform.SetPositionAndRotation(position, rotation);
        var lens = shot.Lens;
        lens.FieldOfView = fieldOfView;
        shot.Lens = lens;
    }
}
