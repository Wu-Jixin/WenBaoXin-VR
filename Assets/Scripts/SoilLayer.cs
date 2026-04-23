using System.Collections;
using UnityEngine;

public class SoilLayer : MonoBehaviour, IInteractable
{
    // ================= 土层类型枚举 =================
    public enum SoilType
    {
        TopSoil,    // 表层（铲子）
        SoftSoil,   // 松土（铲子/刷子）
        HardSoil,   // 硬土（铲子）
        Fine,       // 精细层（刷子）
        Artifact    // 文物层（扫描仪）
    }

    [Header("层级信息")]
    public int layerIndex;
    public bool isUnlocked = false;

    [Header("土层类型")]
    public SoilType soilType = SoilType.TopSoil;

    [Header("层级连接")]
    public SoilLayer nextLayer;

    [Header("设置")]
    public float removeDelay = 0.3f;
    public float playerLift = 0.15f;

    private Collider col;
    private bool isDigging = false;

    void Start()
    {
        col = GetComponent<Collider>();

        if (col != null)
        {
            col.enabled = isUnlocked;
        }
    }

    // ================= 实现 IInteractable 接口 =================
    public void Interact(ToolSystem.ToolType toolType)
    {
        OnDig(toolType);
    }

    // ================= 工具判断核心方法 =================
    public bool CanUseTool(ToolSystem.ToolType tool)
    {
        switch (soilType)
        {
            case SoilType.TopSoil:
                return tool == ToolSystem.ToolType.Trowel
                    || tool == ToolSystem.ToolType.Shovel;

            case SoilType.SoftSoil:
                return tool == ToolSystem.ToolType.Shovel
                    || tool == ToolSystem.ToolType.Trowel
                    || tool == ToolSystem.ToolType.Brush;

            case SoilType.HardSoil:
                return tool == ToolSystem.ToolType.Shovel;

            case SoilType.Fine:
                return tool == ToolSystem.ToolType.Brush;

            case SoilType.Artifact:
                return tool == ToolSystem.ToolType.Scanner;

            default:
                return false;
        }
    }

    // ================= 获取推荐工具提示 =================
    public string GetRecommendedToolTip()
    {
        switch (soilType)
        {
            case SoilType.TopSoil:
                return "需要【手铲】或【铁锹】挖掘";
            case SoilType.SoftSoil:
                return "可使用【手铲/铁锹】或【毛刷】";
            case SoilType.HardSoil:
                return "需要【铁锹】";
            case SoilType.Fine:
                return "需要【毛刷】精细清理";
            case SoilType.Artifact:
                return "需要【扫描仪】探测";
            default:
                return "未知土层类型";
        }
    }

    // ================= 挖掘入口（接收工具类型参数） =================
    public void OnDig(ToolSystem.ToolType toolType)
    {
        // ==============================
        // ⭐ 限制 TopSoil 必须先划线+探测
        // ==============================
        if (soilType == SoilType.TopSoil)
        {
            TopSoilController topSoil = GetComponent<TopSoilController>();

            if (topSoil != null && !topSoil.allowDig)
            {
                Debug.Log("❌ 未满足挖掘条件");

                if (UIManager.Instance != null)
                {
                    UIManager.Instance.ShowGuidance("请先划线并使用洛阳铲探测");
                }

                return;
            }
        }

        // 防止重复挖掘
        if (isDigging)
        {
            return;
        }

        // 1️⃣ 未解锁检查
        if (!isUnlocked)
        {
            ShowGuidance("⚠️ 该土层尚未解锁，请先挖掘上层", 5f);
            return;
        }

        // 2️⃣ 工具类型检查（使用传入的参数）
        if (!CanUseTool(toolType))
        {
            string tip = $"❌ {GetRecommendedToolTip()}";
            ShowGuidance(tip, 5f);
            PlaySound(false);
            return;
        }

        // 4️⃣ 成功挖掘
        Debug.Log($"✅ 挖掘土层 [{layerIndex}]：{gameObject.name}，使用工具：{toolType}");

        PlaySound(true);
        StartCoroutine(DigRoutine());
    }

    // ================= 挖掘协程 =================
    IEnumerator DigRoutine()
    {
        isDigging = true;

        if (nextLayer != null)
        {
            nextLayer.Unlock();
            Debug.Log($"🔓 解锁下一层：{nextLayer.gameObject.name}");
        }

        LiftPlayer();
        PlayDigEffect();

        yield return new WaitForSeconds(removeDelay);

        gameObject.SetActive(false);
        isDigging = false;

        Debug.Log($"🗑️ 土层已移除：{gameObject.name}");
    }

    // ================= 解锁土层 =================
    public void Unlock()
    {
        if (isUnlocked) return;

        isUnlocked = true;

        if (col == null)
            col = GetComponent<Collider>();

        if (col != null)
        {
            col.enabled = true;
        }

        Debug.Log($"🔓 解锁土层：{gameObject.name} (类型：{soilType})");
        PlayUnlockEffect();
    }

    // ================= 防掉落 =================
    void LiftPlayer()
    {
        GameObject player = GameObject.FindWithTag("Player");

        if (player != null)
        {
            player.transform.position += Vector3.up * playerLift;
            Debug.Log($"⬆️ 抬高玩家 {playerLift} 单位");
        }
    }

    // ================= UI提示 =================
    void ShowGuidance(string message, float duration)
    {
        if (UIManager.Instance != null)
        {
            UIManager.Instance.ShowGuidance(message, duration);
        }
        else
        {
            Debug.Log($"[提示] {message}");
        }
    }

    // ================= 音效 =================
    void PlaySound(bool success)
    {
        AudioSource audio = GetComponent<AudioSource>();
        // 如果有音效组件，可以播放不同音效
    }

    // ================= 特效 =================
    void PlayDigEffect()
    {
        ParticleSystem ps = GetComponentInChildren<ParticleSystem>();
        if (ps != null)
        {
            ps.Play();
        }
    }

    void PlayUnlockEffect()
    {
        // 解锁时的视觉效果
    }

    // ================= 调试辅助 =================
    [ContextMenu("测试挖掘")]
    void TestDig()
    {
        ToolSystem toolSystem = FindObjectOfType<ToolSystem>();
        ToolSystem.ToolType currentTool = toolSystem != null ? toolSystem.GetCurrentToolType() : ToolSystem.ToolType.None;
        Debug.Log($"🧪 测试挖掘：{gameObject.name} (解锁:{isUnlocked}, 类型:{soilType})");
        OnDig(currentTool);
    }
    // ================= 兼容旧调用的无参数版本 =================
    public void OnDig()
    {
        // 获取当前工具类型
        ToolSystem toolSystem = FindObjectOfType<ToolSystem>();
        ToolSystem.ToolType currentTool = toolSystem != null ? toolSystem.GetCurrentToolType() : ToolSystem.ToolType.None;

        OnDig(currentTool);
    }
}