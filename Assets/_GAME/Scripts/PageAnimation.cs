using UnityEngine;

public class PageAnimation : Page
{
    [SerializeField] Animator anim;

    public override void OnEnterPage()
    {
        print("EnterNewPage");
        anim.SetTrigger("Activate");
    }
    public void OnAnimationEnd()
    {
        GameManager.Instance.GoNextPage();
    }
}
