using TriInspector;
using UnityEngine;

public class GoblinMage : BaseEnemy
{
    [Title("Additional")]
    public float attakMeleeDistance = 3;
    public Projectile fireboltPref;
    public Transform attackPos;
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

        if (Vector2.Distance(transform.position, target.position) > attakMeleeDistance)
        {
            anim.SetTrigger("AttackMagic");
        }
        else
        {
            anim.SetTrigger("Attack");
        }
    }
    public override void AttackDamage()
    {
        Vector2 direction = transform.position - target.position;
        

        // 2. Вычисляем угол в градусах
        float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
        Instantiate(fireboltPref, attackPos.position, Quaternion.Euler(0,0, angle + 180));
    }

    public void AttackDamageMelee()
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
}
