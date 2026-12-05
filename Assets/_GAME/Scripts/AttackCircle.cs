using UnityEngine;

public class AttackCircle : MonoBehaviour
{
    [SerializeField] 
    private LayerMask targetLayer; // выбираешь слой в инспекторе

    [SerializeField]
    private float radius = 3;

    [SerializeField]
    private Transform attackPoint;
    public Vector3 AttackPosition => attackPoint.position;

    public Collider2D[] Attack()
    {
        return Physics2D.OverlapCircleAll(attackPoint.position, radius, targetLayer);
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.red;              // цвет контура
        Gizmos.DrawWireSphere(attackPoint.position, radius);
    }
}
