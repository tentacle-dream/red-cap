using System.Collections;
using UnityEngine;
using UnityEngine.Splines;

public class Boss : MonoBehaviour
{
    public SplineAnimate sa;
    public Animator anim;

    float progress = 0;

    public float slowSpeed = 0.01f;
    public float normalSpeed = .035f;
    public float fastSpeed = 0.1f;
    public float speed;

    public float animModSlow = 10;
    public float animModFast = 10;
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        speed = fastSpeed;
    }

    // Update is called once per frame
    void Update()
    {
        sa.NormalizedTime += speed * Time.deltaTime;
    }


    public int ignoreCircles = 0;
    private void OnTriggerEnter2D(Collider2D collision)
    {

        if (collision.gameObject.layer == 4)
        {
            if (ignoreCircles > 0)
            {
                ignoreCircles--;
                return;
            }
            NextState();

            if (state == 0)
            {
                speed = slowSpeed;
                firebolts = StartCoroutine(SpawnFirebolts());
            }
            else if (state == 1)
            {
                //быстрые атаки
                ignoreCircles = 1;
                speed = normalSpeed;
                //¬ключить особую дальность атаки
            }
            else if (state == 2)
            {
                speed = slowSpeed;
                firebolts = StartCoroutine(SpawnFirebolts());
            }
            else if (state == 3)
            {
                ignoreCircles = 3;
                speed = fastSpeed;
            }

            
            anim.SetFloat("Speed", speed * animModSlow);
        }
    }
    private void OnTriggerExit2D(Collider2D collision)
    {
        if (collision.gameObject.layer == 4)
        {
            if (firebolts != null)
            {
                StopCoroutine(firebolts);
                firebolts = null;
            }
            if (ignoreCircles > 0)
            {
                return;
            }

            speed = fastSpeed;
            anim.SetFloat("Speed", speed * animModFast);
        }
    }
    private void OnCollisionEnter2D(Collision2D collision)
    {
        if (collision.gameObject.layer == 6)
        {
            if (collision.gameObject.TryGetComponent(out HP hp))
            {
                hp.TakeDamage(1, 0);
            }
        }
    }
    private Coroutine firebolts;
    public GameObject Star;
    public Transform starSpawnPoint;

    public Transform starSpawnPoint2;
    private IEnumerator SpawnFirebolts()
    {
        while (true)
        {

            yield return new WaitForSeconds(1);

            if (Vector2.Distance(PlayerController.Instance.transform.position, starSpawnPoint.position) < Vector2.Distance(PlayerController.Instance.transform.position, starSpawnPoint2.position))
            {
                Instantiate(Star, starSpawnPoint.position, Quaternion.identity, null);
            }
            else
            {
                Instantiate(Star, starSpawnPoint2.position, Quaternion.identity, null);
            }

            
        }
        
    }


    public int state = 0;

    public void NextState()
    {
        state++;
        if (state > 3)
        {
            state = 0;
        }
    }
}
