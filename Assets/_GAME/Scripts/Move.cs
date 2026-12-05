using TriInspector;
using UnityEngine;
using UnityEngine.InputSystem;
public class Move : MonoBehaviour
{
    [SerializeField] int damage = 1;

    [SerializeField, ReadOnly]
    private bool isCharacterLocked = false;
    public bool IsCharacterLock => isCharacterLocked;
    [SerializeField, ReadOnly]
    private bool isRotationLock = false;

    [SerializeField] float speed;
    [SerializeField] float jumpForce;
    [SerializeField] Rigidbody2D rb; public Rigidbody2D Rb => rb;
    [SerializeField] GroundDetection gr;
    public Animator anim;


    [Title("Dependences")]
    [SerializeField, ReadOnly] Vector2 moveInput;

    [SerializeField] InputActionReference move;
    [SerializeField] InputActionReference referenceAttack;
    [SerializeField] InputActionReference referenceShoot;
    [SerializeField] InputActionReference referenceJump;

    [SerializeField] SpriteSwapper spriteSwapper;
    // Start is called once before the first execution of Update after the MonoBehaviour is created

    private AudioSource ass;

    public static Move Instance { get; private set; }


    [Title("Attack")]
    [SerializeField] float attackRange;
    [SerializeField] Transform attackPoint;

    //[SerializeField] private LayerMask ls;
    [SerializeField] private ContactFilter2D contactFilter;
    private int targetsHitCount;
    private Collider2D[] targetsHinColl = new Collider2D[8];


    [SerializeField] Camera cam;
    [SerializeField] Transform shootPos;
    [SerializeField] Transform shootPos2;
    [SerializeField] ParticleSystem shootPs1;
    [SerializeField] Transform gunPos1;
    [SerializeField] Transform gunPos2;
    [SerializeField] float offset1;
    [SerializeField] float offset2;

    [Title("Additional")]
    [SerializeField] bool isControlTaked = false;
    [SerializeField, ReadOnly] float mimitressPosX;

    [SerializeField] ParticleSystem psHeart;

    [SerializeField] ParticleSystem psShootHitPrefab;
    private void Awake()
    {
        Instance = this;
    }

    private void Start()
    {
        ass = GetComponent<AudioSource>();



        //InputShit

        referenceAttack.action.performed += AttackButton;

        referenceJump.action.performed += ButtonJump;


        move.action.performed += OnMove;
        move.action.canceled += OnMove;
    }

    public void Teleport(Transform point)
    {
        transform.position = point.position;
    }
    public void InitNewCamera(Camera camera)
    {
        cam = camera;
    }

    private void OnEnable()
    {
        referenceAttack.action.performed += AttackButton;

        referenceJump.action.performed += ButtonJump;
        referenceShoot.action.performed += ShootButton;

        move.action.performed += OnMove;
        move.action.canceled += OnMove;
    }
    private void OnDisable()
    {
        referenceAttack.action.performed -= AttackButton;

        referenceJump.action.performed -= ButtonJump;
        referenceShoot.action.performed -= ShootButton;


        move.action.performed -= OnMove;
        move.action.canceled -= OnMove;
    }
    protected virtual void OnMove(InputAction.CallbackContext ctx)
    {
        moveInput = ctx.ReadValue<Vector2>();
    }
    private void AttackButton(InputAction.CallbackContext ctx)
    {
        anim.SetTrigger("HitInitial");
    }

    private void ShootButton(InputAction.CallbackContext ctx)
    {
        /*
        Vector2 mousePos = Mouse.current.position.ReadValue();


        Vector2 worldPos = cam.ScreenToWorldPoint(mousePos);
        */
        Vector2 mousePos = Mouse.current.position.ReadValue();
        float distanceToPlane = -cam.transform.position.z; // если камера стоит в отрицательном Z, например z = -10

        Vector2 worldPos = cam.ScreenToWorldPoint(new Vector3(mousePos.x, mousePos.y, distanceToPlane));

        shootPos.position = new Vector2(worldPos.x, worldPos.y);

        shootPos2.position = new Vector2(worldPos.x, worldPos.y);
        anim.SetTrigger("Shoot");

    }
    private readonly RaycastHit2D[] hits = new RaycastHit2D[1];
    public void ShootAction()
    {
        Vector2 direction;
        if (transform.localScale.x > 0)
        {
            shootPs1.transform.position = gunPos1.position;


            direction = shootPos.position - shootPs1.transform.position;

            // 2. ¬ычисл€ем угол в градусах
            float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;

            // 3. ѕримен€ем поворот только по оси Z
            shootPs1.transform.rotation = Quaternion.Euler(0f, 0f, angle + offset1);

        }
        else
        {
            shootPs1.transform.position = gunPos2.position;

            direction = shootPos2.position - shootPs1.transform.position;

            // 2. ¬ычисл€ем угол в градусах
            float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;

            // 3. ѕримен€ем поворот только по оси Z
            shootPs1.transform.rotation = Quaternion.Euler(0f, 0f, angle + offset2);

        }
        shootPs1.Play();


        int count = Physics2D.Raycast(
            shootPs1.transform.position,
            direction,
            contactFilter,
            hits,
            50f
        );

        if (count > 0)
        {
            RaycastHit2D hit = hits[0];
            Instantiate(psShootHitPrefab, hit.point, Quaternion.identity);

            if (hit.collider.TryGetComponent(out HP hp))
            {
                hp.TakeDamage(2, transform.position.x, true);
            }
        }

    }


    private void ButtonJump(InputAction.CallbackContext ctx)
    {
        if (isCharacterLocked) return;

        if (gr.isGrounded)
        {
            rb.AddForce(Vector2.up * jumpForce, ForceMode2D.Impulse);
        }

    }
    public void PlayStep()
    {
        ass.PlayOneShot(ass.clip);
    }

    // Update is called once per frame
    void Update()
    {




        if (isCharacterLocked) return;
        anim.SetFloat("VelocityY", rb.linearVelocityY);
        anim.SetBool("IsMove", false);
        anim.SetBool("GR", gr.isGrounded);

        if (moveInput.x != 0)
        {
            rb.linearVelocityX = moveInput.x * speed;
            anim.SetBool("IsMove", true);
            if (moveInput.x < 0 && !isRotationLock && transform.localScale.x != -1)
            {
                transform.localScale = new Vector3(-1, 1, 1);
                spriteSwapper.Swap(true);
                anim.SetLayerWeight(1, 0);
                anim.SetLayerWeight(2, 1);
            }
            else if (moveInput.x > 0 && transform.localScale.x != 1 && !isRotationLock)
            {
                transform.localScale = Vector3.one;

                spriteSwapper.Swap(false);

                anim.SetLayerWeight(1, 1);
                anim.SetLayerWeight(2, 0);
            }
            //anim.SetBool("IsRotateLock", false);
        }
        else
        {
            rb.linearVelocityX = 0;
        }



    }

    public void RotationLock()
    {
        isRotationLock = true;
    }
    public void RotationUnlock()
    {
        isRotationLock = false;
    }
    public void ResetTriggerSlice()
    {
        anim.ResetTrigger("Slice");
    }


    public void Lock()
    {
        isCharacterLocked = true;
        rb.linearVelocityX = 0f;
        anim.SetBool("IsMove", false);
    }

    [Button("Unblock")]
    public void Unlock()
    {
        isCharacterLocked = false;
    }

    public void OnDrawGizmos()
    {
        Gizmos.color = UnityEngine.Color.red;

        Gizmos.DrawWireSphere(attackPoint.position, attackRange);

    }

    public void DealDamage()
    {
        targetsHitCount = Physics2D.OverlapCircle(attackPoint.position, attackRange, contactFilter, targetsHinColl);

        for (int i = 0; i < targetsHitCount; i++)
        {
            if (targetsHinColl[i].TryGetComponent(out HP hp))
            {
                hp.TakeDamage(damage, transform.position.x);
            }
        }
    }


    public void AnimationPlay(string triggerName)
    {
        anim.Play(triggerName);
    }

}