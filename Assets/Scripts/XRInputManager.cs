using UnityEngine;
using UnityEngine.Events;

public class XRInputManager : MonoBehaviour
{
    public static XRInputManager Instance;

    public UnityEvent onTriggerPressed;
    public UnityEvent onTriggerReleased;

    private void Awake()
    {
        Instance = this;
    }

    void Update()
    {
        // 示例：先用旧Input验证（后面再换XR Input System）
        if (Input.GetMouseButtonDown(0))
        {
            onTriggerPressed?.Invoke();
        }

        if (Input.GetMouseButtonUp(0))
        {
            onTriggerReleased?.Invoke();
        }
    }
}
