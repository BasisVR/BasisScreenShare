using System;
using System.Collections.Generic;
using Basis.Scripts.Drivers;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

/// <summary>A picture that fills its place. What does not fit is left out, at the bottom rather than at the top.</summary>
public sealed class BasisScreenSharePicture : RawImage
{
    /// <summary>The material it is drawn with, which is a copy where a mask lies above it.</summary>
    internal Material Drawn { get; private set; }

    private bool _topDown;

    public void Show(Texture picture, bool topDown)
    {
        if (texture != picture)
        {
            texture = picture;
        }
        _topDown = topDown;
        FitTexture();
        if (enabled != (picture != null))
        {
            enabled = picture != null;
        }
    }

    public override Material GetModifiedMaterial(Material baseMaterial)
    {
        Drawn = base.GetModifiedMaterial(baseMaterial);
        return Drawn;
    }

    protected override void OnRectTransformDimensionsChange()
    {
        base.OnRectTransformDimensionsChange();
        FitTexture();
    }

    private void FitTexture()
    {
        Texture current = texture;
        Rect rect = rectTransform.rect;
        if (current == null || rect.width <= 0f || rect.height <= 0f || current.width <= 0 || current.height <= 0)
        {
            return;
        }
        Rect fitted = Fitted(rect.width / rect.height, (float)current.width / current.height, _topDown);
        if (uvRect != fitted)
        {
            uvRect = fitted;
        }
    }

    internal static Rect Fitted(float place, float picture, bool topDown)
    {
        Rect part = place >= picture ? new Rect(0f, 1f - picture / place, 1f, picture / place) : new Rect(0.5f - 0.5f * place / picture, 0f, place / picture, 1f);
        // The first row of such a picture is its top one.
        return topDown ? new Rect(part.x, 1f - part.y, part.width, -part.height) : part;
    }
}

/// <summary>
/// Shows the pictures of the player's windows to the player's own view alone. The hand held camera, mirrors and every other
/// camera draw the menu without them.
/// </summary>
internal sealed class BasisScreenSharePictureGuard : IDisposable
{
    private static readonly int Tint = Shader.PropertyToID("_Color");

    private readonly List<BasisScreenSharePicture> _pictures;
    private readonly Material _material;
    private bool _ownView, _hooked;

    public Material Material => _material;

    public BasisScreenSharePictureGuard(Material like, List<BasisScreenSharePicture> pictures)
    {
        _pictures = pictures;
        _material = new Material(like) { name = "Share Pictures", hideFlags = HideFlags.HideAndDontSave };
        _material.SetColor(Tint, Color.clear);
    }

    public void SetActive(bool active)
    {
        if (_hooked == active)
        {
            return;
        }
        _hooked = active;
        if (active)
        {
            RenderPipelineManager.beginCameraRendering += Begin;
            RenderPipelineManager.endCameraRendering += End;
            return;
        }
        RenderPipelineManager.beginCameraRendering -= Begin;
        RenderPipelineManager.endCameraRendering -= End;
        _ownView = false;
        Paint(false);
    }

    public void Dispose()
    {
        SetActive(false);
        UnityEngine.Object.Destroy(_material);
    }

    private void Begin(ScriptableRenderContext context, Camera camera)
    {
        bool own = camera == BasisLocalCameraDriver.CameraInstance;
        _ownView |= own;
        Paint(own);
    }

    // Mirrors draw while the player's view has begun already.
    private void End(ScriptableRenderContext context, Camera camera)
    {
        if (camera == BasisLocalCameraDriver.CameraInstance)
        {
            _ownView = false;
        }
        Paint(_ownView);
    }

    private void Paint(bool shown)
    {
        Color tint = shown ? Color.white : Color.clear;
        _material.SetColor(Tint, tint);
        for (int Index = 0; Index < _pictures.Count; Index++)
        {
            BasisScreenSharePicture picture = _pictures[Index];
            if (picture != null && picture.Drawn != null && picture.Drawn != _material)
            {
                picture.Drawn.SetColor(Tint, tint);
            }
        }
    }
}
