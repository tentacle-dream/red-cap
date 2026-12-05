using System.Collections;
using TriInspector;
using Unity.VisualScripting;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Splines;

public class Move1 : MonoBehaviour
{

    public ParticleSystem psShoot;

    [Title("Dependences")]
    [SerializeField, ReadOnly] Vector2 moveInput;

    [SerializeField] InputActionReference move;
    [SerializeField] InputActionReference referenceAttack;
    [SerializeField] InputActionReference referenceShoot;
    [SerializeField] InputActionReference referenceJump;

    public Animator anim;

    public float horizontalSpeed = 3f;


    public float LocalX => transform.localPosition.x + horizontalSpeed * Time.deltaTime * moveInput.x;
    private void OnEnable()
    {
        referenceAttack.action.performed += AttackButton;

        referenceJump.action.performed += ButtonJump;
        referenceShoot.action.performed += ShootButton;

        move.action.performed += OnMove;
        splineAnimate.Completed += OnSplineCompleted;
        move.action.canceled += OnMove;

        StepsPLay = StartCoroutine(steps());
    }
    private void OnDisable()
    {
        referenceAttack.action.performed -= AttackButton;

        referenceJump.action.performed -= ButtonJump;
        referenceShoot.action.performed -= ShootButton;


        move.action.performed -= OnMove;
        move.action.canceled -= OnMove;
        splineAnimate.Completed -= OnSplineCompleted;

        if (StepsPLay != null)
        {
            StopCoroutine(StepsPLay);
        }
    }

    protected virtual void OnMove(InputAction.CallbackContext ctx)
    {
        moveInput = ctx.ReadValue<Vector2>();
        

    }
    private void AttackButton(InputAction.CallbackContext ctx)
    {
        anim.SetTrigger("Attack");
    }

    private void ShootButton(InputAction.CallbackContext ctx)
    {
        anim.SetTrigger("Shoot");
    }

    public void ShootNow()
    {
        psShoot.Play();
    }

    private void ButtonJump(InputAction.CallbackContext ctx)
    {
       

    }
    public HP mainHP;
    private void OnTriggerEnter(Collider other)
    {
        if (!other.isTrigger)
            mainHP.TakeDamage(1, 0);
    }

    private void Update()
    {
        if (moveInput.x == 0)
        {
            return;
        }
        float x = LocalX;
        x = Mathf.Clamp(x, -25, 25);

        transform.localPosition = new Vector3(
            x,
            transform.localPosition.y,
            transform.localPosition.z
        );
    }

    [SerializeField] private float attackRadius = 2f;
    [SerializeField] private Transform attackPoint;

    public void Attack(bool knockLeft)
    {
        
        Collider[] hits = Physics.OverlapSphere(attackPoint.position, attackRadius);

        foreach (Collider hit in hits)
        {
            HP_Run hp = hit.GetComponentInParent<HP_Run>();

            if (hp != null)
            {
                print("HITTTT");
                hp.Attacked(knockLeft?Vector2.left:Vector2.right);
                break;
            }
        }
    }

    public AudioSource ass;
    public float intervalStep = .7f;
    public Coroutine StepsPLay;
    private IEnumerator steps()
    {
        while (true)
        {
            ass.Play();
            yield return new WaitForSeconds(intervalStep);
        }
    }



    private void OnDrawGizmosSelected()
    {
        if (attackPoint == null) return;

        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(attackPoint.position, attackRadius);
    }

    [SerializeField] private SplineAnimate splineAnimate;

    private void OnSplineCompleted()
    {
        GameManager.Instance.SetReady();
    }
}
