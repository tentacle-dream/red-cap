using DG.Tweening;
using System.Collections.Generic;
using TriInspector;
using UnityEngine;
using UnityEngine.InputSystem;

public class GameManager : MonoBehaviour
{

    [SerializeField] Transform mainCamera;


    [SerializeField]
    CanvasGroup canvasSpace;

    [SerializeField] List<Page> pages;

    public static GameManager Instance;


    public Material _standartMaterial;
    public Material _hitMaterial;

    public InputActionReference time;
    public InputActionReference space;

    public bool isReadyToNextPage = false;

    void Awake()
    {
        Instance = this; 
        
            // 1. Отключаем VSync, иначе targetFrameRate будет игнорироваться
            QualitySettings.vSyncCount = 0;

            // 2. Устанавливаем целевой лимит в 60 кадров в секунду
            Application.targetFrameRate = 60;
        
    }
    private void OnEnable()
    {
        time.action.performed += TimeSet;
        space.action.performed += SpaceINput;
    }
    private void OnDisable()
    {
        time.action.performed -= TimeSet;
        space.action.performed -= SpaceINput;
    }
    private void TimeSet(InputAction.CallbackContext ctx)
    {
        if (Time.timeScale == 1)
        {
            Time.timeScale = .1f;
        }
        else
        {
            Time.timeScale = 1f;
        }
    }
    public void SetReady()
    {
        pages[currentPage].OnClosingPage();
        isReadyToNextPage = true;
        canvasSpace.DOFade(1, 1);
        
    }
    private void SpaceINput(InputAction.CallbackContext ctx)
    {
        if (isReadyToNextPage)
        {
            GoNextPage();
            isReadyToNextPage = false;
            canvasSpace.DOFade(0, 1);
        }
    }
    public void SetCursor(bool i)
    {
        Cursor.visible = i; 
    }
    // Update is called once per frame
    void Update()
    {

    }

    [SerializeField, ReadOnly] int currentPage = 0;

    [Button("Prev")]
    public void CameraPrev()
    {
        if (currentPage >= 1)
        {
            currentPage--;
            mainCamera.transform.position = pages[currentPage].ForCameraTransform.position;
            mainCamera.transform.rotation = pages[currentPage].ForCameraTransform.rotation;
        }
    }
    [Button("Next")]
    public void CameraNext()
    {
        if (currentPage < pages.Count - 1)
        {
            currentPage++;
            mainCamera.transform.position = pages[currentPage].ForCameraTransform.position;
            mainCamera.transform.rotation = pages[currentPage].ForCameraTransform.rotation;
        }
    }

    [Button("Test")]
    public void GoNextPage()
    {
        if (currentPage < pages.Count - 1)
        {
            //Вырубаем сцену предыдущую
            

            currentPage++;



            mainCamera.transform.DOMove(pages[currentPage].ForCameraTransform.position, 1);
            mainCamera.transform.DORotate(pages[currentPage].ForCameraTransform.eulerAngles, 1);
            pages[currentPage].OpenPage();
            pages[currentPage].PageRenderer.material.DOFade(1, 1).OnComplete(() =>
            {
                pages[currentPage].OnEnterPage();
                pages[currentPage - 1].OnClosedPage();
            });
           
        }
    }
}
