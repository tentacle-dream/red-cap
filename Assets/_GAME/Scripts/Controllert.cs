using DG.Tweening;
using UnityEngine;
using UnityEngine.InputSystem;

public class Controllert : MonoBehaviour
{
    [SerializeField] InputActionReference LMB;

    [SerializeField] Animator anim;

    [SerializeField] CanvasGroup cg;

    private void Start()
    {
        LMB.action.Enable();
        LMB.action.performed += Click;
    }

    public void Click(InputAction.CallbackContext ctx)
    {
        this.enabled = false;
        LMB.action.performed -= Click;
        anim.SetTrigger("Activate");
        cg.DOFade(1, 2);
    }
}
