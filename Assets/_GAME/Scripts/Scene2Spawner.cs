using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class Scene2Spawner : MonoBehaviour
{
    public Animator anim;


    public bool isSpawning = false;
    public bool isCompleted = false;
    public bool isOff = false;

    public LayerMask lm;

    public List<GameObject> enemiesToSpawn;
    public int kills;
    public int killsRemaining;

    public float interval = 3;
    public int maxEnemies = 3;
    public int curEnemies = 0;

    public static Scene2Spawner Instance;
    public void Awake()
    {
        Instance = this;
        killsRemaining = enemiesToSpawn.Count;
    }

    public void OnTriggerEnter2D(Collider2D collision)
    {
        if (((1<<collision.gameObject.layer) & lm.value) != 0)
        {
            ActionTrigger();
        }
    }
    public void OnTriggerExit2D(Collider2D collision)
    {
        if (((1 << collision.gameObject.layer) & lm.value) != 0)
        {
            ActionTrigger();
        }
    }
    public void ActionTrigger()
    {
        if (isSpawning|| isOff)
        {
            return;
        }
        else if (isCompleted)
        {
            GameManager.Instance.SetReady();
            isOff = true;
            return;
            //Обработка победы, скорее всего 
        }
        anim.SetTrigger("Close");

            isSpawning = true;
        StartCoroutine(SpawnCor());
    }
    private IEnumerator SpawnCor()
    {
        while(enemiesToSpawn.Count > 0)
        {
            if (curEnemies < maxEnemies)
            {
                SpawnNext();
            }
            yield return new WaitForSeconds(interval);
        }
        
        

    }
    public void Kill()
    {
        if (!isSpawning) return;
        kills++;
        curEnemies--;
        if (kills >= killsRemaining)
        {
            isCompleted = true;
            isSpawning = false;
            anim.SetTrigger("Open");
        }
    }
    private void SpawnNext()
    {
        if (enemiesToSpawn.Count > 0)
        {
            enemiesToSpawn[0].SetActive(true);
            enemiesToSpawn.RemoveAt(0);
            curEnemies++;
        }
    }
}
