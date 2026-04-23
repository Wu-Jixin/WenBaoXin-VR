using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;

public class XRRayInteractorCustom : MonoBehaviour
{
    public Transform rayOrigin;
    public float distance = 10f;

    public Image crosshair;
    public Color normalColor = Color.white;
    public Color hitColor = Color.red;

    void Update()
    {
        Ray ray = new Ray(rayOrigin.position, rayOrigin.forward);

        if (Physics.Raycast(ray, out RaycastHit hit, distance))
        {
            if (hit.collider.GetComponent<IInteractable>() != null)
            {
                crosshair.color = hitColor;
                return;
            }
        }

        crosshair.color = normalColor;
    }
}