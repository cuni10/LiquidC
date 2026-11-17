# Guía Simple: Efecto Liquid Glass y Desenfoque de Scroll en WinUI 3 (C#)

Esta guía resume la receta exacta usada en `LiquidC.Windows` ([LiquidGlassSurface.cs](LiquidC.Windows/Controls/LiquidGlassSurface.cs)) para lograr bordes de scroll suaves sin bandas escalonadas y botones/modales estilo **Liquid Glass** con GPU nativa (`Microsoft.UI.Composition` + `Win2D`), sin hooks privados ni dependencias externas frágiles.

---

## 1. Requisitos

En el `.csproj` de WinUI 3 solo hace falta Win2D:

```xml
<PackageReference Include="Microsoft.Graphics.Win2D" Version="1.3.2" />
```

> **Por qué no usar `AcrylicBrush` ni `SaturationEffect`:**
> - `AcrylicBrush` agrega ruido/grano y un velo mate que apaga los colores detrás.
> - `SaturationEffect.Saturation` en Direct2D/Win2D solo llega hasta `1.0` (`>1.0` no aumenta vitalidad). Para subir saturación real (`1.35x`–`1.85x`) y contraste/brillo sin errores en compositor, se usa `GaussianBlurEffect` encadenado a `ColorMatrixEffect` (matriz Rec.709).
> - `DisplacementMapEffect` está marcado `[NoComposition]` y falla en `Compositor.CreateEffectFactory`.

---

## 2. Arquitectura de Capas XAML (Orden Z)

Para que el desenfoque nunca se corte en barras laterales, scrollbars ni esquinas redondeadas:

1. **Fondo (Z=0):** `ScrollViewer` ocupando el **100% del alto y ancho** del contenedor. Su contenido interno lleva `Padding` superior e inferior para descansar limpio cuando no hay scroll.
2. **Bordes desenfocados (Z=1):** Dos `<Border>` vacíos (`IsHitTestVisible="False"`), uno arriba y otro abajo, con `Margin="0"` cubriendo todo el ancho (incluyendo detrás de la barra lateral).
   - Si el contenedor tiene esquinas redondeadas (ej. un modal con `CornerRadius="24"`), el grupo `ScrollViewer + EdgeHosts` se envuelve en un `<Grid>` recortado por GPU con `CompositionRoundedRectangleGeometry`.
3. **Controles flotantes (Z=2):** Encabezados, títulos y botones Liquid Glass encima de los bordes desenfocados.

```xml
<Grid>
    <!-- 1. Contenido scrollable completo -->
    <ScrollViewer Padding="0">
        <StackPanel Padding="24,108,24,78">
            <!-- Tus tarjetas -->
        </StackPanel>
    </ScrollViewer>

    <!-- 2. Desenfoque superior e inferior en todo el ancho -->
    <Border x:Name="TopEdgeBlurHost" VerticalAlignment="Top" Height="122" IsHitTestVisible="False" />
    <Border x:Name="BottomEdgeBlurHost" VerticalAlignment="Bottom" Height="88" IsHitTestVisible="False" />

    <!-- 3. Botones flotantes encima -->
    <Grid VerticalAlignment="Top" Padding="24,38,24,0">
        <!-- Botones Liquid Glass -->
    </Grid>
</Grid>
```

---

## 3. Reglas Clave para Evitar Artefactos Visuales

| Problema común | Causa | Solución usada |
| :--- | :--- | :--- |
| **Líneas o franjas escalonadas (Mach bands)** | Gradientes lineales con 3–4 paradas (`0.0 -> 0.5 -> 1.0`) o múltiples velos blancos superpuestos. | Curva coseno de **17 paradas** (`0.5 * (1 + cos(pi * u))`) cuya derivada es `0` en ambos extremos. |
| **Texto nítido cruzando títulos y botones** | El gradiente empieza a caer desde el píxel `0` (`50%` de opacidad justo sobre el título). | Agregar una **meseta (`plateauFraction`)**: `100%` sólido en los primeros `45%–56%` de altura (detrás de título/botones) y caída coseno suave después. |
| **Botones flotantes opacos / estáticos sobre el borde** | Poner `Blur 10+` y tinta oscura encima de un borde que ya tiene `Blur 18` borra todo contraste trasero. | Sobre bordes ya desenfocados, el botón usa **menos blur (`5.5f`)**, **mayor saturación (`1.80–1.85f`)**, **realce lumínico (`+0.024` a `+0.028`)** y **tinta mínima (`Alpha 8–10`)**. |
| **Cambio de tono / flash al abrir modales** | Animar `Opacity` de `0 -> 1` sobre un contenedor que tiene `CompositionBackdropBrush`. | Mostrar directo a `Opacity = 1` y ejecutar `UpdateLayout()` antes del primer frame (o animar solo texto, nunca el `BackdropBrush`). |
| **Relleno desfasado del borde en íconos/casillas** | Dos `<Rectangle>` o `<Ellipse>` separados (`Fill` en `0` y `Stroke` con `Margin="0.5"`) + `UseLayoutRounding="True"`. | Dibujar `Fill` y `Stroke` en **un solo `<Rectangle>`/`<Ellipse>`** con `UseLayoutRounding="False"`. |

---

## 4. Parámetros Exactos Usados

- **Bordes de scroll ventana principal (`Main`):**
  - Arriba: `Height="122"`, `BlurAmount = 18.0f`, `Saturation = 1.40f`, `tintAlpha = 132`, `plateauFraction = 0.56f`.
  - Abajo: `Height="88"`, `BlurAmount = 18.0f`, `Saturation = 1.40f`, `tintAlpha = 118`, `plateauFraction = 0.36f`.
- **Bordes de scroll en modales (`Ajustes` / `Archivadas`):**
  - Arriba: `Height="116"` / Abajo: `Height="108"`, `BlurAmount = 18.0f`, `Saturation = 1.35f`, `tintAlpha = 145`, `plateauFraction = 0.45f` (se ocultan si `ScrollableHeight <= 1.0`).
- **Botón píldora flotante sobre borde (`Hoy / Ayer`, `Cancelar`, `Guardar`, `Cerrar`):**
  - `BlurAmount = 5.5f`, `Saturation = 1.80–1.85f`, `Contrast = 1.06f`, `BrightnessLift = +0.024..0.028f`, `tintAlpha = 8–10`, recorte GPU `CompositionRoundedRectangleGeometry`.
- **Panel modal base (`LiquidModalCard`):**
  - `BlurAmount = 22.0f`, `Saturation = 1.45f`, `tintAlpha = 148`, `CornerRadius = 24`.

---

## 5. Código Mínimo Reutilizable (C#)

```csharp
using System.Numerics;
using Microsoft.Graphics.Canvas.Effects;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Hosting;

public static class SimpleLiquidGlass
{
    public static void AttachEdgeBlur(FrameworkElement host, bool fromTop,
        float blur = 18f, float saturation = 1.4f, byte tintAlpha = 132, float plateau = 0.56f)
    {
        Compositor c = ElementCompositionPreview.GetElementVisual(host).Compositor;
        ContainerVisual root = c.CreateContainerVisual();
        root.RelativeSizeAdjustment = Vector2.One;

        var effect = new ColorMatrixEffect
        {
            ClampOutput = true,
            ColorMatrix = SaturationMatrix(saturation, contrastGain: 1f, brightnessLift: 0f),
            Source = new GaussianBlurEffect
            {
                BlurAmount = blur,
                BorderMode = EffectBorderMode.Soft,
                Source = new CompositionEffectSourceParameter("backdrop")
            }
        };

        CompositionEffectBrush glass = c.CreateEffectFactory(effect).CreateBrush();
        glass.SetSourceParameter("backdrop", c.CreateBackdropBrush());

        CompositionMaskBrush masked = c.CreateMaskBrush();
        masked.Source = glass;
        masked.Mask = CosineGradient(c, fromTop, maxAlpha: 255, 0, 0, 0, plateau);

        SpriteVisual blurVisual = c.CreateSpriteVisual();
        blurVisual.RelativeSizeAdjustment = Vector2.One;
        blurVisual.Brush = masked;
        root.Children.InsertAtTop(blurVisual);

        SpriteVisual tintVisual = c.CreateSpriteVisual();
        tintVisual.RelativeSizeAdjustment = Vector2.One;
        tintVisual.Brush = CosineGradient(c, fromTop, tintAlpha, 13, 14, 18, plateau);
        root.Children.InsertAtTop(tintVisual);

        ElementCompositionPreview.SetElementChildVisual(host, root);
    }

    public static void AttachFloatingButtonGlass(FrameworkElement host, float cornerRadius)
    {
        Compositor c = ElementCompositionPreview.GetElementVisual(host).Compositor;
        ContainerVisual root = c.CreateContainerVisual();
        root.RelativeSizeAdjustment = Vector2.One;

        CompositionRoundedRectangleGeometry geo = c.CreateRoundedRectangleGeometry();
        geo.CornerRadius = new Vector2(cornerRadius, cornerRadius);
        root.Clip = c.CreateGeometricClip(geo);

        var effect = new ColorMatrixEffect
        {
            ClampOutput = true,
            ColorMatrix = SaturationMatrix(1.85f, contrastGain: 1.06f, brightnessLift: 0.028f),
            Source = new GaussianBlurEffect
            {
                BlurAmount = 5.5f,
                BorderMode = EffectBorderMode.Soft,
                Source = new CompositionEffectSourceParameter("backdrop")
            }
        };

        CompositionEffectBrush glass = c.CreateEffectFactory(effect).CreateBrush();
        glass.SetSourceParameter("backdrop", c.CreateBackdropBrush());

        SpriteVisual lens = c.CreateSpriteVisual();
        lens.RelativeSizeAdjustment = Vector2.One;
        lens.Brush = glass;
        root.Children.InsertAtTop(lens);

        SpriteVisual tint = c.CreateSpriteVisual();
        tint.RelativeSizeAdjustment = Vector2.One;
        tint.Brush = c.CreateColorBrush(Windows.UI.Color.FromArgb(10, 16, 18, 24));
        root.Children.InsertAtTop(tint);

        host.SizeChanged += (_, _) =>
        {
            if (host.ActualWidth > 4 && host.ActualHeight > 4)
                geo.Size = new Vector2((float)host.ActualWidth, (float)host.ActualHeight);
        };

        ElementCompositionPreview.SetElementChildVisual(host, root);
    }

    private static CompositionLinearGradientBrush CosineGradient(
        Compositor c, bool fromTop, byte maxAlpha, byte r, byte g, byte b, float plateau)
    {
        var grad = c.CreateLinearGradientBrush();
        grad.MappingMode = CompositionMappingMode.Relative;
        grad.StartPoint = new Vector2(0f, 0f);
        grad.EndPoint = new Vector2(0f, 1f);

        for (int i = 0; i <= 16; i++)
        {
            float t = i / 16f;
            float dist = fromTop ? t : 1f - t;
            double w = dist <= plateau
                ? 1.0
                : 0.5 * (1.0 + Math.Cos(Math.PI * ((dist - plateau) / (1f - plateau))));
            byte a = (byte)Math.Clamp(Math.Round(maxAlpha * w), 0, 255);
            grad.ColorStops.Add(c.CreateColorGradientStop(t, Windows.UI.Color.FromArgb(a, r, g, b)));
        }
        return grad;
    }

    private static Matrix5x4 SaturationMatrix(float sat, float contrastGain, float brightnessLift)
    {
        float sr = (1f - sat) * 0.2126f * contrastGain;
        float sg = (1f - sat) * 0.7152f * contrastGain;
        float sb = (1f - sat) * 0.0722f * contrastGain;
        return new Matrix5x4
        {
            M11 = sr + sat * contrastGain, M12 = sr, M13 = sr,
            M21 = sg, M22 = sg + sat * contrastGain, M23 = sg,
            M31 = sb, M32 = sb, M33 = sb + sat * contrastGain,
            M44 = 1f,
            M51 = brightnessLift, M52 = brightnessLift, M53 = brightnessLift
        };
    }
}
```
