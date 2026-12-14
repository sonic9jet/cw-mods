// Clone Button: buy it under Gadgets, hold it and left click to make a copy of yourself
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;

public static class ModEntry
{
    public static void Load()
    {
        GameObject go = new GameObject("CloneMod");
        UnityEngine.Object.DontDestroyOnLoad(go);
        go.hideFlags = HideFlags.HideAndDontSave;
        go.AddComponent<CloneBehaviour>();
    }
}

// Health for one clone. Shots from the Blaster and hard knocks take it away
public class CloneHealth : MonoBehaviour
{
    public float health = 100f;
    public float hurtAt = -10f;
    public float diedAt = -10f;
    float born, nextKnock;

    void Awake() { born = Time.time; }

    // the Blaster calls this by name
    public void CloneHit(float damage)
    {
        if (health <= 0f) return;
        health = Mathf.Max(0f, health - damage);
        hurtAt = Time.time;

        Rigidbody body = GetComponent<Rigidbody>();
        Camera cam = Camera.main;
        if (body == null || cam == null) return;
        Vector3 away = transform.position - cam.transform.position;
        away.y = 0f;
        body.AddForce(away.normalized * damage * 0.05f, ForceMode.VelocityChange);
        if (health <= 0f)
        {
            // freeze where it is, ready to turn to dust
            diedAt = Time.time;
            body.isKinematic = true;
            foreach (Collider solid in GetComponents<Collider>()) solid.enabled = false;
        }
    }

    // thrown things, long falls and fast bumps
    void OnCollisionEnter(Collision knock)
    {
        float speed = knock.relativeVelocity.magnitude;
        if (speed < 5f || Time.time - born < 1f || Time.time < nextKnock) return;
        nextKnock = Time.time + 0.5f;
        CloneHit((speed - 4f) * 8f);
    }
}

// Eats a clone away from the head down while the pieces blow off as dust
public class CloneDust : MonoBehaviour
{
    const float CrumbleTime = 2.5f; // seconds for the whole body to go
    const float SpeckLife = 1.6f;
    const int MostSpecks = 1400;

    // One part of the clone. Parts whose shape can be read lose one triangle at a time
    class Piece
    {
        public Renderer renderer;
        public Mesh mesh;
        public int[][] triangles;    // per submesh
        public Vector3[] points;     // in the world
        public List<Vector3> order = new List<Vector3>(); // x = when, y = submesh, z = first index
        public int next;
        public float when;           // for parts that vanish in one go
    }

    struct Speck
    {
        public Vector3 position, speed;
        public float born, size, seed;
        public Color color;
    }

    List<Piece> pieces = new List<Piece>();
    List<Speck> specks = new List<Speck>();
    GameObject cloud;
    Mesh cloudMesh;
    Material cloudMaterial;
    Vector3 wind;
    float started, bottom, height, chance;
    int budget = MostSpecks;

    public void Begin(Shader shader)
    {
        started = Time.time;
        Camera cam = Camera.main;
        wind = (cam != null ? cam.transform.right : transform.right) * 0.9f + Vector3.up * 0.5f;

        Renderer[] renderers = GetComponentsInChildren<Renderer>();
        bottom = transform.position.y;
        float top = bottom + 0.5f;
        foreach (Renderer r in renderers) top = Mathf.Max(top, r.bounds.max.y);
        height = top - bottom;

        int triangleCount = 0;
        foreach (Renderer r in renderers)
        {
            Piece piece = new Piece();
            piece.renderer = r;
            piece.when = When(r.bounds.center);
            MeshFilter filter = r.GetComponent<MeshFilter>();
            if (filter != null && filter.sharedMesh != null && filter.sharedMesh.isReadable)
            {
                // work on a copy so the real player model is never touched
                piece.mesh = Instantiate(filter.sharedMesh);
                filter.sharedMesh = piece.mesh;
                Vector3[] vertices = piece.mesh.vertices;
                piece.points = new Vector3[vertices.Length];
                for (int v = 0; v < vertices.Length; v++) piece.points[v] = r.transform.TransformPoint(vertices[v]);
                piece.triangles = new int[piece.mesh.subMeshCount][];
                for (int sub = 0; sub < piece.triangles.Length; sub++)
                {
                    piece.triangles[sub] = piece.mesh.GetTriangles(sub);
                    for (int i = 0; i + 2 < piece.triangles[sub].Length; i += 3)
                        piece.order.Add(new Vector3(When(Middle(piece, sub, i)), sub, i));
                }
                piece.order.Sort(delegate(Vector3 x, Vector3 y) { return x.x.CompareTo(y.x); });
                triangleCount += piece.order.Count;
            }
            pieces.Add(piece);
        }
        chance = triangleCount > 0 ? Mathf.Min(1f, (float)MostSpecks / triangleCount) : 1f;

        cloud = new GameObject("CloneAsh");
        cloudMesh = new Mesh();
        cloudMesh.MarkDynamic();
        cloud.AddComponent<MeshFilter>().sharedMesh = cloudMesh;
        MeshRenderer drawn = cloud.AddComponent<MeshRenderer>();
        if (shader != null) cloudMaterial = new Material(shader);
        drawn.sharedMaterial = cloudMaterial;
    }

    // 0 goes first, 1 goes last: top down, in ragged patches
    float When(Vector3 point)
    {
        float high = Mathf.Clamp01((point.y - bottom) / height);
        float patch = Mathf.PerlinNoise(point.x * 9f + point.y * 4f, point.z * 9f + point.y * 7f);
        return Mathf.Clamp01((1f - high) * 0.7f + patch * 0.4f - 0.05f);
    }

    static Vector3 Middle(Piece piece, int sub, int i)
    {
        int[] t = piece.triangles[sub];
        return (piece.points[t[i]] + piece.points[t[i + 1]] + piece.points[t[i + 2]]) / 3f;
    }

    void AddSpeck(Vector3 where)
    {
        if (budget <= 0) return;
        budget--;
        Speck speck = new Speck();
        speck.position = where;
        speck.speed = UnityEngine.Random.insideUnitSphere * 0.25f;
        speck.born = Time.time;
        speck.size = UnityEngine.Random.Range(0.012f, 0.035f);
        speck.seed = UnityEngine.Random.value * 6.28f;
        // mostly brown ash with a few glowing embers
        speck.color = UnityEngine.Random.value < 0.12f ? new Color(1f, 0.55f, 0.15f)
            : Color.Lerp(new Color(0.16f, 0.1f, 0.07f), new Color(0.62f, 0.47f, 0.33f), UnityEngine.Random.value);
        specks.Add(speck);
    }

    void Update()
    {
        if (cloud == null) return;
        float progress = (Time.time - started) / CrumbleTime;

        foreach (Piece piece in pieces)
        {
            if (piece.renderer == null) continue;
            if (piece.mesh == null)
            {
                if (!piece.renderer.enabled || progress < piece.when) continue;
                Bounds box = piece.renderer.bounds;
                for (int i = 0; i < 60; i++)
                    AddSpeck(box.center + Vector3.Scale(UnityEngine.Random.insideUnitSphere, box.extents));
                piece.renderer.enabled = false;
                continue;
            }
            List<int> changed = new List<int>();
            while (piece.next < piece.order.Count && piece.order[piece.next].x <= progress)
            {
                int sub = (int)piece.order[piece.next].y;
                int i = (int)piece.order[piece.next].z;
                if (UnityEngine.Random.value < chance) AddSpeck(Middle(piece, sub, i));
                // a triangle with all corners in one place cannot be seen
                piece.triangles[sub][i + 1] = piece.triangles[sub][i];
                piece.triangles[sub][i + 2] = piece.triangles[sub][i];
                if (!changed.Contains(sub)) changed.Add(sub);
                piece.next++;
            }
            foreach (int sub in changed) piece.mesh.SetTriangles(piece.triangles[sub], sub);
            if (piece.next >= piece.order.Count) piece.renderer.enabled = false;
        }

        DrawSpecks();
        if (progress > 1.1f && specks.Count == 0) Destroy(gameObject);
    }

    // All the dust is one mesh of little squares that face you
    void DrawSpecks()
    {
        for (int i = specks.Count - 1; i >= 0; i--)
            if (Time.time - specks[i].born >= SpeckLife) specks.RemoveAt(i);

        Camera cam = Camera.main;
        if (cam == null) return;
        Vector3[] corners = new Vector3[specks.Count * 4];
        Color[] colors = new Color[specks.Count * 4];
        int[] triangles = new int[specks.Count * 6];
        for (int i = 0; i < specks.Count; i++)
        {
            Speck speck = specks[i];
            float age = (Time.time - speck.born) / SpeckLife;
            Vector3 swirl = new Vector3(Mathf.Sin(Time.time * 4f + speck.seed), Mathf.Cos(Time.time * 3f + speck.seed), 0f) * 0.2f;
            speck.speed = Vector3.Lerp(speck.speed, wind + swirl, Time.deltaTime * 1.5f);
            speck.position += speck.speed * Time.deltaTime;
            specks[i] = speck;

            float size = speck.size * (1f - age * 0.6f);
            Vector3 right = cam.transform.right * size, up = cam.transform.up * size;
            corners[i * 4] = speck.position - right;
            corners[i * 4 + 1] = speck.position + up;
            corners[i * 4 + 2] = speck.position + right;
            corners[i * 4 + 3] = speck.position - up;
            Color color = speck.color;
            color.a = 1f - age * age;
            for (int c = 0; c < 4; c++) colors[i * 4 + c] = color;
            int[] order = { 0, 1, 2, 0, 2, 3 };
            for (int c = 0; c < 6; c++) triangles[i * 6 + c] = i * 4 + order[c];
        }
        cloudMesh.Clear();
        cloudMesh.vertices = corners;
        cloudMesh.colors = colors;
        cloudMesh.triangles = triangles;
        cloudMesh.RecalculateBounds();
    }

    void OnDestroy()
    {
        foreach (Piece piece in pieces) if (piece.mesh != null) Destroy(piece.mesh);
        if (cloud != null) Destroy(cloud);
        if (cloudMesh != null) Destroy(cloudMesh);
        if (cloudMaterial != null) Destroy(cloudMaterial);
    }
}

public class CloneBehaviour : MonoBehaviour
{
    const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    const int MostClones = 10;

    UnityEngine.Object buttonItem;
    bool held;
    bool backup;        // if the hand check fails, H makes a clone
    bool pressed;
    bool done;
    float next, nextPress;
    Assembly game;
    Shader shader;
    int layer;
    string lastReport;
    List<GameObject> clones = new List<GameObject>();
    AudioClip cloneSound;

    // One cloud of the poof
    class Puff
    {
        public GameObject ball;
        public Vector3 drift;
        public float born, size;
    }
    List<Puff> puffs = new List<Puff>();
    Shader soft;

    void Update()
    {
        if (done || Time.unscaledTime < next) return;
        next = Time.unscaledTime + 0.5f;
        try { if (FindGame() != null) AddButton(); }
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
        if (Cursor.lockState != CursorLockMode.Locked) return; // a menu is open
        if (ev.type == EventType.MouseDown && ev.button == 0 && held) pressed = true;
        if (ev.type == EventType.KeyDown && ev.keyCode == KeyCode.H && backup) pressed = true;
        DrawHealth();
        if (held) GUI.Label(new Rect(Screen.width / 2f - 70, Screen.height / 2f + 40, 200, 22), "Left click: clone");
    }

    void LateUpdate()
    {
        try
        {
            held = HoldingButton();
            if (pressed && Time.time >= nextPress) { nextPress = Time.time + 1f; PressButton(); MakeClone(); }
        }
        catch (Exception e) { Report("error: " + e.Message); }
        pressed = false;
        MoveButton();
        RemoveDead();
        MovePuffs();
    }

    // A copy of how you look right now: solid, but with no brain and no networking
    void MakeClone()
    {
        Component player = LocalPlayer();
        Camera cam = Camera.main;
        if (player == null || cam == null) { Report("no player to copy"); return; }

        GameObject clone = new GameObject("PlayerClone");
        int parts = 0;
        string detail = "";
        foreach (Renderer source in player.GetComponentsInChildren<Renderer>(true))
        {
            // your own body can be switched off for your eyes, so bendable parts are taken even then
            if (!source.gameObject.activeInHierarchy && !(source is SkinnedMeshRenderer)) continue;
            if (IsItem(source.transform, player.transform)) continue;
            // One awkward part must not stop the whole clone
            try
            {
                if (CopyPart(source, clone.transform))
                {
                    parts++;
                    detail += " " + source.name + "(" + (source.sharedMaterial == null ? "no material" : source.sharedMaterial.shader.name) + ")";
                    if (source is SkinnedMeshRenderer) detail += "[body part, " + lastFit + "]";
                }
            }
            catch (Exception e) { detail += " [failed " + source.name + ": " + e.Message + "]"; }
        }
        if (parts == 0) { Destroy(clone); Report("found nothing to copy:" + detail); return; }

        // Work from the floor under you to the floor in front of you
        Vector3 eye = cam.transform.position;
        Vector3 ahead = new Vector3(cam.transform.forward.x, 0f, cam.transform.forward.z).normalized;
        Vector3 feet = FloorBelow(eye, player, eye + Vector3.down * 1.6f);
        // stop short of a wall so the clone does not start inside it
        float reach = 2f;
        foreach (RaycastHit hit in Physics.RaycastAll(eye, ahead, 2.4f, ~0, QueryTriggerInteraction.Ignore))
            if (hit.rigidbody == null && !hit.collider.transform.IsChildOf(player.transform))
                reach = Mathf.Min(reach, Mathf.Max(1f, hit.distance - 0.4f));
        Vector3 spot = FloorBelow(eye + ahead * reach, player, feet + ahead * reach) + Vector3.up * 0.03f;

        GameObject pivot = new GameObject("PlayerCloneRoot");
        pivot.transform.position = feet;
        clone.transform.SetParent(pivot.transform, true);
        pivot.transform.position = spot;
        pivot.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
        MakeSolid(pivot);
        pivot.AddComponent<CloneHealth>();

        Vector3 middle = spot + Vector3.up;
        Poof(middle);
        PlayCloneSound(middle);

        clones.RemoveAll(delegate(GameObject c) { return c == null; });
        clones.Add(pivot);
        if (clones.Count > MostClones) { Destroy(clones[0]); clones.RemoveAt(0); }
        lastReport = null;
        Report("made a clone at " + spot + " (you are at " + feet + ") from " + parts + " parts:" + detail);
    }

    bool CopyPart(Renderer source, Transform clone)
    {
        Mesh mesh = null;
        Vector3 scale = Vector3.one;
        SkinnedMeshRenderer skin = source as SkinnedMeshRenderer;
        if (skin != null)
        {
            if (skin.sharedMesh == null) return false;
            mesh = new Mesh();
            skin.BakeMesh(mesh, true); // freeze the current pose
            mesh.RecalculateBounds();
            scale = FitScale(skin, mesh);
        }
        else
        {
            // hats, the visor face (text is a mesh too) and other solid parts
            MeshFilter filter = source.GetComponent<MeshFilter>();
            if (filter == null || filter.sharedMesh == null) return false;
            mesh = filter.sharedMesh;
            scale = source.transform.lossyScale;
        }

        GameObject part = new GameObject(source.name);
        part.transform.position = source.transform.position;
        part.transform.rotation = source.transform.rotation;
        part.transform.localScale = scale;
        part.AddComponent<MeshFilter>().sharedMesh = mesh;
        MeshRenderer copy = part.AddComponent<MeshRenderer>();
        copy.sharedMaterials = source.sharedMaterials;
        MaterialPropertyBlock block = new MaterialPropertyBlock();
        source.GetPropertyBlock(block);
        copy.SetPropertyBlock(block);
        part.transform.SetParent(clone, true);
        return true;
    }

    string lastFit;

    // The frozen body can come out many times too small or too big to see,
    // so size it to match the real one
    Vector3 FitScale(SkinnedMeshRenderer skin, Mesh mesh)
    {
        float real = skin.bounds.size.magnitude;
        Quaternion turn = skin.transform.rotation;
        float plain = WorldSize(mesh, turn, Vector3.one);
        float scaled = WorldSize(mesh, turn, skin.transform.lossyScale);
        lastFit = "real size " + real.ToString("F2") + ", plain " + plain.ToString("F2") + ", scaled " + scaled.ToString("F2");
        if (real < 0.05f || plain <= 0f || scaled <= 0f) return Vector3.one;

        bool usePlain = Mathf.Abs(Mathf.Log(plain / real)) <= Mathf.Abs(Mathf.Log(scaled / real));
        Vector3 scale = usePlain ? Vector3.one : skin.transform.lossyScale;
        float ratio = real / (usePlain ? plain : scaled);
        if (ratio > 3f || ratio < 0.33f) scale *= ratio; // neither is close
        return scale;
    }

    static float WorldSize(Mesh mesh, Quaternion turn, Vector3 scale)
    {
        Vector3 size = Vector3.Scale(mesh.bounds.size, scale);
        Vector3 x = turn * new Vector3(size.x, 0f, 0f);
        Vector3 y = turn * new Vector3(0f, size.y, 0f);
        Vector3 z = turn * new Vector3(0f, 0f, size.z);
        return new Vector3(Mathf.Abs(x.x) + Mathf.Abs(y.x) + Mathf.Abs(z.x),
            Mathf.Abs(x.y) + Mathf.Abs(y.y) + Mathf.Abs(z.y),
            Mathf.Abs(x.z) + Mathf.Abs(y.z) + Mathf.Abs(z.z)).magnitude;
    }

    // A body you can bump into: it falls, gets shoved and knocks things over
    static void MakeSolid(GameObject pivot)
    {
        BoxCollider box = pivot.AddComponent<BoxCollider>();
        box.center = new Vector3(0f, 0.9f, 0f);
        box.size = new Vector3(0.55f, 1.75f, 0.4f);
        Rigidbody body = pivot.AddComponent<Rigidbody>();
        body.mass = 30f;
        body.centerOfMass = new Vector3(0f, 0.6f, 0f);
        body.interpolation = RigidbodyInterpolation.Interpolate;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
    }

    // The floor under a point, ignoring yourself and loose objects
    static Vector3 FloorBelow(Vector3 from, Component player, Vector3 otherwise)
    {
        Vector3 best = otherwise;
        float nearest = float.MaxValue;
        foreach (RaycastHit hit in Physics.RaycastAll(from, Vector3.down, 6f, ~0, QueryTriggerInteraction.Ignore))
        {
            if (hit.rigidbody != null || hit.distance >= nearest) continue;
            if (hit.collider.transform.IsChildOf(player.transform)) continue;
            nearest = hit.distance;
            best = hit.point;
        }
        return best;
    }

    // ---- the button being pushed down ----
    Transform cap;
    Vector3 capHome;
    float pushedAt;

    void PressButton()
    {
        ReleaseButton();
        Camera cam = Camera.main;
        if (cam == null) return;
        float nearest = 2.5f;
        foreach (UnityEngine.Object o in Resources.FindObjectsOfTypeAll(typeof(Transform)))
        {
            Transform t = o as Transform;
            if (t == null || t.name != "ButtonCap" || !t.gameObject.activeInHierarchy || !t.gameObject.scene.IsValid()) continue;
            float distance = Vector3.Distance(t.position, cam.transform.position);
            if (distance < nearest) { nearest = distance; cap = t; }
        }
        if (cap == null) return;
        capHome = cap.localPosition;
        pushedAt = Time.time;
    }

    void MoveButton()
    {
        if (cap == null) return;
        float age = Time.time - pushedAt;
        if (age > 0.35f) { ReleaseButton(); return; }
        // quick push down, short hold, slower release
        float down = age < 0.07f ? age / 0.07f : age < 0.15f ? 1f : 1f - (age - 0.15f) / 0.2f;
        cap.localPosition = capHome + Vector3.down * 0.028f * down;
    }

    void ReleaseButton()
    {
        if (cap != null) cap.localPosition = capHome;
        cap = null;
    }

    // A clone with no health left crumbles into dust
    void RemoveDead()
    {
        for (int i = clones.Count - 1; i >= 0; i--)
        {
            if (clones[i] == null) { clones.RemoveAt(i); continue; }
            CloneHealth life = clones[i].GetComponent<CloneHealth>();
            if (life == null || life.health > 0f || Time.time - life.diedAt < 0.4f) continue;
            if (soft == null) soft = Shader.Find("UI/Default");
            if (soft == null) soft = PlainShader();
            clones[i].AddComponent<CloneDust>().Begin(soft);
            PlayDustSound(clones[i].transform.TransformPoint(new Vector3(0f, 0.9f, 0f)));
            clones.RemoveAt(i);
        }
    }

    AudioClip dustSound;

    // A long, soft rush of blowing sand
    void PlayDustSound(Vector3 where)
    {
        if (dustSound == null)
        {
            const int Rate = 44100;
            float[] samples = new float[Rate * 3];
            float low = 0f, lower = 0f;
            uint seed = 4321;
            for (int i = 0; i < samples.Length; i++)
            {
                float t = (float)i / Rate;
                seed = unchecked(seed * 1103515245u + 12345u);
                float noise = ((seed >> 16) & 0x7fff) / 16383.5f - 1f;
                low += 0.35f * (noise - low);
                lower += 0.04f * (noise - lower);
                float shape = Mathf.Clamp01(t / 0.5f) * Mathf.Clamp01((3f - t) / 1.6f);
                float flutter = 0.75f + 0.25f * Mathf.Sin(t * 23f) * Mathf.Sin(t * 7f);
                samples[i] = (low - lower) * shape * flutter * 0.6f;
            }
            dustSound = AudioClip.Create("DustSound", samples.Length, 1, Rate, false);
            dustSound.SetData(samples, 0);
        }
        GameObject speakerObject = new GameObject("DustSound");
        speakerObject.transform.position = where;
        AudioSource speaker = speakerObject.AddComponent<AudioSource>();
        speaker.clip = dustSound;
        speaker.spatialBlend = 0.6f;
        speaker.minDistance = 3f;
        speaker.volume = 0.8f;
        speaker.Play();
        Destroy(speakerObject, dustSound.length + 0.1f);
    }

    // A health bar shows over a clone for a few seconds after it is hurt
    void DrawHealth()
    {
        Camera cam = Camera.main;
        if (cam == null || Event.current.type != EventType.Repaint) return;
        if (true.Equals(AppDomain.CurrentDomain.GetData("PlayerTagsOn"))) return; // Player Tags draws the bars
        foreach (GameObject clone in clones)
        {
            if (clone == null) continue;
            CloneHealth life = clone.GetComponent<CloneHealth>();
            if (life == null || Time.time - life.hurtAt > 3f) continue;
            Vector3 point = cam.WorldToViewportPoint(clone.transform.TransformPoint(new Vector3(0f, 2f, 0f)));
            if (point.z <= 0f) continue;
            float x = point.x * Screen.width - 40f;
            float y = (1f - point.y) * Screen.height;
            GUI.color = Color.black;
            GUI.DrawTexture(new Rect(x - 2f, y - 2f, 84f, 12f), Texture2D.whiteTexture);
            GUI.color = Color.Lerp(Color.red, Color.green, life.health / 100f);
            GUI.DrawTexture(new Rect(x, y, 80f * life.health / 100f, 8f), Texture2D.whiteTexture);
            GUI.color = Color.white;
        }
    }

    // A burst of pale blue and white clouds
    void Poof(Vector3 where)
    {
        if (soft == null) soft = Shader.Find("UI/Default");
        if (soft == null) soft = PlainShader();
        for (int i = 0; i < 26; i++)
        {
            GameObject ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(ball.GetComponent<Collider>());
            Vector3 way = UnityEngine.Random.insideUnitSphere;
            ball.transform.position = where + Vector3.Scale(way, new Vector3(0.35f, 0.8f, 0.35f));
            ball.transform.localScale = Vector3.zero;
            if (soft != null) ball.GetComponent<Renderer>().material = new Material(soft);

            Puff puff = new Puff();
            puff.ball = ball;
            puff.drift = way * 1.1f + Vector3.up * 0.3f;
            puff.born = Time.time;
            puff.size = UnityEngine.Random.Range(0.25f, 0.6f);
            puffs.Add(puff);
        }
    }

    // Each cloud swells, floats outwards, fades and shrinks away
    void MovePuffs()
    {
        for (int i = puffs.Count - 1; i >= 0; i--)
        {
            Puff puff = puffs[i];
            float age = (Time.time - puff.born) / 0.8f;
            if (puff.ball == null || age >= 1f)
            {
                if (puff.ball != null)
                {
                    Destroy(puff.ball.GetComponent<Renderer>().material);
                    Destroy(puff.ball);
                }
                puffs.RemoveAt(i);
                continue;
            }
            float grow = age < 0.25f ? age * 4f : 1f - (age - 0.25f) / 0.75f * 0.7f;
            puff.ball.transform.localScale = Vector3.one * puff.size * grow;
            puff.ball.transform.position += puff.drift * Time.deltaTime * (1f - age);
            Color color = Color.Lerp(new Color(0.55f, 0.85f, 1f), Color.white, puff.size);
            color.a = 0.75f * (1f - age);
            puff.ball.GetComponent<Renderer>().material.color = color;
        }
    }

    // Plays from where the clone appears
    void PlayCloneSound(Vector3 where)
    {
        if (cloneSound == null) cloneSound = MakeCloneSound();
        GameObject speakerObject = new GameObject("CloneSound");
        speakerObject.transform.position = where;
        AudioSource speaker = speakerObject.AddComponent<AudioSource>();
        speaker.clip = cloneSound;
        speaker.spatialBlend = 0.6f;
        speaker.minDistance = 3f;
        speaker.volume = 0.7f;
        speaker.Play();
        Destroy(speakerObject, cloneSound.length + 0.1f);
    }

    // A warbling sci-fi sweep with a soft "poof", then echoes
    static AudioClip MakeCloneSound()
    {
        const int Rate = 44100;
        float[] dry = new float[Rate * 14 / 10];
        float phase = 0f, high = 0f, air = 0f;
        uint seed = 999;
        for (int i = 0; i < Rate / 2; i++)
        {
            float t = (float)i / Rate;
            float pitch = Mathf.Lerp(280f, 1250f, t / 0.3f) + 90f * Mathf.Sin(t * 2f * Mathf.PI * 18f);
            phase += 2f * Mathf.PI * pitch / Rate;
            float shape = Mathf.Clamp01(t / 0.03f) * Mathf.Clamp01((0.45f - t) / 0.2f);
            float tone = (Mathf.Sin(phase) + 0.5f * Mathf.Sin(phase * 1.5f) + 0.25f * Mathf.Sin(phase * 2.01f)) * shape * 0.3f;
            seed = unchecked(seed * 1103515245u + 12345u);
            float noise = ((seed >> 16) & 0x7fff) / 16383.5f - 1f;
            high += 0.12f * (noise - high);
            air = high * Mathf.Exp(-t / 0.09f) * 0.9f;
            dry[i] = tone + air;
        }

        float[] samples = (float[])dry.Clone();
        int gap = Rate * 16 / 100;
        for (int echo = 1; echo <= 5; echo++)
        {
            float loudness = Mathf.Pow(0.55f, echo);
            for (int i = gap * echo; i < samples.Length; i++) samples[i] += dry[i - gap * echo] * loudness;
        }
        for (int i = 0; i < samples.Length; i++)
            samples[i] = Mathf.Clamp(samples[i], -1f, 1f) * Mathf.Clamp01((samples.Length - i) / 4000f);

        AudioClip clip = AudioClip.Create("CloneSound", samples.Length, 1, Rate, false);
        clip.SetData(samples, 0);
        return clip;
    }

    // Leaves out whatever is in your hand
    static bool IsItem(Transform t, Transform player)
    {
        for (; t != null && t != player; t = t.parent)
            if (t.name.StartsWith("CloneButton") || t.name.StartsWith("Blaster") || t.name.StartsWith("NightCam")) return true;
        return false;
    }

    void AddButton()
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
        gun.name = "CloneButton";
        gun.hideFlags = HideFlags.DontUnloadUnusedAsset;
        // Must be the same for every player
        Put(gun, "persistentID", "d2a7f5c8-1b39-4e64-9c0a-7f4e2b8d6a11");
        Put(gun, "displayName", "Clone Button");
        Put(gun, "price", 100);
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
        buttonItem = gun;
        Report("added Clone Button under Gadgets, id " + Get(gun, "id"));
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
        GameObject holder = new GameObject("CloneButtonPrefab");
        holder.SetActive(false);
        UnityEngine.Object.DontDestroyOnLoad(holder);
        holder.hideFlags = HideFlags.HideAndDontSave;
        GameObject model = UnityEngine.Object.Instantiate(original, holder.transform);
        model.name = "CloneButton";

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

    static readonly string[] Letters =
    {
        "111100100100111", // C
        "100100100100111", // L
        "111101101101111", // O
        "101111111111101", // N
        "111100111100111"  // E
    };

    // A dark box with a big red button on top, labelled CLONE
    void Shape(Transform root)
    {
        Box(root, new Vector3(0f, -0.03f, 0f), new Vector3(0.21f, 0.06f, 0.21f), new Color(0.07f, 0.07f, 0.14f));
        Box(root, new Vector3(0f, 0.003f, 0f), new Vector3(0.19f, 0.012f, 0.19f), new Color(0.17f, 0.17f, 0.3f));
        GameObject button = new GameObject("ButtonCap");
        button.layer = layer;
        button.transform.SetParent(root, false);
        Rod(button.transform, new Vector3(0f, 0f, 0f), new Vector3(0f, 0.045f, 0f), 0.165f, new Color(0.85f, 0.06f, 0.05f));

        const float Pixel = 0.0072f;
        for (int letter = 0; letter < Letters.Length; letter++)
            for (int i = 0; i < 15; i++)
            {
                if (Letters[letter][i] != '1') continue;
                float x = (letter * 4 + i % 3 - 9) * Pixel;
                float z = (2 - i / 3) * Pixel;
                Box(button.transform, new Vector3(x, 0.047f, z), new Vector3(Pixel, 0.003f, Pixel), Color.white);
            }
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

    static Sprite DrawIcon()
    {
        Texture2D picture = new Texture2D(128, 128);
        for (int x = 0; x < 128; x++)
            for (int y = 0; y < 128; y++) picture.SetPixel(x, y, Color.clear);
        int[] lines = { 20,30,108,30, 108,30,108,52, 108,52,20,52, 20,52,20,30, 36,52,36,76, 36,76,48,86, 48,86,80,86,
            80,86,92,76, 92,76,92,52, 36,76,48,70, 48,70,80,70, 80,70,92,76 };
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

    static object Field(object target, string name)
    {
        if (target == null) return null;
        FieldInfo f = target.GetType().GetField(name, All);
        return f == null ? null : f.GetValue(target);
    }

    bool HoldingButton()
    {
        if (buttonItem == null) return false;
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
        Type itemType = buttonItem.GetType();
        if (held.GetType() == itemType) return held.Equals(buttonItem);
        foreach (FieldInfo f in held.GetType().GetFields(All))
            if (f.FieldType == itemType) return buttonItem.Equals(f.GetValue(held));
        Broken("held item has no Item field: " + held.GetType().Name);
        return false;
    }

    void Broken(string why)
    {
        backup = true;
        Report(why + " (press H to make a clone)");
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
        File.AppendAllText(log, "[Clone] " + text + Environment.NewLine);
    }
}
