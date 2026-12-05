using DG.Tweening;
using TriInspector;
using UnityEngine;

public class Enemy : MonoBehaviour
{
    public HP playerHp;

    public Animator anim;

    public Collider coll;

    private void OnTriggerEnter(Collider other)
    {
        anim.SetTrigger("Attack");
    }
    public void CheckHit()
    {
        if (!isHitted)
        {
            playerHp.TakeDamage(1,0);
            print("Ударили");
        }
    }

    public bool isHitted = false;
    [Button ("Ac")]
    public void Hitted(Vector2 knockDirection)
    {
        anim.Play("Hit");
        anim.transform.DOLocalMoveX(knockDirection.x + 5, .5f);
        isHitted = true;
        coll.enabled = false;
    }

}
