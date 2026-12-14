// Diving bell compass: arrow and distance to the diving bell. K hides or shows it.
using System;
using System.IO;
using System.Reflection;
using UnityEngine;

public static class ModEntry
{
    public static void Load()
    {
        GameObject go = new GameObject("Compass");
        UnityEngine.Object.DontDestroyOnLoad(go);
        go.hideFlags = HideFlags.HideAndDontSave;
        go.AddComponent<CompassBehaviour>();
    }
}

public class CompassBehaviour : MonoBehaviour
{
    bool shown = true;
    float nextSearch;
    Type bellType;
    Transform bell;
    string lastReport;

    void Update()
    {
        // Looking for the bell is slow, so only do it every 3 seconds
        if (Time.unscaledTime < nextSearch) return;
        nextSearch = Time.unscaledTime + 3f;
        try { FindBell(); }
        catch (Exception e) { Report("error: " + e.Message); }
    }

    void FindBell()
    {
        if (bellType == null)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
                if (a.GetName().Name == "Assembly-CSharp") { bellType = a.GetType("DivingBell"); break; }
            if (bellType == null) { Report("diving bell class not found"); return; }
        }

        bell = null;
        foreach (UnityEngine.Object o in Resources.FindObjectsOfTypeAll(bellType))
        {
            Component c = o as Component;
            if (c == null || !c.gameObject.scene.IsValid() || !c.gameObject.activeInHierarchy) continue;
            bell = c.transform;
            Report("found the diving bell");
            break;
        }
    }

    void OnGUI()
    {
        Event ev = Event.current;
        if (ev.type == EventType.KeyDown && ev.keyCode == KeyCode.K) shown = !shown;
        Camera cam = Camera.main;
        if (!shown || bell == null || cam == null) return;

        Vector3 toBell = bell.position - cam.transform.position;
        Vector3 flat = new Vector3(toBell.x, 0f, toBell.z);
        Vector3 facing = new Vector3(cam.transform.forward.x, 0f, cam.transform.forward.z);
        float angle = Vector3.SignedAngle(facing, flat, Vector3.up);

        string height = "";
        if (toBell.y > 3f) height = "  (above you)";
        if (toBell.y < -3f) height = "  (below you)";

        Vector2 pivot = new Vector2(Screen.width / 2f, 50f);
        GUI.Box(new Rect(pivot.x - 110, 78, 220, 25), "Diving bell: " + Mathf.RoundToInt(toBell.magnitude) + " m" + height);

        // An arrow made of boxes, pointing up until it is turned toward the bell
        Matrix4x4 before = GUI.matrix;
        GUIUtility.RotateAroundPivot(angle, pivot);
        Color old = GUI.color;
        GUI.color = Color.yellow;
        for (int i = 0; i < 6; i++)
            GUI.DrawTexture(new Rect(pivot.x - 2 - i * 2, pivot.y - 22 + i * 3, 4 + i * 4, 3), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(pivot.x - 3, pivot.y - 4, 6, 22), Texture2D.whiteTexture);
        GUI.color = old;
        GUI.matrix = before;
    }

    void Report(string text)
    {
        if (text == lastReport) return;
        lastReport = text;
        string log = Path.Combine(Path.Combine(Path.GetDirectoryName(Application.dataPath), "CWMods"), "log.txt");
        File.AppendAllText(log, "[Compass] " + text + Environment.NewLine);
    }
}
