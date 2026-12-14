// Nightcam: a video camera with night vision. It switches on while you hold it, J turns it off and on
using System;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;

public static class ModEntry
{
    public static void Load()
    {
        GameObject go = new GameObject("NightCamMod");
        UnityEngine.Object.DontDestroyOnLoad(go);
        go.hideFlags = HideFlags.HideAndDontSave;
        go.AddComponent<NightCamBehaviour>();
    }
}

public class NightCamBehaviour : MonoBehaviour
{
    const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    bool done;
    float next;
    Shader shader;
    int layer;
    string lastReport;
    UnityEngine.Object camItem;
    bool switchedOn = true;
    bool backup;          // if the hand check fails, J turns night vision on anywhere
    bool manual;
    bool active;
    Light lamp;
    Color oldAmbient;
    AmbientMode oldMode;
    bool oldFog;

    void Update()
    {
        if (done || Time.unscaledTime < next) return;
        next = Time.unscaledTime + 0.5f;
        try { AddCamera(); }
        catch (Exception e)
        {
            done = true;
            Exception cause = e.InnerException ?? e;
            Report("error: " + cause.Message);
        }
    }

    void AddCamera()
    {
        Assembly game = null;
        foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            if (a.GetName().Name == "Assembly-CSharp") { game = a; break; }
        if (game == null) return;
        Type itemType = game.GetType("Item");
        Type databaseType = game.GetType("ItemDatabase");
        Type cameraType = game.GetType("VideoCamera");
        if (itemType == null || databaseType == null || cameraType == null) { done = true; Report("camera classes not found"); return; }

        object database = Database(databaseType);
        if (database == null) return; // not loaded yet, try again

        // Copy the real camera, so it looks and records the same way
        UnityEngine.Object original = null;
        foreach (UnityEngine.Object item in Resources.FindObjectsOfTypeAll(itemType))
        {
            if (item.name == "NightCam" || item.name == "TriCam") continue;
            GameObject body = Get(item, "itemObject") as GameObject;
            if (body != null && body.GetComponentInChildren(cameraType, true) != null) { original = item; break; }
        }
        if (original == null) return;

        UnityEngine.Object copy = UnityEngine.Object.Instantiate(original);
        copy.name = "NightCam";
        copy.hideFlags = HideFlags.DontUnloadUnusedAsset;
        // Must be the same for every player
        Put(copy, "persistentID", "3f8c6a12-9d47-4b05-a7e2-1c5b8d0f4e93");
        Put(copy, "displayName", "nightcam");
        Put(copy, "price", 150);
        Put(copy, "purchasable", true);
        FieldInfo category = itemType.GetField("Category", All);
        category.SetValue(copy, Enum.Parse(category.FieldType, "Gadgets"));
        Put(copy, "itemObject", BuildModel((GameObject)Get(copy, "itemObject")));
        Put(copy, "icon", DrawIcon());

        MethodInfo add = null;
        for (Type t = databaseType; t != null && add == null; t = t.BaseType)
            foreach (MethodInfo m in t.GetMethods(All | BindingFlags.DeclaredOnly))
                if (m.Name == "AddRuntimeEntry" && m.GetParameters().Length == 1) add = m;
        done = true;
        if (add == null) { Report("AddRuntimeEntry not found"); return; }
        add.Invoke(database, new object[] { copy });
        camItem = copy;
        Report("added nightcam under Gadgets, id " + Get(copy, "id") + ", copied from " + original.name);
    }

    // The camera's own model, plus a green lens on top so you can tell it apart
    GameObject BuildModel(GameObject original)
    {
        GameObject holder = new GameObject("NightCamPrefab");
        holder.SetActive(false);
        UnityEngine.Object.DontDestroyOnLoad(holder);
        holder.hideFlags = HideFlags.HideAndDontSave;
        GameObject model = UnityEngine.Object.Instantiate(original, holder.transform);
        model.name = "NightCam";

        Renderer first = model.GetComponentInChildren<Renderer>(true);
        if (first != null) layer = first.gameObject.layer;

        GameObject lens = Part(model.transform, PrimitiveType.Sphere, new Vector3(0f, 0.1f, 0.05f), new Vector3(0.05f, 0.05f, 0.05f), new Color(0.2f, 1f, 0.3f));
        DestroyImmediate(lens.GetComponent<Collider>());
        return model;
    }

    // Asking for the database loads it, so items are added before the shop is built
    static object Database(Type databaseType)
    {
        for (Type t = databaseType; t != null; t = t.BaseType)
        {
            PropertyInfo p = t.GetProperty("Instance", All | BindingFlags.DeclaredOnly);
            if (p != null) return p.GetValue(null, null);
        }
        UnityEngine.Object[] found = Resources.FindObjectsOfTypeAll(databaseType);
        return found.Length > 0 ? found[0] : null;
    }

    static object Get(object target, string name)
    {
        FieldInfo f = target.GetType().GetField(name, All);
        if (f == null) throw new Exception("missing field " + name);
        return f.GetValue(target);
    }

    static void Put(object target, string name, object value)
    {
        FieldInfo f = target.GetType().GetField(name, All);
        if (f == null) throw new Exception("missing field " + name);
        f.SetValue(target, value);
    }

    // A simple shader that draws a solid colour. The game's own item shader needs textures
    Shader PlainShader()
    {
        if (shader != null) return shader;
        foreach (string name in new string[] { "Universal Render Pipeline/Unlit", "Universal Render Pipeline/Lit",
            "Unlit/Color", "Sprites/Default", "UI/Default" })
        {
            shader = Shader.Find(name);
            if (shader != null) { Report("drawing with " + name); return shader; }
        }
        Report("no plain shader found");
        return null;
    }

    GameObject Part(Transform root, PrimitiveType shape, Vector3 position, Vector3 size, Color color)
    {
        GameObject part = GameObject.CreatePrimitive(shape);
        part.layer = layer;
        part.transform.SetParent(root, false);
        part.transform.localPosition = position;
        part.transform.localScale = size;
        Renderer renderer = part.GetComponent<Renderer>();
        Shader plainShader = PlainShader();
        if (plainShader != null) renderer.sharedMaterial = new Material(plainShader);
        renderer.sharedMaterial.color = color;
        renderer.sharedMaterial.SetColor("_BaseColor", color);
        return part;
    }

    // Black line drawing of a camera with a moon
    static Sprite DrawIcon()
    {
        Texture2D picture = new Texture2D(128, 128);
        for (int x = 0; x < 128; x++)
            for (int y = 0; y < 128; y++) picture.SetPixel(x, y, Color.clear);
        int[] lines = { 24,45,88,45, 88,45,88,88, 88,88,24,88, 24,88,24,45, 88,55,112,45, 112,45,112,88, 112,88,88,78,
            40,98,30,108, 30,108,36,118, 36,118,48,114, 48,114,40,110, 40,110,40,98 };
        for (int i = 0; i < lines.Length; i += 4) Line(picture, lines[i], lines[i + 1], lines[i + 2], lines[i + 3]);
        picture.Apply();
        return Sprite.Create(picture, new Rect(0, 0, 128, 128), new Vector2(0.5f, 0.5f));
    }

    static void Line(Texture2D picture, int x1, int y1, int x2, int y2)
    {
        for (int step = 0; step <= 200; step++)
        {
            int x = Mathf.RoundToInt(Mathf.Lerp(x1, x2, step / 200f));
            int y = Mathf.RoundToInt(Mathf.Lerp(y1, y2, step / 200f));
            for (int dx = -2; dx <= 2; dx++)
                for (int dy = -2; dy <= 2; dy++) picture.SetPixel(x + dx, y + dy, Color.black);
        }
    }

    void OnGUI()
    {
        Event ev = Event.current;
        if (ev.type == EventType.KeyDown && ev.keyCode == KeyCode.J && Cursor.lockState == CursorLockMode.Locked)
        {
            if (backup) manual = !manual;
            else switchedOn = !switchedOn;
        }
        if (!active) return;
        // A light green tint, so it feels like night vision
        Color old = GUI.color;
        GUI.color = new Color(0.1f, 1f, 0.2f, 0.12f);
        GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
        GUI.color = old;
        GUI.Label(new Rect(20, Screen.height - 40, 250, 22), "NIGHT VISION  (J)");
    }

    void LateUpdate()
    {
        bool want = false;
        try { want = manual || (switchedOn && HoldingCam()); }
        catch (Exception e) { Report("error: " + e.Message); }
        Camera cam = Camera.main;
        if (cam == null) want = false;
        if (want && !active) TurnOn();
        else if (!want && active) TurnOff();
        else if (active && lamp == null) TurnOn();
        if (!active) return;

        // Set every frame, because the game changes these itself in dark areas
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.35f, 0.6f, 0.35f);
        RenderSettings.fog = false;
        lamp.transform.position = cam.transform.position;
        lamp.transform.rotation = cam.transform.rotation;
    }

    void TurnOn()
    {
        oldMode = RenderSettings.ambientMode;
        oldAmbient = RenderSettings.ambientLight;
        oldFog = RenderSettings.fog;
        GameObject go = new GameObject("NightVisionLamp");
        lamp = go.AddComponent<Light>();
        lamp.type = LightType.Spot;
        lamp.spotAngle = 120f;
        lamp.range = 45f;
        lamp.intensity = 4f;
        lamp.color = new Color(0.65f, 1f, 0.65f);
        active = true;
    }

    void TurnOff()
    {
        RenderSettings.ambientMode = oldMode;
        RenderSettings.ambientLight = oldAmbient;
        RenderSettings.fog = oldFog;
        if (lamp != null) Destroy(lamp.gameObject);
        active = false;
    }

    void Broken(string why)
    {
        backup = true;
        Report(why + " (press J to use night vision)");
    }

    static object Field(object target, string name)
    {
        if (target == null) return null;
        FieldInfo f = target.GetType().GetField(name, All);
        return f == null ? null : f.GetValue(target);
    }

    bool HoldingCam()
    {
        if (camItem == null) return false;
        Component player = LocalPlayer();
        if (player == null) return false;
        object data = Field(player, "data");
        if (data == null) { Broken("player data not found"); return false; }
        FieldInfo current = data.GetType().GetField("currentItem", All);
        if (current == null)
        {
            string names = "";
            foreach (FieldInfo f in data.GetType().GetFields(All)) names += f.FieldType.Name + " " + f.Name + "; ";
            Broken("held item not found. PlayerData has: " + names);
            return false;
        }
        object held = current.GetValue(data);
        if (held == null || held.Equals(null)) return false;
        Type itemType = camItem.GetType();
        if (held.GetType() == itemType) return held.Equals(camItem);
        foreach (FieldInfo f in held.GetType().GetFields(All))
            if (f.FieldType == itemType) return camItem.Equals(f.GetValue(held));
        Broken("held item has no Item field: " + held.GetType().Name);
        return false;
    }

    Component LocalPlayer()
    {
        foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
        {
            if (a.GetName().Name != "Assembly-CSharp") continue;
            Type type = a.GetType("Player");
            if (type == null) return null;
            FieldInfo f = type.GetField("localPlayer", All);
            if (f != null) return f.GetValue(null) as Component;
            PropertyInfo p = type.GetProperty("localPlayer", All);
            return p == null ? null : p.GetValue(null, null) as Component;
        }
        return null;
    }

    void Report(string text)
    {
        if (text == lastReport) return;
        lastReport = text;
        string log = Path.Combine(Path.Combine(Path.GetDirectoryName(Application.dataPath), "CWMods"), "log.txt");
        File.AppendAllText(log, "[NightCam] " + text + Environment.NewLine);
    }
}
