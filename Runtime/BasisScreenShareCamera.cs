using System;
using System.Collections.Generic;
using Basis.Scripts.Common;
using UnityEngine;

public sealed class BasisScreenShareCamera
{
    public const string Prefix = "camera:";
    WebCamTexture texture;
    Color32[] pixels;
    bool authorizing;
    string device;
    Vector2Int size;
    int rate;

    public static bool IsCamera(string id) => !string.IsNullOrEmpty(id) && id.StartsWith(Prefix, StringComparison.Ordinal);

    public static void AddSources(List<BasisScreenShareNative.Source> into)
    {
        if (!BasisScreenShareNative.CanCaptureCamera)
        {
            return;
        }
#if UNITY_WEBGL && !UNITY_EDITOR
        into.Add(new BasisScreenShareNative.Source { id = Prefix, kind = BasisScreenShareNative.CameraKind, name = string.Empty });
#else
        WebCamDevice[] devices;
        try
        {
            devices = WebCamTexture.devices;
        }
        catch (Exception e)
        {
            Debug.LogWarning($"[ScreenShare] listing cameras failed: {e.Message}");
            return;
        }
        if (devices == null)
        {
            return;
        }
        foreach (WebCamDevice device in devices)
        {
            if (string.IsNullOrEmpty(device.name))
            {
                continue;
            }
            into.Add(new BasisScreenShareNative.Source { id = Prefix + device.name, kind = BasisScreenShareNative.CameraKind, name = device.name });
        }
#endif
    }

    public void Open(string id, Vector2Int max, int fps)
    {
        Close();
#if !UNITY_WEBGL || UNITY_EDITOR
        device = IsCamera(id) ? id.Substring(Prefix.Length) : string.Empty;
        size = new Vector2Int(Mathf.Max(160, max.x), Mathf.Max(90, max.y));
        rate = Mathf.Clamp(fps, 1, 60);
        authorizing = !Application.HasUserAuthorization(UserAuthorization.WebCam);
        if (authorizing)
        {
            Application.RequestUserAuthorization(UserAuthorization.WebCam);
            return;
        }
        texture = BasisWebCamShare.Acquire(this, device, size.x, size.y, rate);
#endif
    }

    public void Pump(ulong capture)
    {
        if (capture == 0)
        {
            return;
        }
        if (authorizing)
        {
            if (!Application.HasUserAuthorization(UserAuthorization.WebCam))
            {
                return;
            }
            authorizing = false;
            texture = BasisWebCamShare.Acquire(this, device, size.x, size.y, rate);
        }
        if (texture == null || !texture.isPlaying || !texture.didUpdateThisFrame)
        {
            return;
        }
        int width = texture.width, height = texture.height;
        if (width < 16 || height < 16)
        {
            return;
        }
        if (pixels == null || pixels.Length != width * height)
        {
            pixels = new Color32[width * height];
        }
        texture.GetPixels32(pixels);
        BasisScreenShareNative.PushFrame(capture, pixels, width, height, !texture.videoVerticallyMirrored);
    }

    public void Close()
    {
        authorizing = false;
        if (texture == null)
        {
            return;
        }
        BasisWebCamShare.Release(this, texture);
        texture = null;
        pixels = null;
    }
}
