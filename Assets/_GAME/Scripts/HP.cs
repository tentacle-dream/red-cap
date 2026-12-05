using DG.Tweening;
using System.Collections;
using System.Collections.Generic;
using TriInspector;
using UnityEditor;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

public class HP : MonoBehaviour
{
    [SerializeField] protected bool isInvinsible = false;

    [SerializeField] protected int hp = 5;

    public bool isKnockbacking = true;
    public int Hp => hp;

    public bool haveShield = false;
    [ShowIf(nameof(haveShield))]
    public List<GameObject> objectsToReverseShield;
    [ShowIf(nameof(haveShield))]
    public ParticleSystem shieldBrokeParticles;

    [SerializeField] protected bool isMoveAfterDeathZ = true;

    [Title("Animation")]
    [SerializeField] protected bool haveHitAnimation = false;
    [SerializeField] protected bool haveDeadAnimation = false;
    [Space]
    [ShowIf(nameof(CanShowValue))]
    public Animator anim;
    [Space]
    [SerializeField] protected bool haveHitParticle = false;
    [ShowIf(nameof(haveHitParticle))]
    public ParticleSystem ps;

    [Space]
    [SerializeField] protected bool haveDeadParticle = false;
    [ShowIf(nameof(haveDeadParticle))]
    public ParticleSystem psDead;
    

    [Space]
    [SerializeField] protected bool haveHitSound = false;
    [ShowIf(nameof(haveHitSound))]
    public AudioSource hitSound;

    [Title("Dependences")]
    [SerializeField, ReadOnly] protected Rigidbody2D rb;
    [SerializeField, ReadOnly] protected Collider2D col;
    [SerializeField, ReadOnly] protected List<SpriteRenderer> sr;

    protected Material standartMaterial;
    protected Material hitMaterial;

    public static float knockbackSpeed = 2f;

    [Button("Collect Dependences")]
    public virtual void CollectDependences()
    {
        TryGetComponent(out rb);
        col = GetComponent<Collider2D>();
        sr.Clear();
        GetComponentsInChildren(includeInactive: true, sr);



    }

    protected virtual void Start()
    {

        standartMaterial = GameManager.Instance._standartMaterial;
        hitMaterial = GameManager.Instance._hitMaterial;

        if (haveConnectedSlider && hpSlider != null)
        {
            hpSlider.maxValue = hp;
            hpSlider.value = hp;
        }
    }

    [Title("Event")]
    [SerializeField] protected UnityEvent deathEvent;
    [SerializeField] protected UnityEvent hitEvent;


    [SerializeField] protected bool haveConnectedSlider = false;
    [SerializeField, ShowIf(nameof(haveConnectedSlider))] protected Slider hpSlider;

    protected Coroutine hitCor;
    protected bool CanShowValue => haveHitAnimation || haveDeadAnimation;

   
    public virtual void TakeDamage(int dmg, float attackerX, bool isGunned = false)
    {
        if (isInvinsible)
            return;
        
        if (haveShield )
        {
            if (isGunned)
            {
                shieldBrokeParticles.transform.parent = null;
                shieldBrokeParticles.Play();
                foreach (GameObject r in objectsToReverseShield)
                {
                    r.SetActive(!r.activeInHierarchy);
                }
                haveShield = false;

            }
            else if (transform.rotation.y == 0 && attackerX > transform.position.x)
            {
                print("RIght");
                anim.SetTrigger("Shield");
                return;
            }
            else if (transform.rotation.y != 0 && attackerX < transform.position.x)
            {
                print("Left");
                anim.SetTrigger("Shield");
                return;
            }
        }
        hitEvent?.Invoke();
        hp -= dmg;

        if (haveHitSound && hitSound != null)
        {
            hitSound.Play();
            
        }

        if (hitCor != null)
        {
            StopCoroutine(hitCor);
        }
        if (isKnockbacking && attackerX !=0) hitCor = StartCoroutine(HitEffectCoroutine(attackerX > transform.position.x?Vector2.left: Vector2.right));

        if (haveConnectedSlider && hpSlider != null)
        {
            hpSlider.value = hp;
        }

        if (hp > 0)
        {
            if (haveHitAnimation)
            {
                anim.SetTrigger("Hit");
            }
            if (haveHitParticle)
            {
                if (attackerX > transform.position.x)
                    ps.transform.eulerAngles = new Vector3(0, 180, 0);
                else
                    ps.transform.eulerAngles = Vector3.zero;
                ps.Play();
            }
        }
        else
        {
            
            deathEvent?.Invoke();
            if (psDead!=null && haveDeadParticle)
            {
                psDead.transform.SetParent(null);
                psDead.Play();
            }
            if (haveDeadAnimation)
            {
                SetOffCollision();
                anim.SetTrigger("Death");
            }
            else
            {
                if (haveHitSound && hitSound != null)
                {
                    hitSound.transform.SetParent(null);
                }
                

                Destroy(gameObject);
            }

        }
    }

    public void Death()
    {
        Destroy(gameObject);
    }
    float hitTime;
    protected virtual IEnumerator HitEffectCoroutine(Vector2 knockDirection)
    {
        hitTime = 0.2f;
        /*
        foreach (SpriteRenderer s in sr)
        {
            s.material = hitMaterial;
        }
        */

        while (hitTime > 0)
        {
            hitTime -= Time.fixedDeltaTime;
            transform.Translate(knockDirection * Time.fixedDeltaTime * knockbackSpeed, Space.World);
            yield return new WaitForFixedUpdate();
        }
        /*
        foreach (SpriteRenderer s in sr)
        {
            s.material = standartMaterial;
        }*/
    }

    public MonoBehaviour connectedScript;
    protected void SetOffCollision()
    {
        if (connectedScript != null)
            connectedScript.enabled = false;
        if (rb != null)
        {
            rb.linearVelocity = Vector2.zero;
            rb.bodyType = RigidbodyType2D.Kinematic;
        }
            
        col.enabled = false;
    }

    public void SetInvinsible(bool newValue)
    {
        isInvinsible = newValue;
    }
}
