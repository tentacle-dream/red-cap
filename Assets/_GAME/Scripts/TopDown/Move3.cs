using TriInspector;
using UnityEngine;
using UnityEngine.InputSystem;
using static Unity.U2D.Physics.PhysicsShape;

public class PlayerController : MonoBehaviour
{
    public Transform MainBody;
    public Transform Legs;

    public Animator anim;

    [Title("Dependences")]
    [SerializeField, ReadOnly] private Vector2 moveInput;

    [SerializeField] private InputActionReference move;
    [SerializeField] private InputActionReference referenceAttack;
    [SerializeField] private InputActionReference referenceShoot;
    [SerializeField] private InputActionReference referenceJump;


    [SerializeField] ParticleSystem psShootHitPrefab;
    [SerializeField] private float moveSpeed = 5f;

    public Camera mainCamera;

    public static PlayerController Instance;
    private void Awake()
    {
        Instance = this;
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

    private void Update()
    {
        
        RotateMainBody();
        RotateLegs();
    }
    private void FixedUpdate()
    {
        Movement();
    }
    private void Movement()
    {
        if (moveInput == Vector2.zero){
            anim.SetBool("IsRun", false);
            return;
        }
        anim.SetBool("IsRun", true);

        Vector2 direction = Vector2.ClampMagnitude(moveInput, 1f);

        transform.Translate( (direction * moveSpeed * Time.fixedDeltaTime));
    }

    private readonly RaycastHit2D[] hits = new RaycastHit2D[1];
    [SerializeField] private ContactFilter2D contactFilter;
    private int targetsHitCount;
    [SerializeField] Camera cam;
    private Collider2D[] targetsHinColl = new Collider2D[8];
    public ParticleSystem shootPS;
    public void ShootAction()
    {
        // 1. Позиция курсора на экране
        Vector2 mousePos = Mouse.current.position.ReadValue();
        float distanceToPlane = -cam.transform.position.z; // если камера стоит в отрицательном Z, например z = -10

        Vector2 worldPos = cam.ScreenToWorldPoint(new Vector3(mousePos.x, mousePos.y, distanceToPlane));


        // 3. Вектор от объекта до курсора
        Vector2 origin = transform.position;
        Vector2 dir = ((Vector2)worldPos - origin);

        if (dir.sqrMagnitude < 0.0001f)
            return; // курсор практически на объекте — стрелять некуда

        dir.Normalize();

        shootPS.Play();
        // 4. Рейкаст
        int count = Physics2D.Raycast(
            transform.position,
            dir,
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
    public Transform attackPoint;
    public float attackRange;

    public void DealDamage()
    {
        targetsHitCount = Physics2D.OverlapCircle(attackPoint.position, attackRange, contactFilter, targetsHinColl);

        for (int i = 0; i < targetsHitCount; i++)
        {
            if (targetsHinColl[i].TryGetComponent(out HP hp))
            {
                hp.TakeDamage(1, transform.position.x);
            }
        }
    }

    public void OnDrawGizmos()
    {
        Gizmos.color = UnityEngine.Color.red;

        Gizmos.DrawWireSphere(attackPoint.position, attackRange);

    }
    private void RotateMainBody()
    {
        if (Mouse.current == null || mainCamera == null)
            return;

        Vector2 mouseScreen = Mouse.current.position.ReadValue();

        Vector3 mouseWorld = mainCamera.ScreenToWorldPoint(
            new Vector3(mouseScreen.x, mouseScreen.y, -mainCamera.transform.position.z + MainBody.position.z)
        );

        Vector2 direction = (Vector2)(mouseWorld - MainBody.position);

        if (direction.sqrMagnitude < 0.001f)
            return;

        float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg ;

        MainBody.rotation = Quaternion.Euler(0f, 0f, angle );
    }

    private void RotateLegs()
    {
        if (moveInput.sqrMagnitude < 0.001f)
            return;

        float angle = Mathf.Atan2(moveInput.y, moveInput.x) * Mathf.Rad2Deg;

        Legs.rotation = Quaternion.Euler(0f, 0f, angle);
    }

    protected virtual void OnMove(InputAction.CallbackContext ctx)
    {
        moveInput = ctx.ReadValue<Vector2>();
    }

    private void AttackButton(InputAction.CallbackContext ctx)
    {
        anim.SetTrigger("Attack");
    }

    private void ShootButton(InputAction.CallbackContext ctx)
    {
        anim.SetTrigger("Shoot");
    }

    public void ShootNow()
    {
        //psShoot.Play();
    }

    private void ButtonJump(InputAction.CallbackContext ctx)
    {

    }
}