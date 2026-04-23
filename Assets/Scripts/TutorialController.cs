using UnityEngine;
using UnityEngine.InputSystem;

public class TutorialController : MonoBehaviour
{
    public GameObject tutorialUI;
    public InputActionReference gripAction;

    private void OnEnable()
    {
        gripAction.action.started += OnGripPressed;
    }

    private void OnDisable()
    {
        gripAction.action.started -= OnGripPressed;
    }

    void OnGripPressed(InputAction.CallbackContext ctx)
    {
        if (tutorialUI != null)
        {
            tutorialUI.SetActive(false);
        }
    }
}