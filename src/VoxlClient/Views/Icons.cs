using AwAUI.Svg;

namespace VoxlClient.Views;

internal static class Icons
{
    private static SvgDocument Shape(string path) => SvgDocument.Parse(
        $"""<svg xmlns="http://www.w3.org/2000/svg" viewBox="-1 -1 14 14"><path d="{path}" fill="none" stroke="currentColor" stroke-width="1.1" stroke-linecap="round" stroke-linejoin="round"/></svg>""");

    public static readonly SvgDocument Sidebar = Shape("M0,0.875 C0,0.292 0.292,0 0.875,0 L11.375,0 C11.958,0 12.25,0.292 12.25,0.875 L12.25,9.625 C12.25,10.208 11.958,10.5 11.375,10.5 L0.875,10.5 C0.292,10.5 0,10.208 0,9.625 L0,0.875 M3.937,0 L3.937,10.5 M1.575,2.625 L2.538,2.625 M1.575,4.812 L2.538,4.812");
    public static readonly SvgDocument History = Shape("M5.425,0 C8.421,-0 10.85,2.429 10.85,5.425 C10.85,8.421 8.421,10.85 5.425,10.85 C2.429,10.85 0,8.421 0,5.425 C-0,2.429 2.429,-0 5.425,0 M5.425,2.1 L5.425,5.425 L7.962,6.912");
    public static readonly SvgDocument Back = Shape("M8,2 L4,6 L8,10");
    public static readonly SvgDocument Star = Shape("M6,0.6 L7.65,3.95 L11.35,4.48 L8.67,7.09 L9.3,10.77 L6,9.03 L2.7,10.77 L3.33,7.09 L0.65,4.48 L4.35,3.95 Z");
    public static readonly SvgDocument Monitor = Shape("M0.9,0.6 L11.1,0.6 C11.6,0.6 12,1.0 12,1.5 L12,8.1 C12,8.6 11.6,9.0 11.1,9.0 L0.9,9.0 C0.4,9.0 0,8.6 0,8.1 L0,1.5 C0,1.0 0.4,0.6 0.9,0.6 Z M4.2,11.2 L7.8,11.2 M6,9.0 L6,11.2");
    public static readonly SvgDocument Grid = Shape("M0.7,0.7 L4.7,0.7 L4.7,4.7 L0.7,4.7 Z M7.3,0.7 L11.3,0.7 L11.3,4.7 L7.3,4.7 Z M0.7,7.3 L4.7,7.3 L4.7,11.3 L0.7,11.3 Z M7.3,7.3 L11.3,7.3 L11.3,11.3 L7.3,11.3 Z");
    public static readonly SvgDocument List = Shape("M1,2 H2 M4,2 H11 M1,6 H2 M4,6 H11 M1,10 H2 M4,10 H11");
    public static readonly SvgDocument Sort = Shape("M3.2,1 L3.2,10.5 M1,3.2 L3.2,1 L5.4,3.2 M8.8,10.5 L8.8,1 M6.6,8.3 L8.8,10.5 L11,8.3");
    public static readonly SvgDocument Refresh = Shape("M10.4,5.5 A4.7,4.7 0 1 1 9.1,2.2 M9.3,0.5 L9.3,2.7 L7.1,2.7");
    public static readonly SvgDocument Pin = Shape("M4,1.2 L8,1.2 M4.6,1.2 L4.2,5.0 L2.4,6.6 L2.4,7.4 L9.6,7.4 L9.6,6.6 L7.8,5.0 L7.4,1.2 M6,7.4 L6,11.2");
    public static readonly SvgDocument Copy = Shape("M2.625,3.5 L9.625,3.5 C10.208,3.5 10.5,3.792 10.5,4.375 L10.5,9.625 C10.5,10.208 10.208,10.5 9.625,10.5 L3.5,10.5 C2.917,10.5 2.625,10.208 2.625,9.625 L2.625,3.5 M0.875,7 L0,7 L0,0 L7,0 L7,1.75");
    public static readonly SvgDocument Check = Shape("M0.8,5.2 L3.8,8.2 L9.8,1.5");
    public static readonly SvgDocument Close = Shape("M2.5,2.5 L9.5,9.5 M9.5,2.5 L2.5,9.5");
    public static readonly SvgDocument Fullscreen = Shape("M1,4 L1,1 L4,1 M8,1 L11,1 L11,4 M11,8 L11,11 L8,11 M4,11 L1,11 L1,8");
    public static readonly SvgDocument Edit = Shape("M8.6,1.4 L10.6,3.4 L3.6,10.4 L1.2,10.8 L1.6,8.4 Z M7.1,2.9 L9.1,4.9");
    public static readonly SvgDocument Trash = Shape("M1.6,2.8 L10.4,2.8 M4.2,2.8 L4.2,1.6 C4.2,1.2 4.5,1.0 4.9,1.0 L7.1,1.0 C7.5,1.0 7.8,1.2 7.8,1.6 L7.8,2.8 M2.8,2.8 L3.3,10.2 C3.3,10.7 3.7,11.0 4.2,11.0 L7.8,11.0 C8.3,11.0 8.7,10.7 8.7,10.2 L9.2,2.8 M4.8,5.0 L4.8,8.8 M7.2,5.0 L7.2,8.8");
    public static readonly SvgDocument Folder = Shape("M1,2.5 C1,1.95 1.45,1.5 2,1.5 L4.6,1.5 L5.8,3.1 L10,3.1 C10.55,3.1 11,3.55 11,4.1 L11,9.5 C11,10.05 10.55,10.5 10,10.5 L2,10.5 C1.45,10.5 1,10.05 1,9.5 Z");
    public static readonly SvgDocument File = Shape("M2.5,1 L7.2,1 L9.8,3.6 L9.8,10.5 C9.8,10.8 9.5,11 9.2,11 L2.5,11 C2.2,11 2,10.8 2,10.5 L2,1.5 C2,1.2 2.2,1 2.5,1 Z M7,1 L7,3.8 L9.8,3.8");
    public static readonly SvgDocument Upload = Shape("M6,8.2 L6,1.5 M3.2,4.3 L6,1.5 L8.8,4.3 M1.5,8.5 L1.5,10 C1.5,10.55 1.95,11 2.5,11 L9.5,11 C10.05,11 10.5,10.55 10.5,10 L10.5,8.5");
    public static readonly SvgDocument Download = Shape("M6,1.5 L6,8.2 M3.2,5.4 L6,8.2 L8.8,5.4 M1.5,8.5 L1.5,10 C1.5,10.55 1.95,11 2.5,11 L9.5,11 C10.05,11 10.5,10.55 10.5,10 L10.5,8.5");
    public static readonly SvgDocument Add = Shape("M6,1 V11 M1,6 H11");
    public static readonly SvgDocument Search = Shape("M9,5 A4,4 0 1 1 1,5 A4,4 0 1 1 9,5 M8,8 L11,11");
    public static readonly SvgDocument Down = Shape("M2,4 L6,8 L10,4");
    public static readonly SvgDocument Settings = Shape("M5,1 L7,1 L7.5,2.5 L10,2.5 L11,4.5 L10,5.5 L10,6.5 L11,7.5 L10,9.5 L7.5,9.5 L7,11 L5,11 L4.5,9.5 L2,9.5 L1,7.5 L2,6.5 L2,5.5 L1,4.5 L2,2.5 L4.5,2.5 Z M8,6 A2,2 0 1 1 4,6 A2,2 0 1 1 8,6 Z");
    public static readonly SvgDocument FilledStar = SvgDocument.Parse("""<svg xmlns="http://www.w3.org/2000/svg" viewBox="-1 -1 14 14"><path fill="currentColor" d="M6,0.6 L7.65,3.95 L11.35,4.48 L8.67,7.09 L9.3,10.77 L6,9.03 L2.7,10.77 L3.33,7.09 L0.65,4.48 L4.35,3.95 Z"/></svg>""");
    public static readonly SvgDocument FilledFolder = SvgDocument.Parse("""<svg xmlns="http://www.w3.org/2000/svg" viewBox="-1 -1 14 14"><path fill="currentColor" d="M1,2.5 C1,1.95 1.45,1.5 2,1.5 L4.6,1.5 L5.8,3.1 L10,3.1 C10.55,3.1 11,3.55 11,4.1 L11,9.5 C11,10.05 10.55,10.5 10,10.5 L2,10.5 C1.45,10.5 1,10.05 1,9.5 Z"/></svg>""");
    public static readonly SvgDocument WinMinimize = SvgDocument.Parse("""<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 10 10"><path d="M1,5 H9" fill="none" stroke="currentColor" stroke-width="1" stroke-linecap="butt"/></svg>""");
    public static readonly SvgDocument WinMaximize = SvgDocument.Parse("""<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 10 10"><path d="M1.5,1.5 H8.5 V8.5 H1.5 Z" fill="none" stroke="currentColor" stroke-width="1"/></svg>""");
    public static readonly SvgDocument WinRestore = SvgDocument.Parse("""<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 10 10"><path d="M1.5,3.5 H6.5 V8.5 H1.5 Z M3.5,3.5 V1.5 H8.5 V6.5 H6.5" fill="none" stroke="currentColor" stroke-width="1"/></svg>""");
    public static readonly SvgDocument WinClose = SvgDocument.Parse("""<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 10 10"><path d="M1.5,1.5 L8.5,8.5 M8.5,1.5 L1.5,8.5" fill="none" stroke="currentColor" stroke-width="1"/></svg>""");
    public static readonly SvgDocument Menu = SvgDocument.Parse("""<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 16 14"><path d="M1,2 H15 M1,7 H15 M1,12 H15" fill="none" stroke="currentColor" stroke-width="1.5" stroke-linecap="round"/></svg>""");
    public static readonly SvgDocument ArrowBack = SvgDocument.Parse("""<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 16 14"><path d="M7,1 L1,7 L7,13 M1,7 H15" fill="none" stroke="currentColor" stroke-width="1.5" stroke-linecap="round" stroke-linejoin="round"/></svg>""");
}
