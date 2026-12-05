using UnityEngine;
using UnityEngine.Events;

public class TriggerZone : MonoBehaviour
{
    [SerializeField]
    private LayerMask lm;

    [SerializeField]
    UnityEvent uv;
    private void OnTriggerEnter2D(Collider2D collision)
    {
        if (((1<<collision.gameObject.layer) & lm.value) != 0)
        {
            uv?.Invoke();
            Destroy(gameObject);
        }
    }
}
