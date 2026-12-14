// Player Tags: names and health bars over teammates and clones. P turns them on and off
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;

public static class ModEntry
{
    public static void Load()
    {
        GameObject go = new GameObject("PlayerTags");
        UnityEngine.Object.DontDestroyOnLoad(go);
        go.hideFlags = HideFlags.HideAndDontSave;
        go.AddComponent<TagBehaviour>();
    }
}

public class TagBehaviour : MonoBehaviour
{
    const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    // What one tag shows
    class Tag
    {
        public Component who;
        public bool clone, down, seen;
        public string name = "";
        public float health = 1f;   // 0 to 1
        public float shown = 1f;    // the bar slides towards the real health
        public float trail = 1f;    // white part showing what was just lost
        public float lostAt, emptyAt = -1f;
        public Vector3 head;
    }

    Dictionary<int, Tag> tags = new Dictionary<int, Tag>();
    Type playerType, cloneType;
    bool on = true;
    float nextSearch, toggledAt = -10f;
    int clonesNamed;
    string lastReport;

    GUIStyle panel, pill, text;
    Texture2D arrow;

    void Start() { Tell(); }

    // the Clone mod hides its own small bar while these tags are on
    void Tell() { AppDomain.CurrentDomain.SetData("PlayerTagsOn", on); }

    void LateUpdate()
    {
        try
        {
            if (Time.unscaledTime >= nextSearch) { nextSearch = Time.unscaledTime + 1f; Search(); }
            Refresh();
        }
        catch (Exception e) { Report("error: " + (e.InnerException ?? e).Message); }
    }

    static Type FindType(string assembly, string name)
    {
        foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            if (a.GetName().Name == assembly) return a.GetType(name);
        return null;
    }

    void Search()
    {
        if (playerType == null) playerType = FindType("Assembly-CSharp", "Player");
        if (cloneType == null) cloneType = FindType("CloneButton", "CloneHealth");
        if (playerType == null) return;

        Component me = Local();
        foreach (UnityEngine.Object o in UnityEngine.Object.FindObjectsOfType(playerType))
        {
            Component player = o as Component;
            if (player == null || player == me) continue;
            object ai = Field(player, "ai");
            if (ai is bool && (bool)ai) continue; // monsters use the same class
            Tag tag = Add(player, false);
            tag.name = NameOf(player);
        }
        if (cloneType == null) return;
        foreach (UnityEngine.Object o in UnityEngine.Object.FindObjectsOfType(cloneType))
        {
            Component clone = o as Component;
            if (clone == null || tags.ContainsKey(clone.GetInstanceID())) continue;
            Add(clone, true).name = "Clone " + (++clonesNamed);
        }
    }

    Tag Add(Component who, bool clone)
    {
        Tag tag;
        if (!tags.TryGetValue(who.GetInstanceID(), out tag))
        {
            tag = new Tag();
            tag.who = who;
            tag.clone = clone;
            tags[who.GetInstanceID()] = tag;
        }
        return tag;
    }

    void Refresh()
    {
        List<int> gone = null;
        foreach (KeyValuePair<int, Tag> pair in tags)
        {
            Tag tag = pair.Value;
            if (tag.who == null)
            {
                if (gone == null) gone = new List<int>();
                gone.Add(pair.Key);
                continue;
            }
            float before = tag.health;
            if (tag.clone) ReadClone(tag); else ReadPlayer(tag);

            if (tag.health < before - 0.001f) tag.lostAt = Time.time;
            tag.shown = Mathf.MoveTowards(tag.shown, tag.health, Time.deltaTime * 2.5f);
            if (tag.health >= tag.trail) tag.trail = tag.health;
            else if (Time.time - tag.lostAt > 0.5f) tag.trail = Mathf.MoveTowards(tag.trail, tag.health, Time.deltaTime * 0.8f);
            if (tag.health > 0f) tag.emptyAt = -1f;
            else if (tag.emptyAt < 0f) tag.emptyAt = Time.time;
        }
        if (gone != null) foreach (int id in gone) tags.Remove(id);
    }

    void ReadClone(Tag tag)
    {
        object health = Field(tag.who, "health");
        if (health is float) tag.health = Mathf.Clamp01((float)health / 100f);
        tag.down = tag.health <= 0f;
        tag.head = tag.who.transform.TransformPoint(new Vector3(0f, 1.95f, 0f));
    }

    void ReadPlayer(Tag tag)
    {
        object data = Field(tag.who, "data");
        if (data != null)
        {
            object health = Field(data, "health");
            object most = Field(data, "maxHealth") ?? Field(tag.who, "maxHealth");
            if (health is float)
                tag.health = Mathf.Clamp01((float)health / (most is float && (float)most > 0f ? (float)most : 100f));
            else
            {
                string names = "";
                foreach (FieldInfo f in data.GetType().GetFields(All)) names += f.FieldType.Name + " " + f.Name + "; ";
                Report("health not found. PlayerData has: " + names);
            }
            object dead = Field(data, "dead");
            tag.down = dead is bool && (bool)dead;
        }
        tag.head = HeadOf(tag.who);
    }

    // The top of the body you can see, because the player object itself may not move
    static Vector3 HeadOf(Component player)
    {
        foreach (SkinnedMeshRenderer body in player.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            Bounds box = body.bounds;
            return new Vector3(box.center.x, box.max.y + 0.25f, box.center.z);
        }
        return player.transform.position + Vector3.up * 2f;
    }

    static string NameOf(Component player)
    {
        Component view = player.GetComponent("PhotonView");
        if (view != null)
        {
            object owner = Property(view, "Owner");
            string name = owner == null ? null : Property(owner, "NickName") as string;
            if (!string.IsNullOrEmpty(name)) return name.Length > 18 ? name.Substring(0, 17) + "..." : name;
        }
        return "Player";
    }

    static object Property(object target, string name)
    {
        PropertyInfo p = target.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.Public);
        return p == null ? null : p.GetValue(target, null);
    }

    static object Field(object target, string name)
    {
        for (Type t = target.GetType(); t != null; t = t.BaseType)
        {
            FieldInfo f = t.GetField(name, All | BindingFlags.DeclaredOnly);
            if (f != null) return f.GetValue(target);
        }
        return null;
    }

    Component Local()
    {
        FieldInfo f = playerType.GetField("localPlayer", All);
        if (f != null) return f.GetValue(null) as Component;
        PropertyInfo p = playerType.GetProperty("localPlayer", All);
        return p == null ? null : p.GetValue(null, null) as Component;
    }

    void OnGUI()
    {
        Event ev = Event.current;
        if (Cursor.lockState != CursorLockMode.Locked) return; // a menu is open
        if (ev.type == EventType.KeyDown && ev.keyCode == KeyCode.P)
        {
            on = !on;
            toggledAt = Time.unscaledTime;
            Tell();
        }
        if (ev.type != EventType.Repaint) return;
        MakeStyles();
        GUI.depth = 1;

        if (Time.unscaledTime - toggledAt < 1.5f)
        {
            Rect box = new Rect(Screen.width / 2f - 80f, Screen.height * 0.18f, 160f, 32f);
            Fill(panel, box, new Color(0.05f, 0.06f, 0.1f, 0.85f));
            Write(box, on ? "Name tags on" : "Name tags off", 15, Color.white);
        }
        if (!on) return;

        Camera cam = Camera.main;
        if (cam == null) return;
        // far ones first, so near tags are drawn on top
        List<Tag> order = new List<Tag>();
        foreach (Tag tag in tags.Values)
            if (tag.who != null && !(tag.clone && tag.emptyAt >= 0f && Time.time - tag.emptyAt > 0.8f)) order.Add(tag);
        Vector3 eye = cam.transform.position;
        order.Sort(delegate(Tag a, Tag b) { return (b.head - eye).sqrMagnitude.CompareTo((a.head - eye).sqrMagnitude); });
        foreach (Tag tag in order) Draw(cam, tag);
    }

    void Draw(Camera cam, Tag tag)
    {
        float distance = Vector3.Distance(cam.transform.position, tag.head);
        Vector3 point = cam.WorldToViewportPoint(tag.head);
        Color accent = tag.clone ? new Color(0.45f, 0.8f, 1f) : new Color(0.75f, 0.55f, 1f);

        if (point.z <= 0f || point.x < 0.02f || point.x > 0.98f || point.y < 0.02f || point.y > 0.98f)
        {
            if (!tag.clone) Pointer(cam, tag, distance, accent); // find friends behind you
            return;
        }

        float scale = Mathf.Clamp(1.25f - distance / 40f, 0.65f, 1.15f) * Mathf.Max(1f, Screen.height / 900f);
        float fade = Mathf.Lerp(1f, 0.7f, (distance - 15f) / 25f);
        float x = point.x * Screen.width;
        float y = (1f - point.y) * Screen.height;

        Matrix4x4 before = GUI.matrix;
        GUI.matrix = Matrix4x4.TRS(new Vector3(x, y, 0f), Quaternion.identity, new Vector3(scale, scale, 1f));

        string label = tag.name;
        text.fontSize = 15;
        float width = Mathf.Max(132f, text.CalcSize(new GUIContent(label)).x + 62f);
        Rect back = new Rect(-width / 2f, -46f, width, 42f);
        Fill(panel, new Rect(back.x + 1f, back.y + 3f, back.width, back.height), new Color(0f, 0f, 0f, 0.3f * fade));
        Fill(panel, back, new Color(0.05f, 0.06f, 0.1f, 0.82f * fade));
        Fill(pill, new Rect(back.x + 9f, back.y + 10f, 7f, 7f), With(accent, fade));

        text.alignment = TextAnchor.MiddleLeft;
        Write(new Rect(back.x + 22f, back.y + 3f, back.width - 60f, 21f), label, 15, new Color(1f, 1f, 1f, fade));
        text.alignment = TextAnchor.MiddleRight;
        Write(new Rect(back.xMax - 50f, back.y + 3f, 41f, 21f), Mathf.RoundToInt(distance) + "m", 11, new Color(0.7f, 0.74f, 0.85f, fade));
        text.alignment = TextAnchor.MiddleCenter;

        Rect bar = new Rect(back.x + 9f, back.y + 27f, back.width - 18f, 9f);
        Fill(pill, bar, new Color(1f, 1f, 1f, 0.13f * fade));
        if (tag.trail > 0f) Fill(pill, Part(bar, tag.trail), new Color(1f, 1f, 1f, 0.85f * fade));
        if (tag.shown > 0f)
        {
            Color color = Health(tag.shown);
            if (tag.shown < 0.3f) color = Color.Lerp(color, Color.white, Mathf.PingPong(Time.time * 2f, 0.4f));
            Fill(pill, Part(bar, tag.shown), With(color, fade));
        }
        if (tag.down) Write(new Rect(bar.x, bar.y - 5f, bar.width, 19f), "DOWN", 11, new Color(1f, 0.4f, 0.35f, fade));

        // small tip pointing down at them
        Fill(pill, new Rect(-3f, -3f, 6f, 6f), With(accent, fade * 0.9f));
        GUI.matrix = before;
    }

    // An arrow at the edge of the screen for a teammate you are not looking at
    void Pointer(Camera cam, Tag tag, float distance, Color accent)
    {
        Vector3 local = cam.transform.InverseTransformPoint(tag.head);
        Vector2 way = new Vector2(local.x, -local.y);
        if (way.sqrMagnitude < 0.001f) way = new Vector2(0f, 1f);
        way.Normalize();
        float halfX = Screen.width / 2f - 70f, halfY = Screen.height / 2f - 70f;
        float reach = Mathf.Min(halfX / Mathf.Max(0.001f, Mathf.Abs(way.x)), halfY / Mathf.Max(0.001f, Mathf.Abs(way.y)));
        Vector2 at = new Vector2(Screen.width / 2f, Screen.height / 2f) + way * reach;

        Matrix4x4 before = GUI.matrix;
        float angle = Mathf.Atan2(way.y, way.x) * Mathf.Rad2Deg;
        GUI.matrix = Matrix4x4.TRS(new Vector3(at.x, at.y, 0f), Quaternion.Euler(0f, 0f, angle), Vector3.one);
        GUI.color = tag.down || tag.health < 0.3f ? new Color(1f, 0.35f, 0.3f) : accent;
        GUI.DrawTexture(new Rect(2f, -11f, 22f, 22f), arrow);
        GUI.color = Color.white;
        GUI.matrix = before;

        Vector2 inside = at - way * 36f;
        Rect box = new Rect(inside.x - 62f, inside.y - 11f, 124f, 22f);
        Fill(panel, box, new Color(0.05f, 0.06f, 0.1f, 0.75f));
        Write(box, tag.name + "  " + Mathf.RoundToInt(distance) + "m", 12, Color.white);
    }

    static Rect Part(Rect bar, float amount)
    {
        return new Rect(bar.x, bar.y, Mathf.Max(bar.height, bar.width * amount), bar.height);
    }

    static Color Health(float amount)
    {
        Color low = new Color(0.98f, 0.27f, 0.3f), middle = new Color(1f, 0.75f, 0.2f), full = new Color(0.3f, 0.9f, 0.5f);
        return amount < 0.5f ? Color.Lerp(low, middle, amount * 2f) : Color.Lerp(middle, full, amount * 2f - 1f);
    }

    static Color With(Color color, float alpha) { color.a = alpha; return color; }

    static void Fill(GUIStyle style, Rect box, Color color)
    {
        GUI.color = color;
        GUI.Box(box, GUIContent.none, style);
        GUI.color = Color.white;
    }

    // Text with a soft shadow so it can be read against anything
    void Write(Rect box, string words, int size, Color color)
    {
        text.fontSize = size;
        text.normal.textColor = new Color(0f, 0f, 0f, color.a * 0.8f);
        GUI.Label(new Rect(box.x + 1f, box.y + 1f, box.width, box.height), words, text);
        text.normal.textColor = color;
        GUI.Label(box, words, text);
    }

    void MakeStyles()
    {
        if (panel != null && panel.normal.background != null && arrow != null) return;
        panel = Rounded(10);
        pill = Rounded(3);
        text = new GUIStyle();
        text.alignment = TextAnchor.MiddleCenter;
        text.fontStyle = FontStyle.Bold;
        text.clipping = TextClipping.Overflow;

        arrow = Blank(32);
        for (int x = 0; x < 32; x++)
            for (int y = 0; y < 32; y++)
            {
                float half = (31 - x) * 0.5f; // narrows to a point on the right
                arrow.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(half - Mathf.Abs(y - 15.5f) + 0.5f)));
            }
        arrow.Apply();
    }

    static Texture2D Blank(int size)
    {
        Texture2D picture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        picture.hideFlags = HideFlags.HideAndDontSave;
        picture.wrapMode = TextureWrapMode.Clamp;
        return picture;
    }

    // A box with smooth round corners that stretches to any size
    static GUIStyle Rounded(int radius)
    {
        int size = radius * 2 + 2;
        Texture2D picture = Blank(size);
        for (int x = 0; x < size; x++)
            for (int y = 0; y < size; y++)
            {
                float dx = Mathf.Max(0f, Mathf.Max(radius - (x + 0.5f), (x + 0.5f) - (size - radius)));
                float dy = Mathf.Max(0f, Mathf.Max(radius - (y + 0.5f), (y + 0.5f) - (size - radius)));
                picture.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(radius - Mathf.Sqrt(dx * dx + dy * dy) + 0.5f)));
            }
        picture.Apply();
        GUIStyle style = new GUIStyle();
        style.normal.background = picture;
        style.border = new RectOffset(radius, radius, radius, radius);
        return style;
    }

    void Report(string what)
    {
        if (what == lastReport) return;
        lastReport = what;
        string log = Path.Combine(Path.Combine(Path.GetDirectoryName(Application.dataPath), "CWMods"), "log.txt");
        File.AppendAllText(log, "[Tags] " + what + Environment.NewLine);
    }
}
