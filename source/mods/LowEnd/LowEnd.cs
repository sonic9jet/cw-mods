// Low-end settings: press O for the menu, then click or press a number
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;

public static class ModEntry
{
    public static void Load()
    {
        GameObject go = new GameObject("LowEnd");
        UnityEngine.Object.DontDestroyOnLoad(go);
        go.hideFlags = HideFlags.HideAndDontSave;
        go.AddComponent<LowEndBehaviour>();
    }
}

public class LowEndBehaviour : MonoBehaviour
{
    static readonly string[] Titles = { "Resolution scale", "Shadows", "Textures", "Anti-aliasing", "Distant detail", "FPS limit" };
    static readonly string[][] Choices =
    {
        new string[] { "Game default", "85%", "70%", "50%" },
        new string[] { "Game default", "Short", "Off" },
        new string[] { "Game default", "Half", "Quarter" },
        new string[] { "Game default", "Off" },
        new string[] { "Game default", "Low" },
        new string[] { "Game default", "30", "60", "Unlimited" }
    };

    int[] picked = new int[6];
    Dictionary<string, object> originals = new Dictionary<string, object>();
    bool open;
    bool oldVisible;
    CursorLockMode oldLock;
    float next;
    float fps;

    void Start()
    {
        try
        {
            string[] saved = File.ReadAllText(FilePath("lowend.txt")).Split(',');
            for (int i = 0; i < picked.Length && i < saved.Length; i++)
                picked[i] = Mathf.Clamp(int.Parse(saved[i]), 0, Choices[i].Length - 1);
        }
        catch { } // no saved settings yet
    }

    void Update()
    {
        if (Time.unscaledDeltaTime > 0f) fps = Mathf.Lerp(fps, 1f / Time.unscaledDeltaTime, 0.05f);
        // Re-apply now and then, because the game can reset its own settings
        if (Time.unscaledTime < next) return;
        next = Time.unscaledTime + 2f;
        ApplyAll();
    }

    void LateUpdate()
    {
        if (!open) return;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    void OnGUI()
    {
        Event ev = Event.current;
        if (ev.type == EventType.KeyDown && ev.keyCode == KeyCode.O)
        {
            Toggle();
            ev.Use();
            return;
        }
        if (!open) return;

        if (ev.type == EventType.KeyDown)
        {
            if (ev.keyCode == KeyCode.Escape) { Toggle(); return; }
            int number = ev.keyCode - KeyCode.Alpha1;
            if (number >= 0 && number < picked.Length) { Cycle(number); ev.Use(); }
            if (ev.keyCode == KeyCode.Alpha0) { Preset(new int[6]); ev.Use(); }
            if (ev.keyCode == KeyCode.Alpha9) { Preset(new int[] { 2, 2, 1, 1, 1, 2 }); ev.Use(); }
        }

        GUI.Box(new Rect(20, 20, 320, 310), "LOW-END SETTINGS   " + Mathf.RoundToInt(fps) + " FPS");
        for (int i = 0; i < picked.Length; i++)
            if (GUI.Button(new Rect(30, 50 + i * 32, 300, 28), (i + 1) + ". " + Titles[i] + ": " + Choices[i][picked[i]]))
                Cycle(i);
        if (GUI.Button(new Rect(30, 250, 300, 28), "9. Low-end preset")) Preset(new int[] { 2, 2, 1, 1, 1, 2 });
        if (GUI.Button(new Rect(30, 282, 300, 28), "0. Reset to game default")) Preset(new int[6]);
    }

    void Toggle()
    {
        open = !open;
        if (open)
        {
            oldLock = Cursor.lockState;
            oldVisible = Cursor.visible;
        }
        else
        {
            Cursor.lockState = oldLock;
            Cursor.visible = oldVisible;
        }
    }

    void Cycle(int i)
    {
        picked[i] = (picked[i] + 1) % Choices[i].Length;
        Changed();
    }

    void Preset(int[] values)
    {
        picked = values;
        Changed();
    }

    void Changed()
    {
        ApplyAll();
        string[] text = new string[picked.Length];
        for (int i = 0; i < picked.Length; i++) text[i] = picked[i].ToString();
        try { File.WriteAllText(FilePath("lowend.txt"), string.Join(",", text)); }
        catch (Exception e) { Report("could not save: " + e.Message); }
    }

    void ApplyAll()
    {
        Type quality = typeof(QualitySettings);
        object pipeline = GraphicsSettings.currentRenderPipeline;

        float[] scales = { 1f, 0.85f, 0.7f, 0.5f };
        float[] shadows = { 0f, 15f, 0f };
        if (pipeline != null)
        {
            Set(pipeline.GetType(), pipeline, "renderScale", picked[0] == 0 ? null : (object)scales[picked[0]]);
            Set(pipeline.GetType(), pipeline, "shadowDistance", picked[1] == 0 ? null : (object)shadows[picked[1]]);
            Set(pipeline.GetType(), pipeline, "msaaSampleCount", picked[3] == 0 ? null : (object)1);
        }
        Set(quality, null, "shadowDistance", picked[1] == 0 ? null : (object)shadows[picked[1]]);
        Set(quality, null, "globalTextureMipmapLimit", picked[2] == 0 ? null : (object)picked[2]);
        Set(quality, null, "antiAliasing", picked[3] == 0 ? null : (object)0);
        Set(quality, null, "lodBias", picked[4] == 0 ? null : (object)0.6f);

        int[] limits = { 0, 30, 60, -1 };
        Set(quality, null, "vSyncCount", picked[5] == 0 ? null : (object)0);
        Set(typeof(Application), null, "targetFrameRate", picked[5] == 0 ? null : (object)limits[picked[5]]);
    }

    // Changes one setting and remembers the old value; null puts the old value back
    void Set(Type type, object target, string name, object value)
    {
        try
        {
            PropertyInfo p = type.GetProperty(name, BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static);
            if (p == null || !p.CanWrite) return;
            string key = (target == null ? type.Name : target.GetHashCode().ToString()) + "." + name;
            if (value == null)
            {
                object old;
                if (!originals.TryGetValue(key, out old)) return;
                p.SetValue(target, old, null);
                originals.Remove(key);
                return;
            }
            if (!originals.ContainsKey(key)) originals[key] = p.GetValue(target, null);
            p.SetValue(target, value, null);
        }
        catch (Exception e) { Report(name + ": " + e.Message); }
    }

    static string FilePath(string file)
    {
        return Path.Combine(Path.Combine(Path.GetDirectoryName(Application.dataPath), "CWMods"), file);
    }

    void Report(string text)
    {
        File.AppendAllText(FilePath("log.txt"), "[LowEnd] " + text + Environment.NewLine);
    }
}
