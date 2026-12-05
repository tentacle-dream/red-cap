using System.Collections;
using TriInspector;
using UnityEngine;

public class BaseEnemy : MonoBehaviour
{
    public Transform target;

    [SerializeField]
    protected AttackCircle attackCircle;

    [SerializeField]
    protected bool lookRight = true;
   
    [SerializeField]
    protected float attackDistance = 3f;

    [SerializeField]
    protected float speed = 3;

    [SerializeField]
    protected Animator anim;

    [SerializeField]
    private float restTime = 1;

    [SerializeField]
    protected Rigidbody2D rb;

    [SerializeField, ReadOnly] protected bool isAttacking = false;


    protected virtual void Update()
    {

        if (target == null || isAttacking)
            return;

        if (Vector2.Distance(transform.position, target.position) < attackDistance)
        {

            AttackStart();
            isAttacking = true;
            return;
        }

        MoveToTarget();

    }

    protected virtual void AttackStart()
    {
        if (lookRight && transform.position.x > target.position.x)
            lookRight = false;
        if (!lookRight && transform.position.x < target.position.x)
        {
            lookRight = true;
        }


        if (transform.eulerAngles.y == 0 && !lookRight)
        {
            transform.rotation = Quaternion.Euler(0, 180, 0);
        }
        else if (transform.eulerAngles.y == 180 && lookRight)
        {
            transform.rotation = Quaternion.Euler(0, 0, 0);
        }

        anim.SetBool("IsRun", false );
        anim.SetTrigger("Attack");
    }
    public virtual void AttackDamage()
    {
        Collider2D[] colls = attackCircle.Attack();
        foreach (Collider2D coll in colls)
        {
            if (coll.TryGetComponent(out HP tempHp))
            {
                tempHp.TakeDamage(1, transform.position.x);
            }
        }
        
    }
    private Coroutine restCor;
    public void Rest()
    {
        if (restCor != null)
        {
            StopCoroutine(restCor);
        }
        restCor = StartCoroutine(RestingCor());
    }
    private IEnumerator RestingCor()
    {
        
        yield return new WaitForSeconds(restTime);
        isAttacking = false;
    }

    protected void MoveToTarget()
    {
        anim.SetBool("IsRun", true);

        if (lookRight && transform.position.x > target.position.x)
            lookRight = false;
        if (!lookRight && transform.position.x < target.position.x)
        {
            lookRight = true;
        }


        rb.linearVelocityX = (lookRight ? 1 : -1) * speed;

        if (transform.eulerAngles.y == 0 && !lookRight)
        {
            transform.rotation = Quaternion.Euler(0, 180, 0);
        }
        else if (transform.eulerAngles.y == 180 && lookRight)
        {
            transform.rotation = Quaternion.Euler(0, 0, 0);
        }
    }

}
