using System;
using System.Collections.Generic;
using System.Reflection.Metadata.Ecma335;
using TriInspector;
using UnityEngine;

public class SpriteSwapper : MonoBehaviour
{
    [SerializeField] List<SpriteToSwap> spriteToSwaps;

    [Button("SetInitial")]
    public void Initial()
    {
        Swap(false);
    }
    [Button("SetSwap")]
    public void SetSwap()
    {
        Swap(true);
    }

    public void Swap(bool isSwap)
    {
        switch (isSwap)
        {
            case(true):
                foreach(var spriteToSwap in spriteToSwaps)
                {
                    spriteToSwap.SetSwap();
                }
                break;
            case(false):
                foreach (var spriteToSwap in spriteToSwaps)
                {
                    spriteToSwap.SetInitial();
                }
                break;
        }
    }

}

[Serializable]
public class SpriteToSwap
{
    [SerializeField] SpriteRenderer sr;
    [SerializeField] SpriteRenderer srSwap;
    [SerializeField] int initialLayer;
    [SerializeField] int swapLayer;

    public bool isSwapSprite = false;
    [SerializeField] GameObject baseSprite;
    [SerializeField] GameObject swapSprite;

    public void SetInitial()
    {
        /*
        sr.sortingOrder = initialLayer;
        if (srSwap != null)
            srSwap.sortingOrder = initialLayer;
        */
        if (isSwapSprite)
        {
            
            if (swapSprite!=null)
                swapSprite?.SetActive(false);
            if (baseSprite != null)
                baseSprite?.SetActive(true);
        }
    }
    public void SetSwap()
    {
        /*
       sr.sortingOrder = swapLayer;
        
            if (srSwap != null)
                srSwap.sortingOrder = swapLayer;
       */
        if (isSwapSprite)
        {
            if (swapSprite!=null) 
                swapSprite?.SetActive(true);
            if (baseSprite != null)
                baseSprite?.SetActive(false);
        }
    }
}