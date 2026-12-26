#if UNITY_EDITOR
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace VISUALNOVEL
{
    // Isolated persistence experiment. The caller creates a fresh private scratch directory and a
    // marker. Never derive a path from player data, resource IDs, display names or game settings.
    internal sealed class ResumeScratchStore
    {
        internal enum Checkpoint { BeforeFlush, TempClosed, Verified }
        private const string Magic = "Goldfish-P7-scratch/1";
        private const string WithHistory = "Goldfish-P7-history/1";
        private const int Limit = 4 * 1024 * 1024;
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
        private readonly string root, marker;
        private readonly ResumeCatalog catalog;
        private readonly Func<ResumeCandidate, string> dependencies;
        private readonly Action<Checkpoint, string> probe;

        // Recompute a digest of the actual approved dependencies on every validation. An earlier
        // receipt or a hash of the declared resource names alone does not establish freshness.
        internal ResumeScratchStore(string directory, Guid token, ResumeCatalog catalog,
            Func<ResumeCandidate, string> dependencies, Action<Checkpoint, string> probe = null)
        {
            if (token == Guid.Empty || string.IsNullOrWhiteSpace(directory) || !Path.IsPathRooted(directory) ||
                directory.StartsWith(@"\\", StringComparison.Ordinal) || Path.GetFullPath(directory) != directory ||
                Path.GetFileName(directory) != "P7Scratch-" + token.ToString("N"))
                throw new ArgumentException("Expected a canonical absolute scratch directory and matching token.");
            root = directory;
            marker = Path.Combine(root, "owner-" + token.ToString("N") + ".lock");
            this.catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            this.dependencies = dependencies ?? throw new ArgumentNullException(nameof(dependencies));
            this.probe = probe;
            CheckRoot();
        }

        private void CheckRoot()
        {
            for (var d = new DirectoryInfo(root); d != null; d = d.Parent)
                if (!d.Exists || (d.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidDataException("unsafe-root");
            if (!Regular(marker) || new FileInfo(marker).Length != 0) throw new InvalidDataException("missing-marker");
        }

        private static bool Regular(string path)
        {
            try
            {
                if ((File.GetAttributes(path) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
                    throw new InvalidDataException("unsafe-file");
                return true;
            }
            catch (FileNotFoundException) { return false; }
        }

        private FileStream Lease(bool write)
        {
            CheckRoot();
            return new FileStream(marker, FileMode.Open, FileAccess.Read, write ? FileShare.None : FileShare.Read);
        }

        private static string Slot(int slot)
        {
            if (slot < 0 || slot > 999) throw new InvalidDataException("invalid-slot");
            return slot.ToString("D3", CultureInfo.InvariantCulture);
        }

        private string PathFor(int slot, bool previous) =>
            Path.Combine(root, Slot(slot) + (previous ? ".previous.p7" : ".p7"));

        private static string Digest(byte[] bytes)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "");
        }

        private string Stamp(ResumeCandidate prepared)
        {
            string value = dependencies(prepared);
            if (value == null || value.Length != 64 || value.All(c => c == '0') ||
                value.Any(c => !(c >= 'A' && c <= 'F' || c >= '0' && c <= '9')))
                throw new InvalidDataException("missing-dependencies");
            return value;
        }

        private static byte[] Read(string path)
        {
            if (!Regular(path)) return null;
            using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (input.Length == 0) throw new InvalidDataException("truncated");
            if (input.Length > Limit) throw new InvalidDataException("oversized");
            var bytes = new byte[(int)input.Length];
            int offset = 0;
            while (offset < bytes.Length)
            {
                int count = input.Read(bytes, offset, bytes.Length - offset);
                if (count == 0) throw new InvalidDataException("truncated");
                offset += count;
            }
            if (input.ReadByte() != -1) throw new InvalidDataException("changed-file");
            return bytes;
        }

        private ResumeCandidate Prepare(string envelope)
        {
            if (!ResumeMemory.TryPrepare(envelope, catalog, out var result, out var issue))
                throw new InvalidDataException(issue);
            return result;
        }

        private byte[] Encode(int slot, ResumeCandidate candidate, string history)
        {
            if (candidate == null) throw new InvalidDataException("missing-candidate");
            if (candidate.Stage != null && (candidate.Stage.Visuals == null || candidate.Stage.Audio == null))
                throw new InvalidDataException("missing-stage");
            string memory = ResumeMemory.Encode(candidate);
            var checkedValue = Prepare(memory);
            string body = (history == null ? Magic : WithHistory) + "|" + Slot(slot) + "|" +
                Stamp(checkedValue) + "\n" + (history == null ? "" : history + "\n") + memory;
            byte[] bytes = Utf8.GetBytes(Digest(Utf8.GetBytes(body)) + "\n" + body);
            if (bytes.Length > Limit) throw new InvalidDataException("oversized");
            return bytes;
        }

        private ResumeCandidate Decode(int slot, byte[] bytes) => Decode(slot, bytes, out _);

        private ResumeCandidate Decode(int slot, byte[] bytes, out ResumeCapture capture)
        {
            capture = null;
            if (bytes == null) throw new InvalidDataException("missing-file");
            string text = Utf8.GetString(bytes);
            if (text.Length < 66 || text[64] != '\n') throw new InvalidDataException("bad-header");
            string body = text.Substring(65);
            if (Digest(Utf8.GetBytes(body)) != text.Substring(0, 64)) throw new InvalidDataException("corrupt");
            int end = body.IndexOf('\n');
            if (end < 0 || end > 128) throw new InvalidDataException("bad-header");
            var header = body.Substring(0, end).Split('|');
            if (header.Length != 3 || header[0] != Magic && header[0] != WithHistory) throw new InvalidDataException("unsupported-container");
            if (header[1] != Slot(slot)) throw new InvalidDataException("wrong-slot");
            string log = null;
            if (header[0] == WithHistory)
            {
                int split = body.IndexOf('\n', end + 1);
                if (split < 0) throw new InvalidDataException("truncated-history");
                log = body.Substring(end + 1, split - end - 1);
                end = split;
            }
            var result = Prepare(body.Substring(end + 1));
            if (log != null) capture = ResumeCapture.FromScratch(result, log);
            if (header[2] != Stamp(result)) throw new InvalidDataException("stale-dependencies");
            return result;
        }

        internal bool TryPrepare(int slot, bool previous, out ResumeCandidate prepared, out string revision, out string issue) =>
            ReadSlot(slot, previous, false, out prepared, out _, out revision, out issue);

        internal bool TryOpenSession(int slot, bool previous, out ResumeCapture capture, out string revision, out string issue) =>
            ReadSlot(slot, previous, true, out _, out capture, out revision, out issue);

        private bool ReadSlot(int slot, bool previous, bool requireHistory, out ResumeCandidate prepared,
            out ResumeCapture capture, out string revision, out string issue)
        {
            capture = null;
            prepared = null;
            revision = issue = null;
            try
            {
                using var lease = Lease(false);
                var bytes = Read(PathFor(slot, previous));
                var candidate = Decode(slot, bytes, out var complete);
                if (requireHistory != (complete != null))
                    throw new InvalidDataException(requireHistory ? "missing-history" : "history-required");
                string id = Digest(bytes);
                capture = complete;
                prepared = candidate;
                revision = id;
                return true;
            }
            catch (Exception error) when (Failure(error, out issue))
            {
                prepared = null;
                revision = null;
                return false;
            }
        }

        // Null expectedRevision creates a new slot only. A stale or damaged revision is never
        // silently replaced. A recovery read must request the previous revision explicitly.
        internal bool TryWrite(int slot, ResumeCandidate candidate, string expectedRevision,
            out string revision, out string issue) =>
            WriteSlot(slot, candidate, null, expectedRevision, out revision, out issue);

        internal bool TrySaveSession(int slot, ResumeCapture snapshot, string expectedRevision,
            out string revision, out string issue)
        {
            revision = null;
            if (!ResumeMemory.TryPrepare(snapshot?.Data, catalog, out var candidate, out issue)) return false;
            return WriteSlot(slot, candidate, snapshot.HistoryPayload, expectedRevision, out revision, out issue);
        }

        private bool WriteSlot(int slot, ResumeCandidate candidate, string history, string expectedRevision,
            out string revision, out string issue)
        {
            revision = issue = null;
            string temporary = null;
            bool owned = false;
            try
            {
                using var lease = Lease(true);
                string current = PathFor(slot, false);
                string previous = PathFor(slot, true);
                var original = Read(current);
                var backup = Read(previous);
                if (original == null ? expectedRevision != null || backup != null : Digest(original) != expectedRevision)
                    throw new InvalidDataException("stale-revision");
                void CheckContainer(byte[] input)
                {
                    if (input == null) return;
                    Decode(slot, input, out var old);
                    if ((old == null) != (history == null)) throw new InvalidDataException("wrong-container");
                }
                CheckContainer(original);
                CheckContainer(backup);
                byte[] bytes = Encode(slot, candidate, history);
                string id = Digest(bytes);
                temporary = current + "." + Guid.NewGuid().ToString("N") + ".tmp";
                using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    owned = true;
                    stream.Write(bytes, 0, bytes.Length);
                    probe?.Invoke(Checkpoint.BeforeFlush, temporary);
                    stream.Flush(true);
                }
                probe?.Invoke(Checkpoint.TempClosed, temporary);
                var staged = Read(temporary);
                if (staged == null || !bytes.SequenceEqual(staged)) throw new InvalidDataException("verification-failed");
                Decode(slot, staged);
                probe?.Invoke(Checkpoint.Verified, temporary);
                CheckRoot();
                if (!Same(original, Read(current)) || !Same(backup, Read(previous)) || !Same(staged, Read(temporary)))
                    throw new InvalidDataException("changed-file");
                // A different old scene can depend on assets absent from the incoming candidate.
                // Do not rotate an invalidated incumbent into recovery or discard a stale backup.
                if (original != null) Decode(slot, original);
                if (backup != null) Decode(slot, backup);
                Decode(slot, staged);
                if (original == null) File.Move(temporary, current);
                else File.Replace(temporary, current, previous);
                owned = false;
                revision = id;
                return true;
            }
            catch (Exception error) when (Failure(error, out issue))
            {
                revision = null;
                return false;
            }
            finally
            {
                if (owned)
                {
                    try
                    {
                        CheckRoot();
                        if (Regular(temporary)) File.Delete(temporary);
                    }
                    catch (Exception error) when (Failure(error, out _)) { /* Preserve the original failure. */ }
                }
            }
        }

        private static bool Same(byte[] left, byte[] right) =>
            left == null ? right == null : right != null && left.SequenceEqual(right);

        private static bool Failure(Exception error, out string issue)
        {
            issue = error is InvalidDataException ? error.Message : "storage-failed";
            return error is InvalidDataException || error is IOException || error is UnauthorizedAccessException ||
                error is NotSupportedException || error is System.Security.SecurityException ||
                error is ArgumentException || error is InvalidOperationException;
        }
    }
}
#endif
