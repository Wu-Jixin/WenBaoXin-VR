using UnityEngine;

public class ProbeSystem : MonoBehaviour
{
    [Header("状态")]
    public bool isActive = false;

    [Header("射线")]
    public Transform rayOrigin;
    public float maxDistance = 5f;

    [Header("探孔设置")]
    public GameObject holePrefab;

    private int probeCount = 0;

    // ================= 对外调用（由 ToolSystem 调用） =================
    public void DoProbe()
    {
        if (!isActive)
        {
            Debug.Log("探孔未激活");
            return;
        }

        if (rayOrigin == null)
        {
            Debug.LogError("ProbeSystem：rayOrigin 未设置！");
            return;
        }

        Debug.Log("执行探孔");

        Ray ray = new Ray(rayOrigin.position, rayOrigin.forward);

        if (Physics.Raycast(ray, out RaycastHit hit, maxDistance))
        {
            Debug.Log("探孔命中：" + hit.collider.name);

            // ✅ 只允许表层土响应
            if (!hit.collider.CompareTag("TopSoil"))
            {
                Debug.Log("不是表层土，探孔无效");
                return;
            }

            CreateHole(hit);
            DetectResult(hit);

            // ✅ 标记为已探测
            TopSoilController soil = hit.collider.GetComponent<TopSoilController>();
            if (soil != null)
            {
                soil.SetProbed();
            }
        }
        else
        {
            Debug.Log("探孔未命中");
        }
    }

    // ================= 生成探孔 =================
    void CreateHole(RaycastHit hit)
    {
        probeCount++;

        Vector3 pos = hit.point;
        pos.y -= 0.02f;

        GameObject hole;

        if (holePrefab != null)
        {
            hole = Instantiate(holePrefab, pos, Quaternion.identity);
        }
        else
        {
            // 没预制体就用默认球体
            hole = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            hole.transform.position = pos;
            hole.transform.localScale = Vector3.one * 0.05f;
        }

        hole.name = "ProbeHole_" + probeCount;

        // ================= 编号 =================
        GameObject textObj = new GameObject("Label");
        textObj.transform.SetParent(hole.transform);
        textObj.transform.localPosition = new Vector3(0, 0.1f, 0);

        TextMesh text = textObj.AddComponent<TextMesh>();
        text.text = probeCount.ToString();
        text.characterSize = 0.05f;
        text.fontSize = 50;
        text.anchor = TextAnchor.MiddleCenter;
        text.alignment = TextAlignment.Center;
    }

    // ================= 探测逻辑 =================
    void DetectResult(RaycastHit hit)
    {
        float radius = 0.5f;

        Collider[] hits = Physics.OverlapSphere(hit.point, radius);

        bool foundArtifact = false;

        foreach (var col in hits)
        {
            if (col.CompareTag("Artifact"))
            {
                foundArtifact = true;
                break;
            }
        }

        string resultText = foundArtifact
            ? "探测结果：疑似文物"
            : "探测结果：正常土层";

        if (UIManager.Instance != null)
        {
            UIManager.Instance.ShowGuidance(resultText);
        }
        else
        {
            Debug.Log(resultText);
        }
    }

    // ================= 让编号始终朝向相机 =================
    void LateUpdate()
    {
        if (Camera.main == null) return;

        foreach (TextMesh t in FindObjectsOfType<TextMesh>())
        {
            t.transform.rotation = Camera.main.transform.rotation;
        }
    }
}