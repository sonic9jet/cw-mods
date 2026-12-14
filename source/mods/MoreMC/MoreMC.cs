// Press M to get 100 MC (MetaCoins)
using System;
using System.IO;
using System.Reflection;
using UnityEngine;

public static class ModEntry
{
    public static void Load()
    {
        GameObject go = new GameObject("MoreMC");
        UnityEngine.Object.DontDestroyOnLoad(go);
        go.hideFlags = HideFlags.HideAndDontSave;
        go.AddComponent<MoreMCBehaviour>();
    }
}

public class MoreMCBehaviour : MonoBehaviour
{
    const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
    const int Amount = 100;
    bool pressed;

    void OnGUI()
    {
        Event ev = Event.current;
        if (ev.type == EventType.KeyDown && ev.keyCode == KeyCode.M) pressed = true;
    }

    void Update()
    {
        if (!pressed) return;
        pressed = false;
        try { AddCoins(); }
        catch (Exception e)
        {
            Exception cause = e.InnerException ?? e;
            Report("error: " + cause.Message);
        }
    }

    // Uses the game's own function for giving MetaCoins
    void AddCoins()
    {
        Assembly game = null;
        foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            if (a.GetName().Name == "Assembly-CSharp") { game = a; break; }
        if (game == null) { Report("game code not found"); return; }

        string others = "";
        foreach (Type type in game.GetTypes())
        {
            foreach (MethodInfo m in type.GetMethods(All))
            {
                if (!m.Name.Contains("MetaCoin")) continue;
                ParameterInfo[] p = m.GetParameters();
                if (m.Name != "AddMetaCoins" || p.Length != 1 || p[0].ParameterType != typeof(int))
                {
                    others += " " + type.Name + "." + m.Name + ";";
                    continue;
                }
                object target = null;
                if (!m.IsStatic)
                {
                    UnityEngine.Object[] found = typeof(UnityEngine.Object).IsAssignableFrom(type)
                        ? Resources.FindObjectsOfTypeAll(type) : new UnityEngine.Object[0];
                    if (found.Length == 0) continue;
                    target = found[0];
                }
                m.Invoke(target, new object[] { Amount });
                Report("added " + Amount + " MC using " + type.Name + "." + m.Name);
                return;
            }
        }
        Report("no way to add MC found. Related functions:" + others);
    }

    void Report(string text)
    {
        string log = Path.Combine(Path.Combine(Path.GetDirectoryName(Application.dataPath), "CWMods"), "log.txt");
        File.AppendAllText(log, "[MoreMC] " + text + Environment.NewLine);
    }
}
