// Shop scroll: mouse wheel (or Up/Down arrows) scrolls the shop's item list
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;

public static class ModEntry
{
    public static void Load()
    {
        GameObject go = new GameObject("ShopScroll");
        UnityEngine.Object.DontDestroyOnLoad(go);
        go.hideFlags = HideFlags.HideAndDontSave;
        go.AddComponent<ShopScrollBehaviour>();
    }
}

public class ShopScrollBehaviour : MonoBehaviour
{
    const float Reach = 6f; // how close to the shop you must be, in metres

    Transform list;
    Vector3 home;
    float offset;
    string lastReport;

    void OnGUI()
    {
        Event ev = Event.current;
        int direction = 0;
        if (ev.type == EventType.ScrollWheel) direction = ev.delta.y > 0 ? 1 : -1;
        if (ev.type == EventType.KeyDown && ev.keyCode == KeyCode.DownArrow) direction = 1;
        if (ev.type == EventType.KeyDown && ev.keyCode == KeyCode.UpArrow) direction = -1;
        if (direction == 0) return;
        try { Scroll(direction); }
        catch (Exception e) { Report("error: " + e.Message); }
    }

    // The list is whichever object holds the most shop buttons
    Transform FindList()
    {
        Type buttonType = null;
        foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            if (a.GetName().Name == "Assembly-CSharp") { buttonType = a.GetType("ShopInteractibleItem"); break; }
        if (buttonType == null) { Report("shop button class not found"); return null; }

        Dictionary<Transform, int> counts = new Dictionary<Transform, int>();
        Transform best = null;
        foreach (UnityEngine.Object o in Resources.FindObjectsOfTypeAll(buttonType))
        {
            Component button = o as Component;
            if (button == null || !button.gameObject.scene.IsValid() || !button.gameObject.activeInHierarchy) continue;
            Transform parent = button.transform.parent;
            if (parent == null) continue;
            int count;
            counts.TryGetValue(parent, out count);
            counts[parent] = count + 1;
            if (best == null || count + 1 > counts[best]) best = parent;
        }
        if (best != null) Report("list '" + best.name + "' with " + counts[best] + " items");
        return best;
    }

    void Scroll(int direction)
    {
        Camera cam = Camera.main;
        if (cam == null) return;

        Transform found = FindList();
        if (found == null) return;
        if (found != list)
        {
            list = found;
            home = list.localPosition;
            offset = 0f;
        }
        if (Vector3.Distance(cam.transform.position, list.position) > Reach) return;

        // One scroll step is the gap between two rows
        List<float> rows = new List<float>();
        foreach (Transform child in list)
        {
            if (!child.gameObject.activeSelf) continue;
            float y = child.localPosition.y;
            bool seen = false;
            foreach (float row in rows)
                if (Mathf.Abs(row - y) < 0.001f) seen = true;
            if (!seen) rows.Add(y);
        }
        if (rows.Count < 2) { Report("only one row, nothing to scroll"); return; }
        rows.Sort();
        float step = rows[1] - rows[0];

        offset = Mathf.Clamp(offset + direction * step, 0f, step * (rows.Count - 1));
        list.localPosition = home + list.localRotation * new Vector3(0f, offset * list.localScale.y, 0f);
    }

    void Report(string text)
    {
        if (text == lastReport) return;
        lastReport = text;
        string log = Path.Combine(Path.Combine(Path.GetDirectoryName(Application.dataPath), "CWMods"), "log.txt");
        File.AppendAllText(log, "[ShopScroll] " + text + Environment.NewLine);
    }
}
