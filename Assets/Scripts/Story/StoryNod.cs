using System.Collections;
using UnityEngine;

/// <summary>기존 포즈 위에서 짧게 시선을 돌리고 고개를 끄덕이는 무대사 동작이다.</summary>
internal sealed class StoryNod
{
    private Transform head;
    private Transform facing;
    private float start;
    private float duration;
    private float glanceDegrees;
    private bool hasWritten;
    private Quaternion original;
    private Quaternion written;

    public IEnumerator Play(Animator actor, float glance = 0f)
    {
        Clear();
        if (actor != null && actor.isHuman)
        {
            head = actor.GetBoneTransform(HumanBodyBones.Head);
            facing = actor.transform;
        }
        glanceDegrees = glance;
        duration = Mathf.Approximately(glanceDegrees, 0f) ? .42f : 1.05f;
        start = Time.unscaledTime;
        yield return new WaitForSecondsRealtime(duration);
        Clear();
    }

    public void Apply()
    {
        if (head == null || facing == null || head.parent == null) return;
        RestoreIfUnchanged();
        float progress = Mathf.Clamp01((Time.unscaledTime - start) / duration);
        float turn = Mathf.Sin(Mathf.PI * progress) * glanceDegrees;
        float nodTime = Mathf.InverseLerp(Mathf.Approximately(glanceDegrees, 0f) ? 0f : .40f, 1f, progress);
        float tilt = Mathf.Sin(Mathf.PI * nodTime) * 9f;
        Vector3 up = head.parent.InverseTransformDirection(facing.up);
        Vector3 right = head.parent.InverseTransformDirection(facing.right);
        original = head.localRotation;
        written = Quaternion.AngleAxis(turn, up) * Quaternion.AngleAxis(tilt, right) * original;
        head.localRotation = written;
        hasWritten = true;
    }

    private void RestoreIfUnchanged()
    {
        // Timeline 또는 Animator가 이 프레임에 새 자세를 썼으면 그 자세를 기준으로 사용한다.
        if (hasWritten && head != null && Quaternion.Angle(head.localRotation, written) < .05f)
            head.localRotation = original;
        hasWritten = false;
    }

    public void Clear()
    {
        RestoreIfUnchanged();
        head = null;
        facing = null;
    }
}
