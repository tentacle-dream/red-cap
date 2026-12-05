using DG.Tweening;
using TriInspector;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public class Settings : MonoBehaviour
{
    [SerializeField] AudioMixer mixer;

    [SerializeField, ReadOnly] int volumeSounds = 6;
    [SerializeField, ReadOnly] int volumeBackground = 6;

    [SerializeField] GameObject[] musicElements;

    [SerializeField] Transform StopElement;

    public Button btnSoundPlus, btnSoundMinus, btnBackgroundPlus, btnBackgroundMinus;

    [SerializeField] CanvasGroup canvasGroup;

    [SerializeField] InputActionReference inputPause;

    

    private void Start()
    {
        inputPause.action.Enable();
        inputPause.action.performed += ShowMenu;
        if (PlayerPrefs.HasKey("MixerSounds"))
        {
            volumeSounds = PlayerPrefs.GetInt("MixerSounds");
        }
        else
        {
            PlayerPrefs.SetInt("MixerSounds", 6);
        }
        mixer.SetFloat("Sounds", Mathf.Log10((float)volumeSounds / 10f) * 20);

        if (PlayerPrefs.HasKey("MixerBackground"))
        {
            volumeBackground = PlayerPrefs.GetInt("MixerBackground");
        }
        else
        {
            PlayerPrefs.SetInt("MixerBackground", 6);
        }
        mixer.SetFloat("Background", Mathf.Log10((float)volumeBackground / 10f) * 20);

        for (int i = 0; i < 10; i++)
        {
            musicElements[i].SetActive(i < volumeBackground ? true : false);
        }
        StopElement.localScale = (float) volumeSounds / 10f * Vector3.one;


        if (volumeBackground == 1)
        {
            btnBackgroundMinus.interactable = false;
        }
        else
        {
            btnBackgroundMinus.interactable = true;

        }


        if (volumeBackground == 10)
        {
            btnBackgroundPlus.interactable = false;
        }
        else
        {
            btnBackgroundPlus.interactable = true;

        }


        if (volumeSounds == 1)
        {
            btnSoundMinus.interactable = false;
        }
        else
        {
            btnSoundMinus.interactable = true;

        }


        if (volumeSounds == 10)
        {
            btnSoundPlus.interactable = false;
        }
        else
        {
            btnSoundPlus.interactable = true;

        }
    }

    public void ChangeSound(int v)
    {
        volumeSounds += v;
        volumeSounds = Mathf.Clamp(volumeSounds, 1, 10);


        StopElement.localScale = (float)volumeSounds / 10f * Vector3.one;

        mixer.SetFloat("Sounds", Mathf.Log10((float)volumeSounds / 10f) * 20);

        if (volumeSounds == 1)
        {
            btnSoundMinus.interactable = false;
        }
        else
        {
            btnSoundMinus.interactable = true;

        }


        if (volumeSounds == 10)
        {
            btnSoundPlus.interactable = false;
        }
        else
        {
            btnSoundPlus.interactable = true;

        }

        PlayerPrefs.SetInt("MixerSounds", volumeSounds);
    }
    public void ChangeBackground(int v)
    {
        volumeBackground += v;
        volumeBackground = Mathf.Clamp(volumeBackground, 1, 10);
        for (int i = 0; i < 10; i++)
        {
            musicElements[i].SetActive(i <  volumeBackground ? true : false);
        }
        mixer.SetFloat("Background", Mathf.Log10((float)volumeBackground / 10f) * 20);

        if (volumeBackground == 1)
        {
            btnBackgroundMinus.interactable = false;
        }
        else
        {
            btnBackgroundMinus.interactable = true;

        }


        if (volumeBackground == 10)
        {
            btnBackgroundPlus.interactable = false;
        }
        else
        {
            btnBackgroundPlus.interactable = true;

        }
        PlayerPrefs.SetInt("MixerBackground", volumeBackground);

    }

    public void ShowMenu()
    {
        Time.timeScale = 0;
        canvasGroup.gameObject.SetActive(true);
        canvasGroup.DOFade(1, 1).SetUpdate(true);
    }

    public void ShowMenu(InputAction.CallbackContext ctx)
    {
        Time.timeScale = 0;
        canvasGroup.gameObject.SetActive(true);
        canvasGroup.DOFade(1, 1).SetUpdate(true);
    }
    public void HideMenu()
    {
        canvasGroup.DOFade(0, 1).SetUpdate(true).OnComplete(() =>
        {
            canvasGroup.gameObject.SetActive(false);
            Time.timeScale =   1 ;
        });
    }
}
