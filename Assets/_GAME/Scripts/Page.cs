using UnityEngine;
using TriInspector;
using UnityEngine.Events;
public class Page : MonoBehaviour
{

    public Camera mainCamera;
    public Transform ForCameraTransform;
    public Camera thisCamera;

    public MeshRenderer PageRenderer;


    [SerializeField] GameObject sceneObject;

    [SerializeField] UnityEvent uvOnOpen;

    [SerializeField] UnityEvent uvOnClosed;

    [Button("Set")]
    public void SetCameraTrans()
    {
        ForCameraTransform.position = mainCamera.transform.position;
        ForCameraTransform.rotation = mainCamera.transform.rotation;
    }
    public void OpenPage()
    {
        sceneObject.SetActive(true);
        uvOnOpen?.Invoke();
    }
    public virtual void OnEnterPage()
    {
        
    }
    public void OnClosedPage()
    {
        sceneObject.SetActive(false);
    }

    public void OnClosingPage()
    {
        thisCamera.gameObject.SetActive(false);
        uvOnClosed?.Invoke();
    }
}
