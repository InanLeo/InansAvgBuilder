using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Localization.Settings; // 引入 Unity Localization 组件

public class FileManager
{
    private const string KEY = "DJKINANMIMU";

    public static string AdjustFileNameForLocale(string filePath)
    {
        string localeCode = LocalizationSettings.SelectedLocale.Identifier.Code;

        if (localeCode == "en")
        {
            string directory = Path.GetDirectoryName(filePath);
            string filename = Path.GetFileNameWithoutExtension(filePath);
            string extension = Path.GetExtension(filePath);
            return Path.Combine(directory, filename + "_eng" + extension);
        }
        return filePath; // zh-Hans 语言保持不变
    }

    public static List<string> ReadTextFile(string filePath, bool includeBlankLines = true)
    {
        filePath = AdjustFileNameForLocale(filePath);
        if (!filePath.StartsWith("/") || !filePath.StartsWith(@"\")) 
            filePath = FilePaths.root + filePath;

        List<string> lines = new List<string>();
        try
        {
            using(StreamReader sr = new StreamReader(filePath))
            {
                while (!sr.EndOfStream)
                {
                    string line = sr.ReadLine();
                    if (includeBlankLines || !string.IsNullOrWhiteSpace(line))
                        lines.Add(line);
                }
            }
        }
        catch(FileNotFoundException ex)
        {
            Debug.LogError($"File not found: '{ex.FileName}'");
        }

        return lines;
    }

    public static List<string> ReadTextAsset(string filePath, bool includeBlankLines = true)
    {
        filePath = AdjustFileNameForLocale(filePath);
        TextAsset asset = Resources.Load<TextAsset>(filePath);

        if (asset == null)
        {
            Debug.Log($"asset not found : '{filePath}'");
            return null;
        }

        return ReadTextAsset(asset, includeBlankLines);


    }

    public static List<string> ReadTextAsset(TextAsset asset, bool includeBlankLines = true)
    {
        string localeCode = LocalizationSettings.SelectedLocale.Identifier.Code;
        List<string> lines = new List<string>();
        string fileName = asset.name;
        if (localeCode == "en")
        {
            //fileName += "_eng";

            string filePath = FilePaths.GetPathToResources(FilePaths.resources_dialogueFiles, fileName);
            TextAsset file = Resources.Load<TextAsset>(filePath);
            Debug.Log(fileName);
            using (StringReader sr = new StringReader(file.text))
            {
                while (sr.Peek() > -1)
                {
                    string line = sr.ReadLine();
                    if (includeBlankLines || !string.IsNullOrWhiteSpace(line))
                        lines.Add(line);
                }
            }
        }
        else
        {
            using (StringReader sr = new StringReader(asset.text))
            {
                while (sr.Peek() > -1)
                {
                    string line = sr.ReadLine();
                    if (includeBlankLines || !string.IsNullOrWhiteSpace(line))
                        lines.Add(line);
                }
            }

           
        }
       // Debug.Log(asset.name);
        return lines;
    }

    public static bool TryCreateDirectoryFromPath(string path)
    {
        if(Directory.Exists(path) || File.Exists(path))
            return true;
        if (path.Contains("."))
        {
            path = Path.GetDirectoryName(path);
            if (Directory.Exists(path))
            {
                return true;
            }
        }

        if (path == string.Empty)
            return false;
        try
        {
            Directory.CreateDirectory(path);
            return true;
        }
        catch(System.Exception e)
        {
            Debug.LogError($"could not create directory!{e}");
            return false;
        }
    }

    public static void Save(string filePath, string JSONData, bool encrypt = false)
    {
        if (!TryCreateDirectoryFromPath(filePath))
        {
            Debug.LogError($"FAILED to save file {filePath}");
            return;
        }

        if (encrypt)
        {
            byte[] dataBytes = Encoding.UTF8.GetBytes(JSONData);
            byte[] keyBytes = Encoding.UTF8.GetBytes(KEY);
            byte[] encryptedBytes = XOR(dataBytes, keyBytes);

            File.WriteAllBytes(filePath,encryptedBytes);
        }
        else
        {
            StreamWriter sw = new StreamWriter(filePath);
            sw.Write(JSONData);
            sw.Close();
        }
        
        Debug.Log($"saved date to file {filePath}");
    }

    public static T Load<T>(string filePath, bool encrypt = false)
    {
        if (File.Exists(filePath))
        {
            if (encrypt)
            {
                byte[] encryptedBytes = File.ReadAllBytes(filePath);
                byte[] keyBytes = Encoding.UTF8.GetBytes(KEY);
                byte[] decryptedBytes = XOR(encryptedBytes, keyBytes);

                string decryptdString = Encoding.UTF8.GetString(decryptedBytes);

                return JsonUtility.FromJson<T>(decryptdString);
            }
            else
            {
                string JSONData = File.ReadAllLines(filePath)[0];
                return JsonUtility.FromJson<T>(JSONData);
            }
          
        }
        else
        {
            Debug.LogError($"error - file does not exist! '{filePath}'");
            return default(T);
        }
    }

    private static byte[] XOR(byte[] input, byte[] key)
    {
        byte[] output = new byte[input.Length];

        for (int i = 0; i < input.Length; i++)
        {
            output[i] = (byte)(input[i] ^ key[i % key.Length]);
        }
        
        return output;
    }
}
