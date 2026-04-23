using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;

public class ToolSystem : MonoBehaviour
{
    [Header("考古扩展系统")]
    public MarkingSystem markingSystem;
    public ProbeSystem probeSystem;
    public Transform rayOrigin;
    public float rayDistance = 10f;

    // ========== 工具类型枚举 ==========
    public enum ToolType
    {
        None,       // 无工具
        Shovel,     // 铁锹
        Brush,      // 毛刷
        Scanner,    // 扫描仪（如果需要）
        Marker,     // 划线工具
        Probe,      // 探孔工具/洛阳铲
        Trowel      // 手铲
    }

    [System.Serializable]
    public class Tool
    {
        public string toolName;
        public GameObject toolPrefab;    // 工具模型预制体
        public Sprite toolIcon;          // UI图标
        public float damageRadius = 0.2f; // 破坏半径
        public float damageForce = 10f;  // 破坏力度
        public KeyCode hotkey;           // 快捷键
        public ToolType toolType = ToolType.None;
    }

    [Header("工具列表")]
    public List<Tool> tools = new List<Tool>();

    [Header("工具挂载点")]
    [SerializeField] private Transform toolHolder;

    [Header("UI管理器")]
    [SerializeField] private UIManager uiManager;

    [Header("调试设置")]
    [SerializeField] private bool debugMode = true;

    // ========== XR Input 新配置 ==========
    [Header("XR Input")]
    public InputActionReference rightStick;
    public InputActionReference triggerAction;

    [Header("XR右手控制器")]
    public Transform rightHandTransform;

    [Header("XR工具切换")]
    public UnityEngine.InputSystem.InputActionReference switchAction;

    [Header("XR右手追踪")]
    public UnityEngine.XR.XRNode rightHandNode = UnityEngine.XR.XRNode.RightHand;

    // ========== 动画相关 ==========
    [Header("工具动画")]
    public Animator toolAnimator;
    public string useTriggerName = "Use"; // Animator里的Trigger

    private Vector3 lastHandPos;
    private Vector3 handVelocity;

    // 当前工具状态
    private int currentToolIndex = 0;
    private GameObject currentToolInstance;
    private Vector3 originalToolScale = Vector3.one;

    private float swingCooldown = 0.4f;
    private float lastSwingTime;

    // ========== 工具切换冷却 ==========
    private float switchCooldown = 0.3f;
    private float lastSwitchTime = 0f;

    // ========== 持续按压状态（划线用） ==========
    private bool isHolding = false;

    // 当前工具类型（供其他系统访问）
    public ToolType currentToolType = ToolType.None;

    // 事件：工具切换时触发
    public delegate void ToolSwitchedHandler(Tool newTool);
    public event ToolSwitchedHandler OnToolSwitched;

    void OnEnable()
    {
        if (triggerAction != null && triggerAction.action != null)
        {
            triggerAction.action.Enable();
            triggerAction.action.started += OnTriggerDown;
            triggerAction.action.canceled += OnTriggerUp;
        }

        if (rightStick != null && rightStick.action != null)
        {
            rightStick.action.Enable();
            rightStick.action.performed += OnRightStick;
        }

        if (switchAction != null && switchAction.action != null)
        {
            switchAction.action.Enable();
        }
    }

    void OnDisable()
    {
        if (triggerAction != null && triggerAction.action != null)
        {
            triggerAction.action.started -= OnTriggerDown;
            triggerAction.action.canceled -= OnTriggerUp;
        }

        if (rightStick != null && rightStick.action != null)
        {
            rightStick.action.performed -= OnRightStick;
        }
    }

    void Start()
    {
        InitializeToolSystem();

        if (debugMode)
        {
            Debug.Log("=== 工具系统初始化 ===");
            Debug.Log($"工具数量: {tools.Count}");
            Debug.Log($"当前工具索引: {currentToolIndex}");
        }

        if (switchAction != null && switchAction.action != null)
        {
            switchAction.action.performed += ctx =>
            {
                Vector2 v = ctx.ReadValue<Vector2>();
                if (v.y > 0.5f)
                {
                    SwitchTool(-1);
                }
                else if (v.y < -0.5f)
                {
                    SwitchTool(1);
                }
            };
        }
    }

    void Update()
    {
        // ⭐ 按住扳机时（你已有 isHolding）
        if (isHolding)
        {
            Ray ray = new Ray(rayOrigin.position, rayOrigin.forward);

            RaycastHit hit;
            if (Physics.Raycast(ray, out hit, 10f))
            {
                // ⭐ 找到土层（不管挂在哪层）
                SoilLayer soil = hit.collider.GetComponentInParent<SoilLayer>();

                if (soil != null)
                {
                    Debug.Log("命中土层：" + soil.name);

                    // 💥 最暴力：直接删除
                    Destroy(soil.gameObject);

                    // 👉 防止一帧删多个（可选）
                    isHolding = false;
                }
            }
        }
    }

    // ========== 扳机按下 = 使用工具 + 动画 ==========
    void OnTriggerDown(InputAction.CallbackContext ctx)
    {
        isHolding = true;

        ToolType type = GetCurrentToolType();

        if (type == ToolType.Marker && markingSystem != null)
        {
            markingSystem.OnPress();
        }

        if (type == ToolType.Probe && probeSystem != null)
        {
            probeSystem.DoProbe();
        }

        UseCurrentTool();
    }


    // ========== 扳机抬起 ==========
    void OnTriggerUp(InputAction.CallbackContext ctx)
    {
        isHolding = false;

        if (GetCurrentToolType() == ToolType.Marker && markingSystem != null)
        {
            markingSystem.OnRelease();
        }
    }

    // ========== 右摇杆 = 切换工具 ==========
    void OnRightStick(InputAction.CallbackContext ctx)
    {
        if (Time.time - lastSwitchTime < switchCooldown) return;

        Vector2 axis = ctx.ReadValue<Vector2>();

        if (axis.x > 0.6f)
        {
            NextTool();
            lastSwitchTime = Time.time;
        }
        else if (axis.x < -0.6f)
        {
            PreviousTool();
            lastSwitchTime = Time.time;
        }
    }

    void NextTool()
    {
        SwitchTool(1);
        if (debugMode)
            Debug.Log("右摇杆右推: 切换到下一个工具");
    }

    void PreviousTool()
    {
        SwitchTool(-1);
        if (debugMode)
            Debug.Log("右摇杆左推: 切换到上一个工具");
    }

    void DetectSwing()
    {
        float speed = handVelocity.magnitude;
        float swingThreshold = 1.2f;

        if (speed > swingThreshold)
        {
            OnSwingDetected();
        }
    }

    void OnSwingDetected()
    {
        if (Time.time - lastSwingTime < swingCooldown)
            return;

        lastSwingTime = Time.time;

        if (currentToolInstance == null) return;

        UseCurrentTool();

        Debug.Log("🔥 挥动触发成功（已加冷却）");
    }

    void InitializeToolSystem()
    {
        if (Camera.main == null)
        {
            Debug.LogError("❌ 场景中没有主摄像机！请添加Main Camera");
            return;
        }

        if (toolHolder == null)
        {
            CreateToolHolder();
        }

        if (uiManager == null)
        {
            uiManager = FindObjectOfType<UIManager>();
            if (uiManager == null && debugMode)
            {
                Debug.LogWarning("⚠️ 场景中未找到UIManager，UI更新功能将不可用");
            }
        }

        if (tools.Count == 0 && debugMode)
        {
            Debug.LogWarning("⚠️ 工具列表为空，请添加工具或使用'一键配置所有工具'");
        }

        if (tools.Count > 0)
        {
            EquipTool(currentToolIndex);
        }
        else
        {
            Debug.LogError("❌ 没有可用的工具，无法初始化");
        }
    }

    void CreateToolHolder()
    {
        GameObject holderObj = new GameObject("ToolHolder");
        toolHolder = holderObj.transform;

        if (rightHandTransform != null)
        {
            toolHolder.SetParent(rightHandTransform);
            toolHolder.localPosition = Vector3.zero;
            toolHolder.localRotation = Quaternion.identity;
            toolHolder.localScale = Vector3.one;
        }
        else if (Camera.main != null)
        {
            toolHolder.SetParent(Camera.main.transform);
            toolHolder.localPosition = new Vector3(0.3f, -0.2f, 0.5f);
            toolHolder.localRotation = Quaternion.identity;
            toolHolder.localScale = Vector3.one;
        }
        else
        {
            toolHolder.SetParent(transform);
            toolHolder.localPosition = Vector3.zero;
        }

        if (debugMode)
            Debug.Log($"✅ 创建工具挂载点: {toolHolder.name}");
    }

    void HandleToolSwitching()
    {
        float scroll = Input.GetAxis("Mouse ScrollWheel");
        if (scroll != 0)
        {
            int direction = scroll > 0 ? -1 : 1;
            SwitchTool(direction);
            if (debugMode)
                Debug.Log($"鼠标滚轮切换: scroll={scroll}, direction={direction}");
        }

        for (int i = 0; i < tools.Count; i++)
        {
            if (Input.GetKeyDown(tools[i].hotkey))
            {
                EquipTool(i);
                if (debugMode)
                    Debug.Log($"快捷键切换: 按下了 {tools[i].hotkey} -> 工具{i}");
                break;
            }
        }

        if (Input.GetKeyDown(KeyCode.Q))
        {
            SwitchTool(-1);
            if (debugMode)
                Debug.Log("Q键按下: 切换到上一个工具");
        }

        if (Input.GetKeyDown(KeyCode.Tab))
        {
            SwitchTool(1);
            if (debugMode)
                Debug.Log("Tab键按下: 切换到下一个工具");
        }
    }

    public GameObject tutorialUI;

    void TriggerToolFunction()
    {
        switch (currentToolType)
        {
            case ToolType.Shovel:
            case ToolType.Trowel:
                DoDig();
                break;
            case ToolType.Marker:
                markingSystem?.CreateMark();
                break;
            case ToolType.Probe:
                probeSystem?.DoProbe();
                break;
        }
    }

    void DoDig()
    {
        RaycastHit hit;
        if (Physics.Raycast(Camera.main.transform.position, Camera.main.transform.forward, out hit, 5f))
        {
            SoilLayer soil = hit.collider.GetComponent<SoilLayer>();
            if (soil != null)
            {
                soil.OnDig();
            }
        }
        StartCoroutine(SwingToolAnimation());
    }

    void PerformToolAction()
    {
        if (currentToolInstance != null)
        {
            StartCoroutine(SwingToolAnimation());
        }

        RaycastHit hit;
        if (Physics.Raycast(Camera.main.transform.position, Camera.main.transform.forward, out hit, 5f))
        {
            SoilLayer soil = hit.collider.GetComponent<SoilLayer>();
            if (soil != null)
            {
                soil.OnDig();
            }
        }

        Tool currentTool = GetCurrentTool();
        if (currentTool != null && debugMode)
        {
            Debug.Log($"使用工具: {currentTool.toolName}");
        }
    }

    IEnumerator SwingToolAnimation()
    {
        if (currentToolInstance == null) yield break;

        Transform toolTransform = currentToolInstance.transform;
        Vector3 originalRotation = toolTransform.localEulerAngles;

        float swingAngle = 30f;
        float swingTime = 0.1f;
        float elapsedTime = 0f;

        while (elapsedTime < swingTime)
        {
            elapsedTime += Time.deltaTime;
            float t = elapsedTime / swingTime;
            float angle = Mathf.Sin(t * Mathf.PI) * swingAngle;
            toolTransform.localEulerAngles = new Vector3(
                originalRotation.x + angle,
                originalRotation.y,
                originalRotation.z
            );
            yield return null;
        }

        toolTransform.localEulerAngles = originalRotation;
    }

    void AnimateCurrentTool()
    {
        float breathSpeed = 2f;
        float breathAmount = 0.01f;
        float breathOffset = Mathf.Sin(Time.time * breathSpeed) * breathAmount;
        Vector3 scale = originalToolScale * (1f + breathOffset);
        currentToolInstance.transform.localScale = scale;
    }

    public void SwitchTool(int direction)
    {
        int newIndex = currentToolIndex + direction;
        if (newIndex < 0)
            newIndex = tools.Count - 1;
        else if (newIndex >= tools.Count)
            newIndex = 0;
        EquipTool(newIndex);
    }

    public void EquipTool(int index)
    {
        if (index < 0 || index >= tools.Count)
        {
            Debug.LogError($"❌ 无效的工具索引: {index}，可用范围: 0-{tools.Count - 1}");
            return;
        }

        if (currentToolInstance != null)
        {
            Destroy(currentToolInstance);
            currentToolInstance = null;
        }

        currentToolIndex = index;
        Tool newTool = tools[currentToolIndex];
        currentToolType = newTool.toolType;

        if (newTool.toolPrefab != null && toolHolder != null)
        {
            currentToolInstance = Instantiate(newTool.toolPrefab, toolHolder);
            ToolItem item = currentToolInstance.GetComponent<ToolItem>();
            if (item != null)
            {
                Debug.Log("装备工具类型: " + item.toolType);
            }
            currentToolInstance.transform.localPosition = Vector3.zero;
            currentToolInstance.transform.localRotation = Quaternion.identity;
            originalToolScale = currentToolInstance.transform.localScale;

            string toolTag = "Tool";
            try
            {
                currentToolInstance.tag = toolTag;
            }
            catch (UnityException)
            {
                if (debugMode)
                    Debug.LogWarning($"标签 '{toolTag}' 不存在，请在Unity中手动创建该标签");
            }

            // ========== 获取工具的Animator组件 ==========
            if (currentToolInstance.GetComponent<Animator>() != null)
            {
                toolAnimator = currentToolInstance.GetComponent<Animator>();
            }

            if (debugMode)
                Debug.Log($"✅ 装备工具: {newTool.toolName} (类型: {newTool.toolType})");
        }
        else
        {
            Debug.LogError($"❌ 无法实例化工具 '{newTool.toolName}'，预制体或挂载点为空");
            CreateTemporaryTool(newTool.toolName);
            return;
        }

        UpdateToolUI(newTool.toolIcon, newTool.toolName);
        OnToolSwitched?.Invoke(newTool);

        if (debugMode)
        {
            Debug.Log($"🔄 工具切换完成: 索引={index}, 名称={newTool.toolName}, 类型={newTool.toolType}");
        }

        if (markingSystem != null)
            markingSystem.isActive = false;
        if (probeSystem != null)
            probeSystem.isActive = false;

        if (currentToolType == ToolType.Marker)
        {
            if (markingSystem != null)
                markingSystem.isActive = true;
        }
        else if (currentToolType == ToolType.Probe)
        {
            if (probeSystem != null)
                probeSystem.isActive = true;
        }
    }

    void CreateTemporaryTool(string toolName)
    {
        GameObject tempTool;

        if (toolName.Contains("洛阳铲"))
        {
            tempTool = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            tempTool.transform.localScale = new Vector3(0.1f, 0.5f, 0.1f);
            currentToolType = ToolType.Shovel;
        }
        else if (toolName.Contains("铁锹"))
        {
            tempTool = GameObject.CreatePrimitive(PrimitiveType.Cube);
            tempTool.transform.localScale = new Vector3(0.3f, 0.05f, 0.2f);
            currentToolType = ToolType.Shovel;
        }
        else
        {
            tempTool = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            tempTool.transform.localScale = new Vector3(0.05f, 0.2f, 0.05f);
            currentToolType = ToolType.Brush;
        }

        tempTool.transform.SetParent(toolHolder);
        tempTool.transform.localPosition = Vector3.zero;
        tempTool.transform.localRotation = Quaternion.identity;
        currentToolInstance = tempTool;
        originalToolScale = tempTool.transform.localScale;

        string toolTag = "Tool";
        try
        {
            currentToolInstance.tag = toolTag;
        }
        catch (UnityException) { }
    }

    void UpdateToolUI(Sprite icon, string name)
    {
        if (uiManager != null)
        {
            uiManager.UpdateToolUI(icon, name);
        }
        else if (debugMode)
        {
            Debug.Log($"切换工具到: {name} (UIManager未赋值或未找到)");
        }
    }

    // ========== 核心方法：使用当前工具 ==========
    public void UseCurrentTool()
    {
        ToolType type = GetCurrentToolType();

        // ===== 挖土类（射线检测交互物体） =====
        Ray ray = new Ray(rayOrigin.position, rayOrigin.forward);

        if (Physics.Raycast(ray, out RaycastHit hit, rayDistance))
        {
            var interact = hit.collider.GetComponent<IInteractable>();

            if (interact != null)
            {
                interact.Interact(type);
            }
        }

        // ===== 特殊工具（无需射线检测） =====
        if (type == ToolType.Marker && markingSystem != null)
        {
            markingSystem.OnPress();
        }

        if (type == ToolType.Probe && probeSystem != null)
        {
            probeSystem.DoProbe();
        }
    }

    public Tool GetCurrentTool()
    {
        if (currentToolIndex >= 0 && currentToolIndex < tools.Count)
            return tools[currentToolIndex];

        if (debugMode && tools.Count == 0)
            Debug.LogError("❌ 工具列表为空，无法获取当前工具");
        return null;
    }

    public int GetToolCount()
    {
        return tools.Count;
    }

    public int GetCurrentToolIndex()
    {
        return currentToolIndex;
    }

    public float GetCurrentDamageRadius()
    {
        Tool tool = GetCurrentTool();
        return tool != null ? tool.damageRadius : 0.2f;
    }

    public float GetCurrentDamageForce()
    {
        Tool tool = GetCurrentTool();
        return tool != null ? tool.damageForce : 10f;
    }

    public GameObject GetCurrentToolInstance()
    {
        return currentToolInstance;
    }

    public ToolType GetCurrentToolType()
    {
        return currentToolType;
    }

    public bool IsCurrentTool(ToolType toolType)
    {
        return currentToolType == toolType;
    }

    [ContextMenu("一键配置所有工具")]
    void OneClickConfigureAllTools()
    {
        Debug.Log("=== 开始一键配置所有工具 ===");
        tools.Clear();

#if UNITY_EDITOR
        CheckAndCreateMissingPrefabs();
#endif

        GameObject shovelPrefab = LoadPrefab("Test_洛阳铲");
        GameObject spadePrefab = LoadPrefab("Test_铁锹");
        GameObject brushPrefab = LoadPrefab("Test_毛刷");

        if (shovelPrefab != null)
        {
            tools.Add(new Tool()
            {
                toolName = "洛阳铲",
                toolPrefab = shovelPrefab,
                damageRadius = 0.15f,
                damageForce = 8f,
                hotkey = KeyCode.Alpha1,
                toolType = ToolType.Shovel
            });
            Debug.Log("✅ 配置洛阳铲 (类型: Shovel)");
        }

        if (spadePrefab != null)
        {
            tools.Add(new Tool()
            {
                toolName = "铁锹",
                toolPrefab = spadePrefab,
                damageRadius = 0.25f,
                damageForce = 15f,
                hotkey = KeyCode.Alpha2,
                toolType = ToolType.Shovel
            });
            Debug.Log("✅ 配置铁锹 (类型: Shovel)");
        }

        if (brushPrefab != null)
        {
            tools.Add(new Tool()
            {
                toolName = "毛刷",
                toolPrefab = brushPrefab,
                damageRadius = 0.05f,
                damageForce = 2f,
                hotkey = KeyCode.Alpha3,
                toolType = ToolType.Brush
            });
            Debug.Log("✅ 配置毛刷 (类型: Brush)");
        }

        if (tools.Count == 0)
        {
            Debug.LogWarning("⚠️ 未找到预制体，创建临时工具...");
            EmergencyCreateTools();
        }
        else
        {
            Debug.Log($"✅ 成功配置 {tools.Count} 个工具");
            if (Application.isPlaying && tools.Count > 0)
            {
                EquipTool(0);
            }
        }

        Debug.Log("=== 一键配置完成 ===");
    }

    GameObject LoadPrefab(string prefabName)
    {
#if UNITY_EDITOR
        string path = $"Assets/Prefabs/Tools/{prefabName}.prefab";
        return UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(path);
#else
        return Resources.Load<GameObject>($"Tools/{prefabName}");
#endif
    }

    [ContextMenu("紧急修复：创建临时工具")]
    void EmergencyCreateTools()
    {
        Debug.Log("紧急创建临时工具...");
        tools.Clear();

        GameObject tempShovel = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        tempShovel.name = "Temp_洛阳铲";
        tempShovel.transform.localScale = new Vector3(0.1f, 0.5f, 0.1f);
        tempShovel.transform.position = new Vector3(100, 100, 100);
        tempShovel.hideFlags = HideFlags.HideAndDontSave;

        GameObject tempSpade = GameObject.CreatePrimitive(PrimitiveType.Cube);
        tempSpade.name = "Temp_铁锹";
        tempSpade.transform.localScale = new Vector3(0.3f, 0.05f, 0.2f);
        tempSpade.transform.position = new Vector3(100, 100, 100);
        tempSpade.hideFlags = HideFlags.HideAndDontSave;

        GameObject tempBrush = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        tempBrush.name = "Temp_毛刷";
        tempBrush.transform.localScale = new Vector3(0.05f, 0.2f, 0.05f);
        tempBrush.transform.position = new Vector3(100, 100, 100);
        tempBrush.hideFlags = HideFlags.HideAndDontSave;

        tools.Add(new Tool()
        {
            toolName = "洛阳铲",
            toolPrefab = null,
            damageRadius = 0.15f,
            damageForce = 8f,
            hotkey = KeyCode.Alpha1,
            toolType = ToolType.Shovel
        });

        tools.Add(new Tool()
        {
            toolName = "铁锹",
            toolPrefab = null,
            damageRadius = 0.25f,
            damageForce = 15f,
            hotkey = KeyCode.Alpha2,
            toolType = ToolType.Shovel
        });

        tools.Add(new Tool()
        {
            toolName = "毛刷",
            toolPrefab = null,
            damageRadius = 0.05f,
            damageForce = 2f,
            hotkey = KeyCode.Alpha3,
            toolType = ToolType.Brush
        });

        Debug.Log("✅ 紧急修复完成，现在有3个临时工具");

        if (Application.isPlaying)
        {
            EquipTool(0);
        }
    }

#if UNITY_EDITOR
    void CheckAndCreateMissingPrefabs()
    {
        if (!System.IO.Directory.Exists("Assets/Prefabs/Tools"))
            System.IO.Directory.CreateDirectory("Assets/Prefabs/Tools");

        if (UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Tools/Test_洛阳铲.prefab") == null)
        {
            Debug.Log("创建洛阳铲预制体...");
            CreateSimplePrefab("Test_洛阳铲", PrimitiveType.Cylinder, new Vector3(0.1f, 0.5f, 0.1f));
        }

        if (UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Tools/Test_铁锹.prefab") == null)
        {
            Debug.Log("创建铁锹预制体...");
            CreateSimplePrefab("Test_铁锹", PrimitiveType.Cube, new Vector3(0.3f, 0.05f, 0.2f));
        }

        if (UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Tools/Test_毛刷.prefab") == null)
        {
            Debug.Log("创建毛刷预制体...");
            CreateSimplePrefab("Test_毛刷", PrimitiveType.Cylinder, new Vector3(0.05f, 0.2f, 0.05f));
        }

        UnityEditor.AssetDatabase.Refresh();
    }

    void CreateSimplePrefab(string name, PrimitiveType type, Vector3 scale)
    {
        GameObject obj = GameObject.CreatePrimitive(type);
        obj.name = name;
        obj.transform.localScale = scale;

        Renderer renderer = obj.GetComponent<Renderer>();
        if (renderer != null)
        {
            Material mat = new Material(Shader.Find("Standard"));
            mat.color = GetToolColor(name);
            renderer.sharedMaterial = mat;
        }

        string path = $"Assets/Prefabs/Tools/{name}.prefab";
        UnityEditor.PrefabUtility.SaveAsPrefabAsset(obj, path);

        UnityEditor.EditorApplication.delayCall += () =>
        {
            if (obj != null)
                DestroyImmediate(obj);
        };

        Debug.Log($"创建预制体: {path}");
    }

    Color GetToolColor(string toolName)
    {
        if (toolName.Contains("洛阳铲")) return new Color(0.6f, 0.6f, 0.6f);
        if (toolName.Contains("铁锹")) return new Color(0.5f, 0.3f, 0.1f);
        if (toolName.Contains("毛刷")) return new Color(0.9f, 0.8f, 0.6f);
        return Color.white;
    }
#endif

    [ContextMenu("打印当前状态")]
    void PrintCurrentStatus()
    {
        Debug.Log("=== 工具系统当前状态 ===");
        Debug.Log($"工具总数: {tools.Count}");
        Debug.Log($"当前工具索引: {currentToolIndex}");
        Debug.Log($"当前工具类型: {currentToolType}");

        Tool current = GetCurrentTool();
        if (current != null)
        {
            Debug.Log($"当前工具名称: {current.toolName}");
            Debug.Log($"当前工具预制体: {current.toolPrefab}");
            Debug.Log($"当前工具快捷键: {current.hotkey}");
            Debug.Log($"当前工具配置类型: {current.toolType}");
        }
        else
        {
            Debug.LogError("当前工具为空");
        }

        Debug.Log($"工具实例是否存在: {currentToolInstance != null}");
        Debug.Log($"工具挂载点: {toolHolder}");
        Debug.Log($"UIManager: {(uiManager != null ? "已连接" : "未连接")}");
        Debug.Log("========================");
    }
}