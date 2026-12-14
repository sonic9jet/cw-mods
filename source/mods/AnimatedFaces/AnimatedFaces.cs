// Animated faces: press N, pick a face. The choice is saved.
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;

public static class ModEntry
{
    public static void Load()
    {
        GameObject go = new GameObject("AnimatedFaces");
        UnityEngine.Object.DontDestroyOnLoad(go);
        go.hideFlags = HideFlags.HideAndDontSave;
        go.AddComponent<AnimatedFacesBehaviour>();
    }
}

// What we changed on one player's face, so it can be put back
public class FaceState
{
    public Component visor;
    public Component text;
    public PropertyInfo textProperty;
    public string shown;
    public float changed;
    public bool moving;
    public Vector3 baseScale, setScale;
    public Quaternion baseTurn, setTurn;
}

public class AnimatedFacesBehaviour : MonoBehaviour
{
    const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    const float Step = 0.4f;        // seconds per frame; faster would flood the lobby
    const float SettleTime = 6f;    // send nothing this long after a new area loads

    static readonly string[] Names = { "Off", "Blink", "Happy", "Wink", "Surprised", "Loading", "Hearts" };
    static readonly string[][] Frames =
    {
        new string[0],
        new string[] { "o_o", "o_o", "o_o", "o_o", "o_o", "o_o", "=_=", "-_-", "=_=" },
        new string[] { "^_^", "^u^", "^o^", "^u^" },
        new string[] { "^_^", "^_^", "^_^", "^_~", "^_-", "^_~" },
        new string[] { "o_o", "o.o", "O_O", "O0O", "O_O", "o.o" },
        new string[] { ".", "..", "...", ".." },
        new string[] { "<3", "<33" }
    };

    int picked;
    bool open;
    bool oldVisible;
    CursorLockMode oldLock;
    string original;        // your own face, to put back
    string lastSent;
    float nextSend;
    float nextSearch;
    float quietUntil;
    string scene;
    string lastReport;

    Type visorType;
    Type playerType;
    Type viewType;
    MethodInfo rpc;
    object everyone;
    List<FaceState> faces = new List<FaceState>();
    Component myVisor;

    void Start()
    {
        try { picked = Mathf.Clamp(int.Parse(File.ReadAllText(FilePath("face.txt"))), 0, Names.Length - 1); }
        catch { } // nothing saved yet
        try { original = File.ReadAllText(FilePath("face_original.txt")); }
        catch { }
    }

    bool FindClasses()
    {
        if (rpc != null) return true;
        Assembly game = null;
        Type targetType = null;
        foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
        {
            if (a.GetName().Name == "Assembly-CSharp") game = a;
            if (viewType == null) viewType = a.GetType("Photon.Pun.PhotonView");
            if (targetType == null) targetType = a.GetType("Photon.Pun.RpcTarget");
        }
        if (game == null || viewType == null || targetType == null) return false;
        playerType = game.GetType("Player");
        visorType = game.GetType("PlayerVisor");
        if (playerType == null || visorType == null) return false;
        everyone = Enum.Parse(targetType, "All");
        rpc = viewType.GetMethod("RPC", new Type[] { typeof(string), targetType, typeof(object[]) });
        return rpc != null;
    }

    // Keeps a list of every player's face, so all of them can be animated smoothly
    void FindFaces()
    {
        for (int i = faces.Count - 1; i >= 0; i--)
            if (faces[i].visor == null || faces[i].text == null) faces.RemoveAt(i);

        foreach (UnityEngine.Object o in Resources.FindObjectsOfTypeAll(visorType))
        {
            Component visor = o as Component;
            if (visor == null || !visor.gameObject.scene.IsValid()) continue;
            bool known = false;
            foreach (FaceState f in faces) if (f.visor == visor) known = true;
            if (known) continue;
            Component text = Get(visor, "visorFaceText") as Component;
            if (text == null) continue;
            PropertyInfo property = text.GetType().GetProperty("text", typeof(string));
            if (property == null) continue;
            FaceState face = new FaceState();
            face.visor = visor;
            face.text = text;
            face.textProperty = property;
            faces.Add(face);
        }

        myVisor = null;
        FieldInfo localField = playerType.GetField("localPlayer", All);
        PropertyInfo localProperty = playerType.GetProperty("localPlayer", All);
        object local = localField != null ? localField.GetValue(null)
            : localProperty != null ? localProperty.GetValue(null, null) : null;
        Component player = local as Component;
        if (player != null) myVisor = player.GetComponentInChildren(visorType);
    }

    static object Get(object target, string name)
    {
        FieldInfo f = target.GetType().GetField(name, All);
        return f == null ? null : f.GetValue(target);
    }

    static bool Flag(object target, string name)
    {
        object value = Get(target, name);
        return value is bool && (bool)value;
    }

    static int FaceFor(string text)
    {
        for (int i = 1; i < Frames.Length; i++)
            if (Array.IndexOf(Frames[i], text) >= 0) return i;
        return 0;
    }

    void LateUpdate()
    {
        if (open)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
        try
        {
            string current = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            if (current != scene)
            {
                scene = current;
                quietUntil = Time.unscaledTime + SettleTime;
                nextSearch = 0f;
                lastSent = null;
                faces.Clear();
                myVisor = null;
                Report("entered area " + current);
            }
            if (Time.unscaledTime >= nextSearch)
            {
                nextSearch = Time.unscaledTime + 2f;
                if (!FindClasses()) return;
                FindFaces();
            }
            SendNextFrame();
            foreach (FaceState face in faces) Animate(face);
        }
        catch (Exception e) { ReportError(e); }
    }

    void SendNextFrame()
    {
        if (picked == 0 || myVisor == null) return;
        if (Time.unscaledTime < quietUntil || Time.unscaledTime < nextSend) return;
        // Leave the game's death face and blocked face alone
        if (Flag(myVisor, "m_playedDeadAnim") || Flag(myVisor, "m_restrictedCommunication")) return;
        string[] frames = Frames[picked];
        string frame = frames[(int)(Time.unscaledTime / Step) % frames.Length];
        if (frame == lastSent) return;
        RememberOwnFace();
        Send(frame);
    }

    void RememberOwnFace()
    {
        string now = Get(myVisor, "m_faceText") as string;
        if (string.IsNullOrEmpty(now) || FaceFor(now) != 0 || now == original) return;
        original = now;
        File.WriteAllText(FilePath("face_original.txt"), original);
    }

    // Uses the game's own face function, so everyone in the lobby sees it
    void Send(string frame)
    {
        Component view = myVisor.GetComponentInParent(viewType);
        if (view == null) return;
        nextSend = Time.unscaledTime + Step * 0.9f;
        rpc.Invoke(view, new object[] { "RPCA_SetVisorText", everyone, new object[] { frame } });
        lastSent = frame;
    }

    // Runs every frame: eases each new face in, then keeps it gently moving
    void Animate(FaceState face)
    {
        if (face.visor == null || face.text == null) return;
        Transform t = face.text.transform;
        string text = face.textProperty.GetValue(face.text, null) as string;
        int kind = Flag(face.visor, "m_playedDeadAnim") ? 0 : FaceFor(text);

        // If the game changed the size or angle itself, treat that as the new normal
        if (!face.moving || t.localScale != face.setScale) face.baseScale = t.localScale;
        if (!face.moving || t.localRotation != face.setTurn) face.baseTurn = t.localRotation;

        if (kind == 0)
        {
            if (face.moving) { t.localScale = face.baseScale; t.localRotation = face.baseTurn; face.moving = false; }
            face.shown = text;
            return;
        }
        if (text != face.shown) { face.shown = text; face.changed = Time.unscaledTime; }

        float time = Time.unscaledTime;
        float grow = 1f;
        float angle = 0f;
        if (kind == 1) grow = 1f + 0.025f * Mathf.Sin(time * 2f);
        if (kind == 2) { grow = 1f + 0.08f * Mathf.Sin(time * 5f); angle = 5f * Mathf.Sin(time * 2.5f); }
        if (kind == 3) angle = 8f * Mathf.Sin(time * 2f);
        if (kind == 4) grow = 1.05f + 0.1f * Mathf.Sin(time * 3f);
        if (kind == 5) angle = 3f * Mathf.Sin(time * 3f);
        if (kind == 6) grow = 1f + 0.18f * Mathf.Pow(Mathf.Max(0f, Mathf.Sin(time * 6f)), 2f);

        // Each new frame opens up smoothly instead of snapping in
        float open01 = Mathf.SmoothStep(0.55f, 1f, (time - face.changed) / 0.18f);

        face.setScale = Vector3.Scale(face.baseScale, new Vector3(grow, grow * open01, 1f));
        face.setTurn = face.baseTurn * Quaternion.Euler(0f, 0f, angle);
        t.localScale = face.setScale;
        t.localRotation = face.setTurn;
        face.moving = true;
    }

    void OnGUI()
    {
        Event ev = Event.current;
        if (ev.type == EventType.KeyDown && ev.keyCode == KeyCode.N)
        {
            Toggle();
            ev.Use();
            return;
        }
        if (!open) return;
        if (ev.type == EventType.KeyDown)
        {
            if (ev.keyCode == KeyCode.Escape) { Toggle(); return; }
            if (ev.keyCode == KeyCode.Alpha0) { Pick(0); ev.Use(); }
            int number = ev.keyCode - KeyCode.Alpha1 + 1;
            if (number > 0 && number < Names.Length) { Pick(number); ev.Use(); }
        }
        GUI.Box(new Rect(Screen.width - 280, 20, 260, 40 + Names.Length * 32), "ANIMATED FACES (N)");
        for (int i = 0; i < Names.Length; i++)
        {
            string label = i + ". " + Names[i] + (i == picked ? "  <" : "");
            if (GUI.Button(new Rect(Screen.width - 270, 50 + i * 32, 240, 28), label)) Pick(i);
        }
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

    void Pick(int index)
    {
        try
        {
            if (picked == 0 && index != 0 && myVisor != null) RememberOwnFace();
            picked = index;
            lastSent = null;
            if (picked == 0 && myVisor != null && !string.IsNullOrEmpty(original)) Send(original);
            File.WriteAllText(FilePath("face.txt"), picked.ToString());
        }
        catch (Exception e) { ReportError(e); }
    }

    void ReportError(Exception e)
    {
        Exception cause = e.InnerException ?? e;
        Report("error: " + cause.Message);
    }

    static string FilePath(string file)
    {
        return Path.Combine(Path.Combine(Path.GetDirectoryName(Application.dataPath), "CWMods"), file);
    }

    void Report(string message)
    {
        if (message == lastReport) return;
        lastReport = message;
        File.AppendAllText(FilePath("log.txt"), "[AnimatedFaces] " + message + Environment.NewLine);
    }
}
