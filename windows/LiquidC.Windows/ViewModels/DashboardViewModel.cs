using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using LiquidC.Windows.Core.Models;
using LiquidC.Windows.Core.Services;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.UI;

namespace LiquidC.Windows.ViewModels;

public sealed record SolarIconOption(string Key, string Label, string PathData);

/// <summary>
/// Registro central de trazos vectoriales oficiales de Solar Icons (24x24) con escalado preciso de geometría
/// para eliminar el desenfoque sub-píxel de Viewbox y unificar exactamente los íconos entre iOS y Windows.
/// </summary>
public static class SolarCategoryIcons
{
    private static readonly ConcurrentDictionary<(string Path, int MilliSize), string> ScaledCache = new();

    public static IReadOnlyList<SolarIconOption> Options { get; } =
    [
        new("widget", "General", "M6.5 10.5C4.29086 10.5 2.5 8.70914 2.5 6.5C2.5 4.29086 4.29086 2.5 6.5 2.5C8.70914 2.5 10.5 4.29086 10.5 6.5C10.5 8.70914 8.70914 10.5 6.5 10.5Z M17.5 21.5C15.2909 21.5 13.5 19.7091 13.5 17.5C13.5 15.2909 15.2909 13.5 17.5 13.5C19.7091 13.5 21.5 15.2909 21.5 17.5C21.5 19.7091 19.7091 21.5 17.5 21.5Z M6.5 21.5C8.38562 21.5 9.32843 21.5 9.91421 20.9142C10.5 20.3284 10.5 19.3856 10.5 17.5C10.5 15.6144 10.5 14.6716 9.91421 14.0858C9.32843 13.5 8.38562 13.5 6.5 13.5C4.61438 13.5 3.67157 13.5 3.08579 14.0858C2.5 14.6716 2.5 15.6144 2.5 17.5C2.5 19.3856 2.5 20.3284 3.08579 20.9142C3.67157 21.5 4.61438 21.5 6.5 21.5Z M17.5 10.5C19.3856 10.5 20.3284 10.5 20.9142 9.91421C21.5 9.32843 21.5 8.38562 21.5 6.5C21.5 4.61438 21.5 3.67157 20.9142 3.08579C20.3284 2.5 19.3856 2.5 17.5 2.5C15.6144 2.5 14.6716 2.5 14.0858 3.08579C13.5 3.67157 13.5 4.61438 13.5 6.5C13.5 8.3856 13.5 9.32843 14.0858 9.91421C14.6716 10.5 15.6144 10.5 17.5 10.5Z"),
        new("dumbbell", "Física", "M8.35363 12.1646L12.166 8.35225 M15.27 11.4563L11.4573 15.2685 M12.5684 20.5684C11.6642 21.4726 11.2121 21.9247 10.6601 21.9892C10.5368 22.0036 10.4123 22.0036 10.2891 21.9892C9.73699 21.9247 9.28489 21.4726 8.3807 20.5684L3.43157 15.6193C2.52737 14.7151 2.07528 14.263 2.0108 13.7109C1.9964 13.5877 1.9964 13.4632 2.0108 13.3399C2.07528 12.7879 2.52737 12.3358 3.43156 11.4316C4.33575 10.5274 4.78785 10.0753 5.33994 10.0108C5.46318 9.9964 5.58768 9.9964 5.71092 10.0108C6.26301 10.0753 6.71511 10.5274 7.6193 11.4316L12.5684 16.3807C13.4726 17.2849 13.9247 17.737 13.9892 18.2891C14.0036 18.4123 14.0036 18.5368 13.9892 18.6601C13.9247 19.2121 13.4726 19.6642 12.5684 20.5684Z M20.5684 12.5684C19.6642 13.4726 19.2121 13.9247 18.6601 13.9892C18.5368 14.0036 18.4123 14.0036 18.2891 13.9892C17.737 13.9247 17.2849 13.4726 16.3807 12.5684L11.4316 7.6193C10.5274 6.71511 10.0753 6.26301 10.0108 5.71092C9.9964 5.58768 9.9964 5.46318 10.0108 5.33994C10.0753 4.78785 10.5274 4.33575 11.4316 3.43156C12.3358 2.52737 12.7879 2.07528 13.3399 2.0108C13.4632 1.9964 13.5877 1.9964 13.7109 2.0108C14.263 2.07528 14.7151 2.52737 15.6193 3.43156L20.5684 8.3807C21.4726 9.28489 21.9247 9.73699 21.9892 10.2891C22.0036 10.4123 22.0036 10.5368 21.9892 10.6601C21.9247 11.2121 21.4726 11.6642 20.5684 12.5684Z M18.0195 2.49829L21.1235 5.6023 M2.49805 18.0182L5.60206 21.1222"),
        new("code_square", "Código", "M15.5 9L15.6716 9.17157C17.0049 10.5049 17.6716 11.1716 17.6716 12C17.6716 12.8284 17.0049 13.4951 15.6716 14.8284L15.5 15 M13.2939 7.17038L11.9998 12L10.7058 16.8296 M8.4997 9L8.32813 9.17157C6.99479 10.5049 6.32812 11.1716 6.32812 12C6.32812 12.8284 6.99479 13.4951 8.32813 14.8284L8.4997 15 M12 22C7.28595 22 4.92893 22 3.46447 20.5355C2 19.0711 2 16.714 2 12C2 7.28595 2 4.92893 3.46447 3.46447C4.92893 2 7.28595 2 12 2C16.714 2 19.0711 2 20.5355 3.46447C22 4.92893 22 7.28595 22 12C22 16.714 22 19.0711 20.5355 20.5355C19.0711 22 16.714 22 12 22Z"),
        new("book_bookmark", "Estudio", "M10 22H14C16.8284 22 18.2426 22 19.1213 21.1213C20 20.2426 20 18.8284 20 16V8C20 5.17157 20 3.75736 19.1213 2.87868C18.2426 2 16.8284 2 14 2H10C7.17157 2 5.75736 2 4.87868 2.87868C4 3.75736 4 5.17157 4 8V16C4 18.8284 4 20.2426 4.87868 21.1213C5.75736 22 7.17157 22 10 22Z M7 16V2.5 M13 16V19.5309C13 19.8065 13 19.9443 12.9051 20C12.8103 20.0557 12.6806 19.9941 12.4211 19.8708L11.1789 19.2808C11.0911 19.2391 11.0472 19.2182 11 19.2182C10.9528 19.2182 10.9089 19.2391 10.8211 19.2808L9.57889 19.8708C9.31943 19.9941 9.18971 20.0557 9.09485 20C9 19.9443 9 19.8065 9 19.5309V16.45 M19.9995 16H7.89761C6.96764 16 6.50265 16 6.12115 16.1022C5.08587 16.3796 4.29889 17.109 4.02148 18.1443"),
        new("flame", "Racha", "M15.3588 21.751C17.3819 21.1214 20 19.2545 20 15C20 10.3781 14.9439 5.41388 11.5727 2.84582C11.0161 2.42178 10.2157 2.72711 9.95605 3.37691C8.31029 7.49481 4 11.8535 4 15C4 18.1069 6.24558 20.3088 8.08142 21.3715C8.50204 21.615 8.91147 21.107 8.69077 20.674C8.20479 19.7206 7.73333 18.4892 7.73333 17.5C7.73333 16.1286 8.77825 15.0265 9.52461 14.3198C9.71604 14.1385 10.016 14.1414 10.182 14.3462C10.4901 14.7265 10.7982 15.2078 11.1063 15.5975C11.2872 15.8262 11.6241 15.8059 11.7828 15.5613C12.7689 14.0418 12.9976 12.1029 13.0507 10.6537C13.0667 10.2162 13.5786 10.0014 13.8721 10.3261C15.1559 11.7465 16.8 14.0494 16.8 16C16.8 17.8159 15.7823 19.7462 14.9019 21.0114C14.6438 21.3823 14.9274 21.8852 15.3588 21.751Z"),
        new("cup_star", "Meta", "M5.03907 5.70647C5.21983 10.2595 6.24021 16 12.0002 16C17.7601 16 18.7805 10.2595 18.9612 5.70647C19.0115 4.43998 19.0367 3.80673 18.5609 3.22083C18.0852 2.63494 17.5159 2.53887 16.3771 2.34674C15.2531 2.15709 13.7837 2 12.0002 2C10.2166 2 8.74724 2.15709 7.62318 2.34674C6.48445 2.53887 5.91508 2.63494 5.43937 3.22083C4.96365 3.80673 4.98879 4.43998 5.03907 5.70647Z M12 16V19 M8.5 22H15.5L15.1608 20.3039C15.0673 19.8365 14.6569 19.5 14.1802 19.5H9.8198C9.34312 19.5 8.93271 19.8365 8.83922 20.3039L8.5 22Z M10.4028 6.68841L10.2119 6.73161C9.47396 6.89857 9.10501 6.98205 9.01723 7.26432C8.92945 7.54659 9.18097 7.84072 9.68403 8.42898L9.81418 8.58117C9.95713 8.74833 10.0286 8.83191 10.0608 8.93531C10.0929 9.03872 10.0821 9.15023 10.0605 9.37327L10.0408 9.57632C9.96476 10.3612 9.92674 10.7536 10.1565 10.9281C10.3864 11.1025 10.7318 10.9435 11.4227 10.6254L11.6014 10.5431C11.7978 10.4527 11.8959 10.4075 12 10.4075C12.1041 10.4075 12.2022 10.4527 12.3986 10.5431L12.5773 10.6254C13.2682 10.9435 13.6136 11.1025 13.8435 10.9281C14.0733 10.7536 14.0352 10.3612 13.9592 9.57632L13.9395 9.37327C13.9179 9.15023 13.9071 9.03872 13.9392 8.93531C13.9714 8.83191 14.0429 8.74833 14.1858 8.58117L14.316 8.42898C14.819 7.84072 15.0706 7.54659 14.9828 7.26432C14.895 6.98205 14.526 6.89857 13.7881 6.73161L13.5972 6.68841C13.3875 6.64097 13.2827 6.61725 13.1985 6.55334C13.1143 6.48944 13.0603 6.39258 12.9524 6.19887L12.8541 6.02251C12.4741 5.34084 12.2841 5 12 5C11.7159 5 11.5259 5.34084 11.1459 6.02251L11.0476 6.19887C10.9397 6.39258 10.8857 6.48944 10.8015 6.55334C10.7173 6.61725 10.6125 6.64097 10.4028 6.68841Z M6 22H18 M17.6401 12.422L20.4567 10.8572C21.2091 10.4392 21.5853 10.2302 21.7925 9.87809C21.9997 9.52598 21.9997 9.09561 21.9997 8.23487L21.9997 8.16234C21.9998 7.11873 21.9998 6.59692 21.7166 6.20408C21.4335 5.81124 20.9385 5.64623 19.9484 5.31621L18.9998 5 M6.36008 12.4223L3.54305 10.8572C2.79063 10.4392 2.41442 10.2302 2.20723 9.87809C2.00004 9.52598 2.00003 9.09561 2 8.23487L2 8.16234C1.99997 7.11873 1.99996 6.59692 2.2831 6.20408C2.56623 5.81124 3.06126 5.64623 4.05132 5.31621L4.99994 5"),
        new("music_note", "Música", "M13 18V10V2 M9 22C11.2091 22 13 20.2091 13 18C13 15.7909 11.2091 14 9 14C6.79086 14 5 15.7909 5 18C5 20.2091 6.79086 22 9 22Z M19 8C15.6863 8 13 5.31371 13 2"),
        new("heart_pulse", "Salud", "M21 12H18.6361C17.9781 12 17.6491 12 17.3578 12.1298C17.0665 12.2595 16.8463 12.5042 16.4059 12.9934L15.3767 14.137C15.0154 14.5384 14.8348 14.7391 14.6057 14.7342C14.3766 14.7293 14.2049 14.5212 13.8616 14.105L10.3334 9.82838C10.0133 9.44035 9.85321 9.24634 9.63599 9.23329C9.41877 9.22024 9.23663 9.3937 8.87237 9.74062L7.36895 11.1724C6.93985 11.5811 6.72529 11.7855 6.45709 11.8927C6.18887 12 5.89258 12 5.3 12H3 M2 9.26044C2 13.0079 6.01943 16.9714 8.96173 19.3707C10.2937 20.4569 10.9597 21 12 21C13.0403 21 13.7063 20.4569 15.0383 19.3707C17.9806 16.9714 22 13.008 22 9.2604C22 3.34931 16.4998 0.662637 12 5.49877C7.50016 0.662637 2 3.3495 2 9.26044Z"),
        new("bolt", "Energía", "M8.73167 5.77133L5.66953 9.91436C4.3848 11.6526 3.74244 12.5217 4.09639 13.205C4.10225 13.2164 4.10829 13.2276 4.1145 13.2387C4.48945 13.9117 5.59888 13.9117 7.81775 13.9117C9.05079 13.9117 9.6673 13.9117 10.054 14.2754L10.074 14.2946C10.4526 14.6662 10.4526 15.2585 10.4526 16.4433L10.4525 16.7528C10.4525 20.0375 10.4525 21.6798 11.3758 21.9628C12.2992 22.2458 13.2889 20.9067 15.2683 18.2287L18.3304 14.0857C19.6152 12.3475 20.2576 11.4784 19.9036 10.795C19.8977 10.7837 19.8917 10.7724 19.8855 10.7613C19.5106 10.0884 18.4011 10.0884 16.1822 10.0884C14.9492 10.0884 14.3327 10.0884 13.946 9.72466L13.926 9.70541C13.5474 9.33386 13.5474 8.74151 13.5474 7.55682V7.24712C13.5474 3.96249 13.5474 2.32018 12.6241 2.03721C11.7007 1.75425 10.711 3.09327 8.73167 5.77133Z"),
        new("wallet", "Finanzas", "M6 8H10 M18.2308 9H20.8333C20.9167 9 20.9583 9 20.9935 9.00214C21.5328 9.03496 21.9623 9.43384 21.9977 9.9346C22 9.96726 22 10.006 22 10.0833V13.9167C22 13.994 22 14.0327 21.9977 14.0654C21.9623 14.5662 21.5328 14.965 20.9935 14.9979C20.9583 15 20.9167 15 20.8333 15H18.2308C16.4465 15 15 13.6569 15 12C15 10.3431 16.4465 9 18.2308 9Z M20.965 9C20.8873 7.1277 20.6366 5.97975 19.8284 5.17157C18.6569 4 16.7712 4 13 4H10C6.22876 4 4.34315 4 3.17157 5.17157C2 6.34315 2 8.22876 2 12C2 15.7712 2 17.6569 3.17157 18.8284C4.34315 20 6.22876 20 10 20H13C16.7712 20 18.6569 20 19.8284 18.8284C20.6366 18.0203 20.8873 16.8723 20.965 15 M17.9912 12H18.0002"),
        new("laptop", "Trabajo", "M7 18H17C18.8856 18 19.8284 18 20.4142 17.4142C21 16.8284 21 15.8856 21 14V9C21 6.17157 21 4.75736 20.1213 3.87868C19.2426 3 17.8284 3 15 3H9C6.17157 3 4.75736 3 3.87868 3.87868C3 4.75736 3 6.17157 3 9V14C3 15.8856 3 16.8284 3.58579 17.4142C4.17157 18 5.11438 18 7 18Z M22 21H2 M15 15H9"),
        new("moon", "Descanso", "M12 22C17.5228 22 22 17.5228 22 12C22 11.5373 21.3065 11.4608 21.0672 11.8568C19.9289 13.7406 17.8615 15 15.5 15C11.9101 15 9 12.0899 9 8.5C9 6.13845 10.2594 4.07105 12.1432 2.93276C12.5392 2.69347 12.4627 2 12 2C6.47715 2 2 6.47715 2 12C2 17.5228 6.47715 22 12 22Z")
    ];

    public static string ResolveIconKey(CategoryItem cat)
    {
        if (!string.IsNullOrWhiteSpace(cat.Icon))
        {
            string trimmed = cat.Icon.Trim();
            if (Options.Any(o => o.Key == trimmed))
                return trimmed;
        }

        return cat.Id switch
        {
            "cat_fisica" => "dumbbell",
            "cat_pc" => "code_square",
            "cat_estudio" => "book_bookmark",
            _ => "widget"
        };
    }

    public static string GetPath(string iconKey)
        => Options.FirstOrDefault(o => o.Key == iconKey)?.PathData ?? Options[0].PathData;

    /// <summary>
    /// Pre-escala cualquier trazo SVG 24x24 al tamaño exacto de destino (p. ej. 14, 16, 18, 20 DIPs)
    /// manteniendo un StrokeThickness constante de ~1.6 DIPs sin escalado borroso por Viewbox.
    /// </summary>
    public static string ScalePathData(string svg24, double targetSize)
    {
        int milli = (int)Math.Round(targetSize * 1000);
        return ScaledCache.GetOrAdd((svg24, milli), static key => ScaleSvg24Internal(key.Path, key.MilliSize / 1000.0));
    }

    private static string ScaleSvg24Internal(string svg, double targetSize)
    {
        double scale = targetSize / 24.0;
        var sb = new StringBuilder(svg.Length);
        var numBuf = new StringBuilder(16);

        void FlushNumber()
        {
            if (numBuf.Length == 0) return;
            if (double.TryParse(numBuf.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out double val))
            {
                double scaled = val * scale;
                sb.Append(scaled.ToString("0.###", CultureInfo.InvariantCulture));
            }
            numBuf.Clear();
        }

        foreach (char ch in svg)
        {
            if (ch is 'M' or 'L' or 'H' or 'V' or 'C' or 'Z' or 'm' or 'l' or 'h' or 'v' or 'c' or 'z')
            {
                FlushNumber();
                sb.Append(ch);
            }
            else if (ch == '-')
            {
                FlushNumber();
                numBuf.Append(ch);
            }
            else if (ch is ' ' or ',' or '\n' or '\t')
            {
                FlushNumber();
                sb.Append(ch);
            }
            else if (char.IsAsciiDigit(ch) || ch == '.')
            {
                numBuf.Append(ch);
            }
        }
        FlushNumber();
        return sb.ToString();
    }
}

public static class SolarSystemIcons
{
    public static string Widget18 { get; } = SolarCategoryIcons.ScalePathData(SolarCategoryIcons.GetPath("widget"), 18);
    public static string Archive18 { get; } = SolarCategoryIcons.ScalePathData("M10 22H14C16.8003 22 18.2004 22 19.27 21.455C20.2108 20.9757 20.9757 20.2108 21.455 19.27C22 18.2004 22 16.8003 22 14C22 11.1997 22 9.7996 21.455 8.73C20.9757 7.7892 20.2108 7.0243 19.27 6.545C18.2004 6 16.8003 6 14 6H10C7.1997 6 5.7996 6 4.73 6.545C3.7892 7.0243 3.0243 7.7892 2.545 8.73C2 9.7996 2 11.1997 2 14C2 16.8003 2 18.2004 2.545 19.27C3.0243 20.2108 3.7892 20.9757 4.73 21.455C5.7996 22 7.1997 22 10 22Z M9.5 14.4L10.9286 16L14.5 12 M21.9993 12C21.9993 7.286 21.9993 4.9289 20.5348 3.4645C19.0704 2 16.7133 2 11.9993 2C7.2853 2 4.9282 2 3.4638 3.4645C1.9993 4.9289 1.9993 7.286 1.9993 12", 18);
    public static string Settings18 { get; } = SolarCategoryIcons.ScalePathData("M12 15C13.6569 15 15 13.6569 15 12C15 10.3431 13.6569 9 12 9C10.3431 9 9 10.3431 9 12C9 13.6569 10.3431 15 12 15Z M12.0005 2C12.9324 2 13.3983 2 13.7658 2.15224C14.2559 2.35523 14.6452 2.74458 14.8482 3.23463C14.9409 3.45833 14.9772 3.71848 14.9914 4.09794C15.0122 4.65566 15.2982 5.17191 15.7816 5.45096C16.2649 5.73002 16.855 5.71959 17.3484 5.4588C17.6841 5.28136 17.9276 5.18269 18.1676 5.15109C18.6935 5.08185 19.2254 5.22436 19.6462 5.54727C19.9618 5.78945 20.1948 6.19297 20.6607 7C21.1267 7.80703 21.3596 8.21055 21.4116 8.60497C21.4808 9.13087 21.3383 9.66273 21.0154 10.0835C20.868 10.2757 20.6608 10.4371 20.3392 10.6392C19.8667 10.9361 19.5626 11.4418 19.5626 11.9999C19.5626 12.558 19.8666 13.0639 20.3392 13.3608C20.6607 13.5628 20.8679 13.7243 21.0153 13.9164C21.3382 14.3372 21.4807 14.8691 21.4115 15.395C21.3595 15.7894 21.1266 16.1929 20.6606 16.9999C20.1947 17.807 19.9617 18.2105 19.6461 18.4527C19.2253 18.7756 18.6934 18.9181 18.1675 18.8488C17.9275 18.8172 17.6841 18.7186 17.3484 18.5412C16.8549 18.2804 16.2648 18.2699 15.7815 18.549C15.2982 18.8281 15.0122 19.3443 14.9914 19.902C14.9772 20.2815 14.9409 20.5417 14.8482 20.7654C14.6452 21.2554 14.2559 21.6448 13.7658 21.8478C13.3983 22 12.9324 22 12.0005 22C11.0686 22 10.6027 22 10.2351 21.8478C9.74505 21.6448 9.35571 21.2554 9.15272 20.7654C9.06006 20.5417 9.0238 20.2815 9.0096 19.9021C8.98874 19.3443 8.70273 18.8281 8.21939 18.549C7.73605 18.27 7.14596 18.2804 6.65253 18.5412C6.31681 18.7186 6.07338 18.8173 5.83333 18.8489C5.30743 18.9181 4.77557 18.7756 4.35475 18.4527C4.03913 18.2106 3.80616 17.807 3.34022 17C2.87428 16.193 2.64131 15.7894 2.58938 15.395C2.52015 14.8691 2.66266 14.3373 2.98557 13.9165C3.13297 13.7244 3.34013 13.5629 3.66167 13.3608C4.13424 13.0639 4.43832 12.5581 4.43835 12C4.43838 11.4419 4.13429 10.936 3.66167 10.639C3.34019 10.437 3.13305 10.2756 2.98566 10.0835C2.66276 9.66266 2.52025 9.1308 2.58948 8.60491C2.64141 8.21048 2.87438 7.80697 3.34032 6.99993C3.80626 6.1929 4.03923 5.78938 4.35485 5.5472C4.77567 5.22429 5.30753 5.08178 5.83342 5.15102C6.07349 5.18262 6.31693 5.2813 6.65268 5.45876C7.14608 5.71954 7.73612 5.72996 8.21943 5.45093C8.70274 5.17189 8.98875 4.65568 9.0096 4.09799C9.02379 3.7185 9.06005 3.45834 9.15272 3.23463C9.35571 2.74458 9.74505 2.35523 10.2351 2.15224C10.6027 2 11.0686 2 12.0005 2Z", 18);
    public static string Logout18 { get; } = SolarCategoryIcons.ScalePathData("M9.002 7C9.0141 4.825 9.1105 3.6471 9.8789 2.8787C10.7576 2 12.1718 2 15.0002 2H16.0002C18.8286 2 20.2429 2 21.1215 2.8787C22.0002 3.7574 22.0002 5.1716 22.0002 8V16C22.0002 18.8284 22.0002 20.2426 21.1215 21.1213C20.2429 22 18.8286 22 16.0002 22H15.0002C12.1718 22 10.7576 22 9.8789 21.1213C9.1105 20.3529 9.0141 19.175 9.002 17 M15 12H2 M5.5 15L2 12L5.5 9", 18);
    public static string Calendar14 { get; } = SolarCategoryIcons.ScalePathData("M10 21.75H14C17.7712 21.75 19.6569 21.75 20.8284 20.5784C22 19.4069 22 17.5212 22 13.75V11.75C22 7.9788 22 6.0932 20.8284 4.9216C19.6569 3.75 17.7712 3.75 14 3.75H10C6.2288 3.75 4.3432 3.75 3.1716 4.9216C2 6.0932 2 7.9788 2 11.75V13.75C2 17.5212 2 19.4069 3.1716 20.5784C4.3432 21.75 6.2288 21.75 10 21.75Z M2.0352 8.75H21.965 M7 3.785V2.25 M17 3.785V2.25", 14);
    public static string Plus18 { get; } = SolarCategoryIcons.ScalePathData("M12 6V18 M6 12H18", 18);
    public static string Plus14 { get; } = SolarCategoryIcons.ScalePathData("M12 6V18 M6 12H18", 14);
    public static string Chart16 { get; } = SolarCategoryIcons.ScalePathData("M12 22C7.286 22 4.9289 22 3.4645 20.5355C2 19.0711 2 16.714 2 12C2 7.286 2 4.9289 3.4645 3.4645C4.9289 2 7.286 2 12 2C16.714 2 19.0711 2 20.5355 3.4645C22 4.9289 22 7.286 22 12C22 16.714 22 19.0711 20.5355 20.5355C19.0711 22 16.714 22 12 22Z M7 18V9 M12 18V6 M17 18V13", 16);
    public static string Check14 { get; } = SolarCategoryIcons.ScalePathData("M5.5 12.5L9.8 17L18.5 7.5", 14);
    public static string Doc15 { get; } = SolarCategoryIcons.ScalePathData("M11 22H13C16.7712 22 18.6569 22 19.8284 20.8284C21 19.6569 21 17.7712 21 14V10C21 6.2288 21 4.3432 19.8284 3.1716C18.6569 2 16.7712 2 13 2H11C7.2288 2 5.3432 2 4.1716 3.1716C3 4.3432 3 6.2288 3 10V14C3 17.7712 3 19.6569 4.1716 20.8284C5.3432 22 7.2288 22 11 22Z M8 12H16 M8 8H16 M8 16H13", 15);
    public static string Doc16 { get; } = SolarCategoryIcons.ScalePathData("M11 22H13C16.7712 22 18.6569 22 19.8284 20.8284C21 19.6569 21 17.7712 21 14V10C21 6.2288 21 4.3432 19.8284 3.1716C18.6569 2 16.7712 2 13 2H11C7.2288 2 5.3432 2 4.1716 3.1716C3 4.3432 3 6.2288 3 10V14C3 17.7712 3 19.6569 4.1716 20.8284C5.3432 22 7.2288 22 11 22Z M8 12H16 M8 8H16 M8 16H13", 16);
    public static string Pen14 { get; } = SolarCategoryIcons.ScalePathData("M22 10.5V12C22 16.714 22 19.0711 20.5355 20.5355C19.0711 22 16.714 22 12 22C7.286 22 4.9289 22 3.4645 20.5355C2 19.0711 2 16.714 2 12C2 7.286 2 4.9289 3.4645 3.4645C4.9289 2 7.286 2 12 2H13.5 M17.3009 2.8062C18.3759 1.7313 20.1188 1.7313 21.1938 2.8062C22.2687 3.8812 22.2687 5.6242 21.1938 6.6991L13.7513 14.0926L8.4124 15.5876L9.9074 10.2487L17.3009 2.8062Z", 14);
    public static string Close14 { get; } = SolarCategoryIcons.ScalePathData("M6 6L18 18 M18 6L6 18", 14);
    public static string Mail16 { get; } = SolarCategoryIcons.ScalePathData("M10 20H14C17.7712 20 19.6569 20 20.8284 18.8284C22 17.6569 22 15.7712 22 12C22 8.2288 22 6.3432 20.8284 5.1716C19.6569 4 17.7712 4 14 4H10C6.2288 4 4.3432 4 3.1716 5.1716C2 6.3432 2 8.2288 2 12C2 15.7712 2 17.6569 3.1716 18.8284C4.3432 20 6.2288 20 10 20Z M6 8L8.1589 9.7991C9.9955 11.3296 10.9139 12.0949 12 12.0949C13.0861 12.0949 14.0045 11.3296 15.8411 9.7991L18 8", 16);
    public static string Lock16 { get; } = SolarCategoryIcons.ScalePathData("M8 22H16C18.8284 22 20.2426 22 21.1213 21.1213C22 20.2426 22 18.8284 22 16C22 13.1716 22 11.7574 21.1213 10.8787C20.2426 10 18.8284 10 16 10H8C5.1716 10 3.7574 10 2.8787 10.8787C2 11.7574 2 13.1716 2 16C2 18.8284 2 20.2426 2.8787 21.1213C3.7574 22 5.1716 22 8 22Z M12 14V18 M6 10V8C6 4.6863 8.6863 2 12 2C15.3137 2 18 4.6863 18 8V10", 16);
}

public sealed class GridCellViewModel : ObservableObject
{
    public static readonly SolidColorBrush SelectedBorderBrush = new(Color.FromArgb(255, 184, 245, 0));
    public static readonly SolidColorBrush TodayBorderBrush = new(Color.FromArgb(145, 184, 245, 0));
    public static readonly SolidColorBrush FutureBorderBrush = new(Color.FromArgb(0, 0, 0, 0));
    public static readonly SolidColorBrush PastBorderBrush = new(Color.FromArgb(18, 255, 255, 255));

    public static readonly SolidColorBrush FutureLetterBrush = new(Color.FromArgb(200, 210, 216, 228));
    public static readonly SolidColorBrush DarkLetterBrush = new(Color.FromArgb(235, 13, 14, 18));
    public static readonly SolidColorBrush BrightLetterBrush = new(Color.FromArgb(235, 242, 244, 247));
    public static readonly SolidColorBrush MutedLetterBrush = new(Color.FromArgb(185, 180, 186, 200));

    public static readonly SolidColorBrush FutureFillBrush = new(Color.FromArgb(105, 30, 33, 41));
    public static readonly SolidColorBrush EmptyPastFillBrush = new(Color.FromArgb(255, 44, 48, 61));
    public static readonly SolidColorBrush Level1FillBrush = new(Color.FromArgb(90, 184, 245, 0));
    public static readonly SolidColorBrush Level2FillBrush = new(Color.FromArgb(148, 184, 245, 0));
    public static readonly SolidColorBrush Level3FillBrush = new(Color.FromArgb(204, 184, 245, 0));
    public static readonly SolidColorBrush Level4FillBrush = new(Color.FromArgb(255, 184, 245, 0));

    private DateOnly _date;
    private bool _isFuture;
    private bool _isToday;
    private bool _isEditable;
    private bool _isCurrentWeek;
    private int _completedCount;
    private bool _isSelected;
    private double _weekOpacity = 1.0;

    public DateOnly Date
    {
        get => _date;
        set
        {
            if (SetProperty(ref _date, value))
            {
                OnPropertyChanged(nameof(DateFormatted));
                OnPropertyChanged(nameof(DayLetter));
            }
        }
    }

    public string DateFormatted => Date.ToString("dddd dd MMM");
    public bool IsFuture { get => _isFuture; set => SetProperty(ref _isFuture, value); }
    public bool IsToday { get => _isToday; set => SetProperty(ref _isToday, value); }
    public bool IsEditable { get => _isEditable; set => SetProperty(ref _isEditable, value); }
    public bool IsCurrentWeek { get => _isCurrentWeek; set => SetProperty(ref _isCurrentWeek, value); }

    public double WeekOpacity
    {
        get => _weekOpacity;
        set
        {
            if (SetProperty(ref _weekOpacity, value))
            {
                OnPropertyChanged(nameof(CellOpacity));
            }
        }
    }

    public double CellOpacity => IsSelected ? Math.Max(WeekOpacity, 0.92) : WeekOpacity;

    public string DayLetter => !IsCurrentWeek
        ? string.Empty
        : Date.DayOfWeek switch
        {
            DayOfWeek.Monday => "L",
            DayOfWeek.Tuesday => "M",
            DayOfWeek.Wednesday => "X",
            DayOfWeek.Thursday => "J",
            DayOfWeek.Friday => "V",
            DayOfWeek.Saturday => "S",
            DayOfWeek.Sunday => "D",
            _ => ""
        };

    public int CompletedCount
    {
        get => _completedCount;
        set => SetProperty(ref _completedCount, value);
    }

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (SetProperty(ref _isSelected, value))
            {
                OnPropertyChanged(nameof(CellOpacity));
            }
        }
    }

    public SolidColorBrush CellFillBrush => GetNeonLimeBrush(CompletedCount, IsFuture);
    public SolidColorBrush CellBorderBrush => IsSelected
        ? SelectedBorderBrush
        : IsToday
            ? TodayBorderBrush
            : IsFuture
                ? FutureBorderBrush
                : PastBorderBrush;

    public SolidColorBrush DayLetterForeground
    {
        get
        {
            if (IsFuture) return FutureLetterBrush;
            if (CompletedCount >= 2) return DarkLetterBrush;
            if (CompletedCount == 1) return BrightLetterBrush;
            return MutedLetterBrush;
        }
    }

    private static SolidColorBrush GetNeonLimeBrush(int count, bool isFuture)
    {
        if (isFuture) return FutureFillBrush;
        return count switch
        {
            <= 0 => EmptyPastFillBrush,
            1 => Level1FillBrush,
            2 => Level2FillBrush,
            3 => Level3FillBrush,
            _ => Level4FillBrush
        };
    }
}

public sealed class SidebarCategoryItemViewModel : ObservableObject
{
    private static readonly SolidColorBrush SelectedBgBrush = new(Color.FromArgb(38, 184, 245, 0));
    private static readonly SolidColorBrush TransparentBrush = new(Color.FromArgb(0, 0, 0, 0));
    private static readonly SolidColorBrush SelectedFgBrush = new(Color.FromArgb(255, 184, 245, 0));
    private static readonly SolidColorBrush MutedFgBrush = new(Color.FromArgb(255, 148, 153, 166));

    private bool _isSelected;
    private string _name = string.Empty;
    private string _solarIconPath18 = string.Empty;

    public required string Id { get; init; }

    public string Name
    {
        get => _name;
        set => SetProperty(ref _name, value);
    }

    public string SolarIconPath18
    {
        get => _solarIconPath18;
        set => SetProperty(ref _solarIconPath18, value);
    }

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (SetProperty(ref _isSelected, value))
            {
                OnPropertyChanged(nameof(BackgroundBrush));
                OnPropertyChanged(nameof(ForegroundBrush));
            }
        }
    }

    public SolidColorBrush BackgroundBrush => IsSelected ? SelectedBgBrush : TransparentBrush;
    public SolidColorBrush ForegroundBrush => IsSelected ? SelectedFgBrush : MutedFgBrush;
}

public sealed class ActivityRowViewModel : ObservableObject
{
    private static readonly SolidColorBrush NeonLimeBrush = new(Color.FromArgb(255, 184, 245, 0));
    private static readonly SolidColorBrush DeepSurfaceBrush = new(Color.FromArgb(255, 18, 19, 24));
    private static readonly SolidColorBrush TransparentBrush = new(Color.FromArgb(0, 0, 0, 0));
    private static readonly SolidColorBrush OutlineBrush = new(Color.FromArgb(255, 52, 56, 68));
    private static readonly SolidColorBrush OnSurfaceBrush = new(Color.FromArgb(255, 242, 244, 247));

    private bool _isCompletedOnSelectedDate;
    private bool _canToggle = true;

    public required ActivityItem Model { get; init; }
    public string Id => Model.Id;
    public string Name => Model.Name;
    public bool HasDetail => Model.HasDetail || !string.IsNullOrWhiteSpace(Model.MarkdownContent) || Model.Attachments.Count > 0;
    public Visibility DetailButtonVisibility => HasDetail ? Visibility.Visible : Visibility.Collapsed;

    public bool IsCompletedOnSelectedDate
    {
        get => _isCompletedOnSelectedDate;
        set
        {
            if (SetProperty(ref _isCompletedOnSelectedDate, value))
            {
                OnPropertyChanged(nameof(CheckIndicatorFill));
                OnPropertyChanged(nameof(CheckIndicatorBorder));
                OnPropertyChanged(nameof(TitleForeground));
                OnPropertyChanged(nameof(CheckMarkVisibility));
            }
        }
    }

    public bool CanToggle
    {
        get => _canToggle;
        set => SetProperty(ref _canToggle, value);
    }

    public Visibility CheckMarkVisibility => IsCompletedOnSelectedDate ? Visibility.Visible : Visibility.Collapsed;
    public SolidColorBrush CheckIndicatorFill => IsCompletedOnSelectedDate ? NeonLimeBrush : DeepSurfaceBrush;
    public SolidColorBrush CheckIndicatorBorder => IsCompletedOnSelectedDate ? TransparentBrush : OutlineBrush;
    public SolidColorBrush TitleForeground => IsCompletedOnSelectedDate ? NeonLimeBrush : OnSurfaceBrush;
}

public sealed class CategoryGroupViewModel : ObservableObject
{
    private static readonly SolidColorBrush NeonLimeBrush = new(Color.FromArgb(255, 184, 245, 0));
    private static readonly SolidColorBrush MutedBrush = new(Color.FromArgb(255, 148, 153, 166));

    private bool _isFilterActive;
    private CategoryItem _model = new();

    public required CategoryItem Model
    {
        get => _model;
        set
        {
            _model = value;
            OnPropertyChanged(nameof(UpperName));
            OnPropertyChanged(nameof(SolarIconPath16));
        }
    }

    public string Id => _model.Id;
    public string Name => _model.Name;
    public string UpperName => _model.Name.ToUpperInvariant();
    public string SolarIconPath16 => SolarCategoryIcons.ScalePathData(SolarCategoryIcons.GetPath(SolarCategoryIcons.ResolveIconKey(_model)), 16);

    public bool IsFilterActive
    {
        get => _isFilterActive;
        set
        {
            if (SetProperty(ref _isFilterActive, value))
            {
                OnPropertyChanged(nameof(HeaderForeground));
            }
        }
    }

    public SolidColorBrush HeaderForeground => IsFilterActive ? NeonLimeBrush : MutedBrush;

    public ObservableCollection<ActivityRowViewModel> Activities { get; } = [];

    public void RefreshMetadata()
    {
        OnPropertyChanged(nameof(Name));
        OnPropertyChanged(nameof(UpperName));
        OnPropertyChanged(nameof(SolarIconPath16));
    }
}

public sealed class DashboardViewModel : ObservableObject
{
    private static readonly SolidColorBrush OnlineDotBrush = new(Color.FromArgb(255, 184, 245, 0));
    private static readonly SolidColorBrush OfflineDotBrush = new(Color.FromArgb(255, 239, 68, 68));
    private static readonly SolidColorBrush PillActiveBgBrush = new(Color.FromArgb(24, 255, 255, 255));
    private static readonly LinearGradientBrush PillActiveBorderBrush = CreatePillActiveBorderBrush();
    private static readonly SolidColorBrush TransparentBrush = new(Color.FromArgb(0, 0, 0, 0));

    private static LinearGradientBrush CreatePillActiveBorderBrush()
    {
        var brush = new LinearGradientBrush
        {
            StartPoint = new global::Windows.Foundation.Point(0.5, 0),
            EndPoint = new global::Windows.Foundation.Point(0.5, 1)
        };
        brush.GradientStops.Add(new GradientStop { Color = Color.FromArgb(50, 255, 255, 255), Offset = 0.0 });
        brush.GradientStops.Add(new GradientStop { Color = Color.FromArgb(26, 255, 255, 255), Offset = 0.5 });
        brush.GradientStops.Add(new GradientStop { Color = Color.FromArgb(34, 255, 255, 255), Offset = 1.0 });
        return brush;
    }
    private static readonly SolidColorBrush NeonLimeBrush = new(Color.FromArgb(255, 184, 245, 0));
    private static readonly SolidColorBrush MutedBrush = new(Color.FromArgb(255, 148, 153, 166));
    private static readonly SolidColorBrush RailAllBgBrush = new(Color.FromArgb(38, 184, 245, 0));

    private readonly LocalCacheStore _cacheStore;
    private readonly FirebaseAuthRestService _authService;
    private readonly ResilientFirestoreWatcher _firestoreWatcher;
    private readonly FirebaseStorageRestService _storageService;
    private readonly DispatcherQueue _dispatcherQueue;

    private LocalCacheSnapshot _snapshot = new();
    private LocalDeviceSettings _deviceSettings = new();

    private bool _isInitializing = true;
    private bool _isLoggedIn;
    private string _loginErrorText = string.Empty;
    private DateOnly _selectedDate;
    private string? _activeCategoryFilterId;
    private string _syncStatusText = "Offline";
    private bool _isCloudOnline;
    private bool _isSelectedDateEditable = true;
    private ActivityItem? _inspectedActivity;

    public const int DesktopGridWeeks = 40;
    public const int DaysPerWeek = 7;

    public GridCellViewModel[] GridCells { get; } = new GridCellViewModel[DesktopGridWeeks * DaysPerWeek];
    public ObservableCollection<CategoryGroupViewModel> AllActiveCategoryGroups { get; } = [];
    public ObservableCollection<SidebarCategoryItemViewModel> SidebarCategories { get; } = [];
    public ObservableCollection<ActivityItem> ArchivedActivities { get; } = [];
    public ObservableCollection<string> SelectedDayReadOnlySummary { get; } = [];

    public event Action? GridCellsUpdated;
    public event Action? CategoryPanelsUpdated;
    public event Action? CategoryFilterChanged;

    public string CurrentUserEmailDisplay => string.IsNullOrWhiteSpace(_authService.CurrentEmail)
        ? "cuticraft@gmail.com"
        : _authService.CurrentEmail;

    public bool IsInitializing
    {
        get => _isInitializing;
        private set
        {
            if (SetProperty(ref _isInitializing, value))
            {
                OnPropertyChanged(nameof(StartupOverlayVisibility));
                OnPropertyChanged(nameof(LoginOverlayVisibility));
            }
        }
    }

    public bool IsLoggedIn
    {
        get => _isLoggedIn;
        set
        {
            if (SetProperty(ref _isLoggedIn, value))
            {
                OnPropertyChanged(nameof(LoginOverlayVisibility));
                OnPropertyChanged(nameof(WorkspaceVisibility));
            }
        }
    }

    public Visibility StartupOverlayVisibility => IsInitializing ? Visibility.Visible : Visibility.Collapsed;
    public Visibility LoginOverlayVisibility => (!IsInitializing && !IsLoggedIn) ? Visibility.Visible : Visibility.Collapsed;
    public Visibility WorkspaceVisibility => IsLoggedIn ? Visibility.Visible : Visibility.Collapsed;

    public string LoginErrorText
    {
        get => _loginErrorText;
        set => SetProperty(ref _loginErrorText, value);
    }

    public DateOnly SelectedDate
    {
        get => _selectedDate;
        set
        {
            if (SetProperty(ref _selectedDate, value))
            {
                NotifyDaySelectorBrushes();
            }
        }
    }

    public string? ActiveCategoryFilterId
    {
        get => _activeCategoryFilterId;
        set
        {
            if (SetProperty(ref _activeCategoryFilterId, value))
            {
                NotifyRailBrushes();
            }
        }
    }

    public string SyncStatusText
    {
        get => _syncStatusText;
        set => SetProperty(ref _syncStatusText, value);
    }

    public bool IsCloudOnline
    {
        get => _isCloudOnline;
        set
        {
            if (SetProperty(ref _isCloudOnline, value))
            {
                OnPropertyChanged(nameof(SyncDotBrush));
            }
        }
    }

    public SolidColorBrush SyncDotBrush => IsCloudOnline ? OnlineDotBrush : OfflineDotBrush;
    public bool IsTodaySelected => SelectedDate == LogicalDateService.GetLogicalToday(_snapshot.Config.DayRolloverHour);
    public bool IsYesterdaySelected => SelectedDate == LogicalDateService.GetLogicalYesterday(_snapshot.Config.DayRolloverHour);

    public SolidColorBrush TodayPillBackground => IsTodaySelected ? PillActiveBgBrush : TransparentBrush;
    public Brush TodayPillBorderBrush => IsTodaySelected ? PillActiveBorderBrush : TransparentBrush;
    public SolidColorBrush TodayPillForeground => IsTodaySelected ? NeonLimeBrush : MutedBrush;
    public SolidColorBrush YesterdayPillBackground => IsYesterdaySelected ? PillActiveBgBrush : TransparentBrush;
    public Brush YesterdayPillBorderBrush => IsYesterdaySelected ? PillActiveBorderBrush : TransparentBrush;
    public SolidColorBrush YesterdayPillForeground => IsYesterdaySelected ? NeonLimeBrush : MutedBrush;

    private bool IsTopLeftPillSelected => IsStatsViewActive ? !StatsPeriodIsMonth : IsTodaySelected;
    private bool IsTopRightPillSelected => IsStatsViewActive ? StatsPeriodIsMonth : IsYesterdaySelected;
    public string TopLeftPillLabel => IsStatsViewActive ? "Semana" : "Hoy";
    public string TopRightPillLabel => IsStatsViewActive ? "Mes" : "Ayer";
    public SolidColorBrush TopLeftPillBackground => IsTopLeftPillSelected ? PillActiveBgBrush : TransparentBrush;
    public Brush TopLeftPillBorderBrush => IsTopLeftPillSelected ? PillActiveBorderBrush : TransparentBrush;
    public SolidColorBrush TopLeftPillForeground => IsTopLeftPillSelected ? NeonLimeBrush : MutedBrush;
    public SolidColorBrush TopRightPillBackground => IsTopRightPillSelected ? PillActiveBgBrush : TransparentBrush;
    public Brush TopRightPillBorderBrush => IsTopRightPillSelected ? PillActiveBorderBrush : TransparentBrush;
    public SolidColorBrush TopRightPillForeground => IsTopRightPillSelected ? NeonLimeBrush : MutedBrush;
    private bool _isStatsViewActive;
    private bool _statsPeriodIsMonth;
    private int _statsWeekOffset;
    private int _statsMonthOffset;

    public string TodayWeekdayLabel
    {
        get
        {
            DateOnly today = LogicalDateService.GetLogicalToday(_snapshot.Config.DayRolloverHour);
            var es = CultureInfo.GetCultureInfo("es-ES");
            string raw = today.ToDateTime(TimeOnly.MinValue).ToString("dddd", es);
            return string.IsNullOrEmpty(raw) ? raw : char.ToUpper(raw[0], es) + raw[1..];
        }
    }

    public bool IsStatsViewActive
    {
        get => _isStatsViewActive;
        set
        {
            if (SetProperty(ref _isStatsViewActive, value))
            {
                OnPropertyChanged(nameof(StatsVisibility));
                OnPropertyChanged(nameof(DashboardContentVisibility));
                NotifyTopPillProperties();
                NotifyRailBrushes();
            }
        }
    }

    public bool StatsPeriodIsMonth
    {
        get => _statsPeriodIsMonth;
        set
        {
            if (SetProperty(ref _statsPeriodIsMonth, value))
            {
                NotifyTopPillProperties();
                StatsUpdated?.Invoke();
            }
        }
    }

    public Visibility StatsVisibility => IsStatsViewActive ? Visibility.Visible : Visibility.Collapsed;
    public Visibility DashboardContentVisibility => IsStatsViewActive ? Visibility.Collapsed : Visibility.Visible;

    public SolidColorBrush RailAllBackground => !IsStatsViewActive && string.IsNullOrEmpty(ActiveCategoryFilterId) ? RailAllBgBrush : TransparentBrush;
    public SolidColorBrush RailAllForeground => !IsStatsViewActive && string.IsNullOrEmpty(ActiveCategoryFilterId) ? NeonLimeBrush : MutedBrush;
    public SolidColorBrush RailStatsBackground => IsStatsViewActive ? RailAllBgBrush : TransparentBrush;
    public SolidColorBrush RailStatsForeground => IsStatsViewActive ? NeonLimeBrush : MutedBrush;

    public event Action? StatsUpdated;

    public bool IsSelectedDateEditable
    {
        get => _isSelectedDateEditable;
        set => SetProperty(ref _isSelectedDateEditable, value);
    }

    public ActivityItem? InspectedActivity
    {
        get => _inspectedActivity;
        set
        {
            if (SetProperty(ref _inspectedActivity, value))
            {
                OnPropertyChanged(nameof(InspectorVisibility));
                OnPropertyChanged(nameof(InspectedActivityTitle));
                OnPropertyChanged(nameof(InspectedActivityMarkdown));
                OnPropertyChanged(nameof(InspectedActivityAttachments));
            }
        }
    }

    public Visibility InspectorVisibility => InspectedActivity is not null ? Visibility.Visible : Visibility.Collapsed;
    public string InspectedActivityTitle => InspectedActivity?.Name ?? string.Empty;
    public string InspectedActivityMarkdown => string.IsNullOrWhiteSpace(InspectedActivity?.MarkdownContent)
        ? "—"
        : InspectedActivity!.MarkdownContent;
    public List<AttachmentItem> InspectedActivityAttachments => InspectedActivity?.Attachments ?? [];

    public LocalDeviceSettings DeviceSettings => _deviceSettings;
    public LocalCacheStore CacheStore => _cacheStore;
    public FirebaseAuthRestService AuthService => _authService;
    public FirebaseStorageRestService StorageService => _storageService;
    public IReadOnlyList<CategoryItem> AllCategories => _snapshot.Categories;

    public DashboardViewModel(DispatcherQueue dispatcherQueue)
    {
        _dispatcherQueue = dispatcherQueue;
        _cacheStore = new LocalCacheStore();
        _authService = new FirebaseAuthRestService();
        _storageService = new FirebaseStorageRestService();
        _firestoreWatcher = new ResilientFirestoreWatcher(_cacheStore, _authService);

        for (int i = 0; i < GridCells.Length; i++)
        {
            GridCells[i] = new GridCellViewModel();
        }

        SelectedDate = LogicalDateService.GetLogicalToday();

        _firestoreWatcher.SyncTelemetryChanged += (online, shortStatus) =>
        {
            _dispatcherQueue.TryEnqueue(() =>
            {
                IsCloudOnline = online;
                SyncStatusText = shortStatus;
            });
        };

        _firestoreWatcher.RemoteSnapshotUpdated += (remoteSnapshot, epochAtStart) =>
        {
            _dispatcherQueue.TryEnqueue(() =>
            {
                if (_firestoreWatcher.CurrentMutationEpoch != epochAtStart || _firestoreWatcher.HasPendingToggles)
                {
                    return;
                }
                _snapshot = remoteSnapshot;
                if (remoteSnapshot.Config.SidebarCategoryIds is not null)
                {
                    _deviceSettings.SidebarCategoryIds = [.. remoteSnapshot.Config.SidebarCategoryIds];
                }
                else
                {
                    _deviceSettings.SidebarCategoryIds = null;
                }

                if (_inspectedActivity is not null)
                {
                    ActivityItem? refreshed = _snapshot.Activities.FirstOrDefault(a => a.Id == _inspectedActivity.Id && !a.IsArchived);
                    if (refreshed is null)
                    {
                        InspectedActivity = null;
                    }
                    else
                    {
                        bool titleChanged = !string.Equals(_inspectedActivity.Name, refreshed.Name, StringComparison.Ordinal);
                        bool mdChanged = !string.Equals(_inspectedActivity.MarkdownContent, refreshed.MarkdownContent, StringComparison.Ordinal);
                        _inspectedActivity = refreshed;
                        if (titleChanged) OnPropertyChanged(nameof(InspectedActivityTitle));
                        if (mdChanged) OnPropertyChanged(nameof(InspectedActivityMarkdown));
                        OnPropertyChanged(nameof(InspectedActivityAttachments));
                    }
                }

                RebuildAllViewModels();
            });
        };
    }

    public void SetWindowActive(bool isActive) => _firestoreWatcher.SetWindowActive(isActive);

    public async Task PreloadDeviceSettingsAsync()
    {
        try
        {
            _deviceSettings = await _cacheStore.LoadDeviceSettingsAsync();
        }
        catch
        {
        }
    }

    public async Task InitializeAsync()
    {
        try
        {
            _deviceSettings = await _cacheStore.LoadDeviceSettingsAsync();
            bool restored = await _authService.TryRestoreSessionAsync(_deviceSettings, _cacheStore);

            if (!restored)
            {
                _snapshot = await _cacheStore.ResetAndSeedCleanSnapshotAsync();
                IsLoggedIn = false;
                RebuildAllViewModels();
                return;
            }

            _snapshot = await _cacheStore.LoadSnapshotAsync();
            if (_snapshot.Config.SidebarCategoryIds is not null)
            {
                _deviceSettings.SidebarCategoryIds = [.. _snapshot.Config.SidebarCategoryIds];
            }
            SelectedDate = LogicalDateService.GetLogicalToday(_snapshot.Config.DayRolloverHour);
            IsLoggedIn = true;
            RebuildAllViewModels();

            _ = Task.Run(() => _firestoreWatcher.StartAuthenticatedSyncAsync(_deviceSettings));
        }
        finally
        {
            IsInitializing = false;
        }
    }

    public async Task<bool> LoginWithEmailPasswordAsync(string email, string password)
    {
        LoginErrorText = string.Empty;
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            LoginErrorText = "Ingresá email y contraseña.";
            return false;
        }

        var (ok, err) = await _authService.SignInOrCreateAsync(email, password, _deviceSettings, _cacheStore);
        if (!ok)
        {
            LoginErrorText = err ?? "Error al iniciar sesión.";
            return false;
        }

        _snapshot = await _cacheStore.LoadSnapshotAsync();
        SelectedDate = LogicalDateService.GetLogicalToday(_snapshot.Config.DayRolloverHour);
        IsLoggedIn = true;
        RebuildAllViewModels();

        _ = Task.Run(() => _firestoreWatcher.StartAuthenticatedSyncAsync(_deviceSettings));
        return true;
    }

    public async Task LogoutAndResetAsync()
    {
        _firestoreWatcher.StopSync();
        await _authService.SignOutAndResetAsync(_deviceSettings, _cacheStore);
        _snapshot = await _cacheStore.LoadSnapshotAsync();
        InspectedActivity = null;
        IsLoggedIn = false;
        RebuildAllViewModels();
    }

    public bool IsCategoryInSidebar(string categoryId)
    {
        List<string>? ids = _snapshot.Config.SidebarCategoryIds ?? _deviceSettings.SidebarCategoryIds;
        return ids is null || ids.Contains(categoryId);
    }

    public async Task UpdateSidebarCategoryIdsAsync(IEnumerable<string> enabledCategoryIds)
    {
        List<string> list = enabledCategoryIds.Distinct().ToList();
        _deviceSettings.SidebarCategoryIds = list;
        _snapshot.Config.SidebarCategoryIds = [.. list];
        _snapshot.Config.UpdatedAt = DateTime.UtcNow.ToString("O");

        RebuildSidebarCategories();
        await _cacheStore.SaveDeviceSettingsAsync(_deviceSettings);
        await _cacheStore.SaveSnapshotAsync(_snapshot);
        await _firestoreWatcher.EnqueueAndFlushMutationAsync(new OfflineMutation
        {
            Type = MutationType.UpdateConfig,
            ConfigPayload = _snapshot.Config
        });
    }

    public void SelectToday()
        => SwitchSelectedDateFast(LogicalDateService.GetLogicalToday(_snapshot.Config.DayRolloverHour));

    public void SelectYesterday()
        => SwitchSelectedDateFast(LogicalDateService.GetLogicalYesterday(_snapshot.Config.DayRolloverHour));

    public void SelectGridDate(DateOnly date)
        => SwitchSelectedDateFast(date);

    private void SwitchSelectedDateFast(DateOnly newDate)
    {
        SelectedDate = newDate;
        int rollover = _snapshot.Config.DayRolloverHour;
        IsSelectedDateEditable = LogicalDateService.IsEditable(newDate, rollover);

        foreach (GridCellViewModel cell in GridCells)
        {
            cell.IsSelected = cell.Date == newDate;
        }

        HashSet<string> completedIds = GetCompletedActivityIdsForDate(newDate);
        foreach (CategoryGroupViewModel group in AllActiveCategoryGroups)
        {
            foreach (ActivityRowViewModel row in group.Activities)
            {
                row.IsCompletedOnSelectedDate = completedIds.Contains(row.Id);
                row.CanToggle = IsSelectedDateEditable;
            }
        }

        RefreshSelectedDaySummary();
        GridCellsUpdated?.Invoke();
    }

    public void OpenReadOnlyInspector(ActivityItem activity)
        => InspectedActivity = activity;

    public void CloseReadOnlyInspector()
        => InspectedActivity = null;

    /// <summary>
    /// Cambio instantáneo (&lt; 1ms) de filtro de categoría sin destruir ni reconstruir tarjetas ni celdas de la grilla.
    /// </summary>
    public void ToggleCategoryFilter(string? categoryId)
    {
        IsStatsViewActive = false;
        ActiveCategoryFilterId = (string.IsNullOrEmpty(categoryId) || ActiveCategoryFilterId == categoryId)
            ? null
            : categoryId;

        foreach (CategoryGroupViewModel group in AllActiveCategoryGroups)
        {
            group.IsFilterActive = ActiveCategoryFilterId == group.Id;
        }

        RefreshGridCellCountsInPlace();
        NotifyRailBrushes();
        GridCellsUpdated?.Invoke();
        CategoryFilterChanged?.Invoke();
    }

    public void ToggleStatsView()
    {
        IsStatsViewActive = !IsStatsViewActive;
        if (IsStatsViewActive)
        {
            StatsUpdated?.Invoke();
        }
    }

    public void SetStatsPeriod(bool isMonth)
    {
        StatsPeriodIsMonth = isMonth;
    }

    public void StepStatsPeriod(int delta)
    {
        if (StatsPeriodIsMonth)
        {
            int next = Math.Min(0, _statsMonthOffset + delta);
            if (next != _statsMonthOffset)
            {
                _statsMonthOffset = next;
                StatsUpdated?.Invoke();
            }
        }
        else
        {
            int next = Math.Min(0, _statsWeekOffset + delta);
            if (next != _statsWeekOffset)
            {
                _statsWeekOffset = next;
                StatsUpdated?.Invoke();
            }
        }
    }

    public (List<ActivityStatBarItem> Items, int TotalCompletions, int ActiveDays, int TotalDays, string TopActivityName, string PeriodTitle, string PeriodSubtitle, bool CanGoNext) BuildActivityStats(bool isMonth)
    {
        DateOnly today = LogicalDateService.GetLogicalToday(_snapshot.Config.DayRolloverHour);
        var es = CultureInfo.GetCultureInfo("es-ES");

        DateOnly startDate;
        int daysCount;
        string periodTitle;
        string periodSubtitle;
        bool canGoNext;

        if (isMonth)
        {
            var firstOfCurrent = new DateOnly(today.Year, today.Month, 1);
            startDate = firstOfCurrent.AddMonths(_statsMonthOffset);
            daysCount = DateTime.DaysInMonth(startDate.Year, startDate.Month);
            string rawTitle = startDate.ToDateTime(TimeOnly.MinValue).ToString("MMMM yyyy", es);
            periodTitle = string.IsNullOrEmpty(rawTitle) ? rawTitle : char.ToUpper(rawTitle[0], es) + rawTitle[1..];
            periodSubtitle = _statsMonthOffset == 0 ? "Este mes" : string.Empty;
            canGoNext = _statsMonthOffset < 0;
        }
        else
        {
            DateOnly currentMonday = LogicalDateService.GetStartOfWeekMonday(today);
            startDate = currentMonday.AddDays(_statsWeekOffset * 7);
            DateOnly endDate = startDate.AddDays(6);
            daysCount = 7;
            string s1 = startDate.ToDateTime(TimeOnly.MinValue).ToString("d MMM", es).Replace(".", string.Empty);
            string s2 = endDate.ToDateTime(TimeOnly.MinValue).ToString("d MMM", es).Replace(".", string.Empty);
            periodTitle = $"{s1} – {s2}";
            periodSubtitle = _statsWeekOffset == 0 ? "Esta semana" : string.Empty;
            canGoNext = _statsWeekOffset < 0;
        }

        var activeActs = _snapshot.Activities.Where(a => !a.IsArchived).OrderBy(a => a.Order).ToList();
        var catMap = _snapshot.Categories.ToDictionary(c => c.Id, c => c);

        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (ActivityItem act in activeActs)
        {
            counts[act.Id] = 0;
        }

        int totalCompletions = 0;
        int activeDays = 0;
        for (int offset = 0; offset < daysCount; offset++)
        {
            DateOnly day = startDate.AddDays(offset);
            HashSet<string> completed = GetCompletedActivityIdsForDate(day);
            int dayActiveCount = 0;
            foreach (string id in completed)
            {
                if (counts.TryGetValue(id, out int current))
                {
                    counts[id] = current + 1;
                    totalCompletions++;
                    dayActiveCount++;
                }
            }
            if (dayActiveCount > 0)
            {
                activeDays++;
            }
        }

        int maxCount = counts.Values.DefaultIfEmpty(0).Max();
        var items = activeActs
            .Select(act =>
            {
                catMap.TryGetValue(act.CategoryId, out CategoryItem? cat);
                int count = counts.GetValueOrDefault(act.Id, 0);
                string iconKey = cat is not null ? SolarCategoryIcons.ResolveIconKey(cat) : "widget";
                return new ActivityStatBarItem(
                    ActivityId: act.Id,
                    Name: act.Name,
                    CategoryName: cat?.Name ?? "General",
                    SolarIconPath16: SolarCategoryIcons.ScalePathData(SolarCategoryIcons.GetPath(iconKey), 16),
                    Count: count,
                    Ratio: maxCount > 0 ? (double)count / maxCount : 0.0);
            })
            .OrderByDescending(x => x.Count)
            .ThenBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        string topName = items.FirstOrDefault(x => x.Count > 0)?.Name ?? "—";
        return (items, totalCompletions, activeDays, daysCount, topName, periodTitle, periodSubtitle, canGoNext);
    }

    public async Task ForceCloudSyncAsync()
        => await _firestoreWatcher.ForceSyncNowAsync();

    public async Task OnWindowActivatedAsync()
        => await _firestoreWatcher.OnWindowActivatedSyncAsync();

    public async Task ToggleActivityCompletionAsync(ActivityRowViewModel row)
    {
        int rollover = _snapshot.Config.DayRolloverHour;
        if (!LogicalDateService.IsEditable(SelectedDate, rollover))
        {
            return;
        }

        string ym = LogicalDateService.ToYearMonthKey(SelectedDate);
        string dayKey = LogicalDateService.ToDayKey(SelectedDate);

        if (!_snapshot.MonthlyLogs.TryGetValue(ym, out MonthlyActivityLog? monthLog))
        {
            monthLog = new MonthlyActivityLog { YearMonth = ym };
            _snapshot.MonthlyLogs[ym] = monthLog;
        }

        if (!monthLog.Days.TryGetValue(dayKey, out List<string>? dayActivities))
        {
            dayActivities = [];
            monthLog.Days[dayKey] = dayActivities;
        }

        bool newState;
        if (dayActivities.Contains(row.Id))
        {
            dayActivities.Remove(row.Id);
            newState = false;
        }
        else
        {
            dayActivities.Add(row.Id);
            newState = true;
        }

        monthLog.UpdatedAt = DateTime.UtcNow.ToString("O");

        row.IsCompletedOnSelectedDate = newState;
        UpdateSingleGridCellCount(SelectedDate);
        RefreshSelectedDaySummary();
        GridCellsUpdated?.Invoke();

        _firestoreWatcher.RegisterRapidToggle(ym, dayKey, row.Id, newState);
        await _cacheStore.SaveSnapshotAsync(_snapshot);
    }

    public async Task SaveOrUpdateActivityAsync(
        ActivityItem? existing,
        string name,
        string categoryId,
        string markdownContent,
        List<AttachmentItem> attachments)
    {
        ActivityItem target;
        if (existing is null)
        {
            int nextOrder = _snapshot.Activities.Where(a => a.CategoryId == categoryId).Select(a => a.Order).DefaultIfEmpty(0).Max() + 1;
            target = new ActivityItem
            {
                Id = $"act_{Guid.NewGuid():N}"[..16],
                CategoryId = categoryId,
                Name = name.Trim(),
                Order = nextOrder,
                MarkdownContent = markdownContent,
                Attachments = attachments,
                HasDetail = !string.IsNullOrWhiteSpace(markdownContent) || attachments.Count > 0,
                IsArchived = false,
                CreatedAt = DateTime.UtcNow.ToString("O")
            };
            _snapshot.Activities.Add(target);
        }
        else
        {
            target = existing;
            target.Name = name.Trim();
            target.CategoryId = categoryId;
            target.MarkdownContent = markdownContent;
            target.Attachments = attachments;
            target.HasDetail = !string.IsNullOrWhiteSpace(markdownContent) || attachments.Count > 0;
        }

        if (InspectedActivity?.Id == target.Id)
        {
            InspectedActivity = null;
            InspectedActivity = target;
        }

        RebuildAllViewModels();
        await _cacheStore.SaveSnapshotAsync(_snapshot);
        await _firestoreWatcher.EnqueueAndFlushMutationAsync(new OfflineMutation
        {
            Type = MutationType.UpsertActivity,
            ActivityPayload = target
        });
    }

    public async Task UpdateActivityMarkdownAsync(ActivityItem target, string markdownContent)
    {
        ActivityItem liveTarget = _snapshot.Activities.FirstOrDefault(a => a.Id == target.Id) ?? target;
        liveTarget.MarkdownContent = markdownContent;
        liveTarget.HasDetail = !string.IsNullOrWhiteSpace(markdownContent) || liveTarget.Attachments.Count > 0;

        if (InspectedActivity?.Id == liveTarget.Id)
        {
            _inspectedActivity = liveTarget;
            OnPropertyChanged(nameof(InspectedActivityMarkdown));
        }

        RebuildAllViewModels();
        await _cacheStore.SaveSnapshotAsync(_snapshot);
        await _firestoreWatcher.EnqueueAndFlushMutationAsync(new OfflineMutation
        {
            Type = MutationType.UpsertActivity,
            ActivityPayload = liveTarget
        });
    }

    public async Task SetActivityArchivedStateAsync(ActivityItem activity, bool isArchived)
    {
        activity.IsArchived = isArchived;
        activity.ArchivedAt = isArchived ? DateTime.UtcNow.ToString("O") : null;

        if (isArchived && InspectedActivity?.Id == activity.Id)
        {
            InspectedActivity = null;
        }

        RebuildAllViewModels();
        await _cacheStore.SaveSnapshotAsync(_snapshot);
        await _firestoreWatcher.EnqueueAndFlushMutationAsync(new OfflineMutation
        {
            Type = MutationType.UpsertActivity,
            ActivityPayload = activity
        });
    }

    public async Task UpdateCategoryIconAsync(string categoryId, string iconKey)
    {
        CategoryItem? cat = _snapshot.Categories.FirstOrDefault(c => c.Id == categoryId);
        if (cat is null || string.Equals(cat.Icon, iconKey, StringComparison.Ordinal)) return;

        cat.Icon = iconKey;

        SidebarCategoryItemViewModel? sideVm = SidebarCategories.FirstOrDefault(s => s.Id == categoryId);
        if (sideVm is not null)
        {
            sideVm.SolarIconPath18 = SolarCategoryIcons.ScalePathData(SolarCategoryIcons.GetPath(SolarCategoryIcons.ResolveIconKey(cat)), 18);
        }

        CategoryGroupViewModel? groupVm = AllActiveCategoryGroups.FirstOrDefault(g => g.Id == categoryId);
        groupVm?.RefreshMetadata();

        await _cacheStore.SaveSnapshotAsync(_snapshot);
        await _firestoreWatcher.EnqueueAndFlushMutationAsync(new OfflineMutation
        {
            Type = MutationType.UpsertCategory,
            CategoryPayload = cat
        });
    }

    public async Task MoveCategoryOrderAsync(string categoryId, int delta)
    {
        var ordered = _snapshot.Categories.Where(c => !c.IsArchived).OrderBy(c => c.Order).ToList();
        int idx = ordered.FindIndex(c => c.Id == categoryId);
        int targetIdx = idx + delta;
        if (idx < 0 || targetIdx < 0 || targetIdx >= ordered.Count) return;

        (ordered[idx], ordered[targetIdx]) = (ordered[targetIdx], ordered[idx]);
        for (int i = 0; i < ordered.Count; i++)
        {
            ordered[i].Order = i + 1;
        }

        RebuildAllViewModels();
        await _cacheStore.SaveSnapshotAsync(_snapshot);

        foreach (CategoryItem cat in ordered)
        {
            await _firestoreWatcher.EnqueueAndFlushMutationAsync(new OfflineMutation
            {
                Type = MutationType.UpsertCategory,
                CategoryPayload = cat
            });
        }
    }

    public async Task CreateCategoryAsync(string categoryName, string iconKey = "widget")
    {
        if (string.IsNullOrWhiteSpace(categoryName)) return;

        int nextOrder = _snapshot.Categories.Select(c => c.Order).DefaultIfEmpty(0).Max() + 1;
        var category = new CategoryItem
        {
            Id = $"cat_{Guid.NewGuid():N}"[..14],
            Name = categoryName.Trim(),
            Icon = iconKey,
            Order = nextOrder,
            IsArchived = false,
            CreatedAt = DateTime.UtcNow.ToString("O")
        };

        _snapshot.Categories.Add(category);

        List<string>? currentSidebar = _snapshot.Config.SidebarCategoryIds ?? _deviceSettings.SidebarCategoryIds;
        if (currentSidebar is not null && !currentSidebar.Contains(category.Id))
        {
            currentSidebar.Add(category.Id);
            _snapshot.Config.SidebarCategoryIds = [.. currentSidebar];
            _deviceSettings.SidebarCategoryIds = [.. currentSidebar];
            await _cacheStore.SaveDeviceSettingsAsync(_deviceSettings);
            await _firestoreWatcher.EnqueueAndFlushMutationAsync(new OfflineMutation
            {
                Type = MutationType.UpdateConfig,
                ConfigPayload = _snapshot.Config
            });
        }

        RebuildAllViewModels();

        await _cacheStore.SaveSnapshotAsync(_snapshot);
        await _firestoreWatcher.EnqueueAndFlushMutationAsync(new OfflineMutation
        {
            Type = MutationType.UpsertCategory,
            CategoryPayload = category
        });
    }

    public async Task SetCategoryArchivedStateAsync(string categoryId, bool isArchived)
    {
        CategoryItem? cat = _snapshot.Categories.FirstOrDefault(c => c.Id == categoryId);
        if (cat is null || cat.IsArchived == isArchived) return;

        cat.IsArchived = isArchived;

        if (isArchived)
        {
            if (string.Equals(ActiveCategoryFilterId, categoryId, StringComparison.Ordinal))
            {
                ActiveCategoryFilterId = null;
            }

            if (InspectedActivity is not null && string.Equals(InspectedActivity.CategoryId, categoryId, StringComparison.Ordinal))
            {
                InspectedActivity = null;
            }

            List<string>? currentSidebar = _snapshot.Config.SidebarCategoryIds ?? _deviceSettings.SidebarCategoryIds;
            if (currentSidebar is not null && currentSidebar.Remove(categoryId))
            {
                _snapshot.Config.SidebarCategoryIds = [.. currentSidebar];
                _deviceSettings.SidebarCategoryIds = [.. currentSidebar];
                await _cacheStore.SaveDeviceSettingsAsync(_deviceSettings);
                await _firestoreWatcher.EnqueueAndFlushMutationAsync(new OfflineMutation
                {
                    Type = MutationType.UpdateConfig,
                    ConfigPayload = _snapshot.Config
                });
            }
        }

        RebuildAllViewModels();
        await _cacheStore.SaveSnapshotAsync(_snapshot);
        await _firestoreWatcher.EnqueueAndFlushMutationAsync(new OfflineMutation
        {
            Type = MutationType.UpsertCategory,
            CategoryPayload = cat
        });
    }

    public IReadOnlyList<CategoryItem> ArchivedCategories
        => _snapshot.Categories.Where(c => c.IsArchived).OrderBy(c => c.Order).ToList();

    public async Task PermanentlyDeleteActivityAsync(string activityId)
    {
        int removed = _snapshot.Activities.RemoveAll(a => string.Equals(a.Id, activityId, StringComparison.Ordinal));
        if (removed == 0) return;

        if (InspectedActivity is not null && string.Equals(InspectedActivity.Id, activityId, StringComparison.Ordinal))
        {
            InspectedActivity = null;
        }

        var modifiedLogs = new List<MonthlyActivityLog>();
        foreach (MonthlyActivityLog log in _snapshot.MonthlyLogs.Values)
        {
            bool logChanged = false;
            foreach (List<string> ids in log.Days.Values)
            {
                if (ids.RemoveAll(id => string.Equals(id, activityId, StringComparison.Ordinal)) > 0)
                {
                    logChanged = true;
                }
            }
            if (logChanged)
            {
                log.UpdatedAt = DateTime.UtcNow.ToString("O");
                modifiedLogs.Add(log);
            }
        }

        RebuildAllViewModels();
        await _cacheStore.SaveSnapshotAsync(_snapshot);

        await _firestoreWatcher.EnqueueAndFlushMutationAsync(new OfflineMutation
        {
            Type = MutationType.DeleteActivity,
            ActivityId = activityId
        });

        foreach (MonthlyActivityLog log in modifiedLogs)
        {
            await _firestoreWatcher.EnqueueAndFlushMutationAsync(new OfflineMutation
            {
                Type = MutationType.ReplaceMonthLog,
                MonthLogPayload = log
            });
        }
    }

    public async Task PermanentlyDeleteCategoryAsync(string categoryId)
    {
        var childIds = _snapshot.Activities
            .Where(a => string.Equals(a.CategoryId, categoryId, StringComparison.Ordinal))
            .Select(a => a.Id)
            .ToHashSet(StringComparer.Ordinal);

        int removedCat = _snapshot.Categories.RemoveAll(c => string.Equals(c.Id, categoryId, StringComparison.Ordinal));
        if (removedCat == 0 && childIds.Count == 0) return;

        _snapshot.Activities.RemoveAll(a => string.Equals(a.CategoryId, categoryId, StringComparison.Ordinal));

        if (string.Equals(ActiveCategoryFilterId, categoryId, StringComparison.Ordinal))
        {
            ActiveCategoryFilterId = null;
        }
        if (InspectedActivity is not null && (string.Equals(InspectedActivity.CategoryId, categoryId, StringComparison.Ordinal) || childIds.Contains(InspectedActivity.Id)))
        {
            InspectedActivity = null;
        }

        bool sidebarChanged = false;
        List<string>? currentSidebar = _snapshot.Config.SidebarCategoryIds ?? _deviceSettings.SidebarCategoryIds;
        if (currentSidebar is not null && currentSidebar.Remove(categoryId))
        {
            _snapshot.Config.SidebarCategoryIds = [.. currentSidebar];
            _deviceSettings.SidebarCategoryIds = [.. currentSidebar];
            await _cacheStore.SaveDeviceSettingsAsync(_deviceSettings);
            sidebarChanged = true;
        }

        var modifiedLogs = new List<MonthlyActivityLog>();
        if (childIds.Count > 0)
        {
            foreach (MonthlyActivityLog log in _snapshot.MonthlyLogs.Values)
            {
                bool logChanged = false;
                foreach (List<string> ids in log.Days.Values)
                {
                    if (ids.RemoveAll(id => childIds.Contains(id)) > 0)
                    {
                        logChanged = true;
                    }
                }
                if (logChanged)
                {
                    log.UpdatedAt = DateTime.UtcNow.ToString("O");
                    modifiedLogs.Add(log);
                }
            }
        }

        RebuildAllViewModels();
        await _cacheStore.SaveSnapshotAsync(_snapshot);

        if (sidebarChanged)
        {
            await _firestoreWatcher.EnqueueAndFlushMutationAsync(new OfflineMutation
            {
                Type = MutationType.UpdateConfig,
                ConfigPayload = _snapshot.Config
            });
        }

        await _firestoreWatcher.EnqueueAndFlushMutationAsync(new OfflineMutation
        {
            Type = MutationType.DeleteCategory,
            CategoryId = categoryId
        });

        foreach (string childId in childIds)
        {
            await _firestoreWatcher.EnqueueAndFlushMutationAsync(new OfflineMutation
            {
                Type = MutationType.DeleteActivity,
                ActivityId = childId
            });
        }

        foreach (MonthlyActivityLog log in modifiedLogs)
        {
            await _firestoreWatcher.EnqueueAndFlushMutationAsync(new OfflineMutation
            {
                Type = MutationType.ReplaceMonthLog,
                MonthLogPayload = log
            });
        }
    }

    private void SyncGridCellsInPlace()
    {
        int rollover = _snapshot.Config.DayRolloverHour;
        DateOnly logicalToday = LogicalDateService.GetLogicalToday(rollover);
        DateOnly currentMonday = LogicalDateService.GetStartOfWeekMonday(logicalToday);
        DateOnly currentSunday = currentMonday.AddDays(6);

        DateOnly firstUse = LogicalDateService.ParseDateOrToday(_snapshot.Config.FirstUseDate, rollover);
        IReadOnlyList<DateOnly> gridDates = LogicalDateService.GetProgressiveGridDates(firstUse, logicalToday, DesktopGridWeeks);

        int countTotal = Math.Min(GridCells.Length, gridDates.Count);
        for (int i = 0; i < countTotal; i++)
        {
            DateOnly date = gridDates[i];
            int colIdx = i / DaysPerWeek;
            double t = DesktopGridWeeks <= 1 ? 1.0 : (double)colIdx / (DesktopGridWeeks - 1);
            double weekOpacity = 0.20 + 0.80 * Math.Pow(t, 1.35);

            GridCellViewModel cell = GridCells[i];
            cell.Date = date;
            cell.IsFuture = date > logicalToday;
            cell.IsToday = date == logicalToday;
            cell.IsEditable = LogicalDateService.IsEditable(date, rollover);
            cell.IsCurrentWeek = date >= currentMonday && date <= currentSunday;
            cell.CompletedCount = cell.IsFuture ? 0 : ComputeCompletedCountForDate(date, ActiveCategoryFilterId);
            cell.IsSelected = date == SelectedDate;
            cell.WeekOpacity = weekOpacity;
        }
    }

    private void RefreshGridCellCountsInPlace()
    {
        foreach (GridCellViewModel cell in GridCells)
        {
            cell.CompletedCount = cell.IsFuture ? 0 : ComputeCompletedCountForDate(cell.Date, ActiveCategoryFilterId);
        }
    }

    private void RebuildSidebarCategories()
    {
        SidebarCategories.Clear();
        foreach (CategoryItem cat in _snapshot.Categories.Where(c => !c.IsArchived).OrderBy(c => c.Order))
        {
            if (!IsCategoryInSidebar(cat.Id))
            {
                continue;
            }

            string path24 = SolarCategoryIcons.GetPath(SolarCategoryIcons.ResolveIconKey(cat));
            SidebarCategories.Add(new SidebarCategoryItemViewModel
            {
                Id = cat.Id,
                Name = cat.Name,
                SolarIconPath18 = SolarCategoryIcons.ScalePathData(path24, 18),
                IsSelected = ActiveCategoryFilterId == cat.Id
            });
        }
    }

    private void RebuildAllViewModels()
    {
        int rollover = _snapshot.Config.DayRolloverHour;
        IsSelectedDateEditable = LogicalDateService.IsEditable(SelectedDate, rollover);
        NotifyDaySelectorBrushes();
        NotifyRailBrushes();

        SyncGridCellsInPlace();
        RebuildSidebarCategories();

        HashSet<string> completedOnSelected = GetCompletedActivityIdsForDate(SelectedDate);

        AllActiveCategoryGroups.Clear();
        foreach (CategoryItem cat in _snapshot.Categories.Where(c => !c.IsArchived).OrderBy(c => c.Order))
        {
            var groupVm = new CategoryGroupViewModel
            {
                Model = cat,
                IsFilterActive = ActiveCategoryFilterId == cat.Id
            };

            foreach (ActivityItem act in _snapshot.Activities
                         .Where(a => a.CategoryId == cat.Id && !a.IsArchived)
                         .OrderBy(a => a.Order))
            {
                groupVm.Activities.Add(new ActivityRowViewModel
                {
                    Model = act,
                    IsCompletedOnSelectedDate = completedOnSelected.Contains(act.Id),
                    CanToggle = IsSelectedDateEditable
                });
            }

            AllActiveCategoryGroups.Add(groupVm);
        }

        ArchivedActivities.Clear();
        foreach (ActivityItem archived in _snapshot.Activities.Where(a => a.IsArchived).OrderBy(a => a.Name))
        {
            ArchivedActivities.Add(archived);
        }

        RefreshSelectedDaySummary();
        GridCellsUpdated?.Invoke();
        CategoryPanelsUpdated?.Invoke();
        if (IsStatsViewActive)
        {
            StatsUpdated?.Invoke();
        }
    }

    private void NotifyDaySelectorBrushes()
    {
        OnPropertyChanged(nameof(IsTodaySelected));
        OnPropertyChanged(nameof(IsYesterdaySelected));
        OnPropertyChanged(nameof(TodayPillBackground));
        OnPropertyChanged(nameof(TodayPillBorderBrush));
        OnPropertyChanged(nameof(TodayPillForeground));
        OnPropertyChanged(nameof(YesterdayPillBackground));
        OnPropertyChanged(nameof(YesterdayPillBorderBrush));
        OnPropertyChanged(nameof(YesterdayPillForeground));
        NotifyTopPillProperties();
    }

    private void NotifyTopPillProperties()
    {
        OnPropertyChanged(nameof(TopLeftPillLabel));
        OnPropertyChanged(nameof(TopRightPillLabel));
        OnPropertyChanged(nameof(TopLeftPillBackground));
        OnPropertyChanged(nameof(TopLeftPillBorderBrush));
        OnPropertyChanged(nameof(TopLeftPillForeground));
        OnPropertyChanged(nameof(TopRightPillBackground));
        OnPropertyChanged(nameof(TopRightPillBorderBrush));
        OnPropertyChanged(nameof(TopRightPillForeground));
    }

    private void NotifyRailBrushes()
    {
        OnPropertyChanged(nameof(RailAllBackground));
        OnPropertyChanged(nameof(RailAllForeground));
        OnPropertyChanged(nameof(RailStatsBackground));
        OnPropertyChanged(nameof(RailStatsForeground));
        foreach (SidebarCategoryItemViewModel item in SidebarCategories)
        {
            item.IsSelected = !IsStatsViewActive && ActiveCategoryFilterId == item.Id;
        }
    }

    private void UpdateSingleGridCellCount(DateOnly date)
    {
        foreach (GridCellViewModel cell in GridCells)
        {
            if (cell.Date == date)
            {
                cell.CompletedCount = cell.IsFuture ? 0 : ComputeCompletedCountForDate(date, ActiveCategoryFilterId);
                return;
            }
        }
    }

    private void RefreshSelectedDaySummary()
    {
        SelectedDayReadOnlySummary.Clear();
        HashSet<string> ids = GetCompletedActivityIdsForDate(SelectedDate);
        foreach (string id in ids)
        {
            string name = _snapshot.Activities.FirstOrDefault(a => a.Id == id)?.Name ?? id;
            SelectedDayReadOnlySummary.Add(name);
        }
    }

    private HashSet<string> GetCompletedActivityIdsForDate(DateOnly date)
    {
        string ym = LogicalDateService.ToYearMonthKey(date);
        string dayKey = LogicalDateService.ToDayKey(date);

        if (_snapshot.MonthlyLogs.TryGetValue(ym, out MonthlyActivityLog? log) &&
            log.Days.TryGetValue(dayKey, out List<string>? list))
        {
            return list.ToHashSet();
        }

        return [];
    }

    private int ComputeCompletedCountForDate(DateOnly date, string? categoryFilterId)
    {
        HashSet<string> completedIds = GetCompletedActivityIdsForDate(date);
        if (completedIds.Count == 0)
        {
            return 0;
        }

        if (string.IsNullOrEmpty(categoryFilterId))
        {
            return completedIds.Count;
        }

        HashSet<string> categoryActivityIds = _snapshot.Activities
            .Where(a => a.CategoryId == categoryFilterId)
            .Select(a => a.Id)
            .ToHashSet();

        return completedIds.Count(id => categoryActivityIds.Contains(id));
    }
}

public sealed record ActivityStatBarItem(
    string ActivityId,
    string Name,
    string CategoryName,
    string SolarIconPath16,
    int Count,
    double Ratio);
