using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;

public class ScenarioHelper : MonoBehaviour
{
    public UnityEvent uv;

    public InputActionReference space;

    private void OnEnable()
    {
        space.action.performed += Click;
    }
    public void Click(InputAction.CallbackContext ctx)
    {
        uv?.Invoke();
        Destroy(this);
    }
}
