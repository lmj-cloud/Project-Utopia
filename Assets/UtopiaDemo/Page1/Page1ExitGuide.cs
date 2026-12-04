using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>현관 앞 바닥을 목적지로 삼아 집 안의 보행 경로만 표시한다.</summary>
[DefaultExecutionOrder(310)]
[RequireComponent(typeof(MeshRenderer), typeof(MeshFilter))]
public sealed class Page1ExitGuide : MonoBehaviour
{
    [SerializeField] private Page1OfficialStory story;
    [SerializeField] private Transform player;
    [SerializeField] private Camera outputCamera;
    [SerializeField] private NavMeshData houseWalkable;
    [SerializeField, Min(.1f)] private float dotSpacing = .28f;
    [SerializeField, Min(.3f)] private float arrowHeight = .84f;
    [SerializeField] private LayerMask floorLayers = 1;

    // Page2 표식의 실루엣과 지름 7.6cm의 점을 같은 vertex-color 재질로 그린다.
    private static readonly Vector2[] Arrow =
    {
        new Vector2(-.23f, .57f), new Vector2(.23f, .57f), new Vector2(.23f, .04f),
        new Vector2(.60f, .04f), new Vector2(0f, -.61f), new Vector2(-.60f, .04f),
        new Vector2(-.23f, .04f)
    };
    private readonly List<Vector3> dots = new List<Vector3>();
    private readonly List<Vector3> vertices = new List<Vector3>();
    private readonly List<Color32> colors = new List<Color32>();
    private readonly List<int> indices = new List<int>();
    private readonly Vector3[] rim = new Vector3[12];
    private NavMeshPath path;
    private NavMeshDataInstance navigation;
    private Mesh mesh;
    private MeshRenderer guideRenderer;
    private Vector3 lastPlayer;
    private Vector3 lastCamera;

    private void Awake()
    {
        path = new NavMeshPath();
        guideRenderer = GetComponent<MeshRenderer>();
        guideRenderer.enabled = false;
        mesh = new Mesh { name = "Page1 Exit Guide" };
        mesh.MarkDynamic();
        GetComponent<MeshFilter>().sharedMesh = mesh;
        for (int i = 0; i < rim.Length; i++)
        {
            float angle = i * 2f * Mathf.PI / rim.Length;
            rim[i] = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * .038f;
        }
    }

    private void LateUpdate()
    {
        if (story == null || !story.CanShowExitGuide || player == null || outputCamera == null || houseWalkable == null)
        {
            HideGuide();
            return;
        }

        if (!navigation.valid) navigation = NavMesh.AddNavMeshData(houseWalkable);
        bool firstFrame = !guideRenderer.enabled;
        bool moved = firstFrame || (player.position - lastPlayer).sqrMagnitude > .0025f;
        Vector3 cameraPosition = outputCamera.transform.position;
        if (!moved && (cameraPosition - lastCamera).sqrMagnitude < .0025f) return;
        if (moved)
        {
            UpdateDots();
            lastPlayer = player.position;
        }
        lastCamera = cameraPosition;
        DrawGuide(cameraPosition);
        guideRenderer.enabled = true;
    }

    private void UpdateDots()
    {
        dots.Clear();
        if (!NavMesh.SamplePosition(player.position, out NavMeshHit start, .85f, NavMesh.AllAreas) ||
            !NavMesh.SamplePosition(transform.position, out NavMeshHit end, .35f, NavMesh.AllAreas) ||
            !NavMesh.CalculatePath(start.position, end.position, NavMesh.AllAreas, path) ||
            path.status != NavMeshPathStatus.PathComplete) return;

        // 코너에서 남은 간격을 다음 구간에 넘겨 문턱과 가구 모서리에서도 점 간격을 유지한다.
        Vector3[] corners = path.corners;
        float next = .40f;
        for (int i = 1; i < corners.Length; i++)
        {
            Vector3 segment = corners[i] - corners[i - 1];
            float length = segment.magnitude;
            if (length < .001f) continue;
            while (next < length)
            {
                Vector3 point = corners[i - 1] + segment * (next / length);
                if (Physics.Raycast(point + Vector3.up * .26f, Vector3.down, out RaycastHit hit,
                    .65f, floorLayers, QueryTriggerInteraction.Ignore) && hit.normal.y > .60f)
                    dots.Add(hit.point + Vector3.up * .035f);
                next += dotSpacing;
            }
            next -= length;
        }
    }

    private void DrawGuide(Vector3 cameraPosition)
    {
        vertices.Clear();
        colors.Clear();
        indices.Clear();
        Vector3 facing = Vector3.ProjectOnPlane(cameraPosition - transform.position, Vector3.up);
        Vector3 right = transform.InverseTransformDirection(Vector3.Cross(Vector3.up, facing.normalized));
        if (right.sqrMagnitude < .001f) right = Vector3.right;
        foreach (Vector2 point in Arrow)
            AddVertex(Vector3.up * arrowHeight + (right * point.x + Vector3.up * point.y) * .78f);
        AddTriangle(0, 1, 2);
        AddTriangle(0, 2, 6);
        AddTriangle(5, 3, 4);

        foreach (Vector3 dot in dots)
        {
            int center = vertices.Count;
            Vector3 local = transform.InverseTransformPoint(dot);
            AddVertex(local);
            for (int j = 0; j < rim.Length; j++)
            {
                AddVertex(local + rim[j]);
                AddTriangle(center, center + 1 + j, center + 1 + (j + 1) % rim.Length);
            }
        }
        mesh.Clear();
        mesh.SetVertices(vertices);
        mesh.SetColors(colors);
        mesh.SetTriangles(indices, 0);
    }

    private void AddVertex(Vector3 vertex)
    {
        vertices.Add(vertex);
        colors.Add(new Color32(255, 255, 255, 255));
    }

    private void AddTriangle(int a, int b, int c)
    {
        indices.Add(a);
        indices.Add(b);
        indices.Add(c);
    }

    private void HideGuide()
    {
        if (guideRenderer != null) guideRenderer.enabled = false;
        if (navigation.valid) navigation.Remove();
    }

    private void OnDisable()
    {
        HideGuide();
    }

    private void OnDestroy()
    {
        if (mesh != null) Destroy(mesh);
    }
}
