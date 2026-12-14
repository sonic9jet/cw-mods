// Free shop: sets the price of every item to 0
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;

public static class ModEntry
{
    public static void Load()
    {
        GameObject go = new GameObject("FreeShop");
        UnityEngine.Object.DontDestroyOnLoad(go);
        go.hideFlags = HideFlags.HideAndDontSave;
        go.AddComponent<FreeShopBehaviour>();
    }
}

public class FreeShopBehaviour : MonoBehaviour
{
    string scene;
    float changed;
    int done;
    static readonly float[] Delays = { 2f, 6f, 15f };
    string last;

    void Update()
    {
        // Scanning is slow, so only do it a few times after each new scene
        string current = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
        if (current != scene) { scene = current; changed = Time.unscaledTime; done = 0; }
        if (done >= Delays.Length || Time.unscaledTime < changed + Delays[done]) return;
        done++;
        try { MakeFree(); }
        catch (Exception e) { Report("error: " + e.Message); }
    }

    const BindingFlags All = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
    Assembly game;
    Dictionary<string, bool> found = new Dictionary<string, bool>();

    void MakeFree()
    {
        if (game == null)
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
                if (a.GetName().Name == "Assembly-CSharp") { game = a; break; }
        if (game == null) { Report("game code not found"); return; }

        Scan(typeof(ScriptableObject));
        Scan(typeof(MonoBehaviour));

        Report("free: " + string.Join(", ", new List<string>(found.Keys).ToArray()));
    }

    void Scan(Type kind)
    {
        foreach (UnityEngine.Object o in Resources.FindObjectsOfTypeAll(kind))
        {
            if (o.GetType().Assembly != game) continue;
            try { Visit(o, 0); }
            catch (Exception e) { Report("skipped " + o.GetType().Name + ": " + e.Message); }
        }
    }

    // Zeroes price fields, and follows lists and objects the shop may keep them in
    void Visit(object target, int depth)
    {
        for (Type t = target.GetType(); t != null && t.Assembly == game; t = t.BaseType)
        {
            foreach (FieldInfo f in t.GetFields(All))
            {
                string name = f.Name.ToLowerInvariant();
                bool isPrice = name.Contains("price");
                if (isPrice && f.FieldType == typeof(int)) { f.SetValue(target, 0); found[t.Name + "." + f.Name] = true; continue; }
                if (isPrice && f.FieldType == typeof(float)) { f.SetValue(target, 0f); found[t.Name + "." + f.Name] = true; continue; }
                if (depth >= 3) continue;

                object value = f.GetValue(target);
                if (value == null || value is UnityEngine.Object) continue;
                IList list = value as IList;
                IDictionary map = value as IDictionary;
                if (list != null)
                {
                    for (int i = 0; i < list.Count; i++)
                    {
                        object entry = list[i];
                        if (!IsGameData(entry)) continue;
                        Visit(entry, depth + 1);
                        if (entry.GetType().IsValueType) list[i] = entry;
                    }
                }
                else if (map != null)
                {
                    foreach (object key in new ArrayList(map.Keys))
                    {
                        object entry = map[key];
                        if (!IsGameData(entry)) continue;
                        Visit(entry, depth + 1);
                        if (entry.GetType().IsValueType) map[key] = entry;
                    }
                }
                else if (IsGameData(value))
                {
                    Visit(value, depth + 1);
                    if (f.FieldType.IsValueType) f.SetValue(target, value);
                }
            }
        }
    }

    bool IsGameData(object o)
    {
        return o != null && !(o is UnityEngine.Object) && !(o is Enum) && o.GetType().Assembly == game;
    }

    void Report(string text)
    {
        if (text == last) return;
        last = text;
        string log = Path.Combine(Path.Combine(Path.GetDirectoryName(Application.dataPath), "CWMods"), "log.txt");
        File.AppendAllText(log, "[FreeShop] " + text + Environment.NewLine);
    }
}
