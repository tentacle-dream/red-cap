
using System.Collections;
using UnityEngine;

public class EyeController : MonoBehaviour
{
    [SerializeField]
    private float delayFrom = 3;
    [SerializeField]
    private float delayTo = 4;

    [SerializeField]
    private GameObject eyeOpen, eyeClose;

    private void OnEnable()
    {
        if (eyeOpen != null)
            eyeOpen.SetActive(true);
        eyeClose.SetActive(false);
        StartCoroutine(EyeTimer());
    }
    private void OnDisable()
    {
        eyeClose.SetActive(false);
        StopAllCoroutines();
    }
    private IEnumerator EyeTimer()
    {
        while (true)
        {
            yield return new WaitForSeconds(Random.Range(delayFrom, delayTo) * Time.timeScale);

            if (eyeOpen != null)
                eyeOpen.SetActive(false);

            eyeClose.SetActive(true);

            yield return new WaitForSeconds(Random.Range(0.2f, 0.3f));

            if (eyeOpen != null)
                eyeOpen.SetActive(true);
            eyeClose.SetActive(false);
        }
    }

}
