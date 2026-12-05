using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

public class Connector : MonoBehaviour
{
    [SerializeField]
    public List<EV> data;

    public void Activate(string s)
    {
        /*
        if (data.TryGetValue(s, out UnityEvent ev))
        {
            ev.Invoke();
        }
        else
        {
            Debug.LogError(s + " is not in dict");
        }
        */

        bool finded = false;
        foreach (EV e in data)
        {
            if (e.name == s)
            {
                e.Activate();

                finded = true;
                break;
            }
        }
        if (!finded)
        {
            Debug.LogError(s + " is not in dict");
        }
    }
}
[Serializable]
public class EV
{
    public string name;
    public UnityEvent ev;

    public void Activate()
    {
        ev?.Invoke();
    }
}