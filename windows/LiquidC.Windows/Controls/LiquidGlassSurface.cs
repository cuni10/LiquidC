using System.Numerics;
using Microsoft.Graphics.Canvas.Effects;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Hosting;

namespace LiquidC.Windows.Controls;

/// <summary>
/// Superficies ópticas Liquid Glass aceleradas en GPU con Microsoft.UI.Composition y Win2D.
/// Combina desenfoque progresivo multi-etapa, realce cromático vía matriz Rec.709,
/// máscara Fresnel radial en perímetro y diagnóstico explícito de compilación de efectos.
/// </summary>
public static class LiquidGlassSurface
{
    private const float Rec709R = 0.2126f;
    private const float Rec709G = 0.7152f;
    private const float Rec709B = 0.0722f;

    private static readonly List<string> Diagnostics = [];
    public static bool HasErrors { get; private set; }
    public static string? LastError { get; private set; }

    /// <summary>
    /// Adjunta desenfoque Liquid Glass progresivo en dos etapas (halo suave + núcleo cristalino saturado)
    /// para bordes superior o inferior de desplazamiento.
    /// </summary>
    public static void AttachProgressiveScrollEdge(FrameworkElement host, bool fromTop)
    {
        try
        {
            Compositor compositor = ElementCompositionPreview.GetElementVisual(host).Compositor;
            ContainerVisual container = compositor.CreateContainerVisual();
            container.RelativeSizeAdjustment = Vector2.One;

            // Etapa 1: transición amplia suave para evitar cortes bruscos al entrar en el borde.
            CompositionEffectBrush softMistBrush = CreateVibrantGlassBrush(
                compositor,
                effectName: fromTop ? "TopEdgeMist" : "BottomEdgeMist",
                blurAmount: 9.0f,
                saturationBoost: 1.48f,
                contrastGain: 1.04f,
                brightnessLift: 0.015f);

            CompositionLinearGradientBrush softMask = compositor.CreateLinearGradientBrush();
            softMask.MappingMode = CompositionMappingMode.Relative;
            softMask.StartPoint = new Vector2(0f, 0f);
            softMask.EndPoint = new Vector2(0f, 1f);
            if (fromTop)
            {
                softMask.ColorStops.Add(compositor.CreateColorGradientStop(0.00f, global::Windows.UI.Color.FromArgb(255, 0, 0, 0)));
                softMask.ColorStops.Add(compositor.CreateColorGradientStop(0.42f, global::Windows.UI.Color.FromArgb(230, 0, 0, 0)));
                softMask.ColorStops.Add(compositor.CreateColorGradientStop(0.76f, global::Windows.UI.Color.FromArgb(120, 0, 0, 0)));
                softMask.ColorStops.Add(compositor.CreateColorGradientStop(1.00f, global::Windows.UI.Color.FromArgb(0, 0, 0, 0)));
            }
            else
            {
                softMask.ColorStops.Add(compositor.CreateColorGradientStop(0.00f, global::Windows.UI.Color.FromArgb(0, 0, 0, 0)));
                softMask.ColorStops.Add(compositor.CreateColorGradientStop(0.24f, global::Windows.UI.Color.FromArgb(120, 0, 0, 0)));
                softMask.ColorStops.Add(compositor.CreateColorGradientStop(0.58f, global::Windows.UI.Color.FromArgb(230, 0, 0, 0)));
                softMask.ColorStops.Add(compositor.CreateColorGradientStop(1.00f, global::Windows.UI.Color.FromArgb(255, 0, 0, 0)));
            }

            SpriteVisual mistSprite = compositor.CreateSpriteVisual();
            mistSprite.RelativeSizeAdjustment = Vector2.One;
            mistSprite.Brush = CreateMaskedBrush(compositor, softMistBrush, softMask);
            container.Children.InsertAtTop(mistSprite);

            // Etapa 2: núcleo profundo cromático de cristal líquido hacia el borde externo.
            CompositionEffectBrush deepCrystalBrush = CreateVibrantGlassBrush(
                compositor,
                effectName: fromTop ? "TopEdgeCrystal" : "BottomEdgeCrystal",
                blurAmount: 24.0f,
                saturationBoost: 1.82f,
                contrastGain: 1.08f,
                brightnessLift: 0.032f);

            CompositionLinearGradientBrush deepMask = compositor.CreateLinearGradientBrush();
            deepMask.MappingMode = CompositionMappingMode.Relative;
            deepMask.StartPoint = new Vector2(0f, 0f);
            deepMask.EndPoint = new Vector2(0f, 1f);
            if (fromTop)
            {
                deepMask.ColorStops.Add(compositor.CreateColorGradientStop(0.00f, global::Windows.UI.Color.FromArgb(255, 0, 0, 0)));
                deepMask.ColorStops.Add(compositor.CreateColorGradientStop(0.38f, global::Windows.UI.Color.FromArgb(235, 0, 0, 0)));
                deepMask.ColorStops.Add(compositor.CreateColorGradientStop(0.68f, global::Windows.UI.Color.FromArgb(90, 0, 0, 0)));
                deepMask.ColorStops.Add(compositor.CreateColorGradientStop(0.92f, global::Windows.UI.Color.FromArgb(0, 0, 0, 0)));
            }
            else
            {
                deepMask.ColorStops.Add(compositor.CreateColorGradientStop(0.08f, global::Windows.UI.Color.FromArgb(0, 0, 0, 0)));
                deepMask.ColorStops.Add(compositor.CreateColorGradientStop(0.32f, global::Windows.UI.Color.FromArgb(90, 0, 0, 0)));
                deepMask.ColorStops.Add(compositor.CreateColorGradientStop(0.62f, global::Windows.UI.Color.FromArgb(235, 0, 0, 0)));
                deepMask.ColorStops.Add(compositor.CreateColorGradientStop(1.00f, global::Windows.UI.Color.FromArgb(255, 0, 0, 0)));
            }

            SpriteVisual crystalSprite = compositor.CreateSpriteVisual();
            crystalSprite.RelativeSizeAdjustment = Vector2.One;
            crystalSprite.Brush = CreateMaskedBrush(compositor, deepCrystalBrush, deepMask);
            container.Children.InsertAtTop(crystalSprite);

            ElementCompositionPreview.SetElementChildVisual(host, container);
            RecordDiag($"{(fromTop ? "TopEdge" : "BottomEdge")}: OK");
        }
        catch (Exception ex)
        {
            RecordError(fromTop ? "TopEdge" : "BottomEdge", ex);
            AttachSimpleFallbackBlur(host, 14.0f);
        }
    }

    /// <summary>
    /// Adjunta lente Liquid Glass vivo recortado en forma de cápsula redondeada sobre el fondo real.
    /// </summary>
    public static void AttachCapsuleGlass(FrameworkElement host, float cornerRadius)
    {
        try
        {
            Compositor compositor = ElementCompositionPreview.GetElementVisual(host).Compositor;
            ContainerVisual container = compositor.CreateContainerVisual();
            container.RelativeSizeAdjustment = Vector2.One;

            CompositionRoundedRectangleGeometry roundedGeo = compositor.CreateRoundedRectangleGeometry();
            roundedGeo.CornerRadius = new Vector2(cornerRadius, cornerRadius);
            container.Clip = compositor.CreateGeometricClip(roundedGeo);

            // Lente central vibrante y luminosa (sin el grano/velo opaco de AcrylicBrush).
            CompositionEffectBrush lensBrush = CreateVibrantGlassBrush(
                compositor,
                effectName: "CapsuleLens",
                blurAmount: 14.0f,
                saturationBoost: 1.78f,
                contrastGain: 1.09f,
                brightnessLift: 0.042f);

            SpriteVisual lensSprite = compositor.CreateSpriteVisual();
            lensSprite.RelativeSizeAdjustment = Vector2.One;
            lensSprite.Brush = lensBrush;
            container.Children.InsertAtTop(lensSprite);

            // Velo cristalino sutil (~15% tinta oscura fría) para legibilidad sobre cualquier tarjeta.
            SpriteVisual tintSprite = compositor.CreateSpriteVisual();
            tintSprite.RelativeSizeAdjustment = Vector2.One;
            tintSprite.Brush = compositor.CreateColorBrush(global::Windows.UI.Color.FromArgb(40, 14, 16, 22));
            container.Children.InsertAtTop(tintSprite);

            BindClipSize(host, roundedGeo);
            ElementCompositionPreview.SetElementChildVisual(host, container);
            RecordDiag("TopPillCapsule: OK");
        }
        catch (Exception ex)
        {
            RecordError("TopPillCapsule", ex);
            AttachSimpleFallbackBlur(host, 12.0f);
        }
    }

    /// <summary>
    /// Adjunta lente Liquid Glass circular con núcleo cristalino y aro Fresnel cromático en perímetro.
    /// </summary>
    public static void AttachCircleNeonGlass(FrameworkElement host)
    {
        try
        {
            Compositor compositor = ElementCompositionPreview.GetElementVisual(host).Compositor;
            ContainerVisual container = compositor.CreateContainerVisual();
            container.RelativeSizeAdjustment = Vector2.One;

            CompositionEllipseGeometry circleGeo = compositor.CreateEllipseGeometry();
            container.Clip = compositor.CreateGeometricClip(circleGeo);

            // Capa 1: núcleo óptico desenfocado y vibrante.
            CompositionEffectBrush coreBrush = CreateVibrantGlassBrush(
                compositor,
                effectName: "CircleCore",
                blurAmount: 12.0f,
                saturationBoost: 1.85f,
                contrastGain: 1.10f,
                brightnessLift: 0.045f);

            SpriteVisual coreSprite = compositor.CreateSpriteVisual();
            coreSprite.RelativeSizeAdjustment = Vector2.One;
            coreSprite.Brush = coreBrush;
            container.Children.InsertAtTop(coreSprite);

            // Capa 2: anillo cáustico Fresnel perimetral (menor blur + alta saturación y luminosidad en bordes curvos).
            CompositionEffectBrush rimCausticBrush = CreateVibrantGlassBrush(
                compositor,
                effectName: "CircleFresnelRim",
                blurAmount: 4.5f,
                saturationBoost: 2.15f,
                contrastGain: 1.15f,
                brightnessLift: 0.095f);

            CompositionRadialGradientBrush rimMask = compositor.CreateRadialGradientBrush();
            rimMask.MappingMode = CompositionMappingMode.Relative;
            rimMask.EllipseCenter = new Vector2(0.5f, 0.5f);
            rimMask.EllipseRadius = new Vector2(0.5f, 0.5f);
            rimMask.ColorStops.Add(compositor.CreateColorGradientStop(0.00f, global::Windows.UI.Color.FromArgb(0, 0, 0, 0)));
            rimMask.ColorStops.Add(compositor.CreateColorGradientStop(0.62f, global::Windows.UI.Color.FromArgb(0, 0, 0, 0)));
            rimMask.ColorStops.Add(compositor.CreateColorGradientStop(0.84f, global::Windows.UI.Color.FromArgb(185, 0, 0, 0)));
            rimMask.ColorStops.Add(compositor.CreateColorGradientStop(1.00f, global::Windows.UI.Color.FromArgb(245, 0, 0, 0)));

            SpriteVisual rimSprite = compositor.CreateSpriteVisual();
            rimSprite.RelativeSizeAdjustment = Vector2.One;
            rimSprite.Brush = CreateMaskedBrush(compositor, rimCausticBrush, rimMask);
            container.Children.InsertAtTop(rimSprite);

            BindCircleClipSize(host, circleGeo);
            ElementCompositionPreview.SetElementChildVisual(host, container);
            RecordDiag("TopPlusCircle: OK");
        }
        catch (Exception ex)
        {
            RecordError("TopPlusCircle", ex);
            AttachSimpleFallbackBlur(host, 10.0f);
        }
    }

    public static void FlushDiagnosticLog()
    {
        try
        {
            string dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "LiquidC");
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "liquidglass_diag.log");
            string content = $"timestamp={DateTimeOffset.Now:O} hasErrors={HasErrors} lastError={LastError ?? "none"}\n" +
                             string.Join(" | ", Diagnostics);
            File.WriteAllText(path, content);
        }
        catch
        {
        }
    }

    private static CompositionEffectBrush CreateVibrantGlassBrush(
        Compositor compositor,
        string effectName,
        float blurAmount,
        float saturationBoost,
        float contrastGain,
        float brightnessLift)
    {
        var blur = new GaussianBlurEffect
        {
            Name = effectName + "_Blur",
            BlurAmount = blurAmount,
            BorderMode = EffectBorderMode.Soft,
            Optimization = EffectOptimization.Balanced,
            Source = new CompositionEffectSourceParameter("backdrop")
        };

        var matrixEffect = new ColorMatrixEffect
        {
            Name = effectName + "_Matrix",
            ClampOutput = true,
            ColorMatrix = BuildVibrancyMatrix(saturationBoost, contrastGain, brightnessLift),
            Source = blur
        };

        CompositionEffectFactory factory = compositor.CreateEffectFactory(matrixEffect);
        CompositionEffectBrush brush = factory.CreateBrush();
        CompositionBackdropBrush backdrop = compositor.CreateBackdropBrush();
        brush.SetSourceParameter("backdrop", backdrop);
        return brush;
    }

    private static Matrix5x4 BuildVibrancyMatrix(float saturation, float contrastGain, float brightnessLift)
    {
        float sr = (1.0f - saturation) * Rec709R * contrastGain;
        float sg = (1.0f - saturation) * Rec709G * contrastGain;
        float sb = (1.0f - saturation) * Rec709B * contrastGain;

        return new Matrix5x4
        {
            M11 = sr + (saturation * contrastGain),
            M12 = sr,
            M13 = sr,
            M14 = 0f,

            M21 = sg,
            M22 = sg + (saturation * contrastGain),
            M23 = sg,
            M24 = 0f,

            M31 = sb,
            M32 = sb,
            M33 = sb + (saturation * contrastGain),
            M34 = 0f,

            M41 = 0f,
            M42 = 0f,
            M43 = 0f,
            M44 = 1f,

            M51 = brightnessLift,
            M52 = brightnessLift,
            M53 = brightnessLift,
            M54 = 0f
        };
    }

    private static CompositionMaskBrush CreateMaskedBrush(
        Compositor compositor,
        CompositionBrush source,
        CompositionBrush mask)
    {
        CompositionMaskBrush maskBrush = compositor.CreateMaskBrush();
        maskBrush.Source = source;
        maskBrush.Mask = mask;
        return maskBrush;
    }

    private static void BindClipSize(FrameworkElement host, CompositionRoundedRectangleGeometry geometry)
    {
        Vector2 last = new(-1f, -1f);

        void Apply()
        {
            float w = (float)host.ActualWidth;
            float h = (float)host.ActualHeight;
            if (w <= 0f || h <= 0f) return;
            if (Math.Abs(w - last.X) < 0.25f && Math.Abs(h - last.Y) < 0.25f) return;
            last = new Vector2(w, h);
            geometry.Size = last;
        }

        Apply();
        host.SizeChanged += (_, _) => Apply();
    }

    private static void BindCircleClipSize(FrameworkElement host, CompositionEllipseGeometry geometry)
    {
        Vector2 last = new(-1f, -1f);

        void Apply()
        {
            float w = (float)host.ActualWidth;
            float h = (float)host.ActualHeight;
            if (w <= 0f || h <= 0f) return;
            if (Math.Abs(w - last.X) < 0.25f && Math.Abs(h - last.Y) < 0.25f) return;
            last = new Vector2(w, h);
            geometry.Center = new Vector2(w * 0.5f, h * 0.5f);
            geometry.Radius = new Vector2(w * 0.5f, h * 0.5f);
        }

        Apply();
        host.SizeChanged += (_, _) => Apply();
    }

    private static void AttachSimpleFallbackBlur(FrameworkElement host, float blurAmount)
    {
        try
        {
            Compositor compositor = ElementCompositionPreview.GetElementVisual(host).Compositor;
            var blur = new GaussianBlurEffect
            {
                Name = "FallbackBlur",
                BlurAmount = blurAmount,
                BorderMode = EffectBorderMode.Soft,
                Source = new CompositionEffectSourceParameter("backdrop")
            };
            CompositionEffectFactory factory = compositor.CreateEffectFactory(blur);
            CompositionEffectBrush brush = factory.CreateBrush();
            brush.SetSourceParameter("backdrop", compositor.CreateBackdropBrush());

            SpriteVisual sprite = compositor.CreateSpriteVisual();
            sprite.RelativeSizeAdjustment = Vector2.One;
            sprite.Brush = brush;
            ElementCompositionPreview.SetElementChildVisual(host, sprite);
        }
        catch
        {
        }
    }

    private static void RecordDiag(string entry)
    {
        Diagnostics.Add(entry);
    }

    private static void RecordError(string stage, Exception ex)
    {
        HasErrors = true;
        LastError = $"{stage}: {ex.GetType().Name} - {ex.Message}";
        Diagnostics.Add($"{stage}: ERR({ex.GetType().Name})");
    }
}
