using System.Numerics;
using Microsoft.Graphics.Canvas.Effects;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Hosting;

namespace LiquidC.Windows.Controls;

/// <summary>
/// Superficies ópticas Liquid Glass aceleradas en GPU con Microsoft.UI.Composition y Win2D.
/// Usa curvas suavizadas tipo coseno (17 paradas) para evitar escalonado de bandas en bordes,
/// lente Fresnel perimetral en cápsulas y orbes, y diagnóstico explícito de compilación de efectos.
/// </summary>
public static class LiquidGlassSurface
{
    private const float Rec709R = 0.2126f;
    private const float Rec709G = 0.7152f;
    private const float Rec709B = 0.0722f;
    private const int SmoothGradientSteps = 16;

    private static readonly List<string> Diagnostics = [];
    public static bool HasErrors { get; private set; }
    public static string? LastError { get; private set; }

    /// <summary>
    /// Aplica o actualiza desenfoque GPU dinámico (0..44 px) directamente sobre la capa del wallpaper.
    /// </summary>
    public static void UpdateWallpaperBlur(FrameworkElement host, float blurAmount)
    {
        try
        {
            float clamped = Math.Clamp(blurAmount, 0f, 44f);
            if (clamped < 0.25f)
            {
                ElementCompositionPreview.SetElementChildVisual(host, null);
                return;
            }

            if (ElementCompositionPreview.GetElementChildVisual(host) is SpriteVisual existingVisual &&
                existingVisual.Brush is CompositionEffectBrush existingBrush)
            {
                existingBrush.Properties.InsertScalar("WallpaperBlur.BlurAmount", clamped);
                return;
            }

            Compositor compositor = ElementCompositionPreview.GetElementVisual(host).Compositor;
            var blur = new GaussianBlurEffect
            {
                Name = "WallpaperBlur",
                BlurAmount = clamped,
                BorderMode = EffectBorderMode.Hard,
                Optimization = EffectOptimization.Balanced,
                Source = new CompositionEffectSourceParameter("backdrop")
            };

            CompositionEffectFactory factory = compositor.CreateEffectFactory(blur, ["WallpaperBlur.BlurAmount"]);
            CompositionEffectBrush brush = factory.CreateBrush();
            brush.SetSourceParameter("backdrop", compositor.CreateBackdropBrush());

            SpriteVisual sprite = compositor.CreateSpriteVisual();
            sprite.RelativeSizeAdjustment = Vector2.One;
            sprite.Brush = brush;
            ElementCompositionPreview.SetElementChildVisual(host, sprite);
        }
        catch (Exception ex)
        {
            RecordError("WallpaperBlur", ex);
        }
    }

    /// <summary>
    /// Adjunta desenfoque Liquid Glass extendido con meseta tras la barra superior e inferior al hacer scroll,
    /// replicando el acabado suave y uniforme de los menús modales.
    /// </summary>
    public static void AttachProgressiveScrollEdge(FrameworkElement host, bool fromTop)
        => AttachScrollEdgeCore(
            host,
            fromTop,
            effectName: fromTop ? "TopEdgeGlass" : "BottomEdgeGlass",
            diagName: fromTop ? "TopEdge" : "BottomEdge",
            blurAmount: 18.0f,
            saturationBoost: 1.40f,
            tintAlpha: (byte)(fromTop ? 132 : 118),
            r: 13,
            g: 14,
            b: 18,
            plateauFraction: fromTop ? 0.56f : 0.36f);

    /// <summary>
    /// Adjunta desenfoque suave extendido superior e inferior para el ScrollViewer de los modales Ajustes y Archivadas,
    /// con meseta completa tras título y botones para evitar texto nítido cruzado.
    /// </summary>
    public static void AttachModalScrollEdge(FrameworkElement host, bool fromTop)
        => AttachScrollEdgeCore(
            host,
            fromTop,
            effectName: fromTop ? "ModalTopEdgeGlass" : "ModalBottomEdgeGlass",
            diagName: fromTop ? "ModalTopEdge" : "ModalBottomEdge",
            blurAmount: 18.0f,
            saturationBoost: 1.35f,
            tintAlpha: (byte)(fromTop ? 148 : 120),
            r: 16,
            g: 18,
            b: 24,
            plateauFraction: fromTop ? 0.62f : 0.36f);

    /// <summary>
    /// Recorta cualquier contenedor XAML a las esquinas redondeadas indicadas usando Composition GPU.
    /// </summary>
    public static void AttachRoundedClip(FrameworkElement host, float cornerRadius)
    {
        try
        {
            Visual visual = ElementCompositionPreview.GetElementVisual(host);
            Compositor compositor = visual.Compositor;
            CompositionRoundedRectangleGeometry roundedGeo = compositor.CreateRoundedRectangleGeometry();
            roundedGeo.CornerRadius = new Vector2(cornerRadius, cornerRadius);
            visual.Clip = compositor.CreateGeometricClip(roundedGeo);
            BindRoundedClipSize(host, roundedGeo);
            RecordDiag("ModalClip: OK");
        }
        catch (Exception ex)
        {
            RecordError("ModalClip", ex);
        }
    }

    private static void AttachScrollEdgeCore(
        FrameworkElement host,
        bool fromTop,
        string effectName,
        string diagName,
        float blurAmount,
        float saturationBoost,
        byte tintAlpha,
        byte r,
        byte g,
        byte b,
        float plateauFraction = 0.0f)
    {
        try
        {
            Compositor compositor = ElementCompositionPreview.GetElementVisual(host).Compositor;
            ContainerVisual container = compositor.CreateContainerVisual();
            container.RelativeSizeAdjustment = Vector2.One;

            // Un solo pase limpio de desenfoque + saturación sutil (brightnessLift = 0 para cero salto de luminancia).
            CompositionEffectBrush glassBrush = CreateVibrantGlassBrush(
                compositor,
                effectName: effectName,
                blurAmount: blurAmount,
                saturationBoost: saturationBoost,
                contrastGain: 1.00f,
                brightnessLift: 0.0f);

            CompositionLinearGradientBrush smoothMask = CreateCosineVerticalBrush(
                compositor,
                fromTop: fromTop,
                maxAlpha: 255,
                r: 0,
                g: 0,
                b: 0,
                plateauFraction: plateauFraction);

            SpriteVisual blurSprite = compositor.CreateSpriteVisual();
            blurSprite.RelativeSizeAdjustment = Vector2.One;
            blurSprite.Brush = CreateMaskedBrush(compositor, glassBrush, smoothMask);
            container.Children.InsertAtTop(blurSprite);

            // Tinte atmosférico muy suave con la misma curva coseno continua (sin niebla blanca ni líneas escalonadas).
            CompositionLinearGradientBrush tintGradient = CreateCosineVerticalBrush(
                compositor,
                fromTop: fromTop,
                maxAlpha: tintAlpha,
                r: r,
                g: g,
                b: b,
                plateauFraction: plateauFraction);

            SpriteVisual tintSprite = compositor.CreateSpriteVisual();
            tintSprite.RelativeSizeAdjustment = Vector2.One;
            tintSprite.Brush = tintGradient;
            container.Children.InsertAtTop(tintSprite);

            ElementCompositionPreview.SetElementChildVisual(host, container);
            RecordDiag($"{diagName}: OK");
        }
        catch (Exception ex)
        {
            RecordError(diagName, ex);
            AttachSimpleFallbackBlur(host, blurAmount);
        }
    }

    /// <summary>
    /// Adjunta lente Liquid Glass plano y traslúcido para la cápsula superior, optimizado para
    /// dejar pasar luz y color sobre la meseta desenfocada superior.
    /// </summary>
    public static void AttachCapsuleGlass(FrameworkElement host, float cornerRadius, string? diagName = "TopPillCapsule")
        => AttachRoundedGlassCore(
            host,
            cornerRadius,
            effectName: "CapsuleFlatGlass",
            diagName: diagName,
            blurAmount: 5.5f,
            saturationBoost: 1.80f,
            tintAlpha: 10,
            contrastGain: 1.06f,
            brightnessLift: 0.024f);

    /// <summary>
    /// Adjunta lente Liquid Glass traslúcido de alta claridad para botones flotantes sobre bordes oscuros
    /// (Cancelar / Guardar / Cerrar), dejando pasar luz y formas del contenido al hacer scroll.
    /// </summary>
    public static void AttachModalActionPillGlass(FrameworkElement host, float cornerRadius)
        => AttachRoundedGlassCore(
            host,
            cornerRadius,
            effectName: "ModalPillGlass",
            diagName: null,
            blurAmount: 5.5f,
            saturationBoost: 1.85f,
            tintAlpha: 8,
            contrastGain: 1.06f,
            brightnessLift: 0.028f);

    /// <summary>
    /// Adjunta lente Liquid Glass traslúcido moderado para el panel vertical de categorías izquierdo.
    /// </summary>
    public static void AttachLeftRailGlass(FrameworkElement host, float cornerRadius)
        => AttachRoundedGlassCore(
            host,
            cornerRadius,
            effectName: "LeftRailGlass",
            diagName: "LeftRailPill",
            blurAmount: 8.0f,
            saturationBoost: 1.55f,
            tintAlpha: 26,
            contrastGain: 1.04f,
            brightnessLift: 0.016f);

    /// <summary>
    /// Adjunta superficie Liquid Glass en toda la ventana para la cortina de desbloqueo inicial.
    /// </summary>
    public static void AttachStartupLoadingGlass(FrameworkElement host)
    {
        try
        {
            Compositor compositor = ElementCompositionPreview.GetElementVisual(host).Compositor;
            ContainerVisual container = compositor.CreateContainerVisual();
            container.RelativeSizeAdjustment = Vector2.One;

            CompositionEffectBrush coreBrush = CreateVibrantGlassBrush(
                compositor,
                effectName: "StartupLiquidGlass",
                blurAmount: 26.0f,
                saturationBoost: 1.45f,
                contrastGain: 1.02f,
                brightnessLift: 0.008f);

            SpriteVisual coreSprite = compositor.CreateSpriteVisual();
            coreSprite.RelativeSizeAdjustment = Vector2.One;
            coreSprite.Brush = coreBrush;
            container.Children.InsertAtTop(coreSprite);

            SpriteVisual tintSprite = compositor.CreateSpriteVisual();
            tintSprite.RelativeSizeAdjustment = Vector2.One;
            tintSprite.Brush = compositor.CreateColorBrush(global::Windows.UI.Color.FromArgb(148, 13, 14, 18));
            container.Children.InsertAtTop(tintSprite);

            ElementCompositionPreview.SetElementChildVisual(host, container);
            RecordDiag("StartupGlass: OK");
        }
        catch (Exception ex)
        {
            RecordError("StartupGlass", ex);
            AttachSimpleFallbackBlur(host, 20.0f);
        }
    }

    /// <summary>
    /// Adjunta superficie Liquid Glass amplia para ventanas modales (Ajustes y Archivadas)
    /// con desenfoque profundo y velo ahumado que mantiene legibilidad sin romper la estética.
    /// </summary>
    public static void AttachModalGlass(FrameworkElement host, float cornerRadius)
        => AttachRoundedGlassCore(
            host,
            cornerRadius,
            effectName: "ModalLiquidGlass",
            diagName: "ModalCardGlass",
            blurAmount: 22.0f,
            saturationBoost: 1.45f,
            tintAlpha: 148);

    /// <summary>
    /// Adjunta superficie Liquid Glass proporcionada y limpia para el visor lateral de lectura Markdown.
    /// </summary>
    public static void AttachInspectorGlass(FrameworkElement host, float cornerRadius)
        => AttachRoundedGlassCore(
            host,
            cornerRadius,
            effectName: "InspectorLiquidGlass",
            diagName: "InspectorGlass",
            blurAmount: 18.0f,
            saturationBoost: 1.48f,
            tintAlpha: 120,
            contrastGain: 1.03f,
            brightnessLift: 0.010f);

    private static void AttachRoundedGlassCore(
        FrameworkElement host,
        float cornerRadius,
        string effectName,
        string? diagName,
        float blurAmount,
        float saturationBoost,
        byte tintAlpha,
        float contrastGain = 1.00f,
        float brightnessLift = 0.0f)
    {
        try
        {
            Compositor compositor = ElementCompositionPreview.GetElementVisual(host).Compositor;
            ContainerVisual container = compositor.CreateContainerVisual();
            container.RelativeSizeAdjustment = Vector2.One;

            CompositionRoundedRectangleGeometry roundedGeo = compositor.CreateRoundedRectangleGeometry();
            roundedGeo.CornerRadius = new Vector2(cornerRadius, cornerRadius);
            container.Clip = compositor.CreateGeometricClip(roundedGeo);

            CompositionEffectBrush coreBrush = CreateVibrantGlassBrush(
                compositor,
                effectName: effectName,
                blurAmount: blurAmount,
                saturationBoost: saturationBoost,
                contrastGain: contrastGain,
                brightnessLift: brightnessLift);

            SpriteVisual coreSprite = compositor.CreateSpriteVisual();
            coreSprite.RelativeSizeAdjustment = Vector2.One;
            coreSprite.Brush = coreBrush;
            container.Children.InsertAtTop(coreSprite);

            SpriteVisual tintSprite = compositor.CreateSpriteVisual();
            tintSprite.RelativeSizeAdjustment = Vector2.One;
            tintSprite.Brush = compositor.CreateColorBrush(global::Windows.UI.Color.FromArgb(tintAlpha, 16, 18, 24));
            container.Children.InsertAtTop(tintSprite);

            BindRoundedClipSize(host, roundedGeo);

            ElementCompositionPreview.SetElementChildVisual(host, container);
            if (!string.IsNullOrEmpty(diagName))
            {
                RecordDiag($"{diagName}: OK");
            }
        }
        catch (Exception ex)
        {
            if (!string.IsNullOrEmpty(diagName))
            {
                RecordError(diagName, ex);
            }
            AttachSimpleFallbackBlur(host, blurAmount);
        }
    }

    private static void BindRoundedClipSize(FrameworkElement host, CompositionRoundedRectangleGeometry geometry)
    {
        Vector2 lastSize = new(-1f, -1f);
        void UpdateBoundsSize()
        {
            float w = (float)host.ActualWidth;
            float h = (float)host.ActualHeight;
            if (w <= 4f || h <= 4f) return;
            if (Math.Abs(w - lastSize.X) < 0.25f && Math.Abs(h - lastSize.Y) < 0.25f) return;
            lastSize = new Vector2(w, h);
            geometry.Size = lastSize;
        }

        UpdateBoundsSize();
        host.SizeChanged += (_, _) => UpdateBoundsSize();
    }

    /// <summary>
    /// Adjunta lente Liquid Glass circular compacto con sutil borde óptico Fresnel interno.
    /// </summary>
    public static void AttachCircleNeonGlass(
        FrameworkElement host,
        string? diagName = "TopPlusCircle",
        float coreBlur = 12.0f,
        float coreLift = 0.005f)
    {
        try
        {
            Compositor compositor = ElementCompositionPreview.GetElementVisual(host).Compositor;
            ContainerVisual container = compositor.CreateContainerVisual();
            container.RelativeSizeAdjustment = Vector2.One;

            CompositionEllipseGeometry circleGeo = compositor.CreateEllipseGeometry();
            container.Clip = compositor.CreateGeometricClip(circleGeo);

            CompositionEffectBrush coreBrush = CreateVibrantGlassBrush(
                compositor,
                effectName: "CircleCore",
                blurAmount: coreBlur,
                saturationBoost: 1.75f,
                contrastGain: 1.04f,
                brightnessLift: coreLift);

            SpriteVisual coreSprite = compositor.CreateSpriteVisual();
            coreSprite.RelativeSizeAdjustment = Vector2.One;
            coreSprite.Brush = coreBrush;
            container.Children.InsertAtTop(coreSprite);

            // Brillo perimetral interno muy contenido para dar volumen de gota sin aura externa.
            CompositionEffectBrush rimCausticBrush = CreateVibrantGlassBrush(
                compositor,
                effectName: "CircleFresnelRim",
                blurAmount: 6.0f,
                saturationBoost: 1.85f,
                contrastGain: 1.05f,
                brightnessLift: 0.022f);

            CompositionRadialGradientBrush rimMask = compositor.CreateRadialGradientBrush();
            rimMask.MappingMode = CompositionMappingMode.Relative;
            rimMask.EllipseCenter = new Vector2(0.5f, 0.5f);
            rimMask.EllipseRadius = new Vector2(0.5f, 0.5f);
            rimMask.ColorStops.Add(compositor.CreateColorGradientStop(0.00f, global::Windows.UI.Color.FromArgb(0, 0, 0, 0)));
            rimMask.ColorStops.Add(compositor.CreateColorGradientStop(0.68f, global::Windows.UI.Color.FromArgb(0, 0, 0, 0)));
            rimMask.ColorStops.Add(compositor.CreateColorGradientStop(0.88f, global::Windows.UI.Color.FromArgb(80, 0, 0, 0)));
            rimMask.ColorStops.Add(compositor.CreateColorGradientStop(1.00f, global::Windows.UI.Color.FromArgb(120, 0, 0, 0)));

            SpriteVisual rimSprite = compositor.CreateSpriteVisual();
            rimSprite.RelativeSizeAdjustment = Vector2.One;
            rimSprite.Brush = CreateMaskedBrush(compositor, rimCausticBrush, rimMask);
            container.Children.InsertAtTop(rimSprite);

            BindCircleClipSize(host, circleGeo);
            ElementCompositionPreview.SetElementChildVisual(host, container);
            if (!string.IsNullOrEmpty(diagName))
            {
                RecordDiag($"{diagName}: OK");
            }
        }
        catch (Exception ex)
        {
            if (!string.IsNullOrEmpty(diagName))
            {
                RecordError(diagName, ex);
            }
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

    private static CompositionLinearGradientBrush CreateCosineVerticalBrush(
        Compositor compositor,
        bool fromTop,
        byte maxAlpha,
        byte r,
        byte g,
        byte b,
        float plateauFraction = 0.0f)
    {
        CompositionLinearGradientBrush gradient = compositor.CreateLinearGradientBrush();
        gradient.MappingMode = CompositionMappingMode.Relative;
        gradient.StartPoint = new Vector2(0f, 0f);
        gradient.EndPoint = new Vector2(0f, 1f);

        float plateau = Math.Clamp(plateauFraction, 0.0f, 0.85f);
        for (int i = 0; i <= SmoothGradientSteps; i++)
        {
            float t = (float)i / SmoothGradientSteps;
            float dist = fromTop ? t : (1.0f - t);
            double w;
            if (dist <= plateau)
            {
                w = 1.0;
            }
            else
            {
                double u = (dist - plateau) / (1.0 - plateau);
                w = 0.5 * (1.0 + Math.Cos(Math.PI * u));
            }
            byte a = (byte)Math.Clamp(Math.Round(maxAlpha * w), 0, 255);
            gradient.ColorStops.Add(
                compositor.CreateColorGradientStop(t, global::Windows.UI.Color.FromArgb(a, r, g, b)));
        }

        return gradient;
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

    internal static void RecordDiag(string entry)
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
