// Adds (or with "remove", takes out) the loader in the game's startup lists
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Web.Script.Serialization;

static class Install
{
    static JavaScriptSerializer json = new JavaScriptSerializer();

    static int Main(string[] args)
    {
        try
        {
            bool remove = args.Length > 0 && args[0] == "remove";
            json.MaxJsonLength = int.MaxValue;
            Assemblies(@"Content Warning_Data\ScriptingAssemblies.json", remove);
            Startup(@"Content Warning_Data\RuntimeInitializeOnLoads.json", remove);
            return 0;
        }
        catch (Exception e)
        {
            Console.WriteLine(e.Message);
            return 1;
        }
    }

    static Dictionary<string, object> Read(string path)
    {
        return (Dictionary<string, object>)json.DeserializeObject(File.ReadAllText(path));
    }

    static void Save(string path, object data)
    {
        if (!File.Exists(path + ".bak")) File.Copy(path, path + ".bak");
        File.WriteAllText(path, json.Serialize(data));
    }

    static void Assemblies(string path, bool remove)
    {
        Dictionary<string, object> data = Read(path);
        IList names = (IList)data["names"];
        IList types = (IList)data["types"];
        ArrayList newNames = new ArrayList();
        ArrayList newTypes = new ArrayList();
        for (int i = 0; i < names.Count; i++)
        {
            if ((string)names[i] == "CWLoader.dll") continue;
            newNames.Add(names[i]);
            newTypes.Add(types[i]);
        }
        if (!remove) { newNames.Add("CWLoader.dll"); newTypes.Add(16); }
        data["names"] = newNames;
        data["types"] = newTypes;
        Save(path, data);
    }

    static void Startup(string path, bool remove)
    {
        Dictionary<string, object> data = Read(path);
        ArrayList list = new ArrayList();
        foreach (Dictionary<string, object> entry in (IList)data["root"])
            if ((string)entry["assemblyName"] != "CWLoader") list.Add(entry);
        if (!remove)
        {
            Dictionary<string, object> mine = new Dictionary<string, object>();
            mine["assemblyName"] = "CWLoader";
            mine["nameSpace"] = "";
            mine["className"] = "CWLoader";
            mine["methodName"] = "Start";
            mine["loadTypes"] = 0;
            mine["isUnityClass"] = false;
            list.Add(mine);
        }
        data["root"] = list;
        Save(path, data);
    }
}
