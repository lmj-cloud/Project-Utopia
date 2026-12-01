using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Page2 자유 이동 중 링 바닥 원, 화살표와 플레이어의 점선을 그린다.</summary>
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public sealed class Page2RingGuide : MonoBehaviour
{
    [SerializeField] private Page2ArenaEntrance entrance;
    [SerializeField] private Transform player;
    [SerializeField] private Camera outputCamera;
    [SerializeField, Min(.2f)] private float circleRadius = .83f;
    [SerializeField, Min(.2f)] private float arrowHeight = 1.75f;
    [SerializeField, Min(.2f)] private float dotSpacing = .55f;
    [SerializeField] private LayerMask groundLayers = 1;

    private static readonly Color32 White = new Color32(255, 255, 255, 255);
    private static readonly Color32 Outline = new Color32(16, 21, 30, 255);
    private static readonly Vector2[] Arrow =
    {
        new Vector2(-.23f, .57f), new Vector2(.23f, .57f), new Vector2(.23f, .04f),
        new Vector2(.60f, .04f), new Vector2(0f, -.61f), new Vector2(-.60f, .04f),
        new Vector2(-.23f, .04f)
    };

    private readonly List<Vector3> vertices = new List<Vector3>(2304);
    private readonly List<Color32> colors = new List<Color32>(2304);
    private readonly List<int> triangles = new List<int>(6400);
    private Mesh mesh;
    private MeshRenderer guideRenderer;
    private Vector3 previousPlayerPosition;
    private Vector3 previousCameraPosition;

    private void Awake()
    {
        guideRenderer = GetComponent<MeshRenderer>();
        guideRenderer.enabled = false;
        mesh = new Mesh { name = "Page2 Ring Guide" };
        mesh.MarkDynamic();
        GetComponent<MeshFilter>().sharedMesh = mesh;
    }

    private void LateUpdate()
    {
        bool isVisible = entrance != null && entrance.isActiveAndEnabled && entrance.AwaitingRing &&
            !entrance.IsRunning && player != null && outputCamera != null;
        bool wasVisible = guideRenderer.enabled;
        guideRenderer.enabled = isVisible;
        if (!isVisible) return;

        Vector3 playerPosition = player.position;
        Vector3 cameraPosition = outputCamera.transform.position;
        if (wasVisible && (playerPosition - previousPlayerPosition).sqrMagnitude < .0004f &&
            (cameraPosition - previousCameraPosition).sqrMagnitude < .0025f) return;

        previousPlayerPosition = playerPosition;
        previousCameraPosition = cameraPosition;
        BuildGuide(playerPosition, cameraPosition);
    }

    private void BuildGuide(Vector3 playerPosition, Vector3 cameraPosition)
    {
        vertices.Clear();
        colors.Clear();
        triangles.Clear();

        Vector3 target = transform.position;
        Vector3 floor = target + Vector3.up * .05f;
        AddRing(floor, circleRadius - .18f, circleRadius + .04f, 48, Outline);
        AddRing(floor + Vector3.up * .006f, circleRadius - .13f, circleRadius - .01f, 48, White);

        // 통로와 링 앞 바닥 높이가 조금 달라 각 점을 실제 바닥에 붙인다.
        Vector3 toPlayer = Vector3.ProjectOnPlane(playerPosition - target, Vector3.up);
        Vector3 pathDirection = toPlayer.normalized;
        float start = circleRadius + .30f;
        float end = toPlayer.magnitude - .70f;
        for (float distance = start; distance < end && distance < 36f; distance += dotSpacing)
        {
            Vector3 origin = target + pathDirection * distance + Vector3.up * .76f;
            if (!Physics.Raycast(origin, Vector3.down, out RaycastHit hit, 1.35f, groundLayers,
                    QueryTriggerInteraction.Ignore) || hit.normal.y < .8f) continue;
            AddDot(hit.point + Vector3.up * .041f);
        }

        Vector3 arrowCenter = target + Vector3.up * arrowHeight;
        Vector3 facing = Vector3.ProjectOnPlane(cameraPosition - arrowCenter, Vector3.up).normalized;
        if (facing.sqrMagnitude < .001f) facing = -transform.forward;
        Vector3 right = Vector3.Cross(Vector3.up, facing);
        AddArrow(arrowCenter, right);

        mesh.Clear();
        mesh.SetVertices(vertices);
        mesh.SetColors(colors);
        mesh.SetTriangles(triangles, 0);
    }

    private void AddRing(Vector3 center, float inner, float outer, int segments, Color32 color)
    {
        int start = vertices.Count;
        for (int i = 0; i <= segments; i++)
        {
            float angle = i * (2f * Mathf.PI / segments);
            Vector3 direction = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            AddVertex(center + direction * outer, color);
            AddVertex(center + direction * inner, color);
            if (i == 0) continue;
            int corner = start + (i - 1) * 2;
            AddTriangle(corner, corner + 1, corner + 2);
            AddTriangle(corner + 1, corner + 3, corner + 2);
        }
    }

    private void AddDot(Vector3 center)
    {
        int start = vertices.Count;
        AddVertex(center, White);
        const float radius = .038f;
        const int segments = 12;
        for (int i = 0; i < segments; i++)
        {
            float angle = i * (2f * Mathf.PI / segments);
            AddVertex(center + new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius), White);
            AddTriangle(start, start + 1 + i, start + 1 + (i + 1) % segments);
        }
    }

    private void AddArrow(Vector3 center, Vector3 right)
    {
        int start = vertices.Count;
        const float size = .88f;
        foreach (Vector2 point in Arrow)
            AddVertex(center + (right * point.x + Vector3.up * point.y) * size, White);
        AddTriangle(start, start + 1, start + 2);
        AddTriangle(start, start + 2, start + 6);
        AddTriangle(start + 5, start + 3, start + 4);
    }

    private void AddVertex(Vector3 position, Color32 color)
    {
        vertices.Add(transform.InverseTransformPoint(position));
        colors.Add(color);
    }

    private void AddTriangle(int a, int b, int c)
    {
        triangles.Add(a);
        triangles.Add(b);
        triangles.Add(c);
    }

    private void OnDisable()
    {
        if (guideRenderer != null) guideRenderer.enabled = false;
    }

    private void OnDestroy()
    {
        if (mesh != null) Destroy(mesh);
    }
}
