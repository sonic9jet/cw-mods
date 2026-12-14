// Puts the video camera in the shop
using System;
using System.IO;
using System.Reflection;
using UnityEngine;

public static class ModEntry
{
    public static void Load()
    {
        GameObject go = new GameObject("BuyCamera");
        UnityEngine.Object.DontDestroyOnLoad(go);
        go.hideFlags = HideFlags.HideAndDontSave;
        go.AddComponent<BuyCameraBehaviour>();
    }
}

public class BuyCameraBehaviour : MonoBehaviour
{
    const BindingFlags All = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    const int Price = 100;
    static readonly string[] Preferred = { "Gadgets", "Gadget", "Misc", "Tools" };
    float next;
    bool done;

    void Update()
    {
        // The item has to be changed before the shop opens, so try until it is found
        if (done || Time.unscaledTime < next) return;
        next = Time.unscaledTime + 1f;
        try { AddCamera(); }
        catch (Exception e) { done = true; Report("error: " + e.Message); }
    }

    void AddCamera()
    {
        Assembly game = null;
        foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            if (a.GetName().Name == "Assembly-CSharp") { game = a; break; }
        if (game == null) return;
        Type itemType = game.GetType("Item");
        Type cameraType = game.GetType("VideoCamera");
        if (itemType == null || cameraType == null) { done = true; Report("camera classes not found"); return; }

        FieldInfo purchasable = itemType.GetField("purchasable", All);
        FieldInfo price = itemType.GetField("price", All);
        FieldInfo category = itemType.GetField("Category", All);
        FieldInfo prefab = itemType.GetField("itemObject", All);
        if (purchasable == null || price == null || category == null || prefab == null)
        {
            done = true;
            Report("shop fields not found");
            return;
        }

        foreach (UnityEngine.Object item in Resources.FindObjectsOfTypeAll(itemType))
        {
            GameObject body = prefab.GetValue(item) as GameObject;
            if (body == null || body.GetComponentInChildren(cameraType, true) == null) continue;
            purchasable.SetValue(item, true);
            price.SetValue(item, Price);
            category.SetValue(item, PickCategory(category.FieldType));
            done = true;
            Report("added " + item.name + " to " + category.GetValue(item));
        }
    }

    static object PickCategory(Type type)
    {
        foreach (string name in Preferred)
            if (Enum.IsDefined(type, name)) return Enum.Parse(type, name);
        foreach (string name in Enum.GetNames(type))
            if (name != "Invalid") return Enum.Parse(type, name);
        return Enum.ToObject(type, 0);
    }

    void Report(string text)
    {
        string log = Path.Combine(Path.Combine(Path.GetDirectoryName(Application.dataPath), "CWMods"), "log.txt");
        File.AppendAllText(log, "[BuyCamera] " + text + Environment.NewLine);
    }
}
