// Used only in the temporary Unity project made by animate_cones.py.
using System;
using System.IO;
using System.Globalization;
using Baiyuandian.BounceLight;
using UnityEngine;
using Object = UnityEngine.Object;

public static class ConeFrames
{
    const int WorldSize = 8;
    static readonly Color Ground = new Color32(140, 140, 140, 255);

    public static void Render()
    {
        var gather = new Material(Shader.Find("Hidden/BounceLight2D/BounceGather"));
        var overlay = new Material(Shader.Find("Hidden/BounceLight2D/BounceOverlay"));
        var board = Load("board.png");
        Shader.SetGlobalVector("_BL2D_MainDirection", new Vector2(-1, 1));
        Shader.SetGlobalColor("_BL2D_MainColor", Color.white);
        Shader.SetGlobalFloat("_BL2D_MainIntensity", 1);
        Shader.SetGlobalFloat("_BL2D_FieldOn", 0);
        // The blit quad spans the 2.4-unit crop in the centre of the capture.
        var sizeUV = Vector4.one * (WorldSize / 2.4f);
        var minUV = (Vector4.one - sizeUV) / 2;
        Shader.SetGlobalVector("_BL2D_SceneMin", minUV);
        Shader.SetGlobalVector("_BL2D_SceneSize", sizeUV);
        overlay.SetVector("_LightMin", minUV);
        overlay.SetVector("_LightSize", sizeUV);
        gather.SetVector("_LightMin", Vector4.zero);
        gather.SetVector("_LightSize", Vector4.one);
        gather.SetFloat("_TapAspect", 1);
        gather.SetFloat("_SideAspect", 1);
        overlay.SetColor("_AmbientColor", Ground);
        overlay.SetFloat("_MagnitudeRef", 1);

        foreach (var line in File.ReadLines("frames.txt"))
        {
            var args = line.Split(' ');
            var settings = ScriptableObject.CreateInstance<BounceLightSettings>();
            settings.Reach = 0.75f;
            settings.GatherDownscale = 1;
            // Strengthen the overlay so its effect on the grass is visible.
            settings.ShadowStrength = 1;
            settings.BounceStrength = 0.6f;
            settings.ShadowTint = new Color(0.08f, 0.10f, 0.18f);
            var property = typeof(BounceLightSettings).GetProperty(args[1]);
            property.SetValue(settings, Convert.ChangeType(args[2], property.PropertyType, CultureInfo.InvariantCulture));

            var size = settings.CaptureTexelsPerUnit * WorldSize;
            var capture = Load($"capture-{size}.png");
            var raw = Target(size / settings.GatherDownscale);
            var light = Target(raw.width);
            var frame = Target(board.width);
            Shader.SetGlobalTexture("_BL2D_SceneTex", capture);
            gather.SetFloat("_TapStepScale", settings.Reach / 8 / WorldSize);
            gather.SetFloat("_TapDecay", settings.TapDecay);
            gather.SetFloat("_TapStart", settings.TapStart);
            gather.SetFloat("_MipSpread", Mathf.Min(settings.MipSpread, 4f / 3));
            gather.SetFloat("_ShadowMipSpread", Mathf.Min(settings.ShadowMipSpread, 4f / 3));
            gather.SetFloat("_SecondaryWeight", settings.SecondaryBounceWeight);
            Graphics.Blit(capture, raw, gather, 0);
            Graphics.Blit(raw, light, gather, 1);
            Save(light, args[0] + "-light.png");

            overlay.SetTexture("_LightTex", light);
            overlay.SetColor("_ShadowTint", settings.ShadowTint);
            overlay.SetFloat("_ShadowStrength", settings.ShadowStrength);
            overlay.SetFloat("_BounceStrength", settings.BounceStrength);
            Graphics.Blit(board, frame);
            Graphics.Blit(null, frame, overlay, 0);
            Save(frame, args[0] + "-frame.png");
            foreach (var obj in new Object[] { capture, raw, light, frame, settings })
                Object.DestroyImmediate(obj);
        }
    }

    static RenderTexture Target(int size) => new RenderTexture(size, size, 0, RenderTextureFormat.ARGB32)
    {
        wrapMode = TextureWrapMode.Clamp,
        filterMode = FilterMode.Bilinear
    };

    static Texture2D Load(string path)
    {
        var texture = new Texture2D(2, 2, TextureFormat.RGBA32, true, true)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };
        texture.LoadImage(File.ReadAllBytes(path));
        texture.Apply();
        return texture;
    }

    static void Save(RenderTexture target, string path)
    {
        RenderTexture.active = target;
        var copy = new Texture2D(target.width, target.height, TextureFormat.RGBA32, false, true);
        copy.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
        File.WriteAllBytes(path, copy.EncodeToPNG());
        RenderTexture.active = null;
        Object.DestroyImmediate(copy);
    }
}
