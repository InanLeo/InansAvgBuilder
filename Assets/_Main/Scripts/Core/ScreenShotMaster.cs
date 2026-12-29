using System.Collections;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

public class ScreenShotMaster : MonoBehaviour
{
    public static Texture2D CaptureScreenshot(int width, int height, float supersize = 1, string filePath = "") => CaptureScreenshot(Camera.main, width, height, supersize, filePath);

    public static Texture2D CaptureScreenshot(Camera cam, int width, int height, float supersize = 1, string filePath = "")
    {
        if (supersize != 1)
        {
            width = Mathf.RoundToInt(width * supersize);
            height = Mathf.RoundToInt(height * supersize);
        }

        if (!cam || width < 1 || height < 1) throw new System.ArgumentException("Invalid screenshot target.");
        var previousTarget = cam.targetTexture;
        var previousActive = RenderTexture.active;
        RenderTexture rt = RenderTexture.GetTemporary(width, height, 32);
        Texture2D screenshot = null;
        try
        {
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            screenshot = new Texture2D(width, height, TextureFormat.RGB24, false);
            screenshot.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            screenshot.Apply();
            if (!string.IsNullOrEmpty(filePath))
                SaveScrennshotToFile(screenshot, filePath, filePath.EndsWith(".jpg",
                    System.StringComparison.OrdinalIgnoreCase) ? ImageType.JPG : ImageType.PNG);
            return screenshot;
        }
        catch
        {
            if (screenshot) Destroy(screenshot);
            throw;
        }
        finally
        {
            if (cam) cam.targetTexture = previousTarget;
            RenderTexture.active = previousActive;
            RenderTexture.ReleaseTemporary(rt);
        }
    }

    public enum ImageType { PNG, JPG}

    public static void SaveScrennshotToFile(Texture2D screenshot, string filePath, ImageType fileType = ImageType.PNG)
    {
        byte[] bytes = new byte[0];
        string extension = "";

        switch (fileType)
        {
            case ImageType.PNG:
                bytes = screenshot.EncodeToPNG();
                extension = ".png";
                break;
            case ImageType.JPG:
                bytes = screenshot.EncodeToJPG();
                extension = ".jpg";
                break;
        }

        if (!filePath.Contains('.'))
        {
            filePath = filePath + extension;
        }
        

        System.IO.File.WriteAllBytes(filePath, bytes);
    }
}
