using DG.Tweening;
using NUnit.Framework;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class ColorHit : MonoBehaviour
{
    private Coroutine colorCoroutine;
    [SerializeField]  CanvasGroup targetMaterial;
    public List<GameObject> blood;

    private void Awake()
    {
    }

    public void FlashRed()
    {
        if (blood.Count > 0)
        {
            int i = Random.Range(0, blood.Count);
            blood[i].SetActive(true);
            blood[i].transform.Rotate(new Vector3(0, 0, Random.Range(0, 360)));
            blood.RemoveAt(i);
        }
        if (colorCoroutine != null)
            StopCoroutine(colorCoroutine);

        colorCoroutine = StartCoroutine(FlashRedRoutine());
    }

    private IEnumerator FlashRedRoutine()
    {
        targetMaterial.DOFade(.8f, 0.3f);
        yield return new WaitForSeconds(0.3f);

        targetMaterial.DOFade(0, 0.5f);
        yield return new WaitForSeconds(0.5f);

        colorCoroutine = null;
    }
}
