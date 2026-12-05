using System.Drawing;
using Unity.VisualScripting;
using UnityEngine;
using UnityEngine.UIElements;

public class GroundDetection : MonoBehaviour
{

    public Collider2D collider2d;

    public LayerMask platformLayer;

    public bool isGrounded;
     
    [SerializeField] float extraHeight = 0.001f;

    RaycastHit2D[] hits = new RaycastHit2D[16];

    ContactFilter2D contactFilter;

    private void Start()
    {
        contactFilter = new ContactFilter2D();
        contactFilter.layerMask = platformLayer;
        contactFilter.useLayerMask = true;

    }

    private void FixedUpdate()
    {

        isGrounded = Physics2D.Raycast(collider2d.bounds.center, Vector2.down, contactFilter, hits, extraHeight + collider2d.bounds.size.y/2) > 0;

        
    }



    private void OnDrawGizmos()
    {
        Gizmos.color = UnityEngine.Color.red ;

        Vector3 start = collider2d.bounds.center;
        Vector3 end = start -  new Vector3(0,  extraHeight + collider2d.bounds.size.y / 2, 0);

        Gizmos.DrawLine(start, end);
    }


}
