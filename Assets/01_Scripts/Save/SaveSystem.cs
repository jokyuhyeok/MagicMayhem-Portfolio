using System;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

public enum SaveReadResult { Loaded, Missing, UnsupportedVersion, Invalid, IOError }

public static class SaveSystem
{
    public static string FilePath => Path.Combine(Application.persistentDataPath, "save.json");

    public static SaveReadResult Read(out SaveData data)
    {
        data = null;
        try
        {
            var json = JObject.Parse(File.ReadAllText(FilePath));
            if (json["Version"]?.Type != JTokenType.Integer) return SaveReadResult.Invalid;
            if ((long)json["Version"] != SaveData.CurrentVersion) return SaveReadResult.UnsupportedVersion;
            var candidate = json.ToObject<SaveData>();
            if (candidate == null || !candidate.IsValidCheckpoint()) return SaveReadResult.Invalid;
            data = candidate;
            return SaveReadResult.Loaded;
        }
        catch (FileNotFoundException) { return SaveReadResult.Missing; }
        catch (DirectoryNotFoundException) { return SaveReadResult.Missing; }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
        {
            Debug.LogWarning(ex.Message);
            return SaveReadResult.IOError;
        }
        catch (Exception ex) when (ex is JsonException || ex is OverflowException || ex is FormatException)
        {
            Debug.LogWarning(ex.Message);
            return SaveReadResult.Invalid;
        }
    }

    public static void Write(SaveData data)
    {
        if (!data.IsValidCheckpoint()) throw new InvalidDataException("Invalid checkpoint");
        string file = FilePath;
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        string temp = file + ".tmp";
        File.WriteAllText(temp, JsonConvert.SerializeObject(data));
        if (File.Exists(file)) File.Replace(temp, file, null);
        else File.Move(temp, file);
    }

    public static void Delete() => File.Delete(FilePath);
}
