// Blaster: buy it under Gadgets, hold it, left click to shoot, hold right click to aim
using System;
using System.IO;
using System.Reflection;
using UnityEngine;

public static class ModEntry
{
    public static void Load()
    {
        GameObject go = new GameObject("Blaster");
        UnityEngine.Object.DontDestroyOnLoad(go);
        go.hideFlags = HideFlags.HideAndDontSave;
        go.AddComponent<BlasterBehaviour>();
    }
}

public class BlasterBehaviour : MonoBehaviour
{
    const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    static readonly Color Body = new Color(0.07f, 0.07f, 0.14f);
    static readonly Color Edge = new Color(0.17f, 0.17f, 0.3f);
    static readonly Color Glow = new Color(1f, 0.8f, 0.15f);
    const float Damage = 25f;
    const float Delay = 0.5f; // seconds between shots

    UnityEngine.Object gunItem;
    bool armed;
    bool backup;     // only if the shop or hand check fails: G gives you the blaster
    bool manual;
    bool shoot;
    float nextShot;
    string lastReport;
    GameObject view; // model shown on screen when using G

    const float Zoom = 0.72f;   // field of view while aiming (smaller = closer)
    bool aimHeld;
    float aim;                  // 0 = relaxed, 1 = fully aimed
    float baseFov, setFov;
    bool zoomed;
    Camera zoomedCamera;
    Camera blurCamera;
    RenderTexture blurPicture;
    Material blurMaterial;
    const float FollowSpeed = 8f;   // lower = steadier while aiming
    const float MaxDrift = 0.12f;   // metres
    const float MaxTurnLag = 4f;    // degrees
    AudioSource speaker;
    AudioClip shotSound;
    const float Volume = 0.7f;      // 0 to 1
    const float SplashTime = 0.35f; // seconds the BANG! stays
    float splashStart = -10f;
    float splashTilt;
    Material splashMaterial;
    GUIStyle splashStyle;
    bool steadying;
    Vector3 steadyPosition;
    Quaternion steadyRotation;
    System.Collections.Generic.List<Renderer> hidden = new System.Collections.Generic.List<Renderer>();

    bool done;
    float next;
    Assembly game;
    Shader shader;
    int layer;

    void Update()
    {
        if (done || Time.unscaledTime < next) return;
        next = Time.unscaledTime + 0.5f;
        try
        {
            if (FindGame() != null) AddBlaster();
        }
        catch (Exception e)
        {
            done = true;
            Exception cause = e.InnerException ?? e;
            Broken("could not add the shop item: " + cause.Message);
        }
    }

    Assembly FindGame()
    {
        if (game == null)
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
                if (a.GetName().Name == "Assembly-CSharp") { game = a; break; }
        return game;
    }

    void OnGUI()
    {
        Event ev = Event.current;
        if (backup && ev.type == EventType.KeyDown && ev.keyCode == KeyCode.G) manual = !manual;
        if (ev.type == EventType.MouseUp && ev.button == 1) aimHeld = false;
        if (!armed) return;
        if (ev.type == EventType.MouseDown && ev.button == 1 && Cursor.lockState == CursorLockMode.Locked) aimHeld = true;
        if (ev.type == EventType.Repaint) { DrawBlur(); DrawSplash(); }
        // Don't fire while a menu has the mouse free
        if (ev.type == EventType.MouseDown && ev.button == 0 && Cursor.lockState == CursorLockMode.Locked) shoot = true;
        GUI.Label(new Rect(Screen.width / 2f - 4, Screen.height / 2f - 10, 20, 20), "+");
    }

    void FixedUpdate()
    {
        try
        {
            armed = manual || HoldingGun();
            bool fire = shoot && armed && Time.time >= nextShot;
            shoot = false;
            if (fire) { nextShot = Time.time + Delay; ShowSplash(); PlayShot(); Fire(); }
        }
        catch (Exception e)
        {
            Exception cause = e.InnerException ?? e;
            Report("error: " + cause.Message);
        }
    }

    void OnEnable() { Application.onBeforeRender += BeforeRender; }
    void OnDisable() { Application.onBeforeRender -= BeforeRender; StopAim(); }

    void BeforeRender()
    {
        Steady();
        ApplyAim();
    }

    // Damps the camera shake while aiming. It only lags a tiny bit, so aiming still feels quick
    void Steady()
    {
        Camera cam = Camera.main;
        if (cam == null || aim <= 0f) { steadying = false; return; }
        Vector3 position = cam.transform.position;
        Quaternion rotation = cam.transform.rotation;
        if (!steadying) { steadyPosition = position; steadyRotation = rotation; steadying = true; }

        float follow = 1f - Mathf.Exp(-Time.unscaledDeltaTime * Mathf.Lerp(60f, FollowSpeed, aim));
        steadyPosition = Vector3.Lerp(steadyPosition, position, follow);
        steadyRotation = Quaternion.Slerp(steadyRotation, rotation, follow);

        // Never fall far behind, for example when walking or turning fast
        steadyPosition = position + Vector3.ClampMagnitude(steadyPosition - position, MaxDrift);
        float behind = Quaternion.Angle(rotation, steadyRotation);
        if (behind > MaxTurnLag) steadyRotation = Quaternion.Slerp(rotation, steadyRotation, MaxTurnLag / behind);

        cam.transform.position = steadyPosition;
        cam.transform.rotation = steadyRotation;
    }

    void LateUpdate()
    {
        if (!armed || Cursor.lockState != CursorLockMode.Locked) aimHeld = false;
        aim = Mathf.MoveTowards(aim, aimHeld ? 1f : 0f, Time.unscaledDeltaTime * 6f);
        try
        {
            if (aim > 0f) { HideHandModel(); UpdateBlur(); }
            else StopAim();
            DrawView();
        }
        catch (Exception e) { Report("aim error: " + e.Message); }
    }

    // Shows a raised blaster while aiming (or when it was taken out with G)
    void DrawView()
    {
        Camera cam = Camera.main;
        bool show = armed && (manual || aim > 0f);
        if (!show || cam == null)
        {
            if (view != null) Destroy(view);
            return;
        }
        if (view == null)
        {
            view = new GameObject("BlasterView");
            layer = 0;
            Shape(view.transform);
            foreach (Collider c in view.GetComponentsInChildren<Collider>()) Destroy(c);
        }
        ApplyAim();
    }

    // Runs right before the picture is drawn, after the game has moved its camera
    void ApplyAim()
    {
        Camera cam = Camera.main;
        if (zoomed && (cam == null || cam != zoomedCamera)) RestoreZoom();
        if (cam == null) return;
        float smooth = Mathf.SmoothStep(0f, 1f, aim);

        if (aim > 0f)
        {
            // If the game changed the view itself, treat that as the new normal
            if (!zoomed || !Mathf.Approximately(cam.fieldOfView, setFov)) baseFov = cam.fieldOfView;
            setFov = baseFov * Mathf.Lerp(1f, Zoom, smooth);
            cam.fieldOfView = setFov;
            zoomed = true;
            zoomedCamera = cam;
        }
        else RestoreZoom();

        if (view != null)
        {
            // Rises from the hip to just under the middle of the screen
            Vector3 place = Vector3.Lerp(new Vector3(0.22f, -0.24f, 0.45f), new Vector3(0f, -0.11f, 0.42f), smooth);
            view.transform.position = cam.transform.TransformPoint(place);
            view.transform.rotation = cam.transform.rotation;
        }
        if (blurCamera != null)
        {
            blurCamera.transform.position = cam.transform.position;
            blurCamera.transform.rotation = cam.transform.rotation;
            blurCamera.fieldOfView = cam.fieldOfView;
        }
    }

    void RestoreZoom()
    {
        if (zoomed && zoomedCamera != null && Mathf.Approximately(zoomedCamera.fieldOfView, setFov))
            zoomedCamera.fieldOfView = baseFov;
        zoomed = false;
    }

    // Hides the blaster in your hand while the raised one is shown, so you don't see two
    void HideHandModel()
    {
        if (hidden.Count > 0) return;
        Camera cam = Camera.main;
        if (cam == null) return;
        foreach (UnityEngine.Object o in Resources.FindObjectsOfTypeAll(typeof(Renderer)))
        {
            Renderer r = o as Renderer;
            if (r == null || !r.enabled || !r.gameObject.scene.IsValid()) continue;
            if (Vector3.Distance(r.transform.position, cam.transform.position) > 2.5f) continue;
            for (Transform t = r.transform; t != null; t = t.parent)
                if (t.name.StartsWith("Blaster") && t.name != "BlasterView")
                {
                    r.enabled = false;
                    hidden.Add(r);
                    break;
                }
        }
    }

    // The blur is a second, very low resolution picture of the world, laid over the edges
    void UpdateBlur()
    {
        Camera cam = Camera.main;
        if (cam == null) return;
        if (blurPicture == null)
        {
            blurPicture = new RenderTexture(Mathf.Max(1, Screen.width / 6), Mathf.Max(1, Screen.height / 6), 24);
            blurPicture.wrapMode = TextureWrapMode.Clamp;
            blurPicture.filterMode = FilterMode.Bilinear;
        }
        if (blurCamera == null)
        {
            blurCamera = new GameObject("BlasterBlurCamera").AddComponent<Camera>();
            blurCamera.CopyFrom(cam);
            blurCamera.depth = cam.depth - 1f;
            blurCamera.targetTexture = blurPicture;
        }
    }

    // A soft oval fade: clear in the middle, blurry towards the edges, with no visible borders
    void DrawBlur()
    {
        if (aim <= 0f || blurPicture == null || blurCamera == null) return;
        if (blurMaterial == null)
        {
            Shader plain = Shader.Find("UI/Default");
            if (plain == null) plain = Shader.Find("Sprites/Default");
            if (plain == null) { Report("no shader for the blur"); return; }
            blurMaterial = new Material(plain);
        }
        blurMaterial.mainTexture = blurPicture;

        // Several slightly shifted copies, averaged, hide the pixels of the small picture
        float dx = 0.7f / blurPicture.width;
        float dy = 0.7f / blurPicture.height;
        GL.PushMatrix();
        GL.LoadPixelMatrix(0f, Screen.width, Screen.height, 0f);
        BlurPass(-dx, -dy, 1f);
        BlurPass(dx, -dy, 1f / 2f);
        BlurPass(-dx, dy, 1f / 3f);
        BlurPass(dx, dy, 1f / 4f);
        GL.PopMatrix();
    }

    // Draws the picture as a fine mesh, so the strength changes smoothly from corner to corner
    void BlurPass(float shiftX, float shiftY, float strength)
    {
        const int Across = 48;
        const int Down = 28;
        blurMaterial.SetPass(0);
        GL.Begin(GL.QUADS);
        for (int x = 0; x < Across; x++)
            for (int y = 0; y < Down; y++)
            {
                BlurCorner((float)x / Across, (float)y / Down, shiftX, shiftY, strength);
                BlurCorner((float)(x + 1) / Across, (float)y / Down, shiftX, shiftY, strength);
                BlurCorner((float)(x + 1) / Across, (float)(y + 1) / Down, shiftX, shiftY, strength);
                BlurCorner((float)x / Across, (float)(y + 1) / Down, shiftX, shiftY, strength);
            }
        GL.End();
    }

    void BlurCorner(float u, float v, float shiftX, float shiftY, float strength)
    {
        // 0 in the middle of the screen, 1 in the middle of each edge, more in the corners
        float fromMiddle = Mathf.Sqrt((u - 0.5f) * (u - 0.5f) + (v - 0.5f) * (v - 0.5f)) * 2f;
        float fade = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.5f, 1.15f, fromMiddle));
        GL.Color(new Color(1f, 1f, 1f, fade * aim * strength));
        GL.TexCoord2(u + shiftX, 1f - v + shiftY);
        GL.Vertex3(u * Screen.width, v * Screen.height, 0f);
    }

    void StopAim()
    {
        aim = 0f;
        RestoreZoom();
        foreach (Renderer r in hidden) if (r != null) r.enabled = true;
        hidden.Clear();
        if (blurCamera != null) Destroy(blurCamera.gameObject);
        blurCamera = null;
        if (blurPicture != null) { blurPicture.Release(); Destroy(blurPicture); }
        blurPicture = null;
    }

    void AddBlaster()
    {
        Type itemType = game.GetType("Item");
        Type databaseType = game.GetType("ItemDatabase");
        if (itemType == null || databaseType == null) { done = true; Broken("item classes not found"); return; }

        object database = Database(databaseType);
        if (database == null) return; // not loaded yet, try again

        // Borrow the inner setup of a simple item so it can be held and dropped
        UnityEngine.Object template = null;
        foreach (UnityEngine.Object item in Resources.FindObjectsOfTypeAll(itemType))
        {
            if (!(bool)Get(item, "purchasable")) continue;
            if (template == null || item.name.ToLowerInvariant().Contains("flashlight")) template = item;
        }
        if (template == null) return;

        UnityEngine.Object gun = UnityEngine.Object.Instantiate(template);
        gun.name = "Blaster";
        gun.hideFlags = HideFlags.DontUnloadUnusedAsset;
        // Must be the same for every player
        Put(gun, "persistentID", "5a1d9c37-e842-4b6f-9f03-2c7b8e5d4a19");
        Put(gun, "displayName", "Blaster");
        Put(gun, "price", 150);
        FieldInfo category = itemType.GetField("Category", All);
        category.SetValue(gun, Enum.Parse(category.FieldType, "Gadgets"));
        Put(gun, "itemObject", BuildModel((GameObject)Get(gun, "itemObject")));
        Put(gun, "icon", DrawIcon());

        // The game's own way of adding an item while it is running
        MethodInfo add = null;
        for (Type t = databaseType; t != null && add == null; t = t.BaseType)
            foreach (MethodInfo m in t.GetMethods(All | BindingFlags.DeclaredOnly))
                if (m.Name == "AddRuntimeEntry" && m.GetParameters().Length == 1) add = m;
        if (add == null) { done = true; Broken("AddRuntimeEntry not found"); return; }
        add.Invoke(database, new object[] { gun });
        done = true;
        gunItem = gun;
        Report("added Blaster under Gadgets, id " + Get(gun, "id"));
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

    GameObject BuildModel(GameObject original)
    {
        // Kept switched off so the copy does nothing until the game spawns it
        GameObject holder = new GameObject("BlasterPrefab");
        holder.SetActive(false);
        UnityEngine.Object.DontDestroyOnLoad(holder);
        holder.hideFlags = HideFlags.HideAndDontSave;
        GameObject model = UnityEngine.Object.Instantiate(original, holder.transform);
        model.name = "Blaster";

        layer = model.layer;
        foreach (Renderer old in model.GetComponentsInChildren<Renderer>(true))
        {
            layer = old.gameObject.layer;
            old.enabled = false;
        }
        foreach (Light old in model.GetComponentsInChildren<Light>(true)) old.enabled = false;
        foreach (MonoBehaviour script in model.GetComponentsInChildren<MonoBehaviour>(true))
            if (script != null && script.GetType().Name.Contains("Flashlight"))
                UnityEngine.Object.DestroyImmediate(script);

        Shape(model.transform);
        return model;
    }

    // The blaster: rounded dark body like the game's camera, with glowing rings. Points along +Z
    void Shape(Transform root)
    {
        // main body with rounded back
        Rod(root, new Vector3(0f, 0f, -0.1f), new Vector3(0f, 0f, 0.08f), 0.1f, Body);
        Ball(root, new Vector3(0f, 0f, -0.1f), 0.1f, Body);
        Rod(root, new Vector3(0f, 0f, 0.075f), new Vector3(0f, 0f, 0.095f), 0.115f, Edge);
        // barrel, glowing rings and muzzle
        Rod(root, new Vector3(0f, 0f, 0.09f), new Vector3(0f, 0f, 0.22f), 0.055f, Body);
        for (int i = 0; i < 3; i++)
        {
            float z = 0.12f + i * 0.03f;
            Rod(root, new Vector3(0f, 0f, z), new Vector3(0f, 0f, z + 0.01f), 0.075f, Glow);
        }
        Rod(root, new Vector3(0f, 0f, 0.215f), new Vector3(0f, 0f, 0.25f), 0.085f, Edge);
        Ball(root, new Vector3(0f, 0f, 0.25f), 0.045f, Glow);
        // tank on top, with a sight
        Rod(root, new Vector3(0f, 0.065f, -0.07f), new Vector3(0f, 0.065f, 0.04f), 0.042f, Edge);
        Ball(root, new Vector3(0f, 0.065f, -0.07f), 0.042f, Glow);
        Ball(root, new Vector3(0f, 0.065f, 0.04f), 0.042f, Edge);
        Box(root, new Vector3(0f, 0.095f, 0.01f), new Vector3(0.012f, 0.025f, 0.02f), Body);
        // side panels and the small white light, like the camera
        Box(root, new Vector3(0.05f, 0f, -0.02f), new Vector3(0.012f, 0.055f, 0.11f), Edge);
        Box(root, new Vector3(-0.05f, 0f, -0.02f), new Vector3(0.012f, 0.055f, 0.11f), Edge);
        Box(root, new Vector3(0.058f, 0.005f, 0.015f), new Vector3(0.006f, 0.028f, 0.018f), Color.white);
        // angled grip, trigger and guard
        Rod(root, new Vector3(0f, -0.03f, -0.05f), new Vector3(0f, -0.15f, -0.095f), 0.048f, Body);
        Ball(root, new Vector3(0f, -0.15f, -0.095f), 0.052f, Edge);
        Box(root, new Vector3(0f, -0.065f, -0.008f), new Vector3(0.012f, 0.032f, 0.012f), Glow);
        Rod(root, new Vector3(0f, -0.04f, 0.035f), new Vector3(0f, -0.095f, 0.022f), 0.014f, Edge);
        Rod(root, new Vector3(0f, -0.095f, 0.022f), new Vector3(0f, -0.095f, -0.07f), 0.014f, Edge);
    }

    void Ball(Transform root, Vector3 position, float size, Color color)
    {
        Part(root, PrimitiveType.Sphere, position, new Vector3(size, size, size), color);
    }

    void Box(Transform root, Vector3 position, Vector3 size, Color color)
    {
        Part(root, PrimitiveType.Cube, position, size, color);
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

    // A rounded stick from one point to another
    void Rod(Transform root, Vector3 from, Vector3 to, float thickness, Color color)
    {
        GameObject rod = Part(root, PrimitiveType.Cylinder, (from + to) / 2f,
            new Vector3(thickness, Vector3.Distance(from, to) / 2f, thickness), color);
        rod.transform.localRotation = Quaternion.FromToRotation(Vector3.up, to - from);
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

    // Black line drawing, like the other shop icons
    static Sprite DrawIcon()
    {
        Texture2D picture = new Texture2D(128, 128);
        for (int x = 0; x < 128; x++)
            for (int y = 0; y < 128; y++) picture.SetPixel(x, y, Color.clear);
        Line(picture, 18, 88, 92, 88);
        Line(picture, 92, 88, 92, 62);
        Line(picture, 92, 62, 18, 62);
        Line(picture, 18, 62, 18, 88);
        Line(picture, 92, 81, 114, 81);
        Line(picture, 114, 81, 114, 69);
        Line(picture, 114, 69, 92, 69);
        Line(picture, 32, 62, 22, 24);
        Line(picture, 22, 24, 42, 24);
        Line(picture, 42, 24, 50, 62);
        Line(picture, 50, 48, 68, 48);
        Line(picture, 68, 48, 70, 62);
        Line(picture, 34, 88, 34, 102);
        Line(picture, 34, 102, 74, 102);
        Line(picture, 74, 102, 74, 88);
        Line(picture, 100, 82, 100, 68);
        Line(picture, 107, 82, 107, 68);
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

    static object Field(object target, string name)
    {
        if (target == null) return null;
        FieldInfo f = target.GetType().GetField(name, All);
        return f == null ? null : f.GetValue(target);
    }

    bool HoldingGun()
    {
        if (gunItem == null) return false;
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
        Type itemType = gunItem.GetType();
        if (held.GetType() == itemType) return held.Equals(gunItem);
        foreach (FieldInfo f in held.GetType().GetFields(All))
            if (f.FieldType == itemType) return gunItem.Equals(f.GetValue(held));
        Broken("held item has no Item field: " + held.GetType().Name);
        return false;
    }

    void Broken(string why)
    {
        backup = true;
        Report(why + " (press G to use the blaster)");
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

    void ShowSplash()
    {
        splashStart = Time.unscaledTime;
        splashTilt = UnityEngine.Random.Range(-14f, 14f); // each one sits a bit differently
    }

    // A comic-book BANG! next to the muzzle: pops up, then fades
    void DrawSplash()
    {
        float age = (Time.unscaledTime - splashStart) / SplashTime;
        if (age < 0f || age > 1f) return;
        if (splashMaterial == null)
        {
            Shader plain = Shader.Find("UI/Default");
            if (plain == null) plain = Shader.Find("Sprites/Default");
            if (plain == null) return;
            splashMaterial = new Material(plain);
            splashMaterial.mainTexture = Texture2D.whiteTexture;
        }

        float pop = age < 0.25f ? Mathf.Lerp(0.4f, 1.15f, age / 0.25f) : Mathf.Lerp(1.15f, 1f, (age - 0.25f) * 4f);
        float alpha = 1f - Mathf.InverseLerp(0.6f, 1f, age);
        float size = Screen.height * 0.13f * pop;
        // Kept to one side so it doesn't cover what you're aiming at
        Vector2 middle = new Vector2(Screen.width * 0.66f, Screen.height * 0.64f);

        GL.PushMatrix();
        GL.LoadPixelMatrix(0f, Screen.width, Screen.height, 0f);
        Star(middle, size * 1.1f, new Color(0f, 0f, 0f, alpha));
        Star(middle, size, new Color(0.9f, 0.12f, 0.08f, alpha));
        Star(middle, size * 0.74f, new Color(1f, 0.85f, 0.1f, alpha));
        GL.PopMatrix();

        if (splashStyle == null)
        {
            splashStyle = new GUIStyle(GUI.skin.label);
            splashStyle.fontStyle = FontStyle.BoldAndItalic;
            splashStyle.alignment = TextAnchor.MiddleCenter;
            splashStyle.wordWrap = false;
        }
        splashStyle.fontSize = Mathf.Max(1, Mathf.RoundToInt(size * 0.48f));
        Rect area = new Rect(middle.x - size * 2f, middle.y - size, size * 4f, size * 2f);

        Matrix4x4 before = GUI.matrix;
        Color oldColor = GUI.color;
        GUIUtility.RotateAroundPivot(splashTilt, middle);
        // Black copies all round make the outline
        splashStyle.normal.textColor = Color.black;
        GUI.color = new Color(1f, 1f, 1f, alpha);
        float edge = size * 0.035f;
        for (int x = -1; x <= 1; x++)
            for (int y = -1; y <= 1; y++)
                GUI.Label(new Rect(area.x + x * edge, area.y + y * edge, area.width, area.height), "BANG!", splashStyle);
        splashStyle.normal.textColor = Color.white;
        GUI.Label(area, "BANG!", splashStyle);
        GUI.color = oldColor;
        GUI.matrix = before;
    }

    // A jagged burst with long and short spikes
    void Star(Vector2 middle, float size, Color color)
    {
        const int Points = 24;
        splashMaterial.SetPass(0);
        GL.Begin(GL.TRIANGLES);
        GL.Color(color);
        for (int i = 0; i < Points; i++)
        {
            GL.TexCoord2(0f, 0f);
            GL.Vertex3(middle.x, middle.y, 0f);
            StarPoint(middle, size, i, Points);
            StarPoint(middle, size, (i + 1) % Points, Points);
        }
        GL.End();
    }

    void StarPoint(Vector2 middle, float size, int i, int points)
    {
        float angle = i * Mathf.PI * 2f / points + splashTilt * Mathf.Deg2Rad;
        float reach = i % 2 == 1 ? 0.7f : (i % 4 == 0 ? 1.25f : 1f);
        GL.TexCoord2(0f, 0f);
        // wider than tall, to fit the word
        GL.Vertex3(middle.x + Mathf.Cos(angle) * size * reach * 1.25f, middle.y + Mathf.Sin(angle) * size * reach * 0.85f, 0f);
    }

    void PlayShot()
    {
        if (speaker == null)
        {
            speaker = gameObject.AddComponent<AudioSource>();
            speaker.spatialBlend = 0f; // your own gun, heard evenly in both ears
        }
        if (shotSound == null) shotSound = LoadOwnSound();
        if (shotSound == null) shotSound = MakeShotSound();
        speaker.pitch = UnityEngine.Random.Range(0.96f, 1.04f); // so shots don't all sound identical
        speaker.PlayOneShot(shotSound, Volume);
    }

    // Builds a gunshot: sharp crack, blast, low punch, then echoes, pushed into slight distortion
    static AudioClip MakeShotSound()
    {
        const int Rate = 44100;
        float[] dry = new float[Rate * 8 / 10];
        uint seed = 12345;
        float high = 0f, blast = 0f, tail = 0f, punch = 0f;
        for (int i = 0; i < dry.Length; i++)
        {
            float t = (float)i / Rate;
            seed = unchecked(seed * 1103515245u + 12345u);
            float noise = ((seed >> 16) & 0x7fff) / 16383.5f - 1f;

            high += 0.35f * (noise - high);
            float crack = (noise - high) * Mathf.Exp(-t / 0.005f) * 1.4f;
            blast += Mathf.Lerp(0.45f, 0.08f, t / 0.15f) * (noise - blast);
            float body = blast * Mathf.Exp(-t / 0.055f) * 1.8f;
            punch += 2f * Mathf.PI * Mathf.Lerp(160f, 45f, t / 0.12f) / Rate;
            float low = Mathf.Sin(punch) * Mathf.Exp(-t / 0.07f) * 0.9f;
            tail += 0.09f * (noise - tail);
            float rumble = tail * Mathf.Exp(-t / 0.2f) * (1f - Mathf.Exp(-t / 0.02f)) * 0.9f;
            dry[i] = crack + body + low + rumble;
        }

        // Echoes off the surroundings, each one duller and quieter
        int[] delays = { Rate * 67 / 1000, Rate * 131 / 1000, Rate * 223 / 1000 };
        float[] loudness = { 0.28f, 0.17f, 0.1f };
        float[] samples = (float[])dry.Clone();
        for (int e = 0; e < delays.Length; e++)
        {
            float dull = 0f;
            for (int i = delays[e]; i < samples.Length; i++)
            {
                dull += 0.18f * (dry[i - delays[e]] - dull);
                samples[i] += dull * loudness[e];
            }
        }
        for (int i = 0; i < samples.Length; i++)
        {
            float fadeOut = Mathf.Clamp01((samples.Length - i) / 3000f);
            samples[i] = (float)Math.Tanh(samples[i] * 2.2f) * 0.95f * fadeOut;
        }
        AudioClip clip = AudioClip.Create("BlasterShot", samples.Length, 1, Rate, false);
        clip.SetData(samples, 0);
        return clip;
    }

    // Lets you use a real recording instead: CWMods\shot.wav (16-bit PCM)
    AudioClip LoadOwnSound()
    {
        string path = Path.Combine(Path.Combine(Path.GetDirectoryName(Application.dataPath), "CWMods"), "shot.wav");
        if (!File.Exists(path)) return null;
        try
        {
            byte[] file = File.ReadAllBytes(path);
            int channels = 0, rate = 0, bits = 0;
            int at = 12; // skip the RIFF header
            while (at + 8 <= file.Length)
            {
                string part = System.Text.Encoding.ASCII.GetString(file, at, 4);
                int size = BitConverter.ToInt32(file, at + 4);
                if (part == "fmt ")
                {
                    channels = BitConverter.ToInt16(file, at + 10);
                    rate = BitConverter.ToInt32(file, at + 12);
                    bits = BitConverter.ToInt16(file, at + 22);
                }
                if (part == "data" && bits == 16 && channels > 0)
                {
                    float[] samples = new float[Math.Min(size, file.Length - at - 8) / 2];
                    for (int i = 0; i < samples.Length; i++)
                        samples[i] = BitConverter.ToInt16(file, at + 8 + i * 2) / 32768f;
                    AudioClip clip = AudioClip.Create("OwnShot", samples.Length / channels, channels, rate, false);
                    clip.SetData(samples, 0);
                    Report("using your shot.wav");
                    return clip;
                }
                at += 8 + size + (size % 2);
            }
            Report("shot.wav must be a 16-bit PCM WAV file");
        }
        catch (Exception e) { Report("could not read shot.wav: " + e.Message); }
        return null;
    }

    void Fire()
    {
        Component player = LocalPlayer();
        Camera cam = Camera.main;
        Type playerType = FindGame().GetType("Player");
        if (player == null || cam == null || playerType == null) return;

        Vector3 from = cam.transform.position;
        Vector3 end = from + cam.transform.forward * 60f;
        bool hitSomething = false;
        RaycastHit best = new RaycastHit();
        foreach (RaycastHit hit in Physics.RaycastAll(from, cam.transform.forward, 60f, ~0, QueryTriggerInteraction.Ignore))
        {
            if (hit.collider.GetComponentInParent(playerType) == player) continue; // yourself
            if (hitSomething && hit.distance >= best.distance) continue;
            best = hit;
            hitSomething = true;
        }
        if (hitSomething) end = best.point;
        Tracer(from + cam.transform.right * 0.2f - cam.transform.up * 0.15f, end);
        if (!hitSomething) return;

        Component target = best.collider.GetComponentInParent(playerType);
        if (target == null)
        {
            // clones are not players, so the Clone mod is told about the hit
            best.collider.SendMessageUpwards("CloneHit", Damage, SendMessageOptions.DontRequireReceiver);
            return;
        }
        MethodInfo hurt = playerType.GetMethod("CallTakeDamage", new Type[] { typeof(float) });
        if (hurt == null) { Report("damage function not found"); return; }
        hurt.Invoke(target, new object[] { Damage });
        Report("hit " + target.name);
    }

    // A quick yellow streak so you can see the shot
    void Tracer(Vector3 from, Vector3 to)
    {
        GameObject line = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Destroy(line.GetComponent<Collider>());
        line.transform.position = (from + to) / 2f;
        line.transform.LookAt(to);
        line.transform.localScale = new Vector3(0.015f, 0.015f, Vector3.Distance(from, to));
        Paint(line.GetComponent<Renderer>(), Color.yellow);
        Destroy(line, 0.07f);
    }

    void Paint(Renderer renderer, Color color)
    {
        Shader plainShader = PlainShader();
        if (plainShader != null) renderer.material = new Material(plainShader);
        renderer.material.color = color;
        renderer.material.SetColor("_BaseColor", color);
    }

    void Report(string text)
    {
        if (text == lastReport) return;
        lastReport = text;
        string log = Path.Combine(Path.Combine(Path.GetDirectoryName(Application.dataPath), "CWMods"), "log.txt");
        File.AppendAllText(log, "[Blaster] " + text + Environment.NewLine);
    }
}
