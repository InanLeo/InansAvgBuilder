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
        var file = ResolveDialogue(asset, LocalizationSettings.SelectedLocale.Identifier.Code, out _);
        return ReadLines(file.text, includeBlankLines);
    }

    // Keep the legacy inline save path even for a known source. A resource key alone cannot
    // prove the edition or branch of a restored conversation.
    internal static DIALOGUE.Conversation ReadConversation(TextAsset asset, string resourceKey = null)
    {
        string locale = LocalizationSettings.SelectedLocale.Identifier.Code;
        var file = ResolveDialogue(asset, locale, out string localizedKey);
        var lines = ReadLines(file.text, true);
        var conversation = new DIALOGUE.Conversation(lines);
        string key = localizedKey ?? resourceKey ?? FilePaths.resources_dialogueFiles + asset.name;
        // StartingFile is a serialized reference and may live outside the expected folder.
        if (Resources.Load<TextAsset>(key) == file)
        {
            using (var hash = System.Security.Cryptography.SHA256.Create())
            {
                string version = System.BitConverter.ToString(hash.ComputeHash(file.bytes)).Replace("-", "");
                conversation.SetOrigin(new DIALOGUE.DialogueOrigin(key, locale, version, lines));
                conversation.Audio = PublishedAudio.Load(key, locale, version, lines);
            }
        }
        return conversation;
    }

    private static TextAsset ResolveDialogue(TextAsset asset, string locale, out string localizedKey)
    {
        localizedKey = null;
        if (locale != "en") return asset;
        string fileName = asset.name + "_eng";
        localizedKey = FilePaths.GetPathToResources(FilePaths.resources_dialogueFiles, fileName);
        TextAsset file = Resources.Load<TextAsset>(localizedKey);
        Debug.Log(fileName);
        return file;
    }

    internal static List<string> ReadLines(string text, bool includeBlankLines)
    {
        var lines = new List<string>();
        using (var reader = new StringReader(text))
        {
            while (reader.Peek() > -1)
            {
                string line = reader.ReadLine();
                if (includeBlankLines || !string.IsNullOrWhiteSpace(line))
                    lines.Add(line);
            }
        }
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

    // Slots keep the existing payload codec. The leading revision makes even two
    // identical saves in one second distinct. Checksums detect accidental damage.
    private const string SlotHeader = "Goldfish-Slot|1|";
    private const int MaxSlotBytes = 16 * 1024 * 1024;

    private static string Checksum(string revision, byte[] data)
    {
        using var sha = System.Security.Cryptography.SHA256.Create();
        var prefix = Encoding.ASCII.GetBytes(revision);
        sha.TransformBlock(prefix, 0, prefix.Length, prefix, 0);
        sha.TransformFinalBlock(data, 0, data.Length);
        return System.Convert.ToBase64String(sha.Hash);
    }

    internal static byte[] EncodeSlot(string json)
    {
        byte[] payload = XOR(Encoding.UTF8.GetBytes(json), Encoding.UTF8.GetBytes(KEY));
        string revision = System.Guid.NewGuid().ToString("N");
        byte[] bytes = Encoding.ASCII.GetBytes(SlotHeader + revision + "|" + Checksum(revision, payload) + "\n");
        int offset = bytes.Length;
        if (payload.Length > MaxSlotBytes - offset) throw new IOException("Save exceeds the slot size limit.");
        System.Array.Resize(ref bytes, offset + payload.Length);
        System.Buffer.BlockCopy(payload, 0, bytes, offset, payload.Length);
        return bytes;
    }

    internal static string ReadSlot(string path)
    {
        using var file = File.OpenRead(path);
        if (file.Length == 0 || file.Length > MaxSlotBytes) throw new IOException("Invalid slot size.");
        byte[] bytes = new byte[file.Length];
        int read = 0;
        while (read < bytes.Length)
        {
            int count = file.Read(bytes, read, bytes.Length - read);
            if (count == 0) throw new EndOfStreamException();
            read += count;
        }

        const int fields = 32 + 1 + 44 + 1;
        int offset = SlotHeader.Length + fields;
        if (bytes[0] == (byte)'G')
        {
            if (bytes.Length <= offset) throw new IOException("Incomplete slot.");
            string header = Encoding.ASCII.GetString(bytes, 0, offset);
            var payload = new byte[bytes.Length - offset];
            System.Buffer.BlockCopy(bytes, offset, payload, 0, payload.Length);
            if (!System.Guid.TryParseExact(header.Substring(SlotHeader.Length, 32), "N", out var revision) ||
                header != SlotHeader + revision.ToString("N") + "|" + Checksum(revision.ToString("N"), payload) + "\n")
                throw new IOException("Unsupported or damaged slot.");
            bytes = payload;
        }
        return new UTF8Encoding(false, true).GetString(XOR(bytes, Encoding.UTF8.GetBytes(KEY)));
    }

    internal static void PublishSlotFile(string path, byte[] bytes, string backup = null,
        System.Action<string> verify = null)
    {
        path = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string temp = path + "." + System.Guid.NewGuid().ToString("N") + ".tmp";
        bool created = false;
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                created = true;
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true);
            }
            if (!System.Linq.Enumerable.SequenceEqual(bytes, File.ReadAllBytes(temp)))
                throw new IOException("Staged slot file failed readback.");
            verify?.Invoke(temp);
            if (File.Exists(path)) File.Replace(temp, path, backup);
            else File.Move(temp, path);
            created = false;
        }
        finally
        {
            if (created) File.Delete(temp);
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
                if (typeof(T) == typeof(VISUALNOVEL.VNGameSave))
                    return JsonUtility.FromJson<T>(ReadSlot(filePath));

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
