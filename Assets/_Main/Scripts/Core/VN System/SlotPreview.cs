using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace VISUALNOVEL
{
    // Only a successfully published record/image pair can supply a thumbnail.
    // Missing evidence (including an old save) never affects record readability.
    internal static class SlotPreview
    {
        // The default player keeps its legacy thumbnail policy. Exercise provenance only
        // in an explicitly opted-in, private diagnostics build or Editor batch.
        internal static bool Enabled
        {
            get
            {
#if UNITY_EDITOR || GOLDFISH_ROUTE_TRIAL
                return Application.isBatchMode && Application.companyName == "P0Isolation" &&
                    Array.IndexOf(Environment.GetCommandLineArgs(), "-withPreview") >= 0;
#else
                return false;
#endif
            }
        }

        private const string Header = "goldfish-preview|1|";
        private const int HashChars = 44; // One SHA-256 digest in Base64.
        private static string Proof(string record) => record + ".preview";
        private static string Pending(string record) => Proof(record) + ".pending";

        private static bool IsPending(string record) =>
            File.Exists(Pending(record)) || Directory.Exists(Pending(record));

        private static bool Unavailable(Exception e) =>
            e is IOException || e is UnauthorizedAccessException || e is NotSupportedException ||
            e is System.Security.SecurityException || e is CryptographicException || e is ArgumentException ||
            e is UnityException;

        private static string Fingerprint(string record, byte[] image)
        {
            using var hash = SHA256.Create();
            using var input = File.OpenRead(record);
            return Header + Convert.ToBase64String(hash.ComputeHash(input)) +
                "|" + Convert.ToBase64String(hash.ComputeHash(image));
        }

        public static byte[] Read(string record, string imagePath)
        {
            try
            {
                var proof = new FileInfo(Proof(record));
                if (IsPending(record) || !proof.Exists || !File.Exists(imagePath) ||
                    proof.Length != Header.Length + 2 * HashChars + 1) return null;

                byte[] image = File.ReadAllBytes(imagePath);
                return File.ReadAllText(proof.FullName) == Fingerprint(record, image) &&
                    !IsPending(record) ? image : null;
            }
            catch (Exception e) when (Unavailable(e)) { return null; }
        }

        // Mark before touching a previously verified pair, even for a byte-identical resave.
        // A metadata fault cannot veto a story save. Changed bytes also invalidate old proofs.
        public static bool Begin(string record)
        {
            if (!File.Exists(Proof(record)) || File.Exists(Pending(record))) return false;
            try
            {
                Mark(record);
                return true;
            }
            catch (Exception e) when (Unavailable(e))
            {
                Debug.LogWarning($"无法标记上一张存档预览图。 {e.Message}");
                return false;
            }
        }

        private static void Mark(string record)
        {
            using var file = new FileStream(Pending(record), FileMode.CreateNew, FileAccess.Write);
            file.Flush(true);
        }

        public static void UndoMark(string record)
        {
            try { File.Delete(Pending(record)); }
            catch (Exception e) when (Unavailable(e)) { Debug.LogWarning(e.Message); }
        }

        public static void Capture(VNGameSave save, string expected)
        {
            string record = save.filePath;
            string step = "record verification";
            Texture2D texture = null;
            try
            {
                // Keep the validated record stable while capturing and hashing this generation.
                using var lease = File.OpenRead(record);
                var actual = VNGameSave.Read(record);
                if (actual == null || JsonUtility.ToJson(actual) != expected)
                    throw new IOException("The saved record could not be verified.");

                step = "invalidation";
                if (!File.Exists(Pending(record))) Mark(record);
                step = "capture";
                var camera = VNManager.instance ? VNManager.instance.mainCamera : null;
                if (!camera) throw new IOException("No preview camera.");
                texture = ScreenShotMaster.CaptureScreenshot(camera, Screen.width, Screen.height,
                    VNGameSave.SCREENSHOT_DOWNSCALE);
                if (!texture) throw new IOException("No preview captured.");
                byte[] image = texture.EncodeToPNG();
                if (image == null || image.Length == 0) throw new IOException("Empty preview.");

                // Keep the old image if proof publication fails. A crash between the two
                // replacements leaves the pending marker and no visible mismatched pair.
                step = "proof publication";
                Publish(Proof(record), Encoding.ASCII.GetBytes(Fingerprint(record, image)));
                step = "image publication";
                Publish(save.screenshotPath, image);
                step = "pending marker retirement";
                File.Delete(Pending(record));
            }
            catch (Exception e) when (Unavailable(e))
            {
                Debug.LogWarning($"存档 {save.slotNumber} 的预览图不可用（{step}）。 {e.Message}");
            }
            finally { if (texture) UnityEngine.Object.Destroy(texture); }
        }

        private static void Publish(string path, byte[] bytes)
        {
            path = Path.GetFullPath(path);
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            bool created = false;
            try
            {
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write))
                {
                    created = true;
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush(true);
                }
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
                created = false;
            }
            finally
            {
                if (created) File.Delete(temp);
            }
        }
    }
}
