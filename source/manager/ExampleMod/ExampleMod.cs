using UnityEngine;

public static class ModEntry
{
    public static void Load()
    {
        GameObject go = new GameObject("ExampleMod");
        Object.DontDestroyOnLoad(go);
        go.hideFlags = HideFlags.HideAndDontSave;
        go.AddComponent<ExampleBehaviour>();
        Debug.Log("[ExampleMod] loaded");
    }
}

public class ExampleBehaviour : MonoBehaviour
{
    void Update()
    {
        // Put your own per-frame code here
    }
}
