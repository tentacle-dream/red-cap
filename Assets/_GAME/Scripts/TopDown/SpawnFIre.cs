using DG.Tweening;
using UnityEngine;

public class SpawnFIre : MonoBehaviour
{
    [SerializeField] Projectile firebolt;
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        transform.DOScale(1, 2).OnComplete(() =>
        {
                firebolt.transform.parent = null;
                firebolt.gameObject.SetActive(true);
                Vector3 dir = PlayerController.Instance.transform.position - transform.position;

                // ќбнул€ем Z Ч работаем в плоскости XY
                dir.z = 0f;
                float angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
                firebolt.transform.rotation = Quaternion.Euler(0f, 0f, angle);
                Destroy(gameObject);
            
        });
    }

}
