using UnityEngine;

public class Goblin : BaseEnemy
{
    public float dashSpeed = 5f;
    public bool isDashing = false;
    protected override void Update()
    {
        if ( isDashing)
        {
            rb.linearVelocityX = (lookRight ? 1 : -1) * dashSpeed;
            return;
        }
        base.Update();
    }

    protected override void AttackStart()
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

        anim.SetBool("IsRun", false);
        
        if (Random.Range(0,3) == 0)
        {
            anim.SetTrigger("AttackJump");
        }
        else
        {
            anim.SetTrigger("Attack");
        }
    }
    public void StartDash()
    {
        isDashing = true;
    }
    public void StopDash()
    {
        isDashing = false;
        rb.linearVelocityX = 0;
    }

    
}
