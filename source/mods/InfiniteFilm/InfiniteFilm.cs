// Unlimited film: keeps refilling the camera's remaining recording time
using System;
using System.IO;
using System.Reflection;
using UnityEngine;

public static class ModEntry
{
    public static void Load()
    {
        GameObject go = new GameObject("InfiniteFilm");
        UnityEngine.Object.DontDestroyOnLoad(go);
        go.hideFlags = HideFlags.HideAndDontSave;
        go.AddComponent<InfiniteFilmBehaviour>();
    }
}

public class InfiniteFilmBehaviour : MonoBehaviour
{
    const BindingFlags All = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    float next;
    float nextSearch;
    UnityEngine.Object[] cameras = new UnityEngine.Object[0];
    string last;
    Type cameraType;
    Type filmType;

    void Update()
    {
        if (Time.unscaledTime < next) return;
        next = Time.unscaledTime + 1f;
        try { Refill(); }
        catch (Exception e) { Report("error: " + e.Message); }
    }

    void Refill()
    {
        if (filmType == null)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (a.GetName().Name != "Assembly-CSharp") continue;
                cameraType = a.GetType("VideoCamera");
                filmType = a.GetType("VideoInfoEntry");
                break;
            }
            if (cameraType == null || filmType == null) { Report("camera classes not found"); return; }
        }

        FieldInfo left = filmType.GetField("timeLeft", All);
        FieldInfo max = filmType.GetField("maxTime", All);
        if (left == null || max == null) { Report("film time fields not found"); return; }

        // Looking for cameras is slow, so only do it every 5 seconds
        if (Time.unscaledTime >= nextSearch)
        {
            nextSearch = Time.unscaledTime + 5f;
            cameras = Resources.FindObjectsOfTypeAll(cameraType);
        }
        foreach (UnityEngine.Object camera in cameras)
        {
            if (camera == null) continue;
            foreach (FieldInfo f in cameraType.GetFields(All))
            {
                object film = f.GetValue(camera);
                if (film == null || !filmType.IsInstanceOfType(film)) continue;
                left.SetValue(film, max.GetValue(film));
                Report("refilling film");
            }
        }
    }

    void Report(string text)
    {
        if (text == last) return;
        last = text;
        string log = Path.Combine(Path.Combine(Path.GetDirectoryName(Application.dataPath), "CWMods"), "log.txt");
        File.AppendAllText(log, "[InfiniteFilm] " + text + Environment.NewLine);
    }
}
