// Portal Gun: buy it under Gadgets for $300. Left click blue, right click orange, R removes both
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;

public static class ModEntry
{
    public static void Load()
    {
        GameObject go = new GameObject("PortalGunMod");
        UnityEngine.Object.DontDestroyOnLoad(go);
        go.hideFlags = HideFlags.HideAndDontSave;
        go.AddComponent<PortalGunBehaviour>();
    }
}

[DefaultExecutionOrder(10000)] // after the game has moved its camera
public class PortalGunBehaviour : MonoBehaviour
{
    const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    const float HalfWide = 0.55f, HalfTall = 0.95f;
    const int Rings = 10, Slices = 32;

    static readonly Color[] Tint = { new Color(0.1f, 0.6f, 1f), new Color(1f, 0.5f, 0.05f) };
    static readonly Quaternion Flip = Quaternion.Euler(0f, 180f, 0f);

    class Portal
    {
        public GameObject root, visual, face, ring;
        public Mesh faceMesh, ringMesh;
        public Material open, closed;
        public Camera view;
        public RenderTexture picture;
        public Portal partner;
        public float born, heard, ringAt;
        public int colour;
    }

    // two portals for each player who has the mod. Yours are under 0
    Dictionary<int, Portal[]> pairs = new Dictionary<int, Portal[]>();

    Portal[] Pair(int owner)
    {
        Portal[] pair;
        if (!pairs.TryGetValue(owner, out pair)) { pair = new Portal[2]; pairs[owner] = pair; }
        return pair;
    }

    static bool Exists(Portal p) { return p != null && p.root != null && p.view != null; }

    bool Alive(int i) { return Exists(Pair(0)[i]); }

    // every portal that has a partner to lead to
    List<Portal> Linked()
    {
        List<Portal> found = new List<Portal>();
        foreach (Portal[] pair in pairs.Values)
        {
            if (!Exists(pair[0]) || !Exists(pair[1])) continue;
            pair[0].partner = pair[1];
            pair[1].partner = pair[0];
            found.Add(pair[0]);
            found.Add(pair[1]);
        }
        return found;
    }

    // ---------------------------------------------------------------- start up

    UnityEngine.Object gunItem;
    bool done, held, backup, manual;
    int wantShot = -1;
    bool wantClear;
    float nextSearch, nextShot;
    Assembly game;
    Type playerType;
    string lastReport, hint = "";
    float hintAt = -10f;
    int layer;

    void Start() { RenderPipelineManager.beginCameraRendering += BeforeCamera; }

    void OnDestroy()
    {
        RenderPipelineManager.beginCameraRendering -= BeforeCamera;
        CloseEverything();
    }

    void Update()
    {
        if (done || Time.unscaledTime < nextSearch) return;
        nextSearch = Time.unscaledTime + 0.5f;
        try { if (FindGame() != null) AddGun(); }
        catch (Exception e)
        {
            done = true;
            backup = true;
            Report("could not add the shop item: " + (e.InnerException ?? e).Message);
        }
    }

    Assembly FindGame()
    {
        if (game == null)
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
                if (a.GetName().Name == "Assembly-CSharp") { game = a; playerType = a.GetType("Player"); break; }
        return game;
    }

    Component LocalPlayer()
    {
        if (FindGame() == null || playerType == null) return null;
        FieldInfo f = playerType.GetField("localPlayer", All);
        if (f != null) return f.GetValue(null) as Component;
        PropertyInfo p = playerType.GetProperty("localPlayer", All);
        return p == null ? null : p.GetValue(null, null) as Component;
    }

    // ---------------------------------------------------------------- input

    void OnGUI()
    {
        Event ev = Event.current;
        if (Cursor.lockState != CursorLockMode.Locked) return; // a menu is open
        bool armed = held || manual;
        if (ev.type == EventType.MouseDown && armed && ev.button <= 1) wantShot = ev.button;
        if (ev.type == EventType.KeyDown && ev.keyCode == KeyCode.R && armed) wantClear = true;
        if (ev.type == EventType.KeyDown && ev.keyCode == KeyCode.Y && backup)
        {
            manual = !manual;
            Say(manual ? "Portal gun on" : "Portal gun off");
        }
        if (ev.type == EventType.KeyDown && ev.keyCode == KeyCode.I && (armed || Linked().Count > 0))
        {
            liveOff = !liveOff;
            Say(liveOff ? "Portal pictures off" : "Portal pictures on");
        }
        if (ev.type != EventType.Repaint) return;

        float cx = Screen.width / 2f, cy = Screen.height / 2f;
        if (armed)
        {
            // two half circles, solid once that portal is placed
            if (arcs == null || arcs[0] == null) arcs = new Texture2D[] { Arc(true), Arc(false) };
            for (int i = 0; i < 2; i++)
            {
                Color c = Tint[i];
                c.a = Alive(i) ? 1f : 0.35f;
                GUI.color = c;
                GUI.DrawTexture(new Rect(cx - 16, cy - 16, 32, 32), arcs[i]);
            }
            GUI.color = new Color(1f, 1f, 1f, 0.75f);
            GUI.DrawTexture(new Rect(cx - 1.5f, cy - 1.5f, 3, 3), Texture2D.whiteTexture);
            GUI.Label(new Rect(cx - 130, cy + 40, 300, 22), "Left: blue  Right: orange  R: remove  I: pictures");
        }
        float age = Time.time - hintAt;
        if (age < 1.8f)
        {
            GUI.color = new Color(1f, 1f, 1f, Mathf.Clamp01((1.8f - age) * 2f));
            GUI.Label(new Rect(cx - 130, cy + 62, 300, 22), hint);
        }
        GUI.color = Color.white;
    }

    Texture2D[] arcs;

    static Texture2D Arc(bool left)
    {
        Texture2D t = Picture(32, 32);
        for (int x = 0; x < 32; x++)
            for (int y = 0; y < 32; y++)
            {
                float dx = x - 15.5f, dy = y - 15.5f;
                float a = Mathf.Clamp01(2.2f - Mathf.Abs(Mathf.Sqrt(dx * dx + dy * dy) - 12f));
                if (left ? dx > -2f : dx < 2f) a = 0f;
                t.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        t.Apply();
        return t;
    }

    void Say(string words) { hint = words; hintAt = Time.time; }

    // ---------------------------------------------------------------- every frame

    void LateUpdate()
    {
        try
        {
            held = HoldingGun();
            List<int> owners = new List<int>(pairs.Keys);
            foreach (int owner in owners)
                for (int i = 0; i < 2; i++)
                    if (pairs[owner][i] != null && !Exists(pairs[owner][i])) Close(owner, i); // new level
            if (wantClear) { Close(0, 0); Close(0, 1); Tell(0); Tell(1); Say("Portals removed"); }
            if (wantShot >= 0 && Time.time >= nextShot) { nextShot = Time.time + 0.45f; Shoot(wantShot); }
            Animate();
            Recoil();
            Share();
        }
        catch (Exception e) { Report("error: " + e.Message); }
        wantShot = -1;
        wantClear = false;
    }

    // ---------------------------------------------------------------- shooting

    void Shoot(int which)
    {
        Camera cam = Camera.main;
        Component player = LocalPlayer();
        if (cam == null || player == null) return;
        Vector3 from = cam.transform.position, aim = cam.transform.forward;
        Vector3 muzzle = from + aim * 0.45f + cam.transform.right * 0.18f - cam.transform.up * 0.13f;

        TintGun(Tint[which]);
        Kick();
        Play(ShotSound(which), muzzle, 0.8f, 0.3f);

        RaycastHit hit;
        if (!Solid(from, aim, 80f, player, out hit))
        {
            Bolt(muzzle, from + aim * 80f, Tint[which]);
            Fail("Nothing to put a portal on");
            return;
        }
        Bolt(muzzle, hit.point, Tint[which]);
        if (hit.rigidbody != null || (playerType != null && hit.collider.GetComponentInParent(playerType) != null))
        {
            Fail("Portals need a wall, floor or ceiling");
            return;
        }

        Vector3 normal = hit.normal;
        Vector3 up = Vector3.ProjectOnPlane(Mathf.Abs(normal.y) < 0.7f ? Vector3.up : aim, normal).normalized;
        if (up.sqrMagnitude < 0.01f) up = Vector3.ProjectOnPlane(Vector3.forward, normal).normalized;
        Quaternion facing = Quaternion.LookRotation(normal, up);

        Vector3 spot = hit.point;
        if (!Fit(ref spot, facing, player)) { Fail("Not enough room there"); return; }

        Portal replaced = Pair(0)[which]; // looked up first: the list must not change while read
        foreach (Portal[] pair in pairs.Values)
            for (int i = 0; i < 2; i++)
            {
                Portal other = pair[i];
                if (!Exists(other) || other == replaced) continue;
                if (Vector3.Distance(spot, other.root.transform.position) < 1.2f
                    && Vector3.Dot(normal, other.root.transform.forward) > 0.9f)
                {
                    Fail("Too close to another portal");
                    return;
                }
            }

        Open(0, which, spot + normal * 0.012f, facing, cam);
        nextTravel = Time.time + 0.8f;
        Tell(which);
    }

    void Fail(string why)
    {
        Say(why);
        Camera cam = Camera.main;
        if (cam != null) Play(FailSound(), cam.transform.position + cam.transform.forward, 0.5f, 0f);
    }

    // The first fixed thing along a line, ignoring yourself
    static bool Solid(Vector3 from, Vector3 way, float far, Component player, out RaycastHit best)
    {
        best = new RaycastHit();
        bool found = false;
        foreach (RaycastHit hit in Physics.RaycastAll(from, way, far, ~0, QueryTriggerInteraction.Ignore))
        {
            if (hit.collider.transform.IsChildOf(player.transform)) continue;
            if (found && hit.distance >= best.distance) continue;
            best = hit;
            found = true;
        }
        return found;
    }

    // Slides the portal away from edges, corners and the floor until it fits
    bool Fit(ref Vector3 spot, Quaternion facing, Component player)
    {
        Vector3 normal = facing * Vector3.forward;
        Vector3[] edges = { facing * Vector3.right * HalfWide, facing * Vector3.left * HalfWide,
            facing * Vector3.up * HalfTall, facing * Vector3.down * HalfTall };
        for (int go = 0; go < 8; go++)
        {
            bool moved = false;
            foreach (Vector3 edge in edges)
            {
                RaycastHit hit;
                if (Solid(spot + normal * 0.08f, edge.normalized, edge.magnitude, player, out hit) && hit.rigidbody == null)
                {
                    spot -= edge.normalized * (edge.magnitude - hit.distance + 0.01f);
                    moved = true;
                }
                else if (!Solid(spot + edge * 0.92f + normal * 0.15f, -normal, 0.3f, player, out hit))
                {
                    spot -= edge.normalized * 0.15f;
                    moved = true;
                }
            }
            if (!moved) return true;
        }
        RaycastHit last;
        foreach (Vector3 edge in edges)
            if (!Solid(spot + edge * 0.8f + normal * 0.15f, -normal, 0.3f, player, out last)) return false;
        return true;
    }

    void Bolt(Vector3 from, Vector3 to, Color color)
    {
        GameObject bolt = new GameObject("PortalBolt");
        LineRenderer line = bolt.AddComponent<LineRenderer>();
        line.sharedMaterial = GlowMaterial();
        line.positionCount = 2;
        line.SetPosition(0, from);
        line.SetPosition(1, to);
        line.startWidth = 0.015f;
        line.endWidth = 0.09f;
        line.startColor = new Color(color.r, color.g, color.b, 0.2f);
        line.endColor = color;
        Destroy(bolt, 0.14f);
    }

    // ---------------------------------------------------------------- portals

    void Open(int owner, int which, Vector3 position, Quaternion facing, Camera main)
    {
        Close(owner, which);
        Portal p = new Portal();
        p.colour = which;
        p.born = p.heard = Time.time;
        p.root = new GameObject(which == 0 ? "BluePortal" : "OrangePortal");
        p.root.transform.SetPositionAndRotation(position, facing);
        p.visual = new GameObject("Visual");
        p.visual.transform.SetParent(p.root.transform, false);
        p.visual.transform.localScale = Vector3.zero;

        p.faceMesh = Disc();
        p.face = Show(p.visual.transform, p.faceMesh, 0f);
        p.closed = TexturedMaterial(SwirlPicture(Tint[which]));

        p.picture = new RenderTexture(Mathf.Clamp(Screen.width / 5, 192, 384), Mathf.Clamp(Screen.height / 5, 108, 216), 16,
            SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.RGB111110Float)
                ? RenderTextureFormat.RGB111110Float : RenderTextureFormat.RGB565);
        p.open = TexturedMaterial(p.picture);
        p.face.GetComponent<MeshRenderer>().sharedMaterial = p.closed;

        p.ringMesh = new Mesh();
        p.ringMesh.MarkDynamic();
        p.ring = Show(p.visual.transform, p.ringMesh, 0.012f);
        p.ring.GetComponent<MeshRenderer>().sharedMaterial = GlowMaterial();

        // the camera that looks out of the other portal, for this one's picture
        GameObject eye = new GameObject("PortalView");
        p.view = eye.AddComponent<Camera>();
        p.view.CopyFrom(main);
        p.view.targetTexture = p.picture;
        p.view.depth = main.depth - 2;
        p.view.farClipPlane = Mathf.Min(main.farClipPlane, 30f);
        p.view.enabled = false;
        CheapLook(main, p.view);

        Pair(owner)[which] = p;
        Play(OpenSound(which), position, 0.7f, owner == 0 ? 0.85f : 1f);
        Report("opened " + p.root.name + (owner == 0 ? "" : " of player " + owner) + " at " + position);
    }

    // No shadows or screen effects through the portal: they cost the most
    static void CheapLook(Camera main, Camera view)
    {
        view.allowHDR = false;
        view.allowMSAA = false;
        Component mine = main.GetComponent("UniversalAdditionalCameraData");
        if (mine == null) return;
        Component theirs = view.GetComponent("UniversalAdditionalCameraData");
        if (theirs == null) theirs = view.gameObject.AddComponent(mine.GetType());
        foreach (string name in new string[] { "renderShadows", "renderPostProcessing", "requiresDepthTexture", "requiresColorTexture" })
        {
            PropertyInfo p = mine.GetType().GetProperty(name);
            if (p != null && p.CanWrite) p.SetValue(theirs, false, null);
        }
    }

    void Close(int owner, int which)
    {
        Portal[] pair = Pair(owner);
        Portal p = pair[which];
        if (p == null) return;
        pair[which] = null;
        if (p.view != null) { p.view.targetTexture = null; Destroy(p.view.gameObject); }
        if (p.root != null) Destroy(p.root);
        if (p.picture != null) { p.picture.Release(); Destroy(p.picture); }
        if (p.closed != null) { Destroy(p.closed.mainTexture); Destroy(p.closed); }
        if (p.open != null) Destroy(p.open);
        if (p.faceMesh != null) Destroy(p.faceMesh);
        if (p.ringMesh != null) Destroy(p.ringMesh);
    }

    void CloseEverything()
    {
        List<int> owners = new List<int>(pairs.Keys);
        foreach (int owner in owners) { Close(owner, 0); Close(owner, 1); }
    }

    static GameObject Show(Transform parent, Mesh mesh, float forward)
    {
        GameObject go = new GameObject("Part");
        go.transform.SetParent(parent, false);
        go.transform.localPosition = new Vector3(0f, 0f, forward);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>();
        return go;
    }

    // An oval cut into many small triangles, so the view through it lines up
    static Mesh Disc()
    {
        Vector3[] points = new Vector3[1 + Rings * Slices];
        Vector2[] uv = new Vector2[points.Length];
        uv[0] = new Vector2(0.5f, 0.5f);
        for (int r = 0; r < Rings; r++)
            for (int s = 0; s < Slices; s++)
            {
                float far = (r + 1f) / Rings, a = s * Mathf.PI * 2f / Slices;
                int i = 1 + r * Slices + s;
                points[i] = new Vector3(Mathf.Cos(a) * far * HalfWide, Mathf.Sin(a) * far * HalfTall, 0f);
                uv[i] = new Vector2(0.5f + Mathf.Cos(a) * far * 0.5f, 0.5f + Mathf.Sin(a) * far * 0.5f);
            }
        List<int> tri = new List<int>();
        for (int s = 0; s < Slices; s++)
        {
            int n = (s + 1) % Slices;
            Both(tri, 0, 1 + s, 1 + n);
            for (int r = 0; r < Rings - 1; r++)
            {
                int a = 1 + r * Slices, b = a + Slices;
                Both(tri, a + s, b + s, b + n);
                Both(tri, a + s, b + n, a + n);
            }
        }
        Mesh mesh = new Mesh();
        mesh.vertices = points;
        mesh.uv = uv;
        mesh.triangles = tri.ToArray();
        mesh.RecalculateBounds();
        return mesh;
    }

    static void Both(List<int> tri, int a, int b, int c)
    {
        tri.Add(a); tri.Add(b); tri.Add(c);
        tri.Add(a); tri.Add(c); tri.Add(b);
    }

    bool liveOff; // the I key: swirls only, for slow computers
    int frames, takeTurns;

    void Animate()
    {
        Camera main = Camera.main;
        if (main == null) return;
        Linked(); // pairs up partners
        Plane[] sight = GeometryUtility.CalculateFrustumPlanes(main);
        Portal first = null, second = null; // only the two nearest in view are drawn live, to save speed
        float firstFar = float.MaxValue, secondFar = float.MaxValue;

        foreach (Portal[] pair in pairs.Values)
            for (int i = 0; i < 2; i++)
            {
                Portal p = pair[i];
                if (!Exists(p)) continue;
                bool linked = Exists(pair[1 - i]);

                // pop open with a little bounce
                float t = Mathf.Clamp01((Time.time - p.born) / 0.35f) - 1f;
                p.visual.transform.localScale = Vector3.one * Mathf.Max(0f, 1f + 2.7f * t * t * t + 1.7f * t * t);

                MeshRenderer face = p.face.GetComponent<MeshRenderer>();
                face.enabled = true;
                face.sharedMaterial = linked && !liveOff ? p.open : p.closed;
                if (Time.time >= p.ringAt) { p.ringAt = Time.time + 1f / 20f; SpinRing(p); }
                p.view.enabled = false;
                if (!linked || liveOff) { Turn(p); continue; }

                Transform at = p.root.transform;
                Vector3 local = at.InverseTransformPoint(main.transform.position);
                float far = Vector3.Distance(main.transform.position, at.position);
                if (far > 30f || local.z < 0f || !GeometryUtility.TestPlanesAABB(sight, face.bounds)) continue;
                if (far < firstFar) { second = first; secondFar = firstFar; first = p; firstFar = far; }
                else if (far < secondFar) { second = p; secondFar = far; }
            }

        // only one picture is redrawn, and only every other frame. Between redraws the
        // last picture stays stuck to the portal
        if (++frames % 2 != 0 || first == null) return;
        Portal draw = second != null && (++takeTurns % 3 == 0) ? second : first;
        draw.view.enabled = true;
        Aim(main, draw);
        ScreenPicture(draw, main);
    }

    // Puts the portal camera where you would be if you were looking out of the other side
    void Aim(Camera main, Portal p)
    {
        Transform here = p.root.transform, there = p.partner.root.transform;
        Camera view = p.view;
        view.transform.position = there.TransformPoint(Flip * here.InverseTransformPoint(main.transform.position));
        view.transform.rotation = there.rotation * Flip * Quaternion.Inverse(here.rotation) * main.transform.rotation;
        view.fieldOfView = main.fieldOfView;
        view.aspect = main.aspect;
        view.nearClipPlane = main.nearClipPlane;
        view.projectionMatrix = main.projectionMatrix;

        // cut away everything behind the far portal, such as the wall it is on
        Matrix4x4 toView = view.worldToCameraMatrix;
        Vector3 n = toView.MultiplyVector(there.forward).normalized;
        Vector3 q = toView.MultiplyPoint(there.position + there.forward * 0.02f);
        float d = -Vector3.Dot(q, n);
        if (Mathf.Abs(d) > 0.03f) view.projectionMatrix = view.CalculateObliqueMatrix(new Vector4(n.x, n.y, n.z, d));
    }

    // Each point of the oval shows the pixel of the picture that is behind it on screen
    static void ScreenPicture(Portal p, Camera main)
    {
        Matrix4x4 m = main.projectionMatrix * main.worldToCameraMatrix * p.face.transform.localToWorldMatrix;
        Vector3[] points = p.faceMesh.vertices;
        Vector2[] uv = new Vector2[points.Length];
        for (int i = 0; i < points.Length; i++)
        {
            Vector4 c = m * new Vector4(points[i].x, points[i].y, points[i].z, 1f);
            float w = Mathf.Max(c.w, 0.01f);
            uv[i] = new Vector2(c.x / w * 0.5f + 0.5f, c.y / w * 0.5f + 0.5f);
        }
        p.faceMesh.uv = uv;
    }

    // With no partner yet, the portal is a turning whirlpool of its colour
    static void Turn(Portal p)
    {
        Vector3[] points = p.faceMesh.vertices;
        Vector2[] uv = new Vector2[points.Length];
        float c = Mathf.Cos(Time.time * 2f), s = Mathf.Sin(Time.time * 2f);
        for (int i = 0; i < points.Length; i++)
        {
            float x = points[i].x / HalfWide * 0.5f, y = points[i].y / HalfTall * 0.5f;
            uv[i] = new Vector2(0.5f + x * c - y * s, 0.5f + x * s + y * c);
        }
        p.faceMesh.uv = uv;
    }

    void BeforeCamera(ScriptableRenderContext context, Camera cam)
    {
        try
        {
            Camera main = Camera.main;
            bool mine = cam == main;
            foreach (Portal[] pair in pairs.Values)
                for (int i = 0; i < 2; i++)
                {
                    Portal p = pair[i];
                    if (!Exists(p)) continue;
                    p.face.GetComponent<MeshRenderer>().enabled = mine;
                    if (main == null || p.partner == null || !Exists(p.partner)) continue;
                    if (cam != p.view) continue;
                    Aim(main, p);
                    ScreenPicture(p, main);
                }
        }
        catch (Exception e) { Report("drawing error: " + e.Message); }
    }

    // ---------------------------------------------------------------- the outline

    List<Vector3> points = new List<Vector3>();
    List<Color> colors = new List<Color>();
    List<int> corners = new List<int>();
    const int RingSlices = 24;

    // A smooth glowing rim with a few soft wisps turning around it
    void SpinRing(Portal p)
    {
        points.Clear();
        colors.Clear();
        corners.Clear();
        float turn = p.colour == 0 ? 1f : -1f;
        Color main = Tint[p.colour];
        Color light = Color.Lerp(main, Color.white, 0.5f);
        Color clear = new Color(main.r, main.g, main.b, 0f);

        Band(0.84f, 0.98f, clear, main, 0f);
        Band(0.98f, 1.04f, light, main, 0.001f);
        Band(1.04f, 1.12f, new Color(main.r, main.g, main.b, 0.5f), clear, 0f);

        for (int wisp = 0; wisp < 4; wisp++)
        {
            float from = wisp * Mathf.PI * 0.5f + Time.time * 1.8f * turn;
            int start = points.Count;
            for (int s = 0; s <= 8; s++)
            {
                float along = s / 8f;
                float a = from - along * 1.1f * turn;
                points.Add(Oval(a, 1.02f + along * 0.02f, 0.002f));
                points.Add(Oval(a, 1.02f + along * 0.02f + 0.09f * (1f - along), 0.002f));
                Color c = light;
                c.a = 1f - along;
                colors.Add(c);
                colors.Add(c);
            }
            Strip(start, 8);
        }

        p.ringMesh.Clear();
        p.ringMesh.SetVertices(points);
        p.ringMesh.SetColors(colors);
        p.ringMesh.SetTriangles(corners, 0);
        p.ringMesh.RecalculateBounds();
    }

    static Vector3 Oval(float angle, float far, float z)
    {
        return new Vector3(Mathf.Cos(angle) * far * HalfWide, Mathf.Sin(angle) * far * HalfTall, z);
    }

    void Band(float inner, float outer, Color inside, Color outside, float z)
    {
        int start = points.Count;
        for (int s = 0; s <= RingSlices; s++)
        {
            float a = s * Mathf.PI * 2f / RingSlices;
            points.Add(Oval(a, inner, z));
            points.Add(Oval(a, outer, z));
            colors.Add(inside);
            colors.Add(outside);
        }
        Strip(start, RingSlices);
    }

    void Strip(int start, int steps)
    {
        for (int s = 0; s < steps; s++)
        {
            int i = start + s * 2;
            Both(corners, i, i + 1, i + 3);
            Both(corners, i, i + 3, i + 2);
        }
    }

    // ---------------------------------------------------------------- going through
    // The wall stays solid. Just before you reach it you are moved out in front of the
    // other portal, so there is nothing to get stuck in

    float nextTravel;
    Dictionary<int, float> thingWait = new Dictionary<int, float>();

    void FixedUpdate()
    {
        try
        {
            List<Portal> linked = Linked();
            if (linked.Count == 0) return;
            TravelPlayer(linked);
            Objects(linked);
        }
        catch (Exception e) { Report("travel error: " + e.Message); }
    }

    static bool InOval(Vector3 local, float room)
    {
        float x = local.x / HalfWide, y = local.y / HalfTall;
        return x * x + y * y <= room;
    }

    static Vector3 Flat(Vector3 v) { return new Vector3(v.x, 0f, v.z).normalized; }

    static Quaternion Twist(Portal p)
    {
        return p.partner.root.transform.rotation * Flip * Quaternion.Inverse(p.root.transform.rotation);
    }

    // How far in front of a portal there is room to stand
    static float Room(Transform portal, float wanted, Component player)
    {
        RaycastHit hit;
        if (player != null && Solid(portal.position + portal.forward * 0.1f, portal.forward, wanted + 0.4f, player, out hit)
            && hit.rigidbody == null)
            return Mathf.Clamp(hit.distance - 0.3f, 0.45f, wanted);
        return wanted;
    }

    void TravelPlayer(List<Portal> linked)
    {
        if (Time.time < nextTravel) return;
        Component player = LocalPlayer();
        Camera cam = Camera.main;
        if (player == null || cam == null) return;
        Rigidbody[] parts = player.GetComponentsInChildren<Rigidbody>();

        Vector3 middle = Vector3.zero, speed = Vector3.zero;
        foreach (Rigidbody part in parts) { middle += part.position; speed += part.velocity; }
        if (parts.Length == 0) middle = cam.transform.position + Vector3.down * 0.6f;
        else { middle /= parts.Length; speed /= parts.Length; }

        foreach (Portal p in linked)
        {
            Transform at = p.root.transform;
            Vector3 body = at.InverseTransformPoint(middle), eye = at.InverseTransformPoint(cam.transform.position);
            float inward = -Vector3.Dot(speed, at.forward);
            bool go;
            if (at.forward.y > 0.7f) // floor: step or fall onto it
                go = InOval(body, 0.8f) && body.z > -0.3f && body.z < 1.25f && inward > -0.5f;
            else
                go = InOval(body, 1.1f) && body.z > -0.2f
                    && (body.z < 0.45f || (body.z < 0.7f && inward > 0.3f) || (InOval(eye, 1f) && eye.z > 0f && eye.z < 0.4f));
            if (!go) continue;
            Send(player, parts, middle, cam, p);
            nextTravel = Time.time + 0.6f;
            return;
        }
    }

    void Send(Component player, Rigidbody[] own, Vector3 middle, Camera cam, Portal p)
    {
        Transform here = p.root.transform, there = p.partner.root.transform;
        Quaternion twist = Twist(p);
        Vector3 outward = there.forward;
        bool wallIn = Mathf.Abs(here.forward.y) < 0.7f, wallOut = Mathf.Abs(outward.y) < 0.7f;

        // which way you face when you come out
        Vector3 before = Flat(cam.transform.forward), after = before;
        if (wallOut) after = wallIn ? Flat(twist * before) : Flat(outward);
        float yaw = Vector3.SignedAngle(before, after, Vector3.up);
        Quaternion turn = Quaternion.Euler(0f, yaw, 0f);

        // anything tied to you, such as what is in your hand, comes too
        List<Rigidbody> parts = new List<Rigidbody>(own);
        foreach (Joint joint in UnityEngine.Object.FindObjectsOfType<Joint>())
        {
            Rigidbody a = joint.GetComponent<Rigidbody>(), b = joint.connectedBody;
            if (a == null || b == null) continue;
            if (parts.Contains(a) && !parts.Contains(b)) parts.Add(b);
            else if (parts.Contains(b) && !parts.Contains(a)) parts.Add(a);
        }

        Vector3 landing = there.position + outward * (wallOut ? Room(there, 0.8f, player) : outward.y > 0f ? 1.25f : 1.35f);

        // make sure no part of you starts inside the floor or the wall
        Vector3[] offsets = new Vector3[parts.Count];
        float lowest = 0f, deepest = 0f;
        for (int i = 0; i < parts.Count; i++)
        {
            offsets[i] = turn * (parts[i].position - middle);
            lowest = Mathf.Min(lowest, offsets[i].y);
            deepest = Mathf.Min(deepest, Vector3.Dot(offsets[i], outward));
        }
        if (wallOut)
        {
            float depth = Vector3.Dot(landing - there.position, outward);
            if (depth + deepest < 0.2f) landing += outward * (0.2f - depth - deepest);
            RaycastHit floor;
            if (Solid(landing, Vector3.down, 3f, player, out floor) && landing.y + lowest < floor.point.y + 0.15f)
                landing.y = floor.point.y + 0.15f - lowest;
        }

        Vector3 leave = twist * Average(own);
        float along = Vector3.Dot(leave, outward), least = wallOut ? 1.5f : outward.y > 0f ? 5f : 1f;
        if (along < least) leave += outward * (least - along);
        if (!wallOut && outward.y > 0f) leave += after * 2f; // so you do not drop straight back in
        leave = Vector3.ClampMagnitude(leave, 15f);

        Vector3 eyes = landing + turn * (cam.transform.position - middle);
        Quaternion look = turn * cam.transform.rotation;
        Vector3[] places = new Vector3[parts.Count];
        Quaternion[] turns = new Quaternion[parts.Count];
        for (int i = 0; i < parts.Count; i++)
        {
            places[i] = landing + offsets[i];
            turns[i] = turn * parts[i].rotation;
        }
        for (int i = 0; i < parts.Count; i++)
        {
            parts[i].transform.SetPositionAndRotation(places[i], turns[i]);
            parts[i].position = places[i];
            parts[i].rotation = turns[i];
            if (!parts[i].isKinematic) parts[i].velocity = leave;
        }
        if (parts.Count == 0) player.transform.position += landing - middle;
        cam.transform.SetPositionAndRotation(eyes, look);
        Physics.SyncTransforms();
        TurnView(player, yaw);

        Play(TravelSound(), eyes, 0.25f, 0.2f);
        Report("went through with " + parts.Count + " body parts to " + landing);
    }

    static Vector3 Average(Rigidbody[] parts)
    {
        Vector3 sum = Vector3.zero;
        foreach (Rigidbody part in parts) sum += part.velocity;
        return parts.Length == 0 ? sum : sum / parts.Length;
    }

    // The game keeps its own record of where you are looking
    void TurnView(Component player, float yaw)
    {
        object data = Field(player, "data");
        if (data == null) return;
        FieldInfo look = data.GetType().GetField("playerLookValues", All);
        if (look != null && look.FieldType == typeof(Vector2))
        {
            Vector2 value = (Vector2)look.GetValue(data);
            value.x += yaw;
            look.SetValue(data, value);
            return;
        }
        string names = "";
        foreach (FieldInfo f in data.GetType().GetFields(All)) names += f.FieldType.Name + " " + f.Name + "; ";
        Report("could not turn your view. PlayerData has: " + names);
    }

    // Loose things and clones. Each computer moves only the things it is in charge of
    void Objects(List<Portal> linked)
    {
        foreach (Portal p in linked)
        {
            Transform at = p.root.transform;
            foreach (Collider found in Physics.OverlapBox(at.position + at.forward * 0.3f,
                new Vector3(HalfWide, HalfTall, 0.4f), at.rotation, ~0, QueryTriggerInteraction.Ignore))
            {
                Rigidbody thing = found.attachedRigidbody;
                if (thing == null || thing.isKinematic || !Loose(thing)) continue;
                float wait;
                if (thingWait.TryGetValue(thing.GetInstanceID(), out wait) && Time.time < wait) continue;
                Vector3 local = at.InverseTransformPoint(thing.worldCenterOfMass);
                if (!InOval(local, 1.2f) || local.z < -0.2f || local.z > 0.5f) continue;
                if (at.forward.y <= 0.7f && Vector3.Dot(thing.velocity, at.forward) > -0.2f) continue; // not heading in
                thingWait[thing.GetInstanceID()] = Time.time + 0.6f;
                MoveThing(thing, p);
            }
        }
    }

    // Not part of a player or monster, not being held, and ours to move
    bool Loose(Rigidbody thing)
    {
        if (playerType != null && thing.GetComponentInParent(playerType) != null) return false;
        foreach (Joint joint in thing.GetComponents<Joint>())
            if (joint.connectedBody != null && playerType != null && joint.connectedBody.GetComponentInParent(playerType) != null)
                return false;
        if (photonViewType == null) return true;
        Component view = thing.GetComponentInParent(photonViewType);
        if (view == null) return true;
        PropertyInfo mine = photonViewType.GetProperty("IsMine");
        return mine == null || (bool)mine.GetValue(view, null);
    }

    void MoveThing(Rigidbody thing, Portal p)
    {
        Transform there = p.partner.root.transform;
        Quaternion twist = Twist(p), turn = twist;
        bool clone = thing.name == "PlayerCloneRoot";
        if (clone) turn = Quaternion.Euler(0f, twist.eulerAngles.y, 0f); // stays standing

        bool floor = there.forward.y > 0.7f;
        Vector3 centre = thing.worldCenterOfMass;
        Vector3 landing = there.position + there.forward * (floor ? (clone ? 1f : 0.5f) : 0.6f);
        if (clone && Mathf.Abs(there.forward.y) <= 0.7f) landing.y = there.position.y - HalfTall + 0.7f;

        Vector3 speed = twist * thing.velocity;
        float along = Vector3.Dot(speed, there.forward), least = floor ? 4f : 1.5f;
        if (along < least) speed += there.forward * (least - along);

        Vector3 place = landing - turn * (centre - thing.position);
        Quaternion facing = turn * thing.rotation;
        thing.transform.SetPositionAndRotation(place, facing);
        thing.position = place;
        thing.rotation = facing;
        thing.velocity = speed;
        thing.angularVelocity = twist * thing.angularVelocity;
        Play(TravelSound(), landing, 0.25f, 1f);
        Report("sent " + thing.name + " through");
    }

    // ---------------------------------------------------------------- sharing portals with friends

    const byte Message = 177;
    const float Mark = 8271f;
    Type photon, photonViewType;
    MethodInfo raise;
    object sending;
    bool listening;
    float nextShare;

    static Type AnyType(string name)
    {
        foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
        {
            Type t = a.GetType(name);
            if (t != null) return t;
        }
        return null;
    }

    static object Member(object target, string name)
    {
        PropertyInfo p = target.GetType().GetProperty(name);
        if (p != null) return p.GetValue(target, null);
        FieldInfo f = target.GetType().GetField(name);
        return f == null ? null : f.GetValue(target);
    }

    // Uses the game's own multiplayer connection, only to say where portals are
    void Listen()
    {
        if (listening) return;
        photon = AnyType("Photon.Pun.PhotonNetwork");
        if (photon == null) return;
        photonViewType = AnyType("Photon.Pun.PhotonView");
        PropertyInfo clientProperty = photon.GetProperty("NetworkingClient", All);
        object client = clientProperty != null ? clientProperty.GetValue(null, null)
            : photon.GetField("NetworkingClient", All) == null ? null : photon.GetField("NetworkingClient", All).GetValue(null);
        if (client == null) return;
        EventInfo received = client.GetType().GetEvent("EventReceived");
        foreach (MethodInfo m in photon.GetMethods(All))
            if (m.Name == "RaiseEvent" && m.GetParameters().Length == 4) raise = m;
        listening = true;
        if (received == null || raise == null) { raise = null; Report("could not share portals with friends"); return; }

        Type options = raise.GetParameters()[3].ParameterType;
        FieldInfo reliable = options.GetField("SendReliable");
        sending = reliable != null ? reliable.GetValue(null) : options.GetProperty("SendReliable").GetValue(null, null);
        received.AddEventHandler(client, Delegate.CreateDelegate(received.EventHandlerType, this,
            GetType().GetMethod("Heard", All)));
        Report("portals are shared with friends who have this mod");
    }

    void Tell(int which)
    {
        if (raise == null || !(bool)photon.GetProperty("InRoom").GetValue(null, null)) return;
        Portal p = Pair(0)[which];
        float[] words = new float[10];
        words[0] = Mark;
        words[1] = which;
        if (Exists(p))
        {
            Vector3 at = p.root.transform.position;
            Quaternion q = p.root.transform.rotation;
            words[2] = 1f;
            words[3] = at.x; words[4] = at.y; words[5] = at.z;
            words[6] = q.x; words[7] = q.y; words[8] = q.z; words[9] = q.w;
        }
        raise.Invoke(null, new object[] { Message, words, null, sending });
    }

    // Called by the game when another computer sends something
    void Heard(object message)
    {
        try
        {
            object code = Member(message, "Code");
            if (!(code is byte) || (byte)code != Message) return;
            float[] words = Member(message, "CustomData") as float[];
            if (words == null || words.Length != 10 || words[0] != Mark) return;
            int who = (int)Member(message, "Sender"), which = words[1] > 0.5f ? 1 : 0;
            if (who <= 0) return;
            if (words[2] < 0.5f) { Close(who, which); return; }

            Vector3 at = new Vector3(words[3], words[4], words[5]);
            Portal p = Pair(who)[which];
            if (Exists(p) && Vector3.Distance(p.root.transform.position, at) < 0.01f) { p.heard = Time.time; return; }
            Camera main = Camera.main;
            if (main != null) Open(who, which, at, new Quaternion(words[6], words[7], words[8], words[9]), main);
        }
        catch (Exception e) { Report("sharing error: " + e.Message); }
    }

    void Share()
    {
        Listen();
        if (Time.unscaledTime < nextShare) return;
        nextShare = Time.unscaledTime + 3f;
        for (int i = 0; i < 2; i++)
            if (Alive(i)) Tell(i);
        // forget the portals of anyone who has gone quiet
        List<int> owners = new List<int>(pairs.Keys);
        foreach (int owner in owners)
            for (int i = 0; i < 2; i++)
                if (owner != 0 && pairs[owner][i] != null && Time.time - pairs[owner][i].heard > 12f) Close(owner, i);
    }

    // ---------------------------------------------------------------- the item

    bool HoldingGun()
    {
        if (gunItem == null) return false;
        Component player = LocalPlayer();
        if (player == null) return false;
        object data = Field(player, "data");
        FieldInfo current = data == null ? null : data.GetType().GetField("currentItem", All);
        if (current == null) { Broken("held item not found"); return false; }
        object thing = current.GetValue(data);
        if (thing == null || thing.Equals(null)) return false;
        Type itemType = gunItem.GetType();
        if (thing.GetType() == itemType) return thing.Equals(gunItem);
        foreach (FieldInfo f in thing.GetType().GetFields(All))
            if (f.FieldType == itemType) return gunItem.Equals(f.GetValue(thing));
        Broken("held item has no Item field: " + thing.GetType().Name);
        return false;
    }

    void Broken(string why)
    {
        backup = true;
        Report(why + " (press Y to use the portal gun)");
    }

    void AddGun()
    {
        Type itemType = game.GetType("Item");
        Type databaseType = game.GetType("ItemDatabase");
        if (itemType == null || databaseType == null) { done = backup = true; Report("item classes not found"); return; }
        object database = Database(databaseType);
        if (database == null) return; // not loaded yet

        UnityEngine.Object template = null;
        foreach (UnityEngine.Object item in Resources.FindObjectsOfTypeAll(itemType))
        {
            if (item.name == "PortalGun" || !(bool)Get(item, "purchasable")) continue;
            if (template == null || item.name.ToLowerInvariant().Contains("flashlight")) template = item;
        }
        if (template == null) return;

        UnityEngine.Object gun = UnityEngine.Object.Instantiate(template);
        gun.name = "PortalGun";
        gun.hideFlags = HideFlags.DontUnloadUnusedAsset;
        // Must be the same for every player
        Put(gun, "persistentID", "6b1e9d42-7c3a-4f58-a1d0-93e5b8c4f217");
        Put(gun, "displayName", "Portal Gun");
        Put(gun, "price", 300);
        FieldInfo category = itemType.GetField("Category", All);
        category.SetValue(gun, Enum.Parse(category.FieldType, "Gadgets"));
        Put(gun, "itemObject", BuildModel((GameObject)Get(gun, "itemObject")));
        Put(gun, "icon", DrawIcon());

        MethodInfo add = null;
        for (Type t = databaseType; t != null && add == null; t = t.BaseType)
            foreach (MethodInfo m in t.GetMethods(All | BindingFlags.DeclaredOnly))
                if (m.Name == "AddRuntimeEntry" && m.GetParameters().Length == 1) add = m;
        if (add == null) { done = backup = true; Report("AddRuntimeEntry not found"); return; }
        add.Invoke(database, new object[] { gun });
        done = true;
        gunItem = gun;
        Report("added Portal Gun under Gadgets, id " + Get(gun, "id"));
    }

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

    static object Field(object target, string name)
    {
        for (Type t = target.GetType(); t != null; t = t.BaseType)
        {
            FieldInfo f = t.GetField(name, All | BindingFlags.DeclaredOnly);
            if (f != null) return f.GetValue(target);
        }
        return null;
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

    // ---------------------------------------------------------------- materials and textures

    Shader textured, glowing;
    Material glowMaterial;

    static Shader FirstShader(string[] names)
    {
        foreach (string name in names)
        {
            Shader s = Shader.Find(name);
            if (s != null) return s;
        }
        return null;
    }

    Material TexturedMaterial(Texture picture)
    {
        if (textured == null)
        {
            textured = FirstShader(new string[] { "Universal Render Pipeline/Unlit", "Unlit/Texture", "Sprites/Default", "UI/Default" });
            Report("textures drawn with " + (textured == null ? "nothing" : textured.name));
        }
        Material m = new Material(textured);
        m.hideFlags = HideFlags.DontUnloadUnusedAsset;
        m.mainTexture = picture;
        m.SetTexture("_BaseMap", picture);
        m.SetInt("unity_GUIZTestMode", 4); // hidden behind walls like anything else
        return m;
    }

    Material GlowMaterial()
    {
        if (glowMaterial != null) return glowMaterial;
        if (glowing == null) glowing = FirstShader(new string[] { "Sprites/Default", "UI/Default" });
        if (glowing == null) glowing = textured;
        glowMaterial = new Material(glowing);
        glowMaterial.hideFlags = HideFlags.DontUnloadUnusedAsset;
        glowMaterial.SetInt("unity_GUIZTestMode", 4);
        return glowMaterial;
    }

    static Texture2D Picture(int wide, int tall)
    {
        Texture2D t = new Texture2D(wide, tall, TextureFormat.RGBA32, false);
        t.hideFlags = HideFlags.DontUnloadUnusedAsset;
        t.wrapMode = TextureWrapMode.Clamp;
        return t;
    }

    static Texture2D SwirlPicture(Color color)
    {
        Texture2D t = Picture(128, 128);
        for (int x = 0; x < 128; x++)
            for (int y = 0; y < 128; y++)
            {
                float dx = (x - 63.5f) / 64f, dy = (y - 63.5f) / 64f;
                float far = Mathf.Sqrt(dx * dx + dy * dy);
                float arm = Mathf.Sin(Mathf.Atan2(dy, dx) * 4f + far * 14f) * 0.5f + 0.5f;
                float noise = Mathf.PerlinNoise(x * 0.07f, y * 0.07f);
                Color c = Color.Lerp(color * 0.15f, color, arm * far + noise * 0.25f);
                c = Color.Lerp(c, Color.white, Mathf.Clamp01((far - 0.75f) * 2f) * 0.6f);
                c.a = 1f;
                t.SetPixel(x, y, c);
            }
        t.Apply();
        return t;
    }

    // Tiny blocky textures: four shades of the same pattern, dark to bright. Each side of
    // the model uses the shade that matches how much light would reach it
    static Texture2D Skin(int kind)
    {
        Texture2D t = Picture(16, 64);
        t.filterMode = FilterMode.Point;
        float[] light = { 0.42f, 0.62f, 0.82f, 1f };
        Color[] paint = { new Color(0.86f, 0.84f, 0.76f), new Color(0.12f, 0.13f, 0.17f),
            new Color(0.45f, 0.48f, 0.55f), Color.white };
        System.Random random = new System.Random(kind * 97 + 5);
        for (int x = 0; x < 16; x++)
            for (int y = 0; y < 16; y++)
            {
                Color c = paint[kind] * (0.88f + (float)random.NextDouble() * 0.24f);
                if (kind == 0 && (x % 8 == 0 || y == 7)) c *= 0.6f;
                if (kind == 3 && (x + y) % 6 < 2) c *= 0.65f;
                for (int band = 0; band < 4; band++)
                {
                    Color lit = c * (kind == 3 ? 0.75f + light[band] * 0.25f : light[band]);
                    lit.a = 1f;
                    t.SetPixel(x, band * 16 + y, lit);
                }
            }
        t.Apply();
        return t;
    }

    // ---------------------------------------------------------------- the model

    Material ivory, carbon, metal, energy, blueLamp, orangeLamp;

    void TintGun(Color color)
    {
        if (energy == null) return;
        energy.color = color;
        energy.SetColor("_BaseColor", color);
    }

    GameObject BuildModel(GameObject original)
    {
        GameObject holder = new GameObject("PortalGunPrefab");
        holder.SetActive(false);
        UnityEngine.Object.DontDestroyOnLoad(holder);
        holder.hideFlags = HideFlags.HideAndDontSave;
        GameObject model = UnityEngine.Object.Instantiate(original, holder.transform);
        model.name = "PortalGun";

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

        ivory = TexturedMaterial(Skin(0));
        carbon = TexturedMaterial(Skin(1));
        metal = TexturedMaterial(Skin(2));
        Texture2D glow = Skin(3);
        energy = TexturedMaterial(glow);
        blueLamp = TexturedMaterial(glow);
        orangeLamp = TexturedMaterial(glow);
        TintGun(Tint[0]);
        blueLamp.color = Tint[0];
        blueLamp.SetColor("_BaseColor", Tint[0]);
        orangeLamp.color = Tint[1];
        orangeLamp.SetColor("_BaseColor", Tint[1]);

        GameObject body = new GameObject("RiftBody"); // moves back when fired
        body.layer = layer;
        body.transform.SetParent(model.transform, false);
        Shape(body.transform);
        return model;
    }

    // A chunky ivory launcher with a forked front holding a glowing core. Points along +Z
    void Shape(Transform r)
    {
        // main shell
        Block(r, new Vector3(0f, 0f, -0.035f), new Vector3(0.105f, 0.085f, 0.17f), ivory);
        Tube(r, new Vector3(0f, 0.038f, -0.13f), new Vector3(0f, 0.038f, 0.055f), 0.04f, ivory);
        Block(r, new Vector3(0f, -0.048f, -0.02f), new Vector3(0.075f, 0.022f, 0.15f), carbon);
        // rear cap and vents
        Tube(r, new Vector3(0f, 0f, -0.155f), new Vector3(0f, 0f, -0.115f), 0.052f, carbon);
        Tube(r, new Vector3(0f, 0f, -0.17f), new Vector3(0f, 0f, -0.155f), 0.03f, energy);
        // energy tanks on both sides
        for (int side = -1; side <= 1; side += 2)
        {
            float x = side * 0.065f;
            Tube(r, new Vector3(x, -0.005f, -0.085f), new Vector3(x, -0.005f, 0.025f), 0.022f, energy);
            Tube(r, new Vector3(x, -0.005f, -0.105f), new Vector3(x, -0.005f, -0.082f), 0.027f, metal);
            Tube(r, new Vector3(x, -0.005f, 0.022f), new Vector3(x, -0.005f, 0.045f), 0.027f, metal);
        }
        // front collar
        Tube(r, new Vector3(0f, 0f, 0.05f), new Vector3(0f, 0f, 0.085f), 0.066f, metal);
        Tube(r, new Vector3(0f, 0f, 0.085f), new Vector3(0f, 0f, 0.1f), 0.048f, carbon);
        // the floating core and its rings
        Ball(r, new Vector3(0f, 0f, 0.165f), 0.052f, energy);
        Tube(r, new Vector3(0f, 0f, 0.098f), new Vector3(0f, 0f, 0.125f), 0.012f, energy);
        Tube(r, new Vector3(0f, 0f, 0.118f), new Vector3(0f, 0f, 0.124f), 0.034f, metal);
        // three curved claws around the core
        for (int claw = 0; claw < 3; claw++)
        {
            Quaternion spin = Quaternion.Euler(0f, 0f, claw * 120f);
            Vector3 a = spin * new Vector3(0f, 0.055f, 0.075f);
            Vector3 b = spin * new Vector3(0f, 0.078f, 0.15f);
            Vector3 c = spin * new Vector3(0f, 0.038f, 0.225f);
            Tube(r, a, b, 0.012f, ivory);
            Ball(r, b, 0.026f, metal);
            Tube(r, b, c, 0.009f, carbon);
            Ball(r, c, 0.018f, energy);
        }
        // one lamp for each colour
        Ball(r, new Vector3(-0.022f, 0.079f, 0.025f), 0.018f, blueLamp);
        Ball(r, new Vector3(0.022f, 0.079f, 0.025f), 0.018f, orangeLamp);
        // grip, trigger and guard
        Tube(r, new Vector3(0f, -0.045f, -0.06f), new Vector3(0f, -0.155f, -0.105f), 0.025f, carbon);
        Tube(r, new Vector3(0f, -0.155f, -0.105f), new Vector3(0f, -0.172f, -0.112f), 0.03f, metal);
        Block(r, new Vector3(0f, -0.07f, -0.022f), new Vector3(0.012f, 0.03f, 0.012f), energy);
    }

    static Vector2 SkinSpot(Vector3 normal, float u, float t)
    {
        float lit = Vector3.Dot(normal, new Vector3(-0.35f, 0.85f, -0.4f).normalized);
        int band = lit > 0.6f ? 3 : lit > 0.1f ? 2 : lit > -0.4f ? 1 : 0;
        return new Vector2(u, (band + 0.04f + 0.92f * t) / 4f);
    }

    // A four cornered flat face, given in order around its edge
    static void Face(List<Vector3> p, List<Vector2> uv, List<int> tri, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal)
    {
        int at = p.Count;
        p.Add(a); p.Add(b); p.Add(c); p.Add(d);
        uv.Add(SkinSpot(normal, 0f, 0f)); uv.Add(SkinSpot(normal, 1f, 0f));
        uv.Add(SkinSpot(normal, 1f, 1f)); uv.Add(SkinSpot(normal, 0f, 1f));
        Both(tri, at, at + 1, at + 2);
        Both(tri, at, at + 2, at + 3);
    }

    void Block(Transform root, Vector3 position, Vector3 size, Material material)
    {
        List<Vector3> p = new List<Vector3>();
        List<Vector2> uv = new List<Vector2>();
        List<int> tri = new List<int>();
        Vector3 h = size / 2f;
        Vector3[] sides = { Vector3.up, Vector3.down, Vector3.left, Vector3.right, Vector3.forward, Vector3.back };
        foreach (Vector3 n in sides)
        {
            Vector3 one = n.x != 0f ? Vector3.forward : Vector3.right;
            Vector3 two = n.y != 0f ? Vector3.forward : Vector3.up;
            Vector3 mid = Vector3.Scale(n, h);
            Vector3 u = Vector3.Scale(one, h), v = Vector3.Scale(two, h);
            Face(p, uv, tri, mid - u - v, mid + u - v, mid + u + v, mid - u + v, n);
        }
        Finish(root, position, Quaternion.identity, p, uv, tri, material);
    }

    void Tube(Transform root, Vector3 from, Vector3 to, float radius, Material material)
    {
        List<Vector3> p = new List<Vector3>();
        List<Vector2> uv = new List<Vector2>();
        List<int> tri = new List<int>();
        const int Sides = 6;
        float half = Vector3.Distance(from, to) / 2f;
        Quaternion turn = Quaternion.FromToRotation(Vector3.forward, to - from);
        for (int s = 0; s < Sides; s++)
        {
            float a = s * Mathf.PI * 2f / Sides, b = (s + 1) * Mathf.PI * 2f / Sides;
            Vector3 one = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f), two = new Vector3(Mathf.Cos(b), Mathf.Sin(b), 0f);
            Vector3 back = Vector3.back * half, front = Vector3.forward * half;
            Face(p, uv, tri, one * radius + back, two * radius + back, two * radius + front, one * radius + front,
                turn * (one + two).normalized);
            Face(p, uv, tri, front, one * radius + front, two * radius + front, front, turn * Vector3.forward);
            Face(p, uv, tri, back, two * radius + back, one * radius + back, back, turn * Vector3.back);
        }
        Finish(root, (from + to) / 2f, turn, p, uv, tri, material);
    }

    void Finish(Transform root, Vector3 position, Quaternion turn, List<Vector3> p, List<Vector2> uv, List<int> tri, Material material)
    {
        Mesh mesh = new Mesh();
        mesh.hideFlags = HideFlags.DontUnloadUnusedAsset;
        mesh.SetVertices(p);
        mesh.SetUVs(0, uv);
        mesh.SetTriangles(tri, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        GameObject part = Show(root, mesh, 0f);
        part.layer = layer;
        part.transform.localPosition = position;
        part.transform.localRotation = turn;
        part.GetComponent<MeshRenderer>().sharedMaterial = material;
        part.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
    }

    // Eight flat sides instead of a smooth ball
    void Ball(Transform root, Vector3 position, float size, Material material)
    {
        List<Vector3> p = new List<Vector3>();
        List<Vector2> uv = new List<Vector2>();
        List<int> tri = new List<int>();
        float h = size * 0.6f;
        for (int corner = 0; corner < 8; corner++)
        {
            Vector3 x = (corner & 1) == 0 ? Vector3.right : Vector3.left;
            Vector3 y = (corner & 2) == 0 ? Vector3.up : Vector3.down;
            Vector3 z = (corner & 4) == 0 ? Vector3.forward : Vector3.back;
            Face(p, uv, tri, x * h, y * h, z * h, z * h, (x + y + z).normalized);
        }
        Finish(root, position, Quaternion.identity, p, uv, tri, material);
    }

    // ---- the gun jumping back when fired ----
    Transform kicked, lastBody;
    Vector3 kickedHome;
    float kickedAt;

    void Kick()
    {
        if (kicked != null) kicked.localPosition = kickedHome;
        kicked = null;
        Camera cam = Camera.main;
        if (cam == null) return;
        if (lastBody != null && lastBody.gameObject.activeInHierarchy
            && Vector3.Distance(lastBody.position, cam.transform.position) < 1.5f) kicked = lastBody;
        float nearest = 2.5f;
        if (kicked == null)
        foreach (UnityEngine.Object o in Resources.FindObjectsOfTypeAll(typeof(Transform)))
        {
            Transform t = o as Transform;
            if (t == null || t.name != "RiftBody" || !t.gameObject.activeInHierarchy || !t.gameObject.scene.IsValid()) continue;
            float far = Vector3.Distance(t.position, cam.transform.position);
            if (far < nearest) { nearest = far; kicked = t; }
        }
        if (kicked == null) return;
        lastBody = kicked;
        kickedHome = kicked.localPosition;
        kickedAt = Time.time;
    }

    void Recoil()
    {
        if (kicked == null) return;
        float age = (Time.time - kickedAt) / 0.25f;
        if (age >= 1f) { kicked.localPosition = kickedHome; kicked = null; return; }
        kicked.localPosition = kickedHome + Vector3.back * 0.05f * Mathf.Sin(age * Mathf.PI) * (1f - age * 0.5f);
    }

    // The shop picture: the gun seen from the side
    static Sprite DrawIcon()
    {
        Texture2D t = Picture(128, 128);
        for (int x = 0; x < 128; x++)
            for (int y = 0; y < 128; y++) t.SetPixel(x, y, Color.clear);
        int[] lines = {
            18,56,26,78, 26,78,70,82, 70,82,80,72, 80,72,80,52, 80,52,70,46, 70,46,26,46, 26,46,18,56,
            80,70,96,86, 96,86,114,72, 80,54,96,38, 96,38,114,52,
            96,62,101,68, 101,68,107,62, 107,62,101,56, 101,56,96,62,
            34,46,24,18, 24,18,38,16, 38,16,50,46, 50,32,62,34, 62,34,64,46, 32,62,68,62 };
        for (int i = 0; i < lines.Length; i += 4)
            for (int step = 0; step <= 200; step++)
            {
                int x = Mathf.RoundToInt(Mathf.Lerp(lines[i], lines[i + 2], step / 200f));
                int y = Mathf.RoundToInt(Mathf.Lerp(lines[i + 1], lines[i + 3], step / 200f));
                for (int dx = -2; dx <= 2; dx++)
                    for (int dy = -2; dy <= 2; dy++) t.SetPixel(x + dx, y + dy, Color.black);
            }
        t.Apply();
        return Sprite.Create(t, new Rect(0, 0, 128, 128), new Vector2(0.5f, 0.5f));
    }

    // ---------------------------------------------------------------- sounds, made from scratch

    const int Rate = 44100;
    Dictionary<string, AudioClip> sounds = new Dictionary<string, AudioClip>();

    void Play(AudioClip clip, Vector3 where, float volume, float spatial)
    {
        GameObject speakerObject = new GameObject("PortalSound");
        speakerObject.transform.position = where;
        AudioSource speaker = speakerObject.AddComponent<AudioSource>();
        speaker.clip = clip;
        speaker.volume = volume;
        speaker.spatialBlend = spatial;
        speaker.minDistance = 4f;
        speaker.Play();
        Destroy(speakerObject, clip.length + 0.1f);
    }

    delegate float Wave(float t, float noise);

    AudioClip Sound(string name, float seconds, Wave wave)
    {
        AudioClip clip;
        if (sounds.TryGetValue(name, out clip) && clip != null) return clip;
        float[] data = new float[(int)(Rate * seconds)];
        uint seed = 2468;
        for (int i = 0; i < data.Length; i++)
        {
            seed = unchecked(seed * 1103515245u + 12345u);
            float noise = ((seed >> 16) & 0x7fff) / 16383.5f - 1f;
            data[i] = Mathf.Clamp(wave((float)i / Rate, noise), -1f, 1f) * Mathf.Clamp01((data.Length - i) / 1500f);
        }
        clip = AudioClip.Create(name, data.Length, 1, Rate, false);
        clip.hideFlags = HideFlags.DontUnloadUnusedAsset;
        clip.SetData(data, 0);
        sounds[name] = clip;
        return clip;
    }

    // A zap and a falling "thwoom". Blue is higher than orange
    AudioClip ShotSound(int which)
    {
        float pitch = which == 0 ? 190f : 140f;
        float phase = 0f, low = 0f;
        return Sound("shot" + which, 0.6f, delegate(float t, float noise)
        {
            float f = pitch * (1f + 5f * Mathf.Exp(-t / 0.06f));
            phase += 2f * Mathf.PI * f / Rate;
            low += 0.2f * (noise - low);
            float body = Mathf.Sin(phase + 1.5f * Mathf.Sin(phase * 0.5f)) * Mathf.Exp(-t / 0.18f) * 0.6f;
            float zap = low * Mathf.Exp(-t / 0.025f) * 0.9f;
            float shimmer = Mathf.Sin(2f * Mathf.PI * pitch * 6f * t) * Mathf.Sin(2f * Mathf.PI * 31f * t) * Mathf.Exp(-t / 0.2f) * 0.16f;
            return body + zap + shimmer;
        });
    }

    AudioClip OpenSound(int which)
    {
        float pitch = which == 0 ? 330f : 247f;
        float low = 0f;
        return Sound("open" + which, 0.8f, delegate(float t, float noise)
        {
            low += 0.08f * (noise - low);
            float shape = Mathf.Clamp01(t / 0.15f) * Mathf.Exp(-t / 0.3f);
            float hum = Mathf.Sin(2f * Mathf.PI * pitch * t * (1f + t * 0.25f)) + 0.6f * Mathf.Sin(2f * Mathf.PI * pitch * 1.5f * t);
            return (hum * 0.25f + low * 1.2f) * shape;
        });
    }

    AudioClip TravelSound()
    {
        float low = 0f, phase = 0f;
        return Sound("travel", 0.7f, delegate(float t, float noise)
        {
            float swell = Mathf.Sin(Mathf.Clamp01(t / 0.7f) * Mathf.PI);
            low += (0.02f + 0.25f * swell) * (noise - low);
            phase += 2f * Mathf.PI * (90f + 260f * swell) / Rate;
            return (low * 1.1f + Mathf.Sin(phase) * 0.25f) * swell;
        });
    }

    AudioClip FailSound()
    {
        return Sound("fail", 0.25f, delegate(float t, float noise)
        {
            float on = t < 0.09f || t > 0.13f ? 1f : 0f;
            return Mathf.Sign(Mathf.Sin(2f * Mathf.PI * 110f * t)) * 0.2f * on;
        });
    }

    void Report(string text)
    {
        if (text == lastReport) return;
        lastReport = text;
        string log = Path.Combine(Path.Combine(Path.GetDirectoryName(Application.dataPath), "CWMods"), "log.txt");
        File.AppendAllText(log, "[PortalGun] " + text + Environment.NewLine);
    }
}
