using UnityEngine;
using UnityEngine.UI;

/// <summary>기존 눈꺼풀 Image의 안쪽 경계를 휘게 해 가운데가 가장 늦게 닫히도록 한다.</summary>
[RequireComponent(typeof(Image)), DisallowMultipleComponent]
public sealed class Page2EyelidShape : BaseMeshEffect
{
    private bool isConfigured;
    private bool isUpper;
    private float closure;

    public void SetClosure(bool upper, float value)
    {
        if (!isConfigured)
        {
            // 전체 화면을 기준으로 곡선을 그린다. 움직이는 사각형의 높이에 곡률을 묶지 않는다.
            RectTransform lid = graphic.rectTransform;
            lid.anchorMin = Vector2.zero;
            lid.anchorMax = Vector2.one;
            lid.offsetMin = lid.offsetMax = Vector2.zero;
            isUpper = upper;
            isConfigured = true;
        }

        if (closure == value) return;
        closure = value;
        graphic.SetVerticesDirty();
    }

    public override void ModifyMesh(VertexHelper mesh)
    {
        if (!IsActive()) return;

        mesh.Clear();
        Rect rect = graphic.rectTransform.rect;
        if (!isConfigured || closure <= 0f || rect.width <= 0f || rect.height <= 0f) return;

        float direction = isUpper ? -1f : 1f;
        float outer = isUpper ? rect.yMax : rect.yMin;
        float fullyClosedDepth = isUpper ? 1f - Page2ConsciousnessFade.ClosedSeam : Page2ConsciousnessFade.ClosedSeam;
        float arcDepth = isUpper ? .24f : .17f;
        float opening = 1f - closure;
        float feather = rect.height * .012f * Mathf.Min(1f, opening * 12f);
        // 곡선은 처음에 화면 바깥에 있다. 양 끝부터 들어오고 마지막에 두 곡선이 같은 위치에서 만난다.
        float overlap = Mathf.InverseLerp(.997f, 1f, closure) * 1.5f;
        Color32 opaque = graphic.color;
        Color32 clear = opaque;
        clear.a = 0;

        const int segments = 48;
        for (int i = 0; i <= segments; i++)
        {
            float u = (float)i / segments;
            float fromCenter = u * 2f - 1f;
            float x = Mathf.Lerp(rect.xMin, rect.xMax, u);
            float openDepth = -.012f - arcDepth * (1f - fromCenter * fromCenter);
            float depth = (closure * fullyClosedDepth + opening * openDepth) * rect.height + overlap;
            float solidDepth = Mathf.Max(0f, depth);
            float softDepth = Mathf.Max(0f, depth + feather);
            mesh.AddVert(new Vector3(x, outer), opaque, Vector2.zero);
            mesh.AddVert(new Vector3(x, outer + direction * solidDepth), opaque, Vector2.zero);
            mesh.AddVert(new Vector3(x, outer + direction * softDepth), clear, Vector2.zero);
            if (i == 0) continue;

            int left = (i - 1) * 3;
            for (int band = 0; band < 2; band++)
            {
                int a = left + band;
                mesh.AddTriangle(a, a + 1, a + 3);
                mesh.AddTriangle(a + 1, a + 4, a + 3);
            }
        }
    }
}
