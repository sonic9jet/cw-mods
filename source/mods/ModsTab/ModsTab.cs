// Mods page: press L, then order our items. The game's own drone delivers them.
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;

public static class ModEntry
{
    public static void Load()
    {
        GameObject go = new GameObject("ModsPage");
        UnityEngine.Object.DontDestroyOnLoad(go);
        go.hideFlags = HideFlags.HideAndDontSave;
        go.AddComponent<ModsPageBehaviour>();
    }
}

public class ModsPageBehaviour : MonoBehaviour
{
    const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    bool open;
    bool oldVisible;
    CursorLockMode oldLock;
    string message = "";
    float nextOrder;
    Assembly game;
    List<UnityEngine.Object> items = new List<UnityEngine.Object>();

    void LateUpdate()
    {
        if (!open) return;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    void OnGUI()
    {
        try { Draw(); }
        catch (Exception e)
        {
            Exception cause = e.InnerException ?? e;
            message = "Something went wrong, see log.txt";
            Report("error: " + cause.Message);
        }
    }

    void Draw()
    {
        Event ev = Event.current;
        if (ev.type == EventType.KeyDown && ev.keyCode == KeyCode.L)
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
            if (number >= 0 && number < items.Count) { ev.Use(); Order(items[number]); return; }
        }

        float x = Screen.width / 2f - 170;
        float y = Screen.height / 2f - 140;
        GUI.Box(new Rect(x, y, 340, 100 + items.Count * 36), "MODS PAGE  (L to close)");
        for (int i = 0; i < items.Count; i++)
        {
            string label = (i + 1) + ". Order " + Label(items[i]);
            if (GUI.Button(new Rect(x + 20, y + 35 + i * 36, 300, 30), label)) Order(items[i]);
        }
        GUI.Label(new Rect(x + 20, y + 40 + items.Count * 36, 300, 50),
            items.Count == 0 ? "No mod items found. Check log.txt" : message);
    }

    void Toggle()
    {
        open = !open;
        if (open)
        {
            oldLock = Cursor.lockState;
            oldVisible = Cursor.visible;
            message = "";
            FindItems();
        }
        else
        {
            Cursor.lockState = oldLock;
            Cursor.visible = oldVisible;
        }
    }

    static object Get(object target, string name)
    {
        FieldInfo f = target.GetType().GetField(name, All);
        if (f == null) throw new Exception("missing field " + name);
        return f.GetValue(target);
    }

    static string Label(UnityEngine.Object item)
    {
        string name = Get(item, "displayName") as string;
        return string.IsNullOrEmpty(name) ? item.name : name;
    }

    // Our items, plus the video camera
    void FindItems()
    {
        items.Clear();
        foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            if (a.GetName().Name == "Assembly-CSharp") { game = a; break; }
        if (game == null) return;
        Type itemType = game.GetType("Item");
        Type cameraType = game.GetType("VideoCamera");
        if (itemType == null) return;

        bool haveCamera = false;
        string found = "";
        foreach (UnityEngine.Object item in Resources.FindObjectsOfTypeAll(itemType))
        {
            bool ours = item.name == "Blaster" || item.name == "NightCam" || item.name == "CloneButton" || item.name == "PortalGun";
            if (!ours && !haveCamera && cameraType != null && item.name.Contains("Camera"))
            {
                GameObject body = Get(item, "itemObject") as GameObject;
                ours = haveCamera = body != null && body.GetComponentInChildren(cameraType, true) != null;
            }
            if (!ours) continue;
            items.Add(item);
            found += " " + item.name + "=" + Get(item, "id");
        }
        Report("page items:" + found);
    }

    // Asks the game to send its delivery drone with the item
    void Order(UnityEngine.Object item)
    {
        if (Time.unscaledTime < nextOrder) return;
        Type shopType = game.GetType("ShopHandler");
        PropertyInfo instance = shopType == null ? null : shopType.GetProperty("Instance", All);
        Component shop = instance == null ? null : instance.GetValue(null, null) as Component;
        if (shop == null) { message = "You can only order where the shop is."; return; }

        object view = Get(shop, "m_PhotonView");
        Type targetType = null;
        foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            if (targetType == null) targetType = a.GetType("Photon.Pun.RpcTarget");
        if (view == null || targetType == null) { message = "Ordering is not available."; return; }
        MethodInfo rpc = view.GetType().GetMethod("RPC", new Type[] { typeof(string), targetType, typeof(object[]) });

        byte[] ids = { Convert.ToByte(Get(item, "id")) };
        rpc.Invoke(view, new object[] { "RPCA_SpawnDrone", Enum.Parse(targetType, "All"), new object[] { ids } });
        nextOrder = Time.unscaledTime + 3f;
        message = Label(item) + " is on the way. Look for the drone.";
        Report("ordered " + item.name);
    }

    void Report(string text)
    {
        string log = Path.Combine(Path.Combine(Path.GetDirectoryName(Application.dataPath), "CWMods"), "log.txt");
        File.AppendAllText(log, "[ModsPage] " + text + Environment.NewLine);
    }
}
