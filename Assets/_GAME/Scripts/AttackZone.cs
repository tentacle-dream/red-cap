using System.Collections.Generic;
using UnityEngine;

public class AttackZone : MonoBehaviour
{
    public bool isOneTime = false;


    public List<BaseEnemy> baseEnemies;




    public void OnTriggerEnter2D(Collider2D collision)
    {
        if (collision.gameObject.layer == 6)
        {
            foreach (var enemy in baseEnemies)
            {
                enemy.target = collision.transform;

            }
            if (isOneTime)
                Destroy(gameObject);
        }
    }
    public void OnTriggerExit2D(Collider2D collision)
    {
        if (isOneTime)
            return;
        if (collision.gameObject.layer == 6)
        {
            foreach (var enemy in baseEnemies)
            {
                enemy.target = null;

            }
        }
    }
}
