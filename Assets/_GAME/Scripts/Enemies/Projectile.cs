using UnityEngine;

public class Projectile : MonoBehaviour
{
    public LayerMask mask;

    public float speed = 5;

    public GameObject deathParticle;

    private void Update()
    {
        transform.Translate(Vector2.right * speed * Time.deltaTime);
    }

    public void OnTriggerEnter2D(Collider2D collision)
    {
        print(1);
        if (((1<<collision.gameObject.layer) & mask.value) > 0)
        {
            if (collision.gameObject.TryGetComponent(out HP hp))
            {
                hp.TakeDamage(1, transform.position.x);

                
            }
            if (deathParticle != null)
            {
                deathParticle.transform.parent = null;
                deathParticle.SetActive(true);
            }
            Destroy(gameObject);
        }
    }
}
