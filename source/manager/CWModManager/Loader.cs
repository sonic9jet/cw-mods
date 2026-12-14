// CW Mod Manager - a tiny file-only mod loader for Content Warning.
// Unity calls CWLoader.Start() itself, because install.ps1 lists it
// in the game's startup files.
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;

public static class CWLoader
{
        static string modsDir;
        static string logPath;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        public static void Start()
        {
            try
            {
                string root = Path.GetDirectoryName(Application.dataPath);
                modsDir = Path.Combine(root, "CWMods");
                Directory.CreateDirectory(Path.Combine(modsDir, "lib"));
                logPath = Path.Combine(modsDir, "log.txt");
                File.WriteAllText(logPath, "CW Mod Manager 2 started " + DateTime.Now + Environment.NewLine);
                AppDomain.CurrentDomain.AssemblyResolve += Resolve;
                LoadMods();
            }
            catch (Exception e)
            {
                Log("Start failed: " + e);
            }
        }

        static void Log(string text)
        {
            try { File.AppendAllText(logPath, text + Environment.NewLine); }
            catch { }
        }

        // Lets mods use helper DLLs placed in CWMods\lib
        static Assembly Resolve(object sender, ResolveEventArgs args)
        {
            string file = Path.Combine(Path.Combine(modsDir, "lib"), new AssemblyName(args.Name).Name + ".dll");
            return File.Exists(file) ? Assembly.LoadFrom(file) : null;
        }

        // CWMods\mods.txt: one "File.dll=on" or "File.dll=off" per line, loaded top to bottom
        static void LoadMods()
        {
            string listPath = Path.Combine(modsDir, "mods.txt");
            List<string> lines = new List<string>();
            if (File.Exists(listPath)) lines.AddRange(File.ReadAllLines(listPath));

            Dictionary<string, bool> known = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            List<string> order = new List<string>();
            foreach (string line in lines)
            {
                int eq = line.LastIndexOf('=');
                if (line.StartsWith("#") || eq < 1) continue;
                string name = line.Substring(0, eq).Trim();
                if (known.ContainsKey(name)) continue;
                known[name] = line.Substring(eq + 1).Trim().ToLowerInvariant() != "off";
                order.Add(name);
            }

            string[] files = Directory.GetFiles(modsDir, "*.dll");
            Array.Sort(files, StringComparer.OrdinalIgnoreCase);
            foreach (string file in files)
            {
                string name = Path.GetFileName(file);
                if (known.ContainsKey(name)) continue;
                known[name] = true;
                order.Add(name);
                lines.Add(name + "=on");
            }
            File.WriteAllLines(listPath, lines.ToArray());

            foreach (string name in order)
            {
                string file = Path.Combine(modsDir, name);
                if (!File.Exists(file)) continue;
                if (!known[name]) { Log("Disabled: " + name); continue; }
                LoadMod(file, name);
            }
            Log("Done.");
        }

        static void LoadMod(string file, string name)
        {
            try
            {
                bool found = false;
                foreach (Type type in Assembly.LoadFrom(file).GetTypes())
                {
                    if (type.Name != "ModEntry") continue;
                    MethodInfo load = type.GetMethod("Load", BindingFlags.Public | BindingFlags.Static, null, Type.EmptyTypes, null);
                    if (load == null) continue;
                    load.Invoke(null, null);
                    found = true;
                }
                Log((found ? "Loaded: " : "No ModEntry.Load() found in: ") + name);
            }
            catch (Exception e)
            {
                Log("Error in " + name + ": " + e);
            }
        }
    }
