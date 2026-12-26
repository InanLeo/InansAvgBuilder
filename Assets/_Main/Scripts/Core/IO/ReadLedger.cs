using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace DIALOGUE
{
    // One owner per profile. Only a verified segment can query or add units.
    public sealed class ReadLedger
    {
        public enum State { Ready, InvalidData, UnsupportedVersion, Unavailable }

        private const string Header = "goldfish-read|1";
        private const int MaxBytes = 16 * 1024 * 1024;
        private readonly DialogueSegmentMap map;
        private readonly string path;
        private string Backup => path + ".bak";
        private SortedSet<string> units = new(StringComparer.Ordinal);
        private byte[] snapshot;

        public State Status { get; private set; }

        public ReadLedger(DialogueSegmentMap map) : this(map, FilePaths.runtimePath) { }

        public ReadLedger(DialogueSegmentMap map, string runtimeRoot)
        {
            this.map = map;
            path = Path.GetFullPath(Path.Combine(runtimeRoot, "Profile", "read-ledger.dat"));
            try
            {
                snapshot = Read(path);
                // A lone backup needs explicit recovery. Never infer progress or start overwriting it.
                if (snapshot == null)
                    Status = File.Exists(Backup) ? State.Unavailable : State.Ready;
                else
                    Status = Decode(snapshot, units);
            }
            catch (Exception e) when (StorageFailure(e)) { Status = State.Unavailable; }
        }

        public bool HasRead(Conversation active, DialogueSegmentSource? observed)
        {
            if (Status != State.Ready) return false;
            var required = map?.Resolve(active, observed);
            return required != null && required.All(units.Contains);
        }

        public bool TryMark(Conversation active, DialogueSegmentSource? observed)
        {
            if (Status != State.Ready) return false;
            var required = map?.Resolve(active, observed);
            if (required == null) return false;
            if (required.All(units.Contains)) return true;

            var next = new SortedSet<string>(units, StringComparer.Ordinal);
            next.UnionWith(required);
            var bytes = Encode(next);
            if (bytes.Length > MaxBytes) return false;

            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            bool created = false;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    created = true;
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush(true);
                }
                var staged = Read(temp);
                if (staged == null || !bytes.SequenceEqual(staged)) return false;

                // Refuse stale snapshots and preserve unexpected recovery data for inspection.
                var current = Read(path);
                var prior = Read(Backup);
                if (snapshot == null)
                {
                    if (current != null || prior != null) return false;
                    File.Move(temp, path);
                }
                else
                {
                    if (current == null || !snapshot.SequenceEqual(current)) return false;
                    if (prior != null && Decode(prior, new SortedSet<string>(StringComparer.Ordinal)) != State.Ready)
                        return false;
                    File.Replace(temp, path, Backup);
                }
                created = false;
                snapshot = bytes;
                units = next;
                return true;
            }
            catch (Exception e) when (StorageFailure(e)) { return false; }
            finally
            {
                if (created)
                {
                    try { File.Delete(temp); }
                    catch (Exception e) when (StorageFailure(e)) { }
                }
            }
        }

        private static bool StorageFailure(Exception e) =>
            e is IOException || e is UnauthorizedAccessException || e is NotSupportedException ||
            e is System.Security.SecurityException;

        private static byte[] Read(string file)
        {
            try
            {
                using var stream = File.OpenRead(file);
                if (stream.Length > MaxBytes) throw new IOException("Oversize read ledger.");
                using var reader = new BinaryReader(stream);
                return reader.ReadBytes((int)stream.Length);
            }
            catch (FileNotFoundException) { return null; }
            catch (DirectoryNotFoundException) { return null; }
        }

        private static byte[] Encode(SortedSet<string> values)
        {
            var body = new StringBuilder(Header).Append('\n');
            foreach (var value in values) body.Append(value).Append('\n');
            using var hash = SHA256.Create();
            var digest = hash.ComputeHash(Encoding.ASCII.GetBytes(body.ToString()));
            body.Append("sha256|").Append(BitConverter.ToString(digest).Replace("-", "")).Append('\n');
            return Encoding.ASCII.GetBytes(body.ToString());
        }

        private static State Decode(byte[] bytes, SortedSet<string> values)
        {
            var lines = Encoding.ASCII.GetString(bytes).Split('\n');
            if (lines[0] != Header)
                return lines[0].StartsWith("goldfish-read|", StringComparison.Ordinal)
                    ? State.UnsupportedVersion : State.InvalidData;
            if (lines.Length < 3) return State.InvalidData;
            for (int i = 1; i < lines.Length - 2; i++)
            {
                if (!Regex.IsMatch(lines[i], @"\A(en|zh-Hans):[a-z][a-z0-9-]*(/[a-z][a-z0-9-]*){2,}@[1-9][0-9]*\z") ||
                    !values.Add(lines[i])) return State.InvalidData;
            }
            // Check exact order, delimiters, bytes and checksum, including the terminal newline.
            return bytes.SequenceEqual(Encode(values)) ? State.Ready : State.InvalidData;
        }
    }
}
