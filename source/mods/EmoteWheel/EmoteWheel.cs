// Emote wheel: press B, then click an emote or press its number
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;

public static class ModEntry
{
    public static void Load()
    {
        GameObject go = new GameObject("EmoteWheel");
        UnityEngine.Object.DontDestroyOnLoad(go);
        go.hideFlags = HideFlags.HideAndDontSave;
        go.AddComponent<EmoteWheelBehaviour>();
    }
}

public class EmoteWheelBehaviour : MonoBehaviour
{
    const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    bool open;
    CursorLockMode oldLock;
    bool oldVisible;
    Component emotes;
    List<UnityEngine.Object> items = new List<UnityEngine.Object>();
    List<string> names = new List<string>();

    void OnGUI()
    {
        try { Draw(); }
        catch (Exception e) { Report("error: " + e); Close(); }
    }

    // The game locks the mouse again every frame, so free it after the game has run
    void LateUpdate()
    {
        if (!open) return;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    void Draw()
    {
        Event ev = Event.current;
        if (ev.type == EventType.KeyDown && ev.keyCode == KeyCode.B)
        {
            if (open) Close(); else Open();
            ev.Use();
            return;
        }
        if (!open) return;
        if (emotes == null) { Close(); return; }

        if (ev.type == EventType.KeyDown)
        {
            if (ev.keyCode == KeyCode.Escape) { Close(); return; }
            int number = ev.keyCode - KeyCode.Alpha1;
            if (number >= 0 && number < 9 && number < items.Count) { ev.Use(); Play(number); return; }
        }

        float cx = Screen.width / 2f;
        float cy = Screen.height / 2f;
        float radius = Mathf.Min(cx, cy) * 0.7f;
        GUI.Box(new Rect(cx - 70, cy - 25, 140, 50), "EMOTES\nB to close");
        for (int i = 0; i < items.Count; i++)
        {
            float angle = i * Mathf.PI * 2f / items.Count - Mathf.PI / 2f;
            Rect r = new Rect(cx + Mathf.Cos(angle) * radius - 70, cy + Mathf.Sin(angle) * radius - 22, 140, 44);
            string label = (i < 9 ? (i + 1) + ". " : "") + names[i];
            if (GUI.Button(r, label)) { Play(i); return; }
        }
    }

    void Open()
    {
        Assembly game = null;
        foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            if (a.GetName().Name == "Assembly-CSharp") { game = a; break; }
        if (game == null) { Report("game code not found"); return; }

        Type playerType = game.GetType("Player");
        Type emoteType = game.GetType("PlayerEmotes");
        Type itemType = game.GetType("Item");
        if (playerType == null || emoteType == null || itemType == null) { Report("emote classes not found"); return; }

        FieldInfo localField = playerType.GetField("localPlayer", All);
        PropertyInfo localProperty = playerType.GetProperty("localPlayer", All);
        object local = localField != null ? localField.GetValue(null)
            : localProperty != null ? localProperty.GetValue(null, null) : null;
        Component player = local as Component;
        if (player == null) { Report("no local player yet (join a game first)"); return; }
        emotes = player.GetComponentInChildren(emoteType);
        if (emotes == null) { Report("player has no PlayerEmotes"); return; }

        items.Clear();
        names.Clear();
        FieldInfo category = itemType.GetField("Category", All);
        FieldInfo displayName = itemType.GetField("displayName", All);
        foreach (UnityEngine.Object item in Resources.FindObjectsOfTypeAll(itemType))
        {
            if (category == null || !category.GetValue(item).ToString().Contains("Emote")) continue;
            string name = displayName == null ? null : displayName.GetValue(item) as string;
            if (string.IsNullOrEmpty(name)) name = item.name;
            if (names.Contains(name)) continue;
            items.Add(item);
            names.Add(name);
        }
        Report("found " + items.Count + " emotes");
        if (items.Count == 0) return;

        oldLock = Cursor.lockState;
        oldVisible = Cursor.visible;
        open = true;
    }

    void Close()
    {
        if (!open) return;
        open = false;
        Cursor.lockState = oldLock;
        Cursor.visible = oldVisible;
    }

    void Play(int index)
    {
        Close();
        MethodInfo play = emotes.GetType().GetMethod("PlayEmote", All);
        if (play == null) { Report("PlayEmote not found"); return; }
        play.Invoke(emotes, new object[] { items[index] });
    }

    void Report(string text)
    {
        string log = Path.Combine(Path.Combine(Path.GetDirectoryName(Application.dataPath), "CWMods"), "log.txt");
        File.AppendAllText(log, "[EmoteWheel] " + text + Environment.NewLine);
    }
}
