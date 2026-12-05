using UnityEngine;

public class HP_Run : MonoBehaviour
{
    public Enemy connEnemy;

    public void Attacked(Vector2 knockDirection)
    {
        connEnemy.Hitted(knockDirection);
        Destroy(this);
    } 
    public void Check()
    {
        connEnemy.CheckHit();
    }
}
