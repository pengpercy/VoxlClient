using AwAUI.Svg;

namespace VoxlClient.Views;

internal static class Icons
{
    private static SvgDocument Shape(string path) => SvgDocument.Parse(
        $"""<svg xmlns="http://www.w3.org/2000/svg" viewBox="-1 -1 14 14"><path d="{path}" fill="none" stroke="currentColor" stroke-width="1.1" stroke-linecap="round" stroke-linejoin="round"/></svg>""");

    public static readonly SvgDocument Sidebar = Shape("M0,0.875 C0,0.292 0.292,0 0.875,0 L11.375,0 C11.958,0 12.25,0.292 12.25,0.875 L12.25,9.625 C12.25,10.208 11.958,10.5 11.375,10.5 L0.875,10.5 C0.292,10.5 0,10.208 0,9.625 L0,0.875 M3.937,0 L3.937,10.5 M1.575,2.625 L2.538,2.625 M1.575,4.812 L2.538,4.812");
    public static readonly SvgDocument History = Shape("M5.425,0 C8.421,-0 10.85,2.429 10.85,5.425 C10.85,8.421 8.421,10.85 5.425,10.85 C2.429,10.85 0,8.421 0,5.425 C-0,2.429 2.429,-0 5.425,0 M5.425,2.1 L5.425,5.425 L7.962,6.912");
    public static readonly SvgDocument Back = Shape("M5.5,0.5 L1.5,4.5 L5.5,8.5");
    public static readonly SvgDocument Star = Shape("M6,0.6 L7.65,3.95 L11.35,4.48 L8.67,7.09 L9.3,10.77 L6,9.03 L2.7,10.77 L3.33,7.09 L0.65,4.48 L4.35,3.95 Z");
    public static readonly SvgDocument Monitor = Shape("M0.9,0.6 L11.1,0.6 C11.6,0.6 12,1.0 12,1.5 L12,8.1 C12,8.6 11.6,9.0 11.1,9.0 L0.9,9.0 C0.4,9.0 0,8.6 0,8.1 L0,1.5 C0,1.0 0.4,0.6 0.9,0.6 Z M4.2,11.2 L7.8,11.2 M6,9.0 L6,11.2");
    public static readonly SvgDocument Grid = Shape("M0.7,0.7 L4.7,0.7 L4.7,4.7 L0.7,4.7 Z M7.3,0.7 L11.3,0.7 L11.3,4.7 L7.3,4.7 Z M0.7,7.3 L4.7,7.3 L4.7,11.3 L0.7,11.3 Z M7.3,7.3 L11.3,7.3 L11.3,11.3 L7.3,11.3 Z");
    public static readonly SvgDocument List = Shape("M1,2 H2 M4,2 H11 M1,6 H2 M4,6 H11 M1,10 H2 M4,10 H11");
    public static readonly SvgDocument Sort = Shape("M3.2,1 L3.2,10.5 M1,3.2 L3.2,1 L5.4,3.2 M8.8,10.5 L8.8,1 M6.6,8.3 L8.8,10.5 L11,8.3");
    public static readonly SvgDocument Refresh = Shape("M10.4,5.5 A4.7,4.7 0 1 1 9.1,2.2 M9.3,0.5 L9.3,2.7 L7.1,2.7");
    public static readonly SvgDocument Pin = Shape("M4,1.2 L8,1.2 M4.6,1.2 L4.2,5.0 L2.4,6.6 L2.4,7.4 L9.6,7.4 L9.6,6.6 L7.8,5.0 L7.4,1.2 M6,7.4 L6,11.2");
}
