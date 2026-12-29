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
        internal static bool Enabled => true;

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

        private static void Mark(string record)
        {
            using var file = new FileStream(Pending(record), FileMode.CreateNew, FileAccess.Write);
            file.Flush(true);
        }

        public static bool Capture(VNGameSave save, byte[] expected)
        {
            string record = save.filePath;
            string step = "record verification";
            Texture2D texture = null;
            try
            {
                // Keep the validated record stable while capturing and hashing this generation.
                using var lease = File.OpenRead(record);
                if (!System.Linq.Enumerable.SequenceEqual(File.ReadAllBytes(record), expected))
                    throw new IOException("The saved record could not be verified.");

                step = "invalidation";
                if (!File.Exists(Pending(record))) Mark(record);
                step = "capture";
                var camera = VNManager.instance ? VNManager.instance.mainCamera : null;
                if (!camera) throw new IOException("No preview camera.");
                texture = ScreenShotMaster.CaptureScreenshot(camera, Screen.width, Screen.height,
                    VNGameSave.SCREENSHOT_DOWNSCALE);
                if (!texture) throw new IOException("No preview captured.");
                byte[] image = texture.EncodeToJPG(90);
                if (image == null || image.Length == 0) throw new IOException("Empty preview.");

                // Keep the old image if proof publication fails. A crash between the two
                // replacements leaves the pending marker and no visible mismatched pair.
                step = "proof publication";
                FileManager.PublishSlotFile(Proof(record), Encoding.ASCII.GetBytes(Fingerprint(record, image)));
                step = "image publication";
                FileManager.PublishSlotFile(save.screenshotPath, image);
                step = "pending marker retirement";
                File.Delete(Pending(record));
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"Preview unavailable for slot {save.slotNumber} ({step}): {e.Message}");
                return false;
            }
            finally { if (texture) UnityEngine.Object.Destroy(texture); }
        }

        public static void Delete(string record, string imagePath)
        {
            // Never infer ownership of a legacy image or an orphan from its name.
            byte[] paired = Read(record, imagePath);
            File.Delete(record);
            if (paired == null) return;
            try
            {
                if (!File.Exists(record) && System.Linq.Enumerable.SequenceEqual(paired, File.ReadAllBytes(imagePath)))
                {
                    File.Delete(imagePath);
                    File.Delete(Proof(record));
                }
            }
            catch (Exception e) when (Unavailable(e)) { Debug.LogWarning(e.Message); }
        }
    }
}
