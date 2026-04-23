using UnityEngine;
using System.Collections.Generic;

public class MarkingSystem : MonoBehaviour
{
    public LineRenderer linePrefab;

    private LineRenderer currentLine;
    private List<Vector3> points = new List<Vector3>();

    public bool isActive = false; // 是否启用（由ToolSystem控制）

    public Transform rayOrigin;

    public void OnPress()
    {
        if (!isActive) return;

        UIManager.Instance?.ShowDebug("开始划线"); // ⭐ 加在这里

        StartLine();
    }

    public void OnHold()
    {
        if (!isActive) return;

        UIManager.Instance?.ShowDebug("绘制中"); // ⭐ 加在这里

        Draw();
    }

    public void OnRelease()
    {
        if (!isActive) return;

        UIManager.Instance?.ShowDebug("结束划线"); // （可选）

        EndLine();
    }
    void StartLine()
    {
        currentLine = Instantiate(linePrefab);
        points.Clear();
    }

    void Draw()
    {
        Ray ray = new Ray(rayOrigin.position, rayOrigin.forward);

        if (Physics.Raycast(ray, out RaycastHit hit))
        {
            if (hit.collider.CompareTag("TopSoil"))
            {
                Vector3 point = hit.point;

                // ===== 原有画线逻辑 =====
                if (points.Count == 0 || Vector3.Distance(points[points.Count - 1], point) > 0.05f)
                {
                    points.Add(point);
                    currentLine.positionCount = points.Count;
                    currentLine.SetPositions(points.ToArray());
                }

                // ⭐⭐⭐ 新增：标记为已划线 ⭐⭐⭐
                TopSoilController soil = hit.collider.GetComponent<TopSoilController>();
                if (soil != null && !soil.isMarked)
                {
                    soil.SetMarked();
                }
            }
        }
    }

    public void CreateMark()
    {
        Debug.Log("创建划线");

        // 示例：射线落点生成标记
        Ray ray = new Ray(rayOrigin.position, rayOrigin.forward);
        RaycastHit hit;

        if (Physics.Raycast(ray, out hit))
        {
            GameObject mark = GameObject.CreatePrimitive(PrimitiveType.Quad);
            mark.transform.position = hit.point + hit.normal * 0.01f;
            mark.transform.rotation = Quaternion.LookRotation(hit.normal);
            mark.transform.localScale = Vector3.one * 0.1f;
        }
    }
    void EndLine()
    {
        currentLine = null;
    }
}